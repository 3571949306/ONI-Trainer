using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · 喷泉周期提示：无焦点高透明置顶小窗，5 Hz 读取实时阶段
    internal sealed class GeyserTooltipForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2;
        const int BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;
        const int PollPeriodMs = 200; // 5 Hz
        const int FailLimit = 5;

        static readonly int[] AlphaPresets = { 30, 45, 62, 78, 92 };

        readonly Bridge _bridge;
        readonly GeyserTooltipService _service;
        readonly Action<string> _log;
        readonly Func<int> _getGamePid;
        readonly System.Threading.Timer _timer;
        readonly System.Windows.Forms.Timer _fadeTimer;
        readonly OverlayTopMostGuard _topGuard;
        readonly object _stateLock = new object();

        int _polling;
        bool _closing;
        int _failStreak;
        bool _followCamera = true;
        int _manualInstId;
        int _lastWorld = -1;
        bool _syncFollow;
        bool _syncCombo;
        int _idlePct = 62;
        int _leaveTicks;
        int _cornerRadius = 8;
        volatile GeyserLiveState _lastLive;

        // UI
        UiSwitch _swFollow;
        ComboBox _cboGeyser;
        OverlayChipButton _btnAlpha, _btnRefresh, _btnFocus, _btnClose;
        Label _lblHeader, _lblName, _lblYield, _lblCycle, _lblPhase, _lblPos, _lblStatus;
        UiBadge _badgePhase;

        public event Action<string> FatalError;
        public event Action ClosedByUser;

        public GeyserTooltipForm(Bridge bridge, GeyserTooltipService service, Action<string> log, Func<int> getGamePid = null)
        {
            _bridge = bridge;
            _service = service;
            _log = log;
            _getGamePid = getGamePid;

            Text = "喷泉周期提示 · 工坊功能";
            ClientSize = new Size(348, 232);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 8.5F);
            Opacity = _idlePct / 100.0;

            Build();
            DpiHelper.ScaleLayout(this);
            _cornerRadius = Math.Max(6, (int)Math.Round(8 * DpiHelper.GetDpiScale(this)));
            PlaceTopRight();
            OverlayWin32.ApplyRoundedRegion(this, _cornerRadius);

            _topGuard = new OverlayTopMostGuard(this, () => _getGamePid != null ? _getGamePid() : 0, true);
            _fadeTimer = new System.Windows.Forms.Timer { Interval = 60 };
            _fadeTimer.Tick += (s, e) => StepFade();
            _fadeTimer.Start();

            _timer = new System.Threading.Timer(Poll, null, PollPeriodMs, PollPeriodMs);
            if (_log != null) _log("[工坊] 喷泉提示：已打开（跟随屏幕中心 30% 范围内最近喷泉，5 Hz）");
        }

        public bool IsClosing { get { return _closing; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= OverlayWin32.WS_EX_LAYERED |
                              OverlayWin32.WS_EX_TOPMOST |
                              OverlayWin32.WS_EX_NOACTIVATE |
                              OverlayWin32.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void Build()
        {
            Panel header = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(348, 26),
                BackColor = C(CARD),
                Cursor = Cursors.SizeAll
            };

            _lblHeader = new Label
            {
                Text = "喷泉周期提示 · 5 Hz",
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(10, 3),
                Size = new Size(216, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.SizeAll
            };
            header.Controls.Add(_lblHeader);

            _btnAlpha = new OverlayChipButton
            {
                Text = "透62%",
                Location = new Point(236, 3),
                Size = new Size(42, 20),
                Font = new Font("Microsoft YaHei UI", 7.75F, FontStyle.Bold)
            };
            _btnAlpha.Click += (s, e) => CycleOpacity();
            header.Controls.Add(_btnAlpha);

            _btnRefresh = new OverlayChipButton
            {
                Text = "刷新",
                Location = new Point(281, 3),
                Size = new Size(38, 20),
                Font = new Font("Microsoft YaHei UI", 7.75F, FontStyle.Bold)
            };
            _btnRefresh.Click += (s, e) => RefreshList(true);
            header.Controls.Add(_btnRefresh);

            _btnClose = new OverlayChipButton
            {
                Text = "×",
                Location = new Point(322, 3),
                Size = new Size(20, 20),
                Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold)
            };
            _btnClose.Click += (s, e) => Close();
            header.Controls.Add(_btnClose);

            OverlayNoActivateDrag.Attach(this, header, () => false, OnDragEnded);
            OverlayNoActivateDrag.Attach(this, _lblHeader, () => false, OnDragEnded);
            Controls.Add(header);

            _swFollow = new UiSwitch
            {
                Location = new Point(10, 34),
                Size = new Size(38, 18),
                Checked = true
            };
            _swFollow.CheckedChanged += OnFollowChanged;
            Controls.Add(_swFollow);

            Controls.Add(new Label
            {
                Text = "跟随屏幕中心 30% 范围喷泉（关后手动选）",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(54, 33),
                Size = new Size(206, 20),
                AutoEllipsis = true
            });

            _btnFocus = new OverlayChipButton
            {
                Text = "定位镜头",
                Location = new Point(264, 31),
                Size = new Size(74, 22),
                Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold)
            };
            _btnFocus.Click += (s, e) => FocusTracked();
            Controls.Add(_btnFocus);

            _cboGeyser = new ComboBox
            {
                Location = new Point(10, 57),
                Size = new Size(328, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Enabled = false
            };
            _cboGeyser.SelectedIndexChanged += OnComboChanged;
            Controls.Add(_cboGeyser);

            Panel info = new Panel
            {
                Location = new Point(10, 85),
                Size = new Size(328, 116),
                BackColor = C(CARD)
            };
            Controls.Add(info);

            _lblName = InfoLabel("等待喷泉数据…", 8, 5, 312, 20, TXT, true);
            _lblYield = InfoLabel("均产 — · 喷发 — · 温度 —", 8, 27, 312, 19, SUB, false);
            _lblCycle = InfoLabel("喷发 — / 间歇 — · 活跃 — 周期 / 休眠 — 周期", 8, 48, 312, 19, SUB, false);
            _lblPhase = InfoLabel("当前阶段：—", 8, 71, 206, 20, ACC, true);
            _badgePhase = new UiBadge
            {
                Text = "等待中",
                ForeColor = C(SUB),
                BackColor = C(0x252B36),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold),
                Location = new Point(220, 69),
                Size = new Size(100, 22)
            };
            info.Controls.Add(_lblName);
            info.Controls.Add(_lblYield);
            info.Controls.Add(_lblCycle);
            info.Controls.Add(_lblPhase);
            info.Controls.Add(_badgePhase);
            _lblPos = InfoLabel("位置：—", 8, 94, 312, 18, SUB, false);
            info.Controls.Add(_lblPos);

            _lblStatus = new Label
            {
                Text = "初始化…",
                ForeColor = C(SUB),
                BackColor = C(CARD),
                Font = new Font("Microsoft YaHei UI", 8F),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 4, 0),
                Location = new Point(10, 206),
                Size = new Size(328, 20),
                AutoEllipsis = true
            };
            Controls.Add(_lblStatus);

            WireWheelRecursive(this);
            FormClosing += OnFormClosing;
        }

        Label InfoLabel(string text, int x, int y, int w, int h, int rgb, bool bold)
        {
            return new Label
            {
                Text = text,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Location = new Point(x, y),
                Size = new Size(w, h),
                AutoEllipsis = true,
                Font = new Font("Microsoft YaHei UI", 8.25F, bold ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        void OnDragEnded()
        {
            int pid = _getGamePid != null ? _getGamePid() : 0;
            Location = OverlayWin32.ClampAndSnap(Bounds, 12, pid);
            if (_topGuard != null) _topGuard.EnsureTopMostNow();
        }

        void WireWheelRecursive(Control c)
        {
            if (c == null) return;
            c.MouseWheel += OnWheelOpacity;
            for (int i = 0; i < c.Controls.Count; i++)
                WireWheelRecursive(c.Controls[i]);
        }

        void OnWheelOpacity(object sender, MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            int step = e.Delta > 0 ? 5 : -5;
            _idlePct = Math.Max(25, Math.Min(95, _idlePct + step));
            if (_btnAlpha != null) _btnAlpha.Text = "透" + _idlePct + "%";
            Opacity = _idlePct / 100.0;
        }

        void CycleOpacity()
        {
            int next = AlphaPresets[0];
            for (int i = 0; i < AlphaPresets.Length; i++)
            {
                if (AlphaPresets[i] > _idlePct + 2)
                {
                    next = AlphaPresets[i];
                    break;
                }
            }
            _idlePct = next;
            if (_btnAlpha != null) _btnAlpha.Text = "透" + _idlePct + "%";
            Opacity = _idlePct / 100.0;
        }

        void StepFade()
        {
            if (_closing || IsDisposed || !IsHandleCreated || !Visible) return;
            double idle = _idlePct / 100.0;
            double hover = Math.Max(idle, 0.90);
            bool hovering = false;
            try { hovering = Bounds.Contains(Cursor.Position) || (_cboGeyser != null && _cboGeyser.DroppedDown); }
            catch { }

            double target;
            if (hovering)
            {
                _leaveTicks = 0;
                target = hover;
            }
            else if (_leaveTicks < 8)
            {
                _leaveTicks++;
                return;
            }
            else
            {
                target = idle;
            }

            double diff = target - Opacity;
            if (Math.Abs(diff) < 0.015)
            {
                if (Math.Abs(diff) > 0.001) Opacity = target;
                return;
            }
            double step = diff > 0 ? Math.Min(diff, 0.12) : Math.Max(diff, -0.05);
            Opacity = Math.Max(0.20, Math.Min(0.96, Opacity + step));
        }

        void PlaceTopRight()
        {
            try
            {
                int pid = _getGamePid != null ? _getGamePid() : 0;
                Rectangle area;
                if (!OverlayWin32.TryGetGameWindowRect(pid, out area))
                    area = Screen.PrimaryScreen.WorkingArea;
                Location = OverlayWin32.ClampAndSnap(new Rectangle(area.Right - Width - 16, area.Top + 42, Width, Height), 0, pid);
            }
            catch { }
        }

        // ---------- 用户交互 ----------

        void OnFollowChanged(object sender, EventArgs e)
        {
            if (_syncFollow) return;
            bool follow = _swFollow.Checked;
            lock (_stateLock) { _followCamera = follow; }
            if (_cboGeyser != null) _cboGeyser.Enabled = !follow;
            SetStatus(follow ? "跟随镜头中心最近喷泉（5 Hz 刷新实时阶段）" : "手动选择模式：请在下拉框选中一座喷泉", false);
        }

        void OnComboChanged(object sender, EventArgs e)
        {
            if (_syncCombo) return;
            GeyserEntryLite entry = _cboGeyser != null ? (_cboGeyser.SelectedItem as GeyserEntryLite) : null;
            if (entry == null) return;
            bool wasFollow;
            lock (_stateLock)
            {
                wasFollow = _followCamera;
                _followCamera = false;
                _manualInstId = entry.InstId;
            }
            if (wasFollow) SetFollowSwitch(false);
            if (_cboGeyser != null) _cboGeyser.Enabled = true;
            ShowEntryOnly(entry);
            SetStatus("已选择「" + entry.DisplayName + "」，实时阶段 5 Hz 刷新", false);
        }

        void SetFollowSwitch(bool on)
        {
            _syncFollow = true;
            try
            {
                if (_swFollow != null) _swFollow.Checked = on;
            }
            catch { }
            _syncFollow = false;
        }

        void RefreshList(bool manual)
        {
            if (manual)
            {
                SetStatus("正在重新读取喷泉列表…", false);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool ok = _service.EnsureLoaded(true);
                    PostUi(delegate
                    {
                        if (!ok)
                        {
                            SetStatus("刷新失败：" + (_service.LastError ?? "无响应"), true);
                            return;
                        }
                        RebuildCombo();
                        SetStatus("列表已刷新：" + _service.Count.ToString(CultureInfo.InvariantCulture) + " 处喷泉/火山", false);
                    });
                });
                return;
            }
            RebuildCombo();
            SetStatus("列表已刷新：" + _service.Count.ToString(CultureInfo.InvariantCulture) + " 处喷泉/火山", false);
        }

        void RebuildCombo()
        {
            if (_cboGeyser == null) return;
            int keep;
            lock (_stateLock) { keep = _manualInstId; }
            IReadOnlyList<GeyserEntryLite> all = _service.Entries;
            _syncCombo = true;
            try
            {
                _cboGeyser.BeginUpdate();
                _cboGeyser.Items.Clear();
                int sel = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    _cboGeyser.Items.Add(all[i]);
                    if (all[i].InstId == keep) sel = i;
                }
                if (sel >= 0) _cboGeyser.SelectedIndex = sel;
                _cboGeyser.EndUpdate();
            }
            finally
            {
                _syncCombo = false;
            }
        }

        void FocusTracked()
        {
            int instId;
            lock (_stateLock) { instId = _manualInstId; }
            if (instId <= 0)
            {
                GeyserEntryLite picked = _cboGeyser != null ? (_cboGeyser.SelectedItem as GeyserEntryLite) : null;
                if (picked != null) instId = picked.InstId;
            }
            if (instId <= 0)
            {
                GeyserLiveState live = _lastLive;
                if (live != null && live.Ok) instId = live.InstId;
            }
            if (instId <= 0)
            {
                SetStatus("没有可定位的喷泉：请先选中或把镜头对准喷泉", true);
                return;
            }
            if (_bridge == null)
            {
                SetStatus("未连接，无法定位镜头", true);
                return;
            }
            string err;
            string resp = null;
            try { resp = _bridge.RunHelperCmd("GEYSERFOCUS " + instId.ToString(CultureInfo.InvariantCulture), out err, 4000); }
            catch (Exception ex) { err = ex.Message; }
            if (resp == null) SetStatus("定位失败：" + (err ?? "无响应"), true);
            else SetStatus("已定位到喷泉 #" + instId.ToString(CultureInfo.InvariantCulture), false);
        }

        // ---------- 轮询 ----------

        void Poll(object state)
        {
            if (_closing) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                bool follow;
                int manualId;
                lock (_stateLock)
                {
                    follow = _followCamera;
                    manualId = _manualInstId;
                }

                _service.EnsureLoaded(false);

                GeyserLiveState live = null;
                if (follow) live = _service.Track(0);
                else if (manualId > 0) live = _service.Track(manualId);

                if (live == null)
                {
                    PostUi(delegate
                    {
                        if (_cboGeyser != null && _cboGeyser.Items.Count == 0 && _service.Count > 0) RebuildCombo();
                        SetStatus("请在下拉框选择一座喷泉（或打开「跟随镜头」）", false);
                    });
                    return;
                }
                if (live.NoCamera)
                {
                    Fail("相机字段不可用（ERR no-camera）", true);
                    return;
                }
                if (!live.Ok)
                {
                    if (live.NotFound)
                    {
                        bool followNow;
                        lock (_stateLock)
                        {
                            followNow = _followCamera;
                            _failStreak = 0;
                            if (!followNow) _manualInstId = 0;
                        }
                        if (followNow)
                        {
                            PostUi(delegate { ShowEmptyFollow(); });
                        }
                        else
                        {
                            PostUi(delegate
                            {
                                _lblName.Text = "所选喷泉已不在当前存档（可能被移除）";
                                _lblYield.Text = "请在上方重新选择，或点「刷新」";
                                _lblCycle.Text = "—";
                                _lblPhase.Text = "当前阶段：—";
                                _badgePhase.Text = "已移除";
                                _badgePhase.ForeColor = C(SUB);
                                _badgePhase.BorderColor = C(BORDER);
                                _badgePhase.BackColor = C(0x252B36);
                                _lblPos.Text = "位置：—";
                                RebuildCombo();
                                SetStatus("所选喷泉已不在当前存档，请重新选择", true);
                            });
                        }
                        return;
                    }
                    Fail("实时状态读取失败：" + (live.Error ?? "无响应"), false);
                    return;
                }

                lock (_stateLock) { _failStreak = 0; }
                GeyserEntryLite entry = _service.FindEntry(live.InstId);
                bool worldChanged = false;
                lock (_stateLock)
                {
                    if (_lastWorld >= 0 && live.WorldId >= 0 && _lastWorld != live.WorldId) worldChanged = true;
                    if (live.WorldId >= 0) _lastWorld = live.WorldId;
                }
                if (worldChanged)
                {
                    _service.EnsureLoaded(true);
                    entry = _service.FindEntry(live.InstId);
                    PostUi(delegate
                    {
                        RebuildCombo();
                        SetStatus("检测到切换星球，喷泉缓存已刷新", false);
                    });
                }
                PostUi(delegate { ApplyState(live, entry); });
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        void Fail(string msg, bool fatal)
        {
            int streak;
            lock (_stateLock)
            {
                _failStreak = _failStreak + 1;
                streak = _failStreak;
            }
            bool stop = fatal || streak >= FailLimit;
            if (stop)
            {
                if (_log != null) _log("[工坊] 喷泉提示：" + msg + "，功能已自动关闭");
                PostUi(delegate
                {
                    Action<string> cb = FatalError;
                    if (cb != null) cb(msg);
                });
                return;
            }
            PostUi(delegate { SetStatus(msg + "（重试 " + streak.ToString(CultureInfo.InvariantCulture) + "/" + FailLimit.ToString(CultureInfo.InvariantCulture) + "）", true); });
        }

        void PostUi(Action action)
        {
            if (action == null || _closing || IsDisposed) return;
            try
            {
                if (!IsHandleCreated) return;
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        // ---------- 界面刷新 ----------

        void ApplyState(GeyserLiveState live, GeyserEntryLite entry)
        {
            if (_closing || IsDisposed) return;
            _lastLive = live;

            string phaseText;
            switch (live.Phase)
            {
                case 1: phaseText = "喷发中"; break;
                case 2: phaseText = "间隔中"; break;
                case 3: phaseText = "休眠中"; break;
                default: phaseText = "未知"; break;
            }
            string remainText;
            if (live.RemainSec > 600f) remainText = (live.RemainSec / 600f).ToString("0.#", CultureInfo.InvariantCulture) + " 周期";
            else remainText = live.RemainSec.ToString("0.#", CultureInfo.InvariantCulture) + " s";
            _lblPhase.Text = "当前阶段：" + phaseText + " · 剩余 " + remainText;
            _badgePhase.Text = phaseText;
            Color phaseColor = live.Phase == 1 ? C(ACC) : (live.Phase == 3 ? C(WARN) : C(SUB));
            _badgePhase.ForeColor = phaseColor;
            _badgePhase.BorderColor = phaseColor;
            _badgePhase.BackColor = live.Phase == 1 ? C(0x173B33) : (live.Phase == 3 ? C(0x3A3220) : C(0x252B36));
            _lblPhase.ForeColor = phaseColor;

            if (entry != null) ApplyEntry(entry);
            else
            {
                _lblName.Text = "喷泉 #" + live.InstId.ToString(CultureInfo.InvariantCulture) + "（缓存中未找到，可点「刷新」）";
                _lblYield.Text = "均产 — · 喷发 — · 温度 —";
                _lblCycle.Text = "喷发 — / 间歇 — · 活跃 — 周期 / 休眠 — 周期";
            }

            string pos;
            if (entry != null)
            {
                pos = "位置：" + entry.WorldName + " (" + entry.X.ToString(CultureInfo.InvariantCulture) + "," +
                      entry.Y.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else
            {
                pos = "位置：世界 #" + live.WorldId.ToString(CultureInfo.InvariantCulture) + "（全球格 " +
                      live.Cell.ToString(CultureInfo.InvariantCulture) + "）";
            }
            if (live.CenterPct >= 0 && live.DistCells >= 0f)
                pos += " · 距中心 " + live.CenterPct.ToString(CultureInfo.InvariantCulture) + "% (" +
                       live.DistCells.ToString("0.#", CultureInfo.InvariantCulture) + " 格)";
            else if (live.DistCells >= 0f)
                pos += " · 距镜头 " + live.DistCells.ToString("0.#", CultureInfo.InvariantCulture) + " 格";
            _lblPos.Text = pos;

            SetStatus("缓存 " + _service.Count.ToString(CultureInfo.InvariantCulture) + " 条 · " +
                      (ServiceDegraded() ? ("降级：" + (_service.LastError ?? "")) : "滚轮调透明度 · 拖动顶栏移动") +
                      (live.InRange ? " · 画面附近" : ""), ServiceDegraded());
        }

        void ApplyEntry(GeyserEntryLite e)
        {
            string studied = e.Studied ? "已分析" : "未分析";
            _lblName.Text = e.DisplayName + "  [" + e.CategoryText + " · " + e.GradeText + " · " + studied + "]";
            _lblYield.Text = "均产 " + e.AvgGps.ToString("0.##", CultureInfo.InvariantCulture) + " g/s · 喷发 " +
                             e.EmitGps.ToString("0.##", CultureInfo.InvariantCulture) + " g/s · " +
                             e.TempC.ToString("0.#", CultureInfo.InvariantCulture) + " ℃";
            _lblCycle.Text = "喷发 " + e.EruptSec.ToString("0.#", CultureInfo.InvariantCulture) + "s / 间歇 " +
                             e.IdleSec.ToString("0.#", CultureInfo.InvariantCulture) + "s · 活跃 " +
                             e.ActiveCycles.ToString("0.#", CultureInfo.InvariantCulture) + " / 休眠 " +
                             e.DormantCycles.ToString("0.#", CultureInfo.InvariantCulture) + " 周期";
        }

        void ShowEntryOnly(GeyserEntryLite e)
        {
            if (e == null) return;
            ApplyEntry(e);
            _lblPhase.Text = "当前阶段：读取中…";
            _badgePhase.Text = "读取中";
            _badgePhase.ForeColor = C(SUB);
            _badgePhase.BorderColor = C(BORDER);
            _badgePhase.BackColor = C(0x252B36);
        }

        void ShowEmptyFollow()
        {
            if (_closing || IsDisposed) return;
            _lblName.Text = "屏幕中心 30% 范围内没有喷泉";
            _lblYield.Text = "把喷泉移到画面中央附近，或关闭「跟随」手动选择";
            _lblCycle.Text = "点右上「刷新」可重新读取喷泉缓存";
            _lblPhase.Text = "当前阶段：—";
            _badgePhase.Text = "附近无";
            _badgePhase.ForeColor = C(SUB);
            _badgePhase.BorderColor = C(BORDER);
            _badgePhase.BackColor = C(0x252B36);
            _lblPos.Text = "位置：—";
            SetStatus("跟随模式：镜头附近没有喷泉（滚轮调透明度）", false);
        }

        bool ServiceDegraded()
        {
            return _service.Degraded;
        }

        void SetStatus(string text, bool warn)
        {
            if (_lblStatus == null) return;
            _lblStatus.Text = text;
            _lblStatus.ForeColor = warn ? C(ERR) : C(SUB);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            OverlayWin32.ApplyRoundedRegion(this, _cornerRadius);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == OverlayWin32.WM_MOUSEACTIVATE)
            {
                bool onCombo = false;
                try
                {
                    onCombo = _cboGeyser != null && _cboGeyser.Visible && _cboGeyser.Enabled &&
                              _cboGeyser.RectangleToScreen(_cboGeyser.ClientRectangle).Contains(Cursor.Position);
                }
                catch { }
                if (!onCombo)
                {
                    m.Result = new IntPtr(OverlayWin32.MA_NOACTIVATE);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_closing) return;
            _closing = true;
            try { _timer.Dispose(); } catch { }
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
            Action cb = ClosedByUser;
            if (cb != null)
            {
                try { cb(); } catch { }
            }
        }

        public void CloseForFeatureOff()
        {
            _closing = true;
            try { _timer.Dispose(); } catch { }
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { if (_topGuard != null) _topGuard.Dispose(); } catch { }
            try { if (!IsDisposed) Close(); } catch { }
        }

        public void ResetForSaveChange()
        {
            lock (_stateLock)
            {
                _manualInstId = 0;
                _lastWorld = -1;
                _followCamera = true;
                _failStreak = 0;
            }
            PostUi(delegate
            {
                if (_cboGeyser != null)
                {
                    _syncCombo = true;
                    try { _cboGeyser.Items.Clear(); }
                    finally { _syncCombo = false; }
                }
                SetFollowSwitch(true);
                ShowEmptyFollow();
            });
        }
    }
}
