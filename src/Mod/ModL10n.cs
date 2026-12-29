using System;
using System.Globalization;

namespace ONITrainerMod
{
    public static class ModL10n
    {
        static bool s_isEnglish;
        static bool? s_testOverride;
        public static int LanguageOverride; // 0=auto, 1=zh, 2=en

        public static bool IsEnglish
        {
            get
            {
                if (s_testOverride.HasValue) return s_testOverride.Value;
                if (LanguageOverride == 1) return false;
                if (LanguageOverride == 2) return true;
                return s_isEnglish;
            }
        }

        internal static void SetTestOverride(bool? forceEnglish)
        {
            s_testOverride = forceEnglish;
        }

        public static void RefreshFromGame()
        {
            if (s_testOverride.HasValue) return;
            try
            {
                Localization.Locale loc = Localization.GetLocale();
                if (loc != null)
                {
                    if (loc.Lang == Localization.Language.Chinese || IsChineseCode(loc.Code))
                    {
                        s_isEnglish = false;
                        return;
                    }
                    if (!string.IsNullOrEmpty(loc.Code))
                    {
                        s_isEnglish = true;
                        return;
                    }
                }
            }
            catch { }

            try
            {
                string curCode = Localization.GetCurrentLanguageCode();
                if (IsChineseCode(curCode))
                {
                    s_isEnglish = false;
                    return;
                }
                if (!string.IsNullOrEmpty(curCode))
                {
                    s_isEnglish = true;
                    return;
                }
            }
            catch { }

            try
            {
                string prefCode = KPlayerPrefs.GetString(Localization.SELECTED_LANGUAGE_CODE_KEY);
                if (IsChineseCode(prefCode))
                {
                    s_isEnglish = false;
                    return;
                }
                if (!string.IsNullOrEmpty(prefCode))
                {
                    s_isEnglish = true;
                    return;
                }
            }
            catch { }

            s_isEnglish = true;
        }

        static bool IsChineseCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            string s = code.Trim().ToLowerInvariant();
            return s == "zh" || s.StartsWith("zh_") || s.StartsWith("zh-") ||
                   s.Contains("chinese") || s.Contains("hans") || s.Contains("hant") ||
                   s == "zhs" || s == "zht";
        }

        public static string T(string zh, string en)
        {
            return IsEnglish ? en : zh;
        }

        public static string F(string zhFmt, string enFmt, params object[] args)
        {
            string fmt = IsEnglish ? enFmt : zhFmt;
            return string.Format(CultureInfo.InvariantCulture, fmt, args);
        }

        public static string AttrName(string attrId)
        {
            if (string.IsNullOrEmpty(attrId)) return "";
            if (string.Equals(attrId, "Construction", StringComparison.OrdinalIgnoreCase)) return T("建造", "Construction");
            if (string.Equals(attrId, "Digging", StringComparison.OrdinalIgnoreCase)) return T("挖掘", "Digging");
            if (string.Equals(attrId, "Machinery", StringComparison.OrdinalIgnoreCase)) return T("机械", "Machinery");
            if (string.Equals(attrId, "Athletics", StringComparison.OrdinalIgnoreCase)) return T("运动", "Athletics");
            if (string.Equals(attrId, "Learning", StringComparison.OrdinalIgnoreCase)) return T("科学", "Science");
            if (string.Equals(attrId, "Cooking", StringComparison.OrdinalIgnoreCase)) return T("烹饪", "Cooking");
            if (string.Equals(attrId, "Caring", StringComparison.OrdinalIgnoreCase)) return T("医疗", "Medicine");
            if (string.Equals(attrId, "Strength", StringComparison.OrdinalIgnoreCase)) return T("力量", "Strength");
            if (string.Equals(attrId, "Art", StringComparison.OrdinalIgnoreCase)) return T("创作", "Creativity");
            if (string.Equals(attrId, "Botanist", StringComparison.OrdinalIgnoreCase)) return T("农业", "Agriculture");
            if (string.Equals(attrId, "Ranching", StringComparison.OrdinalIgnoreCase)) return T("畜牧", "Husbandry");
            if (string.Equals(attrId, "SpaceNavigation", StringComparison.OrdinalIgnoreCase)) return T("驾驶", "Piloting");
            return attrId;
        }

