using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost : MonoBehaviour
    {
        public static ModHost Instance { get; private set; }

        const int WIN_CAPSULE = 26001;
        const int WIN_MAIN = 26002;
        const int WIN_INFO = 26003;
        const int WIN_GEYSER = 26004;
        const int WIN_GAS = 26005;
        const int WIN_MAP = 26006;
        const int WIN_AUTO = 26007;
        const int WIN_GUIDE = 26008;
        const int WIN_TECHTREE = 26009;

        bool _showMain;
        bool _showTechTree;
        bool _capsuleExpanded;
        int _tabIndex;
        bool _inSave;
        float _enteredSaveAt;
        float _nextColonyPollAt;
        float _nextLangPollAt;
        float _nextResearchStepAt;
        bool _pendingRestoreToggles;
        float _restoreTogglesAt;
        bool _moraleRestoreRetry;
        float _capsuleAlpha = 0.42f;
        bool _autoBackupDoneThisSave;
        bool _selfTestDone;
        bool _guiRenderedOnce;

        // 3-layer click-through & keyboard isolation state
        int _lastInputFrame = -1;
        bool _mouseDownOnMod;
        bool _mouseDownOutsideMod;
        bool _captureReleaseGrace;
        bool _typingInMod;
        bool _weBlockedGame;
        bool _weLockedCam;

        static FieldInfo s_devShowImGuiField;
        static FieldInfo s_devWantInputField;
        static bool s_devFieldsResolved;

        // Resolution & force-kill-safe rect persistence
        int _lastScreenW;
        int _lastScreenH;
        bool _rectsDirty;
        float _lastRectPersistAt;

        string _colonyInfoText = "";
        string _achText = "";
        string _savePathCache = "";
        string _saveKey = "";
        string _saveName = "";
        string _researchStatusText = "";
        string _researchWarnText = "";
        string _researchErrText = "";
        string _researchLastLogKey = "";
        string _toastMsg = "";
        bool _toastIsErr;
        float _toastUntil;

        Rect _capsuleRect;
        Rect _mainRect;
        Rect _infoRect;
        Rect _geyserRect;
        Rect _gasRect;
        Rect _mapRect;
        Rect _autoRect;
        Rect _techTreeRect;

        readonly List<string> _logs = new List<string>();
        Vector2 _logScroll;

        public static ModHost EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("ONITrainerMod_Host");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ModHost>();
            return Instance;
        }

        public static void SyncInputIsolationFromPatch()
        {
            if (Instance != null)
                Instance.SyncInputIsolation();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            ModL10n.RefreshFromGame();
            ModStorage.EnsureLoaded();
            _showGuide = !ModStorage.GuideDismissed;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
            InitWindowRects();
            _colonyInfoText = ModL10n.T("主菜单 · 等待加载存档", "Main Menu · Waiting for Colony");
            Log(ModL10n.T("[就绪] ONI-Trainer 游戏助手已开启，按 Alt+~ 或 F11 展开主面板",
                "[Ready] ONI-Trainer loaded. Press Alt+~ or F11 to open main panel"), false);
        }

        void InitWindowRects()
        {
            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;
            float cx = ModStorage.CapsuleX >= 0f ? ModStorage.CapsuleX : Math.Max(12f, (vw - 440f) * 0.5f);
            _capsuleRect = new Rect(cx, Math.Max(4f, ModStorage.CapsuleY), 440f, 38f);
            _mainRect = new Rect(ModStorage.MainX, ModStorage.MainY, 790f, 600f);
            float ix = ModStorage.InfoX >= 0f ? ModStorage.InfoX : Math.Max(16f, vw - 356f);
            _infoRect = new Rect(ix, ModStorage.InfoY, 340f, 310f);
            float gx = ModStorage.GeyserX >= 0f ? ModStorage.GeyserX : Math.Max(16f, vw - 356f);
            _geyserRect = new Rect(gx, ModStorage.GeyserY, 340f, 220f);
            _gasRect = new Rect(ModStorage.GasX, ModStorage.GasY, 560f, 470f);
            _mapRect = new Rect(ModStorage.MapX, ModStorage.MapY, 560f, 470f);
            _autoRect = new Rect(ModStorage.AutoX, ModStorage.AutoY, 600f, 470f);
            _techTreeRect = new Rect(ModStorage.TechTreeX, ModStorage.TechTreeY, 960f, 600f);
            InitGuideRect(vw, vh);
        }

        void SyncRectsFromStorageOnScreenChange()
        {
            int w = Screen.width;
            int h = Screen.height;
            if (w <= 0 || h <= 0) return;
            if (w == _lastScreenW && h == _lastScreenH) return;
            _lastScreenW = w;
            _lastScreenH = h;
            InitWindowRects();
        }

        void Update()
        {
            ONIPreviewHelper.Entry.ModTickFrame();
            SyncRectsFromStorageOnScreenChange();

            if (Time.unscaledTime >= _nextLangPollAt)
            {
                _nextLangPollAt = Time.unscaledTime + 1.5f;
                bool prevEn = ModL10n.IsEnglish;
                ModL10n.RefreshFromGame();
                if (ModL10n.IsEnglish != prevEn && !_inSave)
                    _colonyInfoText = ModL10n.T("主菜单 · 等待加载存档", "Main Menu · Waiting for Colony");
            }

            bool curSave = ONIPreviewHelper.Entry.ModIsInSave();
            if (curSave != _inSave)
            {
                _inSave = curSave;
                OnSaveTransition(curSave);
            }

            if (_inSave)
            {
                if (_pendingRestoreToggles && Time.unscaledTime >= _restoreTogglesAt)
                {
                    RestoreSavedTogglesMod();
                }

                if (Time.unscaledTime >= _nextColonyPollAt)
                {
                    _nextColonyPollAt = Time.unscaledTime + 2.0f;
                    RefreshColonyHeader();
                }

                if (ModStorage.ResearchQueueAutoEnabled && Time.unscaledTime >= _nextResearchStepAt)
                {
                    _nextResearchStepAt = Time.unscaledTime + 2.5f;
                    TryAutoStepResearchPlan();
                }

                if (!_selfTestDone && _guiRenderedOnce && Time.unscaledTime - _enteredSaveAt >= 0.8f)
                {
                    TryRunSelfTestTrigger();
                }
            }

            if (_seedSearchActive)
                StepSeedSearchFrame();

            HandleGlobalHotkeys();
            SyncInputIsolation();
            FlushDirtyRectsIfNeeded(false);
        }

        void OnSaveTransition(bool entered)
        {
            ModL10n.RefreshFromGame();
            _autoBackupDoneThisSave = false;
            _savePathCache = "";
            _saveKey = "";
            _saveName = "";
            _researchStatusText = "";
            _researchWarnText = "";
            _researchErrText = "";
            _researchLastLogKey = "";
            _achText = "";
            ClearRuntimeCaches();

            if (entered)
            {
                _enteredSaveAt = Time.unscaledTime;
                _nextColonyPollAt = 0f;
                _nextResearchStepAt = Time.unscaledTime + 1.4f;
                _pendingRestoreToggles = true;
                _restoreTogglesAt = Time.unscaledTime + 0.8f;
                _moraleRestoreRetry = false;
                RefreshSaveIdentity();
                RefreshColonyHeader();
                RefreshAchievementHeader();
                SyncLogisticsToGame(false);
                Log(ModL10n.T("[状态] 已进入殖民地存档 · 功能就绪", "[Ready] Entered colony save · All tools active"), true);
            }
            else
            {
                _pendingRestoreToggles = false;
                _colonyInfoText = ModL10n.T("主菜单 · 等待加载存档", "Main Menu · Waiting for Colony");
                Log(ModL10n.T("[状态] 已回到主菜单（地图预览与种子筛选仍可用）",
                    "[Status] Returned to main menu (Seed Explorer remains active)"), false);
            }
        }

        void ClearRuntimeCaches()
        {
            _elements.Clear();
            _dupesSkill.Clear();
            _dupesFull.Clear();
            _traitCatalog.Clear();
            _geysers.Clear();
            _geyserCatalog.Clear();
            _logisticsBuildings.Clear();
            _diagText = "";
            _snapshots.Clear();
            _snapLoaded = false;
            _speedActive = 1f;
            _stressCapActive = -1f;
            _moraleExpActive = -1f;
            _moraleBoostActive = -1;
            _workSpeedActive = 0f;
            _survivalMask = 0;
            _printPodLock = false;
            _techGraph = null;
        }

        void RestoreSavedTogglesMod()
        {
            _pendingRestoreToggles = false;
            List<string> restored = new List<string>();
            string p, e;

            if (ModStorage.SavedStressCap >= 0f && !_moraleRestoreRetry)
            {
                if (ExecOk("STRESS " + ModStorage.SavedStressCap.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _stressCapActive = ModStorage.SavedStressCap;
                    restored.Add(ModL10n.T("压力≤", "Stress<=") + _stressCapActive.ToString("0.#", CultureInfo.InvariantCulture) + "%");
                }
            }
            if (ModStorage.SavedMoraleBoost >= 0)
            {
                if (ExecOk("HELPERCMD MORALEALL " + ModStorage.SavedMoraleBoost.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _moraleBoostActive = ModStorage.SavedMoraleBoost;
                    if (p != null && p.IndexOf("done:0", StringComparison.OrdinalIgnoreCase) >= 0 && !_moraleRestoreRetry)
                    {
                        _moraleRestoreRetry = true;
                        _pendingRestoreToggles = true;
                        _restoreTogglesAt = Time.unscaledTime + 1.8f;
                    }
                    else
                    {
                        restored.Add(ModL10n.T("士气+", "Morale+") + _moraleBoostActive);
                    }
                }
            }
            if (ModStorage.SavedMoraleExp >= 0f && !_moraleRestoreRetry)
            {
                if (ExecOk("MORALEEXP " + ModStorage.SavedMoraleExp.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _moraleExpActive = ModStorage.SavedMoraleExp;
                    restored.Add(ModL10n.T("需求≤", "Need<=") + _moraleExpActive.ToString("0.#", CultureInfo.InvariantCulture));
                }
            }
            if (ModStorage.SavedWorkSpeed > 0f && !_moraleRestoreRetry)
            {
                if (ExecOk("HELPERCMD WORKSPEED " + ModStorage.SavedWorkSpeed.ToString("0.#", CultureInfo.InvariantCulture), out p, out e))
                {
                    _workSpeedActive = ModStorage.SavedWorkSpeed;
                    restored.Add(ModL10n.T("效率+", "Work+") + _workSpeedActive.ToString("0.#", CultureInfo.InvariantCulture));
                }
            }
            if (ModStorage.SavedSurvivalMask != 0 && !_moraleRestoreRetry)
            {
                if (ExecOk("SURVIVAL " + ModStorage.SavedSurvivalMask.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _survivalMask = ModStorage.SavedSurvivalMask;
                    restored.Add(ModL10n.T("生存锁", "VitalLocks"));
                }
            }
            if (ModStorage.SavedPrintPodLock && !_moraleRestoreRetry)
            {
                if (ExecOk("PRINTPODLOCK 1", out p, out e))
                {
                    _printPodLock = true;
                    restored.Add(ModL10n.T("无限打印舱", "PodLock"));
                }
            }

            if (restored.Count > 0)
            {
                Log(ModL10n.T("[自动恢复] 已启用上次保存的功能：", "[Restored] Re-enabled saved settings: ") +
                    string.Join(", ", restored.ToArray()), false);
            }
        }

        void RefreshSaveIdentity()
        {
            if (!_inSave) return;
            string p, e;
            if (ExecOk("HELPERCMD SAVEINFO", out p, out e) && !string.IsNullOrEmpty(p) && p.StartsWith("saveinfo|", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = p.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    int c = parts[i].IndexOf(':');
                    if (c <= 0) continue;
                    string k = parts[i].Substring(0, c);
                    string v = parts[i].Substring(c + 1);
                    if (k == "key") _saveKey = v.Trim();
                    else if (k == "name") _saveName = DecodeModB64(v).Trim();
                    else if (k == "path") { string sp = DecodeModB64(v).Trim(); if (!string.IsNullOrEmpty(sp)) _savePathCache = sp; }
                }
                if (!string.IsNullOrEmpty(_saveKey))
                {
                    ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, _savePathCache, null, false);
                    return;
                }
            }
            if (string.IsNullOrEmpty(_saveKey))
            {
                string sp = ResolveSavePath();
                if (!string.IsNullOrEmpty(sp))
                {
                    _saveKey = "path_" + ShortModHash8(sp.ToLowerInvariant());
                    try { _saveName = System.IO.Path.GetFileNameWithoutExtension(sp); } catch { _saveName = sp; }
                    ModStorage.GetOrCreateSaveResearchPlan(_saveKey, _saveName, sp, null, false);
                }
            }
        }

        static string DecodeModB64(string b64)
        {
            try { return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((b64 ?? "").Trim())); }
            catch { return ""; }
        }

        static string ShortModHash8(string text)
        {
            uint h = 2166136261u;
            byte[] data = System.Text.Encoding.UTF8.GetBytes(text ?? "");
            for (int i = 0; i < data.Length; i++) { h ^= data[i]; h *= 16777619u; }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        void LogResearchOnce(string key, string msg)
        {
            if (string.IsNullOrEmpty(msg) || string.Equals(_researchLastLogKey, key, StringComparison.Ordinal)) return;
            _researchLastLogKey = key;
            Log(msg, false);
        }

        void ApplyResearchStepResult(string raw, ModResearchPlan plan, string err)
        {
            _researchErrText = "";
            _researchWarnText = "";
            if (!string.IsNullOrEmpty(err))
            {
                _researchErrText = ModL10n.HumanizeErr(err);
                _researchStatusText = _researchErrText;
                LogResearchOnce("err:" + err, ModL10n.T("[研究计划] 错误：", "[Research Plan] Error: ") + _researchErrText);
                return;
            }
            string[] segs = (raw ?? "").Split('|');
            string main = segs.Length > 0 ? segs[0].Trim() : "";
            for (int i = 1; i < segs.Length; i++)
            {
                if (segs[i].StartsWith("skipped:", StringComparison.OrdinalIgnoreCase))
                    _researchWarnText = ModL10n.F("已跳过当前 DLC 不存在的科技：{0}", "Skipped unavailable DLC techs: {0}", segs[i].Substring(8));
                else if (segs[i].StartsWith("prereq_pending:", StringComparison.OrdinalIgnoreCase))
                {
                    string pw = ModL10n.F("前置未完成，游戏将先研究：{0}", "Unmet prereq queued first: {0}", segs[i].Substring(15));
                    _researchWarnText = string.IsNullOrEmpty(_researchWarnText) ? pw : (_researchWarnText + " · " + pw);
                }
            }
            string modeTag = (plan != null && plan.IsSaveMode) ? ModL10n.T("存档模式", "Save Mode") : ModL10n.T("预案模式", "Preset");
            if (main.StartsWith("SET:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = main.Substring(4).Trim();
                string disp = ModTechCatalog.TechName(tid, tid);
                _researchStatusText = ModL10n.F("后台研发中：{0}", "Auto-researching: {0}", disp);
                LogResearchOnce("set:" + (plan != null ? plan.Name : "") + ":" + tid,
                    ModL10n.F("[研究计划·{0}] 后台自动研发：{1}", "[Research·{0}] Auto-started: {1}", modeTag, disp));
            }
            else if (main.StartsWith("BUSY:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = main.Substring(5).Trim();
                _researchStatusText = ModL10n.F("等待当前完成：{0}", "Waiting: {0}", ModTechCatalog.TechName(tid, tid));
            }
            else if (string.Equals(main, "ALLDONE", StringComparison.OrdinalIgnoreCase))
            {
                _researchStatusText = ModL10n.F("方案已全部完成：{0}", "Completed: {0}", plan != null ? plan.Name : "");
            }
            else if (main.StartsWith("NONE", StringComparison.OrdinalIgnoreCase))
            {
                _researchErrText = ModL10n.T("当前存档/DLC 中没有可匹配的方案科技。", "None of the plan's techs exist in this save/DLC.");
                _researchStatusText = _researchErrText;
                LogResearchOnce("none:" + main, ModL10n.T("[研究计划] 错误：", "[Research Plan] Error: ") + _researchErrText);
            }
        }

        void TryAutoStepResearchPlan()
        {
            if (string.IsNullOrEmpty(_saveKey)) RefreshSaveIdentity();
            ModResearchPlan plan = ModStorage.GetEffectiveResearchPlan(_saveKey);
            if (plan == null || plan.TechIds.Count == 0) return;
            List<string> ordered = new List<string>(plan.TechIds);
            EnforceModTopologicalOrder(ordered);
            string csv = string.Join(",", ordered.ToArray());
            string p, e;
            if (ExecOk("HELPERCMD RESEARCHPLAN_STEP " + csv + " 0", out p, out e))
                ApplyResearchStepResult(p, plan, null);
            else
                ApplyResearchStepResult(null, plan, e);
        }

        void HandleGlobalHotkeys()
        {
            if (!ModStorage.HotkeysEnabled) return;
            if (_typingInMod) return;

            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if ((alt && Input.GetKeyDown(KeyCode.BackQuote)) || Input.GetKeyDown(KeyCode.F11))
            {
                _showMain = !_showMain;
                Log(_showMain
                    ? ModL10n.T("[热键] 已展开主面板", "[Hotkey] Main panel opened")
                    : ModL10n.T("[热键] 已收起主面板", "[Hotkey] Main panel hidden"), false);
                return;
            }
            if (alt && Input.GetKeyDown(KeyCode.Z))
            {
                _capsuleExpanded = !_capsuleExpanded;
                return;
            }
            if (!_inSave) return;

            if (alt && Input.GetKeyDown(KeyCode.Alpha1)) { SetGameSpeed(1f); return; }
            if (alt && Input.GetKeyDown(KeyCode.Alpha2)) { SetGameSpeed(3f); return; }
            if (alt && Input.GetKeyDown(KeyCode.Alpha3)) { SetGameSpeed(7f); return; }

            if (Input.GetKeyDown(KeyCode.F5)) { DoResearchAll(); }
            else if (Input.GetKeyDown(KeyCode.F6)) { DoSkillAddAll(); }
            else if (Input.GetKeyDown(KeyCode.F7)) { DoSkillMaxAll(); }
            else if (Input.GetKeyDown(KeyCode.F8)) { DoSpawnSelectedElementAtCursor(); }
            else if (Input.GetKeyDown(KeyCode.F9)) { DoResearchCurrentPath(); }
            else if (Input.GetKeyDown(KeyCode.F10))
            {
                _showMain = true;
                _tabIndex = 1;
                RefreshDupeSkills();
            }
        }

        bool IsVirtualPointOverAnyVisibleModRect(Vector2 virtPt)
        {
            if (_capsuleRect.Contains(virtPt)) return true;
            if (_showGuide && _guideRect.Contains(virtPt)) return true;
            if (_showMain && _mainRect.Contains(virtPt)) return true;
            if (_showTechTree && _techTreeRect.Contains(virtPt)) return true;
            if (_inSave)
            {
                if (ModStorage.ShowInfoCard && _infoRect.Contains(virtPt)) return true;
                if (ModStorage.ShowGeyserTracker && _geyserRect.Contains(virtPt)) return true;
                if (ModStorage.ShowGasOverlay && _gasRect.Contains(virtPt)) return true;
                if (ModStorage.ShowMapOverlay && _mapRect.Contains(virtPt)) return true;
                if (ModStorage.ShowAutoOverlay && _autoRect.Contains(virtPt)) return true;
            }
            return false;
        }

        static bool IsKleiDevToolCapturing()
        {
            try
            {
                if (DevToolManager.Instance == null) return false;
                if (!s_devFieldsResolved)
                {
                    s_devFieldsResolved = true;
                    s_devShowImGuiField = typeof(DevToolManager).GetField("showImGui", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    s_devWantInputField = typeof(DevToolManager).GetField("doesImGuiWantInput", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                }
                bool show = s_devShowImGuiField != null && (bool)s_devShowImGuiField.GetValue(DevToolManager.Instance);
                bool want = s_devWantInputField != null && (bool)s_devWantInputField.GetValue(DevToolManager.Instance);
                return show && want;
            }
            catch
            {
                return false;
            }
        }

        void SyncInputIsolation()
        {
            Vector2 screenMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            Vector2 virtMouse = ModUiTheme.ScreenToVirtual(screenMouse);
            bool overMod = IsVirtualPointOverAnyVisibleModRect(virtMouse);

            int fc = Time.frameCount;
            if (_lastInputFrame != fc)
            {
                _lastInputFrame = fc;
                _captureReleaseGrace = false;

                bool downAny = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
                bool heldAny = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
                bool upAny = Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2);

                if (downAny)
                {
                    if (overMod)
                    {
                        _mouseDownOnMod = true;
                        _mouseDownOutsideMod = false;
                    }
                    else if (!_mouseDownOnMod)
                    {
                        _mouseDownOutsideMod = true;
                    }
                }

                if (!heldAny)
                {
                    if (_mouseDownOnMod && upAny)
                        _captureReleaseGrace = true;
                    _mouseDownOnMod = false;
                    _mouseDownOutsideMod = false;
                }
            }

            bool imGuiHot = false;
            bool typing = false;
            try
            {
                imGuiHot = GUIUtility.hotControl != 0;
                typing = !_mouseDownOutsideMod && (GUIUtility.keyboardControl != 0);
            }
            catch { }

            _typingInMod = typing;
            bool capturePointer = (!_mouseDownOutsideMod) && (overMod || _mouseDownOnMod || _captureReleaseGrace || imGuiHot);
            bool captureAll = capturePointer || typing;
            ApplyInputIsolationState(captureAll);
        }

        void ApplyInputIsolationState(bool captureAll)
        {
            if (captureAll)
            {
                if (!_weBlockedGame)
                {
                    _weBlockedGame = true;
                    CancelActiveGameInputs();
                }

                try { UnityMouseCatcherUI.SetEnabled(true); } catch { }
                try { KInputManager.devToolFocus = true; } catch { }
                try
                {
                    if (CameraController.Instance != null && !CameraController.Instance.DisableUserCameraControl)
                    {
                        CameraController.Instance.DisableUserCameraControl = true;
                        _weLockedCam = true;
                    }
                }
                catch { _weLockedCam = false; }
            }
            else if (_weBlockedGame)
            {
                _weBlockedGame = false;
                try
                {
                    if (_weLockedCam && CameraController.Instance != null)
                        CameraController.Instance.DisableUserCameraControl = false;
                }
                catch { }
                _weLockedCam = false;

                if (!IsKleiDevToolCapturing())
                {
                    try { UnityMouseCatcherUI.SetEnabled(false); } catch { }
                    try { KInputManager.devToolFocus = false; } catch { }
                }
            }
        }

        static void CancelActiveGameInputs()
        {
            try
            {
                KInputManager im = Global.GetInputManager();
                if (im != null)
                {
                    int n = im.GetControllerCount();
                    for (int i = 0; i < n; i++)
                    {
                        KInputController ctrl = im.GetController(i);
                        if (ctrl != null) ctrl.HandleCancelInput();
                    }
                }
            }
            catch { }

            try
            {
                if (PlayerController.Instance != null && PlayerController.Instance.IsDragging())
                    PlayerController.Instance.CancelDragging();
            }
            catch { }
        }

        internal void SetInputIsolationForTest(bool active)
        {
            ApplyInputIsolationState(active);
        }

        void RefreshColonyHeader()
        {
            string p, err;
            if (!ExecOk("HELPERCMD COLONYINFO", out p, out err))
            {
                _colonyInfoText = ModL10n.T("已进入存档", "In Colony");
                return;
            }
            int cycle = 0, dupes = 0;
            double pct = 0, stress = -1, morale = -1;
            string[] parts = p.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int c = parts[i].IndexOf(':');
                if (c <= 0) continue;
                string k = parts[i].Substring(0, c);
                string v = parts[i].Substring(c + 1);
                if (k == "cycle") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out cycle);
                else if (k == "pct") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pct);
                else if (k == "dupes") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dupes);
                else if (k == "stress") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out stress);
                else if (k == "morale") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out morale);
            }
            if (cycle > 0)
            {
                _colonyInfoText = ModL10n.F("第 {0} 周期 ({1:0}%) · {2} 人 · 均压 {3:0.#}% · 士气 {4:0.#}",
                    "Cycle {0} ({1:0}%) · {2} Dupes · Stress {3:0.#}% · Morale {4:0.#}",
                    cycle, pct * 100.0, dupes, stress < 0 ? 0 : stress, morale < 0 ? 0 : morale);
            }
        }

        void RefreshAchievementHeader()
        {
            string p, err;
            if (ExecOk("HELPERCMD ACHIEVEMENTSTATE", out p, out err))
            {
                _achText = p.Contains("debug:0") && p.Contains("sandbox:0")
                    ? ModL10n.T("成就正常", "Achievements Active")
                    : ModL10n.T("沙盒/调试模式已开启", "Debug/Sandbox Mode");
            }
        }

        void EnsureBackupOnce()
        {
            if (_autoBackupDoneThisSave || !_inSave) return;
            _autoBackupDoneThisSave = true;
            string sp = ResolveSavePath();
            if (!string.IsNullOrEmpty(sp))
            {
                string bak = ModStorage.AutoBackupOnce(sp);
                if (!string.IsNullOrEmpty(bak))
                    Log(ModL10n.T("[保护] 已自动备份存档：", "[Backup] Safety colony backup created: ") + Path.GetFileName(bak), false);
            }
        }

        string ResolveSavePath()
        {
            if (!string.IsNullOrEmpty(_savePathCache)) return _savePathCache;
            string p, err;
            if (ExecOk("HELPERCMD SAVEPATH", out p, out err)) _savePathCache = p.Trim();
            return _savePathCache;
        }

        void PopFx(string text)
        {
            if (!ModStorage.PopFxEnabled || !_inSave || string.IsNullOrEmpty(text)) return;
            ONIPreviewHelper.Entry.ModExec("HELPERCMD POPFX " + text.Replace('\n', ' '));
        }

        string ExecRaw(string cmd)
        {
            return ONIPreviewHelper.Entry.ModExec(cmd);
        }

        bool ExecOk(string cmd, out string payload, out string err)
        {
            string raw = ONIPreviewHelper.Entry.ModExec(cmd) ?? "";
            if (string.Equals(raw, "OK", StringComparison.OrdinalIgnoreCase))
            {
                payload = "";
                err = null;
                return true;
            }
            if (raw.StartsWith("OK ", StringComparison.OrdinalIgnoreCase))
            {
                payload = raw.Substring(3);
                err = null;
                return true;
            }
            payload = null;
            err = raw;
            return false;
        }

        void Log(string msg, bool showToast)
        {
            string line = "[" + System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "] " + msg;
            _logs.Add(line);
            if (_logs.Count > 150) _logs.RemoveAt(0);
            _logScroll.y = 100000f;
            if (showToast)
            {
                _toastMsg = msg;
                _toastIsErr = msg.StartsWith("[失败]") || msg.StartsWith("[Failed]");
                _toastUntil = Time.unscaledTime + 3.2f;
            }
        }

        void OnGUI()
        {
            _guiRenderedOnce = true;
            ModUiTheme.EnsureInitialized();
            SyncRectsFromStorageOnScreenChange();

            if (Event.current.type == EventType.MouseDown)
            {
                Vector2 evVirt = ModUiTheme.ScreenToVirtual(Event.current.mousePosition);
                if (!IsVirtualPointOverAnyVisibleModRect(evVirt))
                    GUIUtility.keyboardControl = 0;
            }

            float scale = ModUiTheme.GetEffectiveScale();
            Matrix4x4 prevMat = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;

            // 1. Mini Floating Capsule (auto width, single line, drag-remembered)
            string capText = _inSave ? _colonyInfoText : ModL10n.T("ONI-Trainer · 主菜单", "ONI-Trainer · Main Menu");
            float textW = ModUiTheme.CapsuleLabelStyle != null
                ? ModUiTheme.CapsuleLabelStyle.CalcSize(new GUIContent(capText)).x
                : (capText.Length * 11f);
            float rightBtnsW = _inSave ? 228f : 114f;
            float minCapW = _capsuleExpanded ? 510f : (_inSave ? 440f : 310f);
            float targetCapW = Math.Max(minCapW, textW + rightBtnsW + 42f);
            float maxCapW = Math.Max(300f, vw - 16f);
            if (targetCapW > maxCapW) targetCapW = maxCapW;
            _capsuleRect.width = targetCapW;
            _capsuleRect.height = _capsuleExpanded ? 124f : 38f;
            if (ModStorage.CapsuleX < 0f)
                _capsuleRect.x = Math.Max(12f, (vw - _capsuleRect.width) * 0.5f);

            bool capHover = _capsuleRect.Contains(Event.current.mousePosition);
            float targetAlpha = (capHover || _capsuleExpanded || _showMain || _showGuide) ? ModStorage.HoverOpacity : ModStorage.IdleOpacity;
            _capsuleAlpha = Mathf.MoveTowards(_capsuleAlpha, targetAlpha, Time.unscaledDeltaTime * 3.5f);

            Color prevCol = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _capsuleAlpha);
            _capsuleRect = ClampVirtualRect(_capsuleRect, vw, vh);
            Rect capBefore = _capsuleRect;
            _capsuleRect = GUI.Window(WIN_CAPSULE, _capsuleRect, DrawCapsuleWindow, "", ModUiTheme.CapsuleStyle);
            if (MovedByUser(capBefore, _capsuleRect))
            {
                ModStorage.CapsuleX = _capsuleRect.x;
                ModStorage.CapsuleY = _capsuleRect.y;
                _rectsDirty = true;
            }
            GUI.color = prevCol;

            // 2. Toast notification beneath capsule (non-interactive)
            if (!string.IsNullOrEmpty(_toastMsg) && Time.unscaledTime < _toastUntil)
            {
                Rect tr = new Rect(_capsuleRect.x, _capsuleRect.yMax + 4f, Math.Max(360f, _capsuleRect.width), 24f);
                GUI.Label(tr, _toastMsg, _toastIsErr ? ModUiTheme.ToastErrStyle : ModUiTheme.ToastOkStyle);
            }

            // 3. Main 7-Tab Window
            if (_showMain)
            {
                _mainRect = ClampVirtualRect(_mainRect, vw, vh);
                Rect mainBefore = _mainRect;
                _mainRect = GUI.Window(WIN_MAIN, _mainRect, DrawMainWindow,
                    ModL10n.T("ONI-Trainer 修改器 v2.3", "ONI-Trainer v2.3"),
                    ModUiTheme.WindowStyle);
                if (MovedByUser(mainBefore, _mainRect))
                {
                    ModStorage.MainX = _mainRect.x;
                    ModStorage.MainY = _mainRect.y;
                    _rectsDirty = true;
                }
            }

            // 4. Floating Overlays (in save)
            if (_inSave)
            {
                if (ModStorage.ShowInfoCard)
                {
                    _infoRect = ClampVirtualRect(_infoRect, vw, vh);
                    Rect b = _infoRect;
                    _infoRect = GUI.Window(WIN_INFO, _infoRect, DrawInfoCardWindow, ModL10n.T("增强信息卡", "Hover Info Card"), ModUiTheme.FloatingWindowStyle);
                    if (MovedByUser(b, _infoRect)) { ModStorage.InfoX = _infoRect.x; ModStorage.InfoY = _infoRect.y; _rectsDirty = true; }
                }
                if (ModStorage.ShowGeyserTracker)
                {
                    _geyserRect = ClampVirtualRect(_geyserRect, vw, vh);
                    Rect b = _geyserRect;
                    _geyserRect = GUI.Window(WIN_GEYSER, _geyserRect, DrawGeyserTrackerWindow, ModL10n.T("喷泉周期提示", "Geyser Timer"), ModUiTheme.FloatingWindowStyle);
                    if (MovedByUser(b, _geyserRect)) { ModStorage.GeyserX = _geyserRect.x; ModStorage.GeyserY = _geyserRect.y; _rectsDirty = true; }
                }
                if (ModStorage.ShowGasOverlay)
                {
                    _gasRect = ClampVirtualRect(_gasRect, vw, vh);
                    Rect b = _gasRect;
                    _gasRect = GUI.Window(WIN_GAS, _gasRect, DrawGasOverlayWindow, ModL10n.T("气体分布视图", "Gas Distribution Map"), ModUiTheme.FloatingWindowStyle);
                    if (MovedByUser(b, _gasRect)) { ModStorage.GasX = _gasRect.x; ModStorage.GasY = _gasRect.y; _rectsDirty = true; }
                }
                if (ModStorage.ShowMapOverlay)
                {
                    _mapRect = ClampVirtualRect(_mapRect, vw, vh);
                    Rect b = _mapRect;
                    _mapRect = GUI.Window(WIN_MAP, _mapRect, DrawMapOverlayWindow, ModL10n.T("实时元素地图", "Live Element Map"), ModUiTheme.FloatingWindowStyle);
                    if (MovedByUser(b, _mapRect)) { ModStorage.MapX = _mapRect.x; ModStorage.MapY = _mapRect.y; _rectsDirty = true; }
                }
                if (ModStorage.ShowAutoOverlay)
                {
                    _autoRect = ClampVirtualRect(_autoRect, vw, vh);
                    Rect b = _autoRect;
                    _autoRect = GUI.Window(WIN_AUTO, _autoRect, DrawAutoOverlayWindow, ModL10n.T("自动化信号视图", "Automation Signal Map"), ModUiTheme.FloatingWindowStyle);
                    if (MovedByUser(b, _autoRect)) { ModStorage.AutoX = _autoRect.x; ModStorage.AutoY = _autoRect.y; _rectsDirty = true; }
                }
            }

            // 4b. Pop-out Interactive Tech Tree Planner
            if (_showTechTree)
            {
                _techTreeRect = ClampVirtualRect(_techTreeRect, vw, vh);
                Rect tb = _techTreeRect;
                _techTreeRect = GUI.Window(WIN_TECHTREE, _techTreeRect, DrawTechTreeWindow,
                    ModL10n.T("研究计划 · 互动科技树", "Research Planner · Interactive Tech Tree"),
                    ModUiTheme.WindowStyle);
                if (MovedByUser(tb, _techTreeRect))
                {
                    ModStorage.TechTreeX = _techTreeRect.x;
                    ModStorage.TechTreeY = _techTreeRect.y;
                    _rectsDirty = true;
                }
            }

            // 5. First-Launch Paged Guide Window (front-most)
            if (_showGuide)
            {
                _guideRect = ClampVirtualRect(_guideRect, vw, vh);
                Rect gBefore = _guideRect;
                _guideRect = GUI.Window(WIN_GUIDE, _guideRect, DrawGuideWindow,
                    ModL10n.T("新手引导与功能总览", "Quick Start & Feature Guide"),
                    ModUiTheme.WindowStyle);
                if (MovedByUser(gBefore, _guideRect))
                {
                    ModStorage.GuideX = _guideRect.x;
                    ModStorage.GuideY = _guideRect.y;
                    _rectsDirty = true;
                }
            }

            GUI.matrix = prevMat;
            FlushDirtyRectsIfNeeded(false);
        }

        static bool MovedByUser(Rect before, Rect after)
        {
            return Math.Abs(after.x - before.x) >= 0.5f || Math.Abs(after.y - before.y) >= 0.5f;
        }

        void FlushDirtyRectsIfNeeded(bool force)
        {
            if (!_rectsDirty) return;
            bool mouseReleased = false;
            try { mouseReleased = !Input.GetMouseButton(0); } catch { }
            if (force || mouseReleased || (Time.unscaledTime - _lastRectPersistAt >= 0.35f))
            {
                _rectsDirty = false;
                _lastRectPersistAt = Time.unscaledTime;
                ModStorage.Save();
            }
        }

        static Rect ClampVirtualRect(Rect r, float vw, float vh)
        {
            if (r.width > vw - 16f) r.width = Math.Max(260f, vw - 16f);
            if (r.height > vh - 16f) r.height = Math.Max(120f, vh - 16f);
            if (r.x < 4f) r.x = 4f;
            if (r.y < 4f) r.y = 4f;
            if (r.xMax > vw - 4f) r.x = Math.Max(4f, vw - r.width - 4f);
            if (r.yMax > vh - 4f) r.y = Math.Max(4f, vh - r.height - 4f);
            return r;
        }

        void DrawCapsuleWindow(int id)
        {
            string capText = _inSave ? _colonyInfoText : ModL10n.T("ONI-Trainer · 主菜单", "ONI-Trainer · Main Menu");

            GUILayout.BeginHorizontal();
            GUILayout.Label("⋮⋮", ModUiTheme.DragGripStyle, GUILayout.Width(14f), GUILayout.Height(24f));
            GUILayout.Label(capText, ModUiTheme.CapsuleLabelStyle, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
            if (_inSave)
            {
                if (GUILayout.Button("0.5×", Math.Abs(_speedActive - 0.5f) < 0.01f ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(36f), GUILayout.Height(24f))) SetGameSpeed(0.5f);
                if (GUILayout.Button("1×", Math.Abs(_speedActive - 1f) < 0.01f ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f), GUILayout.Height(24f))) SetGameSpeed(1f);
                if (GUILayout.Button("3×", Math.Abs(_speedActive - 3f) < 0.01f ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f), GUILayout.Height(24f))) SetGameSpeed(3f);
                if (GUILayout.Button("5×", Math.Abs(_speedActive - 5f) < 0.01f ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f), GUILayout.Height(24f))) SetGameSpeed(5f);
                if (GUILayout.Button("7×", Math.Abs(_speedActive - 7f) < 0.01f ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(28f), GUILayout.Height(24f))) SetGameSpeed(7f);
            }
            if (GUILayout.Button(_capsuleExpanded ? "▲" : "▼", ModUiTheme.ChipOffStyle, GUILayout.Width(26f), GUILayout.Height(24f)))
                _capsuleExpanded = !_capsuleExpanded;
            if (GUILayout.Button(_showMain ? ModL10n.T("收起", "Hide") : ModL10n.T("主面板", "Panel"),
                _showMain ? ModUiTheme.ChipOnStyle : ModUiTheme.AccButtonStyle, GUILayout.Width(58f), GUILayout.Height(24f)))
                _showMain = !_showMain;
            GUILayout.EndHorizontal();

            if (_capsuleExpanded)
            {
                GUILayout.Space(5f);
                GUILayout.BeginHorizontal();
                GUI.enabled = _inSave;
                if (GUILayout.Button(ModL10n.T("F5全科技", "F5 Tech"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f))) DoResearchAll();
                if (GUILayout.Button(ModL10n.T("F6技能+1", "F6 +1 Skill"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f))) DoSkillAddAll();
                if (GUILayout.Button(ModL10n.T("F7全精通", "F7 Max Skill"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f))) DoSkillMaxAll();
                if (GUILayout.Button(ModL10n.T("揭开全图", "Reveal Map"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f))) DoRevealMap();
                if (GUILayout.Button(ModL10n.T("全员补满", "Heal All"), ModUiTheme.ChipOffStyle, GUILayout.Height(24f))) DoHealAllNow();
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                GUILayout.Space(3f);
                GUILayout.BeginHorizontal();
                GUI.enabled = _inSave;
                if (ModUiTheme.ToggleButton(ModL10n.T("信息卡", "Info Card"), ModStorage.ShowInfoCard, GUILayout.Height(24f))) { ModStorage.ShowInfoCard = !ModStorage.ShowInfoCard; ModStorage.Save(); }
                if (ModUiTheme.ToggleButton(ModL10n.T("喷泉提示", "Geyser Timer"), ModStorage.ShowGeyserTracker, GUILayout.Height(24f))) { ModStorage.ShowGeyserTracker = !ModStorage.ShowGeyserTracker; ModStorage.Save(); }
                if (ModUiTheme.ToggleButton(ModL10n.T("气体图", "Gas Map"), ModStorage.ShowGasOverlay, GUILayout.Height(24f))) { ModStorage.ShowGasOverlay = !ModStorage.ShowGasOverlay; ModStorage.Save(); }
                if (ModUiTheme.ToggleButton(ModL10n.T("元素图", "Element Map"), ModStorage.ShowMapOverlay, GUILayout.Height(24f))) { ModStorage.ShowMapOverlay = !ModStorage.ShowMapOverlay; ModStorage.Save(); }
                if (ModUiTheme.ToggleButton(ModL10n.T("信号图", "Signal Map"), ModStorage.ShowAutoOverlay, GUILayout.Height(24f))) { ModStorage.ShowAutoOverlay = !ModStorage.ShowAutoOverlay; ModStorage.Save(); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, _capsuleExpanded ? 124f : 38f));
        }

        void DrawMainWindow(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(_colonyInfoText, ModUiTheme.CapsuleLabelStyle, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
            if (!string.IsNullOrEmpty(_achText))
                GUILayout.Label(_achText, _achText == ModL10n.T("成就正常", "Achievements Active") ? ModUiTheme.BadgeOkStyle : ModUiTheme.BadgeWarnStyle);
            if (GUILayout.Button(ModL10n.T("引导 ?", "Guide ?"), ModUiTheme.ChipOffStyle, GUILayout.Width(64f), GUILayout.Height(24f)))
                OpenGuide(0);
            if (GUILayout.Button(ModL10n.T("隐藏 (Alt+~)", "Hide (Alt+~)"), ModUiTheme.ChipOffStyle, GUILayout.Width(96f), GUILayout.Height(24f)))
                _showMain = false;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            string[] tabs = new string[]
            {
                ModL10n.T("常用功能", "General"),
                ModL10n.T("复制人", "Duplicants"),
                ModL10n.T("物质与喷泉", "World & Geysers"),
                ModL10n.T("实用辅助", "Utilities"),
                ModL10n.T("快照与体检", "Snapshots"),
                ModL10n.T("种子预览", "Seeds"),
                ModL10n.T("设置与记录", "Settings")
            };
            GUILayout.BeginHorizontal();
            for (int i = 0; i < tabs.Length; i++)
            {
                if (GUILayout.Button(tabs[i], _tabIndex == i ? ModUiTheme.AccButtonStyle : ModUiTheme.ButtonStyle))
                    _tabIndex = i;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            switch (_tabIndex)
            {
                case 0: DrawTabCommon(); break;
                case 1: DrawTabDupes(); break;
                case 2: DrawTabWorldAndGeysers(); break;
                case 3: DrawTabWorkshop(); break;
                case 4: DrawTabToolsAndSnapshots(); break;
                case 5: DrawTabSeedsAndPreview(); break;
                case 6: DrawTabSettingsAndLogs(); break;
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 28f));
        }

        void PersistWindowRects()
        {
            ModStorage.CapsuleX = _capsuleRect.x;
            ModStorage.CapsuleY = _capsuleRect.y;
            ModStorage.MainX = _mainRect.x;
            ModStorage.MainY = _mainRect.y;
            ModStorage.InfoX = _infoRect.x;
            ModStorage.InfoY = _infoRect.y;
            ModStorage.GeyserX = _geyserRect.x;
            ModStorage.GeyserY = _geyserRect.y;
            ModStorage.GasX = _gasRect.x;
            ModStorage.GasY = _gasRect.y;
            ModStorage.MapX = _mapRect.x;
            ModStorage.MapY = _mapRect.y;
            ModStorage.AutoX = _autoRect.x;
            ModStorage.AutoY = _autoRect.y;
            ModStorage.TechTreeX = _techTreeRect.x;
            ModStorage.TechTreeY = _techTreeRect.y;
            ModStorage.GuideX = _guideRect.x;
            ModStorage.GuideY = _guideRect.y;
            _rectsDirty = false;
            ModStorage.Save();
        }

        void OnApplicationQuit()
        {
            CleanupBeforeUnload();
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                CleanupBeforeUnload();
                ModUiTheme.DisposeResources();
                Instance = null;
            }
        }

        void CleanupBeforeUnload()
        {
            try
            {
                if (_weLockedCam && CameraController.Instance != null) CameraController.Instance.DisableUserCameraControl = false;
                if (_weBlockedGame && !IsKleiDevToolCapturing())
                {
                    KInputManager.devToolFocus = false;
                    UnityMouseCatcherUI.SetEnabled(false);
                }
            }
            catch { }
            _weBlockedGame = false;
            _weLockedCam = false;
            if (ONIPreviewHelper.Entry.ModIsInSave())
            {
                try { ONIPreviewHelper.Entry.ModExec("CLEANUP 1 1 1 1"); } catch { }
            }
            FlushDirtyRectsIfNeeded(true);
            ModStorage.Save();
        }

        void TryRunSelfTestTrigger()
        {
            string trig = Path.Combine(ModStorage.DataRoot, "selftest.trigger");
            if (!File.Exists(trig)) return;
            _selfTestDone = true;
            string trigBody = "";
            try { trigBody = File.ReadAllText(trig, System.Text.Encoding.UTF8); } catch { }
            try { File.Delete(trig); } catch { }

            int pass = 0, fail = 0;
            System.Action<string, bool, string> chk = (name, ok, detail) =>
            {
                if (ok) pass++;
                else
                {
                    fail++;
                    Debug.LogError("[ONITrainerMod] SELFTEST FAIL [" + name + "]: " + detail);
                }
            };

            bool persistVerifyMode = trigBody.IndexOf("mode=persist_verify", StringComparison.OrdinalIgnoreCase) >= 0;
            bool persistWriteMode = trigBody.IndexOf("mode=persist_write", StringComparison.OrdinalIgnoreCase) >= 0;

            if (persistVerifyMode)
            {
                chk("FORCEKILL_VERIFY",
                    Math.Abs(ModStorage.CapsuleX - 321.5f) < 0.6f &&
                    Math.Abs(ModStorage.CapsuleY - 142.5f) < 0.6f &&
                    ModStorage.GuideDismissed && !_showGuide,
                    string.Format(CultureInfo.InvariantCulture, "cx={0} cy={1} gd={2} sg={3}",
                        ModStorage.CapsuleX, ModStorage.CapsuleY, ModStorage.GuideDismissed, _showGuide));
            }
            else
            {
                chk("GUIDE_FIRST_RUN", !ModStorage.GuideDismissed && _showGuide,
                    "gd=" + ModStorage.GuideDismissed + " sg=" + _showGuide);
            }

            string p, err;
            chk("PING", ExecOk("PING", out p, out err) && p.StartsWith("ready"), p ?? err);
            chk("CAPS", ExecOk("CAPS", out p, out err) && p.Contains("hook:1") && p.Contains("helper:1"), p ?? err);
            chk("SAVESTATE", ExecOk("SAVESTATE", out p, out err) && p.StartsWith("insave"), p ?? err);
            chk("COLONYINFO", ExecOk("HELPERCMD COLONYINFO", out p, out err) && p.StartsWith("colonyinfo|"), p ?? err);
            chk("ACHIEVEMENTSTATE", ExecOk("HELPERCMD ACHIEVEMENTSTATE", out p, out err) && p.Contains("debug:0") && p.Contains("sandbox:0"), p ?? err);
            chk("ELEMENTS", ExecOk("ELEMENTS", out p, out err) && p.StartsWith("elems:"), p ?? err);
            chk("TECHLIST", ExecOk("TECHLIST", out p, out err) && p.StartsWith("techs:"), p ?? err);
            chk("DUPESKILLLIST", ExecOk("HELPERCMD DUPESKILLLIST", out p, out err) && p.StartsWith("dupes:"), p ?? err);
            chk("DUPELIST", ExecOk("HELPERCMD DUPELIST", out p, out err) && p.StartsWith("dupes:"), p ?? err);
            chk("GEYSERLIST", ExecOk("HELPERCMD GEYSERLIST", out p, out err) && p.StartsWith("geysers:"), p ?? err);
            chk("LOGISTICS_BUILDINGS", ExecOk("HELPERCMD LOGISTICS_BUILDINGS", out p, out err) && p.StartsWith("buildings:"), p ?? err);
            chk("DIAG", ExecOk("HELPERCMD DIAG", out p, out err) && p.StartsWith("diag "), p ?? err);
            chk("SAVEPATH", ExecOk("HELPERCMD SAVEPATH", out p, out err) && File.Exists(p.Trim()), p ?? err);

            string sp = p != null ? p.Trim() : "";
            string gasPath = Path.Combine(ModStorage.CacheDir, "selftest_gas.onig");
            string mapPath = Path.Combine(ModStorage.CacheDir, "selftest_map.onim");
            string autoPath = Path.Combine(ModStorage.CacheDir, "selftest_auto.onia");

            Texture2D testTex = null;
            if (ExecOk("HELPERCMD GASSNAP -1|2|" + gasPath, out p, out err) && File.Exists(gasPath))
            {
                ModGasSnapshot gs = ModGasSnapshot.Read(gasPath);
                if (gs != null && gs.SampleW > 0)
                {
                    gs.RenderToTexture(ModGasViewMode.ByOxygen, null, ref testTex);
                    chk("GASSNAP_DECODE", testTex != null, "tex null");
                }
                else chk("GASSNAP_DECODE", false, "invalid snapshot");
            }
            else chk("GASSNAP", false, err ?? "cmd failed");

            if (ExecOk("HELPERCMD MAPSNAP -1|2|" + mapPath, out p, out err) && File.Exists(mapPath))
            {
                ModMapSnapshot ms = ModMapSnapshot.Read(mapPath);
                if (ms != null && ms.SampleW > 0)
                {
                    ms.RenderToTexture(ModMapViewMode.ElementColor, true, true, ref testTex);
                    chk("MAPSNAP_DECODE", testTex != null, "tex null");
                }
                else chk("MAPSNAP_DECODE", false, "invalid snapshot");
            }
            else chk("MAPSNAP", false, err ?? "cmd failed");

            if (ExecOk("HELPERCMD AUTOSNAP -1|" + autoPath, out p, out err) && File.Exists(autoPath))
            {
                ModAutoSnapshot aus = ModAutoSnapshot.Read(autoPath);
                if (aus != null)
                {
                    aus.RenderToTexture(-1, false, -1, ref testTex);
                    chk("AUTOSNAP_DECODE", testTex != null, "tex null");
                }
                else chk("AUTOSNAP_DECODE", false, "invalid snapshot");
            }
            else chk("AUTOSNAP", false, err ?? "cmd failed");

            if (testTex != null)
            {
                string pngOut = ModStorage.ExportPng(testTex, "selftest");
                chk("EXPORT_PNG", !string.IsNullOrEmpty(pngOut) && File.Exists(pngOut), "png export failed");
                if (!string.IsNullOrEmpty(pngOut)) try { File.Delete(pngOut); } catch { }
                Destroy(testTex);
            }

            if (!string.IsNullOrEmpty(sp) && File.Exists(sp))
            {
                try
                {
                    ModSnapshotInfo snap = ModStorage.CreateSnapshot(sp, "selftest");
                    bool okSnap = snap != null && File.Exists(snap.FullPath);
                    chk("SNAPSHOT_CREATE", okSnap, "create failed");
                    if (snap != null) ModStorage.DeleteSnapshot(snap.FullPath);
                }
                catch (Exception sx) { chk("SNAPSHOT_CREATE", false, sx.Message); }
            }

            chk("SPEED_3", ExecOk("SPEED 3", out p, out err), err ?? "");
            chk("SPEED_1", ExecOk("SPEED 1", out p, out err), err ?? "");
            chk("CLEANUP", ExecOk("CLEANUP 1 1 1 1", out p, out err), err ?? "");

            // New v2.3.0 checks: Harmony patches, 3-layer input isolation, capsule layout, EN/ZH auto L10n
            chk("PATCH_KINPUT", ModEntry.KInputPatched, "KInputManager.Update patch inactive");
            chk("PATCH_VIM", ModEntry.VirtualInputPatched, "VirtualInputModule.Process patch inactive");

            try
            {
                SetInputIsolationForTest(true);
                Canvas ccOn = UnityMouseCatcherUI.ManifestCanvas();
                chk("INPUT_ISO_ON", KInputManager.devToolFocus && ccOn != null && ccOn.enabled && ccOn.gameObject.activeSelf,
                    "devToolFocus=" + KInputManager.devToolFocus);

                SetInputIsolationForTest(false);
                Canvas ccOff = UnityMouseCatcherUI.ManifestCanvas();
                bool devActive = IsKleiDevToolCapturing();
                chk("INPUT_ISO_OFF", devActive || (!KInputManager.devToolFocus && (ccOff == null || !ccOff.enabled)),
                    "devToolFocus=" + KInputManager.devToolFocus);
                SyncInputIsolation();
            }
            catch (Exception isoEx)
            {
                chk("INPUT_ISO_ON", false, isoEx.Message);
            }

            chk("CAPSULE_LAYOUT",
                ModUiTheme.CapsuleLabelStyle != null && !ModUiTheme.CapsuleLabelStyle.wordWrap &&
                _capsuleRect.height >= 38f && _capsuleRect.width >= 440f,
                string.Format(CultureInfo.InvariantCulture, "w={0} h={1}", _capsuleRect.width, _capsuleRect.height));

            try
            {
                ModL10n.SetTestOverride(false);
                string zhLbl = ModL10n.T("实用辅助", "Utilities");
                ModL10n.SetTestOverride(true);
                string enLbl = ModL10n.T("实用辅助", "Utilities");
                bool enHasCjk = false;
                for (int ci = 0; ci < enLbl.Length; ci++)
                {
                    if (enLbl[ci] >= '\u4E00' && enLbl[ci] <= '\u9FFF') { enHasCjk = true; break; }
                }
                chk("L10N_BILINGUAL", zhLbl != enLbl && !enHasCjk, zhLbl + " vs " + enLbl);
            }
            finally
            {
                ModL10n.SetTestOverride(null);
                ModL10n.RefreshFromGame();
            }

            if (persistWriteMode)
            {
                ModStorage.CapsuleX = 321.5f;
                ModStorage.CapsuleY = 142.5f;
                _capsuleRect.x = 321.5f;
                _capsuleRect.y = 142.5f;
                ModStorage.GuideDismissed = true;
                _showGuide = false;
                _rectsDirty = true;
                FlushDirtyRectsIfNeeded(true);
                string iniPath = Path.Combine(ModStorage.DataRoot, "settings.ini");
                string iniTxt = "";
                try { if (File.Exists(iniPath)) iniTxt = File.ReadAllText(iniPath, System.Text.Encoding.UTF8); } catch { }
                chk("FORCEKILL_WRITE",
                    iniTxt.Contains("CapsuleX=321.5") && iniTxt.Contains("CapsuleY=142.5") &&
                    iniTxt.Contains("GuideDismissed=1") && !File.Exists(iniPath + ".tmp"),
                    "ini len=" + iniTxt.Length);
            }
            else
            {
                ModStorage.Save();
            }
            chk("SETTINGS_SAVE", File.Exists(Path.Combine(ModStorage.DataRoot, "settings.ini")), "settings.ini missing");

            try { File.Delete(gasPath); } catch { }
            try { File.Delete(mapPath); } catch { }
            try { File.Delete(autoPath); } catch { }

            Debug.Log("[ONITrainerMod] SELFTEST PASS=" + pass.ToString(CultureInfo.InvariantCulture) +
                " FAIL=" + fail.ToString(CultureInfo.InvariantCulture) +
                " font=" + (ModUiTheme.FontLoadedFromOs ? "1" : "0") +
                " runtime=" + (ModEntry.IsMoonoRuntime ? "OniMoono" : "Mono") +
                " dataRoot=" + ModStorage.DataRoot);
        }
    }
}
