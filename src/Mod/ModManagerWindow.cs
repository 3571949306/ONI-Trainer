using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModMgrRow
        {
            public int Index;
            public string Platform = "";
            public string Id = "";
            public string StaticId = "";
            public bool Enabled;
            public bool Active;
            public string Status = "";
            public string Compat = "OK";
            public int Crashes;
            public string VerStr = "";
            public long InstTs;
            public long SteamTs;
            public string UpdState = "local"; // ok | outdated | downloading | local
            public string InstallPath = "";
            public string Title = "";
        }

        readonly List<ModMgrRow> _modMgrRows = new List<ModMgrRow>();
        bool _modMgrDirty;
        bool _modMgrSteamReady;
        string _modMgrDir = "";
        int _modMgrFilterTab; // 0=all, 1=steam, 2=local, 3=enabled, 4=outdated
        string _modMgrSearch = "";
        bool _modMgrKeepSelf = true;
        int _modMgrSelIdx = -1;
        Vector2 _modMgrScroll;
        string _modMgrPresetName = "";
        int _modMgrPresetSel;

        void RefreshModList()
        {
            string p, e;
            if (!ExecOk("HELPERCMD MODLIST", out p, out e))
            {
                Log(ModL10n.T("[失败] 读取模组列表：", "[Failed] Read mod list: ") + ModL10n.HumanizeErr(e), true);
                return;
            }
            _modMgrRows.Clear();
            string[] lines = (p ?? "").Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] parts = lines[0].Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("dirty:", StringComparison.OrdinalIgnoreCase))
                        _modMgrDirty = parts[i].Substring(6).Trim() == "1";
                    else if (parts[i].StartsWith("steamReady:", StringComparison.OrdinalIgnoreCase))
                        _modMgrSteamReady = parts[i].Substring(11).Trim() == "1";
                    else if (parts[i].StartsWith("dir:", StringComparison.OrdinalIgnoreCase))
                        _modMgrDir = parts[i].Substring(4).Trim();
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 15) continue;
                int idx = 0, crashes = 0;
                long instTs = 0, steamTs = 0;
                int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx);
                int.TryParse(c[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out crashes);
                long.TryParse(c[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out instTs);
                long.TryParse(c[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out steamTs);
                _modMgrRows.Add(new ModMgrRow
                {
                    Index = idx,
                    Platform = c[1],
                    Id = c[2],
                    StaticId = c[3],
                    Enabled = c[4] == "1",
                    Active = c[5] == "1",
                    Status = c[6],
                    Compat = c[7],
                    Crashes = crashes,
                    VerStr = c[9],
                    InstTs = instTs,
                    SteamTs = steamTs,
                    UpdState = c[12],
                    InstallPath = c[13],
                    Title = c[14]
                });
            }
        }

        void DrawModMgrWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("模组管理器与统一更新", "Mod Manager & Updater"),
                ModL10n.F("共 {0} 个模组", "{0} installed", _modMgrRows.Count),
                false, ref _modMgrShaded, out closed);
            if (closed) { _showModMgr = false; return; }
            if (_modMgrShaded) return;

            int enabledCnt = 0, outdatedCnt = 0, steamCnt = 0;
            for (int i = 0; i < _modMgrRows.Count; i++)
            {
                ModMgrRow r = _modMgrRows[i];
                if (r.Enabled) enabledCnt++;
                if (r.UpdState == "outdated") outdatedCnt++;
                if (string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase)) steamCnt++;
            }

            // Summary strip
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("已启用 {0} / {1}", "Enabled {0} / {1}", enabledCnt, _modMgrRows.Count), 1, GUILayout.Width(132f));
            ModUiTheme.DrawBadge(ModL10n.F("Steam {0} 个", "Steam {0}", steamCnt), 0, GUILayout.Width(96f));
            if (outdatedCnt > 0)
                ModUiTheme.DrawBadge(ModL10n.F("可更新 {0} 个", "{0} Update(s)", outdatedCnt), 2, GUILayout.Width(108f));
            if (_modMgrDirty)
                ModUiTheme.DrawBadge(ModL10n.T("修改已保存 · 重启游戏生效", "Saved · Restart to apply"), 2, GUILayout.Width(186f));
            GUILayout.FlexibleSpace();
            if (!_modMgrSteamReady)
                GUILayout.Label(ModL10n.T("Steam 未就绪", "Steam offline"), ModUiTheme.SubLabelStyle, GUILayout.Width(86f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Toolbar
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新列表", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(80f)))
                RefreshModList();
            if (GUILayout.Button(ModL10n.T("一键更新全部可更新", "Update Outdated"), ModUiTheme.AccButtonStyle, GUILayout.Width(138f)))
                RunModUpdate("outdated");
            if (GUILayout.Button(ModL10n.T("强制重下全部 Steam", "Force Sync Steam"), ModUiTheme.ButtonStyle, GUILayout.Width(134f)))
                RunModUpdate("all");
            if (GUILayout.Button(ModL10n.T("全部启用", "Enable All"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
                RunModEnableAll(true);
            if (GUILayout.Button(ModL10n.T("全部禁用", "Disable All"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
                RunModEnableAll(false);
            _modMgrKeepSelf = ModUiTheme.DrawCheck(_modMgrKeepSelf, ModL10n.T("保留本修改器", "Keep self"), GUILayout.Width(100f));
            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(_modMgrDir) && GUILayout.Button(ModL10n.T("模组目录", "Mods Dir"), ModUiTheme.ChipOffStyle, GUILayout.Width(72f)))
                OpenFolderSafe(_modMgrDir);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Filters + search
            GUILayout.BeginHorizontal();
            string[] filters = new string[] {
                ModL10n.T("全部", "All"),
                "Steam",
                ModL10n.T("本地/Dev", "Local"),
                ModL10n.T("已启用", "Enabled"),
                ModL10n.T("待更新", "Outdated")
            };
            _modMgrFilterTab = ModUiTheme.DrawPillTabs(_modMgrFilterTab, filters, 22f);
            GUILayout.Space(8f);
            _modMgrSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _modMgrSearch, 36f, 150f);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Filter rows
            string kw = (_modMgrSearch ?? "").Trim();
            List<ModMgrRow> shown = new List<ModMgrRow>();
            for (int i = 0; i < _modMgrRows.Count; i++)
            {
                ModMgrRow r = _modMgrRows[i];
                bool isSteam = string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase);
                if (_modMgrFilterTab == 1 && !isSteam) continue;
                if (_modMgrFilterTab == 2 && isSteam) continue;
                if (_modMgrFilterTab == 3 && !r.Enabled) continue;
                if (_modMgrFilterTab == 4 && r.UpdState != "outdated") continue;
                if (kw.Length > 0 && r.Title.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && r.StaticId.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                shown.Add(r);
            }

            // Strictly aligned fixed-column table
            const float offIdx = 4f, wIdx = 28f;
            const float offEn = 34f, wEn = 36f;
            const float offPlat = 74f, wPlat = 54f;
            const float offTitle = 132f, wTitle = 260f;
            const float offVer = 398f, wVer = 76f;
            const float offStat = 478f, wStat = 110f;
            const float offAct = 594f;

            Rect hdrR = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrR, ModUiTheme.Hex(0x162426));
            GUI.Label(new Rect(hdrR.x + offIdx, hdrR.y, wIdx, hdrR.height), "#", ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offEn, hdrR.y, wEn, hdrR.height), ModL10n.T("启用", "On"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offPlat, hdrR.y, wPlat, hdrR.height), ModL10n.T("来源", "Src"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offTitle, hdrR.y, wTitle, hdrR.height), ModL10n.T("模组名称", "Title"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offVer, hdrR.y, wVer, hdrR.height), ModL10n.T("版本", "Ver"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offStat, hdrR.y, wStat, hdrR.height), ModL10n.T("状态", "Status"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offAct, hdrR.y, Math.Max(80f, hdrR.width - offAct - 4f), hdrR.height), ModL10n.T("操作", "Actions"), ModUiTheme.TableHeadStyle);

            _modMgrScroll = GUILayout.BeginScrollView(_modMgrScroll, GUILayout.ExpandHeight(true));
            ModMgrRow selRow = null;
            for (int i = 0; i < shown.Count; i++)
            {
                ModMgrRow r = shown[i];
                bool isSel = (_modMgrSelIdx == r.Index);
                if (isSel) selRow = r;
                Rect rowR = GUILayoutUtility.GetRect(0f, 26f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(rowR.x, rowR.y, 3f, rowR.height), ModUiTheme.Acc);

                GUI.Label(new Rect(rowR.x + offIdx, rowR.y, wIdx, rowR.height), (r.Index + 1).ToString(CultureInfo.InvariantCulture), ModUiTheme.TableCellSubStyle);

                bool nextEn = GUI.Toggle(new Rect(rowR.x + offEn + 6f, rowR.y + 4f, 20f, 18f), r.Enabled, "");
                if (nextEn != r.Enabled)
                {
                    string p, e;
                    if (ExecOk("HELPERCMD MODTOGGLE " + r.Platform + "|" + r.Id + "|" + (nextEn ? "1" : "0"), out p, out e))
                        RefreshModList();
                }

                Rect clickR = new Rect(rowR.x + offPlat, rowR.y, offAct - offPlat - 4f, rowR.height);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && clickR.Contains(Event.current.mousePosition))
                {
                    _modMgrSelIdx = r.Index;
                    Event.current.Use();
                }

                string srcLbl = string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase) ? "Steam" : r.Platform;
                string stLbl = ModMgrStatusLabel(r);
                GUI.Label(new Rect(rowR.x + offPlat, rowR.y, wPlat, rowR.height), srcLbl, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offTitle, rowR.y, wTitle, rowR.height), r.Title, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + offVer, rowR.y, wVer, rowR.height), string.IsNullOrEmpty(r.VerStr) ? "—" : r.VerStr, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offStat, rowR.y, wStat, rowR.height), stLbl, ModUiTheme.TableCellSubStyle);

                float ax = rowR.x + offAct;
                if (r.Index > 0 && GUI.Button(new Rect(ax, rowR.y + 2f, 24f, 22f), "↑", ModUiTheme.ChipOffStyle))
                {
                    string p, e;
                    if (ExecOk("HELPERCMD MODMOVE " + r.Index + "|" + (r.Index - 1), out p, out e)) RefreshModList();
                }
                if (r.Index < _modMgrRows.Count - 1 && GUI.Button(new Rect(ax + 26f, rowR.y + 2f, 24f, 22f), "↓", ModUiTheme.ChipOffStyle))
                {
                    string p, e;
                    if (ExecOk("HELPERCMD MODMOVE " + r.Index + "|" + (r.Index + 1), out p, out e)) RefreshModList();
                }
                if (string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase) && GUI.Button(new Rect(ax + 52f, rowR.y + 2f, 44f, 22f), ModL10n.T("更新", "Upd"), ModUiTheme.ChipOffStyle))
                    RunModUpdate(r.Id);
                if (!string.IsNullOrEmpty(r.InstallPath) && GUI.Button(new Rect(ax + 98f, rowR.y + 2f, 44f, 22f), ModL10n.T("目录", "Dir"), ModUiTheme.ChipOffStyle))
                    OpenFolderSafe(r.InstallPath);
            }
            GUILayout.EndScrollView();

            // Footer: selected detail + presets
            GUILayout.Space(4f);
            ModUiTheme.BeginCard(ModL10n.T("模组预设方案与详情", "Presets & Selected Mod"));
            if (selRow != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.F("ID: {0}  ·  StaticID: {1}", "ID: {0}  ·  StaticID: {1}", selRow.Id, selRow.StaticId), ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (string.Equals(selRow.Platform, "Steam", StringComparison.OrdinalIgnoreCase))
                {
                    if (GUILayout.Button(ModL10n.T("打开创意工坊页", "Workshop Page"), ModUiTheme.ChipOffStyle, GUILayout.Width(108f)))
                    {
                        try { Application.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=" + selRow.Id); } catch { }
                    }
                }
                if (!string.IsNullOrEmpty(selRow.InstallPath) && GUILayout.Button(ModL10n.T("打开目录", "Open Folder"), ModUiTheme.ChipOffStyle, GUILayout.Width(82f)))
                    OpenFolderSafe(selRow.InstallPath);
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            _modMgrPresetName = ModUiTheme.LabeledInput(ModL10n.T("方案名", "Preset"), _modMgrPresetName, 44f, 120f);
            if (GUILayout.Button(ModL10n.T("保存当前启用为方案", "Save Current"), ModUiTheme.ButtonStyle, GUILayout.Width(128f)))
            {
                string nm = (_modMgrPresetName ?? "").Trim();
                if (nm.Length > 0)
                {
                    ModStorage.ModManagerPreset p = new ModStorage.ModManagerPreset { Name = nm };
                    for (int i = 0; i < _modMgrRows.Count; i++)
                    {
                        if (_modMgrRows[i].Enabled)
                            p.ModKeys.Add(!string.IsNullOrEmpty(_modMgrRows[i].StaticId) ? _modMgrRows[i].StaticId : _modMgrRows[i].Id);
                    }
                    ModStorage.ModPresets.RemoveAll(delegate(ModStorage.ModManagerPreset x) { return string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase); });
                    ModStorage.ModPresets.Add(p);
                    ModStorage.Save();
                    _modMgrPresetSel = ModStorage.ModPresets.Count - 1;
                    Log(ModL10n.F("[完成] 已保存模组方案：{0}（{1} 项）", "[Done] Saved mod preset: {0} ({1})", nm, p.ModKeys.Count), true);
                }
            }
            if (ModStorage.ModPresets.Count > 0)
            {
                if (_modMgrPresetSel < 0 || _modMgrPresetSel >= ModStorage.ModPresets.Count) _modMgrPresetSel = 0;
                ModStorage.ModManagerPreset curP = ModStorage.ModPresets[_modMgrPresetSel];
                if (GUILayout.Button("<", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)))
                    _modMgrPresetSel = (_modMgrPresetSel - 1 + ModStorage.ModPresets.Count) % ModStorage.ModPresets.Count;
                ModUiTheme.DrawBadge(curP.Name + " (" + curP.ModKeys.Count + ")", 0, GUILayout.Width(132f));
                if (GUILayout.Button(">", ModUiTheme.ChipOffStyle, GUILayout.Width(24f)))
                    _modMgrPresetSel = (_modMgrPresetSel + 1) % ModStorage.ModPresets.Count;
                if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(56f)))
                {
                    string p, e;
                    string keysCsv = string.Join(",", curP.ModKeys.ToArray());
                    if (ExecOk("HELPERCMD MODPRESET_APPLY " + (_modMgrKeepSelf ? "1" : "0") + "|" + keysCsv, out p, out e))
                    {
                        Log(ModL10n.F("[完成] 已应用模组方案：{0}", "[Done] Applied preset: {0}", curP.Name), true);
                        RefreshModList();
                    }
                }
                if (GUILayout.Button(ModL10n.T("删", "Del"), ModUiTheme.ChipOffStyle, GUILayout.Width(32f)))
                {
                    ModStorage.ModPresets.RemoveAt(_modMgrPresetSel);
                    ModStorage.Save();
                    _modMgrPresetSel = 0;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.DrawResizeGrip(ref _modMgrRect, WIN_MODMGR, 720f, 460f, 1400f, 920f);
        }

        static string ModMgrStatusLabel(ModMgrRow r)
        {
            if (r.Crashes > 0) return ModL10n.F("崩溃 {0} 次", "Crashed ×{0}", r.Crashes);
            if (r.UpdState == "downloading") return ModL10n.T("下载中…", "Downloading");
            if (r.UpdState == "outdated") return ModL10n.T("可更新", "Update Ready");
            if (!string.Equals(r.Compat, "OK", StringComparison.OrdinalIgnoreCase)) return r.Compat;
            return r.Active ? ModL10n.T("运行中", "Active") : (r.Enabled ? ModL10n.T("待重启", "Pending") : ModL10n.T("已禁用", "Disabled"));
        }

        void RunModEnableAll(bool enable)
        {
            string p, e;
            if (ExecOk("HELPERCMD MODENABLEALL " + (enable ? "1" : "0") + "|" + (_modMgrKeepSelf ? "1" : "0"), out p, out e))
            {
                Log(enable ? ModL10n.T("[完成] 已启用全部模组（重启生效）", "[Done] Enabled all mods") : ModL10n.T("[完成] 已禁用模组（重启生效）", "[Done] Disabled mods"), true);
                RefreshModList();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void RunModUpdate(string mode)
        {
            string p, e;
            if (ExecOk("HELPERCMD MODUPDATE " + mode, out p, out e))
            {
                Log(ModL10n.T("[完成] 模组更新任务已触发：", "[Done] Mod update triggered: ") + p, true);
                RefreshModList();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }
    }
}
