using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Features;
using ONITrainer.Ui;

namespace ONITrainer
{
    // WinForms 4.8 的 Control.DeviceDpi 在部分高分屏上会缓存成 96（真实 DPI 120/144），
    // 导致 AutoScaleMode.Dpi 布局不缩放而字体按真实 DPI 光栅化 -> 文字被固定
    // 容器截断。手动按真实 DPI 缩放控件 Bounds（不放大 Font，避免双重放大）。
    internal static class DpiHelper
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [StructLayout(LayoutKind.Sequential)]
        struct NativePoint { public int X, Y; }

        static float s_lastScale = 1f;

        static int GetMonitorDpi(Point p)
        {
            try
            {
                NativePoint pt = new NativePoint { X = p.X, Y = p.Y };
                IntPtr monitor = MonitorFromPoint(pt, 1); // MONITOR_DEFAULTTOPRIMARY
                if (monitor == IntPtr.Zero) return 0;
                uint x, y;
                if (GetDpiForMonitor(monitor, 0, out x, out y) == 0 && x >= 96 && x <= 480)
                    return (int)x;
            }
            catch { }
            return 0;
        }

        public static float GetDpiScale()
        {
            if (s_lastScale > 0.01f) return s_lastScale;
            return GetDpiScale(null);
        }

        public static float GetDpiScale(Form f)
        {
            int dpi = 0;
            try
            {
                if (f != null && f.IsHandleCreated)
                    dpi = (int)GetDpiForWindow(f.Handle);
                if (dpi < 96)
                {
                    Point p = Cursor.Position;
                    if (f != null && f.StartPosition == FormStartPosition.CenterScreen)
                    {
                        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                        p = new Point(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2);
                    }
                    dpi = GetMonitorDpi(p);
                }
                if (dpi < 96)
                    dpi = (int)GetDpiForWindow(GetForegroundWindow());
            }
            catch { }
            if (dpi < 96 || dpi > 480)
            {
                dpi = 96;
                try
                {
                    IntPtr hdc = GetDC(IntPtr.Zero);
                    dpi = GetDeviceCaps(hdc, 88);   // LOGPIXELSX
                    ReleaseDC(IntPtr.Zero, hdc);
                }
                catch { }
            }
            return dpi / 96f;
        }

        public static void ScaleLayout(Form f)
        {
            f.AutoScaleMode = AutoScaleMode.None;
            float s = GetDpiScale(f);
            s_lastScale = s;
            ScaleLayoutForScale(f, s);
            OverlayWin32.ApplyDarkWindowChrome(f);
            TrainerL10n.AttachAndApply(f);
        }

        internal static void ScaleBoundsForSubtree(Control root, float s)
        {
            if (root == null || Math.Abs(s - 1f) < 0.01f) return;
            root.Location = new Point((int)Math.Round(root.Left * s), (int)Math.Round(root.Top * s));
            root.Size = new Size((int)Math.Round(root.Width * s), (int)Math.Round(root.Height * s));
            ScaleBounds(root, s, new HashSet<Control>());
        }

        internal static void ScaleLayoutForScale(Form f, float s)
        {
            f.AutoScaleMode = AutoScaleMode.None;
            s_lastScale = s;
            if (Math.Abs(s - 1f) < 0.01f) return;
            int origClientW = f.ClientSize.Width;
            int origClientH = f.ClientSize.Height;
            bool hadMin = (f.MinimumSize.Width > 0 || f.MinimumSize.Height > 0);
            if (hadMin) f.MinimumSize = Size.Empty;

            Dictionary<Control, AnchorStyles> savedAnchors = new Dictionary<Control, AnchorStyles>();
            DetachAnchors(f, savedAnchors, new HashSet<Control>());
            try
            {
                int scaledW = (int)Math.Round(origClientW * s);
                int scaledH = (int)Math.Round(origClientH * s);
                f.ClientSize = new Size(scaledW, scaledH);
                ScaleBounds(f, s, new HashSet<Control>());
                f.PerformLayout();
            }
            finally
            {
                foreach (KeyValuePair<Control, AnchorStyles> kv in savedAnchors)
                {
                    try { kv.Key.Anchor = kv.Value; } catch { }
                }
            }

            Screen scr = Screen.FromControl(f);
            int maxClientW = Math.Max(480, scr.WorkingArea.Width - 40);
            int maxClientH = Math.Max(320, scr.WorkingArea.Height - 56);
            int targetClientW = Math.Min(maxClientW, (int)Math.Round(origClientW * s));
            int targetClientH = Math.Min(maxClientH, (int)Math.Round(origClientH * s));

            f.ClientSize = new Size(targetClientW, targetClientH);
            if (hadMin)
            {
                if (f.FormBorderStyle == FormBorderStyle.FixedDialog || f.FormBorderStyle == FormBorderStyle.FixedSingle)
                {
                    f.MinimumSize = f.Size;
                }
                else
                {
                    int ncW = Math.Max(0, f.Width - f.ClientSize.Width);
                    int ncH = Math.Max(0, f.Height - f.ClientSize.Height);
                    f.MinimumSize = new Size(targetClientW + ncW, targetClientH + ncH);
                }
            }
        }

