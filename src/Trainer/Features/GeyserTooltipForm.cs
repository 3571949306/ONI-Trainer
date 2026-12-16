using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · 喷泉周期提示：置顶小窗，5 Hz 读取实时阶段（不抢焦点、关闭即停）
    internal sealed class GeyserTooltipForm : Form
    {
        const int BG = 0x16171C, CARD = 0x20222A, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2;
        const int BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;
        const int PollPeriodMs = 200;      // 5 Hz
        const int FailLimit = 5;

        readonly Bridge _bridge;
        readonly GeyserTooltipService _service;
        readonly Action<string> _log;
        readonly System.Threading.Timer _timer;
        readonly object _stateLock = new object();

        int _polling;
        bool _closing;
        int _failStreak;
        bool _followCamera = true;
        int _manualInstId;
        int _lastWorld = -1;
        bool _syncFollow;
        bool _syncCombo;
        volatile GeyserLiveState _lastLive;

        // UI
        UiSwitch _swFollow;
        ComboBox _cboGeyser;
        UiButton _btnRefresh, _btnFocus, _btnClose;
        Label _lblName, _lblYield, _lblCycle, _lblPhase, _lblPos, _lblStatus;
        UiBadge _badgePhase;

        // 连续失败（字段缺失/断线）→ 通知功能页关闭本功能
        public event Action<string> FatalError;
        // 用户点右上角关闭 → 通知功能页同步开关
        public event Action ClosedByUser;

        public GeyserTooltipForm(Bridge bridge, GeyserTooltipService service, Action<string> log)
        {
            _bridge = bridge;
            _service = service;
            _log = log;

            Text = "喷泉周期提示 · 工坊功能";
            ClientSize = new Size(420, 306);
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            Build();
            DpiHelper.ScaleLayout(this);
            PlaceTopRight();

            _timer = new System.Threading.Timer(Poll, null, PollPeriodMs, PollPeriodMs);
            if (_log != null) _log("[工坊] 喷泉提示：已打开（跟随镜头中心 6 格内最近喷泉，5 Hz）");
        }

        public bool IsClosing { get { return _closing; } }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void Build()
        {
            _swFollow = new UiSwitch
            {
                Location = new Point(12, 10),
                Size = new Size(40, 20),
                Checked = true
            };
            _swFollow.CheckedChanged += OnFollowChanged;
            Controls.Add(_swFollow);

            Controls.Add(new Label
            {
                Text = "跟随镜头中心 6 格内最近喷泉",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Location = new Point(58, 8),
                Size = new Size(240, 22)
            });

            _btnRefresh = Btn("刷新列表", 300, 6, 104, 26, false);
            _btnRefresh.Click += (s, e) => RefreshList(true);
            Controls.Add(_btnRefresh);

            Controls.Add(new Label
            {
                Text = "手动选择喷泉（关闭跟随后可用）",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(12, 36),
                Size = new Size(300, 20)
            });

            _cboGeyser = new ComboBox
            {
                Location = new Point(12, 56),
                Size = new Size(392, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Enabled = false
            };
            _cboGeyser.SelectedIndexChanged += OnComboChanged;
            Controls.Add(_cboGeyser);

            Panel info = new Panel
            {
                Location = new Point(8, 86),
                Size = new Size(400, 122),
                BackColor = C(CARD)
            };
            Controls.Add(info);

            _lblName = InfoLabel("等待喷泉数据…", 8, 6, 384, 22, TXT, true);
            _lblYield = InfoLabel("均产 — · 喷发 — · 温度 —", 8, 30, 384, 20, SUB, false);
            _lblCycle = InfoLabel("喷发 — / 间歇 — · 活跃 — 周期 / 休眠 — 周期", 8, 52, 384, 20, SUB, false);
            _lblPhase = InfoLabel("当前阶段：—", 8, 78, 230, 22, ACC, true);
            _badgePhase = new UiBadge
            {
                Text = "等待中",
                ForeColor = C(SUB),
                BackColor = C(0x252B36),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold),
                Location = new Point(272, 76),
                Size = new Size(118, 24)
            };
            info.Controls.Add(_lblName);
            info.Controls.Add(_lblYield);
            info.Controls.Add(_lblCycle);
            info.Controls.Add(_lblPhase);
            info.Controls.Add(_badgePhase);
            _lblPos = InfoLabel("位置：—", 8, 100, 384, 18, SUB, false);
            info.Controls.Add(_lblPos);

            _btnFocus = Btn("定位镜头", 12, 216, 96, 28, false);
            _btnFocus.Click += (s, e) => FocusTracked();
            Controls.Add(_btnFocus);

            _btnClose = Btn("关闭提示窗", 304, 216, 100, 28, false);
            _btnClose.Click += (s, e) => Close();
            Controls.Add(_btnClose);

            _lblStatus = new Label
            {
                Text = "初始化…",
                ForeColor = C(SUB),
                BackColor = C(CARD),
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 4, 0),
                Location = new Point(8, 252),
                Size = new Size(400, 42),
                AutoEllipsis = true
            };
            Controls.Add(_lblStatus);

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
                Font = new Font("Microsoft YaHei UI", 9F, bold ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        UiButton Btn(string text, int x, int y, int w, int h, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            b.BackColor = accent ? C(ACC) : C(0x2A3140);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            return b;
        }

        void PlaceTopRight()
        {
            try
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - 24, wa.Top + 24);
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
                // 强制重读走后台线程，避免 GEYSERLIST 慢时卡住提示窗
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
            int keep = 0;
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

                // 30 s TTL 由服务控制；失败时只记录降级状态，不在这里抛异常
                _service.EnsureLoaded(false);

                GeyserLiveState live = null;
                if (follow) live = _service.Track(0);
                else if (manualId > 0) live = _service.Track(manualId);

                if (live == null)
                {
                    // 手动模式还没选喷泉：只刷列表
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
                                _lblYield.Text = "请在下方重新选择，或点「刷新列表」";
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
                    // 切星球：强制刷新缓存，保证数值与喷泉编辑器一致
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
            catch
            {
                // 后台轮询异常不影响修改器主流程
            }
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
                _lblName.Text = "喷泉 #" + live.InstId.ToString(CultureInfo.InvariantCulture) + "（缓存中未找到，可点「刷新列表」）";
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
            if (live.DistCells >= 0f)
                pos += " · 距镜头中心 " + live.DistCells.ToString("0.#", CultureInfo.InvariantCulture) + " 格";
            _lblPos.Text = pos;

            SetStatus("缓存 " + _service.Count.ToString(CultureInfo.InvariantCulture) + " 条 · " +
                      (ServiceDegraded() ? ("降级：" + (_service.LastError ?? "")) : "数据正常") +
                      (live.InRange ? " · 已在画面附近" : ""), ServiceDegraded());
        }

        void ApplyEntry(GeyserEntryLite e)
        {
            string studied = e.Studied ? "已分析" : "未分析";
            _lblName.Text = e.DisplayName + "  [" + e.CategoryText + " · " + e.GradeText + " · " + studied + "]";
            _lblYield.Text = "均产 " + e.AvgGps.ToString("0.##", CultureInfo.InvariantCulture) + " g/s · 喷发速率 " +
                             e.EmitGps.ToString("0.##", CultureInfo.InvariantCulture) + " g/s · 喷发温度 " +
                             e.TempC.ToString("0.#", CultureInfo.InvariantCulture) + " ℃";
            _lblCycle.Text = "喷发 " + e.EruptSec.ToString("0.#", CultureInfo.InvariantCulture) + " s / 间歇 " +
                             e.IdleSec.ToString("0.#", CultureInfo.InvariantCulture) + " s · 活跃 " +
                             e.ActiveCycles.ToString("0.#", CultureInfo.InvariantCulture) + " 周期 / 休眠 " +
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
            _lblName.Text = "镜头中心 6 格内没有喷泉";
            _lblYield.Text = "把镜头移到喷泉上，或关闭「跟随镜头」后手动选择";
            _lblCycle.Text = "按「刷新列表」可重新读取喷泉缓存";
            _lblPhase.Text = "当前阶段：—";
            _badgePhase.Text = "附近无";
            _badgePhase.ForeColor = C(SUB);
            _badgePhase.BorderColor = C(BORDER);
            _badgePhase.BackColor = C(0x252B36);
            _lblPos.Text = "位置：—";
            SetStatus("跟随模式：镜头附近没有喷泉（非故障）", false);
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

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_closing) return;
            _closing = true;
            try { _timer.Dispose(); } catch { }
            Action cb = ClosedByUser;
            if (cb != null)
            {
                try { cb(); } catch { }
            }
        }

        // 功能页关闭本功能时调用（不触发 ClosedByUser 事件）
        public void CloseForFeatureOff()
        {
            _closing = true;
            try { _timer.Dispose(); } catch { }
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
