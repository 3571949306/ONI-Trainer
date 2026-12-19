using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed class ModDupeProfile
    {
        public string Name = "全能开局";
        public string Model = "standard"; // standard | bionic
        public readonly Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Aptitudes = new List<string>();
        public readonly List<string> Traits = new List<string>();
        public string StressTrait = "";
        public string JoyTrait = "";

        public string EncodePayloadBase64()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("m=").Append(string.Equals(Model, "bionic", StringComparison.OrdinalIgnoreCase) ? "bionic" : "standard").Append('\n');
            StringBuilder aSb = new StringBuilder();
            foreach (KeyValuePair<string, int> kv in Attrs)
            {
                int val = Math.Max(0, Math.Min(99, kv.Value));
                if (aSb.Length > 0) aSb.Append(',');
                aSb.Append(kv.Key).Append(':').Append(val.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append("a=").Append(aSb.ToString()).Append('\n');
            if (Aptitudes.Count > 0) sb.Append("p=").Append(string.Join(",", Aptitudes.ToArray())).Append('\n');
            if (Traits.Count > 0) sb.Append("t=").Append(string.Join(",", Traits.ToArray())).Append('\n');
            if (!string.IsNullOrEmpty(StressTrait)) sb.Append("s=").Append(StressTrait).Append('\n');
            if (!string.IsNullOrEmpty(JoyTrait)) sb.Append("j=").Append(JoyTrait).Append('\n');
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public ModDupeProfile Clone()
        {
            ModDupeProfile c = new ModDupeProfile
            {
                Name = Name,
                Model = Model,
                StressTrait = StressTrait,
                JoyTrait = JoyTrait
            };
            foreach (KeyValuePair<string, int> kv in Attrs) c.Attrs[kv.Key] = kv.Value;
            c.Aptitudes.AddRange(Aptitudes);
            c.Traits.AddRange(Traits);
            return c;
        }
    }

    public sealed class ModFavoriteSeed
    {
        public string ClusterPath = "";
        public string ClusterName = "";
        public int Seed;
        public string Note = "";
        public string TraitsSummary = "";
    }

    public sealed class ModSavePlanBinding
    {
        public string SaveKey = "";
        public string Mode = "preset"; // "preset" | "save"
        public string PresetName = "";
    }

    public sealed class ModResearchPlan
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
    }

    public sealed class ModSnapshotInfo
    {
        public string FileName = "";
        public string FullPath = "";
        public System.DateTime CreatedAt;
        public long SizeBytes;
        public string Note = "";
    }

    public static class ModStorage
    {
        public static readonly string[,] DupeAttrDefs = new string[,]
        {
            { "Construction", "建造" },
            { "Digging", "挖掘" },
            { "Machinery", "机械" },
            { "Athletics", "运动" },
            { "Learning", "科学" },
            { "Cooking", "烹饪" },
            { "Caring", "医疗" },
            { "Strength", "力量" },
            { "Art", "创作" },
            { "Botanist", "农业" },
            { "Ranching", "畜牧" },
            { "SpaceNavigation", "驾驶" }
        };

        static string s_dataRoot;
        static string s_snapshotsDir;
        static string s_cacheDir;
        static string s_exportsDir;
        static bool s_loaded;

        public static float UiScale = 0f; // 0 = auto
        public static float IdleOpacity = 0.42f;
        public static float HoverOpacity = 0.92f;
        public static bool PopFxEnabled = true;
        public static bool HotkeysEnabled = true;
        public static float CapsuleX = -1f;
        public static float CapsuleY = 8f;
        public static float MainX = 56f;
        public static float MainY = 54f;
        public static float InfoX = -1f;
        public static float InfoY = 90f;
        public static float GeyserX = -1f;
        public static float GeyserY = 390f;
        public static float GasX = 110f;
        public static float GasY = 72f;
        public static float MapX = 140f;
        public static float MapY = 88f;
        public static float AutoX = 170f;
        public static float AutoY = 104f;
        public static float TechTreeX = 80f;
        public static float TechTreeY = 48f;
        public static bool GuideDismissed;
        public static float GuideX = -1f;
        public static float GuideY = -1f;

        public static bool ShowGeyserTracker;
        public static bool ShowInfoCard;
        public static bool ShowGasOverlay;
        public static bool ShowMapOverlay;
        public static bool ShowAutoOverlay;

        // Saved continuous & duplicant helper toggles (restored automatically on save enter)
        public static float SavedStressCap = -1f;
        public static int SavedMoraleBoost = -1;
        public static float SavedMoraleExp = -1f;
        public static float SavedWorkSpeed;
        public static int SavedSurvivalMask;
        public static bool SavedPrintPodLock;

        // Research plans (preset mode + per-save isolated save mode)
        public static bool ResearchQueueAutoEnabled = true;
        public static string ResearchActiveMode = "preset"; // "preset" | "save"
        public static string ActiveResearchPlanName = "";
        public static readonly List<ModResearchPlan> ResearchPlans = new List<ModResearchPlan>();
        public static readonly Dictionary<string, ModSavePlanBinding> SaveResearchBindings = new Dictionary<string, ModSavePlanBinding>(StringComparer.OrdinalIgnoreCase);
        static readonly System.DateTime s_unixEpoch = new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc);
        public static long NowUnixUtc() { return (long)(System.DateTime.UtcNow - s_unixEpoch).TotalSeconds; }

        public static bool NoManualEnabled;
        public static bool NoManualSweeperOnly = true;
        public static bool NoManualProtectUrgent = true;
        public static bool NoManualCancelActive = true;
        public static bool NoManualBlockAll;
        public static readonly HashSet<string> NoManualBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static readonly HashSet<string> NoManualWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool EffSupplyEnabled;
        public static int EffRefillPct = 30;
        public static int EffLowPct = 15;
        public static int EffHystPct = 10;
        public static int EffPriorityBoost = 15;
        public static bool EffMergeDup = true;
        public static readonly HashSet<string> EffExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static readonly HashSet<string> FavoriteElements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static readonly List<ModDupeProfile> Profiles = new List<ModDupeProfile>();
        public static string DefaultProfileName = "";
        public static readonly List<ModFavoriteSeed> FavoriteSeeds = new List<ModFavoriteSeed>();

        static void ResetDefaults()
        {
            NoManualBlocked.Clear();
            NoManualBlocked.Add("SolidConduitInbox");
            NoManualBlocked.Add("StorageLocker");
            NoManualBlocked.Add("StorageLockerSmart");
            NoManualWhitelist.Clear();
            EffExcluded.Clear();

            FavoriteElements.Clear();
            string[] defElems = new string[]
            {
                "Oxygen", "ContaminatedOxygen", "Hydrogen", "Methane", "CarbonDioxide", "ChlorineGas",
                "Water", "DirtyWater", "SaltWater", "CrudeOil", "Ethanol", "SandStone", "Granite", "IgneousRock", "Obsidian", "Copper", "Iron", "Gold"
            };
            for (int i = 0; i < defElems.Length; i++) FavoriteElements.Add(defElems[i]);

            Profiles.Clear();
            ModDupeProfile p1 = new ModDupeProfile { Name = "全能主力 (10全属性)", Model = "standard" };
            for (int i = 0; i < DupeAttrDefs.GetLength(0); i++) p1.Attrs[DupeAttrDefs[i, 0]] = 10;
            p1.Traits.Add("EarlyBird");
            p1.Traits.Add("QuickLearner");
            Profiles.Add(p1);

            ModDupeProfile p2 = new ModDupeProfile { Name = "基建挖建 (高挖建跑)", Model = "standard" };
            p2.Attrs["Construction"] = 14;
            p2.Attrs["Digging"] = 14;
            p2.Attrs["Athletics"] = 12;
            p2.Attrs["Strength"] = 10;
            p2.Traits.Add("MoleHands");
            p2.Traits.Add("FastLearner");
            Profiles.Add(p2);

            ModDupeProfile p3 = new ModDupeProfile { Name = "仿生精锐 (DLC3)", Model = "bionic" };
            p3.Attrs["Construction"] = 12;
            p3.Attrs["Digging"] = 12;
            p3.Attrs["Machinery"] = 12;
            p3.Attrs["SpaceNavigation"] = 10;
            Profiles.Add(p3);

            DefaultProfileName = p1.Name;

            ResearchPlans.Clear();
            SaveResearchBindings.Clear();
            ResearchActiveMode = "preset";
            long now = NowUnixUtc();
            ModResearchPlan rp1 = new ModResearchPlan { Name = "眼冒金星 · 推荐开局", DlcScope = "exp1", Mode = "preset", LastUsedUtc = now };
            rp1.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "InteriorDecor", "LogicControl", "SolidTransport", "Smelting", "NuclearResearch"
            });
            ResearchPlans.Add(rp1);
            ModResearchPlan rp2 = new ModResearchPlan { Name = "本体 · 经典开局", DlcScope = "base", Mode = "preset", LastUsedUtc = now };
            rp2.TechIds.AddRange(new string[]
            {
                "FarmingTech", "PowerRegulation", "LiquidPiping", "SanitationSciences",
                "GasPiping", "ImprovedOxygen", "AdvancedResearch", "PressureManagement",
                "SmartStorage", "FineDining", "Combustion", "BasicRefinement",
                "InteriorDecor", "LogicControl", "SolidTransport", "Smelting"
            });
            ResearchPlans.Add(rp2);
            ActiveResearchPlanName = rp1.Name;
        }

        public static List<ModResearchPlan> GetResearchPresets()
        {
            EnsureLoaded();
            List<ModResearchPlan> res = new List<ModResearchPlan>();
            for (int i = 0; i < ResearchPlans.Count; i++)
                if (!ResearchPlans[i].IsSaveMode) res.Add(ResearchPlans[i]);
            return res;
        }

        public static List<ModResearchPlan> GetSaveResearchPlans()
        {
            EnsureLoaded();
            List<ModResearchPlan> res = new List<ModResearchPlan>();
            for (int i = 0; i < ResearchPlans.Count; i++)
                if (ResearchPlans[i].IsSaveMode) res.Add(ResearchPlans[i]);
            res.Sort((a, b) => b.LastUsedUtc.CompareTo(a.LastUsedUtc));
            return res;
        }

        public static ModResearchPlan GetActiveResearchPlan()
        {
            EnsureLoaded();
            for (int i = 0; i < ResearchPlans.Count; i++)
                if (!ResearchPlans[i].IsSaveMode && string.Equals(ResearchPlans[i].Name, ActiveResearchPlanName, StringComparison.OrdinalIgnoreCase))
                    return ResearchPlans[i];
            for (int i = 0; i < ResearchPlans.Count; i++)
                if (!ResearchPlans[i].IsSaveMode) return ResearchPlans[i];
            return ResearchPlans.Count > 0 ? ResearchPlans[0] : null;
        }

        public static ModResearchPlan GetOrCreateSaveResearchPlan(string saveKey, string saveName, string savePath, string dlcScope, bool createIfMissing)
        {
            if (string.IsNullOrEmpty(saveKey)) return null;
            EnsureLoaded();
            for (int i = 0; i < ResearchPlans.Count; i++)
            {
                ModResearchPlan p = ResearchPlans[i];
                if (p.IsSaveMode && string.Equals(p.SaveKey, saveKey, StringComparison.OrdinalIgnoreCase))
                {
                    bool changed = false;
                    if (!string.IsNullOrEmpty(saveName) && !string.Equals(p.Name, saveName, StringComparison.Ordinal)) { p.Name = saveName; changed = true; }
                    if (!string.IsNullOrEmpty(savePath) && !string.Equals(p.SavePath, savePath, StringComparison.OrdinalIgnoreCase)) { p.SavePath = savePath; changed = true; }
                    long now = NowUnixUtc();
                    if (now - p.LastUsedUtc > 60) { p.LastUsedUtc = now; changed = true; }
                    if (changed) Save();
                    return p;
                }
            }
            if (!createIfMissing) return null;
            ModResearchPlan np = new ModResearchPlan
            {
                Name = string.IsNullOrEmpty(saveName) ? saveKey : saveName,
                DlcScope = string.IsNullOrEmpty(dlcScope) ? "exp1" : dlcScope,
                Mode = "save",
                SaveKey = saveKey,
                SavePath = savePath ?? "",
                LastUsedUtc = NowUnixUtc()
            };
            ResearchPlans.Add(np);
            Save();
            return np;
        }

        public static string GetSaveResearchMode(string saveKey)
        {
            if (string.IsNullOrEmpty(saveKey)) return "preset";
            EnsureLoaded();
            ModSavePlanBinding b;
            if (SaveResearchBindings.TryGetValue(saveKey, out b) && b != null)
                return string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset";
            return "preset";
        }

        public static void SetSaveResearchMode(string saveKey, bool useSaveMode, string presetName)
        {
            if (string.IsNullOrEmpty(saveKey)) return;
            EnsureLoaded();
            ModSavePlanBinding b;
            if (!SaveResearchBindings.TryGetValue(saveKey, out b) || b == null)
            {
                b = new ModSavePlanBinding { SaveKey = saveKey };
                SaveResearchBindings[saveKey] = b;
            }
            b.Mode = useSaveMode ? "save" : "preset";
            if (!string.IsNullOrEmpty(presetName)) b.PresetName = presetName;
            ResearchActiveMode = b.Mode;
            Save();
        }

        public static ModResearchPlan GetEffectiveResearchPlan(string saveKey)
        {
            EnsureLoaded();
            if (!string.IsNullOrEmpty(saveKey))
            {
                ModSavePlanBinding b;
                if (SaveResearchBindings.TryGetValue(saveKey, out b) && b != null)
                {
                    if (string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
                    {
                        ModResearchPlan sp = GetOrCreateSaveResearchPlan(saveKey, null, null, null, false);
                        if (sp != null) return sp;
                    }
                    else if (!string.IsNullOrEmpty(b.PresetName))
                    {
                        for (int i = 0; i < ResearchPlans.Count; i++)
                            if (!ResearchPlans[i].IsSaveMode && string.Equals(ResearchPlans[i].Name, b.PresetName, StringComparison.OrdinalIgnoreCase))
                                return ResearchPlans[i];
                    }
                }
            }
            return GetActiveResearchPlan();
        }

        public static bool DeleteSaveResearchPlan(string saveKey)
        {
            if (string.IsNullOrEmpty(saveKey)) return false;
            EnsureLoaded();
            bool removed = false;
            for (int i = ResearchPlans.Count - 1; i >= 0; i--)
            {
                if (ResearchPlans[i].IsSaveMode && string.Equals(ResearchPlans[i].SaveKey, saveKey, StringComparison.OrdinalIgnoreCase))
                {
                    ResearchPlans.RemoveAt(i);
                    removed = true;
                }
            }
            ModSavePlanBinding b;
            if (SaveResearchBindings.TryGetValue(saveKey, out b) && b != null && string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
            {
                b.Mode = "preset";
                removed = true;
            }
            if (removed) Save();
            return removed;
        }

        public static bool IsSaveFileMissing(ModResearchPlan p)
        {
            if (p == null || !p.IsSaveMode || string.IsNullOrEmpty(p.SavePath)) return false;
            try { return !File.Exists(p.SavePath); }
            catch { return false; }
        }

        public static int CleanupSaveResearchPlans(string currentSaveKey, bool onlyEmptyOrMissing)
        {
            EnsureLoaded();
            int removed = 0;
            for (int i = ResearchPlans.Count - 1; i >= 0; i--)
            {
                ModResearchPlan p = ResearchPlans[i];
                if (!p.IsSaveMode) continue;
                bool isCur = !string.IsNullOrEmpty(currentSaveKey) && string.Equals(p.SaveKey, currentSaveKey, StringComparison.OrdinalIgnoreCase);
                if (isCur) continue;
                if (onlyEmptyOrMissing && p.TechIds.Count > 0 && !IsSaveFileMissing(p)) continue;
                ResearchPlans.RemoveAt(i);
                ModSavePlanBinding b;
                if (SaveResearchBindings.TryGetValue(p.SaveKey, out b) && b != null && string.Equals(b.Mode, "save", StringComparison.OrdinalIgnoreCase))
                    b.Mode = "preset";
                removed++;
            }
            if (removed > 0) Save();
            return removed;
        }

        public static string DataRoot
        {
            get
            {
                if (string.IsNullOrEmpty(s_dataRoot)) ResolveDirectories();
                return s_dataRoot;
            }
        }

        public static string SnapshotsDir
        {
            get
            {
                if (string.IsNullOrEmpty(s_snapshotsDir)) ResolveDirectories();
                return s_snapshotsDir;
            }
        }

        public static string CacheDir
        {
            get
            {
                if (string.IsNullOrEmpty(s_cacheDir)) ResolveDirectories();
                return s_cacheDir;
            }
        }

        public static string ExportsDir
        {
            get
            {
                if (string.IsNullOrEmpty(s_exportsDir)) ResolveDirectories();
                return s_exportsDir;
            }
        }

        static void ResolveDirectories()
        {
            string baseDir = null;
            try
            {
                string modsDir = KMod.Manager.GetDirectory();
                if (!string.IsNullOrEmpty(modsDir))
                {
                    string trimmed = modsDir.TrimEnd('\\', '/');
                    string parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrEmpty(parent)) baseDir = parent;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(baseDir))
                baseDir = !string.IsNullOrEmpty(ModEntry.ModPath) ? ModEntry.ModPath : AppDomain.CurrentDomain.BaseDirectory;

            s_dataRoot = Path.Combine(baseDir, "ONITrainerMod");
            s_snapshotsDir = Path.Combine(s_dataRoot, "snapshots");
            s_cacheDir = Path.Combine(s_dataRoot, "cache");
            s_exportsDir = Path.Combine(s_dataRoot, "exports");

            try
            {
                Directory.CreateDirectory(s_dataRoot);
                Directory.CreateDirectory(s_snapshotsDir);
                Directory.CreateDirectory(s_cacheDir);
                Directory.CreateDirectory(s_exportsDir);
            }
            catch { }
        }

        public static void EnsureLoaded()
        {
            if (s_loaded) return;
            s_loaded = true;
            ResetDefaults();
            string dir = DataRoot;
            string path = Path.Combine(dir, "settings.ini");
            string bak = path + ".bak";
            string tmp = path + ".tmp";
            string readPath = null;
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 0) readPath = path;
                else if (File.Exists(bak) && new FileInfo(bak).Length > 0) readPath = bak;
                else if (File.Exists(tmp) && new FileInfo(tmp).Length > 0) readPath = tmp;
            }
            catch { }
            if (string.IsNullOrEmpty(readPath)) return;

            try
            {
                string[] lines = File.ReadAllLines(readPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = (lines[i] ?? "").Trim();
                    if (ln.Length == 0 || ln[0] == '#' || ln[0] == ';') continue;
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq).Trim();
                    string v = ln.Substring(eq + 1).Trim();

                    if (string.Equals(k, "UiScale", StringComparison.OrdinalIgnoreCase)) UiScale = ParseFloat(v, UiScale, 0f, 1.8f);
                    else if (string.Equals(k, "IdleOpacity", StringComparison.OrdinalIgnoreCase)) IdleOpacity = ParseFloat(v, IdleOpacity, 0.15f, 1f);
                    else if (string.Equals(k, "HoverOpacity", StringComparison.OrdinalIgnoreCase)) HoverOpacity = ParseFloat(v, HoverOpacity, 0.3f, 1f);
                    else if (string.Equals(k, "PopFxEnabled", StringComparison.OrdinalIgnoreCase)) PopFxEnabled = v == "1";
                    else if (string.Equals(k, "HotkeysEnabled", StringComparison.OrdinalIgnoreCase)) HotkeysEnabled = v == "1";
                    else if (string.Equals(k, "CapsuleX", StringComparison.OrdinalIgnoreCase)) CapsuleX = ParseFloat(v, CapsuleX, -2000f, 10000f);
                    else if (string.Equals(k, "CapsuleY", StringComparison.OrdinalIgnoreCase)) CapsuleY = ParseFloat(v, CapsuleY, -2000f, 10000f);
                    else if (string.Equals(k, "MainX", StringComparison.OrdinalIgnoreCase)) MainX = ParseFloat(v, MainX, -2000f, 10000f);
                    else if (string.Equals(k, "MainY", StringComparison.OrdinalIgnoreCase)) MainY = ParseFloat(v, MainY, -2000f, 10000f);
                    else if (string.Equals(k, "InfoX", StringComparison.OrdinalIgnoreCase)) InfoX = ParseFloat(v, InfoX, -2000f, 10000f);
                    else if (string.Equals(k, "InfoY", StringComparison.OrdinalIgnoreCase)) InfoY = ParseFloat(v, InfoY, -2000f, 10000f);
                    else if (string.Equals(k, "GeyserX", StringComparison.OrdinalIgnoreCase)) GeyserX = ParseFloat(v, GeyserX, -2000f, 10000f);
                    else if (string.Equals(k, "GeyserY", StringComparison.OrdinalIgnoreCase)) GeyserY = ParseFloat(v, GeyserY, -2000f, 10000f);
                    else if (string.Equals(k, "GasX", StringComparison.OrdinalIgnoreCase)) GasX = ParseFloat(v, GasX, -2000f, 10000f);
                    else if (string.Equals(k, "GasY", StringComparison.OrdinalIgnoreCase)) GasY = ParseFloat(v, GasY, -2000f, 10000f);
                    else if (string.Equals(k, "MapX", StringComparison.OrdinalIgnoreCase)) MapX = ParseFloat(v, MapX, -2000f, 10000f);
                    else if (string.Equals(k, "MapY", StringComparison.OrdinalIgnoreCase)) MapY = ParseFloat(v, MapY, -2000f, 10000f);
                    else if (string.Equals(k, "AutoX", StringComparison.OrdinalIgnoreCase)) AutoX = ParseFloat(v, AutoX, -2000f, 10000f);
                    else if (string.Equals(k, "AutoY", StringComparison.OrdinalIgnoreCase)) AutoY = ParseFloat(v, AutoY, -2000f, 10000f);
                    else if (string.Equals(k, "TechTreeX", StringComparison.OrdinalIgnoreCase)) TechTreeX = ParseFloat(v, TechTreeX, -2000f, 10000f);
                    else if (string.Equals(k, "TechTreeY", StringComparison.OrdinalIgnoreCase)) TechTreeY = ParseFloat(v, TechTreeY, -2000f, 10000f);
                    else if (string.Equals(k, "SavedStressCap", StringComparison.OrdinalIgnoreCase)) SavedStressCap = ParseFloat(v, -1f, -1f, 100f);
                    else if (string.Equals(k, "SavedMoraleBoost", StringComparison.OrdinalIgnoreCase)) SavedMoraleBoost = ParseInt(v, -1, -1, 100);
                    else if (string.Equals(k, "SavedMoraleExp", StringComparison.OrdinalIgnoreCase)) SavedMoraleExp = ParseFloat(v, -1f, -1f, 100f);
                    else if (string.Equals(k, "SavedWorkSpeed", StringComparison.OrdinalIgnoreCase)) SavedWorkSpeed = ParseFloat(v, 0f, 0f, 500f);
                    else if (string.Equals(k, "SavedSurvivalMask", StringComparison.OrdinalIgnoreCase)) SavedSurvivalMask = ParseInt(v, 0, 0, 31);
                    else if (string.Equals(k, "SavedPrintPodLock", StringComparison.OrdinalIgnoreCase)) SavedPrintPodLock = v == "1";
                    else if (string.Equals(k, "ResearchQueueAutoEnabled", StringComparison.OrdinalIgnoreCase)) ResearchQueueAutoEnabled = v == "1";
                    else if (string.Equals(k, "ResearchActiveMode", StringComparison.OrdinalIgnoreCase)) ResearchActiveMode = string.Equals(v, "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset";
                    else if (string.Equals(k, "ActiveResearchPlanName", StringComparison.OrdinalIgnoreCase)) ActiveResearchPlanName = FromB64(v);
                    else if (string.Equals(k, "ResearchPlansB64", StringComparison.OrdinalIgnoreCase)) LoadResearchPlansB64(v);
                    else if (string.Equals(k, "SaveResearchBindsB64", StringComparison.OrdinalIgnoreCase)) LoadSaveResearchBindsB64(v);
                    else if (string.Equals(k, "GuideDismissed", StringComparison.OrdinalIgnoreCase)) GuideDismissed = v == "1";
                    else if (string.Equals(k, "GuideX", StringComparison.OrdinalIgnoreCase)) GuideX = ParseFloat(v, GuideX, -2000f, 10000f);
                    else if (string.Equals(k, "GuideY", StringComparison.OrdinalIgnoreCase)) GuideY = ParseFloat(v, GuideY, -2000f, 10000f);
                    else if (string.Equals(k, "ShowGeyserTracker", StringComparison.OrdinalIgnoreCase)) ShowGeyserTracker = v == "1";
                    else if (string.Equals(k, "ShowInfoCard", StringComparison.OrdinalIgnoreCase)) ShowInfoCard = v == "1";
                    else if (string.Equals(k, "ShowGasOverlay", StringComparison.OrdinalIgnoreCase)) ShowGasOverlay = v == "1";
                    else if (string.Equals(k, "ShowMapOverlay", StringComparison.OrdinalIgnoreCase)) ShowMapOverlay = v == "1";
                    else if (string.Equals(k, "ShowAutoOverlay", StringComparison.OrdinalIgnoreCase)) ShowAutoOverlay = v == "1";
                    else if (string.Equals(k, "NoManualEnabled", StringComparison.OrdinalIgnoreCase)) NoManualEnabled = v == "1";
                    else if (string.Equals(k, "NoManualSweeperOnly", StringComparison.OrdinalIgnoreCase)) NoManualSweeperOnly = v == "1";
                    else if (string.Equals(k, "NoManualProtectUrgent", StringComparison.OrdinalIgnoreCase)) NoManualProtectUrgent = v == "1";
                    else if (string.Equals(k, "NoManualCancelActive", StringComparison.OrdinalIgnoreCase)) NoManualCancelActive = v == "1";
                    else if (string.Equals(k, "NoManualBlockAll", StringComparison.OrdinalIgnoreCase)) NoManualBlockAll = v == "1";
                    else if (string.Equals(k, "NoManualBlocked", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, NoManualBlocked);
                    else if (string.Equals(k, "NoManualWhitelist", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, NoManualWhitelist);
                    else if (string.Equals(k, "EffSupplyEnabled", StringComparison.OrdinalIgnoreCase)) EffSupplyEnabled = v == "1";
                    else if (string.Equals(k, "EffRefillPct", StringComparison.OrdinalIgnoreCase)) EffRefillPct = ParseInt(v, EffRefillPct, 5, 80);
                    else if (string.Equals(k, "EffLowPct", StringComparison.OrdinalIgnoreCase)) EffLowPct = ParseInt(v, EffLowPct, 5, 50);
                    else if (string.Equals(k, "EffHystPct", StringComparison.OrdinalIgnoreCase)) EffHystPct = ParseInt(v, EffHystPct, 5, 30);
                    else if (string.Equals(k, "EffPriorityBoost", StringComparison.OrdinalIgnoreCase)) EffPriorityBoost = ParseInt(v, EffPriorityBoost, 5, 50);
                    else if (string.Equals(k, "EffMergeDup", StringComparison.OrdinalIgnoreCase)) EffMergeDup = v == "1";
                    else if (string.Equals(k, "EffExcluded", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, EffExcluded);
                    else if (string.Equals(k, "FavoriteElements", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, FavoriteElements);
                    else if (string.Equals(k, "DefaultProfileName", StringComparison.OrdinalIgnoreCase)) DefaultProfileName = FromB64(v);
                    else if (string.Equals(k, "ProfilesB64", StringComparison.OrdinalIgnoreCase)) LoadProfilesB64(v);
                    else if (string.Equals(k, "FavoriteSeedsB64", StringComparison.OrdinalIgnoreCase)) LoadSeedsB64(v);
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                string path = Path.Combine(DataRoot, "settings.ini");
                StringBuilder sb = new StringBuilder(2048);
                sb.AppendLine("UiScale=" + UiScale.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("IdleOpacity=" + IdleOpacity.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("HoverOpacity=" + HoverOpacity.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("PopFxEnabled=" + (PopFxEnabled ? "1" : "0"));
                sb.AppendLine("HotkeysEnabled=" + (HotkeysEnabled ? "1" : "0"));
                sb.AppendLine("CapsuleX=" + CapsuleX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("CapsuleY=" + CapsuleY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MainX=" + MainX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MainY=" + MainY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("InfoX=" + InfoX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("InfoY=" + InfoY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GeyserX=" + GeyserX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GeyserY=" + GeyserY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GasX=" + GasX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GasY=" + GasY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MapX=" + MapX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MapY=" + MapY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("AutoX=" + AutoX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("AutoY=" + AutoY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("TechTreeX=" + TechTreeX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("TechTreeY=" + TechTreeY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SavedStressCap=" + SavedStressCap.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SavedMoraleBoost=" + SavedMoraleBoost.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("SavedMoraleExp=" + SavedMoraleExp.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SavedWorkSpeed=" + SavedWorkSpeed.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SavedSurvivalMask=" + SavedSurvivalMask.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("SavedPrintPodLock=" + (SavedPrintPodLock ? "1" : "0"));
                sb.AppendLine("ResearchQueueAutoEnabled=" + (ResearchQueueAutoEnabled ? "1" : "0"));
                sb.AppendLine("ResearchActiveMode=" + (ResearchActiveMode ?? "preset"));
                sb.AppendLine("ActiveResearchPlanName=" + ToB64(ActiveResearchPlanName ?? ""));
                sb.AppendLine("ResearchPlansB64=" + SaveResearchPlansB64());
                sb.AppendLine("SaveResearchBindsB64=" + SaveSaveResearchBindsB64());
                sb.AppendLine("GuideDismissed=" + (GuideDismissed ? "1" : "0"));
                sb.AppendLine("GuideX=" + GuideX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GuideY=" + GuideY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ShowGeyserTracker=" + (ShowGeyserTracker ? "1" : "0"));
                sb.AppendLine("ShowInfoCard=" + (ShowInfoCard ? "1" : "0"));
                sb.AppendLine("ShowGasOverlay=" + (ShowGasOverlay ? "1" : "0"));
                sb.AppendLine("ShowMapOverlay=" + (ShowMapOverlay ? "1" : "0"));
                sb.AppendLine("ShowAutoOverlay=" + (ShowAutoOverlay ? "1" : "0"));

                sb.AppendLine("NoManualEnabled=" + (NoManualEnabled ? "1" : "0"));
                sb.AppendLine("NoManualSweeperOnly=" + (NoManualSweeperOnly ? "1" : "0"));
                sb.AppendLine("NoManualProtectUrgent=" + (NoManualProtectUrgent ? "1" : "0"));
                sb.AppendLine("NoManualCancelActive=" + (NoManualCancelActive ? "1" : "0"));
                sb.AppendLine("NoManualBlockAll=" + (NoManualBlockAll ? "1" : "0"));
                sb.AppendLine("NoManualBlocked=" + JoinSet(NoManualBlocked));
                sb.AppendLine("NoManualWhitelist=" + JoinSet(NoManualWhitelist));

                sb.AppendLine("EffSupplyEnabled=" + (EffSupplyEnabled ? "1" : "0"));
                sb.AppendLine("EffRefillPct=" + EffRefillPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffLowPct=" + EffLowPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffHystPct=" + EffHystPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffPriorityBoost=" + EffPriorityBoost.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffMergeDup=" + (EffMergeDup ? "1" : "0"));
                sb.AppendLine("EffExcluded=" + JoinSet(EffExcluded));
                sb.AppendLine("FavoriteElements=" + JoinSet(FavoriteElements));
                sb.AppendLine("DefaultProfileName=" + ToB64(DefaultProfileName ?? ""));
                sb.AppendLine("ProfilesB64=" + SaveProfilesB64());
                sb.AppendLine("FavoriteSeedsB64=" + SaveSeedsB64());

                string tmp = path + ".tmp";
                string bak = path + ".bak";
                byte[] bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, bak, true);
                        try { if (File.Exists(bak)) File.Delete(bak); } catch { }
                    }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    try
                    {
                        File.Move(tmp, path);
                    }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
            }
            catch { }
        }

        public static string EncodeNoManualPayload(bool enabled)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("sweeperOnly=" + (NoManualSweeperOnly ? "1" : "0"));
            sb.AppendLine("protectUrgent=" + (NoManualProtectUrgent ? "1" : "0"));
            sb.AppendLine("cancelActive=" + (NoManualCancelActive ? "1" : "0"));
            sb.AppendLine("blockAll=" + (NoManualBlockAll ? "1" : "0"));
            sb.AppendLine("blocked=" + JoinSet(NoManualBlocked));
            sb.AppendLine("whitelist=" + JoinSet(NoManualWhitelist));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static string EncodeEffSupplyPayload(bool enabled)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("refillPct=" + Math.Max(5, Math.Min(80, EffRefillPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("lowPct=" + Math.Max(5, Math.Min(50, EffLowPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("hystPct=" + Math.Max(5, Math.Min(30, EffHystPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("boost=" + Math.Max(5, Math.Min(50, EffPriorityBoost)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("mergeDup=" + (EffMergeDup ? "1" : "0"));
            sb.AppendLine("excluded=" + JoinSet(EffExcluded));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static string ExportPng(Texture2D tex, string prefix)
        {
            if (tex == null) return null;
            byte[] png = ImageConversion.EncodeToPNG(tex);
            if (png == null || png.Length == 0) return null;
            string safe = SanitizeName(prefix);
            string name = safe + "_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".png";
            string outPath = Path.Combine(ExportsDir, name);
            File.WriteAllBytes(outPath, png);
            return outPath;
        }

        // ---- Persistent Save Snapshots (Sandbox-safe inside <GameDataDir>\ONITrainerMod\snapshots) ----

        public static string AutoBackupOnce(string savePath)
        {
            if (string.IsNullOrEmpty(savePath) || !File.Exists(savePath)) return null;
            try
            {
                string bak = savePath + ".trainerbak";
                if (!File.Exists(bak))
                {
                    File.Copy(savePath, bak, false);
                    return bak;
                }
            }
            catch { }
            return null;
        }

        static string GetColonySnapDir(string savePath)
        {
            string key = "Colony";
            try
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(savePath));
                if (!string.IsNullOrEmpty(parent) && !string.Equals(parent, "save_files", StringComparison.OrdinalIgnoreCase))
                    key = parent;
                else
                    key = Path.GetFileNameWithoutExtension(savePath);
            }
            catch { }
            string dir = Path.Combine(SnapshotsDir, SanitizeName(key));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static ModSnapshotInfo CreateSnapshot(string savePath, string note)
        {
            if (string.IsNullOrEmpty(savePath) || !File.Exists(savePath))
                throw new FileNotFoundException("当前存档文件不存在", savePath ?? "");

            string dir = GetColonySnapDir(savePath);
            string cleanNote = SanitizeName(string.IsNullOrEmpty(note) ? "手动快照" : note);
            if (cleanNote.Length > 28) cleanNote = cleanNote.Substring(0, 28);
            string fn = System.DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + cleanNote + ".sav";
            string dst = Path.Combine(dir, fn);
            string tmp = dst + ".tmp";
            File.Copy(savePath, tmp, true);
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(tmp, dst);

            // Keep latest 10 snapshots per colony
            List<ModSnapshotInfo> all = ListSnapshots(savePath);
            for (int i = 10; i < all.Count; i++)
            {
                try { File.Delete(all[i].FullPath); } catch { }
            }

            FileInfo fi = new FileInfo(dst);
            return new ModSnapshotInfo
            {
                FileName = fn,
                FullPath = dst,
                CreatedAt = fi.LastWriteTime,
                SizeBytes = fi.Length,
                Note = cleanNote
            };
        }

        public static List<ModSnapshotInfo> ListSnapshots(string savePath)
        {
            List<ModSnapshotInfo> list = new List<ModSnapshotInfo>();
            if (string.IsNullOrEmpty(savePath)) return list;
            try
            {
                string dir = GetColonySnapDir(savePath);
                if (!Directory.Exists(dir)) return list;
                string[] files = Directory.GetFiles(dir, "*.sav");
                for (int i = 0; i < files.Length; i++)
                {
                    FileInfo fi = new FileInfo(files[i]);
                    string nameNoExt = Path.GetFileNameWithoutExtension(fi.Name);
                    string note = "";
                    int us = nameNoExt.IndexOf('_', 9);
                    if (us > 0 && us + 1 < nameNoExt.Length) note = nameNoExt.Substring(us + 1);
                    list.Add(new ModSnapshotInfo
                    {
                        FileName = fi.Name,
                        FullPath = fi.FullName,
                        CreatedAt = fi.LastWriteTime,
                        SizeBytes = fi.Length,
                        Note = note
                    });
                }
                list.Sort((a, b) => b.CreatedAt.CompareTo(a.CreatedAt));
            }
            catch { }
            return list;
        }

        public static void RestoreSnapshot(string savePath, string snapPath)
        {
            if (string.IsNullOrEmpty(savePath) || string.IsNullOrEmpty(snapPath) || !File.Exists(snapPath))
                throw new FileNotFoundException("快照或存档路径无效");
            if (File.Exists(savePath))
            {
                string pre = savePath + ".before-restore";
                File.Copy(savePath, pre, true);
            }
            string tmp = savePath + ".restore_tmp";
            File.Copy(snapPath, tmp, true);
            if (File.Exists(savePath)) File.Delete(savePath);
            File.Move(tmp, savePath);
        }

        public static bool DeleteSnapshot(string snapPath)
        {
            if (string.IsNullOrEmpty(snapPath) || !File.Exists(snapPath)) return false;
            File.Delete(snapPath);
            return true;
        }

        // ---- Helpers ----

        static float ParseFloat(string s, float defVal, float min, float max)
        {
            float v;
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return defVal;
            if (v < min) v = min;
            if (v > max) v = max;
            return v;
        }

        static int ParseInt(string s, int defVal, int min, int max)
        {
            int v;
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return defVal;
            if (v < min) v = min;
            if (v > max) v = max;
            return v;
        }

        static void ParseCsv(string csv, HashSet<string> target)
        {
            target.Clear();
            string[] parts = (csv ?? "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0) target.Add(t);
            }
        }

        static string JoinSet(HashSet<string> set)
        {
            List<string> list = new List<string>(set);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(",", list.ToArray());
        }

        static string ToB64(string text)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? ""));
        }

        static string FromB64(string b64)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String((b64 ?? "").Trim())); }
            catch { return ""; }
        }

        static string SaveProfilesB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Profiles.Count; i++)
            {
                ModDupeProfile p = Profiles[i];
                if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                StringBuilder a = new StringBuilder();
                foreach (KeyValuePair<string, int> kv in p.Attrs)
                {
                    if (a.Length > 0) a.Append(',');
                    a.Append(kv.Key).Append(':').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                }
                sb.AppendLine(p.Name.Replace('|', '/') + "|" + (p.Model ?? "standard") + "|" + a.ToString() + "|"
                    + string.Join(",", p.Aptitudes.ToArray()) + "|"
                    + string.Join(",", p.Traits.ToArray()) + "|"
                    + (p.StressTrait ?? "") + "|" + (p.JoyTrait ?? ""));
            }
            return ToB64(sb.ToString());
        }

        static void LoadProfilesB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            List<ModDupeProfile> parsed = new List<ModDupeProfile>();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 5 || string.IsNullOrEmpty(cols[0].Trim())) continue;
                ModDupeProfile p = new ModDupeProfile
                {
                    Name = cols[0].Trim(),
                    Model = string.IsNullOrEmpty(cols[1].Trim()) ? "standard" : cols[1].Trim(),
                    StressTrait = cols.Length > 5 ? cols[5].Trim() : "",
                    JoyTrait = cols.Length > 6 ? cols[6].Trim() : ""
                };
                string[] attrParts = cols[2].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int a = 0; a < attrParts.Length; a++)
                {
                    int col = attrParts[a].IndexOf(':');
                    if (col <= 0) continue;
                    int val;
                    if (int.TryParse(attrParts[a].Substring(col + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                        p.Attrs[attrParts[a].Substring(0, col).Trim()] = val;
                }
                string[] aptParts = cols[3].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < aptParts.Length; k++) p.Aptitudes.Add(aptParts[k].Trim());
                string[] trParts = cols[4].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < trParts.Length; k++) p.Traits.Add(trParts[k].Trim());
                parsed.Add(p);
            }
            if (parsed.Count > 0)
            {
                Profiles.Clear();
                Profiles.AddRange(parsed);
            }
        }

        static string SaveSeedsB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < FavoriteSeeds.Count; i++)
            {
                ModFavoriteSeed s = FavoriteSeeds[i];
                if (s == null || s.Seed <= 0) continue;
                sb.AppendLine((s.ClusterPath ?? "").Replace('|', '/') + "|" +
                    (s.ClusterName ?? "").Replace('|', '/') + "|" +
                    s.Seed.ToString(CultureInfo.InvariantCulture) + "|" +
                    (s.Note ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.TraitsSummary ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' '));
            }
            return ToB64(sb.ToString());
        }

        static void LoadSeedsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            FavoriteSeeds.Clear();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 3) continue;
                int seed;
                if (!int.TryParse(cols[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed <= 0) continue;
                FavoriteSeeds.Add(new ModFavoriteSeed
                {
                    ClusterPath = cols[0].Trim(),
                    ClusterName = cols[1].Trim(),
                    Seed = seed,
                    Note = cols.Length > 3 ? cols[3].Trim() : "",
                    TraitsSummary = cols.Length > 4 ? cols[4].Trim() : ""
                });
            }
        }

        static string SaveResearchPlansB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < ResearchPlans.Count; i++)
            {
                ModResearchPlan p = ResearchPlans[i];
                if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                sb.AppendLine(
                    p.Name.Replace('|', '/') + "|" +
                    (p.DlcScope ?? "exp1") + "|" +
                    string.Join(",", p.TechIds.ToArray()) + "|" +
                    (p.IsSaveMode ? "save" : "preset") + "|" +
                    ToB64(p.SaveKey ?? "") + "|" +
                    ToB64(p.SavePath ?? "") + "|" +
                    p.LastUsedUtc.ToString(CultureInfo.InvariantCulture));
            }
            return ToB64(sb.ToString());
        }

        static void LoadResearchPlansB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            List<ModResearchPlan> parsed = new List<ModResearchPlan>();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 3 || string.IsNullOrEmpty(cols[0].Trim())) continue;
                ModResearchPlan p = new ModResearchPlan
                {
                    Name = cols[0].Trim(),
                    DlcScope = string.IsNullOrEmpty(cols[1].Trim()) ? "exp1" : cols[1].Trim().ToLowerInvariant(),
                    Mode = (cols.Length >= 4 && string.Equals(cols[3].Trim(), "save", StringComparison.OrdinalIgnoreCase)) ? "save" : "preset",
                    SaveKey = cols.Length >= 5 ? FromB64(cols[4]).Trim() : "",
                    SavePath = cols.Length >= 6 ? FromB64(cols[5]).Trim() : ""
                };
                long ts;
                if (cols.Length >= 7 && long.TryParse(cols[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ts))
                    p.LastUsedUtc = ts;
                if (p.IsSaveMode && string.IsNullOrEmpty(p.SaveKey)) p.Mode = "preset";
                string[] ids = cols[2].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < ids.Length; k++)
                {
                    string tid = ids[k].Trim();
                    if (tid.Length > 0 && !p.TechIds.Contains(tid)) p.TechIds.Add(tid);
                }
                parsed.Add(p);
            }
            if (parsed.Count > 0)
            {
                ResearchPlans.Clear();
                ResearchPlans.AddRange(parsed);
            }
        }

        static string SaveSaveResearchBindsB64()
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, ModSavePlanBinding> kv in SaveResearchBindings)
            {
                ModSavePlanBinding b = kv.Value;
                if (b == null || string.IsNullOrEmpty(b.SaveKey)) continue;
                sb.AppendLine(ToB64(b.SaveKey) + "|" + (b.Mode ?? "preset") + "|" + ToB64(b.PresetName ?? ""));
            }
            return ToB64(sb.ToString());
        }

        static void LoadSaveResearchBindsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            SaveResearchBindings.Clear();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 2) continue;
                string sk = FromB64(cols[0]).Trim();
                if (string.IsNullOrEmpty(sk)) continue;
                SaveResearchBindings[sk] = new ModSavePlanBinding
                {
                    SaveKey = sk,
                    Mode = string.Equals(cols[1].Trim(), "save", StringComparison.OrdinalIgnoreCase) ? "save" : "preset",
                    PresetName = cols.Length >= 3 ? FromB64(cols[2]).Trim() : ""
                };
            }
        }

        public static string SanitizeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "item";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                bool bad = ch < 32;
                if (!bad)
                {
                    for (int k = 0; k < invalid.Length; k++)
                    {
                        if (ch == invalid[k]) { bad = true; break; }
                    }
                }
                sb.Append(bad ? '_' : ch);
            }
            string res = sb.ToString().Trim();
            return res.Length > 0 ? res : "item";
        }
    }
}
