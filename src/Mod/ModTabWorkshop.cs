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

        int _workshopSubTab; // 0=工坊总览&浮窗&镜头 1=研究队列 2=物流&补给 3=打印舱方案&候选重抽
        readonly List<ModTechRow> _techs = new List<ModTechRow>();
        string _techFilter = "";
        Vector2 _techScroll, _workshopScroll, _logiBldScroll, _podScroll, _profileScroll;

        readonly List<ModLogisticsBldRow> _logisticsBuildings = new List<ModLogisticsBldRow>();
        string _logiFilter = "";
        string _noManualStatText = "";
        string _effSupplyStatText = "";
        string _effRefillStr = "30", _effLowStr = "15", _effHystStr = "10", _effBoostStr = "15";

        bool _camOffActive;
        float _camOffX, _camOffY;
        string _camOffStatus = "";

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
                ModL10n.T("浮窗开关 · 收藏 · 镜头", "Overlays · Favorites · Camera"),
                ModL10n.T("研究队列", "Research Queue"),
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

            ModUiTheme.BeginCard(ModL10n.T("固定镜头偏移", "Fixed Camera Offset"));
            GUI.enabled = _inSave;
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("X 偏移:", "X Offset:"), ModUiTheme.SubLabelStyle, GUILayout.Width(58f));
            _camOffX = GUILayout.HorizontalSlider(_camOffX, -20f, 20f, GUILayout.Width(160f));
            GUILayout.Label(_camOffX.ToString("0.0", CultureInfo.InvariantCulture), ModUiTheme.LabelStyle, GUILayout.Width(38f));
            GUILayout.Label(ModL10n.T("Y 偏移:", "Y Offset:"), ModUiTheme.SubLabelStyle, GUILayout.Width(58f));
            _camOffY = GUILayout.HorizontalSlider(_camOffY, -20f, 20f, GUILayout.Width(160f));
            GUILayout.Label(_camOffY.ToString("0.0", CultureInfo.InvariantCulture), ModUiTheme.LabelStyle, GUILayout.Width(38f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("应用镜头偏移", "Apply Offset"), ModUiTheme.AccButtonStyle))
            {
                string p, e;
                string cmd = string.Format(CultureInfo.InvariantCulture, "CAMOFFSET {0:0.##} {1:0.##}", _camOffX, _camOffY);
                if (ExecOk(cmd, out p, out e)) { _camOffActive = true; _camOffStatus = ModL10n.T("已生效", "Active"); Log(ModL10n.T("[完成] 镜头偏移已生效", "[Done] Camera offset applied"), true); }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            if (GUILayout.Button(ModL10n.T("复位归零 (0, 0)", "Reset (0, 0)"), ModUiTheme.ButtonStyle))
            {
                _camOffX = 0f; _camOffY = 0f;
                string p, e;
                ExecOk("CAMOFFSET 0 0", out p, out e);
                _camOffActive = false;
                _camOffStatus = ModL10n.T("已复位", "Reset");
                Log(ModL10n.T("[完成] 镜头偏移已归零", "[Done] Camera offset reset"), true);
            }
            if (!string.IsNullOrEmpty(_camOffStatus))
                GUILayout.Label(_camOffStatus, _camOffActive ? ModUiTheme.BadgeOkStyle : ModUiTheme.SubLabelStyle);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("收藏元素快捷栏（与「物质与喷泉」星标同步）", "Favorite Elements Bar (Synced with World Tab)"));
            GUILayout.BeginHorizontal();
            int idx = 0;
            foreach (string fav in ModStorage.FavoriteElements)
            {
                if (idx > 0 && idx % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                bool sel = string.Equals(_selElemName, fav, StringComparison.OrdinalIgnoreCase);
                if (ModUiTheme.ToggleButton("★ " + fav, sel))
                {
                    SelectElementByNameOrEnum(fav);
                    _tabIndex = 2;
                    _worldSubTab = 0;
                }
                idx++;
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        void SelectElementByNameOrEnum(string key)
        {
            EnsureElementsLoaded();
            for (int i = 0; i < _elements.Count; i++)
            {
                if (string.Equals(_elements[i].Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    _selElemHash = _elements[i].Hash;
                    _selElemName = _elements[i].Name;
                    _selElemState = _elements[i].State;
                    return;
                }
            }
        }

        void DrawWorkshopResearchQueue()
        {
            GUI.enabled = _inSave;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("读取科技树 ({0})", "Load Techs ({0})", _techs.Count), ModUiTheme.AccButtonStyle)) RefreshTechs();
            if (GUILayout.Button(ModL10n.T("清空当前研究队列", "Clear Research Queue"), ModUiTheme.DangerButtonStyle))
            {
                string p, e;
                if (ExecOk("RESETRESEARCH", out p, out e)) Log(ModL10n.T("[完成] 研究队列已重置", "[Done] Research queue cleared"), true);
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.FlexibleSpace();
            _techFilter = ModUiTheme.LabeledInput(ModL10n.T("筛选科技", "Filter"), _techFilter, 56f, 160f);
            GUILayout.EndHorizontal();

            if (_inSave && _techs.Count == 0) RefreshTechs();
            _techScroll = GUILayout.BeginScrollView(_techScroll, GUILayout.Height(400f));
            string kw = (_techFilter ?? "").Trim();
            for (int i = 0; i < _techs.Count; i++)
            {
                ModTechRow t = _techs[i];
                if (kw.Length > 0 && t.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label(t.Id, ModUiTheme.BoldLabelStyle, GUILayout.Width(220f));
                GUILayout.Label(string.IsNullOrEmpty(t.Reqs) ? ModL10n.T("前置：无", "Prereq: None") : (ModL10n.T("前置：", "Prereq: ") + t.Reqs), ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("加入队列", "Queue Tech"), ModUiTheme.ChipOnStyle, GUILayout.Width(96f)))
                {
                    string p, e;
                    if (ExecOk("QUEUETECHID " + t.Id, out p, out e)) Log(ModL10n.T("[完成] 已加入研究队列：", "[Done] Queued tech: ") + t.Id, true);
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled = true;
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

        void RefreshTechs()
        {
            _techs.Clear();
            string p, e;
            if (!ExecOk("TECHLIST", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length >= 1 && !string.IsNullOrEmpty(c[0].Trim()))
                    _techs.Add(new ModTechRow { Id = c[0].Trim(), Reqs = c.Length > 1 ? c[1].Trim() : "" });
            }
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
