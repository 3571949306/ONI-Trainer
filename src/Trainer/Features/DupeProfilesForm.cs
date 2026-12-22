using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M1-③：打印舱方案（自定义理想小人模板 + 随机范围 + 手动默认/自动套用开关）
    internal sealed class DupeProfilesForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59, ACC_DARK = 0x0E231C;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B, ERR_BG = 0x3A1B20;

        readonly ImmigrantsService _service;
        readonly Action<string> _log;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontCardTitle = new Font("Microsoft YaHei UI", 9.75F, FontStyle.Bold);
        readonly Random _rng = new Random();
        readonly ToolTip _tip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 300, ShowAlways = true };

        ComboBox _cboDefault, _cboModel, _cboApt, _cboTrait, _cboStress, _cboJoy, _cboLiveDupe, _cboSlot;
        UiCheck _chkAutoApply, _chkRange;
        UiBadge _badgeMode;
        UiButton _btnDisableAuto, _btnNew, _btnCopy, _btnDelete, _btnSave, _btnAddApt, _btnClearApt, _btnToggleTrait;
        UiButton _btnApplyLive, _btnApplyPod, _btnRoll;
        ListBox _lstProfiles, _lstTraits;
        TextBox _txtName;
        Label _lblTopHint, _lblAptChips, _lblPreview;

        readonly Dictionary<string, NumericUpDown> _minNums = new Dictionary<string, NumericUpDown>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, NumericUpDown> _maxNums = new Dictionary<string, NumericUpDown>(StringComparer.OrdinalIgnoreCase);

        bool _dlc3Active = true;
        bool _connectedInSave;
        bool _suppressUi;
        bool _busy;
        bool _initialCatalogLoaded;
        bool _refreshingLiveDupes;
        int _lastLiveRefreshTick;
        string _editingOriginalName;
        DupeProfile _editing = new DupeProfile();

        readonly List<SkillGroupDto> _skillGroups = new List<SkillGroupDto>();
        readonly Dictionary<string, string> _sgNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly List<TraitCatalogDto> _traitCatalog = new List<TraitCatalogDto>();
        readonly Dictionary<string, TraitCatalogDto> _traitMap = new Dictionary<string, TraitCatalogDto>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> _traitNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, TraitRuleDto> _traitRules = new Dictionary<string, TraitRuleDto>(StringComparer.OrdinalIgnoreCase);

        sealed class SimpleChoice
        {
            public string Value = "";
            public string Label = "";
            public override string ToString() { return Label; }
        }

        public DupeProfilesForm(ImmigrantsService service, Action<string> log)
        {
            _service = service;
            _log = log;

            Text = "打印舱方案 · 自定义小人模板";
            ClientSize = new Size(940, 640);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUi();
            DpiHelper.ScaleLayout(this);
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            // ---------- 顶部默认方案与自动套用开关 ----------
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 10),
                Size = new Size(908, 72),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            gTop.Controls.Add(new Label
            {
                Text = "默认方案",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(12, 13),
                Size = new Size(68, 22)
            });

            _cboDefault = new ComboBox
            {
                Location = new Point(84, 10),
                Size = new Size(206, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboDefault.SelectedIndexChanged += (s, e) => OnDefaultChoiceChanged();
            gTop.Controls.Add(_cboDefault);

            _chkAutoApply = new UiCheck
            {
                Text = "打开打印舱时自动套用（覆盖手动）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(302, 12),
                Size = new Size(286, 22)
            };
            _chkAutoApply.CheckedChanged += (s, e) => OnAutoToggleChanged();
            gTop.Controls.Add(_chkAutoApply);

            _badgeMode = new UiBadge
            {
                Text = "当前：手动套用",
                ForeColor = C(ACC),
                BackColor = C(ACC_BG),
                BorderColor = C(ACC_BD),
                Font = _fontSmall,
                Location = new Point(596, 11),
                Size = new Size(148, 26)
            };
            gTop.Controls.Add(_badgeMode);

            _btnDisableAuto = Btn("停用自动并恢复", 752, 10, 144, 28, false, false);
            _btnDisableAuto.Click += (s, e) => DisableAutoMode();
            gTop.Controls.Add(_btnDisableAuto);

            _lblTopHint = new Label
            {
                Text = "默认为手动套用；勾选「打开打印舱时自动套用」并选定默认方案后，开舱时会自动写入第 1 个小人槽。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(12, 44),
                Size = new Size(884, 20),
                AutoEllipsis = true
            };
            gTop.Controls.Add(_lblTopHint);
            Controls.Add(gTop);

            // ---------- 左侧方案列表 ----------
            UiCard gLeft = new UiCard
            {
                Text = "已保存方案",
                Location = new Point(16, 90),
                Size = new Size(234, 474),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _lstProfiles = new ListBox
            {
                Location = new Point(12, 32),
                Size = new Size(210, 344),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 24,
                IntegralHeight = false,
                Font = _fontReg
            };
            _lstProfiles.DrawItem += DrawProfileListItem;
            _lstProfiles.SelectedIndexChanged += (s, e) => OnProfileSelected();
            gLeft.Controls.Add(_lstProfiles);

            _btnNew = Btn("新建方案", 12, 388, 100, 32, false, false);
            _btnNew.Click += (s, e) => CreateNewProfile();
            _btnCopy = Btn("复制当前", 122, 388, 100, 32, false, false);
            _btnCopy.Click += (s, e) => DuplicateCurrentProfile();
            _btnDelete = Btn("删除方案…", 12, 428, 100, 32, false, true);
            _btnDelete.Click += (s, e) => DeleteCurrentProfile();
            _btnSave = Btn("保存修改", 122, 428, 100, 32, false, false);
            _btnSave.Click += (s, e) => SaveCurrentProfile();
            gLeft.Controls.Add(_btnNew);
            gLeft.Controls.Add(_btnCopy);
            gLeft.Controls.Add(_btnDelete);
            gLeft.Controls.Add(_btnSave);
            Controls.Add(gLeft);

            // ---------- 右侧方案详情编辑器 ----------
            UiCard gRight = new UiCard
            {
                Text = "",
                Location = new Point(260, 90),
                Size = new Size(664, 474),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            gRight.Controls.Add(new Label
            {
                Text = "方案名",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(12, 15),
                Size = new Size(58, 22)
            });
            _txtName = new TextBox
            {
                Location = new Point(74, 12),
                Size = new Size(166, 26),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            _txtName.TextChanged += (s, e) =>
            {
                if (_suppressUi) return;
                _editing.Name = _txtName.Text.Trim();
            };
            gRight.Controls.Add(_txtName);

            gRight.Controls.Add(new Label
            {
                Text = "适用型号",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(250, 15),
                Size = new Size(68, 22)
            });
            _cboModel = new ComboBox
            {
                Location = new Point(322, 12),
                Size = new Size(122, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboModel.Items.Add(new SimpleChoice { Value = "standard", Label = "普通复制人" });
            _cboModel.Items.Add(new SimpleChoice { Value = "bionic", Label = "仿生复制人" });
            _cboModel.SelectedIndex = 0;
            _cboModel.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUi) return;
                SimpleChoice sc = _cboModel.SelectedItem as SimpleChoice;
                if (sc != null) _editing.Model = sc.Value;
                RefreshPreview();
            };
            gRight.Controls.Add(_cboModel);

            _chkRange = new UiCheck
            {
                Text = "启用随机范围 [小~大]",
                ForeColor = C(ACC),
                BackColor = C(CARD),
                Font = _fontBold,
                Location = new Point(454, 14),
                Size = new Size(200, 22)
            };
            _chkRange.CheckedChanged += (s, e) =>
            {
                if (_suppressUi) return;
                _editing.UseRandomRange = _chkRange.Checked;
                SyncRangeInputsEnabled();
                RefreshPreview();
            };
            gRight.Controls.Add(_chkRange);

            // 12 维属性卡片
            UiCard gAttr = new UiCard
            {
                Text = "12 维初始属性等级（0 ~ 99）",
                Location = new Point(12, 46),
                Size = new Size(326, 382),
                BackColor = C(CARD2),
                BorderColor = C(BORDER),
                ForeColor = C(TXT),
                Font = _fontCardTitle
            };
            int nAttr = DupeProfileStore.AttrDefs.GetLength(0);
            for (int i = 0; i < nAttr; i++)
            {
                string aid = DupeProfileStore.AttrDefs[i, 0];
                string albl = DupeProfileStore.AttrDefs[i, 1];
                int col = i % 2;
                int row = i / 2;
                int ax = 12 + col * 154;
                int ay = 32 + row * 48;

                gAttr.Controls.Add(new Label
                {
                    Text = albl,
                    ForeColor = C(TXT),
                    BackColor = Color.Transparent,
                    Font = _fontReg,
                    Location = new Point(ax, ay + 3),
                    Size = new Size(40, 22)
                });
                NumericUpDown nMin = new NumericUpDown
                {
                    Location = new Point(ax + 42, ay),
                    Size = new Size(46, 26),
                    Minimum = 0,
                    Maximum = 99,
                    Value = 0,
                    BackColor = C(INPUT),
                    ForeColor = C(TXT),
                    Font = _fontSmall
                };
                nMin.ValueChanged += (s, e) => OnAttrNumericChanged(aid);
                gAttr.Controls.Add(nMin);
                _minNums[aid] = nMin;

                gAttr.Controls.Add(new Label
                {
                    Text = "~",
                    ForeColor = C(SUB),
                    BackColor = Color.Transparent,
                    Font = _fontReg,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(ax + 90, ay + 3),
                    Size = new Size(14, 22)
                });

                NumericUpDown nMax = new NumericUpDown
                {
                    Location = new Point(ax + 106, ay),
                    Size = new Size(46, 26),
                    Minimum = 0,
                    Maximum = 99,
                    Value = 0,
                    BackColor = C(INPUT),
                    ForeColor = C(TXT),
                    Font = _fontSmall
                };
                nMax.ValueChanged += (s, e) => OnAttrNumericChanged(aid);
                gAttr.Controls.Add(nMax);
                _maxNums[aid] = nMax;
            }

            UiButton bZero = Btn("全部归零", 12, 334, 94, 32, false, false);
            bZero.Click += (s, e) => ApplyAttrPreset(0, 0);
            UiButton bRec = Btn("推荐 5~10", 114, 334, 98, 32, false, false);
            bRec.Click += (s, e) => ApplyAttrPreset(5, 10);
            UiButton bTwenty = Btn("全部置 20", 220, 334, 94, 32, false, false);
            bTwenty.Click += (s, e) => ApplyAttrPreset(20, 20);
            gAttr.Controls.Add(bZero);
            gAttr.Controls.Add(bRec);
            gAttr.Controls.Add(bTwenty);
            gRight.Controls.Add(gAttr);

            // 兴趣选择卡片
            UiCard gApt = new UiCard
            {
                Text = "技能偏好 / 兴趣（最多 3 项）",
                Location = new Point(346, 46),
                Size = new Size(306, 120),
                BackColor = C(CARD2),
                BorderColor = C(BORDER),
                ForeColor = C(TXT),
                Font = _fontCardTitle
            };
            _lblAptChips = new Label
            {
                Text = "未选兴趣（沿用系统随机）",
                ForeColor = C(ACC),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 6, 0),
                Location = new Point(12, 32),
                Size = new Size(282, 24),
                AutoEllipsis = true
            };
            gApt.Controls.Add(_lblAptChips);

            _cboApt = new ComboBox
            {
                Location = new Point(12, 66),
                Size = new Size(144, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            gApt.Controls.Add(_cboApt);

            _btnAddApt = Btn("添加", 164, 65, 62, 28, false, false);
            _btnAddApt.Click += (s, e) => AddSelectedAptitude();
            gApt.Controls.Add(_btnAddApt);

            _btnClearApt = Btn("清空", 232, 65, 62, 28, false, false);
            _btnClearApt.Click += (s, e) => ClearAptitudes();
            gApt.Controls.Add(_btnClearApt);
            gRight.Controls.Add(gApt);

            // 特质与反应卡片
            UiCard gTraits = new UiCard
            {
                Text = "特质与反应（自动校验互斥/DLC）",
                Location = new Point(346, 174),
                Size = new Size(306, 254),
                BackColor = C(CARD2),
                BorderColor = C(BORDER),
                ForeColor = C(TXT),
                Font = _fontCardTitle
            };
            _lstTraits = new ListBox
            {
                Location = new Point(12, 30),
                Size = new Size(282, 86),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 22,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstTraits.DrawItem += DrawTraitListItem;
            gTraits.Controls.Add(_lstTraits);

            _cboTrait = new ComboBox
            {
                Location = new Point(12, 124),
                Size = new Size(172, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            gTraits.Controls.Add(_cboTrait);

            _btnToggleTrait = Btn("添加 / 移除", 192, 123, 102, 28, false, false);
            _btnToggleTrait.Click += (s, e) => ToggleSelectedTrait();
            gTraits.Controls.Add(_btnToggleTrait);

            gTraits.Controls.Add(new Label
            {
                Text = "压力反应",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(12, 169),
                Size = new Size(68, 22)
            });
            _cboStress = new ComboBox
            {
                Location = new Point(86, 166),
                Size = new Size(208, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboStress.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUi) return;
                SimpleChoice sc = _cboStress.SelectedItem as SimpleChoice;
                _editing.StressTrait = sc != null ? sc.Value : "";
                RefreshPreview();
            };
            gTraits.Controls.Add(_cboStress);

            gTraits.Controls.Add(new Label
            {
                Text = "愉悦反应",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(12, 209),
                Size = new Size(68, 22)
            });
            _cboJoy = new ComboBox
            {
                Location = new Point(86, 206),
                Size = new Size(208, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboJoy.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUi) return;
                SimpleChoice sc = _cboJoy.SelectedItem as SimpleChoice;
                _editing.JoyTrait = sc != null ? sc.Value : "";
                RefreshPreview();
            };
            gTraits.Controls.Add(_cboJoy);
            gRight.Controls.Add(gTraits);

            _lblPreview = new Label
            {
                Text = "预览掷骰结果：就绪",
                ForeColor = C(ACC),
                BackColor = C(BG),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                Location = new Point(12, 438),
                Size = new Size(640, 26),
                AutoEllipsis = true
            };
            gRight.Controls.Add(_lblPreview);
            Controls.Add(gRight);

            // ---------- 底部应用操作栏 ----------
            UiCard gBot = new UiCard
            {
                Text = "",
                Location = new Point(16, 574),
                Size = new Size(908, 56),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            gBot.Controls.Add(new Label
            {
                Text = "已有小人",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(12, 16),
                Size = new Size(68, 22)
            });
            _cboLiveDupe = new ComboBox
            {
                Location = new Point(84, 14),
                Size = new Size(176, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            gBot.Controls.Add(_cboLiveDupe);

            _btnApplyLive = Btn("应用到已有小人…", 268, 12, 148, 32, false, false);
            _btnApplyLive.Click += (s, e) => ApplyToLiveDupe();
            gBot.Controls.Add(_btnApplyLive);

            _cboSlot = new ComboBox
            {
                Location = new Point(434, 14),
                Size = new Size(118, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboSlot.Items.Add(new SimpleChoice { Value = "-1", Label = "首个小人槽" });
            _cboSlot.Items.Add(new SimpleChoice { Value = "0", Label = "打印舱槽位 1" });
            _cboSlot.Items.Add(new SimpleChoice { Value = "1", Label = "打印舱槽位 2" });
            _cboSlot.Items.Add(new SimpleChoice { Value = "2", Label = "打印舱槽位 3" });
            _cboSlot.SelectedIndex = 0;
            gBot.Controls.Add(_cboSlot);

            _btnApplyPod = Btn("应用到候选槽", 560, 12, 152, 32, true, false);
            _btnApplyPod.Click += (s, e) => ApplyToPodSlot();
            gBot.Controls.Add(_btnApplyPod);

            _btnRoll = Btn("重骰样例", 720, 12, 92, 32, false, false);
            _btnRoll.Click += (s, e) => RefreshPreview();
            gBot.Controls.Add(_btnRoll);

            UiButton btnClose = Btn("关闭", 820, 12, 76, 32, false, false);
            btnClose.Click += (s, e) => Close();
            gBot.Controls.Add(btnClose);
            Controls.Add(gBot);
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
                _lstProfiles.ItemHeight = (int)Math.Round(24 * scale);
                _lstTraits.ItemHeight = (int)Math.Round(22 * scale);
            }
            ReloadProfileList();
            SyncModeControls();
            LoadGameCatalogsAsync();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_initialCatalogLoaded && !_busy && !_refreshingLiveDupes && _service != null)
            {
                uint elapsed = unchecked((uint)(Environment.TickCount - _lastLiveRefreshTick));
                if (elapsed >= 1500u)
                    RefreshLiveDupesAsync();
            }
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

        void LoadGameCatalogsAsync()
        {
            if (_service == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                ImmigrantScreenState st;
                _service.QueryState(out st, out err);
                List<SkillGroupDto> sgs = _service.GetSkillGroups(out err);
                List<TraitCatalogDto> trs = _service.GetTraitCatalog(out err);
                Dictionary<string, TraitRuleDto> rules = _service.GetTraitRules(out err);
                List<LiveDupeSummary> dupes = _service.GetLiveDupes(out err);

                PostUi(delegate
                {
                    _connectedInSave = (st != null);
                    _dlc3Active = st != null ? st.Dlc3Active : true;
                    PopulateCatalogCombos(sgs, trs, rules, dupes);
                    LoadEditorFromProfile(_editing);
                    if (_btnApplyPod != null && !_btnApplyPod.IsDisposed)
                        _btnApplyPod.Enabled = !_busy && _connectedInSave;
                    if (_lblTopHint != null && !_lblTopHint.IsDisposed)
                    {
                        _lblTopHint.Text = _connectedInSave
                            ? "默认为手动套用；勾选「打开打印舱时自动套用」并选定默认方案后，每批打印舱打开时会自动写入第 1 个小人槽（仅一次）。"
                            : "离线/主菜单编辑模式：可自由新建、编辑与保存方案，进入存档并打开打印舱后即可自动或手动套用。";
                    }
                    _initialCatalogLoaded = true;
                    _lastLiveRefreshTick = Environment.TickCount;
                });
            });
        }

        void RefreshLiveDupesAsync()
        {
            if (_service == null || _refreshingLiveDupes) return;
            _refreshingLiveDupes = true;
            _lastLiveRefreshTick = Environment.TickCount;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<LiveDupeSummary> dupes = null;
                try
                {
                    string err;
                    dupes = _service.GetLiveDupes(out err);
                }
                catch { }
                PostUi(delegate
                {
                    try
                    {
                        if (dupes != null) UpdateLiveDupeCombo(dupes);
                    }
                    finally
                    {
                        _refreshingLiveDupes = false;
                    }
                });
            });
        }

        void UpdateLiveDupeCombo(List<LiveDupeSummary> dupes)
        {
            if (_cboLiveDupe == null || _cboLiveDupe.IsDisposed) return;
            LiveDupeSummary prev = _cboLiveDupe.SelectedItem as LiveDupeSummary;
            int prevId = prev != null ? prev.InstId : 0;

            _cboLiveDupe.BeginUpdate();
            try
            {
                _cboLiveDupe.Items.Clear();
                int selIdx = -1;
                if (dupes != null)
                {
                    for (int i = 0; i < dupes.Count; i++)
                    {
                        LiveDupeSummary d = dupes[i];
                        if (d == null) continue;
                        _cboLiveDupe.Items.Add(d);
                        if (prevId != 0 && d.InstId == prevId)
                            selIdx = _cboLiveDupe.Items.Count - 1;
                    }
                }
                if (selIdx < 0 && _cboLiveDupe.Items.Count > 0) selIdx = 0;
                if (selIdx >= 0) _cboLiveDupe.SelectedIndex = selIdx;
            }
            finally
            {
                _cboLiveDupe.EndUpdate();
            }
            if (_btnApplyLive != null && !_btnApplyLive.IsDisposed)
                _btnApplyLive.Enabled = !_busy && _cboLiveDupe.Items.Count > 0;
        }

        void PopulateCatalogCombos(
            List<SkillGroupDto> sgs,
            List<TraitCatalogDto> trs,
            Dictionary<string, TraitRuleDto> rules,
            List<LiveDupeSummary> dupes)
        {
            _suppressUi = true;
            try
            {
                _skillGroups.Clear();
                _sgNameMap.Clear();
                _cboApt.Items.Clear();
                if (sgs != null)
                {
                    foreach (SkillGroupDto sg in sgs)
                    {
                        _sgNameMap[sg.Id] = string.IsNullOrEmpty(sg.Name) ? sg.Id : sg.Name;
                        if (!sg.AllowAsAptitude) continue;
                        _skillGroups.Add(sg);
                        _cboApt.Items.Add(new SimpleChoice { Value = sg.Id, Label = _sgNameMap[sg.Id] });
                    }
                }
                if (_cboApt.Items.Count > 0) _cboApt.SelectedIndex = 0;

                _traitCatalog.Clear();
                _traitMap.Clear();
                _traitNameMap.Clear();
                _cboTrait.Items.Clear();
                _cboStress.Items.Clear();
                _cboJoy.Items.Clear();
                _cboStress.Items.Add(new SimpleChoice { Value = "", Label = "保持系统默认随机" });
                _cboJoy.Items.Add(new SimpleChoice { Value = "", Label = "保持系统默认随机" });

                if (trs != null)
                {
                    trs.Sort((a, b) =>
                    {
                        int p = b.Positive.CompareTo(a.Positive);
                        return p != 0 ? p : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
                    });
                    foreach (TraitCatalogDto t in trs)
                    {
                        _traitCatalog.Add(t);
                        _traitMap[t.Id] = t;
                        _traitNameMap[t.Id] = string.IsNullOrEmpty(t.Name) ? t.Id : t.Name;

                        if (string.Equals(t.Category, "压力反应", StringComparison.Ordinal))
                            _cboStress.Items.Add(new SimpleChoice { Value = t.Id, Label = _traitNameMap[t.Id] });
                        else if (string.Equals(t.Category, "愉悦反应", StringComparison.Ordinal))
                            _cboJoy.Items.Add(new SimpleChoice { Value = t.Id, Label = _traitNameMap[t.Id] });
                        else
                            _cboTrait.Items.Add(new SimpleChoice { Value = t.Id, Label = t.ToString() });
                    }
                }
                if (_cboTrait.Items.Count > 0) _cboTrait.SelectedIndex = 0;
                _cboStress.SelectedIndex = 0;
                _cboJoy.SelectedIndex = 0;

                if (rules != null) _traitRules = rules;

                UpdateLiveDupeCombo(dupes);
            }
            finally
            {
                _suppressUi = false;
            }
        }

        void ReloadProfileList(string selectName = null)
        {
            List<DupeProfile> list = DupeProfileStore.GetAll();
            string defName = DupeProfileStore.DefaultProfileName;
            string keep = selectName ?? (_editing != null ? _editing.Name : null);

            _suppressUi = true;
            try
            {
                _lstProfiles.BeginUpdate();
                _lstProfiles.SelectedIndex = -1;
                _lstProfiles.Items.Clear();
                int selIdx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    _lstProfiles.Items.Add(list[i]);
                    if (keep != null && string.Equals(list[i].Name, keep, StringComparison.OrdinalIgnoreCase))
                        selIdx = i;
                }
                if (selIdx < 0 && _lstProfiles.Items.Count > 0) selIdx = 0;
                if (selIdx >= 0) _lstProfiles.SelectedIndex = selIdx;
                _lstProfiles.EndUpdate();

                _cboDefault.Items.Clear();
                _cboDefault.Items.Add(new SimpleChoice { Value = "", Label = "未指定默认方案" });
                int defIdx = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    _cboDefault.Items.Add(new SimpleChoice { Value = list[i].Name, Label = list[i].Name });
                    if (!string.IsNullOrEmpty(defName) && string.Equals(list[i].Name, defName, StringComparison.OrdinalIgnoreCase))
                        defIdx = i + 1;
                }
                _cboDefault.SelectedIndex = defIdx;
            }
            catch
            {
                try { _lstProfiles.EndUpdate(); } catch { }
            }
            finally
            {
                _suppressUi = false;
            }

            if (_lstProfiles.SelectedItem is DupeProfile)
                LoadEditorFromProfile((DupeProfile)_lstProfiles.SelectedItem);
        }

        void SyncModeControls()
        {
            _suppressUi = true;
            try
            {
                bool auto = DupeProfileStore.ApplyMode == DupeProfileApplyMode.Auto;
                _chkAutoApply.Checked = auto;
                string defName = DupeProfileStore.DefaultProfileName;
                if (auto && !string.IsNullOrEmpty(defName))
                {
                    _badgeMode.Text = "自动：" + defName;
                    _badgeMode.ForeColor = C(ACC);
                    _badgeMode.BackColor = C(ACC_BG);
                    _badgeMode.BorderColor = C(ACC_BD);
                }
                else if (auto)
                {
                    _badgeMode.Text = "自动（未选方案）";
                    _badgeMode.ForeColor = C(WARN);
                    _badgeMode.BackColor = C(0x362D16);
                    _badgeMode.BorderColor = C(0x7A5F22);
                }
                else
                {
                    _badgeMode.Text = "当前：手动套用";
                    _badgeMode.ForeColor = C(SUB);
                    _badgeMode.BackColor = C(INPUT);
                    _badgeMode.BorderColor = C(BORDER);
                }
                _btnDisableAuto.Enabled = auto;
            }
            finally
            {
                _suppressUi = false;
            }
        }

        void OnDefaultChoiceChanged()
        {
            if (_suppressUi) return;
            SimpleChoice sc = _cboDefault.SelectedItem as SimpleChoice;
            DupeProfileStore.DefaultProfileName = sc != null ? sc.Value : "";
            SyncModeControls();
            _lstProfiles.Invalidate();
        }

        void OnAutoToggleChanged()
        {
            if (_suppressUi) return;
            if (_chkAutoApply.Checked && string.IsNullOrEmpty(DupeProfileStore.DefaultProfileName))
            {
                if (_editing != null && !string.IsNullOrEmpty(_editing.Name) && DupeProfileStore.GetByName(_editing.Name) != null)
                {
                    DupeProfileStore.DefaultProfileName = _editing.Name;
                    ReloadProfileList(_editing.Name);
                }
            }
            DupeProfileStore.ApplyMode = _chkAutoApply.Checked ? DupeProfileApplyMode.Auto : DupeProfileApplyMode.Manual;
            SyncModeControls();
            _lstProfiles.Invalidate();
            if (_log != null)
                _log("[工坊] 打印舱方案已切换为" + (_chkAutoApply.Checked ? "自动套用模式" : "手动套用模式"));
        }

        void DisableAutoMode()
        {
            DupeProfileStore.ApplyMode = DupeProfileApplyMode.Manual;
            SyncModeControls();
            _lstProfiles.Invalidate();
            if (_log != null) _log("[工坊] 已停用自动套用并恢复游戏默认随机");
        }

        void OnProfileSelected()
        {
            if (_suppressUi) return;
            DupeProfile p = _lstProfiles.SelectedItem as DupeProfile;
            if (p != null) LoadEditorFromProfile(p);
        }

        void LoadEditorFromProfile(DupeProfile source)
        {
            if (source == null) return;
            _editing = source.Clone();
            _editingOriginalName = source.Name;

            _suppressUi = true;
            try
            {
                _txtName.Text = _editing.Name;
                _cboModel.SelectedIndex = string.Equals(_editing.Model, "bionic", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                _chkRange.Checked = _editing.UseRandomRange;

                int nAttr = DupeProfileStore.AttrDefs.GetLength(0);
                for (int i = 0; i < nAttr; i++)
                {
                    string aid = DupeProfileStore.AttrDefs[i, 0];
                    int mn, mx;
                    _editing.AttrMin.TryGetValue(aid, out mn);
                    if (!_editing.AttrMax.TryGetValue(aid, out mx)) mx = mn;
                    _minNums[aid].Value = Math.Max(0, Math.Min(99, mn));
                    _maxNums[aid].Value = Math.Max(0, Math.Min(99, mx));
                }
                SyncRangeInputsEnabled();
                RefreshAptChips();
                RefreshTraitListBox();
                SelectComboByValue(_cboStress, _editing.StressTrait);
                SelectComboByValue(_cboJoy, _editing.JoyTrait);
            }
            finally
            {
                _suppressUi = false;
            }
            RefreshPreview();
        }

        static void SelectComboByValue(ComboBox cbo, string val)
        {
            if (cbo == null || cbo.Items.Count == 0) return;
            int idx = 0;
            if (!string.IsNullOrEmpty(val))
            {
                for (int i = 0; i < cbo.Items.Count; i++)
                {
                    SimpleChoice sc = cbo.Items[i] as SimpleChoice;
                    if (sc != null && string.Equals(sc.Value, val, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
            }
            cbo.SelectedIndex = idx;
        }

        void SyncRangeInputsEnabled()
        {
            bool range = _chkRange.Checked;
            foreach (KeyValuePair<string, NumericUpDown> kv in _maxNums)
            {
                kv.Value.Enabled = range;
                if (!range && _minNums.ContainsKey(kv.Key))
                    kv.Value.Value = _minNums[kv.Key].Value;
            }
        }

        void OnAttrNumericChanged(string aid)
        {
            if (_suppressUi) return;
            int mn = (int)_minNums[aid].Value;
            int mx = _chkRange.Checked ? (int)_maxNums[aid].Value : mn;
            _editing.AttrMin[aid] = mn;
            _editing.AttrMax[aid] = mx;
            RefreshPreview();
        }

        void ApplyAttrPreset(int mn, int mx)
        {
            _suppressUi = true;
            try
            {
                bool useRange = mn != mx;
                _chkRange.Checked = useRange;
                _editing.UseRandomRange = useRange;
                int n = DupeProfileStore.AttrDefs.GetLength(0);
                for (int i = 0; i < n; i++)
                {
                    string aid = DupeProfileStore.AttrDefs[i, 0];
                    _editing.AttrMin[aid] = mn;
                    _editing.AttrMax[aid] = mx;
                    _minNums[aid].Value = mn;
                    _maxNums[aid].Value = mx;
                }
                SyncRangeInputsEnabled();
            }
            finally
            {
                _suppressUi = false;
            }
            RefreshPreview();
        }

        void RefreshAptChips()
        {
            if (_editing.Aptitudes.Count == 0)
            {
                _lblAptChips.Text = "未选兴趣（由系统随机）";
                _lblAptChips.ForeColor = C(SUB);
                return;
            }
            List<string> labels = new List<string>();
            foreach (string id in _editing.Aptitudes)
            {
                string nm;
                labels.Add("★" + (_sgNameMap.TryGetValue(id, out nm) ? nm : id));
            }
            _lblAptChips.Text = string.Join(" · ", labels.ToArray());
            _lblAptChips.ForeColor = C(ACC);
        }

        void AddSelectedAptitude()
        {
            SimpleChoice sc = _cboApt.SelectedItem as SimpleChoice;
            if (sc == null || string.IsNullOrEmpty(sc.Value)) return;
            if (_editing.Aptitudes.Contains(sc.Value)) return;
            if (_editing.Aptitudes.Count >= 3)
            {
                _lblPreview.Text = "技能偏好最多选择 3 项，请先点「清空」后再重新挑选。";
                _lblPreview.ForeColor = C(WARN);
                return;
            }
            _editing.Aptitudes.Add(sc.Value);
            RefreshAptChips();
            RefreshPreview();
        }

        void ClearAptitudes()
        {
            _editing.Aptitudes.Clear();
            RefreshAptChips();
            RefreshPreview();
        }

        void RefreshTraitListBox()
        {
            try
            {
                _lstTraits.BeginUpdate();
                _lstTraits.SelectedIndex = -1;
                _lstTraits.Items.Clear();
                foreach (string tid in _editing.Traits)
                {
                    TraitCatalogDto cat;
                    if (_traitMap.TryGetValue(tid, out cat))
                        _lstTraits.Items.Add(cat);
                    else
                        _lstTraits.Items.Add(new TraitCatalogDto { Id = tid, Name = tid, Positive = true });
                }
                _lstTraits.EndUpdate();
            }
            catch
            {
                try { _lstTraits.EndUpdate(); } catch { }
            }
        }

        void ToggleSelectedTrait()
        {
            TraitCatalogDto selExisting = _lstTraits.SelectedItem as TraitCatalogDto;
            SimpleChoice comboChoice = _cboTrait.SelectedItem as SimpleChoice;
            string tid = selExisting != null ? selExisting.Id : (comboChoice != null ? comboChoice.Value : "");
            if (string.IsNullOrEmpty(tid)) return;

            int idx = _editing.Traits.FindIndex(x => string.Equals(x, tid, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) _editing.Traits.RemoveAt(idx);
            else _editing.Traits.Add(tid);

            RefreshTraitListBox();
            RefreshPreview();
        }

        void CreateNewProfile()
        {
            string name = NextUniqueName("自定义方案");
            DupeProfile p = new DupeProfile { Name = name, Model = "standard", UseRandomRange = false };
            DupeProfileStore.SaveOrUpdate(p);
            ReloadProfileList(name);
            SyncModeControls();
        }

        void DuplicateCurrentProfile()
        {
            DupeProfile copy = _editing.Clone();
            copy.IsBuiltIn = false;
            copy.Name = NextUniqueName((string.IsNullOrEmpty(copy.Name) ? "方案" : copy.Name) + " 副本");
            DupeProfileStore.SaveOrUpdate(copy);
            ReloadProfileList(copy.Name);
            SyncModeControls();
        }

        static string NextUniqueName(string prefix)
        {
            if (DupeProfileStore.GetByName(prefix) == null) return prefix;
            for (int i = 2; i < 999; i++)
            {
                string cand = prefix + " " + i;
                if (DupeProfileStore.GetByName(cand) == null) return cand;
            }
            return prefix + " " + Environment.TickCount;
        }

        void SaveCurrentProfile()
        {
            string name = (_txtName.Text ?? "").Trim();
            if (name.Length == 0)
            {
                _lblPreview.Text = "方案名不能为空，请输入名称后再保存。";
                _lblPreview.ForeColor = C(ERR);
                return;
            }
            _editing.Name = name;
            _editing.IsBuiltIn = false;
            DupeProfileStore.SaveOrUpdate(_editing, _editingOriginalName);
            _editingOriginalName = name;
            ReloadProfileList(name);
            SyncModeControls();
            _lblPreview.Text = "已保存方案「" + name + "」到配置，同时更新本次预览样例。";
            _lblPreview.ForeColor = C(ACC);
            if (_log != null) _log("[工坊] 已保存打印舱方案「" + name + "」");
        }

        void DeleteCurrentProfile()
        {
            string name = _editingOriginalName ?? _editing.Name;
            if (string.IsNullOrEmpty(name)) return;
            if (!ConfirmDialog.Show(this,
                "删除打印舱方案",
                "即将从方案列表中删除「" + name + "」。",
                "删除后将无法恢复该模板（若它是当前默认方案也会自动取消绑定）。",
                "删除"))
                return;
            DupeProfileStore.Delete(name);
            ReloadProfileList();
            SyncModeControls();
            if (_log != null) _log("[工坊] 已删除打印舱方案「" + name + "」");
        }

        void RefreshPreview()
        {
            List<string> issues = DupeProfileStore.ValidateProfile(_editing, _dlc3Active, _traitRules, _traitNameMap, _sgNameMap);
            if (issues.Count > 0)
            {
                _lblPreview.Text = "校验提示：" + issues[0];
                _lblPreview.ForeColor = C(ERR);
                _tip.SetToolTip(_lblPreview, string.Join("\r\n", issues.ToArray()));
                return;
            }

            Dictionary<string, int> rolled = DupeProfileStore.RollAttributes(_editing, _rng);
            List<string> nonzero = new List<string>();
            int n = DupeProfileStore.AttrDefs.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                string aid = DupeProfileStore.AttrDefs[i, 0];
                int val;
                if (rolled.TryGetValue(aid, out val) && val > 0)
                    nonzero.Add(DupeProfileStore.AttrDefs[i, 1] + " " + val);
            }
            string full = string.Format("掷骰样例（{0}）：属性[{1}] · 特质 {2} 项",
                DupeProfileStore.ModelDisplay(_editing.Model),
                nonzero.Count > 0 ? string.Join("/", nonzero.ToArray()) : "全 0",
                _editing.Traits.Count);
            _lblPreview.Text = full;
            _lblPreview.ForeColor = C(ACC);
            _tip.SetToolTip(_lblPreview, full);
        }

        void ApplyToPodSlot()
        {
            if (_busy || _service == null) return;
            List<string> issues = DupeProfileStore.ValidateProfile(_editing, _dlc3Active, _traitRules, _traitNameMap, _sgNameMap);
            if (issues.Count > 0)
            {
                _lblPreview.Text = "校验未通过：" + issues[0];
                _lblPreview.ForeColor = C(ERR);
                return;
            }

            SimpleChoice slotSc = _cboSlot.SelectedItem as SimpleChoice;
            int slotIdx = -1;
            if (slotSc != null) int.TryParse(slotSc.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out slotIdx);
            Dictionary<string, int> rolled = DupeProfileStore.RollAttributes(_editing, _rng);
            DupeProfile snap = _editing.Clone();

            SetBusy(true, "正在写入打印舱候选槽…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string summary, err;
                bool ok = _service.ApplyProfileToSlot(slotIdx, true, snap, rolled, out summary, out err);
                PostUi(delegate
                {
                    SetBusy(false, null);
                    if (ok)
                    {
                        _lblPreview.Text = "已写入游戏打印舱：" + summary;
                        _lblPreview.ForeColor = C(ACC);
                        if (_log != null) _log("[完成] 打印舱方案「" + snap.Name + "」已写入候选槽（" + summary + "）");
                    }
                    else
                    {
                        _lblPreview.Text = "写入失败：" + err;
                        _lblPreview.ForeColor = C(ERR);
                        if (_log != null) _log("[失败] 套用打印舱方案：" + err);
                    }
                });
            });
        }

        void ApplyToLiveDupe()
        {
            if (_busy || _service == null) return;
            LiveDupeSummary target = _cboLiveDupe.SelectedItem as LiveDupeSummary;
            if (target == null) return;

            bool profBio = string.Equals(_editing.Model, "bionic", StringComparison.OrdinalIgnoreCase);
            if (profBio != target.IsBionic)
            {
                _lblPreview.Text = "型号不匹配：「" + target.Name + "」是" + (target.IsBionic ? "仿生复制人" : "普通复制人") + "，请切换到对应型号方案。";
                _lblPreview.ForeColor = C(ERR);
                return;
            }

            List<string> issues = DupeProfileStore.ValidateProfile(_editing, _dlc3Active, _traitRules, _traitNameMap, _sgNameMap);
            if (issues.Count > 0)
            {
                _lblPreview.Text = "校验未通过：" + issues[0];
                _lblPreview.ForeColor = C(ERR);
                return;
            }

            string profName = string.IsNullOrEmpty(_editing.Name) ? "当前方案" : _editing.Name;
            if (!ConfirmDialog.Show(this,
                "套用方案到已有小人",
                "即将把方案「" + profName + "」的属性等级、兴趣、特质与反应覆盖到基地小人：\n\n• 目标小人：" + target.ToString(),
                "覆盖后将替换该小人当前的属性等级与可替换特质（建议重要存档先建快照）。",
                "确认覆盖"))
                return;

            Dictionary<string, int> rolled = DupeProfileStore.RollAttributes(_editing, _rng);
            DupeProfile snap = _editing.Clone();
            int instId = target.InstId;

            SetBusy(true, "正在写入已有小人…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string summary, err;
                bool ok = _service.ApplyProfileToLive(instId, snap, rolled, out summary, out err);
                PostUi(delegate
                {
                    SetBusy(false, null);
                    if (ok)
                    {
                        _lblPreview.Text = "已成功覆盖小人：" + summary;
                        _lblPreview.ForeColor = C(ACC);
                        if (_log != null) _log("[完成] 已将方案「" + snap.Name + "」套用到基地小人「" + target.Name + "」");
                    }
                    else
                    {
                        _lblPreview.Text = "覆盖失败：" + err;
                        _lblPreview.ForeColor = C(ERR);
                        if (_log != null) _log("[失败] 套用到已有小人：" + err);
                    }
                });
            });
        }

        void SetBusy(bool busy, string msg)
        {
            _busy = busy;
            _btnApplyPod.Enabled = !busy && _connectedInSave;
            _btnApplyLive.Enabled = !busy && _cboLiveDupe.Items.Count > 0;
            _btnRoll.Enabled = !busy;
            if (busy && !string.IsNullOrEmpty(msg))
            {
                _lblPreview.Text = msg;
                _lblPreview.ForeColor = C(WARN);
            }
        }

        void DrawProfileListItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstProfiles.Items.Count) return;
            DupeProfile p = _lstProfiles.Items[e.Index] as DupeProfile;
            if (p == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            bool isDef = string.Equals(p.Name, DupeProfileStore.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
            bool isAuto = DupeProfileStore.ApplyMode == DupeProfileApplyMode.Auto;
            string prefix = isDef ? (isAuto ? "★[自动] " : "★ ") : "  ";
            string suffix = p.Model == "bionic" ? " [仿生]" : "";
            Color fg = isDef ? C(ACC) : (p.Model == "bionic" ? C(0x6BB4FF) : C(TXT));
            TextRenderer.DrawText(e.Graphics, prefix + p.Name + suffix, _fontReg,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        void DrawTraitListItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstTraits.Items.Count) return;
            TraitCatalogDto tr = _lstTraits.Items[e.Index] as TraitCatalogDto;
            if (tr == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(INPUT)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = tr.Positive ? C(ACC) : C(ERR);
            TextRenderer.DrawText(e.Graphics, tr.ToString(), _fontSmall,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}
