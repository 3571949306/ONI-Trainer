using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;

namespace ONITrainer
{
    public sealed class SeedReportData
    {
        public SeedRecord Record;
        public ClusterDef Cluster;
        public WorldGenCatalog Catalog;
        public IList<WorldPlacementDef> OrderedPlacements;
        public IDictionary<int, MapPreviewData> Maps;
        public SeedFilterPreset FilterPreset;
        public string ActiveDlcCsv;
        public string Coordinate;
        public int Seed;
    }

    public static class SeedReportPngRenderer
    {
        const int ReportWidth = 1200;
        const int OuterPad = 34;
        const int ContentWidth = ReportWidth - OuterPad * 2;

        static readonly Color Bg = Color.FromArgb(0x0E, 0x10, 0x15);
        static readonly Color Card = Color.FromArgb(0x1B, 0x1F, 0x28);
        static readonly Color Input = Color.FromArgb(0x25, 0x2B, 0x36);
        static readonly Color Acc = Color.FromArgb(0x36, 0xD6, 0xA4);
        static readonly Color Txt = Color.FromArgb(0xF2, 0xF5, 0xF8);
        static readonly Color Sub = Color.FromArgb(0x99, 0xA3, 0xB2);
        static readonly Color Warn = Color.FromArgb(0xF2, 0xC4, 0x5B);
        static readonly Color Border = Color.FromArgb(0x34, 0x3C, 0x4A);

        sealed class Section
        {
            public WorldPlacementDef Placement;
            public MapPreviewData Data;
            public List<MapPoiItem> VisiblePois;
            public int MapDrawWidth;
            public int MapDrawHeight;
            public int Height;
        }

