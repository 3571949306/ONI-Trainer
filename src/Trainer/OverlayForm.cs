using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ONITrainer
{
    public sealed class OverlayForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4;
        const int BTN = 0x2A3140, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B;
        const int GWL_EXSTYLE = -20;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_TOPMOST = 0x00000008;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const uint MOD_ALT = 0x0001;
        const uint MOD_CONTROL = 0x0002;
        const uint MOD_NOREPEAT = 0x4000;
        const int HOTKEY_TOGGLE = 0x4F01;
        const int HOTKEY_CLICKTHROUGH = 0x4F02;
        const int WM_NCLBUTTONDOWN = 0x00A1;
        const int HTCAPTION = 2;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        readonly Func<bool> _isReady;
        readonly Func<string> _getStatus;
        readonly Action<int> _applySpeed;
        readonly Action _printPodNow;
        readonly Func<string> _getElement;
        readonly Action _cycleElement;
        readonly Action _survivalNow;
        readonly Action<string, string> _runCellTool;
        readonly Action _undoCell;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 8.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
        readonly System.Windows.Forms.Timer _refreshTimer;

        Label _lblStatus, _lblElement;
        Panel _detailPanel;
        Button _btnExpand, _btnClickThrough;
        int _collapsedHeight, _expandedHeight;
        bool _expanded;
        bool _clickThrough;
        bool _initialPositioned;
        volatile bool _closing;

        public OverlayForm(
            Func<bool> isReady,
            Func<string> getStatus,
            Action<int> applySpeed,
            Action printPodNow,
            Func<string> getElement,
            Action cycleElement,
            Action survivalNow = null,
            Action<string, string> runCellTool = null,
            Action undoCell = null)
        {
            _isReady = isReady ?? (() => false);
            _getStatus = getStatus ?? (() => "未连接");
            _applySpeed = applySpeed ?? delegate { };
            _printPodNow = printPodNow ?? delegate { };
            _getElement = getElement ?? (() => "未选择");
            _cycleElement = cycleElement ?? delegate { };
            _survivalNow = survivalNow ?? delegate { };
            _runCellTool = runCellTool ?? delegate { };
            _undoCell = undoCell ?? delegate { };

            Text = "ONI Trainer Overlay";
            ClientSize = new Size(344, 40);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = 0.94;
            BackColor = C(CARD);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUI();
            DpiHelper.ScaleLayout(this);
            _collapsedHeight = ClientSize.Height;
            _expandedHeight = _collapsedHeight + (int)Math.Round(108 * DpiHelper.GetDpiScale(this));
            _refreshTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _refreshTimer.Tick += (s, e) => RefreshState();
            _refreshTimer.Start();
            MoveToBottomRightInitial();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel header = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = C(CARD) };
            Panel stripe = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = C(ACC) };
            header.Controls.Add(stripe);
            _lblStatus = new Label
            {
                Text = "ONI  ·  等待游戏",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(10, 10),
                Size = new Size(184, 20),
                AutoEllipsis = true
            };
            _lblStatus.MouseDown += Header_MouseDown;
            header.Controls.Add(_lblStatus);

            _btnExpand = SmallButton("展开", 200, 6, 50, 28, false);
            _btnExpand.Click += (s, e) => ToggleExpanded();
            header.Controls.Add(_btnExpand);

            _btnClickThrough = SmallButton("穿透", 254, 6, 52, 28, false);
            _btnClickThrough.Click += (s, e) => ToggleClickThrough();
            header.Controls.Add(_btnClickThrough);

            Button btnHide = SmallButton("×", 310, 6, 28, 28, false);
            btnHide.Click += (s, e) => Hide();
            header.Controls.Add(btnHide);
            header.MouseDown += Header_MouseDown;

            _detailPanel = new Panel { Dock = DockStyle.Fill, BackColor = C(BG), Visible = false };
            int[] speeds = { 1, 3, 5, 10 };
            int x = 8;
            for (int i = 0; i < speeds.Length; i++)
            {
                int v = speeds[i];
                Button b = SmallButton(v + "x", x, 8, 42, 28, v == 1);
                b.Click += (s, e) => _applySpeed(v);
                _detailPanel.Controls.Add(b);
                x += 45;
            }
            Button btnPrint = SmallButton("打印舱", 190, 8, 68, 28, true);
            btnPrint.Click += (s, e) => _printPodNow();
            _detailPanel.Controls.Add(btnPrint);

            Button btnFull = SmallButton("补满全员", 262, 8, 74, 28, false);
            btnFull.Click += (s, e) => _survivalNow();
            _detailPanel.Controls.Add(btnFull);

            // Row 2: cursor cell tools (solve alt-tab mouse drift pain point)
            _lblElement = new Label
            {
                Text = "F8:未选",
                ForeColor = C(ACC),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _fontBold,
                Cursor = Cursors.Hand,
                Location = new Point(8, 42),
                Size = new Size(88, 28),
                AutoEllipsis = true
            };
            _lblElement.Click += (s, e) => _cycleElement();
            _detailPanel.Controls.Add(_lblElement);

            Button btnHeat = SmallButton("+20℃", 100, 42, 48, 28, false);
            btnHeat.Click += (s, e) => _runCellTool("CELLTEMP 20", "目标格升温 +20℃");
            _detailPanel.Controls.Add(btnHeat);

            Button btnCool = SmallButton("-20℃", 151, 42, 48, 28, false);
            btnCool.Click += (s, e) => _runCellTool("CELLTEMP -20", "目标格降温 -20℃");
            _detailPanel.Controls.Add(btnCool);

            Button btnVac = SmallButton("真空", 202, 42, 44, 28, false);
            btnVac.Click += (s, e) => _runCellTool("CELLVAC 0", "单格抽真空");
            _detailPanel.Controls.Add(btnVac);

            Button btnPipe = SmallButton("清管", 249, 42, 42, 28, false);
            btnPipe.Click += (s, e) => _runCellTool("CONDUITVAC mixed", "清理杂液/杂气管道");
            _detailPanel.Controls.Add(btnPipe);

            Button btnUndo = SmallButton("撤销", 294, 42, 42, 28, false);
            btnUndo.Click += (s, e) => _undoCell();
            _detailPanel.Controls.Add(btnUndo);

            _detailPanel.Controls.Add(new Label
            {
                Text = "点击左侧元素切换F8预设  ·  Alt+~ 显隐  ·  Ctrl+Alt+~ 穿透",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8F),
                Location = new Point(8, 78),
                Size = new Size(328, 20),
                AutoEllipsis = true
            });

            Controls.Add(_detailPanel);
            Controls.Add(header);
        }

        Button SmallButton(string text, int x, int y, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                BackColor = accent ? C(ACC) : C(BTN),
                ForeColor = accent ? C(0x0E231C) : C(TXT)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(ACC) : C(BTN);
            return b;
        }

        void Header_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _clickThrough) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
        }

        public void ToggleExpanded()
        {
            _expanded = !_expanded;
            _detailPanel.Visible = _expanded;
            _btnExpand.Text = _expanded ? "收起" : "展开";
            ClientSize = new Size(ClientSize.Width, _expanded ? _expandedHeight : _collapsedHeight);
            ClampToScreen();
        }

        void ToggleClickThrough()
        {
            SetClickThrough(!_clickThrough);
        }

        void SetClickThrough(bool enabled)
        {
            _clickThrough = enabled;
            if (IsHandleCreated)
            {
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                if (enabled) ex |= WS_EX_TRANSPARENT;
                else ex &= ~WS_EX_TRANSPARENT;
                SetWindowLong(Handle, GWL_EXSTYLE, ex);
            }
            if (_btnClickThrough != null)
            {
                _btnClickThrough.Text = enabled ? "已穿透" : "穿透";
                _btnClickThrough.ForeColor = enabled ? C(WARN) : C(TXT);
            }
        }

        void RefreshState()
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            try
            {
                bool ready = _isReady();
                string status = ready ? "已连接" : _getStatus();
                _lblStatus.Text = "ONI  ·  " + status;
                _lblStatus.ForeColor = ready ? C(ACC) : C(SUB);
                _lblElement.Text = "F8:" + _getElement();
            }
            catch { }
        }

        void MoveToBottomRightInitial()
        {
            if (_initialPositioned) return;
            _initialPositioned = true;
            try
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(Math.Max(wa.Left, wa.Right - Width - 16), Math.Max(wa.Top, wa.Bottom - Height - 16));
            }
            catch { }
        }

        void ClampToScreen()
        {
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                int x = Math.Max(wa.Left, Math.Min(Location.X, wa.Right - Width));
                int y = Math.Max(wa.Top, Math.Min(Location.Y, wa.Bottom - Height));
                Location = new Point(x, y);
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, HOTKEY_TOGGLE, MOD_ALT | MOD_NOREPEAT, 0xC0);
            RegisterHotKey(Handle, HOTKEY_CLICKTHROUGH, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0xC0);
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
            RefreshState();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try { UnregisterHotKey(Handle, HOTKEY_TOGGLE); } catch { }
            try { UnregisterHotKey(Handle, HOTKEY_CLICKTHROUGH); } catch { }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE)
                {
                    if (Visible) Hide();
                    else { Show(); ClampToScreen(); }
                    return;
                }
                if (id == HOTKEY_CLICKTHROUGH)
                {
                    SetClickThrough(!_clickThrough);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            base.OnFormClosing(e);
        }
    }
}
