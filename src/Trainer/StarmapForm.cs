using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ONITrainer
{
    public sealed class StarmapForm : Form
    {
        const int BG = 0x0E1015, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4;
        const int BTN = 0x2A3140, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B;

        readonly Func<StarmapData> _regenerate;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);

        StarmapCanvas _canvas;
        ComboBox _cboFilter;
        ListView _lvItems;
        Label _lblStatus, _lblDetail;
        StarmapData _data;
        volatile bool _closing;

        public StarmapForm(StarmapData data, Func<StarmapData> regenerate)
        {
            _data = data;
            _regenerate = regenerate;
            Text = "DLC 太空星图与战略 POI 分布  ·  ONI Trainer";
            ClientSize = new Size(1180, 720);
            MinimumSize = new Size(960, 600);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUI();
            DpiHelper.ScaleLayout(this);
            LoadData(data);
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Size = new Size(1180, 54), BackColor = C(CARD) };
            top.Controls.Add(new Label
            {
                Text = "太空星图 · 小行星与战略 POI 分布",
                Font = new Font("Microsoft YaHei UI", 14.5F, FontStyle.Bold),
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(16, 11),
                Size = new Size(420, 28)
            });

            Button btnFit = B("适应视角", 686, 11, 92, 30, false);
            btnFit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnFit.Click += (s, e) => _canvas.ResetView();

            Button btnReload = B("重新生成", 786, 11, 92, 30, false);
            btnReload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnReload.Click += (s, e) => Reload();

            Button btnExport = B("导出高分 PNG", 886, 11, 118, 30, true);
            btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnExport.Click += (s, e) => ExportPng();

            Button btnClose = B("关闭", 1012, 11, 74, 30, false);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += (s, e) => Close();

            top.Controls.AddRange(new Control[] { btnFit, btnReload, btnExport, btnClose });

            Panel status = new Panel { Dock = DockStyle.Top, Size = new Size(1180, 32), BackColor = C(BG) };
            _lblStatus = new Label
            {
                Text = "正在读取星图…",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(16, 6),
                Size = new Size(1120, 20),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            status.Controls.Add(_lblStatus);

            _canvas = new StarmapCanvas { Dock = DockStyle.Fill, BackColor = C(BG) };
            _canvas.HoverChanged += cell =>
            {
                StarmapWorld world = FindWorld(cell.Item1, cell.Item2);
                List<StarmapPoi> pois = FindPoisAt(cell.Item1, cell.Item2);
                if (world != null)
                {
                    _lblDetail.Text = string.Format("【{0}】{1}  ·  六边形坐标 ({2}, {3})\r\n距初始星 {4} 格（{5}）",
                        world.GroupLabel, world.WorldName, world.X, world.Y, world.DistanceFromStart,
                        world.IsStart ? "起点殖民地" : ("需要 " + world.DistanceFromStart + " 格火箭航程"));
                }
                else if (pois.Count > 0)
                {
                    StarmapPoi first = pois[0];
                    _lblDetail.Text = string.Format("{0}  [{1}]  ·  坐标 ({2}, {3})\r\n距初始星 {4} 格 · 产出：{5}",
                        first.DisplayName, first.Category, first.Q, first.R, first.DistanceFromStart,
                        string.IsNullOrEmpty(first.ResourceHint) ? "未知" : first.ResourceHint);
                }
                else
                {
                    int hd = _data != null ? StarmapData.HexDistance(cell.Item1, cell.Item2, _data.StartX, _data.StartY) : 0;
                    _lblDetail.Text = string.Format("深空格 ({0}, {1})  ·  距初始星 {2} 格", cell.Item1, cell.Item2, hd);
                }
            };

            Panel right = new Panel { Dock = DockStyle.Right, Size = new Size(360, 602), BackColor = C(CARD) };
            right.Controls.Add(new Label
            {
                Text = "星图清单（按距初始星排序）",
                Font = _fontBold,
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(12, 10),
                Size = new Size(216, 22)
            });

            _cboFilter = new ComboBox
            {
                Location = new Point(234, 7),
                Size = new Size(114, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboFilter.Items.AddRange(new object[] { "全部对象", "仅小行星", "仅空间 POI" });
            _cboFilter.SelectedIndex = 0;
            _cboFilter.SelectedIndexChanged += (s, e) => PopulateList();
            right.Controls.Add(_cboFilter);

            _lvItems = new ListView
            {
                Location = new Point(12, 38),
                Size = new Size(336, 444),
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            _lvItems.Columns.Add("名称", 154);
            _lvItems.Columns.Add("距离", 52);
            _lvItems.Columns.Add("类别 / 资源", 118);
            _lvItems.SelectedIndexChanged += (s, e) =>
            {
                if (_lvItems.SelectedItems.Count == 0) return;
                object tag = _lvItems.SelectedItems[0].Tag;
                StarmapPoi poi = tag as StarmapPoi;
                if (poi != null) { _canvas.FocusCell(poi.Q, poi.R); return; }
                StarmapWorld world = tag as StarmapWorld;
                if (world != null) _canvas.FocusCell(world.X, world.Y);
            };
            right.Controls.Add(_lvItems);

            _lblDetail = new Label
            {
                Text = "滚轮缩放 · 左键拖拽平移 · 点击清单定位（含每颗小行星中文名与关键资源提示）",
                ForeColor = C(TXT),
                BackColor = C(INPUT),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(12, 492),
                Size = new Size(336, 98),
                Padding = new Padding(8, 6, 8, 6),
                Font = _fontReg,
                AutoEllipsis = true,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            right.Controls.Add(_lblDetail);

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Size = new Size(1180, 32), BackColor = C(CARD) };
            bottom.Controls.Add(new Label
            {
                Text = "提示：虚线圈依次标示距初始星 3 / 6 / 9 格往返半径；高亮金点为富勒烯/铌矿战略点；紫色菱形为重力文物/时间裂口。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                AutoEllipsis = true
            });

            Controls.Add(_canvas);
            Controls.Add(right);
            Controls.Add(status);
            Controls.Add(top);
            Controls.Add(bottom);
        }

        Button B(string text, int x, int y, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                Font = _fontBold,
                Cursor = Cursors.Hand,
                BackColor = accent ? C(ACC) : C(BTN),
                ForeColor = accent ? C(0x0E231C) : C(TXT)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(ACC) : C(BTN);
            return b;
        }

        void LoadData(StarmapData data)
        {
            _data = data;
            if (data == null) return;
            _canvas.SetData(data);
            PopulateList();
            _lblStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "{0}  ·  种子 {1}  ·  {2} 颗小行星  ·  {3} 处空间 POI  ·  星图 {4} 环",
                data.ClusterPath, data.Seed, data.Worlds.Count, data.Pois.Count, data.NumRings);
            _lblStatus.ForeColor = C(ACC);
        }

        void PopulateList()
        {
            if (_data == null || _lvItems == null) return;
            int mode = _cboFilter != null ? _cboFilter.SelectedIndex : 0; // 0=All, 1=Worlds, 2=POIs

            _lvItems.BeginUpdate();
            _lvItems.Items.Clear();

            if (mode == 0 || mode == 1)
            {
                List<StarmapWorld> ws = new List<StarmapWorld>(_data.Worlds);
                ws.Sort((a, b) => a.DistanceFromStart.CompareTo(b.DistanceFromStart));
                for (int i = 0; i < ws.Count; i++)
                {
                    StarmapWorld w = ws[i];
                    ListViewItem item = new ListViewItem((w.IsStart ? "★ " : "● ") + w.WorldName);
                    item.SubItems.Add(w.IsStart ? "起点" : (w.DistanceFromStart + "格"));
                    item.SubItems.Add("[" + w.GroupLabel + "小行星]");
                    item.Tag = w;
                    item.ForeColor = w.IsStart ? C(ACC) : C(TXT);
                    _lvItems.Items.Add(item);
                }
            }

            if (mode == 0 || mode == 2)
            {
                List<StarmapPoi> sorted = new List<StarmapPoi>(_data.Pois);
                sorted.Sort((a, b) => a.DistanceFromStart.CompareTo(b.DistanceFromStart));
                for (int i = 0; i < sorted.Count; i++)
                {
                    StarmapPoi poi = sorted[i];
                    ListViewItem item = new ListViewItem(poi.DisplayName);
                    item.SubItems.Add(poi.DistanceFromStart + "格");
                    string hint = !string.IsNullOrEmpty(poi.ResourceHint) ? poi.ResourceHint : poi.Category;
                    item.SubItems.Add(hint);
                    item.Tag = poi;
                    if (poi.IsStrategicHighlight) item.ForeColor = C(WARN);
                    _lvItems.Items.Add(item);
                }
            }
            _lvItems.EndUpdate();
        }

        void Reload()
        {
            if (_regenerate == null) return;
            _lblStatus.Text = "正在重新生成星图…";
            _lblStatus.ForeColor = C(WARN);
            Thread t = new Thread(() =>
            {
                try
                {
                    StarmapData data = _regenerate();
                    if (!_closing && !IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_closing || IsDisposed) return;
                            if (data == null) { _lblStatus.Text = "星图生成失败"; _lblStatus.ForeColor = C(WARN); }
                            else LoadData(data);
                        }));
                    }
                }
                catch (Exception e)
                {
                    if (!_closing && !IsDisposed)
                        BeginInvoke((Action)(() => { _lblStatus.Text = "星图生成失败：" + e.Message; _lblStatus.ForeColor = C(WARN); }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ExportPng()
        {
            if (_data == null) return;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "PNG 星图 (*.png)|*.png";
                dlg.FileName = "starmap_" + _data.Seed + ".png";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (Bitmap bmp = _canvas.RenderHighResBitmap())
                    {
                        bmp.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    _lblStatus.Text = "已导出高清星图：" + dlg.FileName;
                    _lblStatus.ForeColor = C(ACC);
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "导出失败：" + e.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        List<StarmapPoi> FindPoisAt(int q, int r)
        {
            List<StarmapPoi> list = new List<StarmapPoi>();
            if (_data == null) return list;
            for (int i = 0; i < _data.Pois.Count; i++)
                if (_data.Pois[i].Q == q && _data.Pois[i].R == r) list.Add(_data.Pois[i]);
            return list;
        }

        StarmapWorld FindWorld(int q, int r)
        {
            if (_data == null) return null;
            for (int i = 0; i < _data.Worlds.Count; i++)
                if (_data.Worlds[i].X == q && _data.Worlds[i].Y == r) return _data.Worlds[i];
            return null;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            base.OnFormClosing(e);
        }
    }

    internal sealed class StarmapCanvas : Panel
    {
        StarmapData _data;
        readonly Dictionary<string, PointF> _centers = new Dictionary<string, PointF>();
        float _baseScale = 1f;
        float _zoom = 1f;
        float _panX, _panY;
        float _fitOffsetX, _fitOffsetY;
        bool _dragging;
        Point _lastMouse;
        string _hovered;
        PointF? _focusPoint;

        public event Action<Tuple<int, int>> HoverChanged;

        public StarmapCanvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.DoubleBuffer, true);
            BackColor = Color.FromArgb(0x0E, 0x10, 0x15);
        }

        public void SetData(StarmapData data)
        {
            _data = data;
            _focusPoint = null;
            _hovered = null;
            _zoom = 1f;
            _panX = 0f;
            _panY = 0f;
            RebuildTransform(Width, Height);
            Invalidate();
        }

        public void ResetView()
        {
            _zoom = 1f;
            _panX = 0f;
            _panY = 0f;
            RebuildTransform(Width, Height);
            Invalidate();
        }

        public Bitmap RenderToBitmap()
        {
            return RenderHighResBitmap();
        }

        public Bitmap RenderHighResBitmap()
        {
            int w = Math.Max(1400, Width);
            int h = Math.Max(1100, Height);
            Bitmap bmp = new Bitmap(w, h);
            float saveZoom = _zoom, savePanX = _panX, savePanY = _panY;
            try
            {
                _zoom = 1f;
                _panX = 0f;
                _panY = 0f;
                RebuildTransform(w, h);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    DrawMap(g, w, h, true);
                }
            }
            finally
            {
                _zoom = saveZoom;
                _panX = savePanX;
                _panY = savePanY;
                RebuildTransform(Width, Height);
            }
            return bmp;
        }

        public void FocusCell(int q, int r)
        {
            PointF p;
            if (_centers.TryGetValue(Key(q, r), out p))
            {
                _focusPoint = p;
                _hovered = Key(q, r);
                Invalidate();
                if (HoverChanged != null) HoverChanged(Tuple.Create(q, r));
            }
        }

        static string Key(int q, int r) { return q + "," + r; }

        static PointF HexToPixel(int q, int r)
        {
            return new PointF((float)(Math.Sqrt(3) * (q + r / 2.0)), (float)(1.5 * r));
        }

        void RebuildTransform(int canvasW, int canvasH)
        {
            _centers.Clear();
            if (_data == null) return;
            int rings = Math.Max(1, _data.NumRings);
            for (int i = 0; i < _data.Worlds.Count; i++)
                rings = Math.Max(rings, StarmapData.HexDistance(_data.Worlds[i].X, _data.Worlds[i].Y, 0, 0));
            for (int i = 0; i < _data.Pois.Count; i++)
                rings = Math.Max(rings, StarmapData.HexDistance(_data.Pois[i].Q, _data.Pois[i].R, 0, 0));
            rings = Math.Min(30, rings);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int q = -rings; q <= rings; q++)
            {
                int rMin = Math.Max(-rings, -q - rings);
                int rMax = Math.Min(rings, -q + rings);
                for (int r = rMin; r <= rMax; r++)
                {
                    PointF p = HexToPixel(q, r);
                    _centers[Key(q, r)] = p;
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
            }
            float w = Math.Max(1, canvasW - 110);
            float h = Math.Max(1, canvasH - 110);
            _baseScale = Math.Min(w / Math.Max(1, maxX - minX), h / Math.Max(1, maxY - minY));
            _fitOffsetX = (canvasW - (maxX - minX) * _baseScale) / 2f - minX * _baseScale;
            _fitOffsetY = (canvasH - (maxY - minY) * _baseScale) / 2f - minY * _baseScale;
        }

        PointF ToScreen(PointF p)
        {
            float s = _baseScale * _zoom;
            return new PointF(p.X * s + _fitOffsetX * _zoom + _panX, p.Y * s + _fitOffsetY * _zoom + _panY);
        }

        PointF[] HexCorners(PointF center, float radius)
        {
            PointF[] pts = new PointF[6];
            for (int i = 0; i < 6; i++)
            {
                double angle = Math.PI / 180.0 * (60 * i - 30);
                pts[i] = new PointF(center.X + (float)Math.Cos(angle) * radius, center.Y + (float)Math.Sin(angle) * radius);
            }
            return pts;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawMap(e.Graphics, Width, Height, false);
        }

        void DrawMap(Graphics g, int canvasW, int canvasH, bool exportBanner)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            if (_data == null || _centers.Count == 0) return;

            float scale = _baseScale * _zoom;
            float radius = Math.Max(3f, scale * 0.86f);
            using (Pen gridPen = new Pen(Color.FromArgb(0x25, 0x2B, 0x36)))
            using (SolidBrush gridBrush = new SolidBrush(Color.FromArgb(0x13, 0x16, 0x1E)))
            {
                foreach (KeyValuePair<string, PointF> kv in _centers)
                {
                    PointF c = ToScreen(kv.Value);
                    if (c.X < -40 || c.X > canvasW + 40 || c.Y < -40 || c.Y > canvasH + 40) continue;
                    PointF[] pts = HexCorners(c, radius);
                    g.FillPolygon(gridBrush, pts);
                    g.DrawPolygon(gridPen, pts);
                }
            }

            // Distance reference circles around the starting asteroid
            PointF startPix;
            if (_centers.TryGetValue(Key(_data.StartX, _data.StartY), out startPix))
            {
                PointF sc = ToScreen(startPix);
                int[] ringMarks = { 3, 6, 9 };
                using (Pen ringPen = new Pen(Color.FromArgb(75, 0x36, 0xD6, 0xA4), 1f) { DashStyle = DashStyle.Dash })
                using (Font fRing = new Font("Microsoft YaHei UI", 8F))
                using (SolidBrush brRingTxt = new SolidBrush(Color.FromArgb(145, 0x36, 0xD6, 0xA4)))
                {
                    for (int i = 0; i < ringMarks.Length; i++)
                    {
                        float rPx = (float)(ringMarks[i] * Math.Sqrt(3) * scale);
                        if (rPx < 10f) continue;
                        g.DrawEllipse(ringPen, sc.X - rPx, sc.Y - rPx, rPx * 2f, rPx * 2f);
                        g.DrawString(ringMarks[i] + "格", fRing, brRingTxt, sc.X + 4f, sc.Y - rPx + 2f);
                    }
                }
            }

            List<RectangleF> placedLabels = new List<RectangleF>();
            using (SolidBrush labelBg = new SolidBrush(Color.FromArgb(205, 0x11, 0x13, 0x18)))
            using (Pen startBorder = new Pen(Color.FromArgb(0x36, 0xD6, 0xA4), 1.2f))
            using (Pen normBorder = new Pen(Color.FromArgb(0x45, 0x52, 0x64), 1f))
            using (Font fWorld = new Font("Microsoft YaHei UI", exportBanner ? 9.5F : 8.5F, FontStyle.Bold))
            using (Font fPoi = new Font("Microsoft YaHei UI", exportBanner ? 8F : 7.5F))
            {
                // Draw Worlds (larger circles)
                using (SolidBrush startBrush = new SolidBrush(Color.FromArgb(0x36, 0xD6, 0xA4)))
                using (SolidBrush worldBrush = new SolidBrush(Color.FromArgb(0x70, 0x88, 0xAA)))
                using (Pen startRingPen = new Pen(Color.White, 1.5f))
                {
                    foreach (StarmapWorld world in _data.Worlds)
                    {
                        PointF p;
                        if (!_centers.TryGetValue(Key(world.X, world.Y), out p)) continue;
                        PointF c = ToScreen(p);
                        float r = world.IsStart ? Math.Max(9f, radius * 0.6f) : Math.Max(6.5f, radius * 0.45f);
                        g.FillEllipse(world.IsStart ? startBrush : worldBrush, c.X - r, c.Y - r, r * 2, r * 2);
                        if (world.IsStart) g.DrawEllipse(startRingPen, c.X - r - 3, c.Y - r - 3, (r + 3) * 2, (r + 3) * 2);
                    }
                }

                // Draw POIs
                foreach (StarmapPoi poi in _data.Pois)
                {
                    PointF p;
                    if (!_centers.TryGetValue(Key(poi.Q, poi.R), out p)) continue;
                    PointF c = ToScreen(p);
                    Color col = CategoryColor(poi.Category);
                    float pr = poi.IsStrategicHighlight ? Math.Max(4.5f, radius * 0.34f) : Math.Max(3f, radius * 0.24f);
                    using (SolidBrush br = new SolidBrush(col))
                    {
                        if (poi.Category == "遗迹" || poi.Category == "特殊")
                        {
                            PointF[] diamond = {
                                new PointF(c.X, c.Y - pr - 1f),
                                new PointF(c.X + pr + 1f, c.Y),
                                new PointF(c.X, c.Y + pr + 1f),
                                new PointF(c.X - pr - 1f, c.Y)
                            };
                            g.FillPolygon(br, diamond);
                        }
                        else
                        {
                            g.FillEllipse(br, c.X - pr, c.Y - pr, pr * 2f, pr * 2f);
                        }
                    }
                }

                // Draw all World Names directly onto canvas so map is self-explanatory!
                foreach (StarmapWorld world in _data.Worlds)
                {
                    PointF p;
                    if (!_centers.TryGetValue(Key(world.X, world.Y), out p)) continue;
                    PointF c = ToScreen(p);
                    string txt = (world.IsStart ? "★ " : "") + world.WorldName;
                    SizeF sz = g.MeasureString(txt, fWorld);
                    float lx = Math.Max(6, Math.Min(canvasW - sz.Width - 10, c.X - sz.Width / 2f));
                    float ly = c.Y + Math.Max(9f, radius * 0.6f) + 3f;
                    RectangleF box = new RectangleF(lx - 3f, ly - 1f, sz.Width + 6f, sz.Height + 2f);
                    if (OverlapsAny(placedLabels, box))
                    {
                        box = new RectangleF(lx - 3f, c.Y - Math.Max(9f, radius * 0.6f) - sz.Height - 5f, sz.Width + 6f, sz.Height + 2f);
                    }
                    placedLabels.Add(box);
                    g.FillRectangle(labelBg, box);
                    g.DrawRectangle(world.IsStart ? startBorder : normBorder, box.X, box.Y, box.Width, box.Height);
                    using (SolidBrush tb = new SolidBrush(world.IsStart ? Color.FromArgb(0x36, 0xD6, 0xA4) : Color.FromArgb(0xEC, 0xEE, 0xF2)))
                        g.DrawString(txt, fWorld, tb, box.X + 3f, box.Y + 1f);
                }

                // Also draw high-value strategic POI labels (Fullerene / Niobium / TemporalTear) if non-overlapping
                foreach (StarmapPoi poi in _data.Pois)
                {
                    if (!poi.IsStrategicHighlight && !exportBanner) continue;
                    if (poi.Category == "遗迹" && !exportBanner) continue;
                    PointF p;
                    if (!_centers.TryGetValue(Key(poi.Q, poi.R), out p)) continue;
                    PointF c = ToScreen(p);
                    string txt = poi.DisplayName;
                    SizeF sz = g.MeasureString(txt, fPoi);
                    RectangleF box = new RectangleF(c.X - sz.Width / 2f - 2f, c.Y + 7f, sz.Width + 4f, sz.Height + 1f);
                    if (box.Left < 4 || box.Right > canvasW - 4 || OverlapsAny(placedLabels, box)) continue;
                    placedLabels.Add(box);
                    g.FillRectangle(labelBg, box);
                    using (SolidBrush tb = new SolidBrush(CategoryColor(poi.Category)))
                        g.DrawString(txt, fPoi, tb, box.X + 2f, box.Y);
                }
            }

            // Selected / hovered highlight ring
            if (_focusPoint.HasValue)
            {
                PointF c = ToScreen(_focusPoint.Value);
                using (Pen pen = new Pen(Color.FromArgb(0xF2, 0xC4, 0x5B), 2.2f))
                    g.DrawEllipse(pen, c.X - radius - 2, c.Y - radius - 2, (radius + 2) * 2, (radius + 2) * 2);
            }
            else if (_hovered != null)
            {
                PointF p;
                if (_centers.TryGetValue(_hovered, out p))
                {
                    PointF c = ToScreen(p);
                    using (Pen pen = new Pen(Color.FromArgb(0xF2, 0xC4, 0x5B), 1.5f))
                        g.DrawEllipse(pen, c.X - radius, c.Y - radius, radius * 2, radius * 2);
                }
            }

            if (exportBanner)
            {
                using (SolidBrush bannerBg = new SolidBrush(Color.FromArgb(225, 0x1B, 0x1F, 0x28)))
                using (SolidBrush accBr = new SolidBrush(Color.FromArgb(0x36, 0xD6, 0xA4)))
                using (SolidBrush txtBr = new SolidBrush(Color.FromArgb(0xF2, 0xF5, 0xF8)))
                using (Font fB = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold))
                using (Font fS = new Font("Microsoft YaHei UI", 9.5F))
                {
                    g.FillRectangle(bannerBg, 0, 0, canvasW, 56);
                    g.DrawString(string.Format("《缺氧》太空星图  ·  {0}  ·  种子 {1}", _data.ClusterPath, _data.Seed),
                        fB, accBr, 18, 8);
                    g.DrawString(string.Format("{0} 颗小行星  |  {1} 处空间 POI  |  星图半径 {2} 环",
                        _data.Worlds.Count, _data.Pois.Count, _data.NumRings), fS, txtBr, 18, 32);
                }
            }

            // Legend box at bottom-left
            DrawLegend(g, canvasH);
        }

        static bool OverlapsAny(List<RectangleF> list, RectangleF r)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].IntersectsWith(r)) return true;
            return false;
        }

        static void DrawLegend(Graphics g, int canvasH)
        {
            int lx = 12, ly = canvasH - 126, lw = 148, lh = 114;
            if (ly < 60) return;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0x1B, 0x1F, 0x28)))
            using (Pen bd = new Pen(Color.FromArgb(0x34, 0x3C, 0x4A)))
            using (Font f = new Font("Microsoft YaHei UI", 8F))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(0xEC, 0xEE, 0xF2)))
            {
                g.FillRectangle(bg, lx, ly, lw, lh);
                g.DrawRectangle(bd, lx, ly, lw, lh);
                KeyValuePair<Color, string>[] items = new KeyValuePair<Color, string>[]
                {
                    new KeyValuePair<Color, string>(Color.FromArgb(0x36, 0xD6, 0xA4), "★ 初始小行星"),
                    new KeyValuePair<Color, string>(Color.FromArgb(0x70, 0x88, 0xAA), "● 其他小行星"),
                    new KeyValuePair<Color, string>(Color.FromArgb(0xF2, 0xC4, 0x5B), "◆ 战略 POI (富勒烯/铌)"),
                    new KeyValuePair<Color, string>(Color.FromArgb(0xB5, 0x7C, 0xF2), "◆ 重力遗迹 / 裂口"),
                    new KeyValuePair<Color, string>(Color.FromArgb(0x63, 0xB3, 0xED), "● 气/液/普通资源带"),
                    new KeyValuePair<Color, string>(Color.FromArgb(0xF0, 0x74, 0x7B), "● 放射性资源带")
                };
                int ry = ly + 7;
                for (int i = 0; i < items.Length; i++)
                {
                    using (SolidBrush cb = new SolidBrush(items[i].Key))
                        g.FillEllipse(cb, lx + 8, ry + 3, 8, 8);
                    g.DrawString(items[i].Value.Substring(2), f, tb, lx + 22, ry);
                    ry += 17;
                }
            }
        }

        static Color CategoryColor(string category)
        {
            if (category == "战略资源") return Color.FromArgb(0xF2, 0xC4, 0x5B);
            if (category == "遗迹" || category == "特殊") return Color.FromArgb(0xB5, 0x7C, 0xF2);
            if (category == "危险资源") return Color.FromArgb(0xF0, 0x74, 0x7B);
            if (category == "气体资源" || category == "液态资源") return Color.FromArgb(0x63, 0xB3, 0xED);
            return Color.FromArgb(0x63, 0xD4, 0xA5);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _lastMouse = e.Location;
                Cursor = Cursors.SizeAll;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float factor = e.Delta > 0 ? 1.18f : (1f / 1.18f);
            float next = Math.Max(0.55f, Math.Min(5.0f, _zoom * factor));
            if (Math.Abs(next - _zoom) < 0.001f) return;
            float ratio = next / _zoom;
            _panX = e.X - (e.X - _panX) * ratio;
            _panY = e.Y - (e.Y - _panY) * ratio;
            _zoom = next;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                _panX += e.X - _lastMouse.X;
                _panY += e.Y - _lastMouse.Y;
                _lastMouse = e.Location;
                Invalidate();
                return;
            }

            if (_centers.Count == 0) return;
            float radius = Math.Max(4f, _baseScale * _zoom * 0.95f);
            string best = null;
            float bestDist = radius * radius;
            foreach (KeyValuePair<string, PointF> kv in _centers)
            {
                PointF c = ToScreen(kv.Value);
                float dx = e.X - c.X, dy = e.Y - c.Y;
                float d = dx * dx + dy * dy;
                if (d <= bestDist) { bestDist = d; best = kv.Key; }
            }
            if (best != _hovered)
            {
                _hovered = best;
                _focusPoint = null;
                Invalidate();
                if (best != null && HoverChanged != null)
                {
                    string[] parts = best.Split(',');
                    int q, r;
                    if (parts.Length == 2 && int.TryParse(parts[0], out q) && int.TryParse(parts[1], out r))
                        HoverChanged(Tuple.Create(q, r));
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RebuildTransform(Width, Height);
            Invalidate();
        }
    }
}