        public static Bitmap Render(SeedReportData data, MapRenderMode mapMode, HashSet<string> allowedCategories)
        {
            if (data == null) throw new ArgumentNullException("data");
            List<Section> sections = new List<Section>();
            List<WorldPlacementDef> placements = data.OrderedPlacements != null
                ? new List<WorldPlacementDef>(data.OrderedPlacements)
                : (data.Cluster != null ? data.Cluster.GetOrderedPlacements() : new List<WorldPlacementDef>());
            if (placements.Count == 0 && data.Maps != null && data.Maps.Count > 0)
            {
                List<int> keys = new List<int>(data.Maps.Keys);
                keys.Sort();
                for (int i = 0; i < keys.Count; i++)
                {
                    MapPreviewData md = data.Maps[keys[i]];
                    if (md == null) continue;
                    placements.Add(new WorldPlacementDef
                    {
                        PlacementIndex = keys[i],
                        WorldId = "",
                        World = new WorldDef { DisplayName = md.WorldName }
                    });
                }
            }

            for (int i = 0; i < placements.Count; i++)
            {
                WorldPlacementDef wp = placements[i];
                MapPreviewData md = null;
                if (data.Maps != null) data.Maps.TryGetValue(wp.PlacementIndex, out md);
                Section sec = new Section { Placement = wp, Data = md };
                if (md != null && !md.IsPoiOnly && md.Width > 0 && md.Height > 0)
                {
                    float scale = Math.Min(ContentWidth / (float)md.Width, 720f / md.Height);
                    scale = Math.Max(0.5f, Math.Min(4f, scale));
                    sec.MapDrawWidth = Math.Max(1, (int)Math.Round(md.Width * scale));
                    sec.MapDrawHeight = Math.Max(1, (int)Math.Round(md.Height * scale));
                }
                List<MapPoiItem> visiblePois = new List<MapPoiItem>();
                if (md != null)
                {
                    for (int p = 0; p < md.Pois.Count; p++)
                        if (allowedCategories == null || allowedCategories.Contains(md.Pois[p].Category))
                            visiblePois.Add(md.Pois[p]);
                }
                sec.VisiblePois = visiblePois;
                int poiLines = Math.Min(visiblePois.Count, 40);
                sec.Height = 66 + (md != null && !md.IsPoiOnly ? sec.MapDrawHeight + 26 : 150) + 34 + poiLines * 25 + 22;
                sections.Add(sec);
            }

            ResourceLedgerReport ledger = ResourceLedgerReport.Build(data.Cluster, data.Seed, data.Coordinate,
                data.Maps != null ? new Dictionary<int, MapPreviewData>(data.Maps) : new Dictionary<int, MapPreviewData>());
            ResourcePopulationEstimate population = ledger.EstimatePopulation(ResourceProfile.Defaults()[0], 0.15f);

            List<string> filterLines = BuildFilterLines(data);
            int filterHeight = 54 + filterLines.Count * 23 + 18;
            int headerHeight = 138;
            int ledgerHeight = 156;
            int totalHeight = headerHeight + filterHeight + ledgerHeight + 26;
            for (int i = 0; i < sections.Count; i++) totalHeight += sections[i].Height + 18;
            totalHeight += 70;
            totalHeight = Math.Max(600, Math.Min(30000, totalHeight));

            Bitmap bmp = new Bitmap(ReportWidth, totalHeight, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (Font fTitle = new Font("Microsoft YaHei UI", 22F, FontStyle.Bold))
                using (Font fSubTitle = new Font("Microsoft YaHei UI", 11F))
                using (Font fSection = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold))
                using (Font fBody = new Font("Microsoft YaHei UI", 10F))
                using (Font fSmall = new Font("Microsoft YaHei UI", 8.5F))
                using (SolidBrush brBg = new SolidBrush(Bg))
                using (SolidBrush brCard = new SolidBrush(Card))
                using (SolidBrush brInput = new SolidBrush(Input))
                using (SolidBrush brAcc = new SolidBrush(Acc))
                using (SolidBrush brTxt = new SolidBrush(Txt))
                using (SolidBrush brSub = new SolidBrush(Sub))
                using (SolidBrush brWarn = new SolidBrush(Warn))
                using (Pen penBorder = new Pen(Border, 1f))
                using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.Clear(Bg);
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    g.FillRectangle(brCard, 0, 0, ReportWidth, headerHeight);
                    g.FillRectangle(brAcc, 0, 0, 8, headerHeight);
                    string clusterName = data.Cluster != null ? data.Cluster.DisplayName : "星群";
                    g.DrawString("《缺氧》种子预览报告", fTitle, brAcc, new RectangleF(OuterPad, 18, ContentWidth, 36), sf);
                    g.DrawString(clusterName + "  ·  " + (data.Coordinate ?? ""), fSubTitle, brTxt, new RectangleF(OuterPad, 60, ContentWidth, 24), sf);
                    g.DrawString("种子 " + data.Seed.ToString(CultureInfo.InvariantCulture) + "  |  DLC " + FormatDlcLabel(data.ActiveDlcCsv) +
                        "  |  生成时间 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), fSmall, brSub, new RectangleF(OuterPad, 94, ContentWidth, 22), sf);

                    int y = headerHeight + 18;
                    g.FillRectangle(brCard, OuterPad, y, ContentWidth, filterHeight);
                    g.DrawRectangle(penBorder, OuterPad, y, ContentWidth - 1, filterHeight - 1);
                    g.DrawString("筛选规则与开局配置", fSection, brAcc, new RectangleF(OuterPad + 16, y + 12, ContentWidth - 32, 26), sf);
                    int ty = y + 48;
                    for (int i = 0; i < filterLines.Count; i++)
                    {
                        g.DrawString(filterLines[i], fBody, i == 0 ? brTxt : brSub,
                            new RectangleF(OuterPad + 16, ty, ContentWidth - 32, 22), sf);
                        ty += 23;
                    }
                    y += filterHeight + 18;

                    g.FillRectangle(brCard, OuterPad, y, ContentWidth, ledgerHeight);
                    g.DrawRectangle(penBorder, OuterPad, y, ContentWidth - 1, ledgerHeight - 1);
                    g.DrawString("全星群资源总账与理论人口", fSection, brAcc, new RectangleF(OuterPad + 16, y + 12, ContentWidth - 32, 26), sf);
                    g.DrawString(string.Format(CultureInfo.InvariantCulture,
                        "扫描 {0}/{1} 颗  |  净水 {2:0.##} kg/s（毛值 {3:0.##}，油井注水 −{4:0.##}）  |  发电潜能 {5:0.#} kW  |  可再生金属 {6:0.#} g/s（{7} 处）",
                        ledger.ScannedWorlds, ledger.TotalWorlds, ledger.NetEquivalentWaterKgPerSec, ledger.EquivalentWaterKgPerSec,
                        ledger.OilWellWaterKgPerSec, ledger.PowerWatts / 1000f, ledger.MetalGramsPerSec, ledger.MetalVolcanoCount),
                        fBody, brTxt, new RectangleF(OuterPad + 16, y + 50, ContentWidth - 32, 24), sf);
                    g.DrawString(string.Format(CultureInfo.InvariantCulture,
                        "理论人口：保守 {0} 人  ·  极限 {1} 人（按净水计；标准耗氧 100 g/s，保守预留 15%，极限另计副产水）",
                        population.ConservativeDupes, population.ExtremeDupes),
                        fBody, brAcc, new RectangleF(OuterPad + 16, y + 82, ContentWidth - 32, 24), sf);
                    g.DrawString("未计散热、食物、太空环境与管道瓶颈；蒸汽需凝结，盐水/浓盐水按脱盐折算；储油石按注水 1.0 kg/s 炼油估算，注水已从净水/人口扣除；POI 清单按当前分类筛选。",
                        fSmall, brSub, new RectangleF(OuterPad + 16, y + 116, ContentWidth - 32, 22), sf);
                    y += ledgerHeight + 26;

                    for (int i = 0; i < sections.Count; i++)
                    {
                        Section sec = sections[i];
                        MapPreviewData md = sec.Data;
                        g.FillRectangle(brCard, OuterPad, y, ContentWidth, sec.Height);
                        g.DrawRectangle(penBorder, OuterPad, y, ContentWidth - 1, sec.Height - 1);
                        string worldName = md != null && !string.IsNullOrEmpty(md.WorldName) ? md.WorldName
                            : (sec.Placement.World != null ? sec.Placement.World.DisplayName : sec.Placement.WorldId);
                        string title = string.Format("#{0} [{1}] {2}", i + 1, sec.Placement.GroupLabel(), worldName);
                        g.DrawString(title, fSection, brAcc, new RectangleF(OuterPad + 16, y + 12, ContentWidth - 32, 26), sf);
                        string traits = md != null ? ("特质：" + (string.IsNullOrEmpty(md.TraitsSummary) ? "无特质" : md.TraitsSummary)) : "特质：未生成预览";
                        g.DrawString(traits, fSmall, brSub, new RectangleF(OuterPad + 16, y + 40, ContentWidth - 32, 20), sf);

                        int mapY = y + 66;
                        if (md != null && !md.IsPoiOnly && sec.MapDrawWidth > 0 && sec.MapDrawHeight > 0)
                        {
                            int mapX = OuterPad + (ContentWidth - sec.MapDrawWidth) / 2;
                            using (Bitmap tile = md.RenderBitmap(mapMode))
                            {
                                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                                g.PixelOffsetMode = PixelOffsetMode.Half;
                                g.DrawImage(tile, new Rectangle(mapX, mapY, sec.MapDrawWidth, sec.MapDrawHeight));
                            }
                            g.DrawRectangle(penBorder, mapX, mapY, sec.MapDrawWidth - 1, sec.MapDrawHeight - 1);
                            List<MapPoiItem> visible = new List<MapPoiItem>();
                            for (int p = 0; p < md.Pois.Count; p++)
                                if (allowedCategories == null || allowedCategories.Contains(md.Pois[p].Category)) visible.Add(md.Pois[p]);
                            float scale = sec.MapDrawWidth / (float)md.Width;
                            MapPreviewForm.DrawPoiOverlay(g, visible, mapX, mapY, scale, md.Width, md.Height,
                                true, null, null, fSmall, fSmall);
                            mapY += sec.MapDrawHeight + 14;
                        }
                        else
                        {
                            g.FillRectangle(brInput, OuterPad + 16, mapY, ContentWidth - 32, 128);
                            g.DrawString(md == null ? "该小行星尚未生成完整地图预览（可在预览窗口点「整星群总览」扫描）" : "当前为 POI 快速筛查数据，战报仅列出喷孔/火山/遗迹清单",
                                fBody, brWarn, new RectangleF(OuterPad + 28, mapY + 48, ContentWidth - 56, 26), sf);
                            mapY += 142;
                        }

                        if (md != null)
                        {
                            // SB-04：文字清单与地图标记使用同一 allowedCategories 快照，避免隐藏分类仍在清单中列出。
                            List<MapPoiItem> visibleList = sec.VisiblePois ?? new List<MapPoiItem>();
                            int count = Math.Min(visibleList.Count, 40);
                            for (int p = 0; p < count; p++)
                            {
                                MapPoiItem poi = visibleList[p];
                                string line = poi.FormatDetailText().Replace("\r\n", "  |  ").Replace("\n", "  |  ");
                                g.DrawString("• " + line, fSmall, brTxt,
                                    new RectangleF(OuterPad + 18, mapY, ContentWidth - 36, 23), sf);
                                mapY += 25;
                            }
                            if (visibleList.Count > 40)
                                g.DrawString("… 其余 " + (visibleList.Count - 40) + " 处 POI 见交互式地图预览", fSmall, brSub,
                                    new RectangleF(OuterPad + 18, mapY, ContentWidth - 36, 22), sf);
                        }
                        y += sec.Height + 18;
                    }

                    g.DrawString("ONI-Trainer  ·  不装 Mod / 不改游戏文件  ·  本战报仅用于开局规划与资源评估",
                        fSmall, brSub, new RectangleF(OuterPad, totalHeight - 48, ContentWidth, 22),
                        new StringFormat { Alignment = StringAlignment.Center });
                    return bmp;
                }
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        public static void SavePng(Bitmap bitmap, string path)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("path is empty");
            string tmp = path + ".tmp";
            bitmap.Save(tmp, ImageFormat.Png);
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
        }

