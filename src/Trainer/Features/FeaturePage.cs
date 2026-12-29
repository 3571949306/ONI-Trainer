using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 第五页「工坊功能」：功能注册表驱动的骨架页 + 桥接能力探测
    internal sealed class FeaturePage
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B;

        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        readonly Action<FeatureId> _openFeature;
        readonly Func<int> _getGamePid;
        readonly Func<bool> _isInSave;
        readonly Action _clearNotices;
        readonly Dictionary<FeatureId, UiSwitch> _toggles = new Dictionary<FeatureId, UiSwitch>();
        readonly ResearchQueueService _researchService;
        readonly GeyserTooltipService _geyserService;
        readonly ImmigrantsService _immigrants;
        readonly LogisticsService _logistics;
        readonly ToolTip _tip = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300, ShowAlways = true };

        Panel _canvas;
        Label _lblCaps;
        UiBadge _badgeReady;
        UiBadge _badgeResearch;
        UiBadge _badgeDupeProfiles;
        UiBadge _badgeNoManual;
        UiBadge _badgeEffSupply;
        UiBadge _badgeDlcMgr;
        BridgeCapabilities _caps;

        bool _suppressFeatureEvents;

        GeyserTooltipForm _geyserForm;
        readonly Dictionary<FeatureId, Form> _overlayForms = new Dictionary<FeatureId, Form>();
        readonly Dictionary<FeatureId, UiBadge> _overlayBadges = new Dictionary<FeatureId, UiBadge>();
        static readonly FeatureId[] OverlayFeatureIds = new[]
        {
            FeatureId.BetterInfoCards,
            FeatureId.GasOverlay,
            FeatureId.MapOverlay,
            FeatureId.AutomationOverlay
        };

        public ResearchQueueService ResearchQueue { get { return _researchService; } }
        public ImmigrantsService Immigrants { get { return _immigrants; } }
        public LogisticsService Logistics { get { return _logistics; } }

        public FeaturePage(Func<Bridge> getBridge, Action<string> log, Action openFavorites, Action<FeatureId> openFeature, Func<int> getGamePid = null, Func<bool> isInSave = null, Action clearNotices = null)
        {
            _getBridge = getBridge;
            _log = log;
            _openFeature = openFeature;
            _getGamePid = getGamePid;
            _isInSave = isInSave;
            _clearNotices = clearNotices;
            _researchService = new ResearchQueueService(getBridge, log);
            _geyserService = new GeyserTooltipService(getBridge, log);
            _immigrants = new ImmigrantsService(getBridge, log);
            _logistics = new LogisticsService(getBridge, log);
            ResearchPlanStore.Changed += OnResearchPlanChanged;
            _researchService.DiagnosticsChanged += OnResearchPlanChanged;
            FeatureRuntime.SaveChanged += OnSaveChanged;
            DupeProfileStore.Changed += OnDupeProfileStoreChanged;
            LogisticsStore.Changed += OnLogisticsStoreChanged;
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        public void BuildInto(Panel canvas)
        {
            _canvas = canvas;
            _canvas.AutoScroll = true;

            // ---------- 页头 ----------
            Label title = new Label
            {
                Text = "实用辅助",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold),
                Location = new Point(16, 6),
                Size = new Size(240, 34)
            };
            canvas.Controls.Add(title);

            Label sub = new Label
            {
                Text = "进入存档后自动探测可用辅助功能 · 无需安装 Mod · 不修改游戏文件",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.75F),
                Location = new Point(18, 40),
                Size = new Size(560, 20)
            };
            canvas.Controls.Add(sub);

            _badgeReady = new UiBadge
            {
                Text = "可用 0 / 13",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.75F, FontStyle.Bold),
                Location = new Point(648, 14),
                Size = new Size(192, 28)
            };
            canvas.Controls.Add(_badgeReady);

            // ---------- 游戏连接状态 ----------
            UiCard gCaps = Card("游戏连接状态", 16, 68, 824, 78);
            _lblCaps = new Label
            {
                Text = "● 未连接（进入存档后自动探测）",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 8.75F),
                Location = new Point(16, 30),
                Size = new Size(534, 30),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                AutoEllipsis = true
            };
            gCaps.Controls.Add(_lblCaps);

            UiButton btnClearNotices = Btn("一键清理消息", 558, 30, 120, 30, false);
            btnClearNotices.Click += (s, e) => { if (_clearNotices != null) _clearNotices(); };
            _tip.SetToolTip(btnClearNotices, TrainerL10n.T(
                "清理游戏左侧消息列表中带 × 的可关闭消息（不影响无 × 的实时警告）",
                "Clears dismissible left-side game notifications (× items only; keeps live alerts)"));
            gCaps.Controls.Add(btnClearNotices);

            UiButton btnRefresh = Btn("重新探测", 686, 30, 122, 30, false);
            btnRefresh.Click += (s, e) => RefreshCaps();
            gCaps.Controls.Add(btnRefresh);
            canvas.Controls.Add(gCaps);

            // ---------- 科研与喷泉 ----------
            UiCard gResearch = Card("科研与元素", 16, 156, 824, 102);
            AddRow(gResearch, 30, FeatureId.ResearchQueue);
            AddRow(gResearch, 62, FeatureId.GeyserTooltip);
            canvas.Controls.Add(gResearch);

            // ---------- 物流与补给 ----------
            UiCard gLogistics = Card("物流与补给", 16, 268, 824, 102);
            AddRow(gLogistics, 30, FeatureId.NoManualDelivery);
            AddRow(gLogistics, 62, FeatureId.EfficientSupply);
            canvas.Controls.Add(gLogistics);

            // ---------- 复制人与打印舱 ----------
            UiCard gDupe = Card("复制人与打印舱", 16, 380, 824, 102);
            AddRow(gDupe, 30, FeatureId.DupeProfiles);
            AddRow(gDupe, 62, FeatureId.ImmigrantsReroll);
            canvas.Controls.Add(gDupe);

            // ---------- 火箭与太空 ----------
            UiCard gRocket = Card("火箭与太空", 16, 492, 824, 72);
            AddRow(gRocket, 30, FeatureId.RocketAssist);
            canvas.Controls.Add(gRocket);

            // ---------- 只读覆盖层 ----------
            UiCard gOverlay = Card("实时辅助浮窗", 16, 574, 824, 170);
            AddRow(gOverlay, 30, FeatureId.BetterInfoCards);
            AddRow(gOverlay, 62, FeatureId.GasOverlay);
            AddRow(gOverlay, 94, FeatureId.MapOverlay);
            AddRow(gOverlay, 126, FeatureId.AutomationOverlay);
            canvas.Controls.Add(gOverlay);

            // ---------- 管理与更新 ----------
            UiCard gModMgr = Card("管理与更新", 16, 754, 824, 102);
            AddRow(gModMgr, 30, FeatureId.ModManager);
            AddRow(gModMgr, 62, FeatureId.DlcManager);
            canvas.Controls.Add(gModMgr);

            RefreshReadyBadge();
            RefreshResearchBadge();
            ApplyFeatureStateToSwitches();

            // 程序退出时释放轮询计时器（提示窗由 Owner 自动关闭）
            Form owner = canvas.FindForm();
            if (owner != null)
            {
                owner.FormClosing += delegate
                {
                    try { ResearchPlanStore.Changed -= OnResearchPlanChanged; } catch { }
                    try { _researchService.DiagnosticsChanged -= OnResearchPlanChanged; } catch { }
                    try { FeatureRuntime.SaveChanged -= OnSaveChanged; } catch { } // FC-14：静态事件退订，避免根引用残留
                    try { DupeProfileStore.Changed -= OnDupeProfileStoreChanged; } catch { }
                    try { LogisticsStore.Changed -= OnLogisticsStoreChanged; } catch { }
                    try { StopGeyserTooltip(false); } catch { }
                    try { StopAllOverlays(false); } catch { }
                    try { _researchService.Dispose(); } catch { }
                    try { _immigrants.Dispose(); } catch { }
                    try { _logistics.Dispose(); } catch { }
                    try { _tip.Dispose(); } catch { }
                };
            }
        }

        UiCard Card(string t, int x, int y, int w, int h)
        {
            return new UiCard
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                ForeColor = C(ACC),
                BackColor = C(CARD),
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold)
            };
        }

        Label Lbl(string t, int x, int y, int w, int rgb)
        {
            return new Label
            {
                Text = t,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9F),
                Location = new Point(x, y),
                Size = new Size(w, 22)
            };
        }

        UiButton Btn(string t, int x, int y, int w, int h, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            b.BackColor = accent ? C(ACC) : C(0x2A3140);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            return b;
        }

        void AddRow(UiCard card, int y, FeatureId id)
        {
            FeatureDefinition def = FeatureRegistry.Get(id);
            if (def == null) return;

            bool isDialogTool = (id == FeatureId.ModManager || id == FeatureId.DlcManager || id == FeatureId.RocketAssist);
            if (isDialogTool)
            {
                UiBadge toolDot = new UiBadge
                {
                    Text = TrainerL10n.T("工具", "Tool"),
                    ForeColor = C(ACC),
                    BackColor = C(0x14231D),
                    BorderColor = C(0x2A6B59),
                    Font = new Font("Microsoft YaHei UI", 7.5F, FontStyle.Bold),
                    Location = new Point(14, y + 3),
                    Size = new Size(42, 20),
                    Cursor = Cursors.Hand
                };
                toolDot.Click += (s, e) => OpenFeature(id);
                card.Controls.Add(toolDot);
            }
            else
            {
                UiSwitch sw = new UiSwitch
                {
                    Location = new Point(14, y + 4),
                    Size = new Size(40, 20),
                    Enabled = def.Implemented,
                    Checked = def.Implemented && FeatureSettings.IsFeatureEnabled(def)
                };
                sw.CheckedChanged += (s, e) =>
                {
                    if (_suppressFeatureEvents) return;
                    FeatureSettings.SetFeatureEnabled(def.Key, sw.Checked);
                    if (_log != null) _log("[工坊] " + def.Name + (sw.Checked ? " 已开启" : " 已关闭"));
                    OnFeatureToggled(id, sw.Checked);
                };
                card.Controls.Add(sw);
                _toggles[id] = sw;
            }

            card.Controls.Add(new Label
            {
                Text = def.Name,
                ForeColor = C(def.Implemented ? TXT : 0xC7CEDA),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9.25F),
                Location = new Point(62, y + 3),
                Size = new Size(134, 22),
                AutoEllipsis = true
            });
            Label descLbl = Lbl(def.Description, 202, y + 3, 396, SUB);
            descLbl.AutoEllipsis = true;
            card.Controls.Add(descLbl);

            UiBadge badge = new UiBadge
            {
                Text = def.Implemented ? "可用" : "规划中",
                ForeColor = def.Implemented ? C(ACC) : C(SUB),
                BackColor = def.Implemented ? C(0x173B33) : C(INPUT),
                BorderColor = def.Implemented ? C(0x2A6B59) : C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(604, y + 1),
                Size = new Size(96, 24)
            };
            card.Controls.Add(badge);
            if (id == FeatureId.ResearchQueue)
            {
                _badgeResearch = badge;
                RefreshResearchBadge();
            }
            else if (id == FeatureId.DupeProfiles)
            {
                _badgeDupeProfiles = badge;
                RefreshDupeProfilesBadge();
            }
            else if (id == FeatureId.NoManualDelivery)
            {
                _badgeNoManual = badge;
                RefreshLogisticsBadges();
            }
            else if (id == FeatureId.EfficientSupply)
            {
                _badgeEffSupply = badge;
                RefreshLogisticsBadges();
            }
            else if (id == FeatureId.DlcManager)
            {
                _badgeDlcMgr = badge;
            }
            else if (IsOverlayFeature(id))
            {
                _overlayBadges[id] = badge;
                RefreshOverlayBadges();
            }

            if (def.Implemented)
            {
                UiButton bOpen = Btn("打开…", 708, y, 102, 26, false);
                bOpen.Click += (s, e) => OpenFeature(id);
                card.Controls.Add(bOpen);
            }
        }

        void OnResearchPlanChanged()
        {
            PostUi(RefreshResearchBadge);
        }

        void RefreshResearchBadge()
        {
            if (_badgeResearch == null) return;
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.ResearchQueue);
            bool on = def != null && FeatureSettings.IsFeatureEnabled(def);
            SaveIdentity si = _researchService != null ? _researchService.CurrentSave : null;
            ResearchPlan p = ResearchPlanStore.GetEffectivePlanForSave(si);
            int n = p != null ? p.TechIds.Count : 0;
            bool isSaveMode = p != null && p.IsSaveMode;
            if (on)
                _badgeResearch.Text = n > 0 ? ((isSaveMode ? "存档·" : "预案·") + n + "项") : "运行中";
            else
                _badgeResearch.Text = "可用";
            _badgeResearch.ForeColor = C(on ? ACC : SUB);
            _badgeResearch.BackColor = C(on ? 0x173B33 : INPUT);
            _badgeResearch.BorderColor = C(on ? 0x2A6B59 : BORDER);
            if (p != null)
            {
                string tip = (isSaveMode ? "当前存档模式：" : "当前预案模式：") + p.Name +
                    "（" + n + " 项科技，后台自动推进）";
                if (_researchService != null && !string.IsNullOrEmpty(_researchService.LastError))
                    tip += "\r\n错误：" + _researchService.LastError;
                _tip.SetToolTip(_badgeResearch, tip);
            }
        }

        // ---------- 功能开关联动（启动/停止） ----------

        void OnFeatureToggled(FeatureId id, bool on)
        {
            if (id == FeatureId.ResearchQueue)
            {
                _researchService.SetEnabled(on);
                RefreshResearchBadge();
            }
            else if (id == FeatureId.GeyserTooltip)
            {
                if (on) StartGeyserTooltip();
                else StopGeyserTooltip(false);
            }
            else if (id == FeatureId.DupeProfiles)
            {
                RefreshDupeProfilesBadge();
                SyncImmigrantsWatcher();
            }
            else if (id == FeatureId.NoManualDelivery || id == FeatureId.EfficientSupply)
            {
                RefreshLogisticsBadges();
                _logistics.SyncMaskAsync();
            }
            else if (IsOverlayFeature(id))
            {
                if (on) StartOverlayFeature(id);
                else StopOverlayFeature(id, false);
                RefreshOverlayBadges();
            }
        }

        void OnLogisticsStoreChanged()
        {
            PostUi(delegate
            {
                ApplyFeatureStateToSwitches();
                RefreshLogisticsBadges();
            });
        }

        void RefreshLogisticsBadges()
        {
            if (_badgeNoManual != null)
            {
                FeatureDefinition defNm = FeatureRegistry.Get(FeatureId.NoManualDelivery);
                bool onNm = defNm != null && FeatureSettings.IsFeatureEnabled(defNm);
                _badgeNoManual.Text = onNm ? "运行中" : "未开启";
                _badgeNoManual.ForeColor = C(onNm ? ACC : SUB);
                _badgeNoManual.BackColor = C(onNm ? 0x173B33 : INPUT);
                _badgeNoManual.BorderColor = C(onNm ? 0x2A6B59 : BORDER);
                _tip.SetToolTip(_badgeNoManual, "打开右侧「打开…」可配置建筑黑白名单并查看拦截记录");
            }
            if (_badgeEffSupply != null)
            {
                FeatureDefinition defEff = FeatureRegistry.Get(FeatureId.EfficientSupply);
                bool onEff = defEff != null && FeatureSettings.IsFeatureEnabled(defEff);
                EfficientSupplyConfig efCfg = LogisticsStore.GetEfficientSupplyConfig();
                string pName = EfficientSupplyConfig.PresetDisplayName(efCfg != null ? efCfg.Preset : "fast");
                _badgeEffSupply.Text = onEff ? pName : "未开启";
                _badgeEffSupply.ForeColor = C(onEff ? ACC : SUB);
                _badgeEffSupply.BackColor = C(onEff ? 0x173B33 : INPUT);
                _badgeEffSupply.BorderColor = C(onEff ? 0x2A6B59 : BORDER);
                _tip.SetToolTip(_badgeEffSupply, "点击「打开…」一键切换原版省跑腿/高效物流/超级后勤/自动传送补料，并查看全图缺料雷达");
            }
        }

        void OnDupeProfileStoreChanged()
        {
            PostUi(delegate
            {
                if (DupeProfileStore.ApplyMode == DupeProfileApplyMode.Auto && !string.IsNullOrEmpty(DupeProfileStore.DefaultProfileName))
                    SetFeatureSwitch(FeatureId.DupeProfiles, true, true);
                foreach (FeatureId oid in OverlayFeatureIds)
                {
                    FeatureDefinition od = FeatureRegistry.Get(oid);
                    if (od != null && FeatureSettings.IsFeatureEnabled(od)) StartOverlayFeature(oid, false);
                }
                RefreshDupeProfilesBadge();
                RefreshLogisticsBadges();
                RefreshOverlayBadges();
                SyncImmigrantsWatcher();
                _logistics.SyncMaskAsync();
            });
        }

        void RefreshDupeProfilesBadge()
        {
            if (_badgeDupeProfiles == null) return;
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.DupeProfiles);
            bool on = def != null && FeatureSettings.IsFeatureEnabled(def);
            bool isAuto = on && DupeProfileStore.ApplyMode == DupeProfileApplyMode.Auto
                && !string.IsNullOrEmpty(DupeProfileStore.DefaultProfileName);
            _badgeDupeProfiles.Text = isAuto ? "自动套用" : "可用";
            _badgeDupeProfiles.ForeColor = C(ACC);
            _badgeDupeProfiles.BackColor = C(0x173B33);
            _badgeDupeProfiles.BorderColor = C(0x2A6B59);
            _tip.SetToolTip(_badgeDupeProfiles, isAuto
                ? ("已启用开舱自动套用默认方案：" + DupeProfileStore.DefaultProfileName)
                : "当前为手动套用模式（点右侧「打开…」管理方案）");
        }

        void SyncImmigrantsWatcher()
        {
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.DupeProfiles);
            bool on = def != null && FeatureSettings.IsFeatureEnabled(def);
            _immigrants.SyncAutoApplyState(on);
        }

        static bool IsOverlayFeature(FeatureId id)
        {
            return id == FeatureId.BetterInfoCards
                || id == FeatureId.GasOverlay
                || id == FeatureId.MapOverlay
                || id == FeatureId.AutomationOverlay;
        }

        public void OpenOverlayFeature(FeatureId id)
        {
            if (!IsOverlayFeature(id)) return;
            SetFeatureSwitch(id, true, true);
            StartOverlayFeature(id);
            RefreshOverlayBadges();
        }

        public void UpdateDlcBadge(List<DlcEntry> dlcs)
        {
            PostUi(delegate
            {
                if (_badgeDlcMgr == null) return;
                int inst = 0, en = 0;
                if (dlcs != null)
                {
                    for (int i = 0; i < dlcs.Count; i++)
                    {
                        if (dlcs[i].Installed)
                        {
                            inst++;
                            if (dlcs[i].Enabled) en++;
                        }
                    }
                }
                _badgeDlcMgr.Text = inst > 0 ? string.Format("已启 {0}/{1}", en, inst) : "可用";
                _badgeDlcMgr.ForeColor = C(ACC);
                _badgeDlcMgr.BackColor = C(0x173B33);
                _badgeDlcMgr.BorderColor = C(0x2A6B59);
            });
        }

        public void OpenGeyserTooltipFromMain()
        {
            OpenFeature(FeatureId.GeyserTooltip);
        }

        void OpenFeature(FeatureId id)
        {
            if (id == FeatureId.GeyserTooltip)
            {
                SetFeatureSwitch(FeatureId.GeyserTooltip, true, true);
                StartGeyserTooltip();
                return;
            }
            if (IsOverlayFeature(id))
            {
                if (_openFeature != null) _openFeature(id);
                else OpenOverlayFeature(id);
                return;
            }
            if (_openFeature != null) _openFeature(id);
        }

        void StartGeyserTooltip(bool revertSwitchIfNotReady = true)
        {
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            bool inSave = _isInSave == null || _isInSave();
            if (bridge == null || !inSave)
            {
                if (revertSwitchIfNotReady)
                {
                    if (_log != null)
                        _log(bridge == null
                            ? "[工坊] 喷泉提示：未连接游戏（进入存档后再开启）"
                            : "[工坊] 喷泉提示：尚未进入存档（进入存档后再开启）");
                    SetFeatureSwitch(FeatureId.GeyserTooltip, false, true);
                }
                return;
            }
            if (_geyserForm != null && !_geyserForm.IsDisposed)
            {
                OverlayWin32.ShowNoActivateTopMost(_geyserForm);
                return;
            }
            GeyserTooltipForm f = new GeyserTooltipForm(bridge, _geyserService, _log, _getGamePid);
            f.FatalError += OnGeyserFatal;
            f.ClosedByUser += OnGeyserClosedByUser;
            _geyserForm = f;
            try { OverlayWin32.ShowNoActivateTopMost(f); } catch { }
        }

        void StopGeyserTooltip(bool clearSwitch)
        {
            GeyserTooltipForm f = _geyserForm;
            _geyserForm = null;
            if (f != null && !f.IsDisposed)
            {
                try { f.FatalError -= OnGeyserFatal; } catch { }
                try { f.ClosedByUser -= OnGeyserClosedByUser; } catch { }
                try { f.CloseForFeatureOff(); } catch { }
            }
            _geyserService.Clear();
            if (clearSwitch) SetFeatureSwitch(FeatureId.GeyserTooltip, false, true);
        }

        void OnGeyserClosedByUser()
        {
            _geyserForm = null;
            _geyserService.Clear();
            SetFeatureSwitch(FeatureId.GeyserTooltip, false, true);
        }

        void OnGeyserFatal(string msg)
        {
            if (_log != null) _log("[工坊] 喷泉提示：" + UiMessage.Humanize(msg) + "，已自动关闭");
            StopGeyserTooltip(true);
        }

        void StartOverlayFeature(FeatureId id, bool revertSwitchIfNotReady = true)
        {
            if (!IsOverlayFeature(id)) return;
            FeatureDefinition def = FeatureRegistry.Get(id);
            string title = def != null ? def.Name : id.ToString();
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            bool inSave = _isInSave == null || _isInSave();
            if (bridge == null || !inSave)
            {
                if (revertSwitchIfNotReady)
                {
                    if (_log != null)
                        _log("[工坊] " + title + "：" + (bridge == null ? "未连接游戏（进入存档后再开启）" : "尚未进入存档（进入存档后再开启）"));
                    SetFeatureSwitch(id, false, true);
                }
                RefreshOverlayBadges();
                return;
            }
            string helperErr;
            if (!bridge.EnsureHelperLoaded(out helperErr))
            {
                if (_log != null) _log("[失败] 加载组件：" + (helperErr ?? "未知"));
                SetFeatureSwitch(id, false, true);
                RefreshOverlayBadges();
                return;
            }

            Form existing;
            if (_overlayForms.TryGetValue(id, out existing) && existing != null && !existing.IsDisposed)
            {
                if (id == FeatureId.BetterInfoCards)
                {
                    OverlayWin32.ShowNoActivateTopMost(existing);
                }
                else
                {
                    if (!existing.Visible) existing.Show();
                    try { existing.Activate(); } catch { }
                }
                RefreshOverlayBadges();
                return;
            }

            FeatureId captured = id;
            Form f = null;
            if (id == FeatureId.BetterInfoCards)
            {
                BetterInfoCardsForm bf = new BetterInfoCardsForm(bridge, _log, _getGamePid);
                bf.FatalError += delegate(string msg) { OnOverlayFatal(captured, msg); };
                bf.ClosedByUser += delegate { OnOverlayClosedByUser(captured); };
                f = bf;
            }
            else if (id == FeatureId.GasOverlay)
            {
                GasOverlayForm gf = new GasOverlayForm(bridge, _log, _getGamePid);
                gf.ClosedByUser += delegate { OnOverlayClosedByUser(captured); };
                f = gf;
            }
            else if (id == FeatureId.MapOverlay)
            {
                MapOverlayForm mf = new MapOverlayForm(bridge, _log, _getGamePid);
                mf.ClosedByUser += delegate { OnOverlayClosedByUser(captured); };
                f = mf;
            }
            else if (id == FeatureId.AutomationOverlay)
            {
                AutomationOverlayForm af = new AutomationOverlayForm(bridge, _log, _getGamePid);
                af.ClosedByUser += delegate { OnOverlayClosedByUser(captured); };
                f = af;
            }
            if (f == null) return;

            _overlayForms[id] = f;
            try
            {
                if (id == FeatureId.BetterInfoCards) OverlayWin32.ShowNoActivateTopMost(f);
                else f.Show();
            }
            catch { }
            RefreshOverlayBadges();
        }

        public bool IsFeatureRunningOrEnabled(FeatureId id)
        {
            if (id == FeatureId.GeyserTooltip)
                return _geyserForm != null && !_geyserForm.IsDisposed && _geyserForm.Visible;
            if (IsOverlayFeature(id))
            {
                Form f;
                return _overlayForms.TryGetValue(id, out f) && f != null && !f.IsDisposed && f.Visible;
            }
            FeatureDefinition def = FeatureRegistry.Get(id);
            return def != null && FeatureSettings.IsFeatureEnabled(def);
        }

        public void ToggleFeatureFromOverlay(FeatureId id)
        {
            PostUi(delegate
            {
                UiSwitch sw;
                if (_toggles.TryGetValue(id, out sw) && sw != null && sw.Enabled)
                    sw.Checked = !sw.Checked;
            });
        }

        public int CloseAllFloatingToolWindows()
        {
            int n = 0;
            if (_geyserForm != null && !_geyserForm.IsDisposed)
            {
                StopGeyserTooltip(true);
                n++;
            }
            n += StopAllOverlays(true);
            return n;
        }

        void StopOverlayFeature(FeatureId id, bool clearSwitch)
        {
            Form f;
            if (_overlayForms.TryGetValue(id, out f))
            {
                _overlayForms.Remove(id);
                CloseOverlayForm(f);
            }
            if (clearSwitch) SetFeatureSwitch(id, false, true);
            RefreshOverlayBadges();
        }

        int StopAllOverlays(bool clearSwitch)
        {
            int count = _overlayForms.Count;
            if (count == 0) return 0;
            FeatureId[] active = new FeatureId[count];
            _overlayForms.Keys.CopyTo(active, 0);
            for (int i = 0; i < active.Length; i++)
                StopOverlayFeature(active[i], clearSwitch);
            return count;
        }

        static void CloseOverlayForm(Form f)
        {
            if (f == null || f.IsDisposed) return;
            try
            {
                BetterInfoCardsForm bf = f as BetterInfoCardsForm;
                if (bf != null) { bf.CloseForFeatureOff(); return; }
                GasOverlayForm gf = f as GasOverlayForm;
                if (gf != null) { gf.CloseForFeatureOff(); return; }
                MapOverlayForm mf = f as MapOverlayForm;
                if (mf != null) { mf.CloseForFeatureOff(); return; }
                AutomationOverlayForm af = f as AutomationOverlayForm;
                if (af != null) { af.CloseForFeatureOff(); return; }
                f.Close();
            }
            catch { }
        }

        void OnOverlayClosedByUser(FeatureId id)
        {
            _overlayForms.Remove(id);
            SetFeatureSwitch(id, false, true);
            RefreshOverlayBadges();
        }

        void OnOverlayFatal(FeatureId id, string msg)
        {
            FeatureDefinition def = FeatureRegistry.Get(id);
            string title = def != null ? def.Name : id.ToString();
            if (_log != null) _log("[工坊] " + title + "：" + UiMessage.Humanize(msg) + "，已自动关闭");
            StopOverlayFeature(id, true);
        }

        void RefreshOverlayBadges()
        {
            for (int i = 0; i < OverlayFeatureIds.Length; i++)
            {
                FeatureId id = OverlayFeatureIds[i];
                UiBadge badge;
                if (!_overlayBadges.TryGetValue(id, out badge) || badge == null) continue;
                Form f;
                bool active = _overlayForms.TryGetValue(id, out f) && f != null && !f.IsDisposed;
                FeatureDefinition def = FeatureRegistry.Get(id);
                bool enabled = def != null && FeatureSettings.IsFeatureEnabled(def);
                bool on = active || enabled;
                badge.Text = active ? "运行中" : (enabled ? "待连接" : "可用");
                badge.ForeColor = C(on ? ACC : SUB);
                badge.BackColor = C(on ? 0x173B33 : INPUT);
                badge.BorderColor = C(on ? 0x2A6B59 : BORDER);
                _tip.SetToolTip(badge, "开启左侧开关或点右侧「打开…」即可启停此实时辅助浮窗");
            }
        }

        // ---------- 存档/连接生命周期 ----------

        void OnSaveChanged()
        {
            PostUi(delegate { ResetFeatureLifecycle("存档变化"); });
        }

        // 只在「功能正在运行」时强制关闭并落盘；初次连接（epoch 从 0→1）不会清掉用户已保存的开关
        void ResetFeatureLifecycle(string reason)
        {
            bool geyserOn = _geyserForm != null;
            if (geyserOn)
            {
                StopGeyserTooltip(false);
                SetFeatureSwitch(FeatureId.GeyserTooltip, false, true);
            }
            _geyserService.Clear();
            _researchService.ResetForSaveChange();
            _immigrants.ResetForSaveChange(reason);
            _logistics.ResetForSaveChange(reason);
            int closedOverlays = StopAllOverlays(true);
            RefreshResearchBadge();
            RefreshDupeProfilesBadge();
            RefreshLogisticsBadges();
            RefreshOverlayBadges();
            if (geyserOn && _log != null) _log("[工坊] 喷泉提示已关闭（" + reason + "，缓存失效）");
            if (closedOverlays > 0 && _log != null) _log("[工坊] 已关闭 " + closedOverlays + " 个实时辅助浮窗（" + reason + "）");
        }

        void SetFeatureSwitch(FeatureId id, bool on, bool persist)
        {
            UiSwitch sw;
            if (!_toggles.TryGetValue(id, out sw) || sw == null) return;
            _suppressFeatureEvents = true;
            try { sw.Checked = on; }
            catch { }
            _suppressFeatureEvents = false;
            if (persist)
            {
                FeatureDefinition def = FeatureRegistry.Get(id);
                if (def != null) FeatureSettings.SetFeatureEnabled(def.Key, on);
            }
        }

        void ApplyFeatureStateToSwitches()
        {
            foreach (KeyValuePair<FeatureId, UiSwitch> kv in _toggles)
            {
                FeatureDefinition def = FeatureRegistry.Get(kv.Key);
                if (def == null || !def.Implemented || kv.Value == null) continue;
                bool on = FeatureSettings.IsFeatureEnabled(def);
                if (kv.Value.Checked == on) continue;
                _suppressFeatureEvents = true;
                try { kv.Value.Checked = on; } catch { }
                _suppressFeatureEvents = false;
            }
        }

        void PostUi(Action action)
        {
            if (action == null) return;
            if (_canvas == null || _canvas.IsDisposed) return;
            try
            {
                if (_canvas.InvokeRequired) _canvas.BeginInvoke(action);
                else action();
            }
            catch { }
        }

        void RefreshReadyBadge()
        {
            if (_badgeReady == null) return;
            int implemented = 0;
            foreach (FeatureDefinition def in FeatureRegistry.All) if (def.Implemented) implemented++;
            _badgeReady.Text = "可用 " + implemented + " / " + FeatureRegistry.All.Count;
            _badgeReady.ForeColor = implemented > 0 ? C(ACC) : C(SUB);
            _badgeReady.BackColor = implemented > 0 ? C(0x14231D) : C(INPUT);
            _badgeReady.BorderColor = implemented > 0 ? C(0x2A6B59) : C(BORDER);
        }

        public void OnConnected(Bridge bridge)
        {
            RefreshCaps();
            PostUi(delegate
            {
                ApplyFeatureStateToSwitches();
                FeatureDefinition rq = FeatureRegistry.Get(FeatureId.ResearchQueue);
                bool rqOn = rq != null && FeatureSettings.IsFeatureEnabled(rq);
                _researchService.OnConnected(bridge, rqOn);
                FeatureDefinition g = FeatureRegistry.Get(FeatureId.GeyserTooltip);
                if (g != null && FeatureSettings.IsFeatureEnabled(g)) StartGeyserTooltip(false);
                foreach (FeatureId oid in OverlayFeatureIds)
                {
                    FeatureDefinition od = FeatureRegistry.Get(oid);
                    if (od != null && FeatureSettings.IsFeatureEnabled(od)) StartOverlayFeature(oid, false);
                }
                RefreshResearchBadge();
                RefreshDupeProfilesBadge();
                RefreshLogisticsBadges();
                RefreshOverlayBadges();
                SyncImmigrantsWatcher();
                _logistics.SyncMaskAsync();
            });
        }

        public void OnDisconnected()
        {
            _caps = null;
            SetCapsText("● 未连接（进入存档后自动探测）", SUB);
            PostUi(delegate { ResetFeatureLifecycle("连接断开"); });
        }

        void RefreshCaps()
        {
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            if (bridge == null)
            {
                SetCapsText("● 未连接（进入存档后自动探测）", SUB);
                return;
            }
            string resp = null;
            try { resp = bridge.Cmd("CAPS", 600, 2500); }
            catch { }
            _caps = BridgeCapabilities.Parse(resp);
            if (string.IsNullOrEmpty(resp) || !resp.StartsWith("OK"))
            {
                SetCapsText(TrainerL10n.T("● 游戏连接暂未就绪", "● Game connection not ready"), WARN);
                return;
            }
            string text;
            if (_caps.InSave && _caps.HelperReady)
                text = "● 游戏已连接 · 存档就绪 · 辅助功能可用";
            else if (_caps.HelperReady)
                text = "● 游戏已连接 · 等待进入存档";
            else
                text = "● 正在初始化游戏连接…";
            SetCapsText(text, (_caps.InSave && _caps.HelperReady) ? ACC : WARN);
        }

        void SetCapsText(string text, int rgb)
        {
            if (_lblCaps == null) return;
            if (_lblCaps.InvokeRequired)
            {
                try { _lblCaps.BeginInvoke((Action)(() => { _lblCaps.Text = text; _lblCaps.ForeColor = C(rgb); })); }
                catch { }
                return;
            }
            _lblCaps.Text = text;
            _lblCaps.ForeColor = C(rgb);
        }
    }
}
