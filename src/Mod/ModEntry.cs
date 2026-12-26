using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KMod;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed class ModEntry : UserMod2
    {
        const string ModVersion = "2.8.0";
        const string ModStaticId = "ONITrainerMod";
        const string WorkshopItemId = "3858103753";

        public static string ModPath = "";
        public static bool IsMoonoRuntime;
        public static bool KInputPatched;
        public static bool VirtualInputPatched;
        public static bool HotkeyBlockPatched;
        public static bool ModDiffPatched;
        public static bool SaveFootprintPatched;

        static Harmony s_harmony;
        static bool s_initializedAfterLoc;
        static bool s_hasSelfLabel;
        static KMod.Label s_selfLabel;
        static string s_selfStaticId = ModStaticId;
        static int s_saveLoadDepth;
        static FieldInfo s_fiActiveMods;
        static bool s_activeModsResolved;

        public override void OnLoad(Harmony harmony)
        {
            // Do NOT call base.OnLoad(harmony) / PatchAll() before Localization.Initialize() finishes.
            // Patching Game.OnSpawn early causes Mono JIT to run CustomGameSettingConfigs..cctor()
            // while STRINGS.* are still English defaults, turning the new-game difficulty screen English.
            try
            {
                s_harmony = harmony;
                ModPath = this.path ?? "";
                IsMoonoRuntime = DetectMoonoRuntime();

                try
                {
                    KMod.Mod selfMod = this.mod;
                    if (selfMod != null)
                    {
                        s_selfLabel = selfMod.label;
                        s_hasSelfLabel = true;
                        if (!string.IsNullOrEmpty(selfMod.staticID))
                            s_selfStaticId = selfMod.staticID;
                    }
                }
                catch { }

                Debug.Log("[ONITrainerMod] Loaded v" + ModVersion + " path=" + ModPath);

                bool locReady = false;
                try { locReady = (Localization.GetLocale() != null); }
                catch { locReady = false; }

                if (locReady)
                {
                    InitializeAfterLocalization();
                    return;
                }

                if (harmony != null)
                {
                    try
                    {
                        MethodInfo mLocInit = typeof(Localization).GetMethod(
                            "Initialize",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        if (mLocInit != null)
                        {
                            harmony.Patch(mLocInit, postfix: new HarmonyMethod(typeof(ModEntry), "OnLocalizationInitialized"));
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[ONITrainerMod] Localization hook skipped: " + ex.Message);
                    }
                }

                InitializeAfterLocalization();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] OnLoad error: " + ex);
            }
        }

        static void OnLocalizationInitialized()
        {
            try
            {
                InitializeAfterLocalization();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] OnLocalizationInitialized error: " + ex);
            }
        }

        static void InitializeAfterLocalization()
        {
            if (s_initializedAfterLoc) return;
            s_initializedAfterLoc = true;

            Harmony harmony = s_harmony;
            if (harmony != null)
            {
                HarmonyMethod prefixHook = new HarmonyMethod(typeof(ModEntry), "SyncInputPrefix");
                HarmonyMethod postfixHook = new HarmonyMethod(typeof(ModEntry), "SyncInputPostfix");

                try
                {
                    MethodInfo mKInput = AccessTools.Method(typeof(KInputManager), "Update");
                    if (mKInput != null && harmony.Patch(mKInput, prefix: prefixHook) != null)
                        KInputPatched = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Input patch 1 skipped: " + ex.Message);
                }

                try
                {
                    Type tVim = AccessTools.TypeByName("UnityEngine.EventSystems.VirtualInputModule");
                    MethodInfo mVim = tVim != null ? AccessTools.Method(tVim, "Process") : null;
                    if (mVim != null && harmony.Patch(mVim, prefix: prefixHook) != null)
                        VirtualInputPatched = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Input patch 2 skipped: " + ex.Message);
                }

                try
                {
                    MethodInfo mDev = AccessTools.Method(typeof(DevToolManager), "UpdateConsumingGameInputs");
                    if (mDev != null)
                        harmony.Patch(mDev, postfix: postfixHook);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Input patch 3 skipped: " + ex.Message);
                }

                try
                {
                    MethodInfo mQueueBtn = AccessTools.Method(
                        typeof(KInputController),
                        "QueueButtonEvent",
                        new Type[] { typeof(KInputController.KeyDef), typeof(bool) });
                    if (mQueueBtn != null && harmony.Patch(mQueueBtn, prefix: new HarmonyMethod(typeof(ModEntry), "QueueButtonEventPrefix")) != null)
                        HotkeyBlockPatched = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Hotkey block patch skipped: " + ex.Message);
                }

                try
                {
                    MethodInfo mSaveLoad = AccessTools.Method(typeof(SaveLoader), "Load", new Type[] { typeof(IReader) });
                    bool saveLoadPatched = false;
                    if (mSaveLoad != null)
                    {
                        MethodInfo resLoad = harmony.Patch(
                            mSaveLoad,
                            prefix: new HarmonyMethod(typeof(ModEntry), "SaveLoaderLoadPrefix"),
                            finalizer: new HarmonyMethod(typeof(ModEntry), "SaveLoaderLoadFinalizer"));
                        saveLoadPatched = (resLoad != null);
                    }

                    if (saveLoadPatched)
                    {
                        MethodInfo mMatch = AccessTools.Method(
                            typeof(KMod.Manager),
                            "MatchFootprint",
                            new Type[] { typeof(List<KMod.Label>), typeof(KMod.Content) });
                        if (mMatch == null)
                            mMatch = AccessTools.Method(typeof(KMod.Manager), "MatchFootprint");
                        if (mMatch != null)
                        {
                            MethodInfo resMatch = harmony.Patch(
                                mMatch,
                                prefix: new HarmonyMethod(typeof(ModEntry), "MatchFootprintPrefix"),
                                postfix: new HarmonyMethod(typeof(ModEntry), "MatchFootprintPostfix"));
                            if (resMatch != null)
                                ModDiffPatched = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Mod diff patch skipped: " + ex.Message);
                }

                try
                {
                    MethodInfo mPrep = AccessTools.Method(typeof(SaveLoader), "PrepSaveFile", Type.EmptyTypes);
                    if (mPrep == null)
                        mPrep = AccessTools.Method(typeof(SaveLoader), "PrepSaveFile");
                    if (mPrep != null)
                    {
                        MethodInfo resPrep = harmony.Patch(
                            mPrep,
                            postfix: new HarmonyMethod(typeof(ModEntry), "PrepSaveFilePostfix"));
                        if (resPrep != null)
                            SaveFootprintPatched = true;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ONITrainerMod] Save footprint patch skipped: " + ex.Message);
                }
            }

            try
            {
                ModL10n.RefreshFromGame();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] Localization refresh error: " + ex.Message);
            }

            try
            {
                ModHost.EnsureInstance();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] ModHost init error: " + ex);
            }
        }

        static void SaveLoaderLoadPrefix()
        {
            s_saveLoadDepth++;
        }

        static Exception SaveLoaderLoadFinalizer(Exception __exception)
        {
            if (s_saveLoadDepth > 0)
                s_saveLoadDepth--;
            return __exception;
        }

        static void MatchFootprintPrefix(KMod.Manager __instance, out int __state)
        {
            __state = (__instance != null && __instance.events != null) ? __instance.events.Count : 0;
        }

        static void MatchFootprintPostfix(KMod.Manager __instance, ref bool __result, int __state)
        {
            if (s_saveLoadDepth <= 0) return;
            try
            {
                if (__instance == null || __instance.events == null) return;
                int removed = 0;
                for (int i = __instance.events.Count - 1; i >= __state && i >= 0; i--)
                {
                    KMod.Event ev = __instance.events[i];
                    if ((ev.event_type == KMod.EventType.ExpectedInactive || ev.event_type == KMod.EventType.ExpectedActive) &&
                        IsSelfModLabel(__instance, ev.mod))
                    {
                        __instance.events.RemoveAt(i);
                        removed++;
                    }
                }
                if (removed > 0 && !__result && __instance.events.Count <= __state)
                    __result = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] MatchFootprintPostfix error: " + ex.Message);
            }
        }

        static void PrepSaveFilePostfix(object __result)
        {
            try
            {
                if (__result == null) return;
                if (!s_activeModsResolved)
                {
                    s_activeModsResolved = true;
                    s_fiActiveMods = __result.GetType().GetField(
                        "active_mods",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                }
                if (s_fiActiveMods == null) return;
                List<KMod.Label> activeMods = s_fiActiveMods.GetValue(__result) as List<KMod.Label>;
                if (activeMods == null) return;
                KMod.Manager mgr = Global.Instance != null ? Global.Instance.modManager : null;
                for (int i = activeMods.Count - 1; i >= 0; i--)
                {
                    if (IsSelfModLabel(mgr, activeMods[i]))
                        activeMods.RemoveAt(i);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ONITrainerMod] PrepSaveFilePostfix error: " + ex.Message);
            }
        }

        static bool IsSelfModLabel(KMod.Manager mgr, KMod.Label label)
        {
            try
            {
                if (s_hasSelfLabel && label.Match(s_selfLabel))
                    return true;

                if (mgr != null)
                {
                    KMod.Mod found = mgr.FindMod(label);
                    if (found != null && !string.IsNullOrEmpty(found.staticID) &&
                        string.Equals(found.staticID, s_selfStaticId, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                string id = label.id != null ? label.id.Trim() : "";
                if (id.Length > 0)
                {
                    if (string.Equals(id, WorkshopItemId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(id, "ONITrainer", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(id, ModStaticId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(id, s_selfStaticId, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                if (!string.IsNullOrEmpty(label.title) &&
                    label.title.IndexOf("ONI-Trainer", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        static void SyncInputPrefix()
        {
            ModHost.SyncInputIsolationFromPatch();
        }

        static void SyncInputPostfix()
        {
            ModHost.SyncInputIsolationFromPatch();
        }

        static bool QueueButtonEventPrefix(KInputController.KeyDef key_def, bool is_down)
        {
            try
            {
                if (!is_down || key_def == null || key_def.mModifier != Modifier.None)
                    return true;
                return !ModHost.ShouldBlockConflictingGameKey(key_def.mKeyCode);
            }
            catch
            {
                return true;
            }
        }

        static bool DetectMoonoRuntime()
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    string n = asms[i].GetName().Name;
                    if (string.Equals(n, "OniMoono.UnityEngine", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(n, "OniMoono", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return Type.GetType("System.Runtime.Loader.AssemblyLoadContext") != null;
        }
    }
}
