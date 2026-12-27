using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    internal sealed class DlcManagerForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, BTN = 0x2A3140;

        readonly Bridge _bridge;
        readonly string _gameDir;
        readonly Action<string> _log;
        readonly Action _onChanged;

        List<DlcStatusRow> _rows = new List<DlcStatusRow>();
        bool _liveMode;
        bool _dirty;
        bool _inSave;
        string _prefsPath = GameInstallationDetector.KPlayerPrefsPath;

        Label _lblMode, _lblSummary, _lblDetail, _lblNotice;
        Button _btnRestart, _btnToggleSel;
        ListBox _list;

        public DlcManagerForm(Bridge bridge, string gameDir, Action<string> log, Action onChanged)
        {
            _bridge = bridge;
            _gameDir = gameDir;
            _log = log;
            _onChanged = onChanged;

            Text = TrainerL10n.T("DLC 管理器（扩展与装扮包）", "DLC Manager (Expansions & Cosmetics)");
            ClientSize = new Size(860, 560);
            MinimumSize = new Size(760, 440);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            ReloadDlcs();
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
            // Explicitly set Width BEFORE adding right-anchored controls (prevents DPI right-overflow trap)
            Panel top = new Panel { Dock = DockStyle.Top, Width = 860, Height = 96, BackColor = C(CARD) };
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

            Button bRefresh = MakeBtn(TrainerL10n.T("刷新状态", "Refresh"), 14, 46, 92, 30, false);
            bRefresh.Click += (s, e) => ReloadDlcs();
            Button bEnAll = MakeBtn(TrainerL10n.T("全部启用已购", "Enable Owned"), 114, 46, 118, 30, false);
            bEnAll.Click += (s, e) => ApplyPresetAll(true);
            Button bDisAll = MakeBtn(TrainerL10n.T("仅本体(全关)", "Base Only"), 240, 46, 118, 30, false);
            bDisAll.Click += (s, e) => ApplyPresetAll(false);
            Button bOpenDir = MakeBtn(TrainerL10n.T("打开配置目录", "Config Dir"), 366, 46, 118, 30, false);
            bOpenDir.Click += (s, e) => OpenConfigDir();

            _btnRestart = MakeBtn(TrainerL10n.T("保存并重启游戏", "Restart Game"), 706, 46, 140, 30, true);
            _btnRestart.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRestart.Enabled = false;
            _btnRestart.Click += (s, e) => RestartGameClicked();

            top.Controls.AddRange(new Control[] { bRefresh, bEnAll, bDisAll, bOpenDir, _btnRestart });
            Controls.Add(top);

            Panel hdr = new Panel { Dock = DockStyle.Top, Width = 860, Height = 26, BackColor = C(0x162426) };
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("启用", "On"), Location = new Point(12, 4), Size = new Size(44, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("类型", "Type"), Location = new Point(62, 4), Size = new Size(88, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("DLC 名称", "DLC Name"), Location = new Point(156, 4), Size = new Size(270, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("拥有/安装", "Ownership"), Location = new Point(432, 4), Size = new Size(100, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("当前状态", "Status"), Location = new Point(538, 4), Size = new Size(180, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "Steam ID", Location = new Point(724, 4), Size = new Size(116, 20), ForeColor = C(SUB) });
            Controls.Add(hdr);
            hdr.BringToFront();

            Panel bot = new Panel { Dock = DockStyle.Bottom, Width = 860, Height = 82, BackColor = C(CARD) };
            _lblDetail = new Label
            {
                Location = new Point(14, 10),
                Size = new Size(600, 22),
                ForeColor = C(TXT),
                AutoEllipsis = true
            };
            _lblNotice = new Label
            {
                Location = new Point(14, 40),
                Size = new Size(600, 28),
                ForeColor = C(SUB),
                Text = TrainerL10n.T(
                    "提示：开关写入官方 kplayerprefs.yaml，仅对已购/已装 DLC 生效；重启后生效。",
                    "Note: Writes kplayerprefs.yaml for owned DLCs only. Restart to apply."),
                AutoEllipsis = true
            };
            _btnToggleSel = MakeBtn(TrainerL10n.T("启用 / 禁用选中", "Toggle Selected"), 626, 24, 128, 34, true);
            _btnToggleSel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnToggleSel.Click += (s, e) => ToggleSelected();
            Button bClose = MakeBtn(TrainerL10n.T("关闭", "Close"), 762, 24, 84, 34, false);
            bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bClose.Click += (s, e) => Close();

            bot.Controls.AddRange(new Control[] { _lblDetail, _lblNotice, _btnToggleSel, bClose });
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
            _list.DrawItem += DrawDlcItem;
            _list.SelectedIndexChanged += (s, e) => UpdateDetail();
            _list.DoubleClick += (s, e) => ToggleSelected();
            Controls.Add(_list);
            _list.BringToFront();
        }

        DlcStatusRow SelectedRow() { return _list.SelectedItem as DlcStatusRow; }

        void ReloadDlcs()
        {
            string err;
            _rows = DlcManagerService.LoadDlcs(_bridge, _gameDir, out _liveMode, out _dirty, out _inSave, out _prefsPath, out err);

            _lblMode.Text = _liveMode
                ? TrainerL10n.T("● 实时连接模式（KPlayerPrefs / Steam）", "● Live Mode (KPlayerPrefs / Steam)")
                : TrainerL10n.T("● 离线文件模式（kplayerprefs.yaml）", "● Offline Mode (kplayerprefs.yaml)");
            _lblMode.ForeColor = C(_liveMode ? ACC : WARN);

            int installed = 0, configuredOn = 0;
            bool anyDirty = _dirty;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Installed) installed++;
                if (_rows[i].Installed && _rows[i].Configured) configuredOn++;
                if (_rows[i].Dirty) anyDirty = true;
            }
            _dirty = anyDirty;

            string dirtyTag = _dirty
                ? TrainerL10n.T(" · 修改待重启生效", " · Restart to apply")
                : "";
            _lblSummary.Text = TrainerL10n.IsEnglish
                ? string.Format("Total {0} · Installed {1} · Enabled {2}{3}", _rows.Count, installed, configuredOn, dirtyTag)
                : string.Format("共 {0} 个 · 已购/已装 {1} · 已启用 {2}{3}", _rows.Count, installed, configuredOn, dirtyTag);

            _btnRestart.Enabled = _liveMode && _dirty;

            int prevSel = _list.SelectedIndex;
            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < _rows.Count; i++) _list.Items.Add(_rows[i]);
            _list.EndUpdate();

            if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = (prevSel >= 0 && prevSel < _list.Items.Count) ? prevSel : 0;
            }
            UpdateDetail();

            if (!string.IsNullOrEmpty(err) && _log != null)
                _log("[提示] DLC 管理器：" + err);
        }

        void DrawDlcItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            DlcStatusRow r = _list.Items[e.Index] as DlcStatusRow;
            if (r == null) return;

            float s = DpiHelper.GetDpiScale(this);
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? C(0x173B33) : ((e.Index & 1) == 1 ? C(0x161A22) : C(CARD))))
                e.Graphics.FillRectangle(bg, e.Bounds);
            if (sel)
            {
                using (SolidBrush ac = new SolidBrush(C(ACC)))
                    e.Graphics.FillRectangle(ac, e.Bounds.X, e.Bounds.Y, Math.Max(2, (int)Math.Round(3 * s)), e.Bounds.Height);
            }

            string chk = r.Installed ? (r.Configured ? "☑" : "☐") : "—";
            string kind = r.IsCosmetic
                ? TrainerL10n.T("装扮包", "Cosmetic")
                : TrainerL10n.T("玩法扩展", "Expansion");
            string name = TrainerL10n.IsEnglish && !string.IsNullOrEmpty(r.DisplayNameEn) ? r.DisplayNameEn : r.DisplayName;
            string own = r.Installed
                ? TrainerL10n.T("已安装", "Installed")
                : (r.Owned ? TrainerL10n.T("已购未装", "Not Installed") : TrainerL10n.T("未拥有", "Not Owned"));

            string st;
            int stColor = SUB;
            if (!r.Installed)
            {
                st = TrainerL10n.T("不可用", "Unavailable");
            }
            else if (r.Dirty)
            {
                st = r.Configured
                    ? TrainerL10n.T("将启用（重启生效）", "Enable (restart)")
                    : TrainerL10n.T("将禁用（重启生效）", "Disable (restart)");
                stColor = WARN;
            }
            else if (r.Configured)
            {
                st = TrainerL10n.T("已启用", "Enabled");
                stColor = ACC;
            }
            else
            {
                st = TrainerL10n.T("已禁用", "Disabled");
                stColor = SUB;
            }

            Font f = e.Font ?? Font;
            int ty = e.Bounds.Y;
            int th = e.Bounds.Height;
            TextFormatFlags tff = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

            TextRenderer.DrawText(e.Graphics, chk, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(16 * s), ty, (int)Math.Round(36 * s), th),
                C(r.Installed && r.Configured ? ACC : SUB), tff);
            TextRenderer.DrawText(e.Graphics, kind, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(62 * s), ty, (int)Math.Round(88 * s), th),
                C(r.IsCosmetic ? 0xD2A8FF : 0x79C0FF), tff);
            TextRenderer.DrawText(e.Graphics, name, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(156 * s), ty, (int)Math.Round(270 * s), th),
                sel ? Color.White : C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, own, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(432 * s), ty, (int)Math.Round(100 * s), th),
                C(r.Installed ? TXT : SUB), tff);
            TextRenderer.DrawText(e.Graphics, st, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(538 * s), ty, (int)Math.Round(180 * s), th),
                C(stColor), tff);
            TextRenderer.DrawText(e.Graphics, r.SteamAppId, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(724 * s), ty, (int)Math.Round(116 * s), th),
                C(SUB), tff);
        }

        void UpdateDetail()
        {
            DlcStatusRow r = SelectedRow();
            if (r == null)
            {
                _lblDetail.Text = "";
                _btnToggleSel.Enabled = false;
                return;
            }
            string nm = TrainerL10n.IsEnglish && !string.IsNullOrEmpty(r.DisplayNameEn) ? r.DisplayNameEn : r.DisplayName;
            _lblDetail.Text = string.Format("{0}  ·  ID: {1}  ·  kplayerprefs: {1}.ENABLED={2}",
                nm, r.Id, r.Configured ? "1" : "0");
            _btnToggleSel.Enabled = r.Installed;
            _btnToggleSel.Text = r.Configured
                ? TrainerL10n.T("禁用选中 DLC", "Disable Selected")
                : TrainerL10n.T("启用选中 DLC", "Enable Selected");
        }

        void ToggleSelected()
        {
            DlcStatusRow r = SelectedRow();
            if (r == null) return;
            if (!r.Installed)
            {
                MessageBox.Show(this,
                    TrainerL10n.T("该 DLC 未拥有或未安装，无法启用。", "This DLC is not owned or installed."),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool target = !r.Configured;
            bool dirty;
            string err;
            if (DlcManagerService.SetDlcEnabled(_bridge, _liveMode, _gameDir, r.Id, target, out dirty, out err))
            {
                string nm = TrainerL10n.IsEnglish && !string.IsNullOrEmpty(r.DisplayNameEn) ? r.DisplayNameEn : r.DisplayName;
                if (_log != null)
                    _log(string.Format("[DLC] {0} -> {1}（重启游戏生效）", nm, target ? "启用" : "禁用"));
                if (_onChanged != null) _onChanged();
                ReloadDlcs();
            }
            else
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_log != null) _log("[失败] DLC 切换：" + err);
            }
        }

        void ApplyPresetAll(bool enable)
        {
            Dictionary<string, bool> changes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Installed)
                    changes[_rows[i].Id] = enable;
            }
            if (changes.Count == 0) return;

            bool dirty;
            string err;
            if (DlcManagerService.SetBatchEnabled(_bridge, _liveMode, _gameDir, changes, out dirty, out err))
            {
                if (_log != null)
                    _log(enable ? "[DLC] 已全部启用已购 DLC（重启游戏生效）" : "[DLC] 已关闭全部扩展与装扮包，仅保留本体（重启游戏生效）");
                if (_onChanged != null) _onChanged();
                ReloadDlcs();
            }
            else
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_log != null) _log("[失败] DLC 批量切换：" + err);
            }
        }

        void RestartGameClicked()
        {
            if (!_liveMode || _bridge == null) return;
            string msg = _inSave
                ? TrainerL10n.T("当前位于存档内！重启游戏会丢弃未保存的进度。\r\n确认已保存存档并立即重启游戏吗？",
                    "You are currently inside a save! Restarting will lose unsaved progress.\r\nConfirm you have saved and want to restart now?")
                : TrainerL10n.T("立即重启游戏以应用新的 DLC 设置吗？",
                    "Restart Oxygen Not Included now to apply DLC changes?");
            if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo,
                _inSave ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string err;
            if (DlcManagerService.RestartGame(_bridge, out err))
            {
                if (_log != null) _log("[DLC] 已发送重启游戏命令，新 DLC 配置将在重启后生效。");
                Close();
            }
            else
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_log != null) _log("[失败] 重启游戏：" + err);
            }
        }

        void OpenConfigDir()
        {
            try
            {
                string dir = Path.GetDirectoryName(_prefsPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch { }
        }
    }
}
