using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · 高效补给 v2：4 档一键模式 + 零黑话通俗微调 + 全图缺料雷达 + 可选魔改瞬补
    internal sealed class EfficientSupplyForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59, ACC_DARK = 0x0E231C;
        const int MAG = 0xB88CFF, MAG_BG = 0x2C2142, MAG_BD = 0x6F50A6;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B, ERR_BG = 0x3A1B20;

        static readonly int[] CapMultValues = { 1, 2, 3, 4, 5 };
        static readonly int[] CarryKgValues = { 0, 400, 800, 1500, 2000, 4000 };
        static readonly int[] ArmRangeValues = { 0, 1, 2, 3, 4, 6 };
        static readonly int[] ArmWeightValues = { 1, 2, 3, 4, 5 };
        static readonly int[] ArmSpeedValues = { 100, 150, 200, 300 };
        static readonly int[] UrgentPriValues = { 7, 8, 9 };

        readonly LogisticsService _service;
        readonly Action<string> _log;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.25F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontCardTitle = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
        readonly System.Windows.Forms.Timer _autoTimer = new System.Windows.Forms.Timer();

        UiBadge _badgeStatus, _statTuned, _statBoosted, _statArms, _statMagic;
        UiButton _btnApply, _btnDisable, _btnClose;
        UiButton _btnPreEco, _btnPreFast, _btnPreSuper, _btnPreMagic;
        UiButton _btnRefreshBlds, _btnAddExcl, _btnRemoveExcl, _btnClearExcl;
        UiButton _btnTabRadar, _btnTabLogs;
        UiButton _btnFocus, _btnRefillOne, _btnExcludeSel, _btnRefreshStatus;

        Label _lblSummary;
        ComboBox _cboCapMult, _cboCarryKg, _cboArmRange, _cboArmWeight, _cboArmSpeed, _cboUrgentPri, _cboMagicMode, _cboExclPick;
        NumericUpDown _numRefillPct, _numUrgentPct;
        UiCheck _chkFillFull, _chkUrgentBoost, _chkUrgentCrit, _chkMergeDup;
        ListBox _lstExcluded, _lstRadar, _lstEvents;
        TextBox _txtDetail;

        EfficientSupplyConfig _cfg;
        readonly Dictionary<string, string> _displayByPrefab = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool _suppressUi;
        bool _busy;
        bool _lastEnabled;
        int _lastMagicMode; // 最近一次由 helper 状态/成功应用确认的已应用魔改模式（0/1/2），不读未保存的下拉值
        bool _showRadar = true;

        sealed class ExclItem
        {
            public string PrefabId = "";
            public string Label = "";
            public override string ToString() { return Label; }
        }

        public EfficientSupplyForm(LogisticsService service, Action<string> log)
        {
            _service = service;
            _log = log;
            _cfg = LogisticsStore.GetEfficientSupplyConfig();

            Text = "高效补给 · 搬运与自动清扫器优化";
            ClientSize = new Size(940, 646);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            InitCatalogNames();
            BuildUi();
            DpiHelper.ScaleLayout(this);
            LoadUiFromConfig();

            _autoTimer.Interval = 3000;
            _autoTimer.Tick += delegate
            {
                if (!IsDisposed && Visible && !_busy) RefreshAsync(false, true);
            };
            FormClosing += delegate
            {
                try { _autoTimer.Stop(); _autoTimer.Dispose(); } catch { }
            };
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void InitCatalogNames()
        {
            for (int i = 0; i < LogisticsStore.PresetBuildings.Length; i++)
            {
                LogisticsBuildingDto b = LogisticsStore.PresetBuildings[i];
                _displayByPrefab[b.PrefabId] = b.DisplayName;
            }
        }

        void BuildUi()
        {
            // ---------- 顶部状态与总开关 ----------
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 10),
                Size = new Size(908, 54),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeStatus = new UiBadge
            {
                Text = "未开启 · 设备按游戏原版逻辑运行",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(12, 13),
                Size = new Size(490, 28)
            };
            gTop.Controls.Add(_badgeStatus);

            _btnApply = Btn("开启并应用", 532, 11, 126, 32, true, false);
            _btnApply.Click += (s, e) => ApplyAndSave(true);
            gTop.Controls.Add(_btnApply);

            _btnDisable = Btn("停用并还原", 668, 11, 134, 32, false, true);
            _btnDisable.Click += (s, e) => ApplyAndSave(false);
            gTop.Controls.Add(_btnDisable);

            _btnClose = Btn("关闭", 812, 11, 82, 32, false, false);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);
            Controls.Add(gTop);

            // ---------- 一键 4 档模式 ----------
            UiCard gPresets = new UiCard
            {
                Text = "一键选择后勤模式（点一下自动配好全部参数）",
                Location = new Point(16, 72),
                Size = new Size(908, 86),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _btnPreEco = PresetBtn("🟢 原版省跑腿\n原版数值 · 减少零碎搬运", 12, 26, 212, 48, "eco");
            _btnPreFast = PresetBtn("🚀 高效物流（推荐）\n储量×2 · 负重+800 · 清扫器+2格", 236, 26, 212, 48, "fast");
            _btnPreSuper = PresetBtn("⚡ 超级后勤\n储量×4 · 负重+2000 · 清扫器+4格", 460, 26, 212, 48, "super");
            _btnPreMagic = PresetBtn("✨ 自动传送补料\n全图库存自动传送补满 · 告别跑腿", 684, 26, 212, 48, "magic");
            gPresets.Controls.Add(_btnPreEco);
            gPresets.Controls.Add(_btnPreFast);
            gPresets.Controls.Add(_btnPreSuper);
            gPresets.Controls.Add(_btnPreMagic);
            Controls.Add(gPresets);

            // ---------- 左侧：通俗参数微调 + 排除建筑 ----------
            UiCard gLeft = new UiCard
            {
                Text = "通俗参数微调（想改哪里调哪里）",
                Location = new Point(16, 166),
                Size = new Size(452, 446),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _lblSummary = new Label
            {
                Text = "",
                ForeColor = C(0xD8E3EE),
                BackColor = C(BG),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                Padding = new Padding(8, 4, 8, 4),
                Location = new Point(12, 26),
                Size = new Size(428, 44)
            };
            gLeft.Controls.Add(_lblSummary);

            // Row 1: 料仓扩容 + 触发补货%
            gLeft.Controls.Add(Lbl("设备储量扩容", 12, 81, 88, TXT));
            _cboCapMult = MakeCombo(102, 78, 98, new object[] { "1× 原版", "2× 两倍", "3× 三倍", "4× 四倍", "5× 五倍" });
            _cboCapMult.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboCapMult);

            gLeft.Controls.Add(Lbl("余量低于", 214, 81, 60, SUB));
            _numRefillPct = new NumericUpDown
            {
                Location = new Point(276, 78),
                Size = new Size(56, 26),
                Minimum = 5,
                Maximum = 80,
                Value = 25,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                Font = _fontSmall
            };
            _numRefillPct.ValueChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_numRefillPct);
            gLeft.Controls.Add(Lbl("% 开始补货", 338, 81, 100, SUB));

            // Row 2: 一趟补满
            _chkFillFull = new UiCheck
            {
                Text = "每次补货尽量一趟补满（治好小人零碎送一点）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontSmall,
                Location = new Point(12, 112),
                Size = new Size(428, 22)
            };
            _chkFillFull.CheckedChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_chkFillFull);

            // Row 3: 全员搬运负重
            gLeft.Controls.Add(Lbl("复制人搬运负重", 12, 145, 92, TXT));
            _cboCarryKg = MakeCombo(102, 142, 134, new object[] { "不增加", "+400 kg", "+800 kg", "+1500 kg", "+2000 kg", "+4000 kg" });
            _cboCarryKg.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboCarryKg);
            gLeft.Controls.Add(Lbl("（配合扩容一趟扛满）", 244, 145, 196, SUB));

            // Row 4: 自动清扫器强化
            gLeft.Controls.Add(Lbl("自动清扫器", 12, 179, 76, TXT));
            gLeft.Controls.Add(Lbl("范围", 92, 179, 32, SUB));
            _cboArmRange = MakeCombo(124, 176, 62, new object[] { "+0格", "+1格", "+2格", "+3格", "+4格", "+6格" });
            _cboArmRange.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboArmRange);

            gLeft.Controls.Add(Lbl("抓取", 196, 179, 32, SUB));
            _cboArmWeight = MakeCombo(228, 176, 62, new object[] { "1×", "2×", "3×", "4×", "5×" });
            _cboArmWeight.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboArmWeight);

            gLeft.Controls.Add(Lbl("速度", 300, 179, 32, SUB));
            _cboArmSpeed = MakeCombo(332, 176, 66, new object[] { "1×", "1.5×", "2×", "3×" });
            _cboArmSpeed.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboArmSpeed);

            // Row 5: 真·断料插队
            _chkUrgentBoost = new UiCheck
            {
                Text = "快断料自动插队",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontSmall,
                Location = new Point(12, 212),
                Size = new Size(134, 22)
            };
            _chkUrgentBoost.CheckedChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_chkUrgentBoost);

            gLeft.Controls.Add(Lbl("低于", 150, 214, 32, SUB));
            _numUrgentPct = new NumericUpDown
            {
                Location = new Point(182, 211),
                Size = new Size(52, 24),
                Minimum = 5,
                Maximum = 50,
                Value = 20,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                Font = _fontSmall
            };
            _numUrgentPct.ValueChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_numUrgentPct);

            gLeft.Controls.Add(Lbl("% 临时升至", 238, 214, 72, SUB));
            _cboUrgentPri = MakeCombo(312, 210, 74, new object[] { "7 级", "8 级", "9 级" });
            _cboUrgentPri.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboUrgentPri);

            // Row 6: 仅保核心
            _chkUrgentCrit = new UiCheck
            {
                Text = "仅插队关键设备（发电 / 供氧 / 净水 / 食物 / 畜牧）",
                ForeColor = C(SUB),
                BackColor = C(CARD),
                Font = _fontSmall,
                Location = new Point(12, 241),
                Size = new Size(428, 22)
            };
            _chkUrgentCrit.CheckedChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_chkUrgentCrit);

            // Row 7: 合并重复空单
            _chkMergeDup = new UiCheck
            {
                Text = "合并同一台机器的重复待领单（减少小人白跑）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontSmall,
                Location = new Point(12, 269),
                Size = new Size(428, 22)
            };
            _chkMergeDup.CheckedChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_chkMergeDup);

            // Row 8: 魔改瞬补
            gLeft.Controls.Add(Lbl("✨ 自动传送补料", 12, 302, 96, MAG));
            _cboMagicMode = MakeCombo(110, 299, 330, new object[]
            {
                "关闭（只强化复制人和自动清扫器，正常搬运）",
                "库存传送补满（从同星地面碎片/存储箱传送，不凭空生成）",
                "传送+缺货直接生成（有库存先传送，缺原料直接补满）"
            });
            _cboMagicMode.SelectedIndexChanged += (s, e) => OnCustomParamChanged();
            gLeft.Controls.Add(_cboMagicMode);

            // Exclusion list
            gLeft.Controls.Add(Lbl("不优化的建筑（跳过以下建筑，保持原样）", 12, 334, 428, SUB));
            _cboExclPick = new ComboBox
            {
                Location = new Point(12, 355),
                Size = new Size(256, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            gLeft.Controls.Add(_cboExclPick);

            _btnRefreshBlds = Btn("刷新列表", 274, 354, 80, 26, false, false);
            _btnRefreshBlds.Font = _fontSmall;
            _btnRefreshBlds.Click += (s, e) => RefreshAsync(true, false);
            gLeft.Controls.Add(_btnRefreshBlds);

            _btnAddExcl = Btn("加入跳过", 360, 354, 80, 26, false, false);
            _btnAddExcl.Font = _fontSmall;
            _btnAddExcl.Click += (s, e) => AddSelectedExcluded();
            gLeft.Controls.Add(_btnAddExcl);

            _lstExcluded = new ListBox
            {
                Location = new Point(12, 384),
                Size = new Size(324, 52),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = _fontSmall
            };
            gLeft.Controls.Add(_lstExcluded);

            _btnRemoveExcl = Btn("移除选中", 344, 384, 96, 24, false, false);
            _btnRemoveExcl.Font = _fontSmall;
            _btnRemoveExcl.Click += (s, e) => RemoveSelectedExcluded();
            gLeft.Controls.Add(_btnRemoveExcl);

            _btnClearExcl = Btn("清空", 344, 412, 96, 24, false, false);
            _btnClearExcl.Font = _fontSmall;
            _btnClearExcl.Click += (s, e) => { _cfg.ExcludedPrefabs.Clear(); RefreshExcludedList(); };
            gLeft.Controls.Add(_btnClearExcl);
            Controls.Add(gLeft);

            // ---------- 右侧：全图缺料雷达 & 优化记录 ----------
            UiCard gRight = new UiCard
            {
                Text = "全图缺料雷达 · 实时监控",
                Location = new Point(478, 166),
                Size = new Size(446, 446),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _statTuned = StatBadge(12, 26, 101, "扩容 0 台");
            _statBoosted = StatBadge(119, 26, 101, "插队 0 项");
            _statArms = StatBadge(226, 26, 101, "清扫器 0 台");
            _statMagic = StatBadge(333, 26, 101, "补料 0 次");
            gRight.Controls.Add(_statTuned);
            gRight.Controls.Add(_statBoosted);
            gRight.Controls.Add(_statArms);
            gRight.Controls.Add(_statMagic);

            _btnTabRadar = Btn("📡 全图缺料雷达", 12, 58, 208, 28, true, false);
            _btnTabRadar.Font = _fontSmall;
            _btnTabRadar.Click += (s, e) => SwitchRightTab(true);
            gRight.Controls.Add(_btnTabRadar);

            _btnTabLogs = Btn("📋 优化记录", 226, 58, 208, 28, false, false);
            _btnTabLogs.Font = _fontSmall;
            _btnTabLogs.Click += (s, e) => SwitchRightTab(false);
            gRight.Controls.Add(_btnTabLogs);

            _lstRadar = new ListBox
            {
                Location = new Point(12, 92),
                Size = new Size(422, 272),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 28,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstRadar.DrawItem += DrawRadarItem;
            _lstRadar.SelectedIndexChanged += (s, e) => UpdateDetailFromSelection();
            _lstRadar.DoubleClick += (s, e) => FocusSelectedRadar();
            gRight.Controls.Add(_lstRadar);

            _lstEvents = new ListBox
            {
                Location = new Point(12, 92),
                Size = new Size(422, 272),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 24,
                IntegralHeight = false,
                Font = _fontSmall,
                Visible = false
            };
            _lstEvents.DrawItem += DrawEventItem;
            _lstEvents.SelectedIndexChanged += (s, e) => UpdateDetailFromSelection();
            gRight.Controls.Add(_lstEvents);

            _txtDetail = new TextBox
            {
                Location = new Point(12, 370),
                Size = new Size(422, 34),
                Multiline = true,
                ReadOnly = true,
                BackColor = C(BG),
                ForeColor = C(0xC9D2DF),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                Text = "点选雷达中的缺料机器，可直接飞镜头定位或一键补满。"
            };
            gRight.Controls.Add(_txtDetail);

            _btnFocus = Btn("🎯 飞过去", 12, 410, 96, 28, false, false);
            _btnFocus.Font = _fontSmall;
            _btnFocus.Click += (s, e) => FocusSelectedRadar();
            gRight.Controls.Add(_btnFocus);

            _btnRefillOne = Btn("⚡ 立刻补满", 114, 410, 112, 28, false, false);
            _btnRefillOne.Font = _fontSmall;
            _btnRefillOne.BackColor = C(MAG_BG);
            _btnRefillOne.ForeColor = C(MAG);
            _btnRefillOne.FlatAppearance.BorderColor = C(MAG_BD);
            _btnRefillOne.Click += (s, e) => RefillSelectedRadar();
            _btnRefillOne.Enabled = false; // 先禁用，待状态查询确认功能已启用后再开放
            gRight.Controls.Add(_btnRefillOne);

            _btnExcludeSel = Btn("🚫 跳过此类", 232, 410, 104, 28, false, false);
            _btnExcludeSel.Font = _fontSmall;
            _btnExcludeSel.Click += (s, e) => ExcludeSelectedRadar();
            gRight.Controls.Add(_btnExcludeSel);

            _btnRefreshStatus = Btn("🔄 刷新", 342, 410, 92, 28, false, false);
            _btnRefreshStatus.Font = _fontSmall;
            _btnRefreshStatus.Click += (s, e) => RefreshAsync(false, false);
            gRight.Controls.Add(_btnRefreshStatus);
            Controls.Add(gRight);

            Controls.Add(new Label
            {
                Text = "所有强化仅在内存实时生效：停用、切换存档或退出修改器会自动 100% 还原游戏原值，绝不污染存档。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 619),
                Size = new Size(908, 20),
                AutoEllipsis = true
            });
        }

        Label Lbl(string t, int x, int y, int w, int rgb)
        {
            return new Label
            {
                Text = t,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(x, y),
                Size = new Size(w, 20),
                AutoEllipsis = true
            };
        }

        ComboBox MakeCombo(int x, int y, int w, object[] items)
        {
            ComboBox cbo = new ComboBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            cbo.Items.AddRange(items);
            return cbo;
        }

        UiBadge StatBadge(int x, int y, int w, string text)
        {
            return new UiBadge
            {
                Text = text,
                ForeColor = C(TXT),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(x, y),
                Size = new Size(w, 26)
            };
        }

        UiButton PresetBtn(string text, int x, int y, int w, int h, string presetKey)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontSmall,
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter
            };
            b.FlatAppearance.BorderSize = 1;
            b.Click += delegate { SelectPreset(presetKey); };
            return b;
        }

        UiButton Btn(string t, int x, int y, int w, int h, bool accent, bool danger)
        {
            UiButton b = new UiButton
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            if (accent)
            {
                b.BackColor = C(ACC);
                b.ForeColor = C(ACC_DARK);
                b.FlatAppearance.BorderColor = C(0x59E5B8);
            }
            else if (danger)
            {
                b.BackColor = C(ERR_BG);
                b.ForeColor = C(ERR);
                b.FlatAppearance.BorderColor = C(0x8A3B44);
            }
            else
            {
                b.BackColor = C(0x2A3140);
                b.ForeColor = C(TXT);
                b.FlatAppearance.BorderColor = C(BORDER);
            }
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            float scale = DpiHelper.GetDpiScale(this);
            if (scale > 1.01f)
            {
                _lstRadar.ItemHeight = (int)Math.Round(28 * scale);
                _lstEvents.ItemHeight = (int)Math.Round(24 * scale);
            }
            RefreshAsync(true, false);
            _autoTimer.Start();
        }

        void PostUi(Action act)
        {
            if (act == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch { }
        }

        static int FindIndex(int[] arr, int val, int fallbackIdx)
        {
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == val) return i;
            return fallbackIdx;
        }

        void LoadUiFromConfig()
        {
            _suppressUi = true;
            try
            {
                _cboCapMult.SelectedIndex = FindIndex(CapMultValues, _cfg.CapMultiplier, 1);
                _numRefillPct.Value = Math.Max(5, Math.Min(80, _cfg.RefillThresholdPct));
                _chkFillFull.Checked = _cfg.FillToFull;
                _cboCarryKg.SelectedIndex = FindIndex(CarryKgValues, _cfg.CarryBonusKg, 2);
                _cboArmRange.SelectedIndex = FindIndex(ArmRangeValues, _cfg.ArmRangeBonus, 2);
                _cboArmWeight.SelectedIndex = FindIndex(ArmWeightValues, _cfg.ArmWeightMult, 1);
                _cboArmSpeed.SelectedIndex = FindIndex(ArmSpeedValues, _cfg.ArmSpeedPct, 1);
                _chkUrgentBoost.Checked = _cfg.UrgentBoost;
                _numUrgentPct.Value = Math.Max(5, Math.Min(50, _cfg.UrgentThresholdPct));
                _cboUrgentPri.SelectedIndex = FindIndex(UrgentPriValues, _cfg.UrgentPriorityLevel, 2);
                _chkUrgentCrit.Checked = _cfg.UrgentCriticalOnly;
                _chkMergeDup.Checked = _cfg.MergeDuplicateIdle;
                _cboMagicMode.SelectedIndex = Math.Max(0, Math.Min(2, _cfg.MagicMode));
            }
            finally
            {
                _suppressUi = false;
            }
            UpdatePresetHighlight();
            UpdateSummaryText();
            PopulateBuildingCombo(null);
            RefreshExcludedList();
        }

        void SelectPreset(string presetKey)
        {
            _cfg.ApplyPreset(presetKey);
            LoadUiFromConfig();
            if (_lastEnabled && !_busy)
                ApplyAndSave(true);
        }

        void OnCustomParamChanged()
        {
            if (_suppressUi) return;
            _cfg.Preset = "custom";
            _cfg.CapMultiplier = CapMultValues[Math.Max(0, _cboCapMult.SelectedIndex)];
            _cfg.RefillThresholdPct = (int)_numRefillPct.Value;
            _cfg.FillToFull = _chkFillFull.Checked;
            _cfg.CarryBonusKg = CarryKgValues[Math.Max(0, _cboCarryKg.SelectedIndex)];
            _cfg.ArmRangeBonus = ArmRangeValues[Math.Max(0, _cboArmRange.SelectedIndex)];
            _cfg.ArmWeightMult = ArmWeightValues[Math.Max(0, _cboArmWeight.SelectedIndex)];
            _cfg.ArmSpeedPct = ArmSpeedValues[Math.Max(0, _cboArmSpeed.SelectedIndex)];
            _cfg.UrgentBoost = _chkUrgentBoost.Checked;
            _cfg.UrgentThresholdPct = (int)_numUrgentPct.Value;
            _cfg.UrgentPriorityLevel = UrgentPriValues[Math.Max(0, _cboUrgentPri.SelectedIndex)];
            _cfg.UrgentCriticalOnly = _chkUrgentCrit.Checked;
            _cfg.MergeDuplicateIdle = _chkMergeDup.Checked;
            _cfg.MagicMode = Math.Max(0, _cboMagicMode.SelectedIndex);
            UpdatePresetHighlight();
            UpdateSummaryText();
        }

        void StylePresetBtn(UiButton btn, bool active, bool isMagic)
        {
            if (active)
            {
                btn.BackColor = C(isMagic ? MAG_BG : ACC_BG);
                btn.ForeColor = C(isMagic ? MAG : ACC);
                btn.FlatAppearance.BorderColor = C(isMagic ? MAG : ACC);
            }
            else
            {
                btn.BackColor = C(0x232936);
                btn.ForeColor = C(TXT);
                btn.FlatAppearance.BorderColor = C(BORDER);
            }
        }

        void UpdatePresetHighlight()
        {
            string p = (_cfg.Preset ?? "").ToLowerInvariant();
            StylePresetBtn(_btnPreEco, p == "eco", false);
            StylePresetBtn(_btnPreFast, p == "fast", false);
            StylePresetBtn(_btnPreSuper, p == "super", false);
            StylePresetBtn(_btnPreMagic, p == "magic", true);
        }

        void UpdateSummaryText()
        {
            string cap = _cfg.CapMultiplier > 1 ? ("设备储量 ×" + _cfg.CapMultiplier) : "储量原版";
            string carry = _cfg.CarryBonusKg > 0 ? ("小人负重 +" + _cfg.CarryBonusKg + "kg") : "负重原版";
            string arm = (_cfg.ArmRangeBonus > 0 || _cfg.ArmWeightMult > 1 || _cfg.ArmSpeedPct > 100)
                ? string.Format(CultureInfo.InvariantCulture, "清扫器 +{0}格/{1}×重/{2:0.#}×速", _cfg.ArmRangeBonus, _cfg.ArmWeightMult, _cfg.ArmSpeedPct / 100f)
                : "清扫器原版";
            string line1 = string.Format(CultureInfo.InvariantCulture, "当前效果：{0} · 低于 {1}% {2} · {3} · {4}",
                cap, _cfg.RefillThresholdPct, _cfg.FillToFull ? "一次补满" : "补货", carry, arm);

            string urg = _cfg.UrgentBoost
                ? string.Format(CultureInfo.InvariantCulture, "断料≤{0}%自动升{1}级{2}", _cfg.UrgentThresholdPct, _cfg.UrgentPriorityLevel, _cfg.UrgentCriticalOnly ? "(仅核心)" : "")
                : "关闭断料插队";
            string mag = _cfg.MagicMode == 2
                ? "✨ 补料：传送+直接生成"
                : (_cfg.MagicMode == 1 ? "✨ 补料：库存传送补满" : "自动传送补料：关");
            _lblSummary.Text = line1 + "\r\n补充规则：" + urg + " · " + (_cfg.MergeDuplicateIdle ? "合并重复空单" : "不合并空单") + " · " + mag;
            _lblSummary.ForeColor = _cfg.MagicMode > 0 ? C(MAG) : C(0xD8E3EE);
        }

        void SwitchRightTab(bool radar)
        {
            _showRadar = radar;
            _lstRadar.Visible = radar;
            _lstEvents.Visible = !radar;
            _btnFocus.Enabled = radar;
            _btnExcludeSel.Enabled = radar;
            RefreshRefillButtonState();
            _btnTabRadar.BackColor = C(radar ? ACC : 0x2A3140);
            _btnTabRadar.ForeColor = C(radar ? ACC_DARK : TXT);
            _btnTabRadar.FlatAppearance.BorderColor = C(radar ? 0x59E5B8 : BORDER);
            _btnTabLogs.BackColor = C(!radar ? ACC : 0x2A3140);
            _btnTabLogs.ForeColor = C(!radar ? ACC_DARK : TXT);
            _btnTabLogs.FlatAppearance.BorderColor = C(!radar ? 0x59E5B8 : BORDER);
            UpdateDetailFromSelection();
        }

        void UpdateDetailFromSelection()
        {
            if (_showRadar)
            {
                ShortageRadarItem r = _lstRadar.SelectedItem as ShortageRadarItem;
                if (r != null)
                {
                    _txtDetail.Text = string.Format(CultureInfo.InvariantCulture,
                        "{0} ({1}) · 原料 {2} {3:0.#}/{4:0.#} kg ({5}%) · 坐标 ({6},{7}) · 状态：{8}",
                        r.DisplayName, r.PrefabId, r.MaterialName, r.StoredKg, r.CapacityKg, r.Pct, r.CellX, r.CellY, r.StatusText);
                }
                else
                {
                    _txtDetail.Text = "点选上方任意机器，可「飞过去」排查、「立刻补满」或「跳过此类」。";
                }
            }
            else
            {
                LogisticsEventDto ev = _lstEvents.SelectedItem as LogisticsEventDto;
                _txtDetail.Text = ev != null ? ev.ToString() : "点选上方任意记录查看详情。";
            }
        }

        void PopulateBuildingCombo(List<LogisticsBuildingDto> live)
        {
            Dictionary<string, LogisticsBuildingDto> all = new Dictionary<string, LogisticsBuildingDto>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < LogisticsStore.PresetBuildings.Length; i++)
            {
                LogisticsBuildingDto p = LogisticsStore.PresetBuildings[i];
                all[p.PrefabId] = p;
                _displayByPrefab[p.PrefabId] = p.DisplayName;
            }
            if (live != null)
            {
                for (int i = 0; i < live.Count; i++)
                {
                    LogisticsBuildingDto cur = live[i];
                    if (cur != null && !string.IsNullOrEmpty(cur.PrefabId))
                    {
                        all[cur.PrefabId] = cur;
                        _displayByPrefab[cur.PrefabId] = cur.DisplayName;
                    }
                }
            }
            List<ExclItem> items = new List<ExclItem>();
            foreach (LogisticsBuildingDto b in all.Values)
            {
                items.Add(new ExclItem
                {
                    PrefabId = b.PrefabId,
                    Label = (string.IsNullOrEmpty(b.DisplayName) ? b.PrefabId : b.DisplayName) + " (" + b.PrefabId + ")"
                });
            }
            items.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.CurrentCulture));
            _cboExclPick.Items.Clear();
            for (int i = 0; i < items.Count; i++) _cboExclPick.Items.Add(items[i]);
            if (_cboExclPick.Items.Count > 0) _cboExclPick.SelectedIndex = 0;
        }

        void RefreshExcludedList()
        {
            List<string> keys = new List<string>(_cfg.ExcludedPrefabs);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            _lstExcluded.Items.Clear();
            for (int i = 0; i < keys.Count; i++)
            {
                string pid = keys[i];
                string dn;
                _displayByPrefab.TryGetValue(pid, out dn);
                _lstExcluded.Items.Add(new ExclItem
                {
                    PrefabId = pid,
                    Label = string.IsNullOrEmpty(dn) ? pid : (dn + " (" + pid + ")")
                });
            }
            if (_lstExcluded.Items.Count > 0) _lstExcluded.SelectedIndex = 0;
        }

        void AddSelectedExcluded()
        {
            ExclItem it = _cboExclPick.SelectedItem as ExclItem;
            if (it == null || string.IsNullOrEmpty(it.PrefabId)) return;
            _cfg.ExcludedPrefabs.Add(it.PrefabId);
            RefreshExcludedList();
        }

        void RemoveSelectedExcluded()
        {
            ExclItem it = _lstExcluded.SelectedItem as ExclItem;
            if (it == null || string.IsNullOrEmpty(it.PrefabId)) return;
            _cfg.ExcludedPrefabs.Remove(it.PrefabId);
            RefreshExcludedList();
        }

        void UpdateStatusUi(EfficientSupplyStatusDto st)
        {
            if (st == null) return;
            _lastEnabled = st.Enabled;
            _lastMagicMode = st.MagicMode;
            if (st.Enabled)
            {
                string modeLabel = EfficientSupplyConfig.PresetDisplayName(st.Preset);
                string magicTag = st.MagicMode == 2 ? " · 直接生成" : (st.MagicMode == 1 ? " · 库存传送" : "");
                _badgeStatus.Text = string.Format(CultureInfo.InvariantCulture,
                    "运行中 [{0}{1}] · 扩容 {2} 台 · 负重+{3}kg ({4}人)",
                    modeLabel, magicTag, st.TunedMachines, st.CarryBonusKg, st.CarryDupes);
                _badgeStatus.ForeColor = C(st.MagicMode > 0 ? MAG : ACC);
                _badgeStatus.BackColor = C(st.MagicMode > 0 ? MAG_BG : ACC_BG);
                _badgeStatus.BorderColor = C(st.MagicMode > 0 ? MAG_BD : ACC_BD);
            }
            else
            {
                _badgeStatus.Text = "未开启 · 设备按游戏原版逻辑运行";
                _badgeStatus.ForeColor = C(SUB);
                _badgeStatus.BackColor = C(INPUT);
                _badgeStatus.BorderColor = C(BORDER);
            }

            _statTuned.Text = "扩容 " + st.TunedMachines + " 台";
            _statBoosted.Text = "插队 " + st.BoostedChores + " 项";
            _statArms.Text = "清扫器 " + st.BoostedArms + " 台";
            _statMagic.Text = "补料 " + st.MagicRefills + " 次";

            int prevMdId = 0;
            ShortageRadarItem prevSel = _lstRadar.SelectedItem as ShortageRadarItem;
            if (prevSel != null) prevMdId = prevSel.MdInstId;

            _lstRadar.BeginUpdate();
            _lstRadar.Items.Clear();
            int reselect = -1;
            for (int i = 0; i < st.Shortages.Count; i++)
            {
                _lstRadar.Items.Add(st.Shortages[i]);
                if (prevMdId != 0 && st.Shortages[i].MdInstId == prevMdId) reselect = i;
            }
            if (reselect >= 0) _lstRadar.SelectedIndex = reselect;
            _lstRadar.EndUpdate();

            _lstEvents.BeginUpdate();
            _lstEvents.Items.Clear();
            for (int i = 0; i < st.Events.Count; i++) _lstEvents.Items.Add(st.Events[i]);
            _lstEvents.EndUpdate();
            UpdateDetailFromSelection();
            RefreshRefillButtonState();
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            _btnApply.Enabled = !busy;
            _btnDisable.Enabled = !busy;
            _btnRefreshBlds.Enabled = !busy;
            _btnRefreshStatus.Enabled = !busy;
            RefreshRefillButtonState();
        }

        // 「立刻补满」仅在功能确实已启用且当前显示雷达页时可用（停用/未知状态禁用，避免误触）
        void RefreshRefillButtonState()
        {
            if (_btnRefillOne != null) _btnRefillOne.Enabled = _showRadar && !_busy && _lastEnabled;
        }

        static bool ErrContains(string err, string token)
        {
            return !string.IsNullOrEmpty(err) && err.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsRefillDisabledError(string err)
        {
            return ErrContains(err, "disabled") || ErrContains(err, "not-enabled") || ErrContains(err, "not enabled") || ErrContains(err, "未开启");
        }

        // FO-04：状态查询失败时保留上次已确认的启用/统计显示，仅提示读取失败（绝不显示为“未开启”/清零）
        void ShowStatusReadFailed(string errMsg)
        {
            _badgeStatus.Text = "状态读取失败（保留上次显示）";
            _badgeStatus.ForeColor = C(WARN);
            _badgeStatus.BackColor = C(INPUT);
            _badgeStatus.BorderColor = C(WARN);
            _txtDetail.Text = "读取高效补给状态失败：" + UiMessage.Humanize(errMsg ?? "无响应");
        }

        void RefreshAsync(bool includeBuildings, bool silent)
        {
            if (_service == null || _busy) return;
            if (!silent) SetBusy(true);
            else _busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string bErr = null;
                List<LogisticsBuildingDto> blds = includeBuildings ? _service.QueryBuildings(out bErr) : null;
                string stErr = null;
                EfficientSupplyStatusDto st = _service.QueryEfficientSupplyStatus(out stErr);
                PostUi(delegate
                {
                    if (blds != null && blds.Count > 0)
                    {
                        PopulateBuildingCombo(blds);
                        RefreshExcludedList();
                    }
                    // FO-04：查询失败（null）时保留上次状态/统计，只显示读取失败；不把失败当成“未开启”
                    if (st != null) UpdateStatusUi(st);
                    else ShowStatusReadFailed(stErr);
                    if (!silent) SetBusy(false);
                    else { _busy = false; RefreshRefillButtonState(); }
                });
            });
        }

        void ApplyAndSave(bool enableFeature)
        {
            if (_service == null || _busy) return;
            SetBusy(true);
            // FO-03：先下发 helper/掩码，成功后才保存开关与配置；失败保持应用前的持久状态，避免主页/后续 SyncMask 按失败结果重发
            EfficientSupplyConfig snap = _cfg.Clone();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                bool ok = _service.ApplyEfficientSupply(enableFeature, snap, out err);
                if (ok)
                {
                    string stErr = null;
                    EfficientSupplyStatusDto st = _service.QueryEfficientSupplyStatus(out stErr);
                    PostUi(delegate
                    {
                        SetBusy(false);
                        FeatureSettings.SetFeatureEnabled("EfficientSupply", enableFeature);
                        LogisticsStore.SaveEfficientSupplyConfig(snap);
                        if (st != null)
                        {
                            UpdateStatusUi(st);
                        }
                        else
                        {
                            _lastEnabled = enableFeature;
                            if (enableFeature) _lastMagicMode = snap.MagicMode;
                            RefreshRefillButtonState();
                            _badgeStatus.Text = enableFeature ? "已应用 · 状态刷新失败" : "已停用 · 状态刷新失败";
                            _badgeStatus.ForeColor = C(WARN);
                            _badgeStatus.BackColor = C(INPUT);
                            _badgeStatus.BorderColor = C(WARN);
                            _txtDetail.Text = "应用成功，但读取状态失败：" + UiMessage.Humanize(stErr ?? "无响应");
                        }
                        if (_log != null)
                        {
                            if (enableFeature)
                                _log(string.Format(CultureInfo.InvariantCulture,
                                    "[工坊] 高效补给已启用 [{0}]（储量×{1} · 负重+{2}kg · 自动清扫器+{3}格 · 补料={4}）",
                                    EfficientSupplyConfig.PresetDisplayName(snap.Preset),
                                    snap.CapMultiplier, snap.CarryBonusKg, snap.ArmRangeBonus,
                                    snap.MagicMode == 2 ? "传送+直接生成" : (snap.MagicMode == 1 ? "库存传送" : "关")));
                            else
                                _log("[工坊] 高效补给已停用并完整还原所有设备、清扫器与复制人负重");
                        }
                    });
                }
                else
                {
                    string applyErr = err;
                    PostUi(delegate
                    {
                        SetBusy(false);
                        // 未写入 FeatureSettings/配置：主页面仍保持应用前状态，不会按失败结果被后续 SyncMask 重发
                        string msg = UiMessage.Humanize(applyErr ?? "下发高效补给参数失败");
                        _badgeStatus.Text = "应用失败（设置未更改）";
                        _badgeStatus.ForeColor = C(ERR);
                        _txtDetail.Text = msg;
                        if (_log != null) _log("[失败] 高效补给：" + (applyErr ?? "未知"));
                        MessageBox.Show(this, msg, "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
        }

        void FocusSelectedRadar()
        {
            ShortageRadarItem r = _lstRadar.SelectedItem as ShortageRadarItem;
            if (r == null || r.CellX < 0 || r.CellY < 0)
            {
                _txtDetail.Text = "请先选中一台有效的缺料机器。";
                return;
            }
            ShortageRadarItem target = r;
            // FO-01：FOCUSXY 两参按全图 Grid 坐标（雷达 CellX/CellY）发送，由 helper 换算 world/cell；失败必须反馈，不能静默
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                bool ok = false;
                try { ok = _service.FocusCellXY(target.CellX, target.CellY, out err); }
                catch (Exception ex) { err = ex.Message; }
                if (!ok)
                {
                    string msg = UiMessage.Humanize(err ?? "定位失败");
                    PostUi(delegate
                    {
                        _txtDetail.Text = "定位失败：" + msg;
                        if (_log != null) _log("[工坊] 高效补给定位失败：" + msg);
                    });
                }
            });
        }

        void RefillSelectedRadar()
        {
            ShortageRadarItem r = _lstRadar.SelectedItem as ShortageRadarItem;
            if (r == null || r.MdInstId == 0)
            {
                _txtDetail.Text = "请先选中一台机器再点「立刻补满」。";
                return;
            }
            if (!_lastEnabled)
            {
                _txtDetail.Text = "高效补给当前未开启：请先点「开启并应用」后再补满。";
                return;
            }
            // FO-02：allowSpawn 只依据 helper 实际状态（已启用且已应用魔改模式==2），不读未保存的本地下拉值。
            // 未应用魔改时先按常规补料；仅当 helper 返回 no-stock（且不是 disabled）才弹 Yes/No 确认后再显式允许生成。
            ShortageRadarItem target = r;
            bool allowSpawn = (_lastMagicMode == 2);
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string refillErr = null;
                string resp = _service.RefillOneMachine(target.MdInstId, allowSpawn, out refillErr);
                string stErr = null;
                EfficientSupplyStatusDto st = _service.QueryEfficientSupplyStatus(out stErr);
                PostUi(delegate
                {
                    SetBusy(false);
                    if (st != null) UpdateStatusUi(st);
                    else ShowStatusReadFailed(stErr);
                    if (resp != null)
                    {
                        _txtDetail.Text = "已完成补满：" + target.DisplayName + "（" + resp + "）" + (st == null ? " · 状态刷新失败" : "");
                        if (_log != null) _log("[工坊] 急救补满 " + target.DisplayName + "：" + resp);
                        return;
                    }
                    if (IsRefillDisabledError(refillErr))
                    {
                        // helper 判定功能未启用：不弹确认、不重试 spawn，并立即反映为未启用
                        _lastEnabled = false;
                        RefreshRefillButtonState();
                        _txtDetail.Text = "补满失败：高效补给当前未启用，请先点「开启并应用」";
                        if (_log != null) _log("[工坊] 高效补给补满被拒绝：" + (refillErr ?? "未启用"));
                        return;
                    }
                    if (!allowSpawn && ErrContains(refillErr, "no-stock"))
                    {
                        DialogResult dr = MessageBox.Show(this,
                            "当前星球没有找到足够的【" + target.MaterialName + "】空闲库存。\r\n\r\n是否直接凭空生成并补满这台【" + target.DisplayName + "】？",
                            "ONI 修改器 · 直接生成补料确认",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr == DialogResult.Yes)
                        {
                            SetBusy(true);
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                string e2 = null;
                                string r2 = _service.RefillOneMachine(target.MdInstId, true, out e2);
                                string st2Err = null;
                                EfficientSupplyStatusDto st2 = _service.QueryEfficientSupplyStatus(out st2Err);
                                PostUi(delegate
                                {
                                    SetBusy(false);
                                    if (st2 != null) UpdateStatusUi(st2);
                                    else ShowStatusReadFailed(st2Err);
                                    _txtDetail.Text = r2 != null
                                        ? ("已直接生成补满：" + target.DisplayName + "（" + r2 + "）")
                                        : (IsRefillDisabledError(e2)
                                            ? "直接生成失败：高效补给当前未启用，请先点「开启并应用」"
                                            : "直接生成失败：" + UiMessage.Humanize(e2 ?? "该材料暂不支持直接生成"));
                                });
                            });
                        }
                        return;
                    }
                    _txtDetail.Text = "补满失败：" + UiMessage.Humanize(refillErr ?? "可能已满或暂不支持");
                });
            });
        }


        void ExcludeSelectedRadar()
        {
            ShortageRadarItem r = _lstRadar.SelectedItem as ShortageRadarItem;
            if (r == null || string.IsNullOrEmpty(r.PrefabId)) return;
            _cfg.ExcludedPrefabs.Add(r.PrefabId);
            RefreshExcludedList();
            _txtDetail.Text = "已将【" + r.DisplayName + "】加入跳过列表，点「开启并应用」即可生效。";
        }

        void DrawRadarItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstRadar.Items.Count) return;
            ShortageRadarItem r = _lstRadar.Items[e.Index] as ShortageRadarItem;
            if (r == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = r.StatusText.Contains("暂停") || r.StatusText.Contains("排除")
                ? C(SUB)
                : (r.Pct <= 15 ? C(ERR) : (r.Pct <= 35 ? C(WARN) : C(ACC)));

            string left = string.Format(CultureInfo.InvariantCulture, "[{0,3}%] {1} · {2}",
                r.Pct, r.DisplayName, r.MaterialName);
            string right = string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}kg · {2}",
                r.StoredKg, r.CapacityKg, r.StatusText);

            int split = Math.Max(150, e.Bounds.Width - 175);
            TextRenderer.DrawText(e.Graphics, left, _fontSmall,
                new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, split - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(e.Graphics, right, _fontSmall,
                new Rectangle(e.Bounds.Left + split, e.Bounds.Top, e.Bounds.Width - split - 6, e.Bounds.Height),
                sel ? C(TXT) : C(SUB), TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        void DrawEventItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstEvents.Items.Count) return;
            LogisticsEventDto ev = _lstEvents.Items[e.Index] as LogisticsEventDto;
            if (ev == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = ev.Title.Contains("传送") || ev.Title.Contains("生成")
                ? C(MAG)
                : (ev.Title.Contains("插队") ? C(WARN) : C(ACC));
            TextRenderer.DrawText(e.Graphics, ev.ToString(), _fontSmall,
                new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, e.Bounds.Width - 12, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}
