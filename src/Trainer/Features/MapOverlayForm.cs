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
        PictureBox _picMap;
        ListBox _lstGeysers, _lstDupes;
        Label _lblHover;

        int _selectedWorldId = -1;
        MapSnapshot _snap;
        Bitmap _bmp;
        string _lastPollErr;
        readonly List<OverlayWorldSummary> _knownWorlds = new List<OverlayWorldSummary>();

        public event Action ClosedByUser;

        public MapOverlayForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;

            Text = "实时地图覆盖 · 只读总览与跳转（工坊功能）";
            ClientSize = new Size(920, 640);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUi();
            DpiHelper.ScaleLayout(this);

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, 150, 1000);
                if (_log != null) _log("[工坊] 实时地图覆盖已打开（1 Hz 刷新）");
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 10),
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
            _cboMode.SelectedIndexChanged += (s, e) => RedrawCurrent();
            gTop.Controls.Add(_cboMode);

            _badgeCounts = new UiBadge
            {
                Text = "泉0 人0",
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
            _chkTopMost.CheckedChanged += (s, e) => TopMost = _chkTopMost.Checked;
            gTop.Controls.Add(_chkTopMost);

            _lblHover = new Label
            {
                Text = "鼠标悬停看坐标/温度 · 双击地图任意格或右侧条目跳镜头",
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
                Text = "实时地形缩略图（左键双击地图格直接聚焦游戏镜头）",
                Location = new Point(16, 104),
                Size = new Size(608, 498),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _picMap = new PictureBox
            {
                Location = new Point(12, 30),
                Size = new Size(584, 456),
                BackColor = C(0x0C0E14),
                SizeMode = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle
            };
            _picMap.MouseMove += OnMapMouseMove;
            _picMap.DoubleClick += OnMapDoubleClick;
            gLeft.Controls.Add(_picMap);
            Controls.Add(gLeft);

            UiCard gRight = new UiCard
            {
                Text = "星球目标列表（双击条目跳镜头）",
                Location = new Point(634, 104),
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
                Location = new Point(16, 610),
                Size = new Size(888, 20),
                AutoEllipsis = true
            });
            FormClosing += OnFormClosing;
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
                if (_log != null) _log("[工坊] 全图覆盖层采样失败：" + msg);
            }
        }

        void ApplySnapshot(MapSnapshot snap)
        {
            if (_closing || IsDisposed || snap == null) return;
            _lastPollErr = null;
            _snap = snap;
            _badgeWorld.ForeColor = C(ACC);
            _badgeWorld.Text = string.Format(CultureInfo.InvariantCulture, "{0} ({1}x{2})", snap.WorldName, snap.WorldW, snap.WorldH);
            _badgeCounts.Text = string.Format(CultureInfo.InvariantCulture, "泉{0} 人{1}", snap.Geysers.Count, snap.Dupes.Count);

            _suppressUi = true;
            try
            {
                if (snap.Worlds.Count != _knownWorlds.Count)
                {
                    _knownWorlds.Clear();
                    _knownWorlds.AddRange(snap.Worlds);
                    _cboWorld.Items.Clear();
                    _cboWorld.Items.Add("当前活动星球");
                    for (int i = 0; i < _knownWorlds.Count; i++) _cboWorld.Items.Add(_knownWorlds[i].ToString());
                    _cboWorld.SelectedIndex = _selectedWorldId < 0 ? 0 : Math.Max(0, _knownWorlds.FindIndex(w => w.Id == _selectedWorldId) + 1);
                }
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

        void RedrawCurrent()
        {
            if (_snap == null) return;
            MapViewMode mode = (MapViewMode)Math.Max(0, _cboMode.SelectedIndex);
            Bitmap next = OverlayData.RenderMapBitmap(_snap, mode, _chkDupes.Checked, _chkGeysers.Checked);
            Bitmap prev = _bmp;
            _bmp = next;
            _picMap.Image = next;
            if (prev != null) { try { prev.Dispose(); } catch { } }
        }

        bool TryPickCell(Point pt, out int gx, out int gy)
        {
            gx = -1; gy = -1;
            if (_snap == null || _bmp == null || _picMap.ClientSize.Width <= 0 || _picMap.ClientSize.Height <= 0)
                return false;
            float cw = _picMap.ClientSize.Width, ch = _picMap.ClientSize.Height;
            float iw = _bmp.Width, ih = _bmp.Height;
            float scale = Math.Min(cw / iw, ch / ih);
            float rw = iw * scale, rh = ih * scale;
            float ox = (cw - rw) * 0.5f, oy = (ch - rh) * 0.5f;
            float nx = (pt.X - ox) / rw;
            float ny = (pt.Y - oy) / rh;
            if (nx < 0f || nx >= 1f || ny < 0f || ny >= 1f) return false;
            int sx = Math.Min(_snap.SampleW - 1, (int)(nx * _snap.SampleW));
            int sy = Math.Min(_snap.SampleH - 1, _snap.SampleH - 1 - (int)(ny * _snap.SampleH));
            gx = Math.Min(_snap.WorldW - 1, sx * _snap.Step);
            gy = Math.Min(_snap.WorldH - 1, sy * _snap.Step);
            return true;
        }

        void OnMapMouseMove(object sender, MouseEventArgs e)
        {
            int gx, gy;
            if (!TryPickCell(e.Location, out gx, out gy)) return;
            int sx = gx / _snap.Step, sy = gy / _snap.Step;
            int si = sy * _snap.SampleW + sx;
            if (si < 0 || si >= _snap.TempC.Length) return;
            string rev = _snap.Revealed[si] != 0 ? "已探索" : "未探索";
            _lblHover.Text = string.Format(CultureInfo.InvariantCulture, "({0}, {1}) · {2} · {3:0.#}℃", gx, gy, rev, _snap.TempC[si]);
        }

        void OnMapDoubleClick(object sender, EventArgs e)
        {
            Point pt = _picMap.PointToClient(Cursor.Position);
            int gx, gy;
            if (TryPickCell(pt, out gx, out gy)) JumpTo(gx, gy);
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
            if (!IsDisposed) { try { Close(); } catch { } }
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_closing)
            {
                _closing = true;
                try { if (_timer != null) _timer.Dispose(); } catch { }
                Action h = ClosedByUser;
                if (h != null) BeginInvoke(h);
            }
            if (_bmp != null) { try { _bmp.Dispose(); } catch { } _bmp = null; }
        }
    }
}
