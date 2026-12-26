using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-②：增强信息卡（5 Hz 无焦点高透明浮窗读取光标格元素/建筑/电网/库存/自动化/生物）
    internal sealed class BetterInfoCardsForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;
        const int PollPeriodMs = 200; // 5 Hz
        const int FailLimit = 6;

        static readonly int[] AlphaPresets = { 30, 45, 60, 75, 90 };

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly Func<int> _getGamePid;
        readonly System.Threading.Timer _timer;
        readonly System.Windows.Forms.Timer _fadeTimer;
        readonly OverlayTopMostGuard _topGuard;

        int _polling;
        int _failStreak;
        bool _closing;
        bool _clickThrough;
        int _idlePct = 60;
        int _leaveTicks;
        int _cornerRadius = 8;

        UiBadge _badgeCoord, _badgeState;
        OverlayChipButton _btnAlpha, _btnClickThrough, _btnClose;
        Label _lblElem, _lblEnv, _lblBuild, _lblRoom, _lblPower, _lblLogic, _lblStorage, _lblEntities, _lblStatus;
        ToolTip _rowTip;

        public event Action<string> FatalError;
        public event Action ClosedByUser;

        public BetterInfoCardsForm(Bridge bridge, Action<string> log, Func<int> getGamePid = null)
        {
            _bridge = bridge;
            _log = log;
            _getGamePid = getGamePid;

            Text = "增强信息卡 · 工坊功能";
            ClientSize = new Size(324, 302);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 8.5F);
            Opacity = _idlePct / 100.0;

            BuildUi();
            DpiHelper.ScaleLayout(this);
            _cornerRadius = Math.Max(6, (int)Math.Round(8 * DpiHelper.GetDpiScale(this)));
            PlaceTopLeft();
            OverlayWin32.ApplyRoundedRegion(this, _cornerRadius);

            _topGuard = new OverlayTopMostGuard(this, () => _getGamePid != null ? _getGamePid() : 0, true);
            _fadeTimer = new System.Windows.Forms.Timer { Interval = 60 };
            _fadeTimer.Tick += (s, e) => StepFade();
            _fadeTimer.Start();

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, PollPeriodMs, PollPeriodMs);
                if (_log != null) _log("[工坊] 增强信息卡已打开（5 Hz 无焦点透明浮窗）");
            }
        }

        public bool IsClosing { get { return _closing; } }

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

        void BuildUi()
        {
            Panel header = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(324, 26),
                BackColor = C(CARD),
                Cursor = Cursors.SizeAll
            };

            _badgeCoord = new UiBadge
            {
                Text = "坐标 (—, —)",
                ForeColor = C(ACC),
                BackColor = C(0x173B33),
                BorderColor = C(0x2A6B59),
                Font = new Font("Microsoft YaHei UI", 7.75F, FontStyle.Bold),
                Location = new Point(6, 3),
                Size = new Size(118, 20),
                Cursor = Cursors.SizeAll
            };
            header.Controls.Add(_badgeCoord);

            _badgeState = new UiBadge
            {
                Text = "等待游戏",
                ForeColor = C(SUB),
                BackColor = C(0x252B36),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 7.75F),
                Location = new Point(128, 3),
                Size = new Size(88, 20),
                Cursor = Cursors.SizeAll
            };
            header.Controls.Add(_badgeState);

            _btnAlpha = new OverlayChipButton
            {
                Text = "透60%",
                Location = new Point(220, 3),
                Size = new Size(38, 20),
                Font = new Font("Microsoft YaHei UI", 7.75F, FontStyle.Bold)
            };
            _btnAlpha.Click += (s, e) => CycleOpacity();
            header.Controls.Add(_btnAlpha);

            _btnClickThrough = new OverlayChipButton
            {
                Text = "穿",
                Location = new Point(261, 3),
                Size = new Size(32, 20),
                Font = new Font("Microsoft YaHei UI", 7.75F, FontStyle.Bold)
            };
            _btnClickThrough.Click += (s, e) => ToggleClickThrough();
            header.Controls.Add(_btnClickThrough);

            _btnClose = new OverlayChipButton
            {
                Text = "×",
                Location = new Point(296, 3),
                Size = new Size(22, 20),
                Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold)
            };
            _btnClose.Click += (s, e) => Close();
            header.Controls.Add(_btnClose);

            OverlayNoActivateDrag.Attach(this, header, () => _clickThrough, OnDragEnded);
            OverlayNoActivateDrag.Attach(this, _badgeCoord, () => _clickThrough, OnDragEnded);
            OverlayNoActivateDrag.Attach(this, _badgeState, () => _clickThrough, OnDragEnded);
            Controls.Add(header);

            Panel card = new Panel
            {
                Location = new Point(8, 32),
                Size = new Size(308, 244),
                BackColor = C(CARD)
            };

            _lblElem = InfoRow(card, 6, 22, "物质：等待鼠标/选中格子…", TXT, true);
            _lblEnv = InfoRow(card, 30, 22, "环境：菌落 — · 光照 — lx · 辐射 —", SUB, false);
            _lblBuild = InfoRow(card, 54, 22, "建筑：无", TXT, false);
            _lblRoom = InfoRow(card, 78, 22, "房间：—", SUB, false);
            _lblPower = InfoRow(card, 102, 22, "电网：—", SUB, false);
            _lblLogic = InfoRow(card, 126, 22, "自动化：—", ACC, false);
            _lblStorage = InfoRow(card, 150, 42, "库存：无", SUB, false);
            _lblEntities = InfoRow(card, 194, 42, "实体：无", SUB, false);
            Controls.Add(card);

            _lblStatus = new Label
            {
                Text = "5 Hz 光标格实时采样 · 滚轮调透明度 · 拖动顶栏移动",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 7.75F),
                Location = new Point(8, 280),
                Size = new Size(308, 18),
                AutoEllipsis = true
            };
            Controls.Add(_lblStatus);

            WireWheelRecursive(this);
            _rowTip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 400, ReshowDelay = 150, ShowAlways = true };
            FormClosing += OnFormClosing;
        }

        Label InfoRow(Panel parent, int y, int h, string text, int rgb, bool bold)
        {
            Label l = new Label
            {
                Text = text,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.25F, bold ? FontStyle.Bold : FontStyle.Regular),
                Location = new Point(8, y),
                Size = new Size(292, h),
                AutoEllipsis = true
            };
            parent.Controls.Add(l);
            return l;
        }

        void OnDragEnded()
        {
            int pid = _getGamePid != null ? _getGamePid() : 0;
            Location = OverlayWin32.ClampAndSnap(Bounds, 12, pid);
            if (_topGuard != null) _topGuard.EnsureTopMostNow();
        }

        void WireWheelRecursive(Control c)
        {
            if (c == null) return;
            c.MouseWheel += OnWheelOpacity;
            for (int i = 0; i < c.Controls.Count; i++)
                WireWheelRecursive(c.Controls[i]);
        }

        void OnWheelOpacity(object sender, MouseEventArgs e)
        {
            if (_clickThrough || e.Delta == 0) return;
            int step = e.Delta > 0 ? 5 : -5;
            _idlePct = Math.Max(25, Math.Min(92, _idlePct + step));
            if (_btnAlpha != null) _btnAlpha.Text = "透" + _idlePct + "%";
            Opacity = _idlePct / 100.0;
        }

        void CycleOpacity()
        {
            int next = AlphaPresets[0];
            for (int i = 0; i < AlphaPresets.Length; i++)
            {
                if (AlphaPresets[i] > _idlePct + 2)
                {
                    next = AlphaPresets[i];
                    break;
                }
            }
            _idlePct = next;
            if (_btnAlpha != null) _btnAlpha.Text = "透" + _idlePct + "%";
            Opacity = _idlePct / 100.0;
        }

        void ToggleClickThrough()
        {
            _clickThrough = !_clickThrough;
            OverlayWin32.SetClickThrough(this, _clickThrough);
            if (_btnClickThrough != null)
            {
                _btnClickThrough.Active = _clickThrough;
                _btnClickThrough.ActiveForeColor = C(WARN);
                _btnClickThrough.ActiveBorderColor = C(WARN);
            }
            if (_lblStatus != null)
                _lblStatus.Text = _clickThrough ? "已开启穿透（请在悬浮面板或第5页关闭）" : "5 Hz 光标格实时采样 · 滚轮调透明度 · 拖动顶栏移动";
        }

        void StepFade()
        {
            if (_closing || IsDisposed || !IsHandleCreated || !Visible) return;
            double idle = _idlePct / 100.0;
            double hover = Math.Max(idle, 0.88);
            bool hovering = false;
            if (!_clickThrough)
            {
                try { hovering = Bounds.Contains(Cursor.Position); } catch { }
            }
            double target;
            if (_clickThrough)
            {
                target = Math.Min(idle, 0.45);
            }
            else if (hovering)
            {
                _leaveTicks = 0;
                target = hover;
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

            double diff = target - Opacity;
            if (Math.Abs(diff) < 0.015)
            {
                if (Math.Abs(diff) > 0.001) Opacity = target;
                return;
            }
            double step = diff > 0 ? Math.Min(diff, 0.12) : Math.Max(diff, -0.05);
            Opacity = Math.Max(0.20, Math.Min(0.95, Opacity + step));
        }

        void PlaceTopLeft()
        {
            try
            {
                int pid = _getGamePid != null ? _getGamePid() : 0;
                Rectangle area;
                if (!OverlayWin32.TryGetGameWindowRect(pid, out area))
                    area = Screen.PrimaryScreen.WorkingArea;
                Location = OverlayWin32.ClampAndSnap(new Rectangle(area.Left + 16, area.Top + 42, Width, Height), 0, pid);
            }
            catch { }
        }

        void Poll(object state)
        {
            if (_closing || _bridge == null || IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                string err;
                string resp = _bridge.RunHelperCmd("INFOCARD", out err, 1500);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                InfoCardData data = OverlayData.ParseInfoCard(resp);
                if (data == null)
                {
                    string msg = string.IsNullOrEmpty(err) ? (resp ?? "无响应") : err;
                    if (msg.Contains("no-cell"))
                    {
                        Interlocked.Exchange(ref _failStreak, 0);
                        BeginInvoke((Action)(() =>
                        {
                            if (!_closing && !IsDisposed) _lblStatus.Text = "请将鼠标移入游戏地图或选中格子…";
                        }));
                        return;
                    }
                    if (msg.IndexOf("busy", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return;
                    }
                    int fails = Interlocked.Increment(ref _failStreak);
                    if (fails >= FailLimit)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_closing) return;
                            Action<string> h = FatalError;
                            if (h != null) h(msg);
                        }));
                    }
                    else
                    {
                        int curFails = fails;
                        BeginInvoke((Action)(() =>
                        {
                            if (!_closing && !IsDisposed)
                                _lblStatus.Text = "游戏连接繁忙或暂未响应，正在重试（" + curFails + "/" + FailLimit + "）…";
                        }));
                    }
                    return;
                }
                Interlocked.Exchange(ref _failStreak, 0);
                BeginInvoke((Action)(() => ApplyData(data)));
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        void ApplyData(InfoCardData d)
        {
            if (_closing || IsDisposed || d == null) return;
            _badgeCoord.Text = string.Format(CultureInfo.InvariantCulture, "({0}, {1}) · {2}", d.CellX, d.CellY, d.WorldName);
            _badgeState.Text = string.Format(CultureInfo.InvariantCulture, "{0} · {1:0.#}℃", d.StateLabel(), d.TempC);

            _lblElem.Text = string.Format(CultureInfo.InvariantCulture,
                "物质：{0}  ·  {1:0.###} kg  ·  {2:0.##} ℃", d.ElementName, d.MassKg, d.TempC);
            _lblEnv.Text = string.Format(CultureInfo.InvariantCulture,
                "环境：病菌 {0}{1}  ·  光照 {2} lx  ·  辐射 {3:0.#} Rads",
                d.GermName,
                d.GermCount > 0 ? (" ×" + d.GermCount) : "",
                d.Lux, d.Rads);

            if (string.IsNullOrEmpty(d.BuildingName))
            {
                _lblBuild.Text = "建筑：无";
                _lblBuild.ForeColor = C(SUB);
            }
            else
            {
                _lblBuild.Text = "建筑：" + d.BuildingName + (string.IsNullOrEmpty(d.BuildingOp) ? "" : (" [" + d.BuildingOp + "]"));
                _lblBuild.ForeColor = C(TXT);
            }

            if (string.IsNullOrEmpty(d.RoomName))
            {
                _lblRoom.Text = "房间：不在任何房间内";
                _lblRoom.ForeColor = C(SUB);
            }
            else
            {
                _lblRoom.Text = "房间：" + d.RoomName + (d.RoomCells > 0 ? ("（" + d.RoomCells + " 格）") : "");
                _lblRoom.ForeColor = C(TXT);
            }

            _lblPower.Text = string.IsNullOrEmpty(d.BuildingPower) ? "电网：无供电/发电信息" : ("电网：" + d.BuildingPower);
            _lblLogic.Text = string.IsNullOrEmpty(d.LogicInfo) ? "自动化：无逻辑线接入" : ("自动化：" + d.LogicInfo);
            _lblLogic.ForeColor = string.IsNullOrEmpty(d.LogicInfo) ? C(SUB) : C(ACC);

            // Helper 侧库存聚合上限为 6 项，达到上限时明确提示，避免「看起来只有 6 种」的误读
            if (d.StorageItems.Length == 0)
            {
                _lblStorage.Text = "库存：无";
            }
            else
            {
                _lblStorage.Text = "库存：" + string.Join("，", d.StorageItems) +
                    (d.StorageItems.Length >= 6 ? "（仅显示前 6 项）" : "");
            }
            _lblEntities.Text = d.Entities.Length == 0 ? "实体：无复制人/小动物/碎片" : ("实体：" + string.Join("；", d.Entities));

            if (_rowTip != null)
            {
                _rowTip.SetToolTip(_lblElem, _lblElem.Text);
                _rowTip.SetToolTip(_lblEnv, _lblEnv.Text);
                _rowTip.SetToolTip(_lblRoom, _lblRoom.Text);
                _rowTip.SetToolTip(_lblStorage, _lblStorage.Text);
                _rowTip.SetToolTip(_lblEntities, _lblEntities.Text);
            }

            if (!_clickThrough)
                _lblStatus.Text = "5 Hz 光标格实时采样 · 滚轮调透明度 · 拖动顶栏移动";
        }

        public void CloseForFeatureOff()
        {
            if (_closing) return;
            _closing = true;
            try { if (_timer != null) _timer.Dispose(); } catch { }
            try { if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer.Dispose(); } } catch { }
            try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
            if (!IsDisposed) { try { Close(); } catch { } }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            OverlayWin32.ApplyRoundedRegion(this, _cornerRadius);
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

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_closing)
            {
                _closing = true;
                try { if (_timer != null) _timer.Dispose(); } catch { }
                try { if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer.Dispose(); } } catch { }
                try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
                Action h = ClosedByUser;
                if (h != null) BeginInvoke(h);
            }
        }
    }
}
