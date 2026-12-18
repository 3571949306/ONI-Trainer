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

        public override void OnLoad(Harmony harmony)
        {
            base.OnLoad(harmony);
            ModPath = this.path ?? "";
            IsMoonoRuntime = DetectMoonoRuntime();
            Debug.Log("[ONITrainerMod] Loaded v2.3.0 path=" + ModPath);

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

        [HarmonyPatch(typeof(Global), "Awake")]
        static class GlobalAwakePatch
        {
            static void Postfix()
            {
                ModL10n.RefreshFromGame();
                ModHost.EnsureInstance();
            }
        }

        [HarmonyPatch(typeof(MainMenu), "OnSpawn")]
        static class MainMenuSpawnPatch
        {
            static void Postfix()
            {
                ModL10n.RefreshFromGame();
                ModHost.EnsureInstance();
            }
        }

        [HarmonyPatch(typeof(Game), "OnSpawn")]
        static class GameOnSpawnPatch
        {
            static void Postfix()
            {
                ModL10n.RefreshFromGame();
                ModHost.EnsureInstance();
            }
        }
    }
}
