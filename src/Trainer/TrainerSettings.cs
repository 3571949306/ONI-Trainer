using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ONITrainer
{
    public static class TrainerSettings
    {
        public static readonly int[] DefaultHotkeys = new int[] { 0x74, 0x75, 0x76, 0x77, 0x78, 0x79 };

        static readonly object _lock = new object();
        static bool _loaded;
        static bool _advancedMode;
        static bool _enableHotkeys = true;
        static int _hotkeyTechAll = 0x74;   // F5
        static int _hotkeySkillAdd = 0x75;  // F6
        static int _hotkeySkillAll = 0x76;  // F7
        static int _hotkeySpawn = 0x77;     // F8
        static int _hotkeyTechPath = 0x78;  // F9
        static int _hotkeyDupeSkill = 0x79; // F10
        static bool _showInGameToast = true;
        static bool _autoBackupSave = true;
        static bool _overlayEnabled = true;
        static int _overlayIdleOpacity = 35;
        static int _overlayHoverOpacity = 82;
        static bool _overlayAutoFade = true;
        static bool _overlayAutoCollapse;
        static bool _overlayHideOutsideGame;
        static int _overlayPosX = -1;
        static int _overlayPosY = -1;
        static bool _autoCheckUpdate;
        static bool _firstRunDone;
        static string _language = "zh";
        static string _lastSeedCoord = "";
        static int _parallelWorkers = -1; // -1 = auto, 0 = in-game single-thread, 1..12 = worker count
        static string _seedDbRepo = "3571949306/ONI-Seed-DB";
        static string _seedDbBranch = "main";
        static string _seedDbMirror = "";
        static bool _seedDbAutoPull = true;
        static string _seedDbGitHubToken = "";
        static bool _dupeStressCapEnabled;
        static int _dupeStressCapValue;
        static bool _dupeMoraleEnabled;
        static int _dupeMoraleValue = 30;
        static bool _dupeMoraleExpEnabled;
        static int _dupeMoraleExpValue;
        public const int SurvivalVitalsAllMask = 31;
        public const int SurvivalRescueAllMask = 32 | 64 | 128 | 2048;
        public const int SurvivalAllMask = SurvivalVitalsAllMask | SurvivalRescueAllMask;

        static int _dupeWorkSpeedBonus;
        static int _dupeSurvivalMask;
        static bool _printPodLockEnabled;
        static bool _speedMapEnabled;
        static float _speedMapPause = 0f;
        static float _speedMap1 = 1f;
        static float _speedMap2 = 2f;
        static float _speedMap3 = 3f;
        static bool _elemBrowserGuideDismissed;

        public const int MaxQuickSlots = 8;
        public sealed class QuickSlotEntry
        {
            public string Kind = "elem";
            public string Key = "";
            public string Label = "";
            public float MassOrCount = 1f;
            public float TempC = 20f;
        }
        static readonly System.Collections.Generic.List<QuickSlotEntry> _quickSlots = new System.Collections.Generic.List<QuickSlotEntry>();

        public static bool AdvancedMode { get { EnsureLoaded(); return _advancedMode; } }
        public static bool EnableHotkeys { get { EnsureLoaded(); return _enableHotkeys; } }
        public static int HotkeyTechAll { get { EnsureLoaded(); return _hotkeyTechAll; } }
        public static int HotkeySkillAdd { get { EnsureLoaded(); return _hotkeySkillAdd; } }
        public static int HotkeySkillAll { get { EnsureLoaded(); return _hotkeySkillAll; } }
        public static int HotkeySpawn { get { EnsureLoaded(); return _hotkeySpawn; } }
        public static int HotkeyTechPath { get { EnsureLoaded(); return _hotkeyTechPath; } }
        public static int HotkeyDupeSkill { get { EnsureLoaded(); return _hotkeyDupeSkill; } }
        public static bool ShowInGameToast { get { EnsureLoaded(); return _showInGameToast; } }
        public static bool AutoBackupSave { get { EnsureLoaded(); return _autoBackupSave; } }
        public static bool OverlayEnabled { get { EnsureLoaded(); return _overlayEnabled; } }
        public static int OverlayIdleOpacity { get { EnsureLoaded(); return _overlayIdleOpacity; } }
        public static int OverlayHoverOpacity { get { EnsureLoaded(); return _overlayHoverOpacity; } }
        public static bool OverlayAutoFade { get { EnsureLoaded(); return _overlayAutoFade; } }
        public static bool OverlayAutoCollapse { get { EnsureLoaded(); return _overlayAutoCollapse; } }
        public static bool OverlayHideOutsideGame { get { EnsureLoaded(); return _overlayHideOutsideGame; } }
        public static int OverlayPosX { get { EnsureLoaded(); return _overlayPosX; } }
        public static int OverlayPosY { get { EnsureLoaded(); return _overlayPosY; } }
        public static bool AutoCheckUpdate { get { EnsureLoaded(); return _autoCheckUpdate; } }
        public static bool FirstRunDone { get { EnsureLoaded(); return _firstRunDone; } }
        public static string Language { get { EnsureLoaded(); return _language; } }
        public static bool IsEnglish { get { EnsureLoaded(); return string.Equals(_language, "en", StringComparison.OrdinalIgnoreCase); } }
        public static string LastSeedCoord { get { EnsureLoaded(); return _lastSeedCoord; } }
        public static int ParallelWorkers { get { EnsureLoaded(); return _parallelWorkers; } }
        public static string SeedDbRepo { get { EnsureLoaded(); return _seedDbRepo; } }
        public static string SeedDbBranch { get { EnsureLoaded(); return _seedDbBranch; } }
        public static string SeedDbMirror { get { EnsureLoaded(); return _seedDbMirror; } }
        public static bool SeedDbAutoPull { get { EnsureLoaded(); return _seedDbAutoPull; } }
        public static string SeedDbGitHubToken { get { EnsureLoaded(); return _seedDbGitHubToken; } }
        public static bool DupeStressCapEnabled { get { EnsureLoaded(); return _dupeStressCapEnabled; } }
        public static int DupeStressCapValue { get { EnsureLoaded(); return _dupeStressCapValue; } }
        public static bool DupeMoraleEnabled { get { EnsureLoaded(); return _dupeMoraleEnabled; } }
        public static int DupeMoraleValue { get { EnsureLoaded(); return _dupeMoraleValue; } }
        public static bool DupeMoraleExpEnabled { get { EnsureLoaded(); return _dupeMoraleExpEnabled; } }
        public static int DupeMoraleExpValue { get { EnsureLoaded(); return _dupeMoraleExpValue; } }
        public static int DupeWorkSpeedBonus { get { EnsureLoaded(); return _dupeWorkSpeedBonus; } }
        public static int DupeSurvivalMask { get { EnsureLoaded(); return _dupeSurvivalMask; } }
        public static bool PrintPodLockEnabled { get { EnsureLoaded(); return _printPodLockEnabled; } }
        public static bool SpeedMapEnabled { get { EnsureLoaded(); return _speedMapEnabled; } }
        public static float SpeedMapPause { get { EnsureLoaded(); return _speedMapPause; } }
        public static float SpeedMap1 { get { EnsureLoaded(); return _speedMap1; } }
        public static float SpeedMap2 { get { EnsureLoaded(); return _speedMap2; } }
        public static float SpeedMap3 { get { EnsureLoaded(); return _speedMap3; } }
        public static bool ElemBrowserGuideDismissed { get { EnsureLoaded(); return _elemBrowserGuideDismissed; } }

        public static System.Collections.Generic.List<QuickSlotEntry> GetQuickSlotsCopy()
        {
            lock (_lock)
            {
                EnsureLoaded();
                if (_quickSlots.Count == 0) ResetQuickSlotsLocked();
                System.Collections.Generic.List<QuickSlotEntry> copy = new System.Collections.Generic.List<QuickSlotEntry>();
                int lim = Math.Min(_quickSlots.Count, MaxQuickSlots);
                for (int i = 0; i < lim; i++)
                {
                    QuickSlotEntry q = _quickSlots[i];
                    copy.Add(new QuickSlotEntry { Kind = q.Kind, Key = q.Key, Label = q.Label, MassOrCount = q.MassOrCount, TempC = q.TempC });
                }
                return copy;
            }
        }

        public static void SetElemBrowserGuideDismissed(bool dismissed)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _elemBrowserGuideDismissed = dismissed;
                SaveInternal();
            }
        }

        public static void SetQuickSlots(System.Collections.Generic.List<QuickSlotEntry> slots)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _quickSlots.Clear();
                if (slots != null)
                {
                    int lim = Math.Min(slots.Count, MaxQuickSlots);
                    for (int i = 0; i < lim; i++)
                    {
                        QuickSlotEntry q = slots[i];
                        if (q == null || string.IsNullOrEmpty(q.Key)) continue;
                        _quickSlots.Add(new QuickSlotEntry { Kind = q.Kind == "spawn" ? "spawn" : "elem", Key = q.Key, Label = q.Label, MassOrCount = q.MassOrCount > 0f ? q.MassOrCount : 1f, TempC = q.TempC });
                    }
                }
                SaveInternal();
            }
            RaiseEvent(SettingsChanged);
        }

        public static void ResetDefaultQuickSlots()
        {
            lock (_lock)
            {
                EnsureLoaded();
                ResetQuickSlotsLocked();
                SaveInternal();
            }
            RaiseEvent(SettingsChanged);
        }

        static void ResetQuickSlotsLocked()
        {
            _quickSlots.Clear();
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "Oxygen", Label = "氧气", MassOrCount = 2f, TempC = 20f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "Water", Label = "水", MassOrCount = 1000f, TempC = 20f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "CrudeOil", Label = "石油", MassOrCount = 800f, TempC = 20f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "SuperCoolant", Label = "超冷剂", MassOrCount = 500f, TempC = -150f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "LiquidHydrogen", Label = "液氢", MassOrCount = 100f, TempC = -255f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "Dirt", Label = "泥土", MassOrCount = 1000f, TempC = 20f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "Katairite", Label = "深渊晶石", MassOrCount = 500f, TempC = 20f });
            _quickSlots.Add(new QuickSlotEntry { Kind = "elem", Key = "Granite", Label = "花岗岩", MassOrCount = 1000f, TempC = 20f });
        }

        public static int EffectiveWorkerCount
        {
            get
            {
                int w = ParallelWorkers;
                if (w == 0) return 0;
                if (w > 0) return Math.Max(1, Math.Min(12, w));
                return Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
            }
        }

        public static event Action AdvancedModeChanged;
        public static event Action SettingsChanged;
        public static event Action LanguageChanged;

        public static string AppDataDir
        {
            get
            {
                string ov = Environment.GetEnvironmentVariable("ONI_TRAINER_CONFIG_DIR");
                if (!string.IsNullOrEmpty(ov))
                    return Path.Combine(ov.Trim(), "ONITrainer");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ONITrainer");
            }
        }

        public static string SettingsPath
        {
            get
            {
                return Path.Combine(AppDataDir, "settings.ini");
            }
        }

        public static int[] GetHotkeys()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return new int[]
                {
                    _hotkeyTechAll, _hotkeySkillAdd, _hotkeySkillAll,
                    _hotkeySpawn, _hotkeyTechPath, _hotkeyDupeSkill
                };
            }
        }

        public static void Load()
        {
            lock (_lock)
            {
                _loaded = true;
                ResetDefaultsLocked();
                try
                {
                    string path = SettingsPath;
                    string loadPath = path;
                    if (!File.Exists(loadPath) || new FileInfo(loadPath).Length == 0)
                    {
                        if (File.Exists(path + ".bak") && new FileInfo(path + ".bak").Length > 0) loadPath = path + ".bak";
                        else if (File.Exists(path + ".tmp") && new FileInfo(path + ".tmp").Length > 0) loadPath = path + ".tmp";
                    }
                    if (!File.Exists(loadPath)) return;
                    string[] lines = File.ReadAllLines(loadPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string raw = lines[i];
                        if (string.IsNullOrEmpty(raw)) continue;
                        string s = raw.Trim();
                        if (s.Length == 0 || s[0] == '#' || s[0] == ';') continue;
                        int eq = s.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = s.Substring(0, eq).Trim();
                        string v = s.Substring(eq + 1).Trim();
                        int iv;
                        if (string.Equals(k, "AdvancedMode", StringComparison.OrdinalIgnoreCase))
                            _advancedMode = ParseBool(v, false);
                        else if (string.Equals(k, "EnableHotkeys", StringComparison.OrdinalIgnoreCase))
                            _enableHotkeys = ParseBool(v, true);
                        else if (string.Equals(k, "HotkeyTechAll", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeyTechAll = ClampVk(iv);
                        else if (string.Equals(k, "HotkeySkillAdd", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeySkillAdd = ClampVk(iv);
                        else if (string.Equals(k, "HotkeySkillAll", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeySkillAll = ClampVk(iv);
                        else if (string.Equals(k, "HotkeySpawn", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeySpawn = ClampVk(iv);
                        else if (string.Equals(k, "HotkeyTechPath", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeyTechPath = ClampVk(iv);
                        else if (string.Equals(k, "HotkeyDupeSkill", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _hotkeyDupeSkill = ClampVk(iv);
                        else if (string.Equals(k, "ShowInGameToast", StringComparison.OrdinalIgnoreCase))
                            _showInGameToast = ParseBool(v, true);
                        else if (string.Equals(k, "AutoBackupSave", StringComparison.OrdinalIgnoreCase))
                            _autoBackupSave = ParseBool(v, true);
                        else if (string.Equals(k, "OverlayEnabled", StringComparison.OrdinalIgnoreCase))
                            _overlayEnabled = ParseBool(v, true);
                        else if (string.Equals(k, "OverlayIdleOpacity", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _overlayIdleOpacity = ClampInt(iv, 15, 90);
                        else if (string.Equals(k, "OverlayHoverOpacity", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _overlayHoverOpacity = ClampInt(iv, 45, 98);
                        else if (string.Equals(k, "OverlayAutoFade", StringComparison.OrdinalIgnoreCase))
                            _overlayAutoFade = ParseBool(v, true);
                        else if (string.Equals(k, "OverlayAutoCollapse", StringComparison.OrdinalIgnoreCase))
                            _overlayAutoCollapse = ParseBool(v, false);
                        else if (string.Equals(k, "OverlayHideOutsideGame", StringComparison.OrdinalIgnoreCase))
                            _overlayHideOutsideGame = ParseBool(v, false);
                        else if (string.Equals(k, "OverlayPosX", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _overlayPosX = iv;
                        else if (string.Equals(k, "OverlayPosY", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _overlayPosY = iv;
                        else if (string.Equals(k, "AutoCheckUpdate", StringComparison.OrdinalIgnoreCase))
                            _autoCheckUpdate = ParseBool(v, false);
                        else if (string.Equals(k, "FirstRunDone", StringComparison.OrdinalIgnoreCase))
                            _firstRunDone = ParseBool(v, false);
                        else if (string.Equals(k, "Language", StringComparison.OrdinalIgnoreCase))
                            _language = string.Equals(v, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
                        else if (string.Equals(k, "LastSeedCoord", StringComparison.OrdinalIgnoreCase))
                            _lastSeedCoord = v ?? "";
                        else if (string.Equals(k, "ParallelWorkers", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _parallelWorkers = Math.Max(-1, Math.Min(12, iv));
                        else if (string.Equals(k, "SeedDbRepo", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(v))
                            _seedDbRepo = v.Trim();
                        else if (string.Equals(k, "SeedDbBranch", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(v))
                            _seedDbBranch = v.Trim();
                        else if (string.Equals(k, "SeedDbMirror", StringComparison.OrdinalIgnoreCase))
                            _seedDbMirror = (v ?? "").Trim();
                        else if (string.Equals(k, "SeedDbAutoPull", StringComparison.OrdinalIgnoreCase))
                            _seedDbAutoPull = ParseBool(v, true);
                        else if (string.Equals(k, "SeedDbGitHubToken", StringComparison.OrdinalIgnoreCase))
                            _seedDbGitHubToken = (v ?? "").Trim();
                        else if (string.Equals(k, "DupeStressCapEnabled", StringComparison.OrdinalIgnoreCase))
                            _dupeStressCapEnabled = ParseBool(v, false);
                        else if (string.Equals(k, "DupeStressCapValue", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _dupeStressCapValue = ClampInt(iv, 0, 100);
                        else if (string.Equals(k, "DupeMoraleEnabled", StringComparison.OrdinalIgnoreCase))
                            _dupeMoraleEnabled = ParseBool(v, false);
                        else if (string.Equals(k, "DupeMoraleValue", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _dupeMoraleValue = ClampInt(iv, 0, 90);
                        else if (string.Equals(k, "DupeMoraleExpEnabled", StringComparison.OrdinalIgnoreCase))
                            _dupeMoraleExpEnabled = ParseBool(v, false);
                        else if (string.Equals(k, "DupeMoraleExpValue", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _dupeMoraleExpValue = ClampInt(iv, 0, 100);
                        else if (string.Equals(k, "DupeWorkSpeedBonus", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _dupeWorkSpeedBonus = ClampInt(iv, 0, 500);
                        else if (string.Equals(k, "DupeSurvivalMask", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out iv))
                            _dupeSurvivalMask = iv & SurvivalAllMask;
                        else if (string.Equals(k, "PrintPodLockEnabled", StringComparison.OrdinalIgnoreCase))
                            _printPodLockEnabled = ParseBool(v, false);
                        else if (string.Equals(k, "SpeedMapEnabled", StringComparison.OrdinalIgnoreCase))
                            _speedMapEnabled = ParseBool(v, false);
                        else if (string.Equals(k, "SpeedMapPause", StringComparison.OrdinalIgnoreCase))
                        {
                            float fv;
                            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv))
                                _speedMapPause = ClampSlotSpeed(fv);
                        }
                        else if (string.Equals(k, "SpeedMap1", StringComparison.OrdinalIgnoreCase))
                        {
                            float fv;
                            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv))
                                _speedMap1 = ClampSlotSpeed(fv);
                        }
                        else if (string.Equals(k, "SpeedMap2", StringComparison.OrdinalIgnoreCase))
                        {
                            float fv;
                            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv))
                                _speedMap2 = ClampSlotSpeed(fv);
                        }
                        else if (string.Equals(k, "SpeedMap3", StringComparison.OrdinalIgnoreCase))
                        {
                            float fv;
                            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv))
                                _speedMap3 = ClampSlotSpeed(fv);
                        }
                        else if (string.Equals(k, "ElemBrowserGuideDismissed", StringComparison.OrdinalIgnoreCase))
                            _elemBrowserGuideDismissed = ParseBool(v, false);
                        else if (string.Equals(k, "QuickSlotsB64", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                string qraw = Encoding.UTF8.GetString(Convert.FromBase64String((v ?? "").Trim()));
                                System.Collections.Generic.List<QuickSlotEntry> parsed = new System.Collections.Generic.List<QuickSlotEntry>();
                                foreach (string ln in qraw.Replace("\r\n", "\n").Split('\n'))
                                {
                                    if (parsed.Count >= MaxQuickSlots || string.IsNullOrEmpty(ln)) continue;
                                    string[] f = ln.Split('\t');
                                    if (f.Length < 5) continue;
                                    float mc = 1f, tc = 20f;
                                    float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out mc);
                                    float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out tc);
                                    parsed.Add(new QuickSlotEntry { Kind = f[0] == "spawn" ? "spawn" : "elem", Key = f[1], Label = f[2], MassOrCount = mc > 0f ? mc : 1f, TempC = tc });
                                }
                                if (parsed.Count > 0) { _quickSlots.Clear(); _quickSlots.AddRange(parsed); }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        static void ResetDefaultsLocked()
        {
            _advancedMode = false;
            _enableHotkeys = true;
            _hotkeyTechAll = DefaultHotkeys[0];
            _hotkeySkillAdd = DefaultHotkeys[1];
            _hotkeySkillAll = DefaultHotkeys[2];
            _hotkeySpawn = DefaultHotkeys[3];
            _hotkeyTechPath = DefaultHotkeys[4];
            _hotkeyDupeSkill = DefaultHotkeys[5];
            _showInGameToast = true;
            _autoBackupSave = true;
            _overlayEnabled = true;
            _overlayIdleOpacity = 35;
            _overlayHoverOpacity = 82;
            _overlayAutoFade = true;
            _overlayAutoCollapse = false;
            _overlayHideOutsideGame = false;
            _overlayPosX = -1;
            _overlayPosY = -1;
            _autoCheckUpdate = false;
            _firstRunDone = false;
            _language = "zh";
            _lastSeedCoord = "";
            _parallelWorkers = -1;
            _seedDbRepo = "3571949306/ONI-Seed-DB";
            _seedDbBranch = "main";
            _seedDbMirror = "";
            _seedDbAutoPull = true;
            _seedDbGitHubToken = "";
            _dupeStressCapEnabled = false;
            _dupeStressCapValue = 0;
            _dupeMoraleEnabled = false;
            _dupeMoraleValue = 30;
            _dupeMoraleExpEnabled = false;
            _dupeMoraleExpValue = 0;
            _dupeWorkSpeedBonus = 0;
            _dupeSurvivalMask = 0;
            _printPodLockEnabled = false;
            _speedMapEnabled = false;
            _speedMapPause = 0f;
            _speedMap1 = 1f;
            _speedMap2 = 2f;
            _speedMap3 = 3f;
            _elemBrowserGuideDismissed = false;
            ResetQuickSlotsLocked();
        }

        static bool ParseBool(string v, bool defVal)
        {
            if (string.Equals(v, "1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v, "true", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(v, "0", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v, "false", StringComparison.OrdinalIgnoreCase))
                return false;
            return defVal;
        }

        static int ClampVk(int vk)
        {
            if (vk <= 0 || vk > 254) return 0;
            return vk;
        }

        static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        public static void SetLastSeedCoord(string coord)
        {
            string clean = (coord ?? "").Trim();
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = !string.Equals(_lastSeedCoord, clean, StringComparison.Ordinal);
                if (changed)
                {
                    _lastSeedCoord = clean;
                    SaveInternal();
                }
            }
            if (changed) RaiseEvent(SettingsChanged);
        }

        public static void SetParallelWorkers(int workers)
        {
            int clamped = Math.Max(-1, Math.Min(12, workers));
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = (_parallelWorkers != clamped);
                if (changed)
                {
                    _parallelWorkers = clamped;
                    SaveInternal();
                }
            }
            if (changed) RaiseEvent(SettingsChanged);
        }

        public static void SetSeedDbConfig(string repo, string branch, string mirror, bool autoPull, string token)
        {
            string cRepo = string.IsNullOrEmpty(repo) ? "3571949306/ONI-Seed-DB" : repo.Trim();
            string cBranch = string.IsNullOrEmpty(branch) ? "main" : branch.Trim();
            string cMirror = (mirror ?? "").Trim();
            string cToken = (token ?? "").Trim();
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = !string.Equals(_seedDbRepo, cRepo, StringComparison.Ordinal) ||
                          !string.Equals(_seedDbBranch, cBranch, StringComparison.Ordinal) ||
                          !string.Equals(_seedDbMirror, cMirror, StringComparison.Ordinal) ||
                          _seedDbAutoPull != autoPull ||
                          !string.Equals(_seedDbGitHubToken, cToken, StringComparison.Ordinal);
                if (changed)
                {
                    _seedDbRepo = cRepo;
                    _seedDbBranch = cBranch;
                    _seedDbMirror = cMirror;
                    _seedDbAutoPull = autoPull;
                    _seedDbGitHubToken = cToken;
                    SaveInternal();
                }
            }
            if (changed) RaiseEvent(SettingsChanged);
        }

        public static void SetAdvancedMode(bool enabled)
        {
            bool advChanged;
            lock (_lock)
            {
                EnsureLoaded();
                advChanged = (_advancedMode != enabled);
                _advancedMode = enabled;
                SaveInternal();
            }
            if (advChanged) RaiseEvent(AdvancedModeChanged);
            if (advChanged) RaiseEvent(SettingsChanged);
        }

        public static void SaveAll(bool advancedMode, bool enableHotkeys, int[] hotkeys6, bool showInGameToast, bool autoBackupSave)
        {
            bool currentAutoCheck;
            lock (_lock)
            {
                EnsureLoaded();
                currentAutoCheck = _autoCheckUpdate;
            }
            SaveAll(advancedMode, enableHotkeys, hotkeys6, showInGameToast, autoBackupSave, currentAutoCheck);
        }

        public static void SaveAll(bool advancedMode, bool enableHotkeys, int[] hotkeys6, bool showInGameToast, bool autoBackupSave, bool autoCheckUpdate)
        {
            bool currentOverlay;
            lock (_lock)
            {
                EnsureLoaded();
                currentOverlay = _overlayEnabled;
            }
            SaveAll(advancedMode, enableHotkeys, hotkeys6, showInGameToast, autoBackupSave, autoCheckUpdate, currentOverlay);
        }

        public static void SaveAll(bool advancedMode, bool enableHotkeys, int[] hotkeys6, bool showInGameToast, bool autoBackupSave, bool autoCheckUpdate, bool overlayEnabled)
        {
            bool advChanged;
            lock (_lock)
            {
                EnsureLoaded();
                advChanged = (_advancedMode != advancedMode);
                _advancedMode = advancedMode;
                _enableHotkeys = enableHotkeys;
                if (hotkeys6 != null && hotkeys6.Length >= 6)
                {
                    _hotkeyTechAll = ClampVk(hotkeys6[0]);
                    _hotkeySkillAdd = ClampVk(hotkeys6[1]);
                    _hotkeySkillAll = ClampVk(hotkeys6[2]);
                    _hotkeySpawn = ClampVk(hotkeys6[3]);
                    _hotkeyTechPath = ClampVk(hotkeys6[4]);
                    _hotkeyDupeSkill = ClampVk(hotkeys6[5]);
                }
                _showInGameToast = showInGameToast;
                _autoBackupSave = autoBackupSave;
                _autoCheckUpdate = autoCheckUpdate;
                _overlayEnabled = overlayEnabled;
                SaveInternal();
            }
            if (advChanged) RaiseEvent(AdvancedModeChanged);
            RaiseEvent(SettingsChanged);
        }

        public static void SetFirstRunDone(bool done)
        {
            lock (_lock)
            {
                EnsureLoaded();
                if (_firstRunDone == done) return;
                _firstRunDone = done;
                SaveInternal();
            }
        }

        public static void SetLanguage(string lang)
        {
            string norm = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = !string.Equals(_language, norm, StringComparison.OrdinalIgnoreCase);
                _language = norm;
                if (changed) SaveInternal();
            }
            if (changed)
            {
                RaiseEvent(LanguageChanged);
                RaiseEvent(SettingsChanged);
            }
        }

        public static void SetOverlayEnabled(bool enabled)
        {
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = (_overlayEnabled != enabled);
                _overlayEnabled = enabled;
                if (changed) SaveInternal();
            }
            if (changed) RaiseEvent(SettingsChanged);
        }

        public static void SetOverlayAppearance(int idlePct, int hoverPct, bool autoFade, bool autoCollapse, bool hideOutsideGame)
        {
            int cIdle = ClampInt(idlePct, 15, 90);
            int cHover = ClampInt(Math.Max(hoverPct, cIdle), 45, 98);
            bool changed;
            lock (_lock)
            {
                EnsureLoaded();
                changed = _overlayIdleOpacity != cIdle ||
                          _overlayHoverOpacity != cHover ||
                          _overlayAutoFade != autoFade ||
                          _overlayAutoCollapse != autoCollapse ||
                          _overlayHideOutsideGame != hideOutsideGame;
                if (changed)
                {
                    _overlayIdleOpacity = cIdle;
                    _overlayHoverOpacity = cHover;
                    _overlayAutoFade = autoFade;
                    _overlayAutoCollapse = autoCollapse;
                    _overlayHideOutsideGame = hideOutsideGame;
                    SaveInternal();
                }
            }
            if (changed) RaiseEvent(SettingsChanged);
        }

        public static void SetOverlayPosition(int x, int y)
        {
            lock (_lock)
            {
                EnsureLoaded();
                if (_overlayPosX == x && _overlayPosY == y) return;
                _overlayPosX = x;
                _overlayPosY = y;
                SaveInternal();
            }
        }

        public static void SetDupeStressCap(bool enabled, int value)
        {
            int cv = ClampInt(value, 0, 100);
            lock (_lock)
            {
                EnsureLoaded();
                if (_dupeStressCapEnabled == enabled && _dupeStressCapValue == cv) return;
                _dupeStressCapEnabled = enabled;
                _dupeStressCapValue = cv;
                SaveInternal();
            }
        }

        public static void SetDupeMorale(bool enabled, int value)
        {
            int cv = ClampInt(value, 0, 90);
            lock (_lock)
            {
                EnsureLoaded();
                if (_dupeMoraleEnabled == enabled && _dupeMoraleValue == cv) return;
                _dupeMoraleEnabled = enabled;
                _dupeMoraleValue = cv;
                SaveInternal();
            }
        }

        public static void SetDupeMoraleExp(bool enabled, int value)
        {
            int cv = ClampInt(value, 0, 100);
            lock (_lock)
            {
                EnsureLoaded();
                if (_dupeMoraleExpEnabled == enabled && _dupeMoraleExpValue == cv) return;
                _dupeMoraleExpEnabled = enabled;
                _dupeMoraleExpValue = cv;
                SaveInternal();
            }
        }

        public static void SetDupeWorkSpeed(int bonus)
        {
            int cb = ClampInt(bonus, 0, 500);
            lock (_lock)
            {
                EnsureLoaded();
                if (_dupeWorkSpeedBonus == cb) return;
                _dupeWorkSpeedBonus = cb;
                SaveInternal();
            }
        }

        public static void SetDupeSurvivalMask(int mask)
        {
            int cm = mask & SurvivalAllMask;
            lock (_lock)
            {
                EnsureLoaded();
                if (_dupeSurvivalMask == cm) return;
                _dupeSurvivalMask = cm;
                SaveInternal();
            }
        }

        public static void SetPrintPodLock(bool enabled)
        {
            lock (_lock)
            {
                EnsureLoaded();
                if (_printPodLockEnabled == enabled) return;
                _printPodLockEnabled = enabled;
                SaveInternal();
            }
        }

        public static void SetSpeedMapping(bool enabled, float pauseSpd, float s1, float s2, float s3)
        {
            pauseSpd = ClampSlotSpeed(pauseSpd);
            s1 = ClampSlotSpeed(s1);
            s2 = ClampSlotSpeed(s2);
            s3 = ClampSlotSpeed(s3);
            lock (_lock)
            {
                EnsureLoaded();
                if (_speedMapEnabled == enabled &&
                    Math.Abs(_speedMapPause - pauseSpd) < 0.01f &&
                    Math.Abs(_speedMap1 - s1) < 0.01f &&
                    Math.Abs(_speedMap2 - s2) < 0.01f &&
                    Math.Abs(_speedMap3 - s3) < 0.01f)
                    return;
                _speedMapEnabled = enabled;
                _speedMapPause = pauseSpd;
                _speedMap1 = s1;
                _speedMap2 = s2;
                _speedMap3 = s3;
                SaveInternal();
            }
        }

        static float ClampSlotSpeed(float v)
        {
            if (v <= 0.05f) return 0f;
            if (v < 1f) return 1f;
            if (v > 12f) return 12f;
            return (float)Math.Round(v);
        }

        static void RaiseEvent(Action cb)
        {
            if (cb != null)
            {
                try { cb(); }
                catch { }
            }
        }

        static void SaveInternal()
        {
            try
            {
                string path = SettingsPath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# ONI-Trainer configuration");
                sb.AppendLine("AdvancedMode=" + (_advancedMode ? "1" : "0"));
                sb.AppendLine("EnableHotkeys=" + (_enableHotkeys ? "1" : "0"));
                sb.AppendLine("HotkeyTechAll=" + _hotkeyTechAll);
                sb.AppendLine("HotkeySkillAdd=" + _hotkeySkillAdd);
                sb.AppendLine("HotkeySkillAll=" + _hotkeySkillAll);
                sb.AppendLine("HotkeySpawn=" + _hotkeySpawn);
                sb.AppendLine("HotkeyTechPath=" + _hotkeyTechPath);
                sb.AppendLine("HotkeyDupeSkill=" + _hotkeyDupeSkill);
                sb.AppendLine("ShowInGameToast=" + (_showInGameToast ? "1" : "0"));
                sb.AppendLine("AutoBackupSave=" + (_autoBackupSave ? "1" : "0"));
                sb.AppendLine("OverlayEnabled=" + (_overlayEnabled ? "1" : "0"));
                sb.AppendLine("OverlayIdleOpacity=" + _overlayIdleOpacity);
                sb.AppendLine("OverlayHoverOpacity=" + _overlayHoverOpacity);
                sb.AppendLine("OverlayAutoFade=" + (_overlayAutoFade ? "1" : "0"));
                sb.AppendLine("OverlayAutoCollapse=" + (_overlayAutoCollapse ? "1" : "0"));
                sb.AppendLine("OverlayHideOutsideGame=" + (_overlayHideOutsideGame ? "1" : "0"));
                sb.AppendLine("OverlayPosX=" + _overlayPosX);
                sb.AppendLine("OverlayPosY=" + _overlayPosY);
                sb.AppendLine("AutoCheckUpdate=" + (_autoCheckUpdate ? "1" : "0"));
                sb.AppendLine("FirstRunDone=" + (_firstRunDone ? "1" : "0"));
                sb.AppendLine("Language=" + (_language ?? "zh"));
                sb.AppendLine("LastSeedCoord=" + (_lastSeedCoord ?? ""));
                sb.AppendLine("ParallelWorkers=" + _parallelWorkers);
                sb.AppendLine("SeedDbRepo=" + (_seedDbRepo ?? "3571949306/ONI-Seed-DB"));
                sb.AppendLine("SeedDbBranch=" + (_seedDbBranch ?? "main"));
                sb.AppendLine("SeedDbMirror=" + (_seedDbMirror ?? ""));
                sb.AppendLine("SeedDbAutoPull=" + (_seedDbAutoPull ? "1" : "0"));
                sb.AppendLine("SeedDbGitHubToken=" + (_seedDbGitHubToken ?? ""));
                sb.AppendLine("DupeStressCapEnabled=" + (_dupeStressCapEnabled ? "1" : "0"));
                sb.AppendLine("DupeStressCapValue=" + _dupeStressCapValue);
                sb.AppendLine("DupeMoraleEnabled=" + (_dupeMoraleEnabled ? "1" : "0"));
                sb.AppendLine("DupeMoraleValue=" + _dupeMoraleValue);
                sb.AppendLine("DupeMoraleExpEnabled=" + (_dupeMoraleExpEnabled ? "1" : "0"));
                sb.AppendLine("DupeMoraleExpValue=" + _dupeMoraleExpValue);
                sb.AppendLine("DupeWorkSpeedBonus=" + _dupeWorkSpeedBonus);
                sb.AppendLine("DupeSurvivalMask=" + _dupeSurvivalMask);
                sb.AppendLine("PrintPodLockEnabled=" + (_printPodLockEnabled ? "1" : "0"));
                sb.AppendLine("SpeedMapEnabled=" + (_speedMapEnabled ? "1" : "0"));
                sb.AppendLine("SpeedMapPause=" + _speedMapPause.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap1=" + _speedMap1.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap2=" + _speedMap2.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("SpeedMap3=" + _speedMap3.ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine("ElemBrowserGuideDismissed=" + (_elemBrowserGuideDismissed ? "1" : "0"));
                StringBuilder qsb = new StringBuilder();
                for (int qi = 0; qi < Math.Min(_quickSlots.Count, MaxQuickSlots); qi++)
                {
                    QuickSlotEntry q = _quickSlots[qi];
                    if (q == null || string.IsNullOrEmpty(q.Key)) continue;
                    if (qsb.Length > 0) qsb.Append('\n');
                    qsb.Append(q.Kind == "spawn" ? "spawn" : "elem").Append('\t')
                       .Append(q.Key.Replace('\t', ' ')).Append('\t')
                       .Append((q.Label ?? "").Replace('\t', ' ')).Append('\t')
                       .Append(q.MassOrCount.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                       .Append(q.TempC.ToString("0.#", CultureInfo.InvariantCulture));
                }
                sb.AppendLine("QuickSlotsB64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(qsb.ToString())));
                byte[] data = new UTF8Encoding(false).GetBytes(sb.ToString());
                string tmp = path + ".tmp";
                string bak = path + ".bak";
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, bak, true); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
                try { if (File.Exists(bak)) File.Delete(bak); } catch { }
            }
            catch { }
        }

        public static string FormatVkName(int vk)
        {
            if (vk <= 0) return ONITrainer.Ui.TrainerL10n.T("禁用", "Off");
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
            if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);
            switch (vk)
            {
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x13: return "Pause";
                case 0x6A: return "Num*";
                case 0x6B: return "Num+";
                case 0x6D: return "Num-";
                case 0x6F: return "Num/";
                case 0xC0: return "~";
                case 0xBD: return "-";
                case 0xBB: return "=";
                case 0xDB: return "[";
                case 0xDD: return "]";
                case 0xBA: return ";";
                case 0xDE: return "'";
                case 0xBC: return ",";
                case 0xBE: return ".";
                case 0xBF: return "/";
            }
            return string.Format("VK 0x{0:X2}", vk);
        }
    }
}
