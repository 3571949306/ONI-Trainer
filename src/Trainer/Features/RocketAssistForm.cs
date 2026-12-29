using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    internal sealed class RocketAssistForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, BTN = 0x2A3140;

        sealed class RocketRow
        {
            public string Key = "";
            public string Name = "";
            public string Status = "";
            public bool Traveling;
            public int Nodes;
            public float EtaSec;
            public float FuelCur;
            public float FuelMax;
            public float OxCur;
            public float OxMax;
            public bool Selected;
            public bool HasInterior;
        }

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly List<RocketRow> _rows = new List<RocketRow>();
        string _mode = "exp1";
        float _speedMult = 1f;

        Label _lblMode, _lblSummary;
        ListBox _list;
        readonly Button[] _spdBtns = new Button[5];
        static readonly float[] SpdVals = new float[] { 1f, 2f, 3f, 5f, 10f };

        public RocketAssistForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;

            Text = TrainerL10n.T("火箭与太空辅助", "Rocket & Space Assist");
            ClientSize = new Size(860, 520);
            MinimumSize = new Size(760, 420);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            RefreshRockets();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        Button MakeBtn(string text, int x, int y, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(accent ? ACC : BTN),
                ForeColor = C(accent ? 0x0E231C : TXT),
                Font = new Font("Microsoft YaHei UI", 9F, accent ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = accent ? 0 : 1;
            b.FlatAppearance.BorderColor = C(0x3F485A);
            return b;
        }

        void BuildUi()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Width = 860, Height = 92, BackColor = C(CARD) };
            _lblMode = new Label
            {
                Location = new Point(14, 12),
                Size = new Size(340, 22),
                ForeColor = C(ACC),
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold)
            };
            _lblSummary = new Label
            {
                Location = new Point(360, 12),
                Size = new Size(486, 22),
                ForeColor = C(SUB),
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AutoEllipsis = true
            };
            top.Controls.Add(_lblMode);
            top.Controls.Add(_lblSummary);

            Button bRefresh = MakeBtn(TrainerL10n.T("刷新列表", "Refresh"), 14, 46, 92, 30, false);
            bRefresh.Click += (s, e) => RefreshRockets();
            top.Controls.Add(bRefresh);

            top.Controls.Add(new Label
            {
                Text = TrainerL10n.T("航行倍速", "Flight Speed"),
                Location = new Point(120, 52),
                Size = new Size(86, 20),
                ForeColor = C(SUB)
            });

            for (int i = 0; i < SpdVals.Length; i++)
            {
                float mv = SpdVals[i];
                string lbl = (i == 0) ? TrainerL10n.T("1× 原版", "1x") : (mv.ToString("0", CultureInfo.InvariantCulture) + "×");
                Button bs = MakeBtn(lbl, 210 + i * 74, 46, 68, 30, false);
                bs.Click += (s, e) => SetFlightSpeed(mv);
                _spdBtns[i] = bs;
                top.Controls.Add(bs);
            }
            Controls.Add(top);

            Panel hdr = new Panel { Dock = DockStyle.Top, Width = 860, Height = 26, BackColor = C(0x162426) };
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("火箭名称", "Rocket Name"), Location = new Point(14, 4), Size = new Size(240, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("状态", "Status"), Location = new Point(260, 4), Size = new Size(130, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("燃料", "Fuel"), Location = new Point(396, 4), Size = new Size(124, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("氧化剂", "Oxidizer"), Location = new Point(526, 4), Size = new Size(124, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("剩余航程 / 预计时间", "Remaining / ETA"), Location = new Point(656, 4), Size = new Size(190, 20), ForeColor = C(SUB) });
            Controls.Add(hdr);
            hdr.BringToFront();

            Panel bot = new Panel { Dock = DockStyle.Bottom, Width = 860, Height = 72, BackColor = C(CARD) };
            Button bFillSel = MakeBtn(TrainerL10n.T("补满选中 (燃料/氧化/舱氧)", "Fill Selected (Fuel/Ox/O2)"), 14, 20, 208, 32, true);
            bFillSel.Click += (s, e) => RunFill(SelectedKeyOrDefault());
            Button bArrSel = MakeBtn(TrainerL10n.T("选中一键直达", "Arrive Selected"), 230, 20, 128, 32, false);
            bArrSel.Click += (s, e) => RunArrive(SelectedKeyOrDefault());
            Button bFillAll = MakeBtn(TrainerL10n.T("补满全部火箭", "Fill All"), 366, 20, 128, 32, false);
            bFillAll.Click += (s, e) => RunFill("all");
            Button bArrAll = MakeBtn(TrainerL10n.T("全部一键直达", "Arrive All"), 502, 20, 128, 32, false);
            bArrAll.Click += (s, e) => RunArrive("all");
            Button bClose = MakeBtn(TrainerL10n.T("关闭", "Close"), 758, 20, 88, 32, false);
            bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bClose.Click += (s, e) => Close();
            bot.Controls.AddRange(new Control[] { bFillSel, bArrSel, bFillAll, bArrAll, bClose });
            Controls.Add(bot);

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 32,
                IntegralHeight = false
            };
            _list.DrawItem += DrawRocketItem;
            Controls.Add(_list);
            _list.BringToFront();
        }

        string SelectedKeyOrDefault()
        {
            RocketRow r = _list.SelectedItem as RocketRow;
            return r != null ? r.Key : "selected";
        }

        void RefreshRockets()
        {
            _rows.Clear();
            if (_bridge == null)
            {
                _lblMode.Text = TrainerL10n.T("● 未连接游戏存档", "● Not connected to save");
                _lblMode.ForeColor = C(WARN);
                _lblSummary.Text = "";
                _list.Items.Clear();
                UpdateSpeedBtnStyles();
                return;
            }
            string err;
            string resp = _bridge.RunHelperCmd("ROCKETLIST", out err, 5000);
            if (string.IsNullOrEmpty(resp) || !resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                _lblMode.Text = TrainerL10n.T("● 当前无法读取火箭数据", "● Unable to read rockets");
                _lblMode.ForeColor = C(WARN);
                _lblSummary.Text = UiMessage.Humanize(err);
                return;
            }
            string[] lines = resp.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string hdr = lines[0].StartsWith("OK ", StringComparison.OrdinalIgnoreCase) ? lines[0].Substring(3) : lines[0];
                string[] parts = hdr.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("mode:", StringComparison.OrdinalIgnoreCase)) _mode = parts[i].Substring(5).Trim();
                    else if (parts[i].StartsWith("speed:", StringComparison.OrdinalIgnoreCase))
                        float.TryParse(parts[i].Substring(6).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _speedMult);
                }
            }
            int selIdx = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 12) continue;
                RocketRow r = new RocketRow
                {
                    Key = c[0].Trim(),
                    Name = c[1].Trim(),
                    Status = c[2].Trim(),
                    Traveling = c[3].Trim() == "1",
                    HasInterior = c[11].Trim() == "1",
                    Selected = c[10].Trim() == "1"
                };
                int.TryParse(c[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r.Nodes);
                float.TryParse(c[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.EtaSec);
                float.TryParse(c[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.FuelCur);
                float.TryParse(c[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.FuelMax);
                float.TryParse(c[8].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.OxCur);
                float.TryParse(c[9].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.OxMax);
                if (r.Selected && selIdx < 0) selIdx = _rows.Count;
                _rows.Add(r);
            }
            _lblMode.Text = _mode == "exp1"
                ? TrainerL10n.T("● 《眼冒金星！》集群火箭模式", "● Spaced Out! Cluster Rockets")
                : TrainerL10n.T("● 本体太空任务模式", "● Base Game Space Missions");
            _lblMode.ForeColor = C(ACC);
            _lblSummary.Text = TrainerL10n.F("共 {0} 艘火箭 · 航速 {1:0.#}×", "{0} rocket(s) · {1:0.#}x speed", _rows.Count, _speedMult);

            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < _rows.Count; i++) _list.Items.Add(_rows[i]);
            _list.EndUpdate();
            if (_list.Items.Count > 0) _list.SelectedIndex = selIdx >= 0 ? selIdx : 0;
            UpdateSpeedBtnStyles();
        }

        void UpdateSpeedBtnStyles()
        {
            for (int i = 0; i < SpdVals.Length; i++)
            {
                bool on = Math.Abs(_speedMult - SpdVals[i]) < 0.1f;
                _spdBtns[i].BackColor = C(on ? ACC : BTN);
                _spdBtns[i].ForeColor = C(on ? 0x0E231C : TXT);
            }
        }

        void SetFlightSpeed(float mult)
        {
            if (_bridge == null) return;
            string err;
            string resp = _bridge.RunHelperCmd("ROCKETSPEED " + mult.ToString("0.#", CultureInfo.InvariantCulture), out err, 5000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                _speedMult = mult;
                UpdateSpeedBtnStyles();
                if (_log != null) _log(string.Format("[火箭] 全局航行倍速已设为 {0:0.#}×", mult));
                RefreshRockets();
            }
        }

        void RunFill(string key)
        {
            if (_bridge == null) return;
            string err;
            string resp = _bridge.RunHelperCmd("ROCKETFILL " + key, out err, 8000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                if (_log != null) _log("[火箭] 补满完成：" + resp);
                RefreshRockets();
            }
            else if (_log != null) _log("[失败] 火箭补满：" + UiMessage.Humanize(!string.IsNullOrEmpty(resp) ? resp : err));
        }

        void RunArrive(string key)
        {
            if (_bridge == null) return;
            string err;
            string resp = _bridge.RunHelperCmd("ROCKETARRIVE " + key, out err, 8000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                if (_log != null) _log("[火箭] 一键直达完成：" + resp);
                RefreshRockets();
            }
            else if (_log != null) _log("[失败] 火箭直达：" + UiMessage.Humanize(!string.IsNullOrEmpty(resp) ? resp : err));
        }

        void DrawRocketItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            RocketRow r = _list.Items[e.Index] as RocketRow;
            if (r == null) return;
            float s = DpiHelper.GetDpiScale(this);
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? C(0x173B33) : ((e.Index & 1) == 1 ? C(0x161A22) : C(CARD))))
                e.Graphics.FillRectangle(bg, e.Bounds);
            if (sel) using (SolidBrush ac = new SolidBrush(C(ACC))) e.Graphics.FillRectangle(ac, e.Bounds.X, e.Bounds.Y, Math.Max(2, (int)Math.Round(3 * s)), e.Bounds.Height);

            string nm = (r.Selected ? "★ " : "") + r.Name + (r.HasInterior ? "" : "");
            string fuel = r.FuelMax > 0.1f ? string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}", r.FuelCur, r.FuelMax) : "—";
            string ox = r.OxMax > 0.1f ? string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}", r.OxCur, r.OxMax) : "—";
            string eta = r.Traveling
                ? string.Format(CultureInfo.InvariantCulture, TrainerL10n.T("{0} 格 · {1:0}s", "{0} hex · {1:0}s"), r.Nodes, r.EtaSec)
                : TrainerL10n.T("停靠/待命", "Docked/Idle");

            Font f = e.Font ?? Font;
            int ty = e.Bounds.Y, th = e.Bounds.Height;
            TextFormatFlags tff = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, nm, f, new Rectangle(e.Bounds.X + (int)Math.Round(14 * s), ty, (int)Math.Round(240 * s), th), sel ? Color.White : C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, r.Status, f, new Rectangle(e.Bounds.X + (int)Math.Round(260 * s), ty, (int)Math.Round(130 * s), th), C(r.Traveling ? ACC : SUB), tff);
            TextRenderer.DrawText(e.Graphics, fuel, f, new Rectangle(e.Bounds.X + (int)Math.Round(396 * s), ty, (int)Math.Round(124 * s), th), C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, ox, f, new Rectangle(e.Bounds.X + (int)Math.Round(526 * s), ty, (int)Math.Round(124 * s), th), C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, eta, f, new Rectangle(e.Bounds.X + (int)Math.Round(656 * s), ty, (int)Math.Round(190 * s), th), C(r.Traveling ? WARN : SUB), tff);
        }
    }
}
