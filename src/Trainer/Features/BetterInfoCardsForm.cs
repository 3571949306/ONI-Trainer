using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M2-②：增强信息卡（5 Hz 无焦点浮窗读取光标格元素/建筑/电网/库存/自动化/生物）
    internal sealed class BetterInfoCardsForm : Form
    {
        const int BG = 0x16171C, CARD = 0x20222A, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A, WARN = 0xF2C45B, ERR = 0xF0747B;
        const int PollPeriodMs = 200; // 5 Hz
        const int FailLimit = 6;

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly System.Threading.Timer _timer;
        int _polling;
        int _failStreak;
        bool _closing;

        UiBadge _badgeCoord, _badgeState;
        UiCheck _chkClickThrough;
        UiButton _btnClose;
        Label _lblElem, _lblEnv, _lblBuild, _lblPower, _lblLogic, _lblStorage, _lblEntities, _lblStatus;

        public event Action<string> FatalError;
        public event Action ClosedByUser;

        public BetterInfoCardsForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;

            Text = "增强信息卡 · 工坊功能";
            ClientSize = new Size(396, 392);
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            PlaceTopLeft();

            if (_bridge != null)
            {
                _timer = new System.Threading.Timer(Poll, null, PollPeriodMs, PollPeriodMs);
                if (_log != null) _log("[工坊] 增强信息卡已打开（5 Hz 光标格浮层）");
            }
        }

        public bool IsClosing { get { return _closing; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            _badgeCoord = new UiBadge
            {
                Text = "坐标 (—, —)",
                ForeColor = C(ACC),
                BackColor = C(0x173B33),
                BorderColor = C(0x2A6B59),
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                Location = new Point(12, 10),
                Size = new Size(156, 26)
            };
            Controls.Add(_badgeCoord);

            _badgeState = new UiBadge
            {
                Text = "等待游戏",
                ForeColor = C(SUB),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                Font = new Font("Microsoft YaHei UI", 8.5F),
                Location = new Point(176, 10),
                Size = new Size(116, 26)
            };
            Controls.Add(_badgeState);

            _btnClose = new UiButton
            {
                Text = "关闭",
                Location = new Point(300, 9),
                Size = new Size(84, 28),
                BackColor = C(0x2A3140),
                ForeColor = C(TXT),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnClose.FlatAppearance.BorderSize = 1;
            _btnClose.FlatAppearance.BorderColor = C(BORDER);
            _btnClose.Click += (s, e) => Close();
            Controls.Add(_btnClose);

            Panel card = new Panel
            {
                Location = new Point(12, 44),
                Size = new Size(372, 280),
                BackColor = C(CARD)
            };

            _lblElem = InfoRow(card, 8, "物质：等待鼠标/选中格子…", TXT, true);
            _lblEnv = InfoRow(card, 40, "环境：菌落 — · 光照 — lx · 辐射 —", SUB, false);
            _lblBuild = InfoRow(card, 72, "建筑：无", TXT, false);
            _lblPower = InfoRow(card, 104, "电网：—", SUB, false);
            _lblLogic = InfoRow(card, 136, "自动化：—", ACC, false);
            _lblStorage = InfoRow(card, 170, 50, "库存：无", SUB);
            _lblEntities = InfoRow(card, 224, 48, "实体：无", SUB);
            Controls.Add(card);

            _chkClickThrough = new UiCheck
            {
                Text = "鼠标点击穿透（需关闭时请回主窗第5页关闭开关）",
                ForeColor = C(SUB),
                BackColor = C(BG),
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(12, 330),
                Size = new Size(372, 22)
            };
            _chkClickThrough.CheckedChanged += (s, e) => OverlayWin32Helper.SetClickThrough(this, _chkClickThrough.Checked);
            Controls.Add(_chkClickThrough);

            _lblStatus = new Label
            {
                Text = "仅在进入存档后 5 Hz 读取光标格信息 · 绝不抢占游戏焦点",
                ForeColor = C(SUB),
                BackColor = C(BG),
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(12, 358),
                Size = new Size(372, 22),
                AutoEllipsis = true
            };
            Controls.Add(_lblStatus);

            FormClosing += OnFormClosing;
        }

        Label InfoRow(Panel parent, int y, string text, int rgb, bool bold)
        {
            Label l = new Label
            {
                Text = text,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.75F, bold ? FontStyle.Bold : FontStyle.Regular),
                Location = new Point(10, y),
                Size = new Size(352, 26),
                AutoEllipsis = true
            };
            parent.Controls.Add(l);
            return l;
        }

        Label InfoRow(Panel parent, int y, int h, string text, int rgb)
        {
            Label l = new Label
            {
                Text = text,
                ForeColor = C(rgb),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.5F),
                Location = new Point(10, y),
                Size = new Size(352, h),
                AutoEllipsis = true
            };
            parent.Controls.Add(l);
            return l;
        }

        void PlaceTopLeft()
        {
            try
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Left + 24, wa.Top + 24);
            }
            catch { }
        }

        void Poll(object state)
        {
            if (_closing || _bridge == null || IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
            try
            {
                string err;
                string resp = _bridge.RunHelperCmd("INFOCARD", out err, 1500);
                if (_closing || IsDisposed || !IsHandleCreated) return;
                InfoCardData data = OverlayData.ParseInfoCard(resp);
                if (data == null)
                {
                    string msg = string.IsNullOrEmpty(err) ? (resp ?? "无响应") : err;
                    if (msg.Contains("no-cell"))
                    {
                        Interlocked.Exchange(ref _failStreak, 0);
                        BeginInvoke((Action)(() =>
                        {
                            if (!_closing && !IsDisposed) _lblStatus.Text = "请将鼠标移入游戏地图或选中格子…";
                        }));
                        return;
                    }
                    int fails = Interlocked.Increment(ref _failStreak);
                    if (fails >= FailLimit)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_closing) return;
                            Action<string> h = FatalError;
                            if (h != null) h(msg);
                        }));
                    }
                    return;
                }
                Interlocked.Exchange(ref _failStreak, 0);
                BeginInvoke((Action)(() => ApplyData(data)));
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        void ApplyData(InfoCardData d)
        {
            if (_closing || IsDisposed || d == null) return;
            _badgeCoord.Text = string.Format(CultureInfo.InvariantCulture, "({0}, {1}) · {2}", d.CellX, d.CellY, d.WorldName);
            _badgeState.Text = string.Format(CultureInfo.InvariantCulture, "{0} · {1:0.#}℃", d.StateLabel(), d.TempC);

            _lblElem.Text = string.Format(CultureInfo.InvariantCulture,
                "物质：{0}  ·  {1:0.###} kg  ·  {2:0.##} ℃", d.ElementName, d.MassKg, d.TempC);
            _lblEnv.Text = string.Format(CultureInfo.InvariantCulture,
                "环境：病菌 {0}{1}  ·  光照 {2} lx  ·  辐射 {3:0.#}",
                d.GermName,
                d.GermCount > 0 ? (" ×" + d.GermCount) : "",
                d.Lux, d.Rads);

            if (string.IsNullOrEmpty(d.BuildingName))
            {
                _lblBuild.Text = "建筑：无";
                _lblBuild.ForeColor = C(SUB);
            }
            else
            {
                _lblBuild.Text = "建筑：" + d.BuildingName + (string.IsNullOrEmpty(d.BuildingOp) ? "" : (" [" + d.BuildingOp + "]"));
                _lblBuild.ForeColor = C(TXT);
            }

            _lblPower.Text = string.IsNullOrEmpty(d.BuildingPower) ? "电网：无供电/发电信息" : ("电网：" + d.BuildingPower);
            _lblLogic.Text = string.IsNullOrEmpty(d.LogicInfo) ? "自动化：无逻辑线接入" : ("自动化：" + d.LogicInfo);
            _lblLogic.ForeColor = string.IsNullOrEmpty(d.LogicInfo) ? C(SUB) : C(ACC);
            _lblStorage.Text = d.StorageItems.Length == 0 ? "库存：无" : ("库存：" + string.Join("，", d.StorageItems));
            _lblEntities.Text = d.Entities.Length == 0 ? "实体：无复制人/生物/杂物" : ("实体：" + string.Join("；", d.Entities));
            _lblStatus.Text = "正在实时跟随游戏光标/选中格（5 Hz 只读采样）";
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
        }
    }
}
