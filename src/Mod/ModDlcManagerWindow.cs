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
            public string Title = "";
            public bool Dirty { get { return Installed && (Active != Configured); } }
        }

        readonly List<ModDlcRow> _dlcMgrRows = new List<ModDlcRow>();
        bool _dlcMgrDirty;
        bool _dlcMgrInSave;
        string _dlcMgrPrefsPath = "";
        int _dlcMgrSelIdx = -1;
        Vector2 _dlcMgrScroll;
        float _dlcConfirmRestartUntil;

        void RefreshDlcList()
        {
            string p, e;
            if (!ExecOk("HELPERCMD DLCLIST", out p, out e))
            {
                Log(ModL10n.T("[失败] 读取 DLC 列表：", "[Failed] Read DLC list: ") + ModL10n.HumanizeErr(e), true);
                return;
            }
            _dlcMgrRows.Clear();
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
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 8) continue;
                ModDlcRow r = new ModDlcRow
                {
                    Id = c[0].Trim(),
                    SteamAppId = c[1].Trim(),
                    IsCosmetic = c[2].Trim() == "1",
                    Owned = c[3].Trim() == "1",
                    Installed = c[4].Trim() == "1",
                    Active = c[5].Trim() == "1",
                    Configured = c[6].Trim() == "1",
                    Title = c[7].Trim()
                };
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
            ModUiTheme.DrawBadge(ModL10n.F("已安装 {0} / {1}", "Installed {0} / {1}", instCnt, _dlcMgrRows.Count), 0, GUILayout.Width(116f));
            ModUiTheme.DrawBadge(ModL10n.F("已启用 {0} / {1}", "Enabled {0} / {1}", enCnt, instCnt), 1, GUILayout.Width(116f));
            if (_dlcMgrDirty)
                ModUiTheme.DrawBadge(ModL10n.T("修改已保存 · 重启游戏生效", "Saved · Restart to apply"), 2, GUILayout.Width(190f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Toolbar
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新状态", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(76f)))
                RefreshDlcList();
            if (GUILayout.Button(ModL10n.T("全部启用已购", "Enable Owned"), ModUiTheme.ChipOffStyle, GUILayout.Width(96f)))
                ApplyDlcBatch(true);
            if (GUILayout.Button(ModL10n.T("仅本体(全关)", "Base Only"), ModUiTheme.ChipOffStyle, GUILayout.Width(92f)))
                ApplyDlcBatch(false);
            if (!string.IsNullOrEmpty(_dlcMgrPrefsPath) && GUILayout.Button(ModL10n.T("配置目录", "Config Dir"), ModUiTheme.ChipOffStyle, GUILayout.Width(76f)))
            {
                try { OpenFolderSafe(Path.GetDirectoryName(_dlcMgrPrefsPath)); } catch { }
            }
            GUILayout.FlexibleSpace();
            bool confirmActive = Time.unscaledTime < _dlcConfirmRestartUntil;
            string restartLbl = confirmActive
                ? (_dlcMgrInSave ? ModL10n.T("确认重启(先存档!)", "Confirm Restart!") : ModL10n.T("再点一次重启", "Click to Restart"))
                : ModL10n.T("立即重启游戏", "Restart Game");
            if (GUILayout.Button(restartLbl, confirmActive ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle, GUILayout.Width(124f)))
            {
                if (!confirmActive)
                {
                    _dlcConfirmRestartUntil = Time.unscaledTime + 5f;
                }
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

            // Fixed-column table
            const float offEn = 6f, wEn = 36f;
            const float offKind = 46f, wKind = 72f;
            const float offTitle = 124f, wTitle = 206f;
            const float offOwn = 334f, wOwn = 74f;
            const float offStat = 412f, wStat = 148f;
            const float offAct = 564f;

            Rect hdrR = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrR, ModUiTheme.Hex(0x162426));
            GUI.Label(new Rect(hdrR.x + offEn, hdrR.y, wEn, hdrR.height), ModL10n.T("启用", "On"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offKind, hdrR.y, wKind, hdrR.height), ModL10n.T("类型", "Type"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offTitle, hdrR.y, wTitle, hdrR.height), ModL10n.T("DLC 名称", "DLC Name"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offOwn, hdrR.y, wOwn, hdrR.height), ModL10n.T("拥有/安装", "Owned"), ModUiTheme.TableHeadStyle);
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
                    ToggleSingleDlc(r, nextEn);
                GUI.enabled = prevEn;

                Rect clickR = new Rect(rowR.x + offKind, rowR.y, offAct - offKind - 4f, rowR.height);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && clickR.Contains(Event.current.mousePosition))
                {
                    _dlcMgrSelIdx = i;
                    Event.current.Use();
                }

                string kindLbl = r.IsCosmetic ? ModL10n.T("装扮包", "Cosmetic") : ModL10n.T("玩法扩展", "Expansion");
                string ownLbl = r.Installed
                    ? ModL10n.T("已安装", "Installed")
                    : (r.Owned ? ModL10n.T("已购未装", "No Files") : ModL10n.T("未拥有", "Not Owned"));
                string stLbl = !r.Installed
                    ? ModL10n.T("不可用", "N/A")
                    : (r.Dirty
                        ? (r.Configured ? ModL10n.T("将启用(重启生效)", "Enable(restart)") : ModL10n.T("将禁用(重启生效)", "Disable(restart)"))
                        : (r.Configured ? ModL10n.T("已启用", "Enabled") : ModL10n.T("已禁用", "Disabled")));

                GUI.Label(new Rect(rowR.x + offKind, rowR.y, wKind, rowR.height), kindLbl, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offTitle, rowR.y, wTitle, rowR.height), r.Title, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + offOwn, rowR.y, wOwn, rowR.height), ownLbl, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offStat, rowR.y, wStat, rowR.height), stLbl, ModUiTheme.TableCellSubStyle);

                if (r.Installed)
                {
                    string btnLbl = r.Configured ? ModL10n.T("禁用", "Disable") : ModL10n.T("启用", "Enable");
                    if (GUI.Button(new Rect(rowR.x + offAct, rowR.y + 3f, 76f, 22f), btnLbl, ModUiTheme.ChipOffStyle))
                        ToggleSingleDlc(r, !r.Configured);
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.Label(
                ModL10n.T(
                    "提示：DLC 开关写入游戏官方 kplayerprefs.yaml，仅对已购买并安装的 DLC 生效；修改后请重启游戏生效。",
                    "Note: Writes official kplayerprefs.yaml flags for owned/installed DLCs only. Restart game to apply."),
                ModUiTheme.SubLabelStyle);
        }

        void ToggleSingleDlc(ModDlcRow r, bool enable)
        {
            string p, e;
            if (ExecOk("HELPERCMD DLCSET " + r.Id + "|" + (enable ? "1" : "0"), out p, out e))
            {
                Log(ModL10n.F("[DLC] {0} -> {1}（重启游戏生效）", "[DLC] {0} -> {1} (restart to apply)",
                    r.Title, enable ? ModL10n.T("启用", "Enabled") : ModL10n.T("禁用", "Disabled")), false);
                RefreshDlcList();
            }
            else
            {
                Log(ModL10n.T("[失败] 切换 DLC：", "[Failed] Toggle DLC: ") + ModL10n.HumanizeErr(e), true);
            }
        }

        void ApplyDlcBatch(bool enable)
        {
            List<string> pairs = new List<string>();
            for (int i = 0; i < _dlcMgrRows.Count; i++)
            {
                if (_dlcMgrRows[i].Installed)
                    pairs.Add(_dlcMgrRows[i].Id + "=" + (enable ? "1" : "0"));
            }
            if (pairs.Count == 0) return;

            string p, e;
            if (ExecOk("HELPERCMD DLCSET " + string.Join(",", pairs.ToArray()), out p, out e))
            {
                Log(enable
                    ? ModL10n.T("[DLC] 已全部启用已购 DLC（重启游戏生效）", "[DLC] Enabled all owned DLCs (restart to apply)")
                    : ModL10n.T("[DLC] 已关闭全部扩展与装扮包，仅保留本体（重启游戏生效）", "[DLC] Disabled all DLCs, Base Game only (restart to apply)"), false);
                RefreshDlcList();
            }
            else
            {
                Log(ModL10n.T("[失败] 批量切换 DLC：", "[Failed] Batch DLC toggle: ") + ModL10n.HumanizeErr(e), true);
            }
        }
    }
}
