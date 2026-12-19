using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    internal sealed class TechCategoryNode
    {
        public string Id = "";
        public string Name = "";
        public float X;
        public float Y;
        public float W = 180f;
        public float H = 200f;

        public string DisplayName()
        {
            return TechBilingualCatalog.CategoryName(Id, Name);
        }
    }

    internal sealed class TechNodeInfo
    {
        public string Id = "";
        public string Name = "";
        public string Category = "";
        public int Tier;
        public float X;
        public float Y;
        public float W = 172f;
        public float H = 86f;
        public bool Complete;
        public bool Active;
        public bool Target;
        public readonly List<string> RequiredIds = new List<string>();
        public readonly Dictionary<string, float> Costs = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, float> Progress = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> UnlockedItems = new List<string>();

        public string DisplayName()
        {
            return TechBilingualCatalog.TechName(Id, Name);
        }
    }

    internal sealed class TechGraphData
    {
        public string DlcMode = "exp1"; // "exp1" | "base"
        public string ActiveDlcs = "";
        public string ActiveTechId = "";
        public string TargetTechId = "";
        public bool IsLive;
        public readonly List<TechCategoryNode> Categories = new List<TechCategoryNode>();
        public readonly List<TechNodeInfo> Nodes = new List<TechNodeInfo>();
        public readonly Dictionary<string, TechNodeInfo> ById = new Dictionary<string, TechNodeInfo>(StringComparer.OrdinalIgnoreCase);

        public static TechGraphData Parse(string tsv, bool isLive)
        {
            TechGraphData g = new TechGraphData { IsLive = isLive };
            if (string.IsNullOrEmpty(tsv)) return g;
            string[] lines = tsv.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('\t');
                if (cols.Length == 0) continue;
                string tag = cols[0];
                if (tag == "META")
                {
                    for (int k = 1; k < cols.Length; k++)
                    {
                        int eq = cols[k].IndexOf('=');
                        if (eq <= 0) continue;
                        string mk = cols[k].Substring(0, eq).Trim();
                        string mv = cols[k].Substring(eq + 1).Trim();
                        if (string.Equals(mk, "dlc", StringComparison.OrdinalIgnoreCase)) g.DlcMode = string.Equals(mv, "base", StringComparison.OrdinalIgnoreCase) ? "base" : "exp1";
                        else if (string.Equals(mk, "dlcs", StringComparison.OrdinalIgnoreCase)) g.ActiveDlcs = mv;
                        else if (string.Equals(mk, "active", StringComparison.OrdinalIgnoreCase)) g.ActiveTechId = mv;
                        else if (string.Equals(mk, "target", StringComparison.OrdinalIgnoreCase)) g.TargetTechId = mv;
                    }
                }
                else if (tag == "CAT" && cols.Length >= 7)
                {
                    TechCategoryNode c = new TechCategoryNode
                    {
                        Id = cols[1],
                        Name = cols[2],
                        X = ParseF(cols[3], 0f),
                        Y = ParseF(cols[4], 0f),
                        W = ParseF(cols[5], 180f),
                        H = ParseF(cols[6], 200f)
                    };
                    g.Categories.Add(c);
                }
                else if (tag == "TECH" && cols.Length >= 15)
                {
                    TechNodeInfo n = new TechNodeInfo
                    {
                        Id = cols[1],
                        Name = cols[2],
                        Category = cols[3],
                        Tier = ParseI(cols[4], 0),
                        X = ParseF(cols[5], 0f),
                        Y = ParseF(cols[6], 0f),
                        W = ParseF(cols[7], 172f),
                        H = ParseF(cols[8], 86f),
                        Complete = cols[9] == "1",
                        Active = cols[10] == "1",
                        Target = cols[11] == "1"
                    };
                    if (!string.IsNullOrEmpty(cols[12]))
                    {
                        string[] reqs = cols[12].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int r = 0; r < reqs.Length; r++)
                        {
                            string rid = reqs[r].Trim();
                            if (rid.Length > 0) n.RequiredIds.Add(rid);
                        }
                    }
                    ParseKvMap(cols[13], n.Costs);
                    ParseKvMap(cols[14], n.Progress);
                    if (cols.Length >= 16 && !string.IsNullOrEmpty(cols[15]))
                    {
                        string[] items = cols[15].Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int u = 0; u < items.Length; u++)
                        {
                            string item = items[u].Trim();
                            if (item.Length > 0) n.UnlockedItems.Add(item);
                        }
                    }
                    if (!string.IsNullOrEmpty(n.Id) && !g.ById.ContainsKey(n.Id))
                    {
                        g.Nodes.Add(n);
                        g.ById[n.Id] = n;
                    }
                }
            }
            return g;
        }

        static void ParseKvMap(string csv, Dictionary<string, float> target)
        {
            if (string.IsNullOrEmpty(csv)) return;
            string[] parts = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = parts[i].Substring(0, colon).Trim();
                float v = ParseF(parts[i].Substring(colon + 1).Trim(), 0f);
                if (k.Length > 0) target[k] = v;
            }
        }

        static float ParseF(string s, float defVal)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }

        static int ParseI(string s, int defVal)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }
    }

    internal sealed class ResearchPlan
    {
        public string Name = "";
        public string DlcScope = "exp1"; // "auto" | "exp1" | "base"
        public readonly List<string> TechIds = new List<string>();

        public ResearchPlan Clone()
        {
            ResearchPlan c = new ResearchPlan { Name = Name, DlcScope = DlcScope };
            c.TechIds.AddRange(TechIds);
            return c;
        }
    }

    internal static class ResearchPlanStore
    {
        static readonly object _lock = new object();
        static bool _loaded;
        static readonly List<ResearchPlan> _plans = new List<ResearchPlan>();
        static string _defaultPlanName = "";
        static string _activePlanName = "";

        public static event Action Changed;

        static string PlansPath
        {
            get { return Path.Combine(TrainerSettings.AppDataDir, "research_plans.ini"); }
        }

        static string CachePath(string dlcMode)
        {
            string tag = string.Equals(dlcMode, "base", StringComparison.OrdinalIgnoreCase) ? "base" : "exp1";
            return Path.Combine(TrainerSettings.AppDataDir, "techgraph_" + tag + ".tsv");
        }

        static void EnsureLoaded()
        {
            if (_loaded) return;
            lock (_lock)
            {
                if (_loaded) return;
                _loaded = true;
                LoadLocked();
            }
        }

        static void LoadLocked()
        {
            _plans.Clear();
            _defaultPlanName = "";
            _activePlanName = "";

            string path = PlansPath;
            string loadPath = path;
            if (!File.Exists(loadPath) || new FileInfo(loadPath).Length == 0)
            {
                if (File.Exists(path + ".bak") && new FileInfo(path + ".bak").Length > 0) loadPath = path + ".bak";
                else if (File.Exists(path + ".tmp") && new FileInfo(path + ".tmp").Length > 0) loadPath = path + ".tmp";
            }

            if (File.Exists(loadPath))
            {
                try
                {
                    string[] lines = File.ReadAllLines(loadPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = (lines[i] ?? "").Trim();
                        if (ln.Length == 0 || ln[0] == '#') continue;
                        int eq = ln.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = ln.Substring(0, eq).Trim();
                        string v = ln.Substring(eq + 1).Trim();
                        if (string.Equals(k, "DefaultPlanName", StringComparison.OrdinalIgnoreCase))
                            _defaultPlanName = FromB64(v);
                        else if (string.Equals(k, "ActivePlanName", StringComparison.OrdinalIgnoreCase))
                            _activePlanName = FromB64(v);
                        else if (k.StartsWith("Plan", StringComparison.OrdinalIgnoreCase) && !string.Equals(k, "PlanCount", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] cols = v.Split('|');
                            if (cols.Length < 3) continue;
                            string name = FromB64(cols[0]).Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            ResearchPlan p = new ResearchPlan
                            {
                                Name = name,
                                DlcScope = string.IsNullOrEmpty(cols[1]) ? "auto" : cols[1].Trim().ToLowerInvariant()
                            };
                            string[] ids = cols[2].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int r = 0; r < ids.Length; r++)
                            {
                                string tid = ids[r].Trim();
                                if (tid.Length > 0 && !ContainsIgnoreCase(p.TechIds, tid))
                                    p.TechIds.Add(tid);
                            }
                            _plans.Add(p);
                        }
                    }
                }
                catch { }
            }

            if (_plans.Count == 0)
            {
                SeedBuiltInPlansLocked();
                // Migrate legacy single CSV queue if present
                try
                {
                    IList<string> legacy = FeatureSettings.GetResearchQueue();
                    if (legacy != null && legacy.Count > 0)
                    {
                        ResearchPlan mp = new ResearchPlan { Name = "旧队列迁移", DlcScope = "auto" };
                        for (int i = 0; i < legacy.Count; i++)
                        {
                            string tid = (legacy[i] ?? "").Trim();
                            if (tid.Length > 0 && !ContainsIgnoreCase(mp.TechIds, tid))
                                mp.TechIds.Add(tid);
                        }
                        if (mp.TechIds.Count > 0)
                        {
                            _plans.Add(mp);
                            _defaultPlanName = mp.Name;
                            _activePlanName = mp.Name;
                        }
                    }
                }
                catch { }
                SaveLocked();
            }

            if (string.IsNullOrEmpty(_defaultPlanName) || FindPlanLocked(_defaultPlanName) == null)
                _defaultPlanName = _plans[0].Name;
            if (string.IsNullOrEmpty(_activePlanName) || FindPlanLocked(_activePlanName) == null)
                _activePlanName = _defaultPlanName;
        }

        static void SeedBuiltInPlansLocked()
        {
            ResearchPlan exp1 = new ResearchPlan { Name = "眼冒金星 · 推荐开局", DlcScope = "exp1" };
            exp1.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "LogicControl", "SolidTransport", "Smelting", "NuclearResearch"
            });
            _plans.Add(exp1);

            ResearchPlan basePlan = new ResearchPlan { Name = "本体 · 经典开局", DlcScope = "base" };
            basePlan.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "LogicControl", "SolidTransport", "Smelting"
            });
            _plans.Add(basePlan);

            _defaultPlanName = exp1.Name;
            _activePlanName = exp1.Name;
        }

        static ResearchPlan FindPlanLocked(string name)
        {
            for (int i = 0; i < _plans.Count; i++)
                if (string.Equals(_plans[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return _plans[i];
            return null;
        }

        static bool ContainsIgnoreCase(List<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static List<ResearchPlan> GetPlans()
        {
            EnsureLoaded();
            lock (_lock)
            {
                List<ResearchPlan> copy = new List<ResearchPlan>(_plans.Count);
                for (int i = 0; i < _plans.Count; i++) copy.Add(_plans[i].Clone());
                return copy;
            }
        }

        public static string DefaultPlanName
        {
            get { EnsureLoaded(); lock (_lock) { return _defaultPlanName; } }
        }

        public static string ActivePlanName
        {
            get { EnsureLoaded(); lock (_lock) { return _activePlanName; } }
        }

        public static ResearchPlan GetDefaultPlan()
        {
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan p = FindPlanLocked(_defaultPlanName);
                return p != null ? p.Clone() : (_plans.Count > 0 ? _plans[0].Clone() : null);
            }
        }

        public static ResearchPlan GetActivePlan()
        {
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan p = FindPlanLocked(_activePlanName);
                return p != null ? p.Clone() : GetDefaultPlan();
            }
        }

        public static void SetActivePlan(string name)
        {
            EnsureLoaded();
            bool changed = false;
            lock (_lock)
            {
                ResearchPlan p = FindPlanLocked(name);
                if (p != null && !string.Equals(_activePlanName, p.Name, StringComparison.OrdinalIgnoreCase))
                {
                    _activePlanName = p.Name;
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
        }

        public static void SetDefaultPlan(string name)
        {
            EnsureLoaded();
            bool changed = false;
            lock (_lock)
            {
                ResearchPlan p = FindPlanLocked(name);
                if (p != null && !string.Equals(_defaultPlanName, p.Name, StringComparison.OrdinalIgnoreCase))
                {
                    _defaultPlanName = p.Name;
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
        }

        public static void SavePlan(ResearchPlan plan)
        {
            if (plan == null || string.IsNullOrEmpty(plan.Name)) return;
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan existing = FindPlanLocked(plan.Name);
                if (existing != null)
                {
                    existing.DlcScope = string.IsNullOrEmpty(plan.DlcScope) ? "auto" : plan.DlcScope;
                    existing.TechIds.Clear();
                    existing.TechIds.AddRange(plan.TechIds);
                }
                else
                {
                    _plans.Add(plan.Clone());
                }
                _activePlanName = plan.Name;
                if (string.IsNullOrEmpty(_defaultPlanName)) _defaultPlanName = plan.Name;
                SaveLocked();
            }
            RaiseChanged();
        }

        public static bool RenamePlan(string oldName, string newName)
        {
            string cleanNew = (newName ?? "").Trim();
            if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(cleanNew)) return false;
            EnsureLoaded();
            lock (_lock)
            {
                if (!string.Equals(oldName, cleanNew, StringComparison.OrdinalIgnoreCase) && FindPlanLocked(cleanNew) != null)
                    return false;
                ResearchPlan p = FindPlanLocked(oldName);
                if (p == null) return false;
                p.Name = cleanNew;
                if (string.Equals(_defaultPlanName, oldName, StringComparison.OrdinalIgnoreCase)) _defaultPlanName = cleanNew;
                if (string.Equals(_activePlanName, oldName, StringComparison.OrdinalIgnoreCase)) _activePlanName = cleanNew;
                SaveLocked();
            }
            RaiseChanged();
            return true;
        }

        public static bool DeletePlan(string name)
        {
            EnsureLoaded();
            lock (_lock)
            {
                if (_plans.Count <= 1) return false;
                int idx = -1;
                for (int i = 0; i < _plans.Count; i++)
                    if (string.Equals(_plans[i].Name, name, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                if (idx < 0) return false;
                _plans.RemoveAt(idx);
                if (string.Equals(_defaultPlanName, name, StringComparison.OrdinalIgnoreCase)) _defaultPlanName = _plans[0].Name;
                if (string.Equals(_activePlanName, name, StringComparison.OrdinalIgnoreCase)) _activePlanName = _defaultPlanName;
                SaveLocked();
            }
            RaiseChanged();
            return true;
        }

        public static void SaveGraphCache(string dlcMode, string tsv)
        {
            if (string.IsNullOrEmpty(tsv)) return;
            try
            {
                string path = CachePath(dlcMode);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, tsv, new UTF8Encoding(false));
            }
            catch { }
        }

        public static TechGraphData LoadCachedOrFallbackGraph(string dlcMode)
        {
            string mode = string.Equals(dlcMode, "base", StringComparison.OrdinalIgnoreCase) ? "base" : "exp1";
            try
            {
                string path = CachePath(mode);
                if (File.Exists(path))
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    TechGraphData parsed = TechGraphData.Parse(raw, false);
                    if (parsed.Nodes.Count > 5) return parsed;
                }
            }
            catch { }
            return TechBilingualCatalog.BuildFallbackGraph(mode);
        }

        public static void AddTechWithPrereqs(TechGraphData graph, List<string> planList, string techId)
        {
            if (planList == null || string.IsNullOrEmpty(techId)) return;
            if (ContainsIgnoreCase(planList, techId)) return;
            HashSet<string> visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            InsertWithPrereqsDfs(graph, planList, techId, visiting);
        }

        static void InsertWithPrereqsDfs(TechGraphData graph, List<string> planList, string techId, HashSet<string> visiting)
        {
            if (ContainsIgnoreCase(planList, techId) || visiting.Contains(techId)) return;
            visiting.Add(techId);
            if (graph != null)
            {
                TechNodeInfo node;
                if (graph.ById.TryGetValue(techId, out node) && node != null)
                {
                    for (int i = 0; i < node.RequiredIds.Count; i++)
                    {
                        string req = node.RequiredIds[i];
                        TechNodeInfo rn;
                        if (graph.ById.TryGetValue(req, out rn) && rn != null && rn.Complete) continue;
                        InsertWithPrereqsDfs(graph, planList, req, visiting);
                    }
                }
            }
            if (!ContainsIgnoreCase(planList, techId))
                planList.Add(techId);
        }

        public static int RemoveTechWithDependents(TechGraphData graph, List<string> planList, string techId)
        {
            if (planList == null || string.IsNullOrEmpty(techId)) return 0;
            HashSet<string> toRemove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            toRemove.Add(techId);
            if (graph != null)
            {
                bool added = true;
                while (added)
                {
                    added = false;
                    for (int i = 0; i < planList.Count; i++)
                    {
                        string pid = planList[i];
                        if (toRemove.Contains(pid)) continue;
                        TechNodeInfo node;
                        if (!graph.ById.TryGetValue(pid, out node) || node == null) continue;
                        for (int r = 0; r < node.RequiredIds.Count; r++)
                        {
                            if (toRemove.Contains(node.RequiredIds[r]))
                            {
                                toRemove.Add(pid);
                                added = true;
                                break;
                            }
                        }
                    }
                }
            }
            int removed = 0;
            for (int i = planList.Count - 1; i >= 0; i--)
            {
                if (toRemove.Contains(planList[i]))
                {
                    planList.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        static void SaveLocked()
        {
            try
            {
                string path = PlansPath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# ONI-Trainer research plans");
                sb.AppendLine("DefaultPlanName=" + ToB64(_defaultPlanName));
                sb.AppendLine("ActivePlanName=" + ToB64(_activePlanName));
                sb.AppendLine("PlanCount=" + _plans.Count.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i < _plans.Count; i++)
                {
                    ResearchPlan p = _plans[i];
                    sb.AppendLine("Plan" + i.ToString(CultureInfo.InvariantCulture) + "=" +
                        ToB64(p.Name) + "|" + (p.DlcScope ?? "auto") + "|" + string.Join(",", p.TechIds.ToArray()));
                }
                byte[] data = new UTF8Encoding(false).GetBytes(sb.ToString());
                string tmp = path + ".tmp";
                string bak = path + ".bak";
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, bak, true); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
                try { if (File.Exists(bak)) File.Delete(bak); } catch { }
            }
            catch { }
        }

        static string ToB64(string text) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? "")); }
        static string FromB64(string b64)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String((b64 ?? "").Trim())); }
            catch { return ""; }
        }

        static void RaiseChanged()
        {
            Action cb = Changed;
            if (cb != null)
            {
                try { cb(); } catch { }
            }
        }
    }

    internal static class TechBilingualCatalog
    {
        static readonly Dictionary<string, string[]> CatNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string[]> TechNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        static TechBilingualCatalog()
        {
            C("_Food", "食物", "Food");
            C("Food", "食物", "Food");
            C("_Power", "电力", "Power");
            C("Power", "电力", "Power");
            C("_SolidMaterial", "固体材料", "Solid Material");
            C("_Solids", "固体材料", "Solid Material");
            C("Solids", "固体材料", "Solid Material");
            C("SolidMaterial", "固体材料", "Solid Material");
            C("_ColonyDevelopment", "殖民地发展", "Colony Development");
            C("ColonyDevelopment", "殖民地发展", "Colony Development");
            C("_Radiation", "辐射", "Radiation");
            C("Radiation", "辐射", "Radiation");
            C("_Medicine", "医疗", "Medicine");
            C("Medicine", "医疗", "Medicine");
            C("_Liquids", "液体", "Liquids");
            C("Liquids", "液体", "Liquids");
            C("_Gases", "气体", "Gases");
            C("Gases", "气体", "Gases");
            C("_Exosuits", "太空服", "Exosuits");
            C("Exosuits", "太空服", "Exosuits");
            C("_Decor", "装饰", "Decor");
            C("Decor", "装饰", "Decor");
            C("_Rocketry", "火箭", "Rocketry");
            C("Rocketry", "火箭", "Rocketry");
            C("_Computers", "计算机", "Computers");
            C("Computers", "计算机", "Computers");

            // Food
            T("FarmingTech", "基础耕种", "Basic Farming");
            T("FineDining", "食物制备", "Meal Preparation");
            T("FoodRepurposing", "食物再利用", "Food Repurposing");
            T("FinerDining", "美食制备", "Gourmet Meal Prep");
            T("Agriculture", "农业", "Agriculture");
            T("Ranching", "养殖", "Ranching");
            T("AnimalControl", "动物控制", "Animal Control");
            T("AnimalComfort", "生物舒适", "Critter Comfort");
            T("DairyOperation", "成乳供应", "Brackene Flow");
            T("Bioengineering", "生物工程", "Bioengineering");

            // Power
            T("PowerRegulation", "电力调节", "Power Regulation");
            T("Combustion", "内燃机", "Internal Combustion");
            T("ImprovedCombustion", "化石燃料", "Fossil Fuels");
            T("AdvancedPowerRegulation", "高级电力调节", "Advanced Power Reg");
            T("PrettyGoodConductors", "低阻导体", "Low-Resistance Conductors");
            T("Acoustics", "扩音器", "Sound Amplifiers");
            T("Plastics", "塑料制造", "Plastic Utilities");
            T("ValveMiniaturization", "泵小型化", "Valve Miniaturization");
            T("SpacePower", "太空电力", "Space Power");
            T("RenewableEnergy", "可再生能源", "Renewable Energy");
            T("HydrocarbonPropulsion", "烃类燃料推进", "Hydrocarbon Propulsion");
            T("BetterHydroCarbonPropulsion", "改良烃类推进", "Improved Hydrocarbon");
            T("CryoFuelPropulsion", "低温燃料推进", "Cryo Fuel Propulsion");

            // Solid Material / Refinement / Robotics / Research / Radiation
            T("SmartStorage", "智能存储", "Smart Storage");
            T("SolidTransport", "固体运输", "Solid Transport");
            T("SolidManagement", "固体控制", "Solid Control");
            T("SolidSpace", "固体管理", "Solid Management");
            T("HighVelocityTransport", "高速运输", "High Velocity Transport");
            T("HighVelocityDestruction", "高速破坏", "High Velocity Destruction");
            T("BasicRefinement", "基础精炼", "Brute-Force Refinement");
            T("RefinedObjects", "精致翻修", "Refined Renovations");
            T("Smelting", "熔炼", "Smelting");
            T("HighTempForging", "超热锻造", "Superheated Forging");
            T("HighPressureForging", "加压锻造", "Pressurized Forging");
            T("ArtificialFriends", "人工伙伴", "Artificial Friends");
            T("RoboticTools", "机器人工具", "Robotic Tools");
            T("Jobs", "就业", "Employment");
            T("AdvancedResearch", "高级研究", "Advanced Research");
            T("SpaceProgram", "太空计划", "Space Program");
            T("CrashPlan", "撞击计划", "Crash Plan");
            T("DurableLifeSupport", "持久生命维持", "Durable Life Support");
            T("DataScience", "材料科学研究", "Materials Science");
            T("DataScienceBaseGame", "数据研究", "Data Science");
            T("NotificationSystems", "通知系统", "Notification Systems");
            T("SkyDetectors", "天体探测", "Celestial Detection");
            T("Missiles", "导弹", "Missiles");
            T("NuclearResearch", "辐射研究", "Radiation Research");
            T("AdvancedNuclearResearch", "进阶材料研究", "Advanced Nuclear");
            T("NuclearStorage", "辐射粒子控制", "Radbolt Control");
            T("NuclearRefinement", "辐射精炼", "Radiation Refinement");
            T("NuclearPropulsion", "辐射粒子推进", "Radbolt Propulsion");
            T("RadiationProtection", "辐射防护", "Radiation Protection");
            T("Suits", "危险防护", "Hazard Protection");
            T("TravelTubes", "运载管道", "Transit Tubes");
            T("Jetpacks", "喷气飞行", "Jetpacks");

            // Medicine
            T("MedicineI", "药理学", "Pharmacology");
            T("MedicineII", "医学装备", "Medical Equipment");
            T("MedicineIII", "病原体诊断", "Pathogen Diagnostics");
            T("MedicineIV", "靶向药物", "Micro-Targeted Medicine");

            // Liquids
            T("LiquidPiping", "液体管道", "Plumbing");
            T("ImprovedLiquidPiping", "改良液体管道", "Improved Plumbing");
            T("PrecisionPlumbing", "高级管道", "Advanced Caffeination");
            T("SanitationSciences", "卫生科学", "Sanitation");
            T("FlowRedirection", "液体分布", "Flow Redirection");
            T("LiquidDistribution", "液体分配", "Liquid Distribution");
            T("AdvancedSanitation", "高级卫生", "Advanced Sanitation");
            T("LiquidFiltering", "液体过滤", "Liquid Filtering");
            T("AdvancedFiltration", "净化", "Filtration");
            T("Distillation", "蒸馏", "Distillation");
            T("AdvancedDistillation", "基于液体的精炼", "Liquid-Based Refinement");
            T("LiquidTemperature", "液体温度", "Liquid Tuning");
            T("Catalytics", "催化", "Catalytics");

            // Gases
            T("GasPiping", "气体管道", "Ventilation");
            T("ImprovedGasPiping", "改良气体管道", "Improved Ventilation");
            T("PressureManagement", "气压管理", "Pressure Management");
            T("DirectedAirStreams", "气流引导", "Airflow");
            T("ImprovedOxygen", "空气系统", "Air Systems");
            T("SpaceGas", "太空气体", "Space Gas");
            T("TemperatureModulation", "温度调节", "Temperature Modulation");
            T("HVAC", "空调系统", "HVAC");
            T("PortableGasses", "便携气体", "Portable Gases");
            T("GasDistribution", "气体分配", "Gas Distribution");

            // Decor
            T("InteriorDecor", "内部装饰", "Interior Decor");
            T("Artistry", "艺术表达", "Artistic Expression");
            T("Clothing", "纺织品", "Textiles");
            T("FineArt", "美术", "Fine Art");
            T("EnvironmentalAppreciation", "环境欣赏", "Environmental Appreciation");
            T("Luxury", "家用奢侈品", "Home Luxuries");
            T("RefractiveDecor", "折射装饰", "Refractive Decor");
            T("GlassFurnishings", "玻璃装饰", "Glass Furnishings");
            T("Screens", "屏幕", "Screens");
            T("RenaissanceArt", "文艺复兴艺术", "Renaissance Art");
            T("Monuments", "纪念碑", "Monuments");

            // Automation
            T("LogicControl", "智能家居", "Smart Home");
            T("GenericSensors", "通用传感器", "Generic Sensors");
            T("LogicCircuits", "逻辑电路", "Logic Circuits");
            T("ParallelAutomation", "并行自动化", "Parallel Automation");
            T("DupeTrafficControl", "复制人交通控制", "Dupe Traffic Control");
            T("Multiplexing", "多路复用", "Multiplexing");
            T("AdvancedScanners", "高级扫描仪", "Advanced Scanners");

            // Base game rocketry
            T("BasicRocketry", "基础火箭", "Basic Rocketry");
            T("CargoI", "货舱 I", "Solid Fuel Combustion");
            T("CargoII", "货舱 II", "Cargo Bays");
            T("CargoIII", "货舱 III", "Unique Cargo");
            T("EnginesI", "发动机 I", "Solid Fuel Engines");
            T("EnginesII", "发动机 II", "Petroleum Engines");
            T("EnginesIII", "发动机 III", "Hydrogen Engines");
            T("ResearchArchives", "研究档案", "Research Archives");
        }

        static void C(string id, string zh, string en) { CatNames[id] = new string[] { zh, en }; }
        static void T(string id, string zh, string en) { TechNames[id] = new string[] { zh, en }; }

        public static string CategoryName(string id, string liveFallback)
        {
            string[] pair;
            if (!string.IsNullOrEmpty(id) && CatNames.TryGetValue(id, out pair))
                return TrainerL10n.IsEnglish ? pair[1] : pair[0];
            if (!string.IsNullOrEmpty(liveFallback)) return liveFallback;
            return id ?? "";
        }

        public static string TechName(string id, string liveFallback)
        {
            string[] pair;
            if (!string.IsNullOrEmpty(id) && TechNames.TryGetValue(id, out pair))
                return TrainerL10n.IsEnglish ? pair[1] : pair[0];
            if (!string.IsNullOrEmpty(liveFallback)) return liveFallback;
            return id ?? "";
        }

        // Complete offline fallback graph matching ONI's top-to-bottom layout (Food -> Power -> Solids -> Gases -> Liquids -> Automation -> Decor -> Medicine -> Rocketry)
        public static TechGraphData BuildFallbackGraph(string dlcMode)
        {
            bool exp1 = !string.Equals(dlcMode, "base", StringComparison.OrdinalIgnoreCase);
            TechGraphData g = new TechGraphData
            {
                DlcMode = exp1 ? "exp1" : "base",
                ActiveDlcs = exp1 ? "EXPANSION1_ID" : "",
                IsLive = false
            };

            const float cw = 172f, ch = 84f;
            float col0 = 160f, colDx = 216f;

            // Band 0: Food (y=20..220)
            AddCat(g, "_Food", 0f, 10f, 1300f, 210f);
            AddNode(g, "FarmingTech", "_Food", 0, col0 + colDx * 0, 58f, cw, ch, "", "basic:15", "藻类箱|种植箱|口粮箱|堆肥堆");
            AddNode(g, "FineDining", "_Food", 1, col0 + colDx * 1, 58f, cw, ch, "FarmingTech", "basic:20", "电动烤炉|敲蛋桌|小餐桌|土培砖");
            AddNode(g, "Agriculture", "_Food", 2, col0 + colDx * 2, 16f, cw, ch, "FineDining", "basic:30,research:20", "农业站|肥料合成器|冰箱|液培砖");
            AddNode(g, "Ranching", "_Food", 2, col0 + colDx * 2, 114f, cw, ch, "FineDining", "basic:30,research:20", "梳理站|修剪站|小动物喂食器|喂鱼器");
            AddNode(g, "FoodRepurposing", "_Food", 3, col0 + colDx * 3, 16f, cw, ch, "Agriculture", "basic:35,research:30", "榨汁机|香料研磨器|压榨机");
            AddNode(g, "AnimalControl", "_Food", 3, col0 + colDx * 3, 114f, cw, ch, "Ranching", "basic:35,research:30", "动物诱捕器|孵化器|水生捕兽夹");
            AddNode(g, "FinerDining", "_Food", 4, col0 + colDx * 4, 16f, cw, ch, "FoodRepurposing", "basic:40,research:50,orbital:20", "燃气灶|食品脱水机|油炸锅");
            AddNode(g, "AnimalComfort", "_Food", 4, col0 + colDx * 4, 114f, cw, ch, "AnimalControl", "basic:40,research:50,orbital:20", "小动物公寓|水生公寓");
            if (exp1)
                AddNode(g, "Bioengineering", "_Food", 4, col0 + colDx * 5, 16f, cw, ch, "FinerDining", "basic:40,research:50,orbital:20", "植物分析站|基因变异");
            AddNode(g, "DairyOperation", "_Food", 5, col0 + colDx * 5, 114f, cw, ch, "AnimalComfort", "basic:50,research:70,orbital:40,nuclear:30", "咸乳分离机|挤奶站");

            // Band 1: Power (y=240..540)
            AddCat(g, "_Power", 0f, 232f, 1300f, 300f);
            AddNode(g, "PowerRegulation", "_Power", 0, col0 + colDx * 0, 340f, cw, ch, "", "basic:15", "大电池|电线桥");
            AddNode(g, "Combustion", "_Power", 1, col0 + colDx * 1, 340f, cw, ch, "PowerRegulation", "basic:20", "煤炭发电机|木材发电机");
            AddNode(g, "ImprovedCombustion", "_Power", 2, col0 + colDx * 2, 246f, cw, ch, "Combustion", "basic:30,research:20", "天然气发电机|石油精炼器");
            AddNode(g, "Acoustics", "_Power", 2, col0 + colDx * 2, 342f, cw, ch, "Combustion", "basic:30,research:20", "智能电池|发电控制站|唱机");
            AddNode(g, "AdvancedPowerRegulation", "_Power", 2, col0 + colDx * 2, 438f, cw, ch, "Combustion", "basic:30,research:20", "高负荷电线|氢气发电机|小变压器");
            AddNode(g, "Plastics", "_Power", 3, col0 + colDx * 3, 246f, cw, ch, "ImprovedCombustion", "basic:35,research:30", "聚合物压塑机|油井");
            AddNode(g, "PrettyGoodConductors", "_Power", 3, col0 + colDx * 3, 438f, cw, ch, "AdvancedPowerRegulation", "basic:35,research:30", "导线|高负荷导线|大变压器");
            AddNode(g, "ValveMiniaturization", "_Power", 4, col0 + colDx * 4, 246f, cw, ch, "Plastics", "basic:40,research:50,orbital:20", "微型液体泵|微型气体泵|迷你冰箱");
            AddNode(g, "SpacePower", "_Power", 4, col0 + colDx * 4, 342f, cw, ch, "Acoustics", "basic:40,research:50,orbital:20", "电池模块|太阳能板模块");
            AddNode(g, "RenewableEnergy", "_Power", 4, col0 + colDx * 4, 438f, cw, ch, "PrettyGoodConductors", "basic:40,research:50,orbital:20", "蒸汽涡轮机|太阳能板|桑拿房");
            if (exp1)
            {
                AddNode(g, "HydrocarbonPropulsion", "_Power", 5, col0 + colDx * 5, 290f, cw, ch, "ValveMiniaturization", "basic:50,research:70,orbital:40,nuclear:30", "小型石油引擎|任务控制台");
                AddNode(g, "BetterHydroCarbonPropulsion", "_Power", 5, col0 + colDx * 5, 392f, cw, ch, "RenewableEnergy", "basic:50,research:70,orbital:40,nuclear:30", "石油引擎|生物柴油引擎");
            }

            // Band 2: Solid Material & Refinement (y=556..860)
            AddCat(g, "_SolidMaterial", 0f, 546f, 1300f, 300f);
            AddNode(g, "BasicRefinement", "_SolidMaterial", 0, col0 + colDx * 0, 654f, cw, ch, "", "basic:15", "碎石机|窑炉");
            AddNode(g, "SmartStorage", "_SolidMaterial", 1, col0 + colDx * 1, 560f, cw, ch, "BasicRefinement", "basic:30,research:20", "自动清扫器|智能存储箱|分配器");
            AddNode(g, "RefinedObjects", "_SolidMaterial", 1, col0 + colDx * 1, 656f, cw, ch, "BasicRefinement", "basic:30,research:20", "滑杆|导热板");
            AddNode(g, "ArtificialFriends", "_SolidMaterial", 1, col0 + colDx * 1, 752f, cw, ch, "BasicRefinement", "basic:30,research:20", "扫扫基站|侦察模块");
            AddNode(g, "SolidTransport", "_SolidMaterial", 2, col0 + colDx * 2, 560f, cw, ch, "SmartStorage", "basic:35,research:30", "装载器|运输轨道|卸载器");
            AddNode(g, "Smelting", "_SolidMaterial", 2, col0 + colDx * 2, 656f, cw, ch, "RefinedObjects", "basic:35,research:30", "金属精炼器|金属砖");
            AddNode(g, "RoboticTools", "_SolidMaterial", 2, col0 + colDx * 2, 752f, cw, ch, "ArtificialFriends", "basic:35,research:30", "自动采矿机|货舱开启器");
            AddNode(g, "SolidManagement", "_SolidMaterial", 3, col0 + colDx * 3, 560f, cw, ch, "SolidTransport", "basic:40,research:50,orbital:20", "固体筛选器|固体计量阀");
            AddNode(g, "HighTempForging", "_SolidMaterial", 3, col0 + colDx * 3, 656f, cw, ch, "Smelting", "basic:40,research:50,orbital:20", "玻璃熔炉|地堡砖|地堡门|泉眼调谐仪");
            AddNode(g, "SolidSpace", "_SolidMaterial", 4, col0 + colDx * 4, 560f, cw, ch, "SolidManagement", "basic:50,research:70,orbital:40,nuclear:30", "轨道传感器|轨道截断阀");
            AddNode(g, "HighPressureForging", "_SolidMaterial", 4, col0 + colDx * 4, 656f, cw, ch, "HighTempForging", "basic:50,research:70,orbital:40,nuclear:30", "钻石压机");
            if (exp1)
                AddNode(g, "HighVelocityTransport", "_SolidMaterial", 5, col0 + colDx * 5, 560f, cw, ch, "SolidSpace", "basic:70,research:100,orbital:370,nuclear:250", "星际发射器|着陆信标");

            // Band 3: Research & Radiation (y=860..1080)
            AddCat(g, "_Radiation", 0f, 860f, 1300f, 210f);
            AddNode(g, "Jobs", "_Radiation", 0, col0 + colDx * 0, 916f, cw, ch, "", "basic:15", "饮水机|工艺台");
            AddNode(g, "AdvancedResearch", "_Radiation", 1, col0 + colDx * 1, 916f, cw, ch, "Jobs", "basic:20", "超级计算机|技能洗点器|望远镜");
            if (exp1)
            {
                AddNode(g, "SpaceProgram", "_Radiation", 2, col0 + colDx * 2, 872f, cw, ch, "AdvancedResearch", "basic:30,research:20", "火箭平台|单人指挥舱");
                AddNode(g, "NuclearResearch", "_Radiation", 2, col0 + colDx * 2, 968f, cw, ch, "AdvancedResearch", "basic:30,research:20", "辐射研究站|人力辐射发生器");
                AddNode(g, "CrashPlan", "_Radiation", 3, col0 + colDx * 3, 872f, cw, ch, "SpaceProgram", "basic:35,research:30", "先锋模块|轨道研究站");
                AddNode(g, "AdvancedNuclearResearch", "_Radiation", 3, col0 + colDx * 3, 968f, cw, ch, "NuclearResearch", "basic:35,research:30", "辐射粒子发生器|转向器");
                AddNode(g, "DurableLifeSupport", "_Radiation", 4, col0 + colDx * 4, 872f, cw, ch, "CrashPlan", "basic:40,research:50,orbital:20", "太空港生活舱|文物分析站");
                AddNode(g, "NuclearStorage", "_Radiation", 4, col0 + colDx * 4, 968f, cw, ch, "AdvancedNuclearResearch", "basic:40,research:50,orbital:20", "辐射粒子蓄电池");
                AddNode(g, "NuclearRefinement", "_Radiation", 5, col0 + colDx * 5, 968f, cw, ch, "NuclearStorage", "basic:50,research:70,orbital:40,nuclear:30", "研究性反应堆|铀离心机");
            }
            else
            {
                AddNode(g, "DataScienceBaseGame", "_Radiation", 2, col0 + colDx * 2, 872f, cw, ch, "AdvancedResearch", "basic:30,research:20", "数据挖掘机|太空研究");
                AddNode(g, "BasicRocketry", "_Radiation", 2, col0 + colDx * 2, 968f, cw, ch, "AdvancedResearch", "basic:30,research:20", "指挥舱|蒸汽引擎");
                AddNode(g, "EnginesI", "_Radiation", 3, col0 + colDx * 3, 968f, cw, ch, "BasicRocketry", "basic:35,research:30", "固体助推器|任务控制");
                AddNode(g, "EnginesII", "_Radiation", 4, col0 + colDx * 4, 968f, cw, ch, "EnginesI", "basic:40,research:50,orbital:20", "石油引擎|液态燃料箱");
                AddNode(g, "EnginesIII", "_Radiation", 5, col0 + colDx * 5, 968f, cw, ch, "EnginesII", "basic:70,research:100,orbital:370", "液氢引擎|液氧箱");
            }

            // Band 4: Gases (y=1084..1300)
            AddCat(g, "_Gases", 0f, 1084f, 1300f, 210f);
            AddNode(g, "GasPiping", "_Gases", 0, col0 + colDx * 0, 1140f, cw, ch, "", "basic:15", "气体管道|气泵|排气口");
            AddNode(g, "ImprovedGasPiping", "_Gases", 1, col0 + colDx * 1, 1096f, cw, ch, "GasPiping", "basic:20", "隔热气体管道|高压排气口");
            AddNode(g, "PressureManagement", "_Gases", 1, col0 + colDx * 1, 1192f, cw, ch, "GasPiping", "basic:20", "透气砖|手动气闸|气体阀");
            AddNode(g, "ImprovedOxygen", "_Gases", 2, col0 + colDx * 2, 1096f, cw, ch, "ImprovedGasPiping", "basic:30,research:20", "电解器|铁锈脱氧机");
            AddNode(g, "DirectedAirStreams", "_Gases", 2, col0 + colDx * 2, 1192f, cw, ch, "PressureManagement", "basic:30,research:20", "空气净化器|碳素脱离器|电动气闸");
            AddNode(g, "TemperatureModulation", "_Gases", 3, col0 + colDx * 3, 1096f, cw, ch, "ImprovedOxygen", "basic:35,research:30", "隔热砖|隔热层门|空间加热器");
            AddNode(g, "Suits", "_Gases", 3, col0 + colDx * 3, 1192f, cw, ch, "DirectedAirStreams", "basic:35,research:30", "气压服|气压服存放柜");
            AddNode(g, "HVAC", "_Gases", 4, col0 + colDx * 4, 1096f, cw, ch, "TemperatureModulation", "basic:40,research:50,orbital:20", "气体调节器|导热气体管道|储气库");
            AddNode(g, "TravelTubes", "_Gases", 4, col0 + colDx * 4, 1192f, cw, ch, "Suits", "basic:40,research:50,orbital:20", "运载管道入口|运载管道");

            // Band 5: Liquids (y=1308..1524)
            AddCat(g, "_Liquids", 0f, 1308f, 1300f, 210f);
            AddNode(g, "LiquidPiping", "_Liquids", 0, col0 + colDx * 0, 1364f, cw, ch, "", "basic:15", "液体管道|液泵|排液口");
            AddNode(g, "ImprovedLiquidPiping", "_Liquids", 1, col0 + colDx * 1, 1320f, cw, ch, "LiquidPiping", "basic:20", "隔热液体管道|储液库");
            AddNode(g, "SanitationSciences", "_Liquids", 1, col0 + colDx * 1, 1416f, cw, ch, "LiquidPiping", "basic:20", "抽水马桶|洗手池|网格砖");
            AddNode(g, "LiquidFiltering", "_Liquids", 2, col0 + colDx * 2, 1320f, cw, ch, "ImprovedLiquidPiping", "basic:30,research:20", "除菌器|脱盐机");
            AddNode(g, "Distillation", "_Liquids", 2, col0 + colDx * 2, 1416f, cw, ch, "SanitationSciences", "basic:30,research:20", "藻类蒸馏器|净水器|乙醇蒸馏器");
            AddNode(g, "LiquidTemperature", "_Liquids", 3, col0 + colDx * 3, 1320f, cw, ch, "LiquidFiltering", "basic:35,research:30", "液冷机|导热液体管道|加热器");
            AddNode(g, "AdvancedFiltration", "_Liquids", 3, col0 + colDx * 3, 1416f, cw, ch, "Distillation", "basic:35,research:30", "气体筛选器|液体筛选器");
            AddNode(g, "Catalytics", "_Liquids", 4, col0 + colDx * 4, 1320f, cw, ch, "LiquidTemperature", "basic:50,research:70,orbital:40", "氧石精炼厂|超级材料精炼厂");

            // Band 6: Automation (y=1532..1650)
            AddCat(g, "_Automation", 0f, 1532f, 1300f, 118f);
            AddNode(g, "LogicControl", "_Automation", 0, col0 + colDx * 0, 1548f, cw, ch, "", "basic:15", "信号线|信号桥|复制人传感器");
            AddNode(g, "GenericSensors", "_Automation", 1, col0 + colDx * 1, 1548f, cw, ch, "LogicControl", "basic:20", "非门|压力板|通用传感器");
            AddNode(g, "LogicCircuits", "_Automation", 2, col0 + colDx * 2, 1548f, cw, ch, "GenericSensors", "basic:30,research:20", "与门|或门|缓冲门|过滤门");
            AddNode(g, "ParallelAutomation", "_Automation", 3, col0 + colDx * 3, 1548f, cw, ch, "LogicCircuits", "basic:35,research:30", "信号线组|信号线组桥");
            AddNode(g, "DupeTrafficControl", "_Automation", 4, col0 + colDx * 4, 1548f, cw, ch, "ParallelAutomation", "basic:40,research:50,orbital:20", "异或门|检查站|游戏机");

            // Band 7: Decor & Medicine (y=1664..1880)
            AddCat(g, "_Decor", 0f, 1664f, 1300f, 210f);
            AddNode(g, "InteriorDecor", "_Decor", 0, col0 + colDx * 0, 1680f, cw, ch, "", "basic:15", "花盆|落地灯|吸顶灯");
            AddNode(g, "Artistry", "_Decor", 1, col0 + colDx * 1, 1680f, cw, ch, "InteriorDecor", "basic:20", "吊盆|雕塑|基座");
            AddNode(g, "Clothing", "_Decor", 2, col0 + colDx * 2, 1680f, cw, ch, "Artistry", "basic:30,research:20", "纺织机|地毯砖");
            AddNode(g, "Luxury", "_Decor", 3, col0 + colDx * 3, 1680f, cw, ch, "Clothing", "basic:35,research:30", "舒适床|塑料梯子|塑料砖");
            AddNode(g, "MedicineI", "_Medicine", 0, col0 + colDx * 0, 1776f, cw, ch, "", "basic:15", "配药台");
            AddNode(g, "MedicineII", "_Medicine", 1, col0 + colDx * 1, 1776f, cw, ch, "MedicineI", "basic:20", "病床|洗手消毒站");
            AddNode(g, "MedicineIII", "_Medicine", 2, col0 + colDx * 2, 1776f, cw, ch, "MedicineII", "basic:30,research:20", "医疗舱|高级配药台");
            AddNode(g, "MedicineIV", "_Medicine", 3, col0 + colDx * 3, 1776f, cw, ch, "MedicineIII", "basic:40,research:50", "热水浴缸");

            return g;
        }

        static void AddCat(TechGraphData g, string id, float x, float y, float w, float h)
        {
            g.Categories.Add(new TechCategoryNode { Id = id, Name = CategoryName(id, id), X = x, Y = y, W = w, H = h });
        }

        static void AddNode(TechGraphData g, string id, string cat, int tier, float x, float y, float w, float h, string reqCsv, string costCsv, string itemsPipe)
        {
            TechNodeInfo n = new TechNodeInfo
            {
                Id = id,
                Name = TechName(id, id),
                Category = cat,
                Tier = tier,
                X = x,
                Y = y,
                W = w,
                H = h
            };
            if (!string.IsNullOrEmpty(reqCsv))
            {
                string[] parts = reqCsv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++) n.RequiredIds.Add(parts[i].Trim());
            }
            if (!string.IsNullOrEmpty(costCsv))
            {
                string[] parts = costCsv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    int c = parts[i].IndexOf(':');
                    if (c <= 0) continue;
                    float val;
                    if (float.TryParse(parts[i].Substring(c + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                        n.Costs[parts[i].Substring(0, c).Trim()] = val;
                }
            }
            if (!string.IsNullOrEmpty(itemsPipe))
            {
                string[] parts = itemsPipe.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++) n.UnlockedItems.Add(parts[i].Trim());
            }
            g.Nodes.Add(n);
            g.ById[n.Id] = n;
        }
    }
}
