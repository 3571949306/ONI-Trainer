using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using ONITrainer.Features;
using ONITrainer.Ui;

namespace ONITrainer
{
    internal sealed class OverlayHostContext
    {
        public Func<int> GetGamePid { get; set; }
        public Func<bool> IsReady { get; set; }
        public Func<string> GetStatusText { get; set; }
        public Func<int> GetCurrentSpeed { get; set; }
        public Func<string> GetCurrentElement { get; set; }
        public Func<bool> GetStressActive { get; set; }
        public Func<bool> GetMoraleActive { get; set; }
        public Func<bool> GetMoraleExpActive { get; set; }
        public Func<int> GetWorkSpeedBonus { get; set; }
        public Func<int> GetSurvivalMask { get; set; }
        public Func<bool> GetPrintPodLock { get; set; }
        public Func<FeatureId, bool> IsWorkshopFeatureOn { get; set; }

        public Action<int> ApplySpeed { get; set; }
        public Action ToggleStress { get; set; }
        public Action ToggleMorale { get; set; }
        public Action ToggleMoraleExp { get; set; }
        public Action<int> ToggleWorkSpeed { get; set; }
        public Action<int> ToggleSurvivalBit { get; set; }
        public Action ToggleAllSurvival { get; set; }
        public Action TogglePrintPodLock { get; set; }
        public Action PrintPodNow { get; set; }
        public Action SurvivalNow { get; set; }
        public Action TechAll { get; set; }
        public Action<bool> Skill { get; set; }
        public Action RevealAll { get; set; }
        public Action StudyAllGeysers { get; set; }
        public Action CycleElement { get; set; }
        public Action SpawnAtCursor { get; set; }
        public Action<string, string> RunCellTool { get; set; }
        public Action UndoCell { get; set; }
        public Action MergeDebrisQuick { get; set; }
        public Action<FeatureId> ToggleWorkshopFeature { get; set; }
        public Action CloseAllWorkshopOverlays { get; set; }
        public Action OpenImmigrantsReroll { get; set; }
        public Action OpenDupeEditor { get; set; }
        public Action OpenResearchQueue { get; set; }
        public Action ShowMainWindow { get; set; }
    }

    public sealed class OverlayForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;

        static readonly int[] OpacityPresets = { 20, 35, 50, 70, 85 };

