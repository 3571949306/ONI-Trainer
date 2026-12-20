using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ONITrainer
{
    public sealed class ResourceLedgerForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, ACC = 0x36D6A4;
        const int BTN = 0x2A3140, TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B;

        readonly ClusterDef _cluster;
        readonly int _seed;
        readonly string _coordinate;
        readonly Dictionary<int, MapPreviewData> _maps;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);

        ComboBox _cboProfile;
        NumericUpDown _numReserve;
        Label _lblCoverage, _lblWater, _lblPower, _lblMetal, _lblPopulation, _lblFormula;
        ListView _lv;
        ResourceLedgerReport _report;
        ResourcePopulationEstimate _estimate;

        public ResourceLedgerForm(ClusterDef cluster, int seed, string coordinate, Dictionary<int, MapPreviewData> maps)
        {
            _cluster = cluster;
            _seed = seed;
            _coordinate = coordinate ?? "";
            _maps = maps ?? new Dictionary<int, MapPreviewData>();
            Text = "全星群资源总账  ·  " + (_cluster != null ? _cluster.DisplayName : "") + "  ·  " + _coordinate;
            ClientSize = new Size(1120, 700);
            MinimumSize = new Size(960, 560);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;
            BuildUI();
            DpiHelper.ScaleLayout(this);
            RebuildReport();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Size = new Size(1120, 54), BackColor = C(CARD) };
            top.Controls.Add(new Label
            {
                Text = "全星群资源总账与人口承载力",
                Font = new Font("Microsoft YaHei UI", 14.5F, FontStyle.Bold),
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(16, 11),
                Size = new Size(380, 28)
            });
            Button btnRefresh = B("重新计算", 814, 11, 96, 30, false);
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefresh.Click += (s, e) => RebuildReport();
            Button btnExport = B("导出 CSV", 918, 11, 96, 30, false);
            btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnExport.Click += (s, e) => ExportCsv();
            Button btnClose = B("关闭", 1022, 11, 82, 30, true);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += (s, e) => Close();
            top.Controls.Add(btnRefresh);
            top.Controls.Add(btnExport);
            top.Controls.Add(btnClose);

            Panel summary = new Panel { Dock = DockStyle.Top, Height = 136, BackColor = C(BG) };
            _lblCoverage = SummaryLabel(16, 12, 240, "扫描覆盖：—");
            _lblWater = SummaryLabel(264, 12, 272, "等效纯水：—");
            _lblPower = SummaryLabel(544, 12, 276, "发电潜能：—");
            _lblMetal = SummaryLabel(828, 12, 276, "可再生金属：—");
            _lblPopulation = SummaryLabel(16, 50, 1088, "理论人口承载力：—");
            summary.Controls.AddRange(new Control[] { _lblCoverage, _lblWater, _lblPower, _lblMetal, _lblPopulation });

            summary.Controls.Add(new Label
            {
                Text = "耗氧口径",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(16, 94),
                Size = new Size(64, 24)
            });
            _cboProfile = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(84, 90),
                Size = new Size(216, 26),
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            ResourceProfile[] profiles = ResourceProfile.Defaults();
            for (int i = 0; i < profiles.Length; i++) _cboProfile.Items.Add(profiles[i]);
            _cboProfile.SelectedIndex = 0;
            _cboProfile.SelectedIndexChanged += (s, e) => UpdatePopulation();
            summary.Controls.Add(_cboProfile);

            summary.Controls.Add(new Label
            {
                Text = "保守预留",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(316, 94),
                Size = new Size(64, 24)
            });
            _numReserve = new NumericUpDown
            {
                Location = new Point(384, 90),
                Size = new Size(64, 26),
                Minimum = 0m,
                Maximum = 50m,
                Value = 15m,
                Increment = 1m,
                DecimalPlaces = 0,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                Font = _fontReg
            };
            _numReserve.ValueChanged += (s, e) => UpdatePopulation();
            summary.Controls.Add(_numReserve);
            summary.Controls.Add(new Label
            {
                Text = "%",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(452, 94),
                Size = new Size(24, 24)
            });
            _lblFormula = new Label
            {
                Text = "",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(484, 93),
                Size = new Size(620, 24),
                AutoEllipsis = true
            };
            summary.Controls.Add(_lblFormula);

            _lv = new ListView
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
            _lv.Columns.Add("小行星", 142);
            _lv.Columns.Add("归属", 54);
            _lv.Columns.Add("类型", 78);
            _lv.Columns.Add("来源", 156);
            _lv.Columns.Add("数量", 48);
            _lv.Columns.Add("流体均产 kg/s", 100);
            _lv.Columns.Add("等效纯水 kg/s", 100);
            _lv.Columns.Add("金属均产 g/s", 96);
            _lv.Columns.Add("发电潜能 W", 88);
            _lv.Columns.Add("副产水 kg/s", 88);
            _lv.Columns.Add("说明", 230);

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Size = new Size(1120, 40), BackColor = C(CARD) };
            bottom.Controls.Add(new Label
            {
                Text = "说明：仅统计已扫描小行星；可通过「整星群总览」扫描其余星球。盐水/浓盐水按脱盐折算；储油石按注水 1.0 kg/s 送炼油估算，油井注水已从净水与人口估算中扣除。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                AutoEllipsis = true
            });

            Controls.Add(_lv);
            Controls.Add(summary);
            Controls.Add(top);
            Controls.Add(bottom);
        }

        Label SummaryLabel(int x, int y, int w, string text)
        {
            return new Label
            {
                Text = text,
                ForeColor = C(TXT),
                BackColor = C(CARD),
                BorderStyle = BorderStyle.FixedSingle,
                Font = _fontBold,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(x, y),
                Size = new Size(w, 30),
                Padding = new Padding(8, 0, 8, 0),
                AutoEllipsis = true
            };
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
            b.FlatAppearance.BorderColor = accent ? C(ACC) : C(BTN);
            return b;
        }

        void RebuildReport()
        {
            _report = ResourceLedgerReport.Build(_cluster, _seed, _coordinate, _maps);
            _lv.BeginUpdate();
            _lv.Items.Clear();
            for (int i = 0; i < _report.Rows.Count; i++)
            {
                ResourceLedgerRow r = _report.Rows[i];
                ListViewItem item = new ListViewItem(r.WorldName);
                item.SubItems.Add(r.LocationType);
                item.SubItems.Add(r.KindText);
                item.SubItems.Add(r.SourceName);
                item.SubItems.Add(r.Count.ToString());
                item.SubItems.Add(r.RawKgPerSec > 0f ? r.RawKgPerSec.ToString("0.###", CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(r.EquivalentWaterKgPerSec > 0f ? r.EquivalentWaterKgPerSec.ToString("0.###", CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(r.MetalGramsPerSec > 0f ? r.MetalGramsPerSec.ToString("0.#", CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(r.PowerWatts > 0f ? r.PowerWatts.ToString("0", CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(r.ByproductWaterKgPerSec > 0f ? r.ByproductWaterKgPerSec.ToString("0.###", CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(r.Note);
                _lv.Items.Add(item);
            }
            _lv.EndUpdate();
            _lblCoverage.Text = string.Format("扫描：{0}/{1} 星 · {2} 处来源", _report.ScannedWorlds, _report.TotalWorlds, _report.SourceCount);
            _lblCoverage.ForeColor = _report.ScannedWorlds == _report.TotalWorlds ? C(ACC) : C(WARN);
            _lblWater.Text = string.Format(CultureInfo.InvariantCulture, "净水：{0:0.##} kg/s（毛值 {1:0.##}，油井 −{2:0.##}）", _report.NetEquivalentWaterKgPerSec, _report.EquivalentWaterKgPerSec, _report.OilWellWaterKgPerSec);
            _lblPower.Text = string.Format(CultureInfo.InvariantCulture, "发电潜能：{0:0.#} kW（含油气水）", _report.PowerWatts / 1000f);
            _lblMetal.Text = string.Format(CultureInfo.InvariantCulture, "可再生金属：{0:0.#} g/s（{1} 处）", _report.MetalGramsPerSec, _report.MetalVolcanoCount);
            _lblMetal.ForeColor = _report.MetalVolcanoCount > 0 ? C(ACC) : C(SUB);
            UpdatePopulation();
        }

        void UpdatePopulation()
        {
            if (_report == null || _cboProfile == null || _numReserve == null) return;
            ResourceProfile profile = _cboProfile.SelectedItem as ResourceProfile;
            if (profile == null) profile = ResourceProfile.Defaults()[0];
            _estimate = _report.EstimatePopulation(profile, (float)_numReserve.Value / 100f);
            _lblPopulation.Text = string.Format(CultureInfo.InvariantCulture,
                "理论人口承载力（{0}）：保守 {1} 人  ·  极限 {2} 人（按净水计；极限另计发电机副产水）",
                profile.Name, _estimate.ConservativeDupes, _estimate.ExtremeDupes);
            _lblPopulation.ForeColor = C(ACC);
            _lblFormula.Text = _estimate.FormulaText;
        }

        void ExportCsv()
        {
            if (_report == null) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "CSV 文件 (*.csv)|*.csv";
                sfd.FileName = string.Format("{0}_{1}_resource-ledger.csv", _cluster != null ? _cluster.CoordinatePrefix : "ONI", _seed);
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("世界,归属,类型,来源,数量,流体均产kg/s,等效纯水kg/s,金属均产g/s,发电潜能W,副产水kg/s,说明");
                    for (int i = 0; i < _report.Rows.Count; i++)
                    {
                        ResourceLedgerRow r = _report.Rows[i];
                        sb.Append(Csv(r.WorldName)).Append(',')
                          .Append(Csv(r.LocationType)).Append(',')
                          .Append(Csv(r.KindText)).Append(',')
                          .Append(Csv(r.SourceName)).Append(',')
                          .Append(r.Count.ToString()).Append(',')
                          .Append(r.RawKgPerSec.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                          .Append(r.EquivalentWaterKgPerSec.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                          .Append(r.MetalGramsPerSec.ToString("0.#", CultureInfo.InvariantCulture)).Append(',')
                          .Append(r.PowerWatts.ToString("0", CultureInfo.InvariantCulture)).Append(',')
                          .Append(r.ByproductWaterKgPerSec.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                          .AppendLine(Csv(r.Note));
                    }
                    File.WriteAllText(sfd.FileName, sb.ToString(), new UTF8Encoding(true));
                    MessageBox.Show(this, "已导出资源总账：\n" + sfd.FileName, "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
    }
}
