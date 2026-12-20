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
            public int State; // 1=Gas, 2=Liquid, 3=Solid
            public float MaxMass;
            public float LowTempC;
            public float HighTempC;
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
        int _elemCatTab; // 0=all, 1=solid, 2=liquid, 3=gas
        bool _elemOnlyFav;
        string _elemFilter = "";
        int _selElemHash = -1528777920; // Oxygen default
        string _selElemName = "";
        int _selElemState = 1;
        float _selElemLowC = -183f;
        float _selElemHighC = 9999f;
        int _favCycleIdx;
        string _spawnMassInput = "2";
        string _spawnTempInput = "20";
        string _deltaTempInput = "20";
        bool _solidForceOverwrite;
        int _undoCount;
        string _undoLabel = "";
        Vector2 _tabWorldScroll, _elemListScroll, _geyserListScroll, _geyserCatScroll;

        readonly List<ModGeyserRow> _geysers = new List<ModGeyserRow>();
        readonly List<ModGeyserCatalogItem> _geyserCatalog = new List<ModGeyserCatalogItem>();
        int _selGeyserInstId;
        int _geyserWorldFilter = -1; // -1 = all
        string _geyserCatFilter = "all";
        string _geyserCatSearch = "";
        float _gRollRate = 0.5f, _gRollIL = 0.5f, _gRollIP = 0.5f, _gRollYL = 0.5f, _gRollYP = 0.5f;
        bool _gKeepStudied = true;

        // ==================== TAB 3: 物质与世界 (EXE MainForm Tab 3 Parity) ====================

        void DrawTabWorldAndGeysers()
        {
            _tabWorldScroll = GUILayout.BeginScrollView(_tabWorldScroll);
            GUI.enabled = _inSave;
            EnsureElementsLoaded();
            if (string.IsNullOrEmpty(_selElemName)) _selElemName = ModL10n.T("氧气", "Oxygen");

            // Card 1: 目标格元素写入
            ModUiTheme.BeginCard(ModL10n.T("目标格元素写入（支持气体 / 液体 / 任意自然固体块）", "Tile Element Brush (Gas / Liquid / Natural Solid Tile)"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("选择元素…", "Pick Element…"), ModUiTheme.ButtonStyle, GUILayout.Width(108f), GUILayout.Height(26f)))
                OpenFloatingWindow(WIN_ELEMPICKER);
            string curStateLbl = ElemStateLabel(_selElemState);
            ModUiTheme.DrawBadge(_selElemName + " [" + curStateLbl + "]", 1, GUILayout.Width(168f), GUILayout.Height(24f));
            GUILayout.Label(ModL10n.F("相变边界：{0:0.#}℃ ~ {1:0.#}℃", "Phase range: {0:0.#}°C ~ {1:0.#}°C", _selElemLowC, _selElemHighC),
                ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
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

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("快捷", "Quick"), ModUiTheme.SubLabelStyle, GUILayout.Width(38f));
            if (GUILayout.Button(ModL10n.T("氧气", "O2"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("氧气", "Oxygen", 2f, 20f);
            if (GUILayout.Button(ModL10n.T("水", "Water"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("水", "Water", 1000f, 20f);
            if (GUILayout.Button(ModL10n.T("石油", "Oil"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("石油", "CrudeOil", 800f, 20f);
            if (GUILayout.Button(ModL10n.T("超冷剂", "SuperC"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("超冷", "SuperCoolant", 500f, -150f);
            if (GUILayout.Button(ModL10n.T("液氢", "Liq H2"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("液态氢", "LiquidHydrogen", 100f, -255f);
            if (GUILayout.Button(ModL10n.T("泥土", "Dirt"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("泥土", "Dirt", 1000f, 20f);
            if (GUILayout.Button(ModL10n.T("深渊晶石", "Abyss"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("深渊晶石", "Katairite", 500f, 20f);
            if (GUILayout.Button(ModL10n.T("花岗岩", "Granite"), ModUiTheme.ChipOffStyle)) ApplyElemPresetMod("花岗岩", "Granite", 1000f, 20f);
            if (GUILayout.Button(ModL10n.T("★ 收藏循环", "★ Cycle Fav"), ModUiTheme.ChipOnStyle)) CycleFavoriteElementMod();
            GUILayout.EndHorizontal();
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

        // ==================== POP-OUT: WIN_ELEMPICKER (ElementPickerForm Parity) ====================

        void DrawElemPickerWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("选择元素", "Select Element"),
                ModL10n.F("共 {0} 种", "{0} loaded", _elements.Count),
                false, ref _elemPickerShaded, out closed);
            if (closed) { _showElemPicker = false; return; }
            if (_elemPickerShaded) return;

            EnsureElementsLoaded();

            string[] cats = new string[]
            {
                ModL10n.T("全部", "All"),
                ModL10n.T("固体", "Solid"),
                ModL10n.T("液体", "Liquid"),
                ModL10n.T("气体", "Gas")
            };
            _elemCatTab = ModUiTheme.DrawPillTabs(_elemCatTab, cats, 26f);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _elemFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _elemFilter, 44f, 180f);
            _elemOnlyFav = ModUiTheme.DrawCheck(_elemOnlyFav, ModL10n.T("只看收藏", "Favorites only"));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            int shown = 0;
            string kw = (_elemFilter ?? "").Trim();
            _elemListScroll = GUILayout.BeginScrollView(_elemListScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if (_elemCatTab == 1 && el.State != 3) continue;
                if (_elemCatTab == 2 && el.State != 2) continue;
                if (_elemCatTab == 3 && el.State != 1) continue;
                bool isFav = ModStorage.FavoriteElements.Contains(el.Name) || ModStorage.FavoriteElements.Contains(el.Hash.ToString(CultureInfo.InvariantCulture));
                if (_elemOnlyFav && !isFav) continue;
                if (kw.Length > 0 && el.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                shown++;

                GUILayout.BeginHorizontal();
                string lbl = string.Format(CultureInfo.InvariantCulture, "{0}[{1}] {2}  ·  {3:0.#}~{4:0.#}℃  ·  {5:0.#}kg",
                    _selElemHash == el.Hash ? "● " : "", ElemStateLabel(el.State), el.Name, el.LowTempC, el.HighTempC, el.MaxMass);
                if (GUILayout.Button(lbl, _selElemHash == el.Hash ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                {
                    SelectElementRow(el);
                }
                if (GUILayout.Button(isFav ? "★" : "☆", isFav ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f)))
                {
                    if (isFav) ModStorage.FavoriteElements.Remove(el.Name);
                    else ModStorage.FavoriteElements.Add(el.Name);
                    ModStorage.Save();
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("匹配 {0} 项", "{0} matched", shown), 0, GUILayout.Width(100f));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("确定选择", "Confirm"), ModUiTheme.AccButtonStyle, GUILayout.Width(100f)))
                _showElemPicker = false;
            if (GUILayout.Button(ModL10n.T("关闭", "Close"), ModUiTheme.ButtonStyle, GUILayout.Width(72f)))
                _showElemPicker = false;
            GUILayout.EndHorizontal();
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

                // In-place replacement catalog
                ModUiTheme.BeginCard(ModL10n.T("原位更换喷泉 / 火山种类（保留坐标与状态）", "Replace Geyser / Volcano Type (In-Place)"));
                GUILayout.BeginHorizontal();
                _geyserCatSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索种类", "Search"), _geyserCatSearch, 58f, 180f);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                _geyserCatScroll = GUILayout.BeginScrollView(_geyserCatScroll, GUILayout.Height(140f));
                string ckw = (_geyserCatSearch ?? "").Trim();
                for (int i = 0; i < _geyserCatalog.Count; i++)
                {
                    ModGeyserCatalogItem ci = _geyserCatalog[i];
                    if (ckw.Length > 0 && ci.DisplayName.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0 &&
                        ci.PrefabId.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2:0.#}℃ · {3:0}~{4:0} g/s)",
                        ModL10n.GeyserCategoryName(ci.Category), ci.DisplayName, ci.TempC, ci.MinAvgGps, ci.MaxAvgGps),
                        ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(ModL10n.T("原位替换", "Swap"), ModUiTheme.ChipOffStyle, GUILayout.Width(80f)))
                    {
                        EnsureBackupOnce();
                        string p, e;
                        string cmd = string.Format(CultureInfo.InvariantCulture,
                            "HELPERCMD GEYSERTYPE {0} {1} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6:0.###} {7}",
                            selected.InstId, ci.PrefabId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0");
                        if (ExecOk(cmd, out p, out e)) { Log(ModL10n.T("[完成] 已替换间歇泉为 ", "[Done] Geyser changed to ") + ci.DisplayName, true); RefreshGeysers(); }
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                ModUiTheme.EndCard();
            }
            else
            {
                GUILayout.Label(ModL10n.T("请在左侧选择一个间歇泉或火山，或点击上方「刷新列表」。", "Select a geyser on the left or click Refresh."), ModUiTheme.SubLabelStyle);
            }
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
            _selElemHash = el.Hash;
            _selElemName = el.Name;
            _selElemState = el.State;
            _selElemLowC = el.LowTempC;
            _selElemHighC = el.HighTempC;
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
            if (!ExecOk("ELEMENTS", out p, out e)) return;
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
                    MaxMass = mm,
                    LowTempC = loK - 273.15f,
                    HighTempC = hiK - 273.15f,
                    Name = c[6]
                });
            }
            if (_elements.Count > 0)
            {
                for (int i = 0; i < _elements.Count; i++)
                {
                    if (_elements[i].Hash == _selElemHash &&
                        (string.IsNullOrEmpty(_selElemName) || _selElemName == "氧气" || _selElemName == "Oxygen"))
                    {
                        _selElemName = _elements[i].Name;
                        _selElemState = _elements[i].State;
                        _selElemLowC = _elements[i].LowTempC;
                        _selElemHighC = _elements[i].HighTempC;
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
                Log(ModL10n.T("[完成] 已撤销上次地形/管道操作", "[Done] Last tile/conduit edit undone"), true);
                PopFx(ModL10n.T("已撤销操作", "Undone"));
                RefreshUndoStatus();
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
