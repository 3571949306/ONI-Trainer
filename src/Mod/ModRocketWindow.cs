using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModRocketRow
        {
            public string Key = "";
            public string Name = "";
            public string Status = "";
            public bool Traveling;
            public int Nodes;
            public float EtaSec;
            public float FuelCur;
            public float FuelMax;
            public float OxCur;
            public float OxMax;
            public bool Selected;
            public bool HasInterior;
        }

        readonly List<ModRocketRow> _rocketRows = new List<ModRocketRow>();
        string _rocketMode = "exp1";
        float _rocketSpeedMult = 1f;
        int _rocketSelIdx = -1;
        Vector2 _rocketScroll;

        void RefreshRocketList()
        {
            string p, e;
            if (!ExecOk("HELPERCMD ROCKETLIST", out p, out e))
            {
                Log(ModL10n.T("[失败] 读取火箭列表：", "[Failed] Read rockets: ") + ModL10n.HumanizeErr(e), true);
                return;
            }
            _rocketRows.Clear();
            string[] lines = (p ?? "").Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] parts = lines[0].Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("mode:", StringComparison.OrdinalIgnoreCase)) _rocketMode = parts[i].Substring(5).Trim();
                    else if (parts[i].StartsWith("speed:", StringComparison.OrdinalIgnoreCase))
                        float.TryParse(parts[i].Substring(6).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _rocketSpeedMult);
                }
            }
            int sel = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 12) continue;
                ModRocketRow r = new ModRocketRow
                {
                    Key = c[0].Trim(),
                    Name = c[1].Trim(),
                    Status = c[2].Trim(),
                    Traveling = c[3].Trim() == "1",
                    Selected = c[10].Trim() == "1",
                    HasInterior = c[11].Trim() == "1"
                };
                int.TryParse(c[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r.Nodes);
                float.TryParse(c[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.EtaSec);
                float.TryParse(c[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.FuelCur);
                float.TryParse(c[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.FuelMax);
                float.TryParse(c[8].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.OxCur);
                float.TryParse(c[9].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.OxMax);
                if (r.Selected && sel < 0) sel = _rocketRows.Count;
                _rocketRows.Add(r);
            }
            if (sel >= 0) _rocketSelIdx = sel;
            else if (_rocketSelIdx >= _rocketRows.Count) _rocketSelIdx = _rocketRows.Count - 1;
        }

        void DrawRocketWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("火箭与太空辅助", "Rocket & Space Assist"),
                ModL10n.F("共 {0} 艘火箭", "{0} rocket(s)", _rocketRows.Count),
                false, ref _rocketShaded, out closed);
            if (closed) { _showRocket = false; return; }
            if (_rocketShaded) return;

            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(_rocketMode == "exp1"
                ? ModL10n.T("眼冒金星！集群火箭", "Spaced Out! Cluster Rockets")
                : ModL10n.T("本体太空任务", "Base Space Missions"), 1, GUILayout.Width(176f));
            GUILayout.Label(ModL10n.T("航速:", "Speed:"), ModUiTheme.SubLabelStyle, GUILayout.Width(42f));
            float[] mults = new float[] { 1f, 2f, 3f, 5f, 10f };
            for (int i = 0; i < mults.Length; i++)
            {
                float m = mults[i];
                if (ModUiTheme.ToggleButton(m.ToString("0", CultureInfo.InvariantCulture) + "×", Math.Abs(_rocketSpeedMult - m) < 0.1f, GUILayout.Width(44f)))
                {
                    string p, e;
                    if (ExecOk("HELPERCMD ROCKETSPEED " + m.ToString("0.#", CultureInfo.InvariantCulture), out p, out e))
                        _rocketSpeedMult = m;
                }
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("刷新", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(64f)))
                RefreshRocketList();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            const float offName = 6f, wName = 190f;
            const float offSt = 200f, wSt = 96f;
            const float offFuel = 300f, wFuel = 92f;
            const float offOx = 396f, wOx = 92f;
            const float offEta = 492f;

            Rect hdrR = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawSolidRect(hdrR, ModUiTheme.Hex(0x162426));
            GUI.Label(new Rect(hdrR.x + offName, hdrR.y, wName, hdrR.height), ModL10n.T("火箭名称", "Name"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offSt, hdrR.y, wSt, hdrR.height), ModL10n.T("状态", "Status"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offFuel, hdrR.y, wFuel, hdrR.height), ModL10n.T("燃料", "Fuel"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offOx, hdrR.y, wOx, hdrR.height), ModL10n.T("氧化剂", "Oxidizer"), ModUiTheme.TableHeadStyle);
            GUI.Label(new Rect(hdrR.x + offEta, hdrR.y, Math.Max(70f, hdrR.width - offEta - 4f), hdrR.height), ModL10n.T("航程 / ETA", "ETA"), ModUiTheme.TableHeadStyle);

            _rocketScroll = GUILayout.BeginScrollView(_rocketScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _rocketRows.Count; i++)
            {
                ModRocketRow r = _rocketRows[i];
                bool isSel = (_rocketSelIdx == i);
                Rect rowR = GUILayoutUtility.GetRect(0f, 26f, GUILayout.ExpandWidth(true));
                if (isSel) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.AccBg);
                else if ((i & 1) == 1) ModUiTheme.DrawSolidRect(rowR, ModUiTheme.Hex(0x161A22));
                if (isSel) ModUiTheme.DrawSolidRect(new Rect(rowR.x, rowR.y, 3f, rowR.height), ModUiTheme.Acc);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && rowR.Contains(Event.current.mousePosition))
                { _rocketSelIdx = i; Event.current.Use(); }

                string fuel = r.FuelMax > 0.1f ? string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}", r.FuelCur, r.FuelMax) : "—";
                string ox = r.OxMax > 0.1f ? string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}", r.OxCur, r.OxMax) : "—";
                string eta = r.Traveling ? ModL10n.F("{0}格 · {1:0}s", "{0}h · {1:0}s", r.Nodes, r.EtaSec) : ModL10n.T("停靠", "Docked");
                GUI.Label(new Rect(rowR.x + offName, rowR.y, wName, rowR.height), (r.Selected ? "★ " : "") + r.Name, isSel ? ModUiTheme.TableCellBoldStyle : ModUiTheme.TableCellStyle);
                GUI.Label(new Rect(rowR.x + offSt, rowR.y, wSt, rowR.height), r.Status, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offFuel, rowR.y, wFuel, rowR.height), fuel, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offOx, rowR.y, wOx, rowR.height), ox, ModUiTheme.TableCellSubStyle);
                GUI.Label(new Rect(rowR.x + offEta, rowR.y, Math.Max(70f, rowR.width - offEta - 4f), rowR.height), eta, ModUiTheme.TableCellSubStyle);
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            string selKey = (_rocketSelIdx >= 0 && _rocketSelIdx < _rocketRows.Count) ? _rocketRows[_rocketSelIdx].Key : "selected";
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("补满选中 (燃料/氧化/舱氧)", "Fill Selected"), ModUiTheme.AccButtonStyle))
                RunRocketCmd("ROCKETFILL " + selKey, ModL10n.T("火箭补满", "Fill Rocket"));
            if (GUILayout.Button(ModL10n.T("选中一键直达", "Arrive Selected"), ModUiTheme.ButtonStyle))
                RunRocketCmd("ROCKETARRIVE " + selKey, ModL10n.T("一键直达", "Arrive"));
            if (GUILayout.Button(ModL10n.T("补满全部", "Fill All"), ModUiTheme.ChipOffStyle, GUILayout.Width(86f)))
                RunRocketCmd("ROCKETFILL all", ModL10n.T("全部补满", "Fill All"));
            if (GUILayout.Button(ModL10n.T("全部直达", "Arrive All"), ModUiTheme.ChipOffStyle, GUILayout.Width(86f)))
                RunRocketCmd("ROCKETARRIVE all", ModL10n.T("全部直达", "Arrive All"));
            GUILayout.EndHorizontal();
        }

        void RunRocketCmd(string cmd, string label)
        {
            string p, e;
            if (ExecOk("HELPERCMD " + cmd, out p, out e))
            {
                Log(ModL10n.F("[火箭] {0} 完成：{1}", "[Rocket] {0} done: {1}", label, p), false);
                RefreshRocketList();
            }
            else
            {
                Log(ModL10n.T("[失败] ", "[Failed] ") + label + "：" + ModL10n.HumanizeErr(e), true);
            }
        }
    }
}
