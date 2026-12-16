using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ONITrainer
{
    public sealed class PlanetTraitPreset
    {
        public int PlacementIndex;
        public string WorldId;
        public List<string> RequiredTraitIds = new List<string>();
        public List<string> ForbiddenTraitIds = new List<string>();
        public bool RequireNoTraits;
    }

    public sealed class PoiRulePreset
    {
        public int PlacementIndex;
        public string WorldId;
        public string PrefabId;
        public string Category;
        public string DisplayName;
        public int MinCount;
        public bool CompareAtMost;
        public int MaxDist;
        public float MinYieldGps;
        public byte MinGrade;
    }

    public sealed class SeedFilterPreset
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;
        public string Name;
        public string DlcMode;
        public string StyleKey;
        public string ClusterPath;
        public List<string> EnabledDlcIds = new List<string>();
        public string OtherCode = "";
        public string StoryCode = "";
        public string MixingCode = "";
        public string StoryIdsCsv = "";
        public string CoordinateSuffix = "";
        public List<PlanetTraitPreset> PlanetRules = new List<PlanetTraitPreset>();
        public List<PoiRulePreset> PoiRules = new List<PoiRulePreset>();
        public bool? AdvancedMode;
        public int? ParallelWorkers;
        public string CreatedAt;
    }

    internal static class SeedFilterPresetSerializer
    {
        static readonly JavaScriptSerializer s_json = new JavaScriptSerializer
        {
            MaxJsonLength = 16 * 1024 * 1024,
            RecursionLimit = 64
        };

        public static string UserPresetsPath
        {
            get
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(app, "ONITrainer"), "filter-presets.json");
            }
        }

        public static List<SeedFilterPreset> LoadUserPresets()
        {
            List<SeedFilterPreset> result = new List<SeedFilterPreset>();
            try
            {
                string path = UserPresetsPath;
                if (!File.Exists(path)) return result;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return result;
                SeedFilterPreset[] arr = s_json.Deserialize<SeedFilterPreset[]>(raw);
                if (arr == null) return result;
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i] == null) continue;
                    Normalize(arr[i]);
                    string err;
                    if (ValidateBasic(arr[i], out err))
                        result.Add(arr[i]);
                }
            }
            catch { }
            return result;
        }

        public static void SaveUserPreset(SeedFilterPreset preset)
        {
            if (preset == null) throw new ArgumentNullException("preset");
            Normalize(preset);
            string err;
            if (!ValidateBasic(preset, out err)) throw new FormatException(err);

            List<SeedFilterPreset> all = LoadUserPresets();
            int existing = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Name, preset.Name, StringComparison.OrdinalIgnoreCase))
                {
                    existing = i;
                    break;
                }
            }
            if (existing >= 0) all[existing] = preset;
            else all.Add(preset);

            SaveUserPresetList(all);
        }

        public static bool DeleteUserPreset(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            List<SeedFilterPreset> all = LoadUserPresets();
            int removed = 0;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (string.Equals(all[i].Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    all.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0) SaveUserPresetList(all);
            return removed > 0;
        }

        static void SaveUserPresetList(List<SeedFilterPreset> all)
        {
            string path = UserPresetsPath;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string json = s_json.Serialize(all.ToArray());
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
        }

        public static string Serialize(SeedFilterPreset preset)
        {
            if (preset == null) throw new ArgumentNullException("preset");
            return s_json.Serialize(preset);
        }

        public static SeedFilterPreset Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("预设文件为空");
            SeedFilterPreset preset = s_json.Deserialize<SeedFilterPreset>(json);
            if (preset == null) throw new FormatException("预设根节点不是对象");
            Normalize(preset);
            string error;
            if (!ValidateBasic(preset, out error)) throw new FormatException(error);
            return preset;
        }

        public static bool TryLoad(string path, out SeedFilterPreset preset, out string error)
        {
            preset = null;
            error = null;
            try
            {
                if (!File.Exists(path)) { error = "预设文件不存在"; return false; }
                preset = Deserialize(File.ReadAllText(path, Encoding.UTF8));
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        public static void Save(string path, SeedFilterPreset preset)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("path is empty");
            string json = Serialize(preset);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(true));
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
        }

        public static bool ValidateBasic(SeedFilterPreset preset, out string error)
        {
            error = null;
            if (preset == null) { error = "预设为空"; return false; }
            if (preset.SchemaVersion != SeedFilterPreset.CurrentSchemaVersion)
            {
                error = "不支持的 schemaVersion：" + preset.SchemaVersion;
                return false;
            }
            if (string.IsNullOrWhiteSpace(preset.Name)) { error = "预设缺少 Name"; return false; }
            if (string.IsNullOrWhiteSpace(preset.StyleKey)) { error = "预设缺少 StyleKey"; return false; }
            if (string.IsNullOrWhiteSpace(preset.ClusterPath)) { error = "预设缺少 ClusterPath"; return false; }
            if (preset.EnabledDlcIds == null) preset.EnabledDlcIds = new List<string>();
            if (preset.PlanetRules == null) preset.PlanetRules = new List<PlanetTraitPreset>();
            if (preset.PoiRules == null) preset.PoiRules = new List<PoiRulePreset>();

            HashSet<int> seenPlanets = new HashSet<int>();
            for (int i = 0; i < preset.PlanetRules.Count; i++)
            {
                PlanetTraitPreset r = preset.PlanetRules[i];
                if (r == null) { error = "PlanetRules 包含空项"; return false; }
                if (r.PlacementIndex < 0 || r.PlacementIndex > 64) { error = "PlanetRules PlacementIndex 越界"; return false; }
                if (!seenPlanets.Add(r.PlacementIndex)) { error = "PlanetRules PlacementIndex 重复：" + r.PlacementIndex; return false; }
                if (r.RequiredTraitIds == null) r.RequiredTraitIds = new List<string>();
                if (r.ForbiddenTraitIds == null) r.ForbiddenTraitIds = new List<string>();
                if (r.RequireNoTraits && (r.RequiredTraitIds.Count != 0 || r.ForbiddenTraitIds.Count != 0))
                {
                    error = "RequireNoTraits=true 时不能同时设置必选/排除特质";
                    return false;
                }
            }

            for (int i = 0; i < preset.PoiRules.Count; i++)
            {
                PoiRulePreset r = preset.PoiRules[i];
                if (r == null) { error = "PoiRules 包含空项"; return false; }
                if (r.PlacementIndex < 0 || r.PlacementIndex > 64) { error = "PoiRules PlacementIndex 越界"; return false; }
                if (string.IsNullOrWhiteSpace(r.PrefabId)) { error = "PoiRules 缺少 PrefabId"; return false; }
                if (r.MinCount < 0 || r.MinCount > 99) { error = "PoiRules MinCount 越界"; return false; }
                if (r.MaxDist < 0 || r.MaxDist > 5000) { error = "PoiRules MaxDist 越界"; return false; }
                if (r.MinYieldGps < 0f || r.MinYieldGps > 1000000f) { error = "PoiRules MinYieldGps 越界"; return false; }
                if (r.MinGrade > 3) { error = "PoiRules MinGrade 越界"; return false; }
            }
            return true;
        }

        public static bool ValidateCatalog(SeedFilterPreset preset, WorldGenCatalog catalog, out string error)
        {
            error = null;
            if (catalog == null) { error = "尚未加载游戏世界生成目录"; return false; }
            bool styleOk = false;
            List<KeyValuePair<string, string>> styles = catalog.GetStyleOptions();
            for (int i = 0; i < styles.Count; i++)
                if (string.Equals(styles[i].Key, preset.StyleKey, StringComparison.OrdinalIgnoreCase)) { styleOk = true; break; }
            if (!styleOk) { error = "当前 DLC 组合不包含预设的小行星风格：" + preset.StyleKey; return false; }

            ClusterDef cluster = null;
            for (int i = 0; i < catalog.Clusters.Count; i++)
                if (string.Equals(catalog.Clusters[i].FilePath, preset.ClusterPath, StringComparison.OrdinalIgnoreCase)) { cluster = catalog.Clusters[i]; break; }
            if (cluster == null) { error = "当前 DLC 组合不包含预设星群：" + preset.ClusterPath; return false; }

            for (int i = 0; i < preset.EnabledDlcIds.Count; i++)
            {
                string id = preset.EnabledDlcIds[i];
                if (string.IsNullOrEmpty(id)) continue;
                if (!catalog.ActiveDlcIds.Contains(id))
                {
                    error = "预设需要 DLC：" + id;
                    return false;
                }
            }

            List<WorldPlacementDef> placements = cluster.GetOrderedPlacements();
            for (int i = 0; i < preset.PlanetRules.Count; i++)
            {
                PlanetTraitPreset r = preset.PlanetRules[i];
                WorldPlacementDef wp = FindPlacement(placements, r.PlacementIndex, r.WorldId);
                if (wp == null) { error = "预设行星不存在：" + r.PlacementIndex + " / " + r.WorldId; return false; }
                for (int t = 0; t < r.RequiredTraitIds.Count; t++)
                    if (!catalog.TraitsById.ContainsKey(r.RequiredTraitIds[t])) { error = "未知必选特质：" + r.RequiredTraitIds[t]; return false; }
                for (int t = 0; t < r.ForbiddenTraitIds.Count; t++)
                    if (!catalog.TraitsById.ContainsKey(r.ForbiddenTraitIds[t])) { error = "未知排除特质：" + r.ForbiddenTraitIds[t]; return false; }
            }

            List<PoiFilterCatalogEntry> poiCatalog = MapPreviewData.GetFilterCatalog();
            for (int i = 0; i < preset.PoiRules.Count; i++)
            {
                PoiRulePreset r = preset.PoiRules[i];
                WorldPlacementDef wp = FindPlacement(placements, r.PlacementIndex, r.WorldId);
                if (wp == null) { error = "预设 POI 行星不存在：" + r.PlacementIndex + " / " + r.WorldId; return false; }
                bool found = false;
                for (int p = 0; p < poiCatalog.Count; p++)
                {
                    if (string.Equals(poiCatalog[p].PrefabId, r.PrefabId, StringComparison.OrdinalIgnoreCase) ||
                        (r.PrefabId.StartsWith("@", StringComparison.Ordinal) && string.Equals(poiCatalog[p].Category, r.PrefabId.Substring(1), StringComparison.OrdinalIgnoreCase)))
                    { found = true; break; }
                }
                if (!found) { error = "未知 POI 类型：" + r.PrefabId; return false; }
            }
            return true;
        }

        public static WorldPlacementDef FindPlacement(List<WorldPlacementDef> placements, int index, string worldId)
        {
            for (int i = 0; i < placements.Count; i++)
            {
                if (placements[i].PlacementIndex != index) continue;
                if (!string.IsNullOrEmpty(worldId) && !string.Equals(placements[i].WorldId, worldId, StringComparison.OrdinalIgnoreCase)) continue;
                return placements[i];
            }
            return null;
        }

        public static List<SeedFilterPreset> Builtins()
        {
            List<SeedFilterPreset> list = new List<SeedFilterPreset>();

            // 1. Classic Sandstone: Planet 0 (VanillaSandstoneDefault) has disableWorldTraits=true -> check metal volcanoes on Planet 0 + traits on Planet 1
            list.Add(new SeedFilterPreset
            {
                Name = "经典砂岩 · 副星富矿 + 主星双金属火山",
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutVanillaStyle",
                ClusterPath = "expansion1::clusters/VanillaSandstoneCluster",
                EnabledDlcIds = new List<string> { "EXPANSION1_ID" },
                AdvancedMode = true,
                ParallelWorkers = -1,
                PlanetRules = new List<PlanetTraitPreset>
                {
                    new PlanetTraitPreset
                    {
                        PlacementIndex = 1,
                        WorldId = "expansion1::worlds/MediumRadioactiveVanillaWarpPlanet",
                        RequiredTraitIds = new List<string> { "traits/MetalRich", "traits/Geodes" }
                    }
                },
                PoiRules = new List<PoiRulePreset>
                {
                    new PoiRulePreset
                    {
                        PlacementIndex = 0,
                        WorldId = "expansion1::worlds/VanillaSandstoneDefault",
                        PrefabId = "@metal_volcano",
                        Category = "metal_volcano",
                        DisplayName = "金属火山（任意种）",
                        MinCount = 2
                    }
                }
            });

            // 2. Spaced Out Forest Moonlet: Giant Glaciers + MetalRich + no SlimeSplats + >=2 Water Geysers
            list.Add(new SeedFilterPreset
            {
                Name = "森林小行星 · 低温冰川富矿 + 双水泉",
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutStyle",
                ClusterPath = "expansion1::clusters/ForestStartCluster",
                EnabledDlcIds = new List<string> { "EXPANSION1_ID" },
                AdvancedMode = true,
                ParallelWorkers = -1,
                PlanetRules = new List<PlanetTraitPreset>
                {
                    new PlanetTraitPreset
                    {
                        PlacementIndex = 0,
                        WorldId = "expansion1::worlds/ForestMoonlet",
                        RequiredTraitIds = new List<string> { "traits/GlaciersLarge", "traits/MetalRich" },
                        ForbiddenTraitIds = new List<string> { "traits/SlimeSplats" }
                    }
                },
                PoiRules = new List<PoiRulePreset>
                {
                    new PoiRulePreset
                    {
                        PlacementIndex = 0,
                        WorldId = "expansion1::worlds/ForestMoonlet",
                        PrefabId = "@water_geyser",
                        Category = "water_geyser",
                        DisplayName = "水源 / 液泉（任意种）",
                        MinCount = 2
                    }
                }
            });

            // 3. Mini Metallic Swampy Start (startWorldIndex=1): Legal MetalRich + >=3 metal volcanoes
            list.Add(new SeedFilterPreset
            {
                Name = "金属沼泽星 · 金属富足 + 三金属火山",
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutStyle",
                ClusterPath = "expansion1::clusters/MiniClusterMetallicSwampyStart",
                EnabledDlcIds = new List<string> { "EXPANSION1_ID" },
                AdvancedMode = true,
                ParallelWorkers = -1,
                PlanetRules = new List<PlanetTraitPreset>
                {
                    new PlanetTraitPreset
                    {
                        PlacementIndex = 1,
                        WorldId = "expansion1::worlds/MiniMetallicSwampyStart",
                        RequiredTraitIds = new List<string> { "traits/MetalRich" }
                    }
                },
                PoiRules = new List<PoiRulePreset>
                {
                    new PoiRulePreset
                    {
                        PlacementIndex = 1,
                        WorldId = "expansion1::worlds/MiniMetallicSwampyStart",
                        PrefabId = "@metal_volcano",
                        Category = "metal_volcano",
                        DisplayName = "金属火山（任意种）",
                        MinCount = 3
                    }
                }
            });

            // 4. Classic Rime (VanillaSandstoneFrozen): GlaciersLarge + MetalRich - SlimeSplats (trait-only ultra-fast)
            list.Add(new SeedFilterPreset
            {
                Name = "冰冻砂岩(冰霜星) · 冰川富矿无粘液",
                DlcMode = "REQUIRED_ONLY",
                StyleKey = "SpacedOutVanillaStyle",
                ClusterPath = "expansion1::clusters/VanillaSandstoneFrozenCluster",
                EnabledDlcIds = new List<string> { "EXPANSION1_ID" },
                AdvancedMode = false,
                ParallelWorkers = -1,
                PlanetRules = new List<PlanetTraitPreset>
                {
                    new PlanetTraitPreset
                    {
                        PlacementIndex = 0,
                        WorldId = "expansion1::worlds/VanillaSandstoneFrozen",
                        RequiredTraitIds = new List<string> { "traits/GlaciersLarge", "traits/MetalRich" },
                        ForbiddenTraitIds = new List<string> { "traits/SlimeSplats" }
                    }
                }
            });

            for (int i = 0; i < list.Count; i++)
            {
                list[i].SchemaVersion = SeedFilterPreset.CurrentSchemaVersion;
                list[i].OtherCode = "0";
                list[i].StoryCode = "0";
                list[i].MixingCode = "0";
                list[i].CoordinateSuffix = "";
                list[i].CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            }
            return list;
        }

        static void Normalize(SeedFilterPreset p)
        {
            p.Name = (p.Name ?? "").Trim();
            p.DlcMode = (p.DlcMode ?? "").Trim();
            p.StyleKey = (p.StyleKey ?? "").Trim();
            p.ClusterPath = (p.ClusterPath ?? "").Trim();
            p.OtherCode = (p.OtherCode ?? "").Trim();
            p.StoryCode = (p.StoryCode ?? "").Trim();
            p.MixingCode = (p.MixingCode ?? "").Trim();
            p.StoryIdsCsv = (p.StoryIdsCsv ?? "").Trim();
            p.CoordinateSuffix = (p.CoordinateSuffix ?? "").Trim();
            if (p.EnabledDlcIds == null) p.EnabledDlcIds = new List<string>();
            if (p.PlanetRules == null) p.PlanetRules = new List<PlanetTraitPreset>();
            if (p.PoiRules == null) p.PoiRules = new List<PoiRulePreset>();
            for (int i = 0; i < p.EnabledDlcIds.Count; i++) p.EnabledDlcIds[i] = (p.EnabledDlcIds[i] ?? "").Trim();
        }
    }
}
