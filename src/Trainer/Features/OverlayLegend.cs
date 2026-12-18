using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ONITrainer.Features
{
    // 通用图例条：与渲染共用 OverlayScales 色标，刻度由同一组断点生成。
    internal sealed class OverlayLegend : Control
    {
        ColorStop[] _stops;
        string _title = "";
        string _unit = "";
        float _min, _max;
        float[] _ticks;
        string _note;

        readonly Font _fontTitle = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
        readonly Font _fontTick = new Font("Microsoft YaHei UI", 7.5F);

        public OverlayLegend()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(0x1B, 0x1F, 0x28);
        }

        public void SetScale(string title, string unit, ColorStop[] stops, float[] ticks, string note)
        {
            _title = title ?? "";
            _unit = unit ?? "";
            _stops = stops;
            _ticks = ticks;
            _note = note;
            if (stops != null && stops.Length > 0)
            {
                _min = stops[0].Value;
                _max = stops[stops.Length - 1].Value;
            }
            Invalidate();
        }

        public void Clear()
        {
            _stops = null;
            _ticks = null;
            _note = null;
            _title = "";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_stops == null || _stops.Length == 0 || _max <= _min)
            {
                TextRenderer.DrawText(g, _note ?? "", _fontTick,
                    new Rectangle(2, 2, Width - 4, Height - 4),
                    Color.FromArgb(0x99, 0xA3, 0xB2),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }

            int titleH = 15;
            TextRenderer.DrawText(g, _title, _fontTitle,
                new Rectangle(2, 1, Width - 4, titleH),
                Color.FromArgb(0x99, 0xA3, 0xB2),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            int barX = 4;
            int barW = Math.Max(10, Width - 8);
            int barY = titleH + 3;
            int barH = 10;

            // 渐变条：逐像素按色标取值，保证与渲染完全一致
            for (int x = 0; x < barW; x++)
            {
                float v = _min + (_max - _min) * x / (float)Math.Max(1, barW - 1);
                using (SolidBrush br = new SolidBrush(OverlayScales.Eval(_stops, v)))
                    g.FillRectangle(br, barX + x, barY, 1, barH);
            }
            using (Pen bd = new Pen(Color.FromArgb(0x34, 0x3C, 0x4A), 1f))
                g.DrawRectangle(bd, barX - 0.5f, barY - 0.5f, barW + 1f, barH + 1f);

            // 刻度
            int tickTop = barY + barH + 2;
            if (_ticks != null)
            {
                for (int i = 0; i < _ticks.Length; i++)
                {
                    float t = _ticks[i];
                    if (t < _min || t > _max) continue;
                    int x = barX + (int)Math.Round((t - _min) / (_max - _min) * (barW - 1));
                    using (Pen tp = new Pen(Color.FromArgb(0x5A, 0x64, 0x76), 1f))
                        g.DrawLine(tp, x, barY + barH + 1, x, tickTop + 2);

                    string label = FormatTick(t) + _unit;
                    SizeF sz = g.MeasureString(label, _fontTick);
                    float lx = x - sz.Width / 2f;
                    if (lx < 0f) lx = 0f;
                    if (lx + sz.Width > Width) lx = Width - sz.Width;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(0x99, 0xA3, 0xB2)))
                        g.DrawString(label, _fontTick, tb, lx, tickTop + 2);
                }
            }

            if (!string.IsNullOrEmpty(_note))
            {
                int noteY = tickTop + 15;
                if (noteY < Height - 12)
                    TextRenderer.DrawText(g, _note, _fontTick,
                        new Rectangle(2, noteY, Width - 4, Height - noteY),
                        Color.FromArgb(0x7D, 0x86, 0x94),
                        TextFormatFlags.Left | TextFormatFlags.Top |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        static string FormatTick(float v)
        {
            float a = Math.Abs(v);
            if (a >= 100f) return v.ToString("0", CultureInfo.InvariantCulture);
            if (a >= 10f) return v.ToString("0.#", CultureInfo.InvariantCulture);
            if (a >= 1f) return v.ToString("0.#", CultureInfo.InvariantCulture);
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
