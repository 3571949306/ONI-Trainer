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
}
