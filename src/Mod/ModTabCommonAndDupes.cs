using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class DupeSkillRow
        {
            public int InstId;
            public int Points;
            public string Model = "";
            public string Name = "";
        }

        sealed class DupeTraitItem
        {
            public string Id = "";
            public string Name = "";
            public bool Positive;
            public string Category = "";
            public string Desc = "";
        }

        sealed class ModSkillGroupItem
        {
            public string Id = "";
            public string Name = "";
            public bool AllowApt = true;
        }

        sealed class ModTraitRuleItem
        {
            public string Id = "";
            public string Pool = "";
            public string ReqDlcs = "";
            public string ForbDlcs = "";
            public string MutTraits = "";
            public string MutApts = "";
        }

        sealed class DupeFullRow
        {
            public int InstId;
            public string Name = "";
            public string Model = "";
            public readonly Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public readonly List<DupeTraitItem> Traits = new List<DupeTraitItem>();
            public readonly List<string> Aptitudes = new List<string>();
        }

        float _speedActive = 1f;
        float _stressCapActive = -1f;
        string _stressInput = "0";
        float _moraleExpActive = -1f;
        string _moraleExpInput = "0";
        int _moraleBoostActive = -1;
        string _moraleInput = "20";
        float _workSpeedActive;
        string _workSpeedInput = "50";
        int _survivalMask;
        int _protectRescueCount;
        string _protectLastMsg = "";
        float _nextProtectStatusPollAt;
        bool _printPodLock;

        static readonly float[] ModSpeedStops = new float[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f };
        static readonly float[] ModSpeedWeights = new float[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f };
        bool _speedDragging;
        float _speedDragPreview = 1f;
        int _speedCtrlId;

        readonly List<DupeSkillRow> _dupesSkill = new List<DupeSkillRow>();
        readonly List<DupeFullRow> _dupesFull = new List<DupeFullRow>();
        readonly List<DupeTraitItem> _traitCatalog = new List<DupeTraitItem>();
        readonly List<ModSkillGroupItem> _skillGroups = new List<ModSkillGroupItem>();
        readonly Dictionary<string, ModTraitRuleItem> _traitRules = new Dictionary<string, ModTraitRuleItem>(StringComparer.OrdinalIgnoreCase);
        bool _skillGroupsFromGame;
        bool _traitCatalogFromGame;
        bool _traitRulesFromGame;
        bool _catalogTriedInSave;

        int _selDupeIdx;
        readonly string[] _dupeAttrInputs = new string[12];
        bool _dupeAttrInputsDirty = true;
        readonly List<string> _dupeEditApts = new List<string>();
        bool _dupeAptsDirty = true;
        int _selOwnedTraitIdx = -1;
        int _selCatalogTraitIdx = -1;
        int _traitCatFilter; // 0=all, 1=pos, 2=neg
        string _traitFilter = "";
        string _traitDescPreview = "";
        Vector2 _tabCommonScroll, _tabDupeScroll, _dupeSkillScroll, _dupeOwnedTraitScroll, _dupeTraitScroll;

        // ==================== TAB 1: 常用基础 (EXE MainForm Tab 1 Parity) ====================

        void DrawTabCommon()
        {
            _tabCommonScroll = GUILayout.BeginScrollView(_tabCommonScroll);
            GUI.enabled = _inSave;

            // Card 1: 科技解锁与游戏倍速
            GUILayout.BeginVertical(ModUiTheme.CardStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("科技解锁与游戏倍速", "Research & Game Speed"), ModUiTheme.HeaderBarStyle, GUILayout.ExpandWidth(true));
            float shownSpd = _speedDragging ? _speedDragPreview : _speedActive;
            bool spdOn = Math.Abs(shownSpd - 1f) > 0.01f;
            string spdFmt = shownSpd <= 0.01f ? ModL10n.T("暂停", "Pause") : (shownSpd.ToString("0.##", CultureInfo.InvariantCulture) + "×");
            int spdTone = _speedDragging ? 1 : (_gamePaused ? 2 : (spdOn ? 1 : 0));
            string spdBadge;
            if (_speedDragging)
                spdBadge = ModL10n.F("倍速：{0}", "Speed: {0}", spdFmt);
            else if (_gamePaused && ModStorage.SpeedMapEnabled && ModStorage.SpeedMapPause > 0.05f)
            {
                spdBadge = ModL10n.F("原暂停档：{0}", "Pause Slot: {0}", spdFmt);
                spdTone = 1;
            }
            else if (!_gamePaused && shownSpd <= 0.01f)
            {
                spdBadge = ModL10n.T("已暂停（当前档位）", "Paused (Slot)");
                spdTone = 2;
            }
            else if (_gamePaused)
                spdBadge = ModL10n.F("已暂停（预设 {0}）", "Paused ({0})", spdFmt);
            else if (spdOn)
                spdBadge = ModL10n.F("当前：{0}", "Active: {0}", spdFmt);
            else
                spdBadge = ModL10n.T("当前：1×（空格暂停 / Tab切速）", "Active: 1× (Space / Tab)");
            ModUiTheme.DrawBadge(spdBadge, spdTone, GUILayout.Width(196f));
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("全部科技解锁  [{0}]", "Unlock All Tech  [{0}]", ModStorage.HkResearchAll), ModUiTheme.AccButtonStyle, GUILayout.Height(32f)))
                DoResearchAll();
            if (GUILayout.Button(ModL10n.F("选中科技路径  [{0}]", "Selected Tech Path  [{0}]", ModStorage.HkResearchPath), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                DoResearchCurrentPath();
            if (GUILayout.Button(ModL10n.T("研究计划 / 科技树…", "Research Planner…"), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                OpenFloatingWindow(WIN_TECHTREE);
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("解锁后自动刷新建造菜单，无需重进存档；也可用研究计划按路线自动研发。",
                "Build menu refreshes immediately. Use Research Planner to auto-research in sequence."), ModUiTheme.SubLabelStyle);

            GUILayout.Space(6f);
            DrawModSpeedSlider();
            GUILayout.BeginHorizontal();
            bool isEn = ModL10n.IsEnglish;
            GUIStyle actOff = isEn ? ModUiTheme.SpeedActionEnOffStyle : ModUiTheme.SpeedActionOffStyle;
            GUIStyle actOn = isEn ? ModUiTheme.SpeedActionEnOnStyle : ModUiTheme.SpeedActionOnStyle;
            float pauseBtnW = 68f;
            float tabBtnW = isEn ? 66f : 64f;
            float cfgBtnW = isEn ? 98f : 68f;
            if (GUILayout.Button(_gamePaused ? ModL10n.T("▶ 继续", "▶ Play") : ModL10n.T("⏸ 暂停", "⏸ Pause"),
                _gamePaused ? actOn : actOff, GUILayout.Width(pauseBtnW), GUILayout.Height(22f)))
                ToggleGamePauseMod();
            if (GUILayout.Button(ModL10n.T("Tab 切速", "Tab Cycle"), actOff, GUILayout.Width(tabBtnW), GUILayout.Height(22f)))
                CycleGameSpeedMod();
            for (int i = 0; i < ModSpeedStops.Length; i++)
            {
                float spd = ModSpeedStops[i];
                string lbl = spd.ToString("0.##", CultureInfo.InvariantCulture) + "×";
                bool on = Math.Abs(shownSpd - spd) < 0.03f;
                if (GUILayout.Button(lbl, on ? ModUiTheme.SpeedChipOnStyle : ModUiTheme.SpeedChipOffStyle, GUILayout.MinWidth(30f), GUILayout.Height(22f)))
                    SetGameSpeed(spd);
            }
            bool prevEnSpd = GUI.enabled;
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("速度设置", "Speed Settings"),
                ModStorage.SpeedMapEnabled ? actOn : actOff,
                GUILayout.Width(cfgBtnW), GUILayout.Height(22f)))
                OpenFloatingWindow(WIN_SPEEDCFG);
            GUI.enabled = prevEnSpd;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(4f);

            // Card 2: 复制人技能与打印舱
            GUILayout.BeginVertical(ModUiTheme.CardStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("复制人技能与打印舱", "Duplicant Skills & Printing Pod"), ModUiTheme.HeaderBarStyle, GUILayout.ExpandWidth(true));
            ModUiTheme.DrawBadge(_printPodLock ? ModL10n.T("打印舱：持续就绪", "Pod: Always Ready") : ModL10n.T("打印舱：正常", "Pod: Normal"),
                _printPodLock ? 1 : 0, GUILayout.Width(145f));
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.F("全体技能点 +1  [{0}]", "All +1 Skill Point  [{0}]", ModStorage.HkSkillAdd), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                DoSkillAddAll();
            if (GUILayout.Button(ModL10n.F("全体技能学满  [{0}]", "Max All Skills  [{0}]", ModStorage.HkSkillMax), ModUiTheme.AccButtonStyle, GUILayout.Height(32f)))
                DoSkillMaxAll();
            if (GUILayout.Button(ModL10n.F("按名字指定技能点…  [{0}]", "Edit Skills by Name…  [{0}]", ModStorage.HkDupeSkill), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                OpenFloatingWindow(WIN_DUPESKILL);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("立即激活打印舱", "Ready Printing Pod"), ModUiTheme.AccButtonStyle, GUILayout.Width(140f), GUILayout.Height(28f)))
                DoPrintPodNow();
            bool wantLock = ModUiTheme.DrawCheck(_printPodLock, ModL10n.T("无限刷选（持续保持打印舱就绪）", "Always keep Printing Pod ready"), GUILayout.ExpandWidth(true));
            if (wantLock != _printPodLock) TogglePrintPodLock();
            if (GUILayout.Button(ModL10n.T("移民重抽…", "Pod Reroll…"), ModUiTheme.ButtonStyle, GUILayout.Width(104f), GUILayout.Height(28f)))
                OpenFloatingWindow(WIN_IMMREROLL);
            if (GUILayout.Button(ModL10n.T("打印舱方案…", "Pod Presets…"), ModUiTheme.ButtonStyle, GUILayout.Width(112f), GUILayout.Height(28f)))
                OpenFloatingWindow(WIN_DUPEPROFILES);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(4f);

            // Card 3: 地图视野与喷泉分析
            ModUiTheme.BeginCard(ModL10n.T("地图视野与喷泉分析", "Map Visibility & Geyser Analysis"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("揭开全图迷雾（含遗迹与间歇泉）", "Reveal Entire Map & POIs"), ModUiTheme.AccButtonStyle, GUILayout.Height(32f)))
                DoRevealMap();
            if (GUILayout.Button(ModL10n.T("分析全部间歇泉 / 火山", "Analyze All Geysers"), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                DoStudyAllGeysers();
            if (GUILayout.Button(ModL10n.T("间歇泉 / 火山编辑器…", "Geyser Editor…"), ModUiTheme.ButtonStyle, GUILayout.Height(32f)))
                OpenFloatingWindow(WIN_GEYSEREDIT);
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUI.enabled = true;
            GUILayout.EndScrollView();
        }

        // ==================== TAB 2: 复制人 (EXE MainForm Tab 2 Parity) ====================

        void DrawTabDupes()
        {
            _tabDupeScroll = GUILayout.BeginScrollView(_tabDupeScroll);
            GUI.enabled = _inSave;

            // Card 1: 压力与士气调节
            ModUiTheme.BeginCard(ModL10n.T("压力与士气调节", "Stress & Morale Controls"));

            // Stress Cap
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("压力上限", "Stress Cap"), ModUiTheme.BoldLabelStyle, GUILayout.Width(96f));
            ModUiTheme.DrawNumStepper(ref _stressInput, 0f, 100f, 5f, "0", 48f);
            GUILayout.Label("%", ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            if (GUILayout.Button("0%", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) { _stressInput = "0"; SetStressCap(0f); }
            if (GUILayout.Button("10%", ModUiTheme.ChipOffStyle, GUILayout.Width(42f))) { _stressInput = "10"; SetStressCap(10f); }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(68f)))
            {
                float v;
                if (!float.TryParse(_stressInput, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) v = 0f;
                SetStressCap(Math.Max(0f, Math.Min(100f, v)));
            }
            if (GUILayout.Button(ModL10n.T("关闭", "Off"), ModUiTheme.ButtonStyle, GUILayout.Width(60f)))
                SetStressCap(-1f);
            ModUiTheme.DrawBadge(_stressCapActive >= 0f
                ? ModL10n.F("已开启：≤ {0:0.#}%", "ON: <= {0:0.#}%", _stressCapActive)
                : ModL10n.T("未开启", "OFF"),
                _stressCapActive >= 0f ? 1 : 0, GUILayout.Width(140f));
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            // Morale Boost
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("士气加成", "Morale Boost"), ModUiTheme.BoldLabelStyle, GUILayout.Width(96f));
            ModUiTheme.DrawNumStepper(ref _moraleInput, 0f, 90f, 5f, "0", 48f);
            GUILayout.Label(ModL10n.T("点", "pt"), ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            if (GUILayout.Button("+20", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) { _moraleInput = "20"; SetMoraleAll(20); }
            if (GUILayout.Button("+50", ModUiTheme.ChipOffStyle, GUILayout.Width(42f))) { _moraleInput = "50"; SetMoraleAll(50); }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(68f)))
            {
                int v;
                if (!int.TryParse(_moraleInput, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) v = 20;
                SetMoraleAll(Math.Max(0, Math.Min(90, v)));
            }
            if (GUILayout.Button(ModL10n.T("关闭", "Off"), ModUiTheme.ButtonStyle, GUILayout.Width(60f)))
                SetMoraleAll(-1);
            ModUiTheme.DrawBadge(_moraleBoostActive >= 0
                ? ModL10n.F("已开启：+{0}", "ON: +{0}", _moraleBoostActive)
                : ModL10n.T("未开启", "OFF"),
                _moraleBoostActive >= 0 ? 1 : 0, GUILayout.Width(140f));
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            // Morale Expectation Cap
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("士气需求上限", "Morale Need"), ModUiTheme.BoldLabelStyle, GUILayout.Width(96f));
            ModUiTheme.DrawNumStepper(ref _moraleExpInput, 0f, 100f, 5f, "0", 48f);
            GUILayout.Label(ModL10n.T("点", "pt"), ModUiTheme.SubLabelStyle, GUILayout.Width(18f));
            if (GUILayout.Button("0", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) { _moraleExpInput = "0"; SetMoraleExp(0f); }
            if (GUILayout.Button("10", ModUiTheme.ChipOffStyle, GUILayout.Width(42f))) { _moraleExpInput = "10"; SetMoraleExp(10f); }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(68f)))
            {
                float v;
                if (!float.TryParse(_moraleExpInput, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) v = 0f;
                SetMoraleExp(Math.Max(0f, Math.Min(100f, v)));
            }
            if (GUILayout.Button(ModL10n.T("关闭", "Off"), ModUiTheme.ButtonStyle, GUILayout.Width(60f)))
                SetMoraleExp(-1f);
            ModUiTheme.DrawBadge(_moraleExpActive >= 0f
                ? ModL10n.F("已开启：≤ {0:0.#}", "ON: <= {0:0.#}", _moraleExpActive)
                : ModL10n.T("未开启", "OFF"),
                _moraleExpActive >= 0f ? 1 : 0, GUILayout.Width(140f));
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUILayout.Space(4f);

            // Card 2: 工作效率与复制人保护
            ModUiTheme.BeginCard(ModL10n.T("工作效率与复制人保护", "Work Speed & Duplicant Protection"));
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("工作效率 +", "Work Speed +"), ModUiTheme.BoldLabelStyle, GUILayout.Width(96f));
            ModUiTheme.DrawNumStepper(ref _workSpeedInput, 0f, 500f, 25f, "0", 48f);
            if (GUILayout.Button(ModL10n.T("应用", "Apply"), ModUiTheme.AccButtonStyle, GUILayout.Width(68f)))
            {
                float wv;
                if (float.TryParse(_workSpeedInput, NumberStyles.Float, CultureInfo.InvariantCulture, out wv))
                    SetWorkSpeedMod(Math.Max(0f, Math.Min(500f, wv)));
            }
            if (ModUiTheme.ToggleButton(ModL10n.T("建造挖掘 +50", "Build/Dig +50"), Math.Abs(_workSpeedActive - 50f) < 0.1f))
            { _workSpeedInput = "50"; SetWorkSpeedMod(50f); }
            if (ModUiTheme.ToggleButton(ModL10n.T("极速 +200", "Turbo +200"), Math.Abs(_workSpeedActive - 200f) < 0.1f))
            { _workSpeedInput = "200"; SetWorkSpeedMod(200f); }
            if (GUILayout.Button(ModL10n.T("恢复", "Reset"), ModUiTheme.ButtonStyle, GUILayout.Width(66f)))
                SetWorkSpeedMod(0f);
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(_workSpeedActive > 0f
                ? ModL10n.F("已开启：+{0:0.#}", "ON: +{0:0.#}", _workSpeedActive)
                : ModL10n.T("未开启", "OFF"),
                _workSpeedActive > 0f ? 1 : 0, GUILayout.Width(116f));
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            bool anyRescueOn = (_survivalMask & ModStorage.SurvivalRescueAllMask) != 0;
            bool allRescueOn = (_survivalMask & ModStorage.SurvivalRescueAllMask) == ModStorage.SurvivalRescueAllMask;
            if (anyRescueOn && Time.unscaledTime >= _nextProtectStatusPollAt)
            {
                _nextProtectStatusPollAt = Time.unscaledTime + 3.0f;
                PollProtectStatusMod();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("防死救援", "Anti-Death"), ModUiTheme.BoldLabelStyle, GUILayout.Width(82f));
            ToggleSurvivalCheck(ModL10n.T("防活埋", "Anti-Burial"), 32);
            ToggleSurvivalCheck(ModL10n.T("防淹/窒息", "Anti-Drown"), 64);
            ToggleSurvivalCheck(ModL10n.T("防困死", "Anti-Trapped"), 128);
            ToggleSurvivalCheck(ModL10n.T("防烫/免死", "Anti-Hazard"), 2048);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("一键防死", "Protect All"), allRescueOn ? ModUiTheme.ChipOnStyle : ModUiTheme.AccButtonStyle, GUILayout.Width(82f)))
            {
                int vitalsOnly = _survivalMask & ModStorage.SurvivalVitalsAllMask;
                SetSurvivalMask(allRescueOn ? vitalsOnly : (vitalsOnly | ModStorage.SurvivalRescueAllMask));
            }
            if (GUILayout.Button(ModL10n.T("立即解救", "Rescue Now"), ModUiTheme.ButtonStyle, GUILayout.Width(82f)))
                DoRescueDupesNow();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModL10n.T("状态持续锁", "Vital Locks"), ModUiTheme.BoldLabelStyle, GUILayout.Width(82f));
            ToggleSurvivalCheck(ModL10n.T("不饿/满电", "Cal/Charge"), 1);
            ToggleSurvivalCheck(ModL10n.T("不困", "No Sleep"), 2);
            ToggleSurvivalCheck(ModL10n.T("不涨膀胱/无污", "No Bladder"), 4);
            ToggleSurvivalCheck(ModL10n.T("不窒息", "Full Breath"), 8);
            ToggleSurvivalCheck(ModL10n.T("满血/抗辐", "HP/No Rad"), 16);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("5锁全开", "All 5 On"), ModUiTheme.ChipOffStyle, GUILayout.Width(68f)))
                SetSurvivalMask((_survivalMask & ModStorage.SurvivalRescueAllMask) | ModStorage.SurvivalVitalsAllMask);
            if (GUILayout.Button(ModL10n.T("全关", "None"), ModUiTheme.ChipOffStyle, GUILayout.Width(50f)))
                SetSurvivalMask(0);
            if (GUILayout.Button(ModL10n.T("立即补满全员", "Heal All Now"), ModUiTheme.AccButtonStyle, GUILayout.Width(108f)))
                DoHealAllNow();
            GUILayout.EndHorizontal();
            string protInfo = _protectRescueCount > 0
                ? ModL10n.F("本档已自动救援 {0} 次{1}", "Auto-rescued {0} time(s) this save{1}",
                    _protectRescueCount, string.IsNullOrEmpty(_protectLastMsg) ? "" : (" · " + _protectLastMsg))
                : ModL10n.T("说明：防死救援不破坏正常吃喝睡玩法，兼容普通与仿生复制人（支持随时关闭恢复）。",
                    "Anti-Death keeps normal needs intact; supports both standard and Bionic Duplicants and is reversible anytime.");
            GUILayout.Label(protInfo, ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            GUILayout.Space(4f);

            // Card 3: 深度属性与特质编辑
            ModUiTheme.BeginCard(ModL10n.T("深度属性与特质编辑（独立悬浮窗）", "Deep Attributes, Traits & Presets"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("打开属性与特质编辑器…", "Attributes & Traits Editor…"), ModUiTheme.AccButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_DUPEEDIT);
            if (GUILayout.Button(ModL10n.T("按名字指定技能点…", "Skill Points by Name…"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_DUPESKILL);
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("打印舱方案…", "Printing Pod Presets…"), ModUiTheme.ButtonStyle, GUILayout.Height(34f)))
                OpenFloatingWindow(WIN_DUPEPROFILES);
            GUI.enabled = _inSave;
            GUILayout.EndHorizontal();
            GUILayout.Label(ModL10n.T("支持 12 维工作属性（含驾驶）、正负面特质增删与效果说明、技能兴趣模板与打印舱候选套用。",
                "Edit all 12 attributes (incl. Piloting), add/remove traits with descriptions, and apply reusable Printing Pod presets."), ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            GUI.enabled = true;
            GUILayout.EndScrollView();
        }

        // ==================== POP-OUT: WIN_DUPEEDIT (DupeEditorForm Parity) ====================

        void SyncDupeAttrInputs(DupeFullRow dupe)
        {
            if (dupe == null) return;
            for (int i = 0; i < 12; i++)
            {
                string aid = ModStorage.DupeAttrDefs[i, 0];
                int val = 0;
                dupe.Attrs.TryGetValue(aid, out val);
                _dupeAttrInputs[i] = val.ToString(CultureInfo.InvariantCulture);
            }
            _dupeAttrInputsDirty = false;
        }

        void DrawDupeEditWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("复制人属性与特质编辑器", "Duplicant Attributes & Traits Editor"),
                ModL10n.T("12 维工作属性（含驾驶）· 正负面特质编辑", "12 Attributes (incl. Piloting) · Trait Editor"),
                false, ref _dupeEditShaded, out closed);
            if (closed) { _showDupeEdit = false; return; }
            if (_dupeEditShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _dupesFull.Count == 0) RefreshDupesFull();
            if (_inSave && _traitCatalog.Count == 0) RefreshTraitCatalog();
            if (_inSave && _skillGroups.Count == 0) EnsureSkillGroupsLoaded();

            // Top bar
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新列表", "Refresh"), ModUiTheme.ButtonStyle, GUILayout.Width(84f)))
            {
                RefreshDupesFull();
                RefreshTraitCatalog();
                EnsureSkillGroupsLoaded();
                _dupeAttrInputsDirty = true;
                _dupeAptsDirty = true;
            }
            if (GUILayout.Button(ModL10n.T("打印舱方案…", "Pod Presets…"), ModUiTheme.ChipOffStyle, GUILayout.Width(104f)))
                OpenFloatingWindow(WIN_DUPEPROFILES);
            GUILayout.FlexibleSpace();
            ModUiTheme.DrawBadge(ModL10n.F("{0} 名复制人 · {1} 项特质", "{0} Dupes · {1} Traits", _dupesFull.Count, _traitCatalog.Count),
                _dupesFull.Count > 0 ? 1 : 0, GUILayout.Width(180f));
            GUILayout.EndHorizontal();

            if (_dupesFull.Count == 0)
            {
                GUILayout.Label(ModL10n.T("当前未加载到存活复制人，请进入存档后点击「刷新列表」。", "No living Duplicants found. Load a save and click Refresh."), ModUiTheme.SubLabelStyle);
                GUI.enabled = true;
                return;
            }

            if (_selDupeIdx >= _dupesFull.Count) { _selDupeIdx = 0; _dupeAttrInputsDirty = true; _dupeAptsDirty = true; }
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < _dupesFull.Count; i++)
            {
                if (i > 0 && i % 7 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                string nm = _dupesFull[i].Name + (_dupesFull[i].Model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0 ? ModL10n.T(" [仿]", " [B]") : "");
                if (ModUiTheme.ToggleButton(nm, _selDupeIdx == i))
                {
                    _selDupeIdx = i;
                    _dupeAttrInputsDirty = true;
                    _dupeAptsDirty = true;
                    _selOwnedTraitIdx = -1;
                }
            }
            GUILayout.EndHorizontal();

            DupeFullRow dupe = _dupesFull[_selDupeIdx];
            if (_dupeAttrInputsDirty || string.IsNullOrEmpty(_dupeAttrInputs[0]))
                SyncDupeAttrInputs(dupe);
            if (_dupeAptsDirty)
            {
                _dupeEditApts.Clear();
                _dupeEditApts.AddRange(dupe.Aptitudes);
                _dupeAptsDirty = false;
            }

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();

            // Left pane: 2-column 12-attribute grid
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.Width(366f), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.F("工作属性等级 (0~99) · {0}", "Attributes (0-99) · {0}", dupe.Name), ModUiTheme.HeaderBarStyle);
            GUILayout.Space(6f);
            for (int row = 0; row < 6; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 2; col++)
                {
                    int idx = row * 2 + col;
                    string aid = ModStorage.DupeAttrDefs[idx, 0];
                    GUILayout.Label(ModL10n.AttrName(aid), ModUiTheme.BoldLabelStyle, GUILayout.Width(52f));
                    ModUiTheme.DrawNumStepper(ref _dupeAttrInputs[idx], 0f, 99f, 1f, "0", 48f);
                    if (col == 0) GUILayout.Space(12f);
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(6f);
            }
            GUILayout.Space(4f);
            GUILayout.Label(ModL10n.T("技能兴趣（点击开关后点应用）", "Interests (toggle then Apply)"), ModUiTheme.HeaderBarStyle);
            GUILayout.BeginHorizontal();
            int aptCol = 0;
            for (int i = 0; i < _skillGroups.Count; i++)
            {
                ModSkillGroupItem sg = _skillGroups[i];
                if (!sg.AllowApt) continue;
                if (aptCol > 0 && aptCol % 4 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                bool on = ListContainsIgnoreCase(_dupeEditApts, sg.Id);
                if (ModUiTheme.ToggleButton(sg.Name, on))
                {
                    if (on) ListRemoveIgnoreCase(_dupeEditApts, sg.Id);
                    else _dupeEditApts.Add(sg.Id);
                }
                aptCol++;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("清空兴趣", "Clear"), ModUiTheme.ButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
                _dupeEditApts.Clear();
            if (GUILayout.Button(ModL10n.T("应用兴趣", "Apply Interests"), ModUiTheme.AccButtonStyle, GUILayout.Height(26f)))
            {
                EnsureBackupOnce();
                string payload = _dupeEditApts.Count > 0 ? string.Join(",", _dupeEditApts.ToArray()) : "NONE";
                string p, e;
                if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD SETAPTITUDES {0} {1}", dupe.InstId, payload), out p, out e))
                {
                    Log(ModL10n.F("[完成] {0} 已更新技能兴趣", "[Done] {0}: updated skill interests", dupe.Name), true);
                    RefreshDupesFull();
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("应用全部属性", "Apply All 12"), ModUiTheme.AccButtonStyle, GUILayout.Height(30f)))
            {
                EnsureBackupOnce();
                int ok = 0;
                for (int i = 0; i < 12; i++)
                {
                    int v;
                    if (!int.TryParse(_dupeAttrInputs[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) continue;
                    v = Math.Max(0, Math.Min(99, v));
                    string aid = ModStorage.DupeAttrDefs[i, 0];
                    string p, e;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD SETATTR {0} {1} {2}", dupe.InstId, aid, v), out p, out e))
                    {
                        dupe.Attrs[aid] = v;
                        ok++;
                    }
                }
                Log(ModL10n.F("[完成] {0} 已更新 {1}/12 项属性", "[Done] {0}: updated {1}/12 attributes", dupe.Name, ok), true);
            }
            if (GUILayout.Button(ModL10n.T("全设 20 级", "All 20"), ModUiTheme.ButtonStyle, GUILayout.Width(84f), GUILayout.Height(30f)))
            {
                for (int i = 0; i < 12; i++) _dupeAttrInputs[i] = "20";
            }
            if (GUILayout.Button(ModL10n.T("全设 50 级", "All 50"), ModUiTheme.ButtonStyle, GUILayout.Width(84f), GUILayout.Height(30f)))
            {
                for (int i = 0; i < 12; i++) _dupeAttrInputs[i] = "50";
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Right pane: Owned traits + description + trait catalog
            GUILayout.BeginVertical(ModUiTheme.CardStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.Label(ModL10n.T("拥有与添加特质（绿=正面 红=负面）", "Owned & Catalog Traits (+ Green / - Red)"), ModUiTheme.HeaderBarStyle);
            GUILayout.Space(4f);

            _dupeOwnedTraitScroll = GUILayout.BeginScrollView(_dupeOwnedTraitScroll, GUILayout.Height(112f));
            for (int i = 0; i < dupe.Traits.Count; i++)
            {
                DupeTraitItem tr = dupe.Traits[i];
                GUILayout.BeginHorizontal();
                Color prev = GUI.color;
                GUI.color = tr.Positive ? ModUiTheme.Acc : ModUiTheme.Err;
                bool sel = (_selOwnedTraitIdx == i);
                if (GUILayout.Button((tr.Positive ? "[+] " : "[-] ") + tr.Name + " (" + tr.Id + ")",
                    sel ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                {
                    _selOwnedTraitIdx = i;
                    _selCatalogTraitIdx = -1;
                    _traitDescPreview = tr.Name + " (" + tr.Id + ")\n" + (string.IsNullOrEmpty(tr.Desc) ? ModL10n.T("无详细说明", "No description") : tr.Desc);
                }
                GUI.color = prev;
                if (GUILayout.Button(ModL10n.T("移除", "Del"), ModUiTheme.DangerButtonStyle, GUILayout.Width(48f)))
                {
                    EnsureBackupOnce();
                    string p, e;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD REMOVETRAIT {0} {1}", dupe.InstId, tr.Id), out p, out e))
                    {
                        Log(ModL10n.T("[完成] 已移除特质：", "[Done] Removed trait: ") + tr.Name, true);
                        RefreshDupesFull();
                        _selOwnedTraitIdx = -1;
                        GUILayout.EndHorizontal();
                        break;
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            // Description box
            GUILayout.BeginVertical(ModUiTheme.LogBoxStyle, GUILayout.Height(58f));
            GUILayout.Label(string.IsNullOrEmpty(_traitDescPreview)
                ? ModL10n.T("点选上方已拥有特质或下方特质库条目即可查看效果说明。", "Click any owned or catalog trait to view its effect description.")
                : _traitDescPreview, ModUiTheme.SubLabelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("全部", "All"), _traitCatFilter == 0, GUILayout.Width(44f))) _traitCatFilter = 0;
            if (ModUiTheme.ToggleButton(ModL10n.T("正面", "Pos"), _traitCatFilter == 1, GUILayout.Width(44f))) _traitCatFilter = 1;
            if (ModUiTheme.ToggleButton(ModL10n.T("负面", "Neg"), _traitCatFilter == 2, GUILayout.Width(44f))) _traitCatFilter = 2;
            _traitFilter = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Find"), _traitFilter, 36f, 150f);
            GUILayout.EndHorizontal();

            _dupeTraitScroll = GUILayout.BeginScrollView(_dupeTraitScroll, GUILayout.ExpandHeight(true));
            string kw = (_traitFilter ?? "").Trim();
            for (int i = 0; i < _traitCatalog.Count; i++)
            {
                DupeTraitItem tc = _traitCatalog[i];
                if (_traitCatFilter == 1 && !tc.Positive) continue;
                if (_traitCatFilter == 2 && tc.Positive) continue;
                if (kw.Length > 0 && tc.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    tc.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GUILayout.BeginHorizontal();
                Color prev = GUI.color;
                GUI.color = tc.Positive ? ModUiTheme.Acc : ModUiTheme.Err;
                if (GUILayout.Button((tc.Positive ? "[+] " : "[-] ") + tc.Name + " · " + tc.Category,
                    _selCatalogTraitIdx == i ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.ExpandWidth(true)))
                {
                    _selCatalogTraitIdx = i;
                    _selOwnedTraitIdx = -1;
                    _traitDescPreview = tc.Name + " (" + tc.Id + " · " + tc.Category + ")\n" + tc.Desc;
                }
                GUI.color = prev;
                if (GUILayout.Button(ModL10n.T("添加", "Add"), ModUiTheme.AccButtonStyle, GUILayout.Width(48f)))
                {
                    EnsureBackupOnce();
                    string p, e;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD ADDTRAIT {0} {1}", dupe.InstId, tc.Id), out p, out e))
                    {
                        Log(ModL10n.T("[完成] 已添加特质 ", "[Done] Added trait ") + tc.Name + " -> " + dupe.Name, true);
                        RefreshDupesFull();
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        // ==================== POP-OUT: WIN_DUPESKILL (DupeSkillForm Parity) ====================

        void DrawDupeSkillWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("按名字指定复制人技能点", "Skill Points by Duplicant"),
                ModL10n.F("{0} 人", "{0} dupes", _dupesSkill.Count),
                false, ref _dupeSkillShaded, out closed);
            if (closed) { _showDupeSkill = false; return; }
            if (_dupeSkillShaded) return;

            GUI.enabled = _inSave;
            if (_inSave && _dupesSkill.Count == 0) RefreshDupeSkills();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("全体 +1", "All +1"), ModUiTheme.ButtonStyle)) DoSkillAddAll();
            if (GUILayout.Button(ModL10n.T("全员学满", "Max All"), ModUiTheme.AccButtonStyle)) DoSkillMaxAll();
            if (GUILayout.Button(ModL10n.T("刷新列表", "Refresh"), ModUiTheme.ButtonStyle)) RefreshDupeSkills();
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            _dupeSkillScroll = GUILayout.BeginScrollView(_dupeSkillScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _dupesSkill.Count; i++)
            {
                DupeSkillRow r = _dupesSkill[i];
                GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
                GUILayout.Label(r.Name + (r.Model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0 ? ModL10n.T(" [仿生]", " [Bionic]") : ""),
                    ModUiTheme.BoldLabelStyle, GUILayout.ExpandWidth(true));
                ModUiTheme.DrawBadge(ModL10n.F("可用 {0} 点", "{0} pts", r.Points), r.Points > 0 ? 1 : 0, GUILayout.Width(86f));
                if (GUILayout.Button("+1", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) AddDupePoints(r, 1);
                if (GUILayout.Button("+5", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) AddDupePoints(r, 5);
                if (GUILayout.Button("+10", ModUiTheme.AccButtonStyle, GUILayout.Width(42f))) AddDupePoints(r, 10);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled = true;
        }

        // ---- Action helpers ----

        void DoResearchAll()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("RESEARCHALL", out p, out e))
            {
                Log(ModL10n.T("[完成] 全部科技已解锁", "[Done] All research unlocked"), true);
                PopFx(ModL10n.T("全部科技已解锁", "All Research Unlocked"));
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoResearchCurrentPath()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("RESEARCHPATHCUR", out p, out e))
            {
                Log(ModL10n.T("[完成] 已解锁选中科技及前置", "[Done] Selected research path unlocked"), true);
                PopFx(ModL10n.T("选中科技及前置已解锁", "Tech Path Unlocked"));
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoRevealMap()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("REVEAL", out p, out e))
            {
                Log(ModL10n.T("[完成] 全图迷雾已揭开", "[Done] Entire map revealed"), true);
                PopFx(ModL10n.T("全图迷雾已揭开", "Map Revealed"));
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoPrintPodNow()
        {
            string p, e;
            if (ExecOk("HELPERCMD PRINTPOD", out p, out e))
            {
                Log(ModL10n.T("[完成] 打印舱已就绪", "[Done] Printing Pod ready"), true);
                PopFx(ModL10n.T("打印舱已就绪", "Printing Pod Ready"));
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void TogglePrintPodLock()
        {
            _printPodLock = !_printPodLock;
            ModStorage.SavedPrintPodLock = _printPodLock;
            ModStorage.Save();
            string p, e;
            if (ExecOk("PRINTPODLOCK " + (_printPodLock ? "1" : "0"), out p, out e))
                Log(_printPodLock
                    ? ModL10n.T("[完成] 打印舱持续锁定：开（已记住）", "[Done] Always-ready Printing Pod: ON (saved)")
                    : ModL10n.T("[完成] 打印舱持续锁定：关", "[Done] Always-ready Printing Pod: OFF"), true);
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoStudyAllGeysers()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD STUDYALL", out p, out e))
            {
                Log(ModL10n.T("[完成] 已完成全部间歇泉分析", "[Done] All geysers analyzed"), true);
                if (_showGeyserEdit) RefreshGeysers();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoHealAllNow()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD SURVIVAL_NOW", out p, out e))
            {
                Log(ModL10n.T("[完成] 全员体力/氧/卡路里/健康已补满", "[Done] All Duplicants fully restored"), true);
                PopFx(ModL10n.T("全员状态已补满", "Colony Restored"));
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DrawModSpeedSlider()
        {
            Rect r = GUILayoutUtility.GetRect(220f, 40f, GUILayout.ExpandWidth(true));
            float left = r.x + 14f;
            float right = r.xMax - 14f;
            float cy = r.y + 13f;
            float trackW = Math.Max(40f, right - left);
            float maxW = ModSpeedWeights[ModSpeedWeights.Length - 1];

            Event ev = Event.current;
            int ctrlId = GUIUtility.GetControlID(FocusType.Passive);
            bool isMouseUpEv = ev != null && (ev.type == EventType.MouseUp || ev.rawType == EventType.MouseUp);
            if (_speedDragging && !isMouseUpEv && !Input.GetMouseButton(0))
            {
                _speedDragging = false;
                _speedCtrlId = 0;
            }

            float shownSpd = _speedDragging ? _speedDragPreview : _speedActive;
            int curIdx = 0;
            float best = Math.Abs(ModSpeedStops[0] - shownSpd);
            for (int i = 1; i < ModSpeedStops.Length; i++)
            {
                float d = Math.Abs(ModSpeedStops[i] - shownSpd);
                if (d < best) { best = d; curIdx = i; }
            }

            if (ev != null)
            {
                EventType et = ev.GetTypeForControl(ctrlId);
                if (et == EventType.Repaint)
                {
                    ModUiTheme.DrawSolidRect(new Rect(left, cy - 2.5f, trackW, 5f), ModUiTheme.Input);
                    float thumbX = left + trackW * (ModSpeedWeights[curIdx] / maxW);
                    ModUiTheme.DrawSolidRect(new Rect(left, cy - 2.5f, Math.Max(2f, thumbX - left), 5f), GUI.enabled ? ModUiTheme.Acc : ModUiTheme.Sub);
                    GUIStyle tickLbl = new GUIStyle(ModUiTheme.SubLabelStyle);
                    tickLbl.fontSize = 10;
                    tickLbl.alignment = TextAnchor.MiddleCenter;
                    tickLbl.wordWrap = false;
                    for (int i = 0; i < ModSpeedStops.Length; i++)
                    {
                        float sx = left + trackW * (ModSpeedWeights[i] / maxW);
                        float sp = ModSpeedStops[i];
                        bool major = Math.Abs(sp - 1f) < 0.01f || Math.Abs(sp - 3f) < 0.01f || Math.Abs(sp - 6f) < 0.01f
                            || Math.Abs(sp - 9f) < 0.01f || Math.Abs(sp - 12f) < 0.01f;
                        float h = major ? 10f : 6f;
                        ModUiTheme.DrawSolidRect(new Rect(sx - 1f, cy - h * 0.5f, 2f, h), i <= curIdx ? ModUiTheme.CardDark : ModUiTheme.Sub);
                        GUI.Label(new Rect(sx - 16f, cy + 8f, 32f, 16f), sp.ToString("0", CultureInfo.InvariantCulture) + "×", tickLbl);
                    }
                    ModUiTheme.DrawCircle(new Rect(thumbX - 7f, cy - 7f, 14f, 14f), GUI.enabled ? ModUiTheme.AccHover : ModUiTheme.Sub);
                }
                else if (GUI.enabled && et == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition))
                {
                    try { GUIUtility.keyboardControl = 0; } catch { }
                    GUIUtility.hotControl = ctrlId;
                    _speedCtrlId = ctrlId;
                    _speedDragging = true;
                    float hit = HitModSpeedStop(ev.mousePosition.x, left, trackW, maxW);
                    _speedDragPreview = hit;
                    SetGameSpeed(hit);
                    ev.Use();
                }
                else if (_speedDragging && (GUIUtility.hotControl == ctrlId || _speedCtrlId == ctrlId) &&
                         (et == EventType.MouseDrag || ev.rawType == EventType.MouseDrag))
                {
                    float hit = HitModSpeedStop(ev.mousePosition.x, left, trackW, maxW);
                    _speedDragPreview = hit;
                    if (Math.Abs(hit - _speedActive) > 0.01f)
                        SetGameSpeed(hit);
                    if (et == EventType.MouseDrag) ev.Use();
                }
                else if (_speedDragging && isMouseUpEv)
                {
                    float commit = HitModSpeedStop(ev.mousePosition.x, left, trackW, maxW);
                    _speedDragging = false;
                    _speedCtrlId = 0;
                    if (GUIUtility.hotControl == ctrlId) GUIUtility.hotControl = 0;
                    if (Math.Abs(commit - _speedActive) > 0.01f)
                        SetGameSpeed(commit);
                    if (et == EventType.MouseUp) ev.Use();
                }
            }
        }

        static float HitModSpeedStop(float mouseX, float left, float trackW, float maxW)
        {
            float frac = Math.Max(0f, Math.Min(1f, (mouseX - left) / trackW));
            float wTarget = frac * maxW;
            int hit = 0;
            float hd = Math.Abs(ModSpeedWeights[0] - wTarget);
            for (int i = 1; i < ModSpeedWeights.Length; i++)
            {
                float d = Math.Abs(ModSpeedWeights[i] - wTarget);
                if (d < hd) { hd = d; hit = i; }
            }
            return ModSpeedStops[hit];
        }

        void ApplySpeedStatusPayload(string p)
        {
            if (string.IsNullOrEmpty(p)) return;
            string[] parts = p.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int c = parts[i].IndexOf(':');
                if (c <= 0) continue;
                string k = parts[i].Substring(0, c).Trim();
                string v = parts[i].Substring(c + 1).Trim();
                if (k == "paused") _gamePaused = (v == "1");
                else if (k == "speed")
                {
                    float sv;
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out sv) &&
                        (sv > 0.05f || (ModStorage.SpeedMapEnabled && sv >= 0f)))
                        _speedActive = sv;
                }
            }
        }

        void PollSpeedStatusMod()
        {
            if (_speedDragging) return;
            string p, e;
            if (ExecOk("HELPERCMD SPEEDCTL status", out p, out e))
                ApplySpeedStatusPayload(p);
        }

        void ToggleGamePauseMod()
        {
            string p, e;
            if (ExecOk("HELPERCMD SPEEDCTL toggle_pause", out p, out e))
            {
                ApplySpeedStatusPayload(p);
                Log(_gamePaused
                    ? ModL10n.T("[完成] 游戏已暂停", "[Done] Game paused")
                    : ModL10n.F("[完成] 游戏已继续（{0:0.##}×）", "[Done] Game resumed ({0:0.##}×)", _speedActive), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void CycleGameSpeedMod()
        {
            string p, e;
            if (ExecOk("HELPERCMD SPEEDCTL cycle", out p, out e))
            {
                ApplySpeedStatusPayload(p);
                Log(ModL10n.F("[完成] 游戏倍速：{0:0.##}×", "[Done] Game speed: {0:0.##}×", _speedActive), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void SetGameSpeed(float spd)
        {
            spd = Math.Max(1f, Math.Min(12f, spd));
            try { GUIUtility.keyboardControl = 0; } catch { }
            string fmt = spd.ToString("0.##", CultureInfo.InvariantCulture);
            string p, e;
            if (ExecOk("HELPERCMD SPEEDCTL set:" + fmt, out p, out e))
            {
                ApplySpeedStatusPayload(p);
                string shown = _speedActive.ToString("0.##", CultureInfo.InvariantCulture) + "×";
                if (_gamePaused)
                    Log(ModL10n.F("[完成] 预设倍速已设为 {0}（当前已暂停，按 Space 继续生效）", "[Done] Speed preset: {0} (paused, press Space)", shown), true);
                else
                    Log(ModL10n.T("[完成] 游戏倍速：", "[Done] Game speed: ") + shown, true);
            }
            else if (ExecOk("SPEED " + fmt, out p, out e))
            {
                _speedActive = spd;
                if (_gamePaused)
                    Log(ModL10n.F("[完成] 预设倍速已设为 {0}×（当前已暂停，按 Space 继续生效）", "[Done] Speed preset: {0}× (paused, press Space)", fmt), true);
                else
                    Log(ModL10n.T("[完成] 游戏倍速：", "[Done] Game speed: ") + fmt + "×", true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        static string FormatSpeedSlotVal(float v)
        {
            return v <= 0.05f ? ModL10n.T("暂停", "Pause") : (v.ToString("0.##", CultureInfo.InvariantCulture) + "×");
        }

        bool ApplySpeedSlotMappingToGame(bool logResult)
        {
            ModStorage.Save();
            if (!_inSave)
            {
                if (logResult)
                    Log(ModL10n.T("[提示] 速度替换已保存，进入存档后自动生效", "[Info] Speed mapping saved; will apply on save load"), true);
                return false;
            }
            string cmd = string.Format(CultureInfo.InvariantCulture,
                "HELPERCMD SPEEDCTL slots:{0}|{1:0.##}|{2:0.##}|{3:0.##}|{4:0.##}",
                ModStorage.SpeedMapEnabled ? 1 : 0,
                ModStorage.SpeedMapPause,
                ModStorage.SpeedMap1,
                ModStorage.SpeedMap2,
                ModStorage.SpeedMap3);
            string p, e;
            if (ExecOk(cmd, out p, out e))
            {
                ApplySpeedStatusPayload(p);
                if (logResult)
                {
                    if (ModStorage.SpeedMapEnabled)
                    {
                        Log(ModL10n.F("[完成] 原版速度已替换：停→{0}，1×→{1}，2×→{2}，3×→{3}",
                            "[Done] Speed slots mapped: P→{0}, 1×→{1}, 2×→{2}, 3×→{3}",
                            FormatSpeedSlotVal(ModStorage.SpeedMapPause),
                            FormatSpeedSlotVal(ModStorage.SpeedMap1),
                            FormatSpeedSlotVal(ModStorage.SpeedMap2),
                            FormatSpeedSlotVal(ModStorage.SpeedMap3)), true);
                    }
                    else
                    {
                        Log(ModL10n.T("[完成] 已恢复游戏原版默认速度（暂停 / 1× / 2× / 3×）",
                            "[Done] Restored vanilla speed slots (Pause / 1× / 2× / 3×)"), true);
                    }
                }
                return true;
            }
            if (logResult)
                Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            return false;
        }

        void DrawSpeedConfigWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("速度设置 · 原版速度替换", "Speed Settings · Native Slot Mapping"),
                ModL10n.T("替换游戏左上角 暂停 / 1× / 2× / 3×", "Remap HUD Pause / 1× / 2× / 3×"),
                false, ref _speedCfgShaded, out closed);
            if (closed) { _showSpeedCfg = false; return; }
            if (_speedCfgShaded) return;

            ModUiTheme.BeginCard(ModL10n.T("替换开关与快捷预设", "Toggle & Quick Presets"));
            bool enBefore = ModStorage.SpeedMapEnabled;
            ModStorage.SpeedMapEnabled = ModUiTheme.DrawCheck(ModStorage.SpeedMapEnabled,
                ModL10n.T("启用游戏原版速度替换（同步生效于左上角按钮、空格 / Tab 切速）",
                    "Enable native speed replacement (HUD buttons & Space / Tab)"));
            if (ModStorage.SpeedMapEnabled != enBefore)
                ApplySpeedSlotMappingToGame(true);

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("原版默认 (停/1/2/3)", "Vanilla (P/1/2/3)"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f)))
            {
                ModStorage.SpeedMapEnabled = false;
                ModStorage.SpeedMapPause = 0f;
                ModStorage.SpeedMap1 = 1f;
                ModStorage.SpeedMap2 = 2f;
                ModStorage.SpeedMap3 = 3f;
                ApplySpeedSlotMappingToGame(true);
            }
            if (GUILayout.Button(ModL10n.T("常用提速 (停/1/3/6)", "Fast (P/1/3/6)"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f)))
            {
                ModStorage.SpeedMapEnabled = true;
                ModStorage.SpeedMapPause = 0f;
                ModStorage.SpeedMap1 = 1f;
                ModStorage.SpeedMap2 = 3f;
                ModStorage.SpeedMap3 = 6f;
                ApplySpeedSlotMappingToGame(true);
            }
            if (GUILayout.Button(ModL10n.T("极速推图 (停/2/6/12)", "Turbo (P/2/6/12)"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f)))
            {
                ModStorage.SpeedMapEnabled = true;
                ModStorage.SpeedMapPause = 0f;
                ModStorage.SpeedMap1 = 2f;
                ModStorage.SpeedMap2 = 6f;
                ModStorage.SpeedMap3 = 12f;
                ApplySpeedSlotMappingToGame(true);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("自定义各档位对应倍率（点击即保存并生效）", "Slot Mapping (Click to apply immediately)"));
            DrawSpeedMapRow(ModL10n.T("原「暂停」", "Native Pause"), ref ModStorage.SpeedMapPause);
            GUILayout.Space(4f);
            DrawSpeedMapRow(ModL10n.T("原「1 倍速」", "Native 1×"), ref ModStorage.SpeedMap1);
            GUILayout.Space(4f);
            DrawSpeedMapRow(ModL10n.T("原「2 倍速」", "Native 2×"), ref ModStorage.SpeedMap2);
            GUILayout.Space(4f);
            DrawSpeedMapRow(ModL10n.T("原「3 倍速」", "Native 3×"), ref ModStorage.SpeedMap3);
            ModUiTheme.EndCard();

            GUILayout.Label(ModL10n.T("提示：即使将「原暂停」设为倍速，按 ESC 打开系统菜单时游戏仍会正常暂停；上方修改器滑块与 1×~12× 按钮也可随时直接使用。",
                "Tip: Even if Native Pause is mapped to a speed, ESC / system menus still pause normally. Trainer slider and 1×–12× buttons remain directly usable."),
                ModUiTheme.SubLabelStyle);

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("恢复原版默认", "Reset Vanilla"), ModUiTheme.ButtonStyle, GUILayout.Width(120f), GUILayout.Height(26f)))
            {
                ModStorage.SpeedMapEnabled = false;
                ModStorage.SpeedMapPause = 0f;
                ModStorage.SpeedMap1 = 1f;
                ModStorage.SpeedMap2 = 2f;
                ModStorage.SpeedMap3 = 3f;
                ApplySpeedSlotMappingToGame(true);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModL10n.T("关闭", "Close"), ModUiTheme.AccButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
                _showSpeedCfg = false;
            GUILayout.EndHorizontal();
        }

        void DrawSpeedMapRow(string label, ref float curVal)
        {
            GUILayout.BeginHorizontal();
            bool isEn = ModL10n.IsEnglish;
            GUILayout.Label(label, ModUiTheme.BoldLabelStyle, GUILayout.Width(isEn ? 98f : 90f), GUILayout.Height(22f));
            bool isPause = curVal <= 0.05f;
            if (GUILayout.Button(ModL10n.T("暂停", "Pause"),
                isPause
                    ? (isEn ? ModUiTheme.SpeedActionEnOnStyle : ModUiTheme.SpeedActionOnStyle)
                    : (isEn ? ModUiTheme.SpeedActionEnOffStyle : ModUiTheme.SpeedActionOffStyle),
                GUILayout.Width(48f), GUILayout.Height(22f)))
            {
                curVal = 0f;
                ModStorage.SpeedMapEnabled = true;
                ApplySpeedSlotMappingToGame(true);
            }
            for (int i = 0; i < ModSpeedStops.Length; i++)
            {
                float spd = ModSpeedStops[i];
                string lbl = spd.ToString("0.##", CultureInfo.InvariantCulture) + "×";
                bool on = Math.Abs(curVal - spd) < 0.03f;
                if (GUILayout.Button(lbl,
                    on ? ModUiTheme.SpeedChipOnStyle : ModUiTheme.SpeedChipOffStyle,
                    GUILayout.MinWidth(32f), GUILayout.Height(22f)))
                {
                    curVal = spd;
                    ModStorage.SpeedMapEnabled = true;
                    ApplySpeedSlotMappingToGame(true);
                }
            }
            GUILayout.EndHorizontal();
        }

        void SetStressCap(float cap)
        {
            ModStorage.SavedStressCap = cap;
            ModStorage.Save();
            string p, e;
            if (ExecOk("STRESS " + cap.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                _stressCapActive = cap;
                Log(cap < 0f
                    ? ModL10n.T("[完成] 压力控制：已解除", "[Done] Stress cap cleared")
                    : ModL10n.T("[完成] 压力锁定：≤", "[Done] Stress capped at <=") + cap + "%", true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void SetMoraleAll(int bonus)
        {
            ModStorage.SavedMoraleBoost = bonus;
            ModStorage.Save();
            string p, e;
            if (ExecOk("HELPERCMD MORALEALL " + bonus.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                _moraleBoostActive = bonus;
                Log(bonus < 0
                    ? ModL10n.T("[完成] 全体士气加成已还原", "[Done] Morale boost cleared")
                    : ModL10n.T("[完成] 全体士气 +", "[Done] All Duplicant morale +") + bonus, true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void SetMoraleExp(float cap)
        {
            ModStorage.SavedMoraleExp = cap;
            ModStorage.Save();
            string p, e;
            if (ExecOk("MORALEEXP " + cap.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                _moraleExpActive = cap;
                Log(cap < 0f
                    ? ModL10n.T("[完成] 士气需求锁已解除", "[Done] Morale need cap cleared")
                    : ModL10n.T("[完成] 士气需求上限 ≤", "[Done] Morale need capped at <=") + cap, true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void SetWorkSpeedMod(float bonus)
        {
            ModStorage.SavedWorkSpeed = bonus;
            ModStorage.Save();
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD WORKSPEED " + bonus.ToString("0.#", CultureInfo.InvariantCulture), out p, out e))
            {
                _workSpeedActive = bonus;
                Log(bonus > 0f
                    ? ModL10n.T("[完成] 工作效率提升：+", "[Done] Work speed boost: +") + bonus.ToString("0.#", CultureInfo.InvariantCulture)
                    : ModL10n.T("[完成] 作业速度已恢复正常", "[Done] Work speed restored"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoSkillAddAll()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD SKILLADD", out p, out e))
            {
                Log(ModL10n.T("[完成] 全员技能点 +1", "[Done] +1 skill point to all Duplicants"), true);
                PopFx(ModL10n.T("全体技能点 +1", "All +1 Skill Point"));
                RefreshDupeSkills();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoSkillMaxAll()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD SKILLALL", out p, out e))
            {
                Log(ModL10n.T("[完成] 全员技能已学满", "[Done] All skills maxed"), true);
                PopFx(ModL10n.T("全员技能学满", "All Skills Maxed"));
                RefreshDupeSkills();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void ToggleSurvivalBit(string label, int bit)
        {
            bool on = (_survivalMask & bit) != 0;
            if (ModUiTheme.ToggleButton(label, on, GUILayout.Height(24f)))
                SetSurvivalMask(on ? (_survivalMask & ~bit) : (_survivalMask | bit));
        }

        void ToggleSurvivalCheck(string label, int bit)
        {
            bool on = (_survivalMask & bit) != 0;
            bool next = ModUiTheme.DrawCheck(on, label);
            if (next != on)
                SetSurvivalMask(next ? (_survivalMask | bit) : (_survivalMask & ~bit));
        }

        void SetSurvivalMask(int mask)
        {
            int clean = mask & ModStorage.SurvivalAllMask;
            ModStorage.SavedSurvivalMask = clean;
            ModStorage.Save();
            string p, e;
            if (ExecOk("SURVIVAL " + clean.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                _survivalMask = clean;
                _nextProtectStatusPollAt = 0f;
                Log(clean == 0
                    ? ModL10n.T("[完成] 复制人保护与状态持续锁已全部关闭", "[Done] All Duplicant protections and vital locks disabled")
                    : ModL10n.T("[完成] 复制人保护已更新", "[Done] Duplicant protection updated"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void DoRescueDupesNow()
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk("HELPERCMD RESCUE_NOW", out p, out e))
            {
                int n = 0;
                string last = "";
                if (!string.IsNullOrEmpty(p) && p.StartsWith("rescued:", StringComparison.OrdinalIgnoreCase))
                {
                    int bar = p.IndexOf('|');
                    string nStr = bar >= 0 ? p.Substring(8, bar - 8) : p.Substring(8);
                    int.TryParse(nStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                    if (bar >= 0 && bar + 1 < p.Length) last = p.Substring(bar + 1).Trim();
                }
                if (n > 0)
                {
                    Log(ModL10n.F("[完成] 立即解救 {0} 名复制人：{1}", "[Done] Rescued {0} duplicant(s): {1}", n, last), true);
                    PopFx(ModL10n.F("已解救 {0} 名复制人", "Rescued {0} Dupe(s)", n));
                }
                else
                {
                    Log(ModL10n.T("[完成] 当前所有复制人均处于安全状态", "[Done] All duplicants are currently safe"), true);
                }
                PollProtectStatusMod();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void PollProtectStatusMod()
        {
            string p, e;
            if (!ExecOk("HELPERCMD PROTECT_STATUS", out p, out e) || string.IsNullOrEmpty(p)) return;
            int bar = p.IndexOf("|last:");
            if (p.StartsWith("count:", StringComparison.OrdinalIgnoreCase) && bar > 6)
            {
                int cnt;
                if (int.TryParse(p.Substring(6, bar - 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt))
                    _protectRescueCount = cnt;
                _protectLastMsg = p.Substring(bar + 6).Trim();
            }
        }

        void RefreshDupeSkills()
        {
            _dupesSkill.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD DUPESKILLLIST", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 4) continue;
                int id, pts;
                if (!int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                int.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out pts);
                _dupesSkill.Add(new DupeSkillRow { InstId = id, Points = pts, Model = c[2], Name = c[3] });
            }
        }

        void AddDupePoints(DupeSkillRow r, int add)
        {
            EnsureBackupOnce();
            string p, e;
            if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD DUPESKILLADD {0} {1}", r.InstId, add), out p, out e))
            {
                Log(ModL10n.F("[完成] {0} 技能点 +{1}", "[Done] {0} skill points +{1}", r.Name, add), true);
                RefreshDupeSkills();
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
        }

        void RefreshDupesFull()
        {
            _dupesFull.Clear();
            string p, e;
            if (!ExecOk("HELPERCMD DUPELIST", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 5) continue;
                int id;
                if (!int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                DupeFullRow row = new DupeFullRow { InstId = id, Name = c[1], Model = c[2] };
                string[] ap = c[3].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int a = 0; a < ap.Length; a++)
                {
                    int col = ap[a].IndexOf(':');
                    if (col <= 0) continue;
                    int val;
                    if (int.TryParse(ap[a].Substring(col + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                        row.Attrs[ap[a].Substring(0, col)] = val;
                }
                string[] tp = c[4].Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int t = 0; t < tp.Length; t++)
                {
                    string[] tf = tp[t].Split(':');
                    if (tf.Length >= 3)
                    {
                        row.Traits.Add(new DupeTraitItem
                        {
                            Id = tf[0],
                            Name = tf[1],
                            Positive = tf[2] == "1",
                            Desc = tf.Length > 3 ? tf[3] : ""
                        });
                    }
                }
                if (c.Length >= 6 && !string.IsNullOrEmpty(c[5]))
                {
                    string[] ap2 = c[5].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int a = 0; a < ap2.Length; a++)
                    {
                        int col = ap2[a].IndexOf(':');
                        string aid = (col >= 0 ? ap2[a].Substring(0, col) : ap2[a]).Trim();
                        if (aid.Length > 0 && !ListContainsIgnoreCase(row.Aptitudes, aid))
                            row.Aptitudes.Add(aid);
                    }
                }
                _dupesFull.Add(row);
            }
            _dupeAttrInputsDirty = true;
            _dupeAptsDirty = true;
        }

        void RefreshTraitCatalog()
        {
            if (_traitCatalogFromGame) return;
            string p, e;
            if (ExecOk("HELPERCMD TRAITCATALOG", out p, out e))
            {
                List<DupeTraitItem> live = new List<DupeTraitItem>();
                string[] lines = p.Replace("\r\n", "\n").Split('\n');
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] c = lines[i].Split('|');
                    if (c.Length < 4) continue;
                    live.Add(new DupeTraitItem
                    {
                        Id = c[0],
                        Name = c[1],
                        Positive = c[2] == "1",
                        Category = c[3],
                        Desc = c.Length > 4 ? c[4] : ""
                    });
                }
                if (live.Count > 0)
                {
                    _traitCatalog.Clear();
                    _traitCatalog.AddRange(live);
                    _traitCatalogFromGame = true;
                    return;
                }
            }
            if (_traitCatalog.Count == 0)
            {
                for (int i = 0; i < ModStorage.FallbackTraits.GetLength(0); i++)
                {
                    _traitCatalog.Add(new DupeTraitItem
                    {
                        Id = ModStorage.FallbackTraits[i, 0],
                        Name = ModL10n.T(ModStorage.FallbackTraits[i, 1], ModStorage.FallbackTraits[i, 2]),
                        Positive = ModStorage.FallbackTraits[i, 3] == "1",
                        Category = ModStorage.FallbackTraits[i, 4],
                        Desc = ""
                    });
                }
            }
        }

        void EnsureSkillGroupsLoaded()
        {
            if (_skillGroupsFromGame) return;
            string p, e;
            if (ExecOk("HELPERCMD SKILLGROUPS", out p, out e))
            {
                List<ModSkillGroupItem> live = new List<ModSkillGroupItem>();
                string[] lines = p.Replace("\r\n", "\n").Split('\n');
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] c = lines[i].Split('|');
                    if (c.Length < 3) continue;
                    live.Add(new ModSkillGroupItem
                    {
                        Id = c[0].Trim(),
                        Name = c[1].Trim(),
                        AllowApt = c[2].Trim() == "1"
                    });
                }
                if (live.Count > 0)
                {
                    _skillGroups.Clear();
                    _skillGroups.AddRange(live);
                    _skillGroupsFromGame = true;
                    return;
                }
            }
            if (_skillGroups.Count == 0)
            {
                for (int i = 0; i < ModStorage.FallbackSkillGroups.GetLength(0); i++)
                {
                    _skillGroups.Add(new ModSkillGroupItem
                    {
                        Id = ModStorage.FallbackSkillGroups[i, 0],
                        Name = ModL10n.T(ModStorage.FallbackSkillGroups[i, 1], ModStorage.FallbackSkillGroups[i, 2]),
                        AllowApt = true
                    });
                }
            }
        }

        void RefreshTraitRules()
        {
            if (_traitRulesFromGame) return;
            string p, e;
            if (!ExecOk("HELPERCMD TRAITRULES", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            Dictionary<string, ModTraitRuleItem> live = new Dictionary<string, ModTraitRuleItem>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 2) continue;
                live[c[0].Trim()] = new ModTraitRuleItem
                {
                    Id = c[0].Trim(),
                    Pool = c[1].Trim(),
                    ReqDlcs = c.Length > 2 ? c[2].Trim() : "",
                    ForbDlcs = c.Length > 3 ? c[3].Trim() : "",
                    MutTraits = c.Length > 4 ? c[4].Trim() : "",
                    MutApts = c.Length > 5 ? c[5].Trim() : ""
                };
            }
            if (live.Count > 0)
            {
                _traitRules.Clear();
                foreach (KeyValuePair<string, ModTraitRuleItem> kv in live)
                    _traitRules[kv.Key] = kv.Value;
                _traitRulesFromGame = true;
            }
        }
    }
}
