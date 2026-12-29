using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModElementRow
        {
            public int Hash;
            public string IdName = "";
            public int State; // 1=Gas, 2=Liquid, 3=Solid
            public float MaxMass;
            public float DefMass;
            public float DefTempC = 20f;
            public bool HasLowTemp;
            public float LowTempC;
            public bool HasHighTemp;
            public float HighTempC;
            public string MatCat = "";
            public readonly HashSet<string> Uses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public string UsesDisplay = "";
            public string Name = "";
        }

        sealed class ModGeyserRow
        {
            public int InstId;
            public int WorldId;
            public string WorldName = "";
            public int X, Y;
            public string PrefabId = "";
            public string RawTypeId = "";
            public string Category = "";
            public string DisplayName = "";
            public bool Studied;
            public float AvgGps, EmitGps, TempC, EruptSec, IdleSec, ActiveCycles, DormantCycles;
            public int Grade;
            public float Percentile;
            public float RateRoll, IterLenRoll, IterPctRoll, YearLenRoll, YearPctRoll;
            public float MinAvgGps, MaxAvgGps;
            public float MinRateKgCycle = 1000f, MaxRateKgCycle = 2000f;
            public float MinYearPct = 0.4f, MaxYearPct = 0.8f;
            public float MinIterPct = 0.1f, MaxIterPct = 0.9f;
            public float MinIterLenSec = 60f, MaxIterLenSec = 1140f;
            public float MinYearLenSec = 15000f, MaxYearLenSec = 135000f;
        }

        sealed class ModGeyserCatalogItem
        {
            public string PrefabId = "";
            public string RawTypeId = "";
            public string Category = "";
            public string DisplayName = "";
            public float TempC, MinAvgGps, MaxAvgGps;
        }

        readonly List<ModElementRow> _elements = new List<ModElementRow>();
        int _elemPrimaryTab; // 0=solid, 1=liquid, 2=gas, 3=critter
        string _elemSubUse = "all";
        bool _elemOnlyFav;
        bool _showElemBrowserGuide;
        bool _worldTargetIsSpawn;
        string _elemFilter = "";
        int _selElemHash = -1528777920; // Oxygen default
        string _selElemName = "";
        int _selElemState = 1;
        float _selElemLowC = -183f;
        float _selElemHighC = 9999f;
        bool _selElemHasLow = true;
        bool _selElemHasHigh;
        float _selElemMaxMass = 20f;
        float _selElemDefMass = 2f;
        float _selElemDefTempC = 20f;
        int _favCycleIdx;
        string _spawnMassInput = "2";
        string _spawnTempInput = "20";
        string _spawnEntityTempInput = "20";
        string _deltaTempInput = "20";
        bool _solidForceOverwrite;
        int _undoCount;
        string _undoLabel = "";
        Vector2 _tabWorldScroll, _elemListScroll, _quickBarScroll, _geyserListScroll, _geyserCatScroll;

        readonly List<ModGeyserRow> _geysers = new List<ModGeyserRow>();
        readonly List<ModGeyserCatalogItem> _geyserCatalog = new List<ModGeyserCatalogItem>();
        int _selGeyserInstId;
        int _geyserWorldFilter = -1; // -1 = all
        string _geyserCatFilter = "all";
        string _geyserCatSearch = "";
        float _gRollRate = 0.5f, _gRollIL = 0.5f, _gRollIP = 0.5f, _gRollYL = 0.5f, _gRollYP = 0.5f;
        bool _gKeepStudied = true;
        bool _gSpawnPlaceBase = true;
        float _gDeleteConfirmUntil;
        int _gDeleteConfirmId;

        sealed class ModSpawnRow
        {
            public string Kind = "";   // egg / baby / adult / item
            public string Id = "";
            public string Name = "";
            public string Link = "";
            public string Species = "";
            public float DefaultTempC = 20f;
            public float ComfortMinC = float.NaN;
            public float ComfortMaxC = float.NaN;
            public readonly HashSet<string> SubTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        readonly List<ModSpawnRow> _spawnRows = new List<ModSpawnRow>();
        int _spawnKindTab; // 0=all, 1=egg, 2=baby, 3=adult, 4=item
        string _spawnFilter = "";
        string _selSpawnId = "";
        string _spawnCountInput = "1";
        int _spawnTargetMode; // 0=camera, 1=pod, 2=cursor, 3=manual
        bool _spawnTame;
        string _spawnXInput = "0";
        string _spawnYInput = "0";
        int _spawnLastX = -1;
        int _spawnLastY = -1;
        Vector2 _spawnListScroll;
        int _spawnUndoCount;
        int _spawnUndoLast;

        // ==================== TAB 3: 物质与世界 (EXE MainForm Tab 3 Parity) ====================

        void DrawTabWorldAndGeysers()
        {
            _tabWorldScroll = GUILayout.BeginScrollView(_tabWorldScroll);
            GUI.enabled = _inSave;
            EnsureElementsLoaded();
            if (string.IsNullOrEmpty(_selElemName)) _selElemName = ModL10n.T("氧气", "Oxygen");

            // Card 1: 统一目标格写入（元素 / 小动物与蛋 / 数据磁盘）
            ModUiTheme.BeginCard(ModL10n.T("目标格写入（元素 / 小动物与蛋 / 数据磁盘）", "Tile Spawner (Elements / Critters & Eggs / Data Banks)"));
            if (_inSave && _spawnRows.Count == 0 && _worldTargetIsSpawn) RefreshSpawnCatalog();
            ModSpawnRow activeSpawn = _worldTargetIsSpawn ? FindSpawnRow(_selSpawnId) : null;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("选择物质 / 生物…", "Browse Matter / Critters…"), ModUiTheme.ButtonStyle, GUILayout.Width(156f), GUILayout.Height(26f)))
                OpenFloatingWindow(WIN_ELEMPICKER);

            if (_worldTargetIsSpawn && activeSpawn != null)
            {
                ModUiTheme.DrawBadge("[" + SpawnKindLabel(activeSpawn.Kind) + "] " + activeSpawn.Name, 1, GUILayout.Width(186f), GUILayout.Height(24f));
                string spMeta = ModL10n.F("默认温度：{0:0.#}℃", "Default: {0:0.#}°C", activeSpawn.DefaultTempC);
                if (!float.IsNaN(activeSpawn.ComfortMinC) && !float.IsNaN(activeSpawn.ComfortMaxC))
                    spMeta += ModL10n.F(" · 舒适：{0:0.#}~{1:0.#}℃", " · Comfort: {0:0.#}~{1:0.#}°C", activeSpawn.ComfortMinC, activeSpawn.ComfortMaxC);
                GUILayout.Label(spMeta, ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
            }
            else
            {
                string curStateLbl = ElemStateLabel(_selElemState);
                ModUiTheme.DrawBadge(_selElemName + " [" + curStateLbl + "]", 1, GUILayout.Width(172f), GUILayout.Height(24f));
                string phTxt = FormatPhaseRange(_selElemHasLow, _selElemLowC, _selElemHasHigh, _selElemHighC);
                GUILayout.Label(ModL10n.F("相变：{0} · 建议上限：{1:0.#} kg", "Phase: {0} · Max: {1:0.#} kg", phTxt, _selElemMaxMass),
                    ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (_worldTargetIsSpawn && activeSpawn != null)
            {
                bool spIsItem = (activeSpawn.Kind == "item");
                bool spIsCreature = (activeSpawn.Kind == "baby" || activeSpawn.Kind == "adult");
                float maxCnt = spIsItem ? 500f : 20f;
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("数量", "Count"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnCountInput, 1f, maxCnt, spIsItem ? 10f : 1f, "0", 52f);
                GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnEntityTempInput, -271f, 9726f, 5f, "0.#", 52f);
                GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
                if (spIsCreature)
                    _spawnTame = ModUiTheme.DrawCheck(_spawnTame, ModL10n.T("驯化", "Tamed"), GUILayout.Width(54f));
                if (GUILayout.Button(ModL10n.T("生成到目标格", "Spawn Target"), ModUiTheme.AccButtonStyle, GUILayout.Height(28f), GUILayout.Width(124f)))
                    DoSpawnCreature();
                if (GUILayout.Button(ModL10n.T("撤销生成", "Undo"), ModUiTheme.ButtonStyle, GUILayout.Height(28f), GUILayout.Width(74f)))
                    DoSpawnCreatureUndo();
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();

                GUILayout.Space(3f);
                GUILayout.BeginHorizontal();
                string[] tModes = new string[]
                {
                    ModL10n.T("选中格（虚线框）", "Selected Tile"),
                    ModL10n.T("镜头中心", "Camera"),
                    ModL10n.T("打印舱旁", "Printing Pod"),
                    ModL10n.T("指定坐标", "Coords")
                };
                _spawnTargetMode = ModUiTheme.DrawPillTabs(_spawnTargetMode, tModes, 22f);
                if (_spawnTargetMode == 3)
                {
                    GUILayout.Label("X", ModUiTheme.SubLabelStyle, GUILayout.Width(14f));
                    ModUiTheme.DrawNumStepper(ref _spawnXInput, 0f, 4096f, 1f, "0", 48f);
                    GUILayout.Label("Y", ModUiTheme.SubLabelStyle, GUILayout.Width(14f));
                    ModUiTheme.DrawNumStepper(ref _spawnYInput, 0f, 4096f, 1f, "0", 48f);
                }
                if (_spawnLastX >= 0 && _spawnLastY >= 0 && GUILayout.Button(ModL10n.F("定位({0},{1})", "Go({0},{1})", _spawnLastX, _spawnLastY), ModUiTheme.ChipOffStyle, GUILayout.Width(88f)))
                {
                    string fp, fe;
                    ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1}", _spawnLastX, _spawnLastY), out fp, out fe);
                }
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("质量", "Mass"), ModUiTheme.BoldLabelStyle, GUILayout.Width(38f));
                ModUiTheme.DrawNumStepper(ref _spawnMassInput, 0.01f, 100000f, _selElemState == 1 ? 1f : 50f, "0.##", 64f);
                GUILayout.Label("kg", ModUiTheme.SubLabelStyle, GUILayout.Width(22f));
                GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(38f));
                ModUiTheme.DrawNumStepper(ref _spawnTempInput, -273f, 9726f, 5f, "0.#", 56f);
                GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(22f));
                if (GUILayout.Button(ModL10n.F(_selElemState == 3 ? "生成固体块 [{0}]" : "写入目标格 [{0}]",
                    _selElemState == 3 ? "Spawn Solid [{0}]" : "Spawn Tile [{0}]", ModStorage.HkSpawnCursor),
                    ModUiTheme.AccButtonStyle, GUILayout.Height(28f), GUILayout.Width(154f)))
                    DoSpawnSelectedElementAtCursor();
                _solidForceOverwrite = ModUiTheme.DrawCheck(_solidForceOverwrite,
                    ModL10n.T("覆盖固体砖(保建筑/中子质)", "Overwrite solids"), GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6f);
            DrawQuickBarRow();
            ModUiTheme.EndCard();

            GUILayout.Space(4f);

            // Card 2: 格子微调、管道清杂与撤销
            ModUiTheme.BeginCard(ModL10n.T("格子微调、管道清杂与撤销", "Tile Tuning, Conduit Cleanup & Undo"));
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("调温增量℃", "Delta °C"), ModUiTheme.BoldLabelStyle, GUILayout.Width(72f));
            ModUiTheme.DrawNumStepper(ref _deltaTempInput, 1f, 500f, 5f, "0.#", 50f);
            if (GUILayout.Button(ModL10n.T("升温 (+Δ)", "Heat (+Δ)"), ModUiTheme.ButtonStyle)) DoCellTemp(false);
            if (GUILayout.Button(ModL10n.T("降温 (-Δ)", "Cool (-Δ)"), ModUiTheme.ButtonStyle)) DoCellTemp(true);
            if (GUILayout.Button(ModL10n.T("单格抽真空", "Vac 1×1"), ModUiTheme.ButtonStyle)) DoCellVac(0);
            if (GUILayout.Button(ModL10n.T("3×3 抽真空", "Vac 3×3"), ModUiTheme.ButtonStyle)) DoCellVac(1);
            if (GUILayout.Button(ModL10n.T("5×5 抽真空", "Vac 5×5"), ModUiTheme.ButtonStyle)) DoCellVac(2);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("抽空单格管道", "Empty Tile Pipe"), ModUiTheme.ChipOffStyle)) DoConduitVac("both");
            if (GUILayout.Button(ModL10n.T("清液管", "Clear Liq"), ModUiTheme.ChipOffStyle)) DoConduitVac("liquid");
            if (GUILayout.Button(ModL10n.T("清气管", "Clear Gas"), ModUiTheme.ChipOffStyle)) DoConduitVac("gas");
            if (GUILayout.Button(ModL10n.T("清理连通段杂质", "Clear Mixed"), ModUiTheme.ChipOffStyle)) DoConduitVac("mixed");
            if (GUILayout.Button(ModL10n.T("抽空整段管道", "Empty Segment"), ModUiTheme.ChipOffStyle)) DoConduitVac("segment");
            if (GUILayout.Button(ModL10n.T("撤销操作", "Undo"), ModUiTheme.AccButtonStyle, GUILayout.Width(82f))) DoCellUndo();
            string undoTxt = _undoCount > 0
                ? ModL10n.F("可撤销 {0} 步", "{0} step(s)", _undoCount) + (string.IsNullOrEmpty(_undoLabel) ? "" : (": " + _undoLabel))
                : ModL10n.T("暂无可撤销", "No undo");
            ModUiTheme.DrawBadge(undoTxt, _undoCount > 0 ? 1 : 0, GUILayout.Width(148f));
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUILayout.Space(4f);

            // Card 3: 间歇泉与火山改造
            ModUiTheme.BeginCard(ModL10n.T("间歇泉与火山改造", "Geyser & Volcano Tuning"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("间歇泉 / 火山编辑器…", "Geyser & Volcano Editor…"), ModUiTheme.AccButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_GEYSEREDIT);
            if (GUILayout.Button(ModL10n.T("分析全部间歇泉 / 火山", "Analyze All Geysers"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                DoStudyAllGeysers();
            if (GUILayout.Button(ModL10n.T("开启喷泉周期浮窗", "Open Geyser Timer HUD"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_GEYSER);
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("支持按小行星与分类筛选、S/A/B/C 评级、5 项滑块实时产率公式预览、原位更换种类及镜头跳转。",
                "Filter by planetoid/category, view S/A/B/C grades, tune 5 sliders with live output preview, swap types in-place, and jump camera."), ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            GUI.enabled = true;
            GUILayout.EndScrollView();
        }

        void DrawQuickBarRow()
        {
            if (ModStorage.QuickSlots.Count == 0) ModStorage.ResetDefaultQuickSlots();
            int count = Math.Min(ModStorage.QuickSlots.Count, ModStorage.MaxQuickSlots);
            float avail = Math.Max(420f, _mainRect.width - 56f);
            float lblW = 34f;
            float cfgW = 84f;
            float favW = 92f;
            float slotsAreaW = Math.Max(200f, avail - lblW - cfgW - favW - 18f);
            float slotW = count > 0 ? (float)Math.Floor(slotsAreaW / count) - 4f : 60f;
            if (slotW < 42f) slotW = 42f;
            if (slotW > 110f) slotW = 110f;

            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("快捷", "Quick"), ModUiTheme.SubLabelStyle, GUILayout.Width(lblW));
            for (int i = 0; i < count; i++)
            {
                ModStorage.ModQuickSlot qs = ModStorage.QuickSlots[i];
                if (qs == null) continue;
                string txt = string.IsNullOrEmpty(qs.Label) ? qs.Key : qs.Label;
                if (GUILayout.Button(txt, ModUiTheme.QuickSlotStyle, GUILayout.Width(slotW), GUILayout.Height(24f)))
                    ApplyQuickSlot(qs);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("自定义快捷", "Customize"), ModUiTheme.QuickSlotStyle, GUILayout.Width(cfgW), GUILayout.Height(24f)))
                OpenFloatingWindow(WIN_QUICKBAR);
            if (GUILayout.Button(ModL10n.T("★ 收藏循环", "★ Cycle Fav"), ModUiTheme.ChipOnStyle, GUILayout.Width(favW), GUILayout.Height(24f)))
                CycleFavoriteElementMod();
            GUILayout.EndHorizontal();
        }

        void ApplyQuickSlot(ModStorage.ModQuickSlot qs)
        {
            if (qs == null) return;
            if (qs.Kind == "spawn")
            {
                if (_spawnRows.Count == 0 && _inSave) RefreshSpawnCatalog();
                ModSpawnRow row = FindSpawnRow(qs.Key);
                if (row != null)
                {
                    SelectSpawnRow(row);
                    _spawnCountInput = Math.Max(1f, qs.MassOrCount).ToString("0", CultureInfo.InvariantCulture);
                    _spawnEntityTempInput = qs.TempC.ToString("0.#", CultureInfo.InvariantCulture);
                    Log(ModL10n.F("[提示] 已切换快捷生物：{0} (×{1}, {2:0.#}℃)", "[Preset] Critter: {0} (×{1}, {2:0.#}°C)",
                        row.Name, _spawnCountInput, qs.TempC), false);
                }
                else
                {
                    Log(ModL10n.F("[提示] 未找到快捷对象：{0}", "[Info] Quick entry not found: {0}", qs.Label), false);
                }
                return;
            }
            EnsureElementsLoaded();
            ModElementRow match = null;
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if ((!string.IsNullOrEmpty(el.IdName) && string.Equals(el.IdName, qs.Key, StringComparison.OrdinalIgnoreCase))
                    || string.Equals(el.Name, qs.Key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(el.Name, qs.Label, StringComparison.OrdinalIgnoreCase))
                {
                    match = el;
                    break;
                }
            }
            if (match != null)
            {
                _worldTargetIsSpawn = false;
                SelectElementRow(match);
                _spawnMassInput = qs.MassOrCount.ToString("0.##", CultureInfo.InvariantCulture);
                _spawnTempInput = qs.TempC.ToString("0.#", CultureInfo.InvariantCulture);
                Log(ModL10n.F("[提示] 已切换快捷元素：{0} ({1} kg, {2:0.#}℃)", "[Preset] Element: {0} ({1} kg, {2:0.#}°C)",
                    match.Name, _spawnMassInput, qs.TempC), false);
            }
            else
            {
                ApplyElemPresetMod(qs.Label, qs.Key, qs.MassOrCount, qs.TempC);
            }
        }

        // ==================== POP-OUT: WIN_ELEMPICKER (Unified 2-Column Matter & Critter Browser) ====================

        void DrawElemPickerWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("物质与生物浏览器", "Matter & Critter Browser"),
                ModL10n.F("元素 {0} · 生物/物品 {1}", "Elements {0} · Critters/Items {1}", _elements.Count, _spawnRows.Count),
                false, ref _elemPickerShaded, out closed);
            if (closed) { _showElemPicker = false; return; }
            if (_elemPickerShaded) return;

            EnsureElementsLoaded();
            if (_inSave && _spawnRows.Count == 0) RefreshSpawnCatalog();

            // First-open tutorial notice
            if (!ModStorage.ElemBrowserGuideDismissed || _showElemBrowserGuide)
            {
                ModUiTheme.BeginCard(ModL10n.T("【提示】使用提示 · 物质与生物浏览器", "[Tips] Matter & Critter Browser"));
                GUILayout.Label(ModL10n.T(
                    "• 左侧选择大类：固体 / 液体 / 气体 / 生物；右侧列表已按名称、相变温度、建议最大质量、用途标签严格对齐。\n" +
                    "• 用途标签可多选重叠（例如某固体同时可做燃料与建筑材料），均基于游戏内真实属性与配方自动识别。\n" +
                    "• 「建议最大质量」来自游戏原生元素上限，可作为单格刷入时的参考；点击「套用推荐值」可一键填入推荐质量与温度。\n" +
                    "• 数据磁盘已归入「固体」分类（单堆最多 500）；生物页包含蛋 / 幼崽 / 成体，均支持自定义生成温度（默认写入左键选中的白色虚线框格）。",
                    "• Choose a primary category on the left (Solid / Liquid / Gas / Critter); rows are strictly aligned by name, phase temp, max mass, and tags.\n" +
                    "• Sub-category tags are non-exclusive and derived from real game categories, tags, and cooking recipes.\n" +
                    "• Suggested max mass comes from the game's native element limit; click 'Use Defaults' to fill recommended mass & temperature.\n" +
                    "• Data Banks are listed under Solid (stack up to 500); Critters tab contains Eggs, Babies, and Adults with custom spawn temperature (defaults to dashed-box tile)."),
                    ModUiTheme.SubLabelStyle);
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (!ModStorage.ElemBrowserGuideDismissed)
                {
                    if (GUILayout.Button(ModL10n.T("知道了，不再自动提示", "Got It (Don't Show Again)"), ModUiTheme.AccButtonStyle, GUILayout.Width(172f)))
                    {
                        ModStorage.ElemBrowserGuideDismissed = true;
                        ModStorage.Save();
                        _showElemBrowserGuide = false;
                    }
                }
                else
                {
                    if (GUILayout.Button(ModL10n.T("收起提示", "Hide Tips"), ModUiTheme.ButtonStyle, GUILayout.Width(86f)))
                        _showElemBrowserGuide = false;
                }
                GUILayout.EndHorizontal();
                ModUiTheme.EndCard();
            }

            // Count per primary category (Data Bank items live under Solid and also Items)
            int nSolid = 0, nLiq = 0, nGas = 0, nSolidItems = 0, nCritters = 0, nSeeds = 0, nItems = 0;
            for (int i = 0; i < _elements.Count; i++)
            {
                int st = _elements[i].State;
                if (st == 3) nSolid++;
                else if (st == 2) nLiq++;
                else if (st == 1) nGas++;
            }
            for (int i = 0; i < _spawnRows.Count; i++)
            {
                ModSpawnRow sr = _spawnRows[i];
                if (sr.Kind == "seed") nSeeds++;
                else if (sr.Kind == "item")
                {
                    nItems++;
                    if (sr.SubTags.Contains("solid_item")) nSolidItems++;
                }
                else nCritters++;
            }

            // Main 2-column area
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

            // Left rail (128px)
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(128f), GUILayout.ExpandHeight(true));
            DrawElemNavBtn(0, ModL10n.F("固体  ({0})", "Solid  ({0})", nSolid + nSolidItems));
            DrawElemNavBtn(1, ModL10n.F("液体  ({0})", "Liquid  ({0})", nLiq));
            DrawElemNavBtn(2, ModL10n.F("气体  ({0})", "Gas  ({0})", nGas));
            DrawElemNavBtn(3, ModL10n.F("生物  ({0})", "Critter  ({0})", nCritters));
            DrawElemNavBtn(4, ModL10n.F("种子  ({0})", "Seeds  ({0})", nSeeds));
            DrawElemNavBtn(5, ModL10n.F("物品  ({0})", "Items  ({0})", nItems));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("? 使用提示", "? Tips"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f)))
                _showElemBrowserGuide = !_showElemBrowserGuide;
            if (GUILayout.Button(ModL10n.T("刷新目录", "Refresh"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f)))
            {
                _elements.Clear();
                EnsureElementsLoaded();
                RefreshSpawnCatalog();
            }
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right content area
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (_elemPrimaryTab == 3)
                DrawBrowserCritterPanel();
            else if (_elemPrimaryTab == 4)
                DrawBrowserExtraSpawnPanel("seed");
            else if (_elemPrimaryTab == 5)
                DrawBrowserExtraSpawnPanel("item");
            else
                DrawBrowserElementPanel();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            // Resize grip on bottom-right
            ModUiTheme.DrawResizeGrip(ref _elemPickerRect, WIN_ELEMPICKER, 700f, 460f, 1400f, 960f);
        }

        void DrawElemNavBtn(int tab, string text)
        {
            bool active = (_elemPrimaryTab == tab);
            if (GUILayout.Button(text, active ? ModUiTheme.NavRailOnStyle : ModUiTheme.NavRailOffStyle, GUILayout.Height(36f), GUILayout.ExpandWidth(true)))
            {
                if (_elemPrimaryTab != tab)
                {
                    _elemPrimaryTab = tab;
                    _elemSubUse = "all";
                    _elemListScroll = Vector2.zero;
                }
            }
            GUILayout.Space(4f);
        }

        void DrawBrowserElementPanel()
        {
            int targetState = _elemPrimaryTab == 0 ? 3 : (_elemPrimaryTab == 1 ? 2 : 1);
            string[] useKeys;
            string[] useLabels;
            if (targetState == 3)
            {
                useKeys = new string[] { "all", "building", "metal", "fuel", "food", "farm", "filter_sub", "ice_special" };
                useLabels = new string[] {
                    ModL10n.T("全部", "All"), ModL10n.T("建造", "Build"), ModL10n.T("金属/矿石", "Metal/Ore"),
                    ModL10n.T("燃料/能源", "Fuel"), ModL10n.T("食物/烹饪", "Food"), ModL10n.T("农业/牧场", "Farm"),
                    ModL10n.T("过滤/升华", "Filter/Sub"), ModL10n.T("冰/稀有/其他", "Ice/Rare")
                };
            }
            else if (targetState == 2)
            {
                useKeys = new string[] { "all", "water", "fuel_oil", "coolant", "food_farm", "molten" };
                useLabels = new string[] {
                    ModL10n.T("全部", "All"), ModL10n.T("水基", "Water"), ModL10n.T("燃料/油", "Fuel/Oil"),
                    ModL10n.T("冷却液", "Coolant"), ModL10n.T("食物/农业", "Food/Farm"), ModL10n.T("熔融", "Molten")
                };
            }
            else
            {
                useKeys = new string[] { "all", "breathable", "fuel_power", "ind_farm", "hot_vapor" };
                useLabels = new string[] {
                    ModL10n.T("全部", "All"), ModL10n.T("可呼吸", "Breathable"), ModL10n.T("燃料/发电", "Fuel/Power"),
                    ModL10n.T("农业/工业", "Ind/Farm"), ModL10n.T("高温/金属蒸汽", "Hot/Metal")
                };
            }

            // Sub-category filter chips
            GUILayout.BeginHorizontal();
            for (int k = 0; k < useKeys.Length; k++)
            {
                bool on = string.Equals(_elemSubUse, useKeys[k], StringComparison.OrdinalIgnoreCase);
                if (GUILayout.Button(useLabels[k], on ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Height(22f)))
                {
                    _elemSubUse = useKeys[k];
                    _elemListScroll = Vector2.zero;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _elemFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _elemFilter, 40f, 180f);
            _elemOnlyFav = ModUiTheme.DrawCheck(_elemOnlyFav, ModL10n.T("只看收藏", "Fav only"));
            GUILayout.FlexibleSpace();
            int matchedCount = 0;
            string kw = (_elemFilter ?? "").Trim();
            List<ModElementRow> filtered = new List<ModElementRow>();
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if (el.State != targetState) continue;
                if (_elemSubUse != "all" && !el.Uses.Contains(_elemSubUse)) continue;
                bool isFav = ModStorage.FavoriteElements.Contains(el.Name)
                    || (!string.IsNullOrEmpty(el.IdName) && ModStorage.FavoriteElements.Contains(el.IdName))
                    || ModStorage.FavoriteElements.Contains(el.Hash.ToString(CultureInfo.InvariantCulture));
                if (_elemOnlyFav && !isFav) continue;
                if (kw.Length > 0 && el.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && el.IdName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(el);
                matchedCount++;
            }
            List<ModSpawnRow> solidItems = new List<ModSpawnRow>();
            if (targetState == 3 && !_elemOnlyFav && (_elemSubUse == "all" || _elemSubUse == "ice_special"))
            {
                for (int i = 0; i < _spawnRows.Count; i++)
                {
                    ModSpawnRow sr = _spawnRows[i];
                    if (sr.Kind != "item") continue;
                    if (kw.Length > 0 && sr.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                        && sr.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                        && "数据磁盘".IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                        && "databank".IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    solidItems.Add(sr);
                    matchedCount++;
                }
            }
            ModUiTheme.DrawBadge(ModL10n.F("匹配 {0} 项", "{0} matched", matchedCount), 0, GUILayout.Width(96f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Fixed-column table header (relative offsets so ScrollView rows align pixel-for-pixel)
            const float offStar = 2f;
            const float offName = 28f, colNameW = 160f;
            const float offPhase = 194f, colPhaseW = 156f;
            const float offMass = 354f, colMassW = 90f;
            const float offUse = 454f;

            Rect hdrRect = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrRect, ModUiTheme.Hex(0x162426));
            float hdrUseW = Math.Max(80f, hdrRect.width - offUse - 6f);

            GUI.Label(new Rect(hdrRect.x + offName, hdrRect.y, colNameW, hdrRect.height), ModL10n.T("名称", "Name"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrRect.x + offPhase, hdrRect.y, colPhaseW, hdrRect.height), ModL10n.T("相变温度 (下~上限)", "Phase Temp (Lo~Hi)"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrRect.x + offMass, hdrRect.y, colMassW, hdrRect.height), ModL10n.T("建议最大质量", "Max Mass"), ModUiTheme.TableHeadRightStyle);
            GUI.Label(new Rect(hdrRect.x + offUse, hdrRect.y, hdrUseW, hdrRect.height), ModL10n.T("用途标签", "Uses"), ModUiTheme.TableHeadStyle);

            // Aligned rows
            _elemListScroll = GUILayout.BeginScrollView(_elemListScroll, GUILayout.ExpandHeight(true));
            ModElementRow selRow = null;
            for (int i = 0; i < filtered.Count; i++)
            {
                ModElementRow el = filtered[i];
                bool isSel = (!_worldTargetIsSpawn && _selElemHash == el.Hash);
                if (isSel) selRow = el;
                bool isFav = ModStorage.FavoriteElements.Contains(el.Name)
                    || (!string.IsNullOrEmpty(el.IdName) && ModStorage.FavoriteElements.Contains(el.IdName))
                    || ModStorage.FavoriteElements.Contains(el.Hash.ToString(CultureInfo.InvariantCulture));

                Rect r = GUILayoutUtility.GetRect(0f, 25f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(r, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(r, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(r.x, r.y, 3f, r.height), ModUiTheme.Acc);

                // Row click (excluding star button)
                Rect starR = new Rect(r.x + offStar, r.y + 1f, 24f, r.height - 2f);
                if (GUI.Button(starR, isFav ? "★" : "☆", isFav ? ModUiTheme.ChipOnStyle : ModUiTheme.TableCellSubStyle))
                {
                    string key = !string.IsNullOrEmpty(el.IdName) ? el.IdName : el.Name;
                    if (isFav)
                    {
                        ModStorage.FavoriteElements.Remove(el.Name);
                        if (!string.IsNullOrEmpty(el.IdName)) ModStorage.FavoriteElements.Remove(el.IdName);
                    }
                    else ModStorage.FavoriteElements.Add(key);
                    ModStorage.Save();
                }

                Rect clickR = new Rect(r.x + offName, r.y, r.width - offName, r.height);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && clickR.Contains(Event.current.mousePosition))
                {
                    _worldTargetIsSpawn = false;
                    SelectElementRow(el);
                    Event.current.Use();
                }

                float innerW = Math.Max(60f, r.width - offUse - 6f);
                GUI.Label(new Rect(r.x + offName, r.y, colNameW, r.height), el.Name, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(r.x + offPhase, r.y, colPhaseW, r.height), FormatPhaseRange(el.HasLowTemp, el.LowTempC, el.HasHighTemp, el.HighTempC), ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(r.x + offMass, r.y, colMassW, r.height), el.MaxMass.ToString("0.#", CultureInfo.InvariantCulture) + " kg", ModUiTheme.TableCellRightStyle);
                GUI.Label(new Rect(r.x + offUse, r.y, innerW, r.height), FormatElementUses(el), ModUiTheme.TableCellSubStyle);
            }
            for (int i = 0; i < solidItems.Count; i++)
            {
                ModSpawnRow sr = solidItems[i];
                bool isSel = (_worldTargetIsSpawn && string.Equals(_selSpawnId, sr.Id, StringComparison.OrdinalIgnoreCase));
                int rowIdx = filtered.Count + i;
                Rect r = GUILayoutUtility.GetRect(0f, 25f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(r, ModUiTheme.AccBg);
                else if ((rowIdx & 1) == 1) ModUiTheme.DrawSolidRect(r, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(r.x, r.y, 3f, r.height), ModUiTheme.Acc);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                {
                    SelectSpawnRow(sr);
                    Event.current.Use();
                }
                float innerW = Math.Max(60f, r.width - offUse - 6f);
                GUI.Label(new Rect(r.x + offName, r.y, colNameW, r.height), sr.Name, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(r.x + offPhase, r.y, colPhaseW, r.height), "— ~ —", ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(r.x + offMass, r.y, colMassW, r.height), ModL10n.T("500 单位", "500 units"), ModUiTheme.TableCellRightStyle);
                GUI.Label(new Rect(r.x + offUse, r.y, innerW, r.height), ModL10n.T("研究 · 特殊固体", "Research · Special"), ModUiTheme.TableCellSubStyle);
            }
            GUILayout.EndScrollView();

            ModSpawnRow selSolidItem = (targetState == 3 && _worldTargetIsSpawn) ? FindSpawnRow(_selSpawnId) : null;
            if (selSolidItem != null && selSolidItem.Kind == "item")
            {
                GUILayout.Space(4f);
                ModUiTheme.BeginCard(null);
                GUILayout.Label(SpawnRowDetail(selSolidItem) + "  ·  " + ModL10n.F("默认温度：{0:0.#}℃", "Default: {0:0.#}°C", selSolidItem.DefaultTempC), ModUiTheme.SubLabelStyle);
                string[] itemTargets = new string[]
                {
                    ModL10n.T("选中格（虚线框）", "Selected Tile"),
                    ModL10n.T("镜头中心", "Camera"),
                    ModL10n.T("打印舱旁", "Printing Pod"),
                    ModL10n.T("指定坐标", "Coords")
                };
                _spawnTargetMode = ModUiTheme.DrawPillTabs(_spawnTargetMode, itemTargets, 22f);
                GUILayout.Space(3f);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("数量", "Count"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnCountInput, 1f, 500f, 10f, "0", 54f);
                if (GUILayout.Button("+10", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) _spawnCountInput = "10";
                if (GUILayout.Button("+50", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) _spawnCountInput = "50";
                if (GUILayout.Button("+100", ModUiTheme.ChipOffStyle, GUILayout.Width(44f))) _spawnCountInput = "100";
                GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnEntityTempInput, -271f, 9726f, 5f, "0.#", 54f);
                GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
                if (_spawnTargetMode == 3)
                {
                    GUILayout.Label("X", ModUiTheme.SubLabelStyle, GUILayout.Width(12f));
                    ModUiTheme.DrawNumStepper(ref _spawnXInput, 0f, 4096f, 1f, "0", 46f);
                    GUILayout.Label("Y", ModUiTheme.SubLabelStyle, GUILayout.Width(12f));
                    ModUiTheme.DrawNumStepper(ref _spawnYInput, 0f, 4096f, 1f, "0", 46f);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModL10n.T("立即生成", "Spawn Now"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                {
                    _worldTargetIsSpawn = true;
                    DoSpawnCreature();
                }
                if (GUILayout.Button(ModL10n.T("+ 加入快捷栏", "+ Quick Bar"), ModUiTheme.ButtonStyle, GUILayout.Width(102f)))
                    AddCurrentSpawnToQuickBar(selSolidItem);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ModL10n.T("选定并返回", "Confirm"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                {
                    _worldTargetIsSpawn = true;
                    _showElemPicker = false;
                }
                GUILayout.EndHorizontal();
                ModUiTheme.EndCard();
                return;
            }

            if (selRow == null)
            {
                for (int i = 0; i < _elements.Count; i++)
                    if (_elements[i].Hash == _selElemHash) { selRow = _elements[i]; break; }
            }

            // Footer detail & actions
            GUILayout.Space(4f);
            ModUiTheme.BeginCard(null);
            if (selRow != null)
            {
                GUILayout.Label(ModL10n.F("{0}  [{1}]  ·  相变：{2}  ·  建议最大质量：{3:0.#} kg  ·  推荐：{4:0.#} kg / {5:0.#}℃",
                    "{0}  [{1}]  ·  Phase: {2}  ·  Max: {3:0.#} kg  ·  Default: {4:0.#} kg / {5:0.#}°C",
                    selRow.Name, ElemStateLabel(selRow.State),
                    FormatPhaseRange(selRow.HasLowTemp, selRow.LowTempC, selRow.HasHighTemp, selRow.HighTempC),
                    selRow.MaxMass, selRow.DefMass, selRow.DefTempC),
                    ModUiTheme.SubLabelStyle);
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("质量", "Mass"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
            ModUiTheme.DrawNumStepper(ref _spawnMassInput, 0.01f, 100000f, _selElemState == 1 ? 1f : 50f, "0.##", 64f);
            GUILayout.Label("kg", ModUiTheme.SubLabelStyle, GUILayout.Width(20f));
            GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
            ModUiTheme.DrawNumStepper(ref _spawnTempInput, -273f, 9726f, 5f, "0.#", 56f);
            GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            if (selRow != null && GUILayout.Button(ModL10n.T("套用推荐值", "Use Default"), ModUiTheme.ChipOffStyle, GUILayout.Width(86f)))
            {
                _spawnMassInput = selRow.DefMass.ToString("0.##", CultureInfo.InvariantCulture);
                _spawnTempInput = selRow.DefTempC.ToString("0.#", CultureInfo.InvariantCulture);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("立即写入目标格", "Spawn Now"), ModUiTheme.AccButtonStyle, GUILayout.Width(120f)))
            {
                _worldTargetIsSpawn = false;
                DoSpawnSelectedElementAtCursor();
            }
            if (selRow != null && GUILayout.Button(ModL10n.T("+ 加入快捷栏", "+ Quick Bar"), ModUiTheme.ButtonStyle, GUILayout.Width(102f)))
                AddCurrentElementToQuickBar(selRow);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("选定并返回", "Confirm"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
            {
                _worldTargetIsSpawn = false;
                _showElemPicker = false;
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();
        }

        void DrawBrowserCritterPanel()
        {
            string[] kinds = new string[]
            {
                ModL10n.T("全部", "All"),
                ModL10n.T("蛋", "Eggs"),
                ModL10n.T("幼崽", "Babies"),
                ModL10n.T("成体", "Adults"),
                ModL10n.T("产煤", "Coal"),
                ModL10n.T("产油/塑", "Oil/Plast"),
                ModL10n.T("产金属", "Metal"),
                ModL10n.T("发光", "Glow"),
                ModL10n.T("寒霜", "Frosty"),
                ModL10n.T("史前", "Prehist."),
                ModL10n.T("水生", "Aquatic")
            };
            if (_spawnKindTab < 0 || _spawnKindTab >= kinds.Length) _spawnKindTab = 0;
            _spawnKindTab = ModUiTheme.DrawPillTabs(_spawnKindTab, kinds, 24f);
            GUILayout.Space(4f);

            string kw = (_spawnFilter ?? "").Trim();
            string[] tabKeys = new string[] { null, "egg", "baby", "adult", "coal", "oil", "metal", "glow", "dlc2", "dlc4", "dlc5" };
            string filterKey = tabKeys[_spawnKindTab];
            List<ModSpawnRow> filtered = new List<ModSpawnRow>();
            for (int i = 0; i < _spawnRows.Count; i++)
            {
                ModSpawnRow r = _spawnRows[i];
                if (r.Kind != "egg" && r.Kind != "baby" && r.Kind != "adult") continue;
                if (filterKey != null)
                {
                    if (_spawnKindTab <= 3) { if (r.Kind != filterKey) continue; }
                    else if (!r.SubTags.Contains(filterKey)) continue;
                }
                if (kw.Length > 0
                    && r.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Species.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(r);
            }

            GUILayout.BeginHorizontal();
            _spawnFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _spawnFilter, 40f, 200f);
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(ModL10n.F("匹配 {0} 项", "{0} matched", filtered.Count), 0, GUILayout.Width(96f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Fixed-column table header (relative offsets so ScrollView rows align pixel-for-pixel)
            const float offKind = 6f, colKindW = 54f;
            const float offName = 66f, colNameW = 176f;
            const float offTemp = 248f, colTempW = 152f;
            const float offInfo = 408f;

            Rect hdrRect = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrRect, ModUiTheme.Hex(0x162426));
            float hdrInfoW = Math.Max(80f, hdrRect.width - offInfo - 6f);

            GUI.Label(new Rect(hdrRect.x + offKind, hdrRect.y, colKindW, hdrRect.height), ModL10n.T("类别", "Kind"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrRect.x + offName, hdrRect.y, colNameW, hdrRect.height), ModL10n.T("名称", "Name"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrRect.x + offTemp, hdrRect.y, colTempW, hdrRect.height), ModL10n.T("默认 / 舒适温度", "Default / Comfort"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrRect.x + offInfo, hdrRect.y, hdrInfoW, hdrRect.height), ModL10n.T("关联 / 说明", "Link / Info"), ModUiTheme.TableHeadStyle);

            _spawnListScroll = GUILayout.BeginScrollView(_spawnListScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < filtered.Count; i++)
            {
                ModSpawnRow r = filtered[i];
                bool isSel = (_worldTargetIsSpawn && string.Equals(_selSpawnId, r.Id, StringComparison.OrdinalIgnoreCase));
                Rect rowR = GUILayoutUtility.GetRect(0f, 25f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(rowR.x, rowR.y, 3f, rowR.height), ModUiTheme.Acc);

                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && rowR.Contains(Event.current.mousePosition))
                {
                    SelectSpawnRow(r);
                    Event.current.Use();
                }

                string tempTxt = r.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture) + "℃";
                if (!float.IsNaN(r.ComfortMinC) && !float.IsNaN(r.ComfortMaxC))
                    tempTxt += " (" + r.ComfortMinC.ToString("0.#", CultureInfo.InvariantCulture) + "~" + r.ComfortMaxC.ToString("0.#", CultureInfo.InvariantCulture) + ")";
                string linkTxt = string.IsNullOrEmpty(r.Link) ? r.Species : r.Link;
                ModSpawnRow linked = FindSpawnRow(r.Link);
                if (linked != null) linkTxt = linked.Name;

                float innerW = Math.Max(60f, rowR.width - offInfo - 6f);
                GUI.Label(new Rect(rowR.x + offKind, rowR.y, colKindW, rowR.height), SpawnKindLabel(r.Kind), ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offName, rowR.y, colNameW, rowR.height), r.Name, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + offTemp, rowR.y, colTempW, rowR.height), tempTxt, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offInfo, rowR.y, innerW, rowR.height), linkTxt, ModUiTheme.TableCellSubStyle);
            }
            GUILayout.EndScrollView();

            ModSpawnRow cur = FindSpawnRow(_selSpawnId);
            bool isItem = (cur != null && cur.Kind == "item");
            bool isCreature = (cur != null && (cur.Kind == "baby" || cur.Kind == "adult"));
            float maxCnt = isItem ? 500f : 20f;

            GUILayout.Space(4f);
            ModUiTheme.BeginCard(null);
            GUILayout.Label(cur == null ? ModL10n.T("先在列表里选一个对象。", "Pick an entry first.") : SpawnRowDetail(cur), ModUiTheme.SubLabelStyle);
            string[] targetModes = new string[]
            {
                ModL10n.T("选中格（虚线框）", "Selected Tile"),
                ModL10n.T("镜头中心", "Camera"),
                ModL10n.T("打印舱旁", "Printing Pod"),
                ModL10n.T("指定坐标", "Coords")
            };
            _spawnTargetMode = ModUiTheme.DrawPillTabs(_spawnTargetMode, targetModes, 22f);
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("数量", "Count"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
            ModUiTheme.DrawNumStepper(ref _spawnCountInput, 1f, maxCnt, isItem ? 10f : 1f, "0", 54f);
            GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
            ModUiTheme.DrawNumStepper(ref _spawnEntityTempInput, -271f, 9726f, 5f, "0.#", 54f);
            GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            if (isCreature)
                _spawnTame = ModUiTheme.DrawCheck(_spawnTame, ModL10n.T("驯化", "Tamed"), GUILayout.Width(56f));
            if (_spawnTargetMode == 3)
            {
                GUILayout.Label("X", ModUiTheme.SubLabelStyle, GUILayout.Width(12f));
                ModUiTheme.DrawNumStepper(ref _spawnXInput, 0f, 4096f, 1f, "0", 48f);
                GUILayout.Label("Y", ModUiTheme.SubLabelStyle, GUILayout.Width(12f));
                ModUiTheme.DrawNumStepper(ref _spawnYInput, 0f, 4096f, 1f, "0", 48f);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("立即生成", "Spawn Now"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
            {
                _worldTargetIsSpawn = true;
                DoSpawnCreature();
            }
            if (cur != null && GUILayout.Button(ModL10n.T("+ 加入快捷栏", "+ Quick Bar"), ModUiTheme.ButtonStyle, GUILayout.Width(102f)))
                AddCurrentSpawnToQuickBar(cur);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("选定并返回", "Confirm"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
            {
                _worldTargetIsSpawn = true;
                _showElemPicker = false;
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();
        }

        // ==================== POP-OUT: WIN_QUICKBAR (Customize Quick Slots, max 8) ====================

        void DrawQuickBarWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("自定义快捷元素栏", "Customize Quick Bar"),
                ModL10n.F("当前 {0} / {1} 项", "{0} / {1} slots", ModStorage.QuickSlots.Count, ModStorage.MaxQuickSlots),
                false, ref _quickBarShaded, out closed);
            if (closed) { _showQuickBar = false; return; }
            if (_quickBarShaded) return;

            GUILayout.Label(ModL10n.F("最多显示 {0} 项，避免主界面快捷按钮显示不全。可拖动调整顺序或直接修改质量/数量与温度。",
                "Up to {0} slots are shown to keep the quick bar readable without clipping. Reorder or edit values below.",
                ModStorage.MaxQuickSlots), ModUiTheme.SubLabelStyle);
            GUILayout.Space(4f);

            _quickBarScroll = GUILayout.BeginScrollView(_quickBarScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < ModStorage.QuickSlots.Count; i++)
            {
                ModStorage.ModQuickSlot qs = ModStorage.QuickSlots[i];
                GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
                GUILayout.Label((i + 1).ToString(CultureInfo.InvariantCulture) + ".", ModUiTheme.BoldLabelStyle, GUILayout.Width(20f));
                GUILayout.Label((qs.Kind == "spawn" ? "[" + ModL10n.T("生物", "Crit") + "] " : "") + qs.Label, ModUiTheme.LabelStyle, GUILayout.Width(130f));

                string mcStr = qs.MassOrCount.ToString("0.##", CultureInfo.InvariantCulture);
                string tStr = qs.TempC.ToString("0.#", CultureInfo.InvariantCulture);
                GUILayout.Label(qs.Kind == "spawn" ? ModL10n.T("数", "×") : "kg", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
                string newMc = GUILayout.TextField(mcStr, ModUiTheme.TextFieldStyle, GUILayout.Width(58f));
                if (newMc != mcStr)
                {
                    float v;
                    if (float.TryParse(newMc, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0f)
                    { qs.MassOrCount = v; ModStorage.Save(); }
                }
                GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
                string newT = GUILayout.TextField(tStr, ModUiTheme.TextFieldStyle, GUILayout.Width(54f));
                if (newT != tStr)
                {
                    float tv;
                    if (float.TryParse(newT, NumberStyles.Float, CultureInfo.InvariantCulture, out tv))
                    { qs.TempC = tv; ModStorage.Save(); }
                }
                GUILayout.FlexibleSpace();
                GUI.enabled = i > 0;
                if (GUILayout.Button("↑", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                {
                    ModStorage.QuickSlots[i] = ModStorage.QuickSlots[i - 1];
                    ModStorage.QuickSlots[i - 1] = qs;
                    ModStorage.Save();
                }
                GUI.enabled = i < ModStorage.QuickSlots.Count - 1;
                if (GUILayout.Button("↓", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                {
                    ModStorage.QuickSlots[i] = ModStorage.QuickSlots[i + 1];
                    ModStorage.QuickSlots[i + 1] = qs;
                    ModStorage.Save();
                }
                GUI.enabled = true;
                if (GUILayout.Button("×", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                {
                    ModStorage.QuickSlots.RemoveAt(i);
                    ModStorage.Save();
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            bool full = ModStorage.QuickSlots.Count >= ModStorage.MaxQuickSlots;
            GUILayout.BeginHorizontal();
            GUI.enabled = !full;
            if (GUILayout.Button(full
                ? ModL10n.T("已满 (8/8)，请先移除一项", "Full (8/8), remove one first")
                : ModL10n.T("+ 添加当前所选目标", "+ Add Current Target"), ModUiTheme.AccButtonStyle))
            {
                if (_worldTargetIsSpawn)
                {
                    ModSpawnRow sr = FindSpawnRow(_selSpawnId);
                    if (sr != null) AddCurrentSpawnToQuickBar(sr);
                }
                else
                {
                    ModElementRow er = null;
                    for (int i = 0; i < _elements.Count; i++)
                        if (_elements[i].Hash == _selElemHash) { er = _elements[i]; break; }
                    if (er != null) AddCurrentElementToQuickBar(er);
                }
            }
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("恢复默认 8 项", "Reset Defaults"), ModUiTheme.ButtonStyle))
            {
                ModStorage.ResetDefaultQuickSlots();
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("关闭", "Close"), ModUiTheme.ButtonStyle, GUILayout.Width(68f)))
                _showQuickBar = false;
            GUILayout.EndHorizontal();
        }

        void AddCurrentElementToQuickBar(ModElementRow el)
        {
            if (el == null) return;
            if (ModStorage.QuickSlots.Count >= ModStorage.MaxQuickSlots)
            {
                Log(ModL10n.F("[提示] 快捷栏最多 {0} 项，请先点击「自定义快捷」移除一项。", "[Info] Quick bar max is {0} slots. Remove one in Customize first.", ModStorage.MaxQuickSlots), true);
                return;
            }
            float m = el.DefMass, t = el.DefTempC;
            float.TryParse(_spawnMassInput, NumberStyles.Float, CultureInfo.InvariantCulture, out m);
            float.TryParse(_spawnTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out t);
            if (m <= 0f) m = 1f;
            ModStorage.QuickSlots.Add(new ModStorage.ModQuickSlot
            {
                Kind = "elem",
                Key = !string.IsNullOrEmpty(el.IdName) ? el.IdName : el.Name,
                Label = el.Name,
                MassOrCount = m,
                TempC = t
            });
            ModStorage.Save();
            Log(ModL10n.F("[完成] 已加入快捷栏：{0}（{1}/{2}）", "[Done] Added to quick bar: {0} ({1}/{2})", el.Name, ModStorage.QuickSlots.Count, ModStorage.MaxQuickSlots), true);
        }

        void AddCurrentSpawnToQuickBar(ModSpawnRow sr)
        {
            if (sr == null) return;
            if (ModStorage.QuickSlots.Count >= ModStorage.MaxQuickSlots)
            {
                Log(ModL10n.F("[提示] 快捷栏最多 {0} 项，请先点击「自定义快捷」移除一项。", "[Info] Quick bar max is {0} slots. Remove one in Customize first.", ModStorage.MaxQuickSlots), true);
                return;
            }
            float cnt = 1f, t = sr.DefaultTempC;
            float.TryParse(_spawnCountInput, NumberStyles.Float, CultureInfo.InvariantCulture, out cnt);
            float.TryParse(_spawnEntityTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out t);
            if (cnt < 1f) cnt = 1f;
            ModStorage.QuickSlots.Add(new ModStorage.ModQuickSlot
            {
                Kind = "spawn",
                Key = sr.Id,
                Label = sr.Name,
                MassOrCount = cnt,
                TempC = t
            });
            ModStorage.Save();
            Log(ModL10n.F("[完成] 已加入快捷栏：{0}（{1}/{2}）", "[Done] Added to quick bar: {0} ({1}/{2})", sr.Name, ModStorage.QuickSlots.Count, ModStorage.MaxQuickSlots), true);
        }

        static string FormatPhaseRange(bool hasLow, float loC, bool hasHigh, float hiC)
        {
            string lo = hasLow ? (loC.ToString("0.#", CultureInfo.InvariantCulture) + "℃") : "—";
            string hi = hasHigh ? (hiC.ToString("0.#", CultureInfo.InvariantCulture) + "℃") : "—";
            return lo + " ~ " + hi;
        }

        static string FormatElementUses(ModElementRow el)
        {
            if (el == null || el.Uses.Count == 0) return ModL10n.T("其他", "Other");
            List<string> labels = new List<string>();
            foreach (string u in el.Uses)
            {
                if (u == "building") labels.Add(ModL10n.T("建造", "Build"));
                else if (u == "metal") labels.Add(ModL10n.T("金属", "Metal"));
                else if (u == "fuel") labels.Add(ModL10n.T("燃料", "Fuel"));
                else if (u == "food") labels.Add(ModL10n.T("烹饪", "Food"));
                else if (u == "farm") labels.Add(ModL10n.T("农业", "Farm"));
                else if (u == "filter_sub") labels.Add(ModL10n.T("过滤/升华", "Filter"));
                else if (u == "ice_special") labels.Add(ModL10n.T("冰/稀有", "Ice/Rare"));
                else if (u == "water") labels.Add(ModL10n.T("水基", "Water"));
                else if (u == "fuel_oil") labels.Add(ModL10n.T("燃料/油", "Fuel/Oil"));
                else if (u == "coolant") labels.Add(ModL10n.T("冷却液", "Coolant"));
                else if (u == "food_farm") labels.Add(ModL10n.T("食物/农业", "Food/Farm"));
                else if (u == "molten") labels.Add(ModL10n.T("熔融", "Molten"));
                else if (u == "breathable") labels.Add(ModL10n.T("可呼吸", "Breathable"));
                else if (u == "fuel_power") labels.Add(ModL10n.T("燃料/发电", "Power"));
                else if (u == "ind_farm") labels.Add(ModL10n.T("农业/工业", "Ind/Farm"));
                else if (u == "hot_vapor") labels.Add(ModL10n.T("高温蒸汽", "Hot"));
            }
            if (labels.Count == 0) return ModL10n.T("其他", "Other");
            return string.Join(" · ", labels.ToArray());
        }

        // ==================== POP-OUT: WIN_GEYSEREDIT (GeyserEditorForm Parity) ====================

        void DrawGeyserEditWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("间歇泉 / 火山编辑器", "Geyser & Volcano Editor"),
                ModL10n.T("S/A/B/C 评级 · 实时产率公式预览 · 原位更换种类", "S/A/B/C Grades · Live Output Preview · In-Place Swap"),
                false, ref _geyserEditShaded, out closed);
            if (closed) { _showGeyserEdit = false; return; }
            if (_geyserEditShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _geysers.Count == 0) RefreshGeysers();
            if (_inSave && _geyserCatalog.Count == 0) RefreshGeyserCatalog();

            // Top controls & filters
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("刷新列表 ({0})", "Refresh ({0})", _geysers.Count), ModUiTheme.AccButtonStyle, GUILayout.Width(120f)))
                RefreshGeysers();
            if (GUILayout.Button(ModL10n.T("分析全部喷泉", "Analyze All"), ModUiTheme.ButtonStyle, GUILayout.Width(112f)))
                DoStudyAllGeysers();
            GUILayout.Space(8f);
            string[] catKeys = new string[] { "all", "water_geyser", "gas_vent", "metal_volcano", "magma_special" };
            string[] catLbls = new string[]
            {
                ModL10n.T("全部分类", "All"),
                ModL10n.T("水源液体", "Water"),
                ModL10n.T("气体喷孔", "Gas"),
                ModL10n.T("金属火山", "Metal"),
                ModL10n.T("岩浆特殊", "Magma")
            };
            for (int ci = 0; ci < catKeys.Length; ci++)
            {
                if (ModUiTheme.ToggleButton(catLbls[ci], string.Equals(_geyserCatFilter, catKeys[ci], StringComparison.OrdinalIgnoreCase)))
                    _geyserCatFilter = catKeys[ci];
            }
            GUILayout.EndHorizontal();

            // Planetoid filter pills
            List<KeyValuePair<int, string>> worlds = CollectGeyserWorlds();
            if (worlds.Count > 1)
            {
                GUILayout.BeginHorizontal();
                if (ModUiTheme.ToggleButton(ModL10n.T("全部星球", "All Worlds"), _geyserWorldFilter == -1))
                    _geyserWorldFilter = -1;
                for (int wi = 0; wi < worlds.Count; wi++)
                {
                    if (ModUiTheme.ToggleButton(worlds[wi].Value, _geyserWorldFilter == worlds[wi].Key))
                        _geyserWorldFilter = worlds[wi].Key;
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();

            // Left list
            ModGeyserRow selected = null;
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(312f), GUILayout.ExpandHeight(true));
            _geyserListScroll = GUILayout.BeginScrollView(_geyserListScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _geysers.Count; i++)
            {
                ModGeyserRow g = _geysers[i];
                if (_geyserWorldFilter >= 0 && g.WorldId != _geyserWorldFilter) continue;
                if (!string.Equals(_geyserCatFilter, "all", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(g.Category, _geyserCatFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (_selGeyserInstId == 0) { _selGeyserInstId = g.InstId; LoadSelectedGeyserRolls(g); }
                bool isSel = (_selGeyserInstId == g.InstId);
                if (isSel) selected = g;
                string gr = ModL10n.GradeLabel(g.Grade);
                Color prev = GUI.color;
                GUI.color = GradeColor(g.Grade);
                string lbl = string.Format(CultureInfo.InvariantCulture, "[{0}] {1} · {2:0.#}g/s · ({3},{4})", gr, g.DisplayName, g.AvgGps, g.X, g.Y);
                if (GUILayout.Button(lbl, isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                {
                    _selGeyserInstId = g.InstId;
                    selected = g;
                    LoadSelectedGeyserRolls(g);
                }
                GUI.color = prev;
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right details & sliders & type swap
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (selected != null)
            {
                ModUiTheme.BeginCard(string.Format(CultureInfo.InvariantCulture, "[{0} · {1:0.#}%] {2}  ·  {3} ({4},{5})",
                    ModL10n.GradeLabel(selected.Grade), selected.Percentile, selected.DisplayName, selected.WorldName, selected.X, selected.Y));
                GUILayout.Label(ModL10n.F(
                    "当前均产：{0:0.##} g/s · 喷发期：{1:0.##} g/s · 温度：{2:0.#}℃ · 喷发 {3:0}s / 间歇 {4:0}s · 活跃 {5:0.#} / 休眠 {6:0.#} 周期 · 已分析：{7}",
                    "Avg: {0:0.##} g/s · Emit: {1:0.##} g/s · Temp: {2:0.#}°C · Erupt {3:0}s / Idle {4:0}s · Active {5:0.#} / Dormant {6:0.#} cyc · Studied: {7}",
                    selected.AvgGps, selected.EmitGps, selected.TempC, selected.EruptSec, selected.IdleSec,
                    selected.ActiveCycles, selected.DormantCycles, selected.Studied ? ModL10n.T("是", "Yes") : ModL10n.T("否", "No")),
                    ModUiTheme.SubLabelStyle);

                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModL10n.T("定位镜头", "Focus Camera"), ModUiTheme.AccButtonStyle))
                {
                    string p, e;
                    ExecOk("HELPERCMD GEYSERFOCUS " + selected.InstId.ToString(CultureInfo.InvariantCulture), out p, out e);
                }
                if (GUILayout.Button(ModL10n.T("一键 S 级满产 (100%)", "Max Output (S)"), ModUiTheme.ButtonStyle))
                { _gRollRate = 1f; _gRollIL = 0.5f; _gRollIP = 1f; _gRollYL = 0.5f; _gRollYP = 1f; }
                if (GUILayout.Button(ModL10n.T("恢复均值 (50%)", "Average (50%)"), ModUiTheme.ButtonStyle))
                { _gRollRate = 0.5f; _gRollIL = 0.5f; _gRollIP = 0.5f; _gRollYL = 0.5f; _gRollYP = 0.5f; }
                bool confirmDel = (_gDeleteConfirmId == selected.InstId && Time.unscaledTime < _gDeleteConfirmUntil);
                if (GUILayout.Button(confirmDel ? ModL10n.T("确认删除!", "Confirm!") : ModL10n.T("删除选中", "Delete"),
                    ModUiTheme.DangerButtonStyle, GUILayout.Width(76f)))
                {
                    if (!confirmDel)
                    {
                        _gDeleteConfirmId = selected.InstId;
                        _gDeleteConfirmUntil = Time.unscaledTime + 5f;
                    }
                    else
                    {
                        _gDeleteConfirmId = 0;
                        _gDeleteConfirmUntil = 0f;
                        string dp, de;
                        if (ExecOk("HELPERCMD GEYSERDELETE " + selected.InstId.ToString(CultureInfo.InvariantCulture) + " 1", out dp, out de))
                        {
                            Log(ModL10n.T("[完成] 已删除喷孔：", "[Done] Deleted geyser: ") + selected.DisplayName, true);
                            _selGeyserInstId = 0;
                            RefreshGeysers();
                        }
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(de), true);
                    }
                }
                GUILayout.EndHorizontal();

                GUILayout.Space(4f);
                _gRollRate = DrawRollSlider(ModL10n.T("喷发产率强度", "Emission Rate"), _gRollRate);
                _gRollIP = DrawRollSlider(ModL10n.T("单次喷发占比", "Eruption Ratio"), _gRollIP);
                _gRollYP = DrawRollSlider(ModL10n.T("活跃周期占比", "Active Ratio"), _gRollYP);
                _gRollIL = DrawRollSlider(ModL10n.T("喷发周期长度", "Eruption Period"), _gRollIL);
                _gRollYL = DrawRollSlider(ModL10n.T("活跃周期长度", "Active Period"), _gRollYL);

                // Live physical formula preview
                float predRateKgCyc = Mathf.Lerp(selected.MinRateKgCycle, selected.MaxRateKgCycle, _gRollRate);
                float predIp = Mathf.Lerp(selected.MinIterPct, selected.MaxIterPct, _gRollIP);
                float predYp = Mathf.Lerp(selected.MinYearPct, selected.MaxYearPct, _gRollYP);
                float predIl = Mathf.Lerp(selected.MinIterLenSec, selected.MaxIterLenSec, _gRollIL);
                float predYl = Mathf.Lerp(selected.MinYearLenSec, selected.MaxYearLenSec, _gRollYL);
                float predAvgGps = (predRateKgCyc / 600f) * predYp * 1000f;
                float predEmitGps = predIp > 0.001f ? ((predRateKgCyc / 600f) / predIp * 1000f) : 0f;
                float predOnSec = predIl * predIp;
                float predIdleSec = Math.Max(0f, predIl - predOnSec);
                float predActCyc = (predYl * predYp) / 600f;
                float predDorCyc = Math.Max(0f, (predYl - predYl * predYp) / 600f);
                float predPct = selected.MaxAvgGps > selected.MinAvgGps
                    ? Mathf.Clamp((predAvgGps - selected.MinAvgGps) / (selected.MaxAvgGps - selected.MinAvgGps) * 100f, 0f, 100f) : 50f;
                int predGrade = predPct >= 85f ? 1 : (predPct >= 65f ? 2 : (predPct >= 35f ? 3 : 4));

                GUILayout.BeginVertical(ModUiTheme.LogBoxStyle);
                GUILayout.Label(ModL10n.F(
                    "实时预测：均产 {0:0.##} g/s · 喷发期 {1:0.##} g/s · 预计评级 {2} ({3:0.#}%)\n周期：喷发 {4:0}s / 间歇 {5:0}s · 活跃 {6:0.#} 周期 / 休眠 {7:0.#} 周期",
                    "Preview: Avg {0:0.##} g/s · Emit {1:0.##} g/s · Grade {2} ({3:0.#}%)\nCycles: Erupt {4:0}s / Idle {5:0}s · Active {6:0.#} / Dormant {7:0.#} cycles",
                    predAvgGps, predEmitGps, ModL10n.GradeLabel(predGrade), predPct, predOnSec, predIdleSec, predActCyc, predDorCyc),
                    ModUiTheme.BoldLabelStyle);
                GUILayout.EndVertical();

                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                _gKeepStudied = ModUiTheme.DrawCheck(_gKeepStudied, ModL10n.T("同时标记为已分析", "Mark as studied"));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ModL10n.T("应用产率设置", "Apply Output"), ModUiTheme.AccButtonStyle, GUILayout.Width(132f), GUILayout.Height(28f)))
                {
                    EnsureBackupOnce();
                    string p, e;
                    string cmd = string.Format(CultureInfo.InvariantCulture,
                        "HELPERCMD GEYSERSET {0} {1:0.###} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6}",
                        selected.InstId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0");
                    if (ExecOk(cmd, out p, out e)) { Log(ModL10n.T("[完成] 间歇泉参数已更新", "[Done] Geyser output updated"), true); RefreshGeysers(); }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUILayout.EndHorizontal();
                ModUiTheme.EndCard();
            }
            else
            {
                GUILayout.Label(ModL10n.T("请在左侧选择一个间歇泉或火山，或直接在下方「在选中格新增」刷出新喷泉 / 火山。",
                    "Select a geyser on the left, or spawn a new one on your selected tile below."), ModUiTheme.SubLabelStyle);
            }

            // Spawn at selected tile & In-place replacement catalog (always visible!)
            ModUiTheme.BeginCard(ModL10n.T("新增喷泉 / 火山（白色虚线选中格）与原位更换", "Spawn Geyser / Volcano (Selected Tile) & Swap"));
            GUILayout.BeginHorizontal();
            _geyserCatSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索种类", "Search"), _geyserCatSearch, 58f, 150f);
            _gSpawnPlaceBase = ModUiTheme.DrawCheck(_gSpawnPlaceBase, ModL10n.T("铺设中子物质底座并清开占地", "Auto base & clear"));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("撤销上次新增", "Undo Last"), ModUiTheme.ButtonStyle, GUILayout.Width(94f)))
            {
                string up, ue;
                if (ExecOk("HELPERCMD CELLUNDO", out up, out ue))
                {
                    Log(ModL10n.T("[完成] 已撤销上次操作", "[Done] Undid last operation"), true);
                    RefreshGeysers();
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ue), true);
            }
            GUILayout.EndHorizontal();
            _geyserCatScroll = GUILayout.BeginScrollView(_geyserCatScroll, GUILayout.Height(156f));
            string ckw = (_geyserCatSearch ?? "").Trim();
            for (int i = 0; i < _geyserCatalog.Count; i++)
            {
                ModGeyserCatalogItem ci = _geyserCatalog[i];
                if (ckw.Length > 0 && ci.DisplayName.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    ci.PrefabId.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool isOilWell = string.Equals(ci.PrefabId, "OilWell", StringComparison.OrdinalIgnoreCase);
                GUILayout.BeginHorizontal();
                string rowTxt = isOilWell
                    ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2:0.#}℃ · 原油 3333 g/s)",
                        ModL10n.GeyserCategoryName(ci.Category), ci.DisplayName, ci.TempC)
                    : string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2:0.#}℃ · {3:0}~{4:0} g/s)",
                        ModL10n.GeyserCategoryName(ci.Category), ci.DisplayName, ci.TempC, ci.MinAvgGps, ci.MaxAvgGps);
                GUILayout.Label(rowTxt, ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("选中格新增", "Spawn"), ModUiTheme.AccButtonStyle, GUILayout.Width(86f)))
                {
                    EnsureBackupOnce();
                    string p, e;
                    string cmd = string.Format(CultureInfo.InvariantCulture,
                        "HELPERCMD GEYSERSPAWN {0} selected {1:0.###} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6} {7}",
                        ci.PrefabId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0", _gSpawnPlaceBase ? "1" : "0");
                    if (ExecOk(cmd, out p, out e))
                    {
                        Log(ModL10n.T("[完成] 已在选中格新增 ", "[Done] Spawned geyser: ") + ci.DisplayName + " (" + p + ")", true);
                        RefreshGeysers();
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                bool prevEn = GUI.enabled;
                GUI.enabled = prevEn && selected != null && !isOilWell;
                if (GUILayout.Button(ModL10n.T("原位替换", "Swap"), ModUiTheme.ChipOffStyle, GUILayout.Width(76f)))
                {
                    EnsureBackupOnce();
                    string p, e;
                    string cmd = string.Format(CultureInfo.InvariantCulture,
                        "HELPERCMD GEYSERTYPE {0} {1} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6:0.###} {7}",
                        selected.InstId, ci.PrefabId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0");
                    if (ExecOk(cmd, out p, out e)) { Log(ModL10n.T("[完成] 已替换间歇泉为 ", "[Done] Geyser changed to ") + ci.DisplayName, true); RefreshGeysers(); }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUI.enabled = prevEn;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        List<KeyValuePair<int, string>> CollectGeyserWorlds()
        {
            List<KeyValuePair<int, string>> list = new List<KeyValuePair<int, string>>();
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < _geysers.Count; i++)
            {
                if (seen.Add(_geysers[i].WorldId))
                    list.Add(new KeyValuePair<int, string>(_geysers[i].WorldId, _geysers[i].WorldName));
            }
            return list;
        }

        static Color GradeColor(int grade)
        {
            if (grade == 1) return ModUiTheme.Acc;
            if (grade == 2) return ModUiTheme.Hex(0x6FD3F7);
            if (grade == 3) return ModUiTheme.Warn;
            return ModUiTheme.Txt;
        }

        static float DrawRollSlider(string label, float v)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, ModUiTheme.SubLabelStyle, GUILayout.Width(100f));
            v = ModUiTheme.DrawFlatSlider(v, 0f, 1f, -1f);
            GUILayout.Label((v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%", ModUiTheme.BoldLabelStyle, GUILayout.Width(42f));
            GUILayout.EndHorizontal();
            return v;
        }

        void LoadSelectedGeyserRolls(ModGeyserRow g)
        {
            _gRollRate = g.RateRoll;
            _gRollIL = g.IterLenRoll;
            _gRollIP = g.IterPctRoll;
            _gRollYL = g.YearLenRoll;
            _gRollYP = g.YearPctRoll;
        }

        static string ElemStateLabel(int st)
        {
            if (st == 1) return ModL10n.T("气", "Gas");
            if (st == 2) return ModL10n.T("液", "Liq");
            return ModL10n.T("固", "Solid");
        }

        void SelectElementRow(ModElementRow el)
        {
            if (el == null) return;
            _worldTargetIsSpawn = false;
            _selElemHash = el.Hash;
            _selElemName = el.Name;
            _selElemState = el.State;
            _selElemLowC = el.LowTempC;
            _selElemHighC = el.HighTempC;
            _selElemHasLow = el.HasLowTemp;
            _selElemHasHigh = el.HasHighTemp;
            _selElemMaxMass = el.MaxMass;
            _selElemDefMass = el.DefMass > 0f ? el.DefMass : el.MaxMass;
            _selElemDefTempC = el.DefTempC;
        }

        void SelectSpawnRow(ModSpawnRow r)
        {
            if (r == null) return;
            _worldTargetIsSpawn = true;
            _selSpawnId = r.Id;
            _spawnEntityTempInput = r.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture);
        }

        void ApplyElemPresetMod(string zhKey, string enKey, float mass, float tempC)
        {
            EnsureElementsLoaded();
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if (el.Name.IndexOf(zhKey, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    el.Name.IndexOf(enKey, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SelectElementRow(el);
                    break;
                }
            }
            _spawnMassInput = mass.ToString("0.##", CultureInfo.InvariantCulture);
            _spawnTempInput = tempC.ToString("0.#", CultureInfo.InvariantCulture);
            Log(ModL10n.F("[提示] 已切换刷物预设：{0} ({1} kg, {2}℃)", "[Preset] Element set: {0} ({1} kg, {2}°C)",
                _selElemName, _spawnMassInput, _spawnTempInput), false);
        }

        void CycleFavoriteElementMod()
        {
            EnsureElementsLoaded();
            List<ModElementRow> favs = new List<ModElementRow>();
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if (ModStorage.FavoriteElements.Contains(el.Name) || ModStorage.FavoriteElements.Contains(el.Hash.ToString(CultureInfo.InvariantCulture)))
                    favs.Add(el);
            }
            if (favs.Count == 0)
            {
                if (_elements.Count > 0) SelectElementRow(_elements[0]);
                return;
            }
            _favCycleIdx = (_favCycleIdx + 1) % favs.Count;
            SelectElementRow(favs[_favCycleIdx]);
        }

        void EnsureElementsLoaded()
        {
            if (_elements.Count > 0 || !_inSave) return;
            string p, e;
            if (ExecOk("HELPERCMD ELEMCATALOG", out p, out e) && !string.IsNullOrEmpty(p))
            {
                string[] lines = p.Replace("\r\n", "\n").Split('\n');
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] c = lines[i].Split('\t');
                    if (c.Length < 12) continue;
                    int hash, st;
                    float mm = 0f, dm = 0f, loC = 0f, hiC = 0f, defTC = 20f;
                    if (!int.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash)) continue;
                    int.TryParse(c[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out st);
                    float.TryParse(c[4], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
                    float.TryParse(c[5], NumberStyles.Float, CultureInfo.InvariantCulture, out dm);
                    bool hasLo = c[6].Length > 0 && float.TryParse(c[6], NumberStyles.Float, CultureInfo.InvariantCulture, out loC);
                    bool hasHi = c[7].Length > 0 && float.TryParse(c[7], NumberStyles.Float, CultureInfo.InvariantCulture, out hiC);
                    float.TryParse(c[8], NumberStyles.Float, CultureInfo.InvariantCulture, out defTC);
                    ModElementRow row = new ModElementRow
                    {
                        Hash = hash,
                        IdName = c[2],
                        State = st & 3,
                        MaxMass = mm,
                        DefMass = dm > 0f ? dm : mm,
                        DefTempC = defTC,
                        HasLowTemp = hasLo,
                        LowTempC = loC,
                        HasHighTemp = hasHi,
                        HighTempC = hiC,
                        MatCat = c[9],
                        Name = c[11]
                    };
                    if (c[10].Length > 0)
                    {
                        string[] ut = c[10].Split(',');
                        for (int u = 0; u < ut.Length; u++)
                            if (ut[u].Length > 0) row.Uses.Add(ut[u]);
                    }
                    _elements.Add(row);
                }
            }
            if (_elements.Count == 0 && ExecOk("ELEMENTS", out p, out e))
            {
                string[] lines = p.Replace("\r\n", "\n").Split('\n');
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] c = lines[i].Split('|');
                    if (c.Length < 7) continue;
                    int hash, st;
                    float mm, loK = 273.15f, hiK = 373.15f;
                    if (!int.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash)) continue;
                    int.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out st);
                    float.TryParse(c[3], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
                    float.TryParse(c[4], NumberStyles.Float, CultureInfo.InvariantCulture, out loK);
                    float.TryParse(c[5], NumberStyles.Float, CultureInfo.InvariantCulture, out hiK);
                    int baseSt = st & 3;
                    if (baseSt == 0) continue;
                    _elements.Add(new ModElementRow
                    {
                        Hash = hash,
                        State = baseSt,
                        MaxMass = baseSt == 1 && mm <= 0.01f ? 20f : mm,
                        DefMass = baseSt == 1 ? 2f : (mm > 0.01f ? mm : 100f),
                        DefTempC = 20f,
                        HasLowTemp = loK > 0.5f && loK < 9990f,
                        LowTempC = loK - 273.15f,
                        HasHighTemp = hiK > 0.5f && hiK < 9990f,
                        HighTempC = hiK - 273.15f,
                        Name = c[6]
                    });
                }
            }
            if (_elements.Count > 0)
            {
                for (int i = 0; i < _elements.Count; i++)
                {
                    if (_elements[i].Hash == _selElemHash &&
                        (string.IsNullOrEmpty(_selElemName) || _selElemName == "氧气" || _selElemName == "Oxygen"))
                    {
                        SelectElementRow(_elements[i]);
                        break;
                    }
                }
            }
        }

        void DoSpawnSelectedElementAtCursor()
        {
            if (!_inSave) return;
            EnsureBackupOnce();
            float mass, tempC;
            if (!float.TryParse(_spawnMassInput, NumberStyles.Float, CultureInfo.InvariantCulture, out mass) || mass <= 0f) mass = 100f;
            if (!float.TryParse(_spawnTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out tempC)) tempC = 20f;
            float tempK = tempC + 273.15f;
            string p, e;
            if (_selElemState == 3)
            {
                string cmd = string.Format(CultureInfo.InvariantCulture, "HELPERCMD CELLSOLID {0} {1:0.###} {2:0.##} {3}",
                    _selElemHash, mass, tempK, _solidForceOverwrite ? 1 : 0);
                if (ExecOk(cmd, out p, out e))
                {
                    Log(ModL10n.T("[完成] 自然固体已生成：", "[Done] Natural tile spawned: ") + _selElemName, true);
                    PopFx(ModL10n.T("已生成 ", "Spawned ") + _selElemName);
                    RefreshUndoStatus();
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            else
            {
                string cmd = string.Format(CultureInfo.InvariantCulture, "HELPERCMD CELLSPAWNCURSOR {0} {1:0.###} {2:0.##}",
                    _selElemHash, mass, tempK);
                if (ExecOk(cmd, out p, out e))
                {
                    Log(ModL10n.F("[完成] 已刷入 {0} ({1} kg)", "[Done] Spawned {0} ({1} kg)", _selElemName, mass), true);
                    PopFx(ModL10n.T("已刷入 ", "Spawned ") + _selElemName);
                    RefreshUndoStatus();
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
        }

        void DoCellTemp(bool neg)
        {
            float d;
            if (!float.TryParse(_deltaTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) d = 20f;
            DoCellTempValue(neg ? -Math.Abs(d) : Math.Abs(d));
        }

        void DoCellTempValue(float delta)
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD CELLTEMP " + delta.ToString("0.##", CultureInfo.InvariantCulture), out p, out e))
            {
                string msg = ModL10n.F("调温 {0:+0.#;-0.#;0}°C", "Temp {0:+0.#;-0.#;0}°C", delta);
                Log(ModL10n.T("[完成] ", "[Done] ") + msg, true);
                PopFx(msg);
                RefreshUndoStatus();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoCellVac(int r)
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD CELLVAC " + r.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                Log(ModL10n.T("[完成] 已清理周围气体", "[Done] Vacuum cleared"), true);
                PopFx(ModL10n.T("已抽真空", "Vacuumed"));
                RefreshUndoStatus();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoConduitVac(string mode)
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD CONDUITVAC " + mode, out p, out e))
            {
                Log(ModL10n.T("[完成] 管道已清理", "[Done] Conduit cleared"), true);
                PopFx(ModL10n.T("管道已清理", "Conduit Cleared"));
                RefreshUndoStatus();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoCellUndo()
        {
            string p, e;
            if (ExecOk("HELPERCMD CELLUNDO", out p, out e))
            {
                string lbl = ParseSpawnKvString(p, "label");
                if (string.IsNullOrEmpty(lbl)) lbl = ModL10n.T("上次操作", "last action");
                Log(ModL10n.T("[完成] 已撤销：", "[Done] Undone: ") + lbl, true);
                PopFx(ModL10n.T("已撤销：", "Undone: ") + lbl);
                RefreshUndoStatus();
                RefreshSpawnUndoState();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void RefreshUndoStatus()
        {
            if (!_inSave) { _undoCount = 0; _undoLabel = ""; return; }
            string p, e;
            if (!ExecOk("HELPERCMD UNDOSTATUS", out p, out e) || string.IsNullOrEmpty(p)) return;
            int bar = p.IndexOf('|');
            string head = bar >= 0 ? p.Substring(0, bar) : p;
            _undoLabel = bar >= 0 ? p.Substring(bar + 1).Trim() : "";
            int col = head.IndexOf(':');
            if (col >= 0) int.TryParse(head.Substring(col + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _undoCount);
        }

        void RefreshGeysers()
        {
            _geysers.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD GEYSERLIST", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 24) continue;
                int id;
                if (!int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                ModGeyserRow g = new ModGeyserRow
                {
                    InstId = id,
                    WorldId = ParseI(c, 1),
                    WorldName = c[2],
                    X = ParseI(c, 3),
                    Y = ParseI(c, 4),
                    PrefabId = c[5],
                    RawTypeId = c[6],
                    Category = c[7],
                    DisplayName = c[8],
                    Studied = c[9] == "1",
                    AvgGps = ParseF(c, 10),
                    EmitGps = ParseF(c, 11),
                    TempC = ParseF(c, 12),
                    EruptSec = ParseF(c, 13),
                    IdleSec = ParseF(c, 14),
                    ActiveCycles = ParseF(c, 15),
                    DormantCycles = ParseF(c, 16),
                    Grade = ParseI(c, 17),
                    Percentile = ParseF(c, 18),
                    RateRoll = ParseF(c, 19),
                    IterLenRoll = ParseF(c, 20),
                    IterPctRoll = ParseF(c, 21),
                    YearLenRoll = ParseF(c, 22),
                    YearPctRoll = ParseF(c, 23)
                };
                if (c.Length >= 36)
                {
                    g.MinAvgGps = ParseF(c, 24);
                    g.MaxAvgGps = ParseF(c, 25);
                    g.MinRateKgCycle = ParseF(c, 26);
                    g.MaxRateKgCycle = ParseF(c, 27);
                    g.MinYearPct = ParseF(c, 28);
                    g.MaxYearPct = ParseF(c, 29);
                    g.MinIterPct = ParseF(c, 30);
                    g.MaxIterPct = ParseF(c, 31);
                    g.MinIterLenSec = ParseF(c, 32);
                    g.MaxIterLenSec = ParseF(c, 33);
                    g.MinYearLenSec = ParseF(c, 34);
                    g.MaxYearLenSec = ParseF(c, 35);
                }
                _geysers.Add(g);
            }
            if (_geysers.Count > 0)
            {
                bool found = false;
                for (int i = 0; i < _geysers.Count; i++)
                {
                    if (_geysers[i].InstId == _selGeyserInstId) { LoadSelectedGeyserRolls(_geysers[i]); found = true; break; }
                }
                if (!found) { _selGeyserInstId = _geysers[0].InstId; LoadSelectedGeyserRolls(_geysers[0]); }
            }
        }

        void RefreshGeyserCatalog()
        {
            _geyserCatalog.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD GEYSERCATALOG", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 7) continue;
                _geyserCatalog.Add(new ModGeyserCatalogItem
                {
                    PrefabId = c[0],
                    RawTypeId = c[1],
                    Category = c[2],
                    DisplayName = c[3],
                    TempC = ParseF(c, 4),
                    MinAvgGps = ParseF(c, 5),
                    MaxAvgGps = ParseF(c, 6)
                });
            }
        }

        // ==================== POP-OUT: WIN_CREATURESPAWN (CreatureSpawnForm Parity) ====================

        void DrawCreatureSpawnWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("小动物与蛋生成", "Critter & Egg Spawner"),
                ModL10n.F("共 {0} 项", "{0} entries", _spawnRows.Count),
                false, ref _creatureSpawnShaded, out closed);
            if (closed) { _showCreatureSpawn = false; return; }
            if (_creatureSpawnShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _spawnRows.Count == 0) RefreshSpawnCatalog();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新目录", "Refresh Catalog"), ModUiTheme.ButtonStyle, GUILayout.Width(104f), GUILayout.Height(26f)))
                RefreshSpawnCatalog();
            ModUiTheme.DrawBadge(ModL10n.F("撤销栈 {0} 批 · 最近 {1} 个", "{0} undo batches · latest {1}", _spawnUndoCount, _spawnUndoLast),
                _spawnUndoCount > 0 ? 1 : 0, GUILayout.Width(196f), GUILayout.Height(24f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            string[] kinds = new string[]
            {
                ModL10n.T("全部", "All"),
                ModL10n.T("蛋", "Eggs"),
                ModL10n.T("幼崽", "Babies"),
                ModL10n.T("成体", "Adults"),
                ModL10n.T("数据磁盘", "Data Banks")
            };
            _spawnKindTab = ModUiTheme.DrawPillTabs(_spawnKindTab, kinds, 26f);
            GUILayout.Space(4f);
            _spawnFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _spawnFilter, 44f, 220f);
            GUILayout.Space(4f);

            int shown = 0;
            string kw = (_spawnFilter ?? "").Trim();
            string kindKey = SpawnKindKey(_spawnKindTab);
            _spawnListScroll = GUILayout.BeginScrollView(_spawnListScroll, GUILayout.Height(212f));
            for (int i = 0; i < _spawnRows.Count; i++)
            {
                ModSpawnRow r = _spawnRows[i];
                if (kindKey != null && r.Kind != kindKey) continue;
                if (kw.Length > 0
                    && r.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Species.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                shown++;
                bool sel = string.Equals(_selSpawnId, r.Id, StringComparison.OrdinalIgnoreCase);
                string lbl = (sel ? "● " : "") + "[" + SpawnKindLabel(r.Kind) + "] " + r.Name;
                if (GUILayout.Button(lbl, sel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                    _selSpawnId = r.Id;
            }
            GUILayout.EndScrollView();

            ModSpawnRow cur = FindSpawnRow(_selSpawnId);
            bool isItem = (cur != null && cur.Kind == "item");
            bool isCreature = (cur != null && (cur.Kind == "baby" || cur.Kind == "adult"));
            float maxCnt = isItem ? 500f : 20f;

            GUILayout.Label(ModL10n.F("匹配 {0} 项", "{0} matched", shown), ModUiTheme.SubLabelStyle);
            GUILayout.Label(cur == null ? ModL10n.T("先在列表里选一个对象。", "Pick an entry first.") : SpawnRowDetail(cur),
                ModUiTheme.SubLabelStyle);

            GUILayout.Space(4f);
            string[] targetModes = new string[]
            {
                ModL10n.T("选中格（虚线框）", "Selected Tile"),
                ModL10n.T("镜头中心", "Camera"),
                ModL10n.T("打印舱旁", "Printing Pod"),
                ModL10n.T("指定坐标", "Coords")
            };
            _spawnTargetMode = ModUiTheme.DrawPillTabs(_spawnTargetMode, targetModes, 24f);

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("数量", "Count"), ModUiTheme.BoldLabelStyle, GUILayout.Width(38f));
            ModUiTheme.DrawNumStepper(ref _spawnCountInput, 1f, maxCnt, isItem ? 10f : 1f, "0", 58f);
            if (isItem)
            {
                if (GUILayout.Button("+10", ModUiTheme.ChipOffStyle, GUILayout.Width(42f))) _spawnCountInput = "10";
                if (GUILayout.Button("+50", ModUiTheme.ChipOffStyle, GUILayout.Width(42f))) _spawnCountInput = "50";
                if (GUILayout.Button("+100", ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) _spawnCountInput = "100";
            }
            if (isCreature)
                _spawnTame = ModUiTheme.DrawCheck(_spawnTame, ModL10n.T("生成时已驯化", "Tamed"));
            if (_spawnTargetMode == 3)
            {
                GUILayout.Label("X", ModUiTheme.SubLabelStyle, GUILayout.Width(14f));
                ModUiTheme.DrawNumStepper(ref _spawnXInput, 0f, 4096f, 1f, "0", 58f);
                GUILayout.Label("Y", ModUiTheme.SubLabelStyle, GUILayout.Width(14f));
                ModUiTheme.DrawNumStepper(ref _spawnYInput, 0f, 4096f, 1f, "0", 58f);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("生成到目标格", "Spawn at Target"), ModUiTheme.AccButtonStyle, GUILayout.Height(30f), GUILayout.Width(148f)))
                DoSpawnCreature();
            if (GUILayout.Button(ModL10n.T("撤销生成", "Undo Spawn"), ModUiTheme.ButtonStyle, GUILayout.Height(30f), GUILayout.Width(100f)))
                DoSpawnCreatureUndo();
            if (_spawnLastX >= 0 && _spawnLastY >= 0
                && GUILayout.Button(ModL10n.F("定位 ({0},{1})", "Locate ({0},{1})", _spawnLastX, _spawnLastY),
                    ModUiTheme.ButtonStyle, GUILayout.Height(30f), GUILayout.Width(120f)))
            {
                string fp, fe;
                ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1}", _spawnLastX, _spawnLastY), out fp, out fe);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("默认生成到游戏内左键选中的格子（白色虚线框内）；不阻挡牧场建筑，仅拒绝固体砖与太空。数据磁盘以单堆生成（最多 500）。",
                "Defaults to the tile you left-clicked in-game (white dashed box); allows ranch buildings, rejects solids & space. Data Banks stack up to 500."),
                ModUiTheme.SubLabelStyle);
            GUI.enabled = true;
        }

        static string SpawnKindKey(int tab)
        {
            if (tab == 1) return "egg";
            if (tab == 2) return "baby";
            if (tab == 3) return "adult";
            if (tab == 4) return "item";
            return null;
        }

        static string SpawnKindLabel(string kind)
        {
            if (kind == "egg") return ModL10n.T("蛋", "Egg");
            if (kind == "baby") return ModL10n.T("幼崽", "Baby");
            if (kind == "adult") return ModL10n.T("成体", "Adult");
            return ModL10n.T("特殊固体", "Solid Item");
        }

        ModSpawnRow FindSpawnRow(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _spawnRows.Count; i++)
                if (string.Equals(_spawnRows[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _spawnRows[i];
            return null;
        }

        string SpawnRowDetail(ModSpawnRow r)
        {
            string linkName = r.Link;
            ModSpawnRow linked = FindSpawnRow(r.Link);
            if (linked != null) linkName = linked.Name;
            if (r.Kind == "egg")
                return ModL10n.F("蛋 · 孵化后得到：{0}", "Egg · hatches into: {0}", linkName) + "   ·   " + r.Id;
            if (r.Kind == "baby")
                return ModL10n.F("幼崽 · 长大后成为：{0}", "Baby · grows into: {0}", linkName) + "   ·   " + r.Id;
            if (r.Kind == "adult")
            {
                return (string.IsNullOrEmpty(r.Link)
                    ? ModL10n.T("成体 · 该小动物不产蛋", "Adult · this critter lays no eggs")
                    : ModL10n.F("成体 · 可产蛋：{0}", "Adult · lays: {0}", linkName)) + "   ·   " + r.Id;
            }
            return ModL10n.T("物品 · 数据磁盘，可直接用于研究", "Item · data bank, ready for research") + "   ·   " + r.Id;
        }

        void DrawBrowserExtraSpawnPanel(string targetKind)
        {
            bool isSeed = (targetKind == "seed");
            string[] keys = isSeed
                ? new string[] { "all", "crop", "decor", "util", "dlc" }
                : new string[] { "all", "suit", "artifact", "food", "med", "special" };
            string[] labels = isSeed
                ? new string[] { ModL10n.T("全部", "All"), ModL10n.T("粮食", "Crop"), ModL10n.T("装饰", "Decor"), ModL10n.T("实用/工业", "Utility"), ModL10n.T("DLC专属", "DLC") }
                : new string[] { ModL10n.T("全部", "All"), ModL10n.T("装备/服", "Suits"), ModL10n.T("太空文物", "Artifacts"), ModL10n.T("食物", "Food"), ModL10n.T("药物", "Med"), ModL10n.T("特殊道具", "Special") };

            int curIdx = 0;
            for (int i = 0; i < keys.Length; i++) if (string.Equals(_elemSubUse, keys[i], StringComparison.OrdinalIgnoreCase)) { curIdx = i; break; }
            int nextIdx = ModUiTheme.DrawPillTabs(curIdx, labels, 24f);
            if (nextIdx != curIdx) _elemSubUse = keys[nextIdx];
            string sub = keys[nextIdx];
            GUILayout.Space(4f);

            string kw = (_spawnFilter ?? "").Trim();
            List<ModSpawnRow> filtered = new List<ModSpawnRow>();
            for (int i = 0; i < _spawnRows.Count; i++)
            {
                ModSpawnRow r = _spawnRows[i];
                if (r.Kind != targetKind) continue;
                if (sub != "all")
                {
                    if (sub == "dlc")
                    {
                        if (!r.SubTags.Contains("exp1") && !r.SubTags.Contains("dlc2") && !r.SubTags.Contains("dlc4") && !r.SubTags.Contains("dlc5")) continue;
                    }
                    else if (!r.SubTags.Contains(sub)) continue;
                }
                if (kw.Length > 0 && r.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 && r.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(r);
            }

            GUILayout.BeginHorizontal();
            _spawnFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _spawnFilter, 40f, 200f);
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(ModL10n.F("匹配 {0} 项", "{0} matched", filtered.Count), 0, GUILayout.Width(96f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            _spawnListScroll = GUILayout.BeginScrollView(_spawnListScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < filtered.Count; i++)
            {
                ModSpawnRow r = filtered[i];
                bool isSel = (_worldTargetIsSpawn && string.Equals(_selSpawnId, r.Id, StringComparison.OrdinalIgnoreCase));
                Rect rowR = GUILayoutUtility.GetRect(0f, 24f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(rowR.x, rowR.y, 3f, rowR.height), ModUiTheme.Acc);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && rowR.Contains(Event.current.mousePosition))
                { SelectSpawnRow(r); Event.current.Use(); }
                GUI.Label(new Rect(rowR.x + 8f, rowR.y, 240f, rowR.height), r.Name, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + 254f, rowR.y, 90f, rowR.height), r.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture) + "℃", ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + 350f, rowR.y, Math.Max(80f, rowR.width - 356f), rowR.height), r.Id, ModUiTheme.TableCellSubStyle);
            }
            GUILayout.EndScrollView();

            ModSpawnRow sel = _worldTargetIsSpawn ? FindSpawnRow(_selSpawnId) : null;
            if (sel != null && sel.Kind == targetKind)
            {
                bool nonStack = (sel.Kind == "item") && (sel.SubTags.Contains("suit") || sel.SubTags.Contains("artifact") || string.Equals(sel.Id, "GeneShufflerRecharge", StringComparison.OrdinalIgnoreCase));
                GUILayout.Space(4f);
                ModUiTheme.BeginCard(null);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("数量", "Count"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnCountInput, 1f, nonStack ? 20f : 500f, 1f, "0", 52f);
                GUILayout.Label(ModL10n.T("温度", "Temp"), ModUiTheme.BoldLabelStyle, GUILayout.Width(34f));
                ModUiTheme.DrawNumStepper(ref _spawnEntityTempInput, -271f, 9726f, 5f, "0.#", 52f);
                GUILayout.Label("℃", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
                if (GUILayout.Button(ModL10n.T("立即生成", "Spawn Now"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f))) DoSpawnCreature();
                if (GUILayout.Button(ModL10n.T("选定返回", "Confirm"), ModUiTheme.ButtonStyle, GUILayout.Width(82f))) _showElemPicker = false;
                GUILayout.EndHorizontal();
                ModUiTheme.EndCard();
            }
        }

        void RefreshSpawnCatalog()
        {
            _spawnRows.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD SPAWNCATALOG refresh", out p, out e))
            {
                Log(ModL10n.T("[失败] 读取小动物目录：", "[Failed] Load critter catalog: ") + ModL10n.HumanizeErr(e), true);
                return;
            }
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 3) continue;
                ModSpawnRow r = new ModSpawnRow();
                r.Kind = c[0].Trim();
                r.Id = c[1].Trim();
                r.Name = c[2].Trim();
                r.Link = c.Length >= 4 ? c[3].Trim() : "";
                r.Species = c.Length >= 5 ? c[4].Trim() : "";
                if (c.Length >= 6)
                {
                    float dt;
                    if (float.TryParse(c[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dt))
                        r.DefaultTempC = dt;
                }
                if (c.Length >= 8)
                {
                    float cLo, cHi;
                    if (c[6].Trim().Length > 0 && float.TryParse(c[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out cLo))
                        r.ComfortMinC = cLo;
                    if (c[7].Trim().Length > 0 && float.TryParse(c[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out cHi))
                        r.ComfortMaxC = cHi;
                }
                if (c.Length >= 9 && c[8].Trim().Length > 0)
                {
                    string[] ts = c[8].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int ti = 0; ti < ts.Length; ti++) r.SubTags.Add(ts[ti].Trim());
                }
                if (r.Id.Length == 0) continue;
                if (r.Name.Length == 0) r.Name = r.Id;
                _spawnRows.Add(r);
            }
            if (FindSpawnRow(_selSpawnId) == null && _spawnRows.Count > 0) _selSpawnId = _spawnRows[0].Id;
            RefreshSpawnUndoState();
        }

        void DoSpawnCreature()
        {
            if (!_inSave) return;
            ModSpawnRow r = FindSpawnRow(_selSpawnId);
            if (r == null)
            {
                Log(ModL10n.T("[提示] 请先选择要生成的对象", "[Info] Select an entry first"), true);
                return;
            }
            EnsureBackupOnce();
            bool isItem = (r.Kind == "item");
            int maxCnt = isItem ? 500 : 20;
            int count;
            if (!int.TryParse((_spawnCountInput ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out count)) count = 1;
            if (count < 1) count = 1;
            if (count > maxCnt) count = maxCnt;
            string spec = "selected";
            if (_spawnTargetMode == 1) spec = "camera";
            else if (_spawnTargetMode == 2) spec = "pod";
            else if (_spawnTargetMode == 3)
            {
                int x, y;
                if (!int.TryParse((_spawnXInput ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) x = 0;
                if (!int.TryParse((_spawnYInput ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out y)) y = 0;
                if (x < 0) x = 0;
                if (y < 0) y = 0;
                spec = x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture);
            }
            int tameFlag = (_spawnTame && (r.Kind == "baby" || r.Kind == "adult")) ? 1 : 0;
            float spawnTempC = r.DefaultTempC;
            if (!float.TryParse((_spawnEntityTempInput ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out spawnTempC))
                spawnTempC = r.DefaultTempC;
            float spawnTempK = Math.Max(1.5f, Math.Min(9999f, spawnTempC + 273.15f));
            string p, e;
            string cmd = "HELPERCMD SPAWNENTITY " + r.Id + "|" + spec + "|"
                + count.ToString(CultureInfo.InvariantCulture) + "|"
                + tameFlag.ToString(CultureInfo.InvariantCulture) + "|"
                + spawnTempK.ToString("0.##", CultureInfo.InvariantCulture);
            if (ExecOk(cmd, out p, out e))
            {
                int done = ParseSpawnKvInt(p, "spawned");
                if (done <= 0) done = count;
                int sx = ParseSpawnKvInt(p, "x");
                int sy = ParseSpawnKvInt(p, "y");
                int tamed = ParseSpawnKvInt(p, "tame");
                string tmpVal = ParseSpawnKvString(p, "temp");
                if (sx >= 0 && sy >= 0) { _spawnLastX = sx; _spawnLastY = sy; }
                string pos = (sx >= 0 && sy >= 0) ? (" (" + sx + "," + sy + ")") : "";
                string tameTxt = tamed > 0 ? ModL10n.T(" · 已驯化", " · tamed") : "";
                string tempTxt = !string.IsNullOrEmpty(tmpVal) ? (" · " + tmpVal + "℃") : "";
                Log(ModL10n.F("[完成] 已生成 {0} 个 {1}{2}{3}{4}", "[Done] Spawned {0} × {1}{2}{3}{4}", done, r.Name, pos, tempTxt, tameTxt), true);
                PopFx(ModL10n.T("已生成 ", "Spawned ") + r.Name);
                RefreshSpawnUndoState();
                RefreshUndoStatus();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoSpawnCreatureUndo()
        {
            if (!_inSave) return;
            string p, e;
            if (!ExecOk("HELPERCMD SPAWNUNDO", out p, out e))
            {
                Log(ModL10n.T("[提示] 没有可撤销的生成", "[Info] Nothing to undo"), true);
                RefreshSpawnUndoState();
                return;
            }
            int removed = ParseSpawnKvInt(p, "removed");
            string lbl = ParseSpawnKvString(p, "label");
            if (!string.IsNullOrEmpty(lbl))
                Log(ModL10n.F("[完成] 已撤销：{0}（移除 {1} 个）", "[Done] Undone: {0} (removed {1})", lbl, removed), true);
            else
                Log(ModL10n.F("[完成] 撤销生成，移除 {0} 个对象", "[Done] Undo spawn, removed {0} objects", removed), true);
            RefreshSpawnUndoState();
            RefreshUndoStatus();
        }

        void RefreshSpawnUndoState()
        {
            string p, e;
            if (!ExecOk("HELPERCMD SPAWNUNDOSTATE", out p, out e))
            {
                _spawnUndoCount = 0;
                _spawnUndoLast = 0;
                return;
            }
            _spawnUndoCount = ParseSpawnKvInt(p, "count");
            _spawnUndoLast = ParseSpawnKvInt(p, "last");
        }

        static string ParseSpawnKvString(string payload, string key)
        {
            if (string.IsNullOrEmpty(payload)) return "";
            string[] parts = payload.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                if (!string.Equals(parts[i].Substring(0, colon), key, StringComparison.OrdinalIgnoreCase)) continue;
                return parts[i].Substring(colon + 1).Trim();
            }
            return "";
        }

        static int ParseSpawnKvInt(string payload, string key)
        {
            if (string.IsNullOrEmpty(payload)) return 0;
            string[] parts = payload.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                if (!string.Equals(parts[i].Substring(0, colon), key, StringComparison.OrdinalIgnoreCase)) continue;
                int v;
                if (int.TryParse(parts[i].Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            }
            return 0;
        }

        static int ParseI(string[] c, int idx)
        {
            int n = 0;
            if (idx >= 0 && idx < c.Length) int.TryParse(c[idx], NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            return n;
        }

        static float ParseF(string[] c, int idx)
        {
            float f = 0f;
            if (idx >= 0 && idx < c.Length) float.TryParse(c[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out f);
            return f;
        }
    }
}
