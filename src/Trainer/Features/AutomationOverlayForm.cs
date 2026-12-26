using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-②：自动化覆盖层（严格只读逻辑信号网络与异常连接诊断，绝不写入信号）
    internal sealed class AutomationOverlayForm : Form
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

        UiBadge _badgeReadOnly, _badgeSummary;
        ComboBox _cboWorld;
        UiCheck _chkOnlyAnomaly, _chkTopMost, _chkAlpha;
        UiButton _btnRefresh, _btnJump, _btnClose;
        PictureBox _picAuto;
        ListBox _lstNets;
        TextBox _txtNetDetail;

        int _selectedWorldId = -1;
        int _highlightNetId = -1;
        int _hoverNetId = -1;
        readonly Dictionary<int, int> _cellNet = new Dictionary<int, int>();
        AutomationSnapshot _snap;
        Bitmap _bmp;
        string _lastPollErr;
        readonly List<OverlayWorldSummary> _knownWorlds = new List<OverlayWorldSummary>();

        OverlayChipButton _btnHeaderAlpha, _btnHeaderClose;
        double[] _alphaStops = { 1.0, 0.85, 0.68, 0.52 };
        int _alphaIdx = 1;
        public event Action ClosedByUser;

        public AutomationOverlayForm(Bridge bridge, Action<string> log, Func<int> getGamePid = null)
        {
            _bridge = bridge;
            _log = log;
            _getGamePid = getGamePid;

            Text = "自动化信号浮窗 · 只读信号诊断（工坊功能）";
            ClientSize = new Size(920, 648);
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
            float dpiScale = DpiHelper.GetDpiScale(this);
            if (dpiScale > 1.01f) _lstNets.ItemHeight = (int)Math.Round(24 * dpiScale);
            _topGuard = new OverlayTopMostGuard(this, () => _getGamePid != null ? _getGamePid() : 0, false);

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, 150, 750);
                if (_log != null) _log("[工坊] 自动化信号浮窗已打开（只读逻辑网诊断）");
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
                Text = "自动化信号浮窗 · 信号诊断",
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
                if (_chkAlpha != null) _chkAlpha.Checked = (op < 0.99);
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
                Size = new Size(888, 84),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeReadOnly = new UiBadge
            {
                Text = "只读信号诊断 · 绝不写入任何逻辑信号",
                ForeColor = C(ACC),
                BackColor = C(ACC_BG),
                BorderColor = C(ACC_BD),
                Font = _fontSmall,
                Location = new Point(12, 11),
                Size = new Size(256, 26)
            };
            gTop.Controls.Add(_badgeReadOnly);

            gTop.Controls.Add(new Label
            {
                Text = "星球",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Location = new Point(276, 14),
                Size = new Size(38, 22)
            });

            _cboWorld = new ComboBox
            {
                Location = new Point(316, 11),
                Size = new Size(186, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboWorld.Items.Add("当前活动星球");
            _cboWorld.SelectedIndex = 0;
            _cboWorld.SelectedIndexChanged += (s, e) => OnWorldChanged();
            gTop.Controls.Add(_cboWorld);

            _badgeSummary = new UiBadge
            {
                Text = "网络 0 · 异常 0",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(512, 11),
                Size = new Size(126, 26)
            };
            gTop.Controls.Add(_badgeSummary);

            _btnRefresh = Btn("刷新", 744, 10, 64, 28);
            _btnRefresh.Click += (s, e) => ThreadPool.QueueUserWorkItem(Poll, null);
            gTop.Controls.Add(_btnRefresh);

            _btnClose = Btn("关闭", 814, 10, 62, 28);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);

            _chkOnlyAnomaly = new UiCheck
            {
                Text = "仅高亮异常网络",
                ForeColor = C(WARN),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(14, 49),
                Size = new Size(148, 22)
            };
            _chkOnlyAnomaly.CheckedChanged += (s, e) => RedrawCurrent();
            gTop.Controls.Add(_chkOnlyAnomaly);

            _chkTopMost = new UiCheck
            {
                Text = "窗口置顶",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(176, 49),
                Size = new Size(104, 22)
            };
            _chkTopMost.CheckedChanged += (s, e) =>
            {
                TopMost = _chkTopMost.Checked;
                if (_topGuard != null) _topGuard.Enabled = _chkTopMost.Checked;
            };
            gTop.Controls.Add(_chkTopMost);

            _chkAlpha = new UiCheck
            {
                Text = "半透明显示",
                Checked = true,
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(292, 49),
                Size = new Size(116, 22)
            };
            _chkAlpha.CheckedChanged += (s, e) =>
            {
                double op = _chkAlpha.Checked ? _alphaStops[_alphaIdx == 0 ? 2 : _alphaIdx] : 1.0;
                Opacity = op;
                if (_btnHeaderAlpha != null) _btnHeaderAlpha.Text = "透" + ((int)Math.Round(op * 100)).ToString(CultureInfo.InvariantCulture) + "%";
            };
            gTop.Controls.Add(_chkAlpha);

            gTop.Controls.Add(new Label
            {
                Text = "鼠标悬停高亮 · 双击地图或列表跳镜头",
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(420, 49),
                Size = new Size(456, 22),
                AutoEllipsis = true
            });
            Controls.Add(gTop);

            UiCard gLeft = new UiCard
            {
                Text = "信号网络拓扑（绿=激活 红=未激活 蓝=信号线组 琥珀=异常 · 方块=发送端 圆点=接收端）",
                Location = new Point(16, 130),
                Size = new Size(572, 480),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _picAuto = new PictureBox
            {
                Location = new Point(12, 30),
                Size = new Size(548, 438),
                BackColor = C(0x0E1118),
                SizeMode = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle
            };
            _picAuto.DoubleClick += OnAutoDoubleClick;
            _picAuto.MouseMove += OnAutoMouseMove;
            _picAuto.MouseLeave += (s, e) =>
            {
                if (_hoverNetId != -1) { _hoverNetId = -1; RedrawCurrent(); }
            };
            gLeft.Controls.Add(_picAuto);
            Controls.Add(gLeft);

            UiCard gRight = new UiCard
            {
                Text = "网络与异常诊断清单（双击跳镜头）",
                Location = new Point(598, 130),
                Size = new Size(306, 480),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _lstNets = new ListBox
            {
                Location = new Point(12, 30),
                Size = new Size(282, 310),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 24,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstNets.DrawItem += DrawNetItem;
            _lstNets.SelectedIndexChanged += (s, e) => OnNetSelected();
            _lstNets.DoubleClick += (s, e) => JumpSelectedNet();
            gRight.Controls.Add(_lstNets);

            _txtNetDetail = new TextBox
            {
                Location = new Point(12, 348),
                Size = new Size(282, 82),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = C(BG),
                ForeColor = C(0xC9D2DF),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontSmall,
                Text = "点选上方任意信号网络可在左图高亮显示，并查看输出源、接收端与异常说明。"
            };
            gRight.Controls.Add(_txtNetDetail);

            _btnJump = Btn("定位游戏镜头到选中网络", 12, 438, 282, 30);
            _btnJump.Click += (s, e) => JumpSelectedNet();
            gRight.Controls.Add(_btnJump);
            Controls.Add(gRight);

            Controls.Add(new Label
            {
                Text = "仅读取 Game.logicCircuitSystem 网络状态；检测缺输入源、悬空线、信号过载与互斥输出混接，零修改游戏逻辑。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 618),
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

        void OnWorldChanged()
        {
            if (_suppressUi) return;
            int idx = _cboWorld.SelectedIndex;
            _selectedWorldId = idx <= 0 ? -1 : _knownWorlds[idx - 1].Id;
            _highlightNetId = -1;
            ThreadPool.QueueUserWorkItem(Poll, null);
        }

        void OnNetSelected()
        {
            if (_suppressUi) return;
            AutomationNetworkDto n = _lstNets.SelectedItem as AutomationNetworkDto;
            if (n == null)
            {
                _highlightNetId = -1;
                return;
            }
            _highlightNetId = n.NetId;
            UpdateNetDetail(n);
            RedrawCurrent();
        }

        void UpdateNetDetail(AutomationNetworkDto n)
        {
            if (n == null) return;
            List<string> senderLabels = new List<string>();
            for (int i = 0; i < n.Senders.Count && i < 6; i++)
            {
                AutoPoint p = n.Senders[i];
                senderLabels.Add(string.Format(CultureInfo.InvariantCulture, "{0}({1},{2})={3}", string.IsNullOrEmpty(p.Name) ? "发送端" : p.Name, p.X, p.Y, p.Value));
            }
            if (n.Senders.Count > 6) senderLabels.Add("…");

            List<string> recvLabels = new List<string>();
            for (int i = 0; i < n.Receivers.Count && i < 6; i++)
            {
                AutoPoint p = n.Receivers[i];
                recvLabels.Add(string.Format(CultureInfo.InvariantCulture, "{0}({1},{2})", string.IsNullOrEmpty(p.Name) ? "接收端" : p.Name, p.X, p.Y));
            }
            if (n.Receivers.Count > 6) recvLabels.Add("…");

            _txtNetDetail.Text = string.Format(CultureInfo.InvariantCulture,
                "网络 #{0}（输出={1} · {2} 位 · {3} 格线）\r\n诊断：{4}\r\n发送({5})：{6}\r\n接收({7})：{8}",
                n.NetId, n.OutputValue, n.BitsUsed, n.WireCount,
                n.HasAnomaly ? n.AnomalyText : "正常",
                n.Senders.Count, senderLabels.Count > 0 ? string.Join("，", senderLabels.ToArray()) : "无",
                n.Receivers.Count, recvLabels.Count > 0 ? string.Join("，", recvLabels.ToArray()) : "无");
        }

        void JumpSelectedNet()
        {
            AutomationNetworkDto n = _lstNets.SelectedItem as AutomationNetworkDto;
            if (n == null || _snap == null || n.FocusX < 0 || n.FocusY < 0) return;
            int wid = _snap.WorldId;
            int fx = n.FocusX, fy = n.FocusY;
            ThreadPool.QueueUserWorkItem(delegate { OverlayWin32Helper.FocusLocalAsync(_bridge, wid, fx, fy); });
        }

        void OnAutoDoubleClick(object sender, EventArgs e)
        {
            Point pt = _picAuto.PointToClient(Cursor.Position);
            int gx, gy;
            if (!TryClientToCell(pt, out gx, out gy)) return;
            int wid = _snap.WorldId;
            ThreadPool.QueueUserWorkItem(delegate { OverlayWin32Helper.FocusLocalAsync(_bridge, wid, gx, gy); });
        }

        void Poll(object state)
        {
            if (_closing || _bridge == null || IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                string path = OverlayWin32Helper.BuildSnapshotPath("overlay_auto.onia");
                string err;
                string resp = _bridge.RunHelperCmd(
                    string.Format(CultureInfo.InvariantCulture, "AUTOSNAP {0}|{1}", _selectedWorldId, path),
                    out err, 2500);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                if (resp != null && (resp.StartsWith("autosnap|", StringComparison.Ordinal) || resp.StartsWith("OK autosnap|", StringComparison.Ordinal)))
                {
                    AutomationSnapshot snap = OverlayData.ReadAutoSnapshot(path);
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
            _badgeSummary.Text = "采样失败";
            _badgeSummary.ForeColor = C(WARN);
            if (!string.Equals(_lastPollErr, msg, StringComparison.Ordinal))
            {
                _lastPollErr = msg;
                _txtNetDetail.Text = "自动化网络读取失败：" + msg;
                if (_log != null) _log("[工坊] 自动化信号浮窗采样失败：" + msg);
            }
        }

        void ApplySnapshot(AutomationSnapshot snap)
        {
            if (_closing || IsDisposed || snap == null) return;
            _lastPollErr = null;
            _snap = snap;

            _cellNet.Clear();
            for (int i = 0; i < snap.Networks.Count; i++)
            {
                AutomationNetworkDto n = snap.Networks[i];
                for (int k = 0; k < n.Wires.Count; k++) _cellNet[n.Wires[k].Y * snap.WorldW + n.Wires[k].X] = n.NetId;
                for (int k = 0; k < n.Senders.Count; k++) _cellNet[n.Senders[k].Y * snap.WorldW + n.Senders[k].X] = n.NetId;
                for (int k = 0; k < n.Receivers.Count; k++) _cellNet[n.Receivers[k].Y * snap.WorldW + n.Receivers[k].X] = n.NetId;
            }

            int anomCnt = 0;
            for (int i = 0; i < snap.Networks.Count; i++)
                if (snap.Networks[i].HasAnomaly) anomCnt++;

            _badgeSummary.Text = string.Format(CultureInfo.InvariantCulture, "网络 {0} · 异常 {1}", snap.Networks.Count, anomCnt);
            _badgeSummary.ForeColor = anomCnt > 0 ? C(WARN) : C(SUB);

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

                List<AutomationNetworkDto> sorted = new List<AutomationNetworkDto>(snap.Networks);
                sorted.Sort((a, b) =>
                {
                    int ap = (a.HasAnomaly ? 1 : 0);
                    int bp = (b.HasAnomaly ? 1 : 0);
                    if (ap != bp) return bp.CompareTo(ap);
                    return a.NetId.CompareTo(b.NetId);
                });

                int prevTop = _lstNets.TopIndex;
                _lstNets.BeginUpdate();
                _lstNets.SelectedIndex = -1;
                _lstNets.Items.Clear();
                int sel = -1;
                for (int i = 0; i < sorted.Count; i++)
                {
                    _lstNets.Items.Add(sorted[i]);
                    if (_highlightNetId >= 0 && sorted[i].NetId == _highlightNetId) sel = i;
                }
                if (sel >= 0)
                {
                    _lstNets.SelectedIndex = sel;
                    UpdateNetDetail(sorted[sel]);
                }
                else
                {
                    _highlightNetId = -1;
                }
                if (prevTop >= 0 && prevTop < _lstNets.Items.Count) _lstNets.TopIndex = prevTop;
                _lstNets.EndUpdate();
            }
            finally
            {
                _suppressUi = false;
            }

            RedrawCurrent();
        }

        void RedrawCurrent()
        {
            if (_snap == null) return;
            Bitmap next = OverlayData.RenderAutoBitmap(_snap, _picAuto.ClientSize.Width, _picAuto.ClientSize.Height, _highlightNetId, _chkOnlyAnomaly.Checked, _hoverNetId);
            Bitmap prev = _bmp;
            _bmp = next;
            _picAuto.Image = next;
            if (prev != null) { try { prev.Dispose(); } catch { } }
        }

        bool TryClientToCell(Point pt, out int gx, out int gy)
        {
            gx = -1; gy = -1;
            if (_snap == null || _bmp == null || _snap.WorldW <= 0 || _snap.WorldH <= 0) return false;
            if (_picAuto.ClientSize.Width <= 0 || _picAuto.ClientSize.Height <= 0) return false;
            float cw = _picAuto.ClientSize.Width, ch = _picAuto.ClientSize.Height;
            float iw = _bmp.Width, ih = _bmp.Height;
            float zScale = Math.Min(cw / iw, ch / ih);
            float rw = iw * zScale, rh = ih * zScale;
            float zox = (cw - rw) * 0.5f, zoy = (ch - rh) * 0.5f;
            float ix = (pt.X - zox) / zScale;
            float iy = (pt.Y - zoy) / zScale;

            float pad = 10f;
            float scale = Math.Min((iw - pad * 2f) / _snap.WorldW, (ih - pad * 2f) / _snap.WorldH);
            if (scale <= 0f) return false;
            float ox = (iw - _snap.WorldW * scale) * 0.5f;
            float oy = (ih - _snap.WorldH * scale) * 0.5f;
            int cx = (int)Math.Floor((ix - ox) / scale);
            int cy = _snap.WorldH - 1 - (int)Math.Floor((iy - oy) / scale);
            if (cx < 0 || cx >= _snap.WorldW || cy < 0 || cy >= _snap.WorldH) return false;
            gx = cx; gy = cy;
            return true;
        }

        void OnAutoMouseMove(object sender, MouseEventArgs e)
        {
            int gx, gy;
            int next = -1;
            if (TryClientToCell(e.Location, out gx, out gy))
            {
                int key = gy * _snap.WorldW + gx;
                if (!_cellNet.TryGetValue(key, out next)) next = -1;
            }
            if (next == _hoverNetId) return;
            _hoverNetId = next;
            RedrawCurrent();
        }

        void DrawNetItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstNets.Items.Count) return;
            AutomationNetworkDto n = _lstNets.Items[e.Index] as AutomationNetworkDto;
            if (n == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            Color fg = n.HasAnomaly ? C(WARN) : (n.OutputValue > 0 ? C(ACC) : C(TXT));
            TextRenderer.DrawText(e.Graphics, n.ToString(), _fontSmall,
                new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 8, e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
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
