using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using ONITrainer;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModPoiCatalogItem
        {
            public string PrefabId;
            public string Category;
            public string ZhName;
            public string EnName;

            public string DisplayName
            {
                get { return ModL10n.T(ZhName, EnName); }
            }

            public string Label
            {
                get { return "[" + PoiCatLabel(Category) + "] " + DisplayName; }
            }
        }

        sealed class ModBoundPoiRule
        {
            public int PlacementIndex;
            public string PlanetName = "";
            public string PrefabId = "";
            public string Category = "";
            public string DisplayName = "";
            public bool CompareAtMost;
            public int MinCount = 1;
            public int MaxDist;
            public float MinYieldGps;
            public byte MinGrade;

            public string FormatDisplay()
            {
                string op = CompareAtMost ? "<=" : ">=";
                string s = "[" + PlanetName + "] [" + PoiCatLabel(Category) + "] " + DisplayName + " " + op + " " + MinCount;
                if (MaxDist > 0) s += ModL10n.F("  距<={0}", "  D<={0}", MaxDist);
                if (MinYieldGps > 0f) s += string.Format(CultureInfo.InvariantCulture, ModL10n.T("  产>={0:0.#}g/s", "  >={0:0.#}g/s"), MinYieldGps);
                if (MinGrade == 1) s += ModL10n.T("  [仅S级]", "  [S Only]");
                else if (MinGrade == 2) s += ModL10n.T("  [A级+]", "  [A+]");
                else if (MinGrade == 3) s += ModL10n.T("  [B级+]", "  [B+]");
                return s;
            }
        }

        sealed class ModSeedHistoryItem
        {
            public string Coordinate = "";
            public string ClusterName = "";
        }

        sealed class ModSeedTraitSearchState
        {
            public SearchControl Ctrl;
            public Thread Worker;
            public ClusterDef Cluster;
            public volatile bool Done;
            public volatile bool Canceled;
            public SeedSearchResult Result;
            public string Error;
            public long Tested;
            public double ElapsedMs;
        }

        static readonly ModPoiCatalogItem[] s_poiCatalog = new ModPoiCatalogItem[]
        {
            new ModPoiCatalogItem { PrefabId = "@metal_volcano", Category = "metal_volcano", ZhName = "[任意] 金属火山", EnName = "[Any] Metal Volcano" },
            new ModPoiCatalogItem { PrefabId = "@volcano", Category = "volcano", ZhName = "[任意] 岩浆火山", EnName = "[Any] Magma Volcano" },
            new ModPoiCatalogItem { PrefabId = "@water_geyser", Category = "water_geyser", ZhName = "[任意] 水源/液泉", EnName = "[Any] Water/Liquid Geyser" },
            new ModPoiCatalogItem { PrefabId = "@gas_geyser", Category = "gas_geyser", ZhName = "[任意] 气体喷孔", EnName = "[Any] Gas Vent" },
            new ModPoiCatalogItem { PrefabId = "@oil", Category = "oil", ZhName = "[任意] 油井", EnName = "[Any] Oil Reservoir" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_gold", Category = "metal_volcano", ZhName = "金火山", EnName = "Gold Volcano" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_copper", Category = "metal_volcano", ZhName = "铜火山", EnName = "Copper Volcano" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_iron", Category = "metal_volcano", ZhName = "铁火山", EnName = "Iron Volcano" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_aluminum", Category = "metal_volcano", ZhName = "铝火山（眼冒金星！）", EnName = "Aluminum Volcano (SO)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_cobalt", Category = "metal_volcano", ZhName = "钴火山（眼冒金星！）", EnName = "Cobalt Volcano (SO)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_tungsten", Category = "metal_volcano", ZhName = "钨火山（眼冒金星！）", EnName = "Tungsten Volcano (SO)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_molten_niobium", Category = "metal_volcano", ZhName = "铌火山（眼冒金星！）", EnName = "Niobium Volcano (SO)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_small_volcano", Category = "volcano", ZhName = "小型火山", EnName = "Minor Volcano" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_big_volcano", Category = "volcano", ZhName = "火山", EnName = "Volcano" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_steam", Category = "water_geyser", ZhName = "低温蒸汽喷孔", EnName = "Cool Steam Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_hot_steam", Category = "water_geyser", ZhName = "蒸汽喷孔", EnName = "Steam Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_hot_water", Category = "water_geyser", ZhName = "清水泉", EnName = "Water Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_slush_water", Category = "water_geyser", ZhName = "低温泥浆泉", EnName = "Cool Slush Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_slush_salt_water", Category = "water_geyser", ZhName = "低温盐泥泉", EnName = "Cool Salt Slush Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_salt_water", Category = "water_geyser", ZhName = "盐水泉", EnName = "Salt Water Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_filthy_water", Category = "water_geyser", ZhName = "低温污水泉", EnName = "Polluted Water Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_liquid_sulfur", Category = "water_geyser", ZhName = "液硫泉（眼冒金星！）", EnName = "Liquid Sulfur Geyser (SO)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_murky_brine", Category = "water_geyser", ZhName = "污染浓盐泉（水生行星包）", EnName = "Murky Brine Geyser (APP)" },
            new ModPoiCatalogItem { PrefabId = "SmallReefGeyser", Category = "water_geyser", ZhName = "潮汐泉（水生行星包）", EnName = "Tidal Geyser (APP)" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_oil_drip", Category = "water_geyser", ZhName = "漏油裂缝", EnName = "Leaky Oil Fissure" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_methane", Category = "gas_geyser", ZhName = "天然气喷孔", EnName = "Natural Gas Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_hot_hydrogen", Category = "gas_geyser", ZhName = "氢气喷孔", EnName = "Hydrogen Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_chlorine_gas", Category = "gas_geyser", ZhName = "氯气喷孔", EnName = "Chlorine Gas Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_chlorine_gas_cool", Category = "gas_geyser", ZhName = "低温氯气喷孔", EnName = "Cool Chlorine Gas Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_hot_co2", Category = "gas_geyser", ZhName = "二氧化碳喷孔", EnName = "Carbon Dioxide Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_liquid_co2", Category = "gas_geyser", ZhName = "液态二氧化碳泉", EnName = "Carbon Dioxide Geyser" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_hot_po2", Category = "gas_geyser", ZhName = "高温污氧喷孔", EnName = "Hot Polluted Oxygen Vent" },
            new ModPoiCatalogItem { PrefabId = "GeyserGeneric_slimy_po2", Category = "gas_geyser", ZhName = "含菌污氧喷孔", EnName = "Infectious Polluted O2 Vent" },
            new ModPoiCatalogItem { PrefabId = "OilWell", Category = "oil", ZhName = "储油石", EnName = "Oil Reservoir" },
            new ModPoiCatalogItem { PrefabId = "MassiveHeatSink", Category = "poi", ZhName = "反熵热量中和器", EnName = "Anti Entropy Thermo-Nullifier" },
            new ModPoiCatalogItem { PrefabId = "GeneShuffler", Category = "poi", ZhName = "神经振荡仪", EnName = "Neural Vacillator" },
            new ModPoiCatalogItem { PrefabId = "SapTree", Category = "poi", ZhName = "实验体 52B", EnName = "Experiment 52B" }
        };

        // ---- Catalog & Environment state ----
        bool _seedInited;
        bool _seedCatalogLangEn;
        string _seedGameDir = "";
        List<DlcEntry> _seedDlcs;
        WorldGenCatalog _seedCatalog;
        string _seedSelectedStyleKey = "";
        ClusterDef _seedCurCluster;
        List<WorldPlacementDef> _seedOrderedPlacements = new List<WorldPlacementDef>();
        readonly Dictionary<int, PlanetConstraint> _seedConstraints = new Dictionary<int, PlanetConstraint>();
        int _seedSelPlanetRow;
        int _seedTraitMode; // 0=required, 1=excluded
        string _seedSelectedTraitId = "";
        bool _seedClusterPickerOpen;
        string _seedClusterSearch = "";
        bool _seedPoiTypePickerOpen;
        string _seedPoiTypeSearch = "";
        bool _seedAdvExpanded = true;

        // ---- Coordinate & Codes ----
        string _seedCoordInput = "";
        string _seedTemplateCoord = "";
        string _seedOtherCode = "";
        string _seedStoryCode = "";
        string _seedMixingCode = "";
        bool _seedCoordSuppressEval;
        int _seedActiveSeed;
        SeedSearchResult _seedLastResult;
        string _seedPreviewText = "";
        string _seedStatusText = "";
        int _seedStatusTone; // 0=sub, 1=ok, 2=warn, 3=err
        string _seedPresetNameInput = "";
        int _seedSubTab; // 0=finder, 1=preview/overview/ledger, 2=starmap, 3=presets/history/favorites

        // ---- POI Rule Builder ----
        readonly List<ModBoundPoiRule> _seedPoiRules = new List<ModBoundPoiRule>();
        int _seedPoiPlanetIdx;
        int _seedPoiTypeIdx;
        bool _seedPoiCompareAtMost;
        int _seedPoiCount = 1;
        string _seedPoiMaxDistInput = "0";
        string _seedPoiMinYieldInput = "0";
        byte _seedPoiMinGrade; // 0=any, 1=S, 2=A+, 3=B+

        // ---- Preview / Overview / Starmap state ----
        readonly Dictionary<int, ModMapPreviewData> _seedPreviewCache = new Dictionary<int, ModMapPreviewData>();
        int _seedPreviewCacheSeed;
        int _seedPreviewWorldIdx;
        ModMapPreviewData _seedPreviewData;
        Texture2D _seedPreviewTex;
        readonly ModTextureCanvasState _seedPreviewCanvas = new ModTextureCanvasState();
        ModPreviewViewMode _seedPreviewMode = ModPreviewViewMode.ZoneBiome;
        string _seedPreviewPoiCat = "all";
        int _seedPreviewRightMode; // 0=POIs, 1=Ledger, 2=Cluster cards
        string _seedPreviewLedger = "";
        readonly List<KeyValuePair<string, int>> _seedPreviewElemCounts = new List<KeyValuePair<string, int>>();
        int _seedSelPoiIdx = -1;

        ModStarmapData _seedStarmapData;
        Texture2D _seedStarmapTex;
        readonly ModTextureCanvasState _seedStarmapCanvas = new ModTextureCanvasState();

        // ---- History & Search state ----
        readonly List<ModSeedHistoryItem> _seedHistory = new List<ModSeedHistoryItem>();
        ModSeedTraitSearchState _seedTraitSearch;
        bool _seedSearchActive; // true for POI hybrid search on main menu
        bool _seedPoiFallbackSingle;
        int _seedPoiCurSeq;
        long _seedPoiTraitTested;
        int _seedPoiMapsTested;
        int _seedPoiBadSkipped;
        int _seedPoiConsecFails;
        float _seedNextPoiStepAt;
        Stopwatch _seedPoiSw;
        SearchControl _seedPoiCtrl;
        CandidateSeedProducer _seedPoiProducer;
        List<KeyValuePair<int, List<ModBoundPoiRule>>> _seedPoiGroups;
        string _seedPoiTplSnap = "";
        string _seedPoiDlcSnap = "";
        string _seedPoiStoryArgSnap = "";
        string _seedPoiMixSnap = "";
        ClusterDef _seedPoiClusterSnap;
        WorldGenCatalog _seedPoiCatSnap;

        // ---- Cluster Overview sequential scan ----
        bool _seedClusterScanActive;
        int _seedClusterScanRow;
        float _seedNextClusterScanAt;

        // ---- Scroll states ----
        Vector2 _seedClusterPickScroll, _seedPlanetScroll, _seedTraitScroll, _seedResultScroll;
        Vector2 _seedPoiTypeScroll, _seedPoiRulesScroll, _seedPoiScroll, _seedLedgerScroll, _seedOverviewScroll;
        Vector2 _seedStarmapScroll, _seedTab3Scroll, _seedFinderPageScroll;

        static string PoiCatLabel(string cat)
        {
            if (cat == "metal_volcano") return ModL10n.T("金属火山", "Metal");
            if (cat == "volcano") return ModL10n.T("火山", "Volcano");
            if (cat == "water_geyser") return ModL10n.T("水源/液泉", "Water");
            if (cat == "gas_geyser") return ModL10n.T("气体喷孔", "Gas");
            if (cat == "oil") return ModL10n.T("油井", "Oil");
            if (cat == "story") return ModL10n.T("故事特质", "Story");
            if (cat == "poi") return ModL10n.T("遗迹/传送", "POI");
            return ModL10n.T("起点", "Start");
        }

        static int SeedPopCount(ulong v)
        {
            int c = 0;
            while (v != 0) { v &= (v - 1); c++; }
            return c;
        }

        static bool IsBadSeedErr(string err)
        {
            if (string.IsNullOrEmpty(err)) return false;
            return err.IndexOf("gen-offline:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   err.IndexOf("render-offline:", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void SetSeedStatus(string msg, int tone)
        {
            _seedStatusText = msg ?? "";
            _seedStatusTone = tone;
        }

        void EnsureSeedCatalogReady()
        {
            bool wantEn = ModL10n.IsEnglish;
            if (_seedInited && _seedCatalog != null && _seedCatalogLangEn == wantEn) return;

            if (!_seedInited)
            {
                _seedInited = true;
                _seedGameDir = GameInstallationDetector.DetectGameDir() ?? "";
                if (GameInstallationDetector.IsValidGameDir(_seedGameDir))
                {
                    _seedDlcs = GameInstallationDetector.DetectInstalledDlcs(_seedGameDir);
                    if (!_inSave)
                    {
                        string p, e;
                        if (ExecOk("MENUCMD GETDLCS", out p, out e))
                        {
                            for (int i = 0; i < _seedDlcs.Count; i++)
                            {
                                string id = _seedDlcs[i].Id;
                                if (!string.IsNullOrEmpty(id))
                                    _seedDlcs[i].Enabled = p.Contains(id + "=1");
                            }
                        }
                    }
                }
                if (string.IsNullOrEmpty(_seedCoordInput) && !string.IsNullOrEmpty(ModStorage.LastSeedCoord))
                {
                    _seedCoordInput = ModStorage.LastSeedCoord;
                }
            }

            if (!GameInstallationDetector.IsValidGameDir(_seedGameDir))
            {
                SetSeedStatus(ModL10n.T("【提醒】未检测到游戏 worldgen 目录，请检查游戏安装路径。",
                    "Notice: game worldgen folder not detected."), 2);
                return;
            }

            string prevStyle = _seedSelectedStyleKey;
            string prevCluster = _seedCurCluster != null ? _seedCurCluster.FilePath : null;
            ReloadSeedCatalog(prevStyle, prevCluster);
        }

        string BuildSeedActiveDlcCsv()
        {
            List<string> list = new List<string>();
            if (_seedDlcs != null)
            {
                for (int i = 0; i < _seedDlcs.Count; i++)
                    if (_seedDlcs[i].Enabled && !string.IsNullOrEmpty(_seedDlcs[i].Id))
                        list.Add(_seedDlcs[i].Id);
            }
            return string.Join(",", list.ToArray());
        }

        void ReloadSeedCatalog(string preferStyle, string preferClusterPath)
        {
            if (!GameInstallationDetector.IsValidGameDir(_seedGameDir)) return;
            HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
            active.Add("");
            if (_seedDlcs != null)
                for (int i = 0; i < _seedDlcs.Count; i++)
                    if (_seedDlcs[i].Enabled && !string.IsNullOrEmpty(_seedDlcs[i].Id))
                        active.Add(_seedDlcs[i].Id);

            _seedCatalogLangEn = ModL10n.IsEnglish;
            _seedCatalog = WorldGenCatalog.Load(_seedGameDir, active, _seedCatalogLangEn);

            List<KeyValuePair<string, string>> styles = _seedCatalog.GetStyleOptions(_seedCatalogLangEn);
            string nextStyle = "";
            if (styles.Count > 0)
            {
                nextStyle = styles[0].Key;
                if (!string.IsNullOrEmpty(preferStyle))
                {
                    for (int i = 0; i < styles.Count; i++)
                        if (string.Equals(styles[i].Key, preferStyle, StringComparison.OrdinalIgnoreCase))
                        { nextStyle = styles[i].Key; break; }
                }
            }
            _seedSelectedStyleKey = nextStyle;
            SelectSeedStyle(nextStyle, preferClusterPath, true);
        }

        void SelectSeedStyle(string styleKey, string preferClusterPath, bool preserveConstraints)
        {
            if (_seedCatalog == null) return;
            _seedSelectedStyleKey = styleKey ?? "";
            List<ClusterDef> list = _seedCatalog.GetClustersForStyle(_seedSelectedStyleKey);
            ClusterDef pick = list.Count > 0 ? list[0] : null;
            if (!string.IsNullOrEmpty(preferClusterPath))
            {
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].FilePath, preferClusterPath, StringComparison.OrdinalIgnoreCase))
                    { pick = list[i]; break; }
            }
            SelectSeedCluster(pick, preserveConstraints && _seedCurCluster != null && pick != null &&
                string.Equals(_seedCurCluster.FilePath, pick.FilePath, StringComparison.OrdinalIgnoreCase));
        }

        void SelectSeedCluster(ClusterDef cluster, bool preserveRules)
        {
            StopSeedSearch();
            _seedCurCluster = cluster;
            _seedOrderedPlacements.Clear();
            if (!preserveRules)
            {
                _seedConstraints.Clear();
                _seedPoiRules.Clear();
                _seedPreviewCache.Clear();
                _seedPreviewCacheSeed = 0;
                _seedPreviewData = null;
                _seedPreviewLedger = "";
                _seedPreviewElemCounts.Clear();
                _seedSelPlanetRow = 0;
                _seedPreviewWorldIdx = 0;
                _seedPoiPlanetIdx = 0;
                _seedSelectedTraitId = "";
            }

            if (cluster != null)
            {
                _seedOrderedPlacements = cluster.GetOrderedPlacements();
                for (int i = 0; i < _seedOrderedPlacements.Count; i++)
                {
                    int pidx = _seedOrderedPlacements[i].PlacementIndex;
                    if (!_seedConstraints.ContainsKey(pidx))
                        _seedConstraints[pidx] = new PlanetConstraint { PlacementIndex = pidx };
                }
                if (_seedSelPlanetRow >= _seedOrderedPlacements.Count) _seedSelPlanetRow = 0;
                if (_seedPoiPlanetIdx >= _seedOrderedPlacements.Count) _seedPoiPlanetIdx = 0;

                if (cluster.FixedCoordinate > 0 && string.IsNullOrEmpty(_seedCoordInput.Trim()))
                {
                    _seedCoordInput = SeedSearcher.FormatCoordinate(cluster.CoordinatePrefix, cluster.FixedCoordinate, _seedTemplateCoord);
                    EvaluateSeedCoordInput();
                }
                else if (!string.IsNullOrEmpty(_seedCoordInput.Trim()))
                {
                    EvaluateSeedCoordInput();
                }
            }
        }

        WorldPlacementDef SeedCurrentPlacement()
        {
            if (_seedOrderedPlacements.Count == 0) return null;
            if (_seedSelPlanetRow < 0 || _seedSelPlanetRow >= _seedOrderedPlacements.Count) _seedSelPlanetRow = 0;
            return _seedOrderedPlacements[_seedSelPlanetRow];
        }

        bool TryParseSeedNumber(string raw, out int seed)
        {
            seed = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) && seed > 0)
                return true;
            string[] parts = s.Split(new char[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 5)
            {
                int seedIdx = parts.Length - 4;
                if (int.TryParse(parts[seedIdx].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) && seed > 0)
                    return true;
            }
            else if (parts.Length >= 2)
            {
                for (int i = parts.Length - 1; i >= 0; i--)
                {
                    if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) && seed > 100)
                        return true;
                }
            }
            seed = 0;
            return false;
        }

        static bool TryExtractSeedSuffix(string coord, out string suffix)
        {
            suffix = "";
            if (string.IsNullOrEmpty(coord)) return false;
            string[] parts = coord.Trim().Split(new char[] { '-' }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim();
                if (parts[i].Length == 0) return false;
            }
            if (parts.Length == 3)
            {
                suffix = parts[0] + "-" + parts[1] + "-" + parts[2];
                return true;
            }
            if (parts.Length >= 5)
            {
                int seedIdx = parts.Length - 4;
                int tmp;
                if (int.TryParse(parts[seedIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out tmp))
                {
                    suffix = parts[seedIdx + 1] + "-" + parts[seedIdx + 2] + "-" + parts[seedIdx + 3];
                    return true;
                }
            }
            return false;
        }

        string CurrentFormattedSeedCoord(int seed)
        {
            string pfx = _seedCurCluster != null ? _seedCurCluster.CoordinatePrefix : "V-SNDST-C";
            string tpl = !string.IsNullOrEmpty(_seedTemplateCoord.Trim()) ? _seedTemplateCoord : _seedCoordInput;
            return SeedSearcher.FormatCoordinate(pfx, seed, tpl);
        }

        void EvaluateSeedCoordInput()
        {
            int seed;
            if (!TryParseSeedNumber(_seedCoordInput, out seed) || _seedCatalog == null || _seedCurCluster == null)
            {
                _seedActiveSeed = 0;
                return;
            }
            _seedActiveSeed = seed;
            Dictionary<int, List<WorldTraitDef>> traits = _seedCatalog.EvaluateClusterSeed(_seedCurCluster, seed);
            _seedLastResult = new SeedSearchResult
            {
                Seed = seed,
                Coordinate = CurrentFormattedSeedCoord(seed),
                SeedsTested = 1,
                ElapsedMs = 0,
                PlanetTraits = traits
            };
            _seedPreviewText = BuildSeedPreviewSummary(_seedCurCluster, _seedLastResult, _seedPreviewCacheSeed == seed ? _seedPreviewCache : null);
        }

        string BuildSeedPreviewSummary(ClusterDef cluster, SeedSearchResult res, Dictionary<int, ModMapPreviewData> maps)
        {
            if (cluster == null || res == null) return "";
            List<WorldPlacementDef> ordered = cluster.GetOrderedPlacements();
            StringBuilder sb = new StringBuilder();
            bool en = ModL10n.IsEnglish;
            for (int i = 0; i < ordered.Count; i++)
            {
                WorldPlacementDef wp = ordered[i];
                List<WorldTraitDef> ts;
                string wn = wp.World != null ? wp.World.DisplayName : wp.WorldId;
                if (!res.PlanetTraits.TryGetValue(wp.PlacementIndex, out ts) || ts.Count == 0)
                    sb.Append("[").Append(wp.GroupLabel(en)).Append("] ").Append(wn).Append(en ? ": None" : "：无特质");
                else
                {
                    string[] names = new string[ts.Count];
                    for (int k = 0; k < ts.Count; k++) names[k] = ts[k].DisplayName;
                    sb.Append("[").Append(wp.GroupLabel(en)).Append("] ").Append(wn).Append(en ? ": " : "：").Append(string.Join(en ? ", " : "、", names));
                }
                if (i < ordered.Count - 1) sb.Append("   |   ");
                if (i == 0 || (i < ordered.Count - 1 && wp.LocationType != ordered[i + 1].LocationType))
                    sb.Append('\n');
            }
            if (maps != null && maps.Count > 0)
            {
                foreach (KeyValuePair<int, ModMapPreviewData> kv in maps)
                {
                    ModMapPreviewData md = kv.Value;
                    if (md == null) continue;
                    Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.CurrentCulture);
                    for (int i = 0; i < md.Pois.Count; i++)
                    {
                        ModPreviewPoi p = md.Pois[i];
                        if (p.Category == "start") continue;
                        int old;
                        counts.TryGetValue(p.DisplayName, out old);
                        counts[p.DisplayName] = old + 1;
                    }
                    List<string> items = new List<string>();
                    foreach (KeyValuePair<string, int> c in counts)
                        items.Add(c.Value > 1 ? (c.Key + "×" + c.Value) : c.Key);
                    sb.Append('\n').Append("[").Append(md.WorldName).Append(en ? " POIs] " : " 间歇泉/遗迹] ").Append(string.Join(en ? ", " : "、", items.ToArray()));
                }
            }
            return sb.ToString();
        }

        // ==================== MAIN WINDOW ENTRY ====================

        void DrawSeedWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("开局种子筛选器 · 地图预览与星图", "Seed Explorer · Map Preview & Starmap"),
                ModL10n.T("分星球特质秒级筛种（存档内可用）· 喷泉/火山多条件 · 整星群总览 · 预设与收藏",
                    "Per-planet trait search (in-save OK) · Multi-rule POIs · Cluster Overview · Presets"),
                false, ref _seedShaded, out closed);
            if (closed) { _showSeed = false; return; }
            if (_seedShaded) return;

            EnsureSeedCatalogReady();

            // Header utility strip
            GUILayout.BeginHorizontal();
            if (_seedCatalog != null)
                ModUiTheme.DrawBadge(ModL10n.F("已加载 {0} 星群 / {1} 特质", "{0} clusters / {1} traits",
                    _seedCatalog.Clusters.Count, _seedCatalog.ActiveTraits.Count), 1);
            else
                ModUiTheme.DrawBadge(ModL10n.T("未加载星群目录", "No catalog"), 2);

            if (_inSave)
                ModUiTheme.DrawBadge(ModL10n.T("存档内：特质筛种可用 · 预览/喷泉需主菜单", "In-Save: Trait search OK · Maps need Menu"), 2);
            else
                ModUiTheme.DrawBadge(ModL10n.T("主菜单：全功能就绪", "Main Menu: Full Access"), 1);

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("规则预设", "Presets"), ModUiTheme.ChipOffStyle, GUILayout.Width(76f)))
                _seedSubTab = 3;
            GUI.enabled = !_inSave;
            if (GUILayout.Button(ModL10n.T("读取游戏设置", "Sync Game Setup"), ModUiTheme.ChipOffStyle, GUILayout.Width(104f)))
                SyncMenuGameCfg();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (_seedCatalog == null)
            {
                GUILayout.Space(8f);
                ModUiTheme.DrawBadge(_seedStatusText, _seedStatusTone);
                return;
            }

            // Environment Card: DLCs + Style + Cluster + Suffix
            DrawSeedEnvCard();

            string[] subTabs = new string[]
            {
                ModL10n.T("特质与喷泉筛选", "Trait & POI Finder"),
                ModL10n.T("高清地图预览 · 整星群总览", "Map Preview & Overview"),
                ModL10n.T("DLC 太空星图 (仅主菜单)", "Space Starmap"),
                ModL10n.T("预设 · 历史 · 收藏", "Presets · History · Favs")
            };
            _seedSubTab = ModUiTheme.DrawPillTabs(_seedSubTab, subTabs, 27f);
            GUILayout.Space(3f);

            if (_seedSubTab == 0) DrawSeedFinderTab();
            else if (_seedSubTab == 1) DrawSeedPreviewTab();
            else if (_seedSubTab == 2) DrawSeedStarmapTab();
            else DrawSeedLibraryTab();

            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;
            if (ModUiTheme.DrawResizeGrip(ref _seedRect, WIN_SEED, 860f, 540f, Math.Max(980f, vw - 16f), Math.Max(640f, vh - 16f)))
                _rectsDirty = true;
        }

        void DrawSeedEnvCard()
        {
            ModUiTheme.BeginCard(ModL10n.T("开局环境设置（修改 DLC 实时更新星群）", "Worldgen Environment (DLC toggles update clusters live)"));

            // Row 1: 5 DLCs + story/mixing codes display
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("已启用 DLC", "DLCs"), ModUiTheme.SubLabelStyle, GUILayout.Width(64f));
            bool dlcChanged = false;
            if (_seedDlcs != null)
            {
                for (int i = 0; i < _seedDlcs.Count; i++)
                {
                    DlcEntry d = _seedDlcs[i];
                    if (d.IsCosmetic) continue;
                    string lbl = d.DisplayName + (d.Installed ? "" : ModL10n.T("(未装)", "(N/A)"));
                    if (ModL10n.IsEnglish)
                    {
                        if (d.Id == "EXPANSION1_ID") lbl = "Spaced Out!";
                        else if (d.Id == "DLC2_ID") lbl = "Frosty";
                        else if (d.Id == "DLC3_ID") lbl = "Bionic";
                        else if (d.Id == "DLC4_ID") lbl = "Prehistoric";
                        else if (d.Id == "DLC5_ID") lbl = "Aquatic";
                        if (!d.Installed) lbl += "(N/A)";
                    }
                    bool next = ModUiTheme.DrawCheck(d.Enabled, lbl);
                    if (next != d.Enabled)
                    {
                        d.Enabled = next;
                        dlcChanged = true;
                    }
                }
            }
            if (dlcChanged)
            {
                ReloadSeedCatalog(_seedSelectedStyleKey, _seedCurCluster != null ? _seedCurCluster.FilePath : null);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            // Row 2: Style pills + Cluster selector + Template Suffix
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("风格", "Style"), ModUiTheme.SubLabelStyle, GUILayout.Width(34f));
            List<KeyValuePair<string, string>> styles = _seedCatalog.GetStyleOptions(_seedCatalogLangEn);
            for (int i = 0; i < styles.Count; i++)
            {
                string sk = styles[i].Key;
                string st = styles[i].Value;
                if (!ModL10n.IsEnglish && sk == "SpacedOutVanillaStyle") st = "经典";
                if (ModUiTheme.ToggleButton(st, string.Equals(_seedSelectedStyleKey, sk, StringComparison.OrdinalIgnoreCase)))
                {
                    SelectSeedStyle(sk, null, false);
                }
            }

            GUILayout.Space(8f);
            List<ClusterDef> styleClusters = _seedCatalog.GetClustersForStyle(_seedSelectedStyleKey);
            int curCi = 0;
            for (int i = 0; i < styleClusters.Count; i++)
                if (_seedCurCluster != null && string.Equals(styleClusters[i].FilePath, _seedCurCluster.FilePath, StringComparison.OrdinalIgnoreCase))
                { curCi = i; break; }

            if (styleClusters.Count > 0)
            {
                if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)))
                {
                    curCi = (curCi - 1 + styleClusters.Count) % styleClusters.Count;
                    SelectSeedCluster(styleClusters[curCi], false);
                }
                string cLabel = _seedCurCluster != null
                    ? (_seedCurCluster.DisplayName + " [" + _seedCurCluster.CoordinatePrefix + "]")
                    : ModL10n.T("选择星群", "Select Cluster");
                if (GUILayout.Button(cLabel, _seedClusterPickerOpen ? ModUiTheme.ChipOnStyle : ModUiTheme.ButtonStyle, GUILayout.Width(250f)))
                    _seedClusterPickerOpen = !_seedClusterPickerOpen;
                if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)))
                {
                    curCi = (curCi + 1) % styleClusters.Count;
                    SelectSeedCluster(styleClusters[curCi], false);
                }
            }

            GUILayout.FlexibleSpace();
            _seedTemplateCoord = ModUiTheme.LabeledInput(ModL10n.T("保留后缀", "Suffix"), _seedTemplateCoord, 56f, 118f);
            GUILayout.EndHorizontal();

            if (_seedClusterPickerOpen && styleClusters.Count > 0)
            {
                GUILayout.BeginHorizontal();
                _seedClusterSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索星群", "Filter"), _seedClusterSearch, 56f, 180f);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ModL10n.T("收起", "Close"), ModUiTheme.ChipOffStyle, GUILayout.Width(52f)))
                    _seedClusterPickerOpen = false;
                GUILayout.EndHorizontal();

                _seedClusterPickScroll = GUILayout.BeginScrollView(_seedClusterPickScroll, GUILayout.Height(110f));
                string kw = (_seedClusterSearch ?? "").Trim();
                for (int i = 0; i < styleClusters.Count; i++)
                {
                    ClusterDef cd = styleClusters[i];
                    if (kw.Length > 0 && cd.DisplayName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (cd.CoordinatePrefix ?? "").IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool isSel = _seedCurCluster != null && string.Equals(cd.FilePath, _seedCurCluster.FilePath, StringComparison.OrdinalIgnoreCase);
                    if (GUILayout.Button(cd.DisplayName + "  [" + cd.CoordinatePrefix + "]  (" + cd.Placements.Count + ModL10n.T("星)", "w)"),
                        isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    {
                        SelectSeedCluster(cd, false);
                        _seedClusterPickerOpen = false;
                    }
                }
                GUILayout.EndScrollView();
            }

            ModUiTheme.EndCard();
        }

        // ==================== SUB-TAB 0: FINDER (EXE SeedFinderForm Parity) ====================

        void DrawSeedFinderTab()
        {
            _seedFinderPageScroll = GUILayout.BeginScrollView(_seedFinderPageScroll, GUILayout.ExpandHeight(true));

            // Top Split: Left Planets | Right Trait Editor
            GUILayout.BeginHorizontal();

            // Left: Ordered planet placements
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(366f), GUILayout.Height(228f));
            GUILayout.Label(ModL10n.T("星群行星（点击选择要定制的行星）", "Cluster Planetoids (click to customize)"), ModUiTheme.HeaderBarStyle);
            _seedPlanetScroll = GUILayout.BeginScrollView(_seedPlanetScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _seedOrderedPlacements.Count; i++)
            {
                WorldPlacementDef wp = _seedOrderedPlacements[i];
                WorldTraitLegalInfo legal = _seedCatalog.GetLegalTraits(wp.World);
                PlanetConstraint pc;
                if (!_seedConstraints.TryGetValue(wp.PlacementIndex, out pc))
                    pc = new PlanetConstraint { PlacementIndex = wp.PlacementIndex };

                int reqCnt = SeedPopCount(pc.RequiredMask);
                int forbCnt = SeedPopCount(pc.ForbiddenMask);
                bool hasCond = reqCnt > 0 || forbCnt > 0 || pc.RequireNoTraits;

                string rangeTxt = legal.IsFixedNone
                    ? ModL10n.T("固定无特质", "None")
                    : (legal.MinTraits == legal.MaxTraits
                        ? ModL10n.F("{0}特质", "{0}t", legal.MinTraits)
                        : ModL10n.F("{0}~{1}特质", "{0}-{1}t", legal.MinTraits, legal.MaxTraits));

                string condTxt;
                if (legal.IsFixedNone) condTxt = ModL10n.T("不可更改", "Locked");
                else if (pc.RequireNoTraits) condTxt = ModL10n.T("要求无特质", "No traits");
                else if (reqCnt > 0 || forbCnt > 0)
                {
                    List<string> ps = new List<string>();
                    if (reqCnt > 0) ps.Add(ModL10n.F("选{0}", "+{0}", reqCnt));
                    if (forbCnt > 0) ps.Add(ModL10n.F("排{0}", "-{0}", forbCnt));
                    condTxt = string.Join("/", ps.ToArray());
                }
                else condTxt = ModL10n.T("不限", "Any");

                string wn = wp.World != null ? wp.World.DisplayName : wp.WorldId;
                string line = string.Format("[{0}] {1} ({2}) · {3}", wp.GroupLabel(_seedCatalogLangEn), wn, rangeTxt, condTxt);
                bool isSel = (i == _seedSelPlanetRow);
                Color prevFg = GUI.contentColor;
                if (legal.IsFixedNone) GUI.contentColor = ModUiTheme.Sub;
                else if (hasCond) GUI.contentColor = ModUiTheme.Acc;
                if (GUILayout.Button(line, isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                {
                    _seedSelPlanetRow = i;
                    _seedSelectedTraitId = "";
                }
                GUI.contentColor = prevFg;
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right: Per-planet trait editor
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.Height(228f));
            DrawSeedPlanetTraitEditor();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Search Controls & Result Coordinate Card
            DrawSeedResultCard();

            GUILayout.Space(4f);

            // Advanced Multi-Rule POI Filter Card
            DrawSeedPoiFilterCard();

            GUILayout.EndScrollView();
        }

        void DrawSeedPlanetTraitEditor()
        {
            WorldPlacementDef wp = SeedCurrentPlacement();
            if (wp == null || wp.World == null)
            {
                GUILayout.Label(ModL10n.T("请在左侧选择一颗行星", "Select a planetoid on the left"), ModUiTheme.SubLabelStyle);
                return;
            }
            WorldTraitLegalInfo legal = _seedCatalog.GetLegalTraits(wp.World);
            PlanetConstraint pc;
            if (!_seedConstraints.TryGetValue(wp.PlacementIndex, out pc))
            {
                pc = new PlanetConstraint { PlacementIndex = wp.PlacementIndex };
                _seedConstraints[wp.PlacementIndex] = pc;
            }

            if (legal.IsFixedNone)
            {
                GUILayout.Label(wp.World.DisplayName + ModL10n.T("  ·  游戏规则固定无特质，无法更改", "  ·  Fixed no traits (locked by game rules)"), ModUiTheme.SubLabelStyle);
                GUILayout.Space(6f);
                GUILayout.Label(ModL10n.T("提示：该行星设置了 disableWorldTraits，任何种子下都恒为「无特质」。仍可在下方为该行星添加间歇泉/火山条件。",
                    "This world has disableWorldTraits=true. You can still add geyser/volcano rules for it below."), ModUiTheme.SubLabelStyle);
                return;
            }

            int reqCnt = SeedPopCount(pc.RequiredMask);
            int forbCnt = SeedPopCount(pc.ForbiddenMask);
            string range = legal.MinTraits == legal.MaxTraits
                ? ModL10n.F("固定 {0} 个特质", "Fixed {0} traits", legal.MinTraits)
                : ModL10n.F("可生成 {0}~{1} 个特质", "{0}-{1} traits", legal.MinTraits, legal.MaxTraits);
            GUILayout.Label(string.Format("{0}  ·  {1}  ·  {2} {3}",
                wp.World.DisplayName, range, ModL10n.T("已选必选", "Required:"), reqCnt), ModUiTheme.BoldLabelStyle);

            GUILayout.BeginHorizontal();
            bool canBeEmpty = (legal.MinTraits == 0 && legal.FixedTraits.Count == 0);
            GUI.enabled = canBeEmpty;
            bool nextNo = ModUiTheme.DrawCheck(canBeEmpty && pc.RequireNoTraits, ModL10n.T("要求无特质", "Require none"));
            if (canBeEmpty && nextNo != pc.RequireNoTraits)
            {
                pc.RequireNoTraits = nextNo;
                if (nextNo) { pc.RequiredMask = 0; pc.ForbiddenMask = 0; }
            }
            GUI.enabled = !pc.RequireNoTraits;
            if (ModUiTheme.ToggleButton(ModL10n.F("必选 ({0})", "Req ({0})", reqCnt), _seedTraitMode == 0)) _seedTraitMode = 0;
            if (ModUiTheme.ToggleButton(ModL10n.F("排除 ({0})", "Ban ({0})", forbCnt), _seedTraitMode == 1)) _seedTraitMode = 1;
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("清空本星", "Clear Planet"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
            {
                pc.RequiredMask = 0; pc.ForbiddenMask = 0; pc.RequireNoTraits = false;
            }
            if (GUILayout.Button(ModL10n.T("清空全部", "Clear All"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
            {
                foreach (PlanetConstraint c in _seedConstraints.Values)
                { c.RequiredMask = 0; c.ForbiddenMask = 0; c.RequireNoTraits = false; }
            }
            GUILayout.EndHorizontal();

            // Build combined list: fixed + candidate traits
            List<WorldTraitDef> showList = new List<WorldTraitDef>();
            for (int i = 0; i < legal.FixedTraits.Count; i++)
                if (!legal.CandidateTraits.Contains(legal.FixedTraits[i])) showList.Add(legal.FixedTraits[i]);
            for (int i = 0; i < legal.CandidateTraits.Count; i++)
                showList.Add(legal.CandidateTraits[i]);

            GUI.enabled = !pc.RequireNoTraits;
            _seedTraitScroll = GUILayout.BeginScrollView(_seedTraitScroll, GUILayout.Height(112f));
            for (int i = 0; i < showList.Count; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 2; col++)
                {
                    int idx = i + col;
                    if (idx >= showList.Count) { GUILayout.FlexibleSpace(); continue; }
                    WorldTraitDef tr = showList[idx];
                    ulong bit = 1UL << tr.Index;
                    bool isReq = (pc.RequiredMask & bit) != 0;
                    bool isBan = (pc.ForbiddenMask & bit) != 0;
                    string prefix = isReq ? "✓ " : (isBan ? "✗ " : "");
                    string tag = isBan && _seedTraitMode == 0 ? ModL10n.T(" [排]", " [X]") : "";
                    GUIStyle bs = isReq ? ModUiTheme.ChipOnStyle : (isBan ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle);
                    if (GUILayout.Button(prefix + tr.DisplayName + tag, bs, GUILayout.ExpandWidth(true)))
                    {
                        _seedSelectedTraitId = tr.Id;
                        if (_seedTraitMode == 0)
                        {
                            if (isReq) pc.RequiredMask &= ~bit;
                            else if (reqCnt >= legal.MaxTraits)
                                SetSeedStatus(ModL10n.F("【提醒】{0} 最多生成 {1} 个特质，请先取消一项。", "Notice: {0} allows at most {1} traits.", wp.World.DisplayName, legal.MaxTraits), 2);
                            else
                            {
                                pc.RequiredMask |= bit;
                                pc.ForbiddenMask &= ~bit;
                                pc.RequireNoTraits = false;
                            }
                        }
                        else
                        {
                            if (isBan) pc.ForbiddenMask &= ~bit;
                            else
                            {
                                pc.ForbiddenMask |= bit;
                                pc.RequiredMask &= ~bit;
                                pc.RequireNoTraits = false;
                            }
                        }
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled = true;

            // Rule validation or selected trait description
            string vErr;
            List<PlanetConstraint> one = new List<PlanetConstraint>(1);
            one.Add(pc);
            if ((pc.RequiredMask != 0 || pc.ForbiddenMask != 0 || pc.RequireNoTraits) &&
                !SeedSearcher.ValidateConstraints(_seedCatalog, _seedCurCluster, one, out vErr))
            {
                GUILayout.Label(ModL10n.T("【提醒】", "Notice: ") + vErr, ModUiTheme.SubLabelStyle);
            }
            else if (!string.IsNullOrEmpty(_seedSelectedTraitId))
            {
                WorldTraitDef sel;
                if (_seedCatalog.TraitsById.TryGetValue(_seedSelectedTraitId, out sel))
                {
                    string desc = !string.IsNullOrEmpty(sel.Description) ? sel.Description : ModL10n.T("（无说明文本）", "(no description)");
                    GUILayout.Label("[" + sel.DisplayName + "] " + desc, ModUiTheme.SubLabelStyle);
                }
            }
            else
            {
                GUILayout.Label(ModL10n.F("仅展示当前行星规则允许的特质；最多可选 {0} 个（点击特质查看效果说明）",
                    "Only legal traits shown; max {0} (click a trait for details)", legal.MaxTraits), ModUiTheme.SubLabelStyle);
            }
        }

        void DrawSeedResultCard()
        {
            ModUiTheme.BeginCard(ModL10n.T("筛选控制与结果坐标（粘贴进游戏「坐标」框即可应用）", "Search Controls & Result Coordinate"));

            bool traitRunning = _seedTraitSearch != null && !_seedTraitSearch.Done;
            bool anyRunning = traitRunning || _seedSearchActive;

            GUILayout.BeginHorizontal();
            GUI.enabled = !anyRunning;
            if (GUILayout.Button(ModL10n.T("开始后台筛选", "Start Search"), ModUiTheme.AccButtonStyle, GUILayout.Width(116f), GUILayout.Height(28f)))
                StartSeedSearch(false);
            GUI.enabled = anyRunning;
            if (GUILayout.Button(ModL10n.T("停止", "Stop"), ModUiTheme.DangerButtonStyle, GUILayout.Width(60f), GUILayout.Height(28f)))
                StopSeedSearch();
            GUI.enabled = !anyRunning && _seedActiveSeed > 0 && (_seedCurCluster == null || _seedCurCluster.FixedCoordinate <= 0);
            if (GUILayout.Button(ModL10n.T("换下一个种子", "Next Seed"), ModUiTheme.ButtonStyle, GUILayout.Width(100f), GUILayout.Height(28f)))
                StartSeedSearch(true);
            GUI.enabled = true;

            GUILayout.Space(8f);
            Color prev = GUI.contentColor;
            if (_seedStatusTone == 1) GUI.contentColor = ModUiTheme.Acc;
            else if (_seedStatusTone == 2) GUI.contentColor = ModUiTheme.Warn;
            else if (_seedStatusTone == 3) GUI.contentColor = ModUiTheme.Err;
            GUILayout.Label(string.IsNullOrEmpty(_seedStatusText)
                ? ModL10n.T("选择至少一项特质后点击「开始后台筛选」（存档内可用）；下方添加喷泉条件需回主菜单。",
                    "Select traits and click Start Search (works in-save). POI rules require the Main Menu.")
                : _seedStatusText, ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
            GUI.contentColor = prev;
            GUILayout.EndHorizontal();

            // Coordinate row
            GUILayout.BeginHorizontal();
            string prevCoord = _seedCoordInput;
            _seedCoordInput = ModUiTheme.LabeledInput(ModL10n.T("目的地坐标", "Coord"), _seedCoordInput, 66f, 224f);
            if (!_seedCoordSuppressEval && !string.Equals(prevCoord, _seedCoordInput, StringComparison.Ordinal))
                EvaluateSeedCoordInput();

            if (GUILayout.Button(ModL10n.T("随机", "Rand"), ModUiTheme.ChipOffStyle, GUILayout.Width(44f)))
            {
                int r = UnityEngine.Random.Range(10000, 999999999);
                _seedCoordInput = CurrentFormattedSeedCoord(r);
                EvaluateSeedCoordInput();
                ModStorage.LastSeedCoord = _seedCoordInput;
                ModStorage.Save();
            }
            GUI.enabled = _seedActiveSeed > 0;
            if (GUILayout.Button(ModL10n.T("复制坐标", "Copy Coord"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
            {
                string full = CurrentFormattedSeedCoord(_seedActiveSeed);
                _seedCoordInput = full;
                GUIUtility.systemCopyBuffer = full;
                ModStorage.LastSeedCoord = full;
                ModStorage.Save();
                SetSeedStatus(ModL10n.T("已复制坐标：", "Copied coord: ") + full, 1);
            }
            if (GUILayout.Button(ModL10n.T("复制种子", "Copy Seed"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
            {
                string s = _seedActiveSeed.ToString(CultureInfo.InvariantCulture);
                GUIUtility.systemCopyBuffer = s;
                SetSeedStatus(ModL10n.T("已复制纯种子：", "Copied seed: ") + s, 1);
            }
            if (GUILayout.Button(ModL10n.T("预览地图", "Preview"), ModUiTheme.AccButtonStyle, GUILayout.Width(72f)))
            {
                _seedSubTab = 1;
                if (!_inSave) GenerateSeedPreviewForWorld(_seedPreviewWorldIdx, false);
                else LoadOfflineFavPreviewIfAny(_seedActiveSeed);
            }
            if (GUILayout.Button(ModL10n.T("★ 收藏", "★ Fav"), ModUiTheme.ChipOffStyle, GUILayout.Width(64f)))
                SaveCurrentSeedFavorite();
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.Label(ModL10n.T("纯种子：", "Seed: ") + (_seedActiveSeed > 0 ? _seedActiveSeed.ToString(CultureInfo.InvariantCulture) : "—"),
                ModUiTheme.SubLabelStyle, GUILayout.Width(120f));
            GUILayout.EndHorizontal();

            _seedResultScroll = GUILayout.BeginScrollView(_seedResultScroll, GUILayout.Height(58f));
            GUILayout.Label(string.IsNullOrEmpty(_seedPreviewText)
                ? ModL10n.T("输入种子/坐标或筛选命中后，这里将列出全星群每颗行星的特质摘要。",
                    "Cluster trait summary appears here once a seed is entered or matched.")
                : _seedPreviewText, ModUiTheme.SubLabelStyle);
            GUILayout.EndScrollView();

            ModUiTheme.EndCard();
        }

        void DrawSeedPoiFilterCard()
        {
            ModUiTheme.BeginCard(ModL10n.T("高级筛选：按间歇泉 / 火山 / 遗迹筛选（需在游戏主菜单执行）", "Advanced POI / Geyser Filter (Main Menu only)"));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_seedAdvExpanded ? ModL10n.T("收起高级规则", "Hide Rules") : ModL10n.T("展开高级规则", "Show Rules"),
                ModUiTheme.ChipOffStyle, GUILayout.Width(96f)))
                _seedAdvExpanded = !_seedAdvExpanded;
            ModUiTheme.DrawBadge(ModL10n.F("已添加 {0} 条", "{0} rules", _seedPoiRules.Count), _seedPoiRules.Count > 0 ? 1 : 0, GUILayout.Width(84f));
            if (_inSave)
                GUILayout.Label(ModL10n.T("（存档内无法扫描地图地形；纯特质筛种可直接点击上方「开始后台筛选」秒级运行）",
                    "(Terrain screening requires Main Menu; trait-only search runs at full speed in-save)"), ModUiTheme.SubLabelStyle);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!_seedAdvExpanded)
            {
                ModUiTheme.EndCard();
                return;
            }

            if (_seedOrderedPlacements.Count > 0)
            {
                if (_seedPoiPlanetIdx < 0 || _seedPoiPlanetIdx >= _seedOrderedPlacements.Count) _seedPoiPlanetIdx = 0;
                WorldPlacementDef pwp = _seedOrderedPlacements[_seedPoiPlanetIdx];
                ModPoiCatalogItem curType = s_poiCatalog[_seedPoiTypeIdx < s_poiCatalog.Length ? _seedPoiTypeIdx : 0];

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(22f)))
                    _seedPoiPlanetIdx = (_seedPoiPlanetIdx - 1 + _seedOrderedPlacements.Count) % _seedOrderedPlacements.Count;
                GUILayout.Label("[" + pwp.GroupLabel(_seedCatalogLangEn) + "] " + (pwp.World != null ? pwp.World.DisplayName : pwp.WorldId),
                    ModUiTheme.LabelStyle, GUILayout.Width(170f));
                if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(22f)))
                    _seedPoiPlanetIdx = (_seedPoiPlanetIdx + 1) % _seedOrderedPlacements.Count;

                if (GUILayout.Button(curType.Label, _seedPoiTypePickerOpen ? ModUiTheme.ChipOnStyle : ModUiTheme.ButtonStyle, GUILayout.Width(240f)))
                    _seedPoiTypePickerOpen = !_seedPoiTypePickerOpen;

                if (ModUiTheme.ToggleButton(_seedPoiCompareAtMost ? ModL10n.T("至多 <=", "<=") : ModL10n.T("至少 >=", ">="), _seedPoiCompareAtMost, GUILayout.Width(72f)))
                    _seedPoiCompareAtMost = !_seedPoiCompareAtMost;
                if (GUILayout.Button("-", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)) && _seedPoiCount > 0) _seedPoiCount--;
                GUILayout.Label(_seedPoiCount.ToString(CultureInfo.InvariantCulture), ModUiTheme.BoldLabelStyle, GUILayout.Width(20f));
                if (GUILayout.Button("+", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)) && _seedPoiCount < 9) _seedPoiCount++;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();

                if (_seedPoiTypePickerOpen)
                {
                    GUILayout.BeginHorizontal();
                    _seedPoiTypeSearch = ModUiTheme.LabeledInput(ModL10n.T("筛选类型", "Filter"), _seedPoiTypeSearch, 56f, 160f);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(ModL10n.T("关闭", "Close"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                        _seedPoiTypePickerOpen = false;
                    GUILayout.EndHorizontal();
                    _seedPoiTypeScroll = GUILayout.BeginScrollView(_seedPoiTypeScroll, GUILayout.Height(104f));
                    string pkw = (_seedPoiTypeSearch ?? "").Trim();
                    for (int i = 0; i < s_poiCatalog.Length; i++)
                    {
                        ModPoiCatalogItem item = s_poiCatalog[i];
                        if (pkw.Length > 0 && item.Label.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0 &&
                            item.PrefabId.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (GUILayout.Button(item.Label, i == _seedPoiTypeIdx ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                        {
                            _seedPoiTypeIdx = i;
                            _seedPoiTypePickerOpen = false;
                        }
                    }
                    GUILayout.EndScrollView();
                }

                GUILayout.BeginHorizontal();
                _seedPoiMaxDistInput = ModUiTheme.LabeledInput(ModL10n.T("距起点<=", "Dist<="), _seedPoiMaxDistInput, 54f, 48f);
                string prevYield = _seedPoiMinYieldInput;
                _seedPoiMinYieldInput = ModUiTheme.LabeledInput(ModL10n.T("均产>=", "Yield>="), _seedPoiMinYieldInput, 48f, 56f);
                if (!string.Equals(prevYield, _seedPoiMinYieldInput, StringComparison.Ordinal))
                {
                    float fy;
                    if (float.TryParse(_seedPoiMinYieldInput, NumberStyles.Float, CultureInfo.InvariantCulture, out fy) && fy > 0f)
                        _seedPoiMinGrade = 0;
                }
                GUILayout.Label("g/s", ModUiTheme.SubLabelStyle, GUILayout.Width(26f));
                GUILayout.Label(ModL10n.T("评级", "Grade"), ModUiTheme.SubLabelStyle, GUILayout.Width(36f));
                if (ModUiTheme.ToggleButton(ModL10n.T("不限", "Any"), _seedPoiMinGrade == 0, GUILayout.Width(42f))) _seedPoiMinGrade = 0;
                if (ModUiTheme.ToggleButton("S", _seedPoiMinGrade == 1, GUILayout.Width(28f))) { _seedPoiMinGrade = 1; _seedPoiMinYieldInput = "0"; }
                if (ModUiTheme.ToggleButton("A+", _seedPoiMinGrade == 2, GUILayout.Width(34f))) { _seedPoiMinGrade = 2; _seedPoiMinYieldInput = "0"; }
                if (ModUiTheme.ToggleButton("B+", _seedPoiMinGrade == 3, GUILayout.Width(34f))) { _seedPoiMinGrade = 3; _seedPoiMinYieldInput = "0"; }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ModL10n.T("添加条件", "Add Rule"), ModUiTheme.AccButtonStyle, GUILayout.Width(76f)))
                {
                    int maxDist = 0; int.TryParse(_seedPoiMaxDistInput, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxDist);
                    float minYield = 0f; float.TryParse(_seedPoiMinYieldInput, NumberStyles.Float, CultureInfo.InvariantCulture, out minYield);
                    if (_seedPoiMinGrade > 0) minYield = 0f;
                    _seedPoiRules.Add(new ModBoundPoiRule
                    {
                        PlacementIndex = pwp.PlacementIndex,
                        PlanetName = pwp.World != null ? pwp.World.DisplayName : pwp.WorldId,
                        PrefabId = curType.PrefabId,
                        Category = curType.Category,
                        DisplayName = curType.DisplayName,
                        CompareAtMost = _seedPoiCompareAtMost,
                        MinCount = Math.Max(0, _seedPoiCount),
                        MaxDist = Math.Max(0, maxDist),
                        MinYieldGps = Math.Max(0f, minYield),
                        MinGrade = _seedPoiMinGrade
                    });
                }
                if (GUILayout.Button(ModL10n.T("清空", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                    _seedPoiRules.Clear();
                GUILayout.EndHorizontal();
            }

            if (_seedPoiRules.Count > 0)
            {
                _seedPoiRulesScroll = GUILayout.BeginScrollView(_seedPoiRulesScroll, GUILayout.Height(62f));
                for (int i = 0; i < _seedPoiRules.Count; i++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(_seedPoiRules[i].FormatDisplay(), ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(26f)))
                    {
                        _seedPoiRules.RemoveAt(i);
                        GUILayout.EndHorizontal();
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }

            ModUiTheme.EndCard();
        }

        // ==================== SUB-TAB 1: MAP PREVIEW + CLUSTER OVERVIEW + LEDGER ====================

        void DrawSeedPreviewTab()
        {
            if (_inSave)
            {
                ModUiTheme.DrawBadge(ModL10n.T("当前处于存档内：实时生成地图与扫描整星群需回到游戏主菜单执行（防止干扰当前存档）；已有收藏离线缓存仍可查看。",
                    "In-Save: Live map generation & cluster scan require the Main Menu. Cached favorite previews remain viewable."), 2);
            }

            GUILayout.BeginHorizontal();
            GUI.enabled = !_inSave && _seedActiveSeed > 0 && !_seedClusterScanActive;
            if (GUILayout.Button(ModL10n.T("生成当前星预览", "Generate Planet"), ModUiTheme.AccButtonStyle))
                GenerateSeedPreviewForWorld(_seedPreviewWorldIdx, false);
            if (GUILayout.Button(ModL10n.T("扫描整星群总览", "Scan Whole Cluster"), ModUiTheme.ButtonStyle))
                StartClusterOverviewScan();
            GUI.enabled = _seedClusterScanActive;
            if (_seedClusterScanActive && GUILayout.Button(ModL10n.T("取消扫描", "Cancel Scan"), ModUiTheme.DangerButtonStyle))
                _seedClusterScanActive = false;
            GUI.enabled = true;

            if (ModUiTheme.ToggleButton(ModL10n.T("生态地形", "Biomes"), _seedPreviewMode == ModPreviewViewMode.ZoneBiome)) { _seedPreviewMode = ModPreviewViewMode.ZoneBiome; RenderSeedPreviewTex(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("元素色", "Elements"), _seedPreviewMode == ModPreviewViewMode.ElementColor)) { _seedPreviewMode = ModPreviewViewMode.ElementColor; RenderSeedPreviewTex(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("温度热图", "Temp"), _seedPreviewMode == ModPreviewViewMode.Temperature)) { _seedPreviewMode = ModPreviewViewMode.Temperature; RenderSeedPreviewTex(); }
            if (GUILayout.Button(ModL10n.T("★ 收藏", "★ Fav"), ModUiTheme.ChipOffStyle)) SaveCurrentSeedFavorite();
            if (_seedPreviewTex != null && GUILayout.Button(ModL10n.T("导出 PNG", "PNG"), ModUiTheme.ChipOffStyle)) ExportOverlayTexture(_seedPreviewTex, "preview_" + _seedActiveSeed + "_w" + _seedPreviewWorldIdx);
            GUILayout.EndHorizontal();

            // Planet selector row
            if (_seedOrderedPlacements.Count > 0)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < _seedOrderedPlacements.Count; i++)
                {
                    if (i > 0 && i % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                    WorldPlacementDef wp = _seedOrderedPlacements[i];
                    bool hasCache = _seedPreviewCacheSeed == _seedActiveSeed && _seedPreviewCache.ContainsKey(wp.PlacementIndex);
                    string nm = (hasCache ? "● " : "") + (wp.World != null ? wp.World.DisplayName : wp.WorldId);
                    if (ModUiTheme.ToggleButton(nm, _seedPreviewWorldIdx == wp.PlacementIndex))
                    {
                        _seedPreviewWorldIdx = wp.PlacementIndex;
                        ModMapPreviewData cached;
                        if (_seedPreviewCacheSeed == _seedActiveSeed && _seedPreviewCache.TryGetValue(wp.PlacementIndex, out cached))
                        {
                            SetActivePreviewData(cached);
                        }
                        else if (!_inSave && _seedActiveSeed > 0)
                        {
                            GenerateSeedPreviewForWorld(wp.PlacementIndex, false);
                        }
                    }
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }

            if (!string.IsNullOrEmpty(_seedPreviewLedger))
                ModUiTheme.DrawBadge(_seedPreviewLedger, 1, GUILayout.ExpandWidth(true));

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(430f, 290f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _seedPreviewCanvas.DrawAndHandle(cv, _seedPreviewTex, _seedPreviewData != null ? _seedPreviewData.Width : 0, _seedPreviewData != null ? _seedPreviewData.Height : 0, out cx, out cy);

            GUILayout.Space(6f);
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(332f), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.F("喷泉/遗迹 ({0})", "POIs ({0})", _seedPreviewData != null ? _seedPreviewData.Pois.Count : 0), _seedPreviewRightMode == 0))
                _seedPreviewRightMode = 0;
            if (ModUiTheme.ToggleButton(ModL10n.T("资源总账", "Ledger"), _seedPreviewRightMode == 1))
                _seedPreviewRightMode = 1;
            if (ModUiTheme.ToggleButton(ModL10n.T("整星群", "Cluster"), _seedPreviewRightMode == 2))
                _seedPreviewRightMode = 2;
            GUILayout.EndHorizontal();

            if (_seedPreviewRightMode == 0) DrawSeedPreviewPoiList();
            else if (_seedPreviewRightMode == 1) DrawSeedPreviewLedgerList();
            else DrawSeedClusterOverviewCards();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            if (_seedPreviewData != null && _seedPreviewCanvas.HoverValid && _seedPreviewData.Width > 0)
            {
                int idx = _seedPreviewCanvas.HoverSampleY * _seedPreviewData.Width + _seedPreviewCanvas.HoverSampleX;
                if (idx >= 0 && idx < _seedPreviewData.ElemIdx.Length)
                {
                    ushort ei = _seedPreviewData.ElemIdx[idx];
                    string en = ei < _seedPreviewData.Elements.Length ? _seedPreviewData.Elements[ei].Name : "";
                    string zn = (_seedPreviewData.ZoneType != null && idx < _seedPreviewData.ZoneType.Length)
                        ? ModMapPreviewData.GetZoneName(_seedPreviewData.ZoneType[idx]) : "";
                    float tc = _seedPreviewData.TempDeciC[idx] * 0.1f;
                    GUILayout.Label(ModL10n.F("光标格 ({0},{1}) · {2} · {3} · {4:0.#}℃", "Tile ({0},{1}) · {2} · {3} · {4:0.#}°C",
                        _seedPreviewCanvas.HoverSampleX, _seedPreviewCanvas.HoverSampleY, en, zn, tc), ModUiTheme.SubLabelStyle);
                }
            }
        }

        void DrawSeedPreviewPoiList()
        {
            if (_seedPreviewData == null)
            {
                GUILayout.Label(_inSave
                    ? ModL10n.T("请回到主菜单后点击「生成当前星预览」查看完整地形与间歇泉评级。", "Return to Main Menu to generate live terrain & geyser grades.")
                    : ModL10n.T("点击上方「生成当前星预览」查看地形、间歇泉评级与资源统计。", "Click Generate Planet to inspect terrain, geyser grades & POIs."),
                    ModUiTheme.SubLabelStyle);
                return;
            }
            GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "{0} ({1}×{2}) · {3}ms",
                _seedPreviewData.WorldName, _seedPreviewData.Width, _seedPreviewData.Height, _seedPreviewData.ElapsedMs), ModUiTheme.BoldLabelStyle);
            GUILayout.Label(ModL10n.T("特质：", "Traits: ") + (string.IsNullOrEmpty(_seedPreviewData.TraitsSummary) ? ModL10n.T("无", "None") : _seedPreviewData.TraitsSummary),
                ModUiTheme.SubLabelStyle);

            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("全部", "All"), _seedPreviewPoiCat == "all")) _seedPreviewPoiCat = "all";
            if (ModUiTheme.ToggleButton(ModL10n.T("金属", "Metal"), _seedPreviewPoiCat == "metal_volcano")) _seedPreviewPoiCat = "metal_volcano";
            if (ModUiTheme.ToggleButton(ModL10n.T("水源", "Water"), _seedPreviewPoiCat == "water_geyser")) _seedPreviewPoiCat = "water_geyser";
            if (ModUiTheme.ToggleButton(ModL10n.T("气体", "Gas"), _seedPreviewPoiCat == "gas_geyser")) _seedPreviewPoiCat = "gas_geyser";
            if (ModUiTheme.ToggleButton(ModL10n.T("油井", "Oil"), _seedPreviewPoiCat == "oil")) _seedPreviewPoiCat = "oil";
            GUILayout.EndHorizontal();

            _seedPoiScroll = GUILayout.BeginScrollView(_seedPoiScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _seedPreviewData.Pois.Count; i++)
            {
                ModPreviewPoi poi = _seedPreviewData.Pois[i];
                if (_seedPreviewPoiCat != "all" && !string.Equals(poi.Category, _seedPreviewPoiCat, StringComparison.OrdinalIgnoreCase)) continue;
                Color prev = GUI.contentColor;
                if (poi.HasGeyserStats) GUI.contentColor = GradeColor(poi.Grade);
                string txt = poi.DisplayName + " · " + poi.FormatDetailLine();
                if (GUILayout.Button(txt, _seedSelPoiIdx == i ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    _seedSelPoiIdx = i;
                GUI.contentColor = prev;
            }
            GUILayout.EndScrollView();

            if (_seedSelPoiIdx >= 0 && _seedSelPoiIdx < _seedPreviewData.Pois.Count)
            {
                ModPreviewPoi sp = _seedPreviewData.Pois[_seedSelPoiIdx];
                if (sp.HasGeyserStats)
                {
                    GUILayout.Label(string.Format(CultureInfo.InvariantCulture,
                        ModL10n.T("喷发 {0:0.#}s / 间歇 {1:0.#}s · 活跃 {2:0.#}周期 / 休眠 {3:0.#}周期",
                                  "Erupt {0:0.#}s / Idle {1:0.#}s · Active {2:0.#}c / Dormant {3:0.#}c"),
                        sp.EruptSec, sp.IdleSec, sp.ActiveCycles, sp.DormantCycles), ModUiTheme.SubLabelStyle);
                }
            }
        }

        void DrawSeedPreviewLedgerList()
        {
            _seedLedgerScroll = GUILayout.BeginScrollView(_seedLedgerScroll, GUILayout.ExpandHeight(true));
            if (_seedPreviewCacheSeed == _seedActiveSeed && _seedPreviewCache.Count > 0)
            {
                double allWater = 0, allGasW = 0, allMetal = 0;
                int allWaterN = 0, allGasN = 0, allMetalN = 0, allOilN = 0;
                foreach (KeyValuePair<int, ModMapPreviewData> kv in _seedPreviewCache)
                {
                    ModMapPreviewData md = kv.Value;
                    if (md == null) continue;
                    for (int i = 0; i < md.Pois.Count; i++)
                    {
                        ModPreviewPoi poi = md.Pois[i];
                        if (string.Equals(poi.Category, "oil", StringComparison.OrdinalIgnoreCase)) { allOilN++; continue; }
                        if (!poi.HasGeyserStats) continue;
                        string pid = (poi.PrefabId ?? "").ToLowerInvariant();
                        if (string.Equals(poi.Category, "water_geyser", StringComparison.OrdinalIgnoreCase) && !pid.Contains("sulfur") && !pid.Contains("oil_drip"))
                        { allWater += poi.AvgYieldGps * 0.001; allWaterN++; }
                        else if (string.Equals(poi.Category, "gas_geyser", StringComparison.OrdinalIgnoreCase))
                        {
                            allGasN++;
                            if (pid.Contains("methane") || pid.Contains("natural_gas")) allGasW += (poi.AvgYieldGps / 90.0) * 800.0;
                            else if (pid.Contains("hydrogen")) allGasW += (poi.AvgYieldGps / 100.0) * 800.0;
                        }
                        else if (string.Equals(poi.Category, "metal_volcano", StringComparison.OrdinalIgnoreCase))
                        { allMetal += poi.AvgYieldGps; allMetalN++; }
                    }
                }
                GUILayout.Label(ModL10n.F("全星群汇总（已扫描 {0}/{1} 星）", "Cluster Totals ({0}/{1} scanned)",
                    _seedPreviewCache.Count, _seedOrderedPlacements.Count), ModUiTheme.BoldLabelStyle);
                GUILayout.Label(ModL10n.F("供水：{0} 座 · {1:0.##} kg/s", "Water: {0} · {1:0.##} kg/s", allWaterN, allWater), ModUiTheme.LabelStyle);
                GUILayout.Label(ModL10n.F("气泉：{0} 座 · 约发电 {1:0} W", "Gas: {0} · ~{1:0} W", allGasN, allGasW), ModUiTheme.LabelStyle);
                GUILayout.Label(ModL10n.F("金属火山：{0} 座 · {1:0.#} g/s", "Metal: {0} · {1:0.#} g/s", allMetalN, allMetal), ModUiTheme.LabelStyle);
                GUILayout.Label(ModL10n.F("储油石：{0} 座", "Oil Reservoirs: {0}", allOilN), ModUiTheme.LabelStyle);
                GUILayout.Space(6f);
            }
            if (_seedPreviewElemCounts.Count > 0)
            {
                GUILayout.Label(ModL10n.T("当前星元素格数排行（Top 18）：", "Top Elements on Planet (Top 18):"), ModUiTheme.SubLabelStyle);
                for (int i = 0; i < _seedPreviewElemCounts.Count; i++)
                {
                    KeyValuePair<string, int> kv = _seedPreviewElemCounts[i];
                    GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "  {0}. {1}: {2}", i + 1, kv.Key, kv.Value), ModUiTheme.SubLabelStyle);
                }
            }
            GUILayout.EndScrollView();
        }

        void DrawSeedClusterOverviewCards()
        {
            _seedOverviewScroll = GUILayout.BeginScrollView(_seedOverviewScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _seedOrderedPlacements.Count; i++)
            {
                WorldPlacementDef wp = _seedOrderedPlacements[i];
                string wn = wp.World != null ? wp.World.DisplayName : wp.WorldId;
                ModMapPreviewData md = null;
                if (_seedPreviewCacheSeed == _seedActiveSeed)
                    _seedPreviewCache.TryGetValue(wp.PlacementIndex, out md);

                GUILayout.BeginVertical(ModUiTheme.CardStyle);
                GUILayout.BeginHorizontal();
                GUILayout.Label("[" + wp.GroupLabel(_seedCatalogLangEn) + "] " + wn, ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("查看", "Open"), ModUiTheme.ChipOnStyle, GUILayout.Width(48f)))
                {
                    _seedPreviewWorldIdx = wp.PlacementIndex;
                    _seedPreviewRightMode = 0;
                    if (md != null) SetActivePreviewData(md);
                    else if (!_inSave && _seedActiveSeed > 0) GenerateSeedPreviewForWorld(wp.PlacementIndex, false);
                }
                GUILayout.EndHorizontal();

                if (md != null)
                {
                    int mv = 0, wg = 0, sCnt = 0;
                    for (int pi = 0; pi < md.Pois.Count; pi++)
                    {
                        if (md.Pois[pi].Category == "metal_volcano") mv++;
                        else if (md.Pois[pi].Category == "water_geyser") wg++;
                        if (md.Pois[pi].Grade == 1) sCnt++;
                    }
                    GUILayout.Label(ModL10n.F("特质：{0}", "Traits: {0}", string.IsNullOrEmpty(md.TraitsSummary) ? ModL10n.T("无", "None") : md.TraitsSummary), ModUiTheme.SubLabelStyle);
                    GUILayout.Label(ModL10n.F("POI {0} · 金属火山 {1} · 水泉 {2} · S级 {3}", "POIs {0} · Metal {1} · Water {2} · S-Grade {3}",
                        md.Pois.Count, mv, wg, sCnt), ModUiTheme.SubLabelStyle);
                }
                else
                {
                    GUILayout.Label(ModL10n.T("尚未扫描（回主菜单点击「扫描整星群总览」）", "Not scanned yet"), ModUiTheme.SubLabelStyle);
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
        }

        // ==================== SUB-TAB 2: STARMAP ====================

        void DrawSeedStarmapTab()
        {
            if (_inSave)
                ModUiTheme.DrawBadge(ModL10n.T("当前处于存档内：DLC 太空星图需回到游戏主菜单生成。", "In-Save: Starmap generation requires the Main Menu."), 2);

            GUILayout.BeginHorizontal();
            GUI.enabled = !_inSave && _seedActiveSeed > 0;
            if (GUILayout.Button(ModL10n.T("生成太空星图 (仅主菜单)", "Generate Starmap (Main Menu)"), ModUiTheme.AccButtonStyle))
                GenerateStarmapNow();
            GUI.enabled = true;
            if (_seedStarmapTex != null && GUILayout.Button(ModL10n.T("导出星图 PNG", "Export PNG"), ModUiTheme.ButtonStyle))
                ExportOverlayTexture(_seedStarmapTex, "starmap_" + _seedActiveSeed);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(420f, 320f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _seedStarmapCanvas.DrawAndHandle(cv, _seedStarmapTex, 360, 360, out cx, out cy);
            GUILayout.Space(6f);
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(320f), GUILayout.ExpandHeight(true));
            if (_seedStarmapData != null)
            {
                GUILayout.Label(ModL10n.F("星群半径：{0} 环 · 星球 {1} · 兴趣点 {2}",
                    "Radius: {0} rings · Worlds: {1} · POIs: {2}",
                    _seedStarmapData.NumRings, _seedStarmapData.Worlds.Count, _seedStarmapData.Pois.Count), ModUiTheme.BoldLabelStyle);
                _seedStarmapScroll = GUILayout.BeginScrollView(_seedStarmapScroll, GUILayout.ExpandHeight(true));
                for (int i = 0; i < _seedStarmapData.Worlds.Count; i++)
                {
                    ModStarmapWorld w = _seedStarmapData.Worlds[i];
                    GUILayout.Label((w.IsStart ? ModL10n.T("[初始] ", "[Start] ") : ModL10n.T("[卫星] ", "[Moonlet] ")) + w.WorldName + " (" + w.X + "," + w.Y + ")", ModUiTheme.LabelStyle);
                }
                for (int i = 0; i < _seedStarmapData.Pois.Count; i++)
                {
                    ModStarmapPoi p = _seedStarmapData.Pois[i];
                    GUILayout.Label("  POI: " + p.DisplayName + " (" + p.Q + "," + p.R + ")", ModUiTheme.SubLabelStyle);
                }
                GUILayout.EndScrollView();
            }
            else
            {
                GUILayout.Label(ModL10n.T("在游戏主菜单点击「生成太空星图」查看六边形星图与兴趣点分布。",
                    "Click Generate Starmap from the Main Menu to inspect hex worlds & POIs."), ModUiTheme.SubLabelStyle);
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        // ==================== SUB-TAB 3: PRESETS · HISTORY · FAVORITES ====================

        void DrawSeedLibraryTab()
        {
            _seedTab3Scroll = GUILayout.BeginScrollView(_seedTab3Scroll, GUILayout.ExpandHeight(true));

            // Save current as user preset
            ModUiTheme.BeginCard(ModL10n.T("规则预设（保存/一键切换 DLC + 星群 + 特质 + 喷泉规则）", "Filter Presets (DLC + Cluster + Traits + POI Rules)"));
            GUILayout.BeginHorizontal();
            _seedPresetNameInput = ModUiTheme.LabeledInput(ModL10n.T("预设名", "Name"), _seedPresetNameInput, 48f, 220f);
            if (GUILayout.Button(ModL10n.T("保存当前条件为我的预设", "Save Current Preset"), ModUiTheme.AccButtonStyle, GUILayout.Width(164f)))
                SaveCurrentSeedPreset();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            // User presets
            for (int i = 0; i < ModStorage.SeedPresets.Count; i++)
            {
                ModSeedFilterPreset up = ModStorage.SeedPresets[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("[我的] ", "[User] ") + up.Name + "  (" + up.ClusterPath + ")", ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.ChipOnStyle, GUILayout.Width(54f)))
                    ApplySeedPreset(up);
                if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                {
                    ModStorage.SeedPresets.RemoveAt(i);
                    ModStorage.Save();
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.EndHorizontal();
            }

            // Built-in presets (parity with SeedFilterPresetSerializer.Builtins)
            List<ModSeedFilterPreset> builtins = GetBuiltinModSeedPresets();
            for (int i = 0; i < builtins.Count; i++)
            {
                ModSeedFilterPreset bp = builtins[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("[内置] ", "[Built-in] ") + bp.Name, ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.ChipOffStyle, GUILayout.Width(54f)))
                    ApplySeedPreset(bp);
                GUILayout.EndHorizontal();
            }
            ModUiTheme.EndCard();

            // Favorites
            ModUiTheme.BeginCard(ModL10n.F("收藏种子 ({0} 条)", "Favorite Seeds ({0})", ModStorage.FavoriteSeeds.Count));
            for (int i = 0; i < ModStorage.FavoriteSeeds.Count; i++)
            {
                ModFavoriteSeed fs = ModStorage.FavoriteSeeds[i];
                string dispCoord = !string.IsNullOrEmpty(fs.Coordinate) ? fs.Coordinate : (fs.ClusterName + " · " + fs.Seed);
                GUILayout.BeginHorizontal();
                GUILayout.Label(dispCoord + " · " + fs.TraitsSummary, ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("载入", "Load"), ModUiTheme.ChipOnStyle, GUILayout.Width(48f)))
                    ApplyFavoriteSeed(fs);
                if (GUILayout.Button(ModL10n.T("复制", "Copy"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                {
                    GUIUtility.systemCopyBuffer = !string.IsNullOrEmpty(fs.Coordinate) ? fs.Coordinate : fs.Seed.ToString(CultureInfo.InvariantCulture);
                    SetSeedStatus(ModL10n.T("已复制收藏种子", "Copied favorite seed"), 1);
                }
                if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                {
                    ModStorage.FavoriteSeeds.RemoveAt(i);
                    ModStorage.Save();
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.EndHorizontal();
            }
            ModUiTheme.EndCard();

            // Session history
            ModUiTheme.BeginCard(ModL10n.F("本次筛选历史 ({0} 条)", "Session History ({0})", _seedHistory.Count));
            for (int i = 0; i < _seedHistory.Count; i++)
            {
                ModSeedHistoryItem h = _seedHistory[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(h.Coordinate + " · " + h.ClusterName, ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("载入", "Load"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                {
                    _seedCoordInput = h.Coordinate;
                    EvaluateSeedCoordInput();
                    _seedSubTab = 0;
                }
                if (GUILayout.Button(ModL10n.T("复制", "Copy"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                {
                    GUIUtility.systemCopyBuffer = h.Coordinate;
                    SetSeedStatus(ModL10n.T("已复制历史坐标：", "Copied coord: ") + h.Coordinate, 1);
                }
                GUILayout.EndHorizontal();
            }
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        // ==================== SEARCH ENGINE (BACKGROUND TRAITS + MAIN-MENU POI) ====================

        void StartSeedSearch(bool findNext)
        {
            if (_seedCatalog == null || _seedCurCluster == null) return;
            StopSeedSearch();

            List<PlanetConstraint> constraints = new List<PlanetConstraint>(_seedConstraints.Values);
            bool hasTrait = false;
            for (int i = 0; i < constraints.Count; i++)
            {
                if (constraints[i].RequiredMask != 0 || constraints[i].ForbiddenMask != 0 || constraints[i].RequireNoTraits)
                { hasTrait = true; break; }
            }
            bool usePoi = _seedPoiRules.Count > 0;

            if (hasTrait || !usePoi)
            {
                string err;
                if (!SeedSearcher.ValidateConstraints(_seedCatalog, _seedCurCluster, constraints, out err))
                {
                    SetSeedStatus(ModL10n.T("【提醒】", "Notice: ") + err, 2);
                    return;
                }
            }

            if (usePoi && _inSave)
            {
                SetSeedStatus(ModL10n.T("【提醒】已添加间歇泉/火山条件，需回到游戏主菜单筛选；清空高级规则后可在存档内秒级筛特质。",
                    "POI rules require the Main Menu. Clear POI rules to run fast trait search in-save."), 2);
                return;
            }

            int startSeed;
            if (findNext && _seedActiveSeed > 0)
            {
                startSeed = _seedActiveSeed + 1;
                if (startSeed > SeedSearcher.MaxSearchSeed) startSeed = 1;
            }
            else
            {
                startSeed = new System.Random(Environment.TickCount).Next(1, 1800000000);
            }

            if (!usePoi)
            {
                // High-speed background pure-C# trait search (WORKS IN-SAVE & ON MAIN MENU)
                ModSeedTraitSearchState st = new ModSeedTraitSearchState
                {
                    Ctrl = new SearchControl(),
                    Cluster = _seedCurCluster
                };
                WorldGenCatalog catSnap = _seedCatalog;
                ClusterDef clSnap = _seedCurCluster;
                string tplSnap = _seedTemplateCoord;
                _seedTraitSearch = st;
                SetSeedStatus(ModL10n.T("正在后台多线程高速筛选特质…", "Searching traits on background threads…"), 2);

                st.Worker = new Thread(delegate()
                {
                    try
                    {
                        SeedSearchResult res = SeedSearcher.SearchSync(catSnap, clSnap, constraints, startSeed, tplSnap, st.Ctrl,
                            delegate(long tested, double elapsedMs)
                            {
                                st.Tested = tested;
                                st.ElapsedMs = elapsedMs;
                            });
                        st.Tested = Interlocked.Read(ref st.Ctrl.Tested);
                        st.Result = res;
                    }
                    catch (Exception ex) { st.Error = ex.Message; }
                    finally { st.Done = true; }
                });
                st.Worker.IsBackground = true;
                st.Worker.Start();
                return;
            }

            // Hybrid Trait + Multi-Rule POI screening (Main Menu only, no 300-seed limit!)
            Dictionary<int, List<ModBoundPoiRule>> grouped = new Dictionary<int, List<ModBoundPoiRule>>();
            for (int i = 0; i < _seedPoiRules.Count; i++)
            {
                ModBoundPoiRule b = _seedPoiRules[i];
                List<ModBoundPoiRule> rl;
                if (!grouped.TryGetValue(b.PlacementIndex, out rl))
                {
                    rl = new List<ModBoundPoiRule>();
                    grouped[b.PlacementIndex] = rl;
                }
                rl.Add(b);
            }
            _seedPoiGroups = new List<KeyValuePair<int, List<ModBoundPoiRule>>>(grouped);
            _seedPoiGroups.Sort(delegate(KeyValuePair<int, List<ModBoundPoiRule>> a, KeyValuePair<int, List<ModBoundPoiRule>> b)
            {
                int c = b.Value.Count.CompareTo(a.Value.Count);
                if (c != 0) return c;
                int aS = a.Key == _seedCurCluster.StartWorldIndex ? 0 : 1;
                int bS = b.Key == _seedCurCluster.StartWorldIndex ? 0 : 1;
                c = aS.CompareTo(bS);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });

            _seedPoiCtrl = new SearchControl();
            _seedPoiClusterSnap = _seedCurCluster;
            _seedPoiCatSnap = _seedCatalog;
            _seedPoiTplSnap = _seedTemplateCoord;
            _seedPoiDlcSnap = BuildSeedActiveDlcCsv();
            _seedPoiStoryArgSnap = string.IsNullOrEmpty(_seedStoryCode.Trim()) ? "-" : ("CODE:" + _seedStoryCode.Trim());
            _seedPoiMixSnap = _seedMixingCode.Trim();
            _seedPoiCurSeq = startSeed;
            _seedPoiTraitTested = 0;
            _seedPoiMapsTested = 0;
            _seedPoiBadSkipped = 0;
            _seedPoiConsecFails = 0;
            _seedPoiFallbackSingle = !string.IsNullOrEmpty(_seedPoiMixSnap) && _seedPoiMixSnap != "0";
            _seedPoiSw = Stopwatch.StartNew();
            _seedNextPoiStepAt = 0f;
            if (hasTrait && _seedCurCluster.FixedCoordinate <= 0)
                _seedPoiProducer = new CandidateSeedProducer(_seedCatalog, _seedCurCluster, constraints, startSeed, _seedPoiCtrl);
            _seedSearchActive = true;
            SetSeedStatus(ModL10n.T("高级筛选运行中（主菜单）：匹配特质后验证间歇泉/火山…", "Advanced screening active (Main Menu)…"), 2);
        }

        void StopSeedSearch()
        {
            ModSeedTraitSearchState ts = _seedTraitSearch;
            if (ts != null)
            {
                ts.Canceled = true;
                if (ts.Ctrl != null) ts.Ctrl.Stop = true;
                _seedTraitSearch = null;
            }
            if (_seedSearchActive)
            {
                _seedSearchActive = false;
                if (_seedPoiCtrl != null) _seedPoiCtrl.Stop = true;
                if (_seedPoiProducer != null) { try { _seedPoiProducer.Dispose(); } catch { } _seedPoiProducer = null; }
                SetSeedStatus(ModL10n.T("已停止筛选", "Search stopped"), 0);
            }
            _seedClusterScanActive = false;
        }

        void StopSeedPoiAndScanOnEnterSave()
        {
            if (_seedSearchActive)
            {
                _seedSearchActive = false;
                if (_seedPoiCtrl != null) _seedPoiCtrl.Stop = true;
                if (_seedPoiProducer != null) { try { _seedPoiProducer.Dispose(); } catch { } _seedPoiProducer = null; }
                SetSeedStatus(ModL10n.T("已进入存档，已停止主菜单地形筛选（纯特质筛种仍可在存档内使用）",
                    "Entered save; stopped Main Menu terrain screening (trait search still works in-save)"), 2);
            }
            _seedClusterScanActive = false;
        }

        void StepSeedSearchFrame()
        {
            // 1) Poll background pure-trait search
            if (_seedTraitSearch != null)
            {
                ModSeedTraitSearchState st = _seedTraitSearch;
                if (!st.Done)
                {
                    double rate = st.ElapsedMs > 1.0 ? (st.Tested / (st.ElapsedMs / 1000.0)) : 0;
                    SetSeedStatus(ModL10n.F("后台筛选中… 已检测 {0:N0} 个种子（约 {1:N0} 个/秒）",
                        "Searching… {0:N0} tested ({1:N0}/s)", st.Tested, rate), 2);
                }
                else
                {
                    _seedTraitSearch = null;
                    if (st.Canceled)
                    {
                        SetSeedStatus(ModL10n.F("已停止筛选（已检 {0:N0} 个）", "Stopped ({0:N0} tested)", st.Tested), 0);
                    }
                    else if (!string.IsNullOrEmpty(st.Error))
                    {
                        SetSeedStatus(ModL10n.T("【失败】", "Failed: ") + st.Error, 3);
                    }
                    else if (st.Result == null)
                    {
                        SetSeedStatus(ModL10n.T("未找到满足全部条件的种子，请放宽部分条件。", "No matching seed found; relax constraints."), 3);
                    }
                    else
                    {
                        FinishSeedSearchMatch(st.Cluster, st.Result, null,
                            ModL10n.F("特质已检 {0:N0} 个 · 耗时 {1:0.00}s", "{0:N0} traits · {1:0.00}s",
                                st.Result.SeedsTested, st.Result.ElapsedMs / 1000.0));
                    }
                }
            }

            // 2) Sequential Cluster Overview scan
            if (_seedClusterScanActive)
            {
                if (_inSave)
                {
                    StopSeedPoiAndScanOnEnterSave();
                }
                else if (Time.unscaledTime >= _seedNextClusterScanAt)
                {
                    _seedNextClusterScanAt = Time.unscaledTime + 0.08f;
                    if (_seedClusterScanRow >= _seedOrderedPlacements.Count)
                    {
                        _seedClusterScanActive = false;
                        SetSeedStatus(ModL10n.T("整星群总览扫描完成！", "Cluster overview scan complete!"), 1);
                    }
                    else
                    {
                        WorldPlacementDef wp = _seedOrderedPlacements[_seedClusterScanRow++];
                        SetSeedStatus(ModL10n.F("正在扫描整星群 ({0}/{1})：{2}…", "Scanning cluster ({0}/{1}): {2}…",
                            _seedClusterScanRow, _seedOrderedPlacements.Count, wp.World != null ? wp.World.DisplayName : wp.WorldId), 2);
                        GenerateSeedPreviewForWorld(wp.PlacementIndex, true);
                    }
                }
            }

            // 3) Hybrid Main-Menu POI search tick
            if (_seedSearchActive && Time.unscaledTime >= _seedNextPoiStepAt)
            {
                StepSeedPoiTick();
            }
        }

        void StepSeedPoiTick()
        {
            if (_inSave) { StopSeedPoiAndScanOnEnterSave(); return; }
            _seedNextPoiStepAt = Time.unscaledTime + 0.05f;

            int[] cands = new int[4];
            int count = 0;
            if (_seedPoiProducer != null)
            {
                count = _seedPoiProducer.TakeBatch(cands, cands.Length, 10);
                _seedPoiTraitTested = Interlocked.Read(ref _seedPoiCtrl.Tested);
                if (count == 0)
                {
                    if (_seedPoiProducer.IsExhausted)
                    {
                        StopSeedSearch();
                        SetSeedStatus(ModL10n.T("未在种子空间内找到满足全部条件的种子。", "No matching seed found."), 3);
                    }
                    else
                    {
                        SetSeedStatus(ModL10n.F("特质匹配中… 已检 {0:N0} · 地图 {1}", "Matching traits… {0:N0} · Maps {1}",
                            _seedPoiTraitTested, _seedPoiMapsTested), 2);
                    }
                    return;
                }
            }
            else
            {
                int nSeq = _seedPoiClusterSnap.FixedCoordinate > 0 ? 1 : 2;
                for (int i = 0; i < nSeq; i++)
                {
                    int s = _seedPoiClusterSnap.FixedCoordinate > 0 ? _seedPoiClusterSnap.FixedCoordinate : _seedPoiCurSeq;
                    cands[count++] = s;
                    _seedPoiTraitTested++;
                    if (_seedPoiClusterSnap.FixedCoordinate > 0) break;
                    _seedPoiCurSeq = s + 1;
                    if (_seedPoiCurSeq > SeedSearcher.MaxSearchSeed) _seedPoiCurSeq = 1;
                }
            }

            KeyValuePair<int, List<ModBoundPoiRule>> primary = _seedPoiGroups[0];
            int matchedSeed = 0;

            if (!_seedPoiFallbackSingle && _seedPoiClusterSnap.FixedCoordinate <= 0)
            {
                string rulesSpec = EncodeBatchPoiRulesSpec(primary.Value);
                string[] seedStrs = new string[count];
                for (int i = 0; i < count; i++) seedStrs[i] = cands[i].ToString(CultureInfo.InvariantCulture);
                string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|0|{1}|{2}|{3}|BATCHPOI|{4}|{5}|{6}",
                    _seedPoiClusterSnap.FilePath, primary.Key, _seedPoiDlcSnap, _seedPoiStoryArgSnap,
                    _seedPoiMixSnap, rulesSpec, string.Join(",", seedStrs));
                string p, e;
                bool ok = ExecOk(cmd, out p, out e);
                if (!ok && (e ?? "").IndexOf("batch-fallback", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _seedPoiFallbackSingle = true;
                }
                else if (ok && !string.IsNullOrEmpty(p))
                {
                    string[] tok = p.Replace("bmatch:", "").Replace("bmiss:", "").Split('|');
                    int ms = 0, chk = 0, skp = 0;
                    if (tok.Length >= 3)
                    {
                        int.TryParse(tok[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out ms);
                        int.TryParse(tok[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out chk);
                        int.TryParse(tok[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out skp);
                    }
                    _seedPoiMapsTested += chk + skp;
                    _seedPoiBadSkipped += skp;
                    if (chk > 0) _seedPoiConsecFails = 0;
                    else _seedPoiConsecFails += skp;
                    if (ms > 0) matchedSeed = ms;
                }
            }

            string tmpPath = Path.Combine(ModStorage.CacheDir, "seed_poi_tmp.onip");
            if (matchedSeed == 0 && (_seedPoiFallbackSingle || _seedPoiClusterSnap.FixedCoordinate > 0))
            {
                for (int i = 0; i < count; i++)
                {
                    int cand = cands[i];
                    string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}|FASTPOI",
                        _seedPoiClusterSnap.FilePath, cand, primary.Key, _seedPoiDlcSnap, _seedPoiStoryArgSnap, tmpPath, _seedPoiMixSnap);
                    string p, e;
                    _seedPoiMapsTested++;
                    if (ExecOk(cmd, out p, out e) && File.Exists(tmpPath))
                    {
                        ModMapPreviewData md = ModMapPreviewData.Read(tmpPath);
                        if (md != null && MatchesGroupRules(md, primary.Value))
                        {
                            matchedSeed = cand;
                            _seedPoiConsecFails = 0;
                            break;
                        }
                    }
                    else if (IsBadSeedErr(e))
                    {
                        _seedPoiBadSkipped++;
                        _seedPoiConsecFails++;
                    }
                }
            }

            if (_seedPoiConsecFails >= 25)
            {
                StopSeedSearch();
                SetSeedStatus(ModL10n.T("【失败】连续 25 个候选因布局冲突无法生成，请适当放宽特质条件。",
                    "25 consecutive candidates failed worldgen; please relax trait rules."), 3);
                return;
            }

            if (matchedSeed > 0)
            {
                // Verify secondary planet groups
                bool allOk = true;
                for (int gi = 1; gi < _seedPoiGroups.Count; gi++)
                {
                    KeyValuePair<int, List<ModBoundPoiRule>> grp = _seedPoiGroups[gi];
                    string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}|FASTPOI",
                        _seedPoiClusterSnap.FilePath, matchedSeed, grp.Key, _seedPoiDlcSnap, _seedPoiStoryArgSnap, tmpPath, _seedPoiMixSnap);
                    string p, e;
                    _seedPoiMapsTested++;
                    if (!ExecOk(cmd, out p, out e) || !File.Exists(tmpPath)) { allOk = false; break; }
                    ModMapPreviewData md = ModMapPreviewData.Read(tmpPath);
                    if (md == null || !MatchesGroupRules(md, grp.Value)) { allOk = false; break; }
                }

                if (allOk)
                {
                    // Render full previews for matched planets
                    Dictionary<int, ModMapPreviewData> maps = new Dictionary<int, ModMapPreviewData>();
                    for (int gi = 0; gi < _seedPoiGroups.Count; gi++)
                    {
                        int wi = _seedPoiGroups[gi].Key;
                        string outP = Path.Combine(ModStorage.CacheDir, "preview_w" + wi + ".onip");
                        string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}",
                            _seedPoiClusterSnap.FilePath, matchedSeed, wi, _seedPoiDlcSnap, _seedPoiStoryArgSnap, outP, _seedPoiMixSnap);
                        string p, e;
                        if (ExecOk(cmd, out p, out e) && File.Exists(outP))
                        {
                            ModMapPreviewData fullMd = ModMapPreviewData.Read(outP);
                            if (fullMd != null) maps[wi] = fullMd;
                        }
                    }

                    double sec = _seedPoiSw != null ? _seedPoiSw.Elapsed.TotalSeconds : 0;
                    SeedSearchResult res = new SeedSearchResult
                    {
                        Seed = matchedSeed,
                        Coordinate = SeedSearcher.FormatCoordinate(_seedPoiClusterSnap.CoordinatePrefix, matchedSeed, _seedPoiTplSnap),
                        SeedsTested = _seedPoiTraitTested,
                        ElapsedMs = sec * 1000.0,
                        PlanetTraits = _seedPoiCatSnap.EvaluateClusterSeed(_seedPoiClusterSnap, matchedSeed)
                    };
                    StopSeedSearch();
                    FinishSeedSearchMatch(_seedPoiClusterSnap, res, maps,
                        ModL10n.F("地图已验 {0} · 特质 {1:N0} · 耗时 {2:0.0}s", "{0} maps · {1:N0} traits · {2:0.0}s",
                            _seedPoiMapsTested, _seedPoiTraitTested, sec));
                    return;
                }
            }

            if (_seedPoiClusterSnap.FixedCoordinate > 0)
            {
                StopSeedSearch();
                SetSeedStatus(ModL10n.T("该星群为固定种子，无法满足全部喷泉/火山条件。", "Fixed-seed cluster cannot satisfy these POI rules."), 3);
                return;
            }

            double el = _seedPoiSw != null ? _seedPoiSw.Elapsed.TotalSeconds : 0;
            SetSeedStatus(ModL10n.F("喷泉筛选中 | 特质 {0:N0} · 地图 {1} · 跳过 {2} · {3:0}s",
                "POI search | Traits {0:N0} · Maps {1} · Skip {2} · {3:0}s",
                _seedPoiTraitTested, _seedPoiMapsTested, _seedPoiBadSkipped, el), 2);
        }

        static string EncodeBatchPoiRulesSpec(List<ModBoundPoiRule> rules)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < rules.Count; i++)
            {
                ModBoundPoiRule r = rules[i];
                if (i > 0) sb.Append(';');
                sb.Append(r.PrefabId).Append('~')
                  .Append(r.CompareAtMost ? "1" : "0").Append('~')
                  .Append(r.MinCount.ToString(CultureInfo.InvariantCulture)).Append('~')
                  .Append(r.MaxDist.ToString(CultureInfo.InvariantCulture)).Append('~')
                  .Append(r.MinYieldGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('~')
                  .Append(r.MinGrade.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static bool MatchesGroupRules(ModMapPreviewData md, List<ModBoundPoiRule> rules)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                ModBoundPoiRule r = rules[i];
                if (!md.MatchesPoiRule(r.PrefabId, r.CompareAtMost, r.MinCount, r.MaxDist, r.MinYieldGps, r.MinGrade))
                    return false;
            }
            return true;
        }

        void FinishSeedSearchMatch(ClusterDef cluster, SeedSearchResult res, Dictionary<int, ModMapPreviewData> maps, string note)
        {
            _seedLastResult = res;
            _seedActiveSeed = res.Seed;
            _seedCoordSuppressEval = true;
            _seedCoordInput = res.Coordinate;
            _seedCoordSuppressEval = false;
            ModStorage.LastSeedCoord = res.Coordinate;
            ModStorage.Save();

            _seedPreviewCache.Clear();
            _seedPreviewCacheSeed = res.Seed;
            if (maps != null && maps.Count > 0)
            {
                foreach (KeyValuePair<int, ModMapPreviewData> kv in maps)
                {
                    if (kv.Value != null) _seedPreviewCache[kv.Key] = kv.Value;
                    if (_seedPreviewData == null || kv.Key == _seedPreviewWorldIdx)
                    {
                        _seedPreviewWorldIdx = kv.Key;
                        SetActivePreviewData(kv.Value);
                    }
                }
            }

            _seedPreviewText = BuildSeedPreviewSummary(cluster, res, _seedPreviewCache);
            SetSeedStatus(ModL10n.T("已命中种子！", "Matched! ") + note, 1);

            _seedHistory.Insert(0, new ModSeedHistoryItem
            {
                Coordinate = res.Coordinate,
                ClusterName = cluster != null ? cluster.DisplayName : ""
            });
            if (_seedHistory.Count > 40) _seedHistory.RemoveRange(40, _seedHistory.Count - 40);
            Log(ModL10n.T("[完成] 种子筛选命中：", "[Done] Seed matched: ") + res.Coordinate, true);
        }

        // ==================== PREVIEW / STARMAP / PRESETS / FAVORITES ====================

        void SyncMenuGameCfg()
        {
            string p, e;
            if (!ExecOk("MENUCMD GETGAMECFG", out p, out e)) { SetSeedStatus(ModL10n.HumanizeErr(e), 3); return; }
            string oc = "", sc = "", mc = "";
            string[] parts = p.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("otherCode=", StringComparison.Ordinal)) oc = parts[i].Substring("otherCode=".Length);
                else if (parts[i].StartsWith("storyCode=", StringComparison.Ordinal)) sc = parts[i].Substring("storyCode=".Length);
                else if (parts[i].StartsWith("mixingCode=", StringComparison.Ordinal)) mc = parts[i].Substring("mixingCode=".Length);
            }
            _seedOtherCode = oc;
            _seedStoryCode = sc;
            _seedMixingCode = mc;
            string oN = string.IsNullOrEmpty(oc) ? "0" : oc;
            string sN = string.IsNullOrEmpty(sc) ? "0" : sc;
            string mN = string.IsNullOrEmpty(mc) ? "0" : mc;
            _seedTemplateCoord = (oN == "0" && sN == "0" && mN == "0") ? "" : (oN + "-" + sN + "-" + mN);
            SetSeedStatus(ModL10n.F("已同步游戏设置：难度={0} 故事={1} 混搭={2}", "Synced: Other={0} Story={1} Mix={2}", oN, sN, mN), 1);
        }

        void StartClusterOverviewScan()
        {
            if (_inSave || _seedActiveSeed <= 0 || _seedOrderedPlacements.Count == 0) return;
            _seedClusterScanActive = true;
            _seedClusterScanRow = 0;
            _seedNextClusterScanAt = 0f;
            _seedPreviewRightMode = 2;
        }

        void GenerateSeedPreviewForWorld(int worldIdx, bool quiet)
        {
            if (_inSave)
            {
                SetSeedStatus(ModL10n.HumanizeErr("ERR in-save-disabled"), 2);
                return;
            }
            if (_seedCurCluster == null || _seedActiveSeed <= 0)
            {
                SetSeedStatus(ModL10n.T("【提醒】请先输入有效正整数种子或先筛选命中一个种子。", "Enter a valid positive seed first."), 2);
                return;
            }
            string story = string.IsNullOrEmpty(_seedStoryCode.Trim()) ? "-" : ("CODE:" + _seedStoryCode.Trim());
            string outPath = Path.Combine(ModStorage.CacheDir, "preview_w" + worldIdx + ".onip");
            string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}",
                _seedCurCluster.FilePath, _seedActiveSeed, Math.Max(0, worldIdx), BuildSeedActiveDlcCsv(), story, outPath, _seedMixingCode.Trim());
            string p, e;
            if (ExecOk(cmd, out p, out e) && File.Exists(outPath))
            {
                ModMapPreviewData d = ModMapPreviewData.Read(outPath);
                if (d != null)
                {
                    if (_seedPreviewCacheSeed != _seedActiveSeed)
                    {
                        _seedPreviewCache.Clear();
                        _seedPreviewCacheSeed = _seedActiveSeed;
                    }
                    _seedPreviewCache[worldIdx] = d;
                    if (!quiet || _seedPreviewData == null || worldIdx == _seedPreviewWorldIdx)
                    {
                        _seedPreviewWorldIdx = worldIdx;
                        SetActivePreviewData(d);
                    }
                    if (!quiet) Log(ModL10n.T("[完成] 已生成地图预览：", "[Done] Preview generated: ") + d.WorldName, true);
                }
            }
            else if (!quiet)
            {
                string msg = ModL10n.HumanizeErr(e);
                SetSeedStatus(msg, 3);
                Log(ModL10n.T("[失败] ", "[Failed] ") + msg, true);
            }
        }

        void SetActivePreviewData(ModMapPreviewData d)
        {
            _seedPreviewData = d;
            _seedSelPoiIdx = -1;
            _seedPreviewCanvas.Reset();
            RenderSeedPreviewTex();
            _seedPreviewLedger = d != null ? d.ComputeLedgerSummary() : "";
            ComputeSeedPreviewElemCounts();
        }

        void RenderSeedPreviewTex()
        {
            if (_seedPreviewData != null) _seedPreviewData.RenderToTexture(_seedPreviewMode, ref _seedPreviewTex);
        }

        void ComputeSeedPreviewElemCounts()
        {
            _seedPreviewElemCounts.Clear();
            if (_seedPreviewData == null || _seedPreviewData.Elements.Length == 0 || _seedPreviewData.ElemIdx.Length == 0) return;
            int[] cnt = new int[_seedPreviewData.Elements.Length];
            for (int i = 0; i < _seedPreviewData.ElemIdx.Length; i++)
            {
                ushort ei = _seedPreviewData.ElemIdx[i];
                if (ei < cnt.Length) cnt[ei]++;
            }
            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < cnt.Length; i++)
            {
                if (cnt[i] <= 0) continue;
                string nm = _seedPreviewData.Elements[i].Name;
                if (string.IsNullOrEmpty(nm)) continue;
                list.Add(new KeyValuePair<string, int>(nm, cnt[i]));
            }
            list.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            int top = Math.Min(18, list.Count);
            for (int i = 0; i < top; i++) _seedPreviewElemCounts.Add(list[i]);
        }

        void GenerateStarmapNow()
        {
            if (_inSave)
            {
                SetSeedStatus(ModL10n.HumanizeErr("ERR in-save-disabled"), 2);
                return;
            }
            if (_seedCurCluster == null || _seedActiveSeed <= 0)
            {
                SetSeedStatus(ModL10n.T("【提醒】请先输入有效正整数种子。", "Enter a valid positive seed first."), 2);
                return;
            }
            string story = string.IsNullOrEmpty(_seedStoryCode.Trim()) ? "-" : ("CODE:" + _seedStoryCode.Trim());
            string outPath = Path.Combine(ModStorage.CacheDir, "starmap.onis");
            string cmd = string.Format(CultureInfo.InvariantCulture, "STARMAP {0}|{1}|{2}|{3}|{4}|{5}",
                _seedCurCluster.FilePath, _seedActiveSeed, BuildSeedActiveDlcCsv(), story, _seedMixingCode.Trim(), outPath);
            string p, e;
            if (ExecOk(cmd, out p, out e) && File.Exists(outPath))
            {
                _seedStarmapData = ModStarmapData.Read(outPath);
                _seedStarmapCanvas.Reset();
                if (_seedStarmapData != null) _seedStarmapData.RenderToTexture(ref _seedStarmapTex);
                Log(ModL10n.T("[完成] 已生成太空星图", "[Done] Starmap generated"), true);
            }
            else
            {
                string msg = ModL10n.HumanizeErr(e);
                SetSeedStatus(msg, 3);
                Log(ModL10n.T("[失败] ", "[Failed] ") + msg, true);
            }
        }

        void SaveCurrentSeedFavorite()
        {
            if (_seedCurCluster == null || _seedActiveSeed <= 0) return;
            string coord = CurrentFormattedSeedCoord(_seedActiveSeed);
            ModStorage.FavoriteSeeds.Insert(0, new ModFavoriteSeed
            {
                ClusterPath = _seedCurCluster.FilePath,
                ClusterName = _seedCurCluster.DisplayName,
                Seed = _seedActiveSeed,
                Coordinate = coord,
                DlcFlags = BuildSeedActiveDlcCsv(),
                StoryCode = _seedStoryCode,
                MixingCode = _seedMixingCode,
                TraitsSummary = _seedPreviewData != null ? _seedPreviewData.TraitsSummary : ""
            });
            ModStorage.Save();
            // Persist current preview file for offline in-save viewing
            if (_seedPreviewData != null)
            {
                try
                {
                    string src = Path.Combine(ModStorage.CacheDir, "preview_w" + _seedPreviewData.WorldIndex + ".onip");
                    if (File.Exists(src))
                    {
                        string dst = Path.Combine(ModStorage.FavPreviewsDir, _seedActiveSeed + "_w" + _seedPreviewData.WorldIndex + ".onip");
                        File.Copy(src, dst, true);
                    }
                }
                catch { }
            }
            SetSeedStatus(ModL10n.T("已收藏种子：", "Favorited: ") + coord, 1);
        }

        void LoadOfflineFavPreviewIfAny(int seed)
        {
            try
            {
                string path = Path.Combine(ModStorage.FavPreviewsDir, seed + "_w" + _seedPreviewWorldIdx + ".onip");
                if (File.Exists(path))
                {
                    ModMapPreviewData d = ModMapPreviewData.Read(path);
                    if (d != null)
                    {
                        _seedPreviewCacheSeed = seed;
                        _seedPreviewCache[_seedPreviewWorldIdx] = d;
                        SetActivePreviewData(d);
                    }
                }
            }
            catch { }
        }

        void ApplyFavoriteSeed(ModFavoriteSeed fs)
        {
            if (fs == null || _seedCatalog == null) return;
            if (_seedDlcs != null)
            {
                bool hasFlags = !string.IsNullOrEmpty(fs.DlcFlags);
                HashSet<string> wanted = hasFlags
                    ? new HashSet<string>(fs.DlcFlags.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string scopeDlc = "";
                if (!string.IsNullOrEmpty(fs.ClusterPath))
                {
                    int sep = fs.ClusterPath.IndexOf("::", StringComparison.Ordinal);
                    if (sep > 0)
                    {
                        string sc = fs.ClusterPath.Substring(0, sep).Trim().ToLowerInvariant();
                        if (sc == "expansion1") scopeDlc = "EXPANSION1_ID";
                        else if (sc == "dlc2") scopeDlc = "DLC2_ID";
                        else if (sc == "dlc3") scopeDlc = "DLC3_ID";
                        else if (sc == "dlc4") scopeDlc = "DLC4_ID";
                        else if (sc == "dlc5") scopeDlc = "DLC5_ID";
                    }
                }
                bool isBaseOnly = !string.IsNullOrEmpty(fs.ClusterPath) &&
                    (fs.ClusterPath.IndexOf("BaseGame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     string.Equals(fs.ClusterPath, "clusters/SandstoneDefault", StringComparison.OrdinalIgnoreCase));

                bool dlcChanged = false;
                for (int i = 0; i < _seedDlcs.Count; i++)
                {
                    string id = _seedDlcs[i].Id ?? "";
                    bool want = _seedDlcs[i].Enabled;
                    if (string.Equals(id, "EXPANSION1_ID", StringComparison.OrdinalIgnoreCase))
                    {
                        if (wanted.Contains("EXPANSION1_ID") || string.Equals(scopeDlc, "EXPANSION1_ID", StringComparison.OrdinalIgnoreCase))
                            want = _seedDlcs[i].Installed;
                        else if (hasFlags || isBaseOnly)
                            want = false;
                    }
                    else
                    {
                        if (_seedDlcs[i].Installed &&
                            (wanted.Contains(id) || string.Equals(id, scopeDlc, StringComparison.OrdinalIgnoreCase)))
                            want = true;
                    }
                    if (want != _seedDlcs[i].Enabled)
                    {
                        _seedDlcs[i].Enabled = want;
                        dlcChanged = true;
                    }
                }
                if (dlcChanged)
                    ReloadSeedCatalog(_seedSelectedStyleKey, fs.ClusterPath);
            }
            if (!string.IsNullOrEmpty(fs.ClusterPath))
            {
                for (int i = 0; i < _seedCatalog.Clusters.Count; i++)
                {
                    if (string.Equals(_seedCatalog.Clusters[i].FilePath, fs.ClusterPath, StringComparison.OrdinalIgnoreCase))
                    {
                        _seedSelectedStyleKey = _seedCatalog.Clusters[i].ClusterCategory;
                        SelectSeedCluster(_seedCatalog.Clusters[i], false);
                        break;
                    }
                }
            }
            _seedStoryCode = fs.StoryCode ?? "";
            _seedMixingCode = fs.MixingCode ?? "";
            string suffix;
            if (TryExtractSeedSuffix(fs.Coordinate, out suffix) && suffix != "0-0-0")
                _seedTemplateCoord = suffix;
            _seedCoordInput = !string.IsNullOrEmpty(fs.Coordinate)
                ? fs.Coordinate
                : CurrentFormattedSeedCoord(fs.Seed);
            EvaluateSeedCoordInput();
            LoadOfflineFavPreviewIfAny(fs.Seed);
            _seedSubTab = 0;
            SetSeedStatus(ModL10n.T("已载入收藏种子：", "Loaded favorite: ") + _seedCoordInput, 1);
        }

        // ==================== PRESETS ====================

        void SaveCurrentSeedPreset()
        {
            string name = (_seedPresetNameInput ?? "").Trim();
            if (name.Length == 0)
            {
                name = (_seedCurCluster != null ? _seedCurCluster.DisplayName : "ONI") + ModL10n.T(" 方案", " Preset");
            }
            StringBuilder plSb = new StringBuilder();
            foreach (KeyValuePair<int, PlanetConstraint> kv in _seedConstraints)
            {
                PlanetConstraint pc = kv.Value;
                if (pc.RequiredMask == 0 && pc.ForbiddenMask == 0 && !pc.RequireNoTraits) continue;
                if (plSb.Length > 0) plSb.Append(';');
                plSb.Append(pc.PlacementIndex).Append(':')
                    .Append(string.Join(",", ModTraitIdsFromMask(pc.RequiredMask).ToArray())).Append(':')
                    .Append(string.Join(",", ModTraitIdsFromMask(pc.ForbiddenMask).ToArray())).Append(':')
                    .Append(pc.RequireNoTraits ? "1" : "0");
            }
            StringBuilder poiSb = new StringBuilder();
            for (int i = 0; i < _seedPoiRules.Count; i++)
            {
                ModBoundPoiRule r = _seedPoiRules[i];
                if (poiSb.Length > 0) poiSb.Append(';');
                poiSb.Append(r.PlacementIndex).Append('~')
                     .Append(r.PrefabId).Append('~')
                     .Append(r.Category).Append('~')
                     .Append((r.DisplayName ?? "").Replace('~', ' ').Replace(';', ' ')).Append('~')
                     .Append(r.CompareAtMost ? "1" : "0").Append('~')
                     .Append(r.MinCount).Append('~')
                     .Append(r.MaxDist).Append('~')
                     .Append(r.MinYieldGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('~')
                     .Append(r.MinGrade);
            }

            ModSeedFilterPreset p = new ModSeedFilterPreset
            {
                Name = name,
                DlcMode = "REQUIRED_ONLY",
                StyleKey = _seedSelectedStyleKey,
                ClusterPath = _seedCurCluster != null ? _seedCurCluster.FilePath : "",
                EnabledDlcIds = BuildSeedActiveDlcCsv(),
                OtherCode = _seedOtherCode,
                StoryCode = _seedStoryCode,
                MixingCode = _seedMixingCode,
                CoordinateSuffix = _seedTemplateCoord,
                PlanetRulesSpec = plSb.ToString(),
                PoiRulesSpec = poiSb.ToString()
            };
            for (int i = ModStorage.SeedPresets.Count - 1; i >= 0; i--)
                if (string.Equals(ModStorage.SeedPresets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    ModStorage.SeedPresets.RemoveAt(i);
            ModStorage.SeedPresets.Insert(0, p);
            ModStorage.Save();
            SetSeedStatus(ModL10n.T("已保存预设：", "Saved preset: ") + name, 1);
        }

        List<string> ModTraitIdsFromMask(ulong mask)
        {
            List<string> ids = new List<string>();
            if (_seedCatalog == null || mask == 0) return ids;
            for (int i = 0; i < _seedCatalog.ActiveTraits.Count; i++)
            {
                WorldTraitDef t = _seedCatalog.ActiveTraits[i];
                if (t.Index < 64 && (mask & (1UL << t.Index)) != 0) ids.Add(t.Id);
            }
            return ids;
        }

        void ApplySeedPreset(ModSeedFilterPreset p)
        {
            if (p == null || _seedDlcs == null) return;
            HashSet<string> wanted = new HashSet<string>((p.EnabledDlcIds ?? "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            bool reqOnly = string.Equals(p.DlcMode, "REQUIRED_ONLY", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < _seedDlcs.Count; i++)
            {
                string id = _seedDlcs[i].Id ?? "";
                if (wanted.Contains(id))
                {
                    if (!_seedDlcs[i].Installed)
                    {
                        SetSeedStatus(ModL10n.T("【提醒】预设需要未安装的 DLC：", "Preset requires missing DLC: ") + id, 2);
                        return;
                    }
                    _seedDlcs[i].Enabled = true;
                }
                else if (!reqOnly || id == "EXPANSION1_ID")
                {
                    _seedDlcs[i].Enabled = false;
                }
            }

            ReloadSeedCatalog(p.StyleKey, p.ClusterPath);
            if (_seedCurCluster == null || !string.Equals(_seedCurCluster.FilePath, p.ClusterPath, StringComparison.OrdinalIgnoreCase))
            {
                SetSeedStatus(ModL10n.T("【提醒】无法切换到预设星群：", "Could not select cluster: ") + p.ClusterPath, 2);
                return;
            }

            _seedOtherCode = p.OtherCode ?? "";
            _seedStoryCode = p.StoryCode ?? "";
            _seedMixingCode = p.MixingCode ?? "";
            _seedTemplateCoord = p.CoordinateSuffix ?? "";
            _seedConstraints.Clear();
            for (int i = 0; i < _seedOrderedPlacements.Count; i++)
            {
                int idx = _seedOrderedPlacements[i].PlacementIndex;
                _seedConstraints[idx] = new PlanetConstraint { PlacementIndex = idx };
            }
            if (!string.IsNullOrEmpty(p.PlanetRulesSpec))
            {
                string[] entries = p.PlanetRulesSpec.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < entries.Length; i++)
                {
                    string[] cols = entries[i].Split(':');
                    if (cols.Length < 4) continue;
                    int idx;
                    if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx)) continue;
                    PlanetConstraint pc;
                    if (!_seedConstraints.TryGetValue(idx, out pc)) continue;
                    string[] req = cols[1].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    string[] ban = cols[2].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int r = 0; r < req.Length; r++)
                    {
                        WorldTraitDef td;
                        if (_seedCatalog.TraitsById.TryGetValue(req[r], out td) && td.Index < 64) pc.RequiredMask |= (1UL << td.Index);
                    }
                    for (int b = 0; b < ban.Length; b++)
                    {
                        WorldTraitDef td;
                        if (_seedCatalog.TraitsById.TryGetValue(ban[b], out td) && td.Index < 64) pc.ForbiddenMask |= (1UL << td.Index);
                    }
                    pc.RequireNoTraits = (cols[3] == "1");
                }
            }

            _seedPoiRules.Clear();
            if (!string.IsNullOrEmpty(p.PoiRulesSpec))
            {
                string[] entries = p.PoiRulesSpec.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < entries.Length; i++)
                {
                    string[] c = entries[i].Split('~');
                    if (c.Length < 9) continue;
                    int idx = 0, mc = 1, md = 0; float my = 0f; byte mg = 0;
                    int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx);
                    int.TryParse(c[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out mc);
                    int.TryParse(c[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out md);
                    float.TryParse(c[7], NumberStyles.Float, CultureInfo.InvariantCulture, out my);
                    byte.TryParse(c[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out mg);
                    string pn = "";
                    for (int w = 0; w < _seedOrderedPlacements.Count; w++)
                        if (_seedOrderedPlacements[w].PlacementIndex == idx)
                        { pn = _seedOrderedPlacements[w].World != null ? _seedOrderedPlacements[w].World.DisplayName : _seedOrderedPlacements[w].WorldId; break; }
                    _seedPoiRules.Add(new ModBoundPoiRule
                    {
                        PlacementIndex = idx,
                        PlanetName = pn,
                        PrefabId = c[1],
                        Category = c[2],
                        DisplayName = c[3],
                        CompareAtMost = (c[4] == "1"),
                        MinCount = mc,
                        MaxDist = md,
                        MinYieldGps = my,
                        MinGrade = mg
                    });
                }
            }
            _seedSubTab = 0;
            SetSeedStatus(ModL10n.T("已应用筛选预设：", "Applied preset: ") + p.Name, 1);
        }

        static List<ModSeedFilterPreset> GetBuiltinModSeedPresets()
        {
            List<ModSeedFilterPreset> list = new List<ModSeedFilterPreset>();
            list.Add(new ModSeedFilterPreset
            {
                Name = ModL10n.T("经典砂岩 · 副星富矿 + 主星双金属火山", "Classic Terrania · Rich Warp + 2 Metal Volcanoes"),
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutVanillaStyle",
                ClusterPath = "expansion1::clusters/VanillaSandstoneCluster",
                EnabledDlcIds = "EXPANSION1_ID",
                PlanetRulesSpec = "1:traits/MetalRich,traits/Geodes::0",
                PoiRulesSpec = "0~@metal_volcano~metal_volcano~金属火山（任意种）~0~2~0~0~0"
            });
            list.Add(new ModSeedFilterPreset
            {
                Name = ModL10n.T("森林小行星 · 低温冰川富矿 + 双水泉", "Forest Moonlet · Glaciers + Rich + 2 Water"),
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutStyle",
                ClusterPath = "expansion1::clusters/ForestStartCluster",
                EnabledDlcIds = "EXPANSION1_ID",
                PlanetRulesSpec = "0:traits/GlaciersLarge,traits/MetalRich:traits/SlimeSplats:0",
                PoiRulesSpec = "0~@water_geyser~water_geyser~水源/液泉（任意种）~0~2~0~0~0"
            });
            list.Add(new ModSeedFilterPreset
            {
                Name = ModL10n.T("金属沼泽星 · 金属富足 + 三金属火山", "Metallic Swampy · Rich + 3 Metal Volcanoes"),
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutStyle",
                ClusterPath = "expansion1::clusters/MiniClusterMetallicSwampyStart",
                EnabledDlcIds = "EXPANSION1_ID",
                PlanetRulesSpec = "1:traits/MetalRich::0",
                PoiRulesSpec = "1~@metal_volcano~metal_volcano~金属火山（任意种）~0~3~0~0~0"
            });
            list.Add(new ModSeedFilterPreset
            {
                Name = ModL10n.T("冰冻砂岩(冰霜星) · 冰川富矿无粘液", "Classic Rime · Glaciers + Rich, No Slime"),
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutVanillaStyle",
                ClusterPath = "expansion1::clusters/VanillaSandstoneFrozenCluster",
                EnabledDlcIds = "EXPANSION1_ID",
                PlanetRulesSpec = "0:traits/GlaciersLarge,traits/MetalRich:traits/SlimeSplats:0",
                PoiRulesSpec = ""
            });
            return list;
        }
    }
}
