using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModTechRow
        {
            public string Id = "";
            public string Reqs = "";
        }

        sealed class ModLogisticsBldRow
        {
            public string PrefabId = "";
            public string DisplayName = "";
            public int Count;
            public bool HasMd;
            public bool HasStorage;
            public int ArmCovered;
        }

        sealed class ModPodSlotRow
        {
            public bool IsPackage;
            public int Index;
            public string Title = "";
            public string Model = "";
            public string Detail = "";
            public bool IsStaged;
        }

        int _workshopSubTab; // 0=悬浮视窗 1=研究计划 2=物流&补给 3=打印舱方案&候选重抽
        ModTechGraphData _techGraph;
        float _ttZoom = 0.78f;
        Vector2 _ttPan = new Vector2(18f, 18f);
        bool _ttDragging;
        bool _ttDragMoved;
        Vector2 _ttDownPos, _ttLastPos;
        string _ttDlcFilter = "auto"; // "auto" | "exp1" | "base"
        string _ttNewPlanName = "新研发计划";
        Vector2 _ttPillScroll;
        Vector2 _workshopScroll, _logiBldScroll, _podScroll, _profileScroll;

        readonly List<ModLogisticsBldRow> _logisticsBuildings = new List<ModLogisticsBldRow>();
        string _logiFilter = "";
        string _noManualStatText = "";
        string _effSupplyStatText = "";
        string _effRefillStr = "30", _effLowStr = "15", _effHystStr = "10", _effBoostStr = "15";

        bool _podAvailable;
        float _podTime;
        bool _podOpen;
        readonly List<ModPodSlotRow> _podSlots = new List<ModPodSlotRow>();
        int _selProfileIdx;
        string _newProfName = "定制精英";
        string _newProfModel = "standard";
        string _newProfAttrAll = "12";
        string _newProfTraits = "QuickLearner,EarlyBird";
        string _rerollModel = "auto";
        string _rerollApt = "-";

        void DrawTabWorkshop()
        {
            GUILayout.BeginHorizontal();
            string[] subs = new string[]
            {
                ModL10n.T("悬浮视窗", "Live Overlays"),
                ModL10n.T("研究计划 · 科技树", "Research Planner"),
                ModL10n.T("禁止手搬 · 高效补给", "No Manual · Efficient Supply"),
                ModL10n.T("打印舱方案 · 候选重抽", "Printing Pod Presets & Reroll")
            };
            for (int i = 0; i < subs.Length; i++)
            {
                if (GUILayout.Button(subs[i], _workshopSubTab == i ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
                    _workshopSubTab = i;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            if (_workshopSubTab == 0) DrawWorkshopOverview();
            else if (_workshopSubTab == 1) DrawWorkshopResearchQueue();
            else if (_workshopSubTab == 2) DrawWorkshopLogistics();
            else DrawWorkshopPodAndProfiles();
        }

        void DrawWorkshopOverview()
        {
            _workshopScroll = GUILayout.BeginScrollView(_workshopScroll);

            ModUiTheme.BeginCard(ModL10n.T("游戏内实时悬浮视窗（可独立开启与自由拖动）", "Live In-Game Overlays (Toggle & Drag Freely)"));
            GUI.enabled = _inSave;
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("增强信息卡", "Hover Info Card"), ModStorage.ShowInfoCard)) { ModStorage.ShowInfoCard = !ModStorage.ShowInfoCard; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("喷泉周期提示", "Geyser Timer"), ModStorage.ShowGeyserTracker)) { ModStorage.ShowGeyserTracker = !ModStorage.ShowGeyserTracker; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("气体分布视图", "Gas Map"), ModStorage.ShowGasOverlay)) { ModStorage.ShowGasOverlay = !ModStorage.ShowGasOverlay; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("实时元素地图", "Element Map"), ModStorage.ShowMapOverlay)) { ModStorage.ShowMapOverlay = !ModStorage.ShowMapOverlay; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("自动化信号视图", "Automation Map"), ModStorage.ShowAutoOverlay)) { ModStorage.ShowAutoOverlay = !ModStorage.ShowAutoOverlay; ModStorage.Save(); }
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("提示：开启后可在游戏画面中随时拖拽位置、滚轮缩放与导出 PNG 图片。",
                "Tip: Once opened, drag anywhere, zoom with mouse wheel, double-click to jump camera, or export PNGs."), ModUiTheme.SubLabelStyle);
            GUI.enabled = true;
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        void DrawWorkshopResearchQueue()
        {
            ModResearchPlan active = ModStorage.GetActiveResearchPlan();
            ModUiTheme.BeginCard(ModL10n.T("研究计划与新存档自动启用", "Research Plans & Auto-Start on New Save"));
            GUILayout.BeginHorizontal();
            bool autoOn = ModUiTheme.ToggleButton(
                ModStorage.ResearchQueueAutoEnabled ? ModL10n.T("新档自动启用：开", "Auto-Start: ON") : ModL10n.T("新档自动启用：关", "Auto-Start: OFF"),
                ModStorage.ResearchQueueAutoEnabled, GUILayout.Width(136f));
            if (autoOn)
            {
                ModStorage.ResearchQueueAutoEnabled = !ModStorage.ResearchQueueAutoEnabled;
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("打开互动科技树…", "Open Interactive Tech Tree..."), ModUiTheme.AccButtonStyle))
            {
                _showTechTree = true;
                if (_inSave && _techGraph == null) RefreshTechGraph();
            }
            if (GUILayout.Button(ModL10n.T("立即应用到存档", "Apply Now"), ModUiTheme.ButtonStyle, GUILayout.Width(120f)))
            {
                if (_inSave && active != null && active.TechIds.Count > 0)
                {
                    string p, e;
                    string csv = string.Join(",", active.TechIds.ToArray());
                    if (ExecOk("HELPERCMD RESEARCHPLAN_STEP " + csv + " 1", out p, out e))
                        Log(ModL10n.T("[研究计划] 已应用方案：", "[Research Plan] Applied: ") + active.Name + " (" + p + ")", true);
                    else
                        Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < ModStorage.ResearchPlans.Count; i++)
            {
                ModResearchPlan rp = ModStorage.ResearchPlans[i];
                bool isSel = active != null && string.Equals(rp.Name, active.Name, StringComparison.OrdinalIgnoreCase);
                if (ModUiTheme.ToggleButton((isSel ? "★ " : "") + rp.Name, isSel))
                {
                    ModStorage.ActiveResearchPlanName = rp.Name;
                    ModStorage.Save();
                    active = rp;
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _ttNewPlanName = ModUiTheme.LabeledInput(ModL10n.T("新建方案", "New Plan"), _ttNewPlanName, 58f, 150f);
            if (GUILayout.Button(ModL10n.T("创建", "Create"), ModUiTheme.ChipOnStyle, GUILayout.Width(54f)))
            {
                string nm = (_ttNewPlanName ?? "").Trim();
                if (nm.Length > 0)
                {
                    ModResearchPlan np = new ModResearchPlan { Name = nm, DlcScope = "exp1" };
                    ModStorage.ResearchPlans.Add(np);
                    ModStorage.ActiveResearchPlanName = np.Name;
                    ModStorage.Save();
                    active = np;
                }
            }
            if (GUILayout.Button(ModL10n.T("清空当前", "Clear Plan"), ModUiTheme.ButtonStyle, GUILayout.Width(74f)) && active != null)
            {
                active.TechIds.Clear();
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("删除方案", "Delete"), ModUiTheme.DangerButtonStyle, GUILayout.Width(74f)) && active != null && ModStorage.ResearchPlans.Count > 1)
            {
                ModStorage.ResearchPlans.Remove(active);
                ModStorage.ActiveResearchPlanName = ModStorage.ResearchPlans[0].Name;
                ModStorage.Save();
                active = ModStorage.GetActiveResearchPlan();
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("当前计划顺序 ({0} 项)", "Planned Order ({0})", active != null ? active.TechIds.Count : 0));
            if (active == null || active.TechIds.Count == 0)
            {
                GUILayout.Label(ModL10n.T("点击上方「打开互动科技树…」在可视化节点图上规划研究顺序。",
                    "Click 'Open Interactive Tech Tree...' above to design your plan on the visual node graph."), ModUiTheme.SubLabelStyle);
            }
            else
            {
                _ttPillScroll = GUILayout.BeginScrollView(_ttPillScroll, GUILayout.Height(180f));
                for (int i = 0; i < active.TechIds.Count; i++)
                {
                    string tid = active.TechIds[i];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((i + 1) + ". " + ModTechCatalog.TechName(tid, tid), ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("↑", ModUiTheme.ChipOffStyle, GUILayout.Width(28f)) && i > 0)
                    {
                        string tmp = active.TechIds[i - 1]; active.TechIds[i - 1] = tid; active.TechIds[i] = tmp; ModStorage.Save();
                    }
                    if (GUILayout.Button("↓", ModUiTheme.ChipOffStyle, GUILayout.Width(28f)) && i + 1 < active.TechIds.Count)
                    {
                        string tmp = active.TechIds[i + 1]; active.TechIds[i + 1] = tid; active.TechIds[i] = tmp; ModStorage.Save();
                    }
                    if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                    {
                        active.TechIds.RemoveAt(i); ModStorage.Save(); break;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            ModUiTheme.EndCard();
        }

        void DrawTechTreeWindow(int id)
        {
            ModResearchPlan active = ModStorage.GetActiveResearchPlan();
            if (_inSave && _techGraph == null) RefreshTechGraph();

            // Compact top bar (no left search sidebar)
            GUILayout.BeginHorizontal();
            for (int i = 0; i < ModStorage.ResearchPlans.Count; i++)
            {
                ModResearchPlan rp = ModStorage.ResearchPlans[i];
                bool isSel = active != null && string.Equals(rp.Name, active.Name, StringComparison.OrdinalIgnoreCase);
                if (ModUiTheme.ToggleButton((isSel ? "★ " : "") + rp.Name, isSel))
                {
                    ModStorage.ActiveResearchPlanName = rp.Name;
                    ModStorage.Save();
                    active = rp;
                }
            }
            GUILayout.FlexibleSpace();
            if (ModUiTheme.ToggleButton(ModL10n.T("自动", "Auto"), _ttDlcFilter == "auto", GUILayout.Width(50f))) _ttDlcFilter = "auto";
            if (ModUiTheme.ToggleButton(ModL10n.T("眼冒", "SO"), _ttDlcFilter == "exp1", GUILayout.Width(44f))) _ttDlcFilter = "exp1";
            if (ModUiTheme.ToggleButton(ModL10n.T("本体", "Base"), _ttDlcFilter == "base", GUILayout.Width(48f))) _ttDlcFilter = "base";
            if (GUILayout.Button(ModL10n.T("刷新", "Sync"), ModUiTheme.ButtonStyle, GUILayout.Width(52f)) && _inSave) RefreshTechGraph();
            if (GUILayout.Button("−", ModUiTheme.ChipOffStyle, GUILayout.Width(26f))) _ttZoom = Math.Max(0.38f, _ttZoom / 1.18f);
            if (GUILayout.Button("+", ModUiTheme.ChipOffStyle, GUILayout.Width(26f))) _ttZoom = Math.Min(1.6f, _ttZoom * 1.18f);
            if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f))) _showTechTree = false;
            GUILayout.EndHorizontal();

            Rect canvas = GUILayoutUtility.GetRect(900f, 470f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            ModUiTheme.DrawSolidRect(canvas, ModUiTheme.Hex(0x161A22));

            if (_techGraph == null || _techGraph.Nodes.Count == 0)
            {
                GUI.Label(new Rect(canvas.x + 24f, canvas.y + 24f, canvas.width - 48f, 40f),
                    ModL10n.T("请先进入存档并点击右上「刷新」加载实时科技树。", "Enter a colony save and click Sync to load the live tech tree."),
                    ModUiTheme.SubLabelStyle);
            }
            else
            {
                bool flipY = false;
                ModTechNodeRow food, power;
                if (_techGraph.ById.TryGetValue("FarmingTech", out food) && _techGraph.ById.TryGetValue("PowerRegulation", out power))
                    flipY = (food.Y > power.Y);

                float minX = float.MaxValue, minY = float.MaxValue;
                for (int i = 0; i < _techGraph.Nodes.Count; i++)
                {
                    float ny = flipY ? -_techGraph.Nodes[i].Y : _techGraph.Nodes[i].Y;
                    if (_techGraph.Nodes[i].X < minX) minX = _techGraph.Nodes[i].X;
                    if (ny < minY) minY = ny;
                }

                Dictionary<string, int> orderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (active != null)
                {
                    for (int i = 0; i < active.TechIds.Count; i++)
                        orderMap[active.TechIds[i]] = i + 1;
                }

                GUI.BeginGroup(canvas);
                Rect localCanvas = new Rect(0f, 0f, canvas.width, canvas.height);
                Event ev = Event.current;
                Vector2 mPos = ev.mousePosition;

                // Pan / Zoom handling
                if (localCanvas.Contains(mPos) && ev.type == EventType.ScrollWheel)
                {
                    float f = ev.delta.y < 0f ? 1.15f : (1f / 1.15f);
                    float nextZ = Math.Max(0.36f, Math.Min(1.65f, _ttZoom * f));
                    Vector2 w = (mPos - _ttPan) / _ttZoom;
                    _ttZoom = nextZ;
                    _ttPan = mPos - w * _ttZoom;
                    ev.Use();
                }
                else if (localCanvas.Contains(mPos) && ev.type == EventType.MouseDown && ev.button == 0)
                {
                    _ttDragging = true; _ttDragMoved = false; _ttDownPos = mPos; _ttLastPos = mPos;
                }
                else if (_ttDragging && ev.type == EventType.MouseDrag)
                {
                    if ((mPos - _ttDownPos).magnitude > 5f) _ttDragMoved = true;
                    _ttPan += (mPos - _ttLastPos);
                    _ttLastPos = mPos;
                    ev.Use();
                }

                string hoverId = "";
                ModTechNodeRow hoverRow = null;

                // Connector lines
                for (int i = 0; i < _techGraph.Nodes.Count; i++)
                {
                    ModTechNodeRow dst = _techGraph.Nodes[i];
                    float dy = flipY ? -dst.Y : dst.Y;
                    Rect dr = new Rect((dst.X - minX + 20f) * _ttZoom + _ttPan.x, (dy - minY + 20f) * _ttZoom + _ttPan.y,
                        Math.Max(120f, dst.W) * _ttZoom, Math.Max(60f, dst.H) * _ttZoom);
                    bool dIn = orderMap.ContainsKey(dst.Id);
                    for (int k = 0; k < dst.RequiredIds.Count; k++)
                    {
                        ModTechNodeRow src;
                        if (!_techGraph.ById.TryGetValue(dst.RequiredIds[k], out src)) continue;
                        float sy = flipY ? -src.Y : src.Y;
                        Rect sr = new Rect((src.X - minX + 20f) * _ttZoom + _ttPan.x, (sy - minY + 20f) * _ttZoom + _ttPan.y,
                            Math.Max(120f, src.W) * _ttZoom, Math.Max(60f, src.H) * _ttZoom);
                        Color lc = (dIn && orderMap.ContainsKey(src.Id)) ? ModUiTheme.Acc : new Color(0.35f, 0.40f, 0.49f, 0.9f);
                        float x1 = sr.xMax, y1 = sr.y + sr.height * 0.5f;
                        float x2 = dr.x, y2 = dr.y + dr.height * 0.5f;
                        float mx = x1 + (x2 - x1) * 0.5f;
                        ModUiTheme.DrawSolidRect(new Rect(Math.Min(x1, mx), y1 - 1f, Math.Abs(mx - x1), 2f), lc);
                        ModUiTheme.DrawSolidRect(new Rect(mx - 1f, Math.Min(y1, y2), 2f, Math.Abs(y2 - y1) + 2f), lc);
                        ModUiTheme.DrawSolidRect(new Rect(Math.Min(mx, x2), y2 - 1f, Math.Abs(x2 - mx), 2f), lc);
                    }
                }

                // Node cards
                for (int i = 0; i < _techGraph.Nodes.Count; i++)
                {
                    ModTechNodeRow n = _techGraph.Nodes[i];
                    float ny = flipY ? -n.Y : n.Y;
                    Rect nr = new Rect((n.X - minX + 20f) * _ttZoom + _ttPan.x, (ny - minY + 20f) * _ttZoom + _ttPan.y,
                        Math.Max(120f, n.W) * _ttZoom, Math.Max(60f, n.H) * _ttZoom);
                    if (nr.xMax < 0 || nr.x > localCanvas.width || nr.yMax < 0 || nr.y > localCanvas.height) continue;

                    int ord;
                    bool inPlan = orderMap.TryGetValue(n.Id, out ord);
                    bool hov = nr.Contains(mPos);
                    if (hov) { hoverId = n.Id; hoverRow = n; }

                    Color head = n.Active ? ModUiTheme.Hex(0x8C6A1F) : (inPlan ? ModUiTheme.Hex(0x1B6B54) : (n.Complete ? ModUiTheme.Hex(0x274A3C) : ModUiTheme.Hex(0x6D3B5A)));
                    Color bdr = n.Active ? ModUiTheme.Warn : ((hov || inPlan) ? ModUiTheme.Acc : ModUiTheme.Border);
                    ModUiTheme.DrawSolidRect(new Rect(nr.x - 1f, nr.y - 1f, nr.width + 2f, nr.height + 2f), bdr);
                    ModUiTheme.DrawSolidRect(nr, ModUiTheme.Hex(0x282D3A));
                    ModUiTheme.DrawSolidRect(new Rect(nr.x, nr.y, nr.width, Math.Min(20f, nr.height * 0.34f)), head);
                    string title = n.DisplayName();
                    if (inPlan) title = "#" + ord + " " + title;
                    else if (n.Complete) title = "✓ " + title;
                    GUI.Label(new Rect(nr.x + 4f, nr.y + 1f, nr.width - 8f, 18f), title, ModUiTheme.BoldLabelStyle);
                    if (nr.height >= 46f && n.UnlockedItems.Count > 0)
                        GUI.Label(new Rect(nr.x + 4f, nr.y + 22f, nr.width - 8f, nr.height - 26f),
                            string.Join(" · ", n.UnlockedItems.ToArray()), ModUiTheme.SubLabelStyle);
                }

                // Left-click toggle
                if (_ttDragging && ev.type == EventType.MouseUp && ev.button == 0)
                {
                    bool moved = _ttDragMoved;
                    _ttDragging = false;
                    if (!moved && active != null && !string.IsNullOrEmpty(hoverId))
                    {
                        if (active.TechIds.Contains(hoverId)) active.TechIds.Remove(hoverId);
                        else AddModTechWithPrereqs(active.TechIds, hoverId);
                        ModStorage.Save();
                        ev.Use();
                    }
                }

                // Hover tooltip
                if (hoverRow != null)
                {
                    float tw = 270f, th = 64f;
                    float tx = Math.Min(localCanvas.width - tw - 8f, Math.Max(8f, mPos.x + 14f));
                    float ty = Math.Min(localCanvas.height - th - 8f, Math.Max(8f, mPos.y + 16f));
                    Rect tr = new Rect(tx, ty, tw, th);
                    ModUiTheme.DrawSolidRect(new Rect(tr.x - 1f, tr.y - 1f, tr.width + 2f, tr.height + 2f), ModUiTheme.Acc);
                    ModUiTheme.DrawSolidRect(tr, new Color(0.07f, 0.09f, 0.13f, 0.96f));
                    GUI.Label(new Rect(tx + 8f, ty + 4f, tw - 16f, 18f), hoverRow.DisplayName() + " (" + hoverRow.Id + ")", ModUiTheme.BoldLabelStyle);
                    GUI.Label(new Rect(tx + 8f, ty + 24f, tw - 16f, 34f),
                        ModL10n.T("左键加入/移除 · 拖动平移 · 滚轮缩放", "Click to toggle · Drag pan · Wheel zoom"),
                        ModUiTheme.SubLabelStyle);
                }
                GUI.EndGroup();
            }

            // Bottom ordered plan pill strip
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.F("当前计划 ({0})：", "Plan ({0}): ", active != null ? active.TechIds.Count : 0), ModUiTheme.SubLabelStyle, GUILayout.Width(86f));
            if (active != null && active.TechIds.Count > 0)
            {
                int show = Math.Min(active.TechIds.Count, 8);
                for (int i = 0; i < show; i++)
                {
                    string tid = active.TechIds[i];
                    if (GUILayout.Button((i + 1) + "." + ModTechCatalog.TechName(tid, tid) + " ×", ModUiTheme.ChipOffStyle))
                    {
                        active.TechIds.RemoveAt(i); ModStorage.Save(); break;
                    }
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 26f));
        }

        void AddModTechWithPrereqs(List<string> list, string techId)
        {
            if (list.Contains(techId)) return;
            if (_techGraph != null)
            {
                ModTechNodeRow n;
                if (_techGraph.ById.TryGetValue(techId, out n))
                {
                    for (int i = 0; i < n.RequiredIds.Count; i++)
                    {
                        ModTechNodeRow rn;
                        if (_techGraph.ById.TryGetValue(n.RequiredIds[i], out rn) && rn.Complete) continue;
                        AddModTechWithPrereqs(list, n.RequiredIds[i]);
                    }
                }
            }
            if (!list.Contains(techId)) list.Add(techId);
        }

        void RefreshTechGraph()
        {
            string p, e;
            if (ExecOk("HELPERCMD TECHGRAPH", out p, out e) && !string.IsNullOrEmpty(p))
            {
                _techGraph = ModTechGraphData.Parse(p);
                _ttPan = new Vector2(18f, 18f);
                _ttZoom = 0.72f;
            }
        }

        void DrawWorkshopLogistics()
        {
            GUI.enabled = _inSave;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("扫描建筑列表 ({0})", "Scan Buildings ({0})", _logisticsBuildings.Count), ModUiTheme.AccButtonStyle)) RefreshLogisticsBuildings();
            if (GUILayout.Button(ModL10n.T("应用并刷新状态", "Apply Rules"), ModUiTheme.ButtonStyle)) SyncLogisticsToGame(true);
            GUILayout.FlexibleSpace();
            _logiFilter = ModUiTheme.LabeledInput(ModL10n.T("筛选建筑", "Filter"), _logiFilter, 56f, 140f);
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            ModUiTheme.BeginCard(ModL10n.T("禁止手动搬运（仅自动清扫器供料）", "No Manual Delivery (Auto-Sweeper Only)"));
            GUILayout.BeginHorizontal();
            bool nmOn = GUILayout.Toggle(ModStorage.NoManualEnabled, ModL10n.T("启用禁止手动", "Enable"));
            bool nmArm = GUILayout.Toggle(ModStorage.NoManualSweeperOnly, ModL10n.T("仅限清扫器覆盖范围", "Sweeper Range Only"));
            bool nmUrg = GUILayout.Toggle(ModStorage.NoManualProtectUrgent, ModL10n.T("保留建造/维修/食物", "Allow Urgent/Food"));
            bool nmCan = GUILayout.Toggle(ModStorage.NoManualCancelActive, ModL10n.T("打断正在搬运的复制人", "Cancel Active"));
            bool nmAll = GUILayout.Toggle(ModStorage.NoManualBlockAll, ModL10n.T("全部拦截(白名单除外)", "Block All (Except Allowlist)"));
            if (nmOn != ModStorage.NoManualEnabled || nmArm != ModStorage.NoManualSweeperOnly ||
                nmUrg != ModStorage.NoManualProtectUrgent || nmCan != ModStorage.NoManualCancelActive || nmAll != ModStorage.NoManualBlockAll)
            {
                ModStorage.NoManualEnabled = nmOn;
                ModStorage.NoManualSweeperOnly = nmArm;
                ModStorage.NoManualProtectUrgent = nmUrg;
                ModStorage.NoManualCancelActive = nmCan;
                ModStorage.NoManualBlockAll = nmAll;
                ModStorage.Save();
                SyncLogisticsToGame(false);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("高效补给设置", "Efficient Supply Settings"));
            GUILayout.BeginHorizontal();
            bool efOn = GUILayout.Toggle(ModStorage.EffSupplyEnabled, ModL10n.T("启用高效补给", "Enable"), GUILayout.Width(100f));
            _effRefillStr = ModUiTheme.LabeledInput(ModL10n.T("补货%", "Refill%"), _effRefillStr, 46f, 34f);
            _effLowStr = ModUiTheme.LabeledInput(ModL10n.T("低库存%", "Low%"), _effLowStr, 48f, 34f);
            _effHystStr = ModUiTheme.LabeledInput(ModL10n.T("滞回%", "Hyst%"), _effHystStr, 42f, 34f);
            _effBoostStr = ModUiTheme.LabeledInput(ModL10n.T("提权+", "Boost+"), _effBoostStr, 46f, 34f);
            bool efMerge = GUILayout.Toggle(ModStorage.EffMergeDup, ModL10n.T("合并重复搬运", "Merge Tasks"));
            if (efOn != ModStorage.EffSupplyEnabled || efMerge != ModStorage.EffMergeDup)
            {
                ModStorage.EffSupplyEnabled = efOn;
                ModStorage.EffMergeDup = efMerge;
                ModStorage.Save();
                SyncLogisticsToGame(false);
            }
            if (GUILayout.Button(ModL10n.T("保存数值", "Apply"), ModUiTheme.ChipOnStyle, GUILayout.Width(68f)))
            {
                int iv;
                if (int.TryParse(_effRefillStr, out iv)) ModStorage.EffRefillPct = Math.Max(5, Math.Min(80, iv));
                if (int.TryParse(_effLowStr, out iv)) ModStorage.EffLowPct = Math.Max(5, Math.Min(50, iv));
                if (int.TryParse(_effHystStr, out iv)) ModStorage.EffHystPct = Math.Max(5, Math.Min(30, iv));
                if (int.TryParse(_effBoostStr, out iv)) ModStorage.EffPriorityBoost = Math.Max(5, Math.Min(50, iv));
                ModStorage.Save();
                SyncLogisticsToGame(true);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            if (_inSave && _logisticsBuildings.Count == 0) RefreshLogisticsBuildings();
            _logiBldScroll = GUILayout.BeginScrollView(_logiBldScroll, GUILayout.Height(210f));
            string kw = (_logiFilter ?? "").Trim();
            for (int i = 0; i < _logisticsBuildings.Count; i++)
            {
                ModLogisticsBldRow b = _logisticsBuildings[i];
                if (kw.Length > 0 && b.DisplayName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    b.PrefabId.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool blk = ModStorage.NoManualBlocked.Contains(b.PrefabId);
                bool wht = ModStorage.NoManualWhitelist.Contains(b.PrefabId);
                bool exc = ModStorage.EffExcluded.Contains(b.PrefabId);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.F("{0} ({1} · {2}台/臂覆{3})", "{0} ({1} · {2} total/{3} swept)", b.DisplayName, b.PrefabId, b.Count, b.ArmCovered),
                    ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (ModUiTheme.ToggleButton(ModL10n.T("禁手搬", "Block"), blk, GUILayout.Width(60f)))
                {
                    if (blk) ModStorage.NoManualBlocked.Remove(b.PrefabId);
                    else { ModStorage.NoManualBlocked.Add(b.PrefabId); ModStorage.NoManualWhitelist.Remove(b.PrefabId); }
                    ModStorage.Save(); SyncLogisticsToGame(false);
                }
                if (ModUiTheme.ToggleButton(ModL10n.T("白名单", "Allow"), wht, GUILayout.Width(60f)))
                {
                    if (wht) ModStorage.NoManualWhitelist.Remove(b.PrefabId);
                    else { ModStorage.NoManualWhitelist.Add(b.PrefabId); ModStorage.NoManualBlocked.Remove(b.PrefabId); }
                    ModStorage.Save(); SyncLogisticsToGame(false);
                }
                if (ModUiTheme.ToggleButton(ModL10n.T("排除高效", "Exclude"), exc, GUILayout.Width(72f)))
                {
                    if (exc) ModStorage.EffExcluded.Remove(b.PrefabId);
                    else ModStorage.EffExcluded.Add(b.PrefabId);
                    ModStorage.Save(); SyncLogisticsToGame(false);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled = true;
        }

        void DrawWorkshopPodAndProfiles()
        {
            GUI.enabled = _inSave;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("读取打印舱状态", "Refresh Pod State"), ModUiTheme.AccButtonStyle)) RefreshImmigrantState();
            if (GUILayout.Button(ModL10n.T("激活打印舱", "Ready Printing Pod"), ModUiTheme.ButtonStyle))
            {
                string p, e;
                if (ExecOk("HELPERCMD PRINTPOD", out p, out e)) { Log(ModL10n.T("[完成] 打印舱已激活", "[Done] Printing Pod ready"), true); RefreshImmigrantState(); }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.Label(ModL10n.F("状态：{0} · 选人界面：{1}", "Pod: {0} · Window: {1}",
                _podAvailable ? ModL10n.T("可打印", "Ready") : (_podTime.ToString("0.#", CultureInfo.InvariantCulture) + "s"),
                _podOpen ? ModL10n.T("已打开", "Open") : ModL10n.T("未打开", "Closed")), ModUiTheme.SubLabelStyle);
            GUILayout.EndHorizontal();

            ModUiTheme.BeginCard(ModL10n.T("打印舱当前候选（打开选人界面后可实时重抽或套用方案）", "Current Printing Pod Slots (Open Pod UI in-game to reroll or apply)"));
            GUILayout.BeginHorizontal();
            _rerollModel = ModUiTheme.LabeledInput(ModL10n.T("类型(auto/standard/bionic)", "Type (auto/standard/bionic)"), _rerollModel, 175f, 70f);
            _rerollApt = ModUiTheme.LabeledInput(ModL10n.T("保底兴趣(-随机)", "Guarantee Interest (-=Any)"), _rerollApt, 145f, 80f);
            GUILayout.EndHorizontal();
            _podScroll = GUILayout.BeginScrollView(_podScroll, GUILayout.Height(150f));
            for (int i = 0; i < _podSlots.Count; i++)
            {
                ModPodSlotRow s = _podSlots[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.F("槽位{0}", "Slot {0}", s.Index + 1) +
                    (s.IsPackage ? ModL10n.T(" [补给] ", " [Care Pkg] ") : ModL10n.T(" [人员] ", " [Dupe] ")) + s.Title + " · " + s.Detail,
                    ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                if (s.IsPackage)
                {
                    if (GUILayout.Button(ModL10n.T("重抽补给", "Reroll Pkg"), ModUiTheme.ChipOffStyle, GUILayout.Width(80f)))
                    {
                        string p, e;
                        if (ExecOk("HELPERCMD IMMIGRANT_RESHUFFLE_PKG " + s.Index, out p, out e)) RefreshImmigrantState();
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                }
                else
                {
                    if (GUILayout.Button(ModL10n.T("重抽候选", "Reroll"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
                    {
                        string p, e;
                        if (ExecOk("HELPERCMD IMMIGRANT_REROLL_PREVIEW " + s.Index + " " + _rerollModel + " " + _rerollApt, out p, out e))
                            RefreshImmigrantState();
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    if (s.IsStaged && GUILayout.Button(ModL10n.T("确认生效", "Commit"), ModUiTheme.AccButtonStyle, GUILayout.Width(68f)))
                    {
                        string p, e;
                        if (ExecOk("HELPERCMD IMMIGRANT_COMMIT " + s.Index, out p, out e)) RefreshImmigrantState();
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    if (ModStorage.Profiles.Count > 0 && _selProfileIdx < ModStorage.Profiles.Count &&
                        GUILayout.Button(ModL10n.T("套用选中方案", "Apply Preset"), ModUiTheme.ChipOnStyle, GUILayout.Width(96f)))
                    {
                        ModDupeProfile prof = ModStorage.Profiles[_selProfileIdx];
                        string b64 = prof.EncodePayloadBase64();
                        string p, e;
                        if (ExecOk("HELPERCMD IMMIGRANT_APPLY_PROFILE " + s.Index + " 1 " + b64, out p, out e))
                        {
                            Log(ModL10n.F("[完成] 已将方案「{0}」写入槽位 {1}", "[Done] Preset '{0}' applied to slot {1}", ModL10n.ProfileDisplayName(prof.Name), s.Index + 1), true);
                            RefreshImmigrantState();
                        }
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("复制人预设方案库 ({0} 个)", "Duplicant Presets ({0})", ModStorage.Profiles.Count));
            _profileScroll = GUILayout.BeginScrollView(_profileScroll, GUILayout.Height(110f));
            for (int i = 0; i < ModStorage.Profiles.Count; i++)
            {
                ModDupeProfile p = ModStorage.Profiles[i];
                GUILayout.BeginHorizontal();
                if (ModUiTheme.ToggleButton(ModL10n.ProfileDisplayName(p.Name) + " [" + p.Model + "] " + ModL10n.T("特质:", "Traits:") + string.Join(",", p.Traits.ToArray()), _selProfileIdx == i, GUILayout.ExpandWidth(true)))
                    _selProfileIdx = i;
                if (GUILayout.Button(ModL10n.T("套用给第1名活体复制人", "Apply to 1st Dupe"), ModUiTheme.ChipOffStyle, GUILayout.Width(145f)))
                {
                    if (_dupesFull.Count == 0) RefreshDupesFull();
                    if (_dupesFull.Count > 0)
                    {
                        EnsureBackupOnce();
                        string resp, err;
                        if (ExecOk("HELPERCMD DUPPROFILE_APPLY_LIVE " + _dupesFull[0].InstId + " " + p.EncodePayloadBase64(), out resp, out err))
                            Log(ModL10n.F("[完成] 已将方案「{0}」套用至 {1}", "[Done] Applied '{0}' to {1}", ModL10n.ProfileDisplayName(p.Name), _dupesFull[0].Name), true);
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(err), true);
                    }
                }
                if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                {
                    ModStorage.Profiles.RemoveAt(i);
                    ModStorage.Save();
                    if (_selProfileIdx >= ModStorage.Profiles.Count) _selProfileIdx = 0;
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            _newProfName = ModUiTheme.LabeledInput(ModL10n.T("方案名", "Name"), _newProfName, 48f, 84f);
            _newProfModel = ModUiTheme.LabeledInput(ModL10n.T("型号", "Type"), _newProfModel, 34f, 64f);
            _newProfAttrAll = ModUiTheme.LabeledInput(ModL10n.T("12属性", "Attrs"), _newProfAttrAll, 46f, 36f);
            _newProfTraits = ModUiTheme.LabeledInput(ModL10n.T("特质(逗号分隔)", "Traits (CSV)"), _newProfTraits, 84f, 136f);
            if (GUILayout.Button(ModL10n.T("新增方案", "Save Preset"), ModUiTheme.AccButtonStyle, GUILayout.Width(76f)))
            {
                int v = 10;
                int.TryParse(_newProfAttrAll, out v);
                ModDupeProfile np = new ModDupeProfile { Name = _newProfName.Trim(), Model = _newProfModel.Trim() };
                for (int i = 0; i < ModStorage.DupeAttrDefs.GetLength(0); i++) np.Attrs[ModStorage.DupeAttrDefs[i, 0]] = v;
                string[] ts = (_newProfTraits ?? "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < ts.Length; i++) np.Traits.Add(ts[i].Trim());
                ModStorage.Profiles.Add(np);
                ModStorage.Save();
                _selProfileIdx = ModStorage.Profiles.Count - 1;
                Log(ModL10n.T("[完成] 已保存方案：", "[Done] Preset saved: ") + np.Name, true);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();
            GUI.enabled = true;
        }

        void RefreshLogisticsBuildings()
        {
            _logisticsBuildings.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD LOGISTICS_BUILDINGS", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 6) continue;
                _logisticsBuildings.Add(new ModLogisticsBldRow
                {
                    PrefabId = c[0],
                    DisplayName = c[1],
                    Count = ParseI(c, 2),
                    HasMd = c[3] == "1",
                    HasStorage = c[4] == "1",
                    ArmCovered = ParseI(c, 5)
                });
            }
        }

        void SyncLogisticsToGame(bool verbose)
        {
            if (!_inSave) return;
            string p, e;
            ExecOk("HELPERCMD NOMANUAL_SET " + ModStorage.EncodeNoManualPayload(ModStorage.NoManualEnabled), out p, out e);
            _noManualStatText = p ?? e ?? "";
            ExecOk("HELPERCMD EFFSUPPLY_SET " + ModStorage.EncodeEffSupplyPayload(ModStorage.EffSupplyEnabled), out p, out e);
            _effSupplyStatText = p ?? e ?? "";
            int mask = (ModStorage.NoManualEnabled ? 1 : 0) | (ModStorage.EffSupplyEnabled ? 2 : 0);
            ExecOk("LOGISTICSMASK " + mask.ToString(CultureInfo.InvariantCulture), out p, out e);
            if (verbose) Log(ModL10n.T("[完成] 补给规则已应用", "[Done] Delivery rules applied"), true);
        }

        void RefreshImmigrantState()
        {
            _podSlots.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD IMMIGRANT_STATE", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            string[] hdr = lines[0].Split(' ');
            for (int i = 0; i < hdr.Length; i++)
            {
                int col = hdr[i].IndexOf(':');
                if (col <= 0) continue;
                string k = hdr[i].Substring(0, col);
                string v = hdr[i].Substring(col + 1);
                if (k == "available") _podAvailable = v == "1";
                else if (k == "time") float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _podTime);
                else if (k == "open") _podOpen = v == "1";
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 5) continue;
                bool isPkg = c[0] == "PKG";
                int idx = ParseI(c, 1);
                if (isPkg)
                {
                    _podSlots.Add(new ModPodSlotRow
                    {
                        IsPackage = true,
                        Index = idx,
                        Title = c[4],
                        Detail = "数量 " + (c.Length > 5 ? c[5] : "")
                    });
                }
                else
                {
                    _podSlots.Add(new ModPodSlotRow
                    {
                        IsPackage = false,
                        Index = idx,
                        IsStaged = c[2] == "1",
                        Title = c[4],
                        Model = c.Length > 5 ? c[5] : "",
                        Detail = (c.Length > 7 ? c[7] : "") + " / " + (c.Length > 8 ? c[8] : "")
                    });
                }
            }
        }
    }
}
