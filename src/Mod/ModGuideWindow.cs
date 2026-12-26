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
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("欢迎使用 ONI-Trainer 游戏助手", "Welcome to ONI-Trainer"),
                string.Format(CultureInfo.InvariantCulture, "{0} / {1}", _guidePage + 1, GUIDE_PAGE_COUNT),
                false, ref _guideShaded, out closed);
            if (closed) { _showGuide = false; return; }
            if (_guideShaded) return;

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
        }

        void DrawGuidePageBody(int page)
        {
            switch (page)
            {
                case 0:
                    ModUiTheme.BeginCard(ModL10n.T("【提醒】初次使用提醒 · 快捷键冲突说明", "[Notice] First-Use · Hotkey Conflicts"));
                    DrawGuideLine(ModL10n.T("本 Mod 默认快捷键 F5–F11 会与游戏原版按键冲突（例如 F8 装饰度概览、F9 温度概览等）。请选择一种处理方式：",
                        "Default Mod hotkeys (F5–F11) conflict with vanilla game overlays (e.g. F8 Decor, F9 Temperature). Choose how you'd like to handle it:"));
                    DrawGuideLine(ModL10n.T("• 方案一：保留默认快捷键，并开启「屏蔽与默认快捷键冲突的游戏原版快捷键」（仅屏蔽冲突的 F5–F11，不影响 F1–F4、Space、Tab、WASD）。\n• 方案二：前往「设置」自定义或清除不需要的 Mod 快捷键。",
                        "• Option A: Keep defaults and enable 'Block conflicting vanilla hotkeys' (only blocks conflicting F5–F11; F1–F4, Space, Tab, and WASD stay untouched).\n• Option B: Open Settings to rebind or clear Mod hotkeys."));
                    GUILayout.Space(4f);
                    GUILayout.BeginHorizontal();
                    string blkBtnTxt = ModStorage.BlockConflictingGameHotkeys
                        ? ModL10n.T("✓ 已开启屏蔽冲突原版键", "✓ Blocking Conflicting Keys")
                        : ModL10n.T("一键开启屏蔽冲突原版键", "Enable Conflict Blocking");
                    if (GUILayout.Button(blkBtnTxt, ModStorage.BlockConflictingGameHotkeys ? ModUiTheme.ChipOnStyle : ModUiTheme.AccButtonStyle))
                    {
                        ModStorage.BlockConflictingGameHotkeys = !ModStorage.BlockConflictingGameHotkeys;
                        ModStorage.Save();
                    }
                    if (GUILayout.Button(ModL10n.T("前往设置自定义快捷键", "Open Hotkey Settings"), ModUiTheme.ButtonStyle))
                    {
                        OpenFloatingWindow(WIN_SETTINGS);
                    }
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    ModUiTheme.EndCard();

                    ModUiTheme.BeginCard(ModL10n.T("1 / 5 · 全新桌面级悬浮窗与快捷条", "1 / 5 · EXE-Style Floating Shell & Quick Bar"));
                    DrawGuideLine(ModL10n.T("• 顶部快捷浮动窗口与小悬浮图标：顶部小信息条显示当前存档状态（周期、人数、压力、士气）并提供「打开主窗口」按钮；如果在设置中关闭「顶部快捷浮动窗口」，关闭主窗口后屏幕会保留一个可拖动的小悬浮图标，点击即可重新打开主窗口。",
                        "• Top Quick Floating Bar & Mini Icon: The compact bar shows colony status (cycle, Dupes, stress, morale) and an Open Panel button. If you turn off Top Quick Floating Bar in Settings, closing the main window leaves a small draggable floating icon to reopen it."));
                    DrawGuideLine(ModL10n.T("• 五页签主面板与执行记录：采用与 EXE 版一致的五大分区（常用基础 / 复制人 / 物质与世界 / 工具与存档 / 实用辅助），底部带可折叠实时执行记录（支持导出与清空）。",
                        "• 5-Tab Main Window & Log Bar: Mirrors the EXE layout (Common / Dupes / World / Tools / Utility) with a collapsible bottom activity log (export & clear supported)."));
                    DrawGuideLine(ModL10n.T("• 拖动、卷起 [−] 与缩放 [◢]：独立子浮窗支持标题栏拖动、右上角 [−] 卷起成标题条（下方自动点击穿透），主窗/科技树/种子筛选/地图浮窗支持右下角自由缩放。",
                        "• Drag, Shade [−] & Resize [◢]: Drag any title bar, roll pop-out windows up to a thin bar with [−] (click-through below), and resize main, tech tree, seed finder, and map overlays."));
                    DrawGuideLine(ModL10n.T("• 快捷键与鼠标隔离：Alt+~ 开关主窗、Alt+Z 开关顶部快捷栏，这两项始终可用。默认 F11 也可开关主窗，F5 全科技，F6/F7 技能，F8 刷元素，F9 选中科技，F10 单人技能；可在右上「设置」改成任意键，或清除不用的键位。",
                        "• Hotkeys & Input Guard: Alt+~ toggles the main window and Alt+Z toggles the top HUD; both always work. Default F11 also toggles the panel, F5 tech, F6/F7 skills, F8 spawn, F9 selected tech, F10 Dupe skills. Rebind any of these in Settings, or clear keys you do not need."));
                    DrawGuideLine(ModL10n.T("• 双运行时与存档保护：兼容原版 Unity Mono 与 OniMoono (.NET 10)，首次修改前自动备份存档（注：启用 Mod 会禁用成就；如需保留成就请使用独立 EXE 版）。",
                        "• Dual-Runtime & Auto-Backup: Works on Unity Mono and OniMoono (.NET 10) with auto colony backup (Note: enabling Mods disables achievements; use standalone EXE to keep achievements)."));
                    ModUiTheme.EndCard();
                    break;

                case 1:
                    ModUiTheme.BeginCard(ModL10n.T("2 / 5 · 常用调节与复制人管理", "2 / 5 · Colony Cheats & Duplicant Editor"));
                    DrawGuideLine(ModL10n.T("• 科技与探索：一键解锁全部科技、单独解锁当前选中科技及前置、一键清除全部科技，并支持揭开全图迷雾与完成全间歇泉分析。",
                        "• Research & Exploration: Unlock all tech, unlock selected tech path, reset research, reveal the whole map, and analyze all geysers."));
                    DrawGuideLine(ModL10n.T("• 倍速与状态：支持 1×~12× 分档倍速滑块、打印舱冷却立即清零（可锁定）、全员零压力/锁定压力上限、超高士气与一键补满生命/体力/卡路里。",
                        "• Speed & Status: Set 1x–12x stepped speed slider, clear or lock Printing Pod cooldown, clear stress / cap stress, boost morale, and restore health/stamina/calories."));
                    DrawGuideLine(ModL10n.T("• 建造挖掘提速与复制人保护：支持防活埋脱困、防淹死/窒息、防困死回城、防烫冻免死四项智能防死救援，以及五项生存状态持续锁。",
                        "• Work Speed & Duplicant Protection: Multiplier for building/digging speed, 4 smart anti-death rescues (burial, drowning, trapped, thermal/hazard), and 5 continuous vital locks."));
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
                    DrawGuideLine(ModL10n.T("• 管道与轨道一键清空：分别清理气体管道、液体管道或运输轨道内的堵塞残留，无需手动拆管。",
                        "• Conduit & Rail Cleanup: Instantly clear blocked gas pipes, liquid pipes, or conveyor rails without deconstructing anything."));
                    DrawGuideLine(ModL10n.T("• 间歇泉/火山改造：查看全星系所有泉眼与火山位置并一键跳转镜头；自由调整产率强度、单次喷发与活跃周期比例。",
                        "• Geyser & Volcano Tuner: Locate every geyser across all planetoids, jump camera there, and tune output strength and eruption/active cycles."));
                    DrawGuideLine(ModL10n.T("• 种类原位替换：在保留位置与分析状态的前提下，将任意喷泉或火山直接替换为所需类型（如低温蒸汽喷孔、金属火山等）。",
                        "• In-Place Type Swap: Convert any existing geyser or volcano into another geyser/volcano type right on the spot."));
                    ModUiTheme.EndCard();
                    break;

                case 3:
                    ModUiTheme.BeginCard(ModL10n.T("4 / 5 · 10 项实用辅助独立悬浮窗", "4 / 5 · 10 Pop-Out Utility Windows"));
                    DrawGuideLine(ModL10n.T("• 科研与喷泉：研究计划（互动科技树 + 路线管理双视图、预案/存档隔离后台推进）与喷泉倒计时提示窗。",
                        "• Research & Geysers: Visual tech tree + route manager (preset or per-save auto-queue) and live geyser countdown overlay."));
                    DrawGuideLine(ModL10n.T("• 高效补给：内置「原版省跑腿 / 高效物流 / 超级后勤 / 自动传送补料」四档一键方案、自动清扫器与搬运负重强化、缺料雷达及可选的库存传送补满。",
                        "• Efficient Supply v2 & Magic Mode: 4 one-click logistics modes (Eco / Fast / Super / Magic), Auto-Sweeper & carry boosts, shortage radar, and optional teleport/spawn refill."));
                    DrawGuideLine(ModL10n.T("• 禁止人力运送与打印舱：41 种预设建筑白名单/黑名单、开舱自动套用模板（支持属性范围随机）及三步隔离重抽候选小人/补给包。",
                        "• No Manual Delivery & Printing Pod: 41 preset buildings with allowlist/blocklist, auto-apply Dupe templates (with Min-Max rolls), and 3-step staged reroll."));
                    DrawGuideLine(ModL10n.T("• 4 大只读地图浮窗：增强悬停信息卡、气体分布视图（元素/气压/温度/氧气）、实时元素地图（透视迷雾/复制人/泉标）与自动化信号视图。",
                        "• 4 Live Read-Only Overlays: Hover Info Card, Gas Distribution Map (element/pressure/temp/O2), Live Element Map (fog reveal & markers), and Automation Signal Map."));
                    DrawGuideLine(ModL10n.T("• 互动体验：地图与信号浮窗支持滚轮缩放、左键平移、双击定位镜头、导出高清 PNG 及右下角自由拉伸窗口大小。",
                        "• Interactive Controls: Wheel zoom, drag pan, double-click camera jump, PNG export, and resizable window corners."));
                    ModUiTheme.EndCard();
                    break;

                default:
                    ModUiTheme.BeginCard(ModL10n.T("5 / 5 · 存档快照、卡顿诊断与种子预览", "5 / 5 · Snapshots, Diagnostics & Seed Explorer"));
                    DrawGuideLine(ModL10n.T("• 一键存档快照：点击创建命名快照，随时快速备份，最多保留 10 份并支持随时恢复（恢复前也会自动留存一份保障）。",
                        "• Instant Save Snapshots: Create labeled colony backups anytime and restore safely (up to 10 kept, with pre-restore safety copy)."));
                    DrawGuideLine(ModL10n.T("• 地面碎片合并 & 殖民地诊断：一键合并同格地面碎片大幅减卡顿，快速统计碎片、小动物与管道负载诊断报告。",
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
