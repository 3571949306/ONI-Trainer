using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-①：禁止人力运送（白名单优先 + 清扫器覆盖保护 + 取消原因记录）
    internal sealed class NoManualDeliveryForm : Form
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

        UiBadge _badgeStatus, _statBlocked, _statCanceled, _statWhite, _statArms;
        UiButton _btnApply, _btnDisable, _btnClose, _btnRefreshBlds, _btnSetBlock, _btnSetWhite, _btnSetDefault, _btnQuickSweeper;
        UiButton _btnRefreshStatus, _btnClearLog;
        UiCheck _chkSweeperOnly, _chkProtectUrgent, _chkCancelActive;
        ComboBox _cboMode;
        TextBox _txtSearch, _txtEventDetail;
        ListBox _lstBuildings, _lstEvents;
        Label _lblTopSummary, _lblRuleCounts, _lblRightHint;

        NoManualDeliveryConfig _cfg;
        readonly List<LogisticsBuildingDto> _buildings = new List<LogisticsBuildingDto>();
        bool _suppressUi;
        bool _busy;

        sealed class BuildingListRow
        {
            public LogisticsBuildingDto Info;
            public NoManualRuleState Rule;
        }

        public NoManualDeliveryForm(LogisticsService service, Action<string> log)
        {
            _service = service;
            _log = log;
            _cfg = LogisticsStore.GetNoManualConfig();

            Text = "禁止人力运送 · 自动清扫器优先（工坊功能）";
            ClientSize = new Size(920, 620);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            MergePresetsIntoBuildings(null);
            BuildUi();
            DpiHelper.ScaleLayout(this);
            LoadUiFromConfig();
            RefreshBuildingList();
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            // ---------- 顶部模式与安全选项卡 ----------
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 10),
                Size = new Size(888, 108),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeStatus = new UiBadge
            {
                Text = "未开启",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(12, 11),
                Size = new Size(236, 26)
            };
            gTop.Controls.Add(_badgeStatus);

            gTop.Controls.Add(new Label
            {
                Text = "规则模式",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(258, 14),
                Size = new Size(68, 22)
            });

            _cboMode = new ComboBox
            {
                Location = new Point(328, 11),
                Size = new Size(226, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboMode.Items.Add("按建筑列表禁止（推荐）");
            _cboMode.Items.Add("全建筑禁止，仅白名单放行");
            _cboMode.SelectedIndex = 0;
            _cboMode.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUi) return;
                _cfg.BlockAllExceptWhitelist = _cboMode.SelectedIndex == 1;
                RefreshBuildingList();
            };
            gTop.Controls.Add(_cboMode);

            _btnApply = Btn("保存并应用", 566, 9, 116, 30, true, false);
            _btnApply.Click += (s, e) => ApplyAndSave(true);
            gTop.Controls.Add(_btnApply);

            _btnDisable = Btn("停用并恢复", 690, 9, 114, 30, false, true);
            _btnDisable.Click += (s, e) => DisableAndRestore();
            gTop.Controls.Add(_btnDisable);

            _btnClose = Btn("关闭", 812, 9, 64, 30, false, false);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);

            _chkSweeperOnly = new UiCheck
            {
                Text = "仅清扫器覆盖到的建筑才禁止手搬",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(14, 47),
                Size = new Size(268, 22)
            };
            _chkSweeperOnly.CheckedChanged += (s, e) => { if (!_suppressUi) _cfg.OnlyWhenSweeperCovers = _chkSweeperOnly.Checked; };
            gTop.Controls.Add(_chkSweeperOnly);

            _chkProtectUrgent = new UiCheck
            {
                Text = "紧急/建造/维修/医疗/喂食始终放行",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(290, 47),
                Size = new Size(286, 22)
            };
            _chkProtectUrgent.CheckedChanged += (s, e) => { if (!_suppressUi) _cfg.ProtectUrgent = _chkProtectUrgent.Checked; };
            gTop.Controls.Add(_chkProtectUrgent);

            _chkCancelActive = new UiCheck
            {
                Text = "开启时立即中止已在手搬的小人",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(584, 47),
                Size = new Size(292, 22)
            };
            _chkCancelActive.CheckedChanged += (s, e) => { if (!_suppressUi) _cfg.CancelActiveManual = _chkCancelActive.Checked; };
            gTop.Controls.Add(_chkCancelActive);

            _lblTopSummary = new Label
            {
                Text = "命中列表后仅为搬运单附加「非复制人」条件；自动清扫器照常工作，白名单建筑永远优先放行。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(14, 76),
                Size = new Size(862, 22),
                AutoEllipsis = true
            };
            gTop.Controls.Add(_lblTopSummary);
            Controls.Add(gTop);

            // ---------- 左侧建筑规则列表 ----------
            UiCard gLeft = new UiCard
            {
                Text = "建筑规则（白名单优先级最高）",
                Location = new Point(16, 126),
                Size = new Size(440, 456),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            gLeft.Controls.Add(new Label
            {
                Text = "筛选",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(12, 31),
                Size = new Size(42, 22)
            });

            _txtSearch = new TextBox
            {
                Location = new Point(56, 28),
                Size = new Size(248, 26),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            _txtSearch.TextChanged += (s, e) => RefreshBuildingList();
            gLeft.Controls.Add(_txtSearch);

            _btnRefreshBlds = Btn("刷新存档建筑", 312, 27, 116, 28, false, false);
            _btnRefreshBlds.Click += (s, e) => RefreshAsync(true);
            gLeft.Controls.Add(_btnRefreshBlds);

            _lstBuildings = new ListBox
            {
                Location = new Point(12, 62),
                Size = new Size(416, 298),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 26,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstBuildings.DrawItem += DrawBuildingItem;
            gLeft.Controls.Add(_lstBuildings);

            _btnSetBlock = Btn("设为禁止手搬", 12, 370, 132, 32, false, false);
            _btnSetBlock.Click += (s, e) => SetSelectedRule(NoManualRuleState.BlockManual);
            gLeft.Controls.Add(_btnSetBlock);

            _btnSetWhite = Btn("设为★白名单", 154, 370, 132, 32, false, false);
            _btnSetWhite.Click += (s, e) => SetSelectedRule(NoManualRuleState.Whitelist);
            gLeft.Controls.Add(_btnSetWhite);

            _btnSetDefault = Btn("恢复默认放行", 296, 370, 132, 32, false, false);
            _btnSetDefault.Click += (s, e) => SetSelectedRule(NoManualRuleState.DefaultAllow);
            gLeft.Controls.Add(_btnSetDefault);

            _btnQuickSweeper = Btn("一键加入常用清扫器配套建筑", 12, 410, 250, 32, false, false);
            _btnQuickSweeper.Click += (s, e) => ApplyQuickSweeperPreset();
            gLeft.Controls.Add(_btnQuickSweeper);

            _lblRuleCounts = new Label
            {
                Text = "禁止 0 · 白名单 0",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(270, 415),
                Size = new Size(158, 22),
                AutoEllipsis = true
            };
            gLeft.Controls.Add(_lblRuleCounts);
            Controls.Add(gLeft);

            // ---------- 右侧运行统计与取消原因日志 ----------
            UiCard gRight = new UiCard
            {
                Text = "拦截与取消原因记录",
                Location = new Point(466, 126),
                Size = new Size(438, 456),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _statBlocked = StatBadge(12, 28, 98, "拦截 0 项");
            _statCanceled = StatBadge(116, 28, 98, "中止 0 次");
            _statWhite = StatBadge(220, 28, 102, "白名单 0");
            _statArms = StatBadge(328, 28, 98, "清扫器 0 台");
            gRight.Controls.Add(_statBlocked);
            gRight.Controls.Add(_statCanceled);
            gRight.Controls.Add(_statWhite);
            gRight.Controls.Add(_statArms);

            _lstEvents = new ListBox
            {
                Location = new Point(12, 62),
                Size = new Size(414, 294),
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
                _txtEventDetail.Text = ev != null ? ev.ToString() : "点选上方任意拦截记录可在此查看完整建筑名、坐标与原因。";
            };
            gRight.Controls.Add(_lstEvents);

            _txtEventDetail = new TextBox
            {
                Location = new Point(12, 362),
                Size = new Size(414, 40),
                Multiline = true,
                ReadOnly = true,
                BackColor = C(BG),
                ForeColor = C(0xC9D2DF),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                Text = "启用后可点「刷新运行状态」查看被禁止手搬与中止原因记录。"
            };
            gRight.Controls.Add(_txtEventDetail);

            _btnRefreshStatus = Btn("刷新运行状态", 12, 410, 132, 32, false, false);
            _btnRefreshStatus.Click += (s, e) => RefreshAsync(false);
            gRight.Controls.Add(_btnRefreshStatus);

            _btnClearLog = Btn("清空记录", 154, 410, 112, 32, false, false);
            _btnClearLog.Click += (s, e) => ClearEvents();
            gRight.Controls.Add(_btnClearLog);

            _lblRightHint = new Label
            {
                Text = "按切换与关闭自动还原",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(274, 415),
                Size = new Size(152, 22),
                AutoEllipsis = true
            };
            gRight.Controls.Add(_lblRightHint);
            Controls.Add(gRight);

            Controls.Add(new Label
            {
                Text = "仅修改内存任务前置条件，不写存档、不改建筑设置；自动清扫器不受影响，关闭或换档后即时恢复。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 588),
                Size = new Size(888, 22),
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
            {
                _lstBuildings.ItemHeight = (int)Math.Round(26 * scale);
                _lstEvents.ItemHeight = (int)Math.Round(24 * scale);
            }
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

        void MergePresetsIntoBuildings(List<LogisticsBuildingDto> live)
        {
            Dictionary<string, LogisticsBuildingDto> byId = new Dictionary<string, LogisticsBuildingDto>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < LogisticsStore.PresetBuildings.Length; i++)
            {
                LogisticsBuildingDto p = LogisticsStore.PresetBuildings[i];
                byId[p.PrefabId] = new LogisticsBuildingDto
                {
                    PrefabId = p.PrefabId,
                    DisplayName = p.DisplayName,
                    HasManualDelivery = p.HasManualDelivery,
                    HasStorage = p.HasStorage
                };
            }
            for (int i = 0; i < _buildings.Count; i++)
            {
                LogisticsBuildingDto existing = _buildings[i];
                if (existing != null && !string.IsNullOrEmpty(existing.PrefabId))
                    byId[existing.PrefabId] = existing;
            }
            if (live != null)
            {
                for (int i = 0; i < live.Count; i++)
                {
                    LogisticsBuildingDto cur = live[i];
                    if (cur != null && !string.IsNullOrEmpty(cur.PrefabId))
                        byId[cur.PrefabId] = cur;
                }
            }
            _buildings.Clear();
            foreach (LogisticsBuildingDto item in byId.Values) _buildings.Add(item);
        }

        void LoadUiFromConfig()
        {
            _suppressUi = true;
            try
            {
                _chkSweeperOnly.Checked = _cfg.OnlyWhenSweeperCovers;
                _chkProtectUrgent.Checked = _cfg.ProtectUrgent;
                _chkCancelActive.Checked = _cfg.CancelActiveManual;
                _cboMode.SelectedIndex = _cfg.BlockAllExceptWhitelist ? 1 : 0;
            }
            finally
            {
                _suppressUi = false;
            }
        }

        void RefreshBuildingList()
        {
            string q = (_txtSearch.Text ?? "").Trim();
            string prevId = (_lstBuildings.SelectedItem as BuildingListRow) != null
                ? ((BuildingListRow)_lstBuildings.SelectedItem).Info.PrefabId
                : null;

            _buildings.Sort((a, b) =>
            {
                int ra = (int)_cfg.GetRule(a.PrefabId);
                int rb = (int)_cfg.GetRule(b.PrefabId);
                int rp = rb.CompareTo(ra);
                if (rp != 0) return rp;
                int cp = (b.Count > 0 ? 1 : 0).CompareTo(a.Count > 0 ? 1 : 0);
                if (cp != 0) return cp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCulture);
            });
            _lstBuildings.BeginUpdate();
            _lstBuildings.SelectedIndex = -1;
            _lstBuildings.Items.Clear();
            int selIdx = -1;
            for (int i = 0; i < _buildings.Count; i++)
            {
                LogisticsBuildingDto b = _buildings[i];
                if (q.Length > 0
                    && b.DisplayName.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0
                    && b.PrefabId.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                _lstBuildings.Items.Add(new BuildingListRow { Info = b, Rule = _cfg.GetRule(b.PrefabId) });
                if (prevId != null && string.Equals(b.PrefabId, prevId, StringComparison.OrdinalIgnoreCase))
                    selIdx = _lstBuildings.Items.Count - 1;
            }
            if (selIdx < 0 && _lstBuildings.Items.Count > 0) selIdx = 0;
            if (selIdx >= 0) _lstBuildings.SelectedIndex = selIdx;
            _lstBuildings.EndUpdate();

            _lblRuleCounts.Text = string.Format(CultureInfo.InvariantCulture,
                "禁止 {0} · 白名单 {1}", _cfg.BlockedPrefabs.Count, _cfg.WhitelistPrefabs.Count);
        }

        void SetSelectedRule(NoManualRuleState rule)
        {
            BuildingListRow row = _lstBuildings.SelectedItem as BuildingListRow;
            if (row == null) return;
            _cfg.SetRule(row.Info.PrefabId, rule);
            RefreshBuildingList();
        }

        void ApplyQuickSweeperPreset()
        {
            for (int i = 0; i < LogisticsStore.QuickSweeperPrefabs.Length; i++)
            {
                string id = LogisticsStore.QuickSweeperPrefabs[i];
                if (_cfg.GetRule(id) != NoManualRuleState.Whitelist)
                    _cfg.SetRule(id, NoManualRuleState.BlockManual);
            }
            RefreshBuildingList();
        }

        void UpdateStatusUi(NoManualStatusDto st)
        {
            if (st == null) return;
            if (st.Enabled)
            {
                _badgeStatus.Text = string.Format(CultureInfo.InvariantCulture, "已启用 · 拦截 {0} 项", st.BlockedChores);
                _badgeStatus.ForeColor = C(ACC);
                _badgeStatus.BackColor = C(ACC_BG);
                _badgeStatus.BorderColor = C(ACC_BD);
            }
            else
            {
                _badgeStatus.Text = "未开启 · 允许正常手搬";
                _badgeStatus.ForeColor = C(SUB);
                _badgeStatus.BackColor = C(INPUT);
                _badgeStatus.BorderColor = C(BORDER);
            }

            _statBlocked.Text = "拦截 " + st.BlockedChores + " 项";
            _statCanceled.Text = "中止 " + st.CanceledDupes + " 次";
            _statWhite.Text = "白名单 " + st.WhitelistSkipped;
            _statArms.Text = "清扫器 " + st.OperationalArms + " 台";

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

        // FO-04：状态查询失败时保留上次已确认的启用/统计显示，仅提示读取失败（绝不显示为“未开启/允许正常手搬”）
        void ShowStatusReadFailed(string errMsg)
        {
            _badgeStatus.Text = "状态读取失败（保留上次显示）";
            _badgeStatus.ForeColor = C(WARN);
            _badgeStatus.BackColor = C(INPUT);
            _badgeStatus.BorderColor = C(WARN);
            _txtEventDetail.Text = "读取禁止人力运送状态失败：" + UiMessage.Humanize(errMsg ?? "无响应");
        }

        void RefreshAsync(bool includeBuildings)
        {
            if (_service == null || _busy) return;
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string bErr = null;
                List<LogisticsBuildingDto> blds = includeBuildings ? _service.QueryBuildings(out bErr) : null;
                string stErr = null;
                NoManualStatusDto st = _service.QueryNoManualStatus(out stErr);
                PostUi(delegate
                {
                    if (blds != null && blds.Count > 0)
                    {
                        MergePresetsIntoBuildings(blds);
                        RefreshBuildingList();
                    }
                    // FO-04：st==null 表示读取失败；保留上次状态/统计，不调用 UpdateStatusUi
                    if (st != null) UpdateStatusUi(st);
                    else ShowStatusReadFailed(stErr);
                    SetBusy(false);
                });
            });
        }

        void ApplyAndSave(bool enableFeature)
        {
            if (_service == null || _busy) return;
            SetBusy(true);
            // FO-03：先下发 helper/掩码，成功后才保存开关与配置；失败保持应用前的持久状态，避免主页/后续 SyncMask 按失败结果重发
            NoManualDeliveryConfig snap = _cfg.Clone();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                bool ok = _service.ApplyNoManual(enableFeature, snap, out err);
                if (ok)
                {
                    string stErr = null;
                    NoManualStatusDto st = _service.QueryNoManualStatus(out stErr);
                    PostUi(delegate
                    {
                        SetBusy(false);
                        FeatureSettings.SetFeatureEnabled("NoManualDelivery", enableFeature);
                        LogisticsStore.SaveNoManualConfig(snap);
                        if (st != null)
                        {
                            UpdateStatusUi(st);
                        }
                        else
                        {
                            _badgeStatus.Text = enableFeature ? "已应用 · 状态刷新失败" : "已停用 · 状态刷新失败";
                            _badgeStatus.ForeColor = C(WARN);
                            _badgeStatus.BackColor = C(INPUT);
                            _badgeStatus.BorderColor = C(WARN);
                            _txtEventDetail.Text = "应用成功，但读取状态失败：" + UiMessage.Humanize(stErr ?? "无响应");
                        }
                        if (_log != null) _log(enableFeature
                            ? ("[工坊] 禁止人力运送已应用（禁止 " + snap.BlockedPrefabs.Count + " 类，白名单 " + snap.WhitelistPrefabs.Count + " 类）")
                            : "[工坊] 禁止人力运送已停用并恢复手搬");
                    });
                }
                else
                {
                    string applyErr = err;
                    PostUi(delegate
                    {
                        SetBusy(false);
                        // 未写入 FeatureSettings/配置：主页面仍保持应用前状态，不会按失败结果被后续 SyncMask 重发
                        string msg = UiMessage.Humanize(applyErr ?? "下发禁止人力运送规则失败");
                        _badgeStatus.Text = "应用失败（设置未更改）";
                        _badgeStatus.ForeColor = C(ERR);
                        _txtEventDetail.Text = msg;
                        if (_log != null) _log("[失败] 禁止人力运送：" + (applyErr ?? "未知"));
                        MessageBox.Show(this, msg, "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
        }


        void DisableAndRestore()
        {
            ApplyAndSave(false);
        }

        void ClearEvents()
        {
            if (_service == null || _busy) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                _service.ClearNoManualLog(out err);
                PostUi(delegate
                {
                    _lstEvents.Items.Clear();
                    _txtEventDetail.Text = "记录已清空。";
                });
            });
        }

        void DrawBuildingItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstBuildings.Items.Count) return;
            BuildingListRow row = _lstBuildings.Items[e.Index] as BuildingListRow;
            if (row == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            string tagText;
            Color fg;
            if (row.Rule == NoManualRuleState.Whitelist)
            {
                tagText = "[★白名单] ";
                fg = C(ACC);
            }
            else if (row.Rule == NoManualRuleState.BlockManual || _cfg.BlockAllExceptWhitelist)
            {
                tagText = "[禁手搬] ";
                fg = C(ERR);
            }
            else
            {
                tagText = "[放行] ";
                fg = C(SUB);
            }

            string rightText = row.Info.Count > 0
                ? string.Format(CultureInfo.InvariantCulture, "×{0} (臂覆{1})", row.Info.Count, row.Info.SweeperCoveredCount)
                : row.Info.PrefabId;
            TextRenderer.DrawText(e.Graphics, tagText + row.Info.DisplayName + "  ·  " + rightText, _fontSmall,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        void DrawEventItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstEvents.Items.Count) return;
            LogisticsEventDto ev = _lstEvents.Items[e.Index] as LogisticsEventDto;
            if (ev == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = ev.Detail.Contains("中止") ? C(WARN) : C(TXT);
            TextRenderer.DrawText(e.Graphics, ev.ToString(), _fontSmall,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}
