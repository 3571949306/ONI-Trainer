using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-②：气体覆盖层（2-4 Hz 降采样读取当前星球气体分布、气压与温度）
    internal sealed class GasOverlayForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;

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

        UiBadge _badgeState;
        ComboBox _cboWorld, _cboMode, _cboFilter, _cboHz, _cboStep;
        UiCheck _chkTopMost, _chkAlpha, _chkClickThrough;
        UiButton _btnRefresh, _btnClose;
        OverlayCanvas _canvas;
        OverlayLegend _legend;
        ListBox _lstTotals;
        Label _lblHover, _lblHint;

        int _selectedWorldId = -1;
        string _selectedElemFilter = "";
        int _step = 2;
        GasSnapshot _snap;
        Bitmap _bmp;
        string _lastPollErr;
        readonly List<OverlayWorldSummary> _knownWorlds = new List<OverlayWorldSummary>();
        readonly Dictionary<string, string> _filterOptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> _lastFilterLabels = new List<string>();

        OverlayChipButton _btnHeaderAlpha, _btnHeaderClose;
        double[] _alphaStops = { 1.0, 0.82, 0.68, 0.50 };
        int _alphaIdx = 1;
        public event Action ClosedByUser;

        public GasOverlayForm(Bridge bridge, Action<string> log, Func<int> getGamePid = null)
        {
            _bridge = bridge;
            _log = log;
            _getGamePid = getGamePid;

            Text = "气体分布浮窗 · 只读压力与温度（工坊功能）";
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
            if (dpiScale > 1.01f) _lstTotals.ItemHeight = (int)Math.Round(24 * dpiScale);
            _topGuard = new OverlayTopMostGuard(this, () => _getGamePid != null ? _getGamePid() : 0, false);

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, 150, 400);
                if (_log != null) _log("[工坊] 气体分布浮窗已打开（2.5 Hz 只读采样）");
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            // ---------- 自定义暗色半透明顶栏 ----------
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(920, 28), BackColor = C(0x161A22), Cursor = Cursors.SizeAll };
            Panel hdrLine = new Panel { Location = new Point(0, 27), Size = new Size(920, 1), BackColor = C(0x2C3442) };
            Panel dot = new Panel { Location = new Point(12, 10), Size = new Size(8, 8), BackColor = C(ACC), Cursor = Cursors.SizeAll };
            Label hdrTitle = new Label
            {
                Text = "气体分布浮窗 · 压力与温度",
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

            // ---------- 顶部工具栏 ----------
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 38),
                Size = new Size(888, 90),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _badgeState = new UiBadge
            {
                Text = "等待采样",
                ForeColor = C(ACC),
                BackColor = C(ACC_BG),
                BorderColor = C(ACC_BD),
                Font = _fontSmall,
                Location = new Point(12, 11),
                Size = new Size(164, 26)
            };
            gTop.Controls.Add(_badgeState);

            gTop.Controls.Add(MakeLbl("星球", 184, 14, 38, TXT));
            _cboWorld = MakeCombo(224, 11, 148);
            _cboWorld.Items.Add("当前活动星球");
            _cboWorld.SelectedIndex = 0;
            _cboWorld.SelectedIndexChanged += (s, e) => OnWorldSelectionChanged();
            gTop.Controls.Add(_cboWorld);

            gTop.Controls.Add(MakeLbl("视图", 380, 14, 38, TXT));
            _cboMode = MakeCombo(420, 11, 134);
            _cboMode.Items.AddRange(new object[] { "按气体元素", "按气压分布", "按气体温度", "按氧气含量" });
            _cboMode.SelectedIndex = 0;
            _cboMode.SelectedIndexChanged += (s, e) => { UpdateLegend(); RedrawCurrent(); };
            gTop.Controls.Add(_cboMode);

            gTop.Controls.Add(MakeLbl("筛选", 562, 14, 38, TXT));
            _cboFilter = MakeCombo(602, 11, 130);
            _cboFilter.Items.Add("全部气体");
            _cboFilter.SelectedIndex = 0;
            _cboFilter.SelectedIndexChanged += (s, e) => OnFilterSelectionChanged();
            gTop.Controls.Add(_cboFilter);

            _btnRefresh = Btn("立即刷新", 740, 10, 74, 28, false);
            _btnRefresh.Click += (s, e) => ThreadPool.QueueUserWorkItem(Poll, null);
            gTop.Controls.Add(_btnRefresh);

            _btnClose = Btn("关闭", 820, 10, 56, 28, false);
            _btnClose.Click += (s, e) => Close();
            gTop.Controls.Add(_btnClose);

            gTop.Controls.Add(MakeLbl("刷新率", 14, 52, 52, SUB));
            _cboHz = MakeCombo(70, 49, 110);
            _cboHz.Items.AddRange(new object[] { "4 Hz (快)", "2.5 Hz (推荐)", "1 Hz (省资源)" });
            _cboHz.SelectedIndex = 1;
            _cboHz.SelectedIndexChanged += (s, e) => UpdateTimerPeriod();
            gTop.Controls.Add(_cboHz);

            gTop.Controls.Add(MakeLbl("精度", 184, 52, 38, SUB));
            _cboStep = MakeCombo(224, 49, 96);
            _cboStep.Items.AddRange(new object[] { "每格 (最细)", "隔 1 格", "隔 3 格 (省)" });
            _cboStep.SelectedIndex = 1;
            _cboStep.SelectedIndexChanged += (s, e) =>
            {
                _step = CurrentStep();
                ThreadPool.QueueUserWorkItem(Poll, null);
            };
            gTop.Controls.Add(_cboStep);

            _chkTopMost = new UiCheck { Text = "窗口置顶", ForeColor = C(TXT), BackColor = C(CARD), Font = _fontReg, Location = new Point(328, 51), Size = new Size(104, 22) };
            _chkTopMost.CheckedChanged += (s, e) =>
            {
                TopMost = _chkTopMost.Checked;
                if (_topGuard != null) _topGuard.Enabled = _chkTopMost.Checked;
            };
            gTop.Controls.Add(_chkTopMost);

            _chkAlpha = new UiCheck { Text = "半透明显示", Checked = true, ForeColor = C(TXT), BackColor = C(CARD), Font = _fontReg, Location = new Point(440, 51), Size = new Size(116, 22) };
            _chkAlpha.CheckedChanged += (s, e) =>
            {
                double op = _chkAlpha.Checked ? _alphaStops[_alphaIdx == 0 ? 2 : _alphaIdx] : 1.0;
                Opacity = op;
                if (_btnHeaderAlpha != null) _btnHeaderAlpha.Text = "透" + ((int)Math.Round(op * 100)).ToString(CultureInfo.InvariantCulture) + "%";
            };
            gTop.Controls.Add(_chkAlpha);

            _chkClickThrough = new UiCheck { Text = "点击穿透", ForeColor = C(SUB), BackColor = C(CARD), Font = _fontReg, Location = new Point(564, 51), Size = new Size(104, 22) };
            _chkClickThrough.CheckedChanged += (s, e) => OverlayWin32Helper.SetClickThrough(this, _chkClickThrough.Checked);
            gTop.Controls.Add(_chkClickThrough);

            _lblHover = new Label
            {
                Text = "悬停看气体 · 滚轮缩放 · 双击跳镜头",
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(676, 51),
                Size = new Size(200, 22),
                AutoEllipsis = true
            };
            gTop.Controls.Add(_lblHover);
            Controls.Add(gTop);

            // ---------- 左侧实时气体图 ----------
            UiCard gLeft = new UiCard
            {
                Text = "降采样实时气体分布（滚轮缩放 · 拖动平移 · 双击定位游戏镜头）",
                Location = new Point(16, 136),
                Size = new Size(608, 474),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _canvas = new OverlayCanvas
            {
                Location = new Point(12, 30),
                Size = new Size(584, 432),
                BackColor = C(0x0A0B0F)
            };
            _canvas.HoverImageCell += OnCanvasHover;
            _canvas.ImageCellDoubleClick += OnCanvasDoubleClick;
            gLeft.Controls.Add(_canvas);
            Controls.Add(gLeft);

            // ---------- 右侧气体总览与图例 ----------
            UiCard gRight = new UiCard
            {
                Text = "当前星球气体 / 液体总量排行",
                Location = new Point(634, 136),
                Size = new Size(270, 474),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(ACC),
                Font = _fontCardTitle
            };

            _lstTotals = new ListBox
            {
                Location = new Point(12, 30),
                Size = new Size(246, 344),
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 24,
                IntegralHeight = false,
                Font = _fontSmall
            };
            _lstTotals.DrawItem += DrawTotalItem;
            gRight.Controls.Add(_lstTotals);

            _legend = new OverlayLegend
            {
                Location = new Point(12, 380),
                Size = new Size(246, 84),
                BackColor = C(CARD)
            };
            gRight.Controls.Add(_legend);
            Controls.Add(gRight);

            _lblHint = new Label
            {
                Text = "只读采样，绝不改写任何游戏格子或气压数据；点击右上角「关闭」或主窗第 5 页开关即可立即停止后台采集。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(16, 618),
                Size = new Size(888, 20),
                AutoEllipsis = true
            };
            Controls.Add(_lblHint);
            FormClosing += OnFormClosing;
            UpdateLegend();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(C(BORDER), 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        void UpdateLegend()
        {
            if (_legend == null) return;
            int mode = _cboMode != null ? Math.Max(0, _cboMode.SelectedIndex) : 0;
            if (mode == (int)GasViewMode.ByPressure)
            {
                _legend.SetScale("气压（kg/格）", "", OverlayScales.Pressure,
                    new float[] { 0f, 0.2f, 1f, 2f, 3.5f, 5f, 10f },
                    "仅气体格参与着色；液体与固体按元素色显示");
            }
            else if (mode == (int)GasViewMode.ByTemperature)
            {
                _legend.SetScale("气体温度（℃）", "", OverlayScales.Temperature,
                    new float[] { -80f, -40f, 0f, 22f, 45f, 80f, 150f, 400f, 1400f },
                    "≥1400 ℃ 统一显示为最深色");
            }
            else if (mode == (int)GasViewMode.ByOxygen)
            {
                _legend.SetScale("氧气含量（kg/格）", "", OverlayScales.Oxygen,
                    new float[] { 0f, 0.2f, 1f, 2f, 4f },
                    "按氧气/污染氧质量分级，非游戏可呼吸判定");
            }
            else
            {
                _legend.SetScale("元素着色", "", null, null,
                    "气体按元素原色并随质量提亮；液体按元素色，固体压暗作背景；近黑=未探索，蓝灰=真空");
            }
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

        UiButton Btn(string t, int x, int y, int w, int h, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = accent ? C(ACC) : C(0x2A3140);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            return b;
        }

        void UpdateTimerPeriod()
        {
            if (_timer == null || _closing) return;
            int ms = _cboHz.SelectedIndex == 0 ? 250 : (_cboHz.SelectedIndex == 2 ? 1000 : 400);
            try { _timer.Change(ms, ms); } catch { }
        }

        void OnWorldSelectionChanged()
        {
            if (_suppressUi) return;
            int idx = _cboWorld.SelectedIndex;
            _selectedWorldId = idx <= 0 ? -1 : (_knownWorlds[idx - 1].Id);
            ThreadPool.QueueUserWorkItem(Poll, null);
        }

        void OnFilterSelectionChanged()
        {
            if (_suppressUi) return;
            int idx = _cboFilter.SelectedIndex;
            if (idx <= 0)
            {
                _selectedElemFilter = "";
            }
            else
            {
                string key = _cboFilter.Items[idx].ToString();
                string eid;
                _selectedElemFilter = _filterOptions.TryGetValue(key, out eid) ? eid : "";
            }
            RedrawCurrent();
        }

        void Poll(object state)
        {
            if (_closing || _bridge == null || IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                string path = OverlayWin32Helper.BuildSnapshotPath("overlay_gas.onig");
                int wid = _selectedWorldId;
                int step = _step;
                string err;
                string resp = _bridge.RunHelperCmd(
                    string.Format(CultureInfo.InvariantCulture, "GASSNAP {0}|{1}|{2}", wid, step, path),
                    out err, 2500);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                if (resp != null && (resp.StartsWith("gassnap|", StringComparison.Ordinal) || resp.StartsWith("OK gassnap|", StringComparison.Ordinal)))
                {
                    GasSnapshot snap = OverlayData.ReadGasSnapshot(path);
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
            _badgeState.Text = "采样失败";
            _badgeState.ForeColor = C(WARN);
            _lblHover.Text = msg;
            if (!string.Equals(_lastPollErr, msg, StringComparison.Ordinal))
            {
                _lastPollErr = msg;
                if (_log != null) _log("[工坊] 气体分布浮窗采样失败：" + msg);
            }
        }

        void ApplySnapshot(GasSnapshot snap)
        {
            if (_closing || IsDisposed || snap == null) return;
            _lastPollErr = null;
            _snap = snap;
            _badgeState.ForeColor = C(ACC);
            _badgeState.Text = string.Format(CultureInfo.InvariantCulture, "{0} · 气 {1} / 液 {2}",
                snap.WorldName, snap.Totals.Count, snap.LiquidTotals.Count);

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

                List<string> nextLabels = new List<string>();
                Dictionary<string, string> nextMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < snap.Totals.Count; i++)
                {
                    GasTotalEntry gt = snap.Totals[i];
                    string lbl = gt.ElemName;
                    if (!nextMap.ContainsKey(lbl))
                    {
                        nextMap[lbl] = gt.ElemId;
                        nextLabels.Add(lbl);
                    }
                }
                bool filterListChanged = nextLabels.Count != _lastFilterLabels.Count;
                if (!filterListChanged)
                {
                    for (int i = 0; i < nextLabels.Count; i++)
                    {
                        if (!string.Equals(nextLabels[i], _lastFilterLabels[i], StringComparison.Ordinal))
                        {
                            filterListChanged = true;
                            break;
                        }
                    }
                }
                if (filterListChanged && !_cboFilter.DroppedDown)
                {
                    string prevText = _cboFilter.SelectedItem != null ? _cboFilter.SelectedItem.ToString() : "全部气体";
                    _filterOptions.Clear();
                    _lastFilterLabels.Clear();
                    _cboFilter.Items.Clear();
                    _cboFilter.Items.Add("全部气体");
                    int selF = 0;
                    for (int i = 0; i < nextLabels.Count; i++)
                    {
                        string lbl = nextLabels[i];
                        _filterOptions[lbl] = nextMap[lbl];
                        _lastFilterLabels.Add(lbl);
                        _cboFilter.Items.Add(lbl);
                        if (string.Equals(lbl, prevText, StringComparison.Ordinal)) selF = _cboFilter.Items.Count - 1;
                    }
                    _cboFilter.SelectedIndex = selF;
                    // FO-05：列表重建处于 _suppressUi 内，事件不会回写筛选模型；这里同步 _selectedElemFilter 与选中项
                    // （旧筛选不存在时 selF=0=全部气体，必须清空筛选，否则渲染继续压暗其它气体）
                    if (selF <= 0)
                    {
                        _selectedElemFilter = "";
                    }
                    else
                    {
                        string eidSel;
                        string selLbl = _cboFilter.Items[selF] != null ? _cboFilter.Items[selF].ToString() : "";
                        _selectedElemFilter = _filterOptions.TryGetValue(selLbl, out eidSel) ? eidSel : "";
                    }
                }
            }
            finally
            {
                _suppressUi = false;
            }

            GasTotalEntry prevSel = _lstTotals.SelectedItem as GasTotalEntry;
            string prevElemId = prevSel != null ? prevSel.ElemId : null;
            bool prevLiquid = prevSel != null && prevSel.IsLiquid;
            int prevTop = _lstTotals.TopIndex;
            _lstTotals.BeginUpdate();
            _lstTotals.Items.Clear();
            int nextSel = -1;
            for (int i = 0; i < snap.Totals.Count; i++)
            {
                _lstTotals.Items.Add(snap.Totals[i]);
                if (prevElemId != null && !prevLiquid && string.Equals(snap.Totals[i].ElemId, prevElemId, StringComparison.OrdinalIgnoreCase))
                    nextSel = _lstTotals.Items.Count - 1;
            }
            for (int i = 0; i < snap.LiquidTotals.Count; i++)
            {
                _lstTotals.Items.Add(snap.LiquidTotals[i]);
                if (prevElemId != null && prevLiquid && string.Equals(snap.LiquidTotals[i].ElemId, prevElemId, StringComparison.OrdinalIgnoreCase))
                    nextSel = _lstTotals.Items.Count - 1;
            }
            if (nextSel >= 0) _lstTotals.SelectedIndex = nextSel;
            if (prevTop >= 0 && prevTop < _lstTotals.Items.Count) _lstTotals.TopIndex = prevTop;
            _lstTotals.EndUpdate();

            RedrawCurrent();
        }

        int CurrentStep()
        {
            int idx = _cboStep != null ? _cboStep.SelectedIndex : 1;
            if (idx <= 0) return 1;
            if (idx == 2) return 4;
            return 2;
        }

        void RedrawCurrent()
        {
            if (_snap == null) return;
            GasViewMode mode = (GasViewMode)Math.Max(0, _cboMode.SelectedIndex);
            Bitmap next = OverlayData.RenderGasBitmap(_snap, mode, _selectedElemFilter);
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
                _lblHover.Text = "悬停看气体 · 滚轮缩放 · 双击跳镜头";
                return;
            }
            int sx = gx / _snap.Step, sy = gy / _snap.Step;
            int si = sy * _snap.SampleW + sx;
            if (si < 0 || si >= _snap.Kind.Length) return;
            byte k = _snap.Kind[si];
            if (k == 0) _lblHover.Text = string.Format(CultureInfo.InvariantCulture, "({0},{1}) 未探索", gx, gy);
            else if (k == 1) _lblHover.Text = string.Format(CultureInfo.InvariantCulture, "({0},{1}) 真空", gx, gy);
            else
            {
                ushort ei = _snap.ElemIdx[si];
                string en = ei < _snap.Palette.Count ? _snap.Palette[ei].Name : "物质";
                string state = k == 2 ? "气体" : (k == 4 ? "液体" : "固体");
                _lblHover.Text = string.Format(CultureInfo.InvariantCulture,
                    "({0},{1}) {2}·{3} {4:0.##}kg {5:0.#}℃", gx, gy, state, en, _snap.Mass[si], _snap.TempC[si]);
            }
        }

        void OnCanvasDoubleClick(int ix, int iy)
        {
            int gx, gy;
            if (_snap == null || !TryPickImageCell(ix, iy, out gx, out gy)) return;
            int wid = _snap.WorldId;
            ThreadPool.QueueUserWorkItem(delegate { OverlayWin32Helper.FocusLocalAsync(_bridge, wid, gx, gy); });
        }

        void DrawTotalItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstTotals.Items.Count) return;
            GasTotalEntry g = _lstTotals.Items[e.Index] as GasTotalEntry;
            if (g == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brBg = new SolidBrush(sel ? C(0x2B3748) : C(CARD2)))
                e.Graphics.FillRectangle(brBg, e.Bounds);

            int swY = e.Bounds.Top + (e.Bounds.Height - 12) / 2;
            using (SolidBrush sw = new SolidBrush(Color.FromArgb(g.R, g.G, g.B)))
                e.Graphics.FillRectangle(sw, e.Bounds.Left + 6, swY, 12, 12);

            string tag = g.IsLiquid ? "液 " : "";
            string line = string.Format(CultureInfo.InvariantCulture, "{0}{1}  ·  {2:0.#} kg", tag, g.ElemName, g.TotalKg);
            TextRenderer.DrawText(e.Graphics, line, _fontSmall,
                new Rectangle(e.Bounds.Left + 24, e.Bounds.Top, e.Bounds.Width - 28, e.Bounds.Height),
                g.IsLiquid ? C(0x8FC7FF) : C(TXT),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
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
