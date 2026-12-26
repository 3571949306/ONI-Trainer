using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer
{
    /// <summary>
    /// 小动物与蛋生成器：走游戏原生链路生成蛋、幼崽、成体（可选驯化），以及数据磁盘（单堆）。
    /// 目录来自游戏实时预制体（含 DLC 可用性过滤），生成前自动快照，支持撤销最近一次生成。
    /// </summary>
    public sealed class CreatureSpawnForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, ACC_HOV = 0x59E5B8;
        const int BTN = 0x323642, BTN_HOV = 0x3E4352, ERR = 0xF0747B, WARN = 0xF2C45B, TXT = 0xF2F5F8, SUB = 0x99A3B2;

        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.25F);

        sealed class SpawnRow
        {
            public string Kind = "";
            public string Id = "";
            public string Name = "";
            public string Link = "";
            public string Species = "";

            public string KindLabel
            {
                get
                {
                    if (Kind == "egg") return TrainerL10n.T("蛋", "Egg");
                    if (Kind == "baby") return TrainerL10n.T("幼崽", "Baby");
                    if (Kind == "adult") return TrainerL10n.T("成体", "Adult");
                    return TrainerL10n.T("物品", "Item");
                }
            }

            public override string ToString()
            {
                return "[" + KindLabel + "] " + Name + "   ·   " + Id;
            }
        }

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly List<SpawnRow> _all = new List<SpawnRow>();

        ComboBox _cboKind, _cboTarget;
        TextBox _txtSearch;
        ListBox _lst;
        Label _lblStatus, _lblDetail, _lblUndo;
        NumericUpDown _numCount, _numX, _numY;
        CheckBox _chkTame;
        Button _btnRefresh, _btnSpawn, _btnUndo, _btnFocus;
        int _lastSpawnX = -1, _lastSpawnY = -1;
        volatile bool _busy;
        bool _suppress;

        public CreatureSpawnForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;

            Text = "小动物与蛋生成 · 蛋 / 幼崽 / 成体 / 数据磁盘";
            ClientSize = new Size(760, 580);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUi();
            DpiHelper.ScaleLayout(this);
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        Button MakeBtn(string text, int x, int y, int w, int h, int bg, int fg, bool bold)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(bg),
                ForeColor = C(fg),
                Font = bold ? _fontBold : _fontReg,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = C(bg == ACC ? ACC_HOV : (bg == BTN ? BTN_HOV : bg));
            return b;
        }

        Label MakeLbl(string text, int x, int y, int w, int h, int fg, Font f)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                ForeColor = C(fg),
                BackColor = Color.Transparent,
                Font = f ?? _fontReg,
                AutoEllipsis = true
            };
        }

        void BuildUi()
        {
            Controls.Add(MakeLbl("类别", 16, 16, 36, 22, TXT, _fontBold));
            _cboKind = new ComboBox
            {
                Location = new Point(54, 12),
                Size = new Size(112, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat
            };
            _cboKind.Items.AddRange(new object[] { "全部", "蛋", "幼崽", "成体", "数据磁盘" });
            _cboKind.SelectedIndex = 0;
            _cboKind.SelectedIndexChanged += (s, e) => RefreshList();
            Controls.Add(_cboKind);

            Controls.Add(MakeLbl("搜索", 180, 16, 36, 22, TXT, _fontBold));
            _txtSearch = new TextBox
            {
                Location = new Point(218, 12),
                Size = new Size(214, 26),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            _txtSearch.TextChanged += (s, e) => RefreshList();
            Controls.Add(_txtSearch);

            _btnRefresh = MakeBtn("刷新目录", 444, 11, 92, 28, BTN, TXT, false);
            _btnRefresh.Click += (s, e) => LoadCatalog(true);
            Controls.Add(_btnRefresh);

            _lblStatus = MakeLbl("读取游戏小动物目录中…", 546, 16, 200, 22, ACC, _fontReg);
            _lblStatus.TextAlign = ContentAlignment.MiddleRight;
            Controls.Add(_lblStatus);

            GroupBox gList = new GroupBox
            {
                Text = "可生成对象（官方名称 · 按当前 DLC 过滤）",
                Location = new Point(16, 48),
                Size = new Size(728, 330),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };
            _lst = new ListBox
            {
                Location = new Point(12, 26),
                Size = new Size(704, 292),
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg,
                IntegralHeight = false
            };
            _lst.SelectedIndexChanged += (s, e) => UpdateDetail();
            _lst.DoubleClick += (s, e) => DoSpawn();
            gList.Controls.Add(_lst);
            Controls.Add(gList);

            _lblDetail = MakeLbl("先在列表里选一个对象。蛋会自然孵化，幼崽会长大，成体可直接产蛋。", 16, 386, 728, 24, SUB, _fontSmall);
            Controls.Add(_lblDetail);

            GroupBox gAct = new GroupBox
            {
                Text = "生成设置",
                Location = new Point(16, 414),
                Size = new Size(728, 114),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };
            gAct.Controls.Add(MakeLbl("位置", 12, 30, 36, 22, TXT, _fontBold));
            _cboTarget = new ComboBox
            {
                Location = new Point(50, 26),
                Size = new Size(146, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat
            };
            _cboTarget.Items.AddRange(new object[] { "选中格（虚线框，推荐）", "镜头中心附近", "打印舱旁", "指定坐标 (X, Y)" });
            _cboTarget.SelectedIndex = 0;
            _cboTarget.SelectedIndexChanged += (s, e) =>
            {
                bool man = (_cboTarget.SelectedIndex == 3);
                _numX.Enabled = man;
                _numY.Enabled = man;
            };
            gAct.Controls.Add(_cboTarget);

            gAct.Controls.Add(MakeLbl("X", 206, 30, 16, 22, SUB, _fontReg));
            _numX = new NumericUpDown
            {
                Location = new Point(224, 26),
                Size = new Size(68, 26),
                Minimum = 0,
                Maximum = 4096,
                Value = 0,
                Enabled = false,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            gAct.Controls.Add(_numX);
            gAct.Controls.Add(MakeLbl("Y", 300, 30, 16, 22, SUB, _fontReg));
            _numY = new NumericUpDown
            {
                Location = new Point(318, 26),
                Size = new Size(68, 26),
                Minimum = 0,
                Maximum = 4096,
                Value = 0,
                Enabled = false,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            gAct.Controls.Add(_numY);

            gAct.Controls.Add(MakeLbl("数量", 398, 30, 36, 22, TXT, _fontBold));
            _numCount = new NumericUpDown
            {
                Location = new Point(436, 26),
                Size = new Size(66, 26),
                Minimum = 1,
                Maximum = 20,
                Value = 1,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            gAct.Controls.Add(_numCount);

            _chkTame = new CheckBox
            {
                Text = "生成时已驯化",
                Location = new Point(518, 29),
                Size = new Size(120, 22),
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontReg,
                Enabled = false
            };
            gAct.Controls.Add(_chkTame);

            _btnSpawn = MakeBtn("生成到目标格", 12, 60, 150, 30, ACC, BG, true);
            _btnSpawn.Click += (s, e) => DoSpawn();
            gAct.Controls.Add(_btnSpawn);

            _btnFocus = MakeBtn("定位该格", 170, 60, 92, 30, BTN, TXT, false);
            _btnFocus.Click += (s, e) => DoFocus();
            gAct.Controls.Add(_btnFocus);

            _btnUndo = MakeBtn("撤销生成", 270, 60, 84, 30, BTN, TXT, false);
            _btnUndo.Click += (s, e) => DoUndo();
            gAct.Controls.Add(_btnUndo);

            gAct.Controls.Add(MakeLbl("不挡牧场建筑，仅拒绝固体砖与太空。数据磁盘单堆最多 500。",
                366, 65, 350, 22, SUB, _fontSmall));
            Controls.Add(gAct);

            _lblUndo = MakeLbl("撤销栈：空", 16, 540, 728, 22, SUB, _fontSmall);
            Controls.Add(_lblUndo);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LoadCatalog(false);
            RefreshUndoState();
        }

        void SetUi(Action act)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { try { BeginInvoke(act); } catch { } return; }
            act();
        }

        void SetBusy(bool busy, string text, int color)
        {
            _busy = busy;
            _btnRefresh.Enabled = !busy;
            _btnSpawn.Enabled = !busy;
            _btnUndo.Enabled = !busy;
            _btnFocus.Enabled = !busy;
            if (text != null)
            {
                _lblStatus.Text = text;
                _lblStatus.ForeColor = C(color);
            }
        }

        static List<SpawnRow> ParseCatalog(string payload)
        {
            List<SpawnRow> rows = new List<SpawnRow>();
            if (string.IsNullOrEmpty(payload)) return rows;
            string[] lines = payload.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.StartsWith("rows:", StringComparison.OrdinalIgnoreCase)) continue;
                string[] f = line.Split('\t');
                if (f.Length < 3) continue;
                SpawnRow r = new SpawnRow();
                r.Kind = f[0].Trim();
                r.Id = f[1].Trim();
                r.Name = f[2].Trim();
                r.Link = f.Length >= 4 ? f[3].Trim() : "";
                r.Species = f.Length >= 5 ? f[4].Trim() : "";
                if (r.Id.Length == 0) continue;
                if (r.Name.Length == 0) r.Name = r.Id;
                rows.Add(r);
            }
            return rows;
        }

        void LoadCatalog(bool force)
        {
            if (_busy) return;
            SetBusy(true, TrainerL10n.T("读取游戏生物目录中…", "Loading creature catalog..."), ACC);
            Thread t = new Thread(() =>
            {
                string err;
                string resp = _bridge.RunHelperCmd(force ? "SPAWNCATALOG refresh" : "SPAWNCATALOG", out err, 12000);
                List<SpawnRow> parsed = ParseCatalog(resp);
                SetUi(() =>
                {
                    if (resp == null)
                    {
                        SetBusy(false, TrainerL10n.T("读取失败：", "Load failed: ") + UiMessage.Humanize(err), ERR);
                        return;
                    }
                    _all.Clear();
                    _all.AddRange(parsed);
                    RefreshList();
                    SetBusy(false, TrainerL10n.F("已加载 {0} 项", "{0} entries loaded", _all.Count), ACC);
                    RefreshUndoState();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        string KindFilter()
        {
            switch (_cboKind.SelectedIndex)
            {
                case 1: return "egg";
                case 2: return "baby";
                case 3: return "adult";
                case 4: return "item";
            }
            return null;
        }

        void RefreshList()
        {
            if (_suppress) return;
            SpawnRow prev = _lst.SelectedItem as SpawnRow;
            string kind = KindFilter();
            string kw = (_txtSearch.Text ?? "").Trim();
            _suppress = true;
            _lst.BeginUpdate();
            _lst.Items.Clear();
            int restore = -1;
            for (int i = 0; i < _all.Count; i++)
            {
                SpawnRow r = _all[i];
                if (kind != null && r.Kind != kind) continue;
                if (kw.Length > 0
                    && r.Name.IndexOf(kw, StringComparison.CurrentCultureIgnoreCase) < 0
                    && r.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Species.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int idx = _lst.Items.Add(r);
                if (prev != null && prev.Id == r.Id) restore = idx;
            }
            _lst.EndUpdate();
            _suppress = false;
            if (restore >= 0) _lst.SelectedIndex = restore;
            else if (_lst.Items.Count > 0) _lst.SelectedIndex = 0;
            UpdateDetail();
        }

        string LinkName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            for (int i = 0; i < _all.Count; i++)
                if (string.Equals(_all[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _all[i].Name;
            return id;
        }

        void UpdateDetail()
        {
            SpawnRow r = _lst.SelectedItem as SpawnRow;
            if (r == null)
            {
                _lblDetail.Text = TrainerL10n.T("先在列表里选一个对象。", "Pick an entry first.");
                _lblDetail.ForeColor = C(SUB);
                _chkTame.Enabled = false;
                return;
            }
            bool isItem = (r.Kind == "item");
            int newMax = isItem ? 500 : 20;
            if (_numCount.Maximum != newMax)
            {
                if (_numCount.Value > newMax) _numCount.Value = newMax;
                _numCount.Maximum = newMax;
            }
            _chkTame.Enabled = (r.Kind == "baby" || r.Kind == "adult");
            string detail;
            if (r.Kind == "egg")
                detail = TrainerL10n.F("蛋 · 孵化后得到：{0}", "Egg · hatches into: {0}", LinkName(r.Link));
            else if (r.Kind == "baby")
                detail = TrainerL10n.F("幼崽 · 长大后成为：{0}", "Baby · grows into: {0}", LinkName(r.Link));
            else if (r.Kind == "adult")
                detail = string.IsNullOrEmpty(r.Link)
                    ? TrainerL10n.T("成体 · 该小动物不产蛋", "Adult · this critter lays no eggs")
                    : TrainerL10n.F("成体 · 可产蛋：{0}", "Adult · lays: {0}", LinkName(r.Link));
            else
                detail = TrainerL10n.T("物品 · 数据磁盘，可直接用于研究", "Item · data bank, ready for research");
            _lblDetail.Text = detail + "   ·   " + r.Id;
            _lblDetail.ForeColor = C(TXT);
        }

        string BuildCellSpec()
        {
            int mode = _cboTarget.SelectedIndex;
            if (mode == 1) return "camera";
            if (mode == 2) return "pod";
            if (mode == 3)
                return ((int)_numX.Value).ToString(CultureInfo.InvariantCulture) + "," + ((int)_numY.Value).ToString(CultureInfo.InvariantCulture);
            return "selected";
        }

        void DoSpawn()
        {
            if (_busy) return;
            SpawnRow r = _lst.SelectedItem as SpawnRow;
            if (r == null)
            {
                SetBusy(false, TrainerL10n.T("请先选择要生成的对象", "Select an entry first"), WARN);
                return;
            }
            int count = (int)_numCount.Value;
            string spec = BuildCellSpec();
            int tameFlag = (_chkTame.Checked && (r.Kind == "baby" || r.Kind == "adult")) ? 1 : 0;
            string id = r.Id;
            string name = r.Name;
            SetBusy(true, TrainerL10n.T("生成中…", "Spawning..."), ACC);
            Thread t = new Thread(() =>
            {
                string err;
                string cmd = "SPAWNENTITY " + id + "|" + spec + "|" + count.ToString(CultureInfo.InvariantCulture) + "|" + tameFlag.ToString(CultureInfo.InvariantCulture);
                string resp = _bridge.RunHelperCmd(cmd, out err, 10000);
                SetUi(() =>
                {
                    if (resp == null)
                    {
                        string human = UiMessage.Humanize(err);
                        SetBusy(false, TrainerL10n.T("生成失败：", "Spawn failed: ") + human, ERR);
                        if (_log != null) _log(TrainerL10n.T("[失败] 生成 ", "[Failed] Spawn ") + name + "：" + human);
                        return;
                    }
                    int x = -1, y = -1, n = count, tamed = 0;
                    string[] parts = resp.Split('|');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        int colon = parts[i].IndexOf(':');
                        if (colon <= 0) continue;
                        string k = parts[i].Substring(0, colon);
                        string v = parts[i].Substring(colon + 1);
                        int iv;
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) continue;
                        if (k == "x") x = iv;
                        else if (k == "y") y = iv;
                        else if (k == "spawned") n = iv;
                        else if (k == "tame") tamed = iv;
                    }
                    if (x >= 0 && y >= 0) { _lastSpawnX = x; _lastSpawnY = y; }
                    string pos = (x >= 0 && y >= 0) ? (" (" + x + "," + y + ")") : "";
                    string tameTxt = tamed > 0 ? TrainerL10n.T(" · 已驯化", " · tamed") : "";
                    SetBusy(false, TrainerL10n.F("已生成 {0} 个 {1}{2}", "Spawned {0} × {1}{2}", n, name, tameTxt), ACC);
                    if (_log != null) _log(TrainerL10n.F("[完成] 已生成 {0} 个 {1}{2}{3}", "[Done] Spawned {0} × {1}{2}{3}", n, name, pos, tameTxt));
                    RefreshUndoState();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void DoFocus()
        {
            if (_busy) return;
            int x, y;
            if (_cboTarget.SelectedIndex == 3)
            {
                x = (int)_numX.Value;
                y = (int)_numY.Value;
            }
            else if (_lastSpawnX >= 0 && _lastSpawnY >= 0)
            {
                x = _lastSpawnX;
                y = _lastSpawnY;
            }
            else
            {
                SetBusy(false, TrainerL10n.T("请先生成一次或切到“指定坐标”", "Spawn once or select coordinates first"), WARN);
                return;
            }
            Thread t = new Thread(() =>
            {
                string err;
                _bridge.RunHelperCmd("FOCUSXY " + x.ToString(CultureInfo.InvariantCulture) + " " + y.ToString(CultureInfo.InvariantCulture), out err, 5000);
            });
            t.IsBackground = true;
            t.Start();
        }

        void DoUndo()
        {
            if (_busy) return;
            SetBusy(true, TrainerL10n.T("撤销中…", "Undoing..."), ACC);
            Thread t = new Thread(() =>
            {
                string err;
                string resp = _bridge.RunHelperCmd("SPAWNUNDO", out err, 8000);
                SetUi(() =>
                {
                    if (resp == null)
                    {
                        SetBusy(false, TrainerL10n.T("撤销失败：", "Undo failed: ") + UiMessage.Humanize(err), WARN);
                        RefreshUndoState();
                        return;
                    }
                    int removed = 0;
                    string[] parts = resp.Split('|');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        int colon = parts[i].IndexOf(':');
                        if (colon <= 0) continue;
                        if (parts[i].Substring(0, colon) != "removed") continue;
                        int.TryParse(parts[i].Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out removed);
                    }
                    SetBusy(false, TrainerL10n.F("已移除 {0} 个", "Removed {0}", removed), ACC);
                    if (_log != null) _log(TrainerL10n.F("[完成] 撤销生成，移除 {0} 个对象", "[Done] Undo spawn, removed {0} objects", removed));
                    RefreshUndoState();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void RefreshUndoState()
        {
            Thread t = new Thread(() =>
            {
                string err;
                string resp = _bridge.RunHelperCmd("SPAWNUNDOSTATE", out err, 5000);
                SetUi(() =>
                {
                    if (resp == null) { _lblUndo.Text = TrainerL10n.T("撤销栈：读取失败", "Undo stack: unavailable"); return; }
                    int count = 0, last = 0;
                    string[] parts = resp.Split('|');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        int colon = parts[i].IndexOf(':');
                        if (colon <= 0) continue;
                        string k = parts[i].Substring(0, colon);
                        int iv;
                        if (!int.TryParse(parts[i].Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) continue;
                        if (k == "count") count = iv;
                        else if (k == "last") last = iv;
                    }
                    _lblUndo.Text = count > 0
                        ? TrainerL10n.F("撤销栈：{0} 批，最近一批 {1} 个（已孵化 / 已长大的个体不追溯）", "Undo stack: {0} batches, latest {1} objects (hatched/grown ones are not tracked)", count, last)
                        : TrainerL10n.T("撤销栈：空", "Undo stack: empty");
                    _lblUndo.ForeColor = C(count > 0 ? ACC : SUB);
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}