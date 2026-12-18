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

        const int CAM_ROW = 26;          // 固定镜头行起始 Y（卡内坐标）

        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        readonly Action _openFavorites;
        readonly Action<FeatureId> _openFeature;
        readonly Func<int> _getGamePid;
        readonly Dictionary<FeatureId, UiSwitch> _toggles = new Dictionary<FeatureId, UiSwitch>();
        readonly GeyserTooltipService _geyserService;
        readonly CameraPanController _cameraPan;
        readonly ImmigrantsService _immigrants;
        readonly LogisticsService _logistics;
        readonly ToolTip _tip = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300, ShowAlways = true };

        Panel _canvas;
        Label _lblCaps;
        UiBadge _badgeFav;
        UiBadge _badgeReady;
        UiBadge _badgeDupeProfiles;
        UiBadge _badgeNoManual;
        UiBadge _badgeEffSupply;
        BridgeCapabilities _caps;

        // 固定镜头偏移 UI
        UiSwitch _swCamera;
        TrackBar _trkCamX, _trkCamY;
        Label _lblCamX, _lblCamY, _lblCamStatus;
        UiBadge _badgeCam;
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

        public ImmigrantsService Immigrants { get { return _immigrants; } }
        public LogisticsService Logistics { get { return _logistics; } }

        public FeaturePage(Func<Bridge> getBridge, Action<string> log, Action openFavorites, Action<FeatureId> openFeature, Func<int> getGamePid = null)
        {
            _getBridge = getBridge;
            _log = log;
            _openFavorites = openFavorites;
            _openFeature = openFeature;
            _getGamePid = getGamePid;
            _geyserService = new GeyserTooltipService(getBridge, log);
            _cameraPan = new CameraPanController(getBridge, log);
            _immigrants = new ImmigrantsService(getBridge, log);
            _logistics = new LogisticsService(getBridge, log);
            _cameraPan.Changed += OnCameraChanged;
            FavoriteResources.Changed += OnFavoritesChanged;
            FeatureRuntime.SaveChanged += OnSaveChanged;
            DupeProfileStore.Changed += OnDupeProfileStoreChanged;
            LogisticsStore.Changed += OnLogisticsStoreChanged;
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        public void BuildInto(Panel canvas)
        {
            _canvas = canvas;

            // ---------- 页头 ----------
            Label title = new Label
            {
                Text = "工坊功能",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold),
                Location = new Point(16, 6),
                Size = new Size(240, 34)
            };
            canvas.Controls.Add(title);

            Label sub = new Label
            {
                Text = "社区 Mod 行为规格自研实现 · 不装 Mod · 不引 Harmony · 进入存档后自动探测桥接能力",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.75F),
                Location = new Point(18, 40),
                Size = new Size(560, 20)
            };
            canvas.Controls.Add(sub);

            _badgeReady = new UiBadge
            {
                Text = "可用 0 / 12",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.75F, FontStyle.Bold),
                Location = new Point(628, 14),
                Size = new Size(188, 28)
            };
            canvas.Controls.Add(_badgeReady);

            // ---------- 能力握手 ----------
            UiCard gCaps = Card("桥接能力握手（CAPS）", 16, 72, 800, 84);
            _lblCaps = new Label
            {
                Text = "● 未连接（进入存档后自动探测）",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 8.75F),
                Location = new Point(16, 26),
                Size = new Size(640, 28),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                AutoEllipsis = true
            };
            gCaps.Controls.Add(_lblCaps);

            UiButton btnRefresh = Btn("重新探测", 664, 24, 120, 30, false);
            btnRefresh.Click += (s, e) => RefreshCaps();
            gCaps.Controls.Add(btnRefresh);
            canvas.Controls.Add(gCaps);

            // ---------- 科研与元素 ----------
            UiCard gResearch = Card("科研与元素", 16, 168, 800, 132);
            AddRow(gResearch, 26, FeatureId.ResearchQueue);
            AddRow(gResearch, 58, FeatureId.GeyserTooltip);
            AddFavRow(gResearch, 90);
            canvas.Controls.Add(gResearch);

            // ---------- 物流与补给 ----------
            UiCard gLogistics = Card("物流与补给", 16, 310, 800, 100);
            AddRow(gLogistics, 26, FeatureId.NoManualDelivery);
            AddRow(gLogistics, 58, FeatureId.EfficientSupply);
            canvas.Controls.Add(gLogistics);

            // ---------- 复制人与打印舱 ----------
            UiCard gDupe = Card("复制人与打印舱", 16, 420, 800, 100);
            AddRow(gDupe, 26, FeatureId.DupeProfiles);
            AddRow(gDupe, 58, FeatureId.ImmigrantsReroll);
            canvas.Controls.Add(gDupe);

            // ---------- 镜头与覆盖层 ----------
            UiCard gOverlay = Card("镜头与覆盖层", 16, 530, 800, 236);
            AddCameraRow(gOverlay);
            AddRow(gOverlay, 104, FeatureId.BetterInfoCards);
            AddRow(gOverlay, 136, FeatureId.GasOverlay);
            AddRow(gOverlay, 168, FeatureId.MapOverlay);
            AddRow(gOverlay, 200, FeatureId.AutomationOverlay);
            canvas.Controls.Add(gOverlay);

            RefreshReadyBadge();
            RefreshFavBadge();
            RefreshCameraUi();
            ApplyFeatureStateToSwitches();

            // 程序退出时释放相机轮询计时器（提示窗由 Owner 自动关闭）
            Form owner = canvas.FindForm();
            if (owner != null)
            {
                owner.FormClosing += delegate
                {
                    try { DupeProfileStore.Changed -= OnDupeProfileStoreChanged; } catch { }
                    try { LogisticsStore.Changed -= OnLogisticsStoreChanged; } catch { }
                    try { StopGeyserTooltip(false); } catch { }
                    try { StopAllOverlays(false); } catch { }
                    try { _cameraPan.Dispose(); } catch { }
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

            UiSwitch sw = new UiSwitch
            {
                Location = new Point(16, y + 4),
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

            card.Controls.Add(new Label
            {
                Text = def.Name,
                ForeColor = C(def.Implemented ? TXT : 0xC7CEDA),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9.25F),
                Location = new Point(66, y + 3),
                Size = new Size(170, 22)
            });
            card.Controls.Add(Lbl(def.Description, 242, y + 3, 288, SUB));

            UiBadge badge = new UiBadge
            {
                Text = def.Implemented ? "可用" : "规划中",
                ForeColor = def.Implemented ? C(ACC) : C(SUB),
                BackColor = def.Implemented ? C(0x173B33) : C(INPUT),
                BorderColor = def.Implemented ? C(0x2A6B59) : C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(534, y + 1),
                Size = new Size(92, 24)
            };
            card.Controls.Add(badge);
            if (id == FeatureId.DupeProfiles)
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
            else if (IsOverlayFeature(id))
            {
                _overlayBadges[id] = badge;
                RefreshOverlayBadges();
            }

            if (def.Implemented && id != FeatureId.FavoriteResources)
            {
                UiButton bOpen = Btn("打开…", 640, y, 144, 26, false);
                bOpen.Click += (s, e) => OpenFeature(id);
                card.Controls.Add(bOpen);
            }
        }

        void AddFavRow(UiCard card, int y)
        {
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.FavoriteResources);
            if (def == null) return;

            UiSwitch sw = new UiSwitch
            {
                Location = new Point(16, y + 4),
                Size = new Size(40, 20),
                Checked = FeatureSettings.IsFeatureEnabled(def)
            };
            sw.CheckedChanged += (s, e) =>
            {
                if (_suppressFeatureEvents) return;
                FeatureSettings.SetFeatureEnabled(def.Key, sw.Checked);
                if (_log != null) _log("[工坊] 收藏资源" + (sw.Checked ? " 已开启" : " 已关闭"));
            };
            card.Controls.Add(sw);
            _toggles[FeatureId.FavoriteResources] = sw;

            card.Controls.Add(new Label
            {
                Text = def.Name,
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9.25F),
                Location = new Point(66, y + 3),
                Size = new Size(170, 22)
            });
            card.Controls.Add(Lbl(def.Description, 242, y + 3, 288, SUB));

            _badgeFav = new UiBadge
            {
                Text = "已收藏 0",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(534, y + 1),
                Size = new Size(92, 24)
            };
            card.Controls.Add(_badgeFav);

            UiButton bOpen = Btn("管理收藏…", 640, y, 144, 26, true);
            bOpen.Click += (s, e) => { if (_openFavorites != null) _openFavorites(); };
            card.Controls.Add(bOpen);
        }

        // ---------- 固定镜头偏移行（开关 + X/Y 滑块 + 归零 + 状态徽章） ----------

        void AddCameraRow(UiCard card)
        {
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.FixedCameraPan);
            if (def == null) return;
            int y = CAM_ROW;

            _swCamera = new UiSwitch
            {
                Location = new Point(16, y + 4),
                Size = new Size(40, 20),
                Enabled = def.Implemented,
                Checked = def.Implemented && FeatureSettings.IsFeatureEnabled(def)
            };
            _swCamera.CheckedChanged += OnCameraSwitchChanged;
            card.Controls.Add(_swCamera);
            _toggles[FeatureId.FixedCameraPan] = _swCamera;

            card.Controls.Add(new Label
            {
                Text = def.Name,
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9.25F),
                Location = new Point(66, y + 3),
                Size = new Size(114, 22)
            });
            card.Controls.Add(Lbl("锁定镜头并整体平移视野（X/Y 各 ±20 格，0.5 步进）", 180, y + 3, 344, SUB));

            _badgeCam = new UiBadge
            {
                Text = "未开启",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(534, y + 1),
                Size = new Size(150, 24)
            };
            card.Controls.Add(_badgeCam);

            int sy = y + 32;
            card.Controls.Add(Lbl("X", 66, sy + 2, 20, SUB));
            _trkCamX = new TrackBar
            {
                Minimum = -40,
                Maximum = 40,
                TickStyle = TickStyle.None,
                SmallChange = 1,
                LargeChange = 4,
                Location = new Point(86, sy - 6),
                Size = new Size(206, 32),
                Value = 0,
                BackColor = C(INPUT)
            };
            _trkCamX.ValueChanged += OnCameraSliderChanged;
            card.Controls.Add(_trkCamX);
            _lblCamX = new Label
            {
                Text = "0.0",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(296, sy + 2),
                Size = new Size(44, 20)
            };
            card.Controls.Add(_lblCamX);

            card.Controls.Add(Lbl("Y", 350, sy + 2, 20, SUB));
            _trkCamY = new TrackBar
            {
                Minimum = -40,
                Maximum = 40,
                TickStyle = TickStyle.None,
                SmallChange = 1,
                LargeChange = 4,
                Location = new Point(370, sy - 6),
                Size = new Size(206, 32),
                Value = 0,
                BackColor = C(INPUT)
            };
            _trkCamY.ValueChanged += OnCameraSliderChanged;
            card.Controls.Add(_trkCamY);
            _lblCamY = new Label
            {
                Text = "0.0",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(580, sy + 2),
                Size = new Size(44, 20)
            };
            card.Controls.Add(_lblCamY);

            UiButton bZero = Btn("偏移归零", 690, sy - 2, 94, 26, false);
            bZero.Click += (s, e) => ZeroCameraOffset();
            card.Controls.Add(bZero);

            _lblCamStatus = new Label
            {
                Text = "未开启",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(66, y + 60),
                Size = new Size(718, 18),
                AutoEllipsis = true
            };
            card.Controls.Add(_lblCamStatus);
        }

        void OnCameraSwitchChanged(object sender, EventArgs e)
        {
            if (_suppressFeatureEvents) return;
            FeatureDefinition def = FeatureRegistry.Get(FeatureId.FixedCameraPan);
            if (def == null) return;
            bool on = _swCamera.Checked;
            FeatureSettings.SetFeatureEnabled(def.Key, on);
            if (on)
            {
                bool ok = _cameraPan.Enable();
                if (!ok)
                {
                    SetFeatureSwitch(FeatureId.FixedCameraPan, false, true);
                }
                else if (_log != null)
                {
                    _log("[工坊] 固定镜头偏移 已开启（X " + Fmt(_cameraPan.OffsetX) + " / Y " + Fmt(_cameraPan.OffsetY) + "）");
                }
            }
            else
            {
                _cameraPan.Disable(true);
            }
            RefreshCameraUi();
        }

        void OnCameraSliderChanged(object sender, EventArgs e)
        {
            if (_suppressFeatureEvents) return;
            float dx = _trkCamX.Value * CameraPanController.OffsetStepCells;
            float dy = _trkCamY.Value * CameraPanController.OffsetStepCells;
            if (_lblCamX != null) _lblCamX.Text = Fmt(dx);
            if (_lblCamY != null) _lblCamY.Text = Fmt(dy);
            _cameraPan.SetOffset(dx, dy);
            RefreshCameraUi();
        }

        void ZeroCameraOffset()
        {
            _suppressFeatureEvents = true;
            try
            {
                if (_trkCamX != null) _trkCamX.Value = 0;
                if (_trkCamY != null) _trkCamY.Value = 0;
            }
            catch { }
            _suppressFeatureEvents = false;
            if (_lblCamX != null) _lblCamX.Text = "0.0";
            if (_lblCamY != null) _lblCamY.Text = "0.0";
            _cameraPan.SetOffset(0f, 0f);
            RefreshCameraUi();
        }

        void OnCameraChanged()
        {
            PostUi(RefreshCameraUi);
        }

        void RefreshCameraUi()
        {
            if (_badgeCam == null) return;
            bool on = _cameraPan.Enabled;
            bool unsupported = _cameraPan.Unsupported;
            _badgeCam.Text = unsupported ? "本版本不支持" : _cameraPan.BadgeText;
            _badgeCam.ForeColor = unsupported ? C(WARN) : (on ? C(ACC) : C(SUB));
            _badgeCam.BackColor = on ? C(0x173B33) : C(INPUT);
            _badgeCam.BorderColor = on ? C(0x2A6B59) : C(BORDER);
            if (_lblCamStatus != null)
            {
                _lblCamStatus.Text = _cameraPan.StatusText;
                _lblCamStatus.ForeColor = on ? C(ACC) : (unsupported ? C(WARN) : C(SUB));
            }
            if (_swCamera != null && _swCamera.Checked != on)
            {
                _suppressFeatureEvents = true;
                try { _swCamera.Checked = on; } catch { }
                _suppressFeatureEvents = false;
                if (!on && _cameraPan.AutoStopped)
                {
                    FeatureDefinition def = FeatureRegistry.Get(FeatureId.FixedCameraPan);
                    if (def != null) FeatureSettings.SetFeatureEnabled(def.Key, false);
                    _cameraPan.ClearAutoStopped();
                }
            }
            else if (_cameraPan.AutoStopped)
            {
                _cameraPan.ClearAutoStopped();
            }
        }

        static string Fmt(float v)
        {
            if (v > 0.05f) return "+" + v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            if (v < -0.05f) return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            return "0.0";
        }

        // ---------- 功能开关联动（启动/停止） ----------

        void OnFeatureToggled(FeatureId id, bool on)
        {
            if (id == FeatureId.GeyserTooltip)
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
                _badgeEffSupply.Text = onEff ? "运行中" : "未开启";
                _badgeEffSupply.ForeColor = C(onEff ? ACC : SUB);
                _badgeEffSupply.BackColor = C(onEff ? 0x173B33 : INPUT);
                _badgeEffSupply.BorderColor = C(onEff ? 0x2A6B59 : BORDER);
                _tip.SetToolTip(_badgeEffSupply, "打开右侧「打开…」可调整补货阈值、滞回防抖与排除建筑");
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
                    if (od != null && FeatureSettings.IsFeatureEnabled(od)) StartOverlayFeature(oid);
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

        void StartGeyserTooltip()
        {
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            if (bridge == null)
            {
                if (_log != null) _log("[工坊] 喷泉提示：未连接（进入存档后再开启）");
                SetFeatureSwitch(FeatureId.GeyserTooltip, false, true);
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
            if (_log != null) _log("[工坊] 喷泉提示：" + msg + "，已自动关闭");
            StopGeyserTooltip(true);
        }

        void StartOverlayFeature(FeatureId id)
        {
            if (!IsOverlayFeature(id)) return;
            FeatureDefinition def = FeatureRegistry.Get(id);
            string title = def != null ? def.Name : id.ToString();
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            if (bridge == null)
            {
                if (_log != null) _log("[工坊] " + title + "：未连接（进入存档后再开启）");
                SetFeatureSwitch(id, false, true);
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
            if (id == FeatureId.FixedCameraPan)
                return _cameraPan.Enabled;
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
            if (_log != null) _log("[工坊] " + title + "：" + msg + "，已自动关闭");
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
                _tip.SetToolTip(badge, "开启左侧开关或点右侧「打开…」即可启停此只读覆盖层");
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
            bool camOn = _cameraPan.Enabled;
            _cameraPan.ResetForSaveChange(reason);
            if (camOn) SetFeatureSwitch(FeatureId.FixedCameraPan, false, true);
            ResetCameraSliders();
            RefreshCameraUi();
            _immigrants.ResetForSaveChange(reason);
            _logistics.ResetForSaveChange(reason);
            int closedOverlays = StopAllOverlays(true);
            RefreshDupeProfilesBadge();
            RefreshLogisticsBadges();
            RefreshOverlayBadges();
            if (geyserOn && _log != null) _log("[工坊] 喷泉提示已关闭（" + reason + "，缓存失效）");
            if (closedOverlays > 0 && _log != null) _log("[工坊] 已关闭 " + closedOverlays + " 个只读覆盖层（" + reason + "）");
            if (camOn && _log != null) _log("[工坊] 固定镜头偏移已清零（" + reason + "）");
        }

        // 换档后把滑块与数值标签复位到 0（不触发下发）
        void ResetCameraSliders()
        {
            _suppressFeatureEvents = true;
            try
            {
                if (_trkCamX != null) _trkCamX.Value = 0;
                if (_trkCamY != null) _trkCamY.Value = 0;
            }
            catch { }
            _suppressFeatureEvents = false;
            if (_lblCamX != null) _lblCamX.Text = "0.0";
            if (_lblCamY != null) _lblCamY.Text = "0.0";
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

        void OnFavoritesChanged()
        {
            if (_canvas == null || _canvas.IsDisposed) return;
            try
            {
                if (_canvas.InvokeRequired) _canvas.BeginInvoke((Action)RefreshFavBadge);
                else RefreshFavBadge();
            }
            catch { }
        }

        void RefreshFavBadge()
        {
            if (_badgeFav == null) return;
            int n = FavoriteResources.Count;
            _badgeFav.Text = "已收藏 " + n;
            _badgeFav.ForeColor = n > 0 ? C(ACC) : C(SUB);
            _badgeFav.BackColor = n > 0 ? C(0x173B33) : C(INPUT);
            _badgeFav.BorderColor = n > 0 ? C(0x2A6B59) : C(BORDER);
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
                FeatureDefinition g = FeatureRegistry.Get(FeatureId.GeyserTooltip);
                if (g != null && FeatureSettings.IsFeatureEnabled(g)) StartGeyserTooltip();
                FeatureDefinition c = FeatureRegistry.Get(FeatureId.FixedCameraPan);
                if (c != null && FeatureSettings.IsFeatureEnabled(c) && !_cameraPan.Enabled)
                {
                    _cameraPan.Enable();
                    RefreshCameraUi();
                }
                foreach (FeatureId oid in OverlayFeatureIds)
                {
                    FeatureDefinition od = FeatureRegistry.Get(oid);
                    if (od != null && FeatureSettings.IsFeatureEnabled(od)) StartOverlayFeature(oid);
                }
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
                SetCapsText("● 能力探测失败：" + (string.IsNullOrEmpty(resp) ? "无响应" : resp), WARN);
                return;
            }
            string text = string.Format(
                "proto {0} · 主线程队列 {1} · 主线程钩子 {2} · Helper {3} · 存档 {4} · 桥接功能 {5}",
                _caps.Proto, Yn(_caps.QueueReady), Yn(_caps.HookReady), Yn(_caps.HelperReady), Yn(_caps.InSave),
                _caps.Features.Length == 0 ? "无" : string.Join(",", _caps.Features));
            SetCapsText("● " + text, ACC);
        }

        static string Yn(bool v) { return v ? "是" : "否"; }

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
