using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModClusterChoice
        {
            public string FilePath = "";
            public string DisplayName = "";
            public string Prefix = "";
            public int WorldCount;
        }

        string _diagText = "";
        readonly List<string[]> _diagWorlds = new List<string[]>();
        readonly List<string[]> _diagDebris = new List<string[]>();
        readonly List<ModSnapshotInfo> _snapshots = new List<ModSnapshotInfo>();
        bool _snapLoaded;
        string _snapNoteInput = "关键节点";
        Vector2 _diagScroll, _snapScroll;

        // Tab 6: Seed / Preview / Starmap / Ledger (Available in BOTH Main Menu & In-Save!)
        readonly List<ModClusterChoice> _clusters = new List<ModClusterChoice>();
        bool _clustersLoaded;
        int _selClusterIdx;
        string _seedInput = "123456";
        string _worldIdxInput = "0";
        string _storyCodeInput = "";
        string _mixingCodeInput = "";
        bool _dlcExp1 = true, _dlc2 = true, _dlc3 = true, _dlc4 = true, _dlc5 = true;
        bool _dlcsInitialized;

        ModMapPreviewData _previewData;
        Texture2D _previewTex;
        readonly ModTextureCanvasState _previewCanvas = new ModTextureCanvasState();
        ModPreviewViewMode _previewMode = ModPreviewViewMode.ElementColor;
        string _previewLedger = "";
        Vector2 _poiScroll, _favSeedScroll;

        ModStarmapData _starmapData;
        Texture2D _starmapTex;
        readonly ModTextureCanvasState _starmapCanvas = new ModTextureCanvasState();
        int _seedSubTab; // 0=地图预览与总账 1=星图 2=单线程筛选与收藏

        bool _seedSearchActive;
        int _seedSearchCur;
        int _seedSearchChecked;
        string _seedMustTraits = "";
        string _seedBanTraits = "";
        string _seedSearchStatus = "";

        Vector2 _settingsScroll;

        // ---- Tab 5: Diagnostics & Persistent Save Snapshots ----

        void DrawTabToolsAndSnapshots()
        {
            GUI.enabled = _inSave;
            ModUiTheme.BeginCard(ModL10n.T("卡顿诊断与散落物一键清理", "Colony Health Check & Debris Cleanup"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("运行全存档诊断", "Run Diagnostics"), ModUiTheme.AccButtonStyle)) RefreshDiagnostics();
            if (GUILayout.Button(ModL10n.T("一键无损合并散落物", "Merge Ground Debris"), ModUiTheme.ButtonStyle))
            {
                EnsureBackupOnce();
                string p, e;
                if (ExecOk("HELPERCMD MERGEDEBRIS", out p, out e)) { Log(ModL10n.T("[完成] 散落物已合并", "[Done] Ground debris merged"), true); RefreshDiagnostics(); }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_diagText)) GUILayout.Label(_diagText, ModUiTheme.BoldLabelStyle);

            _diagScroll = GUILayout.BeginScrollView(_diagScroll, GUILayout.Height(150f));
            for (int i = 0; i < _diagWorlds.Count; i++)
            {
                string[] w = _diagWorlds[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.F("[星球] {0} · 散落 {1} · 生物 {2} · 管线 {3} · 最密格 {4}个",
                    "[World] {0} · Debris {1} · Critters {2} · Pipes {3} · Densest {4}",
                    w[1], w[2], w[3], w[5], w[7]), ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                int cell;
                if (int.TryParse(w[6], out cell) && cell > 0 && GUILayout.Button(ModL10n.T("跳最密格", "Jump Densest"), ModUiTheme.ChipOffStyle, GUILayout.Width(86f)))
                {
                    string p, e;
                    ExecOk("HELPERCMD FOCUSCELL " + cell, out p, out e);
                }
                GUILayout.EndHorizontal();
            }
            for (int i = 0; i < _diagDebris.Count; i++)
            {
                string[] d = _diagDebris[i];
                GUILayout.Label(ModL10n.F("  高堆积物：{0} ({1}) · {2} 堆 · {3} kg", "  Top Debris: {0} ({1}) · {2} stacks · {3} kg", d[1], d[0], d[2], d[3]), ModUiTheme.SubLabelStyle);
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("殖民地存档快照（随时备份，一键回滚）", "Colony Save Snapshots (Backup & Restore)"));
            if (_inSave && !_snapLoaded) RefreshSnapshots();
            GUILayout.BeginHorizontal();
            _snapNoteInput = ModUiTheme.LabeledInput(ModL10n.T("快照备注", "Label"), _snapNoteInput, 56f, 150f);
            if (GUILayout.Button(ModL10n.T("保存当前快照", "Create Snapshot"), ModUiTheme.AccButtonStyle, GUILayout.Width(112f)))
            {
                try
                {
                    string sp = ResolveSavePath();
                    ModSnapshotInfo si = ModStorage.CreateSnapshot(sp, _snapNoteInput);
                    RefreshSnapshots();
                    Log(ModL10n.T("[完成] 快照已保存：", "[Done] Snapshot saved: ") + si.FileName, true);
                }
                catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
            }
            if (GUILayout.Button(ModL10n.T("刷新列表", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(96f))) RefreshSnapshots();
            GUILayout.EndHorizontal();

            _snapScroll = GUILayout.BeginScrollView(_snapScroll, GUILayout.Height(165f));
            for (int i = 0; i < _snapshots.Count; i++)
            {
                ModSnapshotInfo s = _snapshots[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "{0} · {1:yyyy-MM-dd HH:mm} · {2:0.##} MB",
                    string.IsNullOrEmpty(s.Note) ? s.FileName : s.Note, s.CreatedAt, s.SizeBytes / (1024.0 * 1024.0)),
                    ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("恢复到磁盘", "Restore"), ModUiTheme.ChipOnStyle, GUILayout.Width(82f)))
                {
                    try
                    {
                        ModStorage.RestoreSnapshot(ResolveSavePath(), s.FullPath);
                        Log(ModL10n.T("[完成] 快照已恢复至存档文件（已留存还原前备份），请在暂停菜单重新载入。",
                            "[Done] Snapshot restored to save file (pre-restore backup kept). Reload from pause menu."), true);
                    }
                    catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
                }
                if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                {
                    ModStorage.DeleteSnapshot(s.FullPath);
                    RefreshSnapshots();
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();
            GUI.enabled = true;
        }

        // ---- Tab 6: Seed Finder, HD Map Preview, Starmap & Resource Ledger ----

        void EnsureClustersLoaded()
        {
            if (_clustersLoaded) return;
            _clustersLoaded = true;
            try
            {
                if (ProcGen.SettingsCache.clusterLayouts != null && ProcGen.SettingsCache.clusterLayouts.clusterCache != null)
                {
                    System.Reflection.MethodInfo mStrGet = null;
                    try { mStrGet = typeof(Strings).GetMethod("Get", new Type[] { typeof(string) }); }
                    catch { }
                    foreach (KeyValuePair<string, ProcGen.ClusterLayout> kv in ProcGen.SettingsCache.clusterLayouts.clusterCache)
                    {
                        ProcGen.ClusterLayout cl = kv.Value;
                        if (cl == null) continue;
                        if (cl.skip != ProcGen.ClusterLayout.Skip.Never) continue;
                        string disp = kv.Key;
                        try
                        {
                            if (!string.IsNullOrEmpty(cl.name) && mStrGet != null)
                            {
                                object seObj = mStrGet.Invoke(null, new object[] { cl.name });
                                if (seObj != null)
                                {
                                    System.Reflection.FieldInfo fStr = seObj.GetType().GetField("String");
                                    string sv = fStr != null ? (fStr.GetValue(seObj) as string) : null;
                                    if (!string.IsNullOrEmpty(sv)) disp = sv;
                                }
                            }
                        }
                        catch { }
                        _clusters.Add(new ModClusterChoice
                        {
                            FilePath = kv.Key,
                            DisplayName = disp,
                            Prefix = cl.coordinatePrefix ?? "",
                            WorldCount = cl.worldPlacements != null ? cl.worldPlacements.Count : 0
                        });
                    }
                    _clusters.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal));
                }
            }
            catch { }

            if (_clusters.Count == 0)
            {
                _clusters.Add(new ModClusterChoice { FilePath = "expansion1::clusters/SandstoneStartCluster", DisplayName = "经典砂岩星群", Prefix = "SNDST-C", WorldCount = 7 });
            }

            if (!_dlcsInitialized)
            {
                _dlcsInitialized = true;
                if (!_inSave)
                {
                    string p, e;
                    if (ExecOk("MENUCMD GETDLCS", out p, out e))
                    {
                        _dlcExp1 = p.Contains("EXPANSION1_ID=1");
                        _dlc2 = p.Contains("DLC2_ID=1");
                        _dlc3 = p.Contains("DLC3_ID=1");
                        _dlc4 = p.Contains("DLC4_ID=1");
                        _dlc5 = p.Contains("DLC5_ID=1");
                    }
                }
            }
        }

        string BuildActiveDlcCsv()
        {
            List<string> list = new List<string>();
            if (_dlcExp1) list.Add("EXPANSION1_ID");
            if (_dlc2) list.Add("DLC2_ID");
            if (_dlc3) list.Add("DLC3_ID");
            if (_dlc4) list.Add("DLC4_ID");
            if (_dlc5) list.Add("DLC5_ID");
            return string.Join(",", list.ToArray());
        }

        void DrawTabSeedsAndPreview()
        {
            EnsureClustersLoaded();
            ModClusterChoice curCluster = _clusters[_selClusterIdx < _clusters.Count ? _selClusterIdx : 0];

            ModUiTheme.BeginCard(ModL10n.T("星群 / 种子 / DLC 与故事混搭设置", "Cluster / Seed / DLC & Story Settings"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                _selClusterIdx = (_selClusterIdx - 1 + _clusters.Count) % _clusters.Count;
            GUILayout.Label(ModL10n.F("{0} [{1}] ({2}星)", "{0} [{1}] ({2} worlds)", curCluster.DisplayName, curCluster.Prefix, curCluster.WorldCount), ModUiTheme.BoldLabelStyle, GUILayout.Width(290f));
            if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                _selClusterIdx = (_selClusterIdx + 1) % _clusters.Count;
            _seedInput = ModUiTheme.LabeledInput(ModL10n.T("种子", "Seed"), _seedInput, 36f, 96f);
            _worldIdxInput = ModUiTheme.LabeledInput(ModL10n.T("星球号", "World#"), _worldIdxInput, 48f, 34f);
            if (GUILayout.Button(ModL10n.T("随机种子", "Random"), ModUiTheme.ChipOffStyle, GUILayout.Width(64f)))
                _seedInput = UnityEngine.Random.Range(10000, 999999999).ToString(CultureInfo.InvariantCulture);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _dlcExp1 = GUILayout.Toggle(_dlcExp1, ModL10n.T("眼冒金星", "Spaced Out"));
            _dlc2 = GUILayout.Toggle(_dlc2, ModL10n.T("寒霜", "Frosty"));
            _dlc3 = GUILayout.Toggle(_dlc3, ModL10n.T("仿生", "Bionic"));
            _dlc4 = GUILayout.Toggle(_dlc4, ModL10n.T("史前", "Prehistoric"));
            _dlc5 = GUILayout.Toggle(_dlc5, ModL10n.T("汪洋", "Aquatic"));
            _storyCodeInput = ModUiTheme.LabeledInput(ModL10n.T("故事码", "Story"), _storyCodeInput, 42f, 52f);
            _mixingCodeInput = ModUiTheme.LabeledInput(ModL10n.T("混搭码", "Mix"), _mixingCodeInput, 42f, 52f);
            GUI.enabled = !_inSave;
            if (GUILayout.Button(ModL10n.T("同步当前菜单", "Sync Menu"), ModUiTheme.ChipOffStyle)) SyncMenuGameCfg();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("地图预览 + 泉评级 + 总账", "Map Preview + Geysers + Ledger"), _seedSubTab == 0 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle)) _seedSubTab = 0;
            if (GUILayout.Button(ModL10n.T("DLC 太空星图 (仅主菜单)", "Starmap (Main Menu Only)"), _seedSubTab == 1 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle)) _seedSubTab = 1;
            if (GUILayout.Button(ModL10n.T("特质筛选与收藏夹", "Seed Finder & Favorites"), _seedSubTab == 2 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle)) _seedSubTab = 2;
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            if (_seedSubTab == 0) DrawSeedPreviewSubTab(curCluster);
            else if (_seedSubTab == 1) DrawSeedStarmapSubTab(curCluster);
            else DrawSeedFinderSubTab(curCluster);
        }

        void DrawSeedPreviewSubTab(ModClusterChoice curCluster)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("生成地图预览 + 资源总账", "Generate Preview & Ledger"), ModUiTheme.AccButtonStyle)) GeneratePreviewNow(curCluster);
            if (ModUiTheme.ToggleButton(ModL10n.T("元素色", "Elements"), _previewMode == ModPreviewViewMode.ElementColor)) { _previewMode = ModPreviewViewMode.ElementColor; RenderPreview(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("生态区", "Biomes"), _previewMode == ModPreviewViewMode.ZoneBiome)) { _previewMode = ModPreviewViewMode.ZoneBiome; RenderPreview(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("温度", "Temp"), _previewMode == ModPreviewViewMode.Temperature)) { _previewMode = ModPreviewViewMode.Temperature; RenderPreview(); }
            if (GUILayout.Button(ModL10n.T("★ 收藏该种子", "★ Favorite"), ModUiTheme.ChipOffStyle)) SaveCurrentSeedFavorite(curCluster);
            if (_previewTex != null && GUILayout.Button(ModL10n.T("导出 PNG", "Export PNG"), ModUiTheme.ChipOffStyle)) ExportOverlayTexture(_previewTex, "preview_" + _seedInput);
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_previewLedger)) GUILayout.Label(_previewLedger, ModUiTheme.BadgeOkStyle);

            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(410f, 300f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _previewCanvas.DrawAndHandle(cv, _previewTex, _previewData != null ? _previewData.Width : 0, _previewData != null ? _previewData.Height : 0, out cx, out cy);

            GUILayout.BeginVertical(GUILayout.Width(285f));
            if (_previewData != null)
            {
                GUILayout.Label(_previewData.WorldName + " (" + _previewData.Width + "×" + _previewData.Height + ") · " + _previewData.ElapsedMs + "ms", ModUiTheme.BoldLabelStyle);
                GUILayout.Label(ModL10n.T("特质：", "Traits: ") + (string.IsNullOrEmpty(_previewData.TraitsSummary) ? ModL10n.T("无", "None") : _previewData.TraitsSummary), ModUiTheme.SubLabelStyle);
                _poiScroll = GUILayout.BeginScrollView(_poiScroll, GUILayout.Height(250f));
                for (int i = 0; i < _previewData.Pois.Count; i++)
                {
                    ModPreviewPoi poi = _previewData.Pois[i];
                    string stats = poi.HasGeyserStats
                        ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1:0.#}g/s {2:0.#}°C", poi.GradeText, poi.AvgYieldGps, poi.OutputTempC)
                        : ("(" + poi.X + "," + poi.Y + ")");
                    GUILayout.Label(poi.DisplayName + ModL10n.T(" · 距出生点 ", " · Dist ") + poi.DistFromStart + " · " + stats, ModUiTheme.LabelStyle);
                }
                GUILayout.EndScrollView();
            }
            else GUILayout.Label(ModL10n.T("点击上方「生成地图预览」查看完整地形、间歇泉评级与供水发电统计。", "Click 'Generate Preview' above to view terrain, geysers, and resource totals."), ModUiTheme.SubLabelStyle);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            if (_previewData != null && _previewCanvas.HoverValid && _previewData.Width > 0)
            {
                int idx = _previewCanvas.HoverSampleY * _previewData.Width + _previewCanvas.HoverSampleX;
                if (idx >= 0 && idx < _previewData.ElemIdx.Length)
                {
                    ushort ei = _previewData.ElemIdx[idx];
                    string en = ei < _previewData.Elements.Length ? _previewData.Elements[ei].Name : "";
                    float tc = _previewData.TempDeciC[idx] * 0.1f;
                    GUILayout.Label(ModL10n.F("光标格 ({0},{1}) · {2} · {3:0.#}℃", "Tile ({0},{1}) · {2} · {3:0.#}°C",
                        _previewCanvas.HoverSampleX, _previewCanvas.HoverSampleY, en, tc), ModUiTheme.SubLabelStyle);
                }
            }
        }

        void DrawSeedStarmapSubTab(ModClusterChoice curCluster)
        {
            GUILayout.BeginHorizontal();
            GUI.enabled = !_inSave;
            if (GUILayout.Button(ModL10n.T("生成太空星图 (仅主菜单)", "Generate Starmap (Main Menu)"), ModUiTheme.AccButtonStyle)) GenerateStarmapNow(curCluster);
            GUI.enabled = true;
            if (_starmapTex != null && GUILayout.Button(ModL10n.T("导出星图 PNG", "Export PNG"), ModUiTheme.ButtonStyle)) ExportOverlayTexture(_starmapTex, "starmap_" + _seedInput);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(360f, 320f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _starmapCanvas.DrawAndHandle(cv, _starmapTex, 360, 360, out cx, out cy);
            GUILayout.BeginVertical(GUILayout.Width(310f));
            if (_starmapData != null)
            {
                GUILayout.Label(ModL10n.F("星群半径：{0} 环 · 星球 {1} 颗 · 兴趣点 {2} 个",
                    "Cluster Radius: {0} rings · Worlds: {1} · POIs: {2}",
                    _starmapData.NumRings, _starmapData.Worlds.Count, _starmapData.Pois.Count), ModUiTheme.BoldLabelStyle);
                _poiScroll = GUILayout.BeginScrollView(_poiScroll, GUILayout.Height(290f));
                for (int i = 0; i < _starmapData.Worlds.Count; i++)
                {
                    ModStarmapWorld w = _starmapData.Worlds[i];
                    GUILayout.Label((w.IsStart ? ModL10n.T("[初始] ", "[Start] ") : ModL10n.T("[卫星] ", "[Moonlet] ")) + w.WorldName + " (" + w.X + "," + w.Y + ")", ModUiTheme.LabelStyle);
                }
                for (int i = 0; i < _starmapData.Pois.Count; i++)
                {
                    ModStarmapPoi p = _starmapData.Pois[i];
                    GUILayout.Label("  POI: " + p.DisplayName + " (" + p.Q + "," + p.R + ")", ModUiTheme.SubLabelStyle);
                }
                GUILayout.EndScrollView();
            }
            else GUILayout.Label(ModL10n.T("在游戏主菜单点击「生成太空星图」查看小行星与遗迹分布。", "Click 'Generate Starmap' from the main menu to inspect planetoids and POIs."), ModUiTheme.SubLabelStyle);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void DrawSeedFinderSubTab(ModClusterChoice curCluster)
        {
            ModUiTheme.BeginCard(ModL10n.T("游戏内按世界特质自动筛选种子（后台逐帧查找）", "Auto Seed Finder (Filter by world traits in background)"));
            GUILayout.BeginHorizontal();
            _seedMustTraits = ModUiTheme.LabeledInput(ModL10n.T("必须包含", "Required"), _seedMustTraits, 64f, 150f);
            _seedBanTraits = ModUiTheme.LabeledInput(ModL10n.T("排除特质", "Exclude"), _seedBanTraits, 64f, 140f);
            if (!_seedSearchActive)
            {
                if (GUILayout.Button(ModL10n.T("开始筛选", "Start Search"), ModUiTheme.AccButtonStyle))
                {
                    int startSeed = 10000;
                    int.TryParse(_seedInput, out startSeed);
                    if (startSeed <= 0) startSeed = 10000;
                    _seedSearchCur = startSeed;
                    _seedSearchChecked = 0;
                    _seedSearchActive = true;
                    _seedSearchStatus = ModL10n.T("正在查找符合条件的种子...", "Searching matching seeds...");
                }
            }
            else
            {
                if (GUILayout.Button(ModL10n.T("停止筛选", "Stop"), ModUiTheme.DangerButtonStyle)) _seedSearchActive = false;
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_seedSearchStatus)) GUILayout.Label(_seedSearchStatus, ModUiTheme.LabelStyle);
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("收藏种子 ({0} 条)", "Favorite Seeds ({0})", ModStorage.FavoriteSeeds.Count));
            _favSeedScroll = GUILayout.BeginScrollView(_favSeedScroll, GUILayout.Height(195f));
            for (int i = 0; i < ModStorage.FavoriteSeeds.Count; i++)
            {
                ModFavoriteSeed fs = ModStorage.FavoriteSeeds[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(fs.ClusterName + ModL10n.T(" · 种子 ", " · Seed ") + fs.Seed + " · " + fs.TraitsSummary, ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("载入预览", "Preview"), ModUiTheme.ChipOnStyle, GUILayout.Width(68f)))
                {
                    _seedInput = fs.Seed.ToString(CultureInfo.InvariantCulture);
                    for (int c = 0; c < _clusters.Count; c++)
                        if (string.Equals(_clusters[c].FilePath, fs.ClusterPath, StringComparison.OrdinalIgnoreCase)) { _selClusterIdx = c; break; }
                    _seedSubTab = 0;
                    GeneratePreviewNow(_clusters[_selClusterIdx < _clusters.Count ? _selClusterIdx : 0]);
                }
                if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                {
                    ModStorage.FavoriteSeeds.RemoveAt(i);
                    ModStorage.Save();
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();
        }

        void StepSeedSearchFrame()
        {
            ModClusterChoice curCluster = _clusters[_selClusterIdx < _clusters.Count ? _selClusterIdx : 0];
            string outPath = Path.Combine(ModStorage.CacheDir, "search_tmp.onip");
            int worldIdx = 0;
            int.TryParse(_worldIdxInput, out worldIdx);
            string story = string.IsNullOrEmpty(_storyCodeInput.Trim()) ? "-" : ("CODE:" + _storyCodeInput.Trim());
            string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}|FASTPOI",
                curCluster.FilePath, _seedSearchCur, Math.Max(0, worldIdx), BuildActiveDlcCsv(), story, outPath, _mixingCodeInput.Trim());
            string p, e;
            _seedSearchChecked++;
            if (ExecOk(cmd, out p, out e) && File.Exists(outPath))
            {
                ModMapPreviewData d = ModMapPreviewData.Read(outPath);
                if (d != null)
                {
                    bool hit = MatchesSeedFilter(d.TraitsSummary);
                    if (hit)
                    {
                        _seedSearchActive = false;
                        _seedInput = _seedSearchCur.ToString(CultureInfo.InvariantCulture);
                        _seedSearchStatus = ModL10n.F("命中种子 {0}！（已排查 {1} 个）特质：{2}", "Matched seed {0}! ({1} checked) Traits: {2}",
                            _seedInput, _seedSearchChecked, d.TraitsSummary);
                        _seedSubTab = 0;
                        GeneratePreviewNow(curCluster);
                        return;
                    }
                }
            }
            _seedSearchStatus = ModL10n.F("筛选中：第 {0} 个（当前种子 {1}）", "Searching: {0} checked (seed {1})", _seedSearchChecked, _seedSearchCur);
            _seedSearchCur++;
            if (_seedSearchChecked >= 300) { _seedSearchActive = false; _seedSearchStatus += ModL10n.T(" · 已达单轮 300 上限自动暂停", " · Paused at 300 seeds per batch"); }
        }

        bool MatchesSeedFilter(string traits)
        {
            string t = traits ?? "";
            if (!string.IsNullOrEmpty(_seedMustTraits.Trim()))
            {
                string[] must = _seedMustTraits.Split(new char[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < must.Length; i++)
                    if (t.IndexOf(must[i], StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            if (!string.IsNullOrEmpty(_seedBanTraits.Trim()))
            {
                string[] ban = _seedBanTraits.Split(new char[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < ban.Length; i++)
                    if (t.IndexOf(ban[i], StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            return true;
        }

        // ---- Tab 7: Settings & Colored Task Log ----

        void DrawTabSettingsAndLogs()
        {
            _settingsScroll = GUILayout.BeginScrollView(_settingsScroll);

            ModUiTheme.BeginCard(ModL10n.T("界面外观 · 快捷键与使用引导", "Appearance · Hotkeys & Player Guide"));
            GUILayout.Label(ModL10n.T("配置与存档备份文件夹：", "Settings & Snapshots Folder: ") + ModStorage.DataRoot, ModUiTheme.LabelStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.F("界面缩放 ({0})", "UI Scale ({0})",
                ModStorage.UiScale <= 0.1f ? ModL10n.T("自动", "Auto") : ModStorage.UiScale.ToString("0.00", CultureInfo.InvariantCulture) + "×"),
                ModUiTheme.SubLabelStyle, GUILayout.Width(130f));
            float ns = GUILayout.HorizontalSlider(ModStorage.UiScale, 0f, 1.6f, GUILayout.Width(160f));
            if (Math.Abs(ns - ModStorage.UiScale) > 0.02f) ModStorage.UiScale = ns < 0.5f ? 0f : ns;
            if (GUILayout.Button(ModL10n.T("自动", "Auto"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) { ModStorage.UiScale = 0f; ModStorage.Save(); }
            ModStorage.PopFxEnabled = GUILayout.Toggle(ModStorage.PopFxEnabled, ModL10n.T("游戏内操作飘字提示", "In-Game Popups"));
            ModStorage.HotkeysEnabled = GUILayout.Toggle(ModStorage.HotkeysEnabled, ModL10n.T("全局快捷键 (Alt+~/F11/F5..F10)", "Hotkeys (Alt+~/F11/F5..F10)"));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("顶部栏待机透明度", "Idle Opacity"), ModUiTheme.SubLabelStyle, GUILayout.Width(108f));
            ModStorage.IdleOpacity = GUILayout.HorizontalSlider(ModStorage.IdleOpacity, 0.2f, 1f, GUILayout.Width(120f));
            GUILayout.Label(ModL10n.T("悬停透明度", "Hover Opacity"), ModUiTheme.SubLabelStyle, GUILayout.Width(86f));
            ModStorage.HoverOpacity = GUILayout.HorizontalSlider(ModStorage.HoverOpacity, 0.4f, 1f, GUILayout.Width(120f));
            if (GUILayout.Button(ModL10n.T("保存设置", "Save"), ModUiTheme.AccButtonStyle))
            {
                PersistWindowRects();
                Log(ModL10n.T("[完成] 设置已保存", "[Done] Settings saved"), true);
            }
            if (GUILayout.Button(ModL10n.T("复位窗口位置", "Reset Positions"), ModUiTheme.ButtonStyle))
            {
                ModStorage.CapsuleX = -1f; ModStorage.CapsuleY = 8f;
                ModStorage.MainX = 56f; ModStorage.MainY = 54f;
                ModStorage.InfoX = -1f; ModStorage.GeyserX = -1f;
                ModStorage.GuideX = -1f; ModStorage.GuideY = -1f;
                InitWindowRects(); PersistWindowRects();
            }
            if (GUILayout.Button(ModL10n.T("查看使用引导", "Open Guide"), ModUiTheme.ButtonStyle))
                OpenGuide(0);
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("操作记录 (最近 {0} 条)", "Activity Log ({0} recent)", _logs.Count));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("清空界面记录", "Clear Log"), ModUiTheme.ChipOffStyle)) _logs.Clear();
            if (GUILayout.Button(ModL10n.T("导出记录文件", "Export Log"), ModUiTheme.ChipOffStyle))
            {
                try
                {
                    string outP = Path.Combine(ModStorage.DataRoot, "mod_log.txt");
                    File.WriteAllLines(outP, _logs.ToArray(), new UTF8Encoding(false));
                    Log(ModL10n.T("[完成] 记录已导出：", "[Done] Log exported: ") + outP, true);
                }
                catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
            }
            GUILayout.EndHorizontal();

            _logScroll = GUILayout.BeginScrollView(_logScroll, GUILayout.Height(285f));
            for (int i = 0; i < _logs.Count; i++)
            {
                string line = _logs[i];
                Color prev = GUI.color;
                if (line.Contains("[失败]") || line.Contains("[Failed]")) GUI.color = ModUiTheme.Err;
                else if (line.Contains("[完成]") || line.Contains("[Done]") || line.Contains("[就绪]") || line.Contains("[Ready]")) GUI.color = ModUiTheme.Acc;
                else if (line.Contains("[保护]") || line.Contains("[Backup]") || line.Contains("[状态]") || line.Contains("[Status]")) GUI.color = ModUiTheme.Warn;
                GUILayout.Label(line, ModUiTheme.LabelStyle);
                GUI.color = prev;
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        // ---- Action methods ----

        void RefreshDiagnostics()
        {
            _diagWorlds.Clear();
            _diagDebris.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD DIAG", out p, out e)) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true); return; }
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            _diagText = lines[0];
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length >= 9 && c[0] == "WORLD")
                {
                    _diagWorlds.Add(new string[] { c[1], c[2], c[3], c[4], c[5], c[6], c[7], c[8] });
                }
                else if (c.Length >= 5 && c[0] == "DEBRIS")
                {
                    _diagDebris.Add(new string[] { c[1], c[2], c[3], c[4] });
                }
            }
        }

        void RefreshSnapshots()
        {
            _snapLoaded = true;
            _snapshots.Clear();
            string sp = ResolveSavePath();
            if (!string.IsNullOrEmpty(sp)) _snapshots.AddRange(ModStorage.ListSnapshots(sp));
        }

        void SyncMenuGameCfg()
        {
            string p, e;
            if (!ExecOk("MENUCMD GETGAMECFG", out p, out e)) { Log(ModL10n.HumanizeErr(e), true); return; }
            string[] parts = p.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = parts[i].Substring(0, eq);
                string v = parts[i].Substring(eq + 1);
                if (k == "storyCode") _storyCodeInput = v;
                else if (k == "mixingCode") _mixingCodeInput = v;
            }
            Log(ModL10n.T("[完成] 已同步当前故事/混搭配置", "[Done] Synced story & mixing codes"), true);
        }

        void GeneratePreviewNow(ModClusterChoice curCluster)
        {
            int seed, worldIdx = 0;
            if (!int.TryParse(_seedInput, out seed) || seed <= 0)
            {
                Log(ModL10n.T("[失败] 请输入有效正整数种子", "[Failed] Please enter a valid positive seed"), true);
                return;
            }
            int.TryParse(_worldIdxInput, out worldIdx);
            string story = string.IsNullOrEmpty(_storyCodeInput.Trim()) ? "-" : ("CODE:" + _storyCodeInput.Trim());
            string outPath = Path.Combine(ModStorage.CacheDir, "preview.onip");
            string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}",
                curCluster.FilePath, seed, Math.Max(0, worldIdx), BuildActiveDlcCsv(), story, outPath, _mixingCodeInput.Trim());
            string p, e;
            if (ExecOk(cmd, out p, out e) && File.Exists(outPath))
            {
                _previewData = ModMapPreviewData.Read(outPath);
                _previewCanvas.Reset();
                RenderPreview();
                _previewLedger = _previewData != null ? _previewData.ComputeLedgerSummary() : "";
                Log(ModL10n.T("[完成] 已生成地图预览", "[Done] Map preview generated"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void RenderPreview()
        {
            if (_previewData != null) _previewData.RenderToTexture(_previewMode, ref _previewTex);
        }

        void GenerateStarmapNow(ModClusterChoice curCluster)
        {
            int seed;
            if (!int.TryParse(_seedInput, out seed) || seed <= 0)
            {
                Log(ModL10n.T("[失败] 请输入有效正整数种子", "[Failed] Please enter a valid positive seed"), true);
                return;
            }
            string story = string.IsNullOrEmpty(_storyCodeInput.Trim()) ? "-" : ("CODE:" + _storyCodeInput.Trim());
            string outPath = Path.Combine(ModStorage.CacheDir, "starmap.onis");
            string cmd = string.Format(CultureInfo.InvariantCulture, "STARMAP {0}|{1}|{2}|{3}|{4}|{5}",
                curCluster.FilePath, seed, BuildActiveDlcCsv(), story, _mixingCodeInput.Trim(), outPath);
            string p, e;
            if (ExecOk(cmd, out p, out e) && File.Exists(outPath))
            {
                _starmapData = ModStarmapData.Read(outPath);
                _starmapCanvas.Reset();
                if (_starmapData != null) _starmapData.RenderToTexture(ref _starmapTex);
                Log(ModL10n.T("[完成] 已生成太空星图", "[Done] Starmap generated"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void SaveCurrentSeedFavorite(ModClusterChoice curCluster)
        {
            int seed;
            if (!int.TryParse(_seedInput, out seed) || seed <= 0) return;
            ModStorage.FavoriteSeeds.Add(new ModFavoriteSeed
            {
                ClusterPath = curCluster.FilePath,
                ClusterName = curCluster.DisplayName,
                Seed = seed,
                TraitsSummary = _previewData != null ? _previewData.TraitsSummary : ""
            });
            ModStorage.Save();
            Log(ModL10n.T("[完成] 已收藏种子 ", "[Done] Seed favorited: ") + seed, true);
        }
    }
}
