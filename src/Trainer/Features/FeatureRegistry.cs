using System;
using System.Collections.Generic;

namespace ONITrainer.Features
{
    internal enum FeatureId
    {
        ResearchQueue,
        NoManualDelivery,
        EfficientSupply,
        GeyserTooltip,
        ImmigrantsReroll,
        DupeProfiles,
        BetterInfoCards,
        GasOverlay,
        MapOverlay,
        AutomationOverlay,
        RocketAssist,
        ModManager,
        DlcManager
    }

    internal sealed class FeatureDefinition
    {
        public FeatureId Id;
        public string Key;
        public string Name;
        public string Description;
        public bool Implemented;
        public bool DefaultEnabled;

        public FeatureDefinition(FeatureId id, string key, string name, string description, bool implemented, bool defaultEnabled = false)
        {
            Id = id;
            Key = key;
            Name = name;
            Description = description;
            Implemented = implemented;
            DefaultEnabled = defaultEnabled;
        }
    }

    internal static class FeatureRegistry
    {
        static readonly FeatureDefinition[] Definitions =
        {
            new FeatureDefinition(FeatureId.ResearchQueue, "ResearchQueue", "研究队列", "科技入队、排序与自动推进", true),
            new FeatureDefinition(FeatureId.NoManualDelivery, "NoManualDelivery", "禁止人力运送", "仅限自动清扫器搬运，白名单优先", true),
            new FeatureDefinition(FeatureId.EfficientSupply, "EfficientSupply", "高效补给", "设备储量扩容、负重/自动清扫器增强、断料插队与可选传送补料", true),
            new FeatureDefinition(FeatureId.GeyserTooltip, "GeyserTooltip", "喷泉周期提示", "显示周期均产与活跃/休眠状态", true),
            new FeatureDefinition(FeatureId.ImmigrantsReroll, "ImmigrantsReroll", "移民候选重抽", "预览并替换下一批复制人", true),
            new FeatureDefinition(FeatureId.DupeProfiles, "DupeProfiles", "打印舱方案", "属性、特质与压力反应模板", true),
            new FeatureDefinition(FeatureId.BetterInfoCards, "BetterInfoCards", "增强信息卡", "鼠标悬停格建筑与库存信息浮窗", true),
            new FeatureDefinition(FeatureId.GasOverlay, "GasOverlay", "气体分布浮窗", "按压力或温度显示气体分布", true),
            new FeatureDefinition(FeatureId.MapOverlay, "MapOverlay", "实时地图覆盖", "当前存档地形与 POI 实时地图", true),
            new FeatureDefinition(FeatureId.AutomationOverlay, "AutomationOverlay", "自动化信号浮窗", "只读显示信号网络与异常连接", true),
            new FeatureDefinition(FeatureId.RocketAssist, "RocketAssist", "火箭与太空辅助", "选中火箭一键补满燃料/氧化剂/舱内氧气，支持航速倍增与一键直达", true),
            new FeatureDefinition(FeatureId.ModManager, "ModManager", "模组管理器", "统一管理已安装模组、启停排序、预设方案与 Steam 创意工坊更新", true),
            new FeatureDefinition(FeatureId.DlcManager, "DlcManager", "DLC 管理器", "识别全部 7 个官方扩展与装扮包，支持预设方案与依赖防呆提示", true)
        };

        static readonly Dictionary<string, FeatureDefinition> ByKey = new Dictionary<string, FeatureDefinition>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<FeatureId, FeatureDefinition> ById = new Dictionary<FeatureId, FeatureDefinition>();

        static FeatureRegistry()
        {
            foreach (FeatureDefinition def in Definitions)
            {
                ByKey[def.Key] = def;
                ById[def.Id] = def;
            }
        }

        public static IList<FeatureDefinition> All { get { return Array.AsReadOnly(Definitions); } }

        public static FeatureDefinition Get(string key)
        {
            FeatureDefinition def;
            return ByKey.TryGetValue(key ?? "", out def) ? def : null;
        }

        public static FeatureDefinition Get(FeatureId id)
        {
            FeatureDefinition def;
            return ById.TryGetValue(id, out def) ? def : null;
        }

        public static bool IsImplemented(string key)
        {
            FeatureDefinition def = Get(key);
            return def != null && def.Implemented;
        }
    }
}
