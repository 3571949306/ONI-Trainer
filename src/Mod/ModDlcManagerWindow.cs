using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModDlcRow
        {
            public string Id = "";
            public string SteamAppId = "";
            public bool IsCosmetic;
            public bool Owned;
            public bool Installed;
            public bool Active;
            public bool Configured;
            public bool UsedBySave;
            public List<string> UsedByMods = new List<string>();
            public string Title = "";
            public bool Dirty { get { return Installed && (Active != Configured); } }
        }

        readonly List<ModDlcRow> _dlcMgrRows = new List<ModDlcRow>();
        readonly HashSet<string> _dlcSaveDepIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, List<string>> _dlcModDeps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string _dlcSaveDepName = "";
        bool _dlcMgrDirty;
        bool _dlcMgrInSave;
        string _dlcMgrPrefsPath = "";
        int _dlcMgrSelIdx = -1;
        Vector2 _dlcMgrScroll;
        float _dlcConfirmRestartUntil;
        string _dlcPresetName = "";
        int _dlcPresetSel;
        string _dlcPendingWarnText = "";
        string _dlcPendingBatchArg = "";
        string _dlcPendingBatchLabel = "";

        void RefreshDlcList()
        {
            string p, e;
            if (!ExecOk("HELPERCMD DLCLIST", out p, out e))
            {
                Log(ModL10n.T("[失败] 读取 DLC 列表：", "[Failed] Read DLC list: ") + ModL10n.HumanizeErr(e), true);
                return;
            }
            _dlcMgrRows.Clear();
            _dlcSaveDepIds.Clear();
            _dlcModDeps.Clear();
            _dlcSaveDepName = "";
            _dlcMgrDirty = false;
            _dlcMgrInSave = _inSave;
            string[] lines = (p ?? "").Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] parts = lines[0].Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("dirty:", StringComparison.OrdinalIgnoreCase))
                        _dlcMgrDirty = parts[i].Substring(6).Trim() == "1";
                    else if (parts[i].StartsWith("inSave:", StringComparison.OrdinalIgnoreCase))
                        _dlcMgrInSave = parts[i].Substring(7).Trim() == "1";
                    else if (parts[i].StartsWith("prefs:", StringComparison.OrdinalIgnoreCase))
                        _dlcMgrPrefsPath = parts[i].Substring(6).Trim();
                    else if (parts[i].StartsWith("saveDeps:", StringComparison.OrdinalIgnoreCase))
                    {
                        string raw = parts[i].Substring(9).Trim();
                        int eq = raw.IndexOf('=');
                        if (eq > 0)
                        {
                            _dlcSaveDepName = raw.Substring(0, eq).Trim();
                            string[] ids = raw.Substring(eq + 1).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int k = 0; k < ids.Length; k++) _dlcSaveDepIds.Add(ids[k].Trim());
                        }
                    }
                    else if (parts[i].StartsWith("modDeps:", StringComparison.OrdinalIgnoreCase))
                    {
                        string raw = parts[i].Substring(8).Trim();
                        string[] entries = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int k = 0; k < entries.Length; k++)
                        {
                            int eq = entries[k].IndexOf('=');
                            if (eq <= 0) continue;
                            string did = entries[k].Substring(0, eq).Trim();
                            string[] titles = entries[k].Substring(eq + 1).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                            List<string> list;
                            if (!_dlcModDeps.TryGetValue(did, out list)) { list = new List<string>(); _dlcModDeps[did] = list; }
                            for (int t = 0; t < titles.Length; t++)
                            {
                                string tn = titles[t].Trim();
                                if (tn.Length > 0 && !list.Contains(tn)) list.Add(tn);
                            }
                        }
                    }
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 8) continue;
                string did = c[0].Trim();
                ModDlcRow r = new ModDlcRow
                {
                    Id = did,
                    SteamAppId = c[1].Trim(),
                    IsCosmetic = c[2].Trim() == "1",
                    Owned = c[3].Trim() == "1",
                    Installed = c[4].Trim() == "1",
                    Active = c[5].Trim() == "1",
                    Configured = c[6].Trim() == "1",
                    UsedBySave = _dlcSaveDepIds.Contains(did),
                    Title = c[7].Trim()
                };
                List<string> mdeps;
                if (_dlcModDeps.TryGetValue(did, out mdeps) && mdeps != null) r.UsedByMods.AddRange(mdeps);
                if (r.Dirty) _dlcMgrDirty = true;
                _dlcMgrRows.Add(r);
            }
        }

        void DrawDlcMgrWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("DLC 管理器（扩展与装扮包）", "DLC Manager (Expansions & Cosmetics)"),
                ModL10n.F("共 {0} 个 DLC", "{0} DLCs", _dlcMgrRows.Count),
                false, ref _dlcMgrShaded, out closed);
            if (closed) { _showDlcMgr = false; return; }
            if (_dlcMgrShaded) return;

            int instCnt = 0, enCnt = 0;
            for (int i = 0; i < _dlcMgrRows.Count; i++)
            {
                if (_dlcMgrRows[i].Installed)
                {
                    instCnt++;
                    if (_dlcMgrRows[i].Configured) enCnt++;
                }
            }

            // Summary strip
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("已安装 {0} / {1}", "Installed {0} / {1}", instCnt, _dlcMgrRows.Count), 0, GUILayout.Width(112f));
            ModUiTheme.DrawBadge(ModL10n.F("已启用 {0} / {1}", "Enabled {0} / {1}", enCnt, instCnt), 1, GUILayout.Width(112f));
            if (_dlcMgrDirty)
                ModUiTheme.DrawBadge(ModL10n.T("修改已保存 · 重启生效", "Saved · Restart to apply"), 2, GUILayout.Width(166f));
            GUILayout.FlexibleSpace();
            bool confirmActive = Time.unscaledTime < _dlcConfirmRestartUntil;
            string restartLbl = confirmActive
                ? (_dlcMgrInSave ? ModL10n.T("确认重启(先存档!)", "Confirm Restart!") : ModL10n.T("再点一次重启", "Click to Restart"))
                : ModL10n.T("立即重启游戏", "Restart Game");
            if (GUILayout.Button(restartLbl, confirmActive ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle, GUILayout.Width(122f)))
            {
                if (!confirmActive) _dlcConfirmRestartUntil = Time.unscaledTime + 5f;
                else
                {
                    _dlcConfirmRestartUntil = 0f;
                    string p, e;
                    if (!ExecOk("HELPERCMD DLCRESTART", out p, out e))
                        Log(ModL10n.T("[失败] 重启游戏：", "[Failed] Restart game: ") + ModL10n.HumanizeErr(e), true);
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Built-in presets toolbar
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(58f)))
                RefreshDlcList();
            if (GUILayout.Button(ModL10n.T("全部启用已购", "All Owned"), ModUiTheme.ChipOffStyle, GUILayout.Width(94f)))
                RequestDlcMode(0);
            if (GUILayout.Button(ModL10n.T("本体+装扮", "Base+Cosmetic"), ModUiTheme.ChipOffStyle, GUILayout.Width(94f)))
                RequestDlcMode(1);
            if (GUILayout.Button(ModL10n.T("仅眼冒金星", "SO Only"), ModUiTheme.ChipOffStyle, GUILayout.Width(84f)))
                RequestDlcMode(2);
            if (GUILayout.Button(ModL10n.T("仅本体(全关)", "Base Only"), ModUiTheme.ChipOffStyle, GUILayout.Width(90f)))
                RequestDlcMode(3);
            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(_dlcMgrPrefsPath) && GUILayout.Button(ModL10n.T("配置目录", "Config Dir"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
            {
                try { OpenFolderSafe(Path.GetDirectoryName(_dlcMgrPrefsPath)); } catch { }
            }
            GUILayout.EndHorizontal();

            // Pending dependency confirmation banner
            if (!string.IsNullOrEmpty(_dlcPendingWarnText))
            {
                GUILayout.Space(4f);
                ModUiTheme.DrawBadge(_dlcPendingWarnText, 2, GUILayout.ExpandWidth(true));
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ModL10n.T("仍要关闭", "Disable Anyway"), ModUiTheme.DangerButtonStyle, GUILayout.Width(100f)))
                {
                    ExecuteDlcBatch(_dlcPendingBatchArg, _dlcPendingBatchLabel);
                    _dlcPendingWarnText = "";
                }
                if (GUILayout.Button(ModL10n.T("取消", "Cancel"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
                    _dlcPendingWarnText = "";
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4f);

            const float offEn = 6f, wEn = 34f;
            const float offKind = 44f, wKind = 66f;
            const float offTitle = 114f, wTitle = 178f;
            const float offDep = 296f, wDep = 94f;
            const float offStat = 394f, wStat = 132f;
            const float offAct = 530f;

            Rect hdrR = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrR, ModUiTheme.Hex(0x162426));
            GUI.Label(new Rect(hdrR.x + offEn, hdrR.y, wEn, hdrR.height), ModL10n.T("启用", "On"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offKind, hdrR.y, wKind, hdrR.height), ModL10n.T("类型", "Type"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offTitle, hdrR.y, wTitle, hdrR.height), ModL10n.T("DLC 名称", "DLC Name"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offDep, hdrR.y, wDep, hdrR.height), ModL10n.T("依赖提醒", "Dep"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offStat, hdrR.y, wStat, hdrR.height), ModL10n.T("当前状态", "Status"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offAct, hdrR.y, Math.Max(70f, hdrR.width - offAct - 4f), hdrR.height), ModL10n.T("操作", "Action"), ModUiTheme.TableHeadStyle);

            _dlcMgrScroll = GUILayout.BeginScrollView(_dlcMgrScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _dlcMgrRows.Count; i++)
            {
                ModDlcRow r = _dlcMgrRows[i];
                bool isSel = (_dlcMgrSelIdx == i);
                Rect rowR = GUILayoutUtility.GetRect(0f, 28f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(rowR.x, rowR.y, 3f, rowR.height), ModUiTheme.Acc);

                bool prevEn = GUI.enabled;
                GUI.enabled = prevEn && r.Installed;
                bool nextEn = GUI.Toggle(new Rect(rowR.x + offEn + 6f, rowR.y + 5f, 20f, 18f), r.Installed && r.Configured, "");
                if (r.Installed && nextEn != r.Configured)
                    RequestSingleDlc(r, nextEn);
                GUI.enabled = prevEn;

                Rect clickR = new Rect(rowR.x + offKind, rowR.y, offAct - offKind - 4f, rowR.height);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && clickR.Contains(Event.current.mousePosition))
                {
                    _dlcMgrSelIdx = i;
                    Event.current.Use();
                }

                string kindLbl = r.IsCosmetic ? ModL10n.T("装扮包", "Cosmetic") : ModL10n.T("玩法扩展", "Expansion");
                string depLbl = r.UsedBySave && r.UsedByMods.Count > 0 ? ModL10n.T("存档+模组", "Save+Mod")
                    : (r.UsedBySave ? ModL10n.T("存档依赖", "Save Dep")
                    : (r.UsedByMods.Count > 0 ? ModL10n.T("模组依赖", "Mod Dep")
                    : (r.Installed ? "—" : (r.Owned ? ModL10n.T("未安装", "No Files") : ModL10n.T("未拥有", "N/A")))));
                string stLbl = !r.Installed
                    ? ModL10n.T("不可用", "N/A")
                    : (r.Dirty
                        ? (r.Configured ? ModL10n.T("将启用(重启)", "Enable(rst)") : ModL10n.T("将禁用(重启)", "Disable(rst)"))
                        : (r.Configured ? ModL10n.T("已启用", "Enabled") : ModL10n.T("已禁用", "Disabled")));

                GUI.Label(new Rect(rowR.x + offKind, rowR.y, wKind, rowR.height), kindLbl, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offTitle, rowR.y, wTitle, rowR.height), r.Title, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + offDep, rowR.y, wDep, rowR.height), depLbl, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offStat, rowR.y, wStat, rowR.height), stLbl, ModUiTheme.TableCellSubStyle);

                if (r.Installed)
                {
                    string btnLbl = r.Configured ? ModL10n.T("禁用", "Disable") : ModL10n.T("启用", "Enable");
                    if (GUI.Button(new Rect(rowR.x + offAct, rowR.y + 3f, 70f, 22f), btnLbl, ModUiTheme.ChipOffStyle))
                        RequestSingleDlc(r, !r.Configured);
                }
            }
            GUILayout.EndScrollView();

            // Custom preset bar
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _dlcPresetName = ModUiTheme.LabeledInput(ModL10n.T("方案名", "Preset"), _dlcPresetName, 44f, 110f);
            if (GUILayout.Button(ModL10n.T("保存当前", "Save"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
            {
                string nm = (_dlcPresetName ?? "").Trim();
                if (nm.Length > 0)
                {
                    ModStorage.ModDlcPreset np = new ModStorage.ModDlcPreset { Name = nm };
                    for (int i = 0; i < _dlcMgrRows.Count; i++)
                        if (_dlcMgrRows[i].Installed && _dlcMgrRows[i].Configured) np.EnabledIds.Add(_dlcMgrRows[i].Id);
                    ModStorage.DlcPresets.RemoveAll(delegate(ModStorage.ModDlcPreset x) { return string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase); });
                    ModStorage.DlcPresets.Add(np);
                    ModStorage.Save();
                    _dlcPresetName = "";
                    _dlcPresetSel = ModStorage.DlcPresets.Count - 1;
                }
            }
            if (ModStorage.DlcPresets.Count > 0)
            {
                if (_dlcPresetSel >= ModStorage.DlcPresets.Count) _dlcPresetSel = 0;
                if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                    _dlcPresetSel = (_dlcPresetSel - 1 + ModStorage.DlcPresets.Count) % ModStorage.DlcPresets.Count;
                ModStorage.ModDlcPreset curP = ModStorage.DlcPresets[_dlcPresetSel];
                GUILayout.Label(curP.Name + " (" + curP.EnabledIds.Count + ")", ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(26f)))
                    _dlcPresetSel = (_dlcPresetSel + 1) % ModStorage.DlcPresets.Count;
                if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(54f)))
                {
                    HashSet<string> set = new HashSet<string>(curP.EnabledIds, StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < _dlcMgrRows.Count; i++)
                        if (_dlcMgrRows[i].Installed) map[_dlcMgrRows[i].Id] = set.Contains(_dlcMgrRows[i].Id);
                    RequestDlcBatch(map, curP.Name);
                }
                if (GUILayout.Button(ModL10n.T("删", "Del"), ModUiTheme.DangerButtonStyle, GUILayout.Width(36f)))
                {
                    ModStorage.DlcPresets.RemoveAt(_dlcPresetSel);
                    ModStorage.Save();
                    if (_dlcPresetSel >= ModStorage.DlcPresets.Count) _dlcPresetSel = 0;
                }
            }
            else
            {
                GUILayout.Label(ModL10n.T("暂无自定义 DLC 方案", "No saved DLC presets"), ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
            }
            GUILayout.EndHorizontal();
        }

        void RequestSingleDlc(ModDlcRow r, bool enable)
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            map[r.Id] = enable;
            RequestDlcBatch(map, r.Title + " -> " + (enable ? ModL10n.T("启用", "On") : ModL10n.T("禁用", "Off")));
        }

        void RequestDlcMode(int mode)
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _dlcMgrRows.Count; i++)
            {
                ModDlcRow r = _dlcMgrRows[i];
                if (!r.Installed) continue;
                bool en = mode == 0 ? true : (mode == 1 ? r.IsCosmetic : (mode == 2 ? string.Equals(r.Id, "EXPANSION1_ID", StringComparison.OrdinalIgnoreCase) : false));
                map[r.Id] = en;
            }
            string lbl = mode == 0 ? ModL10n.T("全部启用已购", "All Owned") : (mode == 1 ? ModL10n.T("本体+装扮", "Base+Cosmetic") : (mode == 2 ? ModL10n.T("仅眼冒金星", "SO Only") : ModL10n.T("仅本体", "Base Only")));
            RequestDlcBatch(map, lbl);
        }

        void RequestDlcBatch(Dictionary<string, bool> map, string label)
        {
            if (map == null || map.Count == 0) return;
            List<string> pairs = new List<string>();
            List<string> warns = new List<string>();
            for (int i = 0; i < _dlcMgrRows.Count; i++)
            {
                ModDlcRow r = _dlcMgrRows[i];
                bool target;
                if (!map.TryGetValue(r.Id, out target)) continue;
                pairs.Add(r.Id + "=" + (target ? "1" : "0"));
                if (!target && r.Configured && (r.UsedBySave || r.UsedByMods.Count > 0))
                {
                    string w = r.Title;
                    if (r.UsedBySave && r.UsedByMods.Count > 0) w += ModL10n.T("(存档+模组)", "(Save+Mod)");
                    else if (r.UsedBySave) w += ModL10n.T("(存档依赖)", "(Save)");
                    else w += ModL10n.T("(模组依赖)", "(Mod)");
                    warns.Add(w);
                }
            }
            string arg = string.Join(",", pairs.ToArray());
            if (warns.Count > 0)
            {
                _dlcPendingWarnText = ModL10n.T("⚠ 依赖提醒：以下 DLC 正被存档或已启模组使用：", "⚠ Dependency warning: ") + string.Join("、", warns.ToArray());
                _dlcPendingBatchArg = arg;
                _dlcPendingBatchLabel = label;
                return;
            }
            ExecuteDlcBatch(arg, label);
        }

        void ExecuteDlcBatch(string arg, string label)
        {
            string p, e;
            if (ExecOk("HELPERCMD DLCSET " + arg, out p, out e))
            {
                Log(ModL10n.F("[DLC] 已应用：{0}（重启游戏生效）", "[DLC] Applied: {0} (restart to apply)", label), false);
                RefreshDlcList();
            }
            else
            {
                Log(ModL10n.T("[失败] 切换 DLC：", "[Failed] Toggle DLC: ") + ModL10n.HumanizeErr(e), true);
            }
        }
    }
}
