using System;
using System.Collections.Generic;
using System.Globalization;

namespace ONITrainer
{
    public enum ResourceSourceKind
    {
        Water = 0,
        NaturalGas = 1,
        Hydrogen = 2,
        Oil = 3,
        MetalVolcano = 4,
        MagmaVolcano = 5,
        Other = 6
    }

    public sealed class ResourceProfile
    {
        public string Name;
        public float OxygenGps;
        public string FoodNote;

        public ResourceProfile(string name, float oxygenGps, string foodNote)
        {
            Name = name;
            OxygenGps = oxygenGps;
            FoodNote = foodNote;
        }

        public override string ToString()
        {
            return Name ?? "";
        }

        public static ResourceProfile[] Defaults()
        {
            return new ResourceProfile[]
            {
                new ResourceProfile("标准复制人 (100 g/s 氧)", 100f, "标准耗氧 100 g/s；深呼吸 150 g/s；仿生人消耗生态能量块而非氧气。"),
                new ResourceProfile("深呼吸特质 (150 g/s 氧)", 150f, "按全员深呼吸 (+50 g/s) 严格口径估算，适用于高冗余设计。"),
                new ResourceProfile("仿生混编 / 潜水肺 (50 g/s 均耗氧)", 50f, "假设半数仿生人或潜水肺特质，仅作参考。"),
            };
        }
    }

    public sealed class ResourceLedgerRow
    {
        public int WorldIndex;
        public string WorldName;
        public string LocationType;
        public ResourceSourceKind Kind;
        public string PrefabId;
        public string SourceName;
        public int Count;
        public float AvgYieldGps;
        public float RawKgPerSec;
        public float MetalGramsPerSec;
        public float WaterFactor;
        public float EquivalentWaterKgPerSec;
        public float PowerWatts;
        public float ByproductWaterKgPerSec;
        public string Note;

        public string KindText
        {
            get
            {
                if (Kind == ResourceSourceKind.Water) return "水源";
                if (Kind == ResourceSourceKind.NaturalGas) return "天然气";
                if (Kind == ResourceSourceKind.Hydrogen) return "氢气";
                if (Kind == ResourceSourceKind.Oil) return "石油/油井";
                if (Kind == ResourceSourceKind.MetalVolcano) return "金属火山";
                if (Kind == ResourceSourceKind.MagmaVolcano) return "岩浆火山";
                return "其他";
            }
        }
    }

    public sealed class ResourceWorldSummary
    {
        public int WorldIndex;
        public string WorldName;
        public string LocationType;
        public bool Scanned;
        public int SourceCount;
        public float EquivalentWaterKgPerSec;
        public float PowerWatts;
        public float MetalGramsPerSec;
    }

    public sealed class ResourcePopulationEstimate
    {
        public float OxygenGps;
        public float ReserveRatio;
        public float WaterPerDupeKgPerSec;
        public int ConservativeDupes;
        public int ExtremeDupes;
        // SB-03：人口估算用净水 = 等效纯水（毛值）− 油井注水（每口 1.0 kg/s）；极限值另加发电机副产水。
        public float GrossEquivalentWaterKgPerSec;
        public float OilWellWaterKgPerSec;
        public float NetWaterKgPerSec;

