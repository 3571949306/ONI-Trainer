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

    internal sealed class TechUnlockedItem
    {
        public string Id = "";
        public string Name = "";
        public string DlcTag = "";

        public string DisplayName()
        {
            return TechBilingualCatalog.ItemDisplayName(Id, Name);
        }
    }

    internal sealed class TechResearchTypeInfo
    {
        public string Id = "";
        public string Name = "";
        public int ColorRgb = 0x8FA4E6;
    }

    internal sealed class TechNodeInfo
    {
        public string Id = "";
        public string Name = "";
        public string Category = "";
        public int Tier;
        public float X;
        public float Y;
        public float W = 208f;
        public float H = 128f;
        public bool Complete;
        public bool Active;
        public bool Target;
        public readonly List<string> RequiredIds = new List<string>();
        public readonly Dictionary<string, float> Costs = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, float> Progress = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> UnlockedItems = new List<string>();
        public readonly List<TechUnlockedItem> UnlockedItemList = new List<TechUnlockedItem>();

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
        public readonly List<TechResearchTypeInfo> ResearchTypes = new List<TechResearchTypeInfo>();
        public readonly Dictionary<string, TechResearchTypeInfo> ResearchTypesById = new Dictionary<string, TechResearchTypeInfo>(StringComparer.OrdinalIgnoreCase);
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
                else if (tag == "RTYPE" && cols.Length >= 4)
                {
                    int rgb = 0x8FA4E6;
                    int parsedRgb;
                    if (int.TryParse(cols[3].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedRgb))
                        rgb = parsedRgb & 0xFFFFFF;
                    TechResearchTypeInfo rt = new TechResearchTypeInfo { Id = cols[1].Trim(), Name = cols[2].Trim(), ColorRgb = rgb };
                    if (!string.IsNullOrEmpty(rt.Id) && !g.ResearchTypesById.ContainsKey(rt.Id))
                    {
                        g.ResearchTypes.Add(rt);
                        g.ResearchTypesById[rt.Id] = rt;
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
                        W = ParseF(cols[7], 208f),
                        H = ParseF(cols[8], 128f),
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
                            string rawItem = items[u].Trim();
                            if (rawItem.Length == 0) continue;
                            TechUnlockedItem ui = new TechUnlockedItem();
                            int t1 = rawItem.IndexOf('~');
                            if (t1 >= 0)
                            {
                                ui.Id = rawItem.Substring(0, t1).Trim();
                                int t2 = rawItem.IndexOf('~', t1 + 1);
                                if (t2 >= 0)
                                {
                                    ui.Name = rawItem.Substring(t1 + 1, t2 - t1 - 1).Trim();
                                    ui.DlcTag = rawItem.Substring(t2 + 1).Trim();
                                }
                                else
                                {
                                    ui.Name = rawItem.Substring(t1 + 1).Trim();
                                }
                                if (string.IsNullOrEmpty(ui.Name)) ui.Name = ui.Id;
                            }
                            else
                            {
                                ui.Id = "";
                                ui.Name = rawItem;
                            }
                            n.UnlockedItemList.Add(ui);
                            n.UnlockedItems.Add(ui.DisplayName());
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

    internal sealed class SaveIdentity
    {
        public string Key = "";
        public string Name = "";
        public string Path = "";
        public string Guid = "";

        public bool IsValid
        {
            get { return !string.IsNullOrEmpty(Key); }
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Name)) return Name;
                if (!string.IsNullOrEmpty(Path))
                {
                    try { return System.IO.Path.GetFileNameWithoutExtension(Path); } catch { }
                }
                return Key ?? "";
            }
        }
    }

    internal sealed class SavePlanBinding
    {
        public string SaveKey = "";
        public string Mode = "preset"; // "preset" | "save"
        public string PresetName = "";
    }

    internal sealed class ResearchPlan
    {
        public string Name = "";
        public string DlcScope = "exp1"; // "auto" | "exp1" | "base"
        public string Mode = "preset";   // "preset" | "save"
        public string SaveKey = "";
        public string SavePath = "";
        public long LastUsedUtc;
        public readonly List<string> TechIds = new List<string>();

        public bool IsSaveMode
        {
            get { return string.Equals(Mode, "save", StringComparison.OrdinalIgnoreCase); }
        }

        public ResearchPlan Clone()
        {
            ResearchPlan c = new ResearchPlan
            {
                Name = Name,
                DlcScope = DlcScope,
                Mode = Mode,
                SaveKey = SaveKey,
                SavePath = SavePath,
                LastUsedUtc = LastUsedUtc
            };
            c.TechIds.AddRange(TechIds);
            return c;
        }
    }

    internal static class ResearchPlanStore
    {
        static readonly object _lock = new object();
        static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static bool _loaded;
        static readonly List<ResearchPlan> _plans = new List<ResearchPlan>();
        static readonly Dictionary<string, SavePlanBinding> _saveBindings = new Dictionary<string, SavePlanBinding>(StringComparer.OrdinalIgnoreCase);
        static string _defaultPlanName = "";
        static string _activePlanName = "";
        static string _activeMode = "preset";

        public static long NowUnixUtc()
        {
            return (long)(DateTime.UtcNow - UnixEpoch).TotalSeconds;
        }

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

        public static string IconCacheDir
        {
            get { return Path.Combine(TrainerSettings.AppDataDir, "tech_icons"); }
        }

        public static string SafeIconKey(string id)
        {
            if (string.IsNullOrEmpty(id)) return "_";
            StringBuilder sb = new StringBuilder(id.Length);
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            return sb.ToString();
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
            _saveBindings.Clear();
            _defaultPlanName = "";
            _activePlanName = "";
            _activeMode = "preset";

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
                        else if (string.Equals(k, "ActiveMode", StringComparison.OrdinalIgnoreCase))
                            _activeMode = string.Equals(v, "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset";
                        else if (k.StartsWith("SaveBind", StringComparison.OrdinalIgnoreCase) && !string.Equals(k, "SaveBindCount", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] cols = v.Split('|');
                            if (cols.Length < 2) continue;
                            string sk = FromB64(cols[0]).Trim();
                            if (string.IsNullOrEmpty(sk)) continue;
                            SavePlanBinding b = new SavePlanBinding
                            {
                                SaveKey = sk,
                                Mode = string.Equals(cols[1].Trim(), "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset",
                                PresetName = cols.Length >= 3 ? FromB64(cols[2]).Trim() : ""
                            };
                            _saveBindings[sk] = b;
                        }
                        else if (k.StartsWith("Plan", StringComparison.OrdinalIgnoreCase) && !string.Equals(k, "PlanCount", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] cols = v.Split('|');
                            if (cols.Length < 3) continue;
                            string name = FromB64(cols[0]).Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            ResearchPlan p = new ResearchPlan
                            {
                                Name = name,
                                DlcScope = string.IsNullOrEmpty(cols[1]) ? "auto" : cols[1].Trim().ToLowerInvariant(),
                                Mode = (cols.Length >= 4 && string.Equals(cols[3].Trim(), "save", StringComparison.OrdinalIgnoreCase)) ? "save" : "preset",
                                SaveKey = cols.Length >= 5 ? FromB64(cols[4]).Trim() : "",
                                SavePath = cols.Length >= 6 ? FromB64(cols[5]).Trim() : ""
                            };
                            long ts;
                            if (cols.Length >= 7 && long.TryParse(cols[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ts))
                                p.LastUsedUtc = ts;
                            if (p.IsSaveMode && string.IsNullOrEmpty(p.SaveKey)) p.Mode = "preset";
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

            if (CountPresetsLocked() == 0)
            {
                SeedBuiltInPlansLocked();
                // Migrate legacy single CSV queue if present
                try
                {
                    IList<string> legacy = FeatureSettings.GetResearchQueue();
                    if (legacy != null && legacy.Count > 0)
                    {
                        ResearchPlan mp = new ResearchPlan { Name = "旧队列迁移", DlcScope = "auto", Mode = "preset", LastUsedUtc = NowUnixUtc() };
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
                            // FC-09：旧队列已迁移为普通预案，清空旧键并停止往返写回，避免以后 CountPresetsLocked()==0 时旧队列复生
                            try { FeatureSettings.SetResearchQueue(new string[0]); } catch { }
                        }
                    }
                }
                catch { }
                SaveLocked();
            }

            if (string.IsNullOrEmpty(_defaultPlanName) || FindPresetLocked(_defaultPlanName) == null)
            {
                ResearchPlan firstPreset = FirstPresetLocked();
                _defaultPlanName = firstPreset != null ? firstPreset.Name : "";
            }
            if (string.IsNullOrEmpty(_activePlanName) || FindPresetLocked(_activePlanName) == null)
                _activePlanName = _defaultPlanName;
        }

        static int CountPresetsLocked()
        {
            int cnt = 0;
            for (int i = 0; i < _plans.Count; i++)
                if (!_plans[i].IsSaveMode) cnt++;
            return cnt;
        }

        static ResearchPlan FirstPresetLocked()
        {
            for (int i = 0; i < _plans.Count; i++)
                if (!_plans[i].IsSaveMode) return _plans[i];
            return null;
        }

        static void SeedBuiltInPlansLocked()
        {
            long now = NowUnixUtc();
            ResearchPlan exp1 = new ResearchPlan { Name = "眼冒金星 · 推荐开局", DlcScope = "exp1", Mode = "preset", LastUsedUtc = now };
            exp1.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "InteriorDecor", "LogicControl", "SolidTransport", "Smelting", "NuclearResearch"
            });
            _plans.Add(exp1);

            ResearchPlan basePlan = new ResearchPlan { Name = "本体 · 经典开局", DlcScope = "base", Mode = "preset", LastUsedUtc = now };
            basePlan.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "InteriorDecor", "LogicControl", "SolidTransport", "Smelting"
            });
            _plans.Add(basePlan);

            _defaultPlanName = exp1.Name;
            _activePlanName = exp1.Name;
        }

        static ResearchPlan FindPresetLocked(string name)
        {
            for (int i = 0; i < _plans.Count; i++)
                if (!_plans[i].IsSaveMode && string.Equals(_plans[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return _plans[i];
            return null;
        }

        static ResearchPlan FindSavePlanLocked(string saveKey)
        {
            if (string.IsNullOrEmpty(saveKey)) return null;
            for (int i = 0; i < _plans.Count; i++)
                if (_plans[i].IsSaveMode && string.Equals(_plans[i].SaveKey, saveKey, StringComparison.OrdinalIgnoreCase))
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

        public static List<ResearchPlan> GetPresets()
        {
            EnsureLoaded();
            lock (_lock)
            {
                List<ResearchPlan> copy = new List<ResearchPlan>();
                for (int i = 0; i < _plans.Count; i++)
                    if (!_plans[i].IsSaveMode) copy.Add(_plans[i].Clone());
                return copy;
            }
        }

        public static List<ResearchPlan> GetSavePlans()
        {
            EnsureLoaded();
            lock (_lock)
            {
                List<ResearchPlan> copy = new List<ResearchPlan>();
                for (int i = 0; i < _plans.Count; i++)
                    if (_plans[i].IsSaveMode) copy.Add(_plans[i].Clone());
                copy.Sort((a, b) => b.LastUsedUtc.CompareTo(a.LastUsedUtc));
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

        public static string ActiveMode
        {
            get { EnsureLoaded(); lock (_lock) { return _activeMode; } }
        }

        public static void SetActiveMode(string mode)
        {
            EnsureLoaded();
            string m = string.Equals(mode, "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset";
            bool changed = false;
            lock (_lock)
            {
                if (!string.Equals(_activeMode, m, StringComparison.OrdinalIgnoreCase))
                {
                    _activeMode = m;
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
        }

        public static ResearchPlan GetDefaultPlan()
        {
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan p = FindPresetLocked(_defaultPlanName);
                if (p != null) return p.Clone();
                ResearchPlan f = FirstPresetLocked();
                return f != null ? f.Clone() : null;
            }
        }

        public static ResearchPlan GetActivePlan()
        {
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan p = FindPresetLocked(_activePlanName);
                if (p != null) return p.Clone();
                return FindPresetLocked(_defaultPlanName) != null ? FindPresetLocked(_defaultPlanName).Clone() : (FirstPresetLocked() != null ? FirstPresetLocked().Clone() : null);
            }
        }

        public static ResearchPlan FindSavePlan(string saveKey)
        {
            EnsureLoaded();
            lock (_lock)
            {
                ResearchPlan p = FindSavePlanLocked(saveKey);
                return p != null ? p.Clone() : null;
            }
        }

        public static ResearchPlan GetOrCreateSavePlan(SaveIdentity save, string dlcScope, bool createIfMissing)
        {
            if (save == null || !save.IsValid) return null;
            EnsureLoaded();
            bool changed = false;
            ResearchPlan result = null;
            lock (_lock)
            {
                ResearchPlan p = FindSavePlanLocked(save.Key);
                string dispName = save.DisplayName;
                if (p != null)
                {
                    if (!string.IsNullOrEmpty(dispName) && !string.Equals(p.Name, dispName, StringComparison.Ordinal))
                    {
                        p.Name = dispName;
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(save.Path) && !string.Equals(p.SavePath, save.Path, StringComparison.OrdinalIgnoreCase))
                    {
                        p.SavePath = save.Path;
                        changed = true;
                    }
                    long now = NowUnixUtc();
                    if (now - p.LastUsedUtc > 60)
                    {
                        p.LastUsedUtc = now;
                        changed = true;
                    }
                    result = p.Clone();
                }
                else if (createIfMissing)
                {
                    ResearchPlan np = new ResearchPlan
                    {
                        Name = string.IsNullOrEmpty(dispName) ? save.Key : dispName,
                        DlcScope = string.IsNullOrEmpty(dlcScope) ? "exp1" : dlcScope,
                        Mode = "save",
                        SaveKey = save.Key,
                        SavePath = save.Path ?? "",
                        LastUsedUtc = NowUnixUtc()
                    };
                    _plans.Add(np);
                    changed = true;
                    result = np.Clone();
                }
                if (changed) SaveLocked();
            }
            if (changed) RaiseChanged();
            return result;
        }

        public static string GetSavePreferredMode(string saveKey)
        {
            if (string.IsNullOrEmpty(saveKey)) return "preset";
            EnsureLoaded();
            lock (_lock)
            {
                SavePlanBinding b;
                if (_saveBindings.TryGetValue(saveKey, out b) && b != null)
                    return string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset";
                return "preset";
            }
        }

        public static void SetSavePreferredMode(SaveIdentity save, bool useSaveMode, string presetName)
        {
            if (save == null || !save.IsValid) return;
            EnsureLoaded();
            lock (_lock)
            {
                SavePlanBinding b;
                if (!_saveBindings.TryGetValue(save.Key, out b) || b == null)
                {
                    b = new SavePlanBinding { SaveKey = save.Key };
                    _saveBindings[save.Key] = b;
                }
                b.Mode = useSaveMode ? "save" : "preset";
                if (!string.IsNullOrEmpty(presetName)) b.PresetName = presetName;
                _activeMode = b.Mode;
                SaveLocked();
            }
            RaiseChanged();
        }

        public static ResearchPlan GetEffectivePlanForSave(SaveIdentity save)
        {
            EnsureLoaded();
            lock (_lock)
            {
                if (save != null && save.IsValid)
                {
                    SavePlanBinding b;
                    if (_saveBindings.TryGetValue(save.Key, out b) && b != null && string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
                    {
                        ResearchPlan sp = FindSavePlanLocked(save.Key);
                        if (sp != null) return sp.Clone();
                    }
                    if (b != null && !string.IsNullOrEmpty(b.PresetName))
                    {
                        ResearchPlan pp = FindPresetLocked(b.PresetName);
                        if (pp != null) return pp.Clone();
                    }
                }
                ResearchPlan def = FindPresetLocked(_defaultPlanName);
                if (def != null) return def.Clone();
                ResearchPlan first = FirstPresetLocked();
                return first != null ? first.Clone() : null;
            }
        }

        public static void SetActivePlan(string name)
        {
            EnsureLoaded();
            bool changed = false;
            lock (_lock)
            {
                ResearchPlan p = FindPresetLocked(name);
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
                ResearchPlan p = FindPresetLocked(name);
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
                plan.LastUsedUtc = NowUnixUtc();
                if (plan.IsSaveMode)
                {
                    if (string.IsNullOrEmpty(plan.SaveKey)) return;
                    ResearchPlan existingSave = FindSavePlanLocked(plan.SaveKey);
                    if (existingSave != null)
                    {
                        existingSave.Name = plan.Name;
                        existingSave.DlcScope = string.IsNullOrEmpty(plan.DlcScope) ? "exp1" : plan.DlcScope;
                        if (!string.IsNullOrEmpty(plan.SavePath)) existingSave.SavePath = plan.SavePath;
                        existingSave.LastUsedUtc = plan.LastUsedUtc;
                        existingSave.TechIds.Clear();
                        existingSave.TechIds.AddRange(plan.TechIds);
                    }
                    else
                    {
                        _plans.Add(plan.Clone());
                    }
                }
                else
                {
                    ResearchPlan existing = FindPresetLocked(plan.Name);
                    if (existing != null)
                    {
                        existing.DlcScope = string.IsNullOrEmpty(plan.DlcScope) ? "auto" : plan.DlcScope;
                        existing.LastUsedUtc = plan.LastUsedUtc;
                        existing.TechIds.Clear();
                        existing.TechIds.AddRange(plan.TechIds);
                    }
                    else
                    {
                        ResearchPlan np = plan.Clone();
                        np.Mode = "preset";
                        np.SaveKey = "";
                        np.SavePath = "";
                        _plans.Add(np);
                    }
                    _activePlanName = plan.Name;
                    if (string.IsNullOrEmpty(_defaultPlanName)) _defaultPlanName = plan.Name;
                }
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
                if (!string.Equals(oldName, cleanNew, StringComparison.OrdinalIgnoreCase) && FindPresetLocked(cleanNew) != null)
                    return false;
                ResearchPlan p = FindPresetLocked(oldName);
                if (p == null) return false;
                p.Name = cleanNew;
                if (string.Equals(_defaultPlanName, oldName, StringComparison.OrdinalIgnoreCase)) _defaultPlanName = cleanNew;
                if (string.Equals(_activePlanName, oldName, StringComparison.OrdinalIgnoreCase)) _activePlanName = cleanNew;
                foreach (KeyValuePair<string, SavePlanBinding> kv in _saveBindings)
                {
                    if (string.Equals(kv.Value.PresetName, oldName, StringComparison.OrdinalIgnoreCase))
                        kv.Value.PresetName = cleanNew;
                }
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
                if (CountPresetsLocked() <= 1) return false;
                int idx = -1;
                for (int i = 0; i < _plans.Count; i++)
                    if (!_plans[i].IsSaveMode && string.Equals(_plans[i].Name, name, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                if (idx < 0) return false;
                _plans.RemoveAt(idx);
                ResearchPlan first = FirstPresetLocked();
                string fallback = first != null ? first.Name : "";
                if (string.Equals(_defaultPlanName, name, StringComparison.OrdinalIgnoreCase)) _defaultPlanName = fallback;
                if (string.Equals(_activePlanName, name, StringComparison.OrdinalIgnoreCase)) _activePlanName = _defaultPlanName;
                foreach (KeyValuePair<string, SavePlanBinding> kv in _saveBindings)
                {
                    if (string.Equals(kv.Value.PresetName, name, StringComparison.OrdinalIgnoreCase))
                        kv.Value.PresetName = "";
                }
                SaveLocked();
            }
            RaiseChanged();
            return true;
        }

        public static bool DeleteSavePlan(string saveKey)
        {
            if (string.IsNullOrEmpty(saveKey)) return false;
            EnsureLoaded();
            bool removed = false;
            lock (_lock)
            {
                for (int i = _plans.Count - 1; i >= 0; i--)
                {
                    if (_plans[i].IsSaveMode && string.Equals(_plans[i].SaveKey, saveKey, StringComparison.OrdinalIgnoreCase))
                    {
                        _plans.RemoveAt(i);
                        removed = true;
                    }
                }
                SavePlanBinding b;
                if (_saveBindings.TryGetValue(saveKey, out b) && b != null && string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
                {
                    b.Mode = "preset";
                    removed = true;
                }
                if (removed) SaveLocked();
            }
            if (removed) RaiseChanged();
            return removed;
        }

        public static int BatchDeletePlans(IList<ResearchPlan> targets, out int deletedPresets, out int deletedSaves, out string warning)
        {
            deletedPresets = 0;
            deletedSaves = 0;
            warning = "";
            if (targets == null || targets.Count == 0) return 0;
            EnsureLoaded();
            lock (_lock)
            {
                for (int t = 0; t < targets.Count; t++)
                {
                    ResearchPlan item = targets[t];
                    if (item == null) continue;
                    if (item.IsSaveMode)
                    {
                        for (int i = _plans.Count - 1; i >= 0; i--)
                        {
                            if (_plans[i].IsSaveMode && string.Equals(_plans[i].SaveKey, item.SaveKey, StringComparison.OrdinalIgnoreCase))
                            {
                                _plans.RemoveAt(i);
                                deletedSaves++;
                            }
                        }
                        SavePlanBinding b;
                        if (_saveBindings.TryGetValue(item.SaveKey, out b) && b != null && string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
                            b.Mode = "preset";
                    }
                    else
                    {
                        if (CountPresetsLocked() <= 1)
                        {
                            warning = TrainerL10n.T("至少保留了 1 个预案方案未删除。", "Kept 1 preset plan (at least one preset is required).");
                            continue;
                        }
                        for (int i = _plans.Count - 1; i >= 0; i--)
                        {
                            if (!_plans[i].IsSaveMode && string.Equals(_plans[i].Name, item.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                _plans.RemoveAt(i);
                                deletedPresets++;
                                break;
                            }
                        }
                        // 与 DeletePlan 一致：清除所有指向被删预案的存档绑定，防止同名新建后被旧绑定静默命中
                        foreach (KeyValuePair<string, SavePlanBinding> kv in _saveBindings)
                        {
                            if (kv.Value != null && string.Equals(kv.Value.PresetName, item.Name, StringComparison.OrdinalIgnoreCase))
                                kv.Value.PresetName = "";
                        }
                    }
                }

                ResearchPlan first = FirstPresetLocked();
                string fallback = first != null ? first.Name : "";
                if (FindPresetLocked(_defaultPlanName) == null) _defaultPlanName = fallback;
                if (FindPresetLocked(_activePlanName) == null) _activePlanName = _defaultPlanName;
                if (deletedPresets > 0 || deletedSaves > 0) SaveLocked();
            }
            if (deletedPresets > 0 || deletedSaves > 0) RaiseChanged();
            return deletedPresets + deletedSaves;
        }

        public static bool IsSaveFileMissing(ResearchPlan p)
        {
            if (p == null || !p.IsSaveMode || string.IsNullOrEmpty(p.SavePath)) return false;
            try { return !File.Exists(p.SavePath); }
            catch { return false; }
        }

        public static bool SaveAsPreset(string name, string dlcScope, IList<string> techIds, out string err)
        {
            err = null;
            string clean = (name ?? "").Trim();
            if (string.IsNullOrEmpty(clean)) { err = TrainerL10n.T("方案名称不能为空", "Plan name cannot be empty"); return false; }
            EnsureLoaded();
            lock (_lock)
            {
                if (FindPresetLocked(clean) != null)
                {
                    err = TrainerL10n.T("已存在同名预案方案", "A preset with that name already exists");
                    return false;
                }
                ResearchPlan np = new ResearchPlan
                {
                    Name = clean,
                    DlcScope = string.IsNullOrEmpty(dlcScope) ? "exp1" : dlcScope,
                    Mode = "preset",
                    LastUsedUtc = NowUnixUtc()
                };
                if (techIds != null)
                {
                    for (int i = 0; i < techIds.Count; i++)
                        if (!string.IsNullOrEmpty(techIds[i]) && !ContainsIgnoreCase(np.TechIds, techIds[i]))
                            np.TechIds.Add(techIds[i]);
                }
                _plans.Add(np);
                _activePlanName = np.Name;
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
                    // Only trust disk cache if it uses the new schema with RTYPE and item IDs (~)
                    if (raw.IndexOf("RTYPE\t", StringComparison.Ordinal) >= 0 && raw.IndexOf('~') >= 0)
                    {
                        TechGraphData parsed = TechGraphData.Parse(raw, false);
                        if (parsed.Nodes.Count > 5) return parsed;
                    }
                }
            }
            catch { }
            try
            {
                string resName = mode == "base" ? "techgraph_base.tsv" : "techgraph_exp1.tsv";
                string embedded = ReadEmbeddedText(resName);
                if (!string.IsNullOrEmpty(embedded))
                {
                    TechGraphData parsed = TechGraphData.Parse(embedded, false);
                    if (parsed.Nodes.Count > 5) return parsed;
                }
            }
            catch { }
            return TechBilingualCatalog.BuildFallbackGraph(mode);
        }

        internal static string ReadEmbeddedText(string resourceName)
        {
            try
            {
                using (Stream st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (st == null) return null;
                    using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                        return sr.ReadToEnd();
                }
            }
            catch { return null; }
        }

        public static void AddTechWithPrereqs(TechGraphData graph, List<string> planList, string techId)
        {
            AddTechWithPrereqs(graph, planList, techId, true);
        }

        // skipCompletedPrereqs=false 用于共享预案：即使当前只是实时科技树视图（Complete 标记来自某个存档），
        // 也必须把已完成的前置一并纳入预案，避免预案在其他存档缺前置；存档模式保持 true 以跳过已完成项。
        public static void AddTechWithPrereqs(TechGraphData graph, List<string> planList, string techId, bool skipCompletedPrereqs)
        {
            if (planList == null || string.IsNullOrEmpty(techId)) return;
            HashSet<string> visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            InsertWithPrereqsDfs(graph, planList, techId, visiting, skipCompletedPrereqs);
            EnforceTopologicalOrder(graph, planList);
        }

        // Kahn's stable topological sort: guarantees every prerequisite precedes its dependents while preserving user order where allowed
        public static void EnforceTopologicalOrder(TechGraphData graph, List<string> planList)
        {
            if (graph == null || planList == null || planList.Count <= 1) return;
            Dictionary<string, int> origIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> unique = new List<string>();
            for (int i = 0; i < planList.Count; i++)
            {
                string id = planList[i];
                if (string.IsNullOrEmpty(id) || origIdx.ContainsKey(id)) continue;
                origIdx[id] = unique.Count;
                unique.Add(id);
            }
            int n = unique.Count;
            if (n <= 1) return;

            Dictionary<string, int> inDeg = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<string>> adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                inDeg[unique[i]] = 0;
                adj[unique[i]] = new List<string>();
            }
            for (int i = 0; i < n; i++)
            {
                string id = unique[i];
                TechNodeInfo node;
                if (!graph.ById.TryGetValue(id, out node) || node == null) continue;
                for (int r = 0; r < node.RequiredIds.Count; r++)
                {
                    string req = node.RequiredIds[r];
                    if (origIdx.ContainsKey(req) && !string.Equals(req, id, StringComparison.OrdinalIgnoreCase))
                    {
                        List<string> nexts = adj[req];
                        bool dup = false;
                        for (int k = 0; k < nexts.Count; k++)
                            if (string.Equals(nexts[k], id, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        if (!dup)
                        {
                            nexts.Add(id);
                            inDeg[id] = inDeg[id] + 1;
                        }
                    }
                }
            }

            List<string> result = new List<string>(n);
            HashSet<string> emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int step = 0; step < n; step++)
            {
                string best = null;
                int bestOrig = int.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    string cand = unique[i];
                    if (emitted.Contains(cand)) continue;
                    if (inDeg[cand] == 0 && origIdx[cand] < bestOrig)
                    {
                        best = cand;
                        bestOrig = origIdx[cand];
                    }
                }
                if (best == null)
                {
                    // Cycle safety fallback: append remaining in original order
                    for (int i = 0; i < n; i++)
                        if (!emitted.Contains(unique[i])) result.Add(unique[i]);
                    break;
                }
                emitted.Add(best);
                result.Add(best);
                List<string> nexts = adj[best];
                for (int k = 0; k < nexts.Count; k++)
                    inDeg[nexts[k]] = inDeg[nexts[k]] - 1;
            }
            planList.Clear();
            planList.AddRange(result);
        }

        public static bool CanSwapOrder(TechGraphData graph, List<string> planList, int idxA, int idxB, out string blockerName)
        {
            blockerName = null;
            if (graph == null || planList == null) return true;
            if (idxA < 0 || idxB < 0 || idxA >= planList.Count || idxB >= planList.Count) return false;
            int earlier = Math.Min(idxA, idxB);
            int later = Math.Max(idxA, idxB);
            string idEarly = planList[earlier];
            string idLate = planList[later];
            // Moving idLate before idEarly is forbidden if idLate depends on idEarly (directly or transitively)
            if (DependsOn(graph, idLate, idEarly))
            {
                blockerName = TechBilingualCatalog.TechName(idEarly, idEarly);
                return false;
            }
            return true;
        }

        static bool DependsOn(TechGraphData graph, string techId, string maybePrereq)
        {
            if (graph == null || string.IsNullOrEmpty(techId) || string.IsNullOrEmpty(maybePrereq)) return false;
            Stack<string> st = new Stack<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.Push(techId);
            while (st.Count > 0)
            {
                string cur = st.Pop();
                if (!seen.Add(cur)) continue;
                TechNodeInfo n;
                if (!graph.ById.TryGetValue(cur, out n) || n == null) continue;
                for (int i = 0; i < n.RequiredIds.Count; i++)
                {
                    string req = n.RequiredIds[i];
                    if (string.Equals(req, maybePrereq, StringComparison.OrdinalIgnoreCase)) return true;
                    st.Push(req);
                }
            }
            return false;
        }

        public static void MoveTechWithPrereqsToFront(TechGraphData graph, List<string> planList, string techId)
        {
            if (planList == null || string.IsNullOrEmpty(techId)) return;
            HashSet<string> chain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (graph != null)
            {
                Stack<string> st = new Stack<string>();
                st.Push(techId);
                while (st.Count > 0)
                {
                    string cur = st.Pop();
                    if (!chain.Add(cur)) continue;
                    TechNodeInfo n;
                    if (!graph.ById.TryGetValue(cur, out n) || n == null) continue;
                    for (int i = 0; i < n.RequiredIds.Count; i++) st.Push(n.RequiredIds[i]);
                }
            }
            else chain.Add(techId);

            List<string> front = new List<string>();
            List<string> rest = new List<string>();
            for (int i = 0; i < planList.Count; i++)
            {
                if (chain.Contains(planList[i])) front.Add(planList[i]);
                else rest.Add(planList[i]);
            }
            planList.Clear();
            planList.AddRange(front);
            planList.AddRange(rest);
            EnforceTopologicalOrder(graph, planList);
        }

        static void InsertWithPrereqsDfs(TechGraphData graph, List<string> planList, string techId, HashSet<string> visiting, bool skipCompletedPrereqs)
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
                        if (skipCompletedPrereqs && graph.ById.TryGetValue(req, out rn) && rn != null && rn.Complete) continue;
                        InsertWithPrereqsDfs(graph, planList, req, visiting, skipCompletedPrereqs);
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
                sb.AppendLine("ActiveMode=" + (_activeMode ?? "preset"));
                sb.AppendLine("PlanCount=" + _plans.Count.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i < _plans.Count; i++)
                {
                    ResearchPlan p = _plans[i];
                    sb.AppendLine("Plan" + i.ToString(CultureInfo.InvariantCulture) + "=" +
                        ToB64(p.Name) + "|" +
                        (p.DlcScope ?? "auto") + "|" +
                        string.Join(",", p.TechIds.ToArray()) + "|" +
                        (p.IsSaveMode ? "save" : "preset") + "|" +
                        ToB64(p.SaveKey ?? "") + "|" +
                        ToB64(p.SavePath ?? "") + "|" +
                        p.LastUsedUtc.ToString(CultureInfo.InvariantCulture));
                }
                sb.AppendLine("SaveBindCount=" + _saveBindings.Count.ToString(CultureInfo.InvariantCulture));
                int bi = 0;
                foreach (KeyValuePair<string, SavePlanBinding> kv in _saveBindings)
                {
                    SavePlanBinding b = kv.Value;
                    if (b == null || string.IsNullOrEmpty(b.SaveKey)) continue;
                    sb.AppendLine("SaveBind" + bi.ToString(CultureInfo.InvariantCulture) + "=" +
                        ToB64(b.SaveKey) + "|" + (b.Mode ?? "preset") + "|" + ToB64(b.PresetName ?? ""));
                    bi++;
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
        static readonly Dictionary<string, string[]> ItemNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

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

            LoadEmbeddedOfficialStrings();
        }

        static void LoadEmbeddedOfficialStrings()
        {
            string raw = ResearchPlanStore.ReadEmbeddedText("tech_strings_bilingual.tsv");
            if (string.IsNullOrEmpty(raw)) return;
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('\t');
                if (cols.Length < 4) continue;
                string kind = cols[0];
                string id = cols[1].Trim();
                string zh = cols[2].Trim();
                string en = cols[3].Trim();
                if (string.IsNullOrEmpty(id)) continue;
                if (string.IsNullOrEmpty(zh)) zh = en;
                if (string.IsNullOrEmpty(en)) en = zh;
                if (kind == "CAT") CatNames[id] = new string[] { zh, en };
                else if (kind == "TECH") TechNames[id] = new string[] { zh, en };
                else if (kind == "ITEM") ItemNames[id] = new string[] { zh, en };
            }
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

        public static string ItemDisplayName(string id, string fallbackName)
        {
            string[] pair;
            if (!string.IsNullOrEmpty(id) && ItemNames.TryGetValue(id, out pair))
                return TrainerL10n.IsEnglish ? pair[1] : pair[0];
            if (TrainerL10n.IsEnglish && !string.IsNullOrEmpty(id))
            {
                if (!string.IsNullOrEmpty(fallbackName) && IsAscii(fallbackName))
                    return fallbackName;
                return SplitCamelCase(id);
            }
            if (!string.IsNullOrEmpty(fallbackName)) return fallbackName;
            return id ?? "";
        }

        static bool IsAscii(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] > 127) return false;
            return true;
        }

        static string SplitCamelCase(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            StringBuilder sb = new StringBuilder(id.Length + 6);
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (i > 0 && char.IsUpper(c) && (char.IsLower(id[i - 1]) || (i + 1 < id.Length && char.IsLower(id[i + 1]))))
                    sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        // Complete offline fallback graph matching ONI's native layout (Food -> Power -> Solids -> Radiation -> Gases -> Liquids -> Automation -> Decor -> Medicine)
        public static TechGraphData BuildFallbackGraph(string dlcMode)
        {
            bool exp1 = !string.Equals(dlcMode, "base", StringComparison.OrdinalIgnoreCase);
            TechGraphData g = new TechGraphData
            {
                DlcMode = exp1 ? "exp1" : "base",
                ActiveDlcs = exp1 ? "EXPANSION1_ID" : "",
                IsLive = false
            };

            AddRType(g, "basic", "基础研究", "Novice", 0x8FA4E6);
            AddRType(g, "advanced", "高级研究", "Advanced", 0xB87BC8);
            AddRType(g, "nuclear", "材料科学", "Applied", 0xE8C547);
            AddRType(g, "orbital", "轨道研究", "Data", 0xE88B3A);

            const float cw = 208f, ch = 126f;
            float col0 = 180f, colDx = 276f;

            // Band 0: Food
            AddCat(g, "_Food", 0f, 10f, 1860f, 320f);
            AddNode(g, "FarmingTech", "_Food", 0, col0 + colDx * 0, 96f, cw, ch, "", "basic:15",
                "AlgaeHabitat~藻类箱~|PlanterBox~种植箱~|RationBox~口粮箱~|Compost~堆肥堆~");
            AddNode(g, "FineDining", "_Food", 1, col0 + colDx * 1, 96f, cw, ch, "FarmingTech", "basic:20",
                "MicrobeMusher~食物压制器~|EggCracker~敲蛋桌~|DiningTable~小餐桌~|FarmTile~土培砖~");
            AddNode(g, "Agriculture", "_Food", 2, col0 + colDx * 2, 20f, cw, ch, "FineDining", "basic:30,advanced:20",
                "FarmStation~农业站~|FertilizerMaker~肥料合成器~|Refrigerator~冰箱~|HydroponicFarm~液培砖~");
            AddNode(g, "Ranching", "_Food", 2, col0 + colDx * 2, 168f, cw, ch, "FineDining", "basic:30,advanced:20",
                "RanchStation~梳理站~|ShearingStation~修剪站~|CreatureFeeder~小动物喂食器~|FishFeeder~喂鱼器~");
            AddNode(g, "FoodRepurposing", "_Food", 3, col0 + colDx * 3, 20f, cw, ch, "Agriculture", "basic:35,advanced:30",
                "Juicer~榨汁机~|SpiceGrinder~香料研磨器~|MilkPress~植物粉碎机~");
            AddNode(g, "AnimalControl", "_Food", 3, col0 + colDx * 3, 168f, cw, ch, "Ranching", "basic:35,advanced:30",
                "CreatureGroundTrap~小动物陷阱~|EggIncubator~孵化器~|CreatureAirTrap~飞行小动物陷阱~");
            AddNode(g, "FinerDining", "_Food", 4, col0 + colDx * 4, 20f, cw, ch, "FoodRepurposing", "basic:40,advanced:50,orbital:20",
                "GourmetCookingStation~燃气灶~|FoodDehydrator~脱水机~|Deepfryer~油炸锅~");
            AddNode(g, "AnimalComfort", "_Food", 4, col0 + colDx * 4, 168f, cw, ch, "AnimalControl", "basic:40,advanced:50,orbital:20",
                "CritterCondo~小动物公寓~|UnderwaterCritterCondo~水生小动物公寓~");
            if (exp1)
                AddNode(g, "Bioengineering", "_Food", 5, col0 + colDx * 5, 20f, cw, ch, "FinerDining", "basic:40,advanced:50,orbital:20",
                    "GeneticAnalysisStation~植物分析仪~EXPANSION1_ID");
            AddNode(g, "DairyOperation", "_Food", 5, col0 + colDx * 5, 168f, cw, ch, "AnimalComfort", "basic:50,advanced:70,orbital:40,nuclear:30",
                "MilkSeparator~咸乳分离机~|MilkingStation~挤奶站~");

            // Band 1: Power
            AddCat(g, "_Power", 0f, 344f, 1860f, 470f);
            AddNode(g, "PowerRegulation", "_Power", 0, col0 + colDx * 0, 512f, cw, ch, "", "basic:15",
                "BatteryMedium~巨型蓄电池~|WireBridge~电线桥~");
            AddNode(g, "Combustion", "_Power", 1, col0 + colDx * 1, 512f, cw, ch, "PowerRegulation", "basic:20",
                "Generator~煤炭发电机~|WoodGasGenerator~木材燃烧器~");
            AddNode(g, "ImprovedCombustion", "_Power", 2, col0 + colDx * 2, 360f, cw, ch, "Combustion", "basic:30,advanced:20",
                "MethaneGenerator~天然气发电机~|OilRefinery~原油精炼器~");
            AddNode(g, "Acoustics", "_Power", 2, col0 + colDx * 2, 512f, cw, ch, "Combustion", "basic:30,advanced:20",
                "BatterySmart~智能蓄电池~|PowerControlStation~电控站~|Phonobox~点唱机器人~");
            AddNode(g, "AdvancedPowerRegulation", "_Power", 2, col0 + colDx * 2, 664f, cw, ch, "Combustion", "basic:30,advanced:20",
                "HighWattageWire~高负荷电线~|HydrogenGenerator~氢气发电机~|PowerTransformerSmall~变压器~");
            AddNode(g, "Plastics", "_Power", 3, col0 + colDx * 3, 360f, cw, ch, "ImprovedCombustion", "basic:35,advanced:30",
                "Polymerizer~聚合物压塑器~|OilWellCap~油井~");
            AddNode(g, "PrettyGoodConductors", "_Power", 3, col0 + colDx * 3, 664f, cw, ch, "AdvancedPowerRegulation", "basic:35,advanced:30",
                "WireRefined~导线~|WireRefinedHighWattage~高负荷导线~|PowerTransformer~大型变压器~");
            AddNode(g, "ValveMiniaturization", "_Power", 4, col0 + colDx * 4, 360f, cw, ch, "Plastics", "basic:40,advanced:50,orbital:20",
                "LiquidMiniPump~小型液泵~|GasMiniPump~小型气泵~|MiniRefrigerator~迷你冰箱~");
            AddNode(g, "SpacePower", "_Power", 4, col0 + colDx * 4, 512f, cw, ch, "Acoustics", "basic:40,advanced:50,orbital:20",
                "BatteryModule~蓄电池舱~EXPANSION1_ID|SolarPanelModule~太阳能舱~EXPANSION1_ID");
            AddNode(g, "RenewableEnergy", "_Power", 4, col0 + colDx * 4, 664f, cw, ch, "PrettyGoodConductors", "basic:40,advanced:50,orbital:20",
                "SteamTurbine2~蒸汽涡轮机~|SolarPanel~太阳能板~|Sauna~桑拿房~");
            if (exp1)
            {
                AddNode(g, "HydrocarbonPropulsion", "_Power", 5, col0 + colDx * 5, 434f, cw, ch, "ValveMiniaturization", "basic:50,advanced:70,orbital:40,nuclear:30",
                    "SmallOxidizerTank~小型固体氧化剂舱~EXPANSION1_ID|KeroseneEngineClusterSmall~小型石油引擎~EXPANSION1_ID");
                AddNode(g, "BetterHydroCarbonPropulsion", "_Power", 5, col0 + colDx * 5, 594f, cw, ch, "RenewableEnergy", "basic:50,advanced:70,orbital:40,nuclear:30",
                    "KeroseneEngineCluster~石油引擎~EXPANSION1_ID|MissionControlCluster~航天指挥站~EXPANSION1_ID");
            }

            // Band 2: Solid Material & Refinement
            AddCat(g, "_SolidMaterial", 0f, 830f, 1860f, 470f);
            AddNode(g, "BasicRefinement", "_SolidMaterial", 0, col0 + colDx * 0, 998f, cw, ch, "", "basic:15",
                "RockCrusher~碎石机~|Kiln~窑炉~");
            AddNode(g, "SmartStorage", "_SolidMaterial", 1, col0 + colDx * 1, 846f, cw, ch, "BasicRefinement", "basic:30,advanced:20",
                "SolidTransferArm~自动清扫器~|StorageLockerSmart~智能存储箱~|ObjectDispenser~自动卸物箱~");
            AddNode(g, "RefinedObjects", "_SolidMaterial", 1, col0 + colDx * 1, 998f, cw, ch, "BasicRefinement", "basic:30,advanced:20",
                "FirePole~消防滑杆~|ThermalBlock~变温板~");
            AddNode(g, "ArtificialFriends", "_SolidMaterial", 1, col0 + colDx * 1, 1150f, cw, ch, "BasicRefinement", "basic:30,advanced:20",
                "SweepBotStation~扫扫基站~|ScoutModule~侦察舱~EXPANSION1_ID");
            AddNode(g, "SolidTransport", "_SolidMaterial", 2, col0 + colDx * 2, 846f, cw, ch, "SmartStorage", "basic:35,advanced:30",
                "SolidConduitInbox~运输装载器~|SolidConduit~运输轨道~|SolidConduitOutbox~运输存放器~");
            AddNode(g, "Smelting", "_SolidMaterial", 2, col0 + colDx * 2, 998f, cw, ch, "RefinedObjects", "basic:35,advanced:30",
                "MetalRefinery~金属精炼器~|MetalTile~金属砖~");
            AddNode(g, "RoboticTools", "_SolidMaterial", 2, col0 + colDx * 2, 1150f, cw, ch, "ArtificialFriends", "basic:35,advanced:30",
                "AutoMiner~自动采矿机~|ModularLaunchpadPortSolidUnloader~火箭端口固体卸载器~EXPANSION1_ID");
            AddNode(g, "SolidManagement", "_SolidMaterial", 3, col0 + colDx * 3, 846f, cw, ch, "SolidTransport", "basic:40,advanced:50,orbital:20",
                "SolidFilter~固体筛选器~|SolidLogicValve~轨道截断器~");
            AddNode(g, "HighTempForging", "_SolidMaterial", 3, col0 + colDx * 3, 998f, cw, ch, "Smelting", "basic:40,advanced:50,orbital:20",
                "GlassForge~玻璃熔炉~|BunkerTile~地堡砖~|BunkerDoor~地堡门~|GeoTuner~地质调谐仪~");
            AddNode(g, "SolidSpace", "_SolidMaterial", 4, col0 + colDx * 4, 846f, cw, ch, "SolidManagement", "basic:50,advanced:70,orbital:40,nuclear:30",
                "SolidConduitElementSensor~运输轨道元素传感器~|SolidConduitOverflow~轨道截断阀~");
            AddNode(g, "HighPressureForging", "_SolidMaterial", 4, col0 + colDx * 4, 998f, cw, ch, "HighTempForging", "basic:50,advanced:70,orbital:40,nuclear:30",
                "DiamondPress~钻石压机~EXPANSION1_ID");
            if (exp1)
                AddNode(g, "HighVelocityTransport", "_SolidMaterial", 5, col0 + colDx * 5, 846f, cw, ch, "SolidSpace", "basic:70,advanced:100,orbital:370,nuclear:250",
                    "RailGun~星际发射器~EXPANSION1_ID|LandingBeacon~定位信标~EXPANSION1_ID");

            // Band 3: Research & Radiation
            AddCat(g, "_Radiation", 0f, 1316f, 1860f, 326f);
            AddNode(g, "Jobs", "_Radiation", 0, col0 + colDx * 0, 1408f, cw, ch, "", "basic:15",
                "WaterCooler~饮水机~|CraftingTable~工作台~");
            AddNode(g, "AdvancedResearch", "_Radiation", 1, col0 + colDx * 1, 1408f, cw, ch, "Jobs", "basic:20",
                "AdvancedResearchCenter~超级计算机~|ResetSkillsStation~技能涤除器~|ClusterTelescope~望远镜~");
            if (exp1)
            {
                AddNode(g, "SpaceProgram", "_Radiation", 2, col0 + colDx * 2, 1330f, cw, ch, "AdvancedResearch", "basic:30,advanced:20",
                    "LaunchPad~火箭平台~EXPANSION1_ID|HabitatModuleSmall~单太空员前锥~EXPANSION1_ID");
                AddNode(g, "NuclearResearch", "_Radiation", 2, col0 + colDx * 2, 1482f, cw, ch, "AdvancedResearch", "basic:30,advanced:20",
                    "NuclearResearchCenter~材料研究终端~EXPANSION1_ID|ManualHighEnergyParticleSpawner~人力辐射粒子发生器~EXPANSION1_ID");
                AddNode(g, "CrashPlan", "_Radiation", 3, col0 + colDx * 3, 1330f, cw, ch, "SpaceProgram", "basic:35,advanced:30",
                    "PioneerModule~先锋舱~EXPANSION1_ID|OrbitalResearchCenter~轨道数据收集实验仪~EXPANSION1_ID");
                AddNode(g, "AdvancedNuclearResearch", "_Radiation", 3, col0 + colDx * 3, 1482f, cw, ch, "NuclearResearch", "basic:35,advanced:30",
                    "HighEnergyParticleSpawner~辐射粒子发生器~EXPANSION1_ID|HighEnergyParticleRedirector~辐射粒子变向器~EXPANSION1_ID");
                AddNode(g, "DurableLifeSupport", "_Radiation", 4, col0 + colDx * 4, 1330f, cw, ch, "CrashPlan", "basic:40,advanced:50,orbital:20",
                    "HabitatModuleMedium~太空员舱~EXPANSION1_ID|ArtifactAnalysisStation~工艺品分析站~EXPANSION1_ID");
                AddNode(g, "NuclearStorage", "_Radiation", 4, col0 + colDx * 4, 1482f, cw, ch, "AdvancedNuclearResearch", "basic:40,advanced:50,orbital:20",
                    "HEPBattery~辐射粒子蓄存器~EXPANSION1_ID");
                AddNode(g, "NuclearRefinement", "_Radiation", 5, col0 + colDx * 5, 1482f, cw, ch, "NuclearStorage", "basic:50,advanced:70,orbital:40,nuclear:30",
                    "NuclearReactor~研究性反应堆~EXPANSION1_ID|UraniumCentrifuge~铀素离心机~EXPANSION1_ID");
            }
            else
            {
                AddNode(g, "DataScienceBaseGame", "_Radiation", 2, col0 + colDx * 2, 1330f, cw, ch, "AdvancedResearch", "basic:30,advanced:20",
                    "DataMiner~数据挖掘仪~|ResearchModule~研究舱~");
                AddNode(g, "BasicRocketry", "_Radiation", 2, col0 + colDx * 2, 1482f, cw, ch, "AdvancedResearch", "basic:30,advanced:20",
                    "CommandModule~指挥舱~|SteamEngine~蒸汽引擎~");
                AddNode(g, "EnginesI", "_Radiation", 3, col0 + colDx * 3, 1482f, cw, ch, "BasicRocketry", "basic:35,advanced:30",
                    "SolidBooster~固体燃料推进器~|MissionControl~航天指挥站~");
                AddNode(g, "EnginesII", "_Radiation", 4, col0 + colDx * 4, 1482f, cw, ch, "EnginesI", "basic:40,advanced:50,orbital:20",
                    "KeroseneEngine~石油引擎~|LiquidFuelTank~液缸燃料舱~");
                AddNode(g, "EnginesIII", "_Radiation", 5, col0 + colDx * 5, 1482f, cw, ch, "EnginesII", "basic:70,advanced:100,orbital:370",
                    "HydrogenEngine~液氢引擎~|OxidizerTankLiquid~液体氧化剂舱~");
            }

            // Band 4: Gases
            AddCat(g, "_Gases", 0f, 1656f, 1860f, 326f);
            AddNode(g, "GasPiping", "_Gases", 0, col0 + colDx * 0, 1746f, cw, ch, "", "basic:15",
                "GasConduit~气体管道~|GasPump~气泵~|GasVent~排气口~");
            AddNode(g, "ImprovedGasPiping", "_Gases", 1, col0 + colDx * 1, 1670f, cw, ch, "GasPiping", "basic:20",
                "InsulatedGasConduit~隔热气体管道~|GasVentHighPressure~高压排气口~");
            AddNode(g, "PressureManagement", "_Gases", 1, col0 + colDx * 1, 1822f, cw, ch, "GasPiping", "basic:20",
                "GasPermeableMembrane~透气砖~|ManualPressureDoor~手动气闸~|GasValve~气体调节阀~");
            AddNode(g, "ImprovedOxygen", "_Gases", 2, col0 + colDx * 2, 1670f, cw, ch, "ImprovedGasPiping", "basic:30,advanced:20",
                "Electrolyzer~电解器~|RustDeoxidizer~铁锈脱氧机~");
            AddNode(g, "DirectedAirStreams", "_Gases", 2, col0 + colDx * 2, 1822f, cw, ch, "PressureManagement", "basic:30,advanced:20",
                "AirFilter~空气净化器~|CO2Scrubber~碳素脱离器~|PressureDoor~机械气闸~");
            AddNode(g, "TemperatureModulation", "_Gases", 3, col0 + colDx * 3, 1670f, cw, ch, "ImprovedOxygen", "basic:35,advanced:30",
                "InsulationTile~隔热砖~|SpaceHeater~空间加热器~");
            AddNode(g, "Suits", "_Gases", 3, col0 + colDx * 3, 1822f, cw, ch, "DirectedAirStreams", "basic:35,advanced:30",
                "SuitLocker~气压服存放柜~|SuitMarker~气压服检查站~");
            AddNode(g, "HVAC", "_Gases", 4, col0 + colDx * 4, 1670f, cw, ch, "TemperatureModulation", "basic:40,advanced:50,orbital:20",
                "GasConditioner~气体调节器~|GasConduitRadiant~导热气体管道~|GasReservoir~储气库~");
            AddNode(g, "TravelTubes", "_Gases", 4, col0 + colDx * 4, 1822f, cw, ch, "Suits", "basic:40,advanced:50,orbital:20",
                "TravelTubeEntrance~运载管道入口~|TravelTube~运载管道~");

            // Band 5: Liquids
            AddCat(g, "_Liquids", 0f, 1996f, 1860f, 326f);
            AddNode(g, "LiquidPiping", "_Liquids", 0, col0 + colDx * 0, 2086f, cw, ch, "", "basic:15",
                "LiquidConduit~液体管道~|LiquidPump~液泵~|LiquidVent~排液口~");
            AddNode(g, "ImprovedLiquidPiping", "_Liquids", 1, col0 + colDx * 1, 2010f, cw, ch, "LiquidPiping", "basic:20",
                "InsulatedLiquidConduit~隔热液体管道~|LiquidReservoir~储液库~");
            AddNode(g, "SanitationSciences", "_Liquids", 1, col0 + colDx * 1, 2162f, cw, ch, "LiquidPiping", "basic:20",
                "FlushToilet~抽水马桶~|WashSink~洗手池~|MeshTile~网孔砖~");
            AddNode(g, "LiquidFiltering", "_Liquids", 2, col0 + colDx * 2, 2010f, cw, ch, "ImprovedLiquidPiping", "basic:30,advanced:20",
                "OreScrubber~矿石洗涤器~|Desalinator~脱盐器~");
            AddNode(g, "Distillation", "_Liquids", 2, col0 + colDx * 2, 2162f, cw, ch, "SanitationSciences", "basic:30,advanced:20",
                "AlgaeDistillery~藻类蒸馏器~|WaterPurifier~净水器~|EthanolDistillery~乙醇蒸馏器~");
            AddNode(g, "LiquidTemperature", "_Liquids", 3, col0 + colDx * 3, 2010f, cw, ch, "LiquidFiltering", "basic:35,advanced:30",
                "LiquidConditioner~液温调节器~|LiquidConduitRadiant~导热液体管道~|LiquidHeater~液体加热器~");
            AddNode(g, "AdvancedFiltration", "_Liquids", 3, col0 + colDx * 3, 2162f, cw, ch, "Distillation", "basic:35,advanced:30",
                "GasFilter~气体筛选器~|LiquidFilter~液体筛选器~");
            AddNode(g, "Catalytics", "_Liquids", 4, col0 + colDx * 4, 2010f, cw, ch, "LiquidTemperature", "basic:50,advanced:70,orbital:40",
                "OxyliteRefinery~氧石精炼炉~|SupermaterialRefinery~分子熔炉~");

            // Band 6: Automation
            AddCat(g, "_Automation", 0f, 2336f, 1860f, 168f);
            AddNode(g, "LogicControl", "_Automation", 0, col0 + colDx * 0, 2354f, cw, ch, "", "basic:15",
                "LogicWire~信号线~|LogicWireBridge~信号线桥~|LogicDuplicantSensor~复制人运动传感器~");
            AddNode(g, "GenericSensors", "_Automation", 1, col0 + colDx * 1, 2354f, cw, ch, "LogicControl", "basic:20",
                "LogicGateNOT~非门~|LogicPressureSensorGas~气压传感器~");
            AddNode(g, "LogicCircuits", "_Automation", 2, col0 + colDx * 2, 2354f, cw, ch, "GenericSensors", "basic:30,advanced:20",
                "LogicGateAND~与门~|LogicGateOR~或门~|LogicGateBUFFER~缓冲门~|LogicGateFILTER~过滤门~");
            AddNode(g, "ParallelAutomation", "_Automation", 3, col0 + colDx * 3, 2354f, cw, ch, "LogicCircuits", "basic:35,advanced:30",
                "LogicRibbon~信号线组~|LogicRibbonBridge~信号线组桥~");
            AddNode(g, "DupeTrafficControl", "_Automation", 4, col0 + colDx * 4, 2354f, cw, ch, "ParallelAutomation", "basic:40,advanced:50,orbital:20",
                "LogicGateXOR~异或门~|Checkpoint~复制人检查站~|ArcadeMachine~游戏机台~");

            // Band 7: Decor & Medicine
            AddCat(g, "_Decor", 0f, 2518f, 1860f, 326f);
            AddNode(g, "InteriorDecor", "_Decor", 0, col0 + colDx * 0, 2532f, cw, ch, "", "basic:15",
                "FlowerVase~花盆~|FloorLamp~电灯~|CeilingLight~吸顶灯~");
            AddNode(g, "Artistry", "_Decor", 1, col0 + colDx * 1, 2532f, cw, ch, "InteriorDecor", "basic:20",
                "FlowerVaseHanging~垂吊花盆~|Sculpture~大型雕塑块~|ItemPedestal~基座~");
            AddNode(g, "Clothing", "_Decor", 2, col0 + colDx * 2, 2532f, cw, ch, "Artistry", "basic:30,advanced:20",
                "ClothingAlterationStation~时装翻新器~|CarpetTile~地毯砖~");
            AddNode(g, "Luxury", "_Decor", 3, col0 + colDx * 3, 2532f, cw, ch, "Clothing", "basic:35,advanced:30",
                "LuxuryBed~舒适的床~|PlasticTile~塑料砖~");
            AddNode(g, "MedicineI", "_Medicine", 0, col0 + colDx * 0, 2684f, cw, ch, "", "basic:15",
                "Apothecary~配药桌~");
            AddNode(g, "MedicineII", "_Medicine", 1, col0 + colDx * 1, 2684f, cw, ch, "MedicineI", "basic:20",
                "DoctorStation~医务站~|WashStation~洗手消毒站~");
            AddNode(g, "MedicineIII", "_Medicine", 2, col0 + colDx * 2, 2684f, cw, ch, "MedicineII", "basic:30,advanced:20",
                "AdvancedDoctorStation~病诊站~");
            AddNode(g, "MedicineIV", "_Medicine", 3, col0 + colDx * 3, 2684f, cw, ch, "MedicineIII", "basic:40,advanced:50",
                "HotTub~热水浴缸~");

            return g;
        }

        static void AddRType(TechGraphData g, string id, string zh, string en, int rgb)
        {
            TechResearchTypeInfo rt = new TechResearchTypeInfo
            {
                Id = id,
                Name = TrainerL10n.IsEnglish ? en : zh,
                ColorRgb = rgb
            };
            g.ResearchTypes.Add(rt);
            g.ResearchTypesById[id] = rt;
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
                for (int i = 0; i < parts.Length; i++)
                {
                    string raw = parts[i].Trim();
                    TechUnlockedItem ui = new TechUnlockedItem();
                    int t1 = raw.IndexOf('~');
                    if (t1 >= 0)
                    {
                        ui.Id = raw.Substring(0, t1).Trim();
                        int t2 = raw.IndexOf('~', t1 + 1);
                        if (t2 >= 0)
                        {
                            ui.Name = raw.Substring(t1 + 1, t2 - t1 - 1).Trim();
                            ui.DlcTag = raw.Substring(t2 + 1).Trim();
                        }
                        else ui.Name = raw.Substring(t1 + 1).Trim();
                    }
                    else ui.Name = raw;
                    n.UnlockedItemList.Add(ui);
                    n.UnlockedItems.Add(ui.DisplayName());
                }
            }
            g.Nodes.Add(n);
            g.ById[n.Id] = n;
        }
    }
}
