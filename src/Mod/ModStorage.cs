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
        public bool UseRange;
        public readonly Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> AttrMax = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Aptitudes = new List<string>();
        public readonly List<string> Traits = new List<string>();
        public string StressTrait = "";
        public string JoyTrait = "";

        public string EncodePayloadBase64()
        {
            return RollPayloadBase64(null);
        }

        public string RollPayloadBase64(System.Random rng)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("m=").Append(string.Equals(Model, "bionic", StringComparison.OrdinalIgnoreCase) ? "bionic" : "standard").Append('\n');
            StringBuilder aSb = new StringBuilder();
            for (int i = 0; i < ModStorage.DupeAttrDefs.GetLength(0); i++)
            {
                string key = ModStorage.DupeAttrDefs[i, 0];
                int lo = 0;
                Attrs.TryGetValue(key, out lo);
                int val = lo;
                if (UseRange && rng != null)
                {
                    int hi = lo;
                    if (!AttrMax.TryGetValue(key, out hi)) hi = lo;
                    if (hi < lo) { int tmp = lo; lo = hi; hi = tmp; }
                    val = rng.Next(lo, hi + 1);
                }
                val = Math.Max(0, Math.Min(99, val));
                if (aSb.Length > 0) aSb.Append(',');
                aSb.Append(key).Append(':').Append(val.ToString(CultureInfo.InvariantCulture));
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
                UseRange = UseRange,
                StressTrait = StressTrait,
                JoyTrait = JoyTrait
            };
            foreach (KeyValuePair<string, int> kv in Attrs) c.Attrs[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, int> kv in AttrMax) c.AttrMax[kv.Key] = kv.Value;
            c.Aptitudes.AddRange(Aptitudes);
            c.Traits.AddRange(Traits);
            return c;
        }
    }

    public sealed class ModPresetBuilding
    {
        public string PrefabId;
        public string DisplayNameZh;
        public string DisplayNameEn;

        public ModPresetBuilding(string prefabId, string zh, string en)
        {
            PrefabId = prefabId;
            DisplayNameZh = zh;
            DisplayNameEn = en;
        }

        public string DisplayName
        {
            get { return ModL10n.T(DisplayNameZh, DisplayNameEn); }
        }
    }

    public sealed class ModFavoriteSeed
    {
        public string ClusterPath = "";
        public string ClusterName = "";
        public int Seed;
        public string Note = "";
        public string TraitsSummary = "";
        public string Coordinate = "";
        public string DlcFlags = "";
        public string StoryCode = "";
        public string MixingCode = "";
        public string PoiSummary = "";
    }

    public sealed class ModSeedFilterPreset
    {
        public string Name = "";
        public string DlcMode = "REQUIRED_ONLY";
        public string StyleKey = "";
        public string ClusterPath = "";
        public string EnabledDlcIds = "";
        public string OtherCode = "";
        public string StoryCode = "";
        public string MixingCode = "";
        public string CoordinateSuffix = "";
        public string PlanetRulesSpec = "";
        public string PoiRulesSpec = "";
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

        // 离线兜底技能兴趣表（13 项，与游戏 SkillGroups ID 完全一致）
        public static readonly string[,] FallbackSkillGroups = new string[,]
        {
            { "Mining", "挖掘", "Digging" },
            { "Building", "建造", "Building" },
            { "Farming", "耕种", "Farming" },
            { "Ranching", "养殖", "Ranching" },
            { "Cooking", "烹饪", "Cooking" },
            { "Art", "装饰", "Decorating" },
            { "Research", "研究", "Researching" },
            { "Rocketry", "火箭", "Rocketry" },
            { "Suits", "穿服", "Suit Wearing" },
            { "Hauling", "供应", "Supplying" },
            { "Technicals", "操作", "Operating" },
            { "MedicalAid", "医疗", "Doctoring" },
            { "Basekeeping", "整理", "Tidying" }
        };

        // 离线兜底特质表：{ Id, ZhName, EnName, Positive("1"/"0"), Category }
        public static readonly string[,] FallbackTraits = new string[,]
        {
            { "FastLearner", "快速学习者", "Quick Learner", "1", "正面特质" },
            { "EarlyBird", "早起鸟", "Early Bird", "1", "正面特质" },
            { "NightOwl", "夜猫子", "Night Owl", "1", "正面特质" },
            { "MoleHands", "鼹鼠之手", "Mole Hands", "1", "正面特质" },
            { "Twinkletoes", "健步如飞", "Twinkletoes", "1", "正面特质" },
            { "StrongArm", "健美者", "Buff", "1", "正面特质" },
            { "Greasemonkey", "机灵鬼", "Grease Monkey", "1", "正面特质" },
            { "DiversLung", "潜水员之肺", "Diver's Lungs", "1", "正面特质" },
            { "DeeperDiversLungs", "深潜员之肺", "Deep Diver's Lungs", "1", "正面特质" },
            { "IronGut", "铁石胃肠", "Iron Gut", "1", "正面特质" },
            { "StrongImmuneSystem", "病菌抗性", "Germ Resistant", "1", "正面特质" },
            { "InteriorDecorator", "装饰达人", "Interior Decorator", "1", "正面特质" },
            { "GreenThumb", "园艺能手", "Green Thumb", "1", "正面特质" },
            { "Foodie", "美食家", "Gourmet", "1", "正面特质" },
            { "BedsideManner", "护理员", "Caregiver", "1", "正面特质" },
            { "ConstructionUp", "心灵手巧", "Handy", "1", "正面特质" },
            { "RanchingUp", "动物热爱者", "Animal Lover", "1", "正面特质" },
            { "DecorUp", "天生时尚", "Innately Stylish", "1", "正面特质" },
            { "SunnyDisposition", "乐观阳光", "Sunny Disposition", "1", "正面特质" },
            { "GlowStick", "荧光棒", "Glow Stick", "1", "正面特质" },
            { "RadiationEater", "辐射吸收者", "Radiation Eater", "1", "正面特质" },
            { "FrostProof", "抗寒皮肤", "Frost Proof", "1", "正面特质" },
            { "StarryEyed", "观星者", "Starry Eyed", "1", "正面特质" },
            { "Thriver", "受迫激励", "Duress to Impress", "1", "正面特质" },
            { "Loner", "独行客", "Loner", "1", "正面特质" },
            { "Chatty", "魅力超凡", "Charismatic", "1", "正面特质" },
            { "RockCrusher", "大力士", "Beefsteak", "1", "正面特质" },
            { "Archaeologist", "文物猎人", "Relic Hunter", "1", "正面特质" },
            { "AncientKnowledge", "远古学识", "Ancient Knowledge", "1", "正面特质" },
            { "MeteorPhile", "岩石迷", "Rock Fan", "1", "正面特质" },
            { "Regeneration", "再生性", "Regenerative", "1", "正面特质" },
            { "Snorer", "鼾声如雷", "Loud Sleeper", "0", "负面特质" },
            { "Flatulence", "胃肠胀气", "Flatulent", "0", "负面特质" },
            { "Narcolepsy", "发作性睡病", "Narcoleptic", "0", "负面特质" },
            { "MouthBreather", "大口呼吸者", "Mouth Breather", "0", "负面特质" },
            { "CalorieBurner", "无底洞之胃", "Bottomless Stomach", "0", "负面特质" },
            { "Anemic", "运动贫血症", "Anemic", "0", "负面特质" },
            { "SmallBladder", "尿频", "Small Bladder", "0", "负面特质" },
            { "IrritableBowel", "肠易激综合征", "Irritable Bowel", "0", "负面特质" },
            { "SlowLearner", "缓慢学习者", "Slow Learner", "0", "负面特质" },
            { "NoodleArms", "面条臂", "Noodle Arms", "0", "负面特质" },
            { "Allergies", "过敏症", "Allergies", "0", "负面特质" },
            { "NightLight", "黑暗恐惧症", "Nyctophobic", "0", "负面特质" },
            { "Hemophobia", "神经脆弱", "Squeamish", "0", "负面特质" },
            { "ScaredyCat", "和平主义者", "Pacifist", "0", "负面特质" },
            { "CantBuild", "无建设力", "Unconstructive", "0", "负面特质" },
            { "CantDig", "密集恐惧症", "Trypophobia", "0", "负面特质" },
            { "CantCook", "烹饪恐惧症", "Gastrophobia", "0", "负面特质" },
            { "CantResearch", "乡下佬", "Yokel", "0", "负面特质" },
            { "Uncultured", "艺术拙劣", "Uncultured", "0", "负面特质" },
            { "WeakImmuneSystem", "生物危害", "Biohazardous", "0", "负面特质" },
            { "SimpleTastes", "粗茶淡饭", "Shrivelled Tastebuds", "0", "负面特质" },
            { "DecorDown", "寒酸装扮", "Shabby Dresser", "0", "负面特质" },
            { "Fussy", "挑剔", "Fussy", "0", "负面特质" },
            { "Anxious", "焦虑症", "Anxious", "0", "负面特质" },
            { "ConstructionDown", "建造障碍", "Building Impaired", "0", "负面特质" },
            { "DiggingDown", "挖掘困难", "Undigging", "0", "负面特质" },
            { "CookingDown", "厨房祸害", "Kitchen Menace", "0", "负面特质" },
            { "BotanistDown", "植物杀手", "Plant Murderer", "0", "负面特质" },
            { "RanchingDown", "小动物反感", "Critter Aversion", "0", "负面特质" },
            { "CaringDown", "冷漠", "Unempathetic", "0", "负面特质" },
            { "ArtDown", "理论艺术家", "Unpracticed Artist", "0", "负面特质" },
            { "MachineryDown", "技术保守", "Luddite", "0", "负面特质" },
            { "BionicBug1", "仿生漏洞：僵化思维", "Bionic Bug: Rigid Thinking", "0", "仿生漏洞" },
            { "BionicBug2", "仿生漏洞：情感解离", "Bionic Bug: Dissociative", "0", "仿生漏洞" },
            { "BionicBug3", "仿生漏洞：笨手笨脚", "Bionic Bug: All Thumbs", "0", "仿生漏洞" },
            { "BionicBug4", "仿生漏洞：过度设计", "Bionic Bug: Overengineered", "0", "仿生漏洞" },
            { "BionicBug5", "仿生漏洞：大器晚成", "Bionic Bug: Late Bloomer", "0", "仿生漏洞" },
            { "BionicBug6", "仿生漏洞：都市头脑", "Bionic Bug: Urbanite", "0", "仿生漏洞" },
            { "BionicBug7", "仿生漏洞：错误倾向", "Bionic Bug: Error Prone", "0", "仿生漏洞" },
            { "UglyCrier", "大哭", "Ugly Crier", "0", "压力反应" },
            { "BingeEater", "狂吃", "Binge Eater", "0", "压力反应" },
            { "Aggressive", "毁坏", "Destructive", "0", "压力反应" },
            { "StressVomiter", "呕吐", "Vomiter", "0", "压力反应" },
            { "Banshee", "鬼嚎", "Banshee", "0", "压力反应" },
            { "StressShocker", "漏电", "Stunner", "0", "压力反应" },
            { "BalloonArtist", "气球艺术家", "Balloon Artist", "1", "愉悦反应" },
            { "SparkleStreaker", "闪光飞奔者", "Sparkle Streaker", "1", "愉悦反应" },
            { "StickerBomber", "贴纸炸弹人", "Sticker Bomber", "1", "愉悦反应" },
            { "SuperProductive", "超级生产力", "Super Productive", "1", "愉悦反应" },
            { "HappySinger", "轻曲哼唱者", "Yodeler", "1", "愉悦反应" },
            { "RoboDancer", "快闪族", "Flash Mobber", "1", "愉悦反应" },
            { "DataRainer", "呼风唤雨者", "Rainmaker", "1", "愉悦反应" }
        };

        static string s_dataRoot;
        static string s_snapshotsDir;
        static string s_cacheDir;
        static string s_exportsDir;
        static bool s_loaded;

        public static readonly ModPresetBuilding[] PresetLogisticsBuildings = new ModPresetBuilding[]
        {
            new ModPresetBuilding("StorageLocker", "存储箱", "Storage Bin"),
            new ModPresetBuilding("StorageLockerSmart", "智能存储箱", "Smart Storage Bin"),
            new ModPresetBuilding("RationBox", "口粮箱", "Ration Box"),
            new ModPresetBuilding("Refrigerator", "冰箱", "Refrigerator"),
            new ModPresetBuilding("SolidConduitInbox", "运输装载器", "Conveyor Loader"),
            new ModPresetBuilding("ObjectDispenser", "自动卸物箱", "Automatic Dispenser"),
            new ModPresetBuilding("Generator", "煤炭发电机", "Coal Generator"),
            new ModPresetBuilding("WoodGasGenerator", "木材燃烧器", "Wood Burner"),
            new ModPresetBuilding("PeatGenerator", "泥炭燃烧器", "Peat Burner"),
            new ModPresetBuilding("MineralDeoxidizer", "氧气扩散器", "Oxygen Diffuser"),
            new ModPresetBuilding("SublimationStation", "升华站", "Sublimation Station"),
            new ModPresetBuilding("RustDeoxidizer", "铁锈脱氧机", "Rust Deoxidizer"),
            new ModPresetBuilding("AlgaeHabitat", "藻类箱", "Algae Terrarium"),
            new ModPresetBuilding("WaterPurifier", "净水器", "Water Sieve"),
            new ModPresetBuilding("Desalinator", "脱盐器", "Desalinator"),
            new ModPresetBuilding("Kiln", "窑炉", "Kiln"),
            new ModPresetBuilding("MetalRefinery", "金属精炼器", "Metal Refinery"),
            new ModPresetBuilding("GlassForge", "玻璃熔炉", "Glass Forge"),
            new ModPresetBuilding("RockCrusher", "碎石机", "Rock Crusher"),
            new ModPresetBuilding("Polymerizer", "聚合物压塑器", "Polymer Press"),
            new ModPresetBuilding("OxyliteRefinery", "氧石精炼炉", "Oxylite Refinery"),
            new ModPresetBuilding("SupermaterialRefinery", "分子熔炉", "Molecular Forge"),
            new ModPresetBuilding("DiamondPress", "钻石压机", "Diamond Press"),
            new ModPresetBuilding("CookingStation", "电动烤炉", "Electric Grill"),
            new ModPresetBuilding("GourmetCookingStation", "燃气灶", "Gas Range"),
            new ModPresetBuilding("MicrobeMusher", "食物压制器", "Microbe Musher"),
            new ModPresetBuilding("Apothecary", "配药桌", "Apothecary"),
            new ModPresetBuilding("SuitFabricator", "太空服锻造台", "Exosuit Forge"),
            new ModPresetBuilding("ClothingFabricator", "纺织机", "Textile Loom"),
            new ModPresetBuilding("CraftingTable", "工作台", "Crafting Station"),
            new ModPresetBuilding("AdvancedCraftingTable", "焊接台", "Soldering Station"),
            new ModPresetBuilding("CreatureFeeder", "小动物喂食器", "Critter Feeder"),
            new ModPresetBuilding("FishFeeder", "喂鱼器", "Fish Feeder"),
            new ModPresetBuilding("EggIncubator", "孵化器", "Incubator"),
            new ModPresetBuilding("PlanterBox", "种植箱", "Planter Box"),
            new ModPresetBuilding("FarmTile", "土培砖", "Farm Tile"),
            new ModPresetBuilding("HydroponicFarm", "液培砖", "Hydroponic Farm"),
            new ModPresetBuilding("Outhouse", "户外厕所", "Outhouse"),
            new ModPresetBuilding("WashBasin", "洗手盆", "Wash Basin"),
            new ModPresetBuilding("ResearchCenter", "研究站", "Research Station"),
            new ModPresetBuilding("SuperComputer", "超级计算机", "Super Computer")
        };

        public static int LanguageMode; // 0=auto, 1=zh, 2=en
        public static bool ShowCapsule = true;
        public static bool AutoBackupEnabled = true;
        public static bool LogBarCollapsed;
        public static bool ProfileAutoApply;

        public static float UiScale = 0f; // 0 = auto
        public static bool PopFxEnabled = true;
        public static bool HotkeysEnabled = true;
        public static bool BlockConflictingGameHotkeys;
        public static float CapsuleX = -1f;
        public static float CapsuleY = 8f;
        public static float MiniIconX = -1f;
        public static float MiniIconY = 10f;
        public static float SpeedCfgX = 160f;
        public static float SpeedCfgY = 96f;
        public static bool SpeedMapEnabled;
        public static float SpeedMapPause = 0f;
        public static float SpeedMap1 = 1f;
        public static float SpeedMap2 = 2f;
        public static float SpeedMap3 = 3f;
        public static float MainX = 56f;
        public static float MainY = 54f;
        public static float MainW = 860f;
        public static float MainH = 656f;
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
        public static float EffSupplyX = 96f;
        public static float EffSupplyY = 56f;
        public static float NoManualX = 104f;
        public static float NoManualY = 62f;
        public static float ImmRerollX = 112f;
        public static float ImmRerollY = 68f;
        public static float DupeProfX = 88f;
        public static float DupeProfY = 52f;
        public static float DupeEditX = 120f;
        public static float DupeEditY = 70f;
        public static float DupeSkillX = 180f;
        public static float DupeSkillY = 110f;
        public static float GeyserEditX = 96f;
        public static float GeyserEditY = 58f;
        public static float DiagX = 92f;
        public static float DiagY = 58f;
        public static float SeedX = 76f;
        public static float SeedY = 46f;
        public static float ElemPickX = 210f;
        public static float ElemPickY = 82f;
        public static float SettingsX = 180f;
        public static float SettingsY = 74f;
        public static float CreatureSpawnX = 230f;
        public static float CreatureSpawnY = 70f;
        public static float QuickBarX = 220f;
        public static float QuickBarY = 96f;
        public static float ModMgrX = 110f;
        public static float ModMgrY = 56f;
        public static float DlcMgrX = 140f;
        public static float DlcMgrY = 76f;
        public static bool ElemBrowserGuideDismissed;

        public sealed class ModManagerPreset
        {
            public string Name = "";
            public readonly List<string> ModKeys = new List<string>();
        }
        public sealed class ModDlcPreset
        {
            public string Name = "";
            public List<string> EnabledIds = new List<string>();
        }
        public static readonly List<ModManagerPreset> ModPresets = new List<ModManagerPreset>();
        public static readonly List<ModDlcPreset> DlcPresets = new List<ModDlcPreset>();
        public static float RocketWinX = 150f;
        public static float RocketWinY = 86f;
        public static bool GuideDismissed;
        public static float GuideX = -1f;
        public static float GuideY = -1f;

        public const int MaxQuickSlots = 8;
        public sealed class ModQuickSlot
        {
            public string Kind = "elem"; // "elem" | "spawn"
            public string Key = "";      // element idName/name or spawn prefabId
            public string Label = "";
            public float MassOrCount = 1f;
            public float TempC = 20f;
        }
        public static readonly List<ModQuickSlot> QuickSlots = new List<ModQuickSlot>();

        public static void ResetDefaultQuickSlots()
        {
            QuickSlots.Clear();
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "Oxygen", Label = "氧气", MassOrCount = 2f, TempC = 20f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "Water", Label = "水", MassOrCount = 1000f, TempC = 20f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "CrudeOil", Label = "石油", MassOrCount = 800f, TempC = 20f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "SuperCoolant", Label = "超冷剂", MassOrCount = 500f, TempC = -150f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "LiquidHydrogen", Label = "液氢", MassOrCount = 100f, TempC = -255f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "Dirt", Label = "泥土", MassOrCount = 1000f, TempC = 20f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "Katairite", Label = "深渊晶石", MassOrCount = 500f, TempC = 20f });
            QuickSlots.Add(new ModQuickSlot { Kind = "elem", Key = "Granite", Label = "花岗岩", MassOrCount = 1000f, TempC = 20f });
        }

        public static KeyCode HkToggleMain = KeyCode.F11;
        public static KeyCode HkResearchAll = KeyCode.F5;
        public static KeyCode HkSkillAdd = KeyCode.F6;
        public static KeyCode HkSkillMax = KeyCode.F7;
        public static KeyCode HkSpawnCursor = KeyCode.F8;
        public static KeyCode HkResearchPath = KeyCode.F9;
        public static KeyCode HkDupeSkill = KeyCode.F10;

        public static void ResetDefaultHotkeys()
        {
            HkToggleMain = KeyCode.F11;
            HkResearchAll = KeyCode.F5;
            HkSkillAdd = KeyCode.F6;
            HkSkillMax = KeyCode.F7;
            HkSpawnCursor = KeyCode.F8;
            HkResearchPath = KeyCode.F9;
            HkDupeSkill = KeyCode.F10;
        }

        public static bool IsDefaultConflictingHotkey(KeyCode k)
        {
            return k == KeyCode.F5 || k == KeyCode.F6 || k == KeyCode.F7
                || k == KeyCode.F8 || k == KeyCode.F9 || k == KeyCode.F10 || k == KeyCode.F11;
        }

        public static string FormatActiveBlockedHotkeys()
        {
            List<string> list = new List<string>();
            AddBlockedHotkeyLabel(list, HkResearchAll);
            AddBlockedHotkeyLabel(list, HkSkillAdd);
            AddBlockedHotkeyLabel(list, HkSkillMax);
            AddBlockedHotkeyLabel(list, HkSpawnCursor);
            AddBlockedHotkeyLabel(list, HkResearchPath);
            AddBlockedHotkeyLabel(list, HkDupeSkill);
            AddBlockedHotkeyLabel(list, HkToggleMain);
            if (list.Count == 0) return ModL10n.T("无", "None");
            return string.Join(" / ", list.ToArray());
        }

        static void AddBlockedHotkeyLabel(List<string> list, KeyCode k)
        {
            if (!IsDefaultConflictingHotkey(k)) return;
            string lbl = FormatHotkey(k);
            if (!list.Contains(lbl)) list.Add(lbl);
        }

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
        public const int SurvivalVitalsAllMask = 31;
        public const int SurvivalRescueAllMask = 32 | 64 | 128 | 2048;
        public const int SurvivalAllMask = SurvivalVitalsAllMask | SurvivalRescueAllMask;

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
        public static string EffPreset = "fast"; // eco | fast | super | magic | custom
        public static int EffCapMult = 2;
        public static int EffRefillPct = 25;
        public static bool EffFillFull = true;
        public static int EffCarryBonusKg = 800;
        public static int EffArmRangeBonus = 2;
        public static int EffArmWeightMult = 2;
        public static int EffArmSpeedPct = 150;
        public static bool EffUrgentBoost = true;
        public static int EffUrgentPct = 20;
        public static int EffUrgentPri = 9;
        public static bool EffUrgentCriticalOnly;
        public static int EffMagicMode; // 0=off, 1=teleport real stock, 2=teleport+spawn element
        public static bool EffMergeDup = true;
        public static readonly HashSet<string> EffExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void ApplyEffPreset(string presetKey)
        {
            string p = (presetKey ?? "fast").Trim().ToLowerInvariant();
            if (p == "eco")
            {
                EffPreset = "eco"; EffCapMult = 1; EffRefillPct = 20; EffFillFull = true;
                EffCarryBonusKg = 0; EffArmRangeBonus = 0; EffArmWeightMult = 1; EffArmSpeedPct = 100;
                EffUrgentBoost = true; EffUrgentPct = 15; EffUrgentPri = 8; EffUrgentCriticalOnly = false;
                EffMergeDup = true; EffMagicMode = 0;
            }
            else if (p == "super")
            {
                EffPreset = "super"; EffCapMult = 4; EffRefillPct = 30; EffFillFull = true;
                EffCarryBonusKg = 2000; EffArmRangeBonus = 4; EffArmWeightMult = 4; EffArmSpeedPct = 200;
                EffUrgentBoost = true; EffUrgentPct = 25; EffUrgentPri = 9; EffUrgentCriticalOnly = false;
                EffMergeDup = true; EffMagicMode = 0;
            }
            else if (p == "magic")
            {
                EffPreset = "magic"; EffCapMult = 3; EffRefillPct = 40; EffFillFull = true;
                EffCarryBonusKg = 2000; EffArmRangeBonus = 4; EffArmWeightMult = 4; EffArmSpeedPct = 200;
                EffUrgentBoost = true; EffUrgentPct = 25; EffUrgentPri = 9; EffUrgentCriticalOnly = false;
                EffMergeDup = true; EffMagicMode = 1;
            }
            else
            {
                EffPreset = "fast"; EffCapMult = 2; EffRefillPct = 25; EffFillFull = true;
                EffCarryBonusKg = 800; EffArmRangeBonus = 2; EffArmWeightMult = 2; EffArmSpeedPct = 150;
                EffUrgentBoost = true; EffUrgentPct = 20; EffUrgentPri = 9; EffUrgentCriticalOnly = false;
                EffMergeDup = true; EffMagicMode = 0;
            }
        }

        public static readonly HashSet<string> FavoriteElements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static readonly List<ModDupeProfile> Profiles = new List<ModDupeProfile>();
        public static string DefaultProfileName = "";
        public static readonly List<ModFavoriteSeed> FavoriteSeeds = new List<ModFavoriteSeed>();
        public static readonly List<ModSeedFilterPreset> SeedPresets = new List<ModSeedFilterPreset>();
        public static string LastSeedCoord = "";

        public static string FavPreviewsDir
        {
            get
            {
                string dir = Path.Combine(CacheDir, "fav_previews");
                try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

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
            ResetDefaultQuickSlots();

            FavoriteSeeds.Clear();
            SeedPresets.Clear();
            LastSeedCoord = "";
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
            // Never fall back to a per-save route while in preset mode (would let preset-mode edits hit another save's plan).
            return null;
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
                    else if (string.Equals(k, "LanguageMode", StringComparison.OrdinalIgnoreCase)) { LanguageMode = ParseInt(v, 0, 0, 2); ModL10n.LanguageOverride = LanguageMode; }
                    else if (string.Equals(k, "ShowCapsule", StringComparison.OrdinalIgnoreCase)) ShowCapsule = v == "1";
                    else if (string.Equals(k, "AutoBackupEnabled", StringComparison.OrdinalIgnoreCase)) AutoBackupEnabled = v == "1";
                    else if (string.Equals(k, "LogBarCollapsed", StringComparison.OrdinalIgnoreCase)) LogBarCollapsed = v == "1";
                    else if (string.Equals(k, "ProfileAutoApply", StringComparison.OrdinalIgnoreCase)) ProfileAutoApply = v == "1";
                    else if (string.Equals(k, "PopFxEnabled", StringComparison.OrdinalIgnoreCase)) PopFxEnabled = v == "1";
                    else if (string.Equals(k, "HotkeysEnabled", StringComparison.OrdinalIgnoreCase)) HotkeysEnabled = v == "1";
                    else if (string.Equals(k, "BlockConflictingGameHotkeys", StringComparison.OrdinalIgnoreCase)) BlockConflictingGameHotkeys = v == "1";
                    else if (string.Equals(k, "CapsuleX", StringComparison.OrdinalIgnoreCase)) CapsuleX = ParseFloat(v, CapsuleX, -2000f, 10000f);
                    else if (string.Equals(k, "CapsuleY", StringComparison.OrdinalIgnoreCase)) CapsuleY = ParseFloat(v, CapsuleY, -2000f, 10000f);
                    else if (string.Equals(k, "MiniIconX", StringComparison.OrdinalIgnoreCase)) MiniIconX = ParseFloat(v, MiniIconX, -2000f, 10000f);
                    else if (string.Equals(k, "MiniIconY", StringComparison.OrdinalIgnoreCase)) MiniIconY = ParseFloat(v, MiniIconY, -2000f, 10000f);
                    else if (string.Equals(k, "SpeedCfgX", StringComparison.OrdinalIgnoreCase)) SpeedCfgX = ParseFloat(v, SpeedCfgX, -2000f, 10000f);
                    else if (string.Equals(k, "SpeedCfgY", StringComparison.OrdinalIgnoreCase)) SpeedCfgY = ParseFloat(v, SpeedCfgY, -2000f, 10000f);
                    else if (string.Equals(k, "SpeedMapEnabled", StringComparison.OrdinalIgnoreCase)) SpeedMapEnabled = v == "1";
                    else if (string.Equals(k, "SpeedMapPause", StringComparison.OrdinalIgnoreCase)) SpeedMapPause = ParseFloat(v, SpeedMapPause, 0f, 12f);
                    else if (string.Equals(k, "SpeedMap1", StringComparison.OrdinalIgnoreCase)) SpeedMap1 = ParseFloat(v, SpeedMap1, 0f, 12f);
                    else if (string.Equals(k, "SpeedMap2", StringComparison.OrdinalIgnoreCase)) SpeedMap2 = ParseFloat(v, SpeedMap2, 0f, 12f);
                    else if (string.Equals(k, "SpeedMap3", StringComparison.OrdinalIgnoreCase)) SpeedMap3 = ParseFloat(v, SpeedMap3, 0f, 12f);
                    else if (string.Equals(k, "MainX", StringComparison.OrdinalIgnoreCase)) MainX = ParseFloat(v, MainX, -2000f, 10000f);
                    else if (string.Equals(k, "MainY", StringComparison.OrdinalIgnoreCase)) MainY = ParseFloat(v, MainY, -2000f, 10000f);
                    else if (string.Equals(k, "MainW", StringComparison.OrdinalIgnoreCase)) MainW = ParseFloat(v, MainW, 740f, 1900f);
                    else if (string.Equals(k, "MainH", StringComparison.OrdinalIgnoreCase)) MainH = ParseFloat(v, MainH, 520f, 1200f);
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
                    else if (string.Equals(k, "EffSupplyX", StringComparison.OrdinalIgnoreCase)) EffSupplyX = ParseFloat(v, EffSupplyX, -2000f, 10000f);
                    else if (string.Equals(k, "EffSupplyY", StringComparison.OrdinalIgnoreCase)) EffSupplyY = ParseFloat(v, EffSupplyY, -2000f, 10000f);
                    else if (string.Equals(k, "NoManualX", StringComparison.OrdinalIgnoreCase)) NoManualX = ParseFloat(v, NoManualX, -2000f, 10000f);
                    else if (string.Equals(k, "NoManualY", StringComparison.OrdinalIgnoreCase)) NoManualY = ParseFloat(v, NoManualY, -2000f, 10000f);
                    else if (string.Equals(k, "ImmRerollX", StringComparison.OrdinalIgnoreCase)) ImmRerollX = ParseFloat(v, ImmRerollX, -2000f, 10000f);
                    else if (string.Equals(k, "ImmRerollY", StringComparison.OrdinalIgnoreCase)) ImmRerollY = ParseFloat(v, ImmRerollY, -2000f, 10000f);
                    else if (string.Equals(k, "DupeProfX", StringComparison.OrdinalIgnoreCase)) DupeProfX = ParseFloat(v, DupeProfX, -2000f, 10000f);
                    else if (string.Equals(k, "DupeProfY", StringComparison.OrdinalIgnoreCase)) DupeProfY = ParseFloat(v, DupeProfY, -2000f, 10000f);
                    else if (string.Equals(k, "DupeEditX", StringComparison.OrdinalIgnoreCase)) DupeEditX = ParseFloat(v, DupeEditX, -2000f, 10000f);
                    else if (string.Equals(k, "DupeEditY", StringComparison.OrdinalIgnoreCase)) DupeEditY = ParseFloat(v, DupeEditY, -2000f, 10000f);
                    else if (string.Equals(k, "DupeSkillX", StringComparison.OrdinalIgnoreCase)) DupeSkillX = ParseFloat(v, DupeSkillX, -2000f, 10000f);
                    else if (string.Equals(k, "DupeSkillY", StringComparison.OrdinalIgnoreCase)) DupeSkillY = ParseFloat(v, DupeSkillY, -2000f, 10000f);
                    else if (string.Equals(k, "GeyserEditX", StringComparison.OrdinalIgnoreCase)) GeyserEditX = ParseFloat(v, GeyserEditX, -2000f, 10000f);
                    else if (string.Equals(k, "GeyserEditY", StringComparison.OrdinalIgnoreCase)) GeyserEditY = ParseFloat(v, GeyserEditY, -2000f, 10000f);
                    else if (string.Equals(k, "DiagX", StringComparison.OrdinalIgnoreCase)) DiagX = ParseFloat(v, DiagX, -2000f, 10000f);
                    else if (string.Equals(k, "DiagY", StringComparison.OrdinalIgnoreCase)) DiagY = ParseFloat(v, DiagY, -2000f, 10000f);
                    else if (string.Equals(k, "SeedX", StringComparison.OrdinalIgnoreCase)) SeedX = ParseFloat(v, SeedX, -2000f, 10000f);
                    else if (string.Equals(k, "SeedY", StringComparison.OrdinalIgnoreCase)) SeedY = ParseFloat(v, SeedY, -2000f, 10000f);
                    else if (string.Equals(k, "ElemPickX", StringComparison.OrdinalIgnoreCase)) ElemPickX = ParseFloat(v, ElemPickX, -2000f, 10000f);
                    else if (string.Equals(k, "ElemPickY", StringComparison.OrdinalIgnoreCase)) ElemPickY = ParseFloat(v, ElemPickY, -2000f, 10000f);
                    else if (string.Equals(k, "SettingsX", StringComparison.OrdinalIgnoreCase)) SettingsX = ParseFloat(v, SettingsX, -2000f, 10000f);
                    else if (string.Equals(k, "SettingsY", StringComparison.OrdinalIgnoreCase)) SettingsY = ParseFloat(v, SettingsY, -2000f, 10000f);
                    else if (string.Equals(k, "CreatureSpawnX", StringComparison.OrdinalIgnoreCase)) CreatureSpawnX = ParseFloat(v, CreatureSpawnX, -2000f, 10000f);
                    else if (string.Equals(k, "CreatureSpawnY", StringComparison.OrdinalIgnoreCase)) CreatureSpawnY = ParseFloat(v, CreatureSpawnY, -2000f, 10000f);
                    else if (string.Equals(k, "QuickBarX", StringComparison.OrdinalIgnoreCase)) QuickBarX = ParseFloat(v, QuickBarX, -2000f, 10000f);
                    else if (string.Equals(k, "QuickBarY", StringComparison.OrdinalIgnoreCase)) QuickBarY = ParseFloat(v, QuickBarY, -2000f, 10000f);
                    else if (string.Equals(k, "ModMgrX", StringComparison.OrdinalIgnoreCase)) ModMgrX = ParseFloat(v, ModMgrX, -2000f, 10000f);
                    else if (string.Equals(k, "ModMgrY", StringComparison.OrdinalIgnoreCase)) ModMgrY = ParseFloat(v, ModMgrY, -2000f, 10000f);
                    else if (string.Equals(k, "DlcMgrX", StringComparison.OrdinalIgnoreCase)) DlcMgrX = ParseFloat(v, DlcMgrX, -2000f, 10000f);
                    else if (string.Equals(k, "DlcMgrY", StringComparison.OrdinalIgnoreCase)) DlcMgrY = ParseFloat(v, DlcMgrY, -2000f, 10000f);
                    else if (string.Equals(k, "ModPresetsB64", StringComparison.OrdinalIgnoreCase)) LoadModPresetsB64(v);
                    else if (string.Equals(k, "DlcPresetsB64", StringComparison.OrdinalIgnoreCase)) LoadDlcPresetsB64(v);
                    else if (string.Equals(k, "RocketWinX", StringComparison.OrdinalIgnoreCase)) RocketWinX = ParseFloat(v, RocketWinX, -2000f, 10000f);
                    else if (string.Equals(k, "RocketWinY", StringComparison.OrdinalIgnoreCase)) RocketWinY = ParseFloat(v, RocketWinY, -2000f, 10000f);
                    else if (string.Equals(k, "ElemBrowserGuideDismissed", StringComparison.OrdinalIgnoreCase)) ElemBrowserGuideDismissed = v == "1";
                    else if (string.Equals(k, "QuickSlotsB64", StringComparison.OrdinalIgnoreCase)) LoadQuickSlotsB64(v);
                    else if (string.Equals(k, "HkToggleMain", StringComparison.OrdinalIgnoreCase)) HkToggleMain = ParseKeyCode(v, HkToggleMain);
                    else if (string.Equals(k, "HkResearchAll", StringComparison.OrdinalIgnoreCase)) HkResearchAll = ParseKeyCode(v, HkResearchAll);
                    else if (string.Equals(k, "HkSkillAdd", StringComparison.OrdinalIgnoreCase)) HkSkillAdd = ParseKeyCode(v, HkSkillAdd);
                    else if (string.Equals(k, "HkSkillMax", StringComparison.OrdinalIgnoreCase)) HkSkillMax = ParseKeyCode(v, HkSkillMax);
                    else if (string.Equals(k, "HkSpawnCursor", StringComparison.OrdinalIgnoreCase)) HkSpawnCursor = ParseKeyCode(v, HkSpawnCursor);
                    else if (string.Equals(k, "HkResearchPath", StringComparison.OrdinalIgnoreCase)) HkResearchPath = ParseKeyCode(v, HkResearchPath);
                    else if (string.Equals(k, "HkDupeSkill", StringComparison.OrdinalIgnoreCase)) HkDupeSkill = ParseKeyCode(v, HkDupeSkill);
                    else if (string.Equals(k, "SavedStressCap", StringComparison.OrdinalIgnoreCase)) SavedStressCap = ParseFloat(v, -1f, -1f, 100f);
                    else if (string.Equals(k, "SavedMoraleBoost", StringComparison.OrdinalIgnoreCase)) SavedMoraleBoost = ParseInt(v, -1, -1, 100);
                    else if (string.Equals(k, "SavedMoraleExp", StringComparison.OrdinalIgnoreCase)) SavedMoraleExp = ParseFloat(v, -1f, -1f, 100f);
                    else if (string.Equals(k, "SavedWorkSpeed", StringComparison.OrdinalIgnoreCase)) SavedWorkSpeed = ParseFloat(v, 0f, 0f, 500f);
                    else if (string.Equals(k, "SavedSurvivalMask", StringComparison.OrdinalIgnoreCase)) SavedSurvivalMask = ParseInt(v, 0, 0, SurvivalAllMask) & SurvivalAllMask;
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
                    else if (string.Equals(k, "EffPreset", StringComparison.OrdinalIgnoreCase)) EffPreset = string.IsNullOrEmpty(v) ? "fast" : v.Trim().ToLowerInvariant();
                    else if (string.Equals(k, "EffCapMult", StringComparison.OrdinalIgnoreCase)) EffCapMult = ParseInt(v, EffCapMult, 1, 5);
                    else if (string.Equals(k, "EffRefillPct", StringComparison.OrdinalIgnoreCase)) EffRefillPct = ParseInt(v, EffRefillPct, 5, 80);
                    else if (string.Equals(k, "EffFillFull", StringComparison.OrdinalIgnoreCase)) EffFillFull = v == "1";
                    else if (string.Equals(k, "EffCarryBonusKg", StringComparison.OrdinalIgnoreCase)) EffCarryBonusKg = ParseInt(v, EffCarryBonusKg, 0, 5000);
                    else if (string.Equals(k, "EffArmRangeBonus", StringComparison.OrdinalIgnoreCase)) EffArmRangeBonus = ParseInt(v, EffArmRangeBonus, 0, 6);
                    else if (string.Equals(k, "EffArmWeightMult", StringComparison.OrdinalIgnoreCase)) EffArmWeightMult = ParseInt(v, EffArmWeightMult, 1, 5);
                    else if (string.Equals(k, "EffArmSpeedPct", StringComparison.OrdinalIgnoreCase)) EffArmSpeedPct = ParseInt(v, EffArmSpeedPct, 100, 300);
                    else if (string.Equals(k, "EffUrgentBoost", StringComparison.OrdinalIgnoreCase)) EffUrgentBoost = v == "1";
                    else if (string.Equals(k, "EffUrgentPct", StringComparison.OrdinalIgnoreCase)) EffUrgentPct = ParseInt(v, EffUrgentPct, 5, 50);
                    else if (string.Equals(k, "EffUrgentPri", StringComparison.OrdinalIgnoreCase)) EffUrgentPri = ParseInt(v, EffUrgentPri, 6, 9);
                    else if (string.Equals(k, "EffUrgentCriticalOnly", StringComparison.OrdinalIgnoreCase)) EffUrgentCriticalOnly = v == "1";
                    else if (string.Equals(k, "EffMagicMode", StringComparison.OrdinalIgnoreCase)) EffMagicMode = ParseInt(v, EffMagicMode, 0, 2);
                    else if (string.Equals(k, "EffMergeDup", StringComparison.OrdinalIgnoreCase)) EffMergeDup = v == "1";
                    else if (string.Equals(k, "EffExcluded", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, EffExcluded);
                    else if (string.Equals(k, "FavoriteElements", StringComparison.OrdinalIgnoreCase)) ParseCsv(v, FavoriteElements);
                    else if (string.Equals(k, "DefaultProfileName", StringComparison.OrdinalIgnoreCase)) DefaultProfileName = FromB64(v);
                    else if (string.Equals(k, "ProfilesB64", StringComparison.OrdinalIgnoreCase)) LoadProfilesB64(v);
                    else if (string.Equals(k, "FavoriteSeedsB64", StringComparison.OrdinalIgnoreCase)) LoadSeedsB64(v);
                    else if (string.Equals(k, "SeedPresetsB64", StringComparison.OrdinalIgnoreCase)) LoadSeedPresetsB64(v);
                    else if (string.Equals(k, "LastSeedCoord", StringComparison.OrdinalIgnoreCase)) LastSeedCoord = FromB64(v);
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
                sb.AppendLine("LanguageMode=" + LanguageMode.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("ShowCapsule=" + (ShowCapsule ? "1" : "0"));
                sb.AppendLine("AutoBackupEnabled=" + (AutoBackupEnabled ? "1" : "0"));
                sb.AppendLine("LogBarCollapsed=" + (LogBarCollapsed ? "1" : "0"));
                sb.AppendLine("ProfileAutoApply=" + (ProfileAutoApply ? "1" : "0"));
                sb.AppendLine("PopFxEnabled=" + (PopFxEnabled ? "1" : "0"));
                sb.AppendLine("HotkeysEnabled=" + (HotkeysEnabled ? "1" : "0"));
                sb.AppendLine("BlockConflictingGameHotkeys=" + (BlockConflictingGameHotkeys ? "1" : "0"));
                sb.AppendLine("CapsuleX=" + CapsuleX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("CapsuleY=" + CapsuleY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MiniIconX=" + MiniIconX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MiniIconY=" + MiniIconY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedCfgX=" + SpeedCfgX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedCfgY=" + SpeedCfgY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMapEnabled=" + (SpeedMapEnabled ? "1" : "0"));
                sb.AppendLine("SpeedMapPause=" + SpeedMapPause.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap1=" + SpeedMap1.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap2=" + SpeedMap2.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap3=" + SpeedMap3.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("MainX=" + MainX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MainY=" + MainY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MainW=" + MainW.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("MainH=" + MainH.ToString("0.#", CultureInfo.InvariantCulture));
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
                sb.AppendLine("EffSupplyX=" + EffSupplyX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("EffSupplyY=" + EffSupplyY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("NoManualX=" + NoManualX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("NoManualY=" + NoManualY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ImmRerollX=" + ImmRerollX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ImmRerollY=" + ImmRerollY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeProfX=" + DupeProfX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeProfY=" + DupeProfY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeEditX=" + DupeEditX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeEditY=" + DupeEditY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeSkillX=" + DupeSkillX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DupeSkillY=" + DupeSkillY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GeyserEditX=" + GeyserEditX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("GeyserEditY=" + GeyserEditY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DiagX=" + DiagX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DiagY=" + DiagY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SeedX=" + SeedX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SeedY=" + SeedY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ElemPickX=" + ElemPickX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ElemPickY=" + ElemPickY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SettingsX=" + SettingsX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("SettingsY=" + SettingsY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("CreatureSpawnX=" + CreatureSpawnX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("CreatureSpawnY=" + CreatureSpawnY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("QuickBarX=" + QuickBarX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("QuickBarY=" + QuickBarY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ModMgrX=" + ModMgrX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ModMgrY=" + ModMgrY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DlcMgrX=" + DlcMgrX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("DlcMgrY=" + DlcMgrY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ModPresetsB64=" + SaveModPresetsB64());
                sb.AppendLine("DlcPresetsB64=" + SaveDlcPresetsB64());
                sb.AppendLine("RocketWinX=" + RocketWinX.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("RocketWinY=" + RocketWinY.ToString("0.#", CultureInfo.InvariantCulture));
                sb.AppendLine("ElemBrowserGuideDismissed=" + (ElemBrowserGuideDismissed ? "1" : "0"));
                sb.AppendLine("QuickSlotsB64=" + SaveQuickSlotsB64());
                sb.AppendLine("HkToggleMain=" + HkToggleMain.ToString());
                sb.AppendLine("HkResearchAll=" + HkResearchAll.ToString());
                sb.AppendLine("HkSkillAdd=" + HkSkillAdd.ToString());
                sb.AppendLine("HkSkillMax=" + HkSkillMax.ToString());
                sb.AppendLine("HkSpawnCursor=" + HkSpawnCursor.ToString());
                sb.AppendLine("HkResearchPath=" + HkResearchPath.ToString());
                sb.AppendLine("HkDupeSkill=" + HkDupeSkill.ToString());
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
                sb.AppendLine("EffPreset=" + (string.IsNullOrEmpty(EffPreset) ? "fast" : EffPreset));
                sb.AppendLine("EffCapMult=" + EffCapMult.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffRefillPct=" + EffRefillPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffFillFull=" + (EffFillFull ? "1" : "0"));
                sb.AppendLine("EffCarryBonusKg=" + EffCarryBonusKg.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffArmRangeBonus=" + EffArmRangeBonus.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffArmWeightMult=" + EffArmWeightMult.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffArmSpeedPct=" + EffArmSpeedPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffUrgentBoost=" + (EffUrgentBoost ? "1" : "0"));
                sb.AppendLine("EffUrgentPct=" + EffUrgentPct.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffUrgentPri=" + EffUrgentPri.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffUrgentCriticalOnly=" + (EffUrgentCriticalOnly ? "1" : "0"));
                sb.AppendLine("EffMagicMode=" + EffMagicMode.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("EffMergeDup=" + (EffMergeDup ? "1" : "0"));
                sb.AppendLine("EffExcluded=" + JoinSet(EffExcluded));
                sb.AppendLine("FavoriteElements=" + JoinSet(FavoriteElements));
                sb.AppendLine("DefaultProfileName=" + ToB64(DefaultProfileName ?? ""));
                sb.AppendLine("ProfilesB64=" + SaveProfilesB64());
                sb.AppendLine("FavoriteSeedsB64=" + SaveSeedsB64());
                sb.AppendLine("SeedPresetsB64=" + SaveSeedPresetsB64());
                sb.AppendLine("LastSeedCoord=" + ToB64(LastSeedCoord ?? ""));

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

        static string SaveDlcPresetsB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < DlcPresets.Count; i++)
            {
                ModDlcPreset p = DlcPresets[i];
                if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(p.Name.Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append(string.Join(",", p.EnabledIds.ToArray()));
            }
            return ToB64(sb.ToString());
        }

        static void LoadDlcPresetsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            DlcPresets.Clear();
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int tab = lines[i].IndexOf('\t');
                if (tab <= 0) continue;
                ModDlcPreset p = new ModDlcPreset { Name = lines[i].Substring(0, tab).Trim() };
                string[] ks = lines[i].Substring(tab + 1).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < ks.Length; k++) p.EnabledIds.Add(ks[k].Trim());
                if (p.Name.Length > 0) DlcPresets.Add(p);
            }
        }

        static string SaveModPresetsB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < ModPresets.Count; i++)
            {
                ModManagerPreset p = ModPresets[i];
                if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(p.Name.Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append(string.Join(",", p.ModKeys.ToArray()));
            }
            return ToB64(sb.ToString());
        }

        static void LoadModPresetsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            ModPresets.Clear();
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (string.IsNullOrEmpty(ln)) continue;
                int tab = ln.IndexOf('\t');
                if (tab <= 0) continue;
                ModManagerPreset p = new ModManagerPreset { Name = ln.Substring(0, tab).Trim() };
                string[] ks = ln.Substring(tab + 1).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < ks.Length; k++) p.ModKeys.Add(ks[k].Trim());
                if (p.Name.Length > 0) ModPresets.Add(p);
            }
        }

        static string SaveQuickSlotsB64()
        {
            StringBuilder sb = new StringBuilder();
            int limit = Math.Min(QuickSlots.Count, MaxQuickSlots);
            for (int i = 0; i < limit; i++)
            {
                ModQuickSlot q = QuickSlots[i];
                if (q == null || string.IsNullOrEmpty(q.Key)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(q.Kind == "spawn" ? "spawn" : "elem").Append('\t')
                  .Append((q.Key ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append((q.Label ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append(q.MassOrCount.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(q.TempC.ToString("0.#", CultureInfo.InvariantCulture));
            }
            return ToB64(sb.ToString());
        }

        static void LoadQuickSlotsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            List<ModQuickSlot> loaded = new List<ModQuickSlot>();
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length && loaded.Count < MaxQuickSlots; i++)
            {
                string ln = lines[i];
                if (string.IsNullOrEmpty(ln)) continue;
                string[] f = ln.Split('\t');
                if (f.Length < 5) continue;
                float mc = 1f, tc = 20f;
                float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out mc);
                float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out tc);
                loaded.Add(new ModQuickSlot
                {
                    Kind = string.Equals(f[0], "spawn", StringComparison.OrdinalIgnoreCase) ? "spawn" : "elem",
                    Key = f[1].Trim(),
                    Label = f[2].Trim(),
                    MassOrCount = mc > 0f ? mc : 1f,
                    TempC = tc
                });
            }
            if (loaded.Count > 0)
            {
                QuickSlots.Clear();
                QuickSlots.AddRange(loaded);
            }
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
            sb.AppendLine("preset=" + (string.IsNullOrEmpty(EffPreset) ? "fast" : EffPreset));
            sb.AppendLine("capMult=" + Math.Max(1, Math.Min(5, EffCapMult)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("refillPct=" + Math.Max(5, Math.Min(80, EffRefillPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("fillFull=" + (EffFillFull ? "1" : "0"));
            sb.AppendLine("carryKg=" + Math.Max(0, Math.Min(5000, EffCarryBonusKg)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("armRange=" + Math.Max(0, Math.Min(6, EffArmRangeBonus)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("armWeight=" + Math.Max(1, Math.Min(5, EffArmWeightMult)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("armSpeed=" + Math.Max(100, Math.Min(300, EffArmSpeedPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("urgentBoost=" + (EffUrgentBoost ? "1" : "0"));
            sb.AppendLine("urgentPct=" + Math.Max(5, Math.Min(50, EffUrgentPct)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("urgentPri=" + Math.Max(6, Math.Min(9, EffUrgentPri)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("urgentCrit=" + (EffUrgentCriticalOnly ? "1" : "0"));
            sb.AppendLine("mergeDup=" + (EffMergeDup ? "1" : "0"));
            sb.AppendLine("magicMode=" + Math.Max(0, Math.Min(2, EffMagicMode)).ToString(CultureInfo.InvariantCulture));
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

            string pre = savePath + ".before-restore";
            string tmp = savePath + ".restore_tmp";
            bool hadSave = File.Exists(savePath);
            if (hadSave)
                File.Copy(savePath, pre, true); // 先留存原档完整副本；失败则直接抛出，原档未动

            try
            {
                File.Copy(snapPath, tmp, true);
                if (hadSave)
                {
                    try
                    {
                        // 同目录同卷原子替换：目标位置不会出现“原档先被删除”的空窗。
                        File.Replace(tmp, savePath, null);
                    }
                    catch (IOException)
                    {
                        // 极少数不支持 ReplaceFile 的文件系统：保留 .before-restore 后原地覆盖，失败走下方回滚。
                        File.Copy(tmp, savePath, true);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(tmp, savePath, true);
                    }
                }
                else
                {
                    File.Move(tmp, savePath);
                }
            }
            catch
            {
                // 替换失败：用 before-restore 还原原档（该副本保留不删，便于人工核对）。
                try { if (hadSave && File.Exists(pre)) File.Copy(pre, savePath, true); } catch { }
                throw;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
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

        public static string FormatHotkey(KeyCode key)
        {
            if (key == KeyCode.None) return ModL10n.T("未绑定", "Unbound");
            if (key == KeyCode.BackQuote || key == KeyCode.Tilde) return "~";
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
                return ((char)('0' + (int)(key - KeyCode.Alpha0))).ToString();
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9)
                return "Num" + ((int)(key - KeyCode.Keypad0)).ToString(CultureInfo.InvariantCulture);
            if (key >= KeyCode.A && key <= KeyCode.Z)
                return key.ToString();
            return key.ToString();
        }

        static KeyCode ParseKeyCode(string s, KeyCode fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            string t = s.Trim();
            if (string.Equals(t, "None", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Off", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Unbound", StringComparison.OrdinalIgnoreCase) ||
                t == "0")
                return KeyCode.None;
            try
            {
                KeyCode k = (KeyCode)Enum.Parse(typeof(KeyCode), t, true);
                return k;
            }
            catch { return fallback; }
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
                StringBuilder am = new StringBuilder();
                foreach (KeyValuePair<string, int> kv in p.AttrMax)
                {
                    if (am.Length > 0) am.Append(',');
                    am.Append(kv.Key).Append(':').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                }
                sb.AppendLine(p.Name.Replace('|', '/') + "|" + (p.Model ?? "standard") + "|" + a.ToString() + "|"
                    + string.Join(",", p.Aptitudes.ToArray()) + "|"
                    + string.Join(",", p.Traits.ToArray()) + "|"
                    + (p.StressTrait ?? "") + "|" + (p.JoyTrait ?? "") + "|"
                    + (p.UseRange ? "1" : "0") + "|" + am.ToString());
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
                    JoyTrait = cols.Length > 6 ? cols[6].Trim() : "",
                    UseRange = cols.Length > 7 && cols[7].Trim() == "1"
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
                if (cols.Length > 8)
                {
                    string[] maxParts = cols[8].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int a = 0; a < maxParts.Length; a++)
                    {
                        int col = maxParts[a].IndexOf(':');
                        if (col <= 0) continue;
                        int val;
                        if (int.TryParse(maxParts[a].Substring(col + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                            p.AttrMax[maxParts[a].Substring(0, col).Trim()] = val;
                    }
                }
                string[] aptParts = cols[3].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < aptParts.Length; k++) p.Aptitudes.Add(aptParts[k].Trim());
                string[] trParts = cols[4].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < trParts.Length; k++) p.Traits.Add(trParts[k].Trim());
                parsed.Add(p);
            }
            if (parsed.Count > 0)
            {
                FavoriteSeeds.Clear();
            SeedPresets.Clear();
            LastSeedCoord = "";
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
                sb.AppendLine(
                    (s.ClusterPath ?? "").Replace('|', '/') + "|" +
                    (s.ClusterName ?? "").Replace('|', '/') + "|" +
                    s.Seed.ToString(CultureInfo.InvariantCulture) + "|" +
                    (s.Note ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.TraitsSummary ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.Coordinate ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.DlcFlags ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.StoryCode ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.MixingCode ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                    (s.PoiSummary ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' '));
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
                    TraitsSummary = cols.Length > 4 ? cols[4].Trim() : "",
                    Coordinate = cols.Length > 5 ? cols[5].Trim() : "",
                    DlcFlags = cols.Length > 6 ? cols[6].Trim() : "",
                    StoryCode = cols.Length > 7 ? cols[7].Trim() : "",
                    MixingCode = cols.Length > 8 ? cols[8].Trim() : "",
                    PoiSummary = cols.Length > 9 ? cols[9].Trim() : ""
                });
            }
        }

        static string SaveSeedPresetsB64()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < SeedPresets.Count; i++)
            {
                ModSeedFilterPreset p = SeedPresets[i];
                if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                sb.AppendLine(
                    ToB64(p.Name) + "|" +
                    ToB64(p.DlcMode ?? "REQUIRED_ONLY") + "|" +
                    ToB64(p.StyleKey ?? "") + "|" +
                    ToB64(p.ClusterPath ?? "") + "|" +
                    ToB64(p.EnabledDlcIds ?? "") + "|" +
                    ToB64(p.OtherCode ?? "") + "|" +
                    ToB64(p.StoryCode ?? "") + "|" +
                    ToB64(p.MixingCode ?? "") + "|" +
                    ToB64(p.CoordinateSuffix ?? "") + "|" +
                    ToB64(p.PlanetRulesSpec ?? "") + "|" +
                    ToB64(p.PoiRulesSpec ?? ""));
            }
            return ToB64(sb.ToString());
        }

        static void LoadSeedPresetsB64(string b64)
        {
            string raw = FromB64(b64);
            if (string.IsNullOrEmpty(raw)) return;
            SeedPresets.Clear();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 4) continue;
                string nm = FromB64(cols[0]);
                if (string.IsNullOrEmpty(nm)) continue;
                SeedPresets.Add(new ModSeedFilterPreset
                {
                    Name = nm,
                    DlcMode = cols.Length > 1 ? FromB64(cols[1]) : "REQUIRED_ONLY",
                    StyleKey = cols.Length > 2 ? FromB64(cols[2]) : "",
                    ClusterPath = cols.Length > 3 ? FromB64(cols[3]) : "",
                    EnabledDlcIds = cols.Length > 4 ? FromB64(cols[4]) : "",
                    OtherCode = cols.Length > 5 ? FromB64(cols[5]) : "",
                    StoryCode = cols.Length > 6 ? FromB64(cols[6]) : "",
                    MixingCode = cols.Length > 7 ? FromB64(cols[7]) : "",
                    CoordinateSuffix = cols.Length > 8 ? FromB64(cols[8]) : "",
                    PlanetRulesSpec = cols.Length > 9 ? FromB64(cols[9]) : "",
                    PoiRulesSpec = cols.Length > 10 ? FromB64(cols[10]) : ""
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
