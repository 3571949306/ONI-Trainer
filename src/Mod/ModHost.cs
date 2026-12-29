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
        const int WIN_EFFSUPPLY = 26010;
        const int WIN_NOMANUAL = 26011;
        const int WIN_IMMREROLL = 26012;
        const int WIN_DUPEPROFILES = 26013;
        const int WIN_DUPEEDIT = 26014;
        const int WIN_DUPESKILL = 26015;
        const int WIN_GEYSEREDIT = 26016;
        const int WIN_DIAG = 26017;
        const int WIN_SEED = 26018;
        const int WIN_ELEMPICKER = 26019;
        const int WIN_SETTINGS = 26020;
        const int WIN_MINI_ICON = 26021;
        const int WIN_SPEEDCFG = 26022;
        const int WIN_CREATURESPAWN = 26023;
        const int WIN_QUICKBAR = 26024;
        const int WIN_MODMGR = 26025;
        const int WIN_DLCMGR = 26026;
        const int WIN_ROCKET = 26027;

        bool _showMain;
        bool _showSpeedCfg;
        bool _speedCfgShaded;
        bool _showTechTree;
        bool _techTreeShaded;
        bool _showEffSupply;
        bool _effSupplyShaded;
        bool _showNoManual;
        bool _noManualShaded;
        bool _showImmReroll;
        bool _immRerollShaded;
        bool _showDupeProfiles;
        bool _dupeProfilesShaded;
        bool _showDupeEdit;
        bool _dupeEditShaded;
        bool _showDupeSkill;
        bool _dupeSkillShaded;
        bool _showGeyserEdit;
        bool _geyserEditShaded;
        bool _showDiag;
        bool _diagShaded;
        bool _showSeed;
        bool _seedShaded;
        bool _showElemPicker;
        bool _elemPickerShaded;
        bool _showSettings;
        bool _settingsShaded;
        bool _showCreatureSpawn;
        bool _creatureSpawnShaded;
        bool _showQuickBar;
        bool _quickBarShaded;
        bool _showModMgr;
        bool _modMgrShaded;
        bool _showDlcMgr;
        bool _dlcMgrShaded;
        bool _showRocket;
        bool _rocketShaded;

        bool _infoShaded;
        bool _geyserShaded;
        bool _gasShaded;
        bool _mapShaded;
        bool _autoShaded;
        bool _guideShaded;

        int _pendingFrontWinId = -1;
        int _tabIndex;
        bool _inSave;
        float _enteredSaveAt;
        float _nextColonyPollAt;
        float _nextSpeedPollAt;
        float _nextLangPollAt;
        float _nextResearchStepAt;
        float _nextPodWatchAt;
        readonly HashSet<int> _autoAppliedPodHashes = new HashSet<int>();
        bool _pendingRestoreToggles;
        float _restoreTogglesAt;
        bool _moraleRestoreRetry;
        bool _gamePaused;
        bool _autoBackupDoneThisSave;
        bool _selfTestDone;
        bool _guiRenderedOnce;
        float _clearLogConfirmUntil;
        int _capturingHotkeyIdx = -1;
        int _hotkeyConsumedFrame = -1;
        readonly System.Random _modRng = new System.Random();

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
        float _nextUpdateErrLogAt;

        string _colonyInfoText = "";
        string _achText = "";
        bool _achIsSafe = true;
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
        string _mainWindowHoverTip;

        Rect _capsuleRect;
        Rect _miniIconRect;
        bool _miniIconPressed;
        bool _miniIconDragging;
        Vector2 _miniIconPressVirt;
        Vector2 _miniIconOrigPos;
        Rect _mainRect;
        Rect _infoRect;
        Rect _geyserRect;
        Rect _gasRect;
        Rect _mapRect;
        Rect _autoRect;
        Rect _techTreeRect;
        Rect _effSupplyRect;
        Rect _noManualRect;
        Rect _immRerollRect;
        Rect _dupeProfilesRect;
        Rect _dupeEditRect;
        Rect _dupeSkillRect;
        Rect _geyserEditRect;
        Rect _diagRect;
        Rect _seedRect;
        Rect _elemPickerRect;
        Rect _settingsRect;
        Rect _speedCfgRect;
        Rect _creatureSpawnRect;
        Rect _quickBarRect;
        Rect _modMgrRect;
        Rect _dlcMgrRect;
        Rect _rocketRect;

        readonly List<string> _logs = new List<string>();
        Vector2 _logScroll;

        public static ModHost EnsureInstance()
        {
            try
            {
                if (Instance != null) return Instance;
                GameObject go = new GameObject("ONITrainerMod_Host");
                DontDestroyOnLoad(go);
                Instance = go.AddComponent<ModHost>();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] EnsureInstance error: " + ex);
            }
            return Instance;
        }

        public static void SyncInputIsolationFromPatch()
        {
            try
            {
                if (Instance != null)
                    Instance.SyncInputIsolation();
            }
            catch { }
        }

        public static bool ShouldBlockConflictingGameKey(KKeyCode kcode)
        {
            ModHost inst = Instance;
            if (inst == null) return false;
            if (!ModStorage.BlockConflictingGameHotkeys || !ModStorage.HotkeysEnabled) return false;
            if (inst._capturingHotkeyIdx >= 0 || inst._typingInMod) return false;

            KeyCode mapped;
            switch (kcode)
            {
                case KKeyCode.F5: mapped = KeyCode.F5; break;
                case KKeyCode.F6: mapped = KeyCode.F6; break;
                case KKeyCode.F7: mapped = KeyCode.F7; break;
                case KKeyCode.F8: mapped = KeyCode.F8; break;
                case KKeyCode.F9: mapped = KeyCode.F9; break;
                case KKeyCode.F10: mapped = KeyCode.F10; break;
                case KKeyCode.F11: mapped = KeyCode.F11; break;
                default: return false;
            }

            if (ModStorage.HkToggleMain == mapped) return true;
            if (!inst._inSave) return false;
            return ModStorage.HkResearchAll == mapped
                || ModStorage.HkSkillAdd == mapped
                || ModStorage.HkSkillMax == mapped
                || ModStorage.HkSpawnCursor == mapped
                || ModStorage.HkResearchPath == mapped
                || ModStorage.HkDupeSkill == mapped;
        }

        void Awake()
        {
            try
            {
                if (Instance != null && Instance != this)
                {
                    Destroy(gameObject);
                    return;
                }
                Instance = this;
                DontDestroyOnLoad(gameObject);
                ModStorage.EnsureLoaded();
                ModL10n.LanguageOverride = ModStorage.LanguageMode;
                ModL10n.RefreshFromGame();
                _showGuide = !ModStorage.GuideDismissed;
                _lastScreenW = Screen.width;
                _lastScreenH = Screen.height;
                InitWindowRects();
                _colonyInfoText = ModL10n.T("主菜单 · 等待加载存档", "Main Menu · Waiting for Colony");
                Log(ModL10n.T("[就绪] ONI-Trainer 游戏助手已开启，按 Alt+~ 或 F11 展开主面板",
                    "[Ready] ONI-Trainer loaded. Press Alt+~ or F11 to open main panel"), false);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] Awake error: " + ex);
            }
        }

        void InitWindowRects()
        {
            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;
            float cx = ModStorage.CapsuleX >= 0f ? ModStorage.CapsuleX : Math.Max(12f, (vw - 560f) * 0.5f);
            _capsuleRect = new Rect(cx, Math.Max(4f, ModStorage.CapsuleY), 560f, 38f);
            float mx = ModStorage.MiniIconX >= 0f ? ModStorage.MiniIconX : Math.Max(12f, (vw - 44f) * 0.5f);
            _miniIconRect = new Rect(mx, Math.Max(4f, ModStorage.MiniIconY), 44f, 44f);
            _mainRect = new Rect(ModStorage.MainX, ModStorage.MainY, Math.Max(780f, ModStorage.MainW), Math.Max(520f, ModStorage.MainH));
            float ix = ModStorage.InfoX >= 0f ? ModStorage.InfoX : Math.Max(16f, vw - 356f);
            _infoRect = new Rect(ix, ModStorage.InfoY, 340f, 310f);
            float gx = ModStorage.GeyserX >= 0f ? ModStorage.GeyserX : Math.Max(16f, vw - 356f);
            _geyserRect = new Rect(gx, ModStorage.GeyserY, 340f, 228f);
            _gasRect = new Rect(ModStorage.GasX, ModStorage.GasY, 580f, 480f);
            _mapRect = new Rect(ModStorage.MapX, ModStorage.MapY, 580f, 480f);
            _autoRect = new Rect(ModStorage.AutoX, ModStorage.AutoY, 620f, 480f);
            _techTreeRect = new Rect(ModStorage.TechTreeX, ModStorage.TechTreeY, 960f, 610f);
            _effSupplyRect = new Rect(ModStorage.EffSupplyX, ModStorage.EffSupplyY, 920f, 620f);
            _noManualRect = new Rect(ModStorage.NoManualX, ModStorage.NoManualY, 880f, 580f);
            _immRerollRect = new Rect(ModStorage.ImmRerollX, ModStorage.ImmRerollY, 880f, 560f);
            _dupeProfilesRect = new Rect(ModStorage.DupeProfX, ModStorage.DupeProfY, 920f, 600f);
            _dupeEditRect = new Rect(ModStorage.DupeEditX, ModStorage.DupeEditY, 780f, 540f);
            _dupeSkillRect = new Rect(ModStorage.DupeSkillX, ModStorage.DupeSkillY, 480f, 420f);
            _geyserEditRect = new Rect(ModStorage.GeyserEditX, ModStorage.GeyserEditY, 900f, 580f);
            _diagRect = new Rect(ModStorage.DiagX, ModStorage.DiagY, 900f, 540f);
            _seedRect = new Rect(ModStorage.SeedX, ModStorage.SeedY, Math.Min(1020f, Math.Max(860f, vw - 24f)), Math.Min(680f, Math.Max(540f, vh - 24f)));
            float epw = Math.Min(840f, Math.Max(700f, vw - 40f));
            float eph = Math.Min(600f, Math.Max(460f, vh - 40f));
            _elemPickerRect = new Rect(ModStorage.ElemPickX, ModStorage.ElemPickY, epw, eph);
            _settingsRect = new Rect(ModStorage.SettingsX, ModStorage.SettingsY, 600f, 540f);
            _speedCfgRect = new Rect(ModStorage.SpeedCfgX, ModStorage.SpeedCfgY, 670f, 386f);
            _creatureSpawnRect = new Rect(ModStorage.CreatureSpawnX, ModStorage.CreatureSpawnY, 560f, 560f);
            _quickBarRect = new Rect(ModStorage.QuickBarX, ModStorage.QuickBarY, 540f, 440f);
            float mmw = Math.Min(880f, Math.Max(720f, vw - 40f));
            float mmh = Math.Min(580f, Math.Max(460f, vh - 40f));
            _modMgrRect = new Rect(ModStorage.ModMgrX, ModStorage.ModMgrY, mmw, mmh);
            _dlcMgrRect = new Rect(ModStorage.DlcMgrX, ModStorage.DlcMgrY, Math.Min(680f, Math.Max(600f, vw - 40f)), Math.Min(430f, Math.Max(360f, vh - 60f)));
            _rocketRect = new Rect(ModStorage.RocketWinX, ModStorage.RocketWinY, Math.Min(680f, Math.Max(600f, vw - 40f)), Math.Min(420f, Math.Max(340f, vh - 60f)));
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

        void OpenFloatingWindow(int winId)
        {
            _pendingFrontWinId = winId;
            switch (winId)
            {
                case WIN_MAIN: _showMain = true; break;
                case WIN_INFO: ModStorage.ShowInfoCard = true; _infoShaded = false; ModStorage.Save(); break;
                case WIN_GEYSER: ModStorage.ShowGeyserTracker = true; _geyserShaded = false; ModStorage.Save(); break;
                case WIN_GAS: ModStorage.ShowGasOverlay = true; _gasShaded = false; _nextGasPollAt = 0f; ModStorage.Save(); break;
                case WIN_MAP: ModStorage.ShowMapOverlay = true; _mapShaded = false; _nextMapPollAt = 0f; ModStorage.Save(); break;
                case WIN_AUTO: ModStorage.ShowAutoOverlay = true; _autoShaded = false; _nextAutoPollAt = 0f; ModStorage.Save(); break;
                case WIN_TECHTREE:
                    _showTechTree = true; _techTreeShaded = false;
                    _nextTechGraphRetryAt = 0f;
                    if (_inSave && _techGraph == null) RefreshTechGraph();
                    break;
                case WIN_EFFSUPPLY:
                    _showEffSupply = true; _effSupplyShaded = false;
                    if (_inSave) { RefreshEffRadar(); if (_logisticsBuildings.Count == 0) RefreshLogisticsBuildings(); }
                    break;
                case WIN_NOMANUAL:
                    _showNoManual = true; _noManualShaded = false;
                    if (_inSave) { RefreshNoManualStatus(); RefreshLogisticsBuildings(); }
                    break;
                case WIN_IMMREROLL:
                    _showImmReroll = true; _immRerollShaded = false;
                    if (_inSave) { EnsureSkillGroupsLoaded(); RefreshImmigrantState(); }
                    break;
                case WIN_DUPEPROFILES:
                    _showDupeProfiles = true; _dupeProfilesShaded = false;
                    EnsureSkillGroupsLoaded();
                    RefreshTraitCatalog();
                    RefreshTraitRules();
                    if (_inSave) RefreshDupesFull();
                    break;
                case WIN_DUPEEDIT:
                    _showDupeEdit = true; _dupeEditShaded = false;
                    if (_inSave) { RefreshDupesFull(); RefreshTraitCatalog(); }
                    break;
                case WIN_DUPESKILL:
                    _showDupeSkill = true; _dupeSkillShaded = false;
                    if (_inSave) RefreshDupeSkills();
                    break;
                case WIN_GEYSEREDIT:
                    _showGeyserEdit = true; _geyserEditShaded = false;
                    if (_inSave) { RefreshGeysers(); RefreshGeyserCatalog(); }
                    break;
                case WIN_DIAG:
                    _showDiag = true; _diagShaded = false;
                    if (_inSave) RefreshDiagnostics();
                    break;
                case WIN_SEED:
                    _showSeed = true; _seedShaded = false;
                    EnsureSeedCatalogReady();
                    break;
                case WIN_ELEMPICKER:
                    _showElemPicker = true; _elemPickerShaded = false;
                    if (_inSave) { EnsureElementsLoaded(); if (_spawnRows.Count == 0) RefreshSpawnCatalog(); }
                    break;
                case WIN_SETTINGS:
                    _showSettings = true; _settingsShaded = false;
                    break;
                case WIN_SPEEDCFG:
                    _showSpeedCfg = true; _speedCfgShaded = false;
                    break;
                case WIN_CREATURESPAWN:
                    _showElemPicker = true; _elemPickerShaded = false; _elemPrimaryTab = 3;
                    if (_inSave) { EnsureElementsLoaded(); if (_spawnRows.Count == 0) RefreshSpawnCatalog(); }
                    _pendingFrontWinId = WIN_ELEMPICKER;
                    break;
                case WIN_QUICKBAR:
                    _showQuickBar = true; _quickBarShaded = false;
                    break;
                case WIN_MODMGR:
                    _showModMgr = true; _modMgrShaded = false;
                    RefreshModList();
                    break;
                case WIN_DLCMGR:
                    _showDlcMgr = true; _dlcMgrShaded = false;
                    RefreshDlcList();
                    break;
                case WIN_ROCKET:
                    _showRocket = true; _rocketShaded = false;
                    RefreshRocketList();
                    break;
            }
        }

        void ClearDismissibleNotifications()
        {
            if (!_inSave)
            {
                Log(ModL10n.T("[提示] 请先进入存档后再清理消息", "[Info] Load a colony save first"), true);
                return;
            }
            string p, err;
            if (!ExecOk("HELPERCMD CLEAR_NOTIFICATIONS", out p, out err))
            {
                Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(err), true);
                return;
            }
            int cleared = 0;
            int rows = 0;
            if (!string.IsNullOrEmpty(p))
            {
                string[] parts = p.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    int col = parts[i].IndexOf(':');
                    if (col <= 0) continue;
                    string k = parts[i].Substring(0, col);
                    string v = parts[i].Substring(col + 1);
                    if (k == "cleared") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out cleared);
                    else if (k == "rows") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out rows);
                }
            }
            if (cleared <= 0)
            {
                Log(ModL10n.T("[提示] 当前左侧没有可关闭的消息", "[Info] No dismissible notifications to clear"), true);
                return;
            }
            if (rows > 0 && rows != cleared)
            {
                Log(ModL10n.F("[完成] 已清理 {0} 组（共 {1} 条）可关闭消息", "[Done] Cleared {0} groups ({1} dismissible notices)", rows, cleared), true);
            }
            else
            {
                Log(ModL10n.F("[完成] 已清理 {0} 条可关闭消息", "[Done] Cleared {0} dismissible notices", cleared), true);
            }
            PopFx(ModL10n.F("已清理 {0} 条消息", "Cleared {0} notices", cleared));
        }

        void Update()
        {
            try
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
                        RestoreSavedTogglesMod();

                    if (Time.unscaledTime >= _nextSpeedPollAt)
                    {
                        _nextSpeedPollAt = Time.unscaledTime + 0.15f;
                        PollSpeedStatusMod();
                    }

                    if (Time.unscaledTime >= _nextColonyPollAt)
                    {
                        _nextColonyPollAt = Time.unscaledTime + 2.0f;
                        RefreshColonyHeader();
                        if (_tabIndex == 2) RefreshUndoStatus();
                    }

                    if (ModStorage.ResearchQueueAutoEnabled && Time.unscaledTime >= _nextResearchStepAt)
                    {
                        _nextResearchStepAt = Time.unscaledTime + 2.5f;
                        TryAutoStepResearchPlan();
                    }

                    if (ModStorage.ProfileAutoApply && Time.unscaledTime >= _nextPodWatchAt)
                    {
                        _nextPodWatchAt = Time.unscaledTime + 1.2f;
                        TickPodAutoApplyWatcher();
                    }

                    if (!_selfTestDone && _guiRenderedOnce && Time.unscaledTime - _enteredSaveAt >= 0.8f)
                        TryRunSelfTestTrigger();
                }

                if (_seedSearchActive || _seedTraitSearch != null || _seedClusterScanActive)
                    StepSeedSearchFrame();

                HandleGlobalHotkeys();
                if (_miniIconPressed)
                {
                    bool mouseStillActive = false;
                    try { mouseStillActive = Input.GetMouseButton(0) || Input.GetMouseButtonUp(0); } catch { }
                    if (!ShouldShowMiniIcon() || !mouseStillActive)
                    {
                        _miniIconPressed = false;
                        _miniIconDragging = false;
                    }
                }
                SyncInputIsolation();
                FlushDirtyRectsIfNeeded(false);
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime >= _nextUpdateErrLogAt)
                {
                    _nextUpdateErrLogAt = Time.unscaledTime + 10f;
                    Debug.LogWarning("[ONITrainerMod] Update error: " + ex.Message);
                }
            }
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
            _achIsSafe = true;
            _autoAppliedPodHashes.Clear();
            ClearRuntimeCaches();

            if (entered)
            {
                _enteredSaveAt = Time.unscaledTime;
                _nextColonyPollAt = 0f;
                _nextResearchStepAt = Time.unscaledTime + 1.4f;
                _nextPodWatchAt = Time.unscaledTime + 2.0f;
                _pendingRestoreToggles = true;
                _restoreTogglesAt = Time.unscaledTime + 0.8f;
                _moraleRestoreRetry = false;
                RefreshSaveIdentity();
                RefreshColonyHeader();
                RefreshAchievementHeader();
                RefreshUndoStatus();
                SyncLogisticsToGame(false);
                StopSeedPoiAndScanOnEnterSave();
                Log(ModL10n.T("[状态] 已进入殖民地存档 · 功能就绪", "[Ready] Entered colony save · All tools active"), true);
            }
            else
            {
                _pendingRestoreToggles = false;
                _moraleRestoreRetry = false;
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
            _traitRules.Clear();
            _skillGroups.Clear();
            _skillGroupsFromGame = false;
            _traitCatalogFromGame = false;
            _traitRulesFromGame = false;
            _catalogTriedInSave = false;
            _geysers.Clear();
            _geyserCatalog.Clear();
            _logisticsBuildings.Clear();
            _effRadarRows.Clear();
            _effEventRows.Clear();
            _noManualEventRows.Clear();
            _diagHasData = false;
            _diagWorlds.Clear();
            _diagDebris.Clear();
            _snapshots.Clear();
            _snapLoaded = false;
            _speedActive = 1f;
            _gamePaused = false;
            _nextSpeedPollAt = 0f;
            _stressCapActive = -1f;
            _moraleExpActive = -1f;
            _moraleBoostActive = -1;
            _workSpeedActive = 0f;
            _survivalMask = 0;
            _protectRescueCount = 0;
            _protectLastMsg = "";
            _nextProtectStatusPollAt = 0f;
            _printPodLock = false;
            _techGraph = null;
            _nextTechGraphRetryAt = 0f;
            _undoCount = 0;
            _undoLabel = "";
        }

        void TickPodAutoApplyWatcher()
        {
            ModDupeProfile defProf = FindDefaultProfile();
            if (defProf == null) return;
            string p, e;
            if (!ExecOk("HELPERCMD IMMIGRANT_STATE", out p, out e) || string.IsNullOrEmpty(p)) return;
            string[] lines = p.Replace("\r\n", "\n").Split('\n');
            bool open = false;
            bool batchApplied = false;
            int hash = 0;
            int count = 0;
            string[] hdr = lines[0].Split(' ');
            for (int i = 0; i < hdr.Length; i++)
            {
                int col = hdr[i].IndexOf(':');
                if (col <= 0) continue;
                string k = hdr[i].Substring(0, col);
                string v = hdr[i].Substring(col + 1);
                if (k == "open") open = (v == "1");
                else if (k == "batchApplied") batchApplied = (v == "1");
                else if (k == "screenHash") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out hash);
                else if (k == "count") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
            }
            // Do NOT clear _autoAppliedPodHashes when !open — ONI reuses the exact same containers across close/reopen.
            if (!open || hash == 0 || batchApplied || _autoAppliedPodHashes.Contains(hash)) return;

            int parsedRows = 0;
            int firstCharSlot = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("CHAR|", StringComparison.Ordinal))
                {
                    parsedRows++;
                    string[] c = lines[i].Split('|');
                    if (firstCharSlot < 0 && c.Length >= 2)
                        firstCharSlot = ParseI(c, 1);
                }
                else if (lines[i].StartsWith("PKG|", StringComparison.Ordinal))
                {
                    parsedRows++;
                }
            }

            if (firstCharSlot < 0)
            {
                if (count > 0 && parsedRows < count) return; // DelayedGeneration not finished yet
                _autoAppliedPodHashes.Add(hash); // care-packages only
                return;
            }

            string rp, re;
            bool ok = ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD IMMIGRANT_APPLY_PROFILE {0} 2 {1}",
                firstCharSlot, defProf.RollPayloadBase64(_modRng)), out rp, out re);
            if (!ok && re != null && re.IndexOf("container-initializing", StringComparison.OrdinalIgnoreCase) >= 0)
                return; // Retry once on next tick after DelayedGeneration finishes

            _autoAppliedPodHashes.Add(hash);
            if (ok)
            {
                if (string.IsNullOrEmpty(rp) || !rp.StartsWith("skipped-already-applied", StringComparison.OrdinalIgnoreCase))
                {
                    Log(ModL10n.F("[打印舱方案] 已自动将默认方案「{0}」套用至槽位 {1}",
                        "[Pod Preset] Auto-applied default '{0}' to slot {1}",
                        ModL10n.ProfileDisplayName(defProf.Name), firstCharSlot + 1), true);
                    if (_showImmReroll) RefreshImmigrantState();
                }
            }
            else if (!string.IsNullOrEmpty(re))
            {
                Log(ModL10n.T("[打印舱方案] 自动套用已跳过：", "[Pod Preset] Auto-apply skipped: ") + ModL10n.HumanizeErr(re), false);
            }
        }

        ModDupeProfile FindDefaultProfile()
        {
            for (int i = 0; i < ModStorage.Profiles.Count; i++)
            {
                if (string.Equals(ModStorage.Profiles[i].Name, ModStorage.DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                    return ModStorage.Profiles[i];
            }
            return ModStorage.Profiles.Count > 0 ? ModStorage.Profiles[0] : null;
        }

        void RestoreSavedTogglesMod()
        {
            _pendingRestoreToggles = false;
            List<string> restored = new List<string>();
            string p, e;

            // The scheduled retry pass exists ONLY for MORALEALL's done:0 retry. The other five
            // toggles are independent and were already attempted in the first pass.
            if (_moraleRestoreRetry)
            {
                RestoreSavedMoraleToggle(restored);
                if (restored.Count > 0)
                {
                    Log(ModL10n.T("[自动恢复] 已启用上次保存的功能：", "[Restored] Re-enabled saved settings: ") +
                        string.Join(", ", restored.ToArray()), false);
                }
                return;
            }

            if (ModStorage.SavedStressCap >= 0f)
            {
                if (ExecOk("STRESS " + ModStorage.SavedStressCap.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _stressCapActive = ModStorage.SavedStressCap;
                    _stressInput = _stressCapActive.ToString("0", CultureInfo.InvariantCulture);
                    restored.Add(ModL10n.T("压力≤", "Stress<=") + _stressCapActive.ToString("0.#", CultureInfo.InvariantCulture) + "%");
                }
            }
            if (ModStorage.SavedMoraleExp >= 0f)
            {
                if (ExecOk("MORALEEXP " + ModStorage.SavedMoraleExp.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _moraleExpActive = ModStorage.SavedMoraleExp;
                    _moraleExpInput = _moraleExpActive.ToString("0", CultureInfo.InvariantCulture);
                    restored.Add(ModL10n.T("需求≤", "Need<=") + _moraleExpActive.ToString("0.#", CultureInfo.InvariantCulture));
                }
            }
            if (ModStorage.SavedWorkSpeed > 0f)
            {
                if (ExecOk("HELPERCMD WORKSPEED " + ModStorage.SavedWorkSpeed.ToString("0.#", CultureInfo.InvariantCulture), out p, out e))
                {
                    _workSpeedActive = ModStorage.SavedWorkSpeed;
                    _workSpeedInput = _workSpeedActive.ToString("0", CultureInfo.InvariantCulture);
                    restored.Add(ModL10n.T("效率+", "Work+") + _workSpeedActive.ToString("0.#", CultureInfo.InvariantCulture));
                }
            }
            if (ModStorage.SavedSurvivalMask != 0)
            {
                int sm = ModStorage.SavedSurvivalMask & ModStorage.SurvivalAllMask;
                if (sm != 0 && ExecOk("SURVIVAL " + sm.ToString(CultureInfo.InvariantCulture), out p, out e))
                {
                    _survivalMask = sm;
                    _nextProtectStatusPollAt = 0f;
                    if ((sm & ModStorage.SurvivalRescueAllMask) != 0)
                        restored.Add(ModL10n.T("防死保护", "Anti-Death"));
                    if ((sm & ModStorage.SurvivalVitalsAllMask) != 0)
                        restored.Add(ModL10n.T("生存锁", "VitalLocks"));
                }
            }
            if (ModStorage.SavedPrintPodLock)
            {
                if (ExecOk("PRINTPODLOCK 1", out p, out e))
                {
                    _printPodLock = true;
                    restored.Add(ModL10n.T("无限打印舱", "PodLock"));
                }
            }
            if (ModStorage.SpeedMapEnabled)
            {
                if (ApplySpeedSlotMappingToGame(false))
                    restored.Add(ModL10n.T("原版速度替换", "SpeedMap"));
            }

            RestoreSavedMoraleToggle(restored);

            if (restored.Count > 0)
            {
                Log(ModL10n.T("[自动恢复] 已启用上次保存的功能：", "[Restored] Re-enabled saved settings: ") +
                    string.Join(", ", restored.ToArray()), false);
            }
        }

        void RestoreSavedMoraleToggle(List<string> restored)
        {
            if (ModStorage.SavedMoraleBoost < 0) return;
            string p, e;
            if (!ExecOk("HELPERCMD MORALEALL " + ModStorage.SavedMoraleBoost.ToString(CultureInfo.InvariantCulture), out p, out e))
                return;
            bool doneZero = p != null && p.IndexOf("done:0", StringComparison.OrdinalIgnoreCase) >= 0;
            if (doneZero)
            {
                if (!_moraleRestoreRetry)
                {
                    _moraleRestoreRetry = true;
                    _pendingRestoreToggles = true;
                    _restoreTogglesAt = Time.unscaledTime + 1.8f;
                }
                else
                {
                    _moraleRestoreRetry = false;
                    Log(ModL10n.T("[提示] 士气恢复仍未找到可作用的复制人（done:0），已停止重试，不再标记为已恢复。",
                        "[Note] Morale restore still found no affected duplicants (done:0); stopped retrying and did not mark it as restored."), false);
                }
                return;
            }
            _moraleRestoreRetry = false;
            _moraleBoostActive = ModStorage.SavedMoraleBoost;
            _moraleInput = _moraleBoostActive.ToString(CultureInfo.InvariantCulture);
            restored.Add(ModL10n.T("士气+", "Morale+") + _moraleBoostActive);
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
                    try { _saveName = Path.GetFileNameWithoutExtension(sp); } catch { _saveName = sp; }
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
                _researchStatusText = ModL10n.F("方案已全部完成：{0}", "Completed: {0}", plan != null ? ModL10n.ResearchPlanDisplayName(plan.Name) : "");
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

        bool HotkeyAlreadyHandled()
        {
            return _hotkeyConsumedFrame == Time.frameCount;
        }

        void MarkHotkeyHandled()
        {
            _hotkeyConsumedFrame = Time.frameCount;
        }

        static bool SafeGetKey(KeyCode key)
        {
            try { return Input.GetKey(key); }
            catch { return false; }
        }

        static bool SafeGetKeyDown(KeyCode key)
        {
            try { return Input.GetKeyDown(key); }
            catch { return false; }
        }

        static bool AltHeld()
        {
            return SafeGetKey(KeyCode.LeftAlt) || SafeGetKey(KeyCode.RightAlt) || SafeGetKey(KeyCode.AltGr);
        }

        static bool CtrlHeld()
        {
            return SafeGetKey(KeyCode.LeftControl) || SafeGetKey(KeyCode.RightControl);
        }

        static bool ShiftHeld()
        {
            return SafeGetKey(KeyCode.LeftShift) || SafeGetKey(KeyCode.RightShift);
        }

        static bool IsTildeKey(KeyCode key)
        {
            return key == KeyCode.BackQuote || key == KeyCode.Tilde;
        }

        static KeyCode NormalizeHotkey(KeyCode key)
        {
            return key == KeyCode.Tilde ? KeyCode.BackQuote : key;
        }

        static bool SameHotkey(KeyCode a, KeyCode b)
        {
            if (a == KeyCode.None || b == KeyCode.None) return false;
            if (a == b) return true;
            return IsTildeKey(a) && IsTildeKey(b);
        }

        static bool IsBindableHotkey(KeyCode key)
        {
            if (key == KeyCode.None || key == KeyCode.Escape) return false;
            if (key == KeyCode.Delete || key == KeyCode.Backspace) return false;
            if (key == KeyCode.Space || key == KeyCode.Tab) return false;
            if (key == KeyCode.LeftAlt || key == KeyCode.RightAlt || key == KeyCode.AltGr) return false;
            if (key == KeyCode.LeftControl || key == KeyCode.RightControl) return false;
            if (key == KeyCode.LeftShift || key == KeyCode.RightShift) return false;
            if (key == KeyCode.LeftWindows || key == KeyCode.RightWindows) return false;
            if (key == KeyCode.LeftCommand || key == KeyCode.RightCommand || key == KeyCode.Menu) return false;
            string name = key.ToString();
            if (name.StartsWith("Mouse", StringComparison.Ordinal) || name.StartsWith("Joystick", StringComparison.Ordinal))
                return false;
            return true;
        }

        static bool TildeKeyDown()
        {
            return SafeGetKeyDown(KeyCode.BackQuote) || SafeGetKeyDown(KeyCode.Tilde);
        }

        static bool BoundHotkeyDown(KeyCode bound)
        {
            if (bound == KeyCode.None) return false;
            if (IsTildeKey(bound)) return TildeKeyDown();
            return SafeGetKeyDown(bound);
        }

        static bool EventTildeDown(Event ev)
        {
            if (ev == null) return false;
            if (IsTildeKey(ev.keyCode)) return true;
            char c = ev.character;
            return c == '`' || c == '~';
        }

        static bool EventKeyOrChar(Event ev, KeyCode key, char lower, char upper)
        {
            if (ev == null) return false;
            if (ev.keyCode == key) return true;
            return ev.character == lower || ev.character == upper;
        }

        static KeyCode EventBindableKey(Event ev)
        {
            if (ev == null) return KeyCode.None;
            if (IsBindableHotkey(ev.keyCode)) return NormalizeHotkey(ev.keyCode);
            char c = ev.character;
            if (c >= 'a' && c <= 'z') return (KeyCode)((int)KeyCode.A + (c - 'a'));
            if (c >= 'A' && c <= 'Z') return (KeyCode)((int)KeyCode.A + (c - 'A'));
            if (c >= '0' && c <= '9') return (KeyCode)((int)KeyCode.Alpha0 + (c - '0'));
            if (c == '`' || c == '~') return KeyCode.BackQuote;
            return KeyCode.None;
        }

        void ToggleMainPanelFromHotkey()
        {
            _showMain = !_showMain;
            if (_showMain) _pendingFrontWinId = WIN_MAIN;
            else { try { GUIUtility.keyboardControl = 0; } catch { } }
            Log(_showMain
                ? ModL10n.T("[热键] 已展开主面板", "[Hotkey] Main panel opened")
                : ModL10n.T("[热键] 已收起主面板", "[Hotkey] Main panel hidden"), false);
            Debug.Log("[ONITrainerMod] HOTKEY main=" + (_showMain ? "1" : "0"));
        }

        void ToggleCapsuleFromHotkey()
        {
            ModStorage.ShowCapsule = !ModStorage.ShowCapsule;
            ModStorage.Save();
            Log(ModStorage.ShowCapsule
                ? ModL10n.T("[热键] 已展开顶部快捷栏", "[Hotkey] Top HUD shown")
                : ModL10n.T("[热键] 已收起顶部快捷栏", "[Hotkey] Top HUD hidden"), false);
            Debug.Log("[ONITrainerMod] HOTKEY capsule=" + (ModStorage.ShowCapsule ? "1" : "0"));
        }

        bool TryHandleBuiltinAltHotkeys(bool alt, bool tildeDown, bool zDown, bool n1, bool n2, bool n3)
        {
            if (!alt) return false;
            if (tildeDown)
            {
                ToggleMainPanelFromHotkey();
                return true;
            }
            if (zDown)
            {
                ToggleCapsuleFromHotkey();
                return true;
            }
            if (!_inSave) return false;
            if (n1) { SetGameSpeed(1f); return true; }
            if (n2) { SetGameSpeed(3f); return true; }
            if (n3) { SetGameSpeed(12f); return true; }
            return false;
        }

        bool TryCaptureHotkey(KeyCode key, bool cancel, bool clear)
        {
            if (_capturingHotkeyIdx < 0) return false;
            if (cancel)
            {
                _capturingHotkeyIdx = -1;
                MarkHotkeyHandled();
                return true;
            }
            if (clear)
            {
                AssignHotkey(_capturingHotkeyIdx, KeyCode.None);
                _capturingHotkeyIdx = -1;
                MarkHotkeyHandled();
                return true;
            }
            if (!IsBindableHotkey(key)) return false;
            AssignHotkey(_capturingHotkeyIdx, NormalizeHotkey(key));
            _capturingHotkeyIdx = -1;
            MarkHotkeyHandled();
            return true;
        }

        void HandleGuiHotkeys(Event ev)
        {
            if (ev == null) return;
            EventType t = ev.rawType;
            if (t != EventType.KeyDown) t = ev.type;
            if (t != EventType.KeyDown) return;
            if (HotkeyAlreadyHandled()) return;

            if (_capturingHotkeyIdx >= 0)
            {
                bool cancel = ev.keyCode == KeyCode.Escape;
                bool clear = ev.keyCode == KeyCode.Delete || ev.keyCode == KeyCode.Backspace;
                KeyCode cap = EventBindableKey(ev);
                if (TryCaptureHotkey(cap, cancel, clear))
                    ev.Use();
                return;
            }

            bool alt = ev.alt || AltHeld();
            if (TryHandleBuiltinAltHotkeys(
                alt,
                EventTildeDown(ev),
                EventKeyOrChar(ev, KeyCode.Z, 'z', 'Z'),
                EventKeyOrChar(ev, KeyCode.Alpha1, '1', '1') || ev.keyCode == KeyCode.Keypad1,
                EventKeyOrChar(ev, KeyCode.Alpha2, '2', '2') || ev.keyCode == KeyCode.Keypad2,
                EventKeyOrChar(ev, KeyCode.Alpha3, '3', '3') || ev.keyCode == KeyCode.Keypad3))
            {
                MarkHotkeyHandled();
                ev.Use();
                return;
            }

            if (_typingInMod) return;
            if (ModStorage.HotkeysEnabled && ModStorage.HkToggleMain != KeyCode.None)
            {
                bool toggle = ev.keyCode == ModStorage.HkToggleMain ||
                    (IsTildeKey(ModStorage.HkToggleMain) && EventTildeDown(ev));
                if (toggle)
                {
                    ToggleMainPanelFromHotkey();
                    MarkHotkeyHandled();
                    ev.Use();
                }
            }
        }

        void HandleGlobalHotkeys()
        {
            if (HotkeyAlreadyHandled()) return;

            if (_capturingHotkeyIdx >= 0)
            {
                if (SafeGetKeyDown(KeyCode.Escape))
                {
                    TryCaptureHotkey(KeyCode.None, true, false);
                    return;
                }
                if (SafeGetKeyDown(KeyCode.Delete) || SafeGetKeyDown(KeyCode.Backspace))
                {
                    TryCaptureHotkey(KeyCode.None, false, true);
                    return;
                }
                Array keys = Enum.GetValues(typeof(KeyCode));
                for (int i = 0; i < keys.Length; i++)
                {
                    KeyCode k = (KeyCode)keys.GetValue(i);
                    if (!IsBindableHotkey(k)) continue;
                    if (SafeGetKeyDown(k))
                    {
                        TryCaptureHotkey(k, false, false);
                        return;
                    }
                }
                return;
            }

            bool alt = AltHeld();
            bool shift = ShiftHeld();
            bool ctrl = CtrlHeld();

            // Built-in Alt shortcuts stay active even when custom hotkeys are disabled,
            // so the panel can always be recalled after hiding the HUD.
            if (TryHandleBuiltinAltHotkeys(
                alt,
                TildeKeyDown(),
                SafeGetKeyDown(KeyCode.Z),
                SafeGetKeyDown(KeyCode.Alpha1) || SafeGetKeyDown(KeyCode.Keypad1),
                SafeGetKeyDown(KeyCode.Alpha2) || SafeGetKeyDown(KeyCode.Keypad2),
                SafeGetKeyDown(KeyCode.Alpha3) || SafeGetKeyDown(KeyCode.Keypad3)))
            {
                MarkHotkeyHandled();
                return;
            }

            if (_typingInMod) return;

            // When the mouse is over a Mod window (_weBlockedGame == true), KInputManager.devToolFocus suppresses game hotkeys.
            // Intercept Space / Tab here even when custom Mod hotkeys are disabled so pause & speed cycling still work seamlessly.
            if (_inSave && _weBlockedGame && !alt && !ctrl && !shift)
            {
                if (SafeGetKeyDown(KeyCode.Space)) { ToggleGamePauseMod(); MarkHotkeyHandled(); return; }
                if (SafeGetKeyDown(KeyCode.Tab)) { CycleGameSpeedMod(); MarkHotkeyHandled(); return; }
            }

            if (!ModStorage.HotkeysEnabled) return;

            if (BoundHotkeyDown(ModStorage.HkToggleMain))
            {
                ToggleMainPanelFromHotkey();
                MarkHotkeyHandled();
                return;
            }
            if (!_inSave) return;

            if (BoundHotkeyDown(ModStorage.HkResearchAll)) { DoResearchAll(); MarkHotkeyHandled(); }
            else if (BoundHotkeyDown(ModStorage.HkSkillAdd)) { DoSkillAddAll(); MarkHotkeyHandled(); }
            else if (BoundHotkeyDown(ModStorage.HkSkillMax)) { DoSkillMaxAll(); MarkHotkeyHandled(); }
            else if (BoundHotkeyDown(ModStorage.HkSpawnCursor)) { DoSpawnSelectedElementAtCursor(); MarkHotkeyHandled(); }
            else if (BoundHotkeyDown(ModStorage.HkResearchPath)) { DoResearchCurrentPath(); MarkHotkeyHandled(); }
            else if (BoundHotkeyDown(ModStorage.HkDupeSkill)) { OpenFloatingWindow(WIN_DUPESKILL); MarkHotkeyHandled(); }
        }

        static Rect EffectiveWindowRect(Rect r, bool shaded)
        {
            return shaded ? new Rect(r.x, r.y, r.width, 42f) : r;
        }

        bool ShouldShowMiniIcon()
        {
            return !ModStorage.ShowCapsule && !_showMain;
        }

        static Vector2 GetVirtualMousePos()
        {
            return ModUiTheme.ScreenToVirtual(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
        }

        bool IsVirtualPointOverAnyVisibleModRect(Vector2 virtPt)
        {
            if (ModStorage.ShowCapsule && _capsuleRect.Contains(virtPt)) return true;
            if (ShouldShowMiniIcon() && _miniIconRect.Contains(virtPt)) return true;
            if (_showGuide && EffectiveWindowRect(_guideRect, _guideShaded).Contains(virtPt)) return true;
            if (_showMain && _mainRect.Contains(virtPt)) return true;
            if (_showTechTree && EffectiveWindowRect(_techTreeRect, _techTreeShaded).Contains(virtPt)) return true;
            if (_showEffSupply && EffectiveWindowRect(_effSupplyRect, _effSupplyShaded).Contains(virtPt)) return true;
            if (_showNoManual && EffectiveWindowRect(_noManualRect, _noManualShaded).Contains(virtPt)) return true;
            if (_showImmReroll && EffectiveWindowRect(_immRerollRect, _immRerollShaded).Contains(virtPt)) return true;
            if (_showDupeProfiles && EffectiveWindowRect(_dupeProfilesRect, _dupeProfilesShaded).Contains(virtPt)) return true;
            if (_showDupeEdit && EffectiveWindowRect(_dupeEditRect, _dupeEditShaded).Contains(virtPt)) return true;
            if (_showDupeSkill && EffectiveWindowRect(_dupeSkillRect, _dupeSkillShaded).Contains(virtPt)) return true;
            if (_showGeyserEdit && EffectiveWindowRect(_geyserEditRect, _geyserEditShaded).Contains(virtPt)) return true;
            if (_showDiag && EffectiveWindowRect(_diagRect, _diagShaded).Contains(virtPt)) return true;
            if (_showSeed && EffectiveWindowRect(_seedRect, _seedShaded).Contains(virtPt)) return true;
            if (_showElemPicker && EffectiveWindowRect(_elemPickerRect, _elemPickerShaded).Contains(virtPt)) return true;
            if (_showSettings && EffectiveWindowRect(_settingsRect, _settingsShaded).Contains(virtPt)) return true;
            if (_showSpeedCfg && EffectiveWindowRect(_speedCfgRect, _speedCfgShaded).Contains(virtPt)) return true;
            if (_showCreatureSpawn && EffectiveWindowRect(_creatureSpawnRect, _creatureSpawnShaded).Contains(virtPt)) return true;
            if (_showQuickBar && EffectiveWindowRect(_quickBarRect, _quickBarShaded).Contains(virtPt)) return true;
            if (_showModMgr && EffectiveWindowRect(_modMgrRect, _modMgrShaded).Contains(virtPt)) return true;
            if (_showDlcMgr && EffectiveWindowRect(_dlcMgrRect, _dlcMgrShaded).Contains(virtPt)) return true;
            if (_showRocket && EffectiveWindowRect(_rocketRect, _rocketShaded).Contains(virtPt)) return true;
            if (_inSave)
            {
                if (ModStorage.ShowInfoCard && EffectiveWindowRect(_infoRect, _infoShaded).Contains(virtPt)) return true;
                if (ModStorage.ShowGeyserTracker && EffectiveWindowRect(_geyserRect, _geyserShaded).Contains(virtPt)) return true;
                if (ModStorage.ShowGasOverlay && EffectiveWindowRect(_gasRect, _gasShaded).Contains(virtPt)) return true;
                if (ModStorage.ShowMapOverlay && EffectiveWindowRect(_mapRect, _mapShaded).Contains(virtPt)) return true;
                if (ModStorage.ShowAutoOverlay && EffectiveWindowRect(_autoRect, _autoShaded).Contains(virtPt)) return true;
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

        bool HasAnyEditableModWindowOpen()
        {
            if (_showMain && _tabIndex != 0) return true;
            if (_showTechTree && !_techTreeShaded) return true;
            if (_showEffSupply && !_effSupplyShaded) return true;
            if (_showNoManual && !_noManualShaded) return true;
            if (_showImmReroll && !_immRerollShaded) return true;
            if (_showDupeProfiles && !_dupeProfilesShaded) return true;
            if (_showDupeEdit && !_dupeEditShaded) return true;
            if (_showDupeSkill && !_dupeSkillShaded) return true;
            if (_showGeyserEdit && !_geyserEditShaded) return true;
            if (_showDiag && !_diagShaded) return true;
            if (_showSeed && !_seedShaded) return true;
            if (_showElemPicker && !_elemPickerShaded) return true;
            if (_showSettings && !_settingsShaded) return true;
            if (_showSpeedCfg && !_speedCfgShaded) return true;
            if (_showCreatureSpawn && !_creatureSpawnShaded) return true;
            if (_showQuickBar && !_quickBarShaded) return true;
            if (_showModMgr && !_modMgrShaded) return true;
            if (_showDlcMgr && !_dlcMgrShaded) return true;
            if (_showRocket && !_rocketShaded) return true;
            return false;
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
                if (!HasAnyEditableModWindowOpen() && GUIUtility.keyboardControl != 0)
                    GUIUtility.keyboardControl = 0;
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
                else if (k == "paused") _gamePaused = (v == "1");
                else if (k == "speed" && !_speedDragging) { float spv; if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out spv) && spv > 0.05f) _speedActive = spv; }
            }
            if (cycle > 0)
            {
                double pctShown = pct <= 1.05 ? (pct * 100.0) : pct;
                _colonyInfoText = ModL10n.F("第 {0} 周期 ({1:0}%) · {2} 人 · 均压 {3:0.#}% · 士气 {4:0.#}",
                    "Cycle {0} ({1:0}%) · {2} Dupes · Stress {3:0.#}% · Morale {4:0.#}",
                    cycle, pctShown, dupes, stress < 0 ? 0 : stress, morale < 0 ? 0 : morale);
            }
        }

        void RefreshAchievementHeader()
        {
            string p, err;
            if (ExecOk("HELPERCMD ACHIEVEMENTSTATE", out p, out err))
            {
                _achIsSafe = p.Contains("debug:0") && p.Contains("sandbox:0");
                _achText = _achIsSafe
                    ? ModL10n.T("Mod 模式（成就已禁用）", "Mod Mode (Achievements Disabled)")
                    : ModL10n.T("Mod + 沙盒/调试（成就已禁用）", "Mod + Sandbox/Debug (Achievements Disabled)");
            }
        }

        void EnsureBackupOnce()
        {
            if (!ModStorage.AutoBackupEnabled || _autoBackupDoneThisSave || !_inSave) return;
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
            if (raw.StartsWith("OK ", StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("OK\n", StringComparison.OrdinalIgnoreCase))
            {
                payload = raw.Substring(3);
                err = null;
                return true;
            }
            if (raw.StartsWith("OK\r\n", StringComparison.OrdinalIgnoreCase))
            {
                payload = raw.Substring(4);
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
            if (_logs.Count > 200) _logs.RemoveAt(0);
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

            HandleGuiHotkeys(Event.current);

            // Prevent IMGUI from letting Space/Tab activate focused buttons or jump focus while in-game.
            Event topEv = Event.current;
            if (_inSave && !_typingInMod && _capturingHotkeyIdx < 0 && topEv != null &&
                (topEv.type == EventType.KeyDown || topEv.type == EventType.KeyUp) &&
                !topEv.alt && !topEv.control && !topEv.shift &&
                (topEv.keyCode == KeyCode.Space || topEv.keyCode == KeyCode.Tab ||
                 topEv.character == ' ' || topEv.character == '\t'))
            {
                topEv.Use();
            }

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

            // 1. Compact status capsule: save status + one button to open the main window
            if (ModStorage.ShowCapsule)
            {
                string capText = CapsuleStatusText();
                float textW = ModUiTheme.CapsuleLabelStyle != null
                    ? ModUiTheme.CapsuleLabelStyle.CalcSize(new GUIContent(capText)).x
                    : (capText.Length * 11f);
                float targetCapW = Math.Max(300f, textW + 150f);
                float maxCapW = Math.Max(300f, vw - 16f);
                if (targetCapW > maxCapW) targetCapW = maxCapW;
                _capsuleRect.width = targetCapW;
                _capsuleRect.height = 34f;
                if (ModStorage.CapsuleX < 0f)
                    _capsuleRect.x = Math.Max(12f, (vw - _capsuleRect.width) * 0.5f);

                _capsuleRect = ClampVirtualRect(_capsuleRect, vw, vh);
                Rect capBefore = _capsuleRect;
                _capsuleRect = GUI.Window(WIN_CAPSULE, _capsuleRect, DrawCapsuleWindow, "", ModUiTheme.CapsuleStyle);
                if (MovedByUser(capBefore, _capsuleRect))
                {
                    ModStorage.CapsuleX = _capsuleRect.x;
                    ModStorage.CapsuleY = _capsuleRect.y;
                    _rectsDirty = true;
                }
            }

            // 1b. Small draggable floating icon when top quick bar is disabled and main window is closed
            bool showMiniIcon = ShouldShowMiniIcon();
            if (showMiniIcon)
            {
                _miniIconRect.width = 44f;
                _miniIconRect.height = 44f;
                if (ModStorage.MiniIconX < 0f && !_miniIconDragging)
                    _miniIconRect.x = Math.Max(12f, (vw - _miniIconRect.width) * 0.5f);
                _miniIconRect = ClampVirtualRect(_miniIconRect, vw, vh);
                GUI.Window(WIN_MINI_ICON, _miniIconRect, DrawMiniIconWindow, "", ModUiTheme.MiniIconWindowStyle);

                Vector2 virtMouseNow = GetVirtualMousePos();
                if (_miniIconRect.Contains(virtMouseNow) && !_miniIconDragging && ModUiTheme.TooltipStyle != null)
                {
                    string tip = ModL10n.T("点击打开 ONI 修改器（可拖动）", "Click to open ONI Trainer (drag to move)");
                    float tipW = Math.Max(170f, ModUiTheme.TooltipStyle.CalcSize(new GUIContent(tip)).x + 12f);
                    float tipX = _miniIconRect.x + (_miniIconRect.width - tipW) * 0.5f;
                    if (tipX < 6f) tipX = 6f;
                    if (tipX + tipW > vw - 6f) tipX = Math.Max(6f, vw - tipW - 6f);
                    float tipY = (_miniIconRect.yMax + 32f <= vh) ? (_miniIconRect.yMax + 6f) : Math.Max(6f, _miniIconRect.y - 30f);
                    GUI.Label(new Rect(tipX, tipY, tipW, 24f), tip, ModUiTheme.TooltipStyle);
                }
            }

            // 2. Toast notification beneath capsule (non-interactive)
            if (!string.IsNullOrEmpty(_toastMsg) && Time.unscaledTime < _toastUntil)
            {
                Rect tr = ModStorage.ShowCapsule
                    ? new Rect(_capsuleRect.x, _capsuleRect.yMax + 4f, Math.Max(360f, _capsuleRect.width), 24f)
                    : new Rect(Math.Max(12f, (vw - 420f) * 0.5f), showMiniIcon ? 60f : 12f, 420f, 24f);
                GUI.Label(tr, _toastMsg, _toastIsErr ? ModUiTheme.ToastErrStyle : ModUiTheme.ToastOkStyle);
            }

            // 3. EXE-Style Floating Main Window
            if (_showMain)
            {
                Rect drawR = ClampVirtualRect(_mainRect, vw, vh);
                Rect mainBefore = drawR;
                Rect outR = GUI.Window(WIN_MAIN, drawR, DrawMainWindow, "", ModUiTheme.WindowStyle);
                if (MovedByUser(mainBefore, outR))
                {
                    _mainRect.x = outR.x;
                    _mainRect.y = outR.y;
                    ModStorage.MainX = _mainRect.x;
                    ModStorage.MainY = _mainRect.y;
                    _rectsDirty = true;
                }
                else
                {
                    _mainRect.x = outR.x;
                    _mainRect.y = outR.y;
                }
            }

            // 4. Dedicated Pop-Out Floating Windows (matching EXE dialogs)
            DrawManagedWindow(WIN_EFFSUPPLY, _showEffSupply, ref _effSupplyRect, _effSupplyShaded, DrawEffSupplyWindow,
                ModStorage.EffMagicMode > 0 ? ModUiTheme.FloatingPurpleWindowStyle : ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.EffSupplyX = r.x; ModStorage.EffSupplyY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_NOMANUAL, _showNoManual, ref _noManualRect, _noManualShaded, DrawNoManualWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.NoManualX = r.x; ModStorage.NoManualY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_IMMREROLL, _showImmReroll, ref _immRerollRect, _immRerollShaded, DrawImmRerollWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.ImmRerollX = r.x; ModStorage.ImmRerollY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_DUPEPROFILES, _showDupeProfiles, ref _dupeProfilesRect, _dupeProfilesShaded, DrawDupeProfilesWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.DupeProfX = r.x; ModStorage.DupeProfY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_DUPEEDIT, _showDupeEdit, ref _dupeEditRect, _dupeEditShaded, DrawDupeEditWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.DupeEditX = r.x; ModStorage.DupeEditY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_DUPESKILL, _showDupeSkill, ref _dupeSkillRect, _dupeSkillShaded, DrawDupeSkillWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.DupeSkillX = r.x; ModStorage.DupeSkillY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_GEYSEREDIT, _showGeyserEdit, ref _geyserEditRect, _geyserEditShaded, DrawGeyserEditWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.GeyserEditX = r.x; ModStorage.GeyserEditY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_DIAG, _showDiag, ref _diagRect, _diagShaded, DrawDiagWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.DiagX = r.x; ModStorage.DiagY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_SEED, _showSeed, ref _seedRect, _seedShaded, DrawSeedWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.SeedX = r.x; ModStorage.SeedY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_ELEMPICKER, _showElemPicker, ref _elemPickerRect, _elemPickerShaded, DrawElemPickerWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.ElemPickX = r.x; ModStorage.ElemPickY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_SETTINGS, _showSettings, ref _settingsRect, _settingsShaded, DrawSettingsWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.SettingsX = r.x; ModStorage.SettingsY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_SPEEDCFG, _showSpeedCfg, ref _speedCfgRect, _speedCfgShaded, DrawSpeedConfigWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.SpeedCfgX = r.x; ModStorage.SpeedCfgY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_CREATURESPAWN, _showCreatureSpawn, ref _creatureSpawnRect, _creatureSpawnShaded, DrawCreatureSpawnWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.CreatureSpawnX = r.x; ModStorage.CreatureSpawnY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_QUICKBAR, _showQuickBar, ref _quickBarRect, _quickBarShaded, DrawQuickBarWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.QuickBarX = r.x; ModStorage.QuickBarY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_MODMGR, _showModMgr, ref _modMgrRect, _modMgrShaded, DrawModMgrWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.ModMgrX = r.x; ModStorage.ModMgrY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_DLCMGR, _showDlcMgr, ref _dlcMgrRect, _dlcMgrShaded, DrawDlcMgrWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.DlcMgrX = r.x; ModStorage.DlcMgrY = r.y; }, vw, vh);

            DrawManagedWindow(WIN_ROCKET, _showRocket, ref _rocketRect, _rocketShaded, DrawRocketWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.RocketWinX = r.x; ModStorage.RocketWinY = r.y; }, vw, vh);

            // 5. Live In-Save Overlays
            if (_inSave)
            {
                DrawManagedWindow(WIN_INFO, ModStorage.ShowInfoCard, ref _infoRect, _infoShaded, DrawInfoCardWindow,
                    ModUiTheme.FloatingWindowStyle,
                    delegate(Rect r) { ModStorage.InfoX = r.x; ModStorage.InfoY = r.y; }, vw, vh);
                DrawManagedWindow(WIN_GEYSER, ModStorage.ShowGeyserTracker, ref _geyserRect, _geyserShaded, DrawGeyserTrackerWindow,
                    ModUiTheme.FloatingWindowStyle,
                    delegate(Rect r) { ModStorage.GeyserX = r.x; ModStorage.GeyserY = r.y; }, vw, vh);
                DrawManagedWindow(WIN_GAS, ModStorage.ShowGasOverlay, ref _gasRect, _gasShaded, DrawGasOverlayWindow,
                    ModUiTheme.FloatingWindowStyle,
                    delegate(Rect r) { ModStorage.GasX = r.x; ModStorage.GasY = r.y; }, vw, vh);
                DrawManagedWindow(WIN_MAP, ModStorage.ShowMapOverlay, ref _mapRect, _mapShaded, DrawMapOverlayWindow,
                    ModUiTheme.FloatingWindowStyle,
                    delegate(Rect r) { ModStorage.MapX = r.x; ModStorage.MapY = r.y; }, vw, vh);
                DrawManagedWindow(WIN_AUTO, ModStorage.ShowAutoOverlay, ref _autoRect, _autoShaded, DrawAutoOverlayWindow,
                    ModUiTheme.FloatingWindowStyle,
                    delegate(Rect r) { ModStorage.AutoX = r.x; ModStorage.AutoY = r.y; }, vw, vh);
            }

            // 6. Pop-out Interactive Tech Tree Planner
            DrawManagedWindow(WIN_TECHTREE, _showTechTree, ref _techTreeRect, _techTreeShaded, DrawTechTreeWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.TechTreeX = r.x; ModStorage.TechTreeY = r.y; }, vw, vh);

            // 7. First-Launch Paged Guide Window (front-most)
            DrawManagedWindow(WIN_GUIDE, _showGuide, ref _guideRect, _guideShaded, DrawGuideWindow,
                ModUiTheme.WindowStyle,
                delegate(Rect r) { ModStorage.GuideX = r.x; ModStorage.GuideY = r.y; }, vw, vh);

            if (_pendingFrontWinId > 0)
            {
                GUI.BringWindowToFront(_pendingFrontWinId);
                _pendingFrontWinId = -1;
            }

            GUI.matrix = prevMat;
            ExecutePendingSeedReportExport();
            FlushDirtyRectsIfNeeded(false);
        }

        void DrawManagedWindow(int winId, bool visible, ref Rect backingRect, bool shaded, GUI.WindowFunction fn, GUIStyle style, Action<Rect> onMoved, float vw, float vh)
        {
            if (!visible) return;
            Rect drawR = EffectiveWindowRect(backingRect, shaded);
            drawR = ClampVirtualRect(drawR, vw, vh);
            Rect before = drawR;
            Rect outR = GUI.Window(winId, drawR, fn, "", style);
            backingRect.x = outR.x;
            backingRect.y = outR.y;
            if (MovedByUser(before, outR))
            {
                if (onMoved != null) onMoved(backingRect);
                _rectsDirty = true;
            }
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
            if (r.width > vw - 12f) r.width = Math.Max(260f, vw - 12f);
            if (r.height > vh - 12f) r.height = Math.Max(42f, vh - 12f);
            if (r.x < 4f) r.x = 4f;
            if (r.y < 4f) r.y = 4f;
            if (r.xMax > vw - 4f) r.x = Math.Max(4f, vw - r.width - 4f);
            if (r.yMax > vh - 4f) r.y = Math.Max(4f, vh - r.height - 4f);
            return r;
        }

        string CapsuleStatusText()
        {
            if (!_inSave)
                return ModL10n.T("主菜单 · 等待加载存档", "Main Menu · Waiting for Colony");
            string s = _colonyInfoText;
            if (_gamePaused) s += ModL10n.T(" · 已暂停", " · Paused");
            return s;
        }

        void DrawCapsuleWindow(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("⋮⋮", ModUiTheme.DragGripStyle, GUILayout.Width(14f), GUILayout.Height(22f));
            Rect dotR = GUILayoutUtility.GetRect(10f, 22f, GUILayout.Width(10f), GUILayout.Height(22f));
            ModUiTheme.DrawCircle(new Rect(dotR.x + 1f, dotR.y + 7f, 8f, 8f), _inSave ? (_gamePaused ? ModUiTheme.Warn : ModUiTheme.Acc) : ModUiTheme.Warn);
            GUILayout.Label(CapsuleStatusText(), ModUiTheme.CapsuleLabelStyle, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
            if (GUILayout.Button(_showMain ? ModL10n.T("收起主窗口", "Hide Panel") : ModL10n.T("打开主窗口", "Open Panel"),
                _showMain ? ModUiTheme.ChipOnStyle : ModUiTheme.AccButtonStyle, GUILayout.Width(96f), GUILayout.Height(22f)))
            {
                _showMain = !_showMain;
                if (_showMain) _pendingFrontWinId = WIN_MAIN;
                else { try { GUIUtility.keyboardControl = 0; } catch { } }
            }
            GUILayout.EndHorizontal();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 34f));
        }
        void DrawMiniIconWindow(int id)
        {
            Rect localR = new Rect(0f, 0f, _miniIconRect.width, _miniIconRect.height);
            Vector2 virtMouse = GetVirtualMousePos();
            bool hovered = _miniIconRect.Contains(virtMouse);

            Texture2D tex = (hovered || _miniIconPressed) ? ModUiTheme.MiniIconHoverTex : ModUiTheme.MiniIconTex;
            if (tex != null)
                GUI.DrawTexture(localR, tex, ScaleMode.StretchToFill);

            Color dotCol = _inSave ? (_gamePaused ? ModUiTheme.Warn : ModUiTheme.Acc) : ModUiTheme.Warn;
            ModUiTheme.DrawCircle(new Rect(localR.width - 11f, 5f, 6f, 6f), dotCol);

            if (ModUiTheme.MiniIconLabelStyle != null)
                GUI.Label(new Rect(0f, 2f, localR.width, localR.height - 2f), "ONI", ModUiTheme.MiniIconLabelStyle);

            int cid = GUIUtility.GetControlID(FocusType.Passive);
            Event ev = Event.current;
            if (ev != null)
            {
                if (ev.type == EventType.MouseDown && ev.button == 0 && localR.Contains(ev.mousePosition))
                {
                    GUIUtility.hotControl = cid;
                    _miniIconPressed = true;
                    _miniIconDragging = false;
                    _miniIconPressVirt = virtMouse;
                    _miniIconOrigPos = new Vector2(_miniIconRect.x, _miniIconRect.y);
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && _miniIconPressed && GUIUtility.hotControl == cid)
                {
                    Vector2 delta = virtMouse - _miniIconPressVirt;
                    if (!_miniIconDragging && delta.sqrMagnitude >= 25f)
                        _miniIconDragging = true;
                    if (_miniIconDragging)
                    {
                        _miniIconRect.x = _miniIconOrigPos.x + delta.x;
                        _miniIconRect.y = _miniIconOrigPos.y + delta.y;
                        _miniIconRect = ClampVirtualRect(_miniIconRect, ModUiTheme.VirtualWidth, ModUiTheme.VirtualHeight);
                        ModStorage.MiniIconX = _miniIconRect.x;
                        ModStorage.MiniIconY = _miniIconRect.y;
                        _rectsDirty = true;
                    }
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && ev.button == 0 && _miniIconPressed && GUIUtility.hotControl == cid)
                {
                    bool wasDrag = _miniIconDragging;
                    _miniIconPressed = false;
                    _miniIconDragging = false;
                    GUIUtility.hotControl = 0;
                    ev.Use();
                    if (!wasDrag)
                    {
                        _showMain = true;
                        _pendingFrontWinId = WIN_MAIN;
                    }
                    else
                    {
                        _rectsDirty = true;
                    }
                }
            }
        }

        void DrawMainWindow(int id)
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
                _mainWindowHoverTip = null;
            // EXE-style top brand header bar
            Rect hdr = GUILayoutUtility.GetRect(100f, 42f, GUILayout.ExpandWidth(true), GUILayout.Height(42f));
            ModUiTheme.DrawSolidRect(hdr, ModUiTheme.Card);
            ModUiTheme.DrawSolidRect(new Rect(hdr.x, hdr.y, 4f, hdr.height), ModUiTheme.Acc);

            GUIStyle titleSt = new GUIStyle(ModUiTheme.BrandTitleStyle);
            titleSt.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(hdr.x + 14f, hdr.y + 8f, 165f, 26f), ModL10n.T("ONI 修改器", "ONI Trainer"), titleSt);

            float rightX = hdr.xMax - 6f;
            rightX -= 26f;
            if (GUI.Button(new Rect(rightX, hdr.y + 8f, 24f, 26f), "×", ModUiTheme.DangerButtonStyle)) { _showMain = false; try { GUIUtility.keyboardControl = 0; } catch { } }
            rightX -= 174f;
            GUIStyle stStyle = !_inSave ? ModUiTheme.BadgeNeutralStyle : (_achIsSafe ? ModUiTheme.BadgeOkStyle : ModUiTheme.BadgeWarnStyle);
            string stTxt = !_inSave
                ? ModL10n.T("● 等待进入存档…", "● Waiting for save…")
                : (_achIsSafe ? ModL10n.T("● 已连接存档 · 功能就绪", "● Colony Active · Ready") : ModL10n.T("● 沙盒/调试已开", "● Sandbox/Debug"));
            GUI.Label(new Rect(rightX, hdr.y + 8f, 168f, 26f), stTxt, stStyle);
            rightX -= 32f;
            if (GUI.Button(new Rect(rightX, hdr.y + 8f, 28f, 26f), "?", ModUiTheme.ButtonStyle)) OpenGuide(0);
            float settingsBtnW = ModL10n.IsEnglish ? 78f : 60f;
            rightX -= (settingsBtnW + 4f);
            if (GUI.Button(new Rect(rightX, hdr.y + 8f, settingsBtnW, 26f), ModL10n.T("设置", "Settings"), ModUiTheme.ButtonStyle)) OpenFloatingWindow(WIN_SETTINGS);
            rightX -= 64f;
            if (GUI.Button(new Rect(rightX, hdr.y + 8f, 60f, 26f), ModL10n.T("浮窗", "HUD"),
                ModStorage.ShowCapsule ? ModUiTheme.ChipOnStyle : ModUiTheme.ButtonStyle))
            {
                ModStorage.ShowCapsule = !ModStorage.ShowCapsule;
                ModStorage.Save();
            }
            rightX -= 114f;
            if (GUI.Button(new Rect(rightX, hdr.y + 8f, 110f, 26f), ModL10n.T("开局种子筛选", "Seed Explorer"), ModUiTheme.AccButtonStyle))
                OpenFloatingWindow(WIN_SEED);

            GUILayout.Space(6f);

            // Center 5 EXE-style rounded pill tabs
            string[] tabs = new string[]
            {
                ModL10n.T("常用基础", "General"),
                ModL10n.T("复制人", "Duplicants"),
                ModL10n.T("物质与世界", "World & Matter"),
                ModL10n.T("工具与存档", "Tools & Saves"),
                ModL10n.T("实用辅助", "Utility Suite")
            };
            int nextTab = ModUiTheme.DrawPillTabs(_tabIndex, tabs, 32f);
            if (nextTab != _tabIndex)
            {
                _tabIndex = nextTab;
                try { GUIUtility.keyboardControl = 0; } catch { }
            }
            GUILayout.Space(6f);

            GUILayout.BeginVertical(GUILayout.ExpandHeight(true));
            switch (_tabIndex)
            {
                case 0: DrawTabCommon(); break;
                case 1: DrawTabDupes(); break;
                case 2: DrawTabWorldAndGeysers(); break;
                case 3: DrawTabToolsAndSnapshots(); break;
                default: DrawTabWorkshop(); break;
            }
            GUILayout.EndVertical();

            // Bottom persistent compact execution log bar (matching EXE MainForm)
            DrawBottomExecutionLogBar();

            float vw = ModUiTheme.VirtualWidth;
            float vh = ModUiTheme.VirtualHeight;
            if (ModUiTheme.DrawResizeGrip(ref _mainRect, WIN_MAIN, 780f, 520f, Math.Max(820f, vw - 16f), Math.Max(540f, vh - 16f)))
            {
                ModStorage.MainW = _mainRect.width;
                ModStorage.MainH = _mainRect.height;
                _rectsDirty = true;
            }

            if (!string.IsNullOrEmpty(_mainWindowHoverTip) && ModUiTheme.TooltipStyle != null)
            {
                Vector2 mp = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tipW = Math.Min(_mainRect.width - 24f, Math.Max(220f, ModUiTheme.TooltipStyle.CalcSize(new GUIContent(_mainWindowHoverTip)).x + 14f));
                float tipH = 24f;
                float tx = mp.x - tipW + 12f;
                if (tx < 10f) tx = 10f;
                if (tx + tipW > _mainRect.width - 10f) tx = Math.Max(10f, _mainRect.width - tipW - 10f);
                float ty = mp.y + 18f;
                if (ty + tipH > _mainRect.height - 10f) ty = Math.Max(10f, mp.y - tipH - 8f);
                GUI.Label(new Rect(tx, ty, tipW, tipH), _mainWindowHoverTip, ModUiTheme.TooltipStyle);
            }

            GUI.DragWindow(new Rect(0f, 0f, Math.Max(60f, rightX - 4f), hdr.yMax + 2f));
        }

        void DrawBottomExecutionLogBar()
        {
            GUILayout.Space(4f);
            GUILayout.BeginVertical(ModUiTheme.CardStyle);
            GUILayout.BeginHorizontal();
            GUIStyle lh = new GUIStyle(ModUiTheme.BoldLabelStyle);
            lh.wordWrap = false;
            lh.normal.textColor = ModUiTheme.Acc;
            GUILayout.Label(ModL10n.T("执行记录", "Activity Log"), lh, GUILayout.Width(ModL10n.IsEnglish ? 92f : 68f));
            GUIStyle ls = new GUIStyle(ModUiTheme.SubLabelStyle);
            ls.wordWrap = false;
            GUILayout.Label(ModL10n.T("实时反馈操作状态与结果（共 " + _logs.Count + " 条）", "Live status feedback (" + _logs.Count + " entries)"), ls, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(ModStorage.LogBarCollapsed ? ModL10n.T("展开 ▴", "Show ▴") : ModL10n.T("收起 ▾", "Hide ▾"),
                ModUiTheme.ChipOffStyle, GUILayout.Width(66f), GUILayout.Height(20f)))
            {
                ModStorage.LogBarCollapsed = !ModStorage.LogBarCollapsed;
                ModStorage.Save();
            }
            if (GUILayout.Button(ModL10n.T("导出", "Export"), ModUiTheme.ChipOffStyle, GUILayout.Width(48f), GUILayout.Height(20f)))
                ExportActivityLog();
            bool confirming = Time.unscaledTime < _clearLogConfirmUntil;
            if (GUILayout.Button(confirming ? ModL10n.T("确认清空?", "Confirm?") : ModL10n.T("清空记录", "Clear"),
                confirming ? ModUiTheme.DangerButtonStyle : ModUiTheme.ChipOffStyle, GUILayout.Width(74f), GUILayout.Height(20f)))
            {
                if (confirming)
                {
                    _logs.Clear();
                    _clearLogConfirmUntil = 0f;
                }
                else
                {
                    _clearLogConfirmUntil = Time.unscaledTime + 3.0f;
                }
            }
            GUILayout.EndHorizontal();

            if (!ModStorage.LogBarCollapsed)
            {
                GUILayout.Space(3f);
                GUILayout.BeginVertical(ModUiTheme.LogBoxStyle);
                _logScroll = GUILayout.BeginScrollView(_logScroll, GUILayout.Height(76f));
                int start = Math.Max(0, _logs.Count - 80);
                for (int i = start; i < _logs.Count; i++)
                {
                    string line = _logs[i];
                    Color prev = GUI.color;
                    if (line.Contains("[失败]") || line.Contains("[Failed]")) GUI.color = ModUiTheme.Err;
                    else if (line.Contains("[完成]") || line.Contains("[Done]") || line.Contains("[就绪]") || line.Contains("[Ready]")) GUI.color = ModUiTheme.Acc;
                    else if (line.Contains("[保护]") || line.Contains("[Backup]") || line.Contains("[状态]") || line.Contains("[Status]") || line.Contains("[提示]")) GUI.color = ModUiTheme.Warn;
                    GUILayout.Label(line, ModUiTheme.SubLabelStyle);
                    GUI.color = prev;
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
        }

        void ExportActivityLog()
        {
            try
            {
                string outP = Path.Combine(ModStorage.DataRoot, "mod_log.txt");
                File.WriteAllLines(outP, _logs.ToArray(), new System.Text.UTF8Encoding(false));
                Log(ModL10n.T("[完成] 记录已导出：", "[Done] Log exported: ") + outP, true);
            }
            catch (Exception ex) { Log(ModL10n.T("[失败] ", "[Failed] ") + ModL10n.HumanizeErr(ex.Message), true); }
        }

        void OpenFolderSafe(string dirPath)
        {
            if (string.IsNullOrEmpty(dirPath)) return;
            try
            {
                if (!Directory.Exists(dirPath)) Directory.CreateDirectory(dirPath);
                Application.OpenURL("file:///" + dirPath.Replace('\\', '/'));
            }
            catch
            {
                try { System.Diagnostics.Process.Start("explorer.exe", dirPath); }
                catch (Exception ex) { Log(ModL10n.T("[失败] 无法打开目录：", "[Failed] Cannot open folder: ") + ex.Message, true); }
            }
        }

        void PersistWindowRects()
        {
            ModStorage.CapsuleX = _capsuleRect.x;
            ModStorage.CapsuleY = _capsuleRect.y;
            ModStorage.MiniIconX = _miniIconRect.x;
            ModStorage.MiniIconY = _miniIconRect.y;
            ModStorage.MainX = _mainRect.x;
            ModStorage.MainY = _mainRect.y;
            ModStorage.MainW = _mainRect.width;
            ModStorage.MainH = _mainRect.height;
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
            ModStorage.EffSupplyX = _effSupplyRect.x;
            ModStorage.EffSupplyY = _effSupplyRect.y;
            ModStorage.NoManualX = _noManualRect.x;
            ModStorage.NoManualY = _noManualRect.y;
            ModStorage.ImmRerollX = _immRerollRect.x;
            ModStorage.ImmRerollY = _immRerollRect.y;
            ModStorage.DupeProfX = _dupeProfilesRect.x;
            ModStorage.DupeProfY = _dupeProfilesRect.y;
            ModStorage.DupeEditX = _dupeEditRect.x;
            ModStorage.DupeEditY = _dupeEditRect.y;
            ModStorage.DupeSkillX = _dupeSkillRect.x;
            ModStorage.DupeSkillY = _dupeSkillRect.y;
            ModStorage.GeyserEditX = _geyserEditRect.x;
            ModStorage.GeyserEditY = _geyserEditRect.y;
            ModStorage.DiagX = _diagRect.x;
            ModStorage.DiagY = _diagRect.y;
            ModStorage.SeedX = _seedRect.x;
            ModStorage.SeedY = _seedRect.y;
            ModStorage.ElemPickX = _elemPickerRect.x;
            ModStorage.ElemPickY = _elemPickerRect.y;
            ModStorage.SettingsX = _settingsRect.x;
            ModStorage.SettingsY = _settingsRect.y;
            ModStorage.SpeedCfgX = _speedCfgRect.x;
            ModStorage.SpeedCfgY = _speedCfgRect.y;
            ModStorage.CreatureSpawnX = _creatureSpawnRect.x;
            ModStorage.CreatureSpawnY = _creatureSpawnRect.y;
            ModStorage.QuickBarX = _quickBarRect.x;
            ModStorage.QuickBarY = _quickBarRect.y;
            ModStorage.ModMgrX = _modMgrRect.x;
            ModStorage.ModMgrY = _modMgrRect.y;
            ModStorage.DlcMgrX = _dlcMgrRect.x;
            ModStorage.DlcMgrY = _dlcMgrRect.y;
            ModStorage.RocketWinX = _rocketRect.x;
            ModStorage.RocketWinY = _rocketRect.y;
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
            StopSeedSearch();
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

            SpeedControlScreen scs = SpeedControlScreen.Instance;
            bool origPaused = scs != null && scs.IsPaused;
            int origSlot = scs != null ? scs.GetSpeed() : 0;
            float origUltra = scs != null ? scs.ultraSpeed : 3f;
            try
            {
                if (scs != null && scs.IsPaused) ExecOk("HELPERCMD SPEEDCTL unpause", out p, out err);
                chk("SPEEDCTL_12", ExecOk("HELPERCMD SPEEDCTL set:12", out p, out err) && Math.Abs(Time.timeScale - 12f) < 0.05f,
                    "ts=" + Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture) + " p=" + (p ?? err));
                chk("SPEEDCTL_5", ExecOk("HELPERCMD SPEEDCTL set:5", out p, out err) && Math.Abs(Time.timeScale - 5f) < 0.05f,
                    "ts=" + Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture) + " p=" + (p ?? err));
                chk("SPEEDCTL_1", ExecOk("HELPERCMD SPEEDCTL set:1", out p, out err) && Math.Abs(Time.timeScale - 1f) < 0.05f,
                    "ts=" + Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture) + " p=" + (p ?? err));

                bool pauseOk = ExecOk("HELPERCMD SPEEDCTL pause", out p, out err) && Math.Abs(Time.timeScale - 0f) < 0.05f;
                bool unpauseOk = ExecOk("HELPERCMD SPEEDCTL unpause", out p, out err) && Math.Abs(Time.timeScale - 1f) < 0.05f;
                chk("SPEEDCTL_PAUSE", pauseOk && unpauseOk, "pauseOk=" + pauseOk + " unpauseOk=" + unpauseOk + " ts=" + Time.timeScale);

                bool c2 = ExecOk("HELPERCMD SPEEDCTL cycle", out p, out err) && Math.Abs(Time.timeScale - 2f) < 0.05f;
                bool c3 = ExecOk("HELPERCMD SPEEDCTL cycle", out p, out err) && Math.Abs(Time.timeScale - 3f) < 0.05f;
                bool c1 = ExecOk("HELPERCMD SPEEDCTL cycle", out p, out err) && Math.Abs(Time.timeScale - 1f) < 0.05f;
                chk("SPEEDCTL_CYCLE", c2 && c3 && c1, "c2=" + c2 + " c3=" + c3 + " c1=" + c1);

                if (scs != null)
                {
                    scs.ultraSpeed = 10f;
                    scs.SetSpeed(0);
                    ONIPreviewHelper.Entry.ModTickFrame();
                    scs.SetSpeed(2);
                    ONIPreviewHelper.Entry.ModTickFrame();
                    chk("SPEEDCTL_OTHER_MOD_SAFE",
                        Math.Abs(scs.ultraSpeed - 10f) < 0.05f && Math.Abs(Time.timeScale - 10f) < 0.05f,
                        "ultra=" + scs.ultraSpeed + " ts=" + Time.timeScale);
                    scs.ultraSpeed = origUltra;
                }
                else
                {
                    chk("SPEEDCTL_OTHER_MOD_SAFE", false, "scs null");
                }

                bool set12 = ExecOk("HELPERCMD SPEEDCTL set:12", out p, out err);
                Time.timeScale = 3f;
                ONIPreviewHelper.Entry.ModTickFrame();
                chk("SPEEDCTL_ANTISNAP", set12 && Math.Abs(Time.timeScale - 12f) < 0.05f,
                    "set12=" + set12 + " ts=" + Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture));
            }
            finally
            {
                ExecOk("HELPERCMD SPEEDCTL set:1", out p, out err);
                if (scs != null)
                {
                    scs.ultraSpeed = origUltra;
                    scs.SetSpeed(origSlot);
                    if (origPaused && !scs.IsPaused) scs.Pause(false, false);
                    else if (!origPaused && scs.IsPaused) scs.Unpause(false);
                }
            }
            chk("CLEANUP", ExecOk("CLEANUP 1 1 1 1", out p, out err), err ?? "");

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
                _capsuleRect.height >= 30f && _capsuleRect.width >= 260f,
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
            chk("HOTKEY_BIND_LETTER", IsBindableHotkey(KeyCode.A) && IsBindableHotkey(KeyCode.F5) && IsBindableHotkey(KeyCode.BackQuote), "bindable set incomplete");
            chk("HOTKEY_BLOCK_RESERVED", !IsBindableHotkey(KeyCode.Space) && !IsBindableHotkey(KeyCode.Tab) && !IsBindableHotkey(KeyCode.Escape) && !IsBindableHotkey(KeyCode.LeftAlt), "reserved keys leaked");
            chk("HOTKEY_TILDE_ALIAS", SameHotkey(KeyCode.BackQuote, KeyCode.Tilde) && NormalizeHotkey(KeyCode.Tilde) == KeyCode.BackQuote, "tilde alias failed");
            chk("HOTKEY_FORMAT_NONE", !string.IsNullOrEmpty(ModStorage.FormatHotkey(KeyCode.None)), "unbound label missing");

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
