using System;
using System.Reflection;
using HarmonyLib;
using KMod;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed class ModEntry : UserMod2
    {
        public static string ModPath = "";
        public static bool IsMoonoRuntime;
        public static bool KInputPatched;
        public static bool VirtualInputPatched;

        static Harmony s_harmony;
        static bool s_initializedAfterLoc;

        public override void OnLoad(Harmony harmony)
        {
            // Do NOT call base.OnLoad(harmony) / PatchAll() before Localization.Initialize() finishes.
            // Patching Game.OnSpawn early causes Mono JIT to run CustomGameSettingConfigs..cctor()
            // while STRINGS.* are still English defaults, turning the new-game difficulty screen English.
            s_harmony = harmony;
            ModPath = this.path ?? "";
            IsMoonoRuntime = DetectMoonoRuntime();
            Debug.Log("[ONITrainerMod] Loaded v2.6.0 path=" + ModPath);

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

        static void OnLocalizationInitialized()
        {
            InitializeAfterLocalization();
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
            }

            ModL10n.RefreshFromGame();
            ModHost.EnsureInstance();
        }

        static void SyncInputPrefix()
        {
            ModHost.SyncInputIsolationFromPatch();
        }

        static void SyncInputPostfix()
        {
            ModHost.SyncInputIsolationFromPatch();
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
