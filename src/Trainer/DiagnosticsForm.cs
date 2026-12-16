using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ONITrainer
{
    public sealed class DiagnosticsForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4, ACC_HOV = 0x59E5B8;
        const int BTN = 0x2A3140, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, ERR = 0xF0747B;

        readonly Bridge _bridge;
        readonly Action _onBeforeWrite;
        readonly Action<string> _log;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly System.Windows.Forms.Timer _autoTimer;

        Label _lblStatus;
        readonly Label[] _kpiTitles = new Label[6];
        readonly Label[] _kpiVals = new Label[6];
        ListView _lvWorlds, _lvDebris;
        CheckBox _chkAuto;
        Button _btnRefresh, _btnMerge, _btnFocus;
        volatile bool _closing;
        volatile bool _sampling;
        DiagnosticsSnapshot _last;

        public DiagnosticsForm(Bridge bridge, Action onBeforeWrite = null, Action<string> log = null)
        {
            _bridge = bridge;
            _onBeforeWrite = onBeforeWrite;
            _log = log;
            Text = "殖民地卡顿诊断与无损清理  ·  ONI Trainer";
            ClientSize = new Size(980, 620);
            MinimumSize = new Size(860, 520);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUI();
            DpiHelper.ScaleLayout(this);
            _autoTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            _autoTimer.Tick += (s, e) => { if (_chkAuto != null && _chkAuto.Checked) StartSampling(); };
            _autoTimer.Start();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Size = new Size(980, 54), BackColor = C(CARD) };
            top.Controls.Add(new Label
            {
                Text = "殖民地卡顿源诊断与清理",
                Font = new Font("Microsoft YaHei UI", 14.5F, FontStyle.Bold),
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(16, 12),
                Size = new Size(276, 30)
            });

            _btnRefresh = B("立即采样", 360, 11, 96, 32, false);
            _btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRefresh.Click += (s, e) => StartSampling();

            _btnMerge = B("同格无损合并散落物", 464, 11, 174, 32, true);
            _btnMerge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnMerge.Click += (s, e) => MergeDebris();

            _btnFocus = B("飞往最密杂物区", 646, 11, 134, 32, false);
            _btnFocus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnFocus.Enabled = false;
            _btnFocus.Click += (s, e) => FocusSelectedWorld();

            Button btnExport = B("导出 CSV", 788, 11, 92, 32, false);
            btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnExport.Click += (s, e) => ExportCsv();

            Button btnClose = B("关闭", 888, 11, 76, 32, false);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += (s, e) => Close();

            top.Controls.Add(_btnRefresh);
            top.Controls.Add(_btnMerge);
            top.Controls.Add(_btnFocus);
            top.Controls.Add(btnExport);
            top.Controls.Add(btnClose);

            // KPI Summary strip (6 compact health cards)
            Panel kpiBar = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = C(BG) };
            string[] titles = { "散落杂物堆", "生物（含飞行）", "喷气服", "气液混合度", "液+气管格数", "已加载小行星" };
            int cardW = 152, gap = 8, kx = 16;
            for (int i = 0; i < 6; i++)
            {
                Panel card = new Panel
                {
                    Location = new Point(kx, 8),
                    Size = new Size(cardW, 52),
                    BackColor = C(CARD)
                };
                _kpiTitles[i] = new Label
                {
                    Text = titles[i],
                    ForeColor = C(SUB),
                    Font = new Font("Microsoft YaHei UI", 8.5F),
                    Location = new Point(10, 5),
                    Size = new Size(cardW - 20, 18),
                    AutoEllipsis = true
                };
                _kpiVals[i] = new Label
                {
                    Text = "—",
                    ForeColor = C(TXT),
                    Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold),
                    Location = new Point(10, 25),
                    Size = new Size(cardW - 20, 22),
                    AutoEllipsis = true
                };
                card.Controls.Add(_kpiTitles[i]);
                card.Controls.Add(_kpiVals[i]);
                kpiBar.Controls.Add(card);
                kx += cardW + gap;
            }

            // Two-pane details area (Worlds on left, Top 10 Loose Debris on right)
            Panel splitHost = new Panel { Dock = DockStyle.Fill, BackColor = C(BG), Padding = new Padding(16, 4, 16, 8) };

            Panel rightPane = new Panel { Dock = DockStyle.Right, Width = 388, BackColor = C(BG) };
            rightPane.Controls.Add(new Label
            {
                Text = "地面散落物排行（Top 10）",
                ForeColor = C(ACC),
                Font = _fontBold,
                Dock = DockStyle.Top,
                Height = 24
            });
            _lvDebris = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            _lvDebris.Columns.Add("物品 / 材料", 174);
            _lvDebris.Columns.Add("堆数", 68);
            _lvDebris.Columns.Add("总质量 (kg)", 118);
            rightPane.Controls.Add(_lvDebris);
            _lvDebris.BringToFront();

            Panel midSpacer = new Panel { Dock = DockStyle.Right, Width = 12, BackColor = C(BG) };

            Panel leftPane = new Panel { Dock = DockStyle.Fill, BackColor = C(BG) };
            leftPane.Controls.Add(new Label
            {
                Text = "各小行星负载分布（双击或选中后点击「飞往最密杂物区」）",
                ForeColor = C(ACC),
                Font = _fontBold,
                Dock = DockStyle.Top,
                Height = 24
            });
            _lvWorlds = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                MultiSelect = false,
                BackColor = C(CARD),
                ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontReg
            };
            _lvWorlds.Columns.Add("小行星", 142);
            _lvWorlds.Columns.Add("散落堆数", 78);
            _lvWorlds.Columns.Add("生物数", 64);
            _lvWorlds.Columns.Add("复制人", 64);
            _lvWorlds.Columns.Add("管道格数", 82);
            _lvWorlds.Columns.Add("最密格堆数", 88);
            _lvWorlds.SelectedIndexChanged += (s, e) => UpdateFocusButtonState();
            _lvWorlds.DoubleClick += (s, e) => FocusSelectedWorld();
            leftPane.Controls.Add(_lvWorlds);
            _lvWorlds.BringToFront();

            splitHost.Controls.Add(leftPane);
            splitHost.Controls.Add(midSpacer);
            splitHost.Controls.Add(rightPane);

            // Bottom options & status bar
            Panel bottom = new Panel { Dock = DockStyle.Bottom, Size = new Size(980, 44), BackColor = C(CARD) };
            _chkAuto = new CheckBox
            {
                Text = "每 3 秒自动采样（只读；关闭可减少主线程占用）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontReg,
                Location = new Point(16, 10),
                Size = new Size(370, 24),
                Checked = false
            };
            bottom.Controls.Add(_chkAuto);
            _lblStatus = new Label
            {
                Text = "点击「立即采样」查看各星球实时负载",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(400, 11),
                Size = new Size(564, 22),
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            bottom.Controls.Add(_lblStatus);

            Controls.Add(splitHost);
            Controls.Add(kpiBar);
            Controls.Add(top);
            Controls.Add(bottom);
        }

        Button B(string text, int x, int y, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                Font = _fontBold,
                Cursor = Cursors.Hand,
                BackColor = accent ? C(ACC) : C(BTN),
                ForeColor = accent ? C(0x0E231C) : C(TXT)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(ACC_HOV) : C(BTN);
            return b;
        }

        public void RefreshDiagnosticsOnce()
        {
            StartSampling();
        }

        void StartSampling()
        {
            if (_sampling || _closing || _bridge == null) return;
            _sampling = true;
            if (_btnRefresh != null) _btnRefresh.Enabled = false;
            _lblStatus.Text = "正在只读采样全星群实体与管道数据…";
            _lblStatus.ForeColor = C(WARN);
            Thread t = new Thread(() =>
            {
                try
                {
                    string err;
                    string res = _bridge.RunHelperCmd("DIAG", out err, 8000);
                    DiagnosticsSnapshot snap;
                    if (!DiagnosticsSnapshot.TryParse(res, out snap)) throw new Exception(err ?? "诊断返回无效");
                    _last = snap;
                    SetUi(() =>
                    {
                        Render(snap);
                        _lblStatus.Text = string.Format("最近采样：{0}  ·  总杂物堆 {1:N0}（地面散落 {2:N0}）",
                            DateTime.Now.ToString("HH:mm:ss"), snap.PickupTotal, snap.LoosePickupables);
                        _lblStatus.ForeColor = C(ACC);
                    });
                }
                catch (Exception e)
                {
                    SetUi(() => { _lblStatus.Text = "采样失败：" + e.Message; _lblStatus.ForeColor = C(ERR); });
                }
                finally
                {
                    _sampling = false;
                    SetUi(() => { if (_btnRefresh != null) _btnRefresh.Enabled = true; UpdateFocusButtonState(); });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void MergeDebris()
        {
            if (_sampling || _closing || _bridge == null) return;
            if (_onBeforeWrite != null)
            {
                try { _onBeforeWrite(); } catch { }
            }

            int targetWorldId = -1;
            string scopeText = "全部已加载小行星";
            if (_lvWorlds != null && _lvWorlds.SelectedItems.Count > 0)
            {
                DiagnosticsWorldRow w = _lvWorlds.SelectedItems[0].Tag as DiagnosticsWorldRow;
                if (w != null)
                {
                    targetWorldId = w.WorldId;
                    scopeText = "选中星球【" + w.WorldName + "】";
                }
            }

            int beforeLoose = _last != null ? _last.LoosePickupables : 0;
            _sampling = true;
            if (_btnMerge != null) _btnMerge.Enabled = false;
            if (_btnRefresh != null) _btnRefresh.Enabled = false;
            _lblStatus.Text = "正在对" + scopeText + "执行游戏原生同格无损合并…";
            _lblStatus.ForeColor = C(WARN);

            Thread t = new Thread(() =>
            {
                try
                {
                    string err;
                    string res = _bridge.RunHelperCmd("MERGEDEBRIS " + targetWorldId.ToString(CultureInfo.InvariantCulture), out err, 12000);
                    if (string.IsNullOrEmpty(res)) throw new Exception(err ?? "合并操作无响应");

                    int removed = ParseTagInt(res, "merged:");
                    int groups = ParseTagInt(res, "groups:");
                    int remaining = ParseTagInt(res, "remaining:");

                    string dErr;
                    string dRes = _bridge.RunHelperCmd("DIAG", out dErr, 8000);
                    DiagnosticsSnapshot snap;
                    if (DiagnosticsSnapshot.TryParse(dRes, out snap)) _last = snap;

                    if (_log != null)
                        _log(string.Format("[完成] {0}同格无损合并散落物：消减 {1} 堆（{2} 组），当前剩余地面散落 {3} 堆",
                            scopeText, removed, groups, remaining));

                    SetUi(() =>
                    {
                        if (_last != null) Render(_last);
                        _lblStatus.Text = string.Format("同格合并完成：减少 {0} 堆（{1} 组），剩余 {2:N0} 堆",
                            removed, groups, remaining);
                        _lblStatus.ForeColor = C(ACC);
                        string msg = removed > 0
                            ? string.Format("{0}同格无损合并完成：\n\n• 消减散落堆数：{1} 堆（涉及 {2} 处同格同质堆）\n• 地面散落总计：{3} 堆 → {4} 堆\n\n未跨格移动物品，不合并带不同属性或不可堆叠实体。",
                                scopeText, removed, groups, beforeLoose > 0 ? beforeLoose.ToString() : "—", remaining)
                            : string.Format("{0}目前没有可安全同格合并的重复散落堆。\n（不同坐标格或不同元素/特性的物品不会强行跨格合并）", scopeText);
                        MessageBox.Show(this, msg, "无损合并结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception e)
                {
                    if (_log != null) _log("[失败] 同格合并散落物：" + e.Message);
                    SetUi(() =>
                    {
                        _lblStatus.Text = "合并失败：" + e.Message;
                        _lblStatus.ForeColor = C(ERR);
                    });
                }
                finally
                {
                    _sampling = false;
                    SetUi(() =>
                    {
                        if (_btnMerge != null) _btnMerge.Enabled = true;
                        if (_btnRefresh != null) _btnRefresh.Enabled = true;
                        UpdateFocusButtonState();
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void UpdateFocusButtonState()
        {
            if (_btnFocus == null || _lvWorlds == null) return;
            bool ok = false;
            if (_lvWorlds.SelectedItems.Count > 0)
            {
                DiagnosticsWorldRow w = _lvWorlds.SelectedItems[0].Tag as DiagnosticsWorldRow;
                ok = w != null && w.DensestCell >= 0 && w.DensestCount > 0;
            }
            _btnFocus.Enabled = ok && !_sampling;
        }

        void FocusSelectedWorld()
        {
            if (_lvWorlds == null || _lvWorlds.SelectedItems.Count == 0 || _bridge == null) return;
            DiagnosticsWorldRow w = _lvWorlds.SelectedItems[0].Tag as DiagnosticsWorldRow;
            if (w == null || w.DensestCell < 0) return;

            Thread t = new Thread(() =>
            {
                string err;
                string res = _bridge.RunHelperCmd(
                    string.Format(CultureInfo.InvariantCulture, "FOCUSCELL {0} {1}", w.WorldId, w.DensestCell),
                    out err, 4000);
                SetUi(() =>
                {
                    if (res != null)
                    {
                        _lblStatus.Text = string.Format("镜头已定位至【{0}】最密杂物格（该格 {1} 堆）", w.WorldName, w.DensestCount);
                        _lblStatus.ForeColor = C(ACC);
                    }
                    else
                    {
                        _lblStatus.Text = "定位失败：" + (err ?? "未知错误");
                        _lblStatus.ForeColor = C(WARN);
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void Render(DiagnosticsSnapshot s)
        {
            SetKpi(0, s.LoosePickupables.ToString("N0") + " 堆", Rate(s.LoosePickupables, 1500, 4000));
            SetKpi(1, s.Critters.ToString() + "（飞 " + s.FlyingCritters + "）", Rate(s.Critters, 80, 150));
            SetKpi(2, s.Jetpacks.ToString() + " 件", Rate(s.Jetpacks, 4, 8));
            SetKpi(3, (s.MixRatio * 100f).ToString("0.0") + "%", Rate(s.MixRatio, 0.20f, 0.35f));
            SetKpi(4, s.Conduits.ToString("N0") + " 格", Rate(s.Conduits, 4000, 8000));
            SetKpi(5, s.Worlds.ToString() + " 颗", Rate(s.Worlds, 4, 8));

            _lvWorlds.BeginUpdate();
            _lvWorlds.Items.Clear();
            for (int i = 0; i < s.WorldRows.Count; i++)
            {
                DiagnosticsWorldRow w = s.WorldRows[i];
                ListViewItem item = new ListViewItem(w.WorldName);
                item.SubItems.Add(w.LooseCount.ToString("N0"));
                item.SubItems.Add(w.CritterCount.ToString());
                item.SubItems.Add(w.DupeCount.ToString());
                item.SubItems.Add(w.ConduitCount.ToString("N0"));
                item.SubItems.Add(w.DensestCount > 0 ? (w.DensestCount + " 堆") : "—");
                item.Tag = w;
                if (w.LooseCount >= 1500 || w.DensestCount >= 80) item.ForeColor = C(WARN);
                _lvWorlds.Items.Add(item);
            }
            _lvWorlds.EndUpdate();

            _lvDebris.BeginUpdate();
            _lvDebris.Items.Clear();
            for (int i = 0; i < s.DebrisTop.Count; i++)
            {
                DiagnosticsDebrisRow d = s.DebrisTop[i];
                ListViewItem item = new ListViewItem(d.DisplayName);
                item.SubItems.Add(d.PileCount.ToString("N0"));
                item.SubItems.Add(d.TotalKg.ToString("N1", CultureInfo.InvariantCulture));
                if (d.PileCount >= 400) item.ForeColor = C(WARN);
                _lvDebris.Items.Add(item);
            }
            _lvDebris.EndUpdate();
            UpdateFocusButtonState();
        }

        void SetKpi(int index, string text, int rate)
        {
            if (index < 0 || index >= _kpiVals.Length || _kpiVals[index] == null) return;
            _kpiVals[index].Text = text;
            _kpiVals[index].ForeColor = rate == 2 ? C(ERR) : (rate == 1 ? C(WARN) : C(ACC));
        }

        static int Rate(float value, float yellow, float red)
        {
            if (value >= red) return 2;
            if (value >= yellow) return 1;
            return 0;
        }

        static int ParseTagInt(string raw, string tag)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            int idx = raw.IndexOf(tag, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return 0;
            int start = idx + tag.Length;
            int end = start;
            while (end < raw.Length && (char.IsDigit(raw[end]) || raw[end] == '-')) end++;
            int val;
            return int.TryParse(raw.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : 0;
        }

        void ExportCsv()
        {
            if (_last == null) { MessageBox.Show(this, "请先完成一次采样。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                dlg.FileName = "oni-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("类别,名称,堆数/当前值,附注");
                    sb.AppendLine("总览,散落杂物堆," + _last.LoosePickupables + ",全部 " + _last.PickupTotal);
                    sb.AppendLine("总览,生物总数," + _last.Critters + ",飞行 " + _last.FlyingCritters);
                    sb.AppendLine("总览,喷气服," + _last.Jetpacks + ",");
                    sb.AppendLine("总览,复制人," + _last.Dupes + ",");
                    sb.AppendLine("总览,气液混合度," + _last.MixRatio.ToString("0.0000", CultureInfo.InvariantCulture) + ",");
                    sb.AppendLine("总览,液管气管格数," + _last.Conduits + ",");
                    sb.AppendLine("总览,小行星数," + _last.Worlds + ",");
                    for (int i = 0; i < _last.WorldRows.Count; i++)
                    {
                        DiagnosticsWorldRow w = _last.WorldRows[i];
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "星球,{0},{1},生物:{2} 复制人:{3} 管道:{4} 最密格:{5}堆\r\n",
                            Csv(w.WorldName), w.LooseCount, w.CritterCount, w.DupeCount, w.ConduitCount, w.DensestCount);
                    }
                    for (int i = 0; i < _last.DebrisTop.Count; i++)
                    {
                        DiagnosticsDebrisRow d = _last.DebrisTop[i];
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "散落物,{0},{1},{2:0.##} kg\r\n",
                            Csv(d.DisplayName), d.PileCount, d.TotalKg);
                    }
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                    MessageBox.Show(this, "已导出诊断数据：\n" + dlg.FileName, "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "导出失败：" + e.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static string Csv(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        void SetUi(Action act)
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => { if (!_closing && !IsDisposed) act(); })); } catch { }
                return;
            }
            act();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            _autoTimer.Stop();
            _autoTimer.Dispose();
            base.OnFormClosing(e);
        }
    }

    public sealed class DiagnosticsWorldRow
    {
        public int WorldId;
        public string WorldName = "";
        public int LooseCount;
        public int CritterCount;
        public int DupeCount;
        public int ConduitCount;
        public int DensestCell = -1;
        public int DensestCount;
    }

    public sealed class DiagnosticsDebrisRow
    {
        public string PrefabId = "";
        public string DisplayName = "";
        public int PileCount;
        public float TotalKg;
    }

    public sealed class DiagnosticsSnapshot
    {
        public int LoosePickupables;
        public int PickupTotal;
        public int Critters;
        public int FlyingCritters;
        public int Jetpacks;
        public int Dupes;
        public int Conduits;
        public int Worlds;
        public float MixRatio;
        public List<DiagnosticsWorldRow> WorldRows = new List<DiagnosticsWorldRow>();
        public List<DiagnosticsDebrisRow> DebrisTop = new List<DiagnosticsDebrisRow>();

        public static bool TryParse(string raw, out DiagnosticsSnapshot snap)
        {
            snap = new DiagnosticsSnapshot();
            if (string.IsNullOrEmpty(raw)) return false;
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');
            string header = lines[0].Trim();
            if (header.StartsWith("OK diag ", StringComparison.OrdinalIgnoreCase))
                header = header.Substring(3);
            if (!header.StartsWith("diag ", StringComparison.OrdinalIgnoreCase)) return false;

            string[] tokens = header.Substring(5).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                int colon = tokens[i].IndexOf(':');
                if (colon <= 0) continue;
                string key = tokens[i].Substring(0, colon);
                string val = tokens[i].Substring(colon + 1);
                int iv;
                float fv;
                switch (key)
                {
                    case "loose": if (int.TryParse(val, out iv)) snap.LoosePickupables = iv; break;
                    case "pickups": if (int.TryParse(val, out iv)) snap.PickupTotal = iv; break;
                    case "critters": if (int.TryParse(val, out iv)) snap.Critters = iv; break;
                    case "flying": if (int.TryParse(val, out iv)) snap.FlyingCritters = iv; break;
                    case "jetpacks": if (int.TryParse(val, out iv)) snap.Jetpacks = iv; break;
                    case "dupes": if (int.TryParse(val, out iv)) snap.Dupes = iv; break;
                    case "conduits": if (int.TryParse(val, out iv)) snap.Conduits = iv; break;
                    case "worlds": if (int.TryParse(val, out iv)) snap.Worlds = iv; break;
                    case "mix": if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) snap.MixRatio = fv; break;
                }
            }

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split('\t');
                if (p[0] == "WORLD" && p.Length >= 9)
                {
                    int wid, loose, crit, dupes, cond, dCell, dCnt;
                    int.TryParse(p[1], out wid);
                    int.TryParse(p[3], out loose);
                    int.TryParse(p[4], out crit);
                    int.TryParse(p[5], out dupes);
                    int.TryParse(p[6], out cond);
                    int.TryParse(p[7], out dCell);
                    int.TryParse(p[8], out dCnt);
                    snap.WorldRows.Add(new DiagnosticsWorldRow
                    {
                        WorldId = wid,
                        WorldName = p[2],
                        LooseCount = loose,
                        CritterCount = crit,
                        DupeCount = dupes,
                        ConduitCount = cond,
                        DensestCell = dCell,
                        DensestCount = dCnt
                    });
                }
                else if (p[0] == "DEBRIS" && p.Length >= 5)
                {
                    int piles;
                    float kg;
                    int.TryParse(p[3], out piles);
                    float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out kg);
                    snap.DebrisTop.Add(new DiagnosticsDebrisRow
                    {
                        PrefabId = p[1],
                        DisplayName = p[2],
                        PileCount = piles,
                        TotalKg = kg
                    });
                }
            }
            return true;
        }
    }
}
