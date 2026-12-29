using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Features;
using ONITrainer.Ui;

namespace ONITrainer
{
    public class ElementPickerForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, BTN = 0x323642;
        readonly List<Elem> _all;
        readonly Bridge _bridge;
        readonly Action<string> _log;
        public Elem Selected;

        sealed class SpawnRow
        {
            public string Kind = ""; // egg / baby / adult / seed / item
            public string Id = "";
            public string Name = "";
            public string Link = "";
            public string Species = "";
            public float DefaultTempC = 20f;
            public float ComfortMinC = float.NaN;
            public float ComfortMaxC = float.NaN;
            public readonly HashSet<string> SubTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        readonly List<SpawnRow> _spawns = new List<SpawnRow>();
        int _primaryTab; // 0=solid, 1=liquid, 2=gas, 3=critter, 4=seed, 5=item
        string _subUse = "all";
        bool _showGuide;

        Panel _guidePanel;
        Button[] _navBtns = new Button[6];
        FlowLayoutPanel _subBar;
        TextBox _search;
        CheckBox _chkOnlyFav;
        Label _lblCount, _lblHdr1, _lblHdr2, _lblHdr3, _lblHdr4, _lblDetail;
        ListBox _list;
        Button _btnFav, _btnOk;
        NumericUpDown _numTemp, _numCount;
        CheckBox _chkTame;
        ComboBox _cboTarget;
        Button _btnSpawnNow;

        public ElementPickerForm(List<Elem> all, Elem current) : this(all, current, null, null)
        {
        }

        public ElementPickerForm(List<Elem> all, Elem current, Bridge bridge, Action<string> log)
        {
            _all = all ?? new List<Elem>();
            Selected = current;
            _bridge = bridge;
            _log = log;
            _showGuide = !TrainerSettings.ElemBrowserGuideDismissed;

            Text = TrainerL10n.T("物质与生物浏览器", "Matter & Critter Browser");
            ClientSize = new Size(920, 650);
            MinimumSize = new Size(780, 520);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = new Font("Microsoft YaHei UI", 9F);

            if (current != null)
            {
                int b = current.State & 3;
                if (b == 3) _primaryTab = 0;
                else if (b == 2) _primaryTab = 1;
                else if (b == 1) _primaryTab = 2;
            }

            Build();
            DpiHelper.ScaleLayout(this);
            RebuildSubChips();
            RefreshList();
            if (_bridge != null) LoadSpawnCatalogAsync();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        Button MakeBtn(string text, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(accent ? ACC : BTN),
                ForeColor = C(accent ? 0x0E231C : TXT),
                Font = new Font("Microsoft YaHei UI", 9F, accent ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = accent ? 0 : 1;
            b.FlatAppearance.BorderColor = C(accent ? ACC : 0x3F485A);
            return b;
        }

        void Build()
        {
            Panel topHost = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12, 10, 12, 4), BackColor = C(BG) };
            _guidePanel = new Panel { Dock = DockStyle.Top, Width = 896, Height = 88, BackColor = C(CARD), Visible = _showGuide, Padding = new Padding(10) };
            Label gl = new Label
            {
                Text = TrainerL10n.T(
                    "使用提示：左侧选大类（固体/液体/气体/生物/植物与种子/物品与文物）；右侧按名称、相变/舒适温度、建议最大质量、标签对齐。\n生物页支持按产煤、产油/塑料、产金属、发光、寒霜/史前/水生细筛；物品页包含气压服、太空服、太空文物、食物、药物与数据磁盘。",
                    "Tips: Pick Solid/Liquid/Gas/Critters/Seeds/Items on the left. Rows align by Name, Temp, Max Mass, and Tags.\nCritters supports Coal/Oil/Metal/Glow/Frosty/Prehistoric/Aquatic filters; Items includes Suits, Artifacts, Food, Medicine & Data Banks."),
                ForeColor = C(SUB),
                Dock = DockStyle.Fill
            };
            Button bDismiss = MakeBtn(TrainerSettings.ElemBrowserGuideDismissed ? TrainerL10n.T("收起提示", "Hide Tips") : TrainerL10n.T("知道了，不再提示", "Got It"), 136, 26, true);
            bDismiss.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            bDismiss.Location = new Point(_guidePanel.Width - 148, 54);
            bDismiss.Click += (s, e) =>
            {
                if (!TrainerSettings.ElemBrowserGuideDismissed) TrainerSettings.SetElemBrowserGuideDismissed(true);
                _showGuide = false;
                _guidePanel.Visible = false;
            };
            _guidePanel.Controls.Add(bDismiss);
            _guidePanel.Controls.Add(gl);
            topHost.Controls.Add(_guidePanel);
            Controls.Add(topHost);

            Panel body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 12), BackColor = C(BG) };
            Controls.Add(body);
            body.BringToFront();

            Panel rail = new Panel { Dock = DockStyle.Left, Width = 148, BackColor = C(CARD), Padding = new Padding(6) };
            string[] navNames = new string[] {
                TrainerL10n.T("固体", "Solid"),
                TrainerL10n.T("液体", "Liquid"),
                TrainerL10n.T("气体", "Gas"),
                TrainerL10n.T("生物", "Critters"),
                TrainerL10n.T("植物与种子", "Seeds"),
                TrainerL10n.T("物品与文物", "Items/Art.")
            };
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                Button nb = MakeBtn(navNames[i], 136, 36, false);
                nb.TextAlign = ContentAlignment.MiddleLeft;
                nb.Padding = new Padding(8, 0, 0, 0);
                nb.Location = new Point(6, 8 + i * 42);
                nb.Click += (s, e) => { _primaryTab = idx; _subUse = "all"; UpdateNavStyles(); RebuildSubChips(); RefreshList(); };
                _navBtns[i] = nb;
                rail.Controls.Add(nb);
            }
            Button bTips = MakeBtn(TrainerL10n.T("? 使用提示", "? Tips"), 136, 26, false);
            bTips.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            bTips.Location = new Point(6, rail.Height - 36);
            bTips.Click += (s, e) => { _showGuide = !_showGuide; _guidePanel.Visible = _showGuide; };
            rail.Controls.Add(bTips);
            body.Controls.Add(rail);

            Panel right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 0, 0), BackColor = C(BG) };
            body.Controls.Add(right);
            right.BringToFront();

            _subBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false, AutoScroll = true, BackColor = C(BG) };
            right.Controls.Add(_subBar);

            Panel searchBar = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = C(BG) };
            Label ls = new Label { Text = TrainerL10n.T("搜索", "Search"), ForeColor = C(TXT), Location = new Point(0, 8), Size = new Size(50, 20) };
            _search = new TextBox { Location = new Point(52, 5), Size = new Size(216, 24), BackColor = C(INPUT), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
            _search.TextChanged += (s, e) => RefreshList();
            _chkOnlyFav = new CheckBox { Text = TrainerL10n.T("只看收藏", "Fav only"), ForeColor = C(TXT), Location = new Point(280, 7), Size = new Size(92, 20) };
            _chkOnlyFav.CheckedChanged += (s, e) => RefreshList();
            _lblCount = new Label { Text = "", ForeColor = C(SUB), Location = new Point(380, 8), Size = new Size(220, 20), AutoEllipsis = true };
            searchBar.Controls.AddRange(new Control[] { ls, _search, _chkOnlyFav, _lblCount });
            right.Controls.Add(searchBar);
            searchBar.BringToFront();

            Panel hdr = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = C(0x162426) };
            _lblHdr1 = new Label { Location = new Point(26, 4), Size = new Size(184, 20), ForeColor = C(SUB), Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold) };
            _lblHdr2 = new Label { Location = new Point(214, 4), Size = new Size(165, 20), ForeColor = C(SUB), Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold) };
            _lblHdr3 = new Label { Location = new Point(384, 4), Size = new Size(96, 20), ForeColor = C(SUB), Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _lblHdr4 = new Label { Location = new Point(490, 4), Size = new Size(220, 20), ForeColor = C(SUB), Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold) };
            hdr.Controls.AddRange(new Control[] { _lblHdr1, _lblHdr2, _lblHdr3, _lblHdr4 });
            right.Controls.Add(hdr);
            hdr.BringToFront();

            Panel footer = new Panel { Dock = DockStyle.Bottom, Width = 738, Height = 82, BackColor = C(CARD), Padding = new Padding(8) };
            _lblDetail = new Label { Location = new Point(8, 6), Size = new Size(710, 20), ForeColor = C(SUB), AutoEllipsis = true };
            footer.Controls.Add(_lblDetail);

            _btnFav = MakeBtn(TrainerL10n.T("☆ 收藏", "☆ Fav"), 82, 28, false);
            _btnFav.Location = new Point(8, 38);
            _btnFav.Click += (s, e) => ToggleFavorite();
            footer.Controls.Add(_btnFav);

            _numCount = new NumericUpDown { Location = new Point(8, 40), Size = new Size(52, 24), Minimum = 1, Maximum = 500, Value = 1, BackColor = C(INPUT), ForeColor = C(TXT), Visible = false };
            _numTemp = new NumericUpDown { Location = new Point(68, 40), Size = new Size(64, 24), Minimum = -271, Maximum = 9726, DecimalPlaces = 1, Value = 20, BackColor = C(INPUT), ForeColor = C(TXT), Visible = false };
            _chkTame = new CheckBox { Text = TrainerL10n.T("驯化", "Tamed"), ForeColor = C(TXT), Location = new Point(140, 42), Size = new Size(62, 20), Visible = false };
            _cboTarget = new ComboBox { Location = new Point(208, 40), Size = new Size(124, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C(INPUT), ForeColor = C(TXT), Visible = false };
            _cboTarget.Items.AddRange(new object[] { TrainerL10n.T("选中格(虚线框)", "Selected Tile"), TrainerL10n.T("镜头中心", "Camera"), TrainerL10n.T("打印舱旁", "Printing Pod") });
            _cboTarget.SelectedIndex = 0;
            _btnSpawnNow = MakeBtn(TrainerL10n.T("立即生成", "Spawn Now"), 96, 28, true);
            _btnSpawnNow.Location = new Point(340, 38);
            _btnSpawnNow.Visible = false;
            _btnSpawnNow.Click += (s, e) => SpawnSelectedEntity();
            footer.Controls.AddRange(new Control[] { _numCount, _numTemp, _chkTame, _cboTarget, _btnSpawnNow });

            _btnOk = MakeBtn(TrainerL10n.T("确定选择", "Confirm"), 96, 28, true);
            _btnOk.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _btnOk.Location = new Point(footer.Width - 200, 38);
            _btnOk.Click += (s, e) => Confirm();
            Button btnCancel = MakeBtn(TrainerL10n.T("关闭", "Close"), 88, 28, false);
            btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnCancel.Location = new Point(footer.Width - 96, 38);
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            footer.Controls.AddRange(new Control[] { _btnOk, btnCancel });
            right.Controls.Add(footer);

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 26
            };
            _list.DrawItem += List_DrawItem;
            _list.SelectedIndexChanged += (s, e) => UpdateSelectionUi();
            _list.MouseDoubleClick += (s, e) => { if (_primaryTab <= 2 && _list.SelectedItem is Elem) Confirm(); };
            right.Controls.Add(_list);
            _list.BringToFront();

            UpdateNavStyles();
        }

        void UpdateNavStyles()
        {
            int ns = 0, nl = 0, ng = 0, nSolidItems = 0, nCritters = 0, nSeeds = 0, nItems = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                int b = _all[i].State & 3;
                if (b == 3) ns++; else if (b == 2) nl++; else if (b == 1) ng++;
            }
            for (int i = 0; i < _spawns.Count; i++)
            {
                SpawnRow r = _spawns[i];
                if (r.Kind == "seed") nSeeds++;
                else if (r.Kind == "item")
                {
                    nItems++;
                    if (r.SubTags.Contains("solid_item")) nSolidItems++;
                }
                else nCritters++;
            }
            string[] labels = new string[] {
                TrainerL10n.F("固体 ({0})", "Solid ({0})", ns + nSolidItems),
                TrainerL10n.F("液体 ({0})", "Liquid ({0})", nl),
                TrainerL10n.F("气体 ({0})", "Gas ({0})", ng),
                TrainerL10n.F("生物 ({0})", "Critter ({0})", nCritters),
                TrainerL10n.F("种子 ({0})", "Seeds ({0})", nSeeds),
                TrainerL10n.F("物品 ({0})", "Items ({0})", nItems)
            };
            for (int i = 0; i < 6; i++)
            {
                bool on = (_primaryTab == i);
                _navBtns[i].Text = labels[i];
                _navBtns[i].BackColor = C(on ? 0x16241F : 0x191D24);
                _navBtns[i].ForeColor = C(on ? ACC : SUB);
                _navBtns[i].FlatAppearance.BorderColor = C(on ? ACC : 0x2A3240);
            }
        }

        void RebuildSubChips()
        {
            _subBar.Controls.Clear();
            string[] keys;
            string[] labels;
            if (_primaryTab == 0)
            {
                keys = new string[] { "all", "building", "metal", "fuel", "food", "farm", "filter_sub", "ice_special" };
                labels = new string[] { "全部", "建造", "金属/矿石", "燃料/能源", "食物/烹饪", "农业/牧场", "过滤/升华", "冰/稀有" };
            }
            else if (_primaryTab == 1)
            {
                keys = new string[] { "all", "water", "fuel_oil", "coolant", "food_farm", "molten" };
                labels = new string[] { "全部", "水基", "燃料/油", "冷却液", "食物/农业", "熔融" };
            }
            else if (_primaryTab == 2)
            {
                keys = new string[] { "all", "breathable", "fuel_power", "ind_farm", "hot_vapor" };
                labels = new string[] { "全部", "可呼吸", "燃料/发电", "农业/工业", "高温蒸汽" };
            }
            else if (_primaryTab == 3)
            {
                keys = new string[] { "all", "egg", "baby", "adult", "coal", "oil", "metal", "glow", "dlc2", "dlc4", "dlc5" };
                labels = new string[] { "全部", "蛋", "幼崽", "成体", "产煤", "产油/塑", "产金属", "发光", "寒霜", "史前", "水生" };
            }
            else if (_primaryTab == 4)
            {
                keys = new string[] { "all", "crop", "decor", "util", "dlc" };
                labels = new string[] { "全部", "粮食", "装饰", "实用/工业", "DLC专属" };
            }
            else
            {
                keys = new string[] { "all", "suit", "artifact", "food", "med", "special" };
                labels = new string[] { "全部", "装备/服装", "太空文物", "食物", "药物", "特殊道具" };
            }
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                bool on = string.Equals(_subUse, k, StringComparison.OrdinalIgnoreCase);
                Button b = MakeBtn(TrainerL10n.Translate(labels[i]), 68, 24, on);
                b.AutoSize = true;
                b.Margin = new Padding(0, 2, 4, 2);
                b.Click += (s, e) => { _subUse = k; RebuildSubChips(); RefreshList(); };
                _subBar.Controls.Add(b);
            }
        }

        void LoadSpawnCatalogAsync()
        {
            Thread t = new Thread(() =>
            {
                try
                {
                    string err;
                    string resp = _bridge.RunHelperCmd("SPAWNCATALOG", out err, 12000);
                    if (string.IsNullOrEmpty(resp)) return;
                    List<SpawnRow> parsed = new List<SpawnRow>();
                    foreach (string line in resp.Replace("\r\n", "\n").Split('\n'))
                    {
                        string[] f = line.Split('\t');
                        if (f.Length < 3 || line.StartsWith("OK ", StringComparison.OrdinalIgnoreCase)) continue;
                        SpawnRow r = new SpawnRow
                        {
                            Kind = f[0].Trim(),
                            Id = f[1].Trim(),
                            Name = f[2].Trim(),
                            Link = f.Length >= 4 ? f[3].Trim() : "",
                            Species = f.Length >= 5 ? f[4].Trim() : ""
                        };
                        float dt;
                        if (f.Length >= 6 && float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out dt)) r.DefaultTempC = dt;
                        float cLo, cHi;
                        if (f.Length >= 8 && f[6].Length > 0 && float.TryParse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture, out cLo)) r.ComfortMinC = cLo;
                        if (f.Length >= 8 && f[7].Length > 0 && float.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out cHi)) r.ComfortMaxC = cHi;
                        if (f.Length >= 9 && f[8].Trim().Length > 0)
                        {
                            string[] ts = f[8].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int ti = 0; ti < ts.Length; ti++) r.SubTags.Add(ts[ti].Trim());
                        }
                        if (r.Id.Length > 0) parsed.Add(r);
                    }
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _spawns.Clear();
                            _spawns.AddRange(parsed);
                            UpdateNavStyles();
                            RefreshList();
                        }));
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void RefreshList()
        {
            string q = (_search.Text ?? "").Trim();
            bool isSpawnTab = (_primaryTab >= 3);
            _chkOnlyFav.Visible = !isSpawnTab;
            _btnFav.Visible = !isSpawnTab;
            _btnOk.Visible = !isSpawnTab;
            _numCount.Visible = isSpawnTab;
            _numTemp.Visible = isSpawnTab;
            _chkTame.Visible = (_primaryTab == 3);
            _cboTarget.Visible = isSpawnTab;
            _btnSpawnNow.Visible = isSpawnTab;

            if (_primaryTab == 3)
            {
                _lblHdr1.Text = TrainerL10n.T("类别 / 名称", "Kind / Name");
                _lblHdr2.Text = TrainerL10n.T("默认 / 舒适温度", "Default / Comfort");
                _lblHdr3.Text = "";
                _lblHdr4.Text = TrainerL10n.T("标签 / 关联", "Tags / Link");
            }
            else if (_primaryTab >= 4)
            {
                _lblHdr1.Text = TrainerL10n.T("类别 / 名称", "Kind / Name");
                _lblHdr2.Text = TrainerL10n.T("默认温度", "Default Temp");
                _lblHdr3.Text = "";
                _lblHdr4.Text = TrainerL10n.T("标签 / ID", "Tags / ID");
            }
            else
            {
                _lblHdr1.Text = TrainerL10n.T("名称", "Name");
                _lblHdr2.Text = TrainerL10n.T("相变温度 (下~上限)", "Phase Temp");
                _lblHdr3.Text = TrainerL10n.T("建议最大质量", "Max Mass");
                _lblHdr4.Text = TrainerL10n.T("用途标签", "Uses");
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            if (_primaryTab == 3)
            {
                for (int i = 0; i < _spawns.Count; i++)
                {
                    SpawnRow r = _spawns[i];
                    if (r.Kind != "egg" && r.Kind != "baby" && r.Kind != "adult") continue;
                    if (_subUse != "all")
                    {
                        if (_subUse == "egg" || _subUse == "baby" || _subUse == "adult") { if (r.Kind != _subUse) continue; }
                        else if (!r.SubTags.Contains(_subUse)) continue;
                    }
                    if (q.Length > 0 && r.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0
                        && r.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                        && r.Species.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _list.Items.Add(r);
                }
            }
            else if (_primaryTab == 4)
            {
                for (int i = 0; i < _spawns.Count; i++)
                {
                    SpawnRow r = _spawns[i];
                    if (r.Kind != "seed") continue;
                    if (_subUse != "all")
                    {
                        if (_subUse == "dlc")
                        {
                            if (!r.SubTags.Contains("exp1") && !r.SubTags.Contains("dlc2") && !r.SubTags.Contains("dlc4") && !r.SubTags.Contains("dlc5")) continue;
                        }
                        else if (!r.SubTags.Contains(_subUse)) continue;
                    }
                    if (q.Length > 0 && r.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 && r.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _list.Items.Add(r);
                }
            }
            else if (_primaryTab == 5)
            {
                for (int i = 0; i < _spawns.Count; i++)
                {
                    SpawnRow r = _spawns[i];
                    if (r.Kind != "item") continue;
                    if (_subUse != "all" && !r.SubTags.Contains(_subUse)) continue;
                    if (q.Length > 0 && r.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 && r.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _list.Items.Add(r);
                }
            }
            else
            {
                int targetState = _primaryTab == 0 ? 3 : (_primaryTab == 1 ? 2 : 1);
                bool onlyFav = _chkOnlyFav.Checked;
                for (int i = 0; i < _all.Count; i++)
                {
                    Elem el = _all[i];
                    if ((el.State & 3) != targetState) continue;
                    if (_subUse != "all" && !el.Uses.Contains(_subUse)) continue;
                    if (onlyFav && !FavoriteResources.Contains(el.Hash)) continue;
                    if (q.Length > 0 && el.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 && el.IdName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _list.Items.Add(el);
                }
                if (_primaryTab == 0 && !onlyFav && (_subUse == "all" || _subUse == "ice_special"))
                {
                    for (int i = 0; i < _spawns.Count; i++)
                    {
                        SpawnRow sr = _spawns[i];
                        if (sr.Kind != "item" || !sr.SubTags.Contains("solid_item")) continue;
                        if (q.Length > 0 && sr.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0
                            && sr.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && "数据磁盘".IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0
                            && "databank".IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        _list.Items.Add(sr);
                    }
                }
            }
            _list.EndUpdate();
            _lblCount.Text = TrainerL10n.F("匹配 {0} 项", "{0} matched", _list.Items.Count);
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            UpdateSelectionUi();
        }

        static string FormatUses(Elem el)
        {
            if (el == null || el.Uses.Count == 0) return "其他";
            List<string> list = new List<string>();
            foreach (string u in el.Uses)
            {
                if (u == "building") list.Add("建造");
                else if (u == "metal") list.Add("金属");
                else if (u == "fuel") list.Add("燃料");
                else if (u == "food") list.Add("烹饪");
                else if (u == "farm") list.Add("农业");
                else if (u == "filter_sub") list.Add("过滤/升华");
                else if (u == "ice_special") list.Add("冰/稀有");
                else if (u == "water") list.Add("水基");
                else if (u == "fuel_oil") list.Add("燃料/油");
                else if (u == "coolant") list.Add("冷却液");
                else if (u == "food_farm") list.Add("食物/农业");
                else if (u == "molten") list.Add("熔融");
                else if (u == "breathable") list.Add("可呼吸");
                else if (u == "fuel_power") list.Add("燃料/发电");
                else if (u == "ind_farm") list.Add("农业/工业");
                else if (u == "hot_vapor") list.Add("高温蒸汽");
            }
            return list.Count == 0 ? "其他" : string.Join(" · ", list.ToArray());
        }

        static string FormatSubTags(SpawnRow sr)
        {
            if (sr == null || sr.SubTags.Count == 0) return sr != null ? sr.Id : "";
            List<string> list = new List<string>();
            foreach (string t in sr.SubTags)
            {
                if (t == "coal") list.Add("产煤");
                else if (t == "oil") list.Add("产油/塑");
                else if (t == "metal") list.Add("产金属");
                else if (t == "glow") list.Add("发光");
                else if (t == "food") list.Add("食物");
                else if (t == "crop") list.Add("粮食");
                else if (t == "decor") list.Add("装饰");
                else if (t == "util") list.Add("实用");
                else if (t == "suit") list.Add("装备/服");
                else if (t == "artifact") list.Add("太空文物");
                else if (t == "med") list.Add("药物");
                else if (t == "special") list.Add("特殊");
                else if (t == "exp1") list.Add("眼冒金星");
                else if (t == "dlc2") list.Add("寒霜");
                else if (t == "dlc3") list.Add("仿生");
                else if (t == "dlc4") list.Add("史前");
                else if (t == "dlc5") list.Add("水生");
            }
            return list.Count == 0 ? sr.Id : string.Join(" · ", list.ToArray());
        }

        void List_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color bg = selected ? C(0x173B33) : ((e.Index & 1) == 1 ? C(0x161A22) : C(CARD));
            using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
            if (selected) using (SolidBrush ac = new SolidBrush(C(ACC))) e.Graphics.FillRectangle(ac, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);

            float s = DpiHelper.GetDpiScale(this);
            Font f = e.Font ?? Font;
            int ty = e.Bounds.Y, th = e.Bounds.Height;
            TextFormatFlags tff = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            object item = _list.Items[e.Index];
            Elem el = item as Elem;
            if (el != null)
            {
                bool fav = FavoriteResources.Contains(el.Hash);
                TextRenderer.DrawText(e.Graphics, fav ? "★" : "☆", f, new Rectangle(e.Bounds.X + (int)Math.Round(4 * s), ty, (int)Math.Round(20 * s), th), C(fav ? ACC : SUB), tff);
                TextRenderer.DrawText(e.Graphics, el.Name, f, new Rectangle(e.Bounds.X + (int)Math.Round(26 * s), ty, (int)Math.Round(184 * s), th), selected ? Color.White : C(TXT), tff);
                TextRenderer.DrawText(e.Graphics, el.PhaseRangeText(), f, new Rectangle(e.Bounds.X + (int)Math.Round(214 * s), ty, (int)Math.Round(165 * s), th), C(SUB), tff);
                TextRenderer.DrawText(e.Graphics, el.MaxMass.ToString("0.#", CultureInfo.InvariantCulture) + " kg", f, new Rectangle(e.Bounds.X + (int)Math.Round(384 * s), ty, (int)Math.Round(96 * s), th), C(TXT), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, FormatUses(el), f, new Rectangle(e.Bounds.X + (int)Math.Round(490 * s), ty, Math.Max(40, e.Bounds.Width - (int)Math.Round(496 * s)), th), C(SUB), tff);
                return;
            }
            SpawnRow sr = item as SpawnRow;
            if (sr != null)
            {
                string kind = sr.Kind == "egg" ? "蛋" : (sr.Kind == "baby" ? "幼崽" : (sr.Kind == "adult" ? "成体" : (sr.Kind == "seed" ? "种子" : "物品")));
                string temp = sr.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture) + "℃";
                if (!float.IsNaN(sr.ComfortMinC) && !float.IsNaN(sr.ComfortMaxC))
                    temp += " (" + sr.ComfortMinC.ToString("0.#", CultureInfo.InvariantCulture) + "~" + sr.ComfortMaxC.ToString("0.#", CultureInfo.InvariantCulture) + ")";
                TextRenderer.DrawText(e.Graphics, "[" + kind + "] " + sr.Name, f, new Rectangle(e.Bounds.X + (int)Math.Round(8 * s), ty, (int)Math.Round(202 * s), th), selected ? Color.White : C(TXT), tff);
                TextRenderer.DrawText(e.Graphics, temp, f, new Rectangle(e.Bounds.X + (int)Math.Round(214 * s), ty, (int)Math.Round(165 * s), th), C(SUB), tff);
                TextRenderer.DrawText(e.Graphics, FormatSubTags(sr), f, new Rectangle(e.Bounds.X + (int)Math.Round(490 * s), ty, Math.Max(40, e.Bounds.Width - (int)Math.Round(496 * s)), th), C(SUB), tff);
            }
        }

        void UpdateSelectionUi()
        {
            Elem el = _list.SelectedItem as Elem;
            if (el != null)
            {
                _btnFav.Visible = true;
                _btnOk.Visible = true;
                _numCount.Visible = false;
                _numTemp.Visible = false;
                _chkTame.Visible = false;
                _cboTarget.Visible = false;
                _btnSpawnNow.Visible = false;
                bool fav = FavoriteResources.Contains(el.Hash);
                _btnFav.Text = fav ? TrainerL10n.T("★ 已收藏", "★ Saved") : TrainerL10n.T("☆ 收藏", "☆ Fav");
                _lblDetail.Text = string.Format(CultureInfo.InvariantCulture, "{0} [{1}] · 相变：{2} · 建议最大质量：{3:0.#} kg · 用途：{4}",
                    el.Name, el.StateLabel(), el.PhaseRangeText(), el.MaxMass, FormatUses(el));
                return;
            }
            SpawnRow sr = _list.SelectedItem as SpawnRow;
            if (sr != null)
            {
                bool nonStack = sr.Kind == "item" && (sr.SubTags.Contains("suit") || sr.SubTags.Contains("artifact") || string.Equals(sr.Id, "GeneShufflerRecharge", StringComparison.OrdinalIgnoreCase));
                _btnFav.Visible = false;
                _btnOk.Visible = false;
                _numCount.Visible = true;
                _numTemp.Visible = true;
                _chkTame.Visible = (sr.Kind == "baby" || sr.Kind == "adult");
                _cboTarget.Visible = true;
                _btnSpawnNow.Visible = true;
                _numTemp.Value = (decimal)Math.Max(-271f, Math.Min(9726f, sr.DefaultTempC));
                _chkTame.Enabled = (sr.Kind == "baby" || sr.Kind == "adult");
                _numCount.Maximum = (sr.Kind == "seed" || (sr.Kind == "item" && !nonStack)) ? 500 : 20;
                _lblDetail.Text = sr.Name + " · " + sr.Id + " · 默认温度：" + sr.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture) + "℃ · " + FormatSubTags(sr);
            }
        }

        void SpawnSelectedEntity()
        {
            SpawnRow sr = _list.SelectedItem as SpawnRow;
            if (sr == null || _bridge == null) return;
            string spec = _cboTarget.SelectedIndex == 1 ? "camera" : (_cboTarget.SelectedIndex == 2 ? "pod" : "selected");
            int cnt = (int)_numCount.Value;
            int tame = (_chkTame.Enabled && _chkTame.Checked) ? 1 : 0;
            float tempK = Math.Max(1.5f, Math.Min(9999f, (float)_numTemp.Value + 273.15f));
            string cmd = "SPAWNENTITY " + sr.Id + "|" + spec + "|" + cnt.ToString(CultureInfo.InvariantCulture) + "|" + tame.ToString(CultureInfo.InvariantCulture) + "|" + tempK.ToString("0.##", CultureInfo.InvariantCulture);
            string err;
            string resp = _bridge.RunHelperCmd(cmd, out err, 8000);
            if (resp != null)
            {
                if (_log != null) _log("[完成] 已生成 " + sr.Name + " ×" + cnt + "（" + _numTemp.Value.ToString("0.#") + "℃）");
                _lblDetail.Text = TrainerL10n.T("已生成：", "Spawned: ") + sr.Name + " ×" + cnt;
            }
            else
            {
                _lblDetail.Text = UiMessage.Humanize(err);
            }
        }

        void ToggleFavorite()
        {
            Elem el = _list.SelectedItem as Elem;
            if (el == null) return;
            FavoriteResources.Toggle(el.Hash);
            _list.Invalidate();
            UpdateSelectionUi();
        }

        void Confirm()
        {
            Elem el = _list.SelectedItem as Elem;
            if (el == null) return;
            Selected = el;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
