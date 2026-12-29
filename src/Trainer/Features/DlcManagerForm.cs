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
        List<DlcPresetItem> _presets = new List<DlcPresetItem>();
        DlcDependencyInfo _deps = new DlcDependencyInfo();
        bool _liveMode;
        bool _dirty;
        bool _inSave;
        string _prefsPath = GameInstallationDetector.KPlayerPrefsPath;

        Label _lblMode, _lblSummary, _lblDetail, _lblNotice;
        Button _btnRestart, _btnToggleSel;
        TextBox _txtPresetName;
        ComboBox _cboPreset;
        ListBox _list;

        public DlcManagerForm(Bridge bridge, string gameDir, Action<string> log, Action onChanged)
        {
            _bridge = bridge;
            _gameDir = gameDir;
            _log = log;
            _onChanged = onChanged;

            Text = TrainerL10n.T("DLC 管理器（扩展与装扮包）", "DLC Manager (Expansions & Cosmetics)");
            ClientSize = new Size(880, 608);
            MinimumSize = new Size(780, 480);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            _presets = DlcManagerService.LoadPresets();
            ReloadPresetsUi();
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
            Panel top = new Panel { Dock = DockStyle.Top, Width = 880, Height = 92, BackColor = C(CARD) };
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
                Size = new Size(506, 22),
                ForeColor = C(SUB),
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AutoEllipsis = true
            };
            top.Controls.Add(_lblMode);
            top.Controls.Add(_lblSummary);

            Button bRefresh = MakeBtn(TrainerL10n.T("刷新状态", "Refresh"), 14, 46, 82, 30, false);
            bRefresh.Click += (s, e) => ReloadDlcs();
            Button bEnAll = MakeBtn(TrainerL10n.T("全部启用已购", "All Owned"), 102, 46, 108, 30, false);
            bEnAll.Click += (s, e) => ApplyPresetMode(0);
            Button bBaseCos = MakeBtn(TrainerL10n.T("本体+装扮", "Base+Cosmetic"), 216, 46, 114, 30, false);
            bBaseCos.Click += (s, e) => ApplyPresetMode(1);
            Button bExp1Only = MakeBtn(TrainerL10n.T("仅眼冒金星", "SO Only"), 336, 46, 102, 30, false);
            bExp1Only.Click += (s, e) => ApplyPresetMode(2);
            Button bDisAll = MakeBtn(TrainerL10n.T("仅本体(全关)", "Base Only"), 444, 46, 108, 30, false);
            bDisAll.Click += (s, e) => ApplyPresetMode(3);
            Button bOpenDir = MakeBtn(TrainerL10n.T("配置目录", "Config Dir"), 558, 46, 88, 30, false);
            bOpenDir.Click += (s, e) => OpenConfigDir();

            _btnRestart = MakeBtn(TrainerL10n.T("保存并重启游戏", "Restart Game"), 726, 46, 140, 30, true);
            _btnRestart.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRestart.Enabled = false;
            _btnRestart.Click += (s, e) => RestartGameClicked();

            top.Controls.AddRange(new Control[] { bRefresh, bEnAll, bBaseCos, bExp1Only, bDisAll, bOpenDir, _btnRestart });
            Controls.Add(top);

            Panel hdr = new Panel { Dock = DockStyle.Top, Width = 880, Height = 26, BackColor = C(0x162426) };
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("启用", "On"), Location = new Point(12, 4), Size = new Size(44, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("类型", "Type"), Location = new Point(62, 4), Size = new Size(88, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("DLC 名称", "DLC Name"), Location = new Point(156, 4), Size = new Size(268, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("依赖提醒", "Dependency"), Location = new Point(430, 4), Size = new Size(124, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = TrainerL10n.T("当前状态", "Status"), Location = new Point(560, 4), Size = new Size(182, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "Steam ID", Location = new Point(748, 4), Size = new Size(116, 20), ForeColor = C(SUB) });
            Controls.Add(hdr);
            hdr.BringToFront();

            Panel bot = new Panel { Dock = DockStyle.Bottom, Width = 880, Height = 112, BackColor = C(CARD) };
            _lblDetail = new Label
            {
                Location = new Point(14, 10),
                Size = new Size(610, 22),
                ForeColor = C(TXT),
                AutoEllipsis = true
            };
            _lblNotice = new Label
            {
                Location = new Point(14, 36),
                Size = new Size(610, 22),
                ForeColor = C(SUB),
                Text = TrainerL10n.T(
                    "提示：开关写入官方 kplayerprefs.yaml，仅对已购/已装 DLC 生效；重启后生效。",
                    "Note: Writes kplayerprefs.yaml for owned DLCs only. Restart to apply."),
                AutoEllipsis = true
            };
            _btnToggleSel = MakeBtn(TrainerL10n.T("启用 / 禁用选中", "Toggle Selected"), 640, 14, 134, 34, true);
            _btnToggleSel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnToggleSel.Click += (s, e) => ToggleSelected();
            Button bClose = MakeBtn(TrainerL10n.T("关闭", "Close"), 782, 14, 84, 34, false);
            bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bClose.Click += (s, e) => Close();

            _txtPresetName = new TextBox
            {
                Location = new Point(14, 70),
                Size = new Size(156, 24),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle
            };
            Button bSaveP = MakeBtn(TrainerL10n.T("保存当前方案", "Save Preset"), 178, 68, 118, 28, false);
            bSaveP.Click += (s, e) => SaveCurrentPreset();
            _cboPreset = new ComboBox
            {
                Location = new Point(308, 70),
                Size = new Size(196, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT)
            };
            Button bApplyP = MakeBtn(TrainerL10n.T("应用方案", "Apply"), 512, 68, 86, 28, true);
            bApplyP.Click += (s, e) => ApplySelectedPreset();
            Button bDelP = MakeBtn(TrainerL10n.T("删除方案", "Delete"), 606, 68, 86, 28, false);
            bDelP.Click += (s, e) => DeleteSelectedPreset();

            bot.Controls.AddRange(new Control[] { _lblDetail, _lblNotice, _btnToggleSel, bClose, _txtPresetName, bSaveP, _cboPreset, bApplyP, bDelP });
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
            _rows = DlcManagerService.LoadDlcs(_bridge, _gameDir, out _liveMode, out _dirty, out _inSave, out _prefsPath, out _deps, out err);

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
                ? TrainerL10n.T(" · 待重启生效", " · Restart to apply")
                : "";
            _lblSummary.Text = TrainerL10n.IsEnglish
                ? string.Format("Total {0} · Installed {1} · Enabled {2}{3}", _rows.Count, installed, configuredOn, dirtyTag)
                : string.Format("共 {0} 个 · 已装 {1} · 已启 {2}{3}", _rows.Count, installed, configuredOn, dirtyTag);

            _btnRestart.Enabled = _liveMode && _dirty;

            int prevSel = _list.SelectedIndex;
            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < _rows.Count; i++) _list.Items.Add(_rows[i]);
            _list.EndUpdate();

            if (_list.Items.Count > 0)
                _list.SelectedIndex = (prevSel >= 0 && prevSel < _list.Items.Count) ? prevSel : 0;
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

            string dep = "—";
            int depColor = SUB;
            if (r.UsedBySave && r.UsedByMods.Count > 0) { dep = TrainerL10n.T("存档+模组依赖", "Save+Mod"); depColor = WARN; }
            else if (r.UsedBySave) { dep = TrainerL10n.T("存档依赖", "Save Dep"); depColor = WARN; }
            else if (r.UsedByMods.Count > 0) { dep = TrainerL10n.T("模组依赖", "Mod Dep"); depColor = WARN; }
            else if (!r.Installed) { dep = r.Owned ? TrainerL10n.T("未安装", "No Files") : TrainerL10n.T("未拥有", "Not Owned"); }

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
                new Rectangle(e.Bounds.X + (int)Math.Round(156 * s), ty, (int)Math.Round(268 * s), th),
                sel ? Color.White : C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, dep, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(430 * s), ty, (int)Math.Round(124 * s), th),
                C(depColor), tff);
            TextRenderer.DrawText(e.Graphics, st, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(560 * s), ty, (int)Math.Round(182 * s), th),
                C(stColor), tff);
            TextRenderer.DrawText(e.Graphics, r.SteamAppId, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(748 * s), ty, (int)Math.Round(116 * s), th),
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
            string extra = "";
            if (r.UsedBySave && !string.IsNullOrEmpty(_deps.SaveName))
                extra += "  ·  " + TrainerL10n.T("存档: ", "Save: ") + _deps.SaveName;
            if (r.UsedByMods.Count > 0)
                extra += "  ·  " + TrainerL10n.T("模组: ", "Mods: ") + string.Join(", ", r.UsedByMods.ToArray());
            _lblDetail.Text = nm + "  ·  " + r.Id + "=" + (r.Configured ? "1" : "0") + extra;
            _btnToggleSel.Enabled = r.Installed;
            _btnToggleSel.Text = r.Configured
                ? TrainerL10n.T("禁用选中 DLC", "Disable Selected")
                : TrainerL10n.T("启用选中 DLC", "Enable Selected");
        }

        bool ConfirmDepWarning(Dictionary<string, bool> changes)
        {
            string warn = DlcManagerService.BuildDisableWarning(_rows, changes, _deps, TrainerL10n.IsEnglish);
            if (string.IsNullOrEmpty(warn)) return true;
            return MessageBox.Show(this, warn, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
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
            Dictionary<string, bool> changes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            changes[r.Id] = target;
            if (!ConfirmDepWarning(changes)) return;

            bool dirty;
            string err;
            if (DlcManagerService.SetBatchEnabled(_bridge, _liveMode, _gameDir, changes, out dirty, out err))
            {
                string nm = TrainerL10n.IsEnglish && !string.IsNullOrEmpty(r.DisplayNameEn) ? r.DisplayNameEn : r.DisplayName;
                if (_log != null) _log(string.Format("[DLC] {0} -> {1}（重启游戏生效）", nm, target ? "启用" : "禁用"));
                if (_onChanged != null) _onChanged();
                ReloadDlcs();
            }
            else
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_log != null) _log("[失败] DLC 切换：" + err);
            }
        }

        void ApplyPresetMode(int mode)
        {
            // 0=all owned, 1=base+cosmetics, 2=exp1 only, 3=base only
            Dictionary<string, bool> changes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _rows.Count; i++)
            {
                DlcStatusRow r = _rows[i];
                if (!r.Installed) continue;
                bool en = false;
                if (mode == 0) en = true;
                else if (mode == 1) en = r.IsCosmetic;
                else if (mode == 2) en = string.Equals(r.Id, "EXPANSION1_ID", StringComparison.OrdinalIgnoreCase);
                changes[r.Id] = en;
            }
            ApplyChangesWithGuard(changes, mode == 0 ? "全部启用已购" : (mode == 1 ? "仅本体+装扮包" : (mode == 2 ? "仅眼冒金星！" : "仅本体（全关）")));
        }

        void ApplyChangesWithGuard(Dictionary<string, bool> changes, string label)
        {
            if (changes.Count == 0) return;
            if (!ConfirmDepWarning(changes)) return;

            bool dirty;
            string err;
            if (DlcManagerService.SetBatchEnabled(_bridge, _liveMode, _gameDir, changes, out dirty, out err))
            {
                if (_log != null) _log("[DLC] 已应用方案「" + label + "」（重启游戏生效）");
                if (_onChanged != null) _onChanged();
                ReloadDlcs();
            }
            else
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_log != null) _log("[失败] DLC 批量切换：" + err);
            }
        }

        void ReloadPresetsUi()
        {
            _cboPreset.Items.Clear();
            for (int i = 0; i < _presets.Count; i++)
                _cboPreset.Items.Add(_presets[i].Name + " (" + _presets[i].EnabledIds.Count + ")");
            if (_cboPreset.Items.Count > 0) _cboPreset.SelectedIndex = 0;
        }

        void SaveCurrentPreset()
        {
            string nm = (_txtPresetName.Text ?? "").Trim();
            if (nm.Length == 0) return;
            DlcPresetItem p = new DlcPresetItem { Name = nm };
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].Installed && _rows[i].Configured) p.EnabledIds.Add(_rows[i].Id);
            _presets.RemoveAll(x => string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase));
            _presets.Add(p);
            DlcManagerService.SavePresets(_presets);
            _txtPresetName.Text = "";
            ReloadPresetsUi();
        }

        void ApplySelectedPreset()
        {
            int idx = _cboPreset.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;
            DlcPresetItem p = _presets[idx];
            HashSet<string> set = new HashSet<string>(p.EnabledIds, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> changes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].Installed) changes[_rows[i].Id] = set.Contains(_rows[i].Id);
            ApplyChangesWithGuard(changes, p.Name);
        }

        void DeleteSelectedPreset()
        {
            int idx = _cboPreset.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;
            _presets.RemoveAt(idx);
            DlcManagerService.SavePresets(_presets);
            ReloadPresetsUi();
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
