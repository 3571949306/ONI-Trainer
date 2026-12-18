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
            public string Name = "";
            public string EnumName = "";
        }

        sealed class ModGeyserRow
        {
            public int InstId;
            public int WorldId;
            public string WorldName = "";
            public int X, Y;
            public string PrefabId = "";
            public string RawTypeId = "";
            public string DisplayName = "";
            public bool Studied;
            public float AvgGps, EmitGps, TempC, RateRoll, IterLenRoll, IterPctRoll, YearLenRoll, YearPctRoll;
        }

        sealed class ModGeyserCatalogItem
        {
            public string PrefabId = "";
            public string DisplayName = "";
            public float TempC, MinAvgGps, MaxAvgGps;
        }

        int _worldSubTab; // 0=刷物质/清管/温控 1=间歇泉与火山编辑器
        readonly List<ModElementRow> _elements = new List<ModElementRow>();
        int _elemCatTab; // 0=全部 1=气体 2=液体 3=固体 4=收藏
        string _elemFilter = "";
        int _selElemHash = -1528777920; // Oxygen default
        string _selElemName = "氧气";
        int _selElemState = 1;
        string _spawnMassInput = "100";
        string _spawnTempInput = "25";
        string _deltaTempInput = "20";
        bool _solidForceOverwrite;
        Vector2 _elemListScroll, _geyserListScroll, _geyserCatScroll;

        readonly List<ModGeyserRow> _geysers = new List<ModGeyserRow>();
        readonly List<ModGeyserCatalogItem> _geyserCatalog = new List<ModGeyserCatalogItem>();
        int _selGeyserIdx;
        float _gRollRate = 0.5f, _gRollIL = 0.5f, _gRollIP = 0.5f, _gRollYL = 0.5f, _gRollYP = 0.5f;
        bool _gKeepStudied = true;

        void DrawTabWorldAndGeysers()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷物质 · 温控 · 清管 · 撤销", "Brush · Temp · Conduits · Undo"), _worldSubTab == 0 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
                _worldSubTab = 0;
            if (GUILayout.Button(ModL10n.T("间歇泉 / 火山产率与种类编辑", "Geyser & Volcano Editor"), _worldSubTab == 1 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
            {
                _worldSubTab = 1;
                if (_inSave && _geysers.Count == 0) RefreshGeysers();
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            GUI.enabled = _inSave;
            if (_worldSubTab == 0) DrawWorldCellTools();
            else DrawGeyserEditorPanel();
            GUI.enabled = true;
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
                float mm;
                if (!int.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash)) continue;
                int.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out st);
                float.TryParse(c[3], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
                int baseSt = st & 3;
                if (baseSt == 0) continue;
                string nm = c[6];
                _elements.Add(new ModElementRow
                {
                    Hash = hash,
                    State = baseSt,
                    MaxMass = mm,
                    Name = nm,
                    EnumName = nm
                });
            }
        }

        void DrawWorldCellTools()
        {
            EnsureElementsLoaded();

            ModUiTheme.BeginCard(ModL10n.T("光标格操作（游戏内将鼠标悬停在目标格后按 F8 或点击）", "Cursor Brush (Hover over target tile in-game, then press F8 or click)"));
            GUILayout.BeginHorizontal();
            string curStateLbl = _selElemState == 1 ? ModL10n.T("气", "Gas") : (_selElemState == 2 ? ModL10n.T("液", "Liq") : ModL10n.T("固", "Solid"));
            GUILayout.Label(ModL10n.T("已选：", "Selected: ") + _selElemName + " (" + curStateLbl + ")",
                ModUiTheme.BoldLabelStyle, GUILayout.Width(210f));
            _spawnMassInput = ModUiTheme.LabeledInput(ModL10n.T("质量kg", "Mass kg"), _spawnMassInput, 52f, 56f);
            _spawnTempInput = ModUiTheme.LabeledInput(ModL10n.T("温度℃", "Temp °C"), _spawnTempInput, 52f, 52f);
            if (_selElemState != 3)
            {
                if (GUILayout.Button(ModL10n.T("刷入光标格 (F8)", "Spawn at Cursor (F8)"), ModUiTheme.AccButtonStyle)) DoSpawnSelectedElementAtCursor();
            }
            else
            {
                _solidForceOverwrite = GUILayout.Toggle(_solidForceOverwrite, ModL10n.T("覆盖已有固体", "Overwrite"), GUILayout.Width(100f));
                if (GUILayout.Button(ModL10n.T("生成自然固体块", "Spawn Natural Tile"), ModUiTheme.AccButtonStyle)) DoSpawnSelectedElementAtCursor();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _deltaTempInput = ModUiTheme.LabeledInput(ModL10n.T("调温增量℃", "Delta °C"), _deltaTempInput, 68f, 48f);
            if (GUILayout.Button(ModL10n.T("升温 (+Δ)", "Heat (+Δ)"), ModUiTheme.ButtonStyle)) DoCellTemp(false);
            if (GUILayout.Button(ModL10n.T("降温 (-Δ)", "Cool (-Δ)"), ModUiTheme.ButtonStyle)) DoCellTemp(true);
            if (GUILayout.Button(ModL10n.T("单格抽真空", "Vac 1x1"), ModUiTheme.ButtonStyle)) DoCellVac(0);
            if (GUILayout.Button(ModL10n.T("3×3 抽真空", "Vac 3x3"), ModUiTheme.ButtonStyle)) DoCellVac(1);
            if (GUILayout.Button(ModL10n.T("5×5 抽真空", "Vac 5x5"), ModUiTheme.ButtonStyle)) DoCellVac(2);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("清单格液管", "Clear Liquid Pipe"), ModUiTheme.ChipOffStyle)) DoConduitVac("liquid");
            if (GUILayout.Button(ModL10n.T("清单格气管", "Clear Gas Pipe"), ModUiTheme.ChipOffStyle)) DoConduitVac("gas");
            if (GUILayout.Button(ModL10n.T("清混合杂液杂气", "Clear Mixed"), ModUiTheme.ChipOffStyle)) DoConduitVac("mixed");
            if (GUILayout.Button(ModL10n.T("抽空整段连通管道", "Empty Whole Pipe"), ModUiTheme.ChipOffStyle)) DoConduitVac("segment");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("撤销上次操作", "Undo Last"), ModUiTheme.AccButtonStyle))
            {
                string p, e;
                if (ExecOk("HELPERCMD CELLUNDO", out p, out e))
                {
                    Log(ModL10n.T("[完成] 已撤销上次地形操作", "[Done] Last terrain edit undone"), true);
                    PopFx(ModL10n.T("已撤销操作", "Undone"));
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("元素目录与收藏 ({0} 种 · ★ 可固定到常用收藏栏)", "Elements & Favorites ({0} · ★ Pins to Favorites Bar)", _elements.Count));
            GUILayout.BeginHorizontal();
            string[] cats = new string[]
            {
                ModL10n.T("全部", "All"),
                ModL10n.T("气体", "Gas"),
                ModL10n.T("液体", "Liquid"),
                ModL10n.T("固体", "Solid"),
                ModL10n.T("★ 收藏", "★ Favorites")
            };
            for (int i = 0; i < cats.Length; i++)
            {
                if (ModUiTheme.ToggleButton(cats[i], _elemCatTab == i)) _elemCatTab = i;
            }
            GUILayout.FlexibleSpace();
            _elemFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _elemFilter, 46f, 140f);
            GUILayout.EndHorizontal();

            _elemListScroll = GUILayout.BeginScrollView(_elemListScroll, GUILayout.Height(250f));
            string kw = (_elemFilter ?? "").Trim();
            for (int i = 0; i < _elements.Count; i++)
            {
                ModElementRow el = _elements[i];
                if (_elemCatTab == 1 && el.State != 1) continue;
                if (_elemCatTab == 2 && el.State != 2) continue;
                if (_elemCatTab == 3 && el.State != 3) continue;
                bool isFav = ModStorage.FavoriteElements.Contains(el.Name) || ModStorage.FavoriteElements.Contains(el.Hash.ToString(CultureInfo.InvariantCulture));
                if (_elemCatTab == 4 && !isFav) continue;
                if (kw.Length > 0 && el.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;

                GUILayout.BeginHorizontal();
                string stTag = el.State == 1 ? ModL10n.T("[气]", "[Gas]") : (el.State == 2 ? ModL10n.T("[液]", "[Liq]") : ModL10n.T("[Solid]", "[Solid]"));
                if (el.State == 3 && !ModL10n.IsEnglish) stTag = "[固]";
                if (GUILayout.Button((_selElemHash == el.Hash ? "● " : "") + stTag + " " + el.Name + ModL10n.F("  (默认上限 {0} kg)", "  (Max {0} kg)", el.MaxMass),
                    _selElemHash == el.Hash ? ModUiTheme.ChipOnStyle : ModUiTheme.ButtonStyle, GUILayout.ExpandWidth(true)))
                {
                    _selElemHash = el.Hash;
                    _selElemName = el.Name;
                    _selElemState = el.State;
                }
                if (GUILayout.Button(isFav ? "★" : "☆", isFav ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f)))
                {
                    string key = el.Name;
                    if (isFav) ModStorage.FavoriteElements.Remove(key);
                    else ModStorage.FavoriteElements.Add(key);
                    ModStorage.Save();
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();
        }

        void DrawGeyserEditorPanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("刷新地图间歇泉列表 ({0})", "Refresh Geysers ({0})", _geysers.Count), ModUiTheme.AccButtonStyle))
                RefreshGeysers();
            if (GUILayout.Button(ModL10n.T("加载可替换种类表", "Load Geyser Types"), ModUiTheme.ButtonStyle))
                RefreshGeyserCatalog();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            // Left list
            GUILayout.BeginVertical(GUILayout.Width(280f));
            _geyserListScroll = GUILayout.BeginScrollView(_geyserListScroll, GUILayout.Height(430f));
            for (int i = 0; i < _geysers.Count; i++)
            {
                ModGeyserRow g = _geysers[i];
                string lbl = g.DisplayName + " · " + g.WorldName + " (" + g.X + "," + g.Y + ")";
                if (GUILayout.Button(lbl, _selGeyserIdx == i ? ModUiTheme.ChipOnStyle : ModUiTheme.ButtonStyle))
                {
                    _selGeyserIdx = i;
                    LoadSelectedGeyserRolls(g);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // Right details
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            if (_geysers.Count > 0 && _selGeyserIdx < _geysers.Count)
            {
                ModGeyserRow cur = _geysers[_selGeyserIdx];
                ModUiTheme.BeginCard(cur.DisplayName + " · (" + cur.X + "," + cur.Y + ")");
                GUILayout.Label(ModL10n.F(
                    "均产：{0:0.##} g/s · 喷发期：{1:0.##} g/s · 温度：{2:0.#}℃ · 已分析：{3}",
                    "Avg: {0:0.##} g/s · Emit: {1:0.##} g/s · Temp: {2:0.#}°C · Studied: {3}",
                    cur.AvgGps, cur.EmitGps, cur.TempC, cur.Studied ? ModL10n.T("是", "Yes") : ModL10n.T("否", "No")), ModUiTheme.LabelStyle);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModL10n.T("定位镜头到该泉", "Focus Camera"), ModUiTheme.AccButtonStyle))
                {
                    string p, e;
                    ExecOk("HELPERCMD GEYSERFOCUS " + cur.InstId.ToString(CultureInfo.InvariantCulture), out p, out e);
                }
                if (GUILayout.Button(ModL10n.T("设为最大产出 (100%)", "Max Output (100%)"), ModUiTheme.ButtonStyle))
                {
                    _gRollRate = 1f; _gRollIL = 0.5f; _gRollIP = 1f; _gRollYL = 0.5f; _gRollYP = 1f;
                }
                if (GUILayout.Button(ModL10n.T("恢复均值 (50%)", "Average (50%)"), ModUiTheme.ButtonStyle))
                {
                    _gRollRate = 0.5f; _gRollIL = 0.5f; _gRollIP = 0.5f; _gRollYL = 0.5f; _gRollYP = 0.5f;
                }
                GUILayout.EndHorizontal();

                _gRollRate = DrawRollSlider(ModL10n.T("喷发产率强度", "Emission Rate"), _gRollRate);
                _gRollIP = DrawRollSlider(ModL10n.T("单次喷发占比", "Eruption Ratio"), _gRollIP);
                _gRollYP = DrawRollSlider(ModL10n.T("活跃周期占比", "Active Ratio"), _gRollYP);
                _gRollIL = DrawRollSlider(ModL10n.T("喷发周期长度", "Eruption Period"), _gRollIL);
                _gRollYL = DrawRollSlider(ModL10n.T("活跃周期长度", "Active Period"), _gRollYL);

                GUILayout.BeginHorizontal();
                _gKeepStudied = GUILayout.Toggle(_gKeepStudied, ModL10n.T("同时标记为已分析", "Mark as Studied"));
                if (GUILayout.Button(ModL10n.T("应用产率设置", "Apply Output"), ModUiTheme.AccButtonStyle))
                {
                    EnsureBackupOnce();
                    string p, e;
                    string cmd = string.Format(CultureInfo.InvariantCulture,
                        "HELPERCMD GEYSERSET {0} {1:0.###} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6}",
                        cur.InstId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0");
                    if (ExecOk(cmd, out p, out e)) { Log(ModL10n.T("[完成] 间歇泉参数已更新", "[Done] Geyser output updated"), true); RefreshGeysers(); }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUILayout.EndHorizontal();
                ModUiTheme.EndCard();

                ModUiTheme.BeginCard(ModL10n.T("更换喷泉 / 火山种类（原位替换并保留状态）", "Replace Geyser / Volcano Type (In-Place)"));
                if (_geyserCatalog.Count == 0) RefreshGeyserCatalog();
                _geyserCatScroll = GUILayout.BeginScrollView(_geyserCatScroll, GUILayout.Height(155f));
                for (int i = 0; i < _geyserCatalog.Count; i++)
                {
                    ModGeyserCatalogItem ci = _geyserCatalog[i];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(ci.DisplayName + string.Format(CultureInfo.InvariantCulture, " ({0:0.#}°C, {1:0.##}~{2:0.##} g/s)", ci.TempC, ci.MinAvgGps, ci.MaxAvgGps),
                        ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(ModL10n.T("替换", "Swap"), ModUiTheme.ChipOffStyle, GUILayout.Width(52f)))
                    {
                        EnsureBackupOnce();
                        string p, e;
                        string cmd = string.Format(CultureInfo.InvariantCulture,
                            "HELPERCMD GEYSERTYPE {0} {1} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6:0.###} {7}",
                            cur.InstId, ci.PrefabId, _gRollRate, _gRollIL, _gRollIP, _gRollYL, _gRollYP, _gKeepStudied ? "1" : "0");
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
                GUILayout.Label(ModL10n.T("点击上方「刷新地图间歇泉列表」加载所有泉眼与火山。", "Click 'Refresh Geysers' above to load geysers and volcanoes."), ModUiTheme.SubLabelStyle);
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        static float DrawRollSlider(string label, float v)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, ModUiTheme.SubLabelStyle, GUILayout.Width(100f));
            v = GUILayout.HorizontalSlider(v, 0f, 1f, GUILayout.ExpandWidth(true));
            GUILayout.Label(v.ToString("0.00", CultureInfo.InvariantCulture), ModUiTheme.LabelStyle, GUILayout.Width(36f));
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

        void DoSpawnSelectedElementAtCursor()
        {
            if (!_inSave) return;
            EnsureBackupOnce();
            float mass, tempC;
            if (!float.TryParse(_spawnMassInput, NumberStyles.Float, CultureInfo.InvariantCulture, out mass) || mass <= 0f) mass = 100f;
            if (!float.TryParse(_spawnTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out tempC)) tempC = 25f;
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
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
        }

        void DoCellTemp(bool neg)
        {
            float d;
            if (!float.TryParse(_deltaTempInput, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) d = 20f;
            if (neg) d = -Math.Abs(d);
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD CELLTEMP " + d.ToString("0.##", CultureInfo.InvariantCulture), out p, out e))
            {
                string msg = ModL10n.F("调温 {0:+0.#;-0.#;0}°C", "Temp {0:+0.#;-0.#;0}°C", d);
                Log(ModL10n.T("[完成] ", "[Done] ") + msg, true);
                PopFx(msg);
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
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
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
                    DisplayName = c[8],
                    Studied = c[9] == "1",
                    AvgGps = ParseF(c, 10),
                    EmitGps = ParseF(c, 11),
                    TempC = ParseF(c, 12),
                    RateRoll = ParseF(c, 19),
                    IterLenRoll = ParseF(c, 20),
                    IterPctRoll = ParseF(c, 21),
                    YearLenRoll = ParseF(c, 22),
                    YearPctRoll = ParseF(c, 23)
                };
                _geysers.Add(g);
            }
            if (_geysers.Count > 0 && _selGeyserIdx < _geysers.Count)
                LoadSelectedGeyserRolls(_geysers[_selGeyserIdx]);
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
