using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    internal sealed class ModManagerForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, BTN = 0x2A3140;
        readonly Bridge _bridge;
        readonly Action<string> _log;

        List<ModEntryRow> _all = new List<ModEntryRow>();
        List<ModEntryRow> _shown = new List<ModEntryRow>();
        List<ModPresetItem> _presets = new List<ModPresetItem>();
        bool _liveMode;
        bool _dirty;
        bool _steamReady;
        string _modsDir = ModManagerService.DefaultModsDir;

        Label _lblMode, _lblSummary, _lblDetail;
        CheckBox _chkKeepSelf;
        ComboBox _cboFilter, _cboPreset;
        TextBox _txtSearch, _txtPresetName;
        ListBox _list;

        public ModManagerForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;

            Text = TrainerL10n.T("模组管理器与统一更新", "Mod Manager & Updater");
            ClientSize = new Size(940, 640);
            MinimumSize = new Size(800, 520);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            DpiHelper.ScaleLayout(this);
            _presets = ModManagerService.LoadPresets();
            ReloadPresetsUi();
            ReloadMods();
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
            Panel top = new Panel { Dock = DockStyle.Top, Width = 940, Height = 108, BackColor = C(CARD), Padding = new Padding(12) };
            _lblMode = new Label { Location = new Point(12, 10), Size = new Size(260, 22), ForeColor = C(ACC), Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold) };
            _lblSummary = new Label { Location = new Point(280, 12), Size = new Size(646, 20), ForeColor = C(SUB), TextAlign = ContentAlignment.MiddleRight, Anchor = AnchorStyles.Top | AnchorStyles.Right, AutoEllipsis = true };
            top.Controls.AddRange(new Control[] { _lblMode, _lblSummary });

            Button bRefresh = MakeBtn(TrainerL10n.T("刷新列表", "Refresh"), 12, 38, 86, 28, false);
            bRefresh.Click += (s, e) => ReloadMods();
            Button bUpdAll = MakeBtn(TrainerL10n.T("一键更新全部", "Update Outdated"), 104, 38, 122, 28, true);
            bUpdAll.Click += (s, e) => RunUpdate("outdated");
            Button bForceSel = MakeBtn(TrainerL10n.T("强制更新选中", "Sync Selected"), 232, 38, 114, 28, false);
            bForceSel.Click += (s, e) => { ModEntryRow r = SelectedRow(); if (r != null) RunUpdate(r.Id); };
            Button bEnAll = MakeBtn(TrainerL10n.T("全部启用", "Enable All"), 354, 38, 80, 28, false);
            bEnAll.Click += (s, e) => RunEnableAll(true);
            Button bDisAll = MakeBtn(TrainerL10n.T("全部禁用", "Disable All"), 440, 38, 80, 28, false);
            bDisAll.Click += (s, e) => RunEnableAll(false);
            _chkKeepSelf = new CheckBox { Text = TrainerL10n.T("保留本修改器", "Keep self"), Checked = true, ForeColor = C(TXT), Location = new Point(528, 42), Size = new Size(108, 22) };
            Button bOpenDir = MakeBtn(TrainerL10n.T("打开模组目录", "Mods Dir"), 642, 38, 108, 28, false);
            bOpenDir.Click += (s, e) => OpenDir(_modsDir);
            top.Controls.AddRange(new Control[] { bRefresh, bUpdAll, bForceSel, bEnAll, bDisAll, _chkKeepSelf, bOpenDir });

            _cboFilter = new ComboBox { Location = new Point(12, 74), Size = new Size(138, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C(INPUT), ForeColor = C(TXT) };
            _cboFilter.Items.AddRange(new object[] { "全部", "Steam 创意工坊", "本地 / Dev", "已启用", "待更新" });
            _cboFilter.SelectedIndex = 0;
            _cboFilter.SelectedIndexChanged += (s, e) => ApplyFilter();
            _txtSearch = new TextBox { Location = new Point(160, 74), Size = new Size(220, 24), BackColor = C(INPUT), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
            _txtSearch.TextChanged += (s, e) => ApplyFilter();

            Button bToggle = MakeBtn(TrainerL10n.T("启停选中", "Toggle"), 396, 72, 82, 26, false);
            bToggle.Click += (s, e) => ToggleSelected();
            Button bUp = MakeBtn("↑", 484, 72, 34, 26, false);
            bUp.Click += (s, e) => MoveSelected(-1);
            Button bDn = MakeBtn("↓", 522, 72, 34, 26, false);
            bDn.Click += (s, e) => MoveSelected(1);
            top.Controls.AddRange(new Control[] { _cboFilter, _txtSearch, bToggle, bUp, bDn });
            Controls.Add(top);

            // Column header
            Panel hdr = new Panel { Dock = DockStyle.Top, Width = 940, Height = 26, BackColor = C(0x162426) };
            hdr.Controls.Add(new Label { Text = "#", Location = new Point(8, 4), Size = new Size(28, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "启用", Location = new Point(40, 4), Size = new Size(44, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "来源", Location = new Point(90, 4), Size = new Size(64, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "模组名称", Location = new Point(160, 4), Size = new Size(340, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "版本", Location = new Point(510, 4), Size = new Size(92, 20), ForeColor = C(SUB) });
            hdr.Controls.Add(new Label { Text = "状态", Location = new Point(612, 4), Size = new Size(260, 20), ForeColor = C(SUB) });
            Controls.Add(hdr);
            hdr.BringToFront();

            // Footer presets & detail
            Panel bot = new Panel { Dock = DockStyle.Bottom, Width = 940, Height = 82, BackColor = C(CARD) };
            _lblDetail = new Label { Location = new Point(12, 8), Size = new Size(660, 20), ForeColor = C(SUB), AutoEllipsis = true };
            Button bWs = MakeBtn(TrainerL10n.T("打开工坊页", "Workshop"), 700, 5, 110, 26, false);
            bWs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bWs.Click += (s, e) => { ModEntryRow r = SelectedRow(); if (r != null && r.Platform == "Steam") { try { Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=" + r.Id); } catch { } } };
            Button bModDir = MakeBtn(TrainerL10n.T("打开目录", "Folder"), 818, 5, 110, 26, false);
            bModDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bModDir.Click += (s, e) => { ModEntryRow r = SelectedRow(); if (r != null) OpenDir(r.InstallPath); };
            bot.Controls.AddRange(new Control[] { _lblDetail, bWs, bModDir });

            _txtPresetName = new TextBox { Location = new Point(12, 42), Size = new Size(140, 24), BackColor = C(INPUT), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
            Button bSaveP = MakeBtn(TrainerL10n.T("保存当前为方案", "Save Preset"), 160, 40, 120, 28, false);
            bSaveP.Click += (s, e) => SaveCurrentPreset();
            _cboPreset = new ComboBox { Location = new Point(292, 42), Size = new Size(180, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C(INPUT), ForeColor = C(TXT) };
            Button bApplyP = MakeBtn(TrainerL10n.T("应用方案", "Apply"), 480, 40, 84, 28, true);
            bApplyP.Click += (s, e) => ApplySelectedPreset();
            Button bDelP = MakeBtn(TrainerL10n.T("删除方案", "Delete"), 572, 40, 84, 28, false);
            bDelP.Click += (s, e) => DeleteSelectedPreset();
            bot.Controls.AddRange(new Control[] { _txtPresetName, bSaveP, _cboPreset, bApplyP, bDelP });
            Controls.Add(bot);

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 26,
                IntegralHeight = false
            };
            _list.DrawItem += DrawModItem;
            _list.SelectedIndexChanged += (s, e) => UpdateDetail();
            _list.DoubleClick += (s, e) => ToggleSelected();
            Controls.Add(_list);
            _list.BringToFront();
        }

        ModEntryRow SelectedRow() { return _list.SelectedItem as ModEntryRow; }

        void ReloadMods()
        {
            string err;
            _all = ModManagerService.LoadMods(_bridge, out _liveMode, out _dirty, out _steamReady, out _modsDir, out err);
            _lblMode.Text = _liveMode
                ? TrainerL10n.T("● 实时连接模式（KMod / Steam）", "● Live Mode (KMod / Steam)")
                : TrainerL10n.T("● 离线文件模式（mods.json）", "● Offline Mode (mods.json)");
            _lblMode.ForeColor = C(_liveMode ? ACC : WARN);
            int en = 0, upd = 0;
            foreach (ModEntryRow r in _all) { if (r.Enabled) en++; if (r.UpdState == "outdated") upd++; }
            _lblSummary.Text = string.Format("共 {0} 个 · 已启用 {1} 个 · 可更新 {2} 个{3}", _all.Count, en, upd, _dirty ? " · 修改已保存，重启生效" : "");
            if (!string.IsNullOrEmpty(err) && _log != null) _log("[提示] 模组管理器：" + err);
            ApplyFilter();
        }

        void ApplyFilter()
        {
            string q = (_txtSearch.Text ?? "").Trim();
            int ft = _cboFilter.SelectedIndex;
            _shown.Clear();
            foreach (ModEntryRow r in _all)
            {
                bool isSteam = string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase);
                if (ft == 1 && !isSteam) continue;
                if (ft == 2 && isSteam) continue;
                if (ft == 3 && !r.Enabled) continue;
                if (ft == 4 && r.UpdState != "outdated") continue;
                if (q.Length > 0 && r.Title.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 && r.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _shown.Add(r);
            }
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (ModEntryRow r in _shown) _list.Items.Add(r);
            _list.EndUpdate();
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            UpdateDetail();
        }

        void DrawModItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            ModEntryRow r = _list.Items[e.Index] as ModEntryRow;
            if (r == null) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? C(0x173B33) : ((e.Index & 1) == 1 ? C(0x161A22) : C(CARD))))
                e.Graphics.FillRectangle(bg, e.Bounds);
            if (sel) using (SolidBrush ac = new SolidBrush(C(ACC))) e.Graphics.FillRectangle(ac, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);

            string st = r.Crashes > 0 ? ("崩溃 " + r.Crashes + " 次")
                : (r.UpdState == "downloading" ? "下载中…"
                : (r.UpdState == "outdated" ? "可更新"
                : (!string.Equals(r.Compat, "OK", StringComparison.OrdinalIgnoreCase) ? r.Compat
                : (r.Active ? "运行中" : (r.Enabled ? "已启用" : "已禁用")))));
            Font f = e.Font ?? Font;
            float s = DpiHelper.GetDpiScale(this);
            int ty = e.Bounds.Y;
            int th = e.Bounds.Height;
            TextFormatFlags tff = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, (r.Index + 1).ToString(), f,
                new Rectangle(e.Bounds.X + (int)Math.Round(8 * s), ty, (int)Math.Round(28 * s), th), C(SUB), tff);
            TextRenderer.DrawText(e.Graphics, r.Enabled ? "☑" : "☐", f,
                new Rectangle(e.Bounds.X + (int)Math.Round(44 * s), ty, (int)Math.Round(34 * s), th), C(r.Enabled ? ACC : SUB), tff);
            TextRenderer.DrawText(e.Graphics, r.Platform, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(90 * s), ty, (int)Math.Round(64 * s), th), C(SUB), tff);
            TextRenderer.DrawText(e.Graphics, r.Title, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(160 * s), ty, (int)Math.Round(340 * s), th), sel ? Color.White : C(TXT), tff);
            TextRenderer.DrawText(e.Graphics, string.IsNullOrEmpty(r.VerStr) ? "—" : r.VerStr, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(510 * s), ty, (int)Math.Round(92 * s), th), C(SUB), tff);
            TextRenderer.DrawText(e.Graphics, st, f,
                new Rectangle(e.Bounds.X + (int)Math.Round(612 * s), ty, (int)Math.Round(260 * s), th), C(r.UpdState == "outdated" ? WARN : SUB), tff);
        }

        void UpdateDetail()
        {
            ModEntryRow r = SelectedRow();
            if (r == null) { _lblDetail.Text = ""; return; }
            string dir = r.InstallPath ?? "";
            if (dir.Length > 48) dir = "…" + dir.Substring(dir.Length - 46);
            _lblDetail.Text = "ID: " + r.Id + "  ·  " + r.StaticId + "  ·  " + dir;
        }

        void ToggleSelected()
        {
            ModEntryRow r = SelectedRow();
            if (r == null) return;
            string err;
            if (ModManagerService.ToggleMod(_bridge, _liveMode, r, !r.Enabled, out err)) ReloadMods();
            else if (_log != null) _log("[失败] 切换模组：" + err);
        }

        void MoveSelected(int delta)
        {
            ModEntryRow r = SelectedRow();
            if (r == null) return;
            int target = r.Index + delta;
            if (target < 0 || target >= _all.Count) return;
            string err;
            if (ModManagerService.MoveMod(_bridge, _liveMode, r.Index, target, out err)) ReloadMods();
        }

        void RunEnableAll(bool en)
        {
            string err;
            if (ModManagerService.EnableAll(_bridge, _liveMode, en, _chkKeepSelf.Checked, out err)) ReloadMods();
            else if (_log != null) _log("[失败] 批量操作：" + err);
        }

        void RunUpdate(string mode)
        {
            string err;
            string res = ModManagerService.UpdateMods(_bridge, _liveMode, mode, _all, out err);
            if (_log != null) _log(res != null ? ("[完成] 模组更新：" + res) : ("[失败] 模组更新：" + err));
            ReloadMods();
        }

        void ReloadPresetsUi()
        {
            _cboPreset.Items.Clear();
            foreach (ModPresetItem p in _presets) _cboPreset.Items.Add(p.Name + " (" + p.ModKeys.Count + ")");
            if (_cboPreset.Items.Count > 0) _cboPreset.SelectedIndex = 0;
        }

        void SaveCurrentPreset()
        {
            string nm = (_txtPresetName.Text ?? "").Trim();
            if (nm.Length == 0) return;
            ModPresetItem p = new ModPresetItem { Name = nm };
            foreach (ModEntryRow r in _all)
                if (r.Enabled) p.ModKeys.Add(!string.IsNullOrEmpty(r.StaticId) ? r.StaticId : r.Id);
            _presets.RemoveAll(x => string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase));
            _presets.Add(p);
            ModManagerService.SavePresets(_presets);
            ReloadPresetsUi();
        }

        void ApplySelectedPreset()
        {
            int idx = _cboPreset.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;
            string err;
            if (ModManagerService.ApplyPreset(_bridge, _liveMode, _presets[idx], _chkKeepSelf.Checked, out err)) ReloadMods();
        }

        void DeleteSelectedPreset()
        {
            int idx = _cboPreset.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;
            _presets.RemoveAt(idx);
            ModManagerService.SavePresets(_presets);
            ReloadPresetsUi();
        }

        static void OpenDir(string p)
        {
            if (string.IsNullOrEmpty(p) || !Directory.Exists(p)) return;
            try { Process.Start("explorer.exe", p); } catch { }
        }
    }
}