        public static string ProfileDisplayName(string rawName)
        {
            if (!IsEnglish || string.IsNullOrEmpty(rawName)) return rawName ?? "";
            if (rawName == "全能主力 (10全属性)") return "All-Rounder (+10 All)";
            if (rawName == "基建挖建 (高挖建跑)") return "Builder & Digger";
            if (rawName == "仿生精锐 (DLC3)") return "Bionic Ace (DLC3)";
            return rawName;
        }

        public static string ResearchPlanDisplayName(string rawName)
        {
            if (!IsEnglish || string.IsNullOrEmpty(rawName)) return rawName ?? "";
            if (rawName == "眼冒金星 · 推荐开局") return "Spaced Out · Recommended Start";
            if (rawName == "本体 · 经典开局") return "Base · Classic Start";
            return rawName;
        }

        public static string SnapshotNoteDisplayName(string rawName)
        {
            if (!IsEnglish || string.IsNullOrEmpty(rawName)) return rawName ?? "";
            if (rawName == "关键节点") return "Key Milestone";
            if (rawName == "手动快照") return "Manual Snapshot";
            return rawName;
        }

        public static string GeyserCategoryName(string cat)
        {
            if (string.Equals(cat, "water_geyser", StringComparison.OrdinalIgnoreCase)) return T("水源/液体泉", "Water & Liquid");
            if (string.Equals(cat, "gas_vent", StringComparison.OrdinalIgnoreCase) || string.Equals(cat, "gas_geyser", StringComparison.OrdinalIgnoreCase)) return T("气体喷孔", "Gas Vents");
            if (string.Equals(cat, "metal_volcano", StringComparison.OrdinalIgnoreCase)) return T("金属火山", "Metal Volcanoes");
            if (string.Equals(cat, "volcano", StringComparison.OrdinalIgnoreCase) || string.Equals(cat, "magma_special", StringComparison.OrdinalIgnoreCase)) return T("火山/特殊", "Volcano/Special");
            if (string.Equals(cat, "oil", StringComparison.OrdinalIgnoreCase)) return T("油井/储油石", "Oil Reservoir");
            return T("其他", "Other");
        }

        public static string GradeLabel(int grade)
        {
            if (grade == 1) return "S";
            if (grade == 2) return "A";
            if (grade == 3) return "B";
            return "C";
        }

