using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 原生游戏图标缓存：内置无损提取的 419 张游戏原版 PNG，并支持本地磁盘缓存覆盖（懒解码，线程安全）
    internal sealed class TechIconCache : IDisposable
    {
        readonly object _lock = new object();
        readonly Dictionary<string, byte[]> _rawBytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Bitmap> _decoded = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        bool _disposed;

        public int Count
        {
            get { lock (_lock) { return _rawBytes.Count; } }
        }

        public void Reload()
        {
            Dictionary<string, byte[]> nextRaw = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (Stream st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("tech_icons_pack.bin"))
                {
                    if (st != null)
                    {
                        using (BinaryReader br = new BinaryReader(st, System.Text.Encoding.UTF8))
                        {
                            uint count = br.ReadUInt32();
                            for (uint i = 0; i < count; i++)
                            {
                                ushort kLen = br.ReadUInt16();
                                string key = System.Text.Encoding.UTF8.GetString(br.ReadBytes(kLen));
                                int pLen = br.ReadInt32();
                                byte[] png = br.ReadBytes(pLen);
                                if (!string.IsNullOrEmpty(key) && png != null && png.Length >= 40)
                                    nextRaw[key] = png;
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string dir = ResearchPlanStore.IconCacheDir;
                if (Directory.Exists(dir))
                {
                    string[] files = Directory.GetFiles(dir, "*.png");
                    for (int i = 0; i < files.Length; i++)
                    {
                        string key = Path.GetFileNameWithoutExtension(files[i]);
                        if (string.IsNullOrEmpty(key)) continue;
                        try
                        {
                            byte[] png = File.ReadAllBytes(files[i]);
                            if (png != null && png.Length >= 40) nextRaw[key] = png;
                        }
                        catch { }
                    }
                }
            }
            catch { }

            lock (_lock)
            {
                if (_disposed) return;
                DisposeDecodedLocked();
                _rawBytes.Clear();
                foreach (KeyValuePair<string, byte[]> kv in nextRaw)
                    _rawBytes[kv.Key] = kv.Value;
            }
        }

        Bitmap GetByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (_lock)
            {
                if (_disposed) return null;
                Bitmap bmp;
                if (_decoded.TryGetValue(key, out bmp)) return bmp;
                byte[] bytes;
                if (!_rawBytes.TryGetValue(key, out bytes) || bytes == null || bytes.Length < 40) return null;
                try
                {
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image raw = Image.FromStream(ms, false, false))
                    {
                        Bitmap clone = new Bitmap(raw.Width, raw.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(clone))
                        {
                            g.Clear(Color.Transparent);
                            g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                        }
                        _decoded[key] = clone;
                        return clone;
                    }
                }
                catch { return null; }
            }
        }

        public Bitmap GetItemIcon(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            return GetByKey(ResearchPlanStore.SafeIconKey(itemId));
        }

        public Bitmap GetResearchTypeIcon(string typeId)
        {
            if (string.IsNullOrEmpty(typeId)) return null;
            string k = "__rtype_" + ResearchPlanStore.SafeIconKey(typeId);
            Bitmap b = GetByKey(k);
            if (b == null && string.Equals(typeId, "research", StringComparison.OrdinalIgnoreCase))
                b = GetByKey("__rtype_advanced");
            return b;
        }

        void DisposeDecodedLocked()
        {
            foreach (KeyValuePair<string, Bitmap> kv in _decoded)
            {
                try { if (kv.Value != null) kv.Value.Dispose(); } catch { }
            }
            _decoded.Clear();
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                DisposeDecodedLocked();
                _rawBytes.Clear();
            }
        }
    }

    // 研究计划与互动科技树：预案模式（后台自动研发） + 存档模式（按存档隔离记忆/命名） + 分槽连线 + 报错与清理
    internal sealed class ResearchQueueForm : Form
    {
        const int BG = 0x1E222B, CARD = 0x242934, INPUT = 0x2F3543, BORDER = 0x454D5E;
        const int ACC = 0x36D6A4, GOLD = 0xF5A623, GOLD_BG = 0x3D2E14;
        const int TXT = 0xF2F5F8, SUB = 0xAAB4C5, ERR = 0xF0747B, WARN = 0xF2C96A;

        readonly Bridge _bridge;
        readonly bool _inSave;
        readonly ResearchQueueService _service;
        readonly Action<string> _log;
        readonly TechIconCache _iconCache = new TechIconCache();

        readonly Font _fontReg = new Font("Microsoft YaHei UI", 8.75F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8F);
        readonly Font _fontBoldSmall = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);

        UiButton _btnModePreset, _btnModeSave;
        ComboBox _cboPlan, _cboDlc;
        UiButton _btnNew, _btnManage, _btnCleanup, _btnRefresh, _btnClear, _btnApply;
        Panel _pnlTop, _pnlBottom, _pnlZoom, _pnlBanner, _pnlOfflineHint;
        Label _lblBanner, _lblOfflineHint, _lblStatus;
        FlowLayoutPanel _flpPills;
        TechTreeCanvas _canvas;

        TechGraphData _graph;
        SaveIdentity _currentSave;
        ResearchPlan _curPlan;
        List<ResearchPlan> _comboPlans = new List<ResearchPlan>();
        bool _isSaveMode;
        string _viewMode = "auto"; // "auto" | "exp1" | "base"
        string _selectedPillId = "";
        string _bannerText = "";
        int _bannerLevel; // 0=info, 1=warn, 2=err
        bool _suppressUi;
        bool _syncingIcons;
        bool _hintDismissed;
        float _dpiScale = 1f;
        volatile bool _uiClosing;

        public ResearchQueueForm(Bridge bridge, bool inSave, ResearchQueueService service, Action<string> log)
        {
            _bridge = bridge;
            _inSave = inSave;
            _service = service;
            _log = log;

            Text = TrainerL10n.T("研究计划 · 互动科技树", "Research Planner · Interactive Tech Tree");
            ClientSize = new Size(1280, 800);
            MinimumSize = new Size(1040, 620);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            _iconCache.Reload();
            if (_service != null)
            {
                _currentSave = _service.CurrentSave;
                _service.DiagnosticsChanged += OnServiceDiagnosticsChanged;
            }
            _isSaveMode = (_currentSave != null && _currentSave.IsValid)
                ? string.Equals(ResearchPlanStore.GetSavePreferredMode(_currentSave.Key), "save", StringComparison.OrdinalIgnoreCase)
                : string.Equals(ResearchPlanStore.ActiveMode, "save", StringComparison.OrdinalIgnoreCase);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            _dpiScale = Math.Max(1f, DpiHelper.GetDpiScale(this));
            OverlayWin32.ApplyDarkWindowChrome(this);

            LoadInitialPlanAndGraph();
        }

        internal TechTreeCanvas CanvasControl { get { return _canvas; } }

        internal void ForceOfflineGraphForPreview(string mode)
        {
            _viewMode = mode == "base" ? "base" : "exp1";
            _graph = ResearchPlanStore.LoadCachedOrFallbackGraph(_viewMode);
            _canvas.SetGraph(_graph);
            SyncCanvasState();
            _canvas.FitToView();
        }

        internal void SetPreviewModeAndBanner(bool saveMode, SaveIdentity fakeSave, string bannerText, int level)
        {
            _currentSave = fakeSave;
            _isSaveMode = saveMode;
            ApplyModeButtonStyles();
            ReloadPlanCombo();
            ShowBanner(bannerText, level);
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            // ---------- 顶部工具栏（预案模式 / 存档模式，100%/150% DPI 零裁切、零重叠） ----------
            _pnlTop = new Panel
            {
                Dock = DockStyle.Top,
                Width = 1280,
                Height = 46,
                BackColor = C(CARD),
                Padding = Padding.Empty
            };
            Panel topLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = C(BORDER) };

            Panel pnlTopRight = new Panel
            {
                Dock = DockStyle.Right,
                Width = 318,
                Height = 45,
                BackColor = Color.Transparent
            };
            _btnRefresh = MakeToolBtn(TrainerL10n.T("刷新树", "Refresh"), 4, 9, 94, false);
            _btnRefresh.Click += (s, e) => RefreshGraph(true);
            pnlTopRight.Controls.Add(_btnRefresh);

            _btnClear = MakeToolBtn(TrainerL10n.T("清空", "Clear"), 102, 9, 64, false);
            _btnClear.Click += (s, e) => ClearCurrentPlan();
            pnlTopRight.Controls.Add(_btnClear);

            _btnApply = MakeToolBtn(TrainerL10n.T("立即后台研发", "Apply & Run"), 170, 9, 140, true);
            _btnApply.Click += (s, e) => ApplyPlanNow();
            pnlTopRight.Controls.Add(_btnApply);
            _pnlTop.Controls.Add(pnlTopRight);

            _btnModePreset = MakeToolBtn(TrainerL10n.T("预案模式", "Presets"), 8, 9, 72, false);
            _btnModePreset.Click += (s, e) => SwitchMode(false);
            _pnlTop.Controls.Add(_btnModePreset);

            _btnModeSave = MakeToolBtn(TrainerL10n.T("存档模式", "Save Mode"), 82, 9, 72, false);
            _btnModeSave.Click += (s, e) => SwitchMode(true);
            _pnlTop.Controls.Add(_btnModeSave);

            _cboPlan = new ComboBox
            {
                Location = new Point(160, 10),
                Size = new Size(178, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboPlan.SelectedIndexChanged += (s, e) => OnPlanSelectionChanged();
            _pnlTop.Controls.Add(_cboPlan);

            _btnNew = MakeToolBtn(TrainerL10n.T("新建", "New"), 344, 9, 50, false);
            _btnNew.Click += (s, e) => OnNewClicked();
            _pnlTop.Controls.Add(_btnNew);

            _btnManage = MakeToolBtn(TrainerL10n.T("管理 ▾", "Plan ▾"), 398, 9, 74, false);
            _btnManage.Click += (s, e) => ShowManageMenu();
            _pnlTop.Controls.Add(_btnManage);

            _btnCleanup = MakeToolBtn(TrainerL10n.T("清理…", "Clean…"), 476, 9, 68, false);
            _btnCleanup.Click += (s, e) => OpenCleanupDialog();
            _pnlTop.Controls.Add(_btnCleanup);

            Label lblDlc = new Label
            {
                Text = "DLC",
                ForeColor = C(SUB),
                Font = _fontSmall,
                Location = new Point(548, 12),
                Size = new Size(28, 22),
                TextAlign = ContentAlignment.MiddleRight
            };
            _pnlTop.Controls.Add(lblDlc);

            _cboDlc = new ComboBox
            {
                Location = new Point(580, 10),
                Size = new Size(104, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboDlc.Items.AddRange(new object[]
            {
                TrainerL10n.T("自动适配", "Auto DLC"),
                TrainerL10n.T("眼冒金星", "Spaced Out!"),
                TrainerL10n.T("本体游戏", "Base Game")
            });
            _cboDlc.SelectedIndex = 0;
            _cboDlc.SelectedIndexChanged += (s, e) => OnDlcViewChanged();
            _pnlTop.Controls.Add(_cboDlc);
            _pnlTop.Controls.Add(topLine);

            // ---------- 状态 / 报错信息横幅 ----------
            _pnlBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = C(0x232C38),
                Visible = true,
                Padding = Padding.Empty
            };
            Panel bannerLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = C(0x364152) };
            _lblBanner = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = C(0xBFE8DA),
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                AutoEllipsis = true
            };
            _pnlBanner.Controls.Add(_lblBanner);
            _pnlBanner.Controls.Add(bannerLine);

            // ---------- 底部有序计划胶囊条 ----------
            _pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Width = 1280,
                Height = 64,
                BackColor = C(CARD),
                Padding = Padding.Empty
            };
            Panel botLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = C(BORDER) };

            Panel pnlBotLeft = new Panel
            {
                Dock = DockStyle.Left,
                Width = 80,
                BackColor = Color.Transparent
            };
            UiButton btnLeft = MakeToolBtn("←", 10, 18, 30, false);
            btnLeft.Click += (s, e) => MoveSelectedPill(-1);
            pnlBotLeft.Controls.Add(btnLeft);

            UiButton btnRight = MakeToolBtn("→", 44, 18, 30, false);
            btnRight.Click += (s, e) => MoveSelectedPill(1);
            pnlBotLeft.Controls.Add(btnRight);

            _lblStatus = new Label
            {
                Dock = DockStyle.Right,
                Width = 316,
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Padding = new Padding(8, 0, 12, 0),
                TextAlign = ContentAlignment.MiddleRight,
                Text = TrainerL10n.T("左键加入/移除 · 拖动平移 · 滚轮缩放", "Click node to toggle · Drag pan · Wheel zoom")
            };

            _flpPills = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = true,
                BackColor = C(CARD),
                Padding = new Padding(4, 4, 4, 4)
            };

            _pnlBottom.Controls.Add(_flpPills);
            _pnlBottom.Controls.Add(_lblStatus);
            _pnlBottom.Controls.Add(pnlBotLeft);
            _pnlBottom.Controls.Add(botLine);

            // ---------- 离线图标提示条（仅在内嵌包与磁盘均无图标时显示） ----------
            _pnlOfflineHint = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = C(0x2D3342),
                Visible = false
            };
            _lblOfflineHint = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = C(0xE6D39A),
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 32, 0),
                Text = TrainerL10n.T(
                    "未检测到原生图标缓存；连接游戏后点击「刷新树」自动提取。",
                    "No native icons found. Connect to the game and click Refresh to extract.")
            };
            UiButton btnCloseHint = new UiButton
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = C(SUB),
                Font = _fontSmall,
                Cursor = Cursors.Hand
            };
            btnCloseHint.FlatAppearance.BorderSize = 0;
            btnCloseHint.Click += delegate
            {
                _hintDismissed = true;
                _pnlOfflineHint.Visible = false;
            };
            _pnlOfflineHint.Controls.Add(_lblOfflineHint);
            _pnlOfflineHint.Controls.Add(btnCloseHint);

            // ---------- 中央全幅原生样式科技树画布 ----------
            _canvas = new TechTreeCanvas(_iconCache)
            {
                Dock = DockStyle.Fill,
                BackColor = C(0x353A48)
            };
            _canvas.NodeLeftClicked += OnNodeLeftClicked;
            _canvas.NodeRightClicked += OnNodeRightClicked;

            _pnlZoom = new Panel
            {
                Size = new Size(134, 32),
                BackColor = Color.FromArgb(228, 0x20, 0x24, 0x30),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _pnlZoom.Location = new Point(1130, 12);
            UiButton bOut = MakeToolBtn("−", 4, 3, 30, false); bOut.Height = 26;
            bOut.Click += (s, e) => _canvas.ZoomBy(1f / 1.18f);
            UiButton bIn = MakeToolBtn("+", 38, 3, 30, false); bIn.Height = 26;
            bIn.Click += (s, e) => _canvas.ZoomBy(1.18f);
            UiButton bFit = MakeToolBtn(TrainerL10n.T("适应", "Fit"), 72, 3, 58, false); bFit.Height = 26;
            bFit.Click += (s, e) => _canvas.FitToView();
            _pnlZoom.Controls.Add(bOut);
            _pnlZoom.Controls.Add(bIn);
            _pnlZoom.Controls.Add(bFit);
            _canvas.Controls.Add(_pnlZoom);

            Controls.Add(_canvas);
            Controls.Add(_pnlOfflineHint);
            Controls.Add(_pnlBanner);
            Controls.Add(_pnlBottom);
            Controls.Add(_pnlTop);

            ApplyModeButtonStyles();
            Resize += delegate { PositionZoomBar(); };
        }

        void PositionZoomBar()
        {
            if (_pnlZoom != null && _canvas != null)
                _pnlZoom.Location = new Point(Math.Max(8, _canvas.ClientSize.Width - _pnlZoom.Width - 14), 12);
        }

        void UpdateOfflineHintBanner()
        {
            if (_pnlOfflineHint == null) return;
            _pnlOfflineHint.Visible = !_hintDismissed && _iconCache.Count == 0 && !_syncingIcons;
        }

        void ApplyModeButtonStyles()
        {
            if (_btnModePreset == null || _btnModeSave == null) return;
            bool pOn = !_isSaveMode;
            _btnModePreset.BackColor = pOn ? C(0x1E4D40) : C(0x2D3442);
            _btnModePreset.ForeColor = pOn ? C(ACC) : C(SUB);
            _btnModePreset.FlatAppearance.BorderColor = pOn ? C(ACC) : C(BORDER);
            _btnModePreset.Font = pOn ? _fontBoldSmall : _fontSmall;

            _btnModeSave.BackColor = !pOn ? C(GOLD_BG) : C(0x2D3442);
            _btnModeSave.ForeColor = !pOn ? C(GOLD) : C(SUB);
            _btnModeSave.FlatAppearance.BorderColor = !pOn ? C(GOLD) : C(BORDER);
            _btnModeSave.Font = !pOn ? _fontBoldSmall : _fontSmall;

            if (_btnNew != null)
                _btnNew.Enabled = !_isSaveMode;
        }

        void ShowBanner(string text, int level)
        {
            _bannerText = text ?? "";
            _bannerLevel = level;
            if (_pnlBanner == null || _lblBanner == null) return;
            _lblBanner.Text = _bannerText;
            if (level == 2)
            {
                _pnlBanner.BackColor = C(0x412228);
                _lblBanner.ForeColor = C(0xFFB4B9);
            }
            else if (level == 1)
            {
                _pnlBanner.BackColor = C(0x3D3118);
                _lblBanner.ForeColor = C(WARN);
            }
            else
            {
                _pnlBanner.BackColor = C(0x222D38);
                _lblBanner.ForeColor = C(0xC2E6DA);
            }
        }

        void UpdateContextBanner()
        {
            if (_service != null && !string.IsNullOrEmpty(_service.LastError))
            {
                ShowBanner(TrainerL10n.T("错误：", "Error: ") + _service.LastError, 2);
                return;
            }
            if (_service != null && !string.IsNullOrEmpty(_service.LastWarning))
            {
                ShowBanner(TrainerL10n.T("提示：", "Warning: ") + _service.LastWarning, 1);
                return;
            }
            if (_isSaveMode)
            {
                if (_currentSave == null || !_currentSave.IsValid)
                {
                    if (_curPlan != null && _curPlan.IsSaveMode)
                    {
                        ShowBanner(TrainerL10n.F(
                            "存档模式（离线查看）：{0} · 当前未连接存档，加载存档后将自动按对应路线研发",
                            "Save Mode (offline view): {0} · Not connected to a live save",
                            _curPlan.Name), 1);
                    }
                    else
                    {
                        ShowBanner(TrainerL10n.T(
                            "当前未进入存档，无法绑定新存档路线；请加载游戏存档或切换回「预案模式」。",
                            "Not in a colony save — load a save to use Save Mode, or switch to Presets."), 2);
                    }
                }
                else
                {
                    string extra = (_service != null && !string.IsNullOrEmpty(_service.LastStatusText))
                        ? (" · " + _service.LastStatusText)
                        : TrainerL10n.T(" · 仅对该存档生效并自动记忆", " · Bound to this save with auto-memory");
                    ShowBanner(TrainerL10n.F("存档模式：{0}{1}", "Save Mode: {0}{1}", _currentSave.DisplayName, extra), 0);
                }
            }
            else
            {
                string defTag = (_curPlan != null && string.Equals(_curPlan.Name, ResearchPlanStore.DefaultPlanName, StringComparison.OrdinalIgnoreCase))
                    ? TrainerL10n.T("（默认 · 后台自动研发）", " (Default · Auto-runs in background)")
                    : TrainerL10n.T("（设默认后后台自动推进，无需打开研究页）", " (Set default for background auto-research)");
                string pn = _curPlan != null ? _curPlan.Name : "—";
                string extra = (_service != null && !string.IsNullOrEmpty(_service.LastStatusText)) ? (" · " + _service.LastStatusText) : "";
                ShowBanner(TrainerL10n.F("预案模式：{0}{1}{2}", "Preset Mode: {0}{1}{2}", pn, defTag, extra), 0);
            }
        }

        void OnServiceDiagnosticsChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    if (_service != null && _service.CurrentSave != null && _service.CurrentSave.IsValid)
                        _currentSave = _service.CurrentSave;
                    UpdateContextBanner();
                    if (_service != null && !string.IsNullOrEmpty(_service.LastError))
                        SetStatus(_service.LastError, true);
                }));
            }
            catch { }
        }

        UiButton MakeToolBtn(string text, int x, int y, int w, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 28),
                Font = _fontSmall,
                Cursor = Cursors.Hand,
                BackColor = accent ? C(ACC) : C(0x313847),
                ForeColor = accent ? C(0x0B1E18) : C(TXT)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            return b;
        }

        void LoadInitialPlanAndGraph()
        {
            RefreshSaveIdentitySync();
            ReloadPlanCombo();
            RefreshGraph(false);
            PositionZoomBar();
            UpdateContextBanner();
            if (_bridge != null && _service != null && _iconCache.Count < 60)
                StartBackgroundIconSync(false);
        }

        void RefreshSaveIdentitySync()
        {
            if (_bridge == null || !_inSave || _service == null) return;
            SaveIdentity si;
            string err;
            if (_service.FetchSaveIdentity(_bridge, _inSave, out si, out err) && si != null && si.IsValid)
            {
                _currentSave = si;
                _isSaveMode = string.Equals(ResearchPlanStore.GetSavePreferredMode(si.Key), "save", StringComparison.OrdinalIgnoreCase);
                ApplyModeButtonStyles();
            }
            else if (!string.IsNullOrEmpty(err) && _isSaveMode)
            {
                ShowBanner(TrainerL10n.T("错误：", "Error: ") + err, 2);
            }
        }

        void SwitchMode(bool saveMode)
        {
            if (saveMode == _isSaveMode) return;
            if (saveMode && (_currentSave == null || !_currentSave.IsValid))
            {
                RefreshSaveIdentitySync();
                List<ResearchPlan> existingSaves = ResearchPlanStore.GetSavePlans();
                if ((_currentSave == null || !_currentSave.IsValid) && existingSaves.Count == 0)
                {
                    _isSaveMode = true;
                    ResearchPlanStore.SetActiveMode("save");
                    ApplyModeButtonStyles();
                    ReloadPlanCombo();
                    ShowBanner(TrainerL10n.T(
                        "错误：当前未进入存档且尚无已保存的存档路线，请先加载游戏存档或切回预案模式。",
                        "Error: Not in a save and no saved colony routes exist yet. Load a save or switch to Presets."), 2);
                    SetStatus(TrainerL10n.T("未检测到存档", "No live save detected"), true);
                    return;
                }
            }

            _isSaveMode = saveMode;
            _selectedPillId = "";
            if (_currentSave != null && _currentSave.IsValid)
            {
                if (saveMode)
                {
                    // 进入存档模式：只切 Mode=save，保留该存档此前绑定的预案，供切回预案模式时恢复
                    ResearchPlanStore.SetSavePreferredMode(_currentSave, true, null);
                }
                else
                {
                    // 切回预案模式：沿用该存档的有效预案绑定（没有绑定则显式落到默认预案），
                    // 不能一律用 DefaultPlanName 覆盖已有绑定，否则界面选中的预案与后台实际执行的预案不一致
                    ResearchPlan eff = ResearchPlanStore.GetEffectivePlanForSave(_currentSave);
                    string keepPreset = (eff != null && !eff.IsSaveMode) ? eff.Name : null;
                    ResearchPlanStore.SetSavePreferredMode(_currentSave, false, keepPreset);
                }
            }
            else
                ResearchPlanStore.SetActiveMode(saveMode ? "save" : "preset");

            if (saveMode && _currentSave != null && _currentSave.IsValid)
            {
                string dlc = _graph != null ? _graph.DlcMode : "exp1";
                ResearchPlanStore.GetOrCreateSavePlan(_currentSave, dlc, true);
            }

            ApplyModeButtonStyles();
            ReloadPlanCombo();
            SyncCanvasState();
            UpdateContextBanner();
        }

        void StartBackgroundIconSync(bool forceLog)
        {
            if (_syncingIcons || _bridge == null || _service == null) return;
            _syncingIcons = true;
            UpdateOfflineHintBanner();
            ThreadPool.QueueUserWorkItem(delegate
            {
                int exported = 0;
                string err = null;
                bool ok = false;
                try { ok = _service.SyncNativeIcons(_bridge, _inSave, out exported, out err); }
                catch (Exception ex) { err = ex.Message; }
                _syncingIcons = false;
                if (_uiClosing || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_uiClosing || IsDisposed) return;
                        _iconCache.Reload();
                        _canvas.Invalidate();
                        UpdateOfflineHintBanner();
                        if (ok && exported > 0)
                        {
                            SetStatus(string.Format(CultureInfo.InvariantCulture,
                                TrainerL10n.T("已同步原生图标（新增 {0} · 共 {1}）", "Icons synced (+{0}, total {1})"),
                                exported, _iconCache.Count), false);
                        }
                        else if (!ok && forceLog && _log != null)
                        {
                            _log("[研究计划] 同步原生图标失败：" + (err ?? "未知"));
                        }
                    }));
                }
                catch { }
            });
        }

        void ReloadPlanCombo()
        {
            _suppressUi = true;
            try
            {
                _cboPlan.Items.Clear();
                _comboPlans.Clear();

                if (_isSaveMode)
                {
                    if (_currentSave != null && _currentSave.IsValid)
                    {
                        string dlc = _graph != null ? _graph.DlcMode : "exp1";
                        ResearchPlanStore.GetOrCreateSavePlan(_currentSave, dlc, true);
                    }
                    List<ResearchPlan> saves = ResearchPlanStore.GetSavePlans();
                    int selIdx = 0;
                    for (int i = 0; i < saves.Count; i++)
                    {
                        ResearchPlan sp = saves[i];
                        bool isCur = _currentSave != null && _currentSave.IsValid &&
                            string.Equals(sp.SaveKey, _currentSave.Key, StringComparison.OrdinalIgnoreCase);
                        bool missing = !isCur && ResearchPlanStore.IsSaveFileMissing(sp);
                        string suffix = isCur ? TrainerL10n.T(" (当前存档)", " (Live)") : (missing ? TrainerL10n.T(" (文件缺失)", " (Missing)") : "");
                        _comboPlans.Add(sp);
                        _cboPlan.Items.Add(sp.Name + suffix);
                        if (isCur) selIdx = i;
                    }
                    if (_comboPlans.Count > 0)
                    {
                        _cboPlan.SelectedIndex = selIdx;
                        _curPlan = _comboPlans[selIdx].Clone();
                    }
                    else
                    {
                        _curPlan = null;
                        _cboPlan.Items.Add(TrainerL10n.T("（无存档路线）", "(No save routes)"));
                        _cboPlan.SelectedIndex = 0;
                    }
                }
                else
                {
                    List<ResearchPlan> presets = ResearchPlanStore.GetPresets();
                    string activeName = ResearchPlanStore.ActivePlanName;
                    string defName = ResearchPlanStore.DefaultPlanName;
                    // 选中项必须与后台实际执行的预案一致：有当前存档时以后台同一个 GetEffectivePlanForSave 结果为准
                    string targetName = activeName;
                    if (_currentSave != null && _currentSave.IsValid)
                    {
                        ResearchPlan eff = ResearchPlanStore.GetEffectivePlanForSave(_currentSave);
                        if (eff != null && !eff.IsSaveMode && !string.IsNullOrEmpty(eff.Name))
                            targetName = eff.Name;
                    }
                    int selIdx = 0;
                    for (int i = 0; i < presets.Count; i++)
                    {
                        bool isDef = string.Equals(presets[i].Name, defName, StringComparison.OrdinalIgnoreCase);
                        _comboPlans.Add(presets[i]);
                        _cboPlan.Items.Add((isDef ? "★ " : "") + presets[i].Name);
                        if (string.Equals(presets[i].Name, targetName, StringComparison.OrdinalIgnoreCase))
                            selIdx = i;
                    }
                    if (_comboPlans.Count > 0)
                    {
                        _cboPlan.SelectedIndex = selIdx;
                        _curPlan = _comboPlans[selIdx].Clone();
                    }
                    else _curPlan = null;
                }
            }
            finally { _suppressUi = false; }
            RebuildPills();
        }

        void OnPlanSelectionChanged()
        {
            if (_suppressUi) return;
            int idx = _cboPlan.SelectedIndex;
            if (idx < 0 || idx >= _comboPlans.Count) return;
            ResearchPlan chosen = _comboPlans[idx];
            _curPlan = chosen.Clone();
            _selectedPillId = "";
            if (!_isSaveMode)
            {
                ResearchPlanStore.SetActivePlan(chosen.Name);
                if (_currentSave != null && _currentSave.IsValid)
                    ResearchPlanStore.SetSavePreferredMode(_currentSave, false, chosen.Name);
            }
            SyncCanvasState();
            RebuildPills();
            UpdateContextBanner();
        }

        void OnDlcViewChanged()
        {
            if (_suppressUi) return;
            int idx = _cboDlc.SelectedIndex;
            _viewMode = idx == 1 ? "exp1" : (idx == 2 ? "base" : "auto");
            RefreshGraph(false);
        }

        void OnNewClicked()
        {
            if (_isSaveMode)
            {
                ShowBanner(TrainerL10n.T(
                    "存档模式每个存档固定对应一条同名路线，无需新建；如需多套通用方案请切换至「预案模式」。",
                    "Save Mode maps 1-to-1 to each save by colony name. Switch to Presets to create reusable blueprints."), 1);
                return;
            }
            CreateNewPlan();
        }

        void ShowManageMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (!_isSaveMode)
            {
                menu.Items.Add(TrainerL10n.T("设为默认预案（新档自动研发）", "Set as Default (Auto-Run)"), null, delegate { SetCurrentAsDefault(); });
                menu.Items.Add(TrainerL10n.T("重命名预案…", "Rename Preset…"), null, delegate { RenameCurrentPlan(); });
                menu.Items.Add(TrainerL10n.T("删除当前预案", "Delete Current Preset"), null, delegate { DeleteCurrentPlan(); });
                if (_currentSave != null && _currentSave.IsValid)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(TrainerL10n.F("将此预案导入当前存档「{0}」", "Copy Preset to Save '{0}'", _currentSave.DisplayName), null, delegate { ImportPresetToCurrentSave(); });
                }
            }
            else
            {
                menu.Items.Add(TrainerL10n.T("从预案导入路线…", "Import from Preset…"), null, delegate { PromptImportPresetIntoSave(); });
                menu.Items.Add(TrainerL10n.T("另存为预案方案…", "Save as Reusable Preset…"), null, delegate { SaveCurrentAsPreset(); });
                menu.Items.Add(TrainerL10n.T("删除此存档路线", "Delete This Save Route"), null, delegate { DeleteCurrentPlan(); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(TrainerL10n.T("刷新当前存档识别", "Refresh Save Identity"), null, delegate
                {
                    RefreshSaveIdentitySync();
                    ReloadPlanCombo();
                    RefreshGraph(true);
                });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(TrainerL10n.T("批量清理方案…", "Cleanup Plans…"), null, delegate { OpenCleanupDialog(); });
            menu.Show(_btnManage, new Point(0, _btnManage.Height));
        }

        void ImportPresetToCurrentSave()
        {
            if (_currentSave == null || !_currentSave.IsValid || _curPlan == null) return;
            ResearchPlan sp = ResearchPlanStore.GetOrCreateSavePlan(_currentSave, _graph != null ? _graph.DlcMode : "exp1", true);
            sp.TechIds.Clear();
            for (int i = 0; i < _curPlan.TechIds.Count; i++)
            {
                string tid = _curPlan.TechIds[i];
                TechNodeInfo n;
                if (_graph != null && _graph.ById.TryGetValue(tid, out n) && n != null && n.Complete) continue;
                ResearchPlanStore.AddTechWithPrereqs(_graph, sp.TechIds, tid);
            }
            ResearchPlanStore.SavePlan(sp);
            ResearchPlanStore.SetSavePreferredMode(_currentSave, true, null);
            _isSaveMode = true;
            ApplyModeButtonStyles();
            ReloadPlanCombo();
            SyncCanvasState();
            UpdateContextBanner();
            SetStatus(TrainerL10n.F("已导入至存档「{0}」（已自动跳过完成项）", "Imported into '{0}' (completed skipped)", _currentSave.DisplayName), false);
        }

        void PromptImportPresetIntoSave()
        {
            if (_curPlan == null || !_curPlan.IsSaveMode)
            {
                ShowBanner(TrainerL10n.T("错误：请先进入存档后再导入。", "Error: Load a save first before importing."), 2);
                return;
            }
            List<ResearchPlan> presets = ResearchPlanStore.GetPresets();
            if (presets.Count == 0) return;
            ContextMenuStrip m = new ContextMenuStrip();
            for (int i = 0; i < presets.Count; i++)
            {
                ResearchPlan cap = presets[i];
                m.Items.Add(cap.Name + " (" + cap.TechIds.Count + ")", null, delegate
                {
                    _curPlan.TechIds.Clear();
                    for (int k = 0; k < cap.TechIds.Count; k++)
                    {
                        string tid = cap.TechIds[k];
                        TechNodeInfo n;
                        if (_graph != null && _graph.ById.TryGetValue(tid, out n) && n != null && n.Complete) continue;
                        ResearchPlanStore.AddTechWithPrereqs(_graph, _curPlan.TechIds, tid);
                    }
                    SavePlanAndSync();
                    SetStatus(TrainerL10n.F("已从预案「{0}」导入并按当前存档过滤完成项", "Imported from preset '{0}'", cap.Name), false);
                });
            }
            m.Show(_btnManage, new Point(0, _btnManage.Height));
        }

        void SaveCurrentAsPreset()
        {
            if (_curPlan == null || _curPlan.TechIds.Count == 0)
            {
                ShowBanner(TrainerL10n.T("错误：当前路线为空，无法另存为预案。", "Error: Current route is empty."), 2);
                return;
            }
            string name = PromptText(TrainerL10n.T("另存为预案方案", "Save as Preset"),
                TrainerL10n.T("预案名称：", "Preset Name:"),
                _curPlan.Name + TrainerL10n.T(" · 预案", " Preset"));
            if (string.IsNullOrEmpty(name)) return;
            string err;
            if (ResearchPlanStore.SaveAsPreset(name.Trim(), _curPlan.DlcScope, _curPlan.TechIds, out err))
            {
                // 与当前选择/后台执行保持一致：更新此存档绑定的预案（不改变当前存档/预案模式）
                if (_currentSave != null && _currentSave.IsValid)
                    ResearchPlanStore.SetSavePreferredMode(_currentSave, _isSaveMode, name.Trim());
                SetStatus(TrainerL10n.F("已另存为预案：{0}", "Saved as preset: {0}", name.Trim()), false);
            }
            else
                ShowBanner(TrainerL10n.T("错误：", "Error: ") + (err ?? ""), 2);
        }

        void OpenCleanupDialog()
        {
            using (PlanCleanupForm dlg = new PlanCleanupForm(_currentSave, _graph))
            {
                dlg.ShowDialog(this);
                ReloadPlanCombo();
                SyncCanvasState();
                UpdateContextBanner();
                if (!string.IsNullOrEmpty(dlg.SummaryText))
                    SetStatus(dlg.SummaryText, dlg.HasWarning);
            }
        }

        void RefreshGraph(bool forceLog)
        {
            if (forceLog) RefreshSaveIdentitySync();
            string targetMode = _viewMode == "base" ? "base" : "exp1";
            if (_bridge != null && _service != null && (_viewMode == "auto" || forceLog))
            {
                TechGraphData live;
                string err;
                if (_service.FetchLiveGraph(_bridge, _inSave, out live, out err) && live != null)
                {
                    if (_viewMode == "auto" || string.Equals(live.DlcMode, targetMode, StringComparison.OrdinalIgnoreCase))
                    {
                        _graph = live;
                        EnsurePlanTopology();
                        _canvas.SetGraph(_graph);
                        SyncCanvasState();
                        _canvas.FitToView();
                        SetStatus(string.Format(CultureInfo.InvariantCulture,
                            TrainerL10n.T("已同步游戏（{0} · {1} 项）", "Live tree ({0} · {1} techs)"),
                            live.DlcMode == "base" ? TrainerL10n.T("本体", "Base") : TrainerL10n.T("眼冒金星", "Spaced Out!"),
                            live.Nodes.Count), false);
                        if (forceLog) StartBackgroundIconSync(true);
                        UpdateOfflineHintBanner();
                        UpdateContextBanner();
                        return;
                    }
                }
                else if (forceLog)
                {
                    ShowBanner(TrainerL10n.T("警告：读取游戏实时科技树失败，已回退内置原版数据：", "Warning: Live tree read failed, using embedded data: ") + (err ?? ""), 1);
                    if (_log != null) _log("[研究计划] 读取游戏科技树失败，已使用内置原版数据：" + (err ?? "未连接"));
                }
            }

            _graph = ResearchPlanStore.LoadCachedOrFallbackGraph(targetMode);
            EnsurePlanTopology();
            _canvas.SetGraph(_graph);
            SyncCanvasState();
            _canvas.FitToView();
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("{0} · {1} 项科技 · 原生图标", "{0} · {1} techs · Native Icons"),
                _graph.DlcMode == "base" ? TrainerL10n.T("本体", "Base") : TrainerL10n.T("眼冒金星", "Spaced Out!"),
                _graph.Nodes.Count), false);
            UpdateOfflineHintBanner();
            UpdateContextBanner();
        }

        void EnsurePlanTopology()
        {
            if (_curPlan != null && _graph != null && _curPlan.TechIds.Count > 1)
            {
                string before = string.Join(",", _curPlan.TechIds.ToArray());
                ResearchPlanStore.EnforceTopologicalOrder(_graph, _curPlan.TechIds);
                string after = string.Join(",", _curPlan.TechIds.ToArray());
                if (before != after)
                {
                    ResearchPlanStore.SavePlan(_curPlan);
                    RebuildPills();
                }
            }
        }

        void SyncCanvasState()
        {
            if (_curPlan != null) _canvas.SetPlan(_curPlan.TechIds, _selectedPillId);
            else _canvas.SetPlan(new List<string>(), "");
        }

        void RebuildPills()
        {
            if (_flpPills == null) return;
            float dpi = Math.Max(1f, _dpiScale);
            int pillH = (int)Math.Round(28f * dpi);
            int pillMarginTop = Math.Max(2, (int)Math.Round(4f * dpi));
            int padX = (int)Math.Round(8f * dpi);
            int closeW = (int)Math.Round(22f * dpi);

            _flpPills.SuspendLayout();
            try
            {
                while (_flpPills.Controls.Count > 0)
                {
                    Control old = _flpPills.Controls[0];
                    _flpPills.Controls.RemoveAt(0);
                    old.Dispose();
                }
                if (_curPlan == null || _curPlan.TechIds.Count == 0)
                {
                    Label empty = new Label
                    {
                        Text = _isSaveMode
                            ? TrainerL10n.T("（当前存档路线为空，直接点击上方未完成科技加入）", "(Save route is empty — click any tech node above to add)")
                            : TrainerL10n.T("（当前预案为空，直接点击上方任意科技节点加入计划）", "(Preset is empty — click any node above to add)"),
                        ForeColor = C(SUB),
                        Font = _fontSmall,
                        AutoSize = true,
                        Padding = new Padding(padX, (int)Math.Round(10f * dpi), padX, 4)
                    };
                    _flpPills.Controls.Add(empty);
                    return;
                }
                for (int i = 0; i < _curPlan.TechIds.Count; i++)
                {
                    string tid = _curPlan.TechIds[i];
                    bool sel = string.Equals(tid, _selectedPillId, StringComparison.OrdinalIgnoreCase);
                    string disp = (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + TechBilingualCatalog.TechName(tid, tid);
                    UiButton pill = new UiButton
                    {
                        Text = disp + "  ×",
                        AutoSize = true,
                        AutoSizeMode = AutoSizeMode.GrowAndShrink,
                        MinimumSize = new Size(0, pillH),
                        Height = pillH,
                        Margin = new Padding(3, pillMarginTop, 3, 2),
                        Padding = new Padding(padX, 0, Math.Max(4, (int)Math.Round(6f * dpi)), 0),
                        Font = _fontSmall,
                        BackColor = sel ? C(GOLD_BG) : C(INPUT),
                        ForeColor = sel ? C(GOLD) : C(TXT),
                        Cursor = Cursors.Hand
                    };
                    pill.FlatAppearance.BorderSize = 1;
                    pill.FlatAppearance.BorderColor = sel ? C(GOLD) : C(BORDER);
                    string captured = tid;
                    pill.MouseUp += (s, e) =>
                    {
                        if (e.X > pill.Width - closeW || e.Button == MouseButtons.Right)
                        {
                            RemoveTech(captured);
                        }
                        else
                        {
                            _selectedPillId = captured;
                            _canvas.CenterOnNode(captured);
                            SyncCanvasState();
                            RebuildPills();
                        }
                    };
                    _flpPills.Controls.Add(pill);
                }
            }
            finally { _flpPills.ResumeLayout(); }
        }

        void OnNodeLeftClicked(string techId)
        {
            if (_curPlan == null)
            {
                ShowBanner(TrainerL10n.T("错误：当前未选择可用路线，请先加载存档或切回预案模式。", "Error: No active plan — load a save or switch to Presets."), 2);
                return;
            }
            if (string.IsNullOrEmpty(techId)) return;
            if (ContainsId(_curPlan.TechIds, techId)) RemoveTech(techId);
            else AddTech(techId);
        }

        void OnNodeRightClicked(string techId, Point screenPt)
        {
            if (_curPlan == null || string.IsNullOrEmpty(techId)) return;
            bool inPlan = ContainsId(_curPlan.TechIds, techId);
            ContextMenuStrip menu = new ContextMenuStrip();
            if (!inPlan)
            {
                menu.Items.Add(TrainerL10n.T("加入路线（自动含前置）", "Add to Route (+ Prereqs)"), null, delegate { AddTech(techId); });
            }
            else
            {
                menu.Items.Add(TrainerL10n.T("移到最前（连同前置）", "Move to Front (+ Prereqs)"), null, delegate
                {
                    ResearchPlanStore.MoveTechWithPrereqsToFront(_graph, _curPlan.TechIds, techId);
                    SavePlanAndSync();
                });
                menu.Items.Add(TrainerL10n.T("从路线移除（含后继）", "Remove (+ Dependents)"), null, delegate { RemoveTech(techId); });
            }
            if (_bridge != null && _inSave)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(TrainerL10n.T("立即在后台研发此项", "Start Researching Now"), null, delegate
                {
                    string capturedTechId = techId;
                    if (_uiClosing) return;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        if (_uiClosing) return;
                        string st, err;
                        bool ok = _service.ApplyPlanStep(_bridge, new ResearchPlan { Name = capturedTechId, TechIds = { capturedTechId } }, true, out st, out err);
                        if (_uiClosing) return;
                        if (ok)
                        {
                            if (_log != null) _log("[研究计划] 立即研究：" + TechBilingualCatalog.TechName(capturedTechId, capturedTechId));
                            PostUiSafe(delegate
                            {
                                SetStatus(TrainerL10n.T("已设为后台研究：", "Now researching: ") + TechBilingualCatalog.TechName(capturedTechId, capturedTechId), false);
                                UpdateContextBanner();
                            });
                        }
                        else
                        {
                            PostUiSafe(delegate
                            {
                                ShowBanner(TrainerL10n.T("错误：", "Error: ") + (err ?? "失败"), 2);
                                SetStatus(err ?? "失败", true);
                            });
                        }
                    });
                });
            }
            menu.Show(screenPt);
        }

        void AddTech(string techId)
        {
            if (_isSaveMode && _graph != null && _graph.IsLive)
            {
                TechNodeInfo ni;
                if (_graph.ById.TryGetValue(techId, out ni) && ni != null && ni.Complete)
                {
                    SetStatus(TrainerL10n.F("「{0}」在当前存档已完成", "'{0}' is already researched in this save", ni.DisplayName()), false);
                    return;
                }
            }
            int before = _curPlan.TechIds.Count;
            // 仅存档模式（且实时图）跳过已完成前置；预案模式必须带上完整前置，避免共享预案在其他存档缺前置
            ResearchPlanStore.AddTechWithPrereqs(_graph, _curPlan.TechIds, techId, _isSaveMode && _graph != null && _graph.IsLive);
            _selectedPillId = techId;
            SavePlanAndSync();
            int added = _curPlan.TechIds.Count - before;
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("已加入 {0}（+{1} 项，按前置排序）", "Added {0} (+{1}, prereq-ordered)"),
                TechBilingualCatalog.TechName(techId, techId), added), false);
        }

        void RemoveTech(string techId)
        {
            int removed = ResearchPlanStore.RemoveTechWithDependents(_graph, _curPlan.TechIds, techId);
            if (string.Equals(_selectedPillId, techId, StringComparison.OrdinalIgnoreCase)) _selectedPillId = "";
            SavePlanAndSync();
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("已移除 {0}（共 {1} 项）", "Removed {0} ({1} total)"),
                TechBilingualCatalog.TechName(techId, techId), removed), false);
        }

        void MoveSelectedPill(int delta)
        {
            if (_curPlan == null || string.IsNullOrEmpty(_selectedPillId)) return;
            int idx = IndexOfId(_curPlan.TechIds, _selectedPillId);
            if (idx < 0) return;
            int next = idx + delta;
            if (next < 0 || next >= _curPlan.TechIds.Count) return;
            string blocker;
            if (!ResearchPlanStore.CanSwapOrder(_graph, _curPlan.TechIds, idx, next, out blocker))
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    TrainerL10n.T("受前置限制：需先研究「{0}」", "Blocked by prerequisite: {0}"), blocker);
                ShowBanner(msg, 1);
                SetStatus(msg, true);
                return;
            }
            string tmp = _curPlan.TechIds[idx];
            _curPlan.TechIds[idx] = _curPlan.TechIds[next];
            _curPlan.TechIds[next] = tmp;
            SavePlanAndSync();
        }

        void SavePlanAndSync()
        {
            if (_curPlan != null) ResearchPlanStore.SavePlan(_curPlan);
            SyncCanvasState();
            RebuildPills();
            UpdateContextBanner();
        }

        void CreateNewPlan()
        {
            string title = TrainerL10n.T("新建预案方案", "New Preset Plan");
            string label = TrainerL10n.T("预案名称：", "Preset Name:");
            string initial = TrainerL10n.T("我的研发预案", "My Research Preset");
            string name = null;
            while (true)
            {
                string input = PromptText(title, label, initial);
                if (string.IsNullOrEmpty(input)) return;
                name = input.Trim();
                if (name.Length == 0) return;
                // 不区分大小写查重：SavePlan 对同名预案是 upsert（会清空旧路线），新建入口禁止静默覆盖
                if (FindPresetByName(name) == null) break;
                string dupMsg = TrainerL10n.F(
                    "已存在同名预案「{0}」。为避免覆盖原有路线，请换一个名称。",
                    "A preset named '{0}' already exists. Choose a different name so the existing route is not overwritten.",
                    name);
                ShowBanner(TrainerL10n.T("错误：", "Error: ") + dupMsg, 2);
                SetStatus(dupMsg, true);
                MessageBox.Show(this, dupMsg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                initial = name;
            }
            ResearchPlan p = new ResearchPlan { Name = name, DlcScope = _viewMode, Mode = "preset" };
            ResearchPlanStore.SavePlan(p);
            if (_currentSave != null && _currentSave.IsValid)
                ResearchPlanStore.SetSavePreferredMode(_currentSave, false, p.Name);
            ReloadPlanCombo();
            SyncCanvasState();
            UpdateContextBanner();
        }

        static ResearchPlan FindPresetByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            List<ResearchPlan> presets = ResearchPlanStore.GetPresets();
            for (int i = 0; i < presets.Count; i++)
            {
                if (!presets[i].IsSaveMode && string.Equals(presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return presets[i];
            }
            return null;
        }

        void RenameCurrentPlan()
        {
            if (_curPlan == null || _curPlan.IsSaveMode) return;
            string name = PromptText(TrainerL10n.T("重命名预案", "Rename Preset"),
                TrainerL10n.T("新名称：", "New Name:"), _curPlan.Name);
            if (string.IsNullOrEmpty(name)) return;
            if (ResearchPlanStore.RenamePlan(_curPlan.Name, name.Trim()))
            {
                ReloadPlanCombo();
                UpdateContextBanner();
            }
            else
            {
                ShowBanner(TrainerL10n.T("错误：重命名失败（可能存在同名预案）。", "Error: Rename failed (name may already exist)."), 2);
            }
        }

        void DeleteCurrentPlan()
        {
            if (_curPlan == null) return;
            if (_curPlan.IsSaveMode)
            {
                if (ResearchPlanStore.DeleteSavePlan(_curPlan.SaveKey))
                {
                    SetStatus(TrainerL10n.F("已清理存档路线：{0}", "Deleted save route: {0}", _curPlan.Name), false);
                    ReloadPlanCombo();
                    SyncCanvasState();
                    UpdateContextBanner();
                }
                return;
            }
            if (!ResearchPlanStore.DeletePlan(_curPlan.Name))
            {
                ShowBanner(TrainerL10n.T("至少需要保留 1 个预案方案，如需清空节点请点右侧「清空」。", "At least 1 preset must remain. Use Clear to empty nodes."), 1);
                SetStatus(TrainerL10n.T("至少需要保留 1 个预案", "At least 1 preset must remain"), true);
                return;
            }
            ReloadPlanCombo();
            SyncCanvasState();
            UpdateContextBanner();
        }

        void SetCurrentAsDefault()
        {
            if (_curPlan == null || _curPlan.IsSaveMode) return;
            ResearchPlanStore.SetDefaultPlan(_curPlan.Name);
            ReloadPlanCombo();
            UpdateContextBanner();
            SetStatus(TrainerL10n.T("已设为默认预案（新档后台自动启用）", "Set as default preset (auto-runs on new saves)"), false);
        }

        void ClearCurrentPlan()
        {
            if (_curPlan == null) return;
            _curPlan.TechIds.Clear();
            _selectedPillId = "";
            SavePlanAndSync();
            SetStatus(TrainerL10n.T("路线已清空", "Route cleared"), false);
        }

        void ApplyPlanNow()
        {
            if (_curPlan == null || _curPlan.TechIds.Count == 0)
            {
                string m = TrainerL10n.T("请先点击科技节点加入路线", "Click tech nodes to build a route first");
                ShowBanner(TrainerL10n.T("错误：", "Error: ") + m, 2);
                SetStatus(m, true);
                return;
            }
            if (_bridge == null || !_inSave)
            {
                string m = TrainerL10n.T("当前未进入存档，方案已保存；进入存档后将自动在后台研发。", "Not in a save — route saved and will auto-run once loaded.");
                ShowBanner(m, 1);
                SetStatus(m, false);
                return;
            }

            if (_isSaveMode && _currentSave != null && _currentSave.IsValid)
                ResearchPlanStore.SetSavePreferredMode(_currentSave, true, null);
            else if (!_isSaveMode)
            {
                ResearchPlanStore.SetDefaultPlan(_curPlan.Name);
                if (_currentSave != null && _currentSave.IsValid)
                    ResearchPlanStore.SetSavePreferredMode(_currentSave, false, _curPlan.Name);
            }

            ResearchPlan snap = _curPlan.Clone();
            ResearchPlanStore.EnforceTopologicalOrder(_graph, snap.TechIds);
            if (_uiClosing) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (_uiClosing) return;
                string st, err;
                bool ok = _service.ApplyPlanStep(_bridge, snap, true, out st, out err);
                if (_uiClosing) return;
                if (ok)
                {
                    if (_log != null) _log("[研究计划] 已启动后台研发「" + snap.Name + "」：" + st);
                    PostUiSafe(delegate
                    {
                        SetStatus(_service.LastStatusText, !string.IsNullOrEmpty(_service.LastError));
                        UpdateContextBanner();
                        RefreshGraph(false);
                    });
                }
                else
                {
                    PostUiSafe(delegate
                    {
                        ShowBanner(TrainerL10n.T("错误：", "Error: ") + (err ?? "应用失败"), 2);
                        SetStatus(err ?? "应用失败", true);
                    });
                }
            });
        }

        // 后台线程回调统一出口：窗口已关闭/已释放时静默丢弃，BeginInvoke 异常不再逃逸到线程池
        void PostUiSafe(Action act)
        {
            if (act == null || _uiClosing || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (_uiClosing || IsDisposed) return;
                    act();
                });
            }
            catch { }
        }

        void SetStatus(string text, bool isErr)
        {
            if (_lblStatus == null) return;
            _lblStatus.Text = text ?? "";
            _lblStatus.ForeColor = isErr ? C(ERR) : C(SUB);
        }

        static bool ContainsId(List<string> list, string id) { return IndexOfId(list, id) >= 0; }
        static int IndexOfId(List<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        string PromptText(string title, string label, string initial)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = title;
                dlg.ClientSize = new Size(340, 120);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = C(BG);
                dlg.ForeColor = C(TXT);
                dlg.Font = _fontReg;

                Label lbl = new Label { Text = label, Location = new Point(16, 16), Size = new Size(308, 20), ForeColor = C(SUB) };
                TextBox txt = new TextBox { Text = initial ?? "", Location = new Point(16, 40), Size = new Size(308, 24), BackColor = C(INPUT), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
                UiButton ok = MakeToolBtn(TrainerL10n.T("确定", "OK"), 160, 76, 78, true);
                UiButton cancel = MakeToolBtn(TrainerL10n.T("取消", "Cancel"), 246, 76, 78, false);
                ok.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                dlg.Controls.Add(lbl);
                dlg.Controls.Add(txt);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                DpiHelper.ScaleLayout(dlg);
                return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _uiClosing = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            _uiClosing = true;
            if (disposing)
            {
                try { if (_service != null) _service.DiagnosticsChanged -= OnServiceDiagnosticsChanged; } catch { }
                try { _iconCache.Dispose(); } catch { }
                try { _fontReg.Dispose(); } catch { }
                try { _fontSmall.Dispose(); } catch { }
                try { _fontBoldSmall.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    // ==================== 批量清理方案对话框（预案模式 + 存档模式） ====================
    internal sealed class PlanCleanupForm : Form
    {
        const int BG = 0x1E222B, CARD = 0x242934, INPUT = 0x2F3543, BORDER = 0x454D5E;
        const int ACC = 0x36D6A4, GOLD = 0xF5A623, TXT = 0xF2F5F8, SUB = 0xAAB4C5, ERR = 0xF0747B;

        readonly SaveIdentity _curSave;
        readonly TechGraphData _liveGraph;
        readonly CheckedListBox _list;
        readonly List<ResearchPlan> _items = new List<ResearchPlan>();
        readonly Label _lblHint;

        public string SummaryText = "";
        public bool HasWarning;

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        public PlanCleanupForm(SaveIdentity curSave, TechGraphData liveGraph)
        {
            _curSave = curSave;
            _liveGraph = liveGraph;

            Text = TrainerL10n.T("清理研究路线与方案", "Cleanup Research Plans & Save Routes");
            ClientSize = new Size(560, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 8.75F);

            Label lblTop = new Label
            {
                Text = TrainerL10n.T(
                    "勾选需要清理的预案方案或存档路线（预案模式至少保留 1 项；存档路线可随时删除）。",
                    "Check presets or save routes to remove (at least 1 preset is kept; save routes delete freely)."),
                Location = new Point(16, 12),
                Size = new Size(528, 22),
                ForeColor = C(SUB)
            };
            Controls.Add(lblTop);

            _list = new CheckedListBox
            {
                Location = new Point(16, 40),
                Size = new Size(528, 286),
                CheckOnClick = true,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false
            };
            Controls.Add(_list);

            _lblHint = new Label
            {
                Location = new Point(16, 334),
                Size = new Size(528, 20),
                ForeColor = C(GOLD),
                Text = ""
            };
            Controls.Add(_lblHint);

            UiButton btnSelMissing = MakeBtn(TrainerL10n.T("勾选失效/空路线", "Select Empty/Missing"), 16, 366, 146, false);
            btnSelMissing.Click += delegate { SelectEmptyOrMissing(); };
            Controls.Add(btnSelMissing);

            UiButton btnSelAllSave = MakeBtn(TrainerL10n.T("勾选全部非当前存档", "Select Other Saves"), 168, 366, 150, false);
            btnSelAllSave.Click += delegate { SelectOtherSaves(); };
            Controls.Add(btnSelAllSave);

            UiButton btnDel = MakeBtn(TrainerL10n.T("删除选中", "Delete Selected"), 350, 366, 108, true);
            btnDel.Click += delegate { DeleteChecked(); };
            Controls.Add(btnDel);

            UiButton btnClose = MakeBtn(TrainerL10n.T("关闭", "Close"), 464, 366, 80, false);
            btnClose.DialogResult = DialogResult.OK;
            Controls.Add(btnClose);

            LoadItems();
            DpiHelper.ScaleLayout(this);
            OverlayWin32.ApplyDarkWindowChrome(this);
        }

        UiButton MakeBtn(string text, int x, int y, int w, bool danger)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 30),
                Font = new Font("Microsoft YaHei UI", 8.25F, danger ? FontStyle.Bold : FontStyle.Regular),
                BackColor = danger ? C(0x5B2830) : C(CARD),
                ForeColor = danger ? C(0xFFD5D9) : C(TXT),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = danger ? C(ERR) : C(BORDER);
            return b;
        }

        void LoadItems()
        {
            _list.Items.Clear();
            _items.Clear();
            List<ResearchPlan> saves = ResearchPlanStore.GetSavePlans();
            List<ResearchPlan> presets = ResearchPlanStore.GetPresets();
            string defName = ResearchPlanStore.DefaultPlanName;

            for (int i = 0; i < saves.Count; i++)
            {
                ResearchPlan sp = saves[i];
                bool isCur = _curSave != null && _curSave.IsValid && string.Equals(sp.SaveKey, _curSave.Key, StringComparison.OrdinalIgnoreCase);
                bool missing = !isCur && ResearchPlanStore.IsSaveFileMissing(sp);
                string tag = isCur ? TrainerL10n.T(" [当前]", " [Live]") : (missing ? TrainerL10n.T(" [存档已删]", " [Missing]") : "");
                string row = string.Format(CultureInfo.InvariantCulture,
                    "{0}  {1}{2}  ·  {3} {4}",
                    TrainerL10n.T("[存档]", "[Save]"),
                    sp.Name, tag, sp.TechIds.Count, TrainerL10n.T("项", "techs"));
                _items.Add(sp);
                _list.Items.Add(row);
            }

            for (int i = 0; i < presets.Count; i++)
            {
                ResearchPlan pp = presets[i];
                bool isDef = string.Equals(pp.Name, defName, StringComparison.OrdinalIgnoreCase);
                string row = string.Format(CultureInfo.InvariantCulture,
                    "{0}  {1}{2}  ·  {3} {4}",
                    TrainerL10n.T("[预案]", "[Preset]"),
                    isDef ? ("★ " + pp.Name) : pp.Name,
                    isDef ? TrainerL10n.T(" [默认]", " [Default]") : "",
                    pp.TechIds.Count, TrainerL10n.T("项", "techs"));
                _items.Add(pp);
                _list.Items.Add(row);
            }

            _lblHint.Text = TrainerL10n.F("共 {0} 条存档路线、{1} 套预案方案", "{0} save routes · {1} presets", saves.Count, presets.Count);
        }

        void SelectEmptyOrMissing()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                ResearchPlan p = _items[i];
                bool isCur = p.IsSaveMode && _curSave != null && _curSave.IsValid &&
                    string.Equals(p.SaveKey, _curSave.Key, StringComparison.OrdinalIgnoreCase);
                bool isEmpty = p.TechIds.Count == 0 && p.IsSaveMode && !isCur;
                bool isMissing = p.IsSaveMode && !isCur && ResearchPlanStore.IsSaveFileMissing(p);
                bool isAllDone = false;
                if (p.IsSaveMode && isCur && _liveGraph != null && _liveGraph.IsLive && p.TechIds.Count > 0)
                {
                    bool allDone = true;
                    for (int k = 0; k < p.TechIds.Count; k++)
                    {
                        TechNodeInfo ni;
                        if (!_liveGraph.ById.TryGetValue(p.TechIds[k], out ni) || ni == null || !ni.Complete)
                        {
                            allDone = false;
                            break;
                        }
                    }
                    isAllDone = allDone;
                }
                if (isEmpty || isMissing || isAllDone) _list.SetItemChecked(i, true);
            }
        }

        void SelectOtherSaves()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                ResearchPlan p = _items[i];
                bool isCur = p.IsSaveMode && _curSave != null && _curSave.IsValid &&
                    string.Equals(p.SaveKey, _curSave.Key, StringComparison.OrdinalIgnoreCase);
                if (p.IsSaveMode && !isCur) _list.SetItemChecked(i, true);
            }
        }

        void DeleteChecked()
        {
            List<ResearchPlan> targets = new List<ResearchPlan>();
            for (int i = 0; i < _list.Items.Count; i++)
                if (_list.GetItemChecked(i)) targets.Add(_items[i]);

            if (targets.Count == 0)
            {
                _lblHint.Text = TrainerL10n.T("请先勾选要清理的方案。", "Please check at least one item first.");
                return;
            }

            int delP, delS;
            string warn;
            ResearchPlanStore.BatchDeletePlans(targets, out delP, out delS, out warn);
            SummaryText = TrainerL10n.F("已清理 {0} 条存档路线、{1} 套预案方案", "Cleaned {0} save routes, {1} presets", delS, delP);
            if (!string.IsNullOrEmpty(warn))
            {
                SummaryText += " · " + warn;
                HasWarning = true;
            }
            LoadItems();
            _lblHint.Text = SummaryText;
        }
    }

    // ==================== 原生缺氧样式全幅互动科技树画布（分槽正交连线 + 箭头 + 多前置徽标） ====================
    internal sealed class TechTreeCanvas : Control
    {
        const float CARD_W = 248f;
        const float HEAD_H = 26f;
        const float BAY_PAD_X = 10f;
        const float BAY_PAD_Y = 7f;
        const float BAR_H = 16f;
        const float BAR_GAP = 2f;
        const float BARS_PAD = 4f;
        const float CAT_GUTTER_W = 240f;
        const float GAP_X = 76f;
        const int MAX_TILES = 15;

        static readonly Color BandA = Color.FromArgb(0x3F, 0x44, 0x52);
        static readonly Color BandB = Color.FromArgb(0x36, 0x3B, 0x47);
        static readonly Color BandSep = Color.FromArgb(0x55, 0x5D, 0x70);
        static readonly Color CatLabelCol = Color.FromArgb(232, 0xDC, 0xE2, 0xEE);

        static readonly Color CardBay = Color.FromArgb(0xEC, 0xEE, 0xF3);
        static readonly Color CardBarBg = Color.FromArgb(0xDC, 0xE0, 0xE9);
        static readonly Color TileBg = Color.FromArgb(0xDC, 0xDF, 0xE8);
        static readonly Color TileBorder = Color.FromArgb(0xB4, 0xBB, 0xCA);

        static readonly Color HeadPlum = Color.FromArgb(0x83, 0x44, 0x65);
        static readonly Color HeadPlumDone = Color.FromArgb(0x98, 0x52, 0x77);
        static readonly Color HeadActive = Color.FromArgb(0xA1, 0x64, 0x22);
        static readonly Color BorderDefault = Color.FromArgb(0xEA, 0xED, 0xF5);
        static readonly Color AmberGold = Color.FromArgb(0xF5, 0xA6, 0x23);
        static readonly Color Mint = Color.FromArgb(0x36, 0xD6, 0xA4);
        static readonly Color LineBase = Color.FromArgb(0xDA, 0xE0, 0xEC);
        static readonly Color LineDim = Color.FromArgb(108, 0xA9, 0xB4, 0xC8);
        static readonly Color BarTrack = Color.FromArgb(0x55, 0x5B, 0x6D);

        static readonly string[] CostOrder = new string[] { "basic", "advanced", "research", "nuclear", "orbital", "space" };

        sealed class NodeLayout
        {
            public TechNodeInfo Node;
            public RectangleF Rect;
            public int ColIdx;
            public int TileCols;
            public float TileSize;
            public float TileGap;
            public List<KeyValuePair<string, float>> OrderedCosts;
        }

        sealed class EdgeRoute
        {
            public NodeLayout Src;
            public NodeLayout Dst;
            public float Y1;
            public float Y2;
            public float TurnX;
            public bool IsStraight;
        }

        sealed class CatBand
        {
            public string CatId;
            public string FallbackName;
            public float Top;
            public float Bottom;
        }

        readonly TechIconCache _icons;
        TechGraphData _graph;
        readonly List<NodeLayout> _layouts = new List<NodeLayout>();
        readonly Dictionary<string, NodeLayout> _layoutById = new Dictionary<string, NodeLayout>(StringComparer.OrdinalIgnoreCase);
        readonly List<EdgeRoute> _edges = new List<EdgeRoute>();
        readonly List<CatBand> _bands = new List<CatBand>();
        readonly Dictionary<string, int> _planOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _hoverPrereqs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string _selectedId = "";
        string _hoverId = "";
        int _hoverItemIdx = -1;

        float _zoom = 0.85f;
        float _panX = 16f;
        float _panY = 16f;
        bool _panning;
        bool _dragMoved;
        Point _downPt;
        Point _lastPt;
        Point _curMouse;
        RectangleF _worldBounds = new RectangleF(0f, 0f, 2000f, 4000f);

        readonly Dictionary<string, Font> _pxFontCache = new Dictionary<string, Font>();
        readonly StringFormat _sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        readonly StringFormat _sfLeftWrap = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        readonly StringFormat _sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };

        public event Action<string> NodeLeftClicked;
        public event Action<string, Point> NodeRightClicked;

        public TechTreeCanvas(TechIconCache icons)
        {
            _icons = icons;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetGraph(TechGraphData graph)
        {
            _graph = graph;
            _hoverId = "";
            _hoverItemIdx = -1;
            _hoverPrereqs.Clear();
            ResolveLayout();
            BuildEdgeRoutes();
            Invalidate();
        }

        public void SetPlan(List<string> ids, string selectedId)
        {
            _planOrder.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                    if (!_planOrder.ContainsKey(ids[i])) _planOrder[ids[i]] = i + 1;
            }
            _selectedId = selectedId ?? "";
            Invalidate();
        }

        public void FitToView()
        {
            if (ClientSize.Width < 100 || ClientSize.Height < 100) return;
            float zx = (ClientSize.Width - 24f) / Math.Max(600f, _worldBounds.Width);
            _zoom = Math.Max(0.45f, Math.Min(1.05f, zx));
            _panX = 12f - _worldBounds.Left * _zoom;
            _panY = 12f - _worldBounds.Top * _zoom;
            Invalidate();
        }

        public void ZoomBy(float factor)
        {
            ZoomAt(new PointF(ClientSize.Width * 0.5f, ClientSize.Height * 0.5f), factor);
        }

        public void PanBy(float dx, float dy)
        {
            _panX += dx;
            _panY += dy;
            Invalidate();
        }

        public void SetView(float zoom, float panX, float panY)
        {
            _zoom = Math.Max(0.32f, Math.Min(2.0f, zoom));
            _panX = panX;
            _panY = panY;
            Invalidate();
        }

        public void CenterOnNode(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return;
            NodeLayout nl;
            if (!_layoutById.TryGetValue(techId, out nl) || nl == null) return;
            _panX = ClientSize.Width * 0.5f - (nl.Rect.Left + nl.Rect.Width * 0.5f) * _zoom;
            _panY = ClientSize.Height * 0.5f - (nl.Rect.Top + nl.Rect.Height * 0.5f) * _zoom;
            Invalidate();
        }

        internal void SimulateHoverForTest(string techId, int itemIdx)
        {
            NodeLayout nl;
            if (string.IsNullOrEmpty(techId) || !_layoutById.TryGetValue(techId, out nl)) return;
            _hoverId = techId;
            _hoverItemIdx = itemIdx;
            RectangleF r = W2SR(nl.Rect);
            _curMouse = new Point((int)(r.X + r.Width * 0.5f), (int)(r.Y + r.Height * 0.5f));
            RebuildHoverPrereqs();
            Invalidate();
        }

        float W2SX(float wx) { return wx * _zoom + _panX; }
        float W2SY(float wy) { return wy * _zoom + _panY; }
        RectangleF W2SR(RectangleF wr) { return new RectangleF(wr.X * _zoom + _panX, wr.Y * _zoom + _panY, wr.Width * _zoom, wr.Height * _zoom); }

        Font GetPxFont(string key, float px, FontStyle style)
        {
            float q = (float)Math.Round(px * 2f) / 2f;
            if (q < 6f) q = 6f;
            if (q > 38f) q = 38f;
            string fk = key + "_" + ((int)style) + "_" + q.ToString("0.0", CultureInfo.InvariantCulture);
            Font f;
            if (!_pxFontCache.TryGetValue(fk, out f))
            {
                f = new Font("Microsoft YaHei UI", q, style, GraphicsUnit.Pixel);
                _pxFontCache[fk] = f;
            }
            return f;
        }

        static List<KeyValuePair<string, float>> BuildOrderedCosts(TechNodeInfo n)
        {
            List<KeyValuePair<string, float>> list = new List<KeyValuePair<string, float>>();
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < CostOrder.Length; i++)
            {
                float val;
                if (n.Costs.TryGetValue(CostOrder[i], out val) && val > 0.01f)
                {
                    list.Add(new KeyValuePair<string, float>(CostOrder[i], val));
                    used.Add(CostOrder[i]);
                }
            }
            foreach (KeyValuePair<string, float> kv in n.Costs)
            {
                if (!used.Contains(kv.Key) && kv.Value > 0.01f)
                    list.Add(kv);
            }
            return list;
        }

        static void ChooseTileGrid(int itemCount, out int cols, out float tileSize, out float tileGap)
        {
            if (itemCount > 8)
            {
                cols = 5;
                tileSize = 42f;
                tileGap = 4.5f;
            }
            else
            {
                cols = 4;
                tileSize = 52f;
                tileGap = 6.5f;
            }
        }

        static float CalcCardHeight(TechNodeInfo n, int costRows, int cols, float tileSize, float tileGap)
        {
            int count = n.UnlockedItemList.Count > 0 ? n.UnlockedItemList.Count : n.UnlockedItems.Count;
            int shown = Math.Min(MAX_TILES, Math.Max(1, count));
            int rows = (shown + cols - 1) / cols;
            float bayH = BAY_PAD_Y * 2f + rows * tileSize + Math.Max(0, rows - 1) * tileGap;
            int cr = Math.Max(1, Math.Min(4, costRows));
            float barsH = BARS_PAD * 2f + cr * BAR_H + Math.Max(0, cr - 1) * BAR_GAP;
            return HEAD_H + bayH + barsH;
        }

        void ResolveLayout()
        {
            _layouts.Clear();
            _layoutById.Clear();
            _bands.Clear();

            if (_graph == null || _graph.Nodes.Count == 0)
            {
                _worldBounds = new RectangleF(0f, 0f, 1800f, 2600f);
                return;
            }

            bool yFlip = false;
            TechNodeInfo food, power;
            if (_graph.ById.TryGetValue("FarmingTech", out food) && _graph.ById.TryGetValue("PowerRegulation", out power))
            {
                if (food.Y > power.Y) yFlip = true;
            }

            List<float> rawXs = new List<float>();
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                float x = _graph.Nodes[i].X;
                bool exists = false;
                for (int j = 0; j < rawXs.Count; j++)
                    if (Math.Abs(rawXs[j] - x) < 40f) { exists = true; break; }
                if (!exists) rawXs.Add(x);
            }
            rawXs.Sort();

            float colSpacing = CARD_W + GAP_X;

            float minRawY = float.MaxValue;
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                float ry = yFlip ? -_graph.Nodes[i].Y : _graph.Nodes[i].Y;
                if (ry < minRawY) minRawY = ry;
            }

            List<float> rawYs = new List<float>();
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                float ry = yFlip ? -_graph.Nodes[i].Y : _graph.Nodes[i].Y;
                bool exists = false;
                for (int j = 0; j < rawYs.Count; j++)
                    if (Math.Abs(rawYs[j] - ry) < 45f) { exists = true; break; }
                if (!exists) rawYs.Add(ry);
            }
            rawYs.Sort();
            float yScale = 1.0f;
            if (rawYs.Count >= 2)
            {
                float minDy = float.MaxValue;
                for (int i = 1; i < rawYs.Count; i++)
                {
                    float dy = rawYs[i] - rawYs[i - 1];
                    if (dy > 45f && dy < minDy) minDy = dy;
                }
                if (minDy < float.MaxValue && minDy < 180f)
                    yScale = 180f / minDy;
            }

            float maxRight = 1400f;
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                TechNodeInfo n = _graph.Nodes[i];
                List<KeyValuePair<string, float>> costs = BuildOrderedCosts(n);
                int itemCount = n.UnlockedItemList.Count > 0 ? n.UnlockedItemList.Count : n.UnlockedItems.Count;
                int tCols; float tSize; float tGap;
                ChooseTileGrid(itemCount, out tCols, out tSize, out tGap);
                float h = CalcCardHeight(n, costs.Count, tCols, tSize, tGap);

                int bestCol = 0;
                float bestDiff = float.MaxValue;
                for (int j = 0; j < rawXs.Count; j++)
                {
                    float d = Math.Abs(rawXs[j] - n.X);
                    if (d < bestDiff) { bestDiff = d; bestCol = j; }
                }
                float sx = CAT_GUTTER_W + 24f + bestCol * colSpacing;
                float ry = yFlip ? -n.Y : n.Y;
                float sy = 22f + (ry - minRawY) * yScale;

                NodeLayout nl = new NodeLayout
                {
                    Node = n,
                    ColIdx = bestCol,
                    OrderedCosts = costs,
                    TileCols = tCols,
                    TileSize = tSize,
                    TileGap = tGap,
                    Rect = new RectangleF(sx, sy, CARD_W, h)
                };
                _layouts.Add(nl);
                _layoutById[n.Id] = nl;
                if (nl.Rect.Right > maxRight) maxRight = nl.Rect.Right;
            }

            Dictionary<int, List<NodeLayout>> byCol = new Dictionary<int, List<NodeLayout>>();
            for (int i = 0; i < _layouts.Count; i++)
            {
                List<NodeLayout> cl;
                if (!byCol.TryGetValue(_layouts[i].ColIdx, out cl)) { cl = new List<NodeLayout>(); byCol[_layouts[i].ColIdx] = cl; }
                cl.Add(_layouts[i]);
            }
            const float minVertGap = 18f;
            float maxBottom = 0f;
            foreach (KeyValuePair<int, List<NodeLayout>> kv in byCol)
            {
                List<NodeLayout> cl = kv.Value;
                cl.Sort((a, b) => a.Rect.Top.CompareTo(b.Rect.Top));
                for (int i = 1; i < cl.Count; i++)
                {
                    float minTop = cl[i - 1].Rect.Bottom + minVertGap;
                    if (cl[i].Rect.Top < minTop)
                        cl[i].Rect = new RectangleF(cl[i].Rect.Left, minTop, cl[i].Rect.Width, cl[i].Rect.Height);
                }
                for (int i = 0; i < cl.Count; i++)
                    if (cl[i].Rect.Bottom > maxBottom) maxBottom = cl[i].Rect.Bottom;
            }

            if (_graph.Categories.Count > 0)
            {
                List<CatBand> rawBands = new List<CatBand>();
                for (int i = 0; i < _graph.Categories.Count; i++)
                {
                    TechCategoryNode c = _graph.Categories[i];
                    float ry = yFlip ? -c.Y : c.Y;
                    float sy = Math.Max(0f, 22f + (ry - minRawY) * yScale - 14f);
                    rawBands.Add(new CatBand { CatId = c.Id, FallbackName = c.Name, Top = sy, Bottom = sy + 140f });
                }
                rawBands.Sort((a, b) => a.Top.CompareTo(b.Top));
                for (int i = 0; i < rawBands.Count; i++)
                {
                    if (i == 0) rawBands[i].Top = 0f;
                    rawBands[i].Bottom = (i + 1 < rawBands.Count) ? rawBands[i + 1].Top : (maxBottom + 36f);
                }
                _bands.AddRange(rawBands);
            }
            else
            {
                _bands.Add(new CatBand { CatId = "_Food", FallbackName = "", Top = 0f, Bottom = maxBottom + 36f });
            }

            _worldBounds = new RectangleF(0f, 0f, maxRight + 64f, maxBottom + 44f);
        }

        static float NodeAnchorY(NodeLayout nl)
        {
            return Math.Max(nl.Rect.Top + HEAD_H + 16f, Math.Min(nl.Rect.Bottom - 16f, nl.Rect.Top + 60f));
        }

        // 分槽正交布线：不同前置独立入线端口 + 不同垂直走廊泳道，彻底避免多前置合流成十字路口
        void BuildEdgeRoutes()
        {
            _edges.Clear();
            if (_layouts.Count == 0) return;

            Dictionary<string, List<EdgeRoute>> inc = new Dictionary<string, List<EdgeRoute>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<EdgeRoute>> outg = new Dictionary<string, List<EdgeRoute>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _layouts.Count; i++)
            {
                inc[_layouts[i].Node.Id] = new List<EdgeRoute>();
                outg[_layouts[i].Node.Id] = new List<EdgeRoute>();
            }

            for (int i = 0; i < _layouts.Count; i++)
            {
                NodeLayout dst = _layouts[i];
                for (int k = 0; k < dst.Node.RequiredIds.Count; k++)
                {
                    NodeLayout src;
                    if (!_layoutById.TryGetValue(dst.Node.RequiredIds[k], out src)) continue;
                    EdgeRoute e = new EdgeRoute { Src = src, Dst = dst, Y1 = NodeAnchorY(src), Y2 = NodeAnchorY(dst) };
                    _edges.Add(e);
                    inc[dst.Node.Id].Add(e);
                    outg[src.Node.Id].Add(e);
                }
            }

            for (int i = 0; i < _layouts.Count; i++)
            {
                string id = _layouts[i].Node.Id;
                AssignPorts(_layouts[i], outg[id], false);
                AssignPorts(_layouts[i], inc[id], true);
            }

            // 对齐近乎水平的直连线，保持同层清爽笔直
            for (int i = 0; i < _edges.Count; i++)
            {
                EdgeRoute e = _edges[i];
                if (Math.Abs(e.Y1 - e.Y2) <= 10f && Math.Abs(NodeAnchorY(e.Src) - NodeAnchorY(e.Dst)) <= 12f)
                {
                    float avg = 0.5f * (e.Y1 + e.Y2);
                    e.Y1 = avg;
                    e.Y2 = avg;
                }
                e.IsStraight = Math.Abs(e.Y2 - e.Y1) <= 1.5f;
            }

            // 按目标列左侧走廊进行垂直泳道贪心分配
            Dictionary<int, List<EdgeRoute>> byCorr = new Dictionary<int, List<EdgeRoute>>();
            for (int i = 0; i < _edges.Count; i++)
            {
                EdgeRoute e = _edges[i];
                if (e.IsStraight)
                {
                    e.TurnX = 0.5f * (e.Src.Rect.Right + e.Dst.Rect.Left);
                    continue;
                }
                int corr = Math.Max(0, e.Dst.ColIdx - 1);
                List<EdgeRoute> list;
                if (!byCorr.TryGetValue(corr, out list)) { list = new List<EdgeRoute>(); byCorr[corr] = list; }
                list.Add(e);
            }

            float colSpacing = CARD_W + GAP_X;
            foreach (KeyValuePair<int, List<EdgeRoute>> kv in byCorr)
            {
                int corr = kv.Key;
                List<EdgeRoute> elist = kv.Value;
                elist.Sort((a, b) =>
                {
                    int c = Math.Min(a.Y1, a.Y2).CompareTo(Math.Min(b.Y1, b.Y2));
                    if (c != 0) return c;
                    return Math.Abs(a.Y2 - a.Y1).CompareTo(Math.Abs(b.Y2 - b.Y1));
                });
                List<List<PointF>> lanes = new List<List<PointF>>();
                Dictionary<EdgeRoute, int> laneOf = new Dictionary<EdgeRoute, int>();
                for (int i = 0; i < elist.Count; i++)
                {
                    EdgeRoute e = elist[i];
                    float lo = Math.Min(e.Y1, e.Y2) - 6f;
                    float hi = Math.Max(e.Y1, e.Y2) + 6f;
                    int placed = -1;
                    for (int li = 0; li < lanes.Count; li++)
                    {
                        bool ok = true;
                        List<PointF> ivs = lanes[li];
                        for (int m = 0; m < ivs.Count; m++)
                        {
                            if (!(hi < ivs[m].X || lo > ivs[m].Y)) { ok = false; break; }
                        }
                        if (ok) { ivs.Add(new PointF(lo, hi)); placed = li; break; }
                    }
                    if (placed < 0)
                    {
                        placed = lanes.Count;
                        List<PointF> nl = new List<PointF>();
                        nl.Add(new PointF(lo, hi));
                        lanes.Add(nl);
                    }
                    laneOf[e] = placed;
                }
                int laneCount = Math.Max(1, lanes.Count);
                float cRight = CAT_GUTTER_W + 24f + (corr + 1) * colSpacing;
                float cLeft = cRight - GAP_X;
                for (int i = 0; i < elist.Count; i++)
                {
                    EdgeRoute e = elist[i];
                    float frac = (laneOf[e] + 1f) / (laneCount + 1f);
                    e.TurnX = cLeft + 14f + frac * (GAP_X - 28f);
                }
            }
        }

        static void AssignPorts(NodeLayout nl, List<EdgeRoute> elist, bool isIn)
        {
            if (elist == null || elist.Count == 0) return;
            float mid = NodeAnchorY(nl);
            float minY = nl.Rect.Top + HEAD_H + 10f;
            float maxY = nl.Rect.Bottom - 10f;

            List<EdgeRoute> above = new List<EdgeRoute>();
            List<EdgeRoute> same = new List<EdgeRoute>();
            List<EdgeRoute> below = new List<EdgeRoute>();
            for (int i = 0; i < elist.Count; i++)
            {
                EdgeRoute e = elist[i];
                NodeLayout other = isIn ? e.Src : e.Dst;
                float om = NodeAnchorY(other);
                if (om < mid - 12f) above.Add(e);
                else if (om > mid + 12f) below.Add(e);
                else same.Add(e);
            }

            above.Sort((a, b) =>
            {
                NodeLayout oa = isIn ? a.Src : a.Dst;
                NodeLayout ob = isIn ? b.Src : b.Dst;
                int c = NodeAnchorY(oa).CompareTo(NodeAnchorY(ob));
                return c != 0 ? c : oa.Rect.Left.CompareTo(ob.Rect.Left);
            });
            below.Sort((a, b) =>
            {
                NodeLayout oa = isIn ? a.Src : a.Dst;
                NodeLayout ob = isIn ? b.Src : b.Dst;
                int c = NodeAnchorY(oa).CompareTo(NodeAnchorY(ob));
                return c != 0 ? c : ob.Rect.Left.CompareTo(oa.Rect.Left);
            });
            same.Sort((a, b) =>
            {
                NodeLayout oa = isIn ? a.Src : a.Dst;
                NodeLayout ob = isIn ? b.Src : b.Dst;
                return isIn ? ob.Rect.Left.CompareTo(oa.Rect.Left) : oa.Rect.Left.CompareTo(ob.Rect.Left);
            });

            float step = Math.Min(16f, (maxY - minY) / Math.Max(2f, elist.Count + 0.5f));
            if (same.Count > 0)
            {
                for (int i = 0; i < same.Count; i++)
                {
                    float off = i == 0 ? 0f : (i * step * (i % 2 == 1 ? 1f : -1f));
                    SetPort(same[i], isIn, Clamp(mid + off, minY, maxY));
                }
                for (int i = 0; i < above.Count; i++)
                {
                    int rank = above.Count - i;
                    SetPort(above[i], isIn, Clamp(mid - rank * step, minY, maxY));
                }
                for (int i = 0; i < below.Count; i++)
                {
                    SetPort(below[i], isIn, Clamp(mid + (i + 1) * step, minY, maxY));
                }
            }
            else if (above.Count > 0 && below.Count > 0)
            {
                for (int i = 0; i < above.Count; i++)
                {
                    int rank = above.Count - 1 - i;
                    SetPort(above[i], isIn, Clamp(mid - (0.7f + rank) * step, minY, maxY));
                }
                for (int i = 0; i < below.Count; i++)
                {
                    SetPort(below[i], isIn, Clamp(mid + (0.7f + i) * step, minY, maxY));
                }
            }
            else
            {
                List<EdgeRoute> comb = above.Count > 0 ? above : below;
                for (int i = 0; i < comb.Count; i++)
                {
                    float off = (i - (comb.Count - 1) * 0.5f) * step;
                    SetPort(comb[i], isIn, Clamp(mid + off, minY, maxY));
                }
            }
        }

        static void SetPort(EdgeRoute e, bool isIn, float val)
        {
            if (isIn) e.Y2 = val;
            else e.Y1 = val;
        }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }

        void ZoomAt(PointF screenPt, float factor)
        {
            float oldZ = _zoom;
            float newZ = Math.Max(0.32f, Math.Min(2.0f, oldZ * factor));
            if (Math.Abs(newZ - oldZ) < 0.0001f) return;
            float wx = (screenPt.X - _panX) / oldZ;
            float wy = (screenPt.Y - _panY) / oldZ;
            _zoom = newZ;
            _panX = screenPt.X - wx * newZ;
            _panY = screenPt.Y - wy * newZ;
            Invalidate();
        }

        void HitTest(Point pt, out string nodeId, out int itemIdx)
        {
            nodeId = "";
            itemIdx = -1;
            float wx = (pt.X - _panX) / _zoom;
            float wy = (pt.Y - _panY) / _zoom;
            for (int i = _layouts.Count - 1; i >= 0; i--)
            {
                NodeLayout nl = _layouts[i];
                if (!nl.Rect.Contains(wx, wy)) continue;
                nodeId = nl.Node.Id;
                int count = Math.Min(MAX_TILES, nl.Node.UnlockedItemList.Count > 0 ? nl.Node.UnlockedItemList.Count : nl.Node.UnlockedItems.Count);
                for (int u = 0; u < count; u++)
                {
                    if (TileWorldRect(nl, u).Contains(wx, wy)) { itemIdx = u; break; }
                }
                return;
            }
        }

        static RectangleF TileWorldRect(NodeLayout nl, int idx)
        {
            int col = idx % nl.TileCols;
            int row = idx / nl.TileCols;
            return new RectangleF(
                nl.Rect.Left + BAY_PAD_X + col * (nl.TileSize + nl.TileGap),
                nl.Rect.Top + HEAD_H + BAY_PAD_Y + row * (nl.TileSize + nl.TileGap),
                nl.TileSize,
                nl.TileSize);
        }

        void RebuildHoverPrereqs()
        {
            _hoverPrereqs.Clear();
            if (_graph == null || string.IsNullOrEmpty(_hoverId)) return;
            Stack<string> st = new Stack<string>();
            st.Push(_hoverId);
            while (st.Count > 0)
            {
                string id = st.Pop();
                if (!_hoverPrereqs.Add(id)) continue;
                TechNodeInfo n;
                if (_graph.ById.TryGetValue(id, out n) && n != null)
                {
                    for (int i = 0; i < n.RequiredIds.Count; i++) st.Push(n.RequiredIds[i]);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle)
            {
                _panning = true;
                _dragMoved = false;
                _downPt = e.Location;
                _lastPt = e.Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _curMouse = e.Location;
            if (_panning)
            {
                int dx = e.X - _lastPt.X;
                int dy = e.Y - _lastPt.Y;
                if (Math.Abs(e.X - _downPt.X) > 4 || Math.Abs(e.Y - _downPt.Y) > 4) _dragMoved = true;
                _panX += dx;
                _panY += dy;
                _lastPt = e.Location;
                Invalidate();
                return;
            }
            string hit;
            int hitItem;
            HitTest(e.Location, out hit, out hitItem);
            if (!string.Equals(hit, _hoverId, StringComparison.OrdinalIgnoreCase) || hitItem != _hoverItemIdx)
            {
                _hoverId = hit;
                _hoverItemIdx = hitItem;
                RebuildHoverPrereqs();
                Invalidate();
            }
            else if (!string.IsNullOrEmpty(hit))
            {
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDrag = _dragMoved;
            if (_panning)
            {
                _panning = false;
                Capture = false;
            }
            string hit;
            int hitItem;
            HitTest(e.Location, out hit, out hitItem);
            if (e.Button == MouseButtons.Right && !string.IsNullOrEmpty(hit))
            {
                Action<string, Point> cb = NodeRightClicked;
                if (cb != null) cb(hit, PointToScreen(e.Location));
            }
            else if (e.Button == MouseButtons.Left && !wasDrag && !string.IsNullOrEmpty(hit))
            {
                Action<string> cb = NodeLeftClicked;
                if (cb != null) cb(hit);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.Location, e.Delta > 0 ? 1.15f : (1f / 1.15f));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!string.IsNullOrEmpty(_hoverId) || _hoverItemIdx != -1)
            {
                _hoverId = "";
                _hoverItemIdx = -1;
                _hoverPrereqs.Clear();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BandB);
            if (_graph == null) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float cw = ClientSize.Width;
            float ch = ClientSize.Height;

            // 1. 交替板岩色分类条带 + 左侧宽幅自动缩字分类标题
            float sxBandLeft = Math.Min(0f, W2SX(_worldBounds.Left));
            float sxBandRight = Math.Max(cw, W2SX(_worldBounds.Right));
            using (Pen pSep = new Pen(BandSep, 1f))
            using (SolidBrush brCat = new SolidBrush(CatLabelCol))
            {
                for (int i = 0; i < _bands.Count; i++)
                {
                    CatBand b = _bands[i];
                    float syTop = W2SY(b.Top);
                    float syBot = W2SY(b.Bottom);
                    if (syBot < -4f || syTop > ch + 4f) continue;
                    using (SolidBrush br = new SolidBrush((i % 2 == 0) ? BandA : BandB))
                        g.FillRectangle(br, sxBandLeft, syTop, sxBandRight - sxBandLeft, syBot - syTop);
                    g.DrawLine(pSep, sxBandLeft, syTop, sxBandRight, syTop);

                    string catLabel = TechBilingualCatalog.CategoryName(b.CatId, b.FallbackName);
                    RectangleF lblR = new RectangleF(W2SX(20f), W2SY(b.Top + 14f), (CAT_GUTTER_W - 14f) * _zoom, 54f * _zoom);
                    Font fCat = ChooseFittingFont(g, "cat", catLabel, lblR.Width, 22f * _zoom, 13f * _zoom, FontStyle.Bold);
                    g.DrawString(catLabel, fCat, brCat, lblR, _sfLeftWrap);
                }
            }

            // 2. 分槽正交连线（暗底跨越桥 + 独立出口圆点 + 指向目标的箭头，多前置一目了然）
            bool hasHover = !string.IsNullOrEmpty(_hoverId);
            float lineW = Math.Max(1.4f, 2.2f * _zoom);
            float hiLineW = Math.Max(2.3f, 3.6f * _zoom);
            float haloExtra = Math.Max(2.6f, 3.6f * _zoom);
            float dotR = Math.Max(2.1f, 3.0f * _zoom);
            float arrowLen = Math.Max(6.0f, 8.8f * _zoom);
            float arrowHalfH = Math.Max(3.4f, 4.8f * _zoom);

            Color baseLineCol = hasHover ? LineDim : LineBase;
            using (Pen pHalo = new Pen(Color.FromArgb(215, 0x2C, 0x31, 0x3D), lineW + haloExtra) { LineJoin = LineJoin.Round, EndCap = LineCap.Flat })
            using (Pen pHiHalo = new Pen(Color.FromArgb(225, 0x24, 0x28, 0x33), hiLineW + haloExtra) { LineJoin = LineJoin.Round, EndCap = LineCap.Flat })
            using (Pen pBase = new Pen(baseLineCol, lineW) { LineJoin = LineJoin.Round })
            using (Pen pHi = new Pen(AmberGold, hiLineW) { LineJoin = LineJoin.Round })
            using (SolidBrush brBase = new SolidBrush(baseLineCol))
            using (SolidBrush brHi = new SolidBrush(AmberGold))
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _edges.Count; i++)
                    {
                        EdgeRoute er = _edges[i];
                        bool dstInPlan = _planOrder.ContainsKey(er.Dst.Node.Id);
                        bool dstHover = _hoverPrereqs.Contains(er.Dst.Node.Id);
                        bool hi = (dstHover && _hoverPrereqs.Contains(er.Src.Node.Id)) ||
                                  (dstInPlan && _planOrder.ContainsKey(er.Src.Node.Id));
                        if ((pass == 0 && hi) || (pass == 1 && !hi)) continue;

                        float x1 = W2SX(er.Src.Rect.Right);
                        float y1 = W2SY(er.Y1);
                        float x2 = W2SX(er.Dst.Rect.Left);
                        float y2 = W2SY(er.Y2);
                        float tx = W2SX(er.TurnX);
                        float stopX = x2 - arrowLen + 1f;

                        // 视口裁剪
                        float minX = Math.Min(x1, Math.Min(x2, tx)) - 12f;
                        float maxX = Math.Max(x1, Math.Max(x2, tx)) + 12f;
                        float minY = Math.Min(y1, y2) - 12f;
                        float maxY = Math.Max(y1, y2) + 12f;
                        if (maxX < 0f || minX > cw || maxY < 0f || minY > ch) continue;

                        PointF[] pts = er.IsStraight
                            ? new PointF[] { new PointF(x1, y1), new PointF(stopX, y2) }
                            : new PointF[] { new PointF(x1, y1), new PointF(tx, y1), new PointF(tx, y2), new PointF(stopX, y2) };

                        g.DrawLines(hi ? pHiHalo : pHalo, pts);
                        g.DrawLines(hi ? pHi : pBase, pts);

                        SolidBrush br = hi ? brHi : brBase;
                        // 出口圆点
                        g.FillEllipse(br, x1 - dotR, y1 - dotR, dotR * 2f, dotR * 2f);
                        // 入口实心箭头（明确展示方向与前置条数）
                        PointF[] tri = new PointF[]
                        {
                            new PointF(x2, y2),
                            new PointF(x2 - arrowLen, y2 - arrowHalfH),
                            new PointF(x2 - arrowLen, y2 + arrowHalfH)
                        };
                        g.FillPolygon(br, tri);
                    }
                }
            }

            // 3. 原生样式科技节点卡片
            for (int i = 0; i < _layouts.Count; i++)
            {
                NodeLayout nl = _layouts[i];
                RectangleF sr = W2SR(nl.Rect);
                if (sr.Right < -20f || sr.Left > cw + 20f || sr.Bottom < -20f || sr.Top > ch + 20f) continue;
                DrawTechCard(g, nl, sr);
            }

            // 4. 屏幕空间自适应换行详情气泡
            DrawHoverTooltip(g);
        }

        Font ChooseFittingFont(Graphics g, string key, string text, float maxW, float startPx, float minPx, FontStyle style)
        {
            float px = startPx;
            if (px < minPx) px = minPx;
            for (int step = 0; step < 5; step++)
            {
                Font f = GetPxFont(key, px, style);
                SizeF sz = g.MeasureString(text, f, 2000, _sfLeft);
                if (sz.Width <= maxW - 2f || px <= minPx + 0.3f) return f;
                px = Math.Max(minPx, px - Math.Max(0.8f, 1.4f * _zoom));
            }
            return GetPxFont(key, minPx, style);
        }

        void DrawTechCard(Graphics g, NodeLayout nl, RectangleF sr)
        {
            TechNodeInfo n = nl.Node;
            int order;
            bool inPlan = _planOrder.TryGetValue(n.Id, out order);
            bool isHover = string.Equals(n.Id, _hoverId, StringComparison.OrdinalIgnoreCase);
            bool isSel = string.Equals(n.Id, _selectedId, StringComparison.OrdinalIgnoreCase);
            bool multiReq = n.RequiredIds.Count >= 2;

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillRectangle(sh, sr.X + 2f * _zoom, sr.Y + 3f * _zoom, sr.Width, sr.Height);
            if (inPlan)
            {
                using (Pen glow = new Pen(Color.FromArgb(110, AmberGold.R, AmberGold.G, AmberGold.B), Math.Max(4f, 6.5f * _zoom)))
                    g.DrawRectangle(glow, sr.X - 1f, sr.Y - 1f, sr.Width + 2f, sr.Height + 2f);
            }

            using (SolidBrush bodyBr = new SolidBrush(CardBay))
                g.FillRectangle(bodyBr, sr);

            float headH = HEAD_H * _zoom;
            RectangleF headR = new RectangleF(sr.X, sr.Y, sr.Width, headH);
            Color headCol = n.Active ? HeadActive : (n.Complete ? HeadPlumDone : HeadPlum);
            using (SolidBrush hbr = new SolidBrush(headCol))
                g.FillRectangle(hbr, headR);

            // 右上角徽章区：计划序号 / 完成勾 + 多前置提示徽标（"2前置" / "2 req"）
            float rightReserve = 6f * _zoom;
            if (inPlan || n.Complete)
            {
                string bTxt = inPlan ? ("#" + order.ToString(CultureInfo.InvariantCulture)) : "✓";
                Color bBg = inPlan ? AmberGold : Color.FromArgb(0x2E, 0xAD, 0x7A);
                Color bFg = inPlan ? Color.FromArgb(0x1D, 0x13, 0x04) : Color.White;
                float bwBadge = 30f * _zoom;
                RectangleF bR = new RectangleF(sr.Right - bwBadge - 4f * _zoom, sr.Y + 3f * _zoom, bwBadge, headH - 6f * _zoom);
                using (SolidBrush bb = new SolidBrush(bBg))
                    g.FillRectangle(bb, bR);
                Font fBadge = GetPxFont("badge", 11.5f * _zoom, FontStyle.Bold);
                using (SolidBrush bf = new SolidBrush(bFg))
                    g.DrawString(bTxt, fBadge, bf, bR, _sfCenter);
                rightReserve += bwBadge + 3f * _zoom;
            }
            if (multiReq)
            {
                string mTxt = TrainerL10n.T(n.RequiredIds.Count + "前置", n.RequiredIds.Count + " req");
                float mw = 40f * _zoom;
                RectangleF mR = new RectangleF(sr.Right - rightReserve - mw - 2f * _zoom, sr.Y + 4f * _zoom, mw, headH - 8f * _zoom);
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(0x4E, 0x35, 0x10)))
                    g.FillRectangle(mb, mR);
                using (Pen mp = new Pen(AmberGold, Math.Max(0.9f, 1.1f * _zoom)))
                    g.DrawRectangle(mp, mR.X, mR.Y, mR.Width, mR.Height);
                Font fReq = GetPxFont("req", 10.0f * _zoom, FontStyle.Bold);
                using (SolidBrush mf = new SolidBrush(Color.FromArgb(0xFF, 0xDE, 0x99)))
                    g.DrawString(mTxt, fReq, mf, mR, _sfCenter);
                rightReserve += mw + 5f * _zoom;
            }

            string titleText = n.DisplayName();
            RectangleF titleR = new RectangleF(sr.X + 7f * _zoom, sr.Y + 1f * _zoom, Math.Max(16f, sr.Width - rightReserve - 8f * _zoom), headH - 2f * _zoom);
            Font fTitle = ChooseFittingFont(g, "title", titleText, titleR.Width, 13.5f * _zoom, 8.5f * _zoom, FontStyle.Bold);
            SizeF tSz = g.MeasureString(titleText, fTitle, 2000, _sfLeft);
            g.DrawString(titleText, fTitle, Brushes.White, titleR, tSz.Width > titleR.Width ? _sfLeftWrap : _sfLeft);

            // 中部纯原生图标格
            int totalItems = n.UnlockedItemList.Count > 0 ? n.UnlockedItemList.Count : n.UnlockedItems.Count;
            int showCount = Math.Min(MAX_TILES, totalItems);
            for (int u = 0; u < showCount; u++)
            {
                TechUnlockedItem item = u < n.UnlockedItemList.Count ? n.UnlockedItemList[u] : null;
                string itemId = item != null ? item.Id : "";
                string dlcTag = item != null ? item.DlcTag : "";

                RectangleF tr = W2SR(TileWorldRect(nl, u));
                bool tileHover = isHover && _hoverItemIdx == u;

                using (SolidBrush tbg = new SolidBrush(tileHover ? Color.FromArgb(0xF5, 0xF7, 0xFB) : TileBg))
                    g.FillRectangle(tbg, tr);
                using (Pen tbp = new Pen(tileHover ? AmberGold : TileBorder, tileHover ? Math.Max(1.5f, 2f * _zoom) : 1f))
                    g.DrawRectangle(tbp, tr.X, tr.Y, tr.Width, tr.Height);

                Bitmap iconBmp = _icons != null ? _icons.GetItemIcon(itemId) : null;
                if (iconBmp != null)
                {
                    float pad = 3f * _zoom;
                    DrawBitmapFit(g, iconBmp, new RectangleF(tr.X + pad, tr.Y + pad, tr.Width - pad * 2f, tr.Height - pad * 2f));
                }

                if (!string.IsNullOrEmpty(dlcTag))
                {
                    Color dc = DlcBadgeColor(dlcTag);
                    float ds = 13f * _zoom;
                    PointF[] tri = new PointF[]
                    {
                        new PointF(tr.Right - ds, tr.Y),
                        new PointF(tr.Right, tr.Y),
                        new PointF(tr.Right, tr.Y + ds)
                    };
                    using (SolidBrush db = new SolidBrush(dc))
                        g.FillPolygon(db, tri);
                    using (Pen dp = new Pen(Color.FromArgb(145, 0x3A, 0x2E, 0x0A), 1f))
                        g.DrawLine(dp, tr.Right - ds, tr.Y, tr.Right, tr.Y + ds);
                }
            }

            if (totalItems > MAX_TILES)
            {
                RectangleF mr = new RectangleF(sr.Right - 34f * _zoom, sr.Y + headH + 2f * _zoom, 30f * _zoom, 14f * _zoom);
                Font fMore = GetPxFont("more", 10f * _zoom, FontStyle.Bold);
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(0x4E, 0x56, 0x69)))
                    g.DrawString("+" + (totalItems - MAX_TILES), fMore, mb, mr, _sfCenter);
            }

            // 底部研究点数进度条
            int cr = Math.Max(1, Math.Min(4, nl.OrderedCosts.Count));
            float barsH = (BARS_PAD * 2f + cr * BAR_H + Math.Max(0, cr - 1) * BAR_GAP) * _zoom;
            RectangleF stripR = new RectangleF(sr.X, sr.Bottom - barsH, sr.Width, barsH);
            using (SolidBrush sb = new SolidBrush(CardBarBg))
                g.FillRectangle(sb, stripR);

            float bx = sr.X + 7f * _zoom;
            float iconW = 15f * _zoom;
            float bw = Math.Max(20f, sr.Width - 14f * _zoom - iconW - 5f * _zoom);
            float bh = BAR_H * _zoom;
            Font fBar = GetPxFont("bar", 11.5f * _zoom, FontStyle.Bold);

            for (int i = 0; i < nl.OrderedCosts.Count && i < 4; i++)
            {
                string rtKey = nl.OrderedCosts[i].Key;
                float costVal = nl.OrderedCosts[i].Value;
                float progVal;
                n.Progress.TryGetValue(rtKey, out progVal);
                if (n.Complete) progVal = costVal;
                float by = stripR.Y + BARS_PAD * _zoom + i * (BAR_H + BAR_GAP) * _zoom;
                RectangleF barR = new RectangleF(bx, by, bw, bh);

                Color rtCol = ResolveCostColor(rtKey);
                using (SolidBrush trk = new SolidBrush(BarTrack))
                    g.FillRectangle(trk, barR);

                float frac = costVal > 0.01f ? Math.Max(0f, Math.Min(1f, progVal / costVal)) : 0f;
                if (frac > 0.001f)
                {
                    using (SolidBrush fb = new SolidBrush(rtCol))
                        g.FillRectangle(fb, barR.X, barR.Y, barR.Width * frac, barR.Height);
                }
                else
                {
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(148, rtCol.R, rtCol.G, rtCol.B)))
                        g.FillRectangle(tb, barR);
                }

                string valTxt = string.Format(CultureInfo.InvariantCulture, "{0:0}/{1:0}", progVal, costVal);
                if (_zoom >= 0.42f)
                {
                    using (SolidBrush shTxt = new SolidBrush(Color.FromArgb(185, 0, 0, 0)))
                        g.DrawString(valTxt, fBar, shTxt, new RectangleF(barR.X + 0.9f, barR.Y + 0.9f, barR.Width, barR.Height), _sfCenter);
                    g.DrawString(valTxt, fBar, Brushes.White, barR, _sfCenter);
                }

                RectangleF ir = new RectangleF(barR.Right + 5f * _zoom, by + 0.5f * _zoom, bh - 1f * _zoom, bh - 1f * _zoom);
                Bitmap rtBmp = _icons != null ? _icons.GetResearchTypeIcon(rtKey) : null;
                if (rtBmp != null) DrawBitmapFit(g, rtBmp, ir);
            }

            Color bCol = n.Active ? Mint : (inPlan ? AmberGold : (isSel || isHover ? Color.White : BorderDefault));
            float bW = (inPlan || isSel || isHover || n.Active) ? Math.Max(2f, 2.8f * _zoom) : Math.Max(1f, 1.3f * _zoom);
            using (Pen bp = new Pen(bCol, bW))
                g.DrawRectangle(bp, sr.X, sr.Y, sr.Width, sr.Height);
        }

        static void DrawBitmapFit(Graphics g, Bitmap bmp, RectangleF dst)
        {
            if (bmp == null || dst.Width < 2f || dst.Height < 2f) return;
            float sx = dst.Width / Math.Max(1, bmp.Width);
            float sy = dst.Height / Math.Max(1, bmp.Height);
            float s = Math.Min(sx, sy);
            float w = bmp.Width * s;
            float h = bmp.Height * s;
            g.DrawImage(bmp, dst.X + (dst.Width - w) * 0.5f, dst.Y + (dst.Height - h) * 0.5f, w, h);
        }

        static Color DlcBadgeColor(string dlcTag)
        {
            if (dlcTag.IndexOf("EXPANSION1", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0xF2, 0xC9, 0x4C);
            if (dlcTag.IndexOf("DLC2", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x6F, 0xD3, 0xF7);
            if (dlcTag.IndexOf("DLC3", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x48, 0xD6, 0xB4);
            if (dlcTag.IndexOf("DLC4", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x9B, 0xD4, 0x5A);
            if (dlcTag.IndexOf("DLC5", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x4A, 0xA8, 0xF5);
            return Color.FromArgb(0xF2, 0xC9, 0x4C);
        }

        Color ResolveCostColor(string key)
        {
            if (_graph != null && !string.IsNullOrEmpty(key))
            {
                TechResearchTypeInfo rt;
                if (_graph.ResearchTypesById.TryGetValue(key, out rt) && rt != null)
                    return Color.FromArgb(255, (rt.ColorRgb >> 16) & 0xFF, (rt.ColorRgb >> 8) & 0xFF, rt.ColorRgb & 0xFF);
            }
            if (string.IsNullOrEmpty(key)) return Color.FromArgb(0x98, 0xAA, 0xE9);
            if (key.IndexOf("basic", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x98, 0xAA, 0xE9);
            if (key.IndexOf("advanced", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("research", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(0x99, 0x62, 0x91);
            if (key.IndexOf("nuclear", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(0xE7, 0xD2, 0x11);
            return Color.FromArgb(0xF0, 0x8D, 0x2C);
        }

        void DrawHoverTooltip(Graphics g)
        {
            if (string.IsNullOrEmpty(_hoverId)) return;
            NodeLayout nl;
            if (!_layoutById.TryGetValue(_hoverId, out nl) || nl == null) return;
            TechNodeInfo n = nl.Node;

            float dpi = Math.Max(1f, g.DpiX / 96f);
            Font fHead = GetPxFont("tipH", 14.0f * dpi, FontStyle.Bold);
            Font fBody = GetPxFont("tipB", 12.5f * dpi, FontStyle.Regular);
            float padX = 11f * dpi;
            float padY = 9f * dpi;
            float lineGap = 4f * dpi;
            int maxTextW = (int)Math.Round(410f * dpi);

            List<string> lines = new List<string>();
            if (_hoverItemIdx >= 0 && _hoverItemIdx < n.UnlockedItemList.Count)
            {
                TechUnlockedItem ui = n.UnlockedItemList[_hoverItemIdx];
                lines.Add(ui.DisplayName() + (string.IsNullOrEmpty(ui.DlcTag) ? "" : ("  [" + ShortDlcLabel(ui.DlcTag) + "]")));
                lines.Add(TrainerL10n.T("所属科技：", "Tech: ") + n.DisplayName());
            }
            else
            {
                lines.Add(n.DisplayName() + " (" + n.Id + ")");
            }
            if (n.RequiredIds.Count > 0)
            {
                List<string> rn = new List<string>();
                for (int i = 0; i < n.RequiredIds.Count; i++)
                    rn.Add(TechBilingualCatalog.TechName(n.RequiredIds[i], n.RequiredIds[i]));
                if (n.RequiredIds.Count >= 2)
                {
                    lines.Add(TrainerL10n.F(
                        "前置（全部需要，共 {0} 项）：{1}",
                        "Prerequisites (ALL {0} required): {1}",
                        n.RequiredIds.Count, string.Join(" + ", rn.ToArray())));
                }
                else
                {
                    lines.Add(TrainerL10n.T("前置：", "Prerequisite: ") + rn[0]);
                }
            }
            if (n.UnlockedItems.Count > 0)
                lines.Add(TrainerL10n.T("解锁：", "Unlocks: ") + string.Join(" · ", n.UnlockedItems.ToArray()));
            if (nl.OrderedCosts.Count > 0)
            {
                List<string> cs = new List<string>();
                for (int i = 0; i < nl.OrderedCosts.Count; i++)
                    cs.Add(ShortCostName(nl.OrderedCosts[i].Key) + " " + nl.OrderedCosts[i].Value.ToString("0", CultureInfo.InvariantCulture));
                lines.Add(TrainerL10n.T("点数：", "Costs: ") + string.Join(" · ", cs.ToArray()));
            }
            lines.Add(TrainerL10n.T("左键加入/移除路线 · 右键菜单", "Left-click toggle · Right-click menu"));

            List<float> heights = new List<float>(lines.Count);
            float maxMeasuredW = 200f * dpi;
            float totalH = padY * 2f;
            using (StringFormat wrapFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near })
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    Font f = i == 0 ? fHead : fBody;
                    SizeF sz = g.MeasureString(lines[i], f, maxTextW, wrapFmt);
                    float w = Math.Min(maxTextW, (float)Math.Ceiling(sz.Width) + 4f);
                    float h = (float)Math.Ceiling(sz.Height);
                    if (w > maxMeasuredW) maxMeasuredW = w;
                    heights.Add(h);
                    totalH += h + (i < lines.Count - 1 ? lineGap : 0f);
                }

                float tw = maxMeasuredW + padX * 2f;
                float th = totalH;
                float tx = Math.Min(ClientSize.Width - tw - 12f, Math.Max(12f, _curMouse.X + 18f));
                float ty = Math.Min(ClientSize.Height - th - 12f, Math.Max(12f, _curMouse.Y + 20f));
                RectangleF tr = new RectangleF(tx, ty, tw, th);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 0x1A, 0x1E, 0x28)))
                    g.FillRectangle(bg, tr);
                using (Pen bp = new Pen(AmberGold, 1.5f))
                    g.DrawRectangle(bp, tr.X, tr.Y, tr.Width, tr.Height);

                float cy = ty + padY;
                using (SolidBrush brHead = new SolidBrush(AmberGold))
                using (SolidBrush brBody = new SolidBrush(Color.FromArgb(0xE6, 0xEB, 0xF4)))
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        RectangleF lr = new RectangleF(tx + padX, cy, maxMeasuredW, heights[i] + 2f);
                        g.DrawString(lines[i], i == 0 ? fHead : fBody, i == 0 ? brHead : brBody, lr, wrapFmt);
                        cy += heights[i] + lineGap;
                    }
                }
            }
        }

        static string ShortDlcLabel(string tag)
        {
            if (tag.IndexOf("EXPANSION1", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("眼冒金星", "Spaced Out!");
            if (tag.IndexOf("DLC2", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("寒霜行星", "Frosty");
            if (tag.IndexOf("DLC3", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("仿生增幅", "Bionic");
            if (tag.IndexOf("DLC4", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("史前行星", "Prehistoric");
            if (tag.IndexOf("DLC5", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("海洋行星", "Aquatic");
            return tag;
        }

        static string ShortCostName(string k)
        {
            if (k.IndexOf("basic", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("基础", "Novice");
            if (k.IndexOf("advanced", StringComparison.OrdinalIgnoreCase) >= 0 || k.IndexOf("research", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("高级", "Adv");
            if (k.IndexOf("nuclear", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("应用", "Applied");
            if (k.IndexOf("orbital", StringComparison.OrdinalIgnoreCase) >= 0 || k.IndexOf("space", StringComparison.OrdinalIgnoreCase) >= 0) return TrainerL10n.T("数据", "Data");
            return k;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (KeyValuePair<string, Font> kv in _pxFontCache)
                {
                    try { if (kv.Value != null) kv.Value.Dispose(); } catch { }
                }
                _pxFontCache.Clear();
                try { _sfLeft.Dispose(); } catch { }
                try { _sfLeftWrap.Dispose(); } catch { }
                try { _sfCenter.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
