using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ONITrainer.Features
{
    internal sealed class LogisticsBuildingDto
    {
        public string PrefabId = "";
        public string DisplayName = "";
        public int Count;
        public bool HasManualDelivery;
        public bool HasStorage;
        public int SweeperCoveredCount;

        public override string ToString()
        {
            string name = string.IsNullOrEmpty(DisplayName) ? PrefabId : DisplayName;
            if (Count > 0)
                return string.Format(CultureInfo.InvariantCulture, "{0} ({1} · {2}台 · 臂覆{3})", name, PrefabId, Count, SweeperCoveredCount);
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1})", name, PrefabId);
        }
    }

    internal sealed class LogisticsEventDto
    {
        public string Time = "";
        public string Title = "";
        public string Location = "";
        public string Detail = "";

        public override string ToString()
        {
            if (string.IsNullOrEmpty(Location) || Location == "-,-" || Location == "-")
                return string.Format(CultureInfo.InvariantCulture, "[{0}] {1} · {2}", Time, Title, Detail);
            return string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2}) · {3}", Time, Title, Location, Detail);
        }
    }

    internal sealed class NoManualStatusDto
    {
        public bool Enabled;
        public int BlockedChores;
        public int CanceledDupes;
        public int WhitelistSkipped;
        public int OperationalArms;
        public readonly List<LogisticsEventDto> Events = new List<LogisticsEventDto>();
    }

    internal sealed class EfficientSupplyStatusDto
    {
        public bool Enabled;
        public int TunedMachines;
        public int BoostedChores;
        public int MergedTotal;
        public readonly List<LogisticsEventDto> Events = new List<LogisticsEventDto>();
    }

    internal enum NoManualRuleState
    {
        DefaultAllow = 0,
        BlockManual = 1,
        Whitelist = 2
    }

    internal sealed class NoManualDeliveryConfig
    {
        public bool OnlyWhenSweeperCovers = true;
        public bool ProtectUrgent = true;
        public bool CancelActiveManual = true;
        public bool BlockAllExceptWhitelist;
        public readonly HashSet<string> BlockedPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> WhitelistPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public NoManualDeliveryConfig()
        {
            BlockedPrefabs.Add("SolidConduitInbox");
            BlockedPrefabs.Add("StorageLocker");
            BlockedPrefabs.Add("StorageLockerSmart");
        }

        public NoManualRuleState GetRule(string prefabId)
        {
            if (string.IsNullOrEmpty(prefabId)) return NoManualRuleState.DefaultAllow;
            if (WhitelistPrefabs.Contains(prefabId)) return NoManualRuleState.Whitelist;
            if (BlockedPrefabs.Contains(prefabId)) return NoManualRuleState.BlockManual;
            return NoManualRuleState.DefaultAllow;
        }

        public void SetRule(string prefabId, NoManualRuleState rule)
        {
            if (string.IsNullOrEmpty(prefabId)) return;
            BlockedPrefabs.Remove(prefabId);
            WhitelistPrefabs.Remove(prefabId);
            if (rule == NoManualRuleState.BlockManual) BlockedPrefabs.Add(prefabId);
            else if (rule == NoManualRuleState.Whitelist) WhitelistPrefabs.Add(prefabId);
        }

        public NoManualDeliveryConfig Clone()
        {
            NoManualDeliveryConfig c = new NoManualDeliveryConfig
            {
                OnlyWhenSweeperCovers = OnlyWhenSweeperCovers,
                ProtectUrgent = ProtectUrgent,
                CancelActiveManual = CancelActiveManual,
                BlockAllExceptWhitelist = BlockAllExceptWhitelist
            };
            c.BlockedPrefabs.Clear();
            foreach (string s in BlockedPrefabs) c.BlockedPrefabs.Add(s);
            c.WhitelistPrefabs.Clear();
            foreach (string s in WhitelistPrefabs) c.WhitelistPrefabs.Add(s);
            return c;
        }

        public string EncodeHelperPayload(bool enabled)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("sweeperOnly=" + (OnlyWhenSweeperCovers ? "1" : "0"));
            sb.AppendLine("protectUrgent=" + (ProtectUrgent ? "1" : "0"));
            sb.AppendLine("cancelActive=" + (CancelActiveManual ? "1" : "0"));
            sb.AppendLine("blockAll=" + (BlockAllExceptWhitelist ? "1" : "0"));
            sb.AppendLine("blocked=" + JoinSorted(BlockedPrefabs));
            sb.AppendLine("whitelist=" + JoinSorted(WhitelistPrefabs));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public string SerializeSettingsBase64()
        {
            return EncodeHelperPayload(true);
        }

        public static NoManualDeliveryConfig DeserializeSettingsBase64(string b64)
        {
            NoManualDeliveryConfig cfg = new NoManualDeliveryConfig();
            if (string.IsNullOrEmpty(b64)) return cfg;
            try
            {
                string txt = Encoding.UTF8.GetString(Convert.FromBase64String(b64.Trim()));
                Dictionary<string, string> kv = ParseKv(txt);
                string v;
                if (kv.TryGetValue("sweeperOnly", out v)) cfg.OnlyWhenSweeperCovers = v == "1";
                if (kv.TryGetValue("protectUrgent", out v)) cfg.ProtectUrgent = v == "1";
                if (kv.TryGetValue("cancelActive", out v)) cfg.CancelActiveManual = v == "1";
                if (kv.TryGetValue("blockAll", out v)) cfg.BlockAllExceptWhitelist = v == "1";
                if (kv.TryGetValue("blocked", out v)) FillCsv(v, cfg.BlockedPrefabs);
                if (kv.TryGetValue("whitelist", out v)) FillCsv(v, cfg.WhitelistPrefabs);
            }
            catch { }
            return cfg;
        }

        internal static Dictionary<string, string> ParseKv(string txt)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = (txt ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                map[lines[i].Substring(0, eq).Trim()] = lines[i].Substring(eq + 1).Trim();
            }
            return map;
        }

        internal static void FillCsv(string csv, HashSet<string> target)
        {
            target.Clear();
            if (string.IsNullOrEmpty(csv)) return;
            string[] ps = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < ps.Length; i++)
            {
                string s = ps[i].Trim();
                if (s.Length > 0) target.Add(s);
            }
        }

        internal static string JoinSorted(IEnumerable<string> items)
        {
            List<string> list = new List<string>(items);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(",", list.ToArray());
        }
    }

    internal sealed class EfficientSupplyConfig
    {
        public int RefillThresholdPct = 30;
        public int LowStockThresholdPct = 15;
        public int HysteresisGapPct = 10;
        public int PriorityBoost = 20;
        public bool MergeDuplicateIdle = true;
        public readonly HashSet<string> ExcludedPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public EfficientSupplyConfig Clone()
        {
            EfficientSupplyConfig c = new EfficientSupplyConfig
            {
                RefillThresholdPct = RefillThresholdPct,
                LowStockThresholdPct = LowStockThresholdPct,
                HysteresisGapPct = HysteresisGapPct,
                PriorityBoost = PriorityBoost,
                MergeDuplicateIdle = MergeDuplicateIdle
            };
            foreach (string s in ExcludedPrefabs) c.ExcludedPrefabs.Add(s);
            return c;
        }

        public string EncodeHelperPayload(bool enabled)
        {
            int refPct = Math.Max(5, Math.Min(80, RefillThresholdPct));
            int lowPct = Math.Max(5, Math.Min(50, LowStockThresholdPct));
            int hystPct = Math.Max(5, Math.Min(30, HysteresisGapPct));
            int boost = Math.Max(5, Math.Min(50, PriorityBoost));
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("refillPct=" + refPct.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("lowPct=" + lowPct.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("hystPct=" + hystPct.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("boost=" + boost.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("mergeDup=" + (MergeDuplicateIdle ? "1" : "0"));
            sb.AppendLine("excluded=" + NoManualDeliveryConfig.JoinSorted(ExcludedPrefabs));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public string SerializeSettingsBase64()
        {
            return EncodeHelperPayload(true);
        }

        public static EfficientSupplyConfig DeserializeSettingsBase64(string b64)
        {
            EfficientSupplyConfig cfg = new EfficientSupplyConfig();
            if (string.IsNullOrEmpty(b64)) return cfg;
            try
            {
                string txt = Encoding.UTF8.GetString(Convert.FromBase64String(b64.Trim()));
                Dictionary<string, string> kv = NoManualDeliveryConfig.ParseKv(txt);
                string v;
                int iv;
                if (kv.TryGetValue("refillPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    cfg.RefillThresholdPct = Math.Max(5, Math.Min(80, iv));
                if (kv.TryGetValue("lowPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    cfg.LowStockThresholdPct = Math.Max(5, Math.Min(50, iv));
                if (kv.TryGetValue("hystPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    cfg.HysteresisGapPct = Math.Max(5, Math.Min(30, iv));
                if (kv.TryGetValue("boost", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    cfg.PriorityBoost = Math.Max(5, Math.Min(50, iv));
                if (kv.TryGetValue("mergeDup", out v))
                    cfg.MergeDuplicateIdle = v == "1";
                if (kv.TryGetValue("excluded", out v))
                    NoManualDeliveryConfig.FillCsv(v, cfg.ExcludedPrefabs);
            }
            catch { }
            return cfg;
        }
    }

    // M2-① 配置存储 + 内置常见物流建筑目录 + 纯算法核验方法
    internal static class LogisticsStore
    {
        public static event Action Changed;

        public static readonly LogisticsBuildingDto[] PresetBuildings = new LogisticsBuildingDto[]
        {
            new LogisticsBuildingDto { PrefabId = "SolidConduitInbox", DisplayName = "运输装载器", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "StorageLocker", DisplayName = "存储箱", HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "StorageLockerSmart", DisplayName = "智能存储箱", HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "Generator", DisplayName = "煤炭发电机", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "WoodGasGenerator", DisplayName = "木材燃烧器", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "Kiln", DisplayName = "窑炉", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "MetalRefinery", DisplayName = "金属精炼器", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "RockCrusher", DisplayName = "碎石机", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "MineralDeoxidizer", DisplayName = "氧气扩散器", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "WaterPurifier", DisplayName = "净水器", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "CookingStation", DisplayName = "电动烤炉", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "GourmetCookingStation", DisplayName = "燃气灶", HasManualDelivery = true, HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "CreatureFeeder", DisplayName = "小动物喂食器", HasStorage = true },
            new LogisticsBuildingDto { PrefabId = "EggIncubator", DisplayName = "孵化器", HasManualDelivery = true, HasStorage = true }
        };

        public static readonly string[] QuickSweeperPrefabs = new string[]
        {
            "SolidConduitInbox", "StorageLocker", "StorageLockerSmart", "Generator", "Kiln", "CreatureFeeder"
        };

        static readonly HashSet<string> UrgentTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BuildFetch", "RepairFetch", "DoctorFetch", "FetchCritical", "DeliverFood", "FoodFetch"
        };

        public static NoManualDeliveryConfig GetNoManualConfig()
        {
            return NoManualDeliveryConfig.DeserializeSettingsBase64(FeatureSettings.GetNoManualDataBase64());
        }

        public static void SaveNoManualConfig(NoManualDeliveryConfig cfg)
        {
            if (cfg == null) return;
            FeatureSettings.SetNoManualDataBase64(cfg.SerializeSettingsBase64());
            Action h = Changed;
            if (h != null) h();
        }

        public static EfficientSupplyConfig GetEfficientSupplyConfig()
        {
            return EfficientSupplyConfig.DeserializeSettingsBase64(FeatureSettings.GetEffSupplyDataBase64());
        }

        public static void SaveEfficientSupplyConfig(EfficientSupplyConfig cfg)
        {
            if (cfg == null) return;
            FeatureSettings.SetEffSupplyDataBase64(cfg.SerializeSettingsBase64());
            Action h = Changed;
            if (h != null) h();
        }

        // 纯算法：白名单最高优先 > 紧急/医疗/建造保护 > 列表或全局规则 > 清扫器覆盖约束
        public static bool EvaluateNoManualDecision(
            NoManualDeliveryConfig cfg,
            string prefabId,
            string choreTypeId,
            bool isTopPriority,
            bool coveredBySweeper,
            out string decisionReason)
        {
            if (cfg == null || string.IsNullOrEmpty(prefabId))
            {
                decisionReason = "invalid";
                return false;
            }
            if (cfg.WhitelistPrefabs.Contains(prefabId))
            {
                decisionReason = "whitelist";
                return false;
            }
            if (cfg.ProtectUrgent && (isTopPriority || UrgentTypes.Contains(choreTypeId ?? "")))
            {
                decisionReason = "urgent-protected";
                return false;
            }
            bool matched = cfg.BlockAllExceptWhitelist || cfg.BlockedPrefabs.Contains(prefabId);
            if (!matched)
            {
                decisionReason = "not-in-rule";
                return false;
            }
            if (cfg.OnlyWhenSweeperCovers && !coveredBySweeper)
            {
                decisionReason = "no-sweeper-coverage";
                return false;
            }
            decisionReason = cfg.OnlyWhenSweeperCovers ? "blocked-sweeper-covered" : "blocked-by-rule";
            return true;
        }

        // 纯算法：计算调整后 refillMass 与安全下界 MinimumMass，保证容量合法、绝不触发 Invalid Mass 死锁
        public static void ComputeTunedRefill(
            float origRefill,
            float origMinMass,
            float capacity,
            int refillPct,
            out float newRefill,
            out float newMinMass)
        {
            if (capacity <= 0f)
            {
                newRefill = origRefill;
                newMinMass = origMinMass;
                return;
            }
            int pct = Math.Max(5, Math.Min(80, refillPct));
            float target = Math.Max(0.1f, capacity * (pct / 100f));
            newRefill = Math.Min(origRefill, target);
            float safeCeiling = Math.Max(0f, capacity - newRefill - 0.5f);
            newMinMass = Math.Min(origMinMass, safeCeiling);
        }

        // 纯算法：滞回防抖判断是否应保持/进入低库存优先级加权
        public static bool EvaluateHysteresisBoost(bool currentlyBoosted, float fillRatio, int lowPct, int hystPct)
        {
            float enterRatio = Math.Max(5, Math.Min(50, lowPct)) / 100f;
            float exitRatio = (Math.Max(5, Math.Min(50, lowPct)) + Math.Max(5, Math.Min(30, hystPct))) / 100f;
            return currentlyBoosted ? (fillRatio < exitRatio) : (fillRatio <= enterRatio);
        }
    }
}
