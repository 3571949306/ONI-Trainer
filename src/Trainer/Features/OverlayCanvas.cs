using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ONITrainer.Features
{
    // 只读位图画布：最近邻放大（避免降采样格图被双线性糊化）、滚轮缩放、拖拽平移。
    // 对外只暴露「客户区坐标 → 图像像素」换算，格号换算仍由各覆盖层窗体负责。
    internal sealed class OverlayCanvas : Control
    {
        Bitmap _img;
        float _zoom = 1f;
        float _panX, _panY;
        bool _fitted;
        bool _dragging;
        bool _moved;
        Point _dragStart;
        float _dragPanX, _dragPanY;

        // 图像像素坐标（左上为原点）；未命中图像时为 -1,-1
        public event Action<int, int> HoverImageCell;
        public event Action<int, int> ImageCellDoubleClick;

        public OverlayCanvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(0x0A, 0x0B, 0x0F);
            Cursor = Cursors.Cross;
        }

        public Bitmap Image { get { return _img; } }
        public float Zoom { get { return _zoom; } }

        public void SetImage(Bitmap bmp)
        {
            bool sizeChanged = (_img == null || bmp == null || _img.Width != bmp.Width || _img.Height != bmp.Height);
            _img = bmp;
            if (sizeChanged || !_fitted)
            {
                ResetFit();
                _fitted = true;
            }
            Invalidate();
        }

        public void ResetFit()
        {
            if (_img == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            float zx = (ClientSize.Width - 8f) / _img.Width;
            float zy = (ClientSize.Height - 8f) / _img.Height;
            _zoom = Math.Max(0.2f, Math.Min(48f, Math.Min(zx, zy)));
            _panX = (ClientSize.Width - _img.Width * _zoom) * 0.5f;
            _panY = (ClientSize.Height - _img.Height * _zoom) * 0.5f;
            Invalidate();
        }

        public bool TryClientToImage(Point pt, out int ix, out int iy)
        {
            ix = -1; iy = -1;
            if (_img == null || _zoom <= 0f) return false;
            float fx = (pt.X - _panX) / _zoom;
            float fy = (pt.Y - _panY) / _zoom;
            if (fx < 0f || fy < 0f || fx >= _img.Width || fy >= _img.Height) return false;
            ix = (int)fx;
            iy = (int)fy;
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (_img == null) return;

            g.InterpolationMode = _zoom >= 1.5f ? InterpolationMode.NearestNeighbor
                : (_zoom < 1.0f ? InterpolationMode.HighQualityBicubic : InterpolationMode.HighQualityBilinear);
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float dw = _img.Width * _zoom;
            float dh = _img.Height * _zoom;
            g.DrawImage(_img, _panX, _panY, dw, dh);

            using (Pen border = new Pen(Color.FromArgb(0x34, 0x3C, 0x4A), 1f))
                g.DrawRectangle(border, _panX - 0.5f, _panY - 0.5f, dw + 1f, dh + 1f);
        }

        void ZoomAt(int cx, int cy, float factor)
        {
            if (_img == null) return;
            float next = Math.Max(0.2f, Math.Min(48f, _zoom * factor));
            if (Math.Abs(next - _zoom) < 1e-4f) return;
            float ix = (cx - _panX) / _zoom;
            float iy = (cy - _panY) / _zoom;
            _zoom = next;
            _panX = cx - ix * _zoom;
            _panY = cy - iy * _zoom;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta == 0) return;
            ZoomAt(e.X, e.Y, e.Delta > 0 ? 1.25f : 0.8f);
            RaiseHover(e.Location);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _img == null) return;
            _dragging = true;
            _moved = false;
            _dragStart = e.Location;
            _dragPanX = _panX;
            _dragPanY = _panY;
            Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            _dragging = false;
            Cursor = Cursors.Cross;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                int dx = e.X - _dragStart.X;
                int dy = e.Y - _dragStart.Y;
                if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _moved = true;
                if (_moved)
                {
                    _panX = _dragPanX + dx;
                    _panY = _dragPanY + dy;
                    Invalidate();
                }
            }
            RaiseHover(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Action<int, int> cb = HoverImageCell;
            if (cb != null) cb(-1, -1);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int ix, iy;
            if (!TryClientToImage(e.Location, out ix, out iy)) return;
            Action<int, int> cb = ImageCellDoubleClick;
            if (cb != null) cb(ix, iy);
        }

        void RaiseHover(Point pt)
        {
            Action<int, int> cb = HoverImageCell;
            if (cb == null) return;
            int ix, iy;
            if (TryClientToImage(pt, out ix, out iy)) cb(ix, iy);
            else cb(-1, -1);
        }
    }
}