        public static string HumanizeErr(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0)
                return T("操作未成功，请重试。", "Action could not be completed. Please try again.");
            string low = s.ToLowerInvariant();
            if (low.Contains("not-in-save") || low.Contains("not in save"))
                return T("请先加载一个存档后再试。", "Please load a colony save first.");
            if (low.Contains("in-save-disabled"))
                return T("当前位于存档内：高清地图预览、太空星图与喷泉地形筛选需回到游戏主菜单执行（防止干扰当前存档）；分星球特质筛种可直接在存档内全速使用。",
                    "Unavailable inside a loaded save: HD Map Preview, Starmap, and POI terrain screening require returning to the Main Menu (to protect your live save). Per-planet trait search runs at full speed in-save.");
            if (low.Contains("no-selected-cell"))
                return T("未选中游戏地图格：请先在游戏地图上左键点击一格（出现白色虚线框），再点生成。",
                    "No map tile selected. Left-click an open tile in-game (white dashed box) before spawning.");
            if (low.Contains("blocked-cell"))
                return T("所选格被固体砖阻挡，无法生成。请先左键选中一格空地或可通行格。",
                    "Selected tile is blocked by a solid tile. Select an open or passable tile first.");
            if (low.Contains("space-cell"))
                return T("所选格位于太空真空区或无效区域，无法生成。",
                    "Selected tile is in space or outside the playable world.");
            if (low.Contains("no-pod"))
                return T("当前星球未找到打印舱或传送点。",
                    "No Printing Pod or teleporter found on the active planetoid.");
            if (low.Contains("no-selection"))
                return T("请先在游戏中点选一个目标（如科技或地块）。", "Please select a target in-game first.");
            if (low.Contains("protected-cell") || low.Contains("protected") || s.Contains("受保护"))
                return T("目标格受保护（如中子质或已有建筑），已自动跳过或拒绝操作。", "Target cell is protected (e.g. neutronium or building).");
            if (low.Contains("out-of-bounds"))
                return T("占地范围超出当前小行星边界，请换一个更靠内的位置。", "Footprint is outside the planetoid bounds. Pick a tile further inside.");
            if (low.Contains("no-dupes") || s.Contains("复制人"))
                return T("当前存档中未找到可操作的复制人。", "No active Duplicant found in this colony.");
            if (low.Contains("none") || low.Contains("not found") || low.Contains("no-geyser"))
                return T("当前视野或目标位置未找到可用对象。", "No matching object found at the target position.");
            if (low.Contains("timeout") || low.Contains("busy"))
                return T("游戏当前繁忙，请稍候再试。", "The game is busy right now. Please try again in a moment.");
            if (low.Contains("cursor") || s.Contains("鼠标"))
                return T("请将鼠标移动到游戏地图格上方后再试。", "Move the cursor over a valid map tile and try again.");
            if (low.Contains("screen-closed"))
                return T("打印舱选人界面未打开：请先激活打印舱并点击打开游戏内选人界面（或开局选人界面）后再写入。",
                    "Printing Pod selection screen is not open. Activate the Pod and open the selection screen first.");
            if (low.Contains("dlc3-inactive"))
                return T("当前存档未启用仿生增幅包（DLC3），无法生成仿生复制人。",
                    "Bionic Booster Pack (DLC3) is not active in this save.");
            if (low.Contains("model-mismatch"))
                return T("型号不匹配：普通复制人与仿生复制人不能互相套用模板。",
                    "Model mismatch: Standard and Bionic presets cannot be applied across types.");
            if (low.Contains("not-char-slot"))
                return T("所选槽位当前为补给包而非复制人，请改选「首个小人槽」或其他复制人槽位。",
                    "Selected slot is a care package, not a Duplicant. Choose Auto Slot or a Duplicant slot.");
            if (low.Contains("no-char-slot"))
                return T("当前打印舱没有可用的复制人槽位（全部为补给包）。",
                    "No Duplicant slot is available in the Printing Pod (care packages only).");
            if (low.Contains("not-staged"))
                return T("该槽位暂无暂存的新候选。",
                    "No staged candidate is pending in this slot.");
            if (low.Contains("readonly-unsupported"))
                return T("当前游戏版本暂不支持直接写入打印舱候选。",
                    "Writing Printing Pod candidates is not supported on this game build.");
            if (low.Contains("generate-failed"))
                return T("生成候选复制人失败，请重试。",
                    "Failed to generate candidate Duplicant. Please try again.");
            if (low.Contains("no-reshuffle"))
                return T("当前槽位不支持重抽。",
                    "This slot cannot be reshuffled.");
            if (low.Contains("bad-slot"))
                return T("所选打印舱槽位无效。",
                    "Invalid Printing Pod slot.");
            if (low.Contains("no-dupe") || low.Contains("bad-id"))
                return T("未找到目标复制人，请刷新列表后重试。",
                    "Target Duplicant not found. Refresh the list and try again.");
            if (s.StartsWith("ERR", StringComparison.OrdinalIgnoreCase))
            {
                string code = s.Substring(3).Trim();
                if (code.Length == 0) code = "unknown";
                return T("操作未生效（" + code + "），请检查当前界面状态后重试。",
                    "Action did not apply (" + code + "). Check game state and try again.");
            }
            return s;
        }
    }
}