        static string FormatDlcLabel(string csv)
        {
            if (string.IsNullOrEmpty(csv) || string.Equals(csv, "VANILLA", StringComparison.OrdinalIgnoreCase))
                return "仅本体";
            string[] parts = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> names = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim().ToUpperInvariant();
                if (id == "EXPANSION1_ID") names.Add("眼冒金星");
                else if (id == "DLC2_ID") names.Add("寒霜");
                else if (id == "DLC3_ID") names.Add("仿生");
                else if (id == "DLC4_ID") names.Add("史前");
                else if (id == "DLC5_ID") names.Add("汪洋");
                else if (id.Length > 0) names.Add(id);
            }
            return names.Count > 0 ? string.Join(" + ", names.ToArray()) : "仅本体";
        }

        static string ResolveTraitNames(WorldGenCatalog cat, List<string> traitIds)
        {
            if (traitIds == null || traitIds.Count == 0) return "";
            List<string> names = new List<string>(traitIds.Count);
            for (int i = 0; i < traitIds.Count; i++)
            {
                string id = traitIds[i];
                WorldTraitDef def;
                if (cat != null && cat.TraitsById.TryGetValue(id ?? "", out def) && !string.IsNullOrEmpty(def.DisplayName))
                    names.Add(def.DisplayName);
                else
                    names.Add(id);
            }
            return string.Join("、", names.ToArray());
        }

