using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ONITrainer.Ui
{
    // 统一视觉：圆角卡片 / 圆角按钮 / 开关 / 状态徽章
    internal static class UiPaint
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color Lighten(Color c, double amount)
        {
            int r = c.R, g = c.G, b = c.B;
            if (amount >= 0)
            {
                r = (int)(r + (255 - r) * amount);
                g = (int)(g + (255 - g) * amount);
                b = (int)(b + (255 - b) * amount);
            }
            else
            {
                double k = 1 + amount;
                r = (int)(r * k); g = (int)(g * k); b = (int)(b * k);
            }
            return Color.FromArgb(c.A, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, b)));
        }
    }

    // 圆角卡片（替代默认 GroupBox 边框）
    public class UiCard : GroupBox
    {
        Color _border = Color.FromArgb(0x34, 0x3C, 0x4A);
        int _radius = 8;

        public Color BorderColor
        {
            get { return _border; }
            set { _border = value; Invalidate(); }
        }

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public UiCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiPaint.Round(r, _radius))
            {
                using (SolidBrush b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (Pen p = new Pen(_border, 1f)) g.DrawPath(p, path);
            }

            if (!string.IsNullOrEmpty(Text))
            {
                // 标题矩形必须随 DPI 等比缩放：ScaleLayout 只放大控件 Bounds、不放大 Font，
                // 硬编码 20px 在 125%/150% 下会裁掉粗体标题的下半部分。
                // 同时加 NoClipping，保证任何 DPI 下文字都不被矩形裁切；
                // 不再额外加高矩形，避免压到卡片首行控件。
                float s = DpiHelper.GetDpiScale();
                int padX = (int)Math.Round(14 * s);
                int top = (int)Math.Round(6 * s);
                int h = (int)Math.Round(20 * s);
                Rectangle tr = new Rectangle(padX, top, Math.Max(10, Width - padX * 2), h);
                TextRenderer.DrawText(g, Text, Font, tr, ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoClipping);
            }
        }
    }

    // 圆角按钮（保留原有配色，自动 hover / pressed / disabled）
    public class UiButton : Button
    {
        bool _hover, _down;

        public UiButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            Color fill = BackColor;
            if (!Enabled) fill = UiPaint.Lighten(fill, -0.35);
            else if (_down) fill = UiPaint.Lighten(fill, -0.10);
            else if (_hover) fill = UiPaint.Lighten(fill, 0.10);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiPaint.Round(r, 6))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                Color border = FlatAppearance.BorderColor;
                if (border.A == 0) border = Color.FromArgb(0x34, 0x3C, 0x4A);
                using (Pen p = new Pen(Enabled ? border : UiPaint.Lighten(border, -0.3), 1f)) g.DrawPath(p, path);
            }

            Color text = Enabled ? ForeColor : Color.FromArgb(0x7D, 0x86, 0x94);
            TextRenderer.DrawText(g, Text, Font, r, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoClipping);

            if (Focused && ShowFocusCues)
            {
                float s = DpiHelper.GetDpiScale();
                Rectangle fr = new Rectangle((int)Math.Round(6 * s), (int)Math.Round(5 * s),
                    Width - (int)Math.Round(13 * s), Height - (int)Math.Round(11 * s));
                ControlPaint.DrawFocusRectangle(g, fr, text, fill);
            }
        }
    }

    // 开关式勾选（替代原生 CheckBox 方块）
    public class UiSwitch : CheckBox
    {
        Color _onColor = Color.FromArgb(0x36, 0xD6, 0xA4);
        Color _offColor = Color.FromArgb(0x3A, 0x43, 0x53);

        public Color OnColor
        {
            get { return _onColor; }
            set { _onColor = value; Invalidate(); }
        }

        public UiSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(44, 22);
            Text = "";
            Cursor = Cursors.Hand;
        }

        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.Transparent);

            float s = DpiHelper.GetDpiScale();
            int h = Math.Min(Height - 2, (int)Math.Round(20 * s));
            int w = Math.Min(Width - 2, (int)Math.Round(42 * s));
            Rectangle track = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);

            Color trackColor = Checked ? _onColor : _offColor;
            if (!Enabled) trackColor = UiPaint.Lighten(trackColor, -0.35);

            using (GraphicsPath path = UiPaint.Round(track, h / 2))
            using (SolidBrush b = new SolidBrush(trackColor))
                g.FillPath(b, path);

            int knob = h - (int)Math.Round(6 * s);
            int inset = (int)Math.Round(3 * s);
            int kx = Checked ? track.Right - knob - inset : track.Left + inset;
            Rectangle kr = new Rectangle(kx, track.Top + inset, knob, knob);
            using (SolidBrush b = new SolidBrush(Enabled ? Color.FromArgb(0xF7, 0xFA, 0xFC) : Color.FromArgb(0xA8, 0xB0, 0xBC)))
                g.FillEllipse(b, kr);
        }
    }

    // 状态徽章（可用 / 规划中 / 未连接）
    public class UiBadge : Label
    {
        Color _border = Color.FromArgb(0x34, 0x3C, 0x4A);

        public Color BorderColor
        {
            get { return _border; }
            set { _border = value; Invalidate(); }
        }

        public UiBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TextAlign = ContentAlignment.MiddleCenter;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiPaint.Round(r, 6))
            {
                using (SolidBrush b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (Pen p = new Pen(_border, 1f)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoClipping);
        }
    }

    // 圆角勾选（替代原生方块 CheckBox，保留文字排版）
    public class UiCheck : CheckBox
    {
        public UiCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            float s = DpiHelper.GetDpiScale();
            int box = (int)Math.Round(16 * s);
            Rectangle r = new Rectangle(1, (Height - box) / 2, box, box);
            Color fill = Checked ? Color.FromArgb(0x36, 0xD6, 0xA4) : Color.FromArgb(0x25, 0x2B, 0x36);
            Color border = Checked ? Color.FromArgb(0x59, 0xE5, 0xB8) : Color.FromArgb(0x45, 0x4F, 0x61);
            if (!Enabled) { fill = UiPaint.Lighten(fill, -0.45); border = UiPaint.Lighten(border, -0.4); }

            using (GraphicsPath path = UiPaint.Round(r, 4))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen p = new Pen(border, 1f)) g.DrawPath(p, path);
            }
            if (Checked)
            {
                using (Pen pen = new Pen(Enabled ? Color.FromArgb(0x0B, 0x22, 0x1B) : Color.FromArgb(0x4A, 0x55, 0x60), 2f * s))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new Point[]
                    {
                        new Point(r.Left + (int)Math.Round(4 * s), r.Top + (int)Math.Round(8 * s)),
                        new Point(r.Left + (int)Math.Round(7 * s), r.Top + (int)Math.Round(11 * s)),
                        new Point(r.Left + (int)Math.Round(12 * s), r.Top + (int)Math.Round(5 * s))
                    });
                }
            }

            Rectangle tr = new Rectangle(box + (int)Math.Round(9 * s), 0,
                Width - box - (int)Math.Round(10 * s), Height);
            Color text = Enabled ? ForeColor : Color.FromArgb(0x7D, 0x86, 0x94);
            TextRenderer.DrawText(g, Text, Font, tr, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoClipping);
        }
    }

    // 分档倍速滑块（1x~12x，支持拖动、点击、滚轮与方向键）
    public sealed class UiStepSlider : Control
    {
        public static readonly float[] DefaultStops = new float[]
        {
            1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f
        };

        public static readonly float[] DefaultPositions = new float[]
        {
            0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f
        };

        readonly float[] _stops = DefaultStops;
        readonly float[] _positions = DefaultPositions;
        readonly float _posMax = 11f;
        int _index = 0; // 1.0x
        int _lastCommittedIndex = -1;
        int _hoverIndex = -1;
        bool _dragging;
        bool _mouseOver;

        public bool IsDragging { get { return _dragging; } }

        public event Action<float> StepCommitted;
        public event Action<float> PreviewChanged;

        public UiStepSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Color.FromArgb(0x1B, 0x1F, 0x28);
            ForeColor = Color.FromArgb(0xF2, 0xF5, 0xF8);
            Font = new Font("Microsoft YaHei UI", 8.0F);
        }

        public int SelectedIndex
        {
            get { return _index; }
            set
            {
                int next = Math.Max(0, Math.Min(_stops.Length - 1, value));
                if (next == _index) return;
                _index = next;
                Invalidate();
            }
        }

        public float CurrentValue
        {
            get { return _stops[_index]; }
        }

        public static float NormalizeStop(float v)
        {
            int best = 0;
            float bestDiff = Math.Abs(DefaultStops[0] - v);
            for (int i = 1; i < DefaultStops.Length; i++)
            {
                float d = Math.Abs(DefaultStops[i] - v);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }
            return DefaultStops[best];
        }

        public static string FormatSpeed(float v)
        {
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        public void SetValueSilently(float v)
        {
            int idx = NearestStopIndex(v);
            _lastCommittedIndex = idx;
            if (idx != _index)
            {
                _index = idx;
                Invalidate();
            }
        }

        int NearestStopIndex(float v)
        {
            int best = 0;
            float bestDiff = Math.Abs(_stops[0] - v);
            for (int i = 1; i < _stops.Length; i++)
            {
                float d = Math.Abs(_stops[i] - v);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }
            return best;
        }

        void GetTrackMetrics(out float left, out float right, out float trackY, out float scale)
        {
            scale = DpiHelper.GetDpiScale();
            float pad = 16f * scale;
            left = pad;
            right = Math.Max(left + 40f * scale, Width - pad);
            trackY = Math.Max(14f * scale, Height * 0.36f);
        }

        float StopX(int i, float left, float right)
        {
            float frac = _positions[i] / _posMax;
            return left + (right - left) * frac;
        }

        int HitStop(int x)
        {
            float left, right, trackY, scale;
            GetTrackMetrics(out left, out right, out trackY, out scale);
            int best = 0;
            float bestDist = Math.Abs(x - StopX(0, left, right));
            for (int i = 1; i < _stops.Length; i++)
            {
                float d = Math.Abs(x - StopX(i, left, right));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            return best;
        }

        void RaisePreview()
        {
            Action<float> cb = PreviewChanged;
            if (cb != null) cb(_stops[_index]);
        }

        void CommitIndex(int idx)
        {
            int next = Math.Max(0, Math.Min(_stops.Length - 1, idx));
            _index = next;
            _lastCommittedIndex = next;
            Invalidate();
            Action<float> cb = StepCommitted;
            if (cb != null) cb(_stops[_index]);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            _dragging = true;
            Capture = true;
            int idx = HitStop(e.X);
            if (idx != _index)
            {
                _index = idx;
                Invalidate();
                RaisePreview();
            }
            CommitIndex(idx);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Enabled) return;
            int idx = HitStop(e.X);
            if (_dragging)
            {
                if (idx != _index)
                {
                    _index = idx;
                    Invalidate();
                    RaisePreview();
                    CommitIndex(idx);
                }
            }
            else if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            int idx = HitStop(e.X);
            if (Enabled && idx != _lastCommittedIndex) CommitIndex(idx);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _mouseOver = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mouseOver = false;
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled) return;
            if (e.Delta > 0 && _index < _stops.Length - 1) CommitIndex(_index + 1);
            else if (e.Delta < 0 && _index > 0) CommitIndex(_index - 1);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right ||
                keyData == Keys.Up || keyData == Keys.Down ||
                keyData == Keys.Home || keyData == Keys.End)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down)
            {
                if (_index > 0) CommitIndex(_index - 1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up)
            {
                if (_index < _stops.Length - 1) CommitIndex(_index + 1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home)
            {
                CommitIndex(0);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                CommitIndex(_stops.Length - 1);
                e.Handled = true;
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            float left, right, trackY, s;
            GetTrackMetrics(out left, out right, out trackY, out s);
            float railH = Math.Max(4f, 6f * s);
            float thumbX = StopX(_index, left, right);

            Color railCol = Color.FromArgb(0x25, 0x2B, 0x36);
            Color railBorder = Color.FromArgb(0x34, 0x3C, 0x4A);
            Color acc = Enabled ? Color.FromArgb(0x36, 0xD6, 0xA4) : Color.FromArgb(0x3A, 0x5A, 0x50);
            Color accBright = Color.FromArgb(0x59, 0xE5, 0xB8);

            Rectangle railRect = new Rectangle(
                (int)Math.Round(left),
                (int)Math.Round(trackY - railH * 0.5f),
                Math.Max(1, (int)Math.Round(right - left)),
                Math.Max(2, (int)Math.Round(railH)));
            using (GraphicsPath railPath = UiPaint.Round(railRect, Math.Max(2, (int)Math.Round(railH * 0.5f))))
            {
                using (SolidBrush br = new SolidBrush(railCol)) g.FillPath(br, railPath);
                using (Pen pr = new Pen(railBorder, 1f)) g.DrawPath(pr, railPath);
            }

            int fillW = (int)Math.Round(thumbX - left);
            if (fillW > 2)
            {
                Rectangle fillRect = new Rectangle(railRect.Left, railRect.Top, fillW, railRect.Height);
                using (GraphicsPath fillPath = UiPaint.Round(fillRect, Math.Max(2, (int)Math.Round(railH * 0.5f))))
                {
                    using (SolidBrush bf = new SolidBrush(acc)) g.FillPath(bf, fillPath);
                }
            }

            // Detent ticks & labels
            using (Font activeFont = new Font(Font.FontFamily, Font.Size, FontStyle.Bold))
            {
                for (int i = 0; i < _stops.Length; i++)
                {
                    float x = StopX(i, left, right);
                    float v = _stops[i];
                    bool isActive = (i == _index);
                    bool isHover = (!_dragging && _hoverIndex == i);
                    bool isMajor = (Math.Abs(v - 1f) < 0.01f || Math.Abs(v - 3f) < 0.01f || Math.Abs(v - 12f) < 0.01f);

                    float dotR = isMajor ? 2.6f * s : 1.7f * s;
                    Color dotCol = i <= _index ? Color.FromArgb(0x0B, 0x22, 0x1B) : Color.FromArgb(0x52, 0x5E, 0x72);
                    using (SolidBrush bd = new SolidBrush(dotCol))
                        g.FillEllipse(bd, x - dotR, trackY - dotR, dotR * 2f, dotR * 2f);

                    float tickTop = trackY + railH * 0.5f + 2f * s;
                    float tickH = isMajor ? 6f * s : 3.5f * s;
                    Color tickCol = isActive ? accBright : (isMajor ? Color.FromArgb(0x7E, 0x8C, 0xA0) : Color.FromArgb(0x45, 0x4F, 0x61));
                    using (Pen tp = new Pen(tickCol, isMajor ? 1.5f * s : 1f * s))
                        g.DrawLine(tp, x, tickTop, x, tickTop + tickH);

                    string lbl = FormatSpeed(v);
                    int lw = (int)Math.Round((lbl.Length > 1 ? 30f : 18f) * s);
                    int lh = (int)Math.Round(18f * s);
                    int ly = (int)Math.Round(tickTop + tickH + 1f * s);
                    Rectangle lr = new Rectangle((int)Math.Round(x - lw * 0.5f), ly, lw, lh);
                    Color tc = !Enabled ? Color.FromArgb(0x6D, 0x77, 0x85)
                        : (isActive ? accBright : (isHover ? ForeColor : (isMajor ? Color.FromArgb(0xC9, 0xD2, 0xDE) : Color.FromArgb(0x88, 0x93, 0xA4))));
                    TextRenderer.DrawText(g, lbl, isActive ? activeFont : Font, lr, tc,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
                }
            }

            // Thumb halo + handle
            if ((_dragging || _mouseOver || Focused) && Enabled)
            {
                float hr = (_dragging ? 13f : 11f) * s;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(_dragging ? 75 : 42, 0x36, 0xD6, 0xA4)))
                    g.FillEllipse(hb, thumbX - hr, trackY - hr, hr * 2f, hr * 2f);
            }
            float tr2 = 7.5f * s;
            using (SolidBrush tb = new SolidBrush(acc))
                g.FillEllipse(tb, thumbX - tr2, trackY - tr2, tr2 * 2f, tr2 * 2f);
            using (Pen tp2 = new Pen(Enabled ? Color.FromArgb(0xE8, 0xFF, 0xF7) : railBorder, Math.Max(1.2f, 1.5f * s)))
                g.DrawEllipse(tp2, thumbX - tr2, trackY - tr2, tr2 * 2f, tr2 * 2f);
        }
    }
}