        readonly OverlayHostContext _ctx;
        readonly Font _fontCap = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold);
        readonly Font _fontSm = new Font("Microsoft YaHei UI", 8F);
        readonly Font _fontChip = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
        readonly Timer _refreshTimer;
        readonly Timer _fadeTimer;
        readonly OverlayTopMostGuard _topGuard;

        Panel _capsuleRoot;
        Panel _capsuleDot;
        Label _lblCapsule;
        OverlayChipButton _btnCapExpand;

        Panel _expandedRoot;
        Panel _expHeader;
        Panel _expDot;
        Label _lblExpTitle;
        OverlayChipButton _btnAlpha, _btnClickThrough, _btnCollapse, _btnHide;

        readonly OverlayChipButton[] _tabBtns = new OverlayChipButton[4];
        readonly Panel[] _tabPages = new Panel[4];

        // Tab 0: 常用
        readonly OverlayChipButton[] _btnSpeeds = new OverlayChipButton[5];
        readonly int[] _speedVals = { 1, 3, 5, 10, 20 };
        OverlayChipButton _btnStress, _btnMorale, _btnMoraleExp, _btnWork50;

        // Tab 1: 复制
        readonly OverlayChipButton[] _btnSurvBits = new OverlayChipButton[5];
        OverlayChipButton _btnSurvAll, _btnPrintLock, _btnWork200;

        // Tab 2: 世界
        OverlayChipButton _btnElement;

        // Tab 3: 工坊
        OverlayChipButton _btnInfoCard, _btnGeyserTip, _btnNoManual, _btnEffSupply;
        OverlayChipButton _btnCamPan, _btnGasOv, _btnMapOv, _btnAutoOv;

        Label _lblToast;
        ContextMenuStrip _ctxMenu;

        Size _collapsedSize;
        Size _expandedSize;
        bool _expanded;
        bool _clickThrough;
        int _activeTab;
        bool _initialPositioned;
        bool _menuOpen;
        bool _closing;
        Action _langHandler;
        int _leaveTicks;
        DateTime _toastUntilUtc = DateTime.MinValue;
        bool _toastErr;
        string _toastText = "";
        int _capsuleRadius = 11;
        int _drawerRadius = 8;

        public bool IsExpanded { get { return _expanded; } }
        public bool IsClickThrough { get { return _clickThrough; } }
        public int ActiveTabIndex { get { return _activeTab; } }

        internal OverlayForm(OverlayHostContext ctx)
        {
            _ctx = ctx ?? new OverlayHostContext();

            Text = "ONI Trainer Overlay";
            ClientSize = new Size(108, 26);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = C(CARD);
            ForeColor = C(TXT);
            Font = _fontSm;
            Opacity = Math.Max(0.15, Math.Min(0.95, TrainerSettings.OverlayIdleOpacity / 100.0));

            BuildUI();
            DpiHelper.ScaleLayout(this);
            TrainerL10n.AttachMenuStrip(_ctxMenu);
            _langHandler = OnLanguageChanged;
            TrainerSettings.LanguageChanged += _langHandler;

            float scale = DpiHelper.GetDpiScale(this);
            _capsuleRadius = Math.Max(8, (int)Math.Round(11 * scale));
            _drawerRadius = Math.Max(6, (int)Math.Round(8 * scale));

            _collapsedSize = _capsuleRoot.Size;
            _expandedSize = _expandedRoot.Size;
            ClientSize = _collapsedSize;

            _topGuard = new OverlayTopMostGuard(this, () => _ctx.GetGamePid != null ? _ctx.GetGamePid() : 0, true);
            _topGuard.HideOutsideGame = () => TrainerSettings.OverlayHideOutsideGame;

            _refreshTimer = new Timer { Interval = 400 };
            _refreshTimer.Tick += (s, e) => RefreshState();
            _refreshTimer.Start();

            _fadeTimer = new Timer { Interval = 60 };
            _fadeTimer.Tick += (s, e) => StepFade();
            _fadeTimer.Start();

            PlaceInitial();
            OverlayWin32.ApplyRoundedRegion(this, _capsuleRadius);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= OverlayWin32.WS_EX_LAYERED |
                              OverlayWin32.WS_EX_TOPMOST |
                              OverlayWin32.WS_EX_NOACTIVATE |
                              OverlayWin32.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            BuildCapsule();
            BuildExpandedDrawer();
            BuildContextMenu();
            WireWheelRecursive(this);
        }

        void BuildCapsule()
        {
            _capsuleRoot = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(108, 26),
                BackColor = C(CARD)
            };

            _capsuleDot = MakeDotPanel(8, 9);
            _capsuleRoot.Controls.Add(_capsuleDot);

            _lblCapsule = new Label
            {
                Text = "ONI 1x",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontCap,
                Location = new Point(19, 3),
                Size = new Size(63, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Cursor = Cursors.SizeAll
            };
            _capsuleRoot.Controls.Add(_lblCapsule);

            _btnCapExpand = MakeChip("▾", 83, 3, 21, 20);
            _btnCapExpand.Click += (s, e) => ToggleExpanded(false);
            _capsuleRoot.Controls.Add(_btnCapExpand);

            AttachDragWithSnap(_capsuleRoot);
            AttachDragWithSnap(_lblCapsule);
            AttachDragWithSnap(_capsuleDot);

            _lblCapsule.DoubleClick += (s, e) => ToggleExpanded(false);
            _capsuleRoot.DoubleClick += (s, e) => ToggleExpanded(false);
            _capsuleRoot.MouseUp += OnSurfaceMouseUp;
            _lblCapsule.MouseUp += OnSurfaceMouseUp;

            Controls.Add(_capsuleRoot);
        }

        void BuildExpandedDrawer()
        {
            _expandedRoot = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(268, 214),
                BackColor = C(BG),
                Visible = false
            };

            // 顶栏 26px
            _expHeader = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(268, 26),
                BackColor = C(CARD)
            };

            _expDot = MakeDotPanel(8, 9);
            _expHeader.Controls.Add(_expDot);

            _lblExpTitle = new Label
            {
                Text = "ONI · 未连接",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontCap,
                Location = new Point(19, 3),
                Size = new Size(102, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Cursor = Cursors.SizeAll
            };
            _expHeader.Controls.Add(_lblExpTitle);

            _btnAlpha = MakeChip("透" + TrainerSettings.OverlayIdleOpacity + "%", 124, 3, 44, 20);
            _btnAlpha.Click += (s, e) => CycleIdleOpacity();
            _expHeader.Controls.Add(_btnAlpha);

            _btnClickThrough = MakeChip("穿透", 171, 3, 40, 20);
            _btnClickThrough.Click += (s, e) => ToggleClickThrough();
            _expHeader.Controls.Add(_btnClickThrough);

            _btnCollapse = MakeChip("▴", 214, 3, 23, 20);
            _btnCollapse.Click += (s, e) => SetExpanded(false);
            _expHeader.Controls.Add(_btnCollapse);

            _btnHide = MakeChip("×", 240, 3, 23, 20);
            _btnHide.Click += (s, e) => HideOverlay();
            _expHeader.Controls.Add(_btnHide);

            AttachDragWithSnap(_expHeader);
            AttachDragWithSnap(_lblExpTitle);
            AttachDragWithSnap(_expDot);
            _expHeader.MouseUp += OnSurfaceMouseUp;
            _lblExpTitle.MouseUp += OnSurfaceMouseUp;
            _expandedRoot.Controls.Add(_expHeader);

            // 4 枚分页标签 (y=28, h=22)
            string[] tabNames = { "常用", "复制", "世界", "工坊" };
            int tabW = 63;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                OverlayChipButton tb = MakeChip(tabNames[i], 4 + i * (tabW + 2), 28, tabW, 22);
                tb.Active = (i == 0);
                tb.Click += (s, e) => SelectTab(idx);
                _tabBtns[i] = tb;
                _expandedRoot.Controls.Add(tb);
            }

            // 内容区 (y=54, h=136)
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel
                {
                    Location = new Point(4, 54),
                    Size = new Size(260, 136),
                    BackColor = C(BG),
                    Visible = (i == 0)
                };
                _tabPages[i] = p;
                _expandedRoot.Controls.Add(p);
            }

            BuildTabCommon(_tabPages[0]);
            BuildTabDupe(_tabPages[1]);
            BuildTabWorld(_tabPages[2]);
            BuildTabWorkshop(_tabPages[3]);

            // 底栏微状态条 (y=192, h=20)
            _lblToast = new Label
            {
                Text = "Alt+~ 显隐 · 滚轮调透明度 · Ctrl+Alt+~ 穿透",
                ForeColor = C(SUB),
                BackColor = C(CARD),
                Font = _fontSm,
                Location = new Point(4, 192),
                Size = new Size(260, 19),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 4, 0),
                AutoEllipsis = true
            };
            _expandedRoot.Controls.Add(_lblToast);

            Controls.Add(_expandedRoot);
        }

        void BuildTabCommon(Panel page)
        {
            // Row 1: 倍速
            for (int i = 0; i < _speedVals.Length; i++)
            {
                int spd = _speedVals[i];
                OverlayChipButton b = MakeChip(spd + "x", 2 + i * 52, 4, 49, 26);
                b.Click += (s, e) => RunAction(() => { if (_ctx.ApplySpeed != null) _ctx.ApplySpeed(spd); });
                _btnSpeeds[i] = b;
                page.Controls.Add(b);
            }

            // Row 2: 状态切换芯片
            _btnStress = MakeChip("压力=0", 2, 36, 62, 26);
            _btnStress.Click += (s, e) => RunAction(_ctx.ToggleStress);
            page.Controls.Add(_btnStress);

            _btnMorale = MakeChip("士气+", 67, 36, 62, 26);
            _btnMorale.Click += (s, e) => RunAction(_ctx.ToggleMorale);
            page.Controls.Add(_btnMorale);

            _btnMoraleExp = MakeChip("需求=0", 132, 36, 62, 26);
            _btnMoraleExp.Click += (s, e) => RunAction(_ctx.ToggleMoraleExp);
            page.Controls.Add(_btnMoraleExp);

            _btnWork50 = MakeChip("建造+50", 197, 36, 61, 26);
            _btnWork50.Click += (s, e) => RunAction(() => { if (_ctx.ToggleWorkSpeed != null) _ctx.ToggleWorkSpeed(50); });
            page.Controls.Add(_btnWork50);

            // Row 3: 常用立即动作
            OverlayChipButton bPod = MakeChip("立即打印舱", 2, 68, 126, 26, true);
            bPod.Click += (s, e) => RunAction(_ctx.PrintPodNow);
            page.Controls.Add(bPod);

            OverlayChipButton bSurv = MakeChip("补满全员", 132, 68, 126, 26);
            bSurv.Click += (s, e) => RunAction(_ctx.SurvivalNow);
            page.Controls.Add(bSurv);

            // Row 4: 科技与迷雾
            OverlayChipButton bTech = MakeChip("全解锁科技", 2, 100, 126, 26);
            bTech.Click += (s, e) => RunAction(_ctx.TechAll);
            page.Controls.Add(bTech);

            OverlayChipButton bReveal = MakeChip("揭全图迷雾", 132, 100, 126, 26);
            bReveal.Click += (s, e) => RunAction(_ctx.RevealAll);
            page.Controls.Add(bReveal);
        }

        void BuildTabDupe(Panel page)
        {
            string[] row1 = { "不饿/满电", "不困", "不内急" };
            for (int i = 0; i < 3; i++)
            {
                int bit = i;
                OverlayChipButton b = MakeChip(row1[i], 2 + i * 86, 4, 83, 26);
                b.Click += (s, e) => RunAction(() => { if (_ctx.ToggleSurvivalBit != null) _ctx.ToggleSurvivalBit(bit); });
                _btnSurvBits[i] = b;
                page.Controls.Add(b);
            }

            string[] row2 = { "不窒息", "满血抗辐" };
            for (int i = 0; i < 2; i++)
            {
                int bit = i + 3;
                OverlayChipButton b = MakeChip(row2[i], 2 + i * 86, 36, 83, 26);
                b.Click += (s, e) => RunAction(() => { if (_ctx.ToggleSurvivalBit != null) _ctx.ToggleSurvivalBit(bit); });
                _btnSurvBits[bit] = b;
                page.Controls.Add(b);
            }

            _btnSurvAll = MakeChip("5锁全开", 174, 36, 83, 26);
            _btnSurvAll.Click += (s, e) => RunAction(_ctx.ToggleAllSurvival);
            page.Controls.Add(_btnSurvAll);

            _btnPrintLock = MakeChip("无限打印舱", 2, 68, 126, 26);
            _btnPrintLock.Click += (s, e) => RunAction(_ctx.TogglePrintPodLock);
            page.Controls.Add(_btnPrintLock);

            _btnWork200 = MakeChip("极速+200", 132, 68, 126, 26);
            _btnWork200.Click += (s, e) => RunAction(() => { if (_ctx.ToggleWorkSpeed != null) _ctx.ToggleWorkSpeed(200); });
            page.Controls.Add(_btnWork200);

            OverlayChipButton bSk1 = MakeChip("技能+1", 2, 100, 62, 26);
            bSk1.Click += (s, e) => RunAction(() => { if (_ctx.Skill != null) _ctx.Skill(false); });
            page.Controls.Add(bSk1);

            OverlayChipButton bSkAll = MakeChip("全学满", 67, 100, 62, 26);
            bSkAll.Click += (s, e) => RunAction(() => { if (_ctx.Skill != null) _ctx.Skill(true); });
            page.Controls.Add(bSkAll);

            OverlayChipButton bReroll = MakeChip("重抽…", 132, 100, 62, 26);
            bReroll.Click += (s, e) => RunAction(_ctx.OpenImmigrantsReroll, false);
            page.Controls.Add(bReroll);

            OverlayChipButton bAttr = MakeChip("属性…", 197, 100, 61, 26);
            bAttr.Click += (s, e) => RunAction(_ctx.OpenDupeEditor, false);
            page.Controls.Add(bAttr);
        }

        void BuildTabWorld(Panel page)
        {
            _btnElement = MakeChip("F8: 未选择 ↻", 2, 4, 170, 26);
            _btnElement.Click += (s, e) => RunAction(_ctx.CycleElement, false);
            page.Controls.Add(_btnElement);

            OverlayChipButton bSpawn = MakeChip("立即刷", 176, 4, 82, 26, true);
            bSpawn.Click += (s, e) => RunAction(_ctx.SpawnAtCursor);
            page.Controls.Add(bSpawn);

            OverlayChipButton bHeat = MakeChip("+20℃", 2, 36, 49, 26);
            bHeat.Click += (s, e) => RunAction(() => { if (_ctx.RunCellTool != null) _ctx.RunCellTool("CELLTEMP 20", "目标格升温 +20℃"); });
            page.Controls.Add(bHeat);

            OverlayChipButton bCool = MakeChip("-20℃", 54, 36, 49, 26);
            bCool.Click += (s, e) => RunAction(() => { if (_ctx.RunCellTool != null) _ctx.RunCellTool("CELLTEMP -20", "目标格降温 -20℃"); });
            page.Controls.Add(bCool);

            OverlayChipButton bVac = MakeChip("真空", 106, 36, 49, 26);
            bVac.Click += (s, e) => RunAction(() => { if (_ctx.RunCellTool != null) _ctx.RunCellTool("CELLVAC 0", "单格抽真空"); });
            page.Controls.Add(bVac);

            OverlayChipButton bPipe = MakeChip("清管", 158, 36, 49, 26);
            bPipe.Click += (s, e) => RunAction(() => { if (_ctx.RunCellTool != null) _ctx.RunCellTool("CONDUITVAC mixed", "清理杂液/杂气管道"); });
            page.Controls.Add(bPipe);

            OverlayChipButton bUndo = MakeChip("撤销", 210, 36, 48, 26);
            bUndo.Click += (s, e) => RunAction(_ctx.UndoCell);
            page.Controls.Add(bUndo);

            OverlayChipButton bStudy = MakeChip("分析全喷泉", 2, 68, 126, 26);
            bStudy.Click += (s, e) => RunAction(_ctx.StudyAllGeysers);
            page.Controls.Add(bStudy);

            OverlayChipButton bMerge = MakeChip("合并散落物", 132, 68, 126, 26);
            bMerge.Click += (s, e) => RunAction(_ctx.MergeDebrisQuick);
            page.Controls.Add(bMerge);

            page.Controls.Add(new Label
            {
                Text = "悬停游戏格子按 F8 或点上方工具即刻生效",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSm,
                Location = new Point(4, 104),
                Size = new Size(252, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            });
        }

        void BuildTabWorkshop(Panel page)
        {
            _btnInfoCard = MakeWorkshopToggle("信息卡", FeatureId.BetterInfoCards, 2, 4, 62, 26, page);
            _btnGeyserTip = MakeWorkshopToggle("喷泉提示", FeatureId.GeyserTooltip, 67, 4, 62, 26, page);
            _btnNoManual = MakeWorkshopToggle("禁手搬", FeatureId.NoManualDelivery, 132, 4, 62, 26, page);
            _btnEffSupply = MakeWorkshopToggle("高效补给", FeatureId.EfficientSupply, 197, 4, 61, 26, page);

            _btnCamPan = MakeWorkshopToggle("固定镜头", FeatureId.FixedCameraPan, 2, 36, 62, 26, page);
            _btnGasOv = MakeWorkshopToggle("气体图", FeatureId.GasOverlay, 67, 36, 62, 26, page);
            _btnMapOv = MakeWorkshopToggle("实时图", FeatureId.MapOverlay, 132, 36, 62, 26, page);
            _btnAutoOv = MakeWorkshopToggle("自动化", FeatureId.AutomationOverlay, 197, 36, 61, 26, page);

            OverlayChipButton bQueue = MakeChip("研究队列…", 2, 68, 92, 26);
            bQueue.Click += (s, e) => RunAction(_ctx.OpenResearchQueue, false);
            page.Controls.Add(bQueue);

            OverlayChipButton bCloseAll = MakeChip("关全浮层", 97, 68, 82, 26);
            bCloseAll.Click += (s, e) => RunAction(_ctx.CloseAllWorkshopOverlays, false);
            page.Controls.Add(bCloseAll);

            OverlayChipButton bMain = MakeChip("主窗口", 182, 68, 76, 26);
            bMain.Click += (s, e) => RunAction(_ctx.ShowMainWindow, false);
            page.Controls.Add(bMain);

            page.Controls.Add(new Label
            {
                Text = "开关与主窗第5页双向同步 · 绝不抢游戏焦点",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSm,
                Location = new Point(4, 104),
                Size = new Size(252, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            });
        }

        OverlayChipButton MakeWorkshopToggle(string text, FeatureId fid, int x, int y, int w, int h, Panel page)
        {
            OverlayChipButton b = MakeChip(text, x, y, w, h);
            b.Click += (s, e) => RunAction(() =>
            {
                if (_ctx.ToggleWorkshopFeature != null) _ctx.ToggleWorkshopFeature(fid);
            }, false);
            page.Controls.Add(b);
            return b;
        }

        Panel MakeDotPanel(int x, int y)
        {
            Panel dot = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(8, 8),
                BackColor = Color.Transparent,
                Tag = C(SUB)
            };
            dot.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color col = dot.Tag is Color ? (Color)dot.Tag : C(SUB);
                using (SolidBrush br = new SolidBrush(col))
                    e.Graphics.FillEllipse(br, 0, 0, dot.Width - 1, dot.Height - 1);
            };
            return dot;
        }

        OverlayChipButton MakeChip(string text, int x, int y, int w, int h, bool accent = false)
        {
            return new OverlayChipButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontChip,
                Accent = accent
            };
        }

        void BuildContextMenu()
        {
            _ctxMenu = new ContextMenuStrip();
            _ctxMenu.Opened += (s, e) => _menuOpen = true;
            _ctxMenu.Closed += (s, e) =>
            {
                _menuOpen = false;
                if (_topGuard != null) _topGuard.EnsureTopMostNow();
            };

            ToolStripMenuItem miExpand = new ToolStripMenuItem("展开 / 收起快捷面板 (Alt+Z)");
            miExpand.Click += (s, e) => ToggleExpanded(false);
            _ctxMenu.Items.Add(miExpand);

            ToolStripMenuItem miAlpha = new ToolStripMenuItem("待机透明度");
            int[] menuAlphas = { 20, 35, 55, 75 };
            for (int i = 0; i < menuAlphas.Length; i++)
            {
                int pct = menuAlphas[i];
                ToolStripMenuItem sub = new ToolStripMenuItem(pct + "%");
                sub.Click += (s, e) => SetIdleOpacity(pct);
                miAlpha.DropDownItems.Add(sub);
            }
            _ctxMenu.Items.Add(miAlpha);

            ToolStripMenuItem miClickThrough = new ToolStripMenuItem("切换鼠标穿透 (Ctrl+Alt+~)");
            miClickThrough.Click += (s, e) => ToggleClickThrough();
            _ctxMenu.Items.Add(miClickThrough);

            ToolStripMenuItem miAutoFade = new ToolStripMenuItem("离开后自动淡出") { Checked = TrainerSettings.OverlayAutoFade, CheckOnClick = true };
            miAutoFade.CheckedChanged += (s, e) =>
                TrainerSettings.SetOverlayAppearance(TrainerSettings.OverlayIdleOpacity, TrainerSettings.OverlayHoverOpacity,
                    miAutoFade.Checked, TrainerSettings.OverlayAutoCollapse, TrainerSettings.OverlayHideOutsideGame);
            _ctxMenu.Items.Add(miAutoFade);

            ToolStripMenuItem miAutoCollapse = new ToolStripMenuItem("操作后自动收起为胶囊") { Checked = TrainerSettings.OverlayAutoCollapse, CheckOnClick = true };
            miAutoCollapse.CheckedChanged += (s, e) =>
                TrainerSettings.SetOverlayAppearance(TrainerSettings.OverlayIdleOpacity, TrainerSettings.OverlayHoverOpacity,
                    TrainerSettings.OverlayAutoFade, miAutoCollapse.Checked, TrainerSettings.OverlayHideOutsideGame);
            _ctxMenu.Items.Add(miAutoCollapse);

            _ctxMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miDockTop = new ToolStripMenuItem("停靠到顶部居中");
            miDockTop.Click += (s, e) => DockTopCenter(true);
            _ctxMenu.Items.Add(miDockTop);

            ToolStripMenuItem miShowMain = new ToolStripMenuItem("打开修改器主窗口");
            miShowMain.Click += (s, e) => { if (_ctx.ShowMainWindow != null) _ctx.ShowMainWindow(); };
            _ctxMenu.Items.Add(miShowMain);

            ToolStripMenuItem miHide = new ToolStripMenuItem("隐藏浮窗 (Alt+~ 唤回)");
            miHide.Click += (s, e) => HideOverlay();
            _ctxMenu.Items.Add(miHide);
        }

        void OnSurfaceMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || _clickThrough || _ctxMenu == null) return;
            _ctxMenu.Show(Cursor.Position);
        }

        void AttachDragWithSnap(Control ctl)
        {
            OverlayNoActivateDrag.Attach(this, ctl, () => _clickThrough, () =>
            {
                int pid = _ctx.GetGamePid != null ? _ctx.GetGamePid() : 0;
                Location = OverlayWin32.ClampAndSnap(Bounds, 12, pid);
                TrainerSettings.SetOverlayPosition(Location.X, Location.Y);
                if (_topGuard != null) _topGuard.EnsureTopMostNow();
            });
        }

        void WireWheelRecursive(Control c)
        {
            if (c == null) return;
            c.MouseWheel += OnOverlayMouseWheel;
            for (int i = 0; i < c.Controls.Count; i++)
                WireWheelRecursive(c.Controls[i]);
        }

        void OnOverlayMouseWheel(object sender, MouseEventArgs e)
        {
            if (_clickThrough || e.Delta == 0) return;
            int step = e.Delta > 0 ? 5 : -5;
            int next = Math.Max(15, Math.Min(90, TrainerSettings.OverlayIdleOpacity + step));
            SetIdleOpacity(next);
        }

        void CycleIdleOpacity()
        {
            int cur = TrainerSettings.OverlayIdleOpacity;
            int next = OpacityPresets[0];
            for (int i = 0; i < OpacityPresets.Length; i++)
            {
                if (OpacityPresets[i] > cur + 2)
                {
                    next = OpacityPresets[i];
                    break;
                }
            }
            SetIdleOpacity(next);
        }

        void SetIdleOpacity(int pct)
        {
            int clamped = Math.Max(15, Math.Min(90, pct));
            int hover = Math.Max(clamped, TrainerSettings.OverlayHoverOpacity);
            TrainerSettings.SetOverlayAppearance(clamped, hover,
                TrainerSettings.OverlayAutoFade, TrainerSettings.OverlayAutoCollapse, TrainerSettings.OverlayHideOutsideGame);
            if (_btnAlpha != null) _btnAlpha.Text = TrainerL10n.T("透", "Op") + clamped + "%";
            Opacity = clamped / 100.0;
            ShowStatusToast(TrainerL10n.F("待机透明度已设为 {0}%", "Idle opacity set to {0}%", clamped), false);
        }

        void RunAction(Action action, bool allowAutoCollapse = true)
        {
            if (action != null) action();
            RefreshState();
            if (allowAutoCollapse && _expanded && TrainerSettings.OverlayAutoCollapse)
                SetExpanded(false);
        }

        void SelectTab(int index)
        {
            if (index < 0 || index >= 4) return;
            _activeTab = index;
            for (int i = 0; i < 4; i++)
            {
                if (_tabBtns[i] != null) _tabBtns[i].Active = (i == index);
                if (_tabPages[i] != null) _tabPages[i].Visible = (i == index);
            }
            RefreshState();
        }

        public void ToggleExpanded(bool forceShow = false)
        {
            if (forceShow && !Visible)
            {
                ShowNoActivate();
                SetExpanded(true);
                return;
            }
            SetExpanded(!_expanded);
        }

        void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            _capsuleRoot.Visible = !expanded;
            _expandedRoot.Visible = expanded;
            ClientSize = expanded ? _expandedSize : _collapsedSize;
            OverlayWin32.ApplyRoundedRegion(this, expanded ? _drawerRadius : _capsuleRadius);
            ClampToScreen();
            if (_topGuard != null) _topGuard.EnsureTopMostNow();
            RefreshState();
        }

        public void ToggleClickThrough()
        {
            SetClickThrough(!_clickThrough);
        }

        void SetClickThrough(bool enabled)
        {
            _clickThrough = enabled;
            OverlayWin32.SetClickThrough(this, enabled);
            if (_btnClickThrough != null)
            {
                _btnClickThrough.Active = enabled;
                _btnClickThrough.ActiveForeColor = enabled ? C(WARN) : C(ACC);
                _btnClickThrough.ActiveBorderColor = enabled ? C(WARN) : C(ACC);
                _btnClickThrough.Text = enabled ? TrainerL10n.T("已穿透", "Pass✓") : TrainerL10n.T("穿透", "Pass");
            }
            ShowStatusToast(enabled
                ? TrainerL10n.T("已开启鼠标穿透（Ctrl+Alt+~ 关闭）", "Click-through ON (Ctrl+Alt+~ to exit)")
                : TrainerL10n.T("已关闭鼠标穿透", "Click-through OFF"), false);
        }

        public void ShowNoActivate()
        {
            if (_closing || IsDisposed) return;
            OverlayWin32.ShowNoActivateTopMost(this);
            ClampToScreen();
            if (_topGuard != null) _topGuard.EnsureTopMostNow();
            RefreshState();
        }

        public void ToggleVisible()
        {
            if (Visible) HideOverlay();
            else ShowNoActivate();
        }

        void HideOverlay()
        {
            if (_topGuard != null) _topGuard.NotifyUserHidden();
            Hide();
        }

        public void ShowStatusToast(string text, bool isErr)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toastText = text;
            _toastErr = isErr;
            _toastUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
            if (IsHandleCreated && !_closing && !IsDisposed)
            {
                try
                {
                    if (InvokeRequired) BeginInvoke((Action)UpdateToastLabel);
                    else UpdateToastLabel();
                }
                catch { }
            }
        }

        public void ReloadAppearanceFromSettings()
        {
            if (_closing || IsDisposed) return;
            if (_btnAlpha != null)
                _btnAlpha.Text = TrainerL10n.T("透", "Op") + TrainerSettings.OverlayIdleOpacity + "%";
            if (!IsHovering())
                Opacity = TrainerSettings.OverlayIdleOpacity / 100.0;
        }

        void OnLanguageChanged()
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(delegate
                {
                    if (_closing || IsDisposed) return;
                    if (_ctxMenu != null) TrainerL10n.AttachMenuStrip(_ctxMenu);
                    ReloadAppearanceFromSettings();
                    RefreshState();
                }));
            }
            catch { }
        }

        void UpdateToastLabel()
        {
            if (_lblToast == null || _closing || IsDisposed) return;
            if (DateTime.UtcNow <= _toastUntilUtc && !string.IsNullOrEmpty(_toastText))
            {
                _lblToast.Text = _toastText;
                _lblToast.ForeColor = C(_toastErr ? ERR : ACC);
            }
            else
            {
                _lblToast.Text = TrainerL10n.T(
                    "Alt+~ 显隐 · 滚轮调透明度 · Ctrl+Alt+~ 穿透",
                    "Alt+~ Toggle · Wheel Opacity · Ctrl+Alt+~ Pass");
                _lblToast.ForeColor = C(SUB);
            }
        }

        bool IsHovering()
        {
            if (!Visible || _clickThrough) return false;
            try { return Bounds.Contains(Cursor.Position); }
            catch { return false; }
        }

        void StepFade()
        {
            if (_closing || IsDisposed || !IsHandleCreated || !Visible) return;
            double idle = Math.Max(0.15, Math.Min(0.90, TrainerSettings.OverlayIdleOpacity / 100.0));
            double hover = Math.Max(idle, Math.Min(0.98, TrainerSettings.OverlayHoverOpacity / 100.0));
            double target;
            if (_clickThrough)
            {
                target = Math.Min(idle, 0.35);
            }
            else if (_menuOpen || IsHovering())
            {
                _leaveTicks = 0;
                target = TrainerSettings.OverlayAutoFade ? hover : idle;
            }
            else
            {
                if (!TrainerSettings.OverlayAutoFade)
                {
                    target = idle;
                }
                else if (_leaveTicks < 8)
                {
                    _leaveTicks++;
                    return;
                }
                else
                {
                    target = idle;
                }
            }

            double cur = Opacity;
            double diff = target - cur;
            if (Math.Abs(diff) < 0.015)
            {
                if (Math.Abs(diff) > 0.001) Opacity = target;
                return;
            }
            double step = diff > 0 ? Math.Min(diff, 0.12) : Math.Max(diff, -0.05);
            Opacity = Math.Max(0.12, Math.Min(0.98, cur + step));
        }

        void RefreshState()
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            try
            {
                bool ready = _ctx.IsReady != null && _ctx.IsReady();
                string st = _ctx.GetStatusText != null ? _ctx.GetStatusText() : "未连接";
                int spd = _ctx.GetCurrentSpeed != null ? _ctx.GetCurrentSpeed() : 1;

                Color dotCol = ready ? C(ACC) : (st.Contains("存档") ? C(WARN) : C(SUB));
                if (_capsuleDot != null) { _capsuleDot.Tag = dotCol; _capsuleDot.Invalidate(); }
                if (_expDot != null) { _expDot.Tag = dotCol; _expDot.Invalidate(); }

                if (_lblCapsule != null)
                {
                    _lblCapsule.Text = ready ? ("ONI " + spd + "x") : ("ONI · " + (st.Contains("存档") ? TrainerL10n.T("待档", "Save") : TrainerL10n.T("待机", "Idle")));
                    _lblCapsule.ForeColor = ready ? C(TXT) : C(SUB);
                }
                if (_lblExpTitle != null)
                {
                    _lblExpTitle.Text = ready ? ("ONI · " + spd + "x") : ("ONI · " + TrainerL10n.Translate(st));
                    _lblExpTitle.ForeColor = ready ? C(ACC) : C(SUB);
                }
                if (_btnAlpha != null)
                    _btnAlpha.Text = TrainerL10n.T("透", "Op") + TrainerSettings.OverlayIdleOpacity + "%";

                if (_expanded)
                {
                    // Tab 0
                    for (int i = 0; i < _speedVals.Length; i++)
                        if (_btnSpeeds[i] != null) _btnSpeeds[i].Active = ready && spd == _speedVals[i];
                    if (_btnStress != null) _btnStress.Active = ready && _ctx.GetStressActive != null && _ctx.GetStressActive();
                    if (_btnMorale != null) _btnMorale.Active = ready && _ctx.GetMoraleActive != null && _ctx.GetMoraleActive();
                    if (_btnMoraleExp != null) _btnMoraleExp.Active = ready && _ctx.GetMoraleExpActive != null && _ctx.GetMoraleExpActive();

                    int workBonus = _ctx.GetWorkSpeedBonus != null ? _ctx.GetWorkSpeedBonus() : 0;
                    if (_btnWork50 != null) _btnWork50.Active = ready && workBonus == 50;
                    if (_btnWork200 != null) _btnWork200.Active = ready && workBonus == 200;

                    // Tab 1
                    int mask = _ctx.GetSurvivalMask != null ? _ctx.GetSurvivalMask() : 0;
                    for (int i = 0; i < 5; i++)
                        if (_btnSurvBits[i] != null) _btnSurvBits[i].Active = ready && ((mask & (1 << i)) != 0);
                    if (_btnSurvAll != null) _btnSurvAll.Active = ready && (mask == 31);
                    if (_btnPrintLock != null) _btnPrintLock.Active = ready && _ctx.GetPrintPodLock != null && _ctx.GetPrintPodLock();

                    // Tab 2
                    string elem = _ctx.GetCurrentElement != null ? _ctx.GetCurrentElement() : TrainerL10n.T("未选", "None");
                    if (_btnElement != null) _btnElement.Text = "F8: " + elem + " ↻";

                    // Tab 3
                    RefreshWorkshopChip(_btnInfoCard, FeatureId.BetterInfoCards);
                    RefreshWorkshopChip(_btnGeyserTip, FeatureId.GeyserTooltip);
                    RefreshWorkshopChip(_btnNoManual, FeatureId.NoManualDelivery);
                    RefreshWorkshopChip(_btnEffSupply, FeatureId.EfficientSupply);
                    RefreshWorkshopChip(_btnCamPan, FeatureId.FixedCameraPan);
                    RefreshWorkshopChip(_btnGasOv, FeatureId.GasOverlay);
                    RefreshWorkshopChip(_btnMapOv, FeatureId.MapOverlay);
                    RefreshWorkshopChip(_btnAutoOv, FeatureId.AutomationOverlay);

                    UpdateToastLabel();
                }
            }
            catch { }
        }

        void RefreshWorkshopChip(OverlayChipButton btn, FeatureId fid)
        {
            if (btn == null) return;
            bool on = _ctx.IsWorkshopFeatureOn != null && _ctx.IsWorkshopFeatureOn(fid);
            btn.Active = on;
        }

        void PlaceInitial()
        {
            if (_initialPositioned) return;
            _initialPositioned = true;
            int px = TrainerSettings.OverlayPosX;
            int py = TrainerSettings.OverlayPosY;
            if (px >= 0 && py >= 0)
            {
                Rectangle cand = new Rectangle(px, py, Width, Height);
                foreach (Screen scr in Screen.AllScreens)
                {
                    if (scr.WorkingArea.IntersectsWith(cand))
                    {
                        Location = OverlayWin32.ClampAndSnap(cand, 0, 0);
                        return;
                    }
                }
            }
            DockTopCenter(false);
        }

        void DockTopCenter(bool save)
        {
            try
            {
                int pid = _ctx.GetGamePid != null ? _ctx.GetGamePid() : 0;
                Rectangle area;
                if (!OverlayWin32.TryGetGameWindowRect(pid, out area))
                    area = Screen.PrimaryScreen.WorkingArea;
                int x = area.Left + Math.Max(0, (area.Width - Width) / 2);
                int y = area.Top + 6;
                Location = OverlayWin32.ClampAndSnap(new Rectangle(x, y, Width, Height), 0, pid);
                if (save) TrainerSettings.SetOverlayPosition(Location.X, Location.Y);
            }
            catch { }
        }

        void ClampToScreen()
        {
            try
            {
                int pid = _ctx.GetGamePid != null ? _ctx.GetGamePid() : 0;
                Location = OverlayWin32.ClampAndSnap(Bounds, 0, pid);
            }
            catch { }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            OverlayWin32.ApplyRoundedRegion(this, _expanded ? _drawerRadius : _capsuleRadius);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == OverlayWin32.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(OverlayWin32.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            if (_langHandler != null) TrainerSettings.LanguageChanged -= _langHandler;
            try { _refreshTimer.Stop(); _refreshTimer.Dispose(); } catch { }
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
            try { if (_ctxMenu != null) _ctxMenu.Dispose(); } catch { }
            base.OnFormClosing(e);
        }
    }
}
