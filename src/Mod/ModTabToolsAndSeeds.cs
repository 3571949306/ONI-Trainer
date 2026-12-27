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

    }
}
