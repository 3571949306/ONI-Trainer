using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer
{
    internal static class OverlayWin32
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int SW_SHOWNOACTIVATE = 4;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        public const uint GW_HWNDPREV = 3;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax,
            IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_BORDER_COLOR = 34;
        const int DWMWA_CAPTION_COLOR = 35;
        const int DWMWA_TEXT_COLOR = 36;
        const int DWMWCP_ROUND = 2;

        static Icon s_cachedAppIcon;
        static bool s_iconLoaded;

        public static Icon GetAppIcon()
        {
            if (s_iconLoaded) return s_cachedAppIcon;
            s_iconLoaded = true;
            try { s_cachedAppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { s_cachedAppIcon = null; }
            return s_cachedAppIcon;
        }

        public static void ApplyDarkWindowChrome(Form f)
        {
            if (f == null || f.IsDisposed) return;
            try
            {
                if (f.FormBorderStyle != FormBorderStyle.None)
                {
                    Icon ico = GetAppIcon();
                    if (ico != null && f.Icon != ico) f.Icon = ico;
                }
            }
            catch { }

            EventHandler apply = delegate
            {
                if (f.IsDisposed || !f.IsHandleCreated) return;
                try
                {
                    int one = 1;
                    if (DwmSetWindowAttribute(f.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref one, 4) != 0)
                        DwmSetWindowAttribute(f.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref one, 4);
                    if (f.FormBorderStyle == FormBorderStyle.None)
                    {
                        int round = DWMWCP_ROUND;
                        DwmSetWindowAttribute(f.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
                    }
                    else
                    {
                        // COLORREF = 0x00BBGGRR -> Caption #161A22, Text #F2F5F8, Border #343C4A
                        int cap = 0x00221A16;
                        int txt = 0x00F8F5F2;
                        int brd = 0x004A3C34;
                        DwmSetWindowAttribute(f.Handle, DWMWA_CAPTION_COLOR, ref cap, 4);
                        DwmSetWindowAttribute(f.Handle, DWMWA_TEXT_COLOR, ref txt, 4);
                        DwmSetWindowAttribute(f.Handle, DWMWA_BORDER_COLOR, ref brd, 4);
                    }
                }
                catch { }
            };

            if (f.IsHandleCreated) apply(f, EventArgs.Empty);
            f.HandleCreated += apply;
        }

        public static void AttachWindowDrag(Form f, Control handle)
        {
            if (f == null || handle == null) return;
            handle.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || f.IsDisposed || !f.IsHandleCreated) return;
                try
                {
                    ReleaseCapture();
                    SendMessage(f.Handle, 0x00A1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN + HTCAPTION
                }
                catch { }
            };
        }

        public static IntPtr FindGameWindow(int pid)
        {
            if (pid <= 0) return IntPtr.Zero;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    IntPtr h = p.MainWindowHandle;
                    if (h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h))
                    {
                        RECT r;
                        if (GetWindowRect(h, out r) && (r.Right - r.Left) > 200 && (r.Bottom - r.Top) > 150)
                            return h;
                    }
                }
            }
            catch { }

            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
                    uint wp;
                    GetWindowThreadProcessId(hWnd, out wp);
                    if ((int)wp != pid) return true;
                    RECT r;
                    if (!GetWindowRect(hWnd, out r)) return true;
                    long w = Math.Max(0, r.Right - r.Left);
                    long h = Math.Max(0, r.Bottom - r.Top);
                    long area = w * h;
                    if (w > 200 && h > 150 && area > bestArea)
                    {
                        bestArea = area;
                        best = hWnd;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return best;
        }

        public static bool TryGetGameWindowRect(int pid, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            IntPtr hwnd = FindGameWindow(pid);
            if (hwnd == IntPtr.Zero) return false;
            RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return false;
            rect = new Rectangle(r.Left, r.Top, w, h);
            return true;
        }

        public static int GetForegroundProcessId()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return 0;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                return (int)pid;
            }
            catch { return 0; }
        }

        public static bool IsWindowBehind(IntPtr overlayHwnd, IntPtr targetHwnd)
        {
            if (overlayHwnd == IntPtr.Zero || targetHwnd == IntPtr.Zero || overlayHwnd == targetHwnd)
                return false;
            IntPtr cur = overlayHwnd;
            for (int i = 0; i < 64; i++)
            {
                cur = GetWindow(cur, GW_HWNDPREV);
                if (cur == IntPtr.Zero) break;
                if (cur == targetHwnd) return true;
            }
            return false;
        }

        public static void ForceTopMostNoActivate(IntPtr hwnd, IntPtr gameHwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                bool needTop = (ex & WS_EX_TOPMOST) == 0;
                bool behindGame = gameHwnd != IntPtr.Zero && IsWindowBehind(hwnd, gameHwnd);
                if (!needTop && !behindGame) return;

                const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
                if (gameHwnd != IntPtr.Zero && IsWindowBehind(hwnd, gameHwnd))
                {
                    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
                }
            }
            catch { }
        }

        public static void ShowNoActivateTopMost(Form f)
        {
            if (f == null || f.IsDisposed) return;
            try
            {
                if (!f.IsHandleCreated)
                {
                    IntPtr ensure = f.Handle;
                    if (ensure == IntPtr.Zero) return;
                }
                if (!f.Visible)
                {
                    ShowWindow(f.Handle, SW_SHOWNOACTIVATE);
                    f.Visible = true;
                }
                SetWindowPos(f.Handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            }
            catch { }
        }

        public static void SetClickThrough(Form f, bool enabled)
        {
            if (f == null || f.IsDisposed || !f.IsHandleCreated) return;
            try
            {
                int ex = GetWindowLong(f.Handle, GWL_EXSTYLE);
                ex |= WS_EX_LAYERED;
                if (enabled) ex |= WS_EX_TRANSPARENT;
                else ex &= ~WS_EX_TRANSPARENT;
                SetWindowLong(f.Handle, GWL_EXSTYLE, ex);
                SetWindowPos(f.Handle, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            catch { }
        }

        public static void ApplyRoundedRegion(Form f, int radius)
        {
            if (f == null || f.IsDisposed || f.Width <= 2 || f.Height <= 2) return;
            try
            {
                Rectangle r = new Rectangle(0, 0, f.Width, f.Height);
                Region next;
                using (GraphicsPath path = UiPaint.Round(r, radius))
                    next = new Region(path);
                Region prev = f.Region;
                f.Region = next;
                if (prev != null) prev.Dispose();
            }
            catch { }
        }

        public static void ReturnFocusToGame(int pid)
        {
            try
            {
                IntPtr hwnd = FindGameWindow(pid);
                if (hwnd != IntPtr.Zero)
                    SetForegroundWindow(hwnd);
            }
            catch { }
        }

        public static Point ClampAndSnap(Rectangle bounds, int snapPx, int pid)
        {
            Rectangle wa;
            try { wa = Screen.FromRectangle(bounds).WorkingArea; }
            catch { wa = Screen.PrimaryScreen.WorkingArea; }

            int x = Math.Max(wa.Left, Math.Min(bounds.X, Math.Max(wa.Left, wa.Right - bounds.Width)));
            int y = Math.Max(wa.Top, Math.Min(bounds.Y, Math.Max(wa.Top, wa.Bottom - bounds.Height)));

            Rectangle target = wa;
            Rectangle gameRect;
            if (TryGetGameWindowRect(pid, out gameRect) && gameRect.IntersectsWith(wa))
                target = gameRect;

            if (snapPx > 0)
            {
                if (Math.Abs(x - target.Left) <= snapPx) x = target.Left;
                else if (Math.Abs((x + bounds.Width) - target.Right) <= snapPx) x = target.Right - bounds.Width;

                if (Math.Abs(y - target.Top) <= snapPx) y = target.Top;
                else if (Math.Abs((y + bounds.Height) - target.Bottom) <= snapPx) y = target.Bottom - bounds.Height;
            }
            return new Point(x, y);
        }
    }

    internal sealed class OverlayTopMostGuard : IDisposable
    {
        readonly Form _form;
        readonly Func<int> _getGamePid;
        readonly int _ownPid;
        readonly Timer _timer;
        OverlayWin32.WinEventDelegate _hookProc;
        IntPtr _hook;
        bool _enabled;
        bool _hiddenByOutsideGame;
        bool _disposed;

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                if (value) EnsureTopMostNow();
            }
        }

        public Func<bool> HideOutsideGame { get; set; }

        public OverlayTopMostGuard(Form form, Func<int> getGamePid, bool enabledInitially = true)
        {
            _form = form;
            _getGamePid = getGamePid ?? (() => 0);
            _ownPid = Process.GetCurrentProcess().Id;
            _enabled = enabledInitially;

            _timer = new Timer { Interval = 350 };
            _timer.Tick += (s, e) => CheckState();

            if (_form != null)
            {
                _form.HandleCreated += OnFormHandleCreated;
                _form.HandleDestroyed += OnFormHandleDestroyed;
                if (_form.IsHandleCreated) AttachHook();
            }
            _timer.Start();
        }

        void OnFormHandleCreated(object sender, EventArgs e)
        {
            AttachHook();
            EnsureTopMostNow();
        }

        void OnFormHandleDestroyed(object sender, EventArgs e)
        {
            DetachHook();
        }

        void AttachHook()
        {
            if (_disposed || _hook != IntPtr.Zero) return;
            try
            {
                _hookProc = OnWinEvent;
                _hook = OverlayWin32.SetWinEventHook(
                    OverlayWin32.EVENT_SYSTEM_FOREGROUND,
                    OverlayWin32.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _hookProc,
                    0,
                    0,
                    OverlayWin32.WINEVENT_OUTOFCONTEXT | OverlayWin32.WINEVENT_SKIPOWNPROCESS);
            }
            catch { }
        }

        void DetachHook()
        {
            IntPtr h = _hook;
            _hook = IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                try { OverlayWin32.UnhookWinEvent(h); } catch { }
            }
            _hookProc = null;
        }

        void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_disposed) return;
            CheckState();
        }

        IntPtr ResolveGameWindow(int gamePid)
        {
            if (gamePid <= 0) return IntPtr.Zero;
            if (OverlayWin32.GetForegroundProcessId() == gamePid)
            {
                IntPtr fg = OverlayWin32.GetForegroundWindow();
                if (fg != IntPtr.Zero) return fg;
            }
            return OverlayWin32.FindGameWindow(gamePid);
        }

        public void EnsureTopMostNow()
        {
            if (_disposed || !_enabled || _form == null || _form.IsDisposed || !_form.IsHandleCreated || !_form.Visible)
                return;
            int pid = _getGamePid();
            IntPtr gameHwnd = ResolveGameWindow(pid);
            OverlayWin32.ForceTopMostNoActivate(_form.Handle, gameHwnd);
        }

        void CheckState()
        {
            if (_disposed || _form == null || _form.IsDisposed || !_form.IsHandleCreated) return;
            try
            {
                int gamePid = _getGamePid();
                Func<bool> hideFn = HideOutsideGame;
                if (hideFn != null && hideFn() && gamePid > 0)
                {
                    int fgPid = OverlayWin32.GetForegroundProcessId();
                    bool inGameOrSelf = (fgPid == gamePid || fgPid == _ownPid);
                    if (!inGameOrSelf && _form.Visible)
                    {
                        _hiddenByOutsideGame = true;
                        _form.Hide();
                        return;
                    }
                    if (inGameOrSelf && _hiddenByOutsideGame && !_form.Visible)
                    {
                        _hiddenByOutsideGame = false;
                        OverlayWin32.ShowNoActivateTopMost(_form);
                    }
                }
                else if (_hiddenByOutsideGame)
                {
                    _hiddenByOutsideGame = false;
                }

                if (_enabled && _form.Visible)
                {
                    IntPtr gameHwnd = ResolveGameWindow(gamePid);
                    OverlayWin32.ForceTopMostNoActivate(_form.Handle, gameHwnd);
                }
            }
            catch { }
        }

        public void NotifyUserHidden()
        {
            _hiddenByOutsideGame = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _timer.Stop(); _timer.Dispose(); } catch { }
            if (_form != null)
            {
                try { _form.HandleCreated -= OnFormHandleCreated; } catch { }
                try { _form.HandleDestroyed -= OnFormHandleDestroyed; } catch { }
            }
            DetachHook();
        }
    }

    internal static class OverlayNoActivateDrag
    {
        public static void Attach(Form form, Control handle, Func<bool> isClickThrough, Action onDragEnd = null)
        {
            if (form == null || handle == null) return;
            bool dragging = false;
            Point startCursor = Point.Empty;
            Point startLoc = Point.Empty;

            handle.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (isClickThrough != null && isClickThrough()) return;
                dragging = true;
                startCursor = Cursor.Position;
                startLoc = form.Location;
                handle.Capture = true;
            };
            handle.MouseMove += (s, e) =>
            {
                if (!dragging) return;
                Point cur = Cursor.Position;
                form.Location = new Point(startLoc.X + (cur.X - startCursor.X), startLoc.Y + (cur.Y - startCursor.Y));
            };
            handle.MouseUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false;
                handle.Capture = false;
                if (onDragEnd != null) onDragEnd();
            };
        }
    }

    // 自绘无焦点按钮：ControlStyles.Selectable = false 保证点击绝不抢占游戏焦点
    internal sealed class OverlayChipButton : Control
    {
        bool _hover;
        bool _down;
        bool _active;
        bool _accent;
        int _radius = 5;

        public Color IdleBackColor { get; set; }
        public Color HoverBackColor { get; set; }
        public Color ActiveBackColor { get; set; }
        public Color ActiveForeColor { get; set; }
        public Color BorderColor { get; set; }
        public Color ActiveBorderColor { get; set; }

        public bool Active
        {
            get { return _active; }
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        public bool Accent
        {
            get { return _accent; }
            set { if (_accent != value) { _accent = value; Invalidate(); } }
        }

        public int CornerRadius
        {
            get { return _radius; }
            set { _radius = Math.Max(2, value); Invalidate(); }
        }

        public OverlayChipButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Cursor = Cursors.Hand;

            IdleBackColor = Color.FromArgb(255, 0x25, 0x2B, 0x36);
            HoverBackColor = Color.FromArgb(255, 0x33, 0x3C, 0x4C);
            ActiveBackColor = Color.FromArgb(255, 0x17, 0x3B, 0x33);
            ActiveForeColor = Color.FromArgb(255, 0x36, 0xD6, 0xA4);
            BorderColor = Color.FromArgb(255, 0x34, 0x3C, 0x4A);
            ActiveBorderColor = Color.FromArgb(255, 0x36, 0xD6, 0xA4);
            ForeColor = Color.FromArgb(255, 0xF2, 0xF5, 0xF8);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_down) { _down = false; Invalidate(); } base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(255, 0x11, 0x13, 0x18));

            Color fill = _active ? ActiveBackColor : IdleBackColor;
            if (_accent && !_active)
                fill = Color.FromArgb(255, 0x23, 0x52, 0x47);
            if (!Enabled)
                fill = UiPaint.Lighten(fill, -0.35);
            else if (_down)
                fill = UiPaint.Lighten(fill, -0.14);
            else if (_hover)
                fill = UiPaint.Lighten(fill, 0.14);

            Color border = _active ? ActiveBorderColor : (_accent ? ActiveBorderColor : BorderColor);
            Color fg = _active ? ActiveForeColor : ForeColor;
            if (!Enabled) fg = Color.FromArgb(255, 0x70, 0x7A, 0x8A);

            Rectangle r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = UiPaint.Round(r, _radius))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, path);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
            }

            Rectangle tr = new Rectangle(3, 0, Math.Max(1, Width - 6), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, tr, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
