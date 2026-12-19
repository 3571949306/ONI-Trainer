using System;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        const int GUIDE_PAGE_COUNT = 5;

        bool _showGuide;
        int _guidePage;
        Rect _guideRect;
        Vector2 _guideScroll;

        void InitGuideRect(float vw, float vh)
        {
            float gw = Math.Min(560f, Math.Max(420f, vw - 40f));
            float gh = Math.Min(396f, Math.Max(310f, vh - 40f));
            float gx = ModStorage.GuideX >= 0f ? ModStorage.GuideX : Math.Max(16f, (vw - gw) * 0.5f);
            float gy = ModStorage.GuideY >= 0f ? ModStorage.GuideY : Math.Max(54f, (vh - gh) * 0.5f);
            _guideRect = new Rect(gx, gy, gw, gh);
        }

        public void OpenGuide(int page)
        {
            _guidePage = Math.Max(0, Math.Min(GUIDE_PAGE_COUNT - 1, page));
            _showGuide = true;
            _guideScroll = Vector2.zero;
        }

        void DrawGuideWindow(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("欢迎使用 ONI-Trainer 游戏助手", "Welcome to ONI-Trainer"), ModUiTheme.TitleStyle, GUILayout.ExpandWidth(true));
            GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "{0} / {1}", _guidePage + 1, GUIDE_PAGE_COUNT),
                ModUiTheme.BadgeOkStyle);
            if (GUILayout.Button("×", ModUiTheme.ChipOffStyle, GUILayout.Width(26f), GUILayout.Height(24f)))
                _showGuide = false;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            _guideScroll = GUILayout.BeginScrollView(_guideScroll, GUILayout.ExpandHeight(true));
            DrawGuidePageBody(_guidePage);
            GUILayout.EndScrollView();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUI.enabled = _guidePage > 0;
            if (GUILayout.Button(ModL10n.T("上一页", "Previous"), ModUiTheme.ButtonStyle, GUILayout.Width(82f)))
            {
                _guidePage--;
                _guideScroll = Vector2.zero;
            }
            GUI.enabled = _guidePage < GUIDE_PAGE_COUNT - 1;
            if (GUILayout.Button(ModL10n.T("下一页", "Next"), ModUiTheme.AccButtonStyle, GUILayout.Width(82f)))
            {
                _guidePage++;
                _guideScroll = Vector2.zero;
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("打开主面板", "Open Main Panel"), ModUiTheme.ButtonStyle))
            {
                _showMain = true;
            }
            if (GUILayout.Button(ModL10n.T("知道了，不再自动弹出", "Got It (Don't Show Again)"), ModUiTheme.AccButtonStyle))
            {
                ModStorage.GuideDismissed = true;
                ModStorage.Save();
                _showGuide = false;
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 28f));
        }

        void DrawGuidePageBody(int page)
        {
            switch (page)
            {
                case 0:
                    ModUiTheme.BeginCard(ModL10n.T("1 / 5 · 快速上手与操作方式", "1 / 5 · Quick Start & Window Controls"));
                    DrawGuideLine(ModL10n.T("• 顶部悬浮条：游戏启动后始终停靠在上方，可随时查看殖民地周期、人数、压力与士气，并一键切换 0.5× / 1× / 3× / 5× / 7× 速度。",
                        "• Top Quick Bar: Shows colony cycle, Duplicant count, stress, morale, and lets you toggle 0.5x / 1x / 3x / 5x / 7x speed at any time."));
                    DrawGuideLine(ModL10n.T("• 自由拖动与记忆：按住任意窗口标题栏或悬浮条左侧「⋮⋮」即可拖动位置，松手即自动保存，即使强关游戏也会记住上次位置。",
                        "• Drag & Remember Anywhere: Drag any window title bar or the left '⋮⋮' grip on the top bar. Positions save immediately and survive force-closing."));
                    DrawGuideLine(ModL10n.T("• 鼠标隔离：指针停在助手窗口上方时会自动屏蔽背后游戏点击与镜头缩放，不用担心误触建造或拆砖。",
                        "• Click-Through Protection: Hovering over any assistant window blocks clicks, scrolls, and hotkeys from hitting the game behind it."));
                    DrawGuideLine(ModL10n.T("• 常用快捷键：Alt+~ 或 F11 开关主面板，Alt+Z 展开快捷条，Alt+1/2/3 切倍速，F5 全科技，F6 技能点 +1，F7 技能全满，F8 光标刷资源。",
                        "• Default Hotkeys: Alt+~ or F11 toggles the main panel, Alt+Z expands the quick bar, Alt+1/2/3 sets speed, F5 unlocks research, F6/F7 edits skills, F8 spawns element."));
                    DrawGuideLine(ModL10n.T("• 成就与存档保护：使用修改不会破坏 Steam 成就；首次修改当前存档前会自动额外保存一份保护备份。",
                        "• Safe & Achievement-Friendly: Does not disable Steam achievements and automatically creates a colony backup before your first edit."));
                    ModUiTheme.EndCard();
                    break;

                case 1:
                    ModUiTheme.BeginCard(ModL10n.T("2 / 5 · 常用调节与复制人管理", "2 / 5 · Colony Cheats & Duplicant Editor"));
                    DrawGuideLine(ModL10n.T("• 科技与探索：一键解锁全部科技、单独解锁当前选中科技及前置、一键清除全部科技，并支持揭开全图迷雾与完成全间歇泉分析。",
                        "• Research & Exploration: Unlock all tech, unlock selected tech path, reset research, reveal the whole map, and analyze all geysers."));
                    DrawGuideLine(ModL10n.T("• 倍速与状态：支持 0.5×~7× 分档倍速滑块、打印舱冷却立即清零（可锁定）、全员零压力/锁定压力上限、超高士气与一键补满生命/体力/卡路里。",
                        "• Speed & Status: Set 0.5x–7x stepped speed slider, clear or lock Printing Pod cooldown, clear stress / cap stress, boost morale, and restore health/stamina/calories."));
                    DrawGuideLine(ModL10n.T("• 建造挖掘提速与生存锁：自定义建造与挖掘效率倍数，支持满体力、满氧气、满卡路里、满生命值、永不内急五项持续保护。",
                        "• Work Speed & Survival Locks: Multiplier for building/digging speed plus 5 continuous locks (stamina, oxygen, calories, health, bladder)."));
                    DrawGuideLine(ModL10n.T("• 复制人编辑器：按单个复制人或全体调整技能点、自定义 12 项基础属性数值、添加/移除特质，并支持仿生复制人。",
                        "• Duplicant Editor: Adjust skill points, edit all 12 core attributes, add or remove traits per Duplicant, including Bionic Duplicants."));
                    DrawGuideLine(ModL10n.T("• 打印舱重抽与模板：在游戏内预设「全能主力 / 基建 / 仿生」模板或自定义新模板，随时刷新打印舱候选并一键套用。",
                        "• Printing Pod Reroll & Presets: Save reusable Duplicant builds and reroll or apply them directly to Printing Pod candidates."));
                    ModUiTheme.EndCard();
                    break;

                case 2:
                    ModUiTheme.BeginCard(ModL10n.T("3 / 5 · 世界物质、管道与间歇泉改造", "3 / 5 · World Elements, Conduits & Geysers"));
                    DrawGuideLine(ModL10n.T("• 光标刷物质：内置全部气体/液体/固体清单，支持名称搜索与星标收藏；可自定义质量与温度在光标位置直接生成。",
                        "• Cursor Element Brush: Browse, search, and favorite all gases, liquids, and solids; spawn custom mass and temperature right under your cursor."));
                    DrawGuideLine(ModL10n.T("• 温度控制与抽真空：一键给鼠标周边格升/降温、大范围抽真空清理杂气，以及安全撤回上次地形写入。",
                        "• Temperature & Vacuum: Warm or cool tiles around the cursor, vacuum nearby gas pockets, or undo recent terrain spawns."));
                    DrawGuideLine(ModL10n.T("• 管道与轨道一键清空：分别清理气体管道、液体管道或运输轨道内的堵塞杂物，无需手动拆管。",
                        "• Conduit & Rail Cleanup: Instantly clear blocked gas pipes, liquid pipes, or conveyor rails without deconstructing anything."));
                    DrawGuideLine(ModL10n.T("• 间歇泉/火山改造：查看全星系所有泉眼与火山位置并一键跳转镜头；自由调整产率强度、单次喷发与活跃周期比例。",
                        "• Geyser & Volcano Tuner: Locate every geyser across all planetoids, jump camera there, and tune output strength and eruption/active cycles."));
                    DrawGuideLine(ModL10n.T("• 种类原位替换：在保留位置与分析状态的前提下，将任意喷泉或火山直接替换为所需类型（如低温蒸汽喷孔、金属火山等）。",
                        "• In-Place Type Swap: Convert any existing geyser or volcano into another geyser/volcano type right on the spot."));
                    ModUiTheme.EndCard();
                    break;

                case 3:
                    ModUiTheme.BeginCard(ModL10n.T("4 / 5 · 实时悬浮视窗与效率规则", "4 / 5 · Live Overlays & Logistics Rules"));
                    DrawGuideLine(ModL10n.T("• 5 个可独立开启与拖动的小视窗：增强悬停信息卡（物质/房间/病菌/辐射/逻辑信号/库存）、间歇泉周期提示、实时气体分布图、元素地图与自动化信号网视图。",
                        "• 5 Movable HUD Overlays: Enhanced Hover Info Card, Geyser Countdown, Live Gas Map, Element Map, and Automation Signal Map."));
                    DrawGuideLine(ModL10n.T("• 视窗交互：气体/地图/信号浮窗支持滚轮缩放、左键拖动画布、悬停读取详细温压与元件，双击直接定位游戏镜头，支持导出高清 PNG 图片。",
                        "• Interactive Maps: Zoom with wheel, drag to pan, inspect per-tile temperature/pressure/elements, double-click to focus camera, and export PNGs."));
                    DrawGuideLine(ModL10n.T("• 禁止手动搬运（智能机械臂专属）：可按建筑分类或全选限制仅允许自动清扫器供料，并保护紧急建筑或取消现存手工搬运任务。",
                        "• No Manual Delivery: Restrict selected buildings to Auto-Sweeper delivery only, with urgent-priority override and active errand cleanup."));
                    DrawGuideLine(ModL10n.T("• 高效补给阈值：自定义再补给占比与优先度加成，合并重复小额搬运，减少复制人频繁跑零工。",
                        "• Efficient Supply: Configure refill thresholds, hysteresis, priority boosts, and merge small duplicate errands."));
                    DrawGuideLine(ModL10n.T("• 研究队列：支持互动科技树规划多套研发方案，开启后进入新存档自动按计划推进。",
                        "• Research Queue: Design multiple plans on the interactive tech tree and auto-advance them on new saves."));
                    ModUiTheme.EndCard();
                    break;

                default:
                    ModUiTheme.BeginCard(ModL10n.T("5 / 5 · 存档快照、体检诊断与种子预览", "5 / 5 · Snapshots, Diagnostics & Seed Explorer"));
                    DrawGuideLine(ModL10n.T("• 一键存档快照：点击创建命名快照，随时快速备份，最多保留 10 份并支持随时恢复（恢复前也会自动留存一份保障）。",
                        "• Instant Save Snapshots: Create labeled colony backups anytime and restore safely (up to 10 kept, with pre-restore safety copy)."));
                    DrawGuideLine(ModL10n.T("• 地上杂物合并 & 殖民地体检：一键合并同类散落物大幅减卡顿，快速统计温度、气压与电力安全诊断报告。",
                        "• Debris Merge & Colony Check: Stack loose ground items by planetoid to boost FPS and review temperature/pressure/colony health."));
                    DrawGuideLine(ModL10n.T("• 完整种子预览（主菜单与存档内均可使用）：输入小行星与随机种子即可生成全图元素与特殊地形预览、资源总量清单与星图总览。",
                        "• Full Seed Explorer (Main Menu & In-Save): Preview full worldgen terrain, resource totals, traits, geysers, and starmap for any cluster & seed."));
                    DrawGuideLine(ModL10n.T("• 自动筛种与收藏库：设置「必须包含 / 排除」的世界特质词条后逐个搜索理想开局种子，命中后可收藏保存并写明备注。",
                        "• Auto Seed Finder & Favorites: Filter seeds by required or banned world traits, inspect results visually, and save favorite seeds with notes."));
                    DrawGuideLine(ModL10n.T("• 提示：随时可在主面板右上角「？」或「设置」页面重新打开本引导窗口。",
                        "• Tip: You can reopen this guide anytime via the '?' button on the main panel or in Settings."));
                    ModUiTheme.EndCard();
                    break;
            }
        }

        static void DrawGuideLine(string text)
        {
            GUILayout.Label(text, ModUiTheme.LabelStyle);
            GUILayout.Space(4f);
        }
    }
}
