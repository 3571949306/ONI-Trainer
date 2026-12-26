using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
            public readonly List<string> WorldNames = new List<string>();
        }

        // Diagnostics state
        bool _diagHasData;
        int _diagLoose, _diagPickups, _diagCritters, _diagFlying, _diagJetpacks, _diagDupes, _diagConduits, _diagWorldCount;
        float _diagMixRatio;
        bool _diagAutoSample;
        float _nextDiagPollAt;
        int _selDiagWorldIdx;
        readonly List<string[]> _diagWorlds = new List<string[]>();
        readonly List<string[]> _diagDebris = new List<string[]>();
        Vector2 _diagWorldScroll, _diagDebrisScroll;

        // Snapshots state
        readonly List<ModSnapshotInfo> _snapshots = new List<ModSnapshotInfo>();
        bool _snapLoaded;
        int _selSnapIdx;
        string _snapNoteInput = "";
        bool _snapNoteInited;
        float _restoreConfirmUntil;
        Vector2 _tabToolsScroll, _snapScroll;

        // Seed Explorer state
        readonly List<ModClusterChoice> _clusters = new List<ModClusterChoice>();
        readonly List<string> _knownWorldTraits = new List<string>();
        readonly Dictionary<string, int> _traitFilterState = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // 0=any, 1=must, 2=ban
        bool _clustersLoaded;
        bool _traitsLoaded;
        bool _clusterPickerOpen;
        int _selClusterIdx;
        string _clusterSearch = "";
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
        string _previewPoiCat = "all";
        int _previewRightMode; // 0=POI list, 1=Resource Ledger
        string _previewLedger = "";
        readonly List<KeyValuePair<string, int>> _previewElemCounts = new List<KeyValuePair<string, int>>();
        Vector2 _poiScroll, _ledgerScroll, _favSeedScroll, _traitPickScroll, _clusterPickScroll;

        ModStarmapData _starmapData;
        Texture2D _starmapTex;
        readonly ModTextureCanvasState _starmapCanvas = new ModTextureCanvasState();
        int _seedSubTab; // 0=preview+ledger, 1=finder+favorites, 2=starmap

        bool _seedSearchActive;
        bool _seedSearchPaused;
        float _nextSeedSearchAt;
        int _seedSearchCur;
        int _seedSearchChecked;
        int _seedSearchPerFrame = 1;
        bool _seedRequireNoTraits;
        string _seedPoiKeyword = "";
        int _seedMinGrade; // 0=any, 1=S, 2=A+
        string _seedMustTraits = "";
        string _seedBanTraits = "";
        string _seedSearchStatus = "";

        Vector2 _settingsScroll;
        bool _uiScaleDirty;

        static KeyCode GetHotkeyByIndex(int idx)
        {
            switch (idx)
            {
                case 0: return ModStorage.HkToggleMain;
                case 1: return ModStorage.HkResearchAll;
                case 2: return ModStorage.HkSkillAdd;
                case 3: return ModStorage.HkSkillMax;
                case 4: return ModStorage.HkSpawnCursor;
                case 5: return ModStorage.HkResearchPath;
                case 6: return ModStorage.HkDupeSkill;
                default: return KeyCode.None;
            }
        }

        static void SetHotkeyByIndex(int idx, KeyCode key)
        {
            switch (idx)
            {
                case 0: ModStorage.HkToggleMain = key; break;
                case 1: ModStorage.HkResearchAll = key; break;
                case 2: ModStorage.HkSkillAdd = key; break;
                case 3: ModStorage.HkSkillMax = key; break;
                case 4: ModStorage.HkSpawnCursor = key; break;
                case 5: ModStorage.HkResearchPath = key; break;
                case 6: ModStorage.HkDupeSkill = key; break;
            }
        }

        void AssignHotkey(int idx, KeyCode key)
        {
            key = NormalizeHotkey(key);
            if (key != KeyCode.None)
            {
                for (int i = 0; i < 7; i++)
                {
                    if (i == idx) continue;
                    if (SameHotkey(GetHotkeyByIndex(i), key))
                        SetHotkeyByIndex(i, KeyCode.None);
                }
            }
            SetHotkeyByIndex(idx, key);
            ModStorage.Save();
            Log(ModL10n.T("[完成] 快捷键已更新：", "[Done] Hotkey updated: ") + ModStorage.FormatHotkey(key), true);
        }

        // ==================== TAB 4: 工具与存档 (EXE MainForm Tab 4 Parity) ====================

        void DrawTabToolsAndSnapshots()
        {
            _tabToolsScroll = GUILayout.BeginScrollView(_tabToolsScroll);
            GUI.enabled = _inSave;
            if (_inSave && !_snapLoaded) RefreshSnapshots();

            ModUiTheme.BeginCard(ModL10n.T("存档状态与磁盘持久化快照（重开游戏仍可恢复）", "Save Status & Persistent Disk Snapshots"));
            string sp = _inSave ? ResolveSavePath() : "";
            string hdrTxt = _inSave
                ? (ModL10n.T("当前存档：", "Active Save: ") + (!string.IsNullOrEmpty(_saveName) ? _saveName : Path.GetFileNameWithoutExtension(sp ?? "")) +
                   " · " + (string.IsNullOrEmpty(sp) ? ModL10n.T("等待读取路径", "Path pending") : sp))
                : ModL10n.T("存档头：进入存档后自动读取", "Save Header: Enter a colony save to load");
            GUILayout.BeginVertical(ModUiTheme.LogBoxStyle);
            GUILayout.Label(hdrTxt, ModUiTheme.SubLabelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (!_snapNoteInited || _snapNoteInput == "关键节点" || _snapNoteInput == "Key Milestone")
            {
                _snapNoteInput = ModL10n.T("关键节点", "Key Milestone");
                _snapNoteInited = true;
            }
            _snapNoteInput = ModUiTheme.LabeledInput(ModL10n.T("备注", "Label"), _snapNoteInput, 36f, 128f);
            if (GUILayout.Button(ModL10n.T("创建快照", "Create Snapshot"), ModUiTheme.AccButtonStyle, GUILayout.Width(108f)))
            {
                try
                {
                    ModSnapshotInfo si = ModStorage.CreateSnapshot(ResolveSavePath(), _snapNoteInput);
                    RefreshSnapshots();
                    _selSnapIdx = 0;
                    Log(ModL10n.T("[完成] 快照已保存：", "[Done] Snapshot saved: ") + si.FileName, true);
                }
                catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
            }
            bool confirmingRestore = Time.unscaledTime < _restoreConfirmUntil;
            GUI.enabled = _inSave && _snapshots.Count > 0 && _selSnapIdx >= 0 && _selSnapIdx < _snapshots.Count;
            if (GUILayout.Button(confirmingRestore ? ModL10n.T("确认恢复?", "Confirm?") : ModL10n.T("恢复选中快照", "Restore Selected"),
                confirmingRestore ? ModUiTheme.DangerButtonStyle : ModUiTheme.ButtonStyle, GUILayout.Width(116f)))
            {
                if (confirmingRestore)
                {
                    _restoreConfirmUntil = 0f;
                    try
                    {
                        ModStorage.RestoreSnapshot(ResolveSavePath(), _snapshots[_selSnapIdx].FullPath);
                        Log(ModL10n.T("[完成] 快照已恢复至存档文件（已留存还原前备份），请在暂停菜单重新载入。",
                            "[Done] Snapshot restored to save file (pre-restore backup kept). Reload from pause menu."), true);
                    }
                    catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
                }
                else
                {
                    _restoreConfirmUntil = Time.unscaledTime + 3.5f;
                }
            }
            if (GUILayout.Button(ModL10n.T("删除选中", "Delete"), ModUiTheme.ButtonStyle, GUILayout.Width(76f)))
            {
                ModStorage.DeleteSnapshot(_snapshots[_selSnapIdx].FullPath);
                RefreshSnapshots();
                if (_selSnapIdx >= _snapshots.Count) _selSnapIdx = Math.Max(0, _snapshots.Count - 1);
            }
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("存档目录", "Save Dir"), ModUiTheme.ChipOffStyle, GUILayout.Width(78f)))
            {
                string dir = !string.IsNullOrEmpty(sp) ? Path.GetDirectoryName(sp) : "";
                if (!string.IsNullOrEmpty(dir)) OpenFolderSafe(dir);
            }
            if (GUILayout.Button(ModL10n.T("快照目录", "Snap Dir"), ModUiTheme.ChipOffStyle, GUILayout.Width(78f)))
                OpenFolderSafe(ModStorage.SnapshotsDir);
            ModUiTheme.DrawBadge(_snapshots.Count > 0 ? ModL10n.F("{0} 份快照", "{0} saved", _snapshots.Count) : ModL10n.T("尚未快照", "Empty"),
                _snapshots.Count > 0 ? 1 : 0, GUILayout.Width(84f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            _snapScroll = GUILayout.BeginScrollView(_snapScroll, GUILayout.Height(156f));
            if (_snapshots.Count == 0)
            {
                GUILayout.Label(ModL10n.T("暂无快照。首次修改存档时也会自动创建 .trainerbak 安全备份。",
                    "No snapshots yet. A .trainerbak safety backup is also created automatically on first edit."), ModUiTheme.SubLabelStyle);
            }
            for (int i = 0; i < _snapshots.Count; i++)
            {
                ModSnapshotInfo s = _snapshots[i];
                bool isSel = (_selSnapIdx == i);
                string lbl = string.Format(CultureInfo.InvariantCulture, "{0}{1}  ·  {2:yyyy-MM-dd HH:mm:ss}  ·  {3:0.##} MB  ·  {4}",
                    isSel ? "● " : "",
                    string.IsNullOrEmpty(s.Note) ? ModL10n.T("手动快照", "Snapshot") : ModL10n.SnapshotNoteDisplayName(s.Note),
                    s.CreatedAt,
                    s.SizeBytes / (1024.0 * 1024.0),
                    s.FileName);
                if (GUILayout.Button(lbl, isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                {
                    _selSnapIdx = i;
                    _restoreConfirmUntil = 0f;
                }
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();

            GUILayout.Space(4f);

            ModUiTheme.BeginCard(ModL10n.T("殖民地诊断与开局规划", "Colony Diagnostics & Seed Explorer"));
            GUILayout.BeginHorizontal();
            GUI.enabled = _inSave;
            if (GUILayout.Button(ModL10n.T("殖民地卡顿诊断与无损清理…", "Lag Diagnostics & Cleanup…"), ModUiTheme.AccButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_DIAG);
            if (GUILayout.Button(ModL10n.T("一键合并地面碎片", "Merge Debris Now"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                DoMergeDebrisQuick();
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("开局种子筛选与地图预览…", "Seed Explorer & Map Preview…"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_SEED);
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("统计地面碎片/小动物/管道负载、同格无损合并碎片、飞往最密碎片区及全星群开局规划。",
                "Inspect debris/critter/pipe load, merge loose stacks losslessly, jump to hotspots, and explore opening seeds."), ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        // ==================== POP-OUT: WIN_DIAG (DiagnosticsForm Parity) ====================

        void DrawDiagWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("殖民地卡顿源诊断与无损清理", "Colony Lag Diagnostics & Cleanup"),
                ModL10n.T("6 项健康指标 · 小行星负载分布 · Top 10 地面碎片", "6 KPI Health Cards · World Load · Top 10 Debris"),
                false, ref _diagShaded, out closed);
            if (closed) { _showDiag = false; return; }
            if (_diagShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _diagAutoSample && Time.unscaledTime >= _nextDiagPollAt)
            {
                _nextDiagPollAt = Time.unscaledTime + 3.0f;
                RefreshDiagnostics();
            }

            // Top action bar
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("立即采样", "Sample Now"), ModUiTheme.ButtonStyle, GUILayout.Width(96f), GUILayout.Height(28f)))
                RefreshDiagnostics();
            if (GUILayout.Button(ModL10n.T("同格无损合并碎片", "Merge Ground Debris"), ModUiTheme.AccButtonStyle, GUILayout.Width(164f), GUILayout.Height(28f)))
                DoMergeDebrisQuick();
            if (GUILayout.Button(ModL10n.T("飞往选中星球最密格", "Jump Densest"), ModUiTheme.ButtonStyle, GUILayout.Width(144f), GUILayout.Height(28f)))
            {
                if (_selDiagWorldIdx >= 0 && _selDiagWorldIdx < _diagWorlds.Count)
                {
                    int cell;
                    if (int.TryParse(_diagWorlds[_selDiagWorldIdx][6], out cell) && cell > 0)
                    {
                        string p, e;
                        ExecOk("HELPERCMD FOCUSCELL " + cell, out p, out e);
                    }
                }
            }
            if (GUILayout.Button(ModL10n.T("导出 CSV", "Export CSV"), ModUiTheme.ButtonStyle, GUILayout.Width(86f), GUILayout.Height(28f)))
                ExportDiagnosticsCsv();
            GUILayout.FlexibleSpace();
            _diagAutoSample = ModUiTheme.DrawCheck(_diagAutoSample, ModL10n.T("每 3 秒自动采样", "Auto (3s)"));
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 6 KPI health cards row
            GUILayout.BeginHorizontal();
            DrawKpiCard(ModL10n.T("地面碎片堆", "Loose Stacks"), _diagHasData ? _diagLoose.ToString(CultureInfo.InvariantCulture) : "—",
                _diagLoose > 1500 ? 3 : (_diagLoose > 600 ? 2 : 1));
            DrawKpiCard(ModL10n.T("小动物（含飞行）", "Critters (Fly)"), _diagHasData ? (_diagCritters + " (" + _diagFlying + ")") : "—",
                _diagCritters > 120 ? 2 : 0);
            DrawKpiCard(ModL10n.T("喷气服", "Jet Suits"), _diagHasData ? _diagJetpacks.ToString(CultureInfo.InvariantCulture) : "—", 0);
            float mixPct = _diagMixRatio * 100f;
            DrawKpiCard(ModL10n.T("气液混合度", "Gas/Liq Mix"), _diagHasData ? (mixPct.ToString("0.#", CultureInfo.InvariantCulture) + "%") : "—",
                mixPct > 35f ? 3 : (mixPct > 18f ? 2 : 1));
            DrawKpiCard(ModL10n.T("液+气管格数", "Conduit Cells"), _diagHasData ? _diagConduits.ToString(CultureInfo.InvariantCulture) : "—", 0);
            DrawKpiCard(ModL10n.T("已加载小行星", "Planetoids"), _diagHasData ? _diagWorldCount.ToString(CultureInfo.InvariantCulture) : "—", 0);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // Two-pane split tables
            GUILayout.BeginHorizontal();

            // Left: Worlds load table
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.T("各小行星负载分布（点击选中 · 点右侧飞过去）", "Planetoid Load Distribution"), ModUiTheme.HeaderBarStyle);
            _diagWorldScroll = GUILayout.BeginScrollView(_diagWorldScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _diagWorlds.Count; i++)
            {
                string[] w = _diagWorlds[i];
                bool isSel = (_selDiagWorldIdx == i);
                GUILayout.BeginHorizontal();
                string rowTxt = ModL10n.F("{0}  |  散落 {1}  ·  生物 {2}  ·  人 {3}  ·  管线 {4}  ·  最密 {5}",
                    "{0}  |  Debris {1}  ·  Crit {2}  ·  Dupes {3}  ·  Pipes {4}  ·  Peak {5}",
                    w[1], w[2], w[3], w[4], w[5], w[7]);
                if (GUILayout.Button(rowTxt, isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                    _selDiagWorldIdx = i;
                int cell;
                if (int.TryParse(w[6], out cell) && cell > 0 && GUILayout.Button(ModL10n.T("飞过去", "Jump"), ModUiTheme.ChipOffStyle, GUILayout.Width(58f)))
                {
                    string p, e;
                    ExecOk("HELPERCMD FOCUSCELL " + cell, out p, out e);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right: Top 10 Loose Ground Debris
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(320f), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.T("地面碎片排行（Top 10）", "Top 10 Ground Debris"), ModUiTheme.HeaderBarStyle);
            _diagDebrisScroll = GUILayout.BeginScrollView(_diagDebrisScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _diagDebris.Count; i++)
            {
                string[] d = _diagDebris[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label((i + 1) + ". " + d[1], ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                ModUiTheme.DrawBadge(ModL10n.F("{0} 堆", "{0}x", d[2]), 0, GUILayout.Width(60f));
                GUILayout.Label(d[3] + " kg", ModUiTheme.SubLabelStyle, GUILayout.Width(72f));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        static void DrawKpiCard(string title, string val, int tone)
        {
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.Height(58f));
            GUIStyle ts = new GUIStyle(ModUiTheme.SubLabelStyle);
            ts.alignment = TextAnchor.MiddleCenter;
            ts.wordWrap = false;
            GUILayout.Label(title, ts);
            Color vc = ModUiTheme.Txt;
            if (tone == 1) vc = ModUiTheme.Acc;
            else if (tone == 2) vc = ModUiTheme.Warn;
            else if (tone == 3) vc = ModUiTheme.Err;
            GUIStyle vs = new GUIStyle(ModUiTheme.TitleStyle);
            vs.alignment = TextAnchor.MiddleCenter;
            vs.fontSize = 15;
            vs.normal.textColor = vc;
            GUILayout.Label(val, vs);
            GUILayout.EndVertical();
        }

        void ExportDiagnosticsCsv()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Type,WorldOrId,Name,StacksOrDebris,CrittersOrMassKg,Dupes,Conduits,PeakCell,PeakCount");
                for (int i = 0; i < _diagWorlds.Count; i++)
                {
                    string[] w = _diagWorlds[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "WORLD,{0},{1},{2},{3},{4},{5},{6},{7}",
                        w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7]));
                }
                for (int i = 0; i < _diagDebris.Count; i++)
                {
                    string[] d = _diagDebris[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "DEBRIS,{0},{1},{2},{3},,,,",
                        d[0], d[1], d[2], d[3]));
                }
                string outP = Path.Combine(ModStorage.ExportsDir,
                    "diagnostics_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv");
                File.WriteAllText(outP, sb.ToString(), new UTF8Encoding(true));
                Log(ModL10n.T("[完成] 诊断报表已导出：", "[Done] Diagnostics CSV exported: ") + outP, true);
            }
            catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
        }

        void DoMergeDebrisQuick()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD MERGEDEBRIS", out p, out e))
            {
                Log(ModL10n.T("[完成] 地面碎片已无损合并", "[Done] Ground debris merged losslessly"), true);
                if (_showDiag) RefreshDiagnostics();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        // ==================== POP-OUT: WIN_SEED (SeedFinderForm + MapPreviewForm Parity) ====================

        void EnsureClustersLoaded()
        {
            if (_clustersLoaded) return;
            _clustersLoaded = true;
            try
            {
                if (ProcGen.SettingsCache.clusterLayouts != null && ProcGen.SettingsCache.clusterLayouts.clusterCache != null)
                {
                    MethodInfo mStrGet = null;
                    try { mStrGet = typeof(Strings).GetMethod("Get", new Type[] { typeof(string) }); } catch { }
                    foreach (KeyValuePair<string, ProcGen.ClusterLayout> kv in ProcGen.SettingsCache.clusterLayouts.clusterCache)
                    {
                        ProcGen.ClusterLayout cl = kv.Value;
                        if (cl == null || cl.skip != ProcGen.ClusterLayout.Skip.Never) continue;
                        string disp = ResolveLocalizedProcString(cl.name, kv.Key, mStrGet);
                        ModClusterChoice ch = new ModClusterChoice
                        {
                            FilePath = kv.Key,
                            DisplayName = disp,
                            Prefix = cl.coordinatePrefix ?? "",
                            WorldCount = cl.worldPlacements != null ? cl.worldPlacements.Count : 0
                        };
                        if (cl.worldPlacements != null)
                        {
                            for (int wi = 0; wi < cl.worldPlacements.Count; wi++)
                            {
                                string wPath = cl.worldPlacements[wi].world;
                                string wDisp = ModL10n.F("星球 {0}", "World {0}", wi);
                                try
                                {
                                    if (!string.IsNullOrEmpty(wPath) && ProcGen.SettingsCache.worlds != null)
                                    {
                                        ProcGen.World wDef = ProcGen.SettingsCache.worlds.GetWorldData(wPath);
                                        if (wDef != null && !string.IsNullOrEmpty(wDef.name))
                                            wDisp = ResolveLocalizedProcString(wDef.name, wPath, mStrGet);
                                    }
                                }
                                catch { }
                                ch.WorldNames.Add(wDisp);
                            }
                        }
                        _clusters.Add(ch);
                    }
                    _clusters.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal));
                }
            }
            catch { }

            if (_clusters.Count == 0)
            {
                ModClusterChoice fb = new ModClusterChoice
                {
                    FilePath = "expansion1::clusters/SandstoneStartCluster",
                    DisplayName = ModL10n.T("经典砂岩星群", "Terrania Cluster"),
                    Prefix = "SNDST-C",
                    WorldCount = 7
                };
                fb.WorldNames.Add(ModL10n.T("初始星", "Start World"));
                _clusters.Add(fb);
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

        void EnsureWorldTraitsLoaded()
        {
            if (_traitsLoaded) return;
            _traitsLoaded = true;
            try
            {
                MethodInfo mStrGet = typeof(Strings).GetMethod("Get", new Type[] { typeof(string) });
                FieldInfo fWt = typeof(ProcGen.SettingsCache).GetField("worldTraits", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object wtObj = fWt != null ? fWt.GetValue(null) : null;
                System.Collections.IDictionary dict = wtObj as System.Collections.IDictionary;
                if (dict != null)
                {
                    foreach (System.Collections.DictionaryEntry de in dict)
                    {
                        object tDef = de.Value;
                        if (tDef == null) continue;
                        FieldInfo fName = tDef.GetType().GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        string rawKey = fName != null ? (fName.GetValue(tDef) as string) : null;
                        string disp = ResolveLocalizedProcString(rawKey, "", mStrGet);
                        if (!string.IsNullOrEmpty(disp) && !_knownWorldTraits.Contains(disp))
                            _knownWorldTraits.Add(disp);
                    }
                }
            }
            catch { }

            if (_knownWorldTraits.Count == 0)
            {
                string[] fallbackZh = { "金属富集", "地质活跃", "休眠间歇泉", "冰封之友", "不规则原油", "岩浆通道", "地下海洋", "茂盛核心", "冰川", "巨石带", "金属贫瘠" };
                string[] fallbackEn = { "Metal Rich", "Geo Active", "Geo Dormant", "Frozen Friend", "Irregular Oil", "Magma Channels", "Subsurface Ocean", "Lush Core", "Glaciers", "Boulders Large", "Metal Poor" };
                string[] src = ModL10n.IsEnglish ? fallbackEn : fallbackZh;
                for (int i = 0; i < src.Length; i++) _knownWorldTraits.Add(src[i]);
            }
            _knownWorldTraits.Sort(StringComparer.OrdinalIgnoreCase);
        }

        static string ResolveLocalizedProcString(string key, string fallback, MethodInfo mStrGet)
        {
            try
            {
                if (!string.IsNullOrEmpty(key) && mStrGet != null)
                {
                    object seObj = mStrGet.Invoke(null, new object[] { key });
                    if (seObj != null)
                    {
                        FieldInfo fStr = seObj.GetType().GetField("String");
                        string sv = fStr != null ? (fStr.GetValue(seObj) as string) : null;
                        if (!string.IsNullOrEmpty(sv)) return sv;
                    }
                }
            }
            catch { }
            return fallback;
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

        void DrawSeedWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("开局种子筛选与高清地图预览", "Seed Explorer & HD Map Preview"),
                ModL10n.T("全星群 · 喷泉评级 · 资源总账 · 特质筛种 · 星图", "Clusters · Geyser Grades · Ledger · Trait Finder · Starmap"),
                false, ref _seedShaded, out closed);
            if (closed) { _showSeed = false; return; }
            if (_seedShaded) return;

            EnsureClustersLoaded();
            ModClusterChoice curCluster = _clusters[_selClusterIdx < _clusters.Count ? _selClusterIdx : 0];

            // Top config card
            ModUiTheme.BeginCard(ModL10n.T("星群 / 星球 / 种子 / DLC 与混搭", "Cluster / World / Seed / DLC & Codes"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                _selClusterIdx = (_selClusterIdx - 1 + _clusters.Count) % _clusters.Count;
            if (GUILayout.Button(ModL10n.F("{0} [{1}] ({2}星)", "{0} [{1}] ({2}w)", curCluster.DisplayName, curCluster.Prefix, curCluster.WorldCount),
                ModUiTheme.ButtonStyle, GUILayout.Width(280f)))
                _clusterPickerOpen = !_clusterPickerOpen;
            if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                _selClusterIdx = (_selClusterIdx + 1) % _clusters.Count;
            _seedInput = ModUiTheme.LabeledInput(ModL10n.T("种子", "Seed"), _seedInput, 36f, 94f);
            if (GUILayout.Button(ModL10n.T("随机", "Rand"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                _seedInput = UnityEngine.Random.Range(10000, 999999999).ToString(CultureInfo.InvariantCulture);
            if (GUILayout.Button(ModL10n.T("复制坐标码", "Copy Coord"), ModUiTheme.AccButtonStyle, GUILayout.Width(94f)))
            {
                string coord = curCluster.Prefix + "-" + _seedInput.Trim() + "-0";
                if (!string.IsNullOrEmpty(_storyCodeInput.Trim())) coord += "-" + _storyCodeInput.Trim();
                if (!string.IsNullOrEmpty(_mixingCodeInput.Trim())) coord += "-" + _mixingCodeInput.Trim();
                GUIUtility.systemCopyBuffer = coord;
                Log(ModL10n.T("[完成] 已复制坐标码：", "[Done] Copied coord: ") + coord, true);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (_clusterPickerOpen)
            {
                GUILayout.BeginHorizontal();
                _clusterSearch = ModUiTheme.LabeledInput(ModL10n.T("搜星群", "Filter"), _clusterSearch, 48f, 160f);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                _clusterPickScroll = GUILayout.BeginScrollView(_clusterPickScroll, GUILayout.Height(110f));
                string ckw = (_clusterSearch ?? "").Trim();
                for (int i = 0; i < _clusters.Count; i++)
                {
                    ModClusterChoice c = _clusters[i];
                    if (ckw.Length > 0 && c.DisplayName.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0 &&
                        c.Prefix.IndexOf(ckw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (GUILayout.Button(c.DisplayName + " [" + c.Prefix + "] (" + c.WorldCount + ")",
                        i == _selClusterIdx ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    {
                        _selClusterIdx = i;
                        _worldIdxInput = "0";
                        _clusterPickerOpen = false;
                        curCluster = _clusters[i];
                    }
                }
                GUILayout.EndScrollView();
            }

            // Planetoid selector pills
            if (curCluster.WorldCount > 1)
            {
                int curWi = 0;
                int.TryParse(_worldIdxInput, out curWi);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("星球", "World"), ModUiTheme.SubLabelStyle, GUILayout.Width(34f));
                int wLim = Math.Min(curCluster.WorldCount, 8);
                for (int wi = 0; wi < wLim; wi++)
                {
                    string wLbl = wi < curCluster.WorldNames.Count ? curCluster.WorldNames[wi] : ("#" + wi);
                    if (ModUiTheme.ToggleButton(wLbl, curWi == wi))
                        _worldIdxInput = wi.ToString(CultureInfo.InvariantCulture);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            _dlcExp1 = ModUiTheme.DrawCheck(_dlcExp1, ModL10n.T("眼冒金星", "Spaced Out"));
            _dlc2 = ModUiTheme.DrawCheck(_dlc2, ModL10n.T("寒霜", "Frosty"));
            _dlc3 = ModUiTheme.DrawCheck(_dlc3, ModL10n.T("仿生", "Bionic"));
            _dlc4 = ModUiTheme.DrawCheck(_dlc4, ModL10n.T("史前", "Prehistoric"));
            _dlc5 = ModUiTheme.DrawCheck(_dlc5, ModL10n.T("汪洋", "Aquatic"));
            _storyCodeInput = ModUiTheme.LabeledInput(ModL10n.T("故事码", "Story"), _storyCodeInput, 42f, 52f);
            _mixingCodeInput = ModUiTheme.LabeledInput(ModL10n.T("混搭码", "Mix"), _mixingCodeInput, 42f, 52f);
            GUI.enabled = !_inSave;
            if (GUILayout.Button(ModL10n.T("同步当前菜单", "Sync Menu"), ModUiTheme.ChipOffStyle)) SyncMenuGameCfg();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            string[] subTabs = new string[]
            {
                ModL10n.T("高清地图预览 · 喷泉评级 · 资源总账", "HD Map Preview · Geysers · Ledger"),
                ModL10n.T("特质与喷泉自动筛种 · 收藏夹", "Auto Seed Finder & Favorites"),
                ModL10n.T("DLC 太空星图 (仅主菜单)", "Space Starmap (Main Menu)")
            };
            _seedSubTab = ModUiTheme.DrawPillTabs(_seedSubTab, subTabs, 28f);
            GUILayout.Space(4f);

            if (_seedSubTab == 0) DrawSeedPreviewSubTab(curCluster);
            else if (_seedSubTab == 1) DrawSeedFinderSubTab(curCluster);
            else DrawSeedStarmapSubTab(curCluster);

            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;
            if (ModUiTheme.DrawResizeGrip(ref _seedRect, WIN_SEED, 780f, 500f, Math.Max(840f, vw - 16f), Math.Max(540f, vh - 16f)))
                _rectsDirty = true;
        }

        void DrawSeedPreviewSubTab(ModClusterChoice curCluster)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("生成地图预览 + 资源总账", "Generate Preview & Ledger"), ModUiTheme.AccButtonStyle)) GeneratePreviewNow(curCluster);
            if (ModUiTheme.ToggleButton(ModL10n.T("元素色", "Elements"), _previewMode == ModPreviewViewMode.ElementColor)) { _previewMode = ModPreviewViewMode.ElementColor; RenderPreview(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("生态区", "Biomes"), _previewMode == ModPreviewViewMode.ZoneBiome)) { _previewMode = ModPreviewViewMode.ZoneBiome; RenderPreview(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("温度热图", "Temp"), _previewMode == ModPreviewViewMode.Temperature)) { _previewMode = ModPreviewViewMode.Temperature; RenderPreview(); }
            if (GUILayout.Button(ModL10n.T("★ 收藏该种子", "★ Favorite"), ModUiTheme.ChipOffStyle)) SaveCurrentSeedFavorite(curCluster);
            if (_previewTex != null && GUILayout.Button(ModL10n.T("导出 PNG", "Export PNG"), ModUiTheme.ChipOffStyle)) ExportOverlayTexture(_previewTex, "preview_" + _seedInput);
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_previewLedger))
                ModUiTheme.DrawBadge(_previewLedger, 1, GUILayout.ExpandWidth(true));

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(440f, 290f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _previewCanvas.DrawAndHandle(cv, _previewTex, _previewData != null ? _previewData.Width : 0, _previewData != null ? _previewData.Height : 0, out cx, out cy);

            GUILayout.Space(6f);
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(316f), GUILayout.ExpandHeight(true));
            if (_previewData != null)
            {
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "{0} ({1}×{2}) · {3}ms",
                    _previewData.WorldName, _previewData.Width, _previewData.Height, _previewData.ElapsedMs), ModUiTheme.BoldLabelStyle);
                GUILayout.Label(ModL10n.T("特质：", "Traits: ") + (string.IsNullOrEmpty(_previewData.TraitsSummary) ? ModL10n.T("无", "None") : _previewData.TraitsSummary),
                    ModUiTheme.SubLabelStyle);

                GUILayout.BeginHorizontal();
                if (ModUiTheme.ToggleButton(ModL10n.F("喷泉与遗迹 ({0})", "POIs ({0})", _previewData.Pois.Count), _previewRightMode == 0))
                    _previewRightMode = 0;
                if (ModUiTheme.ToggleButton(ModL10n.T("资源总账明细", "Resource Ledger"), _previewRightMode == 1))
                    _previewRightMode = 1;
                GUILayout.EndHorizontal();

                if (_previewRightMode == 0)
                {
                    GUILayout.BeginHorizontal();
                    if (ModUiTheme.ToggleButton(ModL10n.T("全部", "All"), _previewPoiCat == "all")) _previewPoiCat = "all";
                    if (ModUiTheme.ToggleButton(ModL10n.T("水源", "Water"), _previewPoiCat == "water_geyser")) _previewPoiCat = "water_geyser";
                    if (ModUiTheme.ToggleButton(ModL10n.T("气体", "Gas"), _previewPoiCat == "gas_vent")) _previewPoiCat = "gas_vent";
                    if (ModUiTheme.ToggleButton(ModL10n.T("金属", "Metal"), _previewPoiCat == "metal_volcano")) _previewPoiCat = "metal_volcano";
                    GUILayout.EndHorizontal();

                    _poiScroll = GUILayout.BeginScrollView(_poiScroll, GUILayout.ExpandHeight(true));
                    for (int i = 0; i < _previewData.Pois.Count; i++)
                    {
                        ModPreviewPoi poi = _previewData.Pois[i];
                        if (_previewPoiCat != "all" && !string.Equals(poi.Category, _previewPoiCat, StringComparison.OrdinalIgnoreCase)) continue;
                        Color prev = GUI.color;
                        if (poi.HasGeyserStats) GUI.color = GradeColor(poi.Grade);
                        string stats = poi.HasGeyserStats
                            ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1:0.#}g/s {2:0.#}℃", poi.GradeText, poi.AvgYieldGps, poi.OutputTempC)
                            : ("(" + poi.X + "," + poi.Y + ")");
                        GUILayout.Label(poi.DisplayName + ModL10n.T(" · 距 ", " · D") + poi.DistFromStart + " · " + stats, ModUiTheme.LabelStyle);
                        GUI.color = prev;
                    }
                    GUILayout.EndScrollView();
                }
                else
                {
                    _ledgerScroll = GUILayout.BeginScrollView(_ledgerScroll, GUILayout.ExpandHeight(true));
                    float totalWater = 0f, totalGas = 0f, totalMetal = 0f;
                    int waterN = 0, gasN = 0, metalN = 0;
                    for (int i = 0; i < _previewData.Pois.Count; i++)
                    {
                        ModPreviewPoi poi = _previewData.Pois[i];
                        if (!poi.HasGeyserStats) continue;
                        if (string.Equals(poi.Category, "water_geyser", StringComparison.OrdinalIgnoreCase)) { totalWater += poi.AvgYieldGps; waterN++; }
                        else if (string.Equals(poi.Category, "gas_vent", StringComparison.OrdinalIgnoreCase)) { totalGas += poi.AvgYieldGps; gasN++; }
                        else if (string.Equals(poi.Category, "metal_volcano", StringComparison.OrdinalIgnoreCase)) { totalMetal += poi.AvgYieldGps; metalN++; }
                    }
                    GUILayout.Label(ModL10n.F("供水：{0} 座 · 合计 {1:0.#} g/s", "Water: {0} geysers · {1:0.#} g/s", waterN, totalWater), ModUiTheme.BoldLabelStyle);
                    GUILayout.Label(ModL10n.F("气体：{0} 座 · 合计 {1:0.#} g/s", "Gas: {0} vents · {1:0.#} g/s", gasN, totalGas), ModUiTheme.BoldLabelStyle);
                    GUILayout.Label(ModL10n.F("金属：{0} 座 · 合计 {1:0.#} g/s", "Metal: {0} volcanos · {1:0.#} g/s", metalN, totalMetal), ModUiTheme.BoldLabelStyle);
                    GUILayout.Space(6f);
                    GUILayout.Label(ModL10n.T("主要元素格数排行（Top 18）：", "Top Elements by Tile Count (Top 18):"), ModUiTheme.SubLabelStyle);
                    for (int i = 0; i < _previewElemCounts.Count; i++)
                    {
                        KeyValuePair<string, int> kv = _previewElemCounts[i];
                        GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "  {0}. {1}: {2} {3}",
                            i + 1, kv.Key, kv.Value, ModL10n.T("格", "tiles")), ModUiTheme.SubLabelStyle);
                    }
                    GUILayout.EndScrollView();
                }
            }
            else
            {
                GUILayout.Label(ModL10n.T("点击上方「生成地图预览 + 资源总账」查看完整地形、间歇泉评级与资源统计。",
                    "Click 'Generate Preview & Ledger' above to inspect terrain, geyser grades, and resource totals."), ModUiTheme.SubLabelStyle);
            }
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

        void DrawSeedFinderSubTab(ModClusterChoice curCluster)
        {
            EnsureWorldTraitsLoaded();
            ModUiTheme.BeginCard(ModL10n.T("自动筛选条件（点击特质芯片循环：未设 -> 必选 ✓ -> 排除 ✗）", "Auto Seed Finder (Click trait chips: Any -> Require -> Exclude)"));

            _traitPickScroll = GUILayout.BeginScrollView(_traitPickScroll, GUILayout.Height(78f));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < _knownWorldTraits.Count; i++)
            {
                if (i > 0 && i % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                string tr = _knownWorldTraits[i];
                int st = 0;
                _traitFilterState.TryGetValue(tr, out st);
                string prefix = st == 1 ? "✓ " : (st == 2 ? "✗ " : "");
                GUIStyle bs = st == 1 ? ModUiTheme.ChipOnStyle : (st == 2 ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle);
                if (GUILayout.Button(prefix + tr, bs))
                {
                    st = (st + 1) % 3;
                    _traitFilterState[tr] = st;
                    SyncTraitStringsFromChips();
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _seedRequireNoTraits = ModUiTheme.DrawCheck(_seedRequireNoTraits, ModL10n.T("要求无特质", "No traits"));
            _seedPoiKeyword = ModUiTheme.LabeledInput(ModL10n.T("必含喷泉", "POI"), _seedPoiKeyword, 56f, 110f);
            GUILayout.Label(ModL10n.T("最低评级", "Grade"), ModUiTheme.SubLabelStyle, GUILayout.Width(54f));
            if (ModUiTheme.ToggleButton(ModL10n.T("不限", "Any"), _seedMinGrade == 0, GUILayout.Width(44f))) _seedMinGrade = 0;
            if (ModUiTheme.ToggleButton("A+", _seedMinGrade == 2, GUILayout.Width(36f))) _seedMinGrade = 2;
            if (ModUiTheme.ToggleButton("S", _seedMinGrade == 1, GUILayout.Width(30f))) _seedMinGrade = 1;
            GUILayout.FlexibleSpace();
            GUILayout.Label(ModL10n.T("速度", "Rate"), ModUiTheme.SubLabelStyle, GUILayout.Width(32f));
            if (ModUiTheme.ToggleButton(ModL10n.T("1/帧", "1/f"), _seedSearchPerFrame == 1, GUILayout.Width(50f))) _seedSearchPerFrame = 1;
            if (ModUiTheme.ToggleButton(ModL10n.T("2/帧", "2/f"), _seedSearchPerFrame == 2, GUILayout.Width(50f))) _seedSearchPerFrame = 2;
            if (ModUiTheme.ToggleButton(ModL10n.T("4/帧", "4/f"), _seedSearchPerFrame == 4, GUILayout.Width(50f))) _seedSearchPerFrame = 4;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _seedMustTraits = ModUiTheme.LabeledInput(ModL10n.T("必选词", "Must"), _seedMustTraits, 46f, 140f);
            _seedBanTraits = ModUiTheme.LabeledInput(ModL10n.T("排除词", "Ban"), _seedBanTraits, 46f, 140f);
            if (!_seedSearchActive)
            {
                GUI.enabled = !_inSave;
                if (GUILayout.Button(ModL10n.T("开始筛选", "Start Search"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                    StartSeedSearchFrom(_seedInput);
                if (GUILayout.Button(ModL10n.T("找下一个", "Find Next"), ModUiTheme.ButtonStyle, GUILayout.Width(82f)))
                {
                    int cur = 10000; int.TryParse(_seedInput, out cur);
                    StartSeedSearchFrom((cur + 1).ToString(CultureInfo.InvariantCulture));
                }
                GUI.enabled = true;
            }
            else
            {
                if (GUILayout.Button(_seedSearchPaused ? ModL10n.T("继续筛选", "Resume") : ModL10n.T("暂停", "Pause"),
                    ModUiTheme.ButtonStyle, GUILayout.Width(78f)))
                {
                    _seedSearchPaused = !_seedSearchPaused;
                    _nextSeedSearchAt = 0f;
                    if (_seedSearchPaused)
                        _seedSearchStatus = ModL10n.F("已暂停：已查 {0} 个（当前种子 {1}）", "Paused: {0} checked (seed {1})", _seedSearchChecked, _seedSearchCur);
                    else
                        _seedSearchStatus = ModL10n.F("继续筛选中：第 {0} 个（当前种子 {1}）", "Searching: {0} checked (seed {1})", _seedSearchChecked, _seedSearchCur);
                }
                if (GUILayout.Button(ModL10n.T("停止筛选", "Stop"), ModUiTheme.DangerButtonStyle, GUILayout.Width(84f)))
                {
                    _seedSearchActive = false;
                    _seedSearchPaused = false;
                    _seedSearchStatus = ModL10n.F("已停止：已查 {0} 个（下一个种子 {1}）", "Stopped: {0} checked (next seed {1})", _seedSearchChecked, _seedSearchCur);
                }
            }
            if (GUILayout.Button(ModL10n.T("清空条件", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
            {
                _traitFilterState.Clear();
                _seedMustTraits = ""; _seedBanTraits = ""; _seedPoiKeyword = ""; _seedMinGrade = 0; _seedRequireNoTraits = false;
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_seedSearchStatus))
                GUILayout.Label(_seedSearchStatus, ModUiTheme.BoldLabelStyle);
            if (_inSave && !_seedSearchActive)
                GUILayout.Label(ModL10n.T("种子筛选需在主菜单进行：存档内世界生成已禁用，请回主菜单再筛选。",
                    "Seed search runs on the main menu only: world generation is disabled inside a loaded colony."), ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("收藏种子 ({0} 条)", "Favorite Seeds ({0})", ModStorage.FavoriteSeeds.Count));
            _favSeedScroll = GUILayout.BeginScrollView(_favSeedScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < ModStorage.FavoriteSeeds.Count; i++)
            {
                ModFavoriteSeed fs = ModStorage.FavoriteSeeds[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(fs.ClusterName + ModL10n.T(" · 种子 ", " · Seed ") + fs.Seed + " · " + fs.TraitsSummary,
                    ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("复制", "Copy"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                {
                    GUIUtility.systemCopyBuffer = fs.Seed.ToString(CultureInfo.InvariantCulture);
                    Log(ModL10n.T("[完成] 已复制种子号", "[Done] Seed copied"), true);
                }
                if (GUILayout.Button(ModL10n.T("载入预览", "Preview"), ModUiTheme.ChipOnStyle, GUILayout.Width(72f)))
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
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();
        }

        void SyncTraitStringsFromChips()
        {
            List<string> must = new List<string>();
            List<string> ban = new List<string>();
            foreach (KeyValuePair<string, int> kv in _traitFilterState)
            {
                if (kv.Value == 1) must.Add(kv.Key);
                else if (kv.Value == 2) ban.Add(kv.Key);
            }
            _seedMustTraits = string.Join(",", must.ToArray());
            _seedBanTraits = string.Join(",", ban.ToArray());
        }

        void StartSeedSearchFrom(string seedText)
        {
            int startSeed = 10000;
            int.TryParse(seedText, out startSeed);
            if (startSeed <= 0) startSeed = 10000;
            _seedSearchCur = startSeed;
            _seedSearchChecked = 0;
            _seedSearchActive = true;
            _seedSearchPaused = false;
            _nextSeedSearchAt = 0f;
            _seedSearchStatus = ModL10n.T("正在查找符合条件的种子...", "Searching matching seeds...");
        }

        void DrawSeedStarmapSubTab(ModClusterChoice curCluster)
        {
            GUILayout.BeginHorizontal();
            GUI.enabled = !_inSave;
            if (GUILayout.Button(ModL10n.T("生成太空星图 (仅主菜单)", "Generate Starmap (Main Menu)"), ModUiTheme.AccButtonStyle))
                GenerateStarmapNow(curCluster);
            GUI.enabled = true;
            if (_starmapTex != null && GUILayout.Button(ModL10n.T("导出星图 PNG", "Export PNG"), ModUiTheme.ButtonStyle))
                ExportOverlayTexture(_starmapTex, "starmap_" + _seedInput);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            Rect cv = GUILayoutUtility.GetRect(420f, 320f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            _starmapCanvas.DrawAndHandle(cv, _starmapTex, 360, 360, out cx, out cy);
            GUILayout.Space(6f);
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(316f), GUILayout.ExpandHeight(true));
            if (_starmapData != null)
            {
                GUILayout.Label(ModL10n.F("星群半径：{0} 环 · 星球 {1} 颗 · 兴趣点 {2} 个",
                    "Cluster Radius: {0} rings · Worlds: {1} · POIs: {2}",
                    _starmapData.NumRings, _starmapData.Worlds.Count, _starmapData.Pois.Count), ModUiTheme.BoldLabelStyle);
                _poiScroll = GUILayout.BeginScrollView(_poiScroll, GUILayout.ExpandHeight(true));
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
            else
            {
                GUILayout.Label(ModL10n.T("在游戏主菜单点击「生成太空星图」查看小行星与遗迹分布。",
                    "Click 'Generate Starmap' from the main menu to inspect planetoids and POIs."), ModUiTheme.SubLabelStyle);
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void StepSeedSearchFrame()
        {
            if (_inSave)
            {
                _seedSearchActive = false;
                _seedSearchPaused = false;
                _seedSearchStatus = ModL10n.T("存档内无法进行种子筛选：请回到主菜单后再试。",
                    "Seed search is unavailable inside a save — return to the main menu and try again.");
                return;
            }
            if (_seedSearchPaused) return;
            if (Time.unscaledTime < _nextSeedSearchAt) return;
            ModClusterChoice curCluster = _clusters[_selClusterIdx < _clusters.Count ? _selClusterIdx : 0];
            string outPath = Path.Combine(ModStorage.CacheDir, "search_tmp.onip");
            int worldIdx = 0;
            int.TryParse(_worldIdxInput, out worldIdx);
            string story = string.IsNullOrEmpty(_storyCodeInput.Trim()) ? "-" : ("CODE:" + _storyCodeInput.Trim());
            int loops = Math.Max(1, Math.Min(4, _seedSearchPerFrame));
            for (int iter = 0; iter < loops && _seedSearchActive; iter++)
            {
                string cmd = string.Format(CultureInfo.InvariantCulture, "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}|FASTPOI",
                    curCluster.FilePath, _seedSearchCur, Math.Max(0, worldIdx), BuildActiveDlcCsv(), story, outPath, _mixingCodeInput.Trim());
                string p, e;
                _seedSearchChecked++;
                bool ok = ExecOk(cmd, out p, out e);
                // Yield between PREVIEW calls so the window can repaint and Pause/Stop clicks land.
                _nextSeedSearchAt = Time.unscaledTime + 0.12f;
                if (ok && File.Exists(outPath))
                {
                    ModMapPreviewData d = ModMapPreviewData.Read(outPath);
                    if (d != null && MatchesSeedFilter(d))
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
                _seedSearchCur++;
                if (_seedSearchChecked >= 300)
                {
                    _seedSearchActive = false;
                    _seedSearchStatus = ModL10n.F("已达单轮 300 个上限，筛选已停止（当前种子 {0}）", "Stopped at 300 seeds per batch (at {0})", _seedSearchCur);
                    return;
                }
            }
            _seedSearchStatus = ModL10n.F("筛选中：第 {0} 个（当前种子 {1}）", "Searching: {0} checked (seed {1})", _seedSearchChecked, _seedSearchCur);
        }

        bool MatchesSeedFilter(ModMapPreviewData d)
        {
            string t = d.TraitsSummary ?? "";
            if (_seedRequireNoTraits && !string.IsNullOrEmpty(t.Trim()) && t.Trim() != "无" && !string.Equals(t.Trim(), "None", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrEmpty(_seedMustTraits.Trim()))
            {
                string[] must = _seedMustTraits.Split(new char[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < must.Length; i++)
                    if (t.IndexOf(must[i].Trim(), StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            if (!string.IsNullOrEmpty(_seedBanTraits.Trim()))
            {
                string[] ban = _seedBanTraits.Split(new char[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < ban.Length; i++)
                    if (t.IndexOf(ban[i].Trim(), StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            string pkw = (_seedPoiKeyword ?? "").Trim();
            if (pkw.Length > 0 || _seedMinGrade > 0)
            {
                bool found = false;
                for (int i = 0; i < d.Pois.Count; i++)
                {
                    ModPreviewPoi poi = d.Pois[i];
                    if (pkw.Length > 0 && poi.DisplayName.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0 &&
                        poi.PrefabId.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (_seedMinGrade > 0 && (!poi.HasGeyserStats || poi.Grade == 0 || poi.Grade > _seedMinGrade)) continue;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            return true;
        }

        // ==================== POP-OUT: WIN_SETTINGS (SettingsForm Parity) ====================

        void DrawSettingsWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("设置与快捷键", "Settings & Hotkeys"),
                ModL10n.T("语言 · 缩放 · 安全备份 · 快捷键自定义", "Language · Scale · Backup · Hotkeys"),
                false, ref _settingsShaded, out closed);
            if (closed) { _showSettings = false; _capturingHotkeyIdx = -1; return; }
            if (_settingsShaded) return;

            _settingsScroll = GUILayout.BeginScrollView(_settingsScroll, GUILayout.ExpandHeight(true));

            // 01 外观与语言
            ModUiTheme.BeginCard(ModL10n.T("01  界面外观与语言", "01  Appearance & Language"));
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("界面语言", "Language"), ModUiTheme.BoldLabelStyle, GUILayout.Width(74f));
            if (ModUiTheme.ToggleButton(ModL10n.T("跟随游戏", "Auto"), ModStorage.LanguageMode == 0))
            { ModStorage.LanguageMode = 0; ModL10n.LanguageOverride = 0; ModL10n.RefreshFromGame(); ModStorage.Save(); }
            if (ModUiTheme.ToggleButton("简体中文", ModStorage.LanguageMode == 1))
            { ModStorage.LanguageMode = 1; ModL10n.LanguageOverride = 1; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton("English", ModStorage.LanguageMode == 2))
            { ModStorage.LanguageMode = 2; ModL10n.LanguageOverride = 2; ModStorage.Save(); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            bool uiAuto = ModStorage.UiScale <= 0.1f;
            float curUiScale = uiAuto ? ModUiTheme.GetEffectiveScale() : ModStorage.UiScale;
            string uiScaleTxt = uiAuto
                ? ModL10n.F("自动 {0:0.00}×", "Auto {0:0.00}×", curUiScale)
                : ModStorage.UiScale.ToString("0.00", CultureInfo.InvariantCulture) + "×";
            GUILayout.Label(ModL10n.F("界面缩放 ({0})", "UI Scale ({0})", uiScaleTxt),
                ModUiTheme.SubLabelStyle, GUILayout.Width(144f));
            float ns = ModUiTheme.DrawFlatSlider(curUiScale, 0.8f, 1.6f, 140f);
            if (Math.Abs(ns - curUiScale) > 0.002f)
            {
                // 自动模式下 thumb 显示的是当前生效比例；拖动即切换为手动缩放。
                ModStorage.UiScale = Math.Max(0.8f, Math.Min(1.6f, ns));
                _uiScaleDirty = true;
            }
            if (_uiScaleDirty && Event.current != null && Event.current.type == EventType.MouseUp)
            {
                _uiScaleDirty = false;
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("自动", "Auto"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) { ModStorage.UiScale = 0f; _uiScaleDirty = false; ModStorage.Save(); }
            if (GUILayout.Button("100%", ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) { ModStorage.UiScale = 1.0f; ModStorage.Save(); }
            if (GUILayout.Button("125%", ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) { ModStorage.UiScale = 1.25f; ModStorage.Save(); }
            if (GUILayout.Button("150%", ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) { ModStorage.UiScale = 1.50f; ModStorage.Save(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            bool capBefore = ModStorage.ShowCapsule;
            ModStorage.ShowCapsule = ModUiTheme.DrawCheck(ModStorage.ShowCapsule, ModL10n.T("顶部快捷浮动窗口", "Top Quick Floating Bar"));
            if (ModStorage.ShowCapsule != capBefore) ModStorage.Save();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("复位全部窗口位置", "Reset All Positions"), ModUiTheme.ButtonStyle))
            {
                ModStorage.CapsuleX = -1f; ModStorage.CapsuleY = 8f;
                ModStorage.MiniIconX = -1f; ModStorage.MiniIconY = 10f;
                ModStorage.MainX = 56f; ModStorage.MainY = 54f; ModStorage.MainW = 860f; ModStorage.MainH = 656f;
                ModStorage.InfoX = -1f; ModStorage.GeyserX = -1f; ModStorage.GuideX = -1f; ModStorage.GuideY = -1f;
                ModStorage.EffSupplyX = 96f; ModStorage.EffSupplyY = 56f;
                ModStorage.NoManualX = 104f; ModStorage.NoManualY = 62f;
                ModStorage.ImmRerollX = 112f; ModStorage.ImmRerollY = 68f;
                ModStorage.DupeProfX = 88f; ModStorage.DupeProfY = 52f;
                ModStorage.DupeEditX = 120f; ModStorage.DupeEditY = 70f;
                ModStorage.DupeSkillX = 180f; ModStorage.DupeSkillY = 110f;
                ModStorage.GeyserEditX = 96f; ModStorage.GeyserEditY = 58f;
                ModStorage.DiagX = 92f; ModStorage.DiagY = 58f;
                ModStorage.SeedX = 76f; ModStorage.SeedY = 46f;
                ModStorage.ElemPickX = 210f; ModStorage.ElemPickY = 82f;
                ModStorage.SettingsX = 180f; ModStorage.SettingsY = 74f;
                ModStorage.SpeedCfgX = 160f; ModStorage.SpeedCfgY = 96f;
                InitWindowRects(); PersistWindowRects();
                Log(ModL10n.T("[完成] 所有浮窗位置已复位", "[Done] All window positions reset"), true);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("关闭「顶部快捷浮动窗口」后，关闭主窗口时屏幕会保留一个可拖动的小悬浮图标，点击即可重新打开主窗口。",
                "When Top Quick Floating Bar is off, closing the main window leaves a small draggable floating icon to reopen it."), ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            // 02 安全与反馈
            ModUiTheme.BeginCard(ModL10n.T("02  存档保护与游戏内反馈", "02  Safety & Feedback"));
            GUILayout.BeginHorizontal();
            ModStorage.AutoBackupEnabled = ModUiTheme.DrawCheck(ModStorage.AutoBackupEnabled, ModL10n.T("首次修改前自动备份 (.trainerbak)", "Auto backup before first edit (.trainerbak)"));
            ModStorage.PopFxEnabled = ModUiTheme.DrawCheck(ModStorage.PopFxEnabled, ModL10n.T("游戏内操作飘字提示 (PopFX)", "In-game PopFX feedback"));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            // 03 自定义全局快捷键
            ModUiTheme.BeginCard(ModL10n.T("03  全局快捷键自定义（点击后按任意键重绑，Delete 清除，Esc 取消）", "03  Hotkeys (Click, press any key, Delete clears, Esc cancels)"));
            GUILayout.BeginHorizontal();
            bool hkBefore = ModStorage.HotkeysEnabled;
            ModStorage.HotkeysEnabled = ModUiTheme.DrawCheck(ModStorage.HotkeysEnabled, ModL10n.T("启用自定义快捷键（Alt+~ / Alt+Z 始终可用）", "Enable custom hotkeys (Alt+~ / Alt+Z always work)"));
            if (ModStorage.HotkeysEnabled != hkBefore) ModStorage.Save();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("恢复默认键位", "Reset Defaults"), ModUiTheme.ChipOffStyle))
            { ModStorage.ResetDefaultHotkeys(); ModStorage.Save(); _capturingHotkeyIdx = -1; }
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("内置 Alt+~ 开关主面板、Alt+Z 开关顶部快捷栏、Alt+1/2/3 切速度，不受上方开关影响。", "Built-in Alt+~ toggles the main panel, Alt+Z toggles the top HUD, Alt+1/2/3 set speed. These stay active even if custom hotkeys are off."), ModUiTheme.SubLabelStyle);
            GUILayout.Space(4f);
            bool blkBefore = ModStorage.BlockConflictingGameHotkeys;
            ModStorage.BlockConflictingGameHotkeys = ModUiTheme.DrawCheck(
                ModStorage.BlockConflictingGameHotkeys,
                ModL10n.T("屏蔽与默认快捷键冲突的游戏原版快捷键（仅屏蔽冲突的 F5–F11）",
                    "Block vanilla game hotkeys that conflict with defaults (only conflicting F5–F11)"));
            if (ModStorage.BlockConflictingGameHotkeys != blkBefore)
            {
                ModStorage.Save();
                Log(ModStorage.BlockConflictingGameHotkeys
                    ? ModL10n.T("[完成] 已开启屏蔽冲突的游戏原版快捷键：", "[Done] Enabled blocking conflicting vanilla hotkeys: ") + ModStorage.FormatActiveBlockedHotkeys()
                    : ModL10n.T("[完成] 已关闭屏蔽冲突的游戏原版快捷键", "[Done] Disabled blocking conflicting vanilla hotkeys"), true);
            }
            string blkStateTxt = ModStorage.BlockConflictingGameHotkeys
                ? ModL10n.F("当前已屏蔽的原版冲突键：{0}（不影响 F1–F4、Space、Tab、WASD 及组合键）",
                    "Currently blocked vanilla keys: {0} (F1–F4, Space, Tab, WASD & combos unaffected)",
                    ModStorage.FormatActiveBlockedHotkeys())
                : ModL10n.T("若保留默认 F5–F11 快捷键，建议开启此选项；或在下方自定义 / 清除快捷键。开启后仅屏蔽冲突键，不影响 F1–F4、Space、Tab、WASD。",
                    "Recommended if keeping default F5–F11 hotkeys, or rebind/clear them below. Only conflicting keys are blocked; F1–F4, Space, Tab, and WASD stay untouched.");
            GUILayout.Label(blkStateTxt, ModUiTheme.SubLabelStyle);
            GUILayout.Space(4f);
            DrawHotkeyRow(0, ModL10n.T("主面板显隐：", "Toggle Main Panel:"), ModStorage.HkToggleMain);
            DrawHotkeyRow(1, ModL10n.T("全部科技解锁：", "Unlock All Research:"), ModStorage.HkResearchAll);
            DrawHotkeyRow(2, ModL10n.T("全体技能点 +1：", "All +1 Skill Point:"), ModStorage.HkSkillAdd);
            DrawHotkeyRow(3, ModL10n.T("全员技能学满：", "Max All Skills:"), ModStorage.HkSkillMax);
            DrawHotkeyRow(4, ModL10n.T("光标格刷物质：", "Spawn at Cursor:"), ModStorage.HkSpawnCursor);
            DrawHotkeyRow(5, ModL10n.T("解锁选中科技路径：", "Unlock Selected Path:"), ModStorage.HkResearchPath);
            DrawHotkeyRow(6, ModL10n.T("指定复制人技能窗：", "Dupe Skill Points:"), ModStorage.HkDupeSkill);
            ModUiTheme.EndCard();

            // 04 目录与引导
            ModUiTheme.BeginCard(ModL10n.T("04  配置目录与帮助引导", "04  Folders & Player Guide"));
            GUILayout.Label(ModStorage.DataRoot, ModUiTheme.SubLabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("打开配置与快照目录", "Open Data Folder"), ModUiTheme.ButtonStyle)) OpenFolderSafe(ModStorage.DataRoot);
            if (GUILayout.Button(ModL10n.T("导出执行记录", "Export Log"), ModUiTheme.ButtonStyle)) ExportActivityLog();
            if (GUILayout.Button(ModL10n.T("查看使用引导", "Open Guide"), ModUiTheme.ButtonStyle)) OpenGuide(0);
            if (GUILayout.Button(ModL10n.T("保存全部设置", "Save Settings"), ModUiTheme.AccButtonStyle))
            { PersistWindowRects(); Log(ModL10n.T("[完成] 设置已保存", "[Done] Settings saved"), true); }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        void DrawHotkeyRow(int idx, string label, KeyCode cur)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, ModUiTheme.LabelStyle, GUILayout.Width(210f));
            bool cap = (_capturingHotkeyIdx == idx);
            string txt = cap ? ModL10n.T("请按键...", "Press key...") : ModStorage.FormatHotkey(cur);
            if (GUILayout.Button(txt, cap ? ModUiTheme.AccButtonStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(120f)))
                _capturingHotkeyIdx = cap ? -1 : idx;
            if (GUILayout.Button(ModL10n.T("清除", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(52f)))
            {
                AssignHotkey(idx, KeyCode.None);
                if (_capturingHotkeyIdx == idx) _capturingHotkeyIdx = -1;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        // ---- Action methods ----

        void RefreshDiagnostics()
        {
            _diagWorlds.Clear();
            _diagDebris.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD DIAG", out p, out e)) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true); return; }
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                _diagHasData = true;
                string[] toks = lines[0].Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int t = 0; t < toks.Length; t++)
                {
                    int col = toks[t].IndexOf(':');
                    if (col <= 0) continue;
                    string k = toks[t].Substring(0, col);
                    string v = toks[t].Substring(col + 1);
                    if (k == "loose") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagLoose);
                    else if (k == "pickups") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagPickups);
                    else if (k == "critters") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagCritters);
                    else if (k == "flying") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagFlying);
                    else if (k == "jetpacks") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagJetpacks);
                    else if (k == "dupes") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagDupes);
                    else if (k == "conduits") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagConduits);
                    else if (k == "worlds") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _diagWorldCount);
                    else if (k == "mix") float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _diagMixRatio);
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length >= 9 && c[0] == "WORLD")
                    _diagWorlds.Add(new string[] { c[1], c[2], c[3], c[4], c[5], c[6], c[7], c[8] });
                else if (c.Length >= 5 && c[0] == "DEBRIS")
                    _diagDebris.Add(new string[] { c[1], c[2], c[3], c[4] });
            }
        }

        void RefreshSnapshots()
        {
            _snapLoaded = true;
            _snapshots.Clear();
            string sp = ResolveSavePath();
            if (!string.IsNullOrEmpty(sp)) _snapshots.AddRange(ModStorage.ListSnapshots(sp));
            if (_selSnapIdx >= _snapshots.Count) _selSnapIdx = Math.Max(0, _snapshots.Count - 1);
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
                ComputePreviewElemCounts();
                Log(ModL10n.T("[完成] 已生成地图预览", "[Done] Map preview generated"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void ComputePreviewElemCounts()
        {
            _previewElemCounts.Clear();
            if (_previewData == null || _previewData.Elements.Length == 0 || _previewData.ElemIdx.Length == 0) return;
            int[] cnt = new int[_previewData.Elements.Length];
            for (int i = 0; i < _previewData.ElemIdx.Length; i++)
            {
                ushort ei = _previewData.ElemIdx[i];
                if (ei < cnt.Length) cnt[ei]++;
            }
            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < cnt.Length; i++)
            {
                if (cnt[i] <= 0) continue;
                string nm = _previewData.Elements[i].Name;
                if (string.IsNullOrEmpty(nm)) continue;
                list.Add(new KeyValuePair<string, int>(nm, cnt[i]));
            }
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            int top = Math.Min(18, list.Count);
            for (int i = 0; i < top; i++) _previewElemCounts.Add(list[i]);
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
