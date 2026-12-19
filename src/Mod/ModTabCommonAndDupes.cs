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

        sealed class DupeFullRow
        {
            public int InstId;
            public string Name = "";
            public string Model = "";
            public readonly Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public readonly List<DupeTraitItem> Traits = new List<DupeTraitItem>();
        }

        float _speedActive = 1f;
        float _stressCapActive = -1f;
        float _moraleExpActive = -1f;
        int _moraleBoostActive = -1;
        float _workSpeedActive;
        string _workSpeedInput = "50";
        int _survivalMask;
        bool _printPodLock;

        static readonly float[] ModSpeedStops = new float[] { 0.5f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f, 5f, 6f, 7f };
        static readonly float[] ModSpeedWeights = new float[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10.25f, 11.5f };
        bool _speedDragging;

        readonly List<DupeSkillRow> _dupesSkill = new List<DupeSkillRow>();
        readonly List<DupeFullRow> _dupesFull = new List<DupeFullRow>();
        readonly List<DupeTraitItem> _traitCatalog = new List<DupeTraitItem>();
        int _selDupeIdx;
        string _dupeAttrValInput = "20";
        int _selAttrIdx;
        string _traitFilter = "";
        Vector2 _tabCommonScroll, _tabDupeScroll, _dupeSkillScroll, _dupeTraitScroll;
        int _dupeSubTab; // 0=技能与生存锁 1=12维属性与特质编辑

        void DrawTabCommon()
        {
            _tabCommonScroll = GUILayout.BeginScrollView(_tabCommonScroll);
            GUI.enabled = _inSave;

            ModUiTheme.BeginCard(ModL10n.T("研究与全图", "Research & Exploration"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("全部科技解锁 (F5)", "Unlock All Research (F5)"), ModUiTheme.AccButtonStyle)) DoResearchAll();
            if (GUILayout.Button(ModL10n.T("解锁当前选中科技及前置 (F9)", "Unlock Selected Tech Path (F9)"), ModUiTheme.ButtonStyle)) DoResearchCurrentPath();
            if (GUILayout.Button(ModL10n.T("揭开全图迷雾", "Reveal Entire Map"), ModUiTheme.ButtonStyle)) DoRevealMap();
            if (GUILayout.Button(ModL10n.T("完成全间歇泉分析", "Analyze All Geysers"), ModUiTheme.ButtonStyle))
            {
                string p, e;
                if (ExecOk("HELPERCMD STUDYALL", out p, out e)) Log(ModL10n.T("[完成] 已完成全部间歇泉分析", "[Done] All geysers analyzed"), true);
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("游戏倍速（0.5x–7x 滑动挡位，退出自动恢复）", "Game Speed (0.5x–7x Stepped Slider, Auto-restores 1x)"));
            DrawModSpeedSlider();
            GUILayout.BeginHorizontal();
            for (int i = 0; i < ModSpeedStops.Length; i++)
            {
                float spd = ModSpeedStops[i];
                string lbl = spd.ToString("0.##", CultureInfo.InvariantCulture) + "×";
                bool on = Math.Abs(_speedActive - spd) < 0.01f;
                if (GUILayout.Button(lbl, on ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Height(22f)))
                    SetGameSpeed(spd);
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("打印舱与状态调节", "Printing Pod & Colony Status"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("立即刷新打印舱", "Reset Pod Cooldown"), ModUiTheme.AccButtonStyle))
            {
                string p, e;
                if (ExecOk("HELPERCMD PRINTPOD", out p, out e))
                {
                    Log(ModL10n.T("[完成] 打印舱已就绪", "[Done] Printing Pod ready"), true);
                    PopFx(ModL10n.T("打印舱已就绪", "Printing Pod Ready"));
                }
                else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
            }
            if (ModUiTheme.ToggleButton(ModL10n.T("打印舱无限立刻就绪", "Keep Pod Always Ready"), _printPodLock))
            {
                _printPodLock = !_printPodLock;
                ModStorage.SavedPrintPodLock = _printPodLock;
                ModStorage.Save();
                string p, e;
                if (ExecOk("PRINTPODLOCK " + (_printPodLock ? "1" : "0"), out p, out e))
                    Log(_printPodLock ? ModL10n.T("[完成] 打印舱持续锁定：开（已记住）", "[Done] Always-ready Printing Pod: ON (saved)")
                        : ModL10n.T("[完成] 打印舱持续锁定：关", "[Done] Always-ready Printing Pod: OFF"), true);
            }
            if (GUILayout.Button(ModL10n.T("全员状态一键补满", "Restore All Stats Now"), ModUiTheme.ButtonStyle)) DoHealAllNow();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("压力锁 ≤ 10%", "Cap Stress <= 10%"), _stressCapActive >= 0f && _stressCapActive <= 10f))
                SetStressCap(_stressCapActive >= 0f ? -1f : 10f);
            if (ModUiTheme.ToggleButton(ModL10n.T("绝对零压力 (0%)", "Zero Stress (0%)"), _stressCapActive == 0f))
                SetStressCap(_stressCapActive == 0f ? -1f : 0f);
            if (ModUiTheme.ToggleButton(ModL10n.T("全体士气 +20", "All Morale +20"), _moraleBoostActive == 20))
                SetMoraleAll(_moraleBoostActive == 20 ? -1 : 20);
            if (ModUiTheme.ToggleButton(ModL10n.T("全体士气 +50", "All Morale +50"), _moraleBoostActive == 50))
                SetMoraleAll(_moraleBoostActive == 50 ? -1 : 50);
            if (ModUiTheme.ToggleButton(ModL10n.T("士气需求锁 ≤ 10", "Cap Morale Need <= 10"), _moraleExpActive >= 0f))
                SetMoraleExp(_moraleExpActive >= 0f ? -1f : 10f);
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            GUI.enabled = true;
            GUILayout.EndScrollView();
        }

        void DrawTabDupes()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("技能 · 提速 · 生存锁", "Skills · Work Speed · Locks"), _dupeSubTab == 0 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
                _dupeSubTab = 0;
            if (GUILayout.Button(ModL10n.T("12 项属性与特质编辑", "12 Attributes & Traits Editor"), _dupeSubTab == 1 ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
            {
                _dupeSubTab = 1;
                if (_inSave) { RefreshDupesFull(); RefreshTraitCatalog(); }
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            GUI.enabled = _inSave;
            if (_dupeSubTab == 0) DrawDupeSkillsAndSurvival();
            else DrawDupeAttrTraitEditor();
            GUI.enabled = true;
        }

        void DrawDupeSkillsAndSurvival()
        {
            _tabDupeScroll = GUILayout.BeginScrollView(_tabDupeScroll);

            ModUiTheme.BeginCard(ModL10n.T("技能与工作效率", "Skills & Work Speed"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("全体技能点 +1 (F6)", "All +1 Skill Point (F6)"), ModUiTheme.AccButtonStyle)) DoSkillAddAll();
            if (GUILayout.Button(ModL10n.T("全员技能学满 (F7)", "Max All Skills (F7)"), ModUiTheme.ButtonStyle)) DoSkillMaxAll();
            if (GUILayout.Button(ModL10n.T("刷新复制人列表", "Refresh Duplicants"), ModUiTheme.ButtonStyle)) RefreshDupeSkills();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _workSpeedInput = ModUiTheme.LabeledInput(ModL10n.T("全员建造/挖掘/机械/移速 +", "Build/Dig/Machinery/Move +"), _workSpeedInput, 175f, 46f);
            if (GUILayout.Button(ModL10n.T("开启提速", "Apply Boost"), ModUiTheme.AccButtonStyle, GUILayout.Width(82f)))
            {
                float wv;
                if (float.TryParse(_workSpeedInput, NumberStyles.Float, CultureInfo.InvariantCulture, out wv))
                    SetWorkSpeedMod(Math.Max(0f, Math.Min(500f, wv)));
            }
            if (ModUiTheme.ToggleButton("+50", Math.Abs(_workSpeedActive - 50f) < 0.1f, GUILayout.Width(44f))) SetWorkSpeedMod(50f);
            if (ModUiTheme.ToggleButton("+200", Math.Abs(_workSpeedActive - 200f) < 0.1f, GUILayout.Width(50f))) SetWorkSpeedMod(200f);
            if (GUILayout.Button(ModL10n.T("恢复原速", "Reset"), ModUiTheme.ButtonStyle, GUILayout.Width(68f)))
                SetWorkSpeedMod(0f);
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("5 项生存状态持续锁", "5 Continuous Survival Locks"));
            GUILayout.BeginHorizontal();
            ToggleSurvivalBit(ModL10n.T("满体力", "Full Stamina"), 1);
            ToggleSurvivalBit(ModL10n.T("满氧气", "Full Oxygen"), 2);
            ToggleSurvivalBit(ModL10n.T("满卡路里", "Full Calories"), 4);
            ToggleSurvivalBit(ModL10n.T("满生命值", "Full Health"), 8);
            ToggleSurvivalBit(ModL10n.T("永不内急", "No Bladder"), 16);
            if (ModUiTheme.ToggleButton(ModL10n.T("全开", "All On"), (_survivalMask & 31) == 31)) SetSurvivalMask(31);
            if (GUILayout.Button(ModL10n.T("全关", "All Off"), ModUiTheme.ChipOffStyle)) SetSurvivalMask(0);
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.F("指定复制人技能点 ({0} 人)", "Per-Duplicant Skill Points ({0})", _dupesSkill.Count));
            if (_dupesSkill.Count == 0 && _inSave)
                GUILayout.Label(ModL10n.T("点击上方「刷新复制人列表」载入", "Click 'Refresh Duplicants' above to load"), ModUiTheme.SubLabelStyle);
            _dupeSkillScroll = GUILayout.BeginScrollView(_dupeSkillScroll, GUILayout.Height(210f));
            for (int i = 0; i < _dupesSkill.Count; i++)
            {
                DupeSkillRow r = _dupesSkill[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(r.Name + (r.Model.Contains("Bionic") ? ModL10n.T(" [仿生]", " [Bionic]") : ""), ModUiTheme.LabelStyle, GUILayout.Width(190f));
                GUILayout.Label(ModL10n.F("可用 {0} 点", "{0} pts", r.Points), ModUiTheme.SubLabelStyle, GUILayout.Width(90f));
                if (GUILayout.Button("+1", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) AddDupePoints(r, 1);
                if (GUILayout.Button("+5", ModUiTheme.ChipOffStyle, GUILayout.Width(38f))) AddDupePoints(r, 5);
                if (GUILayout.Button("+10", ModUiTheme.AccButtonStyle, GUILayout.Width(42f))) AddDupePoints(r, 10);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            ModUiTheme.EndCard();

            GUILayout.EndScrollView();
        }

        void DrawDupeAttrTraitEditor()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ModL10n.T("刷新复制人与特质库", "Refresh Dupes & Traits"), ModUiTheme.AccButtonStyle))
            {
                RefreshDupesFull();
                RefreshTraitCatalog();
            }
            GUILayout.Label(ModL10n.F("已加载 {0} 名复制人 · {1} 项特质", "Loaded {0} Duplicants · {1} Traits", _dupesFull.Count, _traitCatalog.Count), ModUiTheme.SubLabelStyle);
            GUILayout.EndHorizontal();

            if (_dupesFull.Count == 0) return;
            if (_selDupeIdx >= _dupesFull.Count) _selDupeIdx = 0;

            GUILayout.BeginHorizontal();
            for (int i = 0; i < _dupesFull.Count; i++)
            {
                if (i > 0 && i % 7 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                if (ModUiTheme.ToggleButton(_dupesFull[i].Name, _selDupeIdx == i))
                    _selDupeIdx = i;
            }
            GUILayout.EndHorizontal();

            DupeFullRow dupe = _dupesFull[_selDupeIdx];
            GUILayout.Space(4f);

            ModUiTheme.BeginCard(ModL10n.T("12 项基础属性：", "12 Core Attributes: ") + dupe.Name);
            GUILayout.BeginHorizontal();
            int attrCnt = ModStorage.DupeAttrDefs.GetLength(0);
            for (int i = 0; i < attrCnt; i++)
            {
                if (i > 0 && i % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                string aid = ModStorage.DupeAttrDefs[i, 0];
                string alabel = ModL10n.AttrName(aid);
                int curVal;
                dupe.Attrs.TryGetValue(aid, out curVal);
                if (ModUiTheme.ToggleButton(alabel + ":" + curVal, _selAttrIdx == i))
                {
                    _selAttrIdx = i;
                    _dupeAttrValInput = curVal.ToString(CultureInfo.InvariantCulture);
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            string curAid = ModStorage.DupeAttrDefs[_selAttrIdx, 0];
            string curAName = ModL10n.AttrName(curAid);
            _dupeAttrValInput = ModUiTheme.LabeledInput(curAName + ModL10n.T(" 设为", " ="), _dupeAttrValInput, 92f, 48f);
            if (GUILayout.Button(ModL10n.T("修改该项", "Set Selected"), ModUiTheme.AccButtonStyle, GUILayout.Width(90f)))
            {
                int val;
                if (int.TryParse(_dupeAttrValInput, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                {
                    EnsureBackupOnce();
                    string p, e;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD SETATTR {0} {1} {2}", dupe.InstId, curAid, val), out p, out e))
                    {
                        dupe.Attrs[curAid] = val;
                        Log(ModL10n.T("[完成] ", "[Done] ") + dupe.Name + " " + curAName + " -> " + val, true);
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
            }
            if (GUILayout.Button(ModL10n.T("全 12 项设为同值", "Set All 12"), ModUiTheme.ButtonStyle, GUILayout.Width(114f)))
            {
                int val;
                if (int.TryParse(_dupeAttrValInput, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                {
                    EnsureBackupOnce();
                    int okCnt = 0;
                    for (int a = 0; a < attrCnt; a++)
                    {
                        string aid = ModStorage.DupeAttrDefs[a, 0];
                        string p, e;
                        if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD SETATTR {0} {1} {2}", dupe.InstId, aid, val), out p, out e))
                        {
                            dupe.Attrs[aid] = val;
                            okCnt++;
                        }
                    }
                    Log(ModL10n.F("[完成] {0} 已更新 {1}/12 项属性为 {2}", "[Done] {0}: updated {1}/12 attributes to {2}", dupe.Name, okCnt, val), true);
                }
            }
            GUILayout.EndHorizontal();
            ModUiTheme.EndCard();

            ModUiTheme.BeginCard(ModL10n.T("当前特质（点击移除）与新增特质", "Current Traits (Click to Remove) & Add Trait"));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < dupe.Traits.Count; i++)
            {
                if (i > 0 && i % 5 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                DupeTraitItem tr = dupe.Traits[i];
                if (GUILayout.Button("× " + tr.Name, tr.Positive ? ModUiTheme.ChipOnStyle : ModUiTheme.DangerButtonStyle))
                {
                    EnsureBackupOnce();
                    string p, e;
                    if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD REMOVETRAIT {0} {1}", dupe.InstId, tr.Id), out p, out e))
                    {
                        Log(ModL10n.T("[完成] 已移除特质：", "[Done] Removed trait: ") + tr.Name, true);
                        RefreshDupesFull();
                        break;
                    }
                    else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _traitFilter = ModUiTheme.LabeledInput(ModL10n.T("筛选特质", "Filter"), _traitFilter, 56f, 160f);
            GUILayout.Label(ModL10n.T("点击下方任意特质即可添加到 ", "Click any trait below to add to ") + dupe.Name, ModUiTheme.SubLabelStyle);
            GUILayout.EndHorizontal();

            _dupeTraitScroll = GUILayout.BeginScrollView(_dupeTraitScroll, GUILayout.Height(150f));
            string kw = (_traitFilter ?? "").Trim();
            for (int i = 0; i < _traitCatalog.Count; i++)
            {
                DupeTraitItem tc = _traitCatalog[i];
                if (kw.Length > 0 && tc.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    tc.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label((tc.Positive ? "[+] " : "[-] ") + tc.Name + " (" + tc.Category + ")", ModUiTheme.LabelStyle, GUILayout.Width(250f));
                GUILayout.Label(tc.Desc, ModUiTheme.SubLabelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(ModL10n.T("添加", "Add"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f)))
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
            ModUiTheme.EndCard();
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
            Rect r = GUILayoutUtility.GetRect(220f, 30f, GUILayout.ExpandWidth(true));
            float left = r.x + 12f;
            float right = r.xMax - 12f;
            float cy = r.y + 13f;
            float trackW = Math.Max(40f, right - left);

            ModUiTheme.DrawSolidRect(new Rect(left, cy - 3f, trackW, 6f), ModUiTheme.Input);
            int curIdx = 1;
            float best = Math.Abs(ModSpeedStops[0] - _speedActive);
            for (int i = 1; i < ModSpeedStops.Length; i++)
            {
                float d = Math.Abs(ModSpeedStops[i] - _speedActive);
                if (d < best) { best = d; curIdx = i; }
            }
            float thumbX = left + trackW * (ModSpeedWeights[curIdx] / 11.5f);
            ModUiTheme.DrawSolidRect(new Rect(left, cy - 3f, Math.Max(2f, thumbX - left), 6f), ModUiTheme.Acc);
            for (int i = 0; i < ModSpeedStops.Length; i++)
            {
                float sx = left + trackW * (ModSpeedWeights[i] / 11.5f);
                bool major = Math.Abs(ModSpeedStops[i] - 1f) < 0.01f || Math.Abs(ModSpeedStops[i] - 5f) < 0.01f;
                float h = major ? 10f : 6f;
                ModUiTheme.DrawSolidRect(new Rect(sx - 1f, cy - h * 0.5f, 2f, h), i <= curIdx ? ModUiTheme.CardDark : ModUiTheme.Sub);
            }
            ModUiTheme.DrawSolidRect(new Rect(thumbX - 6f, cy - 8f, 12f, 16f), ModUiTheme.AccHover);

            Event ev = Event.current;
            if (ev != null && (ev.type == EventType.MouseDown || (_speedDragging && ev.type == EventType.MouseDrag)) && ev.button == 0)
            {
                if (r.Contains(ev.mousePosition) || _speedDragging)
                {
                    _speedDragging = true;
                    float frac = Math.Max(0f, Math.Min(1f, (ev.mousePosition.x - left) / trackW));
                    float wTarget = frac * 11.5f;
                    int hit = 0;
                    float hd = Math.Abs(ModSpeedWeights[0] - wTarget);
                    for (int i = 1; i < ModSpeedWeights.Length; i++)
                    {
                        float d = Math.Abs(ModSpeedWeights[i] - wTarget);
                        if (d < hd) { hd = d; hit = i; }
                    }
                    if (Math.Abs(ModSpeedStops[hit] - _speedActive) > 0.01f)
                        SetGameSpeed(ModSpeedStops[hit]);
                    ev.Use();
                }
            }
            else if (ev != null && _speedDragging && ev.type == EventType.MouseUp)
            {
                _speedDragging = false;
                ev.Use();
            }
        }

        void SetGameSpeed(float spd)
        {
            string fmt = spd.ToString("0.##", CultureInfo.InvariantCulture);
            string p, e;
            if (ExecOk("SPEED " + fmt, out p, out e))
            {
                _speedActive = spd;
                Log(ModL10n.T("[完成] 游戏倍速：", "[Done] Game speed: ") + fmt + "×", true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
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
            if (ModUiTheme.ToggleButton(label, on))
                SetSurvivalMask(on ? (_survivalMask & ~bit) : (_survivalMask | bit));
        }

        void SetSurvivalMask(int mask)
        {
            ModStorage.SavedSurvivalMask = mask & 31;
            ModStorage.Save();
            string p, e;
            if (ExecOk("SURVIVAL " + mask.ToString(CultureInfo.InvariantCulture), out p, out e))
            {
                _survivalMask = mask;
                Log(mask == 0
                    ? ModL10n.T("[完成] 生存状态持续锁已全部关闭", "[Done] All survival locks disabled")
                    : ModL10n.T("[完成] 生存状态持续锁已更新", "[Done] Survival locks updated"), true);
            }
            else Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(e), true);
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
                Log("[完成] " + r.Name + " 技能点 +" + add, true);
                RefreshDupeSkills();
            }
            else Log("[失败] " + e, true);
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
                _dupesFull.Add(row);
            }
        }

        void RefreshTraitCatalog()
        {
            if (_traitCatalog.Count > 0) return;
            string p, e;
            if (!ExecOk("HELPERCMD TRAITCATALOG", out p, out e)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('|');
                if (c.Length < 4) continue;
                _traitCatalog.Add(new DupeTraitItem
                {
                    Id = c[0],
                    Name = c[1],
                    Positive = c[2] == "1",
                    Category = c[3],
                    Desc = c.Length > 4 ? c[4] : ""
                });
            }
        }
    }
}
