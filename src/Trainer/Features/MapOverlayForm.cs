using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-②：实时地图覆盖（1 Hz 增量刷新地形/温度/迷雾 + 间歇泉与复制人定位跳转）
    internal sealed class MapOverlayForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B;

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly Func<int> _getGamePid;
        readonly OverlayTopMostGuard _topGuard;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontCardTitle = new Font("Microsoft YaHei UI", 9.75F, FontStyle.Bold);
        System.Threading.Timer _timer;
        int _polling;
        bool _closing;
        bool _suppressUi;

        UiBadge _badgeWorld, _badgeCounts;
        ComboBox _cboWorld, _cboMode;
        UiCheck _chkDupes, _chkGeysers, _chkTopMost;
        UiButton _btnRefresh, _btnClose;
        OverlayCanvas _canvas;
        OverlayLegend _legend;
        ListBox _lstGeysers, _lstDupes;
        Label _lblHover;

        int _selectedWorldId = -1;
        MapSnapshot _snap;
        Bitmap _bmp;
        string _lastPollErr;
        readonly List<OverlayWorldSummary> _knownWorlds = new List<OverlayWorldSummary>();

        OverlayChipButton _btnHeaderAlpha, _btnHeaderClose;
        double[] _alphaStops = { 1.0, 0.85, 0.68, 0.52 };
        int _alphaIdx = 1;
        public event Action ClosedByUser;

        public MapOverlayForm(Bridge bridge, Action<string> log, Func<int> getGamePid = null)
        {
            _bridge = bridge;
            _log = log;
            _getGamePid = getGamePid;

            Text = "实时地图覆盖 · 只读总览与跳转（工坊功能）";
            ClientSize = new Size(920, 668);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;
            Opacity = 0.88;

            BuildUi();
            DpiHelper.ScaleLayout(this);
            _topGuard = new OverlayTopMostGuard(this, () => _getGamePid != null ? _getGamePid() : 0, false);

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, 150, 1000);
                if (_log != null) _log("[工坊] 实时地图覆盖已打开（1 Hz 刷新）");
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(920, 28), BackColor = C(0x161A22), Cursor = Cursors.SizeAll };
            Panel hdrLine = new Panel { Location = new Point(0, 27), Size = new Size(920, 1), BackColor = C(0x2C3442) };
            Panel dot = new Panel { Location = new Point(12, 10), Size = new Size(8, 8), BackColor = C(ACC), Cursor = Cursors.SizeAll };
            Label hdrTitle = new Label
            {
                Text = "实时地图覆盖",
                ForeColor = C(0xDCE4EE),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(26, 4),
                Size = new Size(520, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.SizeAll
            };
            _btnHeaderAlpha = new OverlayChipButton { Text = "透88%", Location = new Point(826, 4), Size = new Size(52, 20), Font = _fontSmall };
            _btnHeaderAlpha.Click += (s, e) =>
            {
                _alphaIdx = (_alphaIdx + 1) % _alphaStops.Length;
                double op = _alphaStops[_alphaIdx];
                Opacity = op;
                _btnHeaderAlpha.Text = "透" + ((int)Math.Round(op * 100)).ToString(CultureInfo.InvariantCulture) + "%";
            };
            _btnHeaderClose = new OverlayChipButton { Text = "×", Location = new Point(884, 4), Size = new Size(26, 20), Font = _fontBold };
            _btnHeaderClose.Click += (s, e) => Close();
            hdr.Controls.Add(dot);
            hdr.Controls.Add(hdrTitle);
            hdr.Controls.Add(_btnHeaderAlpha);
            hdr.Controls.Add(_btnHeaderClose);
            hdr.Controls.Add(hdrLine);
            OverlayWin32.AttachWindowDrag(this, hdr);
            OverlayWin32.AttachWindowDrag(this, hdrTitle);
            OverlayWin32.AttachWindowDrag(this, dot);
            Controls.Add(hdr);

            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 38),
                Size = new Size(888, 86),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeWorld = new UiBadge
            {
                Text = "等待加载",
                ForeColor = C(ACC),
                BackColor = C(ACC_BG),
                BorderColor = C(ACC_BD),
                Font = _fontSmall,
                Location = new Point(12, 10),
                Size = new Size(164, 26)
            };
            gTop.Controls.Add(_badgeWorld);

            gTop.Controls.Add(MakeLbl("星球", 184, 13, 38, TXT));
            _cboWorld = MakeCombo(224, 10, 168);
            _cboWorld.Items.Add("当前活动星球");
            _cboWorld.SelectedIndex = 0;
            _cboWorld.SelectedIndexChanged += (s, e) => OnWorldSelectionChanged();
            gTop.Controls.Add(_cboWorld);

            gTop.Controls.Add(MakeLbl("底图模式", 400, 13, 64, TXT));
            _cboMode = MakeCombo(468, 10, 148);
            _cboMode.Items.AddRange(new object[] { "元素地貌", "温度热力", "透视（忽略迷雾）" });
            _cboMode.SelectedIndex = 0;
            _cboMode.SelectedIndexChanged += (s, e) => { UpdateLegend(); RedrawCurrent(); };
            gTop.Controls.Add(_cboMode);

            _badgeCounts = new UiBadge
            {
                Text = "泉0 人0 建筑0",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(624, 10),
                Size = new Size(112, 26)
            };
            gTop.Controls.Add(_badgeCounts);

            _btnRefresh = Btn("刷新", 742, 9, 68, 28);
            _btnRefresh.Click += (s, e) => ThreadPool.QueueUserWorkItem(Poll, null);
            gTop.Controls.Add(_btnRefresh);

            _btnClose = Btn("关闭", 816, 9, 60, 28);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);

            _chkGeysers = new UiCheck { Text = "标出间歇泉/火山", Checked = true, ForeColor = C(TXT), BackColor = C(CARD), Font = _fontReg, Location = new Point(14, 48), Size = new Size(156, 22) };
            _chkGeysers.CheckedChanged += (s, e) => RedrawCurrent();
            gTop.Controls.Add(_chkGeysers);

            _chkDupes = new UiCheck { Text = "标出复制人位置", Checked = true, ForeColor = C(TXT), BackColor = C(CARD), Font = _fontReg, Location = new Point(180, 48), Size = new Size(146, 22) };
            _chkDupes.CheckedChanged += (s, e) => RedrawCurrent();
            gTop.Controls.Add(_chkDupes);

            _chkTopMost = new UiCheck { Text = "窗口置顶", ForeColor = C(TXT), BackColor = C(CARD), Font = _fontReg, Location = new Point(336, 48), Size = new Size(104, 22) };
            _chkTopMost.CheckedChanged += (s, e) =>
            {
                TopMost = _chkTopMost.Checked;
                if (_topGuard != null) _topGuard.Enabled = _chkTopMost.Checked;
            };
            gTop.Controls.Add(_chkTopMost);

            _lblHover = new Label
            {
                Text = "悬停看元素/温度 · 滚轮缩放 · 拖动平移 · 双击跳镜头",
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(448, 48),
                Size = new Size(428, 22),
                AutoEllipsis = true
            };
            gTop.Controls.Add(_lblHover);
            Controls.Add(gTop);

            UiCard gLeft = new UiCard
            {
                Text = "实时地形缩略图（滚轮缩放 · 拖动平移 · 双击地图格聚焦游戏镜头）",
                Location = new Point(16, 132),
                Size = new Size(608, 498),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _canvas = new OverlayCanvas
            {
                Location = new Point(12, 30),
                Size = new Size(584, 408),
                BackColor = C(0x0C0E14)
            };
            _canvas.HoverImageCell += OnCanvasHover;
            _canvas.ImageCellDoubleClick += OnCanvasDoubleClick;
            gLeft.Controls.Add(_canvas);

            _legend = new OverlayLegend
            {
                Location = new Point(12, 444),
                Size = new Size(584, 44),
                BackColor = C(CARD)
            };
            gLeft.Controls.Add(_legend);
            Controls.Add(gLeft);
            UpdateLegend();

            UiCard gRight = new UiCard
            {
                Text = "星球目标列表（双击条目跳镜头）",
                Location = new Point(634, 132),
                Size = new Size(270, 498),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            gRight.Controls.Add(MakeLbl("间歇泉 / 火山（金点）", 12, 30, 246, SUB));
            _lstGeysers = new ListBox
            {
                Location = new Point(12, 54),
                Size = new Size(246, 198),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstGeysers.DoubleClick += (s, e) =>
            {
                MapGeyserMarker m = _lstGeysers.SelectedItem as MapGeyserMarker;
                if (m != null) JumpTo(m.X, m.Y);
            };
            gRight.Controls.Add(_lstGeysers);

            gRight.Controls.Add(MakeLbl("存活复制人（绿普通 / 蓝仿生）", 12, 260, 246, SUB));
            _lstDupes = new ListBox
            {
                Location = new Point(12, 284),
                Size = new Size(246, 202),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstDupes.DoubleClick += (s, e) =>
            {
                MapDupeMarker m = _lstDupes.SelectedItem as MapDupeMarker;
                if (m != null) JumpTo(m.X, m.Y);
            };
            gRight.Controls.Add(_lstDupes);
            Controls.Add(gRight);

            Controls.Add(new Label
            {
                Text = "只读地图覆盖（1 Hz 刷新，仅采集网格外观与位置）；不会揭开游戏内迷雾或修改任何存档数据。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 638),
                Size = new Size(888, 20),
                AutoEllipsis = true
            });
            FormClosing += OnFormClosing;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(C(BORDER), 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        Label MakeLbl(string t, int x, int y, int w, int rgb)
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

        ComboBox MakeCombo(int x, int y, int w)
        {
            return new ComboBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
        }

        UiButton Btn(string t, int x, int y, int w, int h)
        {
            UiButton b = new UiButton
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = C(0x2A3140),
                ForeColor = C(TXT),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = C(BORDER);
            return b;
        }

        void OnWorldSelectionChanged()
        {
            if (_suppressUi) return;
            int idx = _cboWorld.SelectedIndex;
            _selectedWorldId = idx <= 0 ? -1 : _knownWorlds[idx - 1].Id;
            ThreadPool.QueueUserWorkItem(Poll, null);
        }

        void Poll(object state)
        {
            if (_closing || _bridge == null || IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                string path = OverlayWin32Helper.BuildSnapshotPath("overlay_map.onim");
                string err;
                string resp = _bridge.RunHelperCmd(
                    string.Format(CultureInfo.InvariantCulture, "MAPSNAP {0}|2|{1}", _selectedWorldId, path),
                    out err, 2500);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                if (resp != null && (resp.StartsWith("mapsnap|", StringComparison.Ordinal) || resp.StartsWith("OK mapsnap|", StringComparison.Ordinal)))
                {
                    MapSnapshot snap = OverlayData.ReadMapSnapshot(path);
                    if (snap != null)
                        BeginInvoke((Action)(() => ApplySnapshot(snap)));
                }
                else
                {
                    string msg = string.IsNullOrEmpty(err) ? (resp ?? "采样无响应") : UiMessage.Humanize(err);
                    BeginInvoke((Action)(() => ApplyPollError(msg)));
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        void ApplyPollError(string msg)
        {
            if (_closing || IsDisposed) return;
            _badgeWorld.Text = "采样失败";
            _badgeWorld.ForeColor = C(WARN);
            _lblHover.Text = msg;
            if (!string.Equals(_lastPollErr, msg, StringComparison.Ordinal))
            {
                _lastPollErr = msg;
                if (_log != null) _log("[工坊] 实时元素地图浮窗采样失败：" + msg);
            }
        }

        void ApplySnapshot(MapSnapshot snap)
        {
            if (_closing || IsDisposed || snap == null) return;
            _lastPollErr = null;
            _snap = snap;
            _badgeWorld.ForeColor = C(ACC);
            _badgeWorld.Text = string.Format(CultureInfo.InvariantCulture, "{0} ({1}x{2})", snap.WorldName, snap.WorldW, snap.WorldH);
            _badgeCounts.Text = string.Format(CultureInfo.InvariantCulture, "泉{0} 人{1} 建筑{2}",
                snap.Geysers.Count, snap.Dupes.Count, snap.BuildingCount);

            _suppressUi = true;
            try
            {
                // FO-08：按世界 Id 列表（不只按数量）判断是否重建；选中世界不存在时同步回退 _selectedWorldId=-1
                bool worldsChanged = snap.Worlds.Count != _knownWorlds.Count;
                if (!worldsChanged)
                {
                    for (int i = 0; i < snap.Worlds.Count; i++)
                    {
                        if (snap.Worlds[i].Id != _knownWorlds[i].Id) { worldsChanged = true; break; }
                    }
                }
                if (worldsChanged)
                {
                    _knownWorlds.Clear();
                    _knownWorlds.AddRange(snap.Worlds);
                    _cboWorld.Items.Clear();
                    _cboWorld.Items.Add("当前活动星球");
                    for (int i = 0; i < _knownWorlds.Count; i++) _cboWorld.Items.Add(_knownWorlds[i].ToString());
                }
                int worldSel = 0;
                if (_selectedWorldId >= 0)
                {
                    int wi = _knownWorlds.FindIndex(w => w.Id == _selectedWorldId);
                    if (wi >= 0) worldSel = wi + 1;
                    else _selectedWorldId = -1; // 旧世界已不存在：与下拉显示的“当前活动星球”保持一致，轮询不再查旧 Id
                }
                if (worldsChanged || _cboWorld.SelectedIndex != worldSel) _cboWorld.SelectedIndex = worldSel;
            }
            finally
            {
                _suppressUi = false;
            }

            bool geysersChanged = _lstGeysers.Items.Count != snap.Geysers.Count;
            if (!geysersChanged)
            {
                for (int i = 0; i < snap.Geysers.Count; i++)
                {
                    MapGeyserMarker oldG = _lstGeysers.Items[i] as MapGeyserMarker;
                    MapGeyserMarker newG = snap.Geysers[i];
                    if (oldG == null || oldG.InstId != newG.InstId || oldG.X != newG.X || oldG.Y != newG.Y)
                    {
                        geysersChanged = true;
                        break;
                    }
                }
            }
            if (geysersChanged)
            {
                MapGeyserMarker prevG = _lstGeysers.SelectedItem as MapGeyserMarker;
                int prevGId = prevG != null ? prevG.InstId : 0;
                int prevGTop = _lstGeysers.TopIndex;
                _lstGeysers.BeginUpdate();
                _lstGeysers.Items.Clear();
                int nextGSel = -1;
                for (int i = 0; i < snap.Geysers.Count; i++)
                {
                    _lstGeysers.Items.Add(snap.Geysers[i]);
                    if (prevGId != 0 && snap.Geysers[i].InstId == prevGId) nextGSel = i;
                }
                if (nextGSel >= 0) _lstGeysers.SelectedIndex = nextGSel;
                if (prevGTop >= 0 && prevGTop < _lstGeysers.Items.Count) _lstGeysers.TopIndex = prevGTop;
                _lstGeysers.EndUpdate();
            }

            MapDupeMarker prevD = _lstDupes.SelectedItem as MapDupeMarker;
            string prevDName = prevD != null ? prevD.Name : null;
            int prevDTop = _lstDupes.TopIndex;
            _lstDupes.BeginUpdate();
            _lstDupes.Items.Clear();
            int nextDSel = -1;
            for (int i = 0; i < snap.Dupes.Count; i++)
            {
                _lstDupes.Items.Add(snap.Dupes[i]);
                if (prevDName != null && string.Equals(snap.Dupes[i].Name, prevDName, StringComparison.Ordinal)) nextDSel = i;
            }
            if (nextDSel >= 0) _lstDupes.SelectedIndex = nextDSel;
            if (prevDTop >= 0 && prevDTop < _lstDupes.Items.Count) _lstDupes.TopIndex = prevDTop;
            _lstDupes.EndUpdate();

            RedrawCurrent();
        }

        void UpdateLegend()
        {
            if (_legend == null) return;
            int mode = _cboMode != null ? Math.Max(0, _cboMode.SelectedIndex) : 0;
            if (mode == (int)MapViewMode.Temperature)
            {
                _legend.SetScale("温度热力（℃）", "", OverlayScales.Temperature,
                    new float[] { -80f, -40f, 0f, 22f, 45f, 80f, 150f, 400f, 1400f },
                    "≥1400 ℃ 统一显示为最深色；真空格不参与着色");
            }
            else if (mode == (int)MapViewMode.RevealFog)
            {
                _legend.SetScale("透视模式", "", null, null,
                    "忽略迷雾显示未探索区域（仅本窗口显示，不会揭开游戏内迷雾）");
            }
            else
            {
                _legend.SetScale("元素地貌", "", null, null,
                    "按游戏元素原色着色；未探索区域压暗显示");
            }
        }

        void RedrawCurrent()
        {
            if (_snap == null) return;
            MapViewMode mode = (MapViewMode)Math.Max(0, _cboMode.SelectedIndex);
            Bitmap next = OverlayData.RenderMapBitmap(_snap, mode, _chkDupes.Checked, _chkGeysers.Checked);
            Bitmap prev = _bmp;
            _bmp = next;
            if (_canvas != null) _canvas.SetImage(next);
            if (prev != null) { try { prev.Dispose(); } catch { } }
        }

        bool TryPickImageCell(int ix, int iy, out int gx, out int gy)
        {
            gx = -1; gy = -1;
            if (_snap == null || ix < 0 || iy < 0 || ix >= _snap.SampleW || iy >= _snap.SampleH)
                return false;
            int sx = ix;
            int sy = _snap.SampleH - 1 - iy;
            gx = Math.Min(_snap.WorldW - 1, sx * _snap.Step);
            gy = Math.Min(_snap.WorldH - 1, sy * _snap.Step);
            return true;
        }

        void OnCanvasHover(int ix, int iy)
        {
            int gx, gy;
            if (!TryPickImageCell(ix, iy, out gx, out gy))
            {
                _lblHover.Text = "悬停看元素/温度 · 滚轮缩放 · 拖动平移 · 双击跳镜头";
                return;
            }
            int sx = gx / _snap.Step, sy = gy / _snap.Step;
            int si = sy * _snap.SampleW + sx;
            if (si < 0 || si >= _snap.TempC.Length) return;
            string rev = _snap.Revealed[si] != 0 ? "已探索" : "未探索";
            if (_snap.HasElementInfo)
            {
                string en = _snap.ElementNameAt(si);
                if (string.IsNullOrEmpty(en)) en = "未知";
                _lblHover.Text = string.Format(CultureInfo.InvariantCulture,
                    "({0}, {1}) · {2} · {3} {4:0.##}kg · {5:0.#}℃",
                    gx, gy, rev, en, _snap.MassAt(si), _snap.TempC[si]);
            }
            else
            {
                _lblHover.Text = string.Format(CultureInfo.InvariantCulture,
                    "({0}, {1}) · {2} · {3:0.#}℃", gx, gy, rev, _snap.TempC[si]);
            }
        }

        void OnCanvasDoubleClick(int ix, int iy)
        {
            int gx, gy;
            if (TryPickImageCell(ix, iy, out gx, out gy)) JumpTo(gx, gy);
        }

        void JumpTo(int gx, int gy)
        {
            if (_snap == null) return;
            int wid = _snap.WorldId;
            ThreadPool.QueueUserWorkItem(delegate { OverlayWin32Helper.FocusLocalAsync(_bridge, wid, gx, gy); });
        }

        public void CloseForFeatureOff()
        {
            if (_closing) return;
            _closing = true;
            try { if (_timer != null) _timer.Dispose(); } catch { }
            try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
            if (!IsDisposed) { try { Close(); } catch { } }
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_closing)
            {
                _closing = true;
                try { if (_timer != null) _timer.Dispose(); } catch { }
                try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
                Action h = ClosedByUser;
                if (h != null) BeginInvoke(h);
            }
            if (_bmp != null) { try { _bmp.Dispose(); } catch { } _bmp = null; }
        }
    }
}
