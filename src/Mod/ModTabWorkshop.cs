using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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

        sealed class ModSpriteEntry
        {
            public Sprite Sprite;
            public Color Tint;
            public bool Valid;
        }

        sealed class ModTechLayoutNode
        {
            public ModTechNodeRow Row;
            public Rect Rect;
            public int ColIdx;
            public int TileCols;
            public float TileSize;
            public float TileGap;
            public List<KeyValuePair<string, float>> Costs;
        }

        sealed class ModTechEdgeRoute
        {
            public ModTechLayoutNode Src;
            public ModTechLayoutNode Dst;
            public float Y1;
            public float Y2;
            public float TurnX;
            public bool IsStraight;
        }

        sealed class ModTechCatBand
        {
            public string CatId;
            public string FallbackName;
            public float Top;
            public float Bottom;
        }

        int _workshopSubTab; // 0=悬浮视窗 1=研究计划 2=物流&补给 3=打印舱方案&候选重抽
        ModTechGraphData _techGraph;
        readonly List<ModTechLayoutNode> _ttLayouts = new List<ModTechLayoutNode>();
        readonly Dictionary<string, ModTechLayoutNode> _ttLayoutById = new Dictionary<string, ModTechLayoutNode>(StringComparer.OrdinalIgnoreCase);
        readonly List<ModTechEdgeRoute> _ttEdges = new List<ModTechEdgeRoute>();
        readonly List<ModTechCatBand> _ttBands = new List<ModTechCatBand>();
        Texture2D _ttArrowTex;
        string _ttHoverNodeId = "";
        readonly HashSet<string> _ttHoverPrereqs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Rect _ttWorldBounds = new Rect(0f, 0f, 1800f, 2400f);
        readonly Dictionary<string, ModSpriteEntry> _ttItemSprites = new Dictionary<string, ModSpriteEntry>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, ModSpriteEntry> _ttRTypeSprites = new Dictionary<string, ModSpriteEntry>(StringComparer.OrdinalIgnoreCase);
        bool _ttSpritesLoaded;
        GUIStyle _ttCatStyle, _ttTitleStyle, _ttBadgeStyle, _ttBarStyle, _ttTipTitleStyle, _ttTipBodyStyle;
        float _ttZoom = 0.72f;
        Vector2 _ttPan = new Vector2(14f, 14f);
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

        bool IsModSaveModeActive()
        {
            if (!string.IsNullOrEmpty(_saveKey))
                return string.Equals(ModStorage.GetSaveResearchMode(_saveKey), "save", StringComparison.OrdinalIgnoreCase);
            return string.Equals(ModStorage.ResearchActiveMode, "save", StringComparison.OrdinalIgnoreCase);
        }

        ModResearchPlan GetCurrentModUiPlan()
        {
            if (IsModSaveModeActive())
            {
                if (!string.IsNullOrEmpty(_saveKey))
                    return ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, _savePathCache, _techGraph != null ? _techGraph.DlcMode : "exp1", true);
                List<ModResearchPlan> saves = ModStorage.GetSaveResearchPlans();
                return saves.Count > 0 ? saves[0] : null;
            }
            return ModStorage.GetActiveResearchPlan();
        }

        void DrawWorkshopResearchQueue()
        {
            if (_inSave && string.IsNullOrEmpty(_saveKey)) RefreshSaveIdentity();
            bool isSaveMode = IsModSaveModeActive();
            ModResearchPlan active = GetCurrentModUiPlan();
            List<ModResearchPlan> presets = ModStorage.GetResearchPresets();
            List<ModResearchPlan> savePlans = ModStorage.GetSaveResearchPlans();

            ModUiTheme.BeginCard(ModL10n.T("研究计划（预案模式 / 存档模式）", "Research Planner (Preset / Save Mode)"));
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("预案模式", "Presets"), !isSaveMode, GUILayout.Width(82f)))
            {
                if (!string.IsNullOrEmpty(_saveKey)) ModStorage.SetSaveResearchMode(_saveKey, false, ModStorage.ActiveResearchPlanName);
                else { ModStorage.ResearchActiveMode = "preset"; ModStorage.Save(); }
                isSaveMode = false;
                active = GetCurrentModUiPlan();
            }
            if (ModUiTheme.ToggleButton(ModL10n.T("存档模式", "Save Mode"), isSaveMode, GUILayout.Width(88f)))
            {
                if (string.IsNullOrEmpty(_saveKey) && savePlans.Count == 0)
                {
                    _researchErrText = ModL10n.T("当前未进入存档，无法绑定新存档路线；请先加载存档或切回预案模式。", "Not in a save — load a colony first or switch to Presets.");
                }
                else
                {
                    if (!string.IsNullOrEmpty(_saveKey))
                    {
                        ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, _savePathCache, _techGraph != null ? _techGraph.DlcMode : "exp1", true);
                        ModStorage.SetSaveResearchMode(_saveKey, true, null);
                    }
                    else { ModStorage.ResearchActiveMode = "save"; ModStorage.Save(); }
                    _researchErrText = "";
                    isSaveMode = true;
                    active = GetCurrentModUiPlan();
                }
            }
            bool autoOn = ModUiTheme.ToggleButton(
                ModStorage.ResearchQueueAutoEnabled ? ModL10n.T("后台自动：开", "Auto-Run: ON") : ModL10n.T("后台自动：关", "Auto-Run: OFF"),
                ModStorage.ResearchQueueAutoEnabled, GUILayout.Width(112f));
            if (autoOn)
            {
                ModStorage.ResearchQueueAutoEnabled = !ModStorage.ResearchQueueAutoEnabled;
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("打开互动科技树…", "Interactive Tech Tree…"), ModUiTheme.AccButtonStyle))
            {
                _showTechTree = true;
                if (_inSave && _techGraph == null) RefreshTechGraph();
            }
            if (GUILayout.Button(ModL10n.T("立即后台研发", "Apply & Run"), ModUiTheme.ButtonStyle, GUILayout.Width(112f)))
            {
                if (!_inSave)
                {
                    _researchErrText = ModL10n.T("当前未进入存档，无法启动研发。", "Not in a save — cannot start research.");
                }
                else if (active == null || active.TechIds.Count == 0)
                {
                    _researchErrText = ModL10n.T("当前路线为空，请先打开科技树添加。", "Route is empty — add techs in the tech tree first.");
                }
                else
                {
                    EnforceModTopologicalOrder(active.TechIds);
                    string p, e;
                    string csv = string.Join(",", active.TechIds.ToArray());
                    if (ExecOk("HELPERCMD RESEARCHPLAN_STEP " + csv + " 1", out p, out e))
                    {
                        ApplyResearchStepResult(p, active, null);
                        Log(ModL10n.T("[研究计划] 已应用路线：", "[Research Plan] Applied: ") + active.Name, true);
                    }
                    else
                    {
                        ApplyResearchStepResult(null, active, e);
                        Log(ModL10n.T("[失败] ", "[Failed] ") + _researchErrText, true);
                    }
                }
            }
            GUILayout.EndHorizontal();

            // Diagnostic / error banner
            if (!string.IsNullOrEmpty(_researchErrText))
            {
                GUI.color = ModUiTheme.Hex(0xFF9AA2);
                GUILayout.Label(ModL10n.T("错误：", "Error: ") + _researchErrText, ModUiTheme.SubLabelStyle);
                GUI.color = Color.white;
            }
            else if (!string.IsNullOrEmpty(_researchWarnText))
            {
                GUI.color = ModUiTheme.Hex(0xF5D07A);
                GUILayout.Label(ModL10n.T("提示：", "Warning: ") + _researchWarnText, ModUiTheme.SubLabelStyle);
                GUI.color = Color.white;
            }
            else if (!string.IsNullOrEmpty(_researchStatusText))
            {
                GUI.color = ModUiTheme.Acc;
                GUILayout.Label(_researchStatusText, ModUiTheme.SubLabelStyle);
                GUI.color = Color.white;
            }

            GUILayout.Space(4f);
            if (!isSaveMode)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < presets.Count; i++)
                {
                    ModResearchPlan rp = presets[i];
                    bool isSel = active != null && string.Equals(rp.Name, active.Name, StringComparison.OrdinalIgnoreCase);
                    if (ModUiTheme.ToggleButton((isSel ? "★ " : "") + rp.Name, isSel))
                    {
                        ModStorage.ActiveResearchPlanName = rp.Name;
                        if (!string.IsNullOrEmpty(_saveKey)) ModStorage.SetSaveResearchMode(_saveKey, false, rp.Name);
                        else ModStorage.Save();
                        active = rp;
                    }
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                _ttNewPlanName = ModUiTheme.LabeledInput(ModL10n.T("新建预案", "New Preset"), _ttNewPlanName, 58f, 150f);
                if (GUILayout.Button(ModL10n.T("创建", "Create"), ModUiTheme.ChipOnStyle, GUILayout.Width(54f)))
                {
                    string nm = (_ttNewPlanName ?? "").Trim();
                    if (nm.Length > 0)
                    {
                        ModResearchPlan np = new ModResearchPlan { Name = nm, DlcScope = "exp1", Mode = "preset", LastUsedUtc = ModStorage.NowUnixUtc() };
                        ModStorage.ResearchPlans.Add(np);
                        ModStorage.ActiveResearchPlanName = np.Name;
                        ModStorage.Save();
                        active = np;
                    }
                }
                if (GUILayout.Button(ModL10n.T("清空当前", "Clear"), ModUiTheme.ButtonStyle, GUILayout.Width(68f)) && active != null)
                {
                    active.TechIds.Clear();
                    ModStorage.Save();
                }
                if (GUILayout.Button(ModL10n.T("删除预案", "Delete"), ModUiTheme.DangerButtonStyle, GUILayout.Width(74f)) && active != null && presets.Count > 1)
                {
                    ModStorage.ResearchPlans.Remove(active);
                    List<ModResearchPlan> rem = ModStorage.GetResearchPresets();
                    ModStorage.ActiveResearchPlanName = rem.Count > 0 ? rem[0].Name : "";
                    ModStorage.Save();
                    active = GetCurrentModUiPlan();
                }
                if (_inSave && !string.IsNullOrEmpty(_saveKey) && active != null && GUILayout.Button(ModL10n.T("导入当前存档", "Copy to Save"), ModUiTheme.ButtonStyle, GUILayout.Width(96f)))
                {
                    ModResearchPlan sp = ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, _savePathCache, _techGraph != null ? _techGraph.DlcMode : "exp1", true);
                    sp.TechIds.Clear();
                    for (int k = 0; k < active.TechIds.Count; k++)
                    {
                        string tid = active.TechIds[k];
                        ModTechNodeRow nr;
                        if (_techGraph != null && _techGraph.ById.TryGetValue(tid, out nr) && nr.Complete) continue;
                        AddModTechWithPrereqs(sp.TechIds, tid);
                    }
                    ModStorage.SetSaveResearchMode(_saveKey, true, null);
                    active = sp;
                    _researchStatusText = ModL10n.F("已导入存档路线：{0}", "Copied to save route: {0}", sp.Name);
                }
                GUILayout.EndHorizontal();
            }
            else
            {
                string saveLabel = !string.IsNullOrEmpty(_saveName) ? _saveName : ModL10n.T("未连接存档", "No live save");
                GUILayout.Label(ModL10n.F("当前存档同名路线：{0}（自动记忆、按存档隔离，不干扰其他存档）", "Live save route: {0} (auto-remembered & isolated per save)", saveLabel), ModUiTheme.SubLabelStyle);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModL10n.T("清空此路线", "Clear"), ModUiTheme.ButtonStyle, GUILayout.Width(84f)) && active != null)
                {
                    active.TechIds.Clear();
                    ModStorage.Save();
                }
                if (GUILayout.Button(ModL10n.T("删除此存档路线", "Delete Save Route"), ModUiTheme.DangerButtonStyle, GUILayout.Width(116f)) && active != null && active.IsSaveMode)
                {
                    ModStorage.DeleteSaveResearchPlan(active.SaveKey);
                    active = GetCurrentModUiPlan();
                }
                if (GUILayout.Button(ModL10n.T("清理失效/空路线", "Clean Empty/Missing"), ModUiTheme.ButtonStyle, GUILayout.Width(128f)))
                {
                    int n = ModStorage.CleanupSaveResearchPlans(_saveKey, true);
                    _researchStatusText = ModL10n.F("已清理 {0} 条失效或空存档路线", "Cleaned {0} empty/missing save routes", n);
                }
                if (GUILayout.Button(ModL10n.T("清理其他存档路线", "Clean Other Saves"), ModUiTheme.DangerButtonStyle, GUILayout.Width(126f)))
                {
                    int n = ModStorage.CleanupSaveResearchPlans(_saveKey, false);
                    _researchStatusText = ModL10n.F("已清理 {0} 条非当前存档路线", "Cleaned {0} other save routes", n);
                }
                GUILayout.EndHorizontal();
            }
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("当前路线顺序 ({0} 项)", "Planned Order ({0})", active != null ? active.TechIds.Count : 0));
            if (active == null || active.TechIds.Count == 0)
            {
                GUILayout.Label(ModL10n.T("点击上方「打开互动科技树…」在可视化节点图上规划研究顺序。",
                    "Click 'Interactive Tech Tree…' above to design your route on the visual node graph."), ModUiTheme.SubLabelStyle);
            }
            else
            {
                _ttPillScroll = GUILayout.BeginScrollView(_ttPillScroll, GUILayout.Height(150f));
                for (int i = 0; i < active.TechIds.Count; i++)
                {
                    string tid = active.TechIds[i];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((i + 1) + ". " + ModTechCatalog.TechName(tid, tid), ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("↑", ModUiTheme.ChipOffStyle, GUILayout.Width(28f)) && i > 0)
                    {
                        string tmp = active.TechIds[i - 1]; active.TechIds[i - 1] = tid; active.TechIds[i] = tmp; EnforceModTopologicalOrder(active.TechIds); ModStorage.Save();
                    }
                    if (GUILayout.Button("↓", ModUiTheme.ChipOffStyle, GUILayout.Width(28f)) && i + 1 < active.TechIds.Count)
                    {
                        string tmp = active.TechIds[i + 1]; active.TechIds[i + 1] = tid; active.TechIds[i] = tmp; EnforceModTopologicalOrder(active.TechIds); ModStorage.Save();
                    }
                    if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f)))
                    {
                        RemoveModTechWithDependents(active.TechIds, tid); ModStorage.Save(); break;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            ModUiTheme.EndCard();

            if (savePlans.Count > 0)
            {
                ModUiTheme.BeginCard(ModL10n.F("已记忆的存档路线 ({0}) · 可逐条清理", "Remembered Save Routes ({0})", savePlans.Count));
                for (int i = 0; i < savePlans.Count; i++)
                {
                    ModResearchPlan sp = savePlans[i];
                    bool isCur = !string.IsNullOrEmpty(_saveKey) && string.Equals(sp.SaveKey, _saveKey, StringComparison.OrdinalIgnoreCase);
                    bool miss = !isCur && ModStorage.IsSaveFileMissing(sp);
                    string tag = isCur ? ModL10n.T(" [当前]", " [Live]") : (miss ? ModL10n.T(" [已删除]", " [Missing]") : "");
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(sp.Name + tag + " · " + sp.TechIds.Count + ModL10n.T("项", " techs"), ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(ModL10n.T("清理", "Remove"), ModUiTheme.DangerButtonStyle, GUILayout.Width(58f)))
                    {
                        ModStorage.DeleteSaveResearchPlan(sp.SaveKey);
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
                ModUiTheme.EndCard();
            }
        }

        void EnsureTechTreeStyles()
        {
            if (_ttTitleStyle != null) return;
            _ttCatStyle = new GUIStyle(ModUiTheme.TitleStyle)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _ttCatStyle.normal.textColor = new Color(0.86f, 0.89f, 0.94f, 0.90f);

            _ttTitleStyle = new GUIStyle(ModUiTheme.BoldLabelStyle)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            _ttTitleStyle.normal.textColor = Color.white;

            _ttBadgeStyle = new GUIStyle(ModUiTheme.BoldLabelStyle)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };

            _ttBarStyle = new GUIStyle(ModUiTheme.BoldLabelStyle)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            _ttBarStyle.normal.textColor = Color.white;

            _ttTipTitleStyle = new GUIStyle(ModUiTheme.BoldLabelStyle)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                wordWrap = false
            };
            _ttTipTitleStyle.normal.textColor = ModUiTheme.Hex(0xF5A623);

            _ttTipBodyStyle = new GUIStyle(ModUiTheme.LabelStyle)
            {
                fontSize = 11,
                wordWrap = true
            };
            _ttTipBodyStyle.normal.textColor = ModUiTheme.Hex(0xE2E7F0);
        }

        void EnsureModTechSprites()
        {
            if (_ttSpritesLoaded) return;
            _ttSpritesLoaded = true;
            try
            {
                const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                object db = Db.Get();
                if (db != null)
                {
                    MethodInfo mDefSprite = typeof(Def).GetMethod("GetUISprite", ALL, null, new Type[] { typeof(object), typeof(string), typeof(bool) }, null);
                    FieldInfo fTechItems = db.GetType().GetField("TechItems", ALL);
                    object tiSet = fTechItems != null ? fTechItems.GetValue(db) : null;
                    IList res = tiSet != null ? (tiSet.GetType().GetField("resources", ALL) != null ? tiSet.GetType().GetField("resources", ALL).GetValue(tiSet) as IList : null) : null;
                    if (res != null)
                    {
                        for (int i = 0; i < res.Count; i++)
                        {
                            object it = res[i];
                            if (it == null) continue;
                            FieldInfo fId = it.GetType().GetField("Id", ALL);
                            string itemId = fId != null ? (fId.GetValue(it) as string) : null;
                            if (string.IsNullOrEmpty(itemId)) continue;
                            Sprite sp = null;
                            Color tint = Color.white;
                            try
                            {
                                MethodInfo mGetUi = it.GetType().GetMethod("GetUISprite", ALL, null, Type.EmptyTypes, null);
                                if (mGetUi != null) sp = mGetUi.Invoke(it, null) as Sprite;
                            }
                            catch { }
                            if (sp == null)
                            {
                                try
                                {
                                    FieldInfo fDel = it.GetType().GetField("getUISprite", ALL);
                                    Delegate del = fDel != null ? (fDel.GetValue(it) as Delegate) : null;
                                    if (del != null) sp = del.DynamicInvoke(new object[] { "ui", false }) as Sprite;
                                }
                                catch { }
                            }
                            if (sp == null && mDefSprite != null)
                            {
                                try
                                {
                                    object tup = mDefSprite.Invoke(null, new object[] { itemId, "ui", false });
                                    if (tup != null)
                                    {
                                        FieldInfo f1 = tup.GetType().GetField("first", ALL);
                                        FieldInfo f2 = tup.GetType().GetField("second", ALL);
                                        if (f1 != null) sp = f1.GetValue(tup) as Sprite;
                                        if (f2 != null)
                                        {
                                            object tv = f2.GetValue(tup);
                                            if (tv is Color) tint = (Color)tv;
                                        }
                                    }
                                }
                                catch { }
                            }
                            if (sp != null && sp.texture != null)
                                _ttItemSprites[itemId] = new ModSpriteEntry { Sprite = sp, Tint = tint, Valid = true };
                        }
                    }
                }

                if (Research.Instance != null)
                {
                    FieldInfo fRts = typeof(Research).GetField("researchTypes", ALL);
                    object rtsObj = fRts != null ? fRts.GetValue(Research.Instance) : null;
                    IList rtList = rtsObj != null && rtsObj.GetType().GetField("Types", ALL) != null ? rtsObj.GetType().GetField("Types", ALL).GetValue(rtsObj) as IList : null;
                    if (rtList != null)
                    {
                        for (int i = 0; i < rtList.Count; i++)
                        {
                            object rt = rtList[i];
                            if (rt == null) continue;
                            PropertyInfo pId = rt.GetType().GetProperty("id", ALL);
                            PropertyInfo pSp = rt.GetType().GetProperty("sprite", ALL);
                            PropertyInfo pCol = rt.GetType().GetProperty("color", ALL);
                            string rid = pId != null ? (pId.GetValue(rt, null) as string) : null;
                            Sprite rsp = pSp != null ? (pSp.GetValue(rt, null) as Sprite) : null;
                            Color rcol = Color.white;
                            if (pCol != null)
                            {
                                object cv = pCol.GetValue(rt, null);
                                if (cv is Color) rcol = (Color)cv;
                            }
                            if (!string.IsNullOrEmpty(rid) && rsp != null && rsp.texture != null)
                                _ttRTypeSprites[rid] = new ModSpriteEntry { Sprite = rsp, Tint = rcol, Valid = true };
                        }
                    }
                }
            }
            catch { }
        }

        static void DrawUnitySpriteFit(Rect dst, ModSpriteEntry entry)
        {
            if (entry == null || !entry.Valid || entry.Sprite == null || entry.Sprite.texture == null) return;
            Sprite sp = entry.Sprite;
            Texture2D tex = sp.texture;
            if (tex.width < 1 || tex.height < 1) return;
            Rect tr = sp.textureRect;
            if (tr.width < 1f || tr.height < 1f) tr = sp.rect;
            if (tr.width < 1f || tr.height < 1f) return;

            float sx = dst.width / tr.width;
            float sy = dst.height / tr.height;
            float s = Math.Min(sx, sy);
            float w = tr.width * s;
            float h = tr.height * s;
            Rect fit = new Rect(dst.x + (dst.width - w) * 0.5f, dst.y + (dst.height - h) * 0.5f, w, h);
            Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            Color prev = GUI.color;
            GUI.color = entry.Tint;
            GUI.DrawTextureWithTexCoords(fit, tex, uv, true);
            GUI.color = prev;
        }

        static readonly string[] s_ttCostOrder = new string[] { "basic", "advanced", "research", "nuclear", "orbital", "space" };

        void RebuildModTechLayout()
        {
            _ttLayouts.Clear();
            _ttLayoutById.Clear();
            _ttBands.Clear();
            if (_techGraph == null || _techGraph.Nodes.Count == 0) return;

            const float CARD_W = 248f, HEAD_H = 26f, BAY_PAD_Y = 7f, BAR_H = 16f, BGAP = 2f, BARS_PAD = 4f, CAT_GUTTER_W = 224f;
            bool flipY = false;
            ModTechNodeRow food, power;
            if (_techGraph.ById.TryGetValue("FarmingTech", out food) && _techGraph.ById.TryGetValue("PowerRegulation", out power))
                flipY = (food.Y > power.Y);

            List<float> rawXs = new List<float>();
            List<float> rawYs = new List<float>();
            float minRawY = float.MaxValue;
            for (int i = 0; i < _techGraph.Nodes.Count; i++)
            {
                float x = _techGraph.Nodes[i].X;
                bool ex = false;
                for (int j = 0; j < rawXs.Count; j++) if (Math.Abs(rawXs[j] - x) < 40f) { ex = true; break; }
                if (!ex) rawXs.Add(x);

                float ry = flipY ? -_techGraph.Nodes[i].Y : _techGraph.Nodes[i].Y;
                if (ry < minRawY) minRawY = ry;
                bool ey = false;
                for (int j = 0; j < rawYs.Count; j++) if (Math.Abs(rawYs[j] - ry) < 45f) { ey = true; break; }
                if (!ey) rawYs.Add(ry);
            }
            rawXs.Sort();
            rawYs.Sort();

            float yScale = 1.0f;
            if (rawYs.Count >= 2)
            {
                float minDy = float.MaxValue;
                for (int i = 1; i < rawYs.Count; i++)
                {
                    float dy = rawYs[i] - rawYs[i - 1];
                    if (dy > 45f && dy < minDy) minDy = dy;
                }
                if (minDy < float.MaxValue && minDy < 180f) yScale = 180f / minDy;
            }
            float colSpacing = CARD_W + 76f;
            float maxRight = 1400f;

            for (int i = 0; i < _techGraph.Nodes.Count; i++)
            {
                ModTechNodeRow row = _techGraph.Nodes[i];
                List<KeyValuePair<string, float>> costs = new List<KeyValuePair<string, float>>();
                HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < s_ttCostOrder.Length; k++)
                {
                    float cv;
                    if (row.Costs.TryGetValue(s_ttCostOrder[k], out cv) && cv > 0.01f)
                    {
                        costs.Add(new KeyValuePair<string, float>(s_ttCostOrder[k], cv));
                        used.Add(s_ttCostOrder[k]);
                    }
                }
                foreach (KeyValuePair<string, float> kv in row.Costs)
                    if (!used.Contains(kv.Key) && kv.Value > 0.01f) costs.Add(kv);

                int itemCount = row.UnlockedItemList.Count > 0 ? row.UnlockedItemList.Count : row.UnlockedItems.Count;
                int tCols = itemCount > 8 ? 5 : 4;
                float tSize = itemCount > 8 ? 42f : 52f;
                float tGap = itemCount > 8 ? 4.5f : 6.5f;
                int shown = Math.Min(15, Math.Max(1, itemCount));
                int rows = (shown + tCols - 1) / tCols;
                int cr = Math.Max(1, Math.Min(4, costs.Count));
                float cardH = HEAD_H + BAY_PAD_Y * 2f + rows * tSize + Math.Max(0, rows - 1) * tGap + BARS_PAD * 2f + cr * BAR_H + Math.Max(0, cr - 1) * BGAP;

                int bestCol = 0; float bestDiff = float.MaxValue;
                for (int j = 0; j < rawXs.Count; j++) { float d = Math.Abs(rawXs[j] - row.X); if (d < bestDiff) { bestDiff = d; bestCol = j; } }
                float rx = CAT_GUTTER_W + 20f + bestCol * colSpacing;
                float ry = flipY ? -row.Y : row.Y;
                float sy = 20f + (ry - minRawY) * yScale;

                ModTechLayoutNode ln = new ModTechLayoutNode { Row = row, ColIdx = bestCol, Costs = costs, TileCols = tCols, TileSize = tSize, TileGap = tGap, Rect = new Rect(rx, sy, CARD_W, cardH) };
                _ttLayouts.Add(ln);
                _ttLayoutById[row.Id] = ln;
                if (ln.Rect.xMax > maxRight) maxRight = ln.Rect.xMax;
            }

            // Per-column overlap resolution preserving native ONI cross-category alignment
            Dictionary<int, List<ModTechLayoutNode>> byCol = new Dictionary<int, List<ModTechLayoutNode>>();
            for (int i = 0; i < _ttLayouts.Count; i++)
            {
                int colIdx = (int)Math.Round((_ttLayouts[i].Rect.x - (CAT_GUTTER_W + 20f)) / colSpacing);
                List<ModTechLayoutNode> cl;
                if (!byCol.TryGetValue(colIdx, out cl)) { cl = new List<ModTechLayoutNode>(); byCol[colIdx] = cl; }
                cl.Add(_ttLayouts[i]);
            }
            float maxBottom = 0f;
            foreach (KeyValuePair<int, List<ModTechLayoutNode>> kv in byCol)
            {
                List<ModTechLayoutNode> cl = kv.Value;
                cl.Sort((a, b) => a.Rect.y.CompareTo(b.Rect.y));
                for (int i = 1; i < cl.Count; i++)
                {
                    float minTop = cl[i - 1].Rect.yMax + 18f;
                    if (cl[i].Rect.y < minTop) cl[i].Rect.y = minTop;
                }
                for (int i = 0; i < cl.Count; i++)
                    if (cl[i].Rect.yMax > maxBottom) maxBottom = cl[i].Rect.yMax;
            }

            if (_techGraph.Categories.Count > 0)
            {
                for (int i = 0; i < _techGraph.Categories.Count; i++)
                {
                    ModTechCategoryRow c = _techGraph.Categories[i];
                    float ry = flipY ? -c.Y : c.Y;
                    float sy = Math.Max(0f, 20f + (ry - minRawY) * yScale - 14f);
                    _ttBands.Add(new ModTechCatBand { CatId = c.Id, FallbackName = c.Name, Top = sy, Bottom = sy + 140f });
                }
                _ttBands.Sort((a, b) => a.Top.CompareTo(b.Top));
                for (int i = 0; i < _ttBands.Count; i++)
                {
                    if (i == 0) _ttBands[i].Top = 0f;
                    _ttBands[i].Bottom = (i + 1 < _ttBands.Count) ? _ttBands[i + 1].Top : (maxBottom + 36f);
                }
            }
            _ttWorldBounds = new Rect(0f, 0f, maxRight + 50f, maxBottom + 36f);
            BuildModEdgeRoutes();
        }

        static float ModNodeAnchorY(ModTechLayoutNode ln)
        {
            return Math.Max(ln.Rect.y + 42f, Math.Min(ln.Rect.yMax - 16f, ln.Rect.y + 60f));
        }

        void EnsureModArrowTex()
        {
            if (_ttArrowTex != null) return;
            const int S = 16;
            _ttArrowTex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            _ttArrowTex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < S; y++)
            {
                float dy = Math.Abs((y + 0.5f) - S * 0.5f);
                for (int x = 0; x < S; x++)
                {
                    float maxHalf = (1f - (x + 0.5f) / S) * (S * 0.5f);
                    float alpha = Mathf.Clamp01(maxHalf - dy + 0.6f);
                    _ttArrowTex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            _ttArrowTex.Apply();
        }

        void BuildModEdgeRoutes()
        {
            _ttEdges.Clear();
            if (_ttLayouts.Count == 0) return;
            Dictionary<string, List<ModTechEdgeRoute>> inc = new Dictionary<string, List<ModTechEdgeRoute>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<ModTechEdgeRoute>> outg = new Dictionary<string, List<ModTechEdgeRoute>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _ttLayouts.Count; i++)
            {
                inc[_ttLayouts[i].Row.Id] = new List<ModTechEdgeRoute>();
                outg[_ttLayouts[i].Row.Id] = new List<ModTechEdgeRoute>();
            }
            for (int i = 0; i < _ttLayouts.Count; i++)
            {
                ModTechLayoutNode dst = _ttLayouts[i];
                for (int k = 0; k < dst.Row.RequiredIds.Count; k++)
                {
                    ModTechLayoutNode src;
                    if (!_ttLayoutById.TryGetValue(dst.Row.RequiredIds[k], out src)) continue;
                    ModTechEdgeRoute er = new ModTechEdgeRoute { Src = src, Dst = dst, Y1 = ModNodeAnchorY(src), Y2 = ModNodeAnchorY(dst) };
                    _ttEdges.Add(er);
                    inc[dst.Row.Id].Add(er);
                    outg[src.Row.Id].Add(er);
                }
            }
            for (int i = 0; i < _ttLayouts.Count; i++)
            {
                string id = _ttLayouts[i].Row.Id;
                AssignModPorts(_ttLayouts[i], outg[id], false);
                AssignModPorts(_ttLayouts[i], inc[id], true);
            }
            for (int i = 0; i < _ttEdges.Count; i++)
            {
                ModTechEdgeRoute e = _ttEdges[i];
                if (Math.Abs(e.Y1 - e.Y2) <= 10f && Math.Abs(ModNodeAnchorY(e.Src) - ModNodeAnchorY(e.Dst)) <= 12f)
                {
                    float avg = 0.5f * (e.Y1 + e.Y2);
                    e.Y1 = avg; e.Y2 = avg;
                }
                e.IsStraight = Math.Abs(e.Y2 - e.Y1) <= 1.5f;
            }
            Dictionary<int, List<ModTechEdgeRoute>> byCorr = new Dictionary<int, List<ModTechEdgeRoute>>();
            for (int i = 0; i < _ttEdges.Count; i++)
            {
                ModTechEdgeRoute e = _ttEdges[i];
                if (e.IsStraight) { e.TurnX = 0.5f * (e.Src.Rect.xMax + e.Dst.Rect.x); continue; }
                int corr = Math.Max(0, e.Dst.ColIdx - 1);
                List<ModTechEdgeRoute> list;
                if (!byCorr.TryGetValue(corr, out list)) { list = new List<ModTechEdgeRoute>(); byCorr[corr] = list; }
                list.Add(e);
            }
            float colSpacing = 248f + 76f;
            foreach (KeyValuePair<int, List<ModTechEdgeRoute>> kv in byCorr)
            {
                List<ModTechEdgeRoute> elist = kv.Value;
                elist.Sort((a, b) => Math.Min(a.Y1, a.Y2).CompareTo(Math.Min(b.Y1, b.Y2)));
                List<List<Vector2>> lanes = new List<List<Vector2>>();
                Dictionary<ModTechEdgeRoute, int> laneOf = new Dictionary<ModTechEdgeRoute, int>();
                for (int i = 0; i < elist.Count; i++)
                {
                    ModTechEdgeRoute e = elist[i];
                    float lo = Math.Min(e.Y1, e.Y2) - 6f, hi = Math.Max(e.Y1, e.Y2) + 6f;
                    int placed = -1;
                    for (int li = 0; li < lanes.Count; li++)
                    {
                        bool ok = true;
                        for (int m = 0; m < lanes[li].Count; m++)
                            if (!(hi < lanes[li][m].x || lo > lanes[li][m].y)) { ok = false; break; }
                        if (ok) { lanes[li].Add(new Vector2(lo, hi)); placed = li; break; }
                    }
                    if (placed < 0) { placed = lanes.Count; lanes.Add(new List<Vector2> { new Vector2(lo, hi) }); }
                    laneOf[e] = placed;
                }
                int lc = Math.Max(1, lanes.Count);
                float cRight = 224f + 20f + (kv.Key + 1) * colSpacing;
                float cLeft = cRight - 76f;
                for (int i = 0; i < elist.Count; i++)
                    elist[i].TurnX = cLeft + 14f + ((laneOf[elist[i]] + 1f) / (lc + 1f)) * (76f - 28f);
            }
        }

        static void AssignModPorts(ModTechLayoutNode ln, List<ModTechEdgeRoute> elist, bool isIn)
        {
            if (elist == null || elist.Count == 0) return;
            float mid = ModNodeAnchorY(ln);
            float minY = ln.Rect.y + 36f, maxY = ln.Rect.yMax - 10f;
            List<ModTechEdgeRoute> above = new List<ModTechEdgeRoute>(), same = new List<ModTechEdgeRoute>(), below = new List<ModTechEdgeRoute>();
            for (int i = 0; i < elist.Count; i++)
            {
                ModTechLayoutNode o = isIn ? elist[i].Src : elist[i].Dst;
                float om = ModNodeAnchorY(o);
                if (om < mid - 12f) above.Add(elist[i]);
                else if (om > mid + 12f) below.Add(elist[i]);
                else same.Add(elist[i]);
            }
            above.Sort((a, b) => ModNodeAnchorY(isIn ? a.Src : a.Dst).CompareTo(ModNodeAnchorY(isIn ? b.Src : b.Dst)));
            below.Sort((a, b) => ModNodeAnchorY(isIn ? a.Src : a.Dst).CompareTo(ModNodeAnchorY(isIn ? b.Src : b.Dst)));
            float step = Math.Min(16f, (maxY - minY) / Math.Max(2f, elist.Count + 0.5f));
            if (same.Count > 0)
            {
                for (int i = 0; i < same.Count; i++)
                {
                    float y = Mathf.Clamp(mid + (i == 0 ? 0f : i * step * (i % 2 == 1 ? 1f : -1f)), minY, maxY);
                    if (isIn) same[i].Y2 = y; else same[i].Y1 = y;
                }
                for (int i = 0; i < above.Count; i++)
                {
                    float y = Mathf.Clamp(mid - (above.Count - i) * step, minY, maxY);
                    if (isIn) above[i].Y2 = y; else above[i].Y1 = y;
                }
                for (int i = 0; i < below.Count; i++)
                {
                    float y = Mathf.Clamp(mid + (i + 1) * step, minY, maxY);
                    if (isIn) below[i].Y2 = y; else below[i].Y1 = y;
                }
            }
            else if (above.Count > 0 && below.Count > 0)
            {
                for (int i = 0; i < above.Count; i++)
                {
                    float y = Mathf.Clamp(mid - (0.7f + (above.Count - 1 - i)) * step, minY, maxY);
                    if (isIn) above[i].Y2 = y; else above[i].Y1 = y;
                }
                for (int i = 0; i < below.Count; i++)
                {
                    float y = Mathf.Clamp(mid + (0.7f + i) * step, minY, maxY);
                    if (isIn) below[i].Y2 = y; else below[i].Y1 = y;
                }
            }
            else
            {
                List<ModTechEdgeRoute> comb = above.Count > 0 ? above : below;
                for (int i = 0; i < comb.Count; i++)
                {
                    float y = Mathf.Clamp(mid + (i - (comb.Count - 1) * 0.5f) * step, minY, maxY);
                    if (isIn) comb[i].Y2 = y; else comb[i].Y1 = y;
                }
            }
        }

        Color ResolveModCostColor(string key)
        {
            if (_techGraph != null && !string.IsNullOrEmpty(key))
            {
                ModResearchTypeInfo rt;
                if (_techGraph.ResearchTypesById.TryGetValue(key, out rt)) return rt.Color;
            }
            if (key.IndexOf("basic", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0x8FA4E6);
            if (key.IndexOf("advanced", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("research", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0xB87BC8);
            if (key.IndexOf("nuclear", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0xE8C547);
            return ModUiTheme.Hex(0xE88B3A);
        }

        static Color ModDlcBadgeColor(string dlcTag)
        {
            if (dlcTag.IndexOf("EXPANSION1", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0xF2C94C);
            if (dlcTag.IndexOf("DLC2", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0x6FD3F7);
            if (dlcTag.IndexOf("DLC3", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0x48D6B4);
            if (dlcTag.IndexOf("DLC4", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0x9BD45A);
            if (dlcTag.IndexOf("DLC5", StringComparison.OrdinalIgnoreCase) >= 0) return ModUiTheme.Hex(0x4AA8F5);
            return ModUiTheme.Hex(0xF2C94C);
        }

        void DrawTechTreeWindow(int id)
        {
            EnsureTechTreeStyles();
            EnsureModArrowTex();
            if (_inSave && string.IsNullOrEmpty(_saveKey)) RefreshSaveIdentity();
            bool isSaveMode = IsModSaveModeActive();
            ModResearchPlan active = GetCurrentModUiPlan();
            if (_inSave && _techGraph == null) RefreshTechGraph();
            if (_inSave && !_ttSpritesLoaded) EnsureModTechSprites();

            // Compact top bar (mode toggle + presets/save name + zoom controls)
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("预案", "Preset"), !isSaveMode, GUILayout.Width(56f)))
            {
                if (!string.IsNullOrEmpty(_saveKey)) ModStorage.SetSaveResearchMode(_saveKey, false, ModStorage.ActiveResearchPlanName);
                else { ModStorage.ResearchActiveMode = "preset"; ModStorage.Save(); }
                isSaveMode = false; active = GetCurrentModUiPlan();
            }
            if (ModUiTheme.ToggleButton(ModL10n.T("存档", "Save"), isSaveMode, GUILayout.Width(52f)))
            {
                if (!string.IsNullOrEmpty(_saveKey))
                {
                    ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, _savePathCache, _techGraph != null ? _techGraph.DlcMode : "exp1", true);
                    ModStorage.SetSaveResearchMode(_saveKey, true, null);
                    isSaveMode = true; active = GetCurrentModUiPlan();
                }
                else _researchErrText = ModL10n.T("未进入存档，请加载存档后再切换存档模式。", "Load a save first to use Save Mode.");
            }
            if (!isSaveMode)
            {
                List<ModResearchPlan> presets = ModStorage.GetResearchPresets();
                for (int i = 0; i < presets.Count; i++)
                {
                    ModResearchPlan rp = presets[i];
                    bool isSel = active != null && string.Equals(rp.Name, active.Name, StringComparison.OrdinalIgnoreCase);
                    if (ModUiTheme.ToggleButton((isSel ? "★ " : "") + rp.Name, isSel))
                    {
                        ModStorage.ActiveResearchPlanName = rp.Name;
                        if (!string.IsNullOrEmpty(_saveKey)) ModStorage.SetSaveResearchMode(_saveKey, false, rp.Name);
                        else ModStorage.Save();
                        active = rp;
                    }
                }
            }
            else
            {
                GUILayout.Label(ModL10n.T("当前存档：", "Save: ") + (!string.IsNullOrEmpty(_saveName) ? _saveName : "—"), ModUiTheme.BoldLabelStyle);
            }
            GUILayout.FlexibleSpace();
            if (ModUiTheme.ToggleButton(ModL10n.T("自动", "Auto"), _ttDlcFilter == "auto", GUILayout.Width(50f))) _ttDlcFilter = "auto";
            if (ModUiTheme.ToggleButton(ModL10n.T("眼冒", "SO"), _ttDlcFilter == "exp1", GUILayout.Width(44f))) _ttDlcFilter = "exp1";
            if (ModUiTheme.ToggleButton(ModL10n.T("本体", "Base"), _ttDlcFilter == "base", GUILayout.Width(48f))) _ttDlcFilter = "base";
            if (GUILayout.Button(ModL10n.T("刷新", "Sync"), ModUiTheme.ButtonStyle, GUILayout.Width(52f)) && _inSave) RefreshTechGraph();
            if (GUILayout.Button("−", ModUiTheme.ChipOffStyle, GUILayout.Width(26f))) _ttZoom = Math.Max(0.36f, _ttZoom / 1.18f);
            if (GUILayout.Button("+", ModUiTheme.ChipOffStyle, GUILayout.Width(26f))) _ttZoom = Math.Min(1.65f, _ttZoom * 1.18f);
            if (GUILayout.Button(ModL10n.T("适应", "Fit"), ModUiTheme.ChipOffStyle, GUILayout.Width(44f)))
            {
                _ttZoom = 0.68f;
                _ttPan = new Vector2(14f, 14f);
            }
            if (GUILayout.Button("×", ModUiTheme.DangerButtonStyle, GUILayout.Width(28f))) _showTechTree = false;
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_researchErrText))
            {
                GUI.color = ModUiTheme.Hex(0xFF9AA2);
                GUILayout.Label(ModL10n.T("错误：", "Error: ") + _researchErrText, ModUiTheme.SubLabelStyle);
                GUI.color = Color.white;
            }
            else if (!string.IsNullOrEmpty(_researchWarnText))
            {
                GUI.color = ModUiTheme.Hex(0xF5D07A);
                GUILayout.Label(ModL10n.T("提示：", "Warning: ") + _researchWarnText, ModUiTheme.SubLabelStyle);
                GUI.color = Color.white;
            }

            Rect canvas = GUILayoutUtility.GetRect(900f, 470f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            Color bandA = ModUiTheme.Hex(0x3E4352);
            Color bandB = ModUiTheme.Hex(0x353A48);
            Color bandSep = ModUiTheme.Hex(0x525A6E);
            Color amber = ModUiTheme.Hex(0xF5A623);
            Color bayBg = ModUiTheme.Hex(0xE4E7EE);
            Color barStripBg = ModUiTheme.Hex(0xD8DCE6);
            Color tileBg = ModUiTheme.Hex(0xD2D7E3);
            Color tileBd = ModUiTheme.Hex(0xAFB6C7);
            Color headPlum = ModUiTheme.Hex(0x824565);
            Color headDone = ModUiTheme.Hex(0x985277);
            Color headAct = ModUiTheme.Hex(0x9E6326);
            Color barTrack = ModUiTheme.Hex(0x555B6D);
            Color lineBase = ModUiTheme.Hex(0xD0D6E3);

            ModUiTheme.DrawSolidRect(canvas, bandB);

            if (_techGraph == null || _ttLayouts.Count == 0)
            {
                GUI.Label(new Rect(canvas.x + 24f, canvas.y + 24f, canvas.width - 48f, 40f),
                    ModL10n.T("请先进入存档并点击右上「刷新」加载实时科技树。", "Enter a colony save and click Sync to load the live tech tree."),
                    ModUiTheme.SubLabelStyle);
            }
            else
            {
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

                // Scale fonts with zoom
                _ttCatStyle.fontSize = Math.Max(9, (int)Math.Round(19f * _ttZoom));
                _ttTitleStyle.fontSize = Math.Max(7, (int)Math.Round(12f * _ttZoom));
                _ttBadgeStyle.fontSize = Math.Max(7, (int)Math.Round(10.5f * _ttZoom));
                _ttBarStyle.fontSize = Math.Max(7, (int)Math.Round(10.5f * _ttZoom));

                // 1. Alternating slate bands + left category titles
                for (int i = 0; i < _ttBands.Count; i++)
                {
                    ModTechCatBand b = _ttBands[i];
                    float syTop = b.Top * _ttZoom + _ttPan.y;
                    float syBot = b.Bottom * _ttZoom + _ttPan.y;
                    if (syBot < -4f || syTop > localCanvas.height + 4f) continue;
                    ModUiTheme.DrawSolidRect(new Rect(0f, syTop, localCanvas.width, syBot - syTop), (i % 2 == 0) ? bandA : bandB);
                    ModUiTheme.DrawSolidRect(new Rect(0f, syTop, localCanvas.width, 1f), bandSep);
                    string catDisp = !string.IsNullOrEmpty(b.FallbackName) ? b.FallbackName : ModTechCatalog.CatName(b.CatId);
                    GUI.Label(new Rect(18f * _ttZoom + _ttPan.x, (b.Top + 14f) * _ttZoom + _ttPan.y, 204f * _ttZoom, 46f * _ttZoom),
                        catDisp, _ttCatStyle);
                }

                // 2. Port-separated multi-lane orthogonal connectors with dark bridges, exit dots & entry arrowheads
                bool hasHover = !string.IsNullOrEmpty(_ttHoverNodeId);
                Color dimLine = new Color(0.65f, 0.70f, 0.78f, 0.42f);
                Color haloCol = new Color(0.16f, 0.18f, 0.23f, 0.86f);
                float dotSz = Math.Max(4f, 6f * _ttZoom);
                float arrL = Math.Max(6f, 8.6f * _ttZoom);
                float arrH = Math.Max(7f, 9.6f * _ttZoom);
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _ttEdges.Count; i++)
                    {
                        ModTechEdgeRoute er = _ttEdges[i];
                        bool hi = (_ttHoverPrereqs.Contains(er.Dst.Row.Id) && _ttHoverPrereqs.Contains(er.Src.Row.Id)) ||
                                  (orderMap.ContainsKey(er.Dst.Row.Id) && orderMap.ContainsKey(er.Src.Row.Id));
                        if ((pass == 0 && hi) || (pass == 1 && !hi)) continue;
                        float lw = hi ? Math.Max(2f, 3.4f * _ttZoom) : Math.Max(1.3f, 2.1f * _ttZoom);
                        float hlw = lw + Math.Max(2.4f, 3.2f * _ttZoom);
                        Color lc = hi ? amber : (hasHover ? dimLine : lineBase);

                        float x1 = er.Src.Rect.xMax * _ttZoom + _ttPan.x;
                        float y1 = er.Y1 * _ttZoom + _ttPan.y;
                        float x2 = er.Dst.Rect.x * _ttZoom + _ttPan.x;
                        float y2 = er.Y2 * _ttZoom + _ttPan.y;
                        float tx = er.TurnX * _ttZoom + _ttPan.x;
                        float sx = x2 - arrL + 1f;

                        if (Math.Max(x1, Math.Max(x2, tx)) < -16f || Math.Min(x1, Math.Min(x2, tx)) > localCanvas.width + 16f ||
                            Math.Max(y1, y2) < -16f || Math.Min(y1, y2) > localCanvas.height + 16f) continue;

                        if (er.IsStraight)
                        {
                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(x1, sx), y1 - hlw * 0.5f, Math.Abs(sx - x1), hlw), haloCol);
                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(x1, sx), y1 - lw * 0.5f, Math.Abs(sx - x1), lw), lc);
                        }
                        else
                        {
                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(x1, tx), y1 - hlw * 0.5f, Math.Abs(tx - x1), hlw), haloCol);
                            ModUiTheme.DrawSolidRect(new Rect(tx - hlw * 0.5f, Math.Min(y1, y2), hlw, Math.Abs(y2 - y1) + hlw), haloCol);
                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(tx, sx), y2 - hlw * 0.5f, Math.Abs(sx - tx), hlw), haloCol);

                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(x1, tx), y1 - lw * 0.5f, Math.Abs(tx - x1), lw), lc);
                            ModUiTheme.DrawSolidRect(new Rect(tx - lw * 0.5f, Math.Min(y1, y2), lw, Math.Abs(y2 - y1) + lw), lc);
                            ModUiTheme.DrawSolidRect(new Rect(Math.Min(tx, sx), y2 - lw * 0.5f, Math.Abs(sx - tx), lw), lc);
                        }
                        ModUiTheme.DrawSolidRect(new Rect(x1 - dotSz * 0.5f, y1 - dotSz * 0.5f, dotSz, dotSz), lc);
                        if (_ttArrowTex != null)
                        {
                            Color prev = GUI.color;
                            GUI.color = lc;
                            GUI.DrawTexture(new Rect(x2 - arrL, y2 - arrH * 0.5f, arrL, arrH), _ttArrowTex);
                            GUI.color = prev;
                        }
                    }
                }

                // 3. Native-style node cards
                string hoverId = "";
                ModTechLayoutNode hoverNode = null;
                ModTechItemInfo hoverItem = null;
                for (int i = 0; i < _ttLayouts.Count; i++)
                {
                    ModTechLayoutNode ln = _ttLayouts[i];
                    ModTechNodeRow n = ln.Row;
                    Rect nr = new Rect(ln.Rect.x * _ttZoom + _ttPan.x, ln.Rect.y * _ttZoom + _ttPan.y, ln.Rect.width * _ttZoom, ln.Rect.height * _ttZoom);
                    if (nr.xMax < -10f || nr.x > localCanvas.width + 10f || nr.yMax < -10f || nr.y > localCanvas.height + 10f) continue;

                    int ord;
                    bool inPlan = orderMap.TryGetValue(n.Id, out ord);
                    bool hov = nr.Contains(mPos);
                    if (hov) { hoverId = n.Id; hoverNode = ln; }

                    // Outer border + glow
                    float bw = (inPlan || hov || n.Active) ? Math.Max(2f, 2.8f * _ttZoom) : 1.2f;
                    Color bdr = n.Active ? ModUiTheme.Acc : (inPlan ? amber : (hov ? Color.white : ModUiTheme.Hex(0xE5E8F0)));
                    ModUiTheme.DrawSolidRect(new Rect(nr.x - bw, nr.y - bw, nr.width + bw * 2f, nr.height + bw * 2f), bdr);
                    ModUiTheme.DrawSolidRect(nr, bayBg);

                    // Plum header + multi-prereq badge + #N/✓ badge
                    float hh = 26f * _ttZoom;
                    Color headCol = n.Active ? headAct : (n.Complete ? headDone : headPlum);
                    ModUiTheme.DrawSolidRect(new Rect(nr.x, nr.y, nr.width, hh), headCol);
                    float rightRes = 6f * _ttZoom;
                    if (inPlan || n.Complete)
                    {
                        float bwB = 29f * _ttZoom;
                        Rect br = new Rect(nr.xMax - bwB - 4f * _ttZoom, nr.y + 3f * _ttZoom, bwB, hh - 6f * _ttZoom);
                        ModUiTheme.DrawSolidRect(br, inPlan ? amber : ModUiTheme.Hex(0x2EAD7A));
                        _ttBadgeStyle.normal.textColor = inPlan ? ModUiTheme.Hex(0x1D1304) : Color.white;
                        GUI.Label(br, inPlan ? ("#" + ord.ToString(CultureInfo.InvariantCulture)) : "✓", _ttBadgeStyle);
                        rightRes += bwB + 4f * _ttZoom;
                    }
                    if (n.RequiredIds.Count >= 2)
                    {
                        float mw = 39f * _ttZoom;
                        Rect mr = new Rect(nr.xMax - rightRes - mw - 2f * _ttZoom, nr.y + 4f * _ttZoom, mw, hh - 8f * _ttZoom);
                        ModUiTheme.DrawSolidRect(new Rect(mr.x - 1f, mr.y - 1f, mr.width + 2f, mr.height + 2f), amber);
                        ModUiTheme.DrawSolidRect(mr, ModUiTheme.Hex(0x4E3510));
                        _ttBadgeStyle.normal.textColor = ModUiTheme.Hex(0xFFDE99);
                        GUI.Label(mr, ModL10n.T(n.RequiredIds.Count + "前置", n.RequiredIds.Count + " req"), _ttBadgeStyle);
                        rightRes += mw + 6f * _ttZoom;
                    }
                    string cardTitle = n.DisplayName();
                    float maxTw = Math.Max(16f, nr.width - rightRes - 8f * _ttZoom);
                    int origFs = _ttTitleStyle.fontSize;
                    if (cardTitle.Length > 18 && maxTw < 190f) _ttTitleStyle.fontSize = Math.Max(7, origFs - 2);
                    else if (cardTitle.Length > 13 && maxTw < 150f) _ttTitleStyle.fontSize = Math.Max(7, origFs - 1);
                    GUI.Label(new Rect(nr.x + 7f * _ttZoom, nr.y, maxTw, hh), cardTitle, _ttTitleStyle);
                    _ttTitleStyle.fontSize = origFs;

                    // Pure native Unity Sprite building icon tiles
                    int totalItems = n.UnlockedItemList.Count > 0 ? n.UnlockedItemList.Count : n.UnlockedItems.Count;
                    int showCount = Math.Min(15, totalItems);
                    for (int u = 0; u < showCount; u++)
                    {
                        ModTechItemInfo mi = u < n.UnlockedItemList.Count ? n.UnlockedItemList[u] : null;
                        int col = u % ln.TileCols;
                        int row = u / ln.TileCols;
                        float tx = nr.x + (10f + col * (ln.TileSize + ln.TileGap)) * _ttZoom;
                        float ty = nr.y + (33f + row * (ln.TileSize + ln.TileGap)) * _ttZoom;
                        float ts = ln.TileSize * _ttZoom;
                        Rect tr = new Rect(tx, ty, ts, ts);
                        bool th = hov && tr.Contains(mPos);
                        if (th && mi != null) hoverItem = mi;
                        ModUiTheme.DrawSolidRect(new Rect(tr.x - 1f, tr.y - 1f, tr.width + 2f, tr.height + 2f), th ? amber : tileBd);
                        ModUiTheme.DrawSolidRect(tr, th ? ModUiTheme.Hex(0xEEF1F7) : tileBg);

                        ModSpriteEntry spEntry = null;
                        if (mi != null && !string.IsNullOrEmpty(mi.Id)) _ttItemSprites.TryGetValue(mi.Id, out spEntry);
                        if (spEntry != null)
                        {
                            float pad = 3f * _ttZoom;
                            DrawUnitySpriteFit(new Rect(tr.x + pad, tr.y + pad, tr.width - pad * 2f, tr.height - pad * 2f), spEntry);
                        }
                        if (mi != null && !string.IsNullOrEmpty(mi.DlcTag))
                        {
                            float ds = 10f * _ttZoom;
                            ModUiTheme.DrawSolidRect(new Rect(tr.xMax - ds, tr.y, ds, ds), ModDlcBadgeColor(mi.DlcTag));
                        }
                    }

                    // Bottom cost bars with current/total and native ResearchType Sprite
                    int cr = Math.Max(1, Math.Min(4, ln.Costs.Count));
                    float barsH = (8f + cr * 16f + (cr - 1) * 2f) * _ttZoom;
                    Rect stripR = new Rect(nr.x, nr.yMax - barsH, nr.width, barsH);
                    ModUiTheme.DrawSolidRect(stripR, barStripBg);
                    float iconSz = 14f * _ttZoom;
                    float barW = Math.Max(20f, nr.width - 14f * _ttZoom - iconSz - 5f * _ttZoom);
                    float barH = 16f * _ttZoom;
                    for (int k = 0; k < ln.Costs.Count && k < 4; k++)
                    {
                        string rk = ln.Costs[k].Key;
                        float cv = ln.Costs[k].Value;
                        float pv = 0f;
                        n.Progress.TryGetValue(rk, out pv);
                        if (n.Complete) pv = cv;
                        float by = stripR.y + (4f + k * 18f) * _ttZoom;
                        Rect barR = new Rect(nr.x + 7f * _ttZoom, by, barW, barH);
                        Color rc = ResolveModCostColor(rk);
                        ModUiTheme.DrawSolidRect(barR, barTrack);
                        float frac = cv > 0.01f ? Math.Max(0f, Math.Min(1f, pv / cv)) : 0f;
                        if (frac > 0.001f) ModUiTheme.DrawSolidRect(new Rect(barR.x, barR.y, barR.width * frac, barR.height), rc);
                        else ModUiTheme.DrawSolidRect(barR, new Color(rc.r, rc.g, rc.b, 0.55f));
                        if (_ttZoom >= 0.42f)
                            GUI.Label(barR, string.Format(CultureInfo.InvariantCulture, "{0:0}/{1:0}", pv, cv), _ttBarStyle);
                        ModSpriteEntry rspr = null;
                        _ttRTypeSprites.TryGetValue(rk, out rspr);
                        Rect ir = new Rect(barR.xMax + 5f * _ttZoom, by + 1f * _ttZoom, iconSz, iconSz);
                        if (rspr != null) DrawUnitySpriteFit(ir, rspr);
                    }
                }

                // Track hovered prereq chain for multi-prereq highlighting
                if (!string.Equals(hoverId, _ttHoverNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    _ttHoverNodeId = hoverId;
                    _ttHoverPrereqs.Clear();
                    if (!string.IsNullOrEmpty(hoverId) && _techGraph != null)
                    {
                        Stack<string> st = new Stack<string>();
                        st.Push(hoverId);
                        while (st.Count > 0)
                        {
                            string cid = st.Pop();
                            if (!_ttHoverPrereqs.Add(cid)) continue;
                            ModTechNodeRow cn;
                            if (_techGraph.ById.TryGetValue(cid, out cn) && cn != null)
                                for (int r = 0; r < cn.RequiredIds.Count; r++) st.Push(cn.RequiredIds[r]);
                        }
                    }
                }

                // Left-click toggle
                if (_ttDragging && ev.type == EventType.MouseUp && ev.button == 0)
                {
                    bool moved = _ttDragMoved;
                    _ttDragging = false;
                    if (!moved && active != null && !string.IsNullOrEmpty(hoverId))
                    {
                        if (active.TechIds.Contains(hoverId)) RemoveModTechWithDependents(active.TechIds, hoverId);
                        else AddModTechWithPrereqs(active.TechIds, hoverId);
                        ModStorage.Save();
                        ev.Use();
                    }
                }

                // Hover tooltip
                if (hoverNode != null)
                {
                    float tw = 310f;
                    string headTxt = hoverItem != null ? hoverItem.Name : (hoverNode.Row.DisplayName() + " (" + hoverNode.Row.Id + ")");
                    string reqLine = "";
                    if (hoverNode.Row.RequiredIds.Count > 0)
                    {
                        List<string> reqNames = new List<string>(hoverNode.Row.RequiredIds.Count);
                        for (int r = 0; r < hoverNode.Row.RequiredIds.Count; r++)
                        {
                            string rid = hoverNode.Row.RequiredIds[r];
                            reqNames.Add(ModTechCatalog.TechName(rid, rid));
                        }
                        reqLine = hoverNode.Row.RequiredIds.Count >= 2
                            ? (ModL10n.F("前置（全部需要，共 {0} 项）：", "Prerequisites (ALL {0} required): ", hoverNode.Row.RequiredIds.Count) + string.Join(" + ", reqNames.ToArray()) + "\n")
                            : (ModL10n.T("前置：", "Prerequisite: ") + reqNames[0] + "\n");
                    }
                    string bodyTxt = hoverItem != null
                        ? (ModL10n.T("所属科技：", "Tech: ") + hoverNode.Row.DisplayName() + "\n" + reqLine + ModL10n.T("左键加入/移除 · 拖动平移 · 滚轮缩放", "Click to toggle · Drag pan · Wheel zoom"))
                        : (reqLine + ModL10n.T("解锁：", "Unlocks: ") + string.Join(" · ", hoverNode.Row.UnlockedItems.ToArray()) + "\n" + ModL10n.T("左键加入/移除 · 拖动平移 · 滚轮缩放", "Click to toggle · Drag pan · Wheel zoom"));
                    float bodyH = _ttTipBodyStyle.CalcHeight(new GUIContent(bodyTxt), tw - 16f);
                    float th = Math.Max(68f, 32f + bodyH);
                    float tx = Math.Min(localCanvas.width - tw - 8f, Math.Max(8f, mPos.x + 14f));
                    float ty = Math.Min(localCanvas.height - th - 8f, Math.Max(8f, mPos.y + 16f));
                    Rect tr = new Rect(tx, ty, tw, th);
                    ModUiTheme.DrawSolidRect(new Rect(tr.x - 1f, tr.y - 1f, tr.width + 2f, tr.height + 2f), amber);
                    ModUiTheme.DrawSolidRect(tr, new Color(0.10f, 0.12f, 0.16f, 0.96f));
                    GUI.Label(new Rect(tx + 8f, ty + 5f, tw - 16f, 20f), headTxt, _ttTipTitleStyle);
                    GUI.Label(new Rect(tx + 8f, ty + 26f, tw - 16f, th - 30f), bodyTxt, _ttTipBodyStyle);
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
                        RemoveModTechWithDependents(active.TechIds, tid); ModStorage.Save(); break;
                    }
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 26f));
        }

        void AddModTechWithPrereqs(List<string> list, string techId)
        {
            HashSet<string> visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddModTechWithPrereqsDfs(list, techId, visiting);
            EnforceModTopologicalOrder(list);
        }

        void AddModTechWithPrereqsDfs(List<string> list, string techId, HashSet<string> visiting)
        {
            if (list.Contains(techId) || visiting.Contains(techId)) return;
            visiting.Add(techId);
            if (_techGraph != null)
            {
                ModTechNodeRow n;
                if (_techGraph.ById.TryGetValue(techId, out n))
                {
                    for (int i = 0; i < n.RequiredIds.Count; i++)
                    {
                        ModTechNodeRow rn;
                        if (_techGraph.ById.TryGetValue(n.RequiredIds[i], out rn) && rn.Complete) continue;
                        AddModTechWithPrereqsDfs(list, n.RequiredIds[i], visiting);
                    }
                }
            }
            if (!list.Contains(techId)) list.Add(techId);
        }

        void RemoveModTechWithDependents(List<string> list, string techId)
        {
            if (list == null || string.IsNullOrEmpty(techId)) return;
            HashSet<string> toRemove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            toRemove.Add(techId);
            if (_techGraph != null)
            {
                bool added = true;
                while (added)
                {
                    added = false;
                    for (int i = 0; i < list.Count; i++)
                    {
                        string pid = list[i];
                        if (toRemove.Contains(pid)) continue;
                        ModTechNodeRow n;
                        if (!_techGraph.ById.TryGetValue(pid, out n) || n == null) continue;
                        for (int r = 0; r < n.RequiredIds.Count; r++)
                        {
                            if (toRemove.Contains(n.RequiredIds[r]))
                            {
                                toRemove.Add(pid);
                                added = true;
                                break;
                            }
                        }
                    }
                }
            }
            for (int i = list.Count - 1; i >= 0; i--)
                if (toRemove.Contains(list[i])) list.RemoveAt(i);
        }

        void EnforceModTopologicalOrder(List<string> list)
        {
            if (_techGraph == null || list == null || list.Count <= 1) return;
            Dictionary<string, int> origIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> unique = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                string id = list[i];
                if (string.IsNullOrEmpty(id) || origIdx.ContainsKey(id)) continue;
                origIdx[id] = unique.Count;
                unique.Add(id);
            }
            int n = unique.Count;
            if (n <= 1) return;

            Dictionary<string, int> inDeg = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<string>> adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                inDeg[unique[i]] = 0;
                adj[unique[i]] = new List<string>();
            }
            for (int i = 0; i < n; i++)
            {
                string id = unique[i];
                ModTechNodeRow node;
                if (!_techGraph.ById.TryGetValue(id, out node) || node == null) continue;
                for (int r = 0; r < node.RequiredIds.Count; r++)
                {
                    string req = node.RequiredIds[r];
                    if (origIdx.ContainsKey(req) && !string.Equals(req, id, StringComparison.OrdinalIgnoreCase))
                    {
                        List<string> nexts = adj[req];
                        bool dup = false;
                        for (int k = 0; k < nexts.Count; k++)
                            if (string.Equals(nexts[k], id, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        if (!dup)
                        {
                            nexts.Add(id);
                            inDeg[id] = inDeg[id] + 1;
                        }
                    }
                }
            }

            List<string> result = new List<string>(n);
            HashSet<string> emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int step = 0; step < n; step++)
            {
                string best = null;
                int bestOrig = int.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    string cand = unique[i];
                    if (emitted.Contains(cand)) continue;
                    if (inDeg[cand] == 0 && origIdx[cand] < bestOrig)
                    {
                        best = cand;
                        bestOrig = origIdx[cand];
                    }
                }
                if (best == null)
                {
                    for (int i = 0; i < n; i++)
                        if (!emitted.Contains(unique[i])) result.Add(unique[i]);
                    break;
                }
                emitted.Add(best);
                result.Add(best);
                List<string> nexts = adj[best];
                for (int k = 0; k < nexts.Count; k++)
                    inDeg[nexts[k]] = inDeg[nexts[k]] - 1;
            }
            list.Clear();
            list.AddRange(result);
        }

        void RefreshTechGraph()
        {
            string p, e;
            if (ExecOk("HELPERCMD TECHGRAPH", out p, out e) && !string.IsNullOrEmpty(p))
            {
                _techGraph = ModTechGraphData.Parse(p);
                ModResearchPlan active = GetCurrentModUiPlan();
                if (active != null && active.TechIds.Count > 1)
                {
                    string before = string.Join(",", active.TechIds.ToArray());
                    EnforceModTopologicalOrder(active.TechIds);
                    if (string.Join(",", active.TechIds.ToArray()) != before) ModStorage.Save();
                }
                RebuildModTechLayout();
                EnsureModTechSprites();
                _ttPan = new Vector2(14f, 14f);
                _ttZoom = 0.68f;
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