        static string ResolvePlanetLabel(SeedReportData data, int placementIndex, string fallbackWorldId)
        {
            if (data != null && data.OrderedPlacements != null)
            {
                for (int i = 0; i < data.OrderedPlacements.Count; i++)
                {
                    WorldPlacementDef wp = data.OrderedPlacements[i];
                    if (wp.PlacementIndex == placementIndex && wp.World != null && !string.IsNullOrEmpty(wp.World.DisplayName))
                        return string.Format("[{0}] {1}", wp.GroupLabel(), wp.World.DisplayName);
                }
            }
            return string.IsNullOrEmpty(fallbackWorldId) ? ("行星 #" + placementIndex) : fallbackWorldId;
        }

        static string GradeConstraintText(byte minGrade)
        {
            if (minGrade == 1) return "  [仅 S 级]";
            if (minGrade == 2) return "  [A 级及以上]";
            if (minGrade == 3) return "  [B 级及以上]";
            return "";
        }

        static List<string> BuildFilterLines(SeedReportData data)
        {
            List<string> lines = new List<string>();
            SeedFilterPreset p = data.FilterPreset;
            if (p != null)
            {
                string clusterDisplay = data.Cluster != null && !string.IsNullOrEmpty(data.Cluster.DisplayName)
                    ? data.Cluster.DisplayName : p.ClusterPath;
                string styleDisplay = p.StyleKey == "SpacedOutVanillaStyle" ? "经典风格" : (p.StyleKey == "SpacedOutStyle" ? "眼冒金星风格" : p.StyleKey);
                string presetTitle = string.IsNullOrEmpty(p.Name) ? "当前筛选条件" : p.Name;
                lines.Add(string.Format("配置：{0}  |  星群：{1}（{2}）", presetTitle, clusterDisplay, styleDisplay));
                lines.Add("坐标：" + (data.Coordinate ?? "") +
                    "  |  故事：" + (string.IsNullOrEmpty(p.StoryCode) || p.StoryCode == "0" ? "默认" : p.StoryCode) +
                    "  |  混搭：" + (string.IsNullOrEmpty(p.MixingCode) || p.MixingCode == "0" ? "默认" : p.MixingCode));
                for (int i = 0; i < p.PlanetRules.Count; i++)
                {
                    PlanetTraitPreset r = p.PlanetRules[i];
                    string text = "特质要求 " + ResolvePlanetLabel(data, r.PlacementIndex, r.WorldId) + "：";
                    if (r.RequireNoTraits) text += "要求无特质";
                    else
                    {
                        if (r.RequiredTraitIds.Count > 0) text += "必选【" + ResolveTraitNames(data.Catalog, r.RequiredTraitIds) + "】";
                        if (r.ForbiddenTraitIds.Count > 0) text += "  排除【" + ResolveTraitNames(data.Catalog, r.ForbiddenTraitIds) + "】";
                    }
                    lines.Add(text);
                }
                for (int i = 0; i < p.PoiRules.Count; i++)
                {
                    PoiRulePreset r = p.PoiRules[i];
                    string line = string.Format(CultureInfo.InvariantCulture, "间歇泉/遗迹要求 {0}：{1} {2} {3}",
                        ResolvePlanetLabel(data, r.PlacementIndex, r.WorldId), r.DisplayName, r.CompareAtMost ? "≤" : "≥", r.MinCount);
                    if (r.MaxDist > 0) line += "  距起点≤" + r.MaxDist + "格";
                    if (r.MinYieldGps > 0.01f) line += string.Format(CultureInfo.InvariantCulture, "  均产≥{0:0.##}g/s", r.MinYieldGps);
                    line += GradeConstraintText(r.MinGrade);
                    lines.Add(line);
                }
            }
            else if (data.Record != null)
            {
                lines.Add("坐标：" + data.Record.Coordinate);
                if (!string.IsNullOrEmpty(data.Record.TraitSummary)) lines.Add("特质摘要：" + data.Record.TraitSummary);
                if (!string.IsNullOrEmpty(data.Record.PoiSummary)) lines.Add("POI 摘要：" + data.Record.PoiSummary);
                if (!string.IsNullOrEmpty(data.Record.Note)) lines.Add("备注：" + data.Record.Note);
            }
            else
            {
                lines.Add("坐标：" + (data.Coordinate ?? ""));
                lines.Add("直接打开指定坐标预览，未设置筛选规则。");
            }
            return lines;
        }
    }
}