        static void DetachAnchors(Control c, Dictionary<Control, AnchorStyles> saved, HashSet<Control> seen)
        {
            if (c == null || !seen.Add(c)) return;
            for (int i = 0; i < c.Controls.Count; i++)
            {
                Control ch = c.Controls[i];
                if (ch.Dock == DockStyle.None && ch.Anchor != (AnchorStyles.Top | AnchorStyles.Left))
                {
                    saved[ch] = ch.Anchor;
                    ch.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                }
                DetachAnchors(ch, saved, seen);
            }
            TabControl tabs = c as TabControl;
            if (tabs != null)
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                    DetachAnchors(tabs.TabPages[i], saved, seen);
            }
        }

        static void ScaleBounds(Control c, float s, HashSet<Control> seen)
        {
            if (c == null || !seen.Add(c)) return;

            if (c is TabPage)
            {
                foreach (Control ch in c.Controls) ScaleBounds(ch, s, seen);
                return;
            }

            TabControl tabs = c as TabControl;
            if (tabs != null)
            {
                tabs.ItemSize = new Size(
                    (int)Math.Round(tabs.ItemSize.Width * s),
                    (int)Math.Round(tabs.ItemSize.Height * s));
                tabs.Padding = new Point(
                    (int)Math.Round(tabs.Padding.X * s),
                    (int)Math.Round(tabs.Padding.Y * s));
            }

            foreach (Control ch in c.Controls)
            {
                if (ch.Dock == DockStyle.Top || ch.Dock == DockStyle.Bottom)
                {
                    ch.Height = (int)Math.Round(ch.Height * s);
                }
                else if (ch.Dock == DockStyle.Left || ch.Dock == DockStyle.Right)
                {
                    ch.Width = (int)Math.Round(ch.Width * s);
                }
                else if (ch.Dock == DockStyle.None)
                {
                    ch.Location = new Point((int)Math.Round(ch.Left * s), (int)Math.Round(ch.Top * s));
                    ch.Size = new Size((int)Math.Round(ch.Width * s), (int)Math.Round(ch.Height * s));
                }
                ScaleBounds(ch, s, seen);
            }

            if (tabs != null)
                foreach (TabPage page in tabs.TabPages) ScaleBounds(page, s, seen);
        }
    }

    public class DupeInfo
    {
        public long Resume;
        public int InstanceId;
        public string Name;
        public int Points;
        public override string ToString() { return Name + "（" + Points + " 点）"; }
    }

    public class Elem
    {
        public int Idx;
        public int Hash;
        public string IdName = "";
        public float MaxMass;
        public float DefMass;
        public float DefTempC = 20f;
        public bool HasLowTemp = true;
        public bool HasHighTemp = true;
        public string MatCat = "";
        public readonly HashSet<string> Uses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Name;
        public int State;      // Element.State (byte flags): base = & 3 -> 0真空/1气体/2液体/3固体
        public float LowTemp;  // K
        public float HighTemp; // K

        public string StateLabel()
        {
            int b = State & 3;
            if (b == 0) return "真空";
            if (b == 1) return "气体";
            if (b == 2) return "液体";
            return "固体";
        }
        public string PhaseRangeText()
        {
            string lo = HasLowTemp ? ((LowTemp - 273.15).ToString("0.#", CultureInfo.InvariantCulture) + "℃") : "—";
            string hi = HasHighTemp ? ((HighTemp - 273.15).ToString("0.#", CultureInfo.InvariantCulture) + "℃") : "—";
            return lo + " ~ " + hi;
        }
        public override string ToString()
        {
            return Name + "  [" + StateLabel() + "]  相变边界 " + PhaseRangeText();
        }
    }

    public class MainForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, ACC_HOV = 0x59E5B8;
        const int BTN = 0x2A3140, BTN_HOV = 0x394357, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, ERR = 0xF0747B;
        const int BORDER = 0x343C4A;

        enum ConnPhase { WaitingGame, WaitingMono, WaitingSave, Ready, Error }

        int _pid;
        GameRuntimeKind _runtimeKind = GameRuntimeKind.None;
        long _lastGamePtr;
        IntPtr _timeScale = IntPtr.Zero;
        Bridge _bridge;
        MonoInfo _info;
        volatile bool _busy;
        volatile bool _closing;
        volatile bool _inSave;
        bool _speedApplied, _gamePaused, _stressActive, _moraleActive, _moraleExpActive, _workSpeedActive, _printPodLockActive;
        int _survivalMask;
        float _currentSpeed = 1f;
        int _workSpeedBonus;
        long _backupDoneForPtr;
        bool _suppressSurvivalCheck;
        ConnPhase _phase = ConnPhase.WaitingGame;
        readonly ManualResetEventSlim _stopWatch = new ManualResetEventSlim(false);
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);

        Label _status;
        Label _lblGameState;
        System.Windows.Forms.Timer _gameStateTimer;
        System.Windows.Forms.Timer _speedSyncTimer;
        int _gameStatePolling;
        int _speedSyncPolling;
        readonly object _speedApplyLock = new object();
        float _pendingSpeedVal = 1f;
        bool _hasPendingSpeed;
        int _speedApplying;
        IMessageFilter _speedKeyFilter;
        RichTextBox _log;
        NumericUpDown _numStress, _numMorale, _numMoraleExp, _numMass, _numTemp, _numWorkSpeed, _numDeltaTemp;
        UiStepSlider _sldSpeed;
        static readonly float[] SpeedStops = new float[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f };
        readonly Button[] _btnSpeedStops = new Button[12];
        Button _btnTabSpeed, _btnSpeedCfg, _btnConduitLiq, _btnConduitGas;
        SpeedConfigForm _speedConfigForm;
        Elem _curElem;
        List<Elem> _allElems = new List<Elem>();
        Button _btnPause, _btnOverlayToggle, _btnPickElem, _btnTech, _btnTechPath, _btnSkillAdd, _btnSkillAll, _btnDupe, _btnSpawn, _btnReveal, _btnStudyAll;
        Label _lblElem, _lblPhaseHint, _lblSpeedState;
        Label _lblStressState, _lblMoraleState, _lblMoraleExpState, _lblWorkState, _lblLogHdr;
        Button _btnClearLog, _btnGeyserEdit;
        TabControl _tabs;
        Button _btnUndo, _btnConduitVac, _btnConduitMixed, _btnConduitSeg, _btnDiagnostics;
        Button _btnFavNext, _btnQuickCfg;
        Panel _quickBarPanel;
        FeaturePage _featurePage;
        CheckBox _chkForceSolid;
        Label _lblUndoState;
        CheckBox _chkPrintPod;
        Label _lblPrintPodState, _lblSaveState, _lblSaveHeader;
        ListBox _snapshotList;
        SaveSnapshotInfo[] _snapshots = new SaveSnapshotInfo[0];
        string _savePath;
        SaveHeaderInfo _saveHeader;
        static readonly int[] ProtBits = { 32, 64, 128, 2048 };
        readonly CheckBox[] _chkSurv = new UiCheck[5];
        readonly CheckBox[] _chkProt = new UiCheck[4];
        Label _lblProtectState, _lblProtectInfo;
        Action _settingsChangedHandler;
        Action _languageChangedHandler;
        string _detectedGameDir;
        List<DlcEntry> _detectedDlcs;
        SeedFinderForm _seedFinderForm;
        OverlayForm _overlayForm;
        UiCard _firstRunGuide;
        Label _lblGuideTitle;
        Label _lblGuideBody;
        Label _lblGuidePage;
        UiButton _btnGuidePrev;
        UiButton _btnGuideNext;
        UiButton _btnGuideOk;
        int _guidePageIndex;
        ToolTip _uiTip;

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public MainForm()
        {
            Text = "ONI 修改器  ·  Oxygen Not Included";
            ClientSize = new Size(884, 654);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = C(BG);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = _fontReg;
            BuildUI();
            DpiHelper.ScaleLayout(this);

            _gameStateTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            _gameStateTimer.Tick += (s, e) => PollGameState();
            _gameStateTimer.Start();

            _speedSyncTimer = new System.Windows.Forms.Timer { Interval = 450 };
            _speedSyncTimer.Tick += (s, e) => PollSpeedStatus();
            _speedSyncTimer.Start();

            _speedKeyFilter = new TrainerSpeedKeyFilter(this);
            Application.AddMessageFilter(_speedKeyFilter);

            _settingsChangedHandler = OnGlobalSettingsChanged;
            TrainerSettings.SettingsChanged += _settingsChangedHandler;
            _languageChangedHandler = OnGlobalLanguageChanged;
            TrainerSettings.LanguageChanged += _languageChangedHandler;
            UpdateOverlayButtonVisual();
        }

        // 殖民地只读概览：每 3 秒在后台取一次，未连接时不发任何命令
        void PollGameState()
        {
            if (_closing || IsDisposed) return;
            if (_bridge == null || !_inSave)
            {
                string disconn = _bridge == null
                    ? TrainerL10n.T("游戏状态：未连接", "Colony: Disconnected")
                    : TrainerL10n.T("游戏状态：已连接游戏，等待进入存档", "Colony: Attached, waiting for save");
                if (_lblGameState != null && _lblGameState.Text != disconn)
                    _lblGameState.Text = disconn;
                return;
            }
            if (Interlocked.CompareExchange(ref _gameStatePolling, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string err;
                    string resp = _bridge.RunHelperCmd("COLONYINFO", out err, 2000);
                    if (_closing || IsDisposed || !IsHandleCreated) return;
                    int cycle = 0, dupes = 0;
                    double pct = 0, stress = -1, morale = -1;
                    if (!string.IsNullOrEmpty(resp))
                    {
                        ParseColonyInfo(resp, ref cycle, ref pct, ref dupes, ref stress, ref morale);
                        bool hasSpd, pFlag;
                        float spdVal;
                        ParseSpeedStatus(resp, out hasSpd, out pFlag, out spdVal);
                        if (hasSpd && Thread.VolatileRead(ref _speedApplying) == 0 && (_sldSpeed == null || !_sldSpeed.IsDragging))
                        {
                            _gamePaused = pFlag;
                            _currentSpeed = spdVal;
                            _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                            UpdateSpeedUiState();
                        }
                    }
                    string text;
                    if (cycle > 0)
                    {
                        text = string.Format(CultureInfo.InvariantCulture,
                            "游戏状态：周期 {0}（本周期 {1:0.#}%） · 存活复制人 {2} 名", cycle, pct, dupes);
                    }
                    else
                    {
                        text = string.Format(CultureInfo.InvariantCulture,
                            "游戏状态：已连接 · 存活复制人 {0} 名（周期读数不可用）", dupes);
                    }
                    if (stress >= 0 || morale >= 0)
                    {
                        text += string.Format(CultureInfo.InvariantCulture,
                            " · 平均压力 {0} · 平均士气 {1}",
                            stress >= 0 ? stress.ToString("0.#", CultureInfo.InvariantCulture) + "%" : "—",
                            morale >= 0 ? morale.ToString("0.#", CultureInfo.InvariantCulture) : "—");
                    }
                    BeginInvoke((Action)(() =>
                    {
                        if (_closing || IsDisposed || _lblGameState == null) return;
                        _lblGameState.Text = text;
                        _lblGameState.ForeColor = C(SUB);
                    }));
                }
                catch { }
                finally { Interlocked.Exchange(ref _gameStatePolling, 0); }
            });
        }

        static void ParseColonyInfo(string resp, ref int cycle, ref double pct, ref int dupes, ref double stress, ref double morale)
        {
            string[] parts = resp.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                int idx = p.IndexOf(':');
                if (idx <= 0) continue;
                string k = p.Substring(0, idx).Trim();
                string v = p.Substring(idx + 1).Trim();
                if (k == "cycle") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out cycle);
                else if (k == "pct") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pct);
                else if (k == "dupes") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dupes);
                else if (k == "stress") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out stress);
                else if (k == "morale") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out morale);
            }
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            // ---- Top header ----
            Panel top = new Panel { Dock = DockStyle.Top, Width = 884, Height = 66, BackColor = C(CARD) };
            Panel brandLine = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = C(ACC) };
            top.Controls.Add(brandLine);
            top.Controls.Add(new Label
            {
                Text = "ONI 修改器",
                Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold),
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(18, 4),
                Size = new Size(210, 32)
            });

            _lblGameState = new Label
            {
                Text = "游戏状态：未连接",
                Font = new Font("Microsoft YaHei UI", 8.5F),
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(18, 41),
                Size = new Size(850, 20),
                AutoEllipsis = true
            };
            top.Controls.Add(_lblGameState);

            Button btnSeed = B("开局种子筛选", 288, 7, 118, 28, true);
            btnSeed.Click += (s, e) => OpenSeedFinder();
            top.Controls.Add(btnSeed);

            _btnOverlayToggle = B("浮窗", 412, 7, 64, 28, false);
            _btnOverlayToggle.Click += (s, e) => ToggleOverlayButton();
            top.Controls.Add(_btnOverlayToggle);

            Button btnSettings = B("设置", 482, 7, 74, 28, false);
            btnSettings.Click += (s, e) => OpenSettings();
            top.Controls.Add(btnSettings);

            Button btnHelp = B("?", 562, 7, 30, 28, false);
            btnHelp.Click += (s, e) => ShowFirstRunGuide(true, false);
            top.Controls.Add(btnHelp);

            Panel badge = new Panel { Location = new Point(600, 5), Size = new Size(270, 32), BackColor = C(INPUT) };
            _status = new Label
            {
                Text = "● 等待启动游戏…",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(4, 2),
                Size = new Size(262, 28)
            };
            badge.Controls.Add(_status);
            top.Controls.Add(badge);

            // ---- Bottom persistent compact log bar ----
            Panel bottomLog = new Panel { Dock = DockStyle.Bottom, Width = 884, Height = 100, BackColor = C(CARD) };
            _lblLogHdr = new Label
            {
                Text = "执行记录",
                ForeColor = C(ACC),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Location = new Point(16, 4),
                Size = new Size(92, 20)
            };
            bottomLog.Controls.Add(_lblLogHdr);
            bottomLog.Controls.Add(new Label
            {
                Text = "实时反馈操作状态与结果（可在「设置」打开日志目录）",
                ForeColor = C(SUB),
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(112, 4),
                Size = new Size(560, 20)
            });
            _btnClearLog = B("清空记录", 782, 3, 86, 22, false);
            _btnClearLog.Font = new Font("Microsoft YaHei UI", 8.25F);
            _btnClearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnClearLog.Click += (s, e) => ClearLogConfirmed();
            bottomLog.Controls.Add(_btnClearLog);

            _log = new RichTextBox
            {
                Multiline = true,
                ReadOnly = true,
                TabStop = false,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(14, 26),
                Size = new Size(856, 68),
                BackColor = C(BG),
                ForeColor = C(TXT),
                Font = new Font("Consolas", 8.75F),
                DetectUrls = false,
                WordWrap = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            bottomLog.Controls.Add(_log);

            _uiTip = new ToolTip
            {
                AutoPopDelay = 60000,
                InitialDelay = 350,
                ReshowDelay = 150,
                ShowAlways = true
            };
            _uiTip.SetToolTip(_log, "悬停查看最近一次错误的原始信息（人话版直接显示在记录里）");

            // ---- Center 4 cohesive functional tabs ----
            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = C(BG) };
            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = _fontBold,
                DrawMode = TabDrawMode.OwnerDrawFixed,
                SizeMode = TabSizeMode.Fixed,
                ItemSize = new Size(172, 32),
                BackColor = C(BG),
                ForeColor = C(TXT)
            };
            _tabs.DrawItem += Tabs_DrawItem;

            TabPage tabBasic = new TabPage("常用基础");
            TabPage tabDupe = new TabPage("复制人");
            TabPage tabWorld = new TabPage("物质与世界");
            TabPage tabTools = new TabPage("工具与存档");
            TabPage tabWorkshop = new TabPage("实用辅助");

            Panel pBasic = NewTabCanvas(tabBasic);
            Panel pDupe = NewTabCanvas(tabDupe);
            Panel pWorld = NewTabCanvas(tabWorld);
            Panel pTools = NewTabCanvas(tabTools);
            Panel pWorkshop = NewTabCanvas(tabWorkshop);

            _tabs.TabPages.AddRange(new TabPage[] { tabBasic, tabDupe, tabWorld, tabTools, tabWorkshop });
            body.Controls.Add(_tabs);

            // ================= TAB 1: 常用基础 =================
            GroupBox gTechSpeed = Card("科技解锁与游戏倍速", 16, 8, 844, 180);
            _btnTech = B("全部科技解锁  [F5]", 16, 30, 262, 30, true);
            _btnTech.Click += (s, e) => TechAll();
            _btnTechPath = B("选中科技路径  [F9]", 290, 30, 262, 30, false);
            _btnTechPath.Click += (s, e) => TechPath();
            Button btnTechPlan = B("研究计划 / 科技树…", 564, 30, 262, 30, false);
            btnTechPlan.Click += (s, e) => OpenResearchQueue();
            gTechSpeed.Controls.Add(_btnTech);
            gTechSpeed.Controls.Add(_btnTechPath);
            gTechSpeed.Controls.Add(btnTechPlan);
            gTechSpeed.Controls.Add(Lbl("解锁后自动刷新建造菜单，无需重进；也可按研究计划自动研发", 16, 64, 548, SUB));
            _lblSpeedState = StateLbl(572, 62, 256, "当前：1x（空格暂停 / Tab切速）");
            gTechSpeed.Controls.Add(_lblSpeedState);

            _sldSpeed = new UiStepSlider
            {
                Location = new Point(16, 86),
                Size = new Size(812, 50),
                BackColor = C(CARD),
                ForeColor = C(TXT)
            };
            _sldSpeed.PreviewChanged += v =>
            {
                string fmt = UiStepSlider.FormatSpeed(v);
                SetToggleBadge(_lblSpeedState, Math.Abs(v - 1f) > 0.01f,
                    Math.Abs(v - 1f) > 0.01f ? ("当前：" + fmt + "x") : "当前：1x（空格暂停 / Tab切速）");
            };
            _sldSpeed.StepCommitted += v => ApplySpeed(v);
            gTechSpeed.Controls.Add(_sldSpeed);

            Font speedChipFont = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold);
            _btnPause = B("⏸ 暂停", 16, 140, 72, 26, false);
            _btnPause.Font = speedChipFont;
            _btnPause.Click += (s, e) => TogglePauseFromUi();
            gTechSpeed.Controls.Add(_btnPause);

            _btnTabSpeed = B("Tab 切速", 92, 140, 70, 26, false);
            _btnTabSpeed.Font = speedChipFont;
            _btnTabSpeed.Click += (s, e) => CycleSpeedFromUi();
            gTechSpeed.Controls.Add(_btnTabSpeed);

            for (int i = 0; i < SpeedStops.Length; i++)
            {
                float spd = SpeedStops[i];
                Button bs = B(spd.ToString("0.##", CultureInfo.InvariantCulture) + "×", 166 + i * 46, 140, 44, 26, false);
                bs.Font = speedChipFont;
                bs.Click += (s, e) => ApplySpeed(spd);
                _btnSpeedStops[i] = bs;
                gTechSpeed.Controls.Add(bs);
            }

            _btnSpeedCfg = B("速度设置", 722, 140, 106, 26, false);
            _btnSpeedCfg.Font = speedChipFont;
            _btnSpeedCfg.Click += (s, e) => OpenSpeedConfigForm();
            gTechSpeed.Controls.Add(_btnSpeedCfg);

            GroupBox gBasicDupePod = Card("复制人技能与打印舱", 16, 196, 844, 116);
            _btnSkillAdd = B("全体技能点 +1  [F6]", 16, 30, 262, 30, false);
            _btnSkillAll = B("全体技能学满  [F7]", 290, 30, 262, 30, true);
            _btnDupe = B("按名字指定技能点…  [F10]", 564, 30, 262, 30, false);
            _btnSkillAdd.Click += (s, e) => Skill(false);
            _btnSkillAll.Click += (s, e) => Skill(true);
            _btnDupe.Click += (s, e) => OpenDupeSkillForm();
            gBasicDupePod.Controls.Add(_btnSkillAdd);
            gBasicDupePod.Controls.Add(_btnSkillAll);
            gBasicDupePod.Controls.Add(_btnDupe);

            Button bPrintNow = B("立即激活打印舱", 16, 70, 138, 30, true);
            bPrintNow.Click += (s, e) => PrintPodNow();
            _chkPrintPod = new UiCheck
            {
                Text = "无限刷选（持续保持就绪）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(162, 74),
                Size = new Size(232, 22)
            };
            _chkPrintPod.CheckedChanged += (s, e) => SetPrintPodLock(_chkPrintPod.Checked);
            Button bImmigrantsReroll = B("移民重抽…", 402, 70, 106, 30, false);
            bImmigrantsReroll.Click += (s, e) => OpenImmigrantsReroll();
            Button bPodPresets = B("打印舱方案…", 514, 70, 118, 30, false);
            bPodPresets.Click += (s, e) => OpenDupeProfiles();
            _lblPrintPodState = StateLbl(638, 74, 190, "未开启");
            gBasicDupePod.Controls.Add(bPrintNow);
            gBasicDupePod.Controls.Add(_chkPrintPod);
            gBasicDupePod.Controls.Add(bImmigrantsReroll);
            gBasicDupePod.Controls.Add(bPodPresets);
            gBasicDupePod.Controls.Add(_lblPrintPodState);

            GroupBox gBasicMap = Card("地图视野与喷泉分析", 16, 320, 844, 78);
            _btnReveal = B("揭开全图迷雾（含遗迹与间歇泉）", 16, 32, 278, 32, true);
            _btnReveal.Click += (s, e) => RevealAll();
            _btnStudyAll = B("分析全部间歇泉 / 火山", 306, 32, 244, 32, false);
            _btnStudyAll.Click += (s, e) => StudyAllGeysers();
            Button bOpenGeyserQuick = B("间歇泉 / 火山编辑器…", 562, 32, 266, 32, false);
            bOpenGeyserQuick.Click += (s, e) => OpenGeyserEditor();
            gBasicMap.Controls.Add(_btnReveal);
            gBasicMap.Controls.Add(_btnStudyAll);
            gBasicMap.Controls.Add(bOpenGeyserQuick);

            pBasic.Controls.Add(gTechSpeed);
            pBasic.Controls.Add(gBasicDupePod);
            pBasic.Controls.Add(gBasicMap);

            // ================= TAB 2: 复制人 =================
            GroupBox gDupeStat = Card("压力与士气调节", 16, 6, 844, 134);
            gDupeStat.Controls.Add(Lbl("压力上限", 16, 32, 96, TXT));
            _numStress = Num(118, 29, 68, 0M, 100M, TrainerSettings.DupeStressCapValue, 0, 1M);
            gDupeStat.Controls.Add(_numStress);
            gDupeStat.Controls.Add(Lbl("%（0 = 无压力，持续校准）", 194, 32, 214, SUB));
            Button bStrOn = B("应用", 422, 30, 80, 26, true); bStrOn.Click += (s, e) => ApplyStress();
            Button bStrOff = B("关闭", 510, 30, 80, 26, false); bStrOff.Click += (s, e) => OffStress();
            _lblStressState = StateLbl(608, 32, 220, "未开启");
            gDupeStat.Controls.Add(bStrOn); gDupeStat.Controls.Add(bStrOff); gDupeStat.Controls.Add(_lblStressState);

            gDupeStat.Controls.Add(Lbl("士气加成", 16, 66, 96, TXT));
            _numMorale = Num(118, 63, 68, 0M, 90M, TrainerSettings.DupeMoraleValue, 0, 1M);
            gDupeStat.Controls.Add(_numMorale);
            gDupeStat.Controls.Add(Lbl("点（普通 / 仿生人均支持）", 194, 66, 214, SUB));
            Button bMorOn = B("应用", 422, 64, 80, 26, true); bMorOn.Click += (s, e) => ApplyMorale();
            Button bMorOff = B("关闭", 510, 64, 80, 26, false); bMorOff.Click += (s, e) => OffMorale();
            _lblMoraleState = StateLbl(608, 66, 220, "未开启");
            gDupeStat.Controls.Add(bMorOn); gDupeStat.Controls.Add(bMorOff); gDupeStat.Controls.Add(_lblMoraleState);

            gDupeStat.Controls.Add(Lbl("士气需求上限", 16, 100, 96, TXT));
            _numMoraleExp = Num(118, 97, 68, 0M, 100M, TrainerSettings.DupeMoraleExpValue, 0, 1M);
            gDupeStat.Controls.Add(_numMoraleExp);
            gDupeStat.Controls.Add(Lbl("点（0 = 无需求，不写存档）", 194, 100, 214, SUB));
            Button bExpOn = B("应用", 422, 98, 80, 26, true); bExpOn.Click += (s, e) => ApplyMoraleExp();
            Button bExpOff = B("关闭", 510, 98, 80, 26, false); bExpOff.Click += (s, e) => OffMoraleExp();
            _lblMoraleExpState = StateLbl(608, 100, 220, "未开启");
            gDupeStat.Controls.Add(bExpOn); gDupeStat.Controls.Add(bExpOff); gDupeStat.Controls.Add(_lblMoraleExpState);

            GroupBox gDupeSurv = Card("工作效率与复制人保护", 16, 148, 844, 178);
            gDupeSurv.Controls.Add(Lbl("工作效率 +", 16, 33, 78, TXT));
            _numWorkSpeed = Num(96, 30, 62, 0M, 500M, TrainerSettings.DupeWorkSpeedBonus > 0 ? TrainerSettings.DupeWorkSpeedBonus : 50, 0, 25M);
            Button bWorkApply = B("应用", 164, 30, 58, 26, true); bWorkApply.Click += (s, e) => SetWorkSpeed((int)_numWorkSpeed.Value);
            Button bWork50 = B("建造挖掘 +50", 228, 30, 112, 26, false); bWork50.Click += (s, e) => { _numWorkSpeed.Value = 50; SetWorkSpeed(50); };
            Button bWork200 = B("极速 +200", 346, 30, 92, 26, false); bWork200.Click += (s, e) => { _numWorkSpeed.Value = 200; SetWorkSpeed(200); };
            Button bWork0 = B("恢复", 444, 30, 64, 26, false); bWork0.Click += (s, e) => SetWorkSpeed(0);
            _lblWorkState = StateLbl(516, 32, 148, "未开启");
            gDupeSurv.Controls.Add(_numWorkSpeed);
            gDupeSurv.Controls.Add(bWorkApply);
            gDupeSurv.Controls.Add(bWork50);
            gDupeSurv.Controls.Add(bWork200);
            gDupeSurv.Controls.Add(bWork0);
            gDupeSurv.Controls.Add(_lblWorkState);
            gDupeSurv.Controls.Add(Lbl("不影响成就", 672, 33, 156, SUB));

            gDupeSurv.Controls.Add(Lbl("防死救援", 16, 66, 74, TXT));
            string[] protLabels = { "防活埋脱困", "防淹死/窒息", "防困死回城", "防烫冻/免死" };
            string[] protTips =
            {
                "检测到复制人被沙土、砖块活埋时，自动瞬移到最近的安全立足点并终止当前卡死任务",
                "头部浸水窒息或氧气见底（含仿生人氧气罐）时，自动移至有氧安全格并急补呼吸",
                "复制人长期无法寻路返回打印舱/床铺等安全点时，自动拉回主基地锚点",
                "发生烫伤、冻伤、倒地流血或残血濒危时，撤离到安全温度区并急拉生命值"
            };
            int[] protWidths = { 98, 110, 98, 110 };
            int px = 92;
            for (int i = 0; i < 4; i++)
            {
                CheckBox cb = new UiCheck
                {
                    Text = protLabels[i],
                    ForeColor = C(TXT),
                    BackColor = C(CARD),
                    Font = _fontReg,
                    Location = new Point(px, 65),
                    Size = new Size(protWidths[i], 22)
                };
                cb.CheckedChanged += (s, e) => OnSurvivalCheckChanged();
                _uiTip.SetToolTip(cb, protTips[i]);
                _chkProt[i] = cb;
                gDupeSurv.Controls.Add(cb);
                px += protWidths[i] + 4;
            }
            Button bProtAll = B("一键防死", 530, 62, 86, 26, true);
            bProtAll.Click += (s, e) => ToggleRescueProtection();
            _uiTip.SetToolTip(bProtAll, "一键开启或关闭全部 4 项智能防死救援，不影响下方状态持续锁");
            Button bRescueNow = B("立即解救", 622, 62, 86, 26, false);
            bRescueNow.Click += (s, e) => RescueNow();
            _uiTip.SetToolTip(bRescueNow, "立即扫描全体复制人并执行一次防活埋/防淹死/防困死/免死解救");
            _lblProtectState = StateLbl(714, 64, 114, "未开启");
            gDupeSurv.Controls.Add(bProtAll);
            gDupeSurv.Controls.Add(bRescueNow);
            gDupeSurv.Controls.Add(_lblProtectState);

            gDupeSurv.Controls.Add(Lbl("状态持续锁", 16, 101, 74, TXT));
            string[] survLabels = { "不饿/满电", "不困", "不涨膀胱/无污", "不窒息", "满血/抗辐" };
            int[] survWidths = { 96, 66, 124, 80, 98 };
            int sx = 92;
            for (int i = 0; i < 5; i++)
            {
                CheckBox cb = new UiCheck
                {
                    Text = survLabels[i],
                    ForeColor = C(TXT),
                    BackColor = C(CARD),
                    Font = _fontReg,
                    Location = new Point(sx, 100),
                    Size = new Size(survWidths[i], 22)
                };
                cb.CheckedChanged += (s, e) => OnSurvivalCheckChanged();
                _chkSurv[i] = cb;
                gDupeSurv.Controls.Add(cb);
                sx += survWidths[i] + 4;
            }
            Button bSurvAll5 = B("5锁全开", 580, 97, 74, 26, false);
            bSurvAll5.Click += (s, e) =>
            {
                _suppressSurvivalCheck = true;
                for (int i = 0; i < _chkSurv.Length; i++) if (_chkSurv[i] != null) _chkSurv[i].Checked = true;
                _suppressSurvivalCheck = false;
                OnSurvivalCheckChanged();
            };
            Button bSurvNone = B("全关", 658, 97, 56, 26, false);
            bSurvNone.Click += (s, e) =>
            {
                _suppressSurvivalCheck = true;
                for (int i = 0; i < _chkSurv.Length; i++) if (_chkSurv[i] != null) _chkSurv[i].Checked = false;
                for (int i = 0; i < _chkProt.Length; i++) if (_chkProt[i] != null) _chkProt[i].Checked = false;
                _suppressSurvivalCheck = false;
                OnSurvivalCheckChanged();
            };
            Button bSurvNow = B("立即补满全员", 718, 97, 110, 26, true);
            bSurvNow.Click += (s, e) => SurvivalNow();
            gDupeSurv.Controls.Add(bSurvAll5);
            gDupeSurv.Controls.Add(bSurvNone);
            gDupeSurv.Controls.Add(bSurvNow);

            _lblProtectInfo = Lbl("开启「防死救援」可防止复制人被活埋、淹死、困死或烫伤暴毙（兼容仿生人，不影响正常吃喝睡玩法）", 16, 136, 812, SUB);
            _lblProtectInfo.Size = new Size(812, 34);
            gDupeSurv.Controls.Add(_lblProtectInfo);

            GroupBox gDupeAdv = Card("深度属性与特质编辑", 16, 334, 844, 102);
            Button bDupeEditPage = B("打开属性与特质编辑器…", 16, 30, 236, 30, true);
            bDupeEditPage.Click += (s, e) => OpenDupeEditor();
            Button bDupeSkill2 = B("按名字指定技能点…", 264, 30, 196, 30, false);
            bDupeSkill2.Click += (s, e) => OpenDupeSkillForm();
            Button bDupeProfiles = B("打印舱方案…", 472, 30, 160, 30, false);
            bDupeProfiles.Click += (s, e) => OpenDupeProfiles();
            gDupeAdv.Controls.Add(bDupeEditPage);
            gDupeAdv.Controls.Add(bDupeSkill2);
            gDupeAdv.Controls.Add(bDupeProfiles);
            gDupeAdv.Controls.Add(Lbl("支持 12 维工作属性（含驾驶）、正负面特质、技能兴趣模板与打印舱候选套用", 16, 68, 812, SUB));

            pDupe.Controls.Add(gDupeStat);
            pDupe.Controls.Add(gDupeSurv);
            pDupe.Controls.Add(gDupeAdv);

            // ================= TAB 3: 物质与世界 =================
            GroupBox gSpawn = Card("目标格写入（元素 / 小动物与蛋 / 数据磁盘）", 16, 8, 844, 160);
            _btnPickElem = B("选择物质 / 生物…", 16, 30, 144, 28, false);
            _btnPickElem.Click += (s, e) => PickElement();
            gSpawn.Controls.Add(_btnPickElem);
            _lblElem = new Label
            {
                Text = "（进入存档后自动加载）",
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(168, 33),
                Size = new Size(306, 22),
                AutoEllipsis = true
            };
            gSpawn.Controls.Add(_lblElem);
            _lblPhaseHint = Lbl("相变边界：—", 482, 33, 346, SUB);
            _lblPhaseHint.AutoEllipsis = true;
            gSpawn.Controls.Add(_lblPhaseHint);

            gSpawn.Controls.Add(Lbl("质量", 16, 71, 38, TXT));
            _numMass = Num(56, 68, 86, 0.01M, 100000M, 1M, 2, 0.1M);
            gSpawn.Controls.Add(_numMass);
            gSpawn.Controls.Add(Lbl("kg", 146, 71, 24, SUB));

            gSpawn.Controls.Add(Lbl("温度", 180, 71, 48, TXT));
            _numTemp = Num(230, 68, 76, -273M, 9726M, 20M, 1, 1M);
            gSpawn.Controls.Add(_numTemp);
            gSpawn.Controls.Add(Lbl("℃", 309, 71, 24, SUB));

            _btnSpawn = B("写入目标格  [F8]", 338, 66, 178, 30, true);
            _btnSpawn.Click += (s, e) => Spawn();
            gSpawn.Controls.Add(_btnSpawn);

            _chkForceSolid = new UiCheck
            {
                Text = "覆盖自然固体砖(保建筑/中子质)",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = new Font("Microsoft YaHei UI", 8.5F),
                Location = new Point(528, 70),
                Size = new Size(300, 22)
            };
            gSpawn.Controls.Add(_chkForceSolid);

            gSpawn.Controls.Add(Lbl("快捷", 16, 118, 40, SUB));
            _quickBarPanel = new Panel
            {
                Location = new Point(58, 114),
                Size = new Size(566, 28),
                BackColor = C(CARD)
            };
            gSpawn.Controls.Add(_quickBarPanel);
            _btnQuickCfg = B("自定义快捷", 630, 114, 92, 28, false);
            _btnQuickCfg.Click += (s, e) => OpenQuickBarCustomizer();
            _btnFavNext = B("★ 收藏循环", 728, 114, 100, 28, false);
            _btnFavNext.Click += (s, e) => CycleFavoriteElement();
            gSpawn.Controls.Add(_btnQuickCfg);
            gSpawn.Controls.Add(_btnFavNext);
            RebuildQuickBarButtons();

            GroupBox gCellTools = Card("格子微调、管道清杂与撤销", 16, 176, 844, 118);
            gCellTools.Controls.Add(Lbl("调温增量℃", 16, 35, 76, TXT));
            _numDeltaTemp = Num(94, 32, 58, 1M, 500M, 20M, 0, 5M);
            Button bHeat = B("升温 (+Δ)", 158, 32, 94, 28, false); bHeat.Click += (s, e) => RunCellTempDelta(false);
            Button bCool = B("降温 (-Δ)", 258, 32, 94, 28, false); bCool.Click += (s, e) => RunCellTempDelta(true);
            Button bVac = B("单格抽真空", 358, 32, 98, 28, false); bVac.Click += (s, e) => RunCellTool("CELLVAC 0", "单格抽真空");
            Button bVac3 = B("3×3 抽真空", 462, 32, 98, 28, false); bVac3.Click += (s, e) => RunCellTool("CELLVAC 1", "3×3 抽真空");
            Button bVac5 = B("5×5 抽真空", 566, 32, 98, 28, false); bVac5.Click += (s, e) => RunCellTool("CELLVAC 2", "5×5 抽真空");
            gCellTools.Controls.AddRange(new Control[] { _numDeltaTemp, bHeat, bCool, bVac, bVac3, bVac5 });
            gCellTools.Controls.Add(Lbl("自动保护建筑", 672, 35, 156, SUB));

            _btnConduitVac = B("单格管道", 16, 72, 86, 28, false); _btnConduitVac.Click += (s, e) => RunCellTool("CONDUITVAC both", "抽空单格管道");
            _btnConduitLiq = B("清液管", 106, 72, 70, 28, false); _btnConduitLiq.Click += (s, e) => RunCellTool("CONDUITVAC liquid", "清理单格液体管道");
            _btnConduitGas = B("清气管", 180, 72, 70, 28, false); _btnConduitGas.Click += (s, e) => RunCellTool("CONDUITVAC gas", "清理单格气体管道");
            _btnConduitMixed = B("清理连通杂质", 254, 72, 114, 28, false); _btnConduitMixed.Click += (s, e) => RunCellTool("CONDUITVAC mixed", "清理连通段杂液/杂气");
            _btnConduitSeg = B("抽空整段", 372, 72, 86, 28, false); _btnConduitSeg.Click += (s, e) => RunCellTool("CONDUITVAC segment", "抽空整段连通管道");
            _btnUndo = B("撤销操作", 464, 72, 92, 28, true); _btnUndo.Click += (s, e) => UndoLastCellOperation();
            _lblUndoState = StateLbl(564, 75, 264, "暂无可撤销操作");
            gCellTools.Controls.AddRange(new Control[] { _btnConduitVac, _btnConduitLiq, _btnConduitGas, _btnConduitMixed, _btnConduitSeg, _btnUndo, _lblUndoState });

            GroupBox gGeyser = Card("间歇泉与火山改造", 16, 302, 844, 80);
            _btnGeyserEdit = B("间歇泉 / 火山编辑器…", 16, 32, 262, 32, true);
            _btnGeyserEdit.Click += (s, e) => OpenGeyserEditor();
            Button bStudyAll2 = B("分析全部间歇泉 / 火山", 290, 32, 262, 32, false);
            bStudyAll2.Click += (s, e) => StudyAllGeysers();
            Button bGeyserHud = B("开启喷泉周期浮窗", 564, 32, 262, 32, false);
            bGeyserHud.Click += (s, e) => { if (_featurePage != null) _featurePage.OpenGeyserTooltipFromMain(); };
            gGeyser.Controls.AddRange(new Control[] { _btnGeyserEdit, bStudyAll2, bGeyserHud });

            pWorld.Controls.Add(gSpawn);
            pWorld.Controls.Add(gCellTools);
            pWorld.Controls.Add(gGeyser);

            // ================= TAB 4: 工具与存档 =================
            GroupBox gSnapshots = Card("存档状态与磁盘持久化快照（重开修改器仍可恢复）", 16, 8, 844, 260);
            _lblSaveHeader = new Label
            {
                Text = "存档头：等待连接存档…",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 8.75F),
                Location = new Point(16, 30),
                Size = new Size(812, 30),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                AutoEllipsis = true
            };
            gSnapshots.Controls.Add(_lblSaveHeader);

            Button bSnapNow = B("创建快照", 16, 70, 118, 30, true);
            bSnapNow.Click += (s, e) => CreateSaveSnapshot();
            Button bSnapRestore = B("恢复选中快照", 142, 70, 128, 30, false);
            bSnapRestore.Click += (s, e) => RestoreSelectedSnapshot();
            Button bSnapDelete = B("删除选中", 278, 70, 96, 30, false);
            bSnapDelete.Click += (s, e) => DeleteSelectedSnapshot();
            Button bSnapOpen = B("打开存档目录", 382, 70, 120, 30, false);
            bSnapOpen.Click += (s, e) => OpenSaveDirectory();
            Button bSnapDir = B("快照目录", 510, 70, 98, 30, false);
            bSnapDir.Click += (s, e) => OpenSnapshotDirectory();
            _lblSaveState = StateLbl(620, 74, 208, "尚未快照");
            gSnapshots.Controls.AddRange(new Control[] { bSnapNow, bSnapRestore, bSnapDelete, bSnapOpen, bSnapDir, _lblSaveState });

            _snapshotList = new ListBox
            {
                Location = new Point(16, 110),
                Size = new Size(812, 136),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F)
            };
            gSnapshots.Controls.Add(_snapshotList);

            GroupBox gMoreTools = Card("殖民地诊断与开局规划", 16, 276, 844, 86);
            _btnDiagnostics = B("殖民地卡顿诊断与无损清理…", 16, 32, 260, 34, true);
            _btnDiagnostics.Click += (s, e) => OpenDiagnostics();
            Button bSeedPlan = B("开局种子筛选与地图预览…", 288, 32, 250, 34, false);
            bSeedPlan.Click += (s, e) => OpenSeedFinder();
            gMoreTools.Controls.Add(_btnDiagnostics);
            gMoreTools.Controls.Add(bSeedPlan);
            gMoreTools.Controls.Add(Lbl("同格合并碎片、飞行定位与开局规划", 550, 38, 278, SUB));

            pTools.Controls.Add(gSnapshots);
            pTools.Controls.Add(gMoreTools);

            // ================= TAB 5: 工坊功能 =================
            _featurePage = new FeaturePage(
                () => _bridge,
                Log,
                () => { _tabs.SelectedTab = tabWorld; PickElement(); },
                OpenWorkshopFeature,
                () => _pid,
                () => _inSave,
                ClearDismissibleNotifications);
            _featurePage.BuildInto(pWorkshop);

            Controls.Add(body);
            Controls.Add(bottomLog);
            Controls.Add(top);

            if (_uiTip != null && _btnOverlayToggle != null)
                _uiTip.SetToolTip(_btnOverlayToggle, "开关游戏内高透明迷你浮窗（游戏内随时 Alt+~ 显隐 · Alt+Z 展开面板 · Ctrl+Alt+~ 穿透）");

            SyncSavedToggleBadgesDisconnected();
            BuildFirstRunGuide(false);
        }

        void BuildFirstRunGuide(bool forceShow)
        {
            if (!forceShow && TrainerSettings.FirstRunDone) return;
            ShowFirstRunGuide(forceShow, !forceShow);
        }

        void ShowFirstRunGuide(bool forceShow, bool designTimeBeforeScale)
        {
            if (!forceShow && TrainerSettings.FirstRunDone) return;
            if (_firstRunGuide != null && !_firstRunGuide.IsDisposed)
            {
                _guidePageIndex = 0;
                RefreshFirstRunGuideText();
                _firstRunGuide.BringToFront();
                _firstRunGuide.Visible = true;
                return;
            }

            _guidePageIndex = 0;
            UiCard card = new UiCard
            {
                Text = "功能总览与使用引导",
                Location = new Point(356, 276),
                Size = new Size(468, 250),
                ForeColor = C(ACC),
                BackColor = C(CARD),
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };

            _lblGuideTitle = new Label
            {
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(16, 30),
                Size = new Size(436, 22),
                AutoEllipsis = true
            };
            card.Controls.Add(_lblGuideTitle);

            _lblGuideBody = new Label
            {
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(16, 56),
                Size = new Size(436, 146)
            };
            card.Controls.Add(_lblGuideBody);

            _btnGuidePrev = new UiButton
            {
                Text = "< 上一页",
                Location = new Point(16, 208),
                Size = new Size(88, 28),
                Font = _fontReg,
                Cursor = Cursors.Hand
            };
            _btnGuidePrev.FlatAppearance.BorderSize = 1;
            _btnGuidePrev.FlatAppearance.BorderColor = C(BORDER);
            _btnGuidePrev.BackColor = C(BTN);
            _btnGuidePrev.ForeColor = C(TXT);
            _btnGuidePrev.Click += (s, e) =>
            {
                if (_guidePageIndex > 0) { _guidePageIndex--; RefreshFirstRunGuideText(); }
            };
            card.Controls.Add(_btnGuidePrev);

            _lblGuidePage = new Label
            {
                Text = "1 / 5",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontBold,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(110, 211),
                Size = new Size(58, 22)
            };
            card.Controls.Add(_lblGuidePage);

            _btnGuideNext = new UiButton
            {
                Text = "下一页 >",
                Location = new Point(174, 208),
                Size = new Size(88, 28),
                Font = _fontReg,
                Cursor = Cursors.Hand
            };
            _btnGuideNext.FlatAppearance.BorderSize = 1;
            _btnGuideNext.FlatAppearance.BorderColor = C(BORDER);
            _btnGuideNext.BackColor = C(BTN);
            _btnGuideNext.ForeColor = C(TXT);
            _btnGuideNext.Click += (s, e) =>
            {
                if (_guidePageIndex < 4) { _guidePageIndex++; RefreshFirstRunGuideText(); }
            };
            card.Controls.Add(_btnGuideNext);

            _btnGuideOk = new UiButton
            {
                Text = "知道了（不再提示）",
                Location = new Point(292, 208),
                Size = new Size(160, 28),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            _btnGuideOk.FlatAppearance.BorderSize = 1;
            _btnGuideOk.FlatAppearance.BorderColor = C(ACC_HOV);
            _btnGuideOk.BackColor = C(ACC);
            _btnGuideOk.ForeColor = C(0x0E231C);
            _btnGuideOk.Click += (s, e) =>
            {
                TrainerSettings.SetFirstRunDone(true);
                if (_firstRunGuide != null)
                {
                    _firstRunGuide.Visible = false;
                    _firstRunGuide.Dispose();
                    _firstRunGuide = null;
                }
            };
            card.Controls.Add(_btnGuideOk);

            _firstRunGuide = card;
            RefreshFirstRunGuideText();
            if (!designTimeBeforeScale)
            {
                float s = DpiHelper.GetDpiScale(this);
                DpiHelper.ScaleBoundsForSubtree(card, s);
                int padR = (int)Math.Round(16 * s);
                int padB = (int)Math.Round(12 * s);
                int bottomBarTop = ClientSize.Height - (int)Math.Round(108 * s);
                card.Location = new Point(
                    Math.Max(8, ClientSize.Width - card.Width - padR),
                    Math.Max(8, bottomBarTop - card.Height - padB));
            }
            Controls.Add(card);
            card.BringToFront();
        }

        void RefreshFirstRunGuideText()
        {
            if (_firstRunGuide == null || _firstRunGuide.IsDisposed) return;
            string[] zhTitles = new string[]
            {
                "1. 快速上手与自动连接",
                "2. 常用基础与游戏内浮窗",
                "3. 复制人养成与模板",
                "4. 物质改造、喷泉与存档保护",
                "5. 实用辅助、诊断与语言设置"
            };
            string[] enTitles = new string[]
            {
                "1. Quick Start & Auto Connection",
                "2. Quick Cheats & Mini Overlay",
                "3. Duplicant Editor & Templates",
                "4. World Matter, Geysers & Snapshots",
                "5. Utility Suite, Diagnostics & Language"
            };
            string[] zhBodies = new string[]
            {
                "• 无需安装 Mod，也不修改游戏本体文件，不会影响 Steam 成就。\r\n" +
                "• 直接启动游戏并进入存档，右上角连接状态会自动变绿显示已就绪。\r\n" +
                "• 如同时使用 OniMoono，请确保启动器里的 Sandbox 选项设为关闭 (Off)。\r\n" +
                "• 点击「设置」可切换简体中文 / English 界面，随时可再次打开本引导。",
                "• 常用基础：一键解锁全部科技 [F5]、解锁选中前置路径 [F9]、1x–12x 滑动挡位倍速。\r\n" +
                "• 技能与打印舱：全体技能点 +1 [F6]、全学满 [F7]、打印舱立刻就绪与重抽。\r\n" +
                "• 游戏内浮窗：在桌面/无边框游戏上方悬浮快捷面板；Alt+~ 显隐，Alt+Z 展开，\r\n" +
                "  Ctrl+Alt+~ 开启/关闭鼠标穿透，可自由拖动位置。",
                "• 状态与效率：零压力上限、士气加成、士气需求上限、建造/挖掘工作提速。\r\n" +
                "• 复制人保护：防活埋脱困、防淹死/窒息、防困死回城、防烫冻/免死四项智能守护，\r\n" +
                "  另有 5 项状态持续锁与一键补满全员（兼容普通与仿生复制人）。\r\n" +
                "• 属性与特质编辑器：精确修改 12 维工作属性、正负面特质与打印舱预设模板。",
                "• 目标格元素刷出 [F8]：自定义元素、质量与温度，支持元素星标收藏与单格/管道清理，\r\n" +
                "  并且所有格级/管道操作均可一步撤销。\r\n" +
                "• 间歇泉与火山编辑器：分析全部喷孔、修改产率/周期或直接替换种类与镜头定位。\r\n" +
                "• 持久化快照：修改前自动备份 .sav.bak，可随时手动创建/恢复安全快照。",
                "• 实用辅助页：研究队列、禁人力运送、高效补给、增强信息卡、气体/实时地图与\r\n" +
                "  自动化信号实时辅助浮窗。\r\n" +
                "• 殖民地诊断：统计地面碎片堆/小动物/管道负载，支持同格无损合并碎片降卡顿。\r\n" +
                "• 开局种子筛选：按 DLC、星球特质、喷孔 S-A-B-C 评级快速寻种并预览高清星图。"
            };
            string[] enBodies = new string[]
            {
                "• Works externally without installing mods or modifying game files — achievement safe.\r\n" +
                "• Launch Oxygen Not Included and load any save; the top badge turns green automatically.\r\n" +
                "• If using OniMoono, keep Sandbox turned Off in its launcher settings.\r\n" +
                "• Switch between English & Simplified Chinese anytime inside Settings.",
                "• Quick Basics: Unlock All Research [F5], Tech Prereqs [F9], 1x–12x stepped speed slider.\r\n" +
                "• Skills & Pod: +1 Skill Point [F6], Max All Skills [F7], instant pod & care reroll.\r\n" +
                "• Mini Floating HUD: Alt+~ toggles HUD, Alt+Z expands quick drawer,\r\n" +
                "  Ctrl+Alt+~ toggles click-through; drag top bar to reposition.",
                "• Colony Buffs: Stress cap, Morale bonus, lower morale need, build/dig speed boost.\r\n" +
                "• Vital Locks: Continuous toggles for Calories/Charge, Sleep, Bladder, Breath, HP/Rads,\r\n" +
                "  plus one-click Heal All Now.\r\n" +
                "• Deep Editor: Adjust all 12 Duplicant attributes, traits & Pod preset templates.",
                "• Cell Element Spawner [F8]: Spawn gas/liquid/solid with custom mass & temp, element\r\n" +
                "  favorites, vacuum/decontaminate conduits, with instant Undo.\r\n" +
                "• Geyser/Volcano Editor: Analyze all, tune yields/cycles, replace type, focus camera.\r\n" +
                "• Safe Snapshots: Auto-backups .sav.bak before first edit plus manual restore points.",
                "• Utility Suite Tab: Research Queue, No Manual Delivery, Efficient Supply, Info Card,\r\n" +
                "  Gas/Live Map & Automation Overlays.\r\n" +
                "• Lag Diagnostics: Inspect heavy debris/critter/pipe load & merge same-cell debris.\r\n" +
                "• Seed Finder: Multi-core search for traits, S/A/B/C geysers & HD asteroid maps."
            };
            int p = Math.Max(0, Math.Min(4, _guidePageIndex));
            _firstRunGuide.Text = TrainerL10n.T("功能总览与使用引导", "Feature Overview & Guide");
            if (_lblGuideTitle != null) _lblGuideTitle.Text = TrainerL10n.IsEnglish ? enTitles[p] : zhTitles[p];
            if (_lblGuideBody != null) _lblGuideBody.Text = TrainerL10n.IsEnglish ? enBodies[p] : zhBodies[p];
            if (_lblGuidePage != null) _lblGuidePage.Text = (p + 1) + " / 5";
            if (_btnGuidePrev != null)
            {
                _btnGuidePrev.Text = TrainerL10n.T("< 上一页", "< Prev");
                _btnGuidePrev.Enabled = (p > 0);
            }
            if (_btnGuideNext != null)
            {
                _btnGuideNext.Text = TrainerL10n.T("下一页 >", "Next >");
                _btnGuideNext.Enabled = (p < 4);
            }
            if (_btnGuideOk != null)
            {
                _btnGuideOk.Text = TrainerL10n.T("知道了（不再提示）", "Got It (Don't Show)");
            }
        }

        // ---------- 批A·A8：清空执行记录属不可逆操作，统一走 ConfirmDialog ----------
        void ClearLogConfirmed()
        {
            if (!ConfirmDialog.Show(this,
                "清空执行记录",
                "将清空窗口里显示的全部执行记录。",
                "清空后界面上的历史记录无法找回（磁盘上的 trainer.log 历史仍保留）。",
                "清空"))
                return;
            if (_log != null && !_log.IsDisposed) _log.Clear();
        }

        Panel NewTabCanvas(TabPage page)
        {
            page.BackColor = C(BG);
            page.Padding = new Padding(0);
            Panel content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMargin = new Size(0, 14), BackColor = C(BG) };
            page.Controls.Add(content);
            return content;
        }

        void Tabs_DrawItem(object sender, DrawItemEventArgs e)
        {
            TabControl tabs = sender as TabControl;
            if (tabs == null || e.Index < 0 || e.Index >= tabs.TabPages.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(C(BG)))
                g.FillRectangle(bg, e.Bounds);

            Rectangle pill = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 6, e.Bounds.Width - 12, e.Bounds.Height - 12);
            using (System.Drawing.Drawing2D.GraphicsPath path = UiPaint.Round(pill, 7))
            {
                using (SolidBrush fill = new SolidBrush(selected ? C(0x16241F) : C(0x191D24)))
                    g.FillPath(fill, path);
                using (Pen pen = new Pen(selected ? C(ACC) : C(0x2A3240), 1f))
                    g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, tabs.TabPages[e.Index].Text, _fontBold,
                new Rectangle(pill.X, pill.Y, pill.Width, pill.Height), selected ? C(ACC) : C(SUB),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        GroupBox Card(string t, int x, int y, int w, int h)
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
                Font = _fontReg,
                Location = new Point(x, y),
                Size = new Size(w, 22)
            };
        }

        NumericUpDown Num(int x, int y, int w, decimal min, decimal max, decimal val, int dec, decimal inc)
        {
            return new NumericUpDown
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                Minimum = min,
                Maximum = max,
                Value = val,
                DecimalPlaces = dec,
                Increment = inc,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                Font = _fontReg
            };
        }

        Label StateLbl(int x, int y, int w, string initText)
        {
            return new Label
            {
                Text = initText,
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                Location = new Point(x, y),
                Size = new Size(w, 22),
                AutoEllipsis = true
            };
        }

        Button B(string t, int x, int y, int w, int h, bool accent)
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
            b.FlatAppearance.BorderColor = accent ? C(ACC_HOV) : C(BORDER);
            b.FlatAppearance.MouseOverBackColor = accent ? C(ACC_HOV) : C(BTN_HOV);
            b.BackColor = accent ? C(ACC) : C(BTN);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            return b;
        }

        void SetUi(Action act)
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => { if (!_closing && !IsDisposed) act(); })); }
                catch { }
                return;
            }
            act();
        }

        void SetStatus(ConnPhase phase, string text, int rgb)
        {
            SetStatus(phase, text, rgb, null);
        }

        // 批A·A2：状态条只显示短人话；原始串放 tooltip（纯 UI 展示层，不碰逻辑）
        void SetStatus(ConnPhase phase, string text, int rgb, string rawDetail)
        {
            _phase = phase;
            SetUi(() =>
            {
                _status.Text = text;
                _status.ForeColor = C(rgb);
                if (_uiTip != null && !string.IsNullOrEmpty(rawDetail))
                    _uiTip.SetToolTip(_status, "原始信息：\r\n" + UiMessage.Detail(rawDetail));
            });
        }

        void SetToggleBadge(Label lbl, bool active, string text)
        {
            SetUi(() =>
            {
                if (lbl == null) return;
                lbl.Text = text;
                lbl.ForeColor = active ? C(ACC) : C(SUB);
                lbl.BackColor = active ? C(0x173B33) : C(INPUT);
            });
        }

        void ResetToggleBadges()
        {
            if (_bridge != null)
            {
                // 复核 L-02/BR-01：离档/重连时清掉 helper 的生存锁、物流、士气、压力等全部状态；
                // 随后 RestoreSavedTogglesOnConnect 会按当前设置重新下发（含 0），不会沿用上一个存档的 mask。
                try { _bridge.Cmd("CLEANUP 1 1 1 1", 200, 400); } catch { }
            }
            if (_survivalMask != 0 && _bridge != null)
            {
                try { _bridge.Cmd("SURVIVAL 0", 200, 500); } catch { }
            }
            if (_printPodLockActive && _bridge != null)
            {
                try { _bridge.Cmd("PRINTPODLOCK 0", 200, 500); } catch { }
            }
            _speedApplied = false;
            _gamePaused = false;
            _stressActive = false;
            _moraleActive = false;
            _moraleExpActive = false;
            _workSpeedActive = false;
            _survivalMask = 0;
            _currentSpeed = 1f;
            _workSpeedBonus = 0;
            _printPodLockActive = false;
            _backupDoneForPtr = 0;
            UpdateSpeedUiState();
            SetToggleBadge(_lblUndoState, false, "暂无可撤销操作");
            SyncSavedToggleBadgesDisconnected();
            RefreshSnapshotList();
            if (_featurePage != null) _featurePage.OnDisconnected();
        }

        // 复核 TC-01：检测到新进程处于沙盒/启动器/无权限/未就绪时，必须丢弃旧连接状态，
        // 不能把上一个存档的 _bridge/_inSave 当成当前已就绪。
        void ClearStaleConnectionState()
        {
            _pid = 0;
            _runtimeKind = GameRuntimeKind.None;
            _bridge = null;
            _info = null;
            _inSave = false;
            _lastGamePtr = 0;
            _timeScale = IntPtr.Zero;
            Mem.Detach();
            ResetToggleBadges();
        }

        void SyncSavedToggleBadgesDisconnected()
        {
            SetToggleBadge(_lblStressState, TrainerSettings.DupeStressCapEnabled,
                TrainerSettings.DupeStressCapEnabled ? ("已记住：≤ " + TrainerSettings.DupeStressCapValue + "%") : "未开启");
            SetToggleBadge(_lblMoraleState, TrainerSettings.DupeMoraleEnabled,
                TrainerSettings.DupeMoraleEnabled ? ("已记住：+" + TrainerSettings.DupeMoraleValue) : "未开启");
            SetToggleBadge(_lblMoraleExpState, TrainerSettings.DupeMoraleExpEnabled,
                TrainerSettings.DupeMoraleExpEnabled ? ("已记住：≤ " + TrainerSettings.DupeMoraleExpValue) : "未开启");
            SetToggleBadge(_lblWorkState, TrainerSettings.DupeWorkSpeedBonus > 0,
                TrainerSettings.DupeWorkSpeedBonus > 0 ? ("已记住：+" + TrainerSettings.DupeWorkSpeedBonus) : "未开启");
            SetToggleBadge(_lblPrintPodState, TrainerSettings.PrintPodLockEnabled,
                TrainerSettings.PrintPodLockEnabled ? "已记住：持续就绪" : "未开启");
            SetUi(() =>
            {
                _suppressSurvivalCheck = true;
                int sm = TrainerSettings.DupeSurvivalMask;
                bool anyProt = (sm & TrainerSettings.SurvivalRescueAllMask) != 0;
                for (int i = 0; i < _chkSurv.Length; i++)
                    if (_chkSurv[i] != null) _chkSurv[i].Checked = ((sm & (1 << i)) != 0);
                for (int i = 0; i < _chkProt.Length; i++)
                    if (_chkProt[i] != null) _chkProt[i].Checked = ((sm & ProtBits[i]) != 0);
                _suppressSurvivalCheck = false;
                SetToggleBadge(_lblProtectState, anyProt, anyProt ? "已记住" : "未开启");
                if (_lblProtectInfo != null)
                    _lblProtectInfo.Text = "开启「防死救援」可防止复制人被活埋、淹死、困死或烫伤暴毙（兼容仿生人，不影响正常吃喝睡玩法）";
                if (_chkPrintPod != null)
                {
                    _chkPrintPod.Tag = "suppress";
                    _chkPrintPod.Checked = TrainerSettings.PrintPodLockEnabled;
                    _chkPrintPod.Tag = null;
                }
            });
        }

        void RestoreSavedTogglesOnConnect(long expectedGamePtr)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(650);
                    if (_closing || !_inSave || _lastGamePtr != expectedGamePtr || _bridge == null) return;
                    List<string> applied = new List<string>();
                    int r;
                    string err;

                    if (TrainerSettings.DupeStressCapEnabled)
                    {
                        int sv = TrainerSettings.DupeStressCapValue;
                        string resp = _bridge.Cmd("STRESS " + sv, 1000, 4000);
                        if (ParseDone(resp, out r))
                        {
                            _stressActive = true;
                            SetToggleBadge(_lblStressState, true, "已开启：≤ " + sv + "%");
                            applied.Add("压力≤" + sv + "%");
                        }
                    }

                    if (TrainerSettings.DupeMoraleEnabled)
                    {
                        int mv = TrainerSettings.DupeMoraleValue;
                        if (ApplyMoraleCore(mv, out r))
                        {
                            _moraleActive = true;
                            SetToggleBadge(_lblMoraleState, true, "已开启：+" + mv);
                            applied.Add("士气+" + mv);
                        }
                        else
                        {
                            Thread.Sleep(1500);
                            if (!_closing && _inSave && _lastGamePtr == expectedGamePtr && ApplyMoraleCore(mv, out r))
                            {
                                _moraleActive = true;
                                SetToggleBadge(_lblMoraleState, true, "已开启：+" + mv);
                                applied.Add("士气+" + mv);
                            }
                        }
                    }

                    if (TrainerSettings.DupeMoraleExpEnabled)
                    {
                        int ev = TrainerSettings.DupeMoraleExpValue;
                        string resp = _bridge.Cmd("MORALEEXP " + ev, 1000, 4000);
                        if (ParseDone(resp, out r))
                        {
                            _moraleExpActive = true;
                            SetToggleBadge(_lblMoraleExpState, true, "已开启：≤ " + ev);
                            applied.Add("需求≤" + ev);
                        }
                    }

                    if (TrainerSettings.DupeWorkSpeedBonus > 0)
                    {
                        int wb = TrainerSettings.DupeWorkSpeedBonus;
                        string resp = _bridge.RunHelperCmd("WORKSPEED " + wb, out err, 5000);
                        if (resp != null)
                        {
                            _workSpeedBonus = wb;
                            _workSpeedActive = true;
                            SetToggleBadge(_lblWorkState, true, "已开启：+" + wb);
                            applied.Add("效率+" + wb);
                        }
                    }

                    if (TrainerSettings.DupeSurvivalMask != 0)
                    {
                        int sm = TrainerSettings.DupeSurvivalMask;
                        if (_bridge.SetSurvivalMask(sm, out err))
                        {
                            _survivalMask = sm;
                            SetUi(() =>
                            {
                                _suppressSurvivalCheck = true;
                                for (int i = 0; i < _chkSurv.Length; i++)
                                    if (_chkSurv[i] != null) _chkSurv[i].Checked = ((sm & (1 << i)) != 0);
                                for (int i = 0; i < _chkProt.Length; i++)
                                    if (_chkProt[i] != null) _chkProt[i].Checked = ((sm & ProtBits[i]) != 0);
                                _suppressSurvivalCheck = false;
                            });
                            bool hasVitals = (sm & TrainerSettings.SurvivalVitalsAllMask) != 0;
                            bool hasProt = (sm & TrainerSettings.SurvivalRescueAllMask) != 0;
                            SetToggleBadge(_lblProtectState, hasProt, hasProt ? "守护中" : "未开启");
                            if (hasProt) applied.Add("防死保护");
                            if (hasVitals) applied.Add("生存锁");
                            if (hasProt) RefreshProtectStatus();
                        }
                    }

                    if (TrainerSettings.PrintPodLockEnabled)
                    {
                        if (_bridge.SetPrintPodLock(true, out err))
                        {
                            _printPodLockActive = true;
                            SetToggleBadge(_lblPrintPodState, true, "已锁定：持续就绪");
                            SetUi(() =>
                            {
                                if (_chkPrintPod != null)
                                {
                                    _chkPrintPod.Tag = "suppress";
                                    _chkPrintPod.Checked = true;
                                    _chkPrintPod.Tag = null;
                                }
                            });
                            applied.Add("打印舱无限");
                        }
                    }

                    if (TrainerSettings.SpeedMapEnabled)
                    {
                        string slotCmd = string.Format(CultureInfo.InvariantCulture,
                            "SPEEDCTL slots:1|{0:0.##}|{1:0.##}|{2:0.##}|{3:0.##}",
                            TrainerSettings.SpeedMapPause,
                            TrainerSettings.SpeedMap1,
                            TrainerSettings.SpeedMap2,
                            TrainerSettings.SpeedMap3);
                        string sResp = _bridge.RunHelperCmd(slotCmd, out err, 3000);
                        bool hasSpd, pFlag;
                        float spdVal;
                        ParseSpeedStatus(sResp, out hasSpd, out pFlag, out spdVal);
                        if (hasSpd)
                        {
                            _gamePaused = pFlag;
                            _currentSpeed = spdVal;
                            _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                            UpdateSpeedUiState();
                            applied.Add("原版速度替换");
                        }
                    }

                    if (applied.Count > 0)
                        Log("[自动恢复] 已自动启用上次保存的功能：" + string.Join("、", applied.ToArray()));
                }
                catch { }
            });
        }

        bool ApplyMoraleCore(int v, out int ok)
        {
            ok = 0;
            if (_bridge == null) return false;
            if (_bridge.IsCoreClr)
            {
                string err;
                string resp = _bridge.RunHelperCmd("MORALEALL " + v.ToString(CultureInfo.InvariantCulture), out err, 5000);
                if (resp != null)
                {
                    Match m = Regex.Match(resp, @"done:(-?\d+)");
                    if (m.Success) int.TryParse(m.Groups[1].Value, out ok);
                }
                return ok > 0;
            }
            List<long> targets = ResolveLiveResumes();
            foreach (long a in targets)
            {
                string resp = _bridge.Cmd("MORALERESUME " + a.ToString("x") + " " + v, 1000, 4000);
                int n;
                if (ParseDone(resp, out n)) ok++;
            }
            return ok > 0;
        }

        void OnGlobalSettingsChanged()
        {
            SetUi(() =>
            {
                ApplyHotkeys();
                RefreshHotkeyLabels();
                ApplyOverlaySetting();
                if (_overlayForm != null && !_overlayForm.IsDisposed)
                    _overlayForm.ReloadAppearanceFromSettings();
                UpdateOverlayButtonVisual();
            });
        }

        void OnGlobalLanguageChanged()
        {
            SetUi(() =>
            {
                RefreshHotkeyLabels();
                UpdateOverlayButtonVisual();
                RefreshFirstRunGuideText();
                RefreshSaveHeader();
                PollGameState();
                if (_uiTip != null && _btnOverlayToggle != null)
                {
                    _uiTip.SetToolTip(_btnOverlayToggle, TrainerL10n.T(
                        "开关游戏内高透明迷你浮窗（游戏内随时 Alt+~ 显隐 · Alt+Z 展开面板 · Ctrl+Alt+~ 穿透）",
                        "Toggle mini HUD overlay (Alt+~ toggle · Alt+Z expand · Ctrl+Alt+~ click-through)"));
                }
            });
        }

        void UpdateOverlayButtonVisual()
        {
            if (_btnOverlayToggle == null) return;
            bool on = TrainerSettings.OverlayEnabled;
            _btnOverlayToggle.BackColor = on ? C(ACC) : C(BTN);
            _btnOverlayToggle.ForeColor = on ? C(0x0E231C) : C(TXT);
            _btnOverlayToggle.Text = on ? TrainerL10n.T("浮窗✓", "HUD✓") : TrainerL10n.T("浮窗", "HUD");
        }

        void ToggleOverlayButton()
        {
            if (TrainerSettings.OverlayEnabled && _overlayForm != null && !_overlayForm.IsDisposed && !_overlayForm.Visible)
            {
                _overlayForm.ShowNoActivate();
                return;
            }
            TrainerSettings.SetOverlayEnabled(!TrainerSettings.OverlayEnabled);
            UpdateOverlayButtonVisual();
        }

        void EnsureOverlayCreatedAndShown(bool expandIfCreated = false)
        {
            if (!TrainerSettings.OverlayEnabled)
                TrainerSettings.SetOverlayEnabled(true);
            else
                ApplyOverlaySetting();

            if (_overlayForm != null && !_overlayForm.IsDisposed)
            {
                if (expandIfCreated) _overlayForm.ToggleExpanded(true);
                else _overlayForm.ShowNoActivate();
            }
        }

        void ApplyOverlaySetting()
        {
            if (!IsHandleCreated) return;
            if (!TrainerSettings.OverlayEnabled)
            {
                if (_overlayForm != null && !_overlayForm.IsDisposed)
                    _overlayForm.Close();
                _overlayForm = null;
                return;
            }
            if (_overlayForm != null && !_overlayForm.IsDisposed)
            {
                if (!_overlayForm.Visible) _overlayForm.ShowNoActivate();
                return;
            }
            OverlayHostContext ctx = new OverlayHostContext
            {
                GetGamePid = () => _pid,
                IsReady = () => _inSave && _bridge != null,
                GetStatusText = () => _phase == ConnPhase.Ready ? "已连接" : (_pid == 0 ? "等待游戏" : "等待存档"),
                GetCurrentSpeed = () => _currentSpeed,
                GetGamePaused = () => _gamePaused,
                GetCurrentElement = () => _curElem != null ? _curElem.Name : "未选择",
                GetStressActive = () => _stressActive,
                GetMoraleActive = () => _moraleActive,
                GetMoraleExpActive = () => _moraleExpActive,
                GetWorkSpeedBonus = () => _workSpeedBonus,
                GetSurvivalMask = () => _survivalMask,
                GetPrintPodLock = () => _printPodLockActive,
                IsWorkshopFeatureOn = fid => _featurePage != null && _featurePage.IsFeatureRunningOrEnabled(fid),
                ApplySpeed = v => { float nv = UiStepSlider.NormalizeStop(v); SetUi(() => { if (_sldSpeed != null) _sldSpeed.SetValueSilently(nv); }); ApplySpeed(nv); },
                TogglePause = TogglePauseFromUi,
                ToggleStress = ToggleStressFromOverlay,
                ToggleMorale = ToggleMoraleFromOverlay,
                ToggleMoraleExp = ToggleMoraleExpFromOverlay,
                ToggleWorkSpeed = ToggleWorkSpeedFromOverlay,
                ToggleSurvivalBit = ToggleSurvivalBitFromOverlay,
                ToggleAllSurvival = ToggleAllSurvivalFromOverlay,
                ToggleRescueProtection = ToggleRescueProtection,
                TogglePrintPodLock = TogglePrintPodLockFromOverlay,
                PrintPodNow = PrintPodNow,
                SurvivalNow = SurvivalNow,
                TechAll = TechAll,
                Skill = Skill,
                RevealAll = RevealAll,
                StudyAllGeysers = StudyAllGeysers,
                CycleElement = CycleElementForOverlay,
                SpawnAtCursor = Spawn,
                RunCellTool = (cmd, title) => RunCellTool(cmd, title),
                UndoCell = UndoLastCellOperation,
                MergeDebrisQuick = MergeDebrisQuickFromOverlay,
                ToggleWorkshopFeature = fid => { if (_featurePage != null) _featurePage.ToggleFeatureFromOverlay(fid); },
                CloseAllWorkshopOverlays = () =>
                {
                    if (_featurePage != null)
                    {
                        int n = _featurePage.CloseAllFloatingToolWindows();
                        Log(n > 0 ? ("[实用] 已关闭 " + n + " 个辅助浮窗") : "[实用] 当前没有打开的辅助浮窗");
                    }
                },
                ClearDismissibleNotifications = ClearDismissibleNotifications,
                OpenSpeedSettings = () => OpenToolFromOverlay(OpenSpeedConfigForm),
                OpenImmigrantsReroll = () => OpenToolFromOverlay(OpenImmigrantsReroll),
                OpenDupeEditor = () => OpenToolFromOverlay(OpenDupeEditor),
                OpenResearchQueue = () => OpenToolFromOverlay(OpenResearchQueue),
                ShowMainWindow = () =>
                {
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    Show();
                    Activate();
                }
            };
            _overlayForm = new OverlayForm(ctx);
            _overlayForm.ShowNoActivate();
        }

        void OpenToolFromOverlay(Action openModal)
        {
            if (openModal == null) return;
            openModal();
            if (_pid > 0) OverlayWin32.ReturnFocusToGame(_pid);
        }

        void ToggleStressFromOverlay()
        {
            if (_stressActive) OffStress();
            else ApplyStress();
        }

        void ToggleMoraleFromOverlay()
        {
            if (_moraleActive) OffMorale();
            else ApplyMorale();
        }

        void ToggleMoraleExpFromOverlay()
        {
            if (_moraleExpActive) OffMoraleExp();
            else ApplyMoraleExp();
        }

        void ToggleWorkSpeedFromOverlay(int bonus)
        {
            if (_workSpeedBonus == bonus) SetWorkSpeed(0);
            else SetWorkSpeed(bonus);
        }

        void ToggleSurvivalBitFromOverlay(int bit)
        {
            if (!EnsureReady()) return;
            if (bit < 0 || bit >= _chkSurv.Length || _chkSurv[bit] == null) return;
            _chkSurv[bit].Checked = !_chkSurv[bit].Checked;
        }

        void ToggleAllSurvivalFromOverlay()
        {
            if (!EnsureReady()) return;
            bool turnOn = ((_survivalMask & TrainerSettings.SurvivalVitalsAllMask) != TrainerSettings.SurvivalVitalsAllMask);
            _suppressSurvivalCheck = true;
            for (int i = 0; i < _chkSurv.Length; i++)
                if (_chkSurv[i] != null) _chkSurv[i].Checked = turnOn;
            _suppressSurvivalCheck = false;
            OnSurvivalCheckChanged();
        }

        void ToggleRescueProtection()
        {
            int curProt = _survivalMask & TrainerSettings.SurvivalRescueAllMask;
            bool turnOn = (curProt != TrainerSettings.SurvivalRescueAllMask);
            _suppressSurvivalCheck = true;
            for (int i = 0; i < _chkProt.Length; i++)
                if (_chkProt[i] != null) _chkProt[i].Checked = turnOn;
            _suppressSurvivalCheck = false;
            OnSurvivalCheckChanged();
        }

        void TogglePrintPodLockFromOverlay()
        {
            if (!EnsureReady() || _chkPrintPod == null) return;
            _chkPrintPod.Checked = !_chkPrintPod.Checked;
        }

        void CycleElementForOverlay()
        {
            if (_allElems.Count > 0 && FavoriteResources.Count > 0)
            {
                int[] favs = FavoriteResources.Snapshot();
                if (favs.Length > 0)
                {
                    bool anyValid = false;
                    for (int i = 0; i < favs.Length; i++)
                    {
                        if (_allElems.Find(x => x.Hash == favs[i]) != null) { anyValid = true; break; }
                    }
                    if (anyValid)
                    {
                        CycleFavoriteElement();
                        return;
                    }
                }
            }
            CycleElementPreset();
        }

        void MergeDebrisQuickFromOverlay()
        {
            if (!EnsureReady()) return;
            RunBg("同格合并碎片", () =>
            {
                string err;
                if (!_bridge.EnsureHelperLoaded(out err))
                {
                    Log("[失败] 加载组件：" + (err ?? "未知"));
                    return;
                }
                EnsureAutoBackupOnce();
                string res = _bridge.RunHelperCmd("MERGEDEBRIS -1", out err, 8000);
                if (res != null)
                {
                    Log("[完成] 同格地面碎片已合并：" + res);
                    NotifyInGame("地面碎片合并完成");
                }
                else
                    Log("[失败] 合并碎片：" + ErrReason(err));
            });
        }

        void CycleElementPreset()
        {
            string[] keys = { "氧气", "水", "石油", "超冷", "液态氢", "泥土" };
            int idx = -1;
            if (_curElem != null)
            {
                for (int i = 0; i < keys.Length; i++)
                    if (_curElem.Name.Contains(keys[i]) || keys[i].Contains(_curElem.Name)) { idx = i; break; }
            }
            string next = keys[(idx + 1) % keys.Length];
            SetUi(() => ApplyElemPreset(next, -1f, -999f));
        }

        // 工坊功能页的「打开…」入口
        void OpenWorkshopFeature(FeatureId id)
        {
            if (id == FeatureId.ResearchQueue) OpenResearchQueue();
            else if (id == FeatureId.ImmigrantsReroll) OpenImmigrantsReroll();
            else if (id == FeatureId.DupeProfiles) OpenDupeProfiles();
            else if (id == FeatureId.NoManualDelivery) OpenNoManualDelivery();
            else if (id == FeatureId.EfficientSupply) OpenEfficientSupply();
            else if (id == FeatureId.BetterInfoCards || id == FeatureId.GasOverlay
                  || id == FeatureId.MapOverlay || id == FeatureId.AutomationOverlay)
                OpenOverlayFeatureFromMain(id);
            else if (id == FeatureId.RocketAssist)
                OpenRocketAssist();
            else if (id == FeatureId.ModManager)
                OpenModManager();
            else if (id == FeatureId.DlcManager)
                OpenDlcManager();
        }

        void OpenOverlayFeatureFromMain(FeatureId id)
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            if (_featurePage != null) _featurePage.OpenOverlayFeature(id);
        }

        void OpenResearchQueue()
        {
            ResearchQueueService svc = _featurePage != null ? _featurePage.ResearchQueue : new ResearchQueueService(() => _bridge, Log);
            using (ResearchQueueForm f = new ResearchQueueForm(_bridge, _inSave, svc, Log))
                f.ShowDialog(this);
        }

        void OpenImmigrantsReroll()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            EnsureAutoBackupOnce();
            ImmigrantsService svc = _featurePage != null ? _featurePage.Immigrants : new ImmigrantsService(() => _bridge, Log);
            using (ImmigrantsRerollForm f = new ImmigrantsRerollForm(svc, Log))
                f.ShowDialog(this);
        }

        void OpenDupeProfiles()
        {
            // 允许在未启动游戏或主菜单离线编辑与保存方案；仅当已进入存档时顺带预载组件与自动备份
            if (_bridge != null && _inSave)
            {
                string err;
                _bridge.EnsureHelperLoaded(out err);
                EnsureAutoBackupOnce();
            }
            ImmigrantsService svc = _featurePage != null ? _featurePage.Immigrants : new ImmigrantsService(() => _bridge, Log);
            using (DupeProfilesForm f = new DupeProfilesForm(svc, Log))
                f.ShowDialog(this);
        }

        void OpenNoManualDelivery()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            LogisticsService svc = _featurePage != null ? _featurePage.Logistics : new LogisticsService(() => _bridge, Log);
            using (NoManualDeliveryForm f = new NoManualDeliveryForm(svc, Log))
                f.ShowDialog(this);
        }

        void OpenEfficientSupply()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            LogisticsService svc = _featurePage != null ? _featurePage.Logistics : new LogisticsService(() => _bridge, Log);
            using (EfficientSupplyForm f = new EfficientSupplyForm(svc, Log))
                f.ShowDialog(this);
        }

        // 工坊功能 · 收藏资源：在收藏的元素之间循环切换当前刷资源元素
        void CycleFavoriteElement()
        {
            if (_allElems.Count == 0) { Log("[未就绪] 进入存档后即可使用收藏资源"); return; }
            int[] favs = FavoriteResources.Snapshot();
            if (favs.Length == 0)
            {
                Log("[提示] 还没有收藏元素：点「选择元素…」，在列表里点「☆ 收藏」");
                return;
            }
            List<Elem> picked = new List<Elem>();
            for (int i = 0; i < favs.Length; i++)
            {
                Elem el = _allElems.Find(x => x.Hash == favs[i]);
                if (el != null) picked.Add(el);
            }
            if (picked.Count == 0) { Log("[提示] 收藏的元素在当前游戏版本中不存在"); return; }
            int idx = -1;
            if (_curElem != null) idx = picked.FindIndex(x => x.Hash == _curElem.Hash);
            int nidx = (idx + 1) % picked.Count;
            _curElem = picked[nidx];
            UpdateElemLabel();
            Log("[收藏] 切换到 " + _curElem.Name + "（收藏 " + (nidx + 1) + "/" + picked.Count + "）");
        }

        void ApplyHotkeys()
        {
            if (!IsHandleCreated) return;
            const uint MOD_ALT = 0x0001;
            const uint MOD_CONTROL = 0x0002;
            const uint MOD_NOREPEAT = 0x4000;
            for (int i = 1; i <= 12; i++)
                UnregisterHotKey(Handle, i);

            // 游戏内浮窗通用快捷键（不受自定义热键总开关关闭影响，随时可呼出）
            RegisterHotKey(Handle, 7, MOD_ALT | MOD_NOREPEAT, 0xC0);                // Alt+~
            RegisterHotKey(Handle, 8, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0xC0);  // Ctrl+Alt+~
            RegisterHotKey(Handle, 9, MOD_ALT | MOD_NOREPEAT, (uint)'Z');           // Alt+Z

            if (!TrainerSettings.EnableHotkeys) return;
            int[] keys = TrainerSettings.GetHotkeys();
            for (int i = 0; i < 6 && i < keys.Length; i++)
            {
                if (keys[i] > 0)
                    RegisterHotKey(Handle, i + 1, MOD_NOREPEAT, (uint)keys[i]);
            }
            RegisterHotKey(Handle, 10, MOD_ALT | MOD_NOREPEAT, (uint)'1');
            RegisterHotKey(Handle, 11, MOD_ALT | MOD_NOREPEAT, (uint)'2');
            RegisterHotKey(Handle, 12, MOD_ALT | MOD_NOREPEAT, (uint)'3');
        }

        void RefreshHotkeyLabels()
        {
            bool en = TrainerSettings.EnableHotkeys;
            int[] keys = TrainerSettings.GetHotkeys();
            string s0 = (en && keys[0] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[0]) + "]") : "";
            string s1 = (en && keys[1] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[1]) + "]") : "";
            string s2 = (en && keys[2] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[2]) + "]") : "";
            string s3 = (en && keys[3] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[3]) + "]") : "";
            string s4 = (en && keys[4] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[4]) + "]") : "";
            string s5 = (en && keys[5] > 0) ? ("  [" + TrainerSettings.FormatVkName(keys[5]) + "]") : "";
            if (_btnTech != null) _btnTech.Text = TrainerL10n.T("全部科技解锁", "Unlock All Research") + s0;
            if (_btnSkillAdd != null) _btnSkillAdd.Text = TrainerL10n.T("全体技能点 +1", "All Dupes +1 Skill Pt") + s1;
            if (_btnSkillAll != null) _btnSkillAll.Text = TrainerL10n.T("全体技能学满", "Max All Dupe Skills") + s2;
            if (_btnSpawn != null) _btnSpawn.Text = TrainerL10n.T("写入目标格", "Spawn at Target Cell") + s3;
            if (_btnTechPath != null) _btnTechPath.Text = TrainerL10n.T("选中科技路径", "Unlock Tech Prereqs") + s4;
            if (_btnDupe != null) _btnDupe.Text = TrainerL10n.T("按名字指定技能点…", "Give Skill Points by Dupe...") + s5;
        }

        void Log(string s)
        {
            if (_closing || _log == null || _log.IsDisposed || !IsHandleCreated) return;
            if (_log.InvokeRequired)
            {
                try { _log.BeginInvoke((Action)(() => Log(s))); } catch { }
                return;
            }
            string stamp = "[" + DateTime.Now.ToString("HH:mm:ss") + "] ";
            string humanText = UiMessage.HumanizeLine(s);
            string displayHuman = TrainerL10n.IsEnglish ? TrainerL10n.Translate(humanText) : humanText;
            string line = stamp + displayHuman;
            AppendLogLine(line, LogColorFor(humanText));

            bool humanized = !string.Equals(humanText, s, StringComparison.Ordinal);
            if (humanized && _uiTip != null)
                _uiTip.SetToolTip(_log, TrainerL10n.T("最近一次详细信息：\r\n", "Latest detail:\r\n") + UiMessage.Detail(s));

            try
            {
                string logPath = Path.Combine(Bridge.RuntimeDir, "trainer.log");
                File.AppendAllText(logPath, stamp + humanText + "\r\n");
                if (humanized) File.AppendAllText(logPath, stamp + "[详情] " + UiMessage.Detail(s) + "\r\n");
            }
            catch { }

            if (_overlayForm != null && !_overlayForm.IsDisposed &&
                (humanText.StartsWith("[完成]") || humanText.StartsWith("[失败]") ||
                 humanText.StartsWith("[未就绪]") || humanText.StartsWith("[取消]")))
            {
                bool isErr = humanText.StartsWith("[失败]") || humanText.StartsWith("[未就绪]");
                _overlayForm.ShowStatusToast(displayHuman, isErr);
            }
        }

        void AppendLogLine(string line, Color color)
        {
            if (_log == null || _log.IsDisposed) return;
            try
            {
                _log.SelectionStart = _log.TextLength;
                _log.SelectionLength = 0;
                _log.SelectionColor = color;
                _log.AppendText(line + "\r\n");
                _log.SelectionColor = _log.ForeColor;
                _log.SelectionStart = _log.TextLength;
                _log.ScrollToCaret();
            }
            catch { }
        }

        // 日志按标签分级着色：失败/保护醒目，成功/就绪用强调色，其余保持中性
        Color LogColorFor(string text)
        {
            if (string.IsNullOrEmpty(text)) return C(TXT);
            if (text.StartsWith("[失败]") || text.StartsWith("[保护]")) return C(0xF0747B);
            if (text.StartsWith("[完成]") || text.StartsWith("[就绪]")) return C(ACC);
            if (text.StartsWith("[提示]") || text.StartsWith("[未就绪]") || text.StartsWith("[更新]")) return C(0xF2C45B);
            if (text.StartsWith("[状态]") || text.StartsWith("[执行中]") || text.StartsWith("[取消]")) return C(0x99A3B2);
            return C(TXT);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyHotkeys();
            RefreshHotkeyLabels();
            ApplyOverlaySetting();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Log("[状态] 等待启动游戏…");
            Thread watcher = new Thread(AutoWatchLoop);
            watcher.IsBackground = true;
            watcher.Start();

            Thread dlcScan = new Thread(() =>
            {
                try
                {
                    string gdir = GameInstallationDetector.DetectGameDir();
                    if (!string.IsNullOrEmpty(gdir))
                    {
                        List<DlcEntry> dlcs = GameInstallationDetector.DetectInstalledDlcs(gdir);
                        _detectedGameDir = gdir;
                        _detectedDlcs = dlcs;
                        if (_featurePage != null) _featurePage.UpdateDlcBadge(dlcs);
                        Log("[就绪] 已识别本机 DLC：" + GameInstallationDetector.SummarizeEnabledDlcs(dlcs));
                    }
                    else
                    {
                        Log("[提示] 未自动定位游戏安装目录，打开「开局种子筛选」时可手动选择目录");
                    }
                }
                catch { }
            });
            dlcScan.IsBackground = true;
            dlcScan.Start();

            if (TrainerSettings.AutoCheckUpdate)
                StartBackgroundUpdateCheck();
        }

        void StartBackgroundUpdateCheck()
        {
            Thread upd = new Thread(() =>
            {
                UpdateCheckResult res = AppUpdater.CheckLatest(10000);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                if (!res.Success)
                {
                    if (!string.IsNullOrEmpty(res.Error))
                        Log("[更新] 自动检查失败：" + UiMessage.Humanize(res.Error));
                    return;
                }
                if (res.HasUpdate)
                {
                    SetUi(() =>
                    {
                        if (_closing || IsDisposed) return;
                        Log("[更新] 发现新版本 " + res.LatestTag + "（当前 " + AppUpdater.GetCurrentVersionDisplay() + "）");
                        using (UpdateDialog dlg = new UpdateDialog(res, RequestExitForUpdate))
                            dlg.ShowDialog(this);
                    });
                }
            });
            upd.IsBackground = true;
            upd.Start();
        }

        void RequestExitForUpdate()
        {
            SetUi(() =>
            {
                try
                {
                    if (_seedFinderForm != null && !_seedFinderForm.IsDisposed)
                        _seedFinderForm.Close();
                }
                catch { }
                Close();
            });
        }

        void OpenSettings()
        {
            using (SettingsForm f = new SettingsForm(RequestExitForUpdate, () => ShowFirstRunGuide(true, false)))
                f.ShowDialog(this);
        }

        internal BridgePreviewState GetBridgePreviewState()
        {
            return new BridgePreviewState
            {
                Bridge = _bridge,
                InSave = _inSave
            };
        }

        void OpenSeedFinder()
        {
            if (_seedFinderForm != null && !_seedFinderForm.IsDisposed)
            {
                _seedFinderForm.Activate();
                return;
            }
            _seedFinderForm = new SeedFinderForm(_detectedGameDir, _detectedDlcs, GetBridgePreviewState, OpenSettings);
            _seedFinderForm.Show(this);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                switch (m.WParam.ToInt32())
                {
                    case 1: TechAll(); return;
                    case 2: Skill(false); return;
                    case 3: Skill(true); return;
                    case 4: Spawn(); return;
                    case 5: TechPath(); return;
                    case 6: OpenDupeSkillForm(); return;
                    case 7:
                        if (!TrainerSettings.OverlayEnabled || _overlayForm == null || _overlayForm.IsDisposed)
                            EnsureOverlayCreatedAndShown(false);
                        else
                            _overlayForm.ToggleVisible();
                        return;
                    case 8:
                        if (!TrainerSettings.OverlayEnabled || _overlayForm == null || _overlayForm.IsDisposed)
                            EnsureOverlayCreatedAndShown(false);
                        if (_overlayForm != null && !_overlayForm.IsDisposed)
                            _overlayForm.ToggleClickThrough();
                        return;
                    case 9:
                        if (!TrainerSettings.OverlayEnabled || _overlayForm == null || _overlayForm.IsDisposed)
                            EnsureOverlayCreatedAndShown(true);
                        else
                            _overlayForm.ToggleExpanded(true);
                        return;
                    case 10:
                        SetUi(() => { if (_sldSpeed != null) _sldSpeed.SetValueSilently(1f); });
                        ApplySpeed(1f);
                        return;
                    case 11:
                        SetUi(() => { if (_sldSpeed != null) _sldSpeed.SetValueSilently(3f); });
                        ApplySpeed(3f);
                        return;
                    case 12:
                        SetUi(() => { if (_sldSpeed != null) _sldSpeed.SetValueSilently(12f); });
                        ApplySpeed(12f);
                        return;
                }
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData == Keys.Tab || keyData == Keys.Space) &&
                !_closing && !IsDisposed && _inSave && _bridge != null &&
                !IsEditableTextControl(ActiveControl))
            {
                if (keyData == Keys.Space) TogglePauseFromUi();
                else CycleSpeedFromUi();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- Automatic game & save detection loop ----------
        void AutoWatchLoop()
        {
            int failedPid = 0;
            int failedAt = 0;
            int warnedPid = 0;
            int connectRetries = 0;
            int queryFails = 0;
            while (!_closing)
            {
                try
                {
                    if (_busy)
                    {
                        _stopWatch.Wait(500);
                        continue;
                    }

                    GameProcessInfo gp = Bridge.FindGameProcess();
                    if (!gp.ProcessFound)
                    {
                        if (_pid != 0)
                        {
                            _pid = 0;
                            _runtimeKind = GameRuntimeKind.None;
                            _bridge = null;
                            _info = null;
                            _inSave = false;
                            _lastGamePtr = 0;
                            _timeScale = IntPtr.Zero;
                            failedPid = 0;
                            warnedPid = 0;
                            connectRetries = 0;
                            queryFails = 0;
                            Mem.Detach();
                            ResetToggleBadges();
                            SetStatus(ConnPhase.WaitingGame, "● 等待启动游戏…", SUB);
                            SetUi(() => { _curElem = null; _allElems.Clear(); UpdateElemLabel(); });
                            Log("[状态] 游戏已关闭，等待重新启动…");
                        }
                        else if (warnedPid != 0)
                        {
                            warnedPid = 0;
                            SetStatus(ConnPhase.WaitingGame, "● 等待启动游戏…", SUB);
                        }
                        _stopWatch.Wait(1200);
                        continue;
                    }

                    if ((gp.IsSandboxed || gp.IsLauncherOnly || gp.AccessDenied || gp.Runtime == GameRuntimeKind.None)
                        && (_bridge != null || _inSave || _pid != 0))
                    {
                        ClearStaleConnectionState();
                        failedPid = 0;
                        warnedPid = 0;
                        connectRetries = 0;
                        queryFails = 0;
                    }

                    if (gp.IsSandboxed)
                    {
                        if (warnedPid != gp.Pid)
                        {
                            warnedPid = gp.Pid;
                            SetStatus(ConnPhase.Error, "● OniMoono 已开启沙盒，暂不支持连接", WARN, "Sandbox enabled");
                            Log("[提示] 检测到 OniMoono 已启用沙盒模式（Sandbox）。请在 Moono 启动器中将 Sandbox 设为 Off（关闭）后重新启动游戏。");
                        }
                        _stopWatch.Wait(2500);
                        continue;
                    }

                    if (gp.IsLauncherOnly)
                    {
                        if (_phase != ConnPhase.WaitingMono)
                            SetStatus(ConnPhase.WaitingMono, "● 检测到 OniMoono 启动器，等待开始游戏…", WARN);
                        _stopWatch.Wait(1000);
                        continue;
                    }

                    if (gp.AccessDenied)
                    {
                        if (warnedPid != gp.Pid)
                        {
                            warnedPid = gp.Pid;
                            SetStatus(ConnPhase.Error, "● 权限不足，请以管理员运行", ERR, "CreateToolhelp32Snapshot 权限不足");
                            Log("[失败] 无法访问游戏进程，请右键以管理员身份运行修改器");
                        }
                        _stopWatch.Wait(2500);
                        continue;
                    }

                    if (gp.Runtime == GameRuntimeKind.None)
                    {
                        if (_phase != ConnPhase.WaitingMono)
                            SetStatus(ConnPhase.WaitingMono, "● 检测到游戏，正在等待启动…", WARN);
                        _stopWatch.Wait(800);
                        continue;
                    }

                    int pid = gp.Pid;
                    if (pid != _pid || gp.Runtime != _runtimeKind)
                    {
                        _pid = pid;
                        _runtimeKind = gp.Runtime;
                        _bridge = null;
                        _info = null;
                        _inSave = false;
                        _lastGamePtr = 0;
                        _timeScale = IntPtr.Zero;
                        failedPid = 0;
                        warnedPid = 0;
                        connectRetries = 0;
                        queryFails = 0;
                        Mem.Detach();
                        ResetToggleBadges();
                    }

                    if (_bridge == null)
                    {
                        if (failedPid == _pid)
                        {
                            if (unchecked(Environment.TickCount - failedAt) < 10000)
                            {
                                _stopWatch.Wait(2500);
                                continue;
                            }
                            failedPid = 0;
                            failedAt = 0;
                            connectRetries = 0;
                        }

                        if (_runtimeKind == GameRuntimeKind.Mono && !Mem.Attach(_pid))
                        {
                            failedPid = _pid; failedAt = Environment.TickCount;
                            SetStatus(ConnPhase.Error, "● 权限不足，请以管理员运行", ERR, "Mem.Attach failed：无法访问游戏进程，可能权限不足");
                            Log("[失败] 无法访问游戏进程，请右键以管理员身份运行修改器");
                            _stopWatch.Wait(2500);
                            continue;
                        }

                        string dllErr;
                        string dllPath = Bridge.EnsureBridgeDll(out dllErr);
                        if (dllPath == null)
                        {
                            failedPid = _pid; failedAt = Environment.TickCount;
                            SetStatus(ConnPhase.Error, "● 启动组件异常", ERR, dllErr);
                            Log("[失败] " + dllErr);
                            _stopWatch.Wait(2500);
                            continue;
                        }

                        SetStatus(ConnPhase.WaitingMono, "● 正在连接游戏…", WARN);
                        string connErr;
                        Bridge br = Bridge.Connect(_pid, dllPath, out connErr);
                        if (br == null)
                        {
                            connectRetries++;
                            bool fatal = connErr != null && (connErr.Contains("管理员") || connErr.Contains("缺少"));
                            if (fatal || connectRetries >= 3)
                            {
                                failedPid = _pid; failedAt = Environment.TickCount;
                                SetStatus(ConnPhase.Error, "● 连接游戏失败", ERR, connErr);
                                Log("[失败] " + (connErr ?? "连接游戏失败"));
                            }
                            _stopWatch.Wait(2500);
                            continue;
                        }
                        if (br.IsCoreClr || _runtimeKind == GameRuntimeKind.CoreClr)
                        {
                            string helpErr;
                            if (!br.EnsureHelperLoaded(out helpErr))
                            {
                                connectRetries++;
                                if (connectRetries >= 3)
                                {
                                    failedPid = _pid; failedAt = Environment.TickCount;
                                    SetStatus(ConnPhase.Error, "● 连接游戏失败", ERR, helpErr);
                                    Log("[失败] " + (helpErr ?? "连接游戏失败"));
                                }
                                _stopWatch.Wait(2500);
                                continue;
                            }
                        }
                        _bridge = br;
                        connectRetries = 0;
                        queryFails = 0;
                        if (br.IsCoreClr)
                        {
                            SetStatus(ConnPhase.WaitingSave, "● 游戏已运行 (Moono)，等待进入存档…", WARN);
                            Log("[状态] 已检测到游戏（OniMoono），等待进入存档…");
                        }
                        else
                        {
                            SetStatus(ConnPhase.WaitingSave, "● 游戏已运行，等待进入存档…", WARN);
                            Log("[状态] 检测到游戏，等待进入存档…");
                        }
                    }

                    bool inSave, busy;
                    long gamePtr;
                    int gw, gh;
                    if (!_bridge.QuerySaveState(out inSave, out gamePtr, out gw, out gh, out busy))
                    {
                        if (!Bridge.IsProcessAlive(_pid)) continue;
                        if (++queryFails >= 3)
                        {
                            _bridge = null;
                            _inSave = false;
                            _info = null;
                            _lastGamePtr = 0;
                            queryFails = 0;
                            ResetToggleBadges();
                        }
                        _stopWatch.Wait(1000);
                        continue;
                    }
                    queryFails = 0;
                    if (busy)
                    {
                        _stopWatch.Wait(500);
                        continue;
                    }

                    if (!inSave)
                    {
                        string waitText = _bridge.IsCoreClr ? "● 游戏已运行 (Moono)，等待进入存档…" : "● 游戏已运行，等待进入存档…";
                        if (_inSave)
                        {
                            _inSave = false;
                            _info = null;
                            _lastGamePtr = 0;
                            ResetToggleBadges();
                            FeatureRuntime.Reset();
                            SetStatus(ConnPhase.WaitingSave, waitText, WARN);
                            Log("[状态] 已退出存档，等待重新载入…");
                        }
                        else if (_phase != ConnPhase.WaitingSave)
                        {
                            SetStatus(ConnPhase.WaitingSave, waitText, WARN);
                        }
                        _stopWatch.Wait(1000);
                        continue;
                    }

                    if (!_inSave || gamePtr != _lastGamePtr || (!_bridge.IsCoreClr && _info == null))
                    {
                        bool okConn = false;
                        if (_bridge.IsCoreClr)
                        {
                            _info = null;
                            _timeScale = IntPtr.Zero;
                            okConn = true;
                        }
                        else
                        {
                            MonoInfo mi = new MonoInfo();
                            if (_bridge.Init(mi))
                            {
                                _info = mi;
                                _timeScale = Mem.FindTimeScaleAddress();
                                okConn = true;
                            }
                        }
                        if (okConn)
                        {
                            _lastGamePtr = gamePtr;
                            _inSave = true;
                            ResetToggleBadges();
                            LoadElements();
                            RefreshSaveHeader();
                            if (_bridge.IsCoreClr)
                            {
                                SetStatus(ConnPhase.Ready, "● 已连接存档 (Moono) · 功能就绪", ACC);
                                Log("[就绪] 已自动连接 OniMoono 存档（地图 " + gw + "x" + gh + "）");
                            }
                            else
                            {
                                SetStatus(ConnPhase.Ready, "● 已连接存档 · 功能就绪", ACC);
                                Log("[就绪] 已自动连接存档（地图 " + gw + "x" + gh + "）");
                            }
                            FeatureRuntime.NotifySaveChanged(gamePtr);
                            if (_featurePage != null) _featurePage.OnConnected(_bridge);
                            RestoreSavedTogglesOnConnect(gamePtr);
                            if (TrainerSettings.OverlayEnabled)
                            {
                                try
                                {
                                    string dmErr;
                                    if (_bridge.EnsureHelperLoaded(out dmErr))
                                    {
                                        string dmRes = _bridge.RunHelperCmd("DISPLAYMODE borderless", out dmErr, 2000);
                                        if (dmRes != null && dmRes.IndexOf("switched:", StringComparison.OrdinalIgnoreCase) >= 0)
                                            Log("[完成] 已自动切换为无边框全屏，确保浮窗正常悬浮");
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }

                _stopWatch.Wait(1200);
            }
        }

        bool EnsureReady()
        {
            if (_inSave && _bridge != null && (_bridge.IsCoreClr || _info != null)) return true;
            if (_pid == 0) Log("[未就绪] 请先启动《缺氧》并进入存档");
            else Log("[未就绪] 等待进入游戏存档后再操作");
            return false;
        }

        void RunBg(string label, Action work)
        {
            if (_busy) { Log("[提示] 上一个任务尚未完成，请稍候…"); return; }
            _busy = true;
            Thread t = new Thread(() =>
            {
                try { work(); }
                catch (Exception e) { Log("[失败] " + label + "：" + e.Message); }
                finally { _busy = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        static bool ParseDone(string resp, out int val)
        {
            val = 0;
            if (string.IsNullOrEmpty(resp) || !resp.StartsWith("OK")) return false;
            Match m = Regex.Match(resp, @"done:(-?\d+)");
            if (m.Success) int.TryParse(m.Groups[1].Value, out val);
            return true;
        }

        static string ErrReason(string resp)
        {
            // 批A·A2：桥接 ERR / 未知错误统一转「人话 + 建议动作」
            if (string.IsNullOrEmpty(resp)) return UiMessage.Humanize("游戏进程未响应");
            return UiMessage.Humanize(resp);
        }

        void RefreshWorld()
        {
            if (_info == null) return;
            _info.ElemData = Mem.ReadU64(_info.GridElemField);
            _info.MassData = Mem.ReadU64(_info.GridMassField);
            _info.Width = Mem.ReadInt(_info.GridWidthField);
            _info.CellCount = Mem.ReadInt(_info.GridCellCountField);
            _info.Earned = Mem.ReadInt(_info.EarnedField);
            _info.Cycle = Mem.ReadInt(_info.CycleField);
            _info.Power = Mem.ReadFloat(_info.PowerField);
        }

        void LoadElements()
        {
            try
            {
                List<Elem> list = new List<Elem>();
                string cErr;
                string cResp = _bridge.RunHelperCmd("ELEMCATALOG", out cErr, 8000);
                if (!string.IsNullOrEmpty(cResp))
                {
                    foreach (string line in cResp.Replace("\r\n", "\n").Split('\n'))
                    {
                        string[] c = line.Split('\t');
                        if (c.Length < 12) continue;
                        int idx, hash, st;
                        float mm = 0f, dm = 0f, loC = 0f, hiC = 0f, defTC = 20f;
                        if (!int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx)) continue;
                        if (!int.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash)) continue;
                        if (!int.TryParse(c[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out st)) continue;
                        float.TryParse(c[4], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
                        float.TryParse(c[5], NumberStyles.Float, CultureInfo.InvariantCulture, out dm);
                        bool hasLo = c[6].Length > 0 && float.TryParse(c[6], NumberStyles.Float, CultureInfo.InvariantCulture, out loC);
                        bool hasHi = c[7].Length > 0 && float.TryParse(c[7], NumberStyles.Float, CultureInfo.InvariantCulture, out hiC);
                        float.TryParse(c[8], NumberStyles.Float, CultureInfo.InvariantCulture, out defTC);
                        Elem el = new Elem
                        {
                            Idx = idx,
                            Hash = hash,
                            IdName = c[2],
                            State = st & 3,
                            MaxMass = mm,
                            DefMass = dm > 0f ? dm : mm,
                            DefTempC = defTC,
                            HasLowTemp = hasLo,
                            HasHighTemp = hasHi,
                            LowTemp = hasLo ? (loC + 273.15f) : 0f,
                            HighTemp = hasHi ? (hiC + 273.15f) : 9999f,
                            MatCat = c[9],
                            Name = CleanName(c[11])
                        };
                        if (c[10].Length > 0)
                        {
                            foreach (string u in c[10].Split(','))
                                if (u.Length > 0) el.Uses.Add(u);
                        }
                        list.Add(el);
                    }
                }
                if (list.Count == 0)
                {
                    string resp = _bridge.Cmd("ELEMENTS");
                    if (resp == null || !resp.StartsWith("OK elems:")) return;
                    foreach (string line in resp.Split('\n'))
                    {
                        string s = line.Trim();
                        if (!s.Contains("|")) continue;
                        string[] p = s.Split('|');
                        if (p.Length < 7) continue;
                        int idx, hash, state;
                        float mm, lo, hi;
                        if (!int.TryParse(p[0], out idx)) continue;
                        if (!int.TryParse(p[1], out hash)) continue;
                        if (!int.TryParse(p[2], out state)) continue;
                        float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
                        float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out lo);
                        float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out hi);
                        list.Add(new Elem { Idx = idx, Hash = hash, MaxMass = mm, DefMass = mm, Name = CleanName(p[6]), State = state, LowTemp = lo, HighTemp = hi, HasLowTemp = lo > 0.5f && lo < 9990f, HasHighTemp = hi > 0.5f && hi < 9990f });
                    }
                }
                list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
                Elem defElem = list.Find(el => el.Name.Contains("氧") && el.Name.Contains("气"));
                if (defElem == null && list.Count > 0) defElem = list[0];
                SetUi(() =>
                {
                    _allElems = list;
                    if (_curElem == null || list.Find(x => x.Hash == _curElem.Hash) == null)
                        _curElem = defElem;
                    UpdateElemLabel();
                });
            }
            catch { }
        }

        void UpdateElemLabel()
        {
            if (_lblElem == null) return;
            if (_curElem == null)
            {
                _lblElem.Text = _inSave ? "（未选择）" : "（进入存档后自动加载）";
                if (_lblPhaseHint != null) _lblPhaseHint.Text = "相变边界：—";
                return;
            }
            _lblElem.Text = _curElem.Name + "（" + _curElem.StateLabel() + "）";
            if (_lblPhaseHint != null)
                _lblPhaseHint.Text = "相变：" + _curElem.PhaseRangeText() + " · 上限：" + _curElem.MaxMass.ToString("0.#", CultureInfo.InvariantCulture) + "kg";
        }

        void PickElement()
        {
            if (_allElems.Count == 0) { Log("[未就绪] 进入存档后即可选择元素"); return; }
            using (ElementPickerForm f = new ElementPickerForm(_allElems, _curElem, _bridge, Log))
            {
                if (f.ShowDialog(this) == DialogResult.OK && f.Selected != null)
                {
                    _curElem = f.Selected;
                    UpdateElemLabel();
                }
            }
            RefreshUndoState();
        }

        void RebuildQuickBarButtons()
        {
            if (_quickBarPanel == null || _quickBarPanel.IsDisposed) return;
            _quickBarPanel.SuspendLayout();
            while (_quickBarPanel.Controls.Count > 0)
            {
                Control old = _quickBarPanel.Controls[0];
                _quickBarPanel.Controls.RemoveAt(0);
                old.Dispose();
            }
            List<TrainerSettings.QuickSlotEntry> slots = TrainerSettings.GetQuickSlotsCopy();
            int n = Math.Min(slots.Count, TrainerSettings.MaxQuickSlots);
            if (n > 0)
            {
                int gap = 4;
                int availW = _quickBarPanel.ClientSize.Width > 0 ? _quickBarPanel.ClientSize.Width : 530;
                int slotW = Math.Max(46, (availW - gap * (n - 1)) / n);
                int h = _quickBarPanel.ClientSize.Height > 0 ? _quickBarPanel.ClientSize.Height : 28;
                int x = 0;
                for (int i = 0; i < n; i++)
                {
                    TrainerSettings.QuickSlotEntry qs = slots[i];
                    Button b = B(string.IsNullOrEmpty(qs.Label) ? qs.Key : qs.Label, x, 0, slotW, h, false);
                    b.AutoEllipsis = true;
                    b.Font = new Font("Microsoft YaHei UI", 8.25F);
                    b.Click += (s, e) => ApplyQuickSlot(qs);
                    if (_uiTip != null) _uiTip.SetToolTip(b, qs.Label + " (" + qs.MassOrCount + (qs.Kind == "spawn" ? "×" : "kg") + ", " + qs.TempC + "℃)");
                    _quickBarPanel.Controls.Add(b);
                    x += slotW + gap;
                }
            }
            _quickBarPanel.ResumeLayout();
        }

        void ApplyQuickSlot(TrainerSettings.QuickSlotEntry qs)
        {
            if (qs == null) return;
            if (qs.Kind == "spawn")
            {
                Log("[提示] 快捷生物「" + qs.Label + "」请在「选择物质 / 生物…」→ 生物页生成");
                return;
            }
            Elem match = _allElems.Find(el => (!string.IsNullOrEmpty(el.IdName) && string.Equals(el.IdName, qs.Key, StringComparison.OrdinalIgnoreCase))
                || string.Equals(el.Name, qs.Key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(el.Name, qs.Label, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                _curElem = match;
                if (qs.MassOrCount > 0f && _numMass != null)
                    _numMass.Value = Math.Max(_numMass.Minimum, Math.Min(_numMass.Maximum, (decimal)qs.MassOrCount));
                if (_numTemp != null)
                    _numTemp.Value = Math.Max(_numTemp.Minimum, Math.Min(_numTemp.Maximum, (decimal)qs.TempC));
                UpdateElemLabel();
                Log("[完成] 已切换快捷元素：" + match.Name + "（" + qs.MassOrCount + " kg，" + qs.TempC + "℃）");
                return;
            }
            ApplyElemPreset(qs.Label, qs.MassOrCount, qs.TempC);
        }

        void OpenQuickBarCustomizer()
        {
            List<TrainerSettings.QuickSlotEntry> work = TrainerSettings.GetQuickSlotsCopy();
            using (Form dlg = new Form())
            {
                dlg.Text = TrainerL10n.T("自定义快捷元素栏", "Customize Quick Bar");
                dlg.ClientSize = new Size(460, 392);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = C(BG);
                dlg.ForeColor = C(TXT);
                dlg.Font = _fontReg;

                Label lbl = new Label { Location = new Point(14, 12), Size = new Size(432, 22), ForeColor = C(SUB), Text = "" };
                ListBox lb = new ListBox { Location = new Point(14, 38), Size = new Size(432, 260), BackColor = C(CARD), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
                Button bUp = B("上移 ↑", 14, 308, 72, 28, false);
                Button bDn = B("下移 ↓", 92, 308, 72, 28, false);
                Button bDel = B("移除 ×", 170, 308, 72, 28, false);
                Button bAdd = B("+ 添加当前元素", 252, 308, 120, 28, true);
                Button bReset = B("恢复默认 8 项", 14, 348, 118, 28, false);
                Button bClose = B("关闭", 362, 348, 84, 28, false);

                Action reload = () =>
                {
                    int sel = lb.SelectedIndex;
                    lb.Items.Clear();
                    foreach (TrainerSettings.QuickSlotEntry q in work)
                        lb.Items.Add((q.Kind == "spawn" ? "[生物] " : "") + q.Label + "  (" + q.MassOrCount + (q.Kind == "spawn" ? "×" : "kg") + ", " + q.TempC + "℃)");
                    if (lb.Items.Count > 0) lb.SelectedIndex = Math.Max(0, Math.Min(sel < 0 ? 0 : sel, lb.Items.Count - 1));
                    lbl.Text = "当前 " + work.Count + " / " + TrainerSettings.MaxQuickSlots + " 项（最多显示 8 项，避免主界面显示不全）";
                    bAdd.Enabled = (_curElem != null && work.Count < TrainerSettings.MaxQuickSlots);
                };

                bUp.Click += (s, e) => { int i = lb.SelectedIndex; if (i > 0) { var tmp = work[i]; work[i] = work[i - 1]; work[i - 1] = tmp; reload(); lb.SelectedIndex = i - 1; } };
                bDn.Click += (s, e) => { int i = lb.SelectedIndex; if (i >= 0 && i < work.Count - 1) { var tmp = work[i]; work[i] = work[i + 1]; work[i + 1] = tmp; reload(); lb.SelectedIndex = i + 1; } };
                bDel.Click += (s, e) => { int i = lb.SelectedIndex; if (i >= 0) { work.RemoveAt(i); reload(); } };
                bAdd.Click += (s, e) =>
                {
                    if (_curElem == null || work.Count >= TrainerSettings.MaxQuickSlots) return;
                    work.Add(new TrainerSettings.QuickSlotEntry
                    {
                        Kind = "elem",
                        Key = !string.IsNullOrEmpty(_curElem.IdName) ? _curElem.IdName : _curElem.Name,
                        Label = _curElem.Name,
                        MassOrCount = _numMass != null ? (float)_numMass.Value : 100f,
                        TempC = _numTemp != null ? (float)_numTemp.Value : 20f
                    });
                    reload();
                    lb.SelectedIndex = work.Count - 1;
                };
                bReset.Click += (s, e) => { TrainerSettings.ResetDefaultQuickSlots(); work = TrainerSettings.GetQuickSlotsCopy(); reload(); };
                bClose.Click += (s, e) => dlg.Close();

                dlg.Controls.AddRange(new Control[] { lbl, lb, bUp, bDn, bDel, bAdd, bReset, bClose });
                reload();
                dlg.ShowDialog(this);
                TrainerSettings.SetQuickSlots(work);
                RebuildQuickBarButtons();
            }
        }

        static string CleanName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            int gt = raw.IndexOf('>');
            int end = raw.IndexOf("</link>", StringComparison.OrdinalIgnoreCase);
            string s;
            if (gt >= 0 && end > gt) s = raw.Substring(gt + 1, end - gt - 1);
            else if (gt >= 0) s = raw.Substring(gt + 1);
            else s = raw;
            int lt = s.IndexOf('<');
            if (lt > 0) s = s.Substring(0, lt);
            return s.Trim();
        }

        string CurrentColonyKey()
        {
            return _saveHeader != null && !string.IsNullOrEmpty(_saveHeader.ColonyGuid)
                ? _saveHeader.ColonyGuid
                : null;
        }

        void RefreshSaveHeader()
        {
            _saveHeader = null;
            if (_bridge == null || !_inSave)
            {
                RefreshSnapshotList();
                return;
            }
            try
            {
                string err;
                string savePath = _bridge.RunHelperCmd("SAVEPATH", out err, 2500);
                if (string.IsNullOrEmpty(savePath))
                {
                    Thread.Sleep(200);
                    savePath = _bridge.RunHelperCmd("SAVEPATH", out err, 2500);
                }
                if (!string.IsNullOrEmpty(savePath)) _savePath = savePath;
                SaveHeaderInfo header;
                if (!string.IsNullOrEmpty(_savePath) && SaveHeaderInspector.TryRead(_savePath, out header, out err))
                {
                    _saveHeader = header;
                    RefreshSnapshotList();
                    if (!string.IsNullOrEmpty(header.WarningHint))
                    {
                        // 批A·A2：存档头版本提示转人话；原始提示放 tooltip
                        string hintRaw = header.WarningHint;
                        Log("[提示] " + UiMessage.Humanize(hintRaw));
                        SetUi(() =>
                        {
                            if (_uiTip != null && _lblSaveHeader != null)
                                _uiTip.SetToolTip(_lblSaveHeader, "存档头原始提示：\r\n" + UiMessage.Detail(hintRaw));
                        });
                    }
                }
                else
                {
                    RefreshSnapshotList();
                }
            }
            catch
            {
                RefreshSnapshotList();
            }
        }

        void EnsureAutoBackupOnce()
        {
            if (!TrainerSettings.AutoBackupSave || !_inSave || _bridge == null) return;
            long ptr = _lastGamePtr;
            if (ptr == 0 || _backupDoneForPtr == ptr) return;
            try
            {
                string err;
                string savePath = _bridge.RunHelperCmd("SAVEPATH", out err, 2500);
                if (!string.IsNullOrEmpty(savePath) && File.Exists(savePath))
                {
                    SaveSnapshotInfo snap = SaveSnapshotManager.Capture(savePath, CurrentColonyKey(), "首次修改前自动快照", true);
                    _savePath = savePath;
                    _backupDoneForPtr = ptr;
                    RefreshSnapshotList();
                    Log("[保护] 已保存磁盘快照并更新 .sav.bak（" + snap.Length + " 字节）");
                }
            }
            catch (Exception e)
            {
                Log("[提示] 自动快照失败：" + e.Message);
            }
        }

        void CreateSaveSnapshot()
        {
            if (!EnsureReady()) return;
            RunBg("创建存档快照", () =>
            {
                try
                {
                    string err;
                    string savePath = _bridge.RunHelperCmd("SAVEPATH", out err, 2500);
                    if (string.IsNullOrEmpty(savePath)) throw new Exception(err ?? "无法获取存档路径");
                    _savePath = savePath;
                    if (_saveHeader == null)
                    {
                        SaveHeaderInfo hdr;
                        string hErr;
                        if (SaveHeaderInspector.TryRead(savePath, out hdr, out hErr)) _saveHeader = hdr;
                    }
                    SaveSnapshotInfo snap = SaveSnapshotManager.Capture(savePath, CurrentColonyKey(), "手动快照", false);
                    RefreshSnapshotList();
                    Log("[完成] 已创建磁盘快照：" + snap.Display + "（重启修改器仍可恢复）");
                }
                catch (Exception e)
                {
                    Log("[失败] 创建快照：" + e.Message);
                }
            });
        }

        void RestoreSelectedSnapshot()
        {
            if (_inSave)
            {
                ShowPopup("请先在游戏中退出到主菜单，再恢复存档快照。\n恢复过程中不能加载该存档。");
                return;
            }
            if (string.IsNullOrEmpty(_savePath) || _snapshots == null || _snapshots.Length == 0)
            {
                Log("[取消] 当前没有可恢复的快照");
                return;
            }
            int idx = (_snapshotList != null && _snapshotList.SelectedIndex >= 0 && _snapshotList.SelectedIndex < _snapshots.Length)
                ? _snapshotList.SelectedIndex
                : 0;
            SaveSnapshotInfo chosen = _snapshots[idx];
            // 批A·A8：恢复快照统一走自绘确认框（默认焦点=取消）
            if (!ConfirmDialog.Show(this,
                "恢复存档快照",
                "将用下面的快照覆盖当前存档文件：\n\n• 快照：" + chosen.Display + "\n• 目标文件：" + _savePath,
                "覆盖后当前存档内容会被替换；覆盖前会自动保留 .before-restore 安全备份（可手动还原）。",
                "继续恢复"))
                return;

            string target = _savePath;
            string cKey = CurrentColonyKey();
            RunBg("恢复存档快照", () =>
            {
                try
                {
                    SaveSnapshotInfo snap = SaveSnapshotManager.RestoreSnapshot(target, chosen.Id, cKey);
                    RefreshSnapshotList();
                    Log("[完成] 已恢复快照 " + snap.Display + "，请在游戏中重新载入存档");
                }
                catch (Exception e)
                {
                    Log("[失败] 恢复快照：" + e.Message);
                }
            });
        }

        void DeleteSelectedSnapshot()
        {
            if (_snapshots == null || _snapshots.Length == 0)
            {
                Log("[取消] 没有可删除的快照");
                return;
            }
            int idx = (_snapshotList != null && _snapshotList.SelectedIndex >= 0 && _snapshotList.SelectedIndex < _snapshots.Length)
                ? _snapshotList.SelectedIndex
                : -1;
            if (idx < 0)
            {
                ShowPopup("请先在下方列表中点击选中要删除的一条快照。");
                return;
            }
            SaveSnapshotInfo chosen = _snapshots[idx];
            // 批A·A8：删除快照统一走自绘确认框（默认焦点=取消）
            if (!ConfirmDialog.Show(this,
                "删除快照",
                "将永久删除选中的磁盘快照：\n\n" + chosen.Display,
                "删除后这份快照无法恢复，也无法再用来回滚存档。",
                "删除"))
                return;
            if (SaveSnapshotManager.DeleteSnapshot(_savePath, chosen.Id, CurrentColonyKey()))
            {
                RefreshSnapshotList();
                Log("[完成] 已删除快照：" + chosen.Display);
            }
        }

        void OpenSaveDirectory()
        {
            try
            {
                if (string.IsNullOrEmpty(_savePath) && _inSave && _bridge != null)
                {
                    string spErr;
                    string lazyPath = _bridge.RunHelperCmd("SAVEPATH", out spErr, 2500);
                    if (!string.IsNullOrEmpty(lazyPath))
                    {
                        _savePath = lazyPath;
                        RefreshSaveHeader();
                    }
                }
                if (string.IsNullOrEmpty(_savePath))
                {
                    Log("[提示] 请先进入一次存档以定位存档路径");
                    return;
                }
                string dir = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start("explorer.exe", dir);
            }
            catch (Exception e)
            {
                Log("[失败] 打开存档目录：" + e.Message);
            }
        }

        void OpenSnapshotDirectory()
        {
            try
            {
                string dir = !string.IsNullOrEmpty(_savePath)
                    ? SaveSnapshotManager.GetColonySnapshotDir(_savePath, CurrentColonyKey())
                    : SaveSnapshotManager.SnapshotsRootDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            }
            catch (Exception e)
            {
                Log("[失败] 打开快照目录：" + e.Message);
            }
        }

        void RefreshSnapshotList()
        {
            SetUi(() =>
            {
                SaveSnapshotInfo[] snaps = SaveSnapshotManager.GetSnapshots(_savePath, CurrentColonyKey());
                _snapshots = snaps;
                if (_snapshotList != null)
                {
                    _snapshotList.BeginUpdate();
                    _snapshotList.Items.Clear();
                    for (int i = 0; i < snaps.Length; i++) _snapshotList.Items.Add(snaps[i].Display);
                    if (snaps.Length > 0) _snapshotList.SelectedIndex = 0;
                    _snapshotList.EndUpdate();
                }
                SetToggleBadge(_lblSaveState, snaps.Length > 0, snaps.Length > 0 ? ("已存 " + snaps.Length + " 份") : "尚未快照");
                if (_lblSaveHeader != null)
                {
                    if (_saveHeader != null)
                    {
                        string hint = _saveHeader.WarningHint;
                        string shortHint = "";
                        if (!string.IsNullOrEmpty(hint))
                        {
                            if (hint.Contains("沙盒")) shortHint = "沙盒存档（建议先建快照）";
                            else if (hint.Contains("版本")) shortHint = "存档版本较新（建议先建快照）";
                            else shortHint = "有提示（悬停查看）";
                        }
                        _lblSaveHeader.Text = _saveHeader.DisplaySummary + (shortHint.Length == 0 ? "" : ("  ·  " + shortHint));
                        _lblSaveHeader.ForeColor = string.IsNullOrEmpty(hint) ? C(ACC) : C(WARN);
                        if (_uiTip != null)
                            _uiTip.SetToolTip(_lblSaveHeader, string.IsNullOrEmpty(hint)
                                ? "进入存档后自动读取存档头信息"
                                : ("存档头原始提示：\r\n" + UiMessage.Detail(hint) + "\r\n\r\n人话：\r\n" + UiMessage.Humanize(hint)));
                    }
                    else
                    {
                        _lblSaveHeader.Text = "存档头：进入存档后自动读取";
                        _lblSaveHeader.ForeColor = C(SUB);
                    }
                }
            });
        }

        void NotifyInGame(string msg)
        {
            if (!TrainerSettings.ShowInGameToast || !_inSave || _closing || string.IsNullOrEmpty(msg)) return;
            Bridge br = _bridge;
            if (br == null) return;
            Thread t = new Thread(() =>
            {
                try
                {
                    string err;
                    br.RunHelperCmd("POPFX " + msg, out err, 1500);
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ApplyElemPreset(string keyword, float defaultMassKg, float defaultTempC)
        {
            if (_allElems.Count == 0)
            {
                Log("[未就绪] 进入存档后即可快捷选择元素");
                return;
            }
            Elem match = null;
            if (keyword == "氧气")
                match = _allElems.Find(x => x.Name == "氧气") ?? _allElems.Find(x => x.Name.Contains("氧") && !x.Name.Contains("污") && (x.State & 3) == 1);
            else if (keyword == "水")
                match = _allElems.Find(x => x.Name == "水") ?? _allElems.Find(x => (x.State & 3) == 2 && x.Name.Contains("水") && !x.Name.Contains("污") && !x.Name.Contains("盐"));
            else
                match = _allElems.Find(x => x.Name == keyword) ?? _allElems.Find(x => x.Name.Contains(keyword));

            if (match == null)
            {
                Log("[提示] 当前存档元素列表中未找到元素：" + keyword);
                return;
            }
            _curElem = match;
            if (defaultMassKg > 0f && _numMass != null)
                _numMass.Value = Math.Max(_numMass.Minimum, Math.Min(_numMass.Maximum, (decimal)defaultMassKg));
            if (defaultTempC > -273f && _numTemp != null)
                _numTemp.Value = Math.Max(_numTemp.Minimum, Math.Min(_numTemp.Maximum, (decimal)defaultTempC));
            UpdateElemLabel();
            double lo = match.LowTemp - 273.15, hi = match.HighTemp - 273.15;
            Log("[完成] 已选择元素：" + match.Name + "（" + match.StateLabel() + "，相变边界 " + lo.ToString("0.#") + "℃ ~ " + hi.ToString("0.#") + "℃）");
        }

        // ---------- Tech ----------
        void TechAll()
        {
            if (!EnsureReady()) return;
            RunBg("科技全部解锁", () =>
            {
                EnsureAutoBackupOnce();
                string resp = _bridge.Cmd("RESEARCHALL", 1000, 6000);
                int count;
                if (ParseDone(resp, out count))
                {
                    Log("[完成] 科技树已全部解锁（" + count + " 项，建造菜单已刷新）");
                    NotifyInGame("全部科技已解锁 (" + count + ")");
                }
                else
                    Log("[失败] 科技全部解锁：" + ErrReason(resp));
            });
        }

        void TechPath()
        {
            if (!EnsureReady()) return;
            RunBg("选中科技路径解锁", () =>
            {
                EnsureAutoBackupOnce();
                string resp = _bridge.Cmd("RESEARCHPATHCUR", 1000, 5000);
                if (resp == "ERR no-selection")
                {
                    ShowPopup("请先在科技页面点击一个目标科技，再执行前置路径解锁。");
                    Log("[取消] 未在科技页点选目标科技");
                    return;
                }
                int count;
                if (ParseDone(resp, out count))
                {
                    Log("[完成] 选中科技及前置链已解锁（" + count + " 项）");
                    NotifyInGame("科技路径已解锁 (" + count + ")");
                }
                else
                    Log("[失败] 选中路径解锁：" + ErrReason(resp));
            });
        }

        // ---------- Skills ----------
        static int PointsFromXp(float xp, int earned, int cycle, float power)
        {
            if (xp <= 0) return 0;
            double v = Math.Pow(xp / (cycle * 600.0), 1.0 / power) * earned;
            return (int)Math.Floor(v);
        }

        static float XpForPoints(int n, int earned, int cycle, float power)
        {
            if (n <= 0) return 0f;
            double v = Math.Pow(n / (double)earned, power) * cycle * 600.0;
            return (float)v + 1f;
        }

        internal static List<long> ParseHexPtrList(string resp, string expectedPrefix)
        {
            if (string.IsNullOrEmpty(resp) || !resp.StartsWith(expectedPrefix, StringComparison.Ordinal))
                return null;
            List<long> list = new List<long>();
            foreach (string tok in resp.Split(' '))
            {
                string x = tok.Trim();
                if (x.Length < 6) continue;
                long v;
                if (long.TryParse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v != 0)
                    list.Add(v);
            }
            return list;
        }

        internal static bool NeedsSkillRescan(int matchedCount, int liveCount, int coveredLiveIdentCount)
        {
            return matchedCount == 0 || (liveCount > 0 && coveredLiveIdentCount < liveCount);
        }

        internal static List<long> FilterResumeCandidates(
            IEnumerable<long> candidates,
            HashSet<long> live,
            Func<long, ulong> readVtable,
            ulong expectedVtable,
            Func<long, long> readIdent,
            Func<long, float> readXp,
            out HashSet<long> coveredLiveIdents)
        {
            coveredLiveIdents = new HashSet<long>();
            List<long> res = new List<long>();
            if (candidates == null) return res;
            HashSet<long> seenIdent = new HashSet<long>();
            foreach (long a in candidates)
            {
                if (a == 0) continue;
                if (readVtable(a) != expectedVtable) continue;
                long ident = readIdent(a);
                if (ident == 0) continue;
                bool isLive = live != null && live.Contains(ident);
                if (live != null && live.Count > 0 && !isLive) continue;
                float xp = readXp(a);
                if (float.IsNaN(xp) || float.IsInfinity(xp) || xp < 0f) continue;
                if (!seenIdent.Add(ident)) continue;
                res.Add(a);
                if (isLive) coveredLiveIdents.Add(ident);
            }
            return res;
        }

        HashSet<long> ReadLiveIds()
        {
            HashSet<long> set = new HashSet<long>();
            if (_bridge == null) return set;
            List<long> parsed = ParseHexPtrList(_bridge.Cmd("LIVEIDS"), "OK liveids");
            if (parsed != null)
            {
                foreach (long v in parsed) set.Add(v);
            }
            return set;
        }

        List<long> ReadLiveResumes()
        {
            if (_bridge == null) return null;
            return ParseHexPtrList(_bridge.Cmd("LIVERESUMES"), "OK liveresumes");
        }

        void EnsureSkillScan()
        {
            if (_info.SkillObjects.Count == 0)
            {
                Log("[执行中] 首次扫描复制人数据，请稍候…");
                _info.SkillObjects = Mem.ScanPointer(_info.VtSkill);
            }
        }

        List<long> CollectLiveResumes(IEnumerable<long> source, HashSet<long> live, out HashSet<long> coveredLiveIdents)
        {
            return FilterResumeCandidates(
                source,
                live,
                a => (ulong)Mem.ReadU64(a),
                _info.VtSkill,
                a => Mem.ReadU64(a + _info.OffIdentity),
                a => Mem.ReadFloat(a + _info.OffXp),
                out coveredLiveIdents);
        }

        List<long> ResolveLiveResumes()
        {
            HashSet<long> unusedLive;
            return ResolveLiveResumes(out unusedLive);
        }

        List<long> ResolveLiveResumes(out HashSet<long> live)
        {
            live = ReadLiveIds();
            List<long> direct = ReadLiveResumes();
            if (direct != null)
            {
                if (direct.Count == 0 && live.Count == 0)
                {
                    _info.SkillObjects = new List<long>();
                    return new List<long>();
                }
                HashSet<long> directCovered;
                List<long> directTargets = CollectLiveResumes(direct, live, out directCovered);
                if (directTargets.Count > 0 && !NeedsSkillRescan(directTargets.Count, live.Count, directCovered.Count))
                {
                    _info.SkillObjects = directTargets;
                    return directTargets;
                }
            }

            EnsureSkillScan();
            HashSet<long> covered;
            List<long> targets = CollectLiveResumes(_info.SkillObjects, live, out covered);
            if (NeedsSkillRescan(targets.Count, live.Count, covered.Count))
            {
                if (_info.SkillObjects.Count > 0 && live.Count > covered.Count)
                    Log("[更新] 检测到复制人数变化（当前 " + live.Count + " 名），正在刷新数据…");
                _info.SkillObjects = Mem.ScanPointer(_info.VtSkill);
                targets = CollectLiveResumes(_info.SkillObjects, live, out covered);
            }
            return targets;
        }

        void Skill(bool all)
        {
            if (!EnsureReady()) return;
            if (_bridge != null && _bridge.IsCoreClr)
            {
                RunBg(all ? "全体技能学满" : "全体技能点 +1", () =>
                {
                    EnsureAutoBackupOnce();
                    string err;
                    string resp = _bridge.RunHelperCmd(all ? "SKILLALL" : "SKILLADD", out err, all ? 15000 : 5000);
                    if (resp == null)
                    {
                        Log("[失败] " + (all ? "全体技能学满：" : "全体技能点 +1：") + ErrReason(err));
                        return;
                    }
                    if (all)
                    {
                        Match m = Regex.Match(resp, @"done:(\d+)/(\d+)");
                        if (m.Success)
                        {
                            int ok = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                            int total = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                            if (ok == total)
                                Log("[完成] 全体技能已学满（" + ok + " 名复制人）");
                            else
                                Log("[部分完成] 技能学满：" + ok + "/" + total + " 名复制人");
                        }
                        else
                            Log("[完成] 全体技能已学满");
                        NotifyInGame("全体技能已学满");
                    }
                    else
                    {
                        Match m = Regex.Match(resp, @"done:(\d+)");
                        if (m.Success)
                            Log("[完成] 全体技能点 +1（" + m.Groups[1].Value + " 名复制人，上限 50）");
                        else
                            Log("[完成] 全体技能点 +1（上限 50）");
                        NotifyInGame("全员技能点 +1");
                    }
                });
                return;
            }
            RunBg(all ? "全体技能学满" : "全体技能点 +1", () =>
            {
                EnsureAutoBackupOnce();
                RefreshWorld();
                List<long> targets = ResolveLiveResumes();
                if (targets.Count == 0)
                {
                    Log("[失败] 未找到存活复制人");
                    return;
                }
                foreach (long a in targets)
                {
                    float xp = Mem.ReadFloat(a + _info.OffXp);
                    if (all)
                    {
                        Mem.WriteFloat(a + _info.OffXp, XpForPoints(50, _info.Earned, _info.Cycle, _info.Power));
                    }
                    else
                    {
                        int pts = PointsFromXp(xp, _info.Earned, _info.Cycle, _info.Power);
                        int np = Math.Min(pts + 1, 50);
                        Mem.WriteFloat(a + _info.OffXp, XpForPoints(np, _info.Earned, _info.Cycle, _info.Power) + 1f);
                    }
                }
                if (all)
                {
                    int ok = 0;
                    foreach (long a in targets)
                    {
                        string resp = _bridge.Cmd("SWAPDICT " + a.ToString("x"), 1000, 6000);
                        int n;
                        if (ParseDone(resp, out n)) ok++;
                    }
                    if (ok == targets.Count)
                        Log("[完成] 全体技能已学满（" + ok + " 名复制人）");
                    else
                        Log("[部分完成] 技能学满：" + ok + "/" + targets.Count + " 名复制人");
                    NotifyInGame("全体技能已学满");
                }
                else
                {
                    Log("[完成] 全体技能点 +1（" + targets.Count + " 名复制人，上限 50）");
                    NotifyInGame("全员技能点 +1");
                }
            });
        }

        void OpenDupeSkillForm()
        {
            if (!EnsureReady()) return;
            if (_bridge != null && _bridge.IsCoreClr)
            {
                RunBg("读取复制人列表", () =>
                {
                    EnsureAutoBackupOnce();
                    string err;
                    string resp = _bridge.RunHelperCmd("DUPESKILLLIST", out err, 5000);
                    if (resp == null)
                    {
                        Log("[失败] 读取复制人列表：" + ErrReason(err));
                        return;
                    }
                    List<DupeInfo> list = new List<DupeInfo>();
                    int anon = 0;
                    string[] lines = resp.Split('\n');
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string ln = lines[i].Trim();
                        if (ln.Length == 0) continue;
                        string[] p = ln.Split('|');
                        if (p.Length < 4) continue;
                        int instId, pts;
                        if (!int.TryParse(p[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out instId)) continue;
                        if (!int.TryParse(p[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pts)) pts = 0;
                        string model = p[2].Trim();
                        string name = p[3].Trim();
                        if (string.IsNullOrEmpty(name))
                            name = (model.Contains("Bionic") ? "仿生人#" : "复制人#") + (++anon);
                        list.Add(new DupeInfo { InstanceId = instId, Name = name, Points = pts });
                    }
                    list.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCulture));
                    if (list.Count == 0) { Log("[失败] 未找到存活复制人"); return; }
                    SetUi(() =>
                    {
                        using (DupeSkillForm f = new DupeSkillForm(list, ApplyDupePoints))
                            f.ShowDialog(this);
                    });
                });
                return;
            }
            RunBg("读取复制人列表", () =>
            {
                EnsureAutoBackupOnce();
                List<long> targets = ResolveLiveResumes();
                List<DupeInfo> list = new List<DupeInfo>();
                int anon = 0;
                foreach (long a in targets)
                {
                    long ident = Mem.ReadU64(a + _info.OffIdentity);
                    if (ident == 0) continue;
                    string name = "", model = "";
                    string nr = _bridge.Cmd("NAME " + ident.ToString("x"));
                    if (nr != null && nr.StartsWith("OK name:"))
                    {
                        string payload = nr.Substring(8).Trim();
                        int bar = payload.IndexOf('|');
                        if (bar >= 0)
                        {
                            name = payload.Substring(0, bar).Trim();
                            model = payload.Substring(bar + 1).Trim();
                            if (model.StartsWith("model:")) model = model.Substring(6).Trim();
                        }
                        else name = payload;
                    }
                    if (string.IsNullOrEmpty(name))
                        name = (model.Contains("Bionic") ? "仿生人#" : "复制人#") + (++anon);
                    float xp = Mem.ReadFloat(a + _info.OffXp);
                    list.Add(new DupeInfo
                    {
                        Resume = a,
                        Name = name,
                        Points = PointsFromXp(xp, _info.Earned, _info.Cycle, _info.Power)
                    });
                }
                list.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCulture));
                if (list.Count == 0) { Log("[失败] 未找到存活复制人"); return; }
                SetUi(() =>
                {
                    using (DupeSkillForm f = new DupeSkillForm(list, ApplyDupePoints))
                        f.ShowDialog(this);
                });
            });
        }

        void ApplyDupePoints(DupeInfo d, int add)
        {
            if (d == null || add <= 0) return;
            if (_bridge != null && _bridge.IsCoreClr)
            {
                string err;
                string cmd = string.Format(CultureInfo.InvariantCulture, "DUPESKILLADD {0} {1}", d.InstanceId, add);
                string resp = _bridge.RunHelperCmd(cmd, out err, 4000);
                if (resp == null)
                {
                    Log("[失败] 添加技能点：" + ErrReason(err));
                    return;
                }
                if (resp.StartsWith("capped:", StringComparison.Ordinal))
                {
                    d.Points = 50;
                    Log("[提示] " + d.Name + " 已达技能点上限（50 点）");
                    return;
                }
                Match m = Regex.Match(resp, @"pts:(\d+)");
                if (m.Success)
                {
                    int newPts = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    d.Points = newPts;
                    Log("[完成] " + d.Name + " 技能点已设为 " + newPts + " 点");
                }
                else
                {
                    Log("[完成] " + d.Name + " 技能点已更新");
                }
                return;
            }
            if (_info == null) return;
            float xp = Mem.ReadFloat(d.Resume + _info.OffXp);
            int pts = PointsFromXp(xp, _info.Earned, _info.Cycle, _info.Power);
            int np = Math.Min(pts + add, 50);
            if (np == pts)
            {
                Log("[提示] " + d.Name + " 已达技能点上限（50 点）");
                return;
            }
            float nxp = XpForPoints(np, _info.Earned, _info.Cycle, _info.Power) + 1f;
            Mem.WriteFloat(d.Resume + _info.OffXp, nxp);
            d.Points = np;
            Log("[完成] " + d.Name + " 技能点已设为 " + np + " 点");
        }

        // ---------- Cell Spawn (gas / liquid / solid unified) ----------
        void ShowPopup(string msg)
        {
            if (_pid > 0 && OverlayWin32.GetForegroundProcessId() == _pid)
            {
                string oneLine = (msg ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (_overlayForm != null && !_overlayForm.IsDisposed)
                    _overlayForm.ShowStatusToast(oneLine, true);
                NotifyInGame(oneLine.Length > 36 ? oneLine.Substring(0, 36) : oneLine);
                return;
            }
            SetUi(() => MessageBox.Show(this, msg, "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }

        void Spawn()
        {
            if (!EnsureReady()) return;
            Elem el = _curElem;
            if (el == null) { Log("[取消] 请先选择元素"); return; }
            float mass = (float)_numMass.Value;
            float tempC = (float)_numTemp.Value;
            float tempK = tempC + 273.15f;
            if (mass <= 0f) { Log("[取消] 质量必须大于 0"); return; }

            // Unified natural solid block placement via Helper when chosen element is a solid
            if ((el.State & 3) == 3)
            {
                bool force = _chkForceSolid != null && _chkForceSolid.Checked;
                string sCmd = string.Format(CultureInfo.InvariantCulture, "CELLSOLID {0} {1} {2} {3}", el.Hash, mass, tempK, force ? 1 : 0);
                RunCellTool(sCmd, "写入自然固体块 " + el.Name);
                return;
            }

            RunBg("单格刷资源", () =>
            {
                EnsureAutoBackupOnce();
                string cmd = string.Format(CultureInfo.InvariantCulture, "CELLSPAWNCURSOR {0} {1} {2}", el.Hash, mass, tempK);
                string err;
                string resp = _bridge.RunHelperCmd(cmd, out err, 4000);
                if (resp != null)
                {
                    RefreshUndoState();
                    Log("[完成] 已写入 " + el.Name + "（" + mass + " kg，" + tempC.ToString("0.#") + "℃，可撤销）");
                    NotifyInGame("写入 " + el.Name);
                }
                else if (!string.IsNullOrEmpty(err) && err.StartsWith("ERR solid|", StringComparison.Ordinal))
                {
                    string curName = err.Substring("ERR solid|".Length);
                    if (string.IsNullOrEmpty(curName)) curName = "固体";
                    ShowPopup("目标格是固体（" + curName + "），无法刷入气体/液体。\n请先在游戏地图左键选中一格气体、液体或真空格（或先选择固体元素并勾选覆盖自然固体砖）。");
                    Log("[取消] 目标格是固体（" + curName + "）");
                }
                else
                    Log("[失败] 写入元素：" + ErrReason(err));
            });
        }

        // ---------- Speed & Pause ----------
        internal static bool IsEditableTextControl(Control ctl)
        {
            Control cur = ctl;
            while (cur != null)
            {
                TextBoxBase tb = cur as TextBoxBase;
                if (tb != null) return !tb.ReadOnly;
                if (cur is UpDownBase || cur is NumericUpDown) return true;
                ComboBox cb = cur as ComboBox;
                if (cb != null && cb.DropDownStyle != ComboBoxStyle.DropDownList) return true;
                cur = cur.Parent;
            }
            return false;
        }

        sealed class TrainerSpeedKeyFilter : IMessageFilter
        {
            const int WM_KEYDOWN = 0x0100;
            const int WM_CHAR = 0x0102;
            readonly MainForm _owner;
            int _swallowCharKey;
            int _swallowCharTick;

            public TrainerSpeedKeyFilter(MainForm owner)
            {
                _owner = owner;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg == WM_CHAR)
                {
                    if (_swallowCharKey != 0)
                    {
                        int elapsed = unchecked(Environment.TickCount - _swallowCharTick);
                        int ch = (int)m.WParam;
                        if (elapsed <= 100 && ch == _swallowCharKey)
                        {
                            _swallowCharKey = 0;
                            return true;
                        }
                        if (elapsed > 100) _swallowCharKey = 0;
                    }
                    return false;
                }
                if (m.Msg != WM_KEYDOWN) return false;
                if (_owner == null || _owner._closing || _owner.IsDisposed) return false;
                if (!_owner._inSave || _owner._bridge == null) return false;
                if (Control.ModifierKeys != Keys.None) return false;

                Keys key = (Keys)((int)m.WParam & (int)Keys.KeyCode);
                if (key != Keys.Space && key != Keys.Tab) return false;

                Control ctl = Control.FromChildHandle(m.HWnd);
                if (ctl == null && Form.ActiveForm != null) ctl = Form.ActiveForm.ActiveControl;
                Form top = ctl != null ? ctl.FindForm() : Form.ActiveForm;
                if (top != _owner && (top == null || top != _owner._overlayForm)) return false;

                if (IsEditableTextControl(ctl)) return false;

                // Swallow paired WM_CHAR ('\t' / ' ') and ignore key auto-repeat while held.
                _swallowCharKey = (int)key;
                _swallowCharTick = Environment.TickCount;
                if (((long)m.LParam & 0x40000000L) != 0) return true;

                if (key == Keys.Space)
                    _owner.TogglePauseFromUi();
                else
                    _owner.CycleSpeedFromUi();
                return true;
            }
        }

        static void ParseSpeedStatus(string resp, out bool hasSpeed, out bool paused, out float spd)
        {
            hasSpeed = false;
            paused = false;
            spd = 1f;
            if (string.IsNullOrEmpty(resp)) return;
            bool gotP = false, gotS = false;
            string[] parts = resp.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.StartsWith("OK ", StringComparison.OrdinalIgnoreCase))
                    part = part.Substring(3).Trim();
                int idx = part.IndexOf(':');
                if (idx <= 0) continue;
                string k = part.Substring(0, idx).Trim();
                string v = part.Substring(idx + 1).Trim();
                if (k == "paused") { paused = (v == "1"); gotP = true; }
                else if (k == "speed")
                {
                    float sv;
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out sv) &&
                        (sv > 0.05f || (TrainerSettings.SpeedMapEnabled && sv >= 0f)))
                    {
                        spd = sv;
                        gotS = true;
                    }
                }
            }
            hasSpeed = gotP || gotS;
        }

        void UpdateSpeedUiState()
        {
            SetUi(() =>
            {
                if (_closing || IsDisposed) return;
                if (_sldSpeed != null && !_sldSpeed.IsDragging) _sldSpeed.SetValueSilently(_currentSpeed);
                string fmt = _currentSpeed <= 0.01f ? TrainerL10n.T("暂停", "Pause") : (UiStepSlider.FormatSpeed(_currentSpeed) + "x");
                if (_btnPause != null)
                {
                    _btnPause.Text = _gamePaused
                        ? TrainerL10n.T("▶ 继续", "▶ Play")
                        : TrainerL10n.T("⏸ 暂停", "⏸ Pause");
                    _btnPause.BackColor = C(_gamePaused ? ACC : BTN);
                    _btnPause.ForeColor = C(_gamePaused ? BG : TXT);
                }
                for (int i = 0; i < _btnSpeedStops.Length; i++)
                {
                    Button bs = _btnSpeedStops[i];
                    if (bs == null) continue;
                    bool on = Math.Abs(_currentSpeed - SpeedStops[i]) < 0.03f;
                    bs.BackColor = C(on ? ACC : BTN);
                    bs.ForeColor = C(on ? BG : TXT);
                }
                if (_btnSpeedCfg != null)
                {
                    bool mapOn = TrainerSettings.SpeedMapEnabled;
                    _btnSpeedCfg.BackColor = C(mapOn ? ACC : BTN);
                    _btnSpeedCfg.ForeColor = C(mapOn ? BG : TXT);
                }
                if (_gamePaused && TrainerSettings.SpeedMapEnabled && TrainerSettings.SpeedMapPause > 0.05f)
                    SetToggleBadge(_lblSpeedState, true, "原暂停档：" + fmt);
                else if (!_gamePaused && _currentSpeed <= 0.01f)
                    SetToggleBadge(_lblSpeedState, true, "已暂停（当前档位）");
                else if (_gamePaused)
                    SetToggleBadge(_lblSpeedState, true, "已暂停 · 预设 " + fmt + "（空格继续）");
                else
                    SetToggleBadge(_lblSpeedState, _speedApplied, _speedApplied ? ("已开启：" + fmt) : "当前：1x（空格暂停 / Tab切速）");
            });
        }

        void OpenSpeedConfigForm()
        {
            if (_speedConfigForm != null && !_speedConfigForm.IsDisposed)
            {
                _speedConfigForm.RefreshSelection();
                if (_speedConfigForm.WindowState == FormWindowState.Minimized)
                    _speedConfigForm.WindowState = FormWindowState.Normal;
                _speedConfigForm.Activate();
                return;
            }
            _speedConfigForm = new SpeedConfigForm(ApplySpeedSlotMappingToGame);
            _speedConfigForm.Show(this);
        }

        static string FormatSpeedSlotVal(float v)
        {
            return v <= 0.05f ? TrainerL10n.T("暂停", "Pause") : (v.ToString("0.##", CultureInfo.InvariantCulture) + "×");
        }

        void ApplySpeedSlotMappingToGame(bool logResult)
        {
            UpdateSpeedUiState();
            if (!_inSave || _bridge == null)
            {
                if (logResult)
                    Log("[提示] 速度替换已保存，进入存档后自动生效");
                return;
            }
            Bridge br = _bridge;
            bool en = TrainerSettings.SpeedMapEnabled;
            float pSpd = TrainerSettings.SpeedMapPause;
            float s1 = TrainerSettings.SpeedMap1;
            float s2 = TrainerSettings.SpeedMap2;
            float s3 = TrainerSettings.SpeedMap3;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string cmd = string.Format(CultureInfo.InvariantCulture,
                        "SPEEDCTL slots:{0}|{1:0.##}|{2:0.##}|{3:0.##}|{4:0.##}",
                        en ? 1 : 0, pSpd, s1, s2, s3);
                    string err;
                    string resp = br.RunHelperCmd(cmd, out err, 3000);
                    bool hasSpd, pFlag;
                    float spdVal;
                    ParseSpeedStatus(resp, out hasSpd, out pFlag, out spdVal);
                    if (hasSpd)
                    {
                        _gamePaused = pFlag;
                        _currentSpeed = spdVal;
                        _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                        UpdateSpeedUiState();
                        if (logResult)
                        {
                            if (en)
                            {
                                Log("[完成] 原版速度已替换：停→" + FormatSpeedSlotVal(pSpd)
                                    + "，1×→" + FormatSpeedSlotVal(s1)
                                    + "，2×→" + FormatSpeedSlotVal(s2)
                                    + "，3×→" + FormatSpeedSlotVal(s3));
                            }
                            else
                            {
                                Log("[完成] 已恢复游戏原版默认速度（暂停 / 1× / 2× / 3×）");
                            }
                        }
                    }
                    else if (logResult)
                    {
                        Log("[失败] 速度替换：" + ErrReason(err));
                    }
                }
                catch { }
            });
        }

        void RunCellTempDelta(bool cool)
        {
            int d = _numDeltaTemp != null ? Math.Max(1, Math.Min(500, (int)_numDeltaTemp.Value)) : 20;
            int signed = cool ? -d : d;
            RunCellTool("CELLTEMP " + signed.ToString(CultureInfo.InvariantCulture),
                (cool ? "目标格降温 -" : "目标格升温 +") + d + "℃");
        }

        void ClearDismissibleNotifications()
        {
            if (!EnsureReady()) return;
            RunBg("清理左侧可关闭消息", () =>
            {
                string err;
                string resp = _bridge.RunHelperCmd("CLEAR_NOTIFICATIONS", out err, 5000);
                if (resp == null)
                {
                    Log("[失败] 清理消息：" + ErrReason(err));
                    return;
                }
                int cleared = 0;
                int rows = 0;
                string[] parts = resp.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    int col = parts[i].IndexOf(':');
                    if (col <= 0) continue;
                    string k = parts[i].Substring(0, col).Trim();
                    string v = parts[i].Substring(col + 1).Trim();
                    if (k.EndsWith("cleared", StringComparison.OrdinalIgnoreCase)) int.TryParse(v, out cleared);
                    else if (k == "rows") int.TryParse(v, out rows);
                }
                if (cleared <= 0)
                {
                    Log("[提示] 当前左侧没有可关闭的消息");
                    return;
                }
                if (rows > 0 && rows != cleared)
                    Log("[完成] 已清理 " + rows + " 组（共 " + cleared + " 条）可关闭消息");
                else
                    Log("[完成] 已清理 " + cleared + " 条可关闭消息");
                NotifyInGame("已清理 " + cleared + " 条消息");
            });
        }

        void PollSpeedStatus()
        {
            if (_closing || IsDisposed || _busy || !_inSave || _bridge == null) return;
            if (Thread.VolatileRead(ref _speedApplying) != 0 || (_sldSpeed != null && _sldSpeed.IsDragging)) return;
            if (Interlocked.CompareExchange(ref _speedSyncPolling, 1, 0) != 0) return;
            Bridge br = _bridge;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string err;
                    string resp = br.RunHelperCmd("SPEEDCTL status", out err, 1200);
                    if (_closing || IsDisposed || !IsHandleCreated) return;
                    if (Thread.VolatileRead(ref _speedApplying) != 0 || (_sldSpeed != null && _sldSpeed.IsDragging)) return;
                    bool hasSpd, pFlag;
                    float spdVal;
                    ParseSpeedStatus(resp, out hasSpd, out pFlag, out spdVal);
                    if (hasSpd && (pFlag != _gamePaused || Math.Abs(spdVal - _currentSpeed) > 0.02f))
                    {
                        _gamePaused = pFlag;
                        _currentSpeed = spdVal;
                        _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                        UpdateSpeedUiState();
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _speedSyncPolling, 0); }
            });
        }

        void TogglePauseFromUi()
        {
            if (_closing || IsDisposed || !_inSave || _bridge == null) return;
            Bridge br = _bridge;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string err;
                    string resp = br.RunHelperCmd("SPEEDCTL toggle_pause", out err, 2000);
                    bool hasSpd, pFlag;
                    float spdVal;
                    ParseSpeedStatus(resp, out hasSpd, out pFlag, out spdVal);
                    if (hasSpd)
                    {
                        _gamePaused = pFlag;
                        _currentSpeed = spdVal;
                        _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                        UpdateSpeedUiState();
                        string fmt = UiStepSlider.FormatSpeed(spdVal);
                        Log(pFlag ? "[完成] 游戏已暂停" : "[完成] 游戏已继续（" + fmt + "x）");
                        NotifyInGame(pFlag ? "已暂停" : ("继续 " + fmt + "x"));
                    }
                    else if (!string.IsNullOrEmpty(err))
                    {
                        Log("[失败] 切换暂停：" + ErrReason(err));
                    }
                }
                catch { }
            });
        }

        void CycleSpeedFromUi()
        {
            if (_closing || IsDisposed || !_inSave || _bridge == null) return;
            Bridge br = _bridge;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string err;
                    string resp = br.RunHelperCmd("SPEEDCTL cycle", out err, 2000);
                    bool hasSpd, pFlag;
                    float spdVal;
                    ParseSpeedStatus(resp, out hasSpd, out pFlag, out spdVal);
                    if (hasSpd)
                    {
                        _gamePaused = pFlag;
                        _currentSpeed = spdVal;
                        _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                        UpdateSpeedUiState();
                        string fmt = UiStepSlider.FormatSpeed(spdVal);
                        Log("[完成] 游戏倍速已设为 " + fmt + "x");
                        NotifyInGame("倍速 " + fmt + "x");
                    }
                    else if (!string.IsNullOrEmpty(err))
                    {
                        Log("[失败] 循环切速：" + ErrReason(err));
                    }
                }
                catch { }
            });
        }

        void ApplySpeed(float v)
        {
            float spd = Math.Max(1f, Math.Min(12f, v));
            if (!EnsureReady())
            {
                UpdateSpeedUiState();
                return;
            }
            lock (_speedApplyLock)
            {
                _pendingSpeedVal = spd;
                _hasPendingSpeed = true;
            }
            if (Interlocked.CompareExchange(ref _speedApplying, 1, 0) != 0) return;
            Bridge br = _bridge;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    while (!_closing && !IsDisposed && br != null)
                    {
                        float target;
                        lock (_speedApplyLock)
                        {
                            if (!_hasPendingSpeed) break;
                            target = _pendingSpeedVal;
                            _hasPendingSpeed = false;
                        }
                        string fmt = UiStepSlider.FormatSpeed(target);
                        string err;
                        string hResp = br.RunHelperCmd("SPEEDCTL set:" + fmt, out err, 3000);
                        bool hasSpd, pFlag;
                        float spdVal;
                        ParseSpeedStatus(hResp, out hasSpd, out pFlag, out spdVal);
                        if (hasSpd)
                        {
                            _gamePaused = pFlag;
                            _currentSpeed = spdVal;
                            _speedApplied = (Math.Abs(spdVal - 1f) > 0.01f);
                            UpdateSpeedUiState();
                            string shown = UiStepSlider.FormatSpeed(spdVal);
                            if (pFlag)
                            {
                                Log("[完成] 预设倍速已设为 " + shown + "x（当前已暂停，按空格继续生效）");
                                NotifyInGame("预设倍速 " + shown + "x（暂停中）");
                            }
                            else
                            {
                                Log(!_speedApplied ? "[完成] 游戏倍速已恢复 1x" : "[完成] 游戏倍速已设为 " + shown + "x");
                                NotifyInGame(!_speedApplied ? "倍速已恢复 1x" : ("倍速 " + shown + "x"));
                            }
                            continue;
                        }
                        string resp = br.Cmd("SPEED " + fmt, 1000, 4000);
                        int res;
                        if (ParseDone(resp, out res))
                        {
                            _currentSpeed = target;
                            _speedApplied = (Math.Abs(target - 1f) > 0.01f);
                            UpdateSpeedUiState();
                            if (_gamePaused)
                            {
                                Log("[完成] 预设倍速已设为 " + fmt + "x（当前已暂停，按空格继续生效）");
                                NotifyInGame("预设倍速 " + fmt + "x（暂停中）");
                            }
                            else
                            {
                                Log(!_speedApplied ? "[完成] 游戏倍速已恢复 1x" : "[完成] 游戏倍速已设为 " + fmt + "x");
                                NotifyInGame(!_speedApplied ? "倍速已恢复 1x" : ("倍速 " + fmt + "x"));
                            }
                        }
                        else
                        {
                            UpdateSpeedUiState();
                            Log("[失败] 设置倍速：" + ErrReason(resp));
                        }
                    }
                }
                catch { }
                finally
                {
                    bool rerun = false;
                    Interlocked.Exchange(ref _speedApplying, 0);
                    lock (_speedApplyLock) { rerun = _hasPendingSpeed; }
                    if (rerun && !_closing && !IsDisposed && _inSave)
                        ApplySpeed(_pendingSpeedVal);
                }
            });
        }

        // ---------- Reveal & Study All ----------
        void RevealAll()
        {
            if (!EnsureReady()) return;
            RunBg("揭开全图迷雾", () =>
            {
                EnsureAutoBackupOnce();
                string resp = _bridge.Cmd("REVEAL", 1000, 10000);
                int spawned;
                if (ParseDone(resp, out spawned))
                {
                    if (spawned > 0)
                        Log("[完成] 已揭开迷雾并立即显影 " + spawned + " 处火山/间歇泉/遗迹对象");
                    else
                        Log("[完成] 已揭开已探索星球迷雾");
                    NotifyInGame("迷雾已全开");
                }
                else
                    Log("[失败] 揭开迷雾：" + ErrReason(resp));
            });
        }

        void StudyAllGeysers()
        {
            if (!EnsureReady()) return;
            RunBg("分析全部间歇泉", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                string res = _bridge.RunHelperCmd("STUDYALL", out err, 6000);
                if (res != null)
                {
                    Log("[完成] 间歇泉一键分析完成：" + res);
                    NotifyInGame("间歇泉已全部分析");
                }
                else
                {
                    Log("[失败] 分析全部间歇泉：" + ErrReason(err));
                }
            });
        }

        // ---------- Stress / Morale / Morale Expectation ----------
        void ApplyStress()
        {
            int v = (int)_numStress.Value;
            TrainerSettings.SetDupeStressCap(true, v);
            if (!EnsureReady())
            {
                SetToggleBadge(_lblStressState, true, "已记住：≤ " + v + "%");
                Log("[已保存] 压力上限已设为 ≤ " + v + "%，进档自动启用");
                return;
            }
            RunBg("设置压力上限", () =>
            {
                EnsureAutoBackupOnce();
                string resp = _bridge.Cmd("STRESS " + v, 1000, 4000);
                int res;
                if (ParseDone(resp, out res))
                {
                    _stressActive = true;
                    SetToggleBadge(_lblStressState, true, "已开启：≤ " + v + "%");
                    Log("[完成] 压力上限已设为 " + v + "%");
                }
                else
                    Log("[失败] 压力上限：" + ErrReason(resp));
            });
        }

        void OffStress()
        {
            TrainerSettings.SetDupeStressCap(false, (int)_numStress.Value);
            if (!EnsureReady())
            {
                _stressActive = false;
                SetToggleBadge(_lblStressState, false, "未开启");
                return;
            }
            RunBg("关闭压力上限", () =>
            {
                string resp = _bridge.Cmd("STRESS -1", 1000, 4000);
                int res;
                if (ParseDone(resp, out res))
                {
                    _stressActive = false;
                    SetToggleBadge(_lblStressState, false, "未开启");
                    Log("[完成] 压力上限已关闭");
                }
                else
                    Log("[失败] 关闭压力上限：" + ErrReason(resp));
            });
        }

        void ApplyMorale()
        {
            int v = (int)_numMorale.Value;
            TrainerSettings.SetDupeMorale(true, v);
            if (!EnsureReady())
            {
                SetToggleBadge(_lblMoraleState, true, "已记住：+" + v);
                Log("[已保存] 士气加成已设为 +" + v + "，进档自动启用");
                return;
            }
            if (_bridge != null && _bridge.IsCoreClr)
            {
                RunBg("设置士气加成", () =>
                {
                    EnsureAutoBackupOnce();
                    string err;
                    string resp = _bridge.RunHelperCmd("MORALEALL " + v.ToString(CultureInfo.InvariantCulture), out err, 5000);
                    int ok = 0;
                    if (resp != null)
                    {
                        Match m = Regex.Match(resp, @"done:(-?\d+)");
                        if (m.Success) int.TryParse(m.Groups[1].Value, out ok);
                    }
                    if (ok > 0)
                    {
                        _moraleActive = true;
                        SetToggleBadge(_lblMoraleState, true, "已开启：+" + v);
                        Log("[完成] 士气加成 +" + v + " 已生效（" + ok + " 名复制人）");
                    }
                    else if (resp == null)
                        Log("[失败] 设置士气加成：" + ErrReason(err));
                    else
                        Log("[失败] 未找到可应用的复制人");
                });
                return;
            }
            RunBg("设置士气加成", () =>
            {
                EnsureAutoBackupOnce();
                List<long> targets = ResolveLiveResumes();
                int ok = 0;
                foreach (long a in targets)
                {
                    string resp = _bridge.Cmd("MORALERESUME " + a.ToString("x") + " " + v, 1000, 4000);
                    int n;
                    if (ParseDone(resp, out n)) ok++;
                }
                if (ok > 0)
                {
                    _moraleActive = true;
                    SetToggleBadge(_lblMoraleState, true, "已开启：+" + v);
                    Log("[完成] 士气加成 +" + v + " 已生效（" + ok + " 名复制人）");
                }
                else
                    Log("[失败] 未找到可应用的复制人");
            });
        }

        void OffMorale()
        {
            TrainerSettings.SetDupeMorale(false, (int)_numMorale.Value);
            if (!EnsureReady())
            {
                _moraleActive = false;
                SetToggleBadge(_lblMoraleState, false, "未开启");
                return;
            }
            if (_bridge != null && _bridge.IsCoreClr)
            {
                RunBg("关闭士气加成", () =>
                {
                    string err;
                    string resp = _bridge.RunHelperCmd("MORALEALL -1", out err, 5000);
                    if (resp == null)
                    {
                        Log("[失败] 关闭士气加成：" + ErrReason(err));
                        return;
                    }
                    int ok = 0;
                    Match m = Regex.Match(resp, @"done:(-?\d+)");
                    if (m.Success) int.TryParse(m.Groups[1].Value, out ok);
                    _moraleActive = false;
                    SetToggleBadge(_lblMoraleState, false, "未开启");
                    Log("[完成] 士气加成已关闭（" + ok + " 名复制人）");
                });
                return;
            }
            RunBg("关闭士气加成", () =>
            {
                List<long> targets = ResolveLiveResumes();
                int ok = 0;
                foreach (long a in targets)
                {
                    string resp = _bridge.Cmd("MORALERESUME " + a.ToString("x") + " -1", 1000, 4000);
                    int n;
                    if (ParseDone(resp, out n)) ok++;
                }
                _moraleActive = false;
                SetToggleBadge(_lblMoraleState, false, "未开启");
                Log("[完成] 士气加成已关闭（" + ok + " 名复制人）");
            });
        }

        void ApplyMoraleExp()
        {
            int v = (int)_numMoraleExp.Value;
            TrainerSettings.SetDupeMoraleExp(true, v);
            if (!EnsureReady())
            {
                SetToggleBadge(_lblMoraleExpState, true, "已记住：≤ " + v);
                Log("[已保存] 士气需求上限已设为 ≤ " + v + "，进档自动启用");
                return;
            }
            RunBg("设置士气需求上限", () =>
            {
                string resp = _bridge.Cmd("MORALEEXP " + v, 1000, 4000);
                int res;
                if (ParseDone(resp, out res))
                {
                    _moraleExpActive = true;
                    SetToggleBadge(_lblMoraleExpState, true, "已开启：≤ " + v);
                    Log("[完成] 士气需求上限已设为 " + v);
                }
                else
                    Log("[失败] 士气需求上限：" + ErrReason(resp));
            });
        }

        void OffMoraleExp()
        {
            TrainerSettings.SetDupeMoraleExp(false, (int)_numMoraleExp.Value);
            if (!EnsureReady())
            {
                _moraleExpActive = false;
                SetToggleBadge(_lblMoraleExpState, false, "未开启");
                return;
            }
            RunBg("关闭士气需求上限", () =>
            {
                string resp = _bridge.Cmd("MORALEEXP -1", 1000, 4000);
                int res;
                if (ParseDone(resp, out res))
                {
                    _moraleExpActive = false;
                    SetToggleBadge(_lblMoraleExpState, false, "未开启");
                    Log("[完成] 士气需求上限已恢复默认");
                }
                else
                    Log("[失败] 关闭士气需求上限：" + ErrReason(resp));
            });
        }

        // ---------- Work Speed, Survival, PrintPod, Cell/Conduit Tools, Editors ----------
        void SetWorkSpeed(int bonus)
        {
            TrainerSettings.SetDupeWorkSpeed(bonus);
            if (!EnsureReady())
            {
                _workSpeedBonus = bonus;
                _workSpeedActive = (bonus > 0);
                SetToggleBadge(_lblWorkState, _workSpeedActive, _workSpeedActive ? ("已记住：+" + bonus) : "未开启");
                Log(bonus > 0 ? "[已保存] 工作效率提速 +" + bonus + "，进档自动启用" : "[已保存] 工作效率提速已关闭");
                return;
            }
            RunBg("建造挖掘提速", () =>
            {
                string err;
                string res = _bridge.RunHelperCmd("WORKSPEED " + bonus, out err, 5000);
                if (res != null)
                {
                    _workSpeedBonus = bonus;
                    _workSpeedActive = (bonus > 0);
                    SetToggleBadge(_lblWorkState, _workSpeedActive, _workSpeedActive ? ("已开启：+" + bonus) : "未开启");
                    Log(bonus > 0 ? "[完成] 建造/挖掘/机械/移速 +" + bonus + "（成就安全）" : "[完成] 建造/挖掘提速已恢复默认");
                    NotifyInGame(bonus > 0 ? ("建造挖掘 +" + bonus) : "提速已恢复");
                }
                else
                    Log("[失败] 建造挖掘提速：" + ErrReason(err));
            });
        }

        void OnSurvivalCheckChanged()
        {
            if (_suppressSurvivalCheck) return;
            int mask = 0;
            for (int i = 0; i < _chkSurv.Length; i++)
            {
                if (_chkSurv[i] != null && _chkSurv[i].Checked) mask |= (1 << i);
            }
            for (int i = 0; i < _chkProt.Length; i++)
            {
                if (_chkProt[i] != null && _chkProt[i].Checked) mask |= ProtBits[i];
            }
            TrainerSettings.SetDupeSurvivalMask(mask);
            bool anyProt = (mask & TrainerSettings.SurvivalRescueAllMask) != 0;
            if (!EnsureReady())
            {
                _survivalMask = mask;
                SetToggleBadge(_lblProtectState, anyProt, anyProt ? "已记住" : "未开启");
                Log(mask == 0 ? "[已保存] 复制人保护与状态持续锁已关闭" : "[已保存] 复制人保护设置已记住，进档自动启用");
                return;
            }
            RunBg("更新复制人保护", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                if (_bridge.SetSurvivalMask(mask, out err))
                {
                    _survivalMask = mask;
                    SetToggleBadge(_lblProtectState, anyProt, anyProt ? "守护中" : "未开启");
                    if (anyProt) RefreshProtectStatus();
                    Log(mask == 0 ? "[完成] 复制人保护与状态持续锁已全部关闭" : "[完成] 复制人保护已更新 (mask=" + mask + ")");
                }
                else
                {
                    Log("[失败] 复制人保护：" + ErrReason(err));
                }
            });
        }

        void RescueNow()
        {
            if (!EnsureReady()) return;
            RunBg("立即解救受困复制人", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                string res = _bridge.RunHelperCmd("RESCUE_NOW", out err, 5000);
                if (res != null)
                {
                    int n = 0;
                    string last = "";
                    Match m = Regex.Match(res, @"rescued:(\d+)\|?(.*)");
                    if (m.Success)
                    {
                        int.TryParse(m.Groups[1].Value, out n);
                        last = m.Groups[2].Value.Trim();
                    }
                    if (n > 0)
                    {
                        Log("[完成] 立即解救 " + n + " 名复制人：" + last);
                        NotifyInGame("已解救 " + n + " 名复制人");
                    }
                    else
                    {
                        Log("[完成] 当前所有复制人均处于安全状态，无需解救");
                        NotifyInGame("全员安全");
                    }
                    RefreshProtectStatus();
                }
                else
                    Log("[失败] 立即解救：" + ErrReason(err));
            });
        }

        void RefreshProtectStatus()
        {
            if (_bridge == null || !_inSave) return;
            try
            {
                string err;
                string res = _bridge.RunHelperCmd("PROTECT_STATUS", out err, 2500);
                if (string.IsNullOrEmpty(res)) return;
                Match m = Regex.Match(res, @"count:(\d+)\|last:(.*)");
                if (!m.Success) return;
                int cnt = 0;
                int.TryParse(m.Groups[1].Value, out cnt);
                string last = m.Groups[2].Value.Trim();
                SetUi(() =>
                {
                    if (_lblProtectInfo == null) return;
                    if (cnt > 0)
                        _lblProtectInfo.Text = "本档已自动救援 " + cnt + " 次" + (string.IsNullOrEmpty(last) ? "" : (" · 最近：" + last));
                    else
                        _lblProtectInfo.Text = "开启「防死救援」可防止复制人被活埋、淹死、困死或烫伤暴毙（兼容仿生人，不影响正常吃喝睡玩法）";
                });
            }
            catch { }
        }

        void PrintPodNow()
        {
            if (!EnsureReady()) return;
            RunBg("激活打印舱", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                string res = _bridge.RunHelperCmd("PRINTPOD 0", out err, 2500);
                if (res != null)
                    Log("[完成] 打印舱已立即激活（原冷却 " + res + " 秒）");
                else
                    Log("[失败] 激活打印舱：" + ErrReason(err));
            });
        }

        void SetPrintPodLock(bool enabled)
        {
            if (_chkPrintPod != null && Equals(_chkPrintPod.Tag, "suppress")) return;
            TrainerSettings.SetPrintPodLock(enabled);
            if (!EnsureReady())
            {
                SetToggleBadge(_lblPrintPodState, enabled, enabled ? "已记住：持续就绪" : "未开启");
                Log(enabled ? "[已保存] 打印舱无限刷选已记住，进档自动启用" : "[已保存] 打印舱无限刷选已关闭");
                return;
            }
            RunBg("设置打印舱无限刷选", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                if (_bridge.SetPrintPodLock(enabled, out err))
                {
                    _printPodLockActive = enabled;
                    SetToggleBadge(_lblPrintPodState, enabled, enabled ? "已锁定：持续就绪" : "未开启");
                    Log(enabled ? "[完成] 打印舱无限刷选已开启" : "[完成] 打印舱无限刷选已关闭");
                }
                else
                {
                    SetUi(() =>
                    {
                        if (_chkPrintPod != null)
                        {
                            _chkPrintPod.Tag = "suppress";
                            _chkPrintPod.Checked = _printPodLockActive;
                            _chkPrintPod.Tag = null;
                        }
                    });
                    Log("[失败] 打印舱无限刷选：" + ErrReason(err));
                }
            });
        }

        void SurvivalNow()
        {
            if (!EnsureReady()) return;
            RunBg("立即补满全员生存状态", () =>
            {
                EnsureAutoBackupOnce();
                string err;
                string res = _bridge.RunHelperCmd("SURVIVAL_NOW", out err, 4000);
                if (res != null)
                {
                    Log("[完成] 已立即补满全员饱食/电量/体力/氧气/生命并清除如厕与辐射");
                    NotifyInGame("全员状态已补满");
                }
                else
                    Log("[失败] 立即补满：" + ErrReason(err));
            });
        }

        void RunCellTool(string cmd, string title)
        {
            if (!EnsureReady()) return;
            RunBg(title, () =>
            {
                EnsureAutoBackupOnce();
                string err;
                string res = _bridge.RunHelperCmd(cmd, out err, 4000);
                if (res != null)
                {
                    RefreshUndoState();
                    Log("[完成] " + title + "：" + res);
                    NotifyInGame(title);
                }
                else if (err != null && err.Contains("protected"))
                {
                    ShowPopup("目标格受保护（中子质、建筑、砖块、生物或复制人），已跳过以防崩档。");
                    Log("[取消] " + title + "：受保护目标格，已跳过");
                }
                else if (err != null && err.Contains("solid"))
                {
                    ShowPopup("目标格当前是固体砖块。\n若需替换普通自然砖，请勾选「覆盖自然固体砖」后再试（中子质与建筑仍永久保护）。");
                    Log("[取消] " + title + "：目标为固体格，已跳过");
                }
                else if (err != null && err.Contains("vacuum"))
                {
                    ShowPopup("当前目标格是真空，无法升降温。\n请先在游戏内点击选中（或悬停）一格气体或液体后再操作。");
                    Log("[取消] " + title + "：目标格为真空");
                }
                else if (err != null && err.Contains("no-mixed-conduit"))
                {
                    ShowPopup("目标连通管道段内仅有一种流体，没有需要清理的杂液或杂气。");
                    Log("[取消] " + title + "：连通管段无杂质");
                }
                else if (err != null && err.Contains("no-conduit"))
                {
                    ShowPopup("目标格没有检测到液体或气体管道。请先在游戏内点选或悬停管道格。");
                    Log("[取消] " + title + "：目标格无管道");
                }
                else if (err != null && err.Contains("bad-cell"))
                {
                    ShowPopup("尚未定位到有效地图格。\n请先在游戏画面内点击选中一格后再点击按钮（或使用迷你浮窗直接点击）。");
                    Log("[取消] " + title + "：未选中有效地图格");
                }
                else
                    Log("[失败] " + title + "：" + ErrReason(err));
            });
        }

        void OpenDiagnostics()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载诊断组件：" + (err ?? "未知"));
                return;
            }
            using (DiagnosticsForm f = new DiagnosticsForm(_bridge, EnsureAutoBackupOnce, Log))
            {
                f.Shown += (s, e) => f.RefreshDiagnosticsOnce();
                f.ShowDialog(this);
            }
        }

        void RefreshUndoState()
        {
            if (_bridge == null) return;
            try
            {
                string err;
                string res = _bridge.RunHelperCmd("UNDOSTATUS", out err, 1200);
                if (res != null && res.StartsWith("count:"))
                {
                    string body = res.Substring(6);
                    int bar = body.IndexOf('|');
                    string numStr = bar >= 0 ? body.Substring(0, bar) : body;
                    string lblStr = bar >= 0 ? body.Substring(bar + 1) : "";
                    int count;
                    if (int.TryParse(numStr, out count))
                    {
                        string text = count > 0
                            ? ("可撤销 " + count + " 步" + (string.IsNullOrEmpty(lblStr) ? "" : ("：" + lblStr)))
                            : "暂无可撤销操作";
                        SetToggleBadge(_lblUndoState, count > 0, text);
                    }
                }
            }
            catch { }
        }

        void UndoLastCellOperation()
        {
            if (!EnsureReady()) return;
            RunBg("撤销操作", () =>
            {
                string err;
                string res = _bridge.RunHelperCmd("CELLUNDO", out err, 4000);
                if (res != null)
                {
                    RefreshUndoState();
                    string lbl = "";
                    foreach (string part in res.Split('|'))
                    {
                        if (part.StartsWith("label:", StringComparison.OrdinalIgnoreCase))
                        {
                            lbl = part.Substring(6).Trim();
                            break;
                        }
                    }
                    if (string.IsNullOrEmpty(lbl)) lbl = "上次操作";
                    Log("[完成] 已撤销：" + lbl);
                    NotifyInGame("已撤销：" + lbl);
                }
                else if (err != null && err.Contains("empty-undo"))
                    Log("[取消] 没有可撤销的操作");
                else
                    Log("[失败] 撤销操作：" + ErrReason(err));
            });
        }

        void OpenDupeEditor()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            EnsureAutoBackupOnce();
            using (DupeEditorForm f = new DupeEditorForm(_bridge, Log, OpenDupeProfiles))
                f.ShowDialog(this);
        }

        void OpenGeyserEditor()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            EnsureAutoBackupOnce();
            using (GeyserEditorForm f = new GeyserEditorForm(_bridge, Log))
                f.ShowDialog(this);
        }

        void OpenRocketAssist()
        {
            using (RocketAssistForm f = new RocketAssistForm(_bridge, Log))
                f.ShowDialog(this);
        }

        void OpenModManager()
        {
            using (ModManagerForm f = new ModManagerForm(_bridge, Log))
                f.ShowDialog(this);
        }

        void OpenDlcManager()
        {
            using (DlcManagerForm f = new DlcManagerForm(_bridge, _detectedGameDir, Log, delegate
            {
                try
                {
                    if (!string.IsNullOrEmpty(_detectedGameDir))
                    {
                        _detectedDlcs = GameInstallationDetector.DetectInstalledDlcs(_detectedGameDir);
                        if (_featurePage != null) _featurePage.UpdateDlcBadge(_detectedDlcs);
                    }
                }
                catch { }
            }))
                f.ShowDialog(this);
        }

        void OpenCreatureSpawner()
        {
            if (!EnsureReady()) return;
            string err;
            if (!_bridge.EnsureHelperLoaded(out err))
            {
                Log("[失败] 加载组件：" + (err ?? "未知"));
                return;
            }
            EnsureAutoBackupOnce();
            using (CreatureSpawnForm f = new CreatureSpawnForm(_bridge, Log))
                f.ShowDialog(this);
        }

        // ---------- Clean, non-blocking shutdown ----------
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            try { _stopWatch.Set(); } catch { }
            try { if (_speedKeyFilter != null) Application.RemoveMessageFilter(_speedKeyFilter); } catch { }
            try { if (_speedSyncTimer != null) { _speedSyncTimer.Stop(); _speedSyncTimer.Dispose(); } } catch { }
            if (_overlayForm != null && !_overlayForm.IsDisposed)
                _overlayForm.Close();
            if (_settingsChangedHandler != null)
                TrainerSettings.SettingsChanged -= _settingsChangedHandler;
            if (_languageChangedHandler != null)
                TrainerSettings.LanguageChanged -= _languageChangedHandler;
            for (int i = 1; i <= 12; i++)
                UnregisterHotKey(Handle, i);

            bool needSpeed = _speedApplied || TrainerSettings.SpeedMapEnabled;
            bool needStress = _stressActive;
            bool needMorale = _moraleActive;
            bool needMoraleExp = _moraleExpActive;
            // 复核 BR-02/L-01：只要桥仍存在就发 CLEANUP，避免仅开启物流或其它未列状态时漏清理。
            bool needHelperCleanup = _bridge != null;
            Bridge br = _bridge;
            int pid = _pid;
            IntPtr ts = _timeScale;
            HeadlessPreviewHost.Shutdown();

            if ((needSpeed || needStress || needMorale || needMoraleExp || needHelperCleanup) && Bridge.IsProcessAlive(pid))
            {
                try { Hide(); } catch { }
                if (needSpeed && ts != IntPtr.Zero && (br == null || !br.IsCoreClr))
                {
                    try { Mem.WriteFloat(ts.ToInt64(), 1f); } catch { }
                }
                if (br != null)
                {
                    Thread t = new Thread(() =>
                    {
                        try
                        {
                            string cmd = string.Format(CultureInfo.InvariantCulture, "CLEANUP {0} {1} {2} {3}",
                                needSpeed ? 1 : 0, needStress ? 1 : 0, needMorale ? 1 : 0, needMoraleExp ? 1 : 0);
                            br.Cmd(cmd, 200, 350);
                        }
                        catch { }
                    });
                    t.IsBackground = true;
                    t.Start();
                    t.Join(480);
                }
            }

            Mem.Detach();
            base.OnFormClosing(e);
        }
    }
}
