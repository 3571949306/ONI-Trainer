using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        // Shared logistics state
        readonly List<ModLogisticsBldRow> _logisticsBuildings = new List<ModLogisticsBldRow>();
        readonly List<string[]> _effRadarRows = new List<string[]>();
        readonly List<string[]> _effEventRows = new List<string[]>();
        readonly List<string[]> _noManualEventRows = new List<string[]>();

        int _effTunedMachines, _effBoostedChores, _effBoostedArms, _effCarryDupes, _effMagicRefills;
        int _effRightTab; // 0=radar, 1=events
        int _effSelRadarIdx;
        int _effRefillConfirmMdId;
        float _effRefillConfirmUntil;
        string _effRefillPctInput = "25";
        string _effUrgentPctInput = "20";
        string _effExclSearch = "";
        float _nextEffRadarAt;
        Vector2 _effRadarScroll, _effEventScroll, _effExclScroll;

        int _nmBlockedChores, _nmCanceledDupes, _nmWhiteSkipped, _nmArms;
        string _nmFilter = "";
        float _nextNmPollAt;
        Vector2 _nmBldScroll, _nmLogScroll;

        // Immigrant reroll state
        bool _podAvailable;
        float _podTime;
        bool _podOpen;
        bool _podDlc3;
        readonly List<ModPodSlotRow> _podSlots = new List<ModPodSlotRow>();
        readonly Dictionary<int, string> _slotModelPref = new Dictionary<int, string>();
        readonly Dictionary<int, string> _slotAptPref = new Dictionary<int, string>();
        Vector2 _podScroll;

        // Dupe profiles editor state
        int _selProfileIdx;
        ModDupeProfile _editProf;
        int _editProfLoadedIdx = -1;
        readonly string[] _profAttrMin = new string[12];
        readonly string[] _profAttrMax = new string[12];
        string _profTraitFilter = "";
        int _profTargetLiveIdx;
        int _profTargetSlotIdx = -1;
        string _profRollPreview = "";
        Vector2 _profListScroll, _profEditorScroll, _profTraitPickScroll;

        // ==================== WIN_EFFSUPPLY (EfficientSupplyForm v2 1:1 Parity) ====================

        void DrawEffSupplyWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("高效补给 · 搬运与自动清扫器优化", "Efficient Supply · Smart Logistics & Magic"),
                ModL10n.T("4 档一键模式 · 缺料雷达 · 库存传送/直接生成补满", "4 One-Click Modes · Shortage Radar · Magic Refill"),
                ModStorage.EffMagicMode > 0, ref _effSupplyShaded, out closed);
            if (closed) { _showEffSupply = false; return; }
            if (_effSupplyShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && Time.unscaledTime >= _nextEffRadarAt)
                RefreshEffRadar();

            // Top status & master switch bar
            GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
            string topStatus = ModStorage.EffSupplyEnabled
                ? ModL10n.F("运行中 · {0} · 扩容 {1} 台 / 急单 {2} 条 / 机械臂 {3} 台",
                    "ACTIVE · {0} · {1} tuned / {2} urgent / {3} arms",
                    ModEffPresetLabel(ModStorage.EffPreset), _effTunedMachines, _effBoostedChores, _effBoostedArms)
                : ModL10n.T("未开启 · 设备按游戏原版逻辑运行", "OFF · Buildings run vanilla delivery logic");
            ModUiTheme.DrawBadge(topStatus, ModStorage.EffSupplyEnabled ? (ModStorage.EffMagicMode > 0 ? 4 : 1) : 0, GUILayout.ExpandWidth(true), GUILayout.Height(28f));
            if (GUILayout.Button(ModL10n.T("开启并应用", "Enable & Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(116f), GUILayout.Height(28f)))
            {
                ModStorage.EffSupplyEnabled = true;
                ModStorage.Save();
                SyncLogisticsToGame(true);
                RefreshEffRadar();
            }
            if (GUILayout.Button(ModL10n.T("停用并还原", "Disable & Restore"), ModUiTheme.DangerButtonStyle, GUILayout.Width(122f), GUILayout.Height(28f)))
            {
                ModStorage.EffSupplyEnabled = false;
                ModStorage.Save();
                SyncLogisticsToGame(true);
                RefreshEffRadar();
            }
            GUILayout.EndHorizontal();

            // 4 One-Click Mode Cards
            GUILayout.BeginHorizontal();
            DrawEffPresetCard("eco", ModL10n.T("原版省跑腿\n原版数值 · 减少零碎搬运", "Eco\nVanilla stats · less trips"), false);
            DrawEffPresetCard("fast", ModL10n.T("高效物流（推荐）\n储量×2 · 负重+800 · 清扫器+2", "Fast (Rec)\nCap×2 · Carry+800 · Arm+2"), false);
            DrawEffPresetCard("super", ModL10n.T("超级后勤\n储量×4 · 负重+2000 · 清扫器+4", "Super\nCap×4 · Carry+2000 · Arm+4"), false);
            DrawEffPresetCard("magic", ModL10n.T("自动传送补料\n全图库存自动传送补满", "Magic Refill\nInstant real-stock teleport"), true);
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            // Split pane
            GUILayout.BeginHorizontal();

            // Left pane: plain-Chinese parameter controls + excluded buildings
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(440f), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.T("通俗参数微调（想改哪里调哪里）", "Plain Settings (No Jargon)"), ModUiTheme.HeaderBarStyle);

            // 2-line dynamic plain summary
            string magSum = ModStorage.EffMagicMode == 2
                ? ModL10n.T("传送补料：库存传送+缺货生成", "Magic: Teleport + Spawn")
                : (ModStorage.EffMagicMode == 1 ? ModL10n.T("传送补料：仅同星库存传送", "Magic: Teleport real stock") : ModL10n.T("传送补料：关闭", "Magic: Off"));
            GUILayout.BeginVertical(ModUiTheme.LogBoxStyle);
            GUILayout.Label(ModL10n.F("设备储量 ×{0} · 余量<{1}% 触发补货 · 复制人负重 +{2} kg\n自动清扫器 +{3} 格 / 抓取 {4}× / 速度 {5:0.#}× · {6}",
                "Cap ×{0} · Refill <{1}% · Carry +{2} kg\nSweeper +{3} / {4}× weight / {5:0.#}× speed · {6}",
                ModStorage.EffCapMult, ModStorage.EffRefillPct, ModStorage.EffCarryBonusKg,
                ModStorage.EffArmRangeBonus, ModStorage.EffArmWeightMult, ModStorage.EffArmSpeedPct / 100f, magSum), ModUiTheme.SubLabelStyle);
            GUILayout.EndVertical();

            bool changed = false;

            // Cap Mult
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("设备储量扩容", "Machine Cap"), ModUiTheme.BoldLabelStyle, GUILayout.Width(88f));
            for (int m = 1; m <= 5; m++)
            {
                if (ModUiTheme.ToggleButton(m + "×", ModStorage.EffCapMult == m, GUILayout.Width(38f)))
                { ModStorage.EffCapMult = m; changed = true; }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            // Refill threshold + Fill full
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("低于此值补货", "Refill Below"), ModUiTheme.SubLabelStyle, GUILayout.Width(88f));
            if (ModUiTheme.DrawNumStepper(ref _effRefillPctInput, 5f, 80f, 5f, "0", 42f))
            {
                int rv; if (int.TryParse(_effRefillPctInput, out rv)) { ModStorage.EffRefillPct = Math.Max(5, Math.Min(80, rv)); changed = true; }
            }
            GUILayout.Label("%", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            bool nextFill = ModUiTheme.DrawCheck(ModStorage.EffFillFull, ModL10n.T("尽量一趟补满", "Fill to full"));
            if (nextFill != ModStorage.EffFillFull) { ModStorage.EffFillFull = nextFill; changed = true; }
            GUILayout.EndHorizontal();

            // Carry weight
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("小人搬运负重", "Carry Bonus"), ModUiTheme.BoldLabelStyle, GUILayout.Width(88f));
            int[] carryOpts = new int[] { 0, 400, 800, 1500, 2000, 4000 };
            for (int i = 0; i < carryOpts.Length; i++)
            {
                string lbl = carryOpts[i] == 0 ? ModL10n.T("原版", "0") : ("+" + carryOpts[i]);
                if (ModUiTheme.ToggleButton(lbl, ModStorage.EffCarryBonusKg == carryOpts[i]))
                { ModStorage.EffCarryBonusKg = carryOpts[i]; changed = true; }
            }
            GUILayout.EndHorizontal();

            // Auto-Sweeper boost
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("清扫臂范围", "Arm Range"), ModUiTheme.SubLabelStyle, GUILayout.Width(80f));
            int[] rOpts = new int[] { 0, 1, 2, 3, 4, 6 };
            for (int i = 0; i < rOpts.Length; i++)
                if (ModUiTheme.ToggleButton("+" + rOpts[i], ModStorage.EffArmRangeBonus == rOpts[i], GUILayout.Width(36f)))
                { ModStorage.EffArmRangeBonus = rOpts[i]; changed = true; }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("抓取/速度", "Wt / Spd"), ModUiTheme.SubLabelStyle, GUILayout.Width(68f));
            int[] wOpts = new int[] { 1, 2, 3, 4, 5 };
            for (int i = 0; i < wOpts.Length; i++)
                if (ModUiTheme.ToggleButton(wOpts[i] + "×", ModStorage.EffArmWeightMult == wOpts[i], GUILayout.Width(38f)))
                { ModStorage.EffArmWeightMult = wOpts[i]; changed = true; }
            GUILayout.Space(6f);
            int[] sOpts = new int[] { 100, 150, 200, 300 };
            for (int i = 0; i < sOpts.Length; i++)
                if (ModUiTheme.ToggleButton((sOpts[i] / 100f).ToString("0.#", CultureInfo.InvariantCulture) + "×", ModStorage.EffArmSpeedPct == sOpts[i], GUILayout.Width(38f)))
                { ModStorage.EffArmSpeedPct = sOpts[i]; changed = true; }
            GUILayout.EndHorizontal();

            // Urgent boost
            GUILayout.BeginHorizontal();
            bool nextUrg = ModUiTheme.DrawCheck(ModStorage.EffUrgentBoost, ModL10n.T("快断料自动插队", "Urgent boost"));
            if (nextUrg != ModStorage.EffUrgentBoost) { ModStorage.EffUrgentBoost = nextUrg; changed = true; }
            if (ModUiTheme.DrawNumStepper(ref _effUrgentPctInput, 5f, 50f, 5f, "0", 38f))
            {
                int uv; if (int.TryParse(_effUrgentPctInput, out uv)) { ModStorage.EffUrgentPct = Math.Max(5, Math.Min(50, uv)); changed = true; }
            }
            GUILayout.Label("%->", ModUiTheme.SubLabelStyle, GUILayout.Width(28f));
            for (int pri = 7; pri <= 9; pri++)
                if (ModUiTheme.ToggleButton("P" + pri, ModStorage.EffUrgentPri == pri, GUILayout.Width(34f)))
                { ModStorage.EffUrgentPri = pri; changed = true; }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            bool nextCrit = ModUiTheme.DrawCheck(ModStorage.EffUrgentCriticalOnly, ModL10n.T("仅发电/供氧/喂食/厕所", "Critical life-support only"));
            if (nextCrit != ModStorage.EffUrgentCriticalOnly) { ModStorage.EffUrgentCriticalOnly = nextCrit; changed = true; }
            bool nextMerge = ModUiTheme.DrawCheck(ModStorage.EffMergeDup, ModL10n.T("合并重复空单", "Merge idle dups"));
            if (nextMerge != ModStorage.EffMergeDup) { ModStorage.EffMergeDup = nextMerge; changed = true; }
            GUILayout.EndHorizontal();

            // Magic refill dropdown buttons
            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("✨ 传送补料", "✨ Magic"), ModUiTheme.BoldLabelStyle, GUILayout.Width(76f));
            if (GUILayout.Button(ModL10n.T("关闭", "Off"), ModStorage.EffMagicMode == 0 ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
            { ModStorage.EffMagicMode = 0; changed = true; }
            if (GUILayout.Button(ModL10n.T("库存传送补满", "Teleport Stock"), ModStorage.EffMagicMode == 1 ? ModUiTheme.MagicButtonStyle : ModUiTheme.ChipOffStyle))
            { ModStorage.EffMagicMode = 1; changed = true; }
            if (GUILayout.Button(ModL10n.T("传送+直接生成", "Teleport+Spawn"), ModStorage.EffMagicMode == 2 ? ModUiTheme.MagicButtonStyle : ModUiTheme.ChipOffStyle))
            { ModStorage.EffMagicMode = 2; changed = true; }
            GUILayout.EndHorizontal();

            if (changed)
            {
                ModStorage.EffPreset = "custom";
                ModStorage.Save();
                if (ModStorage.EffSupplyEnabled) SyncLogisticsToGame(false);
            }

            // Excluded buildings
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.F("排除不干预 ({0})", "Excluded ({0})", ModStorage.EffExcluded.Count), ModUiTheme.HeaderBarStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(ModL10n.T("清空", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(50f)))
            { ModStorage.EffExcluded.Clear(); ModStorage.Save(); if (ModStorage.EffSupplyEnabled) SyncLogisticsToGame(false); }
            GUILayout.EndHorizontal();
            _effExclSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索添加", "Add"), _effExclSearch, 58f, 180f);
            _effExclScroll = GUILayout.BeginScrollView(_effExclScroll, GUILayout.ExpandHeight(true));
            List<ModLogisticsBldRow> bldPool = BuildMergedLogisticsCatalog();
            string ekw = (_effExclSearch ?? "").Trim();
            for (int i = 0; i < bldPool.Count; i++)
            {
                ModLogisticsBldRow b = bldPool[i];
                bool isEx = ModStorage.EffExcluded.Contains(b.PrefabId);
                if (!isEx && ekw.Length == 0) continue;
                if (ekw.Length > 0 && b.DisplayName.IndexOf(ekw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    b.PrefabId.IndexOf(ekw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label(b.DisplayName + " (" + b.PrefabId + ")", ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(isEx ? ModL10n.T("移除", "Rem") : ModL10n.T("排除", "Skip"),
                    isEx ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(52f)))
                {
                    if (isEx) ModStorage.EffExcluded.Remove(b.PrefabId);
                    else ModStorage.EffExcluded.Add(b.PrefabId);
                    ModStorage.Save();
                    if (ModStorage.EffSupplyEnabled) SyncLogisticsToGame(false);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right pane: 4 KPI badges + Live Shortage Radar / Activity Logs
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("扩容 {0}", "Tuned {0}", _effTunedMachines), _effTunedMachines > 0 ? 1 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("插队 {0}", "Urgent {0}", _effBoostedChores), _effBoostedChores > 0 ? 2 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("机械臂 {0}", "Arms {0}", _effBoostedArms), _effBoostedArms > 0 ? 1 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("负重 {0}人", "Carry {0}", _effCarryDupes), _effCarryDupes > 0 ? 1 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("补料 {0}", "Magic {0}", _effMagicRefills), _effMagicRefills > 0 ? 4 : 0);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.F("实时缺料雷达 ({0})", "Shortage Radar ({0})", _effRadarRows.Count), _effRightTab == 0)) _effRightTab = 0;
            if (ModUiTheme.ToggleButton(ModL10n.F("动态日志 ({0})", "Activity Log ({0})", _effEventRows.Count), _effRightTab == 1)) _effRightTab = 1;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("刷新", "Refresh"), ModUiTheme.ChipOffStyle, GUILayout.Width(52f))) RefreshEffRadar();
            if (_effRightTab == 1 && GUILayout.Button(ModL10n.T("清空日志", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(64f)))
            { string p, e; ExecOk("HELPERCMD EFFSUPPLY_CLEARLOG", out p, out e); RefreshEffRadar(); }
            GUILayout.EndHorizontal();

            if (_effRightTab == 0)
            {
                _effRadarScroll = GUILayout.BeginScrollView(_effRadarScroll, GUILayout.ExpandHeight(true));
                for (int ri = 0; ri < _effRadarRows.Count; ri++)
                {
                    string[] row = _effRadarRows[ri];
                    int pct = ParseI(row, 6);
                    int tone = pct <= 10 ? 3 : (pct <= 35 ? 2 : 1);
                    GUILayout.BeginHorizontal();
                    ModUiTheme.DrawBadge(pct + "%", tone, GUILayout.Width(44f));
                    string line = row[2] + " · " + row[3] + " (" + row[4] + "/" + row[5] + "kg) · " + row[9];
                    if (GUILayout.Button(line, _effSelRadarIdx == ri ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                        _effSelRadarIdx = ri;
                    int rx = ParseI(row, 7), ry = ParseI(row, 8), mdId = ParseI(row, 10);
                    if (rx >= 0 && ry >= 0 && GUILayout.Button(ModL10n.T("飞过去", "Go"), ModUiTheme.ChipOffStyle, GUILayout.Width(60f)))
                    {
                        string fp, fe; ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1}", rx, ry), out fp, out fe);
                    }
                    bool confirmRefill = _effRefillConfirmMdId == mdId && Time.unscaledTime < _effRefillConfirmUntil;
                    if (mdId != 0 && GUILayout.Button(confirmRefill ? ModL10n.T("确认生成?", "Confirm spawn?") : ModL10n.T("补满", "Fill"),
                        ModUiTheme.MagicButtonStyle, GUILayout.Width(confirmRefill ? 74f : 48f)))
                    {
                        if (confirmRefill)
                        {
                            _effRefillConfirmMdId = 0;
                            _effRefillConfirmUntil = 0f;
                            DoEffRefillOne(mdId, true, row[2]);
                        }
                        else if (ModStorage.EffMagicMode == 2)
                        {
                            // Mode 2 lets the helper spawn on any REFILLONE; require an explicit second click first.
                            _effRefillConfirmMdId = mdId;
                            _effRefillConfirmUntil = Time.unscaledTime + 6f;
                            Log(ModL10n.T("[确认] 当前为「传送+直接生成」模式：再点一次「确认生成?」才会凭空生成材料；不想生成请先切回「库存传送补满」。",
                                "[Confirm] Spawn mode is ON: click 'Confirm spawn?' again to create material from nothing; switch to 'Teleport Stock' to avoid spawning."), false);
                        }
                        else
                        {
                            DoEffRefillOne(mdId, false, row[2]);
                        }
                    }
                    if (GUILayout.Button(ModL10n.T("跳过", "Skip"), ModUiTheme.ChipOffStyle, GUILayout.Width(44f)))
                    {
                        ModStorage.EffExcluded.Add(row[1]);
                        ModStorage.Save();
                        SyncLogisticsToGame(false);
                        RefreshEffRadar();
                    }
                    GUILayout.EndHorizontal();
                }
                if (_effRadarRows.Count == 0)
                    GUILayout.Label(ModL10n.T("当前没有可监控的补料设备。", "No manual-delivery machines found."), ModUiTheme.SubLabelStyle);
                GUILayout.EndScrollView();
            }
            else
            {
                _effEventScroll = GUILayout.BeginScrollView(_effEventScroll, GUILayout.ExpandHeight(true));
                for (int ei = 0; ei < _effEventRows.Count; ei++)
                {
                    string[] ev = _effEventRows[ei];
                    string txt = ev.Length >= 5
                        ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1} · {2} ({3}) · {4}", ev[0], ev[1], ev[2], ev[3], ev[4])
                        : string.Join(" ", ev);
                    GUILayout.Label(txt, ModUiTheme.SubLabelStyle);
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        void DoEffRefillOne(int mdId, bool allowSpawn, string displayName)
        {
            string rp, re;
            string cmd = string.Format(CultureInfo.InvariantCulture, "HELPERCMD EFFSUPPLY_REFILLONE {0}|{1}", mdId, allowSpawn ? 1 : 0);
            if (ExecOk(cmd, out rp, out re))
            {
                _effRefillConfirmMdId = 0;
                _effRefillConfirmUntil = 0f;
                Log((allowSpawn ? ModL10n.T("[完成] 已直接生成补满 ", "[Done] Spawned refill ") : ModL10n.T("[完成] 已补满 ", "[Done] Refilled ")) + (displayName ?? ""), true);
                RefreshEffRadar();
                return;
            }
            if (!allowSpawn && (re ?? "").IndexOf("no-stock", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _effRefillConfirmMdId = mdId;
                _effRefillConfirmUntil = Time.unscaledTime + 6f;
                Log(ModL10n.T("[确认] 当前星球没有足够的空闲库存。再点一次「确认生成?」将凭空生成并补满该设备；否则保持原样。",
                    "[Confirm] No free stock on this planet. Click 'Confirm spawn?' again to create the material from nothing and refill; otherwise nothing changes."), false);
                RefreshEffRadar();
                return;
            }
            Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(re), true);
        }

        void DrawEffPresetCard(string key, string label, bool purple)
        {
            bool active = string.Equals(ModStorage.EffPreset, key, StringComparison.OrdinalIgnoreCase);
            GUIStyle st = purple
                ? (active ? ModUiTheme.MagicButtonStyle : ModUiTheme.ButtonStyle)
                : (active ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle);
            if (GUILayout.Button(label, st, GUILayout.Height(44f), GUILayout.ExpandWidth(true)))
            {
                ModStorage.ApplyEffPreset(key);
                ModStorage.EffSupplyEnabled = true;
                _effRefillPctInput = ModStorage.EffRefillPct.ToString(CultureInfo.InvariantCulture);
                _effUrgentPctInput = ModStorage.EffUrgentPct.ToString(CultureInfo.InvariantCulture);
                ModStorage.Save();
                SyncLogisticsToGame(true);
                RefreshEffRadar();
            }
        }

        // ==================== WIN_NOMANUAL (NoManualDeliveryForm 1:1 Parity) ====================

        void DrawNoManualWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("禁止人力运送 · 自动清扫器优先", "No Manual Delivery · Auto-Sweeper Only"),
                ModL10n.T("白名单优先级最高 · 紧急/建造/医疗/食物放行", "Allowlist Priority · Urgent/Food Protection"),
                false, ref _noManualShaded, out closed);
            if (closed) { _showNoManual = false; return; }
            if (_noManualShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && Time.unscaledTime >= _nextNmPollAt) RefreshNoManualStatus();

            // Top rules bar
            GUILayout.BeginVertical(ModUiTheme.CardStyle);
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModStorage.NoManualEnabled ? ModL10n.T("运行中", "ACTIVE") : ModL10n.T("未开启", "OFF"),
                ModStorage.NoManualEnabled ? 1 : 0, GUILayout.Width(80f), GUILayout.Height(26f));
            if (ModUiTheme.ToggleButton(ModL10n.T("按列表禁止(推荐)", "By List (Rec)"), !ModStorage.NoManualBlockAll))
            { ModStorage.NoManualBlockAll = false; ModStorage.Save(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("全禁·仅白名单", "Block All Except Allow"), ModStorage.NoManualBlockAll))
            { ModStorage.NoManualBlockAll = true; ModStorage.Save(); }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("保存并应用", "Save & Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(108f)))
            { ModStorage.NoManualEnabled = true; ModStorage.Save(); SyncLogisticsToGame(true); RefreshNoManualStatus(); }
            if (GUILayout.Button(ModL10n.T("停用并恢复", "Disable"), ModUiTheme.DangerButtonStyle, GUILayout.Width(96f)))
            { ModStorage.NoManualEnabled = false; ModStorage.Save(); SyncLogisticsToGame(true); RefreshNoManualStatus(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            bool n1 = ModUiTheme.DrawCheck(ModStorage.NoManualSweeperOnly, ModL10n.T("仅清扫器覆盖才禁手搬", "Only when sweeper covers"));
            bool n2 = ModUiTheme.DrawCheck(ModStorage.NoManualProtectUrgent, ModL10n.T("紧急/建造/医疗/食物放行", "Protect urgent/build/food"));
            bool n3 = ModUiTheme.DrawCheck(ModStorage.NoManualCancelActive, ModL10n.T("中止已在手搬小人", "Cancel active manual"));
            if (n1 != ModStorage.NoManualSweeperOnly || n2 != ModStorage.NoManualProtectUrgent || n3 != ModStorage.NoManualCancelActive)
            {
                ModStorage.NoManualSweeperOnly = n1;
                ModStorage.NoManualProtectUrgent = n2;
                ModStorage.NoManualCancelActive = n3;
                ModStorage.Save();
                if (ModStorage.NoManualEnabled) SyncLogisticsToGame(false);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();

            // Left pane: building rules
            List<ModLogisticsBldRow> blds = BuildMergedLogisticsCatalog();
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(452f), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            _nmFilter = ModUiTheme.LabeledInput(ModL10n.T("筛选", "Filter"), _nmFilter, 40f, 180f);
            if (GUILayout.Button(ModL10n.T("刷新存档建筑", "Scan Save"), ModUiTheme.ButtonStyle, GUILayout.Width(104f))) RefreshLogisticsBuildings();
            if (GUILayout.Button(ModL10n.T("一键臂覆禁搬", "Block Swept"), ModUiTheme.ChipOnStyle, GUILayout.Width(96f)))
            {
                int added = 0;
                for (int i = 0; i < _logisticsBuildings.Count; i++)
                {
                    ModLogisticsBldRow lb = _logisticsBuildings[i];
                    if (lb.ArmCovered > 0 && !ModStorage.NoManualWhitelist.Contains(lb.PrefabId))
                    {
                        if (ModStorage.NoManualBlocked.Add(lb.PrefabId)) added++;
                    }
                }
                ModStorage.Save();
                if (ModStorage.NoManualEnabled) SyncLogisticsToGame(false);
                Log(ModL10n.F("[完成] 已将 {0} 类清扫器覆盖建筑设为禁手搬", "[Done] Blocked {0} sweeper-covered building types", added), true);
            }
            GUILayout.EndHorizontal();

            _nmBldScroll = GUILayout.BeginScrollView(_nmBldScroll, GUILayout.ExpandHeight(true));
            string nkw = (_nmFilter ?? "").Trim();
            for (int i = 0; i < blds.Count; i++)
            {
                ModLogisticsBldRow b = blds[i];
                if (nkw.Length > 0 && b.DisplayName.IndexOf(nkw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    b.PrefabId.IndexOf(nkw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool blk = ModStorage.NoManualBlocked.Contains(b.PrefabId);
                bool wht = ModStorage.NoManualWhitelist.Contains(b.PrefabId);
                GUILayout.BeginHorizontal();
                string st = wht ? ModL10n.T("[白名单]", "[Allow]") : (blk ? ModL10n.T("[禁搬]", "[Block]") : ModL10n.T("[默认]", "[Def]"));
                Color prev = GUI.color;
                if (wht) GUI.color = ModUiTheme.Acc;
                else if (blk) GUI.color = ModUiTheme.Err;
                string lbl = b.Count > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} {1} ({2}台/臂{3})", st, b.DisplayName, b.Count, b.ArmCovered)
                    : (st + " " + b.DisplayName);
                GUILayout.Label(lbl, ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                GUI.color = prev;
                if (GUILayout.Button(ModL10n.T("禁搬", "Block"), blk ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                { ModStorage.NoManualBlocked.Add(b.PrefabId); ModStorage.NoManualWhitelist.Remove(b.PrefabId); ModStorage.Save(); if (ModStorage.NoManualEnabled) SyncLogisticsToGame(false); }
                if (GUILayout.Button(ModL10n.T("白名", "Allow"), wht ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
                { ModStorage.NoManualWhitelist.Add(b.PrefabId); ModStorage.NoManualBlocked.Remove(b.PrefabId); ModStorage.Save(); if (ModStorage.NoManualEnabled) SyncLogisticsToGame(false); }
                if (GUILayout.Button(ModL10n.T("默认", "Def"), (!blk && !wht) ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(44f)))
                { ModStorage.NoManualBlocked.Remove(b.PrefabId); ModStorage.NoManualWhitelist.Remove(b.PrefabId); ModStorage.Save(); if (ModStorage.NoManualEnabled) SyncLogisticsToGame(false); }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right pane: KPI badges + event log
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("拦截 {0}", "Block {0}", _nmBlockedChores), _nmBlockedChores > 0 ? 1 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("打断 {0}", "Cancel {0}", _nmCanceledDupes), _nmCanceledDupes > 0 ? 2 : 0);
            ModUiTheme.DrawBadge(ModL10n.F("白名放行 {0}", "Allow {0}", _nmWhiteSkipped), 0);
            ModUiTheme.DrawBadge(ModL10n.F("运行臂 {0}", "Arms {0}", _nmArms), _nmArms > 0 ? 1 : 0);
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.F("实时拦截记录 ({0})", "Live Events ({0})", _noManualEventRows.Count), ModUiTheme.HeaderBarStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(ModL10n.T("刷新", "Sync"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f))) RefreshNoManualStatus();
            if (GUILayout.Button(ModL10n.T("清空", "Clear"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
            { string p, e; ExecOk("HELPERCMD NOMANUAL_CLEARLOG", out p, out e); RefreshNoManualStatus(); }
            GUILayout.EndHorizontal();
            _nmLogScroll = GUILayout.BeginScrollView(_nmLogScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _noManualEventRows.Count; i++)
            {
                string[] ev = _noManualEventRows[i];
                GUILayout.Label(ev.Length >= 4
                    ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2}) · {3}", ev[0], ev[1], ev[2], ev[3])
                    : string.Join(" ", ev), ModUiTheme.SubLabelStyle);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        List<ModLogisticsBldRow> BuildMergedLogisticsCatalog()
        {
            List<ModLogisticsBldRow> outList = new List<ModLogisticsBldRow>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _logisticsBuildings.Count; i++)
            {
                ModLogisticsBldRow live = _logisticsBuildings[i];
                if (seen.Add(live.PrefabId)) outList.Add(live);
            }
            for (int i = 0; i < ModStorage.PresetLogisticsBuildings.Length; i++)
            {
                ModPresetBuilding pb = ModStorage.PresetLogisticsBuildings[i];
                if (seen.Add(pb.PrefabId))
                    outList.Add(new ModLogisticsBldRow { PrefabId = pb.PrefabId, DisplayName = pb.DisplayName });
            }
            return outList;
        }

        // ==================== WIN_IMMREROLL (ImmigrantsRerollForm 1:1 Parity) ====================

        void DrawImmRerollWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("移民候选重抽（三步隔离：预览 → 重抽 → 确认替换）", "Immigrant Reroll (Preview -> Reroll -> Commit)"),
                ModL10n.T("满意后再写入游戏，支持仿生人与保底兴趣", "Staged safely before commit · Bionic & interest lock"),
                false, ref _immRerollShaded, out closed);
            if (closed) { _showImmReroll = false; return; }
            if (_immRerollShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _skillGroups.Count == 0) EnsureSkillGroupsLoaded();

            int stagedCnt = 0;
            for (int i = 0; i < _podSlots.Count; i++) if (!_podSlots[i].IsPackage && _podSlots[i].IsStaged) stagedCnt++;

            GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
            string podSt = _podAvailable
                ? ModL10n.T("打印舱：可打印", "Pod: Ready")
                : ModL10n.F("冷却中：{0:0.#} 秒", "Cooldown: {0:0.#}s", _podTime);
            ModUiTheme.DrawBadge(podSt, _podAvailable ? 1 : 2, GUILayout.Width(148f), GUILayout.Height(26f));
            if (GUILayout.Button(ModL10n.T("立即激活打印舱", "Activate Pod"), ModUiTheme.ButtonStyle, GUILayout.Width(120f)))
            { DoPrintPodNow(); RefreshImmigrantState(); }
            if (GUILayout.Button(ModL10n.T("刷新候选", "Refresh Slots"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                RefreshImmigrantState();
            if (GUILayout.Button(ModL10n.T("管理预设方案…", "Pod Presets…"), ModUiTheme.ChipOffStyle, GUILayout.Width(112f)))
                OpenFloatingWindow(WIN_DUPEPROFILES);
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(ModL10n.F("{0} 槽 · {1} 待确认", "{0} slots · {1} staged", _podSlots.Count, stagedCnt),
                stagedCnt > 0 ? 2 : 0, GUILayout.Width(156f), GUILayout.Height(26f));
            GUILayout.EndHorizontal();

            if (!_podOpen || _podSlots.Count == 0)
            {
                GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandHeight(true));
                GUILayout.Label(ModL10n.T("请先在游戏中点击打印舱打开选人界面，然后点击上方「刷新候选」。",
                    "Open the Printing Pod chooser in-game first, then click 'Refresh Slots'."), ModUiTheme.SubLabelStyle);
                GUILayout.EndVertical();
                GUI.enabled = true;
                return;
            }

            ModDupeProfile defProf = FindDefaultProfile();
            _podScroll = GUILayout.BeginScrollView(_podScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _podSlots.Count; i++)
            {
                ModPodSlotRow s = _podSlots[i];
                GUILayout.BeginVertical(ModUiTheme.CardStyle);
                GUILayout.BeginHorizontal();
                string slotHead = ModL10n.F("槽位 {0}", "Slot {0}", s.Index + 1) +
                    (s.IsPackage ? ModL10n.T(" · [补给包] ", " · [Care Package] ") : (s.IsBionic ? ModL10n.T(" · [仿生复制人] ", " · [Bionic] ") : ModL10n.T(" · [普通复制人] ", " · [Duplicant] "))) + s.Title;
                GUILayout.Label(slotHead, ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                if (s.IsStaged) ModUiTheme.DrawBadge(ModL10n.T("暂存预览 · 未写入", "Staged Preview"), 2, GUILayout.Width(134f));
                GUILayout.EndHorizontal();

                if (s.IsPackage)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(ModL10n.T("内容：", "Item: ") + s.Title + " × " + s.QtyText, ModUiTheme.LabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(ModL10n.T("重抽补给", "Reroll Pkg"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                    {
                        string p, e;
                        if (ExecOk("HELPERCMD IMMIGRANT_RESHUFFLE_PKG " + s.Index, out p, out e)) RefreshImmigrantState();
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    GUILayout.EndHorizontal();
                }
                else
                {
                    GUILayout.Label(ModL10n.T("属性：", "Attrs: ") + s.AttrsSummary, ModUiTheme.SubLabelStyle);
                    GUILayout.Label(ModL10n.T("兴趣：", "Interests: ") + (string.IsNullOrEmpty(s.AptSummary) ? ModL10n.T("无", "None") : s.AptSummary), ModUiTheme.LabelStyle);
                    GUILayout.Label(ModL10n.T("特质：", "Traits: ") + (string.IsNullOrEmpty(s.TraitSummary) ? ModL10n.T("无", "None") : s.TraitSummary) +
                        (string.IsNullOrEmpty(s.ReactionSummary) ? "" : ("   |   " + s.ReactionSummary)), ModUiTheme.SubLabelStyle);

                    string mPref; if (!_slotModelPref.TryGetValue(s.Index, out mPref)) mPref = "auto";
                    string aPref; if (!_slotAptPref.TryGetValue(s.Index, out aPref)) aPref = "-";
                    GUILayout.BeginHorizontal();
                    if (ModUiTheme.ToggleButton(ModL10n.T("自动", "Auto"), mPref == "auto", GUILayout.Width(48f))) _slotModelPref[s.Index] = "auto";
                    if (ModUiTheme.ToggleButton(ModL10n.T("普通", "Std"), mPref == "standard", GUILayout.Width(48f))) _slotModelPref[s.Index] = "standard";
                    if (_podDlc3 && ModUiTheme.ToggleButton(ModL10n.T("仿生", "Bio"), mPref == "bionic", GUILayout.Width(48f))) _slotModelPref[s.Index] = "bionic";
                    if (GUILayout.Button(ModL10n.T("兴趣:", "Int:") + (aPref == "-" ? ModL10n.T("随机", "Any") : FindSkillGroupName(aPref)) + " ↻", ModUiTheme.ChipOffStyle, GUILayout.Width(116f)))
                        _slotAptPref[s.Index] = CycleSkillGroupId(aPref);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(ModL10n.T("重抽预览", "Reroll"), ModUiTheme.ButtonStyle, GUILayout.Width(84f)))
                    {
                        string p, e;
                        if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD IMMIGRANT_REROLL_PREVIEW {0} {1} {2}", s.Index, mPref, aPref), out p, out e))
                            RefreshImmigrantState();
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    if (defProf != null && GUILayout.Button(ModL10n.T("套用默认方案", "Apply Default"), ModUiTheme.ChipOnStyle, GUILayout.Width(100f)))
                    {
                        string p, e;
                        if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD IMMIGRANT_APPLY_PROFILE {0} 1 {1}", s.Index, defProf.RollPayloadBase64(_modRng)), out p, out e))
                        { Log(ModL10n.F("[完成] 方案「{0}」已套用至槽位 {1}", "[Done] Applied '{0}' to slot {1}", ModL10n.ProfileDisplayName(defProf.Name), s.Index + 1), true); RefreshImmigrantState(); }
                        else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                    }
                    if (s.IsStaged && GUILayout.Button(ModL10n.T("放弃", "Drop"), ModUiTheme.DangerButtonStyle, GUILayout.Width(48f)))
                    { string p, e; ExecOk("HELPERCMD IMMIGRANT_DISCARD " + s.Index, out p, out e); RefreshImmigrantState(); }
                    if (s.IsStaged && GUILayout.Button(ModL10n.T("确认替换", "Commit"), ModUiTheme.AccButtonStyle, GUILayout.Width(84f)))
                    { string p, e; if (ExecOk("HELPERCMD IMMIGRANT_COMMIT " + s.Index, out p, out e)) RefreshImmigrantState(); }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();

            // Bottom batch bar
            GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
            if (GUILayout.Button(ModL10n.T("全部重抽预览", "Reroll All"), ModUiTheme.ButtonStyle, GUILayout.Width(116f)))
            {
                for (int i = 0; i < _podSlots.Count; i++)
                {
                    ModPodSlotRow s = _podSlots[i];
                    if (s.IsPackage) continue;
                    string mp; if (!_slotModelPref.TryGetValue(s.Index, out mp)) mp = "auto";
                    string ap; if (!_slotAptPref.TryGetValue(s.Index, out ap)) ap = "-";
                    string p, e;
                    ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD IMMIGRANT_REROLL_PREVIEW {0} {1} {2}", s.Index, mp, ap), out p, out e);
                }
                RefreshImmigrantState();
            }
            if (GUILayout.Button(ModL10n.T("放弃全部暂存", "Discard All"), ModUiTheme.DangerButtonStyle, GUILayout.Width(112f)))
            { string p, e; ExecOk("HELPERCMD IMMIGRANT_DISCARD ALL", out p, out e); RefreshImmigrantState(); }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("确认全部替换到游戏", "Commit All to Game"), ModUiTheme.AccButtonStyle, GUILayout.Width(168f), GUILayout.Height(28f)))
            { string p, e; if (ExecOk("HELPERCMD IMMIGRANT_COMMIT ALL", out p, out e)) { Log(ModL10n.T("[完成] 已替换全部暂存候选", "[Done] Committed all staged candidates"), true); RefreshImmigrantState(); } }
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        string FindSkillGroupName(string id)
        {
            for (int i = 0; i < _skillGroups.Count; i++)
                if (string.Equals(_skillGroups[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _skillGroups[i].Name;
            return id;
        }

        string CycleSkillGroupId(string cur)
        {
            List<string> ids = new List<string>();
            ids.Add("-");
            for (int i = 0; i < _skillGroups.Count; i++)
                if (_skillGroups[i].AllowApt) ids.Add(_skillGroups[i].Id);
            int idx = 0;
            for (int i = 0; i < ids.Count; i++)
                if (string.Equals(ids[i], cur, StringComparison.OrdinalIgnoreCase)) { idx = (i + 1) % ids.Count; break; }
            return ids[idx];
        }

        // ==================== WIN_DUPEPROFILES (DupeProfilesForm 1:1 Parity) ====================

        void LoadProfileIntoEditor(int idx)
        {
            if (idx < 0 || idx >= ModStorage.Profiles.Count) return;
            _selProfileIdx = idx;
            _editProfLoadedIdx = idx;
            _editProf = ModStorage.Profiles[idx].Clone();
            for (int i = 0; i < 12; i++)
            {
                string aid = ModStorage.DupeAttrDefs[i, 0];
                int lo = 0, hi = 0;
                _editProf.Attrs.TryGetValue(aid, out lo);
                if (!_editProf.AttrMax.TryGetValue(aid, out hi)) hi = lo;
                _profAttrMin[i] = lo.ToString(CultureInfo.InvariantCulture);
                _profAttrMax[i] = hi.ToString(CultureInfo.InvariantCulture);
            }
        }

        void FlushEditorIntoProfile()
        {
            if (_editProf == null || _editProfLoadedIdx < 0 || _editProfLoadedIdx >= ModStorage.Profiles.Count) return;
            for (int i = 0; i < 12; i++)
            {
                string aid = ModStorage.DupeAttrDefs[i, 0];
                int lo, hi;
                if (!int.TryParse(_profAttrMin[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out lo)) lo = 0;
                if (!int.TryParse(_profAttrMax[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out hi)) hi = lo;
                lo = Math.Max(0, Math.Min(99, lo));
                hi = Math.Max(0, Math.Min(99, hi));
                _editProf.Attrs[aid] = lo;
                _editProf.AttrMax[aid] = hi;
            }
            string oldName = ModStorage.Profiles[_editProfLoadedIdx].Name;
            bool wasDefault = string.Equals(oldName, ModStorage.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
            ModStorage.Profiles[_editProfLoadedIdx] = _editProf.Clone();
            if (wasDefault && !string.Equals(oldName, _editProf.Name, StringComparison.Ordinal))
                ModStorage.DefaultProfileName = _editProf.Name;
            ModStorage.Save();
        }

        static bool ListContainsIgnoreCase(List<string> list, string val)
        {
            if (list == null || string.IsNullOrEmpty(val)) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], val, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void ListRemoveIgnoreCase(List<string> list, string val)
        {
            if (list == null || string.IsNullOrEmpty(val)) return;
            for (int i = list.Count - 1; i >= 0; i--)
                if (string.Equals(list[i], val, StringComparison.OrdinalIgnoreCase)) list.RemoveAt(i);
        }

        string CycleTraitByCategory(string category, string curId)
        {
            List<string> ids = new List<string>();
            ids.Add("");
            for (int i = 0; i < _traitCatalog.Count; i++)
            {
                if (string.Equals(_traitCatalog[i].Category, category, StringComparison.Ordinal))
                    ids.Add(_traitCatalog[i].Id);
            }
            int idx = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                if (string.Equals(ids[i], curId ?? "", StringComparison.OrdinalIgnoreCase))
                {
                    idx = (i + 1) % ids.Count;
                    break;
                }
            }
            return ids[idx];
        }

        string FindTraitDisplayName(string tid)
        {
            if (string.IsNullOrEmpty(tid)) return ModL10n.T("系统随机", "Random");
            for (int i = 0; i < _traitCatalog.Count; i++)
                if (string.Equals(_traitCatalog[i].Id, tid, StringComparison.OrdinalIgnoreCase))
                    return _traitCatalog[i].Name;
            return tid;
        }

        void DrawDupeProfilesWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("打印舱方案 · 自定义小人模板", "Printing Pod Presets · Duplicant Templates"),
                ModL10n.T("12 属性固定或随机范围 · 兴趣特质 · 自动套用", "Fixed or Min-Max Attrs · Interests & Traits · Auto-Apply"),
                false, ref _dupeProfilesShaded, out closed);
            if (closed) { _showDupeProfiles = false; return; }
            if (_dupeProfilesShaded) return;

            if (_skillGroups.Count == 0 || (_inSave && !_catalogTriedInSave && !_skillGroupsFromGame))
                EnsureSkillGroupsLoaded();
            if (_traitCatalog.Count == 0 || (_inSave && !_catalogTriedInSave && !_traitCatalogFromGame))
                RefreshTraitCatalog();
            if (_inSave && !_catalogTriedInSave && !_traitRulesFromGame)
                RefreshTraitRules();
            if (_inSave)
                _catalogTriedInSave = true;
            if (_inSave && _dupesFull.Count == 0) RefreshDupesFull();
            if (_editProf == null || _editProfLoadedIdx < 0 || _editProfLoadedIdx >= ModStorage.Profiles.Count)
                LoadProfileIntoEditor(Math.Max(0, Math.Min(_selProfileIdx, ModStorage.Profiles.Count - 1)));

            // Top bar: default preset + auto-apply
            GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
            bool nextAuto = ModUiTheme.DrawCheck(ModStorage.ProfileAutoApply, ModL10n.T("打开打印舱时自动套用默认方案（槽位1）", "Auto-apply default preset when Pod opens"));
            if (nextAuto != ModStorage.ProfileAutoApply) { ModStorage.ProfileAutoApply = nextAuto; ModStorage.Save(); }
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(ModStorage.ProfileAutoApply
                ? ModL10n.T("自动：", "Auto: ") + ModL10n.ProfileDisplayName(ModStorage.DefaultProfileName)
                : ModL10n.T("手动套用", "Manual Apply"),
                ModStorage.ProfileAutoApply ? 1 : 0, GUILayout.Width(210f));
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();

            // Left: saved profile list
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(234f), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.F("已保存方案 ({0})", "Saved Presets ({0})", ModStorage.Profiles.Count), ModUiTheme.HeaderBarStyle);
            _profListScroll = GUILayout.BeginScrollView(_profListScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < ModStorage.Profiles.Count; i++)
            {
                ModDupeProfile p = ModStorage.Profiles[i];
                bool isDef = string.Equals(p.Name, ModStorage.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
                bool isSel = (i == _selProfileIdx);
                if (GUILayout.Button((isDef ? "★ " : "") + ModL10n.ProfileDisplayName(p.Name), isSel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    LoadProfileIntoEditor(i);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("新建", "New"), ModUiTheme.ButtonStyle))
            {
                ModDupeProfile np = new ModDupeProfile { Name = ModL10n.T("新方案", "New Preset") + " " + (ModStorage.Profiles.Count + 1), Model = "standard" };
                for (int i = 0; i < 12; i++) { np.Attrs[ModStorage.DupeAttrDefs[i, 0]] = 10; np.AttrMax[ModStorage.DupeAttrDefs[i, 0]] = 14; }
                ModStorage.Profiles.Add(np); ModStorage.Save(); LoadProfileIntoEditor(ModStorage.Profiles.Count - 1);
            }
            if (GUILayout.Button(ModL10n.T("复制", "Copy"), ModUiTheme.ButtonStyle) && _editProf != null)
            {
                ModDupeProfile cp = _editProf.Clone(); cp.Name += " 2";
                ModStorage.Profiles.Add(cp); ModStorage.Save(); LoadProfileIntoEditor(ModStorage.Profiles.Count - 1);
            }
            if (GUILayout.Button(ModL10n.T("删除", "Del"), ModUiTheme.DangerButtonStyle) && ModStorage.Profiles.Count > 1)
            {
                string removedName = ModStorage.Profiles[_selProfileIdx].Name;
                bool removedDefault = string.Equals(removedName, ModStorage.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
                ModStorage.Profiles.RemoveAt(_selProfileIdx);
                if (removedDefault && ModStorage.Profiles.Count > 0)
                    ModStorage.DefaultProfileName = ModStorage.Profiles[0].Name;
                ModStorage.Save(); LoadProfileIntoEditor(Math.Max(0, _selProfileIdx - 1));
            }
            GUILayout.EndHorizontal();
            if (_editProf != null && GUILayout.Button(ModL10n.T("★ 设为默认方案", "★ Set as Default"), ModUiTheme.ChipOffStyle))
            {
                FlushEditorIntoProfile();
                ModStorage.DefaultProfileName = _editProf.Name;
                ModStorage.Save();
                Log(ModL10n.T("[完成] 默认方案已设为：", "[Done] Default preset set: ") + _editProf.Name, true);
            }
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right: template editor
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (_editProf != null)
            {
                _profEditorScroll = GUILayout.BeginScrollView(_profEditorScroll, GUILayout.ExpandHeight(true));
                GUILayout.BeginHorizontal();
                _editProf.Name = ModUiTheme.LabeledInput(ModL10n.T("方案名", "Name"), _editProf.Name, 48f, 150f);
                if (ModUiTheme.ToggleButton(ModL10n.T("普通", "Std"), _editProf.Model != "bionic", GUILayout.Width(52f))) _editProf.Model = "standard";
                if (ModUiTheme.ToggleButton(ModL10n.T("仿生", "Bionic"), _editProf.Model == "bionic", GUILayout.Width(56f))) _editProf.Model = "bionic";
                _editProf.UseRange = ModUiTheme.DrawCheck(_editProf.UseRange, ModL10n.T("随机范围(Min~Max)", "Range(Min~Max)"));
                if (GUILayout.Button(ModL10n.T("🎲 试投", "Roll"), ModUiTheme.ChipOffStyle, GUILayout.Width(62f)))
                {
                    List<string> rParts = new List<string>();
                    for (int i = 0; i < 4; i++)
                    {
                        int lo = 0, hi = 0;
                        int.TryParse(_profAttrMin[i], out lo); int.TryParse(_profAttrMax[i], out hi);
                        if (hi < lo) hi = lo;
                        int v = _editProf.UseRange ? _modRng.Next(lo, hi + 1) : lo;
                        rParts.Add(ModL10n.AttrName(ModStorage.DupeAttrDefs[i, 0]) + ":" + v);
                    }
                    _profRollPreview = string.Join(" · ", rParts.ToArray()) + " ...";
                }
                GUILayout.EndHorizontal();

                if (!string.IsNullOrEmpty(_profRollPreview))
                    GUILayout.Label(ModL10n.T("试投样本：", "Roll sample: ") + _profRollPreview, ModUiTheme.SubLabelStyle);

                GUILayout.Space(4f);
                // 2-column 12-attribute editor
                for (int row = 0; row < 6; row++)
                {
                    GUILayout.BeginHorizontal();
                    for (int col = 0; col < 2; col++)
                    {
                        int idx = row * 2 + col;
                        GUILayout.Label(ModL10n.AttrName(ModStorage.DupeAttrDefs[idx, 0]), ModUiTheme.BoldLabelStyle, GUILayout.Width(44f));
                        if (_editProf.UseRange)
                        {
                            _profAttrMin[idx] = GUILayout.TextField(_profAttrMin[idx] ?? "0", ModUiTheme.TextFieldStyle, GUILayout.Width(36f));
                            GUILayout.Label("~", ModUiTheme.SubLabelStyle, GUILayout.Width(12f));
                            _profAttrMax[idx] = GUILayout.TextField(_profAttrMax[idx] ?? "0", ModUiTheme.TextFieldStyle, GUILayout.Width(36f));
                        }
                        else
                        {
                            ModUiTheme.DrawNumStepper(ref _profAttrMin[idx], 0f, 99f, 1f, "0", 40f);
                        }
                        if (col == 0) GUILayout.Space(16f);
                    }
                    GUILayout.EndHorizontal();
                }

                // Interests chips
                GUILayout.Space(4f);
                GUILayout.Label(ModL10n.T("技能兴趣（点击开关）", "Interests (click to toggle)"), ModUiTheme.SubLabelStyle);
                GUILayout.BeginHorizontal();
                int aptCol = 0;
                for (int i = 0; i < _skillGroups.Count; i++)
                {
                    ModSkillGroupItem sg = _skillGroups[i];
                    if (!sg.AllowApt) continue;
                    if (aptCol > 0 && aptCol % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                    bool on = ListContainsIgnoreCase(_editProf.Aptitudes, sg.Id);
                    if (ModUiTheme.ToggleButton(sg.Name, on, GUILayout.Width(96f)))
                    {
                        if (on) ListRemoveIgnoreCase(_editProf.Aptitudes, sg.Id);
                        else _editProf.Aptitudes.Add(sg.Id);
                    }
                    aptCol++;
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();

                // Stress & Joy reaction selectors
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("压力反应", "Stress"), ModUiTheme.SubLabelStyle, GUILayout.Width(56f));
                if (GUILayout.Button(FindTraitDisplayName(_editProf.StressTrait) + " ↻", ModUiTheme.ChipOffStyle, GUILayout.Width(164f)))
                    _editProf.StressTrait = CycleTraitByCategory("压力反应", _editProf.StressTrait);
                GUILayout.Space(10f);
                GUILayout.Label(ModL10n.T("愉悦反应", "Joy"), ModUiTheme.SubLabelStyle, GUILayout.Width(56f));
                if (GUILayout.Button(FindTraitDisplayName(_editProf.JoyTrait) + " ↻", ModUiTheme.ChipOffStyle, GUILayout.Width(164f)))
                    _editProf.JoyTrait = CycleTraitByCategory("愉悦反应", _editProf.JoyTrait);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();

                // Traits selector (excluding Stress/Joy reactions)
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label(ModL10n.T("特质：", "Traits:"), ModUiTheme.SubLabelStyle, GUILayout.Width(46f));
                _profTraitFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Find"), _profTraitFilter, 36f, 120f);
                GUILayout.Label(string.Join(", ", _editProf.Traits.ToArray()), ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();

                _profTraitPickScroll = GUILayout.BeginScrollView(_profTraitPickScroll, GUILayout.Height(104f));
                string pkw = (_profTraitFilter ?? "").Trim();
                for (int i = 0; i < _traitCatalog.Count; i++)
                {
                    DupeTraitItem tc = _traitCatalog[i];
                    if (string.Equals(tc.Category, "压力反应", StringComparison.Ordinal) ||
                        string.Equals(tc.Category, "愉悦反应", StringComparison.Ordinal)) continue;
                    if (pkw.Length > 0 && tc.Name.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0 &&
                        tc.Id.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool has = ListContainsIgnoreCase(_editProf.Traits, tc.Id);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((tc.Positive ? "[+] " : "[-] ") + tc.Name + " (" + tc.Category + ")", ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(has ? ModL10n.T("移除", "Rem") : ModL10n.T("加入", "Add"),
                        has ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(50f)))
                    {
                        if (has) ListRemoveIgnoreCase(_editProf.Traits, tc.Id);
                        else _editProf.Traits.Add(tc.Id);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                GUILayout.EndScrollView();

                // Bottom save & apply bar
                GUILayout.Space(4f);
                if (!_inSave)
                {
                    GUILayout.Label(ModL10n.T(
                        "主菜单/离线编辑模式：可自由新建、编辑与保存方案，进入存档并打开打印舱后即可自动或手动套用。",
                        "Main menu / offline edit mode: create, edit & save presets freely. Apply automatically or manually once a save and Pod are open."),
                        ModUiTheme.SubLabelStyle);
                }
                else
                {
                    GUILayout.Label(ModL10n.T(
                        "提示：「写入打印舱」需先激活打印舱并点开游戏内选人界面（也可勾选上方「打开打印舱时自动套用」）。",
                        "Tip: 'Write Pod' requires an active Printing Pod with its selection screen open (or enable Auto-apply above)."),
                        ModUiTheme.SubLabelStyle);
                }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModL10n.T("保存修改", "Save Preset"), ModUiTheme.AccButtonStyle, GUILayout.Width(96f)))
                { FlushEditorIntoProfile(); Log(ModL10n.T("[完成] 方案已保存", "[Done] Preset saved"), true); }

                GUI.enabled = _inSave;
                string liveNm = (_dupesFull.Count > 0 && _profTargetLiveIdx < _dupesFull.Count) ? _dupesFull[_profTargetLiveIdx].Name : ModL10n.T("无复制人", "None");
                if (GUILayout.Button(liveNm + " ↻", ModUiTheme.ChipOffStyle, GUILayout.Width(92f)) && _dupesFull.Count > 0)
                    _profTargetLiveIdx = (_profTargetLiveIdx + 1) % _dupesFull.Count;
                if (GUILayout.Button(ModL10n.T("套用至该复制人", "Apply to Dupe"), ModUiTheme.ButtonStyle, GUILayout.Width(116f)) && _dupesFull.Count > 0)
                {
                    FlushEditorIntoProfile();
                    EnsureBackupOnce();
                    string rp, re;
                    DupeFullRow tgt = _dupesFull[_profTargetLiveIdx % _dupesFull.Count];
                    if (ExecOk("HELPERCMD DUPPROFILE_APPLY_LIVE " + tgt.InstId + " " + _editProf.RollPayloadBase64(_modRng), out rp, out re))
                    {
                        RefreshDupesFull();
                        Log(ModL10n.F("[完成] 已将方案套用至 {0}", "[Done] Applied preset to {0}", tgt.Name), true);
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(re), true);
                }
                string slotBtnText = _profTargetSlotIdx < 0
                    ? ModL10n.T("首个小人槽 ↻", "Auto Slot ↻")
                    : ModL10n.F("槽位{0} ↻", "Slot{0} ↻", _profTargetSlotIdx + 1);
                if (GUILayout.Button(slotBtnText, ModUiTheme.ChipOffStyle, GUILayout.Width(92f)))
                {
                    if (_profTargetSlotIdx < 0) _profTargetSlotIdx = 0;
                    else if (_profTargetSlotIdx >= 3) _profTargetSlotIdx = -1;
                    else _profTargetSlotIdx++;
                }
                if (GUILayout.Button(ModL10n.T("写入打印舱", "Write Pod"), ModUiTheme.ButtonStyle, GUILayout.Width(90f)))
                {
                    FlushEditorIntoProfile();
                    string rp, re;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD IMMIGRANT_APPLY_PROFILE {0} 1 {1}",
                        _profTargetSlotIdx, _editProf.RollPayloadBase64(_modRng)), out rp, out re))
                    {
                        int appliedSlot = _profTargetSlotIdx;
                        if (!string.IsNullOrEmpty(rp))
                        {
                            int cIdx = rp.IndexOf(':');
                            if (cIdx >= 0)
                            {
                                string tail = rp.Substring(cIdx + 1);
                                int pIdx = tail.IndexOf('|');
                                if (pIdx >= 0) tail = tail.Substring(0, pIdx);
                                int parsedSlot;
                                if (int.TryParse(tail.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSlot))
                                    appliedSlot = parsedSlot;
                            }
                        }
                        if (_showImmReroll) RefreshImmigrantState();
                        Log(ModL10n.F("[完成] 已写入打印舱槽位 {0}", "[Done] Written to Pod slot {0}", appliedSlot + 1), true);
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(re), true);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        // ==================== Logistics & Pod Protocol Parsers ====================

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

        void RefreshNoManualStatus()
        {
            _nextNmPollAt = Time.unscaledTime + 2.5f;
            _noManualEventRows.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD NOMANUAL_STATUS", out p, out e) || string.IsNullOrEmpty(p)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] kv = lines[0].Split('|');
                for (int i = 0; i < kv.Length; i++)
                {
                    int col = kv[i].IndexOf(':');
                    if (col <= 0) continue;
                    string k = kv[i].Substring(0, col);
                    string v = kv[i].Substring(col + 1);
                    if (k == "blocked") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _nmBlockedChores);
                    else if (k == "canceled") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _nmCanceledDupes);
                    else if (k == "white") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _nmWhiteSkipped);
                    else if (k == "arms") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _nmArms);
                }
            }
            for (int i = 1; i < lines.Length; i++)
                _noManualEventRows.Add(lines[i].Split('|'));
        }

        void RefreshEffRadar()
        {
            _nextEffRadarAt = Time.unscaledTime + 3.0f;
            _effRadarRows.Clear();
            _effEventRows.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD EFFSUPPLY_STATUS", out p, out e) || string.IsNullOrEmpty(p)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] kv = lines[0].Split('|');
                for (int i = 0; i < kv.Length; i++)
                {
                    int col = kv[i].IndexOf(':');
                    if (col <= 0) continue;
                    string k = kv[i].Substring(0, col);
                    string v = kv[i].Substring(col + 1);
                    if (k == "tuned") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _effTunedMachines);
                    else if (k == "boosted") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _effBoostedChores);
                    else if (k == "arms") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _effBoostedArms);
                    else if (k == "dupes") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _effCarryDupes);
                    else if (k == "magic") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _effMagicRefills);
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("R|", StringComparison.Ordinal))
                {
                    string[] c = lines[i].Split('|');
                    if (c.Length >= 11) _effRadarRows.Add(c);
                }
                else if (lines[i].StartsWith("E|", StringComparison.Ordinal))
                {
                    _effEventRows.Add(lines[i].Substring(2).Split('|'));
                }
            }
        }

        void SyncLogisticsToGame(bool verbose)
        {
            if (!_inSave) return;
            string p, e;
            ExecOk("HELPERCMD NOMANUAL_SET " + ModStorage.EncodeNoManualPayload(ModStorage.NoManualEnabled), out p, out e);
            ExecOk("HELPERCMD EFFSUPPLY_SET " + ModStorage.EncodeEffSupplyPayload(ModStorage.EffSupplyEnabled), out p, out e);
            int mask = (ModStorage.NoManualEnabled ? 512 : 0) | (ModStorage.EffSupplyEnabled ? 1024 : 0);
            ExecOk("LOGISTICSMASK " + mask.ToString(CultureInfo.InvariantCulture), out p, out e);
            _nextEffRadarAt = 0f;
            _nextNmPollAt = 0f;
            if (verbose) Log(ModL10n.T("[完成] 物流与补给规则已应用", "[Done] Delivery & supply rules applied"), true);
        }

        void RefreshImmigrantState()
        {
            _podSlots.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD IMMIGRANT_STATE", out p, out e) || string.IsNullOrEmpty(p)) return;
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
                else if (k == "dlc3") _podDlc3 = v == "1";
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 5) continue;
                if (c[0] == "PKG")
                {
                    _podSlots.Add(new ModPodSlotRow
                    {
                        IsPackage = true,
                        Index = ParseI(c, 1),
                        Title = c[4],
                        QtyText = c.Length > 5 ? c[5] : ""
                    });
                }
                else if (c[0] == "CHAR")
                {
                    string model = c.Length > 4 ? c[4] : "Minion";
                    string attrsRaw = c.Length > 5 ? c[5] : "";
                    string aptsRaw = c.Length > 6 ? c[6] : "";
                    string trsRaw = c.Length > 7 ? c[7] : "";
                    string stressRaw = c.Length > 8 ? c[8] : "";
                    string joyRaw = c.Length > 9 ? c[9] : "";
                    _podSlots.Add(new ModPodSlotRow
                    {
                        IsPackage = false,
                        Index = ParseI(c, 1),
                        IsStaged = c[2] == "1",
                        Title = c[3],
                        Model = model,
                        IsBionic = model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0,
                        AttrsSummary = FormatPodAttrs(attrsRaw),
                        AptSummary = FormatPodApts(aptsRaw),
                        TraitSummary = FormatPodTraits(trsRaw),
                        ReactionSummary = FormatPodReactions(stressRaw, joyRaw)
                    });
                }
            }
        }

        static string FormatPodAttrs(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "—";
            List<string> parts = new List<string>();
            string[] segs = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segs.Length; i++)
            {
                int col = segs[i].IndexOf(':');
                if (col <= 0) continue;
                int v = 0;
                if (int.TryParse(segs[i].Substring(col + 1), out v) && v > 0)
                    parts.Add(ModL10n.AttrName(segs[i].Substring(0, col)) + "+" + v);
            }
            return parts.Count > 0 ? string.Join(" ", parts.ToArray()) : "—";
        }

        static string FormatPodApts(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            List<string> parts = new List<string>();
            string[] segs = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segs.Length; i++)
            {
                int col = segs[i].IndexOf(':');
                parts.Add(col >= 0 ? segs[i].Substring(col + 1) : segs[i]);
            }
            return string.Join(" · ", parts.ToArray());
        }

        static string FormatPodTraits(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            List<string> parts = new List<string>();
            string[] segs = raw.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segs.Length; i++)
            {
                string[] tf = segs[i].Split(':');
                if (tf.Length >= 3) parts.Add((tf[2] == "1" ? "+" : "-") + tf[1]);
            }
            return string.Join(" · ", parts.ToArray());
        }

        static string FormatPodReactions(string stressRaw, string joyRaw)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(stressRaw))
            {
                int col = stressRaw.IndexOf(':');
                parts.Add(ModL10n.T("压力:", "Stress:") + (col >= 0 ? stressRaw.Substring(col + 1) : stressRaw));
            }
            if (!string.IsNullOrEmpty(joyRaw))
            {
                int col = joyRaw.IndexOf(':');
                parts.Add(ModL10n.T("喜悦:", "Joy:") + (col >= 0 ? joyRaw.Substring(col + 1) : joyRaw));
            }
            return string.Join(" / ", parts.ToArray());
        }
    }
}
