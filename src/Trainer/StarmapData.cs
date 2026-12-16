using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ONITrainer
{
    public sealed class StarmapWorld
    {
        public int Index;
        public int X;
        public int Y;
        public bool IsStart;
        public string WorldId;
        public string WorldName;
        public int DistanceFromStart
        {
            get { return StarmapData.HexDistance(X, Y, StartX, StartY); }
        }
        public string GroupLabel
        {
            get
            {
                if (IsStart) return "初始";
                return DistanceFromStart <= 5 ? "临近" : "遥远";
            }
        }

        internal int StartX;
        internal int StartY;
    }

    public sealed class StarmapPoi
    {
        public int Q;
        public int R;
        public string PrefabId;
        public string DisplayName;
        public string Category;
        public string ResourceHint;
        public int DistanceFromStart;
        public bool IsStrategicHighlight;
    }

    public sealed class StarmapData
    {
        public string ClusterPath;
        public int Seed;
        public string ActiveDlcCsv;
        public int NumRings;
        public int StartX;
        public int StartY;
        public List<StarmapWorld> Worlds = new List<StarmapWorld>();
        public List<StarmapPoi> Pois = new List<StarmapPoi>();

        public static StarmapData LoadFromFile(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("星图数据不存在", path);
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 6 || lines[0].Trim() != "ONIS1") throw new InvalidDataException("星图数据格式无效");
            StarmapData data = new StarmapData();
            int expectedWorlds = 0, expectedPoiCells = 0;
            int startX = 0, startY = 0;
            bool hasStart = false;
            HashSet<string> poiCells = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split('\t');
                if (p.Length < 2) continue;
                switch (p[0])
                {
                    case "CLUSTER": data.ClusterPath = p[1]; break;
                    case "SEED": int.TryParse(p[1], out data.Seed); break;
                    case "DLC": data.ActiveDlcCsv = p[1]; break;
                    case "RINGS": int.TryParse(p[1], out data.NumRings); break;
                    case "WORLDS": int.TryParse(p[1], out expectedWorlds); break;
                    case "WORLD":
                        if (p.Length < 7) break;
                        StarmapWorld w = new StarmapWorld
                        {
                            Index = int.Parse(p[1]),
                            X = int.Parse(p[2]),
                            Y = int.Parse(p[3]),
                            IsStart = p[4] == "1",
                            WorldId = p[5],
                            WorldName = p[6]
                        };
                        if (w.IsStart && !hasStart) { startX = w.X; startY = w.Y; hasStart = true; }
                        data.Worlds.Add(w);
                        break;
                    case "POICELLS": int.TryParse(p[1], out expectedPoiCells); break;
                    case "POI":
                        if (p.Length < 5) break;
                        StarmapPoi poi = new StarmapPoi
                        {
                            Q = int.Parse(p[1]),
                            R = int.Parse(p[2]),
                            PrefabId = p[3],
                            DisplayName = p[4]
                        };
                        ClassifyPoi(poi);
                        poiCells.Add(poi.Q + "," + poi.R);
                        data.Pois.Add(poi);
                        break;
                }
            }
            data.StartX = startX;
            data.StartY = startY;
            foreach (StarmapWorld w in data.Worlds)
            {
                w.StartX = startX;
                w.StartY = startY;
            }
            foreach (StarmapPoi poi in data.Pois)
                poi.DistanceFromStart = HexDistance(poi.Q, poi.R, startX, startY);
            if (data.Worlds.Count != expectedWorlds) throw new InvalidDataException("星图世界数量不匹配");
            if (poiCells.Count != expectedPoiCells) throw new InvalidDataException("星图 POI 格数量不匹配");
            if (!hasStart) throw new InvalidDataException("星图缺少初始星球");
            return data;
        }

        public static int HexDistance(int q1, int r1, int q2, int r2)
        {
            int dq = q1 - q2;
            int dr = r1 - r2;
            return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(dq + dr)) / 2;
        }

        static void ClassifyPoi(StarmapPoi poi)
        {
            string id = (poi.PrefabId ?? "").ToLowerInvariant();
            if (id.StartsWith("artifactspacepoi_"))
            {
                poi.Category = "遗迹";
                poi.ResourceHint = id.Contains("teapot") ? "罗素茶壶（稀有文物）" : "重力空间站 / 文物";
                poi.IsStrategicHighlight = true;
            }
            else if (id.Contains("temporal"))
            {
                poi.Category = "特殊";
                poi.ResourceHint = "时间裂口（主线终点）";
                poi.IsStrategicHighlight = true;
            }
            else if (id.Contains("gilded"))
            {
                poi.Category = "战略资源";
                poi.ResourceHint = "富勒烯 / 金 / 精炼碳";
                poi.IsStrategicHighlight = true;
            }
            else if (id.Contains("glimmering"))
            {
                poi.Category = "战略资源";
                poi.ResourceHint = "铌矿 / 钨矿";
                poi.IsStrategicHighlight = true;
            }
            else if (id.Contains("radioactive"))
            {
                poi.Category = "危险资源";
                poi.ResourceHint = id.Contains("gas") ? "铀矿 / 氯气 / 二氧化碳" : "铀矿 / 贫瘠铁";
            }
            else if (id.Contains("oxygen"))
            {
                poi.Category = "气体资源";
                poi.ResourceHint = "水 / 液氧 / 固态氧";
            }
            else if (id.Contains("helium"))
            {
                poi.Category = "气体资源";
                poi.ResourceHint = "液氢 / 液氦 / 固态水";
                poi.IsStrategicHighlight = true;
            }
            else if (id.Contains("chlorine"))
            {
                poi.Category = "气体资源";
                poi.ResourceHint = "液氯 / 漂白石 / 盐";
            }
            else if (id.Contains("gasgiant"))
            {
                poi.Category = "气体资源";
                poi.ResourceHint = "甲烷 / 天然气";
            }
            else if (id.Contains("interstellarocean") || id.Contains("aquatic") || id.Contains("dlc5aquatic"))
            {
                poi.Category = "液态资源";
                poi.ResourceHint = "纯水 / 盐水 / 冰";
            }
            else if (id.Contains("oil"))
            {
                poi.Category = "液态资源";
                poi.ResourceHint = "原油 / 原生石油";
            }
            else if (id.Contains("metal"))
            {
                poi.Category = "金属资源";
                poi.ResourceHint = "铁 / 铜 / 金矿";
            }
            else if (id.Contains("dlc2ceres"))
            {
                poi.Category = "固态资源";
                poi.ResourceHint = "木材 / 冰 / 汞矿 / 镍矿";
            }
            else if (id.Contains("dlc4prehistoric") || id.Contains("impactor"))
            {
                poi.Category = "金属资源";
                poi.ResourceHint = "镍矿 / 铱 / 花粉泥炭";
            }
            else if (id.Contains("satellite"))
            {
                poi.Category = "研究资源";
                poi.ResourceHint = "废金属 / 数据磁盘 / 玻璃";
            }
            else if (id.Contains("ice") || id.Contains("frozen"))
            {
                poi.Category = "固态资源";
                poi.ResourceHint = "冰 / 雪 / 菌泥 / 磷酸盐";
            }
            else if (id.Contains("sandy"))
            {
                poi.Category = "固态资源";
                poi.ResourceHint = "砂岩 / 藻类 / 泥土";
            }
            else if (id.Contains("rocky"))
            {
                poi.Category = "固态资源";
                poi.ResourceHint = "火成岩 / 沉积岩 / 深渊晶石";
            }
            else if (id.Contains("carbon"))
            {
                poi.Category = "碳资源";
                poi.ResourceHint = "煤炭 / 精炼碳 / 二氧化碳";
            }
            else if (id.Contains("oxidized"))
            {
                poi.Category = "氧化资源";
                poi.ResourceHint = "铁矿 / 菌泥 / 氧石";
            }
            else if (id.Contains("salty"))
            {
                poi.Category = "盐类资源";
                poi.ResourceHint = "盐 / 浓盐水 / 二氧化碳";
            }
            else if (id.Contains("foresty") || id.Contains("swampy"))
            {
                poi.Category = "生物资源";
                poi.ResourceHint = "木材 / 泥土 / 污染水";
            }
            else if (id.Contains("organic"))
            {
                poi.Category = "有机物";
                poi.ResourceHint = "藻类 / 菌泥 / 污染水";
            }
            else
            {
                poi.Category = "资源 POI";
                poi.ResourceHint = "太空采矿带";
            }
        }
    }
}
