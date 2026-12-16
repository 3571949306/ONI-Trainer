using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-①：高效补给（补货阈值合并 + 滞回防抖低库存加权 + 重复空闲任务归并）
    internal sealed class EfficientSupplyForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59, ACC_DARK = 0x0E231C;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B, ERR_BG = 0x3A1B20;

        readonly LogisticsService _service;
        readonly Action<string> _log;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontCardTitle = new Font("Microsoft YaHei UI", 9.75F, FontStyle.Bold);

        UiBadge _badgeStatus, _statTuned, _statBoosted, _statMerged;
        UiButton _btnApply, _btnDisable, _btnClose, _btnRefreshBlds, _btnAddExcl, _btnRemoveExcl, _btnClearExcl;
        UiButton _btnRefreshStatus, _btnClearLog;
        NumericUpDown _numRefillPct, _numLowPct, _numHystPct, _numBoost;
        UiCheck _chkMergeDup;
        ComboBox _cboExclPick;
        ListBox _lstExcluded, _lstEvents;
        Label _lblHystPreview;
        TextBox _txtEventDetail;

        EfficientSupplyConfig _cfg;
        readonly Dictionary<string, string> _displayByPrefab = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool _suppressUi;
        bool _busy;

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

            Text = "高效补给 · 合并补货与滞回防抖（工坊功能）";
            ClientSize = new Size(880, 580);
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
            // ---------- 顶部状态与动作栏 ----------
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 10),
                Size = new Size(848, 58),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeStatus = new UiBadge
            {
                Text = "未开启 · 设备按游戏原补货阈值",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(12, 15),
                Size = new Size(320, 28)
            };
            gTop.Controls.Add(_badgeStatus);

            _btnApply = Btn("保存并应用", 468, 13, 124, 32, true, false);
            _btnApply.Click += (s, e) => ApplyAndSave(true);
            gTop.Controls.Add(_btnApply);

            _btnDisable = Btn("停用并恢复原值", 602, 13, 148, 32, false, true);
            _btnDisable.Click += (s, e) => ApplyAndSave(false);
            gTop.Controls.Add(_btnDisable);

            _btnClose = Btn("关闭", 760, 13, 76, 32, false, false);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);
            Controls.Add(gTop);

            // ---------- 左侧参数与排除列表 ----------
            UiCard gLeft = new UiCard
            {
                Text = "补给合并与滞回防抖参数",
                Location = new Point(16, 76),
                Size = new Size(436, 464),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            AddParamRow(gLeft, 30, "单次补货触发阈值 (%)", 5, 80, out _numRefillPct, "越小越少高频零碎搬运");
            AddParamRow(gLeft, 66, "低库存优先阈值 (%)", 5, 50, out _numLowPct, "低于此值视为急缺");
            AddParamRow(gLeft, 102, "滞回防抖回差 (%)", 5, 30, out _numHystPct, "防止临界点反复跳变");

            _numRefillPct.ValueChanged += (s, e) => OnParamChanged();
            _numLowPct.ValueChanged += (s, e) => OnParamChanged();
            _numHystPct.ValueChanged += (s, e) => OnParamChanged();

            _lblHystPreview = new Label
            {
                Text = "滞回区间：余量 ≤ 15% 提权，回升至 ≥ 25% 才撤回",
                ForeColor = C(ACC),
                BackColor = C(BG),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                Location = new Point(14, 136),
                Size = new Size(408, 26),
                AutoEllipsis = true
            };
            gLeft.Controls.Add(_lblHystPreview);

            AddParamRow(gLeft, 172, "低库存优先级加权", 5, 50, out _numBoost, "权重增量 (+5~+50)");
            _numBoost.ValueChanged += (s, e) => OnParamChanged();

            _chkMergeDup = new UiCheck
            {
                Text = "合并同设备重复空闲搬运（保留最大量，5 秒防抖）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(14, 208),
                Size = new Size(408, 24)
            };
            _chkMergeDup.CheckedChanged += (s, e) => { if (!_suppressUi) _cfg.MergeDuplicateIdle = _chkMergeDup.Checked; };
            gLeft.Controls.Add(_chkMergeDup);

            gLeft.Controls.Add(new Label
            {
                Text = "排除优化的建筑（跳过以下建筑，保留其游戏原补货节奏）",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(14, 242),
                Size = new Size(408, 20),
                AutoEllipsis = true
            });

            _cboExclPick = new ComboBox
            {
                Location = new Point(14, 268),
                Size = new Size(224, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            gLeft.Controls.Add(_cboExclPick);

            _btnRefreshBlds = Btn("刷新建筑", 246, 267, 84, 28, false, false);
            _btnRefreshBlds.Click += (s, e) => RefreshAsync(true);
            gLeft.Controls.Add(_btnRefreshBlds);

            _btnAddExcl = Btn("加入排除", 338, 267, 84, 28, false, false);
            _btnAddExcl.Click += (s, e) => AddSelectedExcluded();
            gLeft.Controls.Add(_btnAddExcl);

            _lstExcluded = new ListBox
            {
                Location = new Point(14, 302),
                Size = new Size(408, 112),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = _fontSmall
            };
            gLeft.Controls.Add(_lstExcluded);

            _btnRemoveExcl = Btn("移除选中排除", 14, 422, 128, 30, false, false);
            _btnRemoveExcl.Click += (s, e) => RemoveSelectedExcluded();
            gLeft.Controls.Add(_btnRemoveExcl);

            _btnClearExcl = Btn("清空排除列表", 152, 422, 120, 30, false, false);
            _btnClearExcl.Click += (s, e) => { _cfg.ExcludedPrefabs.Clear(); RefreshExcludedList(); };
            gLeft.Controls.Add(_btnClearExcl);
            Controls.Add(gLeft);

            // ---------- 右侧运行状态与优化日志 ----------
            UiCard gRight = new UiCard
            {
                Text = "实时状态与优化记录",
                Location = new Point(462, 76),
                Size = new Size(402, 464),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _statTuned = StatBadge(12, 28, 122, "已优化 0 台");
            _statBoosted = StatBadge(140, 28, 122, "急缺提权 0 项");
            _statMerged = StatBadge(268, 28, 122, "合并重复 0 次");
            gRight.Controls.Add(_statTuned);
            gRight.Controls.Add(_statBoosted);
            gRight.Controls.Add(_statMerged);

            _lstEvents = new ListBox
            {
                Location = new Point(12, 62),
                Size = new Size(378, 300),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 24,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstEvents.DrawItem += DrawEventItem;
            _lstEvents.SelectedIndexChanged += (s, e) =>
            {
                LogisticsEventDto ev = _lstEvents.SelectedItem as LogisticsEventDto;
                _txtEventDetail.Text = ev != null ? ev.ToString() : "点选上方任意事件可在此查看完整详情。";
            };
            gRight.Controls.Add(_lstEvents);

            _txtEventDetail = new TextBox
            {
                Location = new Point(12, 368),
                Size = new Size(378, 46),
                Multiline = true,
                ReadOnly = true,
                BackColor = C(BG),
                ForeColor = C(0xC9D2DF),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                Text = "首次优化前自动保存原设备参数；点「刷新运行状态」可查看最新记录。"
            };
            gRight.Controls.Add(_txtEventDetail);

            _btnRefreshStatus = Btn("刷新运行状态", 12, 422, 124, 30, false, false);
            _btnRefreshStatus.Click += (s, e) => RefreshAsync(false);
            gRight.Controls.Add(_btnRefreshStatus);

            _btnClearLog = Btn("清空记录", 144, 422, 104, 30, false, false);
            _btnClearLog.Click += (s, e) => ClearEvents();
            gRight.Controls.Add(_btnClearLog);
            Controls.Add(gRight);

            Controls.Add(new Label
            {
                Text = "首次优化前自动备份每台设备原补货阈值；关闭开关、换档或退出修改器时完整还原，不污染存档。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 548),
                Size = new Size(848, 22),
                AutoEllipsis = true
            });
        }

        void AddParamRow(UiCard card, int y, string title, int min, int max, out NumericUpDown num, string note)
        {
            card.Controls.Add(new Label
            {
                Text = title,
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(14, y + 3),
                Size = new Size(176, 22),
                AutoEllipsis = true
            });
            num = new NumericUpDown
            {
                Location = new Point(196, y),
                Size = new Size(76, 26),
                Minimum = min,
                Maximum = max,
                Value = min,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                Font = _fontReg
            };
            card.Controls.Add(num);
            card.Controls.Add(new Label
            {
                Text = note,
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(280, y + 4),
                Size = new Size(146, 20),
                AutoEllipsis = true
            });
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
                _lstEvents.ItemHeight = (int)Math.Round(24 * scale);
            RefreshAsync(true);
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

        void LoadUiFromConfig()
        {
            _suppressUi = true;
            try
            {
                _numRefillPct.Value = ClampInt(_cfg.RefillThresholdPct, 5, 80);
                _numLowPct.Value = ClampInt(_cfg.LowStockThresholdPct, 5, 50);
                _numHystPct.Value = ClampInt(_cfg.HysteresisGapPct, 5, 30);
                _numBoost.Value = ClampInt(_cfg.PriorityBoost, 5, 50);
                _chkMergeDup.Checked = _cfg.MergeDuplicateIdle;
            }
            finally
            {
                _suppressUi = false;
            }
            PopulateBuildingCombo(null);
            RefreshExcludedList();
            UpdateHystPreview();
        }

        static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        void OnParamChanged()
        {
            if (_suppressUi) return;
            _cfg.RefillThresholdPct = (int)_numRefillPct.Value;
            _cfg.LowStockThresholdPct = (int)_numLowPct.Value;
            _cfg.HysteresisGapPct = (int)_numHystPct.Value;
            _cfg.PriorityBoost = (int)_numBoost.Value;
            UpdateHystPreview();
        }

        void UpdateHystPreview()
        {
            int low = (int)_numLowPct.Value;
            int exit = low + (int)_numHystPct.Value;
            _lblHystPreview.Text = string.Format(CultureInfo.InvariantCulture,
                "滞回区间：余量 ≤ {0}% 触发提权，回升至 ≥ {1}% 才撤回", low, exit);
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
            if (st.Enabled)
            {
                _badgeStatus.Text = string.Format(CultureInfo.InvariantCulture,
                    "运行中 · 优化 {0} 台 · 低库存 {1} 项", st.TunedMachines, st.BoostedChores);
                _badgeStatus.ForeColor = C(ACC);
                _badgeStatus.BackColor = C(ACC_BG);
                _badgeStatus.BorderColor = C(ACC_BD);
            }
            else
            {
                _badgeStatus.Text = "未开启 · 设备按游戏原补货阈值";
                _badgeStatus.ForeColor = C(SUB);
                _badgeStatus.BackColor = C(INPUT);
                _badgeStatus.BorderColor = C(BORDER);
            }

            _statTuned.Text = "已优化 " + st.TunedMachines + " 台";
            _statBoosted.Text = "急缺提权 " + st.BoostedChores + " 项";
            _statMerged.Text = "合并重复 " + st.MergedTotal + " 次";

            _lstEvents.BeginUpdate();
            _lstEvents.SelectedIndex = -1;
            _lstEvents.Items.Clear();
            for (int i = 0; i < st.Events.Count; i++) _lstEvents.Items.Add(st.Events[i]);
            _lstEvents.EndUpdate();
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            _btnApply.Enabled = !busy;
            _btnDisable.Enabled = !busy;
            _btnRefreshBlds.Enabled = !busy;
            _btnRefreshStatus.Enabled = !busy;
        }

        void RefreshAsync(bool includeBuildings)
        {
            if (_service == null || _busy) return;
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                List<LogisticsBuildingDto> blds = includeBuildings ? _service.QueryBuildings(out err) : null;
                EfficientSupplyStatusDto st = _service.QueryEfficientSupplyStatus(out err);
                PostUi(delegate
                {
                    if (blds != null && blds.Count > 0)
                    {
                        PopulateBuildingCombo(blds);
                        RefreshExcludedList();
                    }
                    UpdateStatusUi(st);
                    SetBusy(false);
                });
            });
        }

        void ApplyAndSave(bool enableFeature)
        {
            if (_service == null || _busy) return;
            SetBusy(true);
            FeatureSettings.SetFeatureEnabled("EfficientSupply", enableFeature);
            LogisticsStore.SaveEfficientSupplyConfig(_cfg);
            EfficientSupplyConfig snap = _cfg.Clone();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = _service.ApplyEfficientSupply(enableFeature, snap, out err);
                EfficientSupplyStatusDto st = ok ? _service.QueryEfficientSupplyStatus(out err) : null;
                PostUi(delegate
                {
                    SetBusy(false);
                    if (ok)
                    {
                        UpdateStatusUi(st);
                        if (_log != null) _log(enableFeature
                            ? string.Format(CultureInfo.InvariantCulture,
                                "[工坊] 高效补给已应用（补货≤{0}% · 急缺≤{1}%/回差{2}% · 权重+{3}）",
                                snap.RefillThresholdPct, snap.LowStockThresholdPct, snap.HysteresisGapPct, snap.PriorityBoost)
                            : "[工坊] 高效补给已停用并还原设备原补货阈值");
                    }
                    else
                    {
                        string msg = UiMessage.Humanize(err ?? "下发高效补给参数失败");
                        _badgeStatus.Text = "应用失败";
                        _badgeStatus.ForeColor = C(ERR);
                        _txtEventDetail.Text = msg;
                        if (_log != null) _log("[失败] 高效补给：" + (err ?? "未知"));
                        MessageBox.Show(this, msg, "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            });
        }

        void ClearEvents()
        {
            if (_service == null || _busy) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                _service.ClearEfficientSupplyLog(out err);
                PostUi(delegate
                {
                    _lstEvents.Items.Clear();
                    _txtEventDetail.Text = "记录已清空。";
                });
            });
        }

        void DrawEventItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstEvents.Items.Count) return;
            LogisticsEventDto ev = _lstEvents.Items[e.Index] as LogisticsEventDto;
            if (ev == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = ev.Title.Contains("低库存") ? C(WARN) : C(ACC);
            TextRenderer.DrawText(e.Graphics, ev.ToString(), _fontSmall,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}