        public string FormulaText
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "电解器 1000 g/s 水 → 888 g/s 氧气；每人 {0:0.#} g/s 氧需水 {1:0.##} g/s。净水 {3:0.##} kg/s = 等效毛值 {4:0.##} − 油井注水 {5:0.##}；保守值预留 {2:0}% 工业/农业冗余。",
                    OxygenGps, WaterPerDupeKgPerSec * 1000f, ReserveRatio * 100f,
                    NetWaterKgPerSec, GrossEquivalentWaterKgPerSec, OilWellWaterKgPerSec);
            }
        }
    }

    public sealed class ResourceLedgerReport
    {
        public string ClusterName;
        public string Coordinate;
        public int Seed;
        public int TotalWorlds;
        public int ScannedWorlds;
        public List<ResourceWorldSummary> Worlds = new List<ResourceWorldSummary>();
        public List<ResourceLedgerRow> Rows = new List<ResourceLedgerRow>();

        public float RawWaterKgPerSec;
        public float EquivalentWaterKgPerSec;
        public float NaturalGasKgPerSec;
        public float HydrogenKgPerSec;
        public float OilKgPerSec;
        public float MetalGramsPerSec;
        public int MetalVolcanoCount;
        public float PowerWatts;
        public float GeneratorByproductWaterKgPerSec;
        public int SourceCount;
        // SB-03：油井注水扣减（每口 OilWell 稳态注水 1.0 kg/s）与净水。EquivalentWaterKgPerSec 保持毛值语义。
        public int OilWellCount;
        public float OilWellWaterKgPerSec;
        public float NetEquivalentWaterKgPerSec;

        public static ResourceLedgerReport Build(ClusterDef cluster, int seed, string coordinate, Dictionary<int, MapPreviewData> maps)
        {
            ResourceLedgerReport report = new ResourceLedgerReport
            {
                ClusterName = cluster != null ? cluster.DisplayName : "",
                Coordinate = coordinate ?? "",
                Seed = seed
            };
            if (maps == null) maps = new Dictionary<int, MapPreviewData>();
            List<WorldPlacementDef> placements = cluster != null ? cluster.GetOrderedPlacements() : new List<WorldPlacementDef>();
            if (placements.Count == 0 && maps.Count > 0)
            {
                List<int> keys;
                lock (maps) keys = new List<int>(maps.Keys);
                keys.Sort();
                for (int i = 0; i < keys.Count; i++)
                {
                    MapPreviewData d;
                    lock (maps) maps.TryGetValue(keys[i], out d);
                    placements.Add(new WorldPlacementDef
                    {
                        PlacementIndex = keys[i],
                        WorldId = "",
                        LocationType = i == 0 ? "StartWorld" : "Outer",
                        World = new WorldDef { DisplayName = d != null ? d.WorldName : ("行星 #" + keys[i]) }
                    });
                }
            }
            report.TotalWorlds = placements.Count;

            for (int p = 0; p < placements.Count; p++)
            {
                WorldPlacementDef wp = placements[p];
                MapPreviewData data;
                lock (maps)
                {
                    maps.TryGetValue(wp.PlacementIndex, out data);
                }
                ResourceWorldSummary world = new ResourceWorldSummary
                {
                    WorldIndex = wp.PlacementIndex,
                    WorldName = data != null && !string.IsNullOrEmpty(data.WorldName) ? data.WorldName : (wp.World != null ? wp.World.DisplayName : wp.WorldId),
                    LocationType = wp.GroupLabel(),
                    Scanned = data != null
                };
                if (data != null)
                {
                    report.ScannedWorlds++;
                    Dictionary<string, ResourceLedgerRow> grouped = new Dictionary<string, ResourceLedgerRow>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < data.Pois.Count; i++)
                    {
                        MapPoiItem poi = data.Pois[i];
                        ResourceSourceKind kind;
                        float waterFactor;
                        string note;
                        if (!Classify(poi, out kind, out waterFactor, out note)) continue;

                        string disp = string.IsNullOrEmpty(poi.DisplayName) ? MapPreviewData.GetPoiFriendlyName(poi.PrefabId) : poi.DisplayName;
                        string key = kind.ToString() + "|" + (poi.PrefabId ?? "") + "|" + disp;
                        ResourceLedgerRow row;
                        if (!grouped.TryGetValue(key, out row))
                        {
                            row = new ResourceLedgerRow
                            {
                                WorldIndex = wp.PlacementIndex,
                                WorldName = world.WorldName,
                                LocationType = wp.GroupLabel(),
                                Kind = kind,
                                PrefabId = poi.PrefabId ?? "",
                                SourceName = disp,
                                WaterFactor = waterFactor,
                                Note = note
                            };
                            grouped[key] = row;
                        }
                        row.Count++;
                        if (kind == ResourceSourceKind.Oil && string.Equals(poi.PrefabId, "OilWell", StringComparison.OrdinalIgnoreCase))
                        {
                            // Steady-state OilWellCap: consumes 1.0 kg/s Water -> produces 3.3333 kg/s Crude Oil (plus backpressure Methane)
                            row.RawKgPerSec += 3.333333f;
                        }
                        else if (poi.HasGeyserStats)
                        {
                            row.AvgYieldGps += poi.AvgYieldGps;
                            if (kind == ResourceSourceKind.MetalVolcano)
                                row.MetalGramsPerSec += poi.AvgYieldGps;
                            else
                                row.RawKgPerSec += poi.AvgYieldGps / 1000f;
                        }
                    }

                    foreach (ResourceLedgerRow row in grouped.Values)
                    {
                        row.EquivalentWaterKgPerSec = row.Kind == ResourceSourceKind.Water ? row.RawKgPerSec * row.WaterFactor : 0f;
                        if (row.Kind == ResourceSourceKind.NaturalGas)
                        {
                            row.PowerWatts = row.RawKgPerSec * (800f / 0.09f);
                            row.ByproductWaterKgPerSec = row.RawKgPerSec * (0.0675f / 0.09f);
                        }
                        else if (row.Kind == ResourceSourceKind.Hydrogen)
                        {
                            row.PowerWatts = row.RawKgPerSec * (800f / 0.10f);
                        }
                        else if (row.Kind == ResourceSourceKind.Oil)
                        {
                            if (string.Equals(row.PrefabId, "OilWell", StringComparison.OrdinalIgnoreCase))
                            {
                                // Refined via Oil Refinery: 50% Petroleum (1.667 kg/s -> 1667W) + ~0.09 kg/s NatGas (800W + 0.0675 kg/s PWater)
                                row.PowerWatts = row.Count * 2467f;
                                row.ByproductWaterKgPerSec = row.Count * 0.0675f;
                            }
                            else
                            {
                                // Leaky Oil Fissure outputs Crude Oil directly -> halved petroleum via refinery (~1000W per 2 kg/s crude)
                                row.PowerWatts = row.RawKgPerSec * 500f;
                            }
                        }

                        world.SourceCount += row.Count;
                        world.EquivalentWaterKgPerSec += row.EquivalentWaterKgPerSec;
                        world.PowerWatts += row.PowerWatts;
                        world.MetalGramsPerSec += row.MetalGramsPerSec;

                        report.RawWaterKgPerSec += row.Kind == ResourceSourceKind.Water ? row.RawKgPerSec : 0f;
                        report.EquivalentWaterKgPerSec += row.EquivalentWaterKgPerSec;
                        report.NaturalGasKgPerSec += row.Kind == ResourceSourceKind.NaturalGas ? row.RawKgPerSec : 0f;
                        report.HydrogenKgPerSec += row.Kind == ResourceSourceKind.Hydrogen ? row.RawKgPerSec : 0f;
                        report.OilKgPerSec += row.Kind == ResourceSourceKind.Oil ? row.RawKgPerSec : 0f;
                        report.MetalGramsPerSec += row.MetalGramsPerSec;
                        if (row.Kind == ResourceSourceKind.MetalVolcano) report.MetalVolcanoCount += row.Count;
                        report.PowerWatts += row.PowerWatts;
                        report.GeneratorByproductWaterKgPerSec += row.ByproductWaterKgPerSec;
                        if (row.Kind == ResourceSourceKind.Oil && string.Equals(row.PrefabId, "OilWell", StringComparison.OrdinalIgnoreCase))
                        {
                            // 稳态油井每口消耗 1.0 kg/s 清水：单独列为注水扣减项，净水 = 等效纯水（毛值）− 注水。
                            report.OilWellCount += row.Count;
                            report.OilWellWaterKgPerSec += row.Count * 1.0f;
                        }
                        report.SourceCount += row.Count;
                        report.Rows.Add(row);
                    }
                }
                report.Worlds.Add(world);
            }

            report.NetEquivalentWaterKgPerSec = report.EquivalentWaterKgPerSec - report.OilWellWaterKgPerSec;
            if (report.NetEquivalentWaterKgPerSec < 0f) report.NetEquivalentWaterKgPerSec = 0f;

            report.Worlds.Sort((a, b) => a.WorldIndex.CompareTo(b.WorldIndex));
            report.Rows.Sort((a, b) =>
            {
                int c = a.WorldIndex.CompareTo(b.WorldIndex);
                if (c != 0) return c;
                c = a.Kind.CompareTo(b.Kind);
                if (c != 0) return c;
                return string.Compare(a.SourceName, b.SourceName, StringComparison.CurrentCulture);
            });
            return report;
        }

        public ResourcePopulationEstimate EstimatePopulation(ResourceProfile profile, float reserveRatio)
        {
            if (profile == null) profile = ResourceProfile.Defaults()[0];
            float oxygen = Math.Max(1f, profile.OxygenGps);
            float reserve = Math.Max(0f, Math.Min(0.9f, reserveRatio));
            float waterPerDupe = (oxygen / 1000f) / 0.888f;
            float oilWellWater = Math.Max(0f, OilWellWaterKgPerSec);
            float netWater = EquivalentWaterKgPerSec - oilWellWater;
            if (netWater < 0f) netWater = 0f;
            ResourcePopulationEstimate estimate = new ResourcePopulationEstimate
            {
                OxygenGps = oxygen,
                ReserveRatio = reserve,
                WaterPerDupeKgPerSec = waterPerDupe,
                GrossEquivalentWaterKgPerSec = EquivalentWaterKgPerSec,
                OilWellWaterKgPerSec = oilWellWater,
                NetWaterKgPerSec = netWater
            };
            // SB-03：人口承载力只按净水（等效毛水扣油井注水后）计算；极限口径另加发电机副产水。
            estimate.ConservativeDupes = Math.Max(0, (int)Math.Floor(netWater * (1f - reserve) / waterPerDupe));
            estimate.ExtremeDupes = Math.Max(0, (int)Math.Floor((netWater + GeneratorByproductWaterKgPerSec) / waterPerDupe));
            return estimate;
        }

        static bool Classify(MapPoiItem poi, out ResourceSourceKind kind, out float waterFactor, out string note)
        {
            kind = ResourceSourceKind.Other;
            waterFactor = 0f;
            note = "";
            if (poi == null) return false;
            string id = (poi.PrefabId ?? "").ToLowerInvariant();
            string name = (poi.DisplayName ?? "").ToLowerInvariant();
            string cat = (poi.Category ?? "").ToLowerInvariant();

            if (cat == "metal_volcano" || id.Contains("molten_"))
            {
                kind = ResourceSourceKind.MetalVolcano; note = "可再生精炼金属（需蒸气室冷却回收热能）";
            }
            else if (cat == "volcano" || id.Contains("small_volcano") || id.Contains("big_volcano"))
            {
                kind = ResourceSourceKind.MagmaVolcano; note = "岩浆热源（地热发电 / 造岩石 / 石油裂解器）";
            }
            else if (id.Contains("murky_brine") || name.Contains("浓盐"))
            {
                kind = ResourceSourceKind.Water; waterFactor = 0.30f; note = "浓盐水脱盐折算 30%（副产 70% 盐）";
            }
            else if (id.Contains("salt_water") || id.Contains("smallreefgeyser") || name.Contains("盐水") || name.Contains("潮汐泉"))
            {
                kind = ResourceSourceKind.Water; waterFactor = 0.70f; note = "盐水 / 潮汐泉脱盐折算 70%";
            }
            else if (id.Contains("filthy_water") || name.Contains("污染水") || name.Contains("污水"))
            {
                kind = ResourceSourceKind.Water; waterFactor = 1.00f; note = "沙滤后按 100% 纯水折算";
            }
            else if (id.Contains("hot_water") || id.Contains("slush_water") || id.Contains("steam") || name.Contains("清水") || name.Contains("泥浆泉") || name.Contains("蒸汽"))
            {
                kind = ResourceSourceKind.Water; waterFactor = 1.00f; note = id.Contains("steam") ? "蒸汽需冷却凝结后按 100% 折算" : "按 100% 纯水折算";
            }
            else if (id.Contains("methane") || name.Contains("天然气"))
            {
                kind = ResourceSourceKind.NaturalGas; note = "90 g/s → 800 W；副产污染水 67.5 g/s";
            }
            else if (id.Contains("hydrogen") || name.Contains("氢气"))
            {
                kind = ResourceSourceKind.Hydrogen; note = "100 g/s → 800 W";
            }
            else if (id == "oilwell" || name.Contains("储油石"))
            {
                kind = ResourceSourceKind.Oil; note = "每口注水 1.0 kg/s → 原油 3.33 kg/s；炼油约 2467 W（石油裂解器可达 3333 W）";
            }
            else if (id.Contains("oil_drip") || cat == "oil" || name.Contains("漏油"))
            {
                kind = ResourceSourceKind.Oil; note = "渗油裂隙原油直接送炼油器折半发电（约 500 W / kg·s）";
            }
            else if (cat == "water_geyser")
            {
                kind = ResourceSourceKind.Water; waterFactor = 1f; note = "水源泉，按 100% 折算";
            }
            else
            {
                return false;
            }
            return true;
        }
    }
}
