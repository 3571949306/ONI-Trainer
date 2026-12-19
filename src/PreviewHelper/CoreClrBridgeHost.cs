using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;

namespace ONIPreviewHelper
{
    public static partial class Entry
    {
        sealed class PendingMainTask
        {
            public Func<string> Work;
            public string Result;
            public volatile bool Done;
        }

        static readonly object s_moonoHookLock = new object();
        static readonly object s_mainQueueLock = new object();
        static readonly Queue<PendingMainTask> s_mainQueue = new Queue<PendingMainTask>();

        static bool s_moonoHookInstalled;
        static int s_moonoMainThreadId;
        static object s_moonoLastGameObj;
        static int s_moonoFrame;
        static volatile float s_moonoStressCap = -1f;
        static volatile int s_moonoSurvivalMask;
        static volatile int s_moonoLogisticsMask;
        static volatile bool s_moonoPrintPodLock;
        static float s_origMoraleExpUpper;
        static bool s_moraleExpSaved;
        static readonly List<object> s_moonoMoraleApplied = new List<object>();

        // Cached reflection members for CoreCLR / pointer-free commands
        static bool s_coreSkillsResolved;
        static FieldInfo s_fResumeXp, s_fResumeIdentity, s_fResumeMastery;
        static MethodInfo s_mResumeForceSetPts, s_mResumeMasterSkill;
        static FieldInfo s_fTuningEarned, s_fTuningCycle, s_fTuningPower;
        static FieldInfo s_fMinionNameKey;
        static MethodInfo s_mStringsGetStr;

        static bool s_coreResearchResolved;
        static Type s_tResearch, s_tTech, s_tTechInst, s_tPlanScreen, s_tMgmtMenu, s_tResearchScreen, s_tResearchEntry;
        static FieldInfo s_fResearchInst, s_fResearchQueued, s_fResearchActive;
        static MethodInfo s_mResearchGetOrAdd, s_mResearchGetTi, s_mResearchSetActive, s_mResearchAddQueue;
        static FieldInfo s_fDbTechs, s_fDbSkills;
        static FieldInfo s_fTechReq, s_fTiTech, s_fTiComplete;
        static FieldInfo s_fMgmtInst, s_fMgmtResearchScreen, s_fMgmtSkillsScreen;
        static FieldInfo s_fRsCurrentResearch;
        static MethodInfo s_mRsGetEntry, s_mRsUpdateBars, s_mRsUpdatePoints, s_mReCompleted;
        static FieldInfo s_fPlanInst, s_fPlanResearchedDefs, s_fPlanToggleEntries;
        static MethodInfo s_mPlanRefreshStates, s_mPlanForceCats, s_mPlanRefresh, s_mPlanForceToggles;

        static bool s_coreAttrResolved;
        static FieldInfo s_fDbAttrs;
        static FieldInfo s_fAttrsQol, s_fAttrsQolExp;
        static MethodInfo s_mAttrLookupCmp;
        static FieldInfo s_fAttrUpperBound, s_fAttrInstOnDirty;
        static FieldInfo s_fAttrModId, s_fAttrModVal, s_fAttrModRo;

        static Type ResolveUnityType(string fullName)
        {
            if (s_asmCore != null)
            {
                Type t = s_asmCore.GetType(fullName, false);
                if (t != null) return t;
            }
            if (s_asmMoonoEngine != null)
            {
                Type t = s_asmMoonoEngine.GetType(fullName, false);
                if (t != null) return t;
            }
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly a = asms[i];
                    if (a == s_asmCore || a == s_asmMoonoEngine) continue;
                    string an = a.GetName().Name;
                    if (an != null && an.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase))
                    {
                        Type t = a.GetType(fullName, false);
                        if (t != null) return t;
                    }
                }
            }
            catch { }
            return null;
        }

        static string ReadUtf8CString(IntPtr ptr, int maxBytes)
        {
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (len < maxBytes && Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return "";
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        static void WriteUtf8CString(IntPtr ptr, int cap, string text)
        {
            if (ptr == IntPtr.Zero || cap <= 0) return;
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            int max = cap - 1;
            int len = bytes.Length <= max ? bytes.Length : max;
            if (len < bytes.Length)
            {
                while (len > 0 && (bytes[len] & 0xC0) == 0x80) len--;
            }
            if (len > 0) Marshal.Copy(bytes, 0, ptr, len);
            Marshal.WriteByte(ptr, len, 0);
        }

        public static int CoreClrDispatchEntry(IntPtr arg, int argSize)
        {
            if (arg == IntPtr.Zero || argSize < IntPtr.Size * 2 + 4) return -1;
            IntPtr cmdPtr = Marshal.ReadIntPtr(arg, 0);
            IntPtr outPtr = Marshal.ReadIntPtr(arg, IntPtr.Size);
            int outCap = Marshal.ReadInt32(arg, IntPtr.Size * 2);
            if (outPtr == IntPtr.Zero || outCap <= 1) return -2;

            string cmd = ReadUtf8CString(cmdPtr, 4096);
            string resp;
            try
            {
                resp = DispatchCoreClrCommand(cmd);
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                resp = "ERR exc:" + (inner.Message ?? inner.GetType().Name);
            }
            if (string.IsNullOrEmpty(resp)) resp = "ERR empty-ret";
            WriteUtf8CString(outPtr, outCap, resp);
            return 0;
        }

        static bool EnsureMoonoLoopHook()
        {
            if (s_moonoHookInstalled) return true;
            lock (s_moonoHookLock)
            {
                if (s_moonoHookInstalled) return true;
                try
                {
                    Assembly asmEngine = s_asmMoonoEngine;
                    if (asmEngine == null)
                    {
                        Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                        for (int i = 0; i < asms.Length; i++)
                        {
                            if (string.Equals(asms[i].GetName().Name, "OniMoono.UnityEngine", StringComparison.OrdinalIgnoreCase))
                            {
                                asmEngine = asms[i];
                                s_asmMoonoEngine = asmEngine;
                                break;
                            }
                        }
                    }
                    if (asmEngine == null) return false;

                    Type tLoop = asmEngine.GetType("OniMoono.Engine.PlayerLoop", false);
                    if (tLoop == null) return false;

                    string[] evNames = new string[] { "DirectorUpdate", "EarlyUpdate", "PostLateUpdate" };
                    for (int i = 0; i < evNames.Length; i++)
                    {
                        EventInfo ev = tLoop.GetEvent(evNames[i], ALL);
                        MethodInfo addM = ev != null ? ev.GetAddMethod(true) : null;
                        if (addM != null)
                        {
                            addM.Invoke(null, new object[] { new System.Action(OnMoonoMainFrame) });
                            s_moonoHookInstalled = true;
                            return true;
                        }
                    }
                }
                catch { }
                return false;
            }
        }

        public static void ModBindMainThread()
        {
            s_moonoMainThreadId = Thread.CurrentThread.ManagedThreadId;
            s_moonoHookInstalled = true;
        }

        public static bool ModIsInSave()
        {
            try { return IsWorldPresent(); }
            catch { return false; }
        }

        public static string ModExec(string cmd)
        {
            ModBindMainThread();
            try
            {
                return DispatchCoreClrCommand(cmd);
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                return "ERR exc:" + (inner.Message ?? inner.GetType().Name);
            }
        }

        public static void ModTickFrame()
        {
            ModBindMainThread();
            object curGame = TrackSaveTransition();
            TickPeriodicMaintenance(curGame);
        }

        static object TrackSaveTransition()
        {
            object curGame = null;
            try
            {
                if (IsWorldPresent()) curGame = GetGameInstanceSafe();
            }
            catch { }

            if (s_moonoLastGameObj != null && !object.ReferenceEquals(curGame, s_moonoLastGameObj))
            {
                try
                {
                    if (s_moonoLogisticsMask != 0)
                    {
                        s_moonoLogisticsMask = 0;
                        ExecMainThread("LOGISTICS_RESET");
                    }
                    s_moonoMoraleApplied.Clear();
                }
                catch { }
            }
            s_moonoLastGameObj = curGame;
            return curGame;
        }

        static void TickPeriodicMaintenance(object curGame)
        {
            if (curGame == null) return;
            try
            {
                unchecked { s_moonoFrame++; }
                if ((s_moonoFrame & 31) == 0)
                {
                    if (s_moonoStressCap >= 0f) CoreClampStressAll(s_moonoStressCap);
                    int tickMask = s_moonoSurvivalMask | (s_moonoPrintPodLock ? 256 : 0) | s_moonoLogisticsMask;
                    if (tickMask != 0) TickMainThread(tickMask);
                }
            }
            catch { }
        }

        static void OnMoonoMainFrame()
        {
            s_moonoMainThreadId = Thread.CurrentThread.ManagedThreadId;
            object curGame = TrackSaveTransition();

            List<PendingMainTask> batch = null;
            lock (s_mainQueueLock)
            {
                if (s_mainQueue.Count > 0)
                {
                    batch = new List<PendingMainTask>(s_mainQueue.Count);
                    while (s_mainQueue.Count > 0)
                        batch.Add(s_mainQueue.Dequeue());
                }
            }
            if (batch != null)
            {
                for (int i = 0; i < batch.Count; i++)
                {
                    PendingMainTask t = batch[i];
                    try
                    {
                        t.Result = t.Work();
                    }
                    catch (Exception ex)
                    {
                        Exception inner = ex;
                        while (inner.InnerException != null) inner = inner.InnerException;
                        t.Result = "ERR exc:" + (inner.Message ?? inner.GetType().Name);
                    }
                    lock (t)
                    {
                        t.Done = true;
                        Monitor.PulseAll(t);
                    }
                }
            }

            TickPeriodicMaintenance(curGame);
        }

        static string RunOnMainThreadSync(Func<string> work, int timeoutMs)
        {
            if (s_moonoMainThreadId != 0 && Thread.CurrentThread.ManagedThreadId == s_moonoMainThreadId)
            {
                try { return work(); }
                catch (Exception ex)
                {
                    Exception inner = ex;
                    while (inner.InnerException != null) inner = inner.InnerException;
                    return "ERR exc:" + (inner.Message ?? inner.GetType().Name);
                }
            }
            if (!EnsureMoonoLoopHook()) return "ERR no-hook";
            PendingMainTask task = new PendingMainTask { Work = work };
            lock (s_mainQueueLock)
            {
                s_mainQueue.Enqueue(task);
            }
            long deadline = Environment.TickCount + (long)Math.Max(1, timeoutMs);
            lock (task)
            {
                while (!task.Done)
                {
                    long rem = deadline - Environment.TickCount;
                    if (rem <= 0) return "ERR main-timeout";
                    Monitor.Wait(task, (int)(rem > 250 ? 250 : rem));
                }
            }
            return task.Result ?? "ERR empty-ret";
        }

        static bool IsWorldPresent()
        {
            string err;
            if (!InitAssemblies(out err)) return false;
            if (s_tWorld == null)
            {
                s_tWorld = s_asmCs.GetType("World", false);
                if (s_tWorld != null) s_fWorldInst = s_tWorld.GetField("<Instance>k__BackingField", ALL);
            }
            if (s_fWorldInst == null) return false;
            object w = s_fWorldInst.GetValue(null);
            return IsUnityAlive(w);
        }

        static object GetGameInstanceSafe()
        {
            if (s_tGame == null && s_asmCs != null)
            {
                s_tGame = s_asmCs.GetType("Game", false);
                if (s_tGame != null)
                {
                    s_pGameInstance = s_tGame.GetProperty("Instance", ALL);
                    s_fGameInstance = s_tGame.GetField("<Instance>k__BackingField", ALL) ?? s_tGame.GetField("Instance", ALL);
                }
            }
            return GetGameInstance();
        }

        static string DispatchCoreClrCommand(string raw)
        {
            string buf = (raw ?? "").Trim();
            if (buf.Length == 0) return "ERR empty-cmd";

            if (string.Equals(buf, "__CORECLR_INIT__", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                InitAssemblies(out err);
                bool hook = EnsureMoonoLoopHook();
                return "OK init hook:" + (hook ? "1" : "0");
            }
            if (string.Equals(buf, "__CLIENT_DISCONNECTED__", StringComparison.OrdinalIgnoreCase))
            {
                return "OK";
            }
            if (string.Equals(buf, "PING", StringComparison.OrdinalIgnoreCase))
            {
                EnsureMoonoLoopHook();
                return "OK ready coreclr";
            }
            if (string.Equals(buf, "CAPS", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                if (!InitAssemblies(out err)) return "ERR not-ready";
                EnsureMoonoLoopHook();
                int hook = s_moonoHookInstalled ? 1 : 0;
                int save = IsWorldPresent() ? 1 : 0;
                return string.Format(CultureInfo.InvariantCulture,
                    "OK proto:1|queue:1|hook:{0}|helper:1|save:{1}|runtime:coreclr|features:geysertooltip,immigrantsreroll,dupeprofiles,nomanualdelivery,efficientsupply,betterinfocards,gasoverlay,mapoverlay,automationoverlay",
                    hook, save);
            }
            if (string.Equals(buf, "SAVESTATE", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                if (!InitAssemblies(out err)) return "OK loading";
                EnsureMoonoLoopHook();
                if (!IsWorldPresent()) return "OK menu";
                if (!s_moonoHookInstalled) return "OK loading";

                return RunOnMainThreadSync(() => CoreQuerySaveState(), 1500);
            }
            if (string.Equals(buf, "ELEMENTS", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                if (!InitAssemblies(out err)) return "ERR not-ready";
                if (s_moonoHookInstalled)
                    return RunOnMainThreadSync(() => CoreDumpElements(), 3000);
                return CoreDumpElements();
            }
            if (string.Equals(buf, "TECHLIST", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() => CoreDumpTechs(), 3000);
            }
            if (buf.StartsWith("QUEUETECHID ", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                string id = buf.Substring(12).Trim();
                if (id.Length == 0) return "ERR args";
                return RunOnMainThreadSync(() => CoreQueueTechById(id), 3000);
            }
            if (string.Equals(buf, "RESETRESEARCH", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() => CoreResetResearch() >= 0 ? "OK queued" : "ERR reset", 3000);
            }
            if (string.Equals(buf, "RESEARCHALL", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(buf, "TECHALL", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(buf, "TECH_ALL", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() =>
                {
                    int n = CoreResearchCompleteAll();
                    return n >= 0 ? "OK done:" + n.ToString(CultureInfo.InvariantCulture) : "ERR fail:" + n.ToString(CultureInfo.InvariantCulture);
                }, 6000);
            }
            if (string.Equals(buf, "RESEARCHPATHCUR", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() => CoreResearchPathCurrent(), 5000);
            }
            if (string.Equals(buf, "REVEAL", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() =>
                {
                    int n = CoreRevealAll();
                    return n >= 0 ? "OK done:" + n.ToString(CultureInfo.InvariantCulture) : "ERR fail:" + n.ToString(CultureInfo.InvariantCulture);
                }, 10000);
            }
            if (string.Equals(buf, "SKILL_ADD", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() =>
                {
                    if (!InitInSaveReflection()) return "ERR init-insave";
                    return CmdSkillAdd();
                }, 5000);
            }
            if (string.Equals(buf, "SKILL_ALL", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                return RunOnMainThreadSync(() =>
                {
                    if (!InitInSaveReflection()) return "ERR init-insave";
                    return CmdSkillAll();
                }, 15000);
            }
            if (buf.StartsWith("SPEED", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                float spd = 1f;
                float.TryParse(buf.Substring(5).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out spd);
                return RunOnMainThreadSync(() =>
                {
                    int n = CoreSetSpeed(spd);
                    return "OK done:" + n.ToString(CultureInfo.InvariantCulture);
                }, 2500);
            }
            if (buf.StartsWith("STRESS", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                float cap = -1f;
                float.TryParse(buf.Substring(6).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out cap);
                if (cap < 0f) cap = -1f;
                return RunOnMainThreadSync(() =>
                {
                    s_moonoStressCap = cap;
                    if (cap >= 0f) CoreClampStressAll(cap);
                    return "OK done:0";
                }, 2500);
            }
            if (buf.StartsWith("MORALEEXP", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                float cap = -1f;
                float.TryParse(buf.Substring(9).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out cap);
                return RunOnMainThreadSync(() =>
                {
                    int r = CoreSetMoraleExpCap(cap);
                    return r >= 0 ? "OK done:" + r.ToString(CultureInfo.InvariantCulture) : "ERR fail:" + r.ToString(CultureInfo.InvariantCulture);
                }, 3000);
            }
            if (buf.StartsWith("MORALE", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                string arg = buf.Length > 6 ? buf.Substring(6).Trim() : "-1";
                return RunOnMainThreadSync(() =>
                {
                    if (!InitInSaveReflection()) return "ERR init-insave";
                    return CmdMoraleAll(arg);
                }, 4000);
            }
            if (buf.StartsWith("SURVIVAL", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                int mask = 0;
                int.TryParse(buf.Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mask);
                return RunOnMainThreadSync(() =>
                {
                    s_moonoSurvivalMask = mask;
                    if (mask != 0) TickMainThread(mask);
                    return "OK done:" + mask.ToString(CultureInfo.InvariantCulture);
                }, 3000);
            }
            if (buf.StartsWith("PRINTPODLOCK ", StringComparison.OrdinalIgnoreCase))
            {
                int v = 0;
                int.TryParse(buf.Substring(13).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
                s_moonoPrintPodLock = (v != 0);
                return "OK done:" + (s_moonoPrintPodLock ? "1" : "0");
            }
            if (buf.StartsWith("LOGISTICSMASK ", StringComparison.OrdinalIgnoreCase))
            {
                int m = 0;
                int.TryParse(buf.Substring(14).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out m);
                s_moonoLogisticsMask = m & (512 | 1024);
                return "OK done:" + s_moonoLogisticsMask.ToString(CultureInfo.InvariantCulture);
            }
            if (buf.StartsWith("HELPERCMD ", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                string args = buf.Substring(10).Trim();
                return RunOnMainThreadSync(() => ExecMainThread(args), 6000);
            }
            if (buf.StartsWith("MENUCMD ", StringComparison.OrdinalIgnoreCase))
            {
                if (IsWorldPresent()) return "ERR in-save";
                string args = buf.Substring(8).Trim();
                return ExecMenuThread(args);
            }
            if (buf.StartsWith("PREVIEW ", StringComparison.OrdinalIgnoreCase))
            {
                string args = buf.Substring(8).Trim();
                if (IsWorldPresent())
                    return RunOnMainThreadSync(() => GeneratePreview(args), 40000);
                return GeneratePreview(args);
            }
            if (buf.StartsWith("STARMAP ", StringComparison.OrdinalIgnoreCase))
            {
                if (IsWorldPresent()) return "ERR in-save";
                string args = buf.Substring(8).Trim();
                return GenerateStarmap(args);
            }
            if (buf.StartsWith("CELLINFO ", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                int cell;
                if (!int.TryParse(buf.Substring(9).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cell))
                    return "ERR args";
                return RunOnMainThreadSync(() => CoreCellInfo(cell), 2500);
            }
            if (buf.StartsWith("PUTSAFE ", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "ERR not-in-save";
                string args = buf.Substring(8).Trim();
                return RunOnMainThreadSync(() => CorePutSafe(args), 2500);
            }
            if (buf.StartsWith("CLEANUP ", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWorldPresent()) return "OK done:0";
                string[] ps = buf.Substring(8).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int spd = ps.Length > 0 && ps[0] == "1" ? 1 : 0;
                int str = ps.Length > 1 && ps[1] == "1" ? 1 : 0;
                int mor = ps.Length > 2 && ps[2] == "1" ? 1 : 0;
                int mexp = ps.Length > 3 && ps[3] == "1" ? 1 : 0;
                return RunOnMainThreadSync(() =>
                {
                    s_moonoSurvivalMask = 0;
                    s_moonoLogisticsMask = 0;
                    s_moonoPrintPodLock = false;
                    if (spd != 0) CoreSetSpeed(1.0f);
                    if (str != 0) s_moonoStressCap = -1f;
                    if (mor != 0 && InitInSaveReflection()) CmdMoraleAll("-1");
                    if (mexp != 0) CoreSetMoraleExpCap(-1f);
                    ExecMainThread("CLEANUP");
                    return "OK done:1";
                }, 2500);
            }

            return "ERR unknown";
        }

        // ==================== CoreCLR In-Save Handlers ====================

        static string CoreQuerySaveState()
        {
            if (!IsWorldPresent()) return "OK menu";
            if (!InitInSaveReflection()) return "OK menu";
            EnsureResearchReflection();

            object game = GetGameInstanceSafe();
            object research = CoreGetResearchInstance();
            if (!IsUnityAlive(game) || research == null) return "OK menu";

            int w = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            int cells = s_fGridC != null ? (int)s_fGridC.GetValue(null) : 0;
            FieldInfo fVis = s_tGrid != null ? s_tGrid.GetField("Visible", ALL) : null;
            byte[] vis = fVis != null ? (fVis.GetValue(null) as byte[]) : null;
            object pc = s_fPcInst != null ? s_fPcInst.GetValue(null) : null;
            if (w <= 0 || cells <= 0 || vis == null || vis.Length == 0 || !IsUnityAlive(pc))
                return "OK menu";

            int gid = GetUnityInstanceId(game);
            if (gid == 0) gid = RuntimeHelpers.GetHashCode(game);
            if (gid == 0) gid = 1;
            return string.Format(CultureInfo.InvariantCulture, "OK insave game:{0:x} w:{1} h:{2}", (uint)gid, w, cells / w);
        }

        static string CoreDumpElements()
        {
            if (s_tElementLoader == null) s_tElementLoader = s_asmCs.GetType("ElementLoader", false);
            if (s_tElementLoader == null) return "ERR no-class";
            if (s_fElements == null) s_fElements = s_tElementLoader.GetField("elements", ALL);
            Type tElem = s_asmCs.GetType("Element", false);
            if (tElem == null || s_fElements == null) return "ERR no-class";

            FieldInfo fid = tElem.GetField("id", ALL);
            FieldInfo fidx = tElem.GetField("idx", ALL);
            FieldInfo fst = tElem.GetField("state", ALL);
            FieldInfo fmm = tElem.GetField("maxMass", ALL);
            FieldInfo flo = tElem.GetField("lowTemp", ALL);
            FieldInfo fhi = tElem.GetField("highTemp", ALL);
            FieldInfo fnm = tElem.GetField("<name>k__BackingField", ALL);
            if (fid == null || fidx == null || fst == null || fmm == null || flo == null || fhi == null)
                return "ERR missing-field";

            IList elems = s_fElements.GetValue(null) as IList;
            if (elems == null || elems.Count <= 0) return "ERR empty";

            StringBuilder sb = new StringBuilder();
            sb.Append("OK elems:").Append(elems.Count);
            for (int i = 0; i < elems.Count; i++)
            {
                if (sb.Length > 60000) break;
                object e = elems[i];
                if (e == null) continue;
                int id = Convert.ToInt32(fid.GetValue(e), CultureInfo.InvariantCulture);
                int idx = Convert.ToInt32(fidx.GetValue(e), CultureInfo.InvariantCulture);
                int st = Convert.ToInt32(fst.GetValue(e), CultureInfo.InvariantCulture) & 0xFF;
                float mm = Convert.ToSingle(fmm.GetValue(e), CultureInfo.InvariantCulture);
                float lo = Convert.ToSingle(flo.GetValue(e), CultureInfo.InvariantCulture);
                float hi = Convert.ToSingle(fhi.GetValue(e), CultureInfo.InvariantCulture);
                string nm = fnm != null ? (fnm.GetValue(e) as string) : null;
                if (string.IsNullOrEmpty(nm)) nm = "元素" + idx.ToString(CultureInfo.InvariantCulture);
                nm = nm.Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');

                sb.Append('\n')
                  .Append(idx.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(id.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(st.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(mm.ToString("G4", CultureInfo.InvariantCulture)).Append('|')
                  .Append(lo.ToString("G4", CultureInfo.InvariantCulture)).Append('|')
                  .Append(hi.ToString("G4", CultureInfo.InvariantCulture)).Append('|')
                  .Append(nm);
            }
            return sb.ToString();
        }

        static void EnsureResearchReflection()
        {
            if (s_coreResearchResolved) return;
            try
            {
                if (s_tDb == null) s_tDb = s_asmCs.GetType("Db", false);
                if (s_tDb != null)
                {
                    if (s_mDbGet == null) s_mDbGet = s_tDb.GetMethod("Get", ALL, null, Type.EmptyTypes, null);
                    s_fDbTechs = s_tDb.GetField("Techs", ALL);
                    s_fDbSkills = s_tDb.GetField("Skills", ALL);
                }
                s_tResearch = s_asmCs.GetType("Research", false);
                if (s_tResearch != null)
                {
                    s_fResearchInst = s_tResearch.GetField("Instance", ALL);
                    s_fResearchQueued = s_tResearch.GetField("queuedTech", ALL);
                    s_fResearchActive = s_tResearch.GetField("activeResearch", ALL);
                    s_mResearchGetOrAdd = s_tResearch.GetMethod("GetOrAdd", ALL);
                    s_mResearchGetTi = s_tResearch.GetMethod("GetTechInstance", ALL, null, new Type[] { typeof(string) }, null);
                    s_mResearchSetActive = s_tResearch.GetMethod("SetActiveResearch", ALL);
                    s_mResearchAddQueue = s_tResearch.GetMethod("AddTechToQueue", ALL);
                }
                s_tTech = s_asmCs.GetType("Tech", false);
                if (s_tTech != null) s_fTechReq = s_tTech.GetField("requiredTech", ALL);
                s_tTechInst = s_asmCs.GetType("TechInstance", false);
                if (s_tTechInst != null)
                {
                    s_fTiTech = s_tTechInst.GetField("tech", ALL);
                    s_fTiComplete = s_tTechInst.GetField("complete", ALL);
                }
                s_tMgmtMenu = s_asmCs.GetType("ManagementMenu", false);
                if (s_tMgmtMenu != null)
                {
                    s_fMgmtInst = s_tMgmtMenu.GetField("Instance", ALL);
                    s_fMgmtResearchScreen = s_tMgmtMenu.GetField("researchScreen", ALL);
                    s_fMgmtSkillsScreen = s_tMgmtMenu.GetField("skillsScreen", ALL);
                }
                s_tResearchScreen = s_asmCs.GetType("ResearchScreen", false);
                if (s_tResearchScreen != null)
                {
                    s_fRsCurrentResearch = s_tResearchScreen.GetField("currentResearch", ALL);
                    s_mRsGetEntry = s_tResearchScreen.GetMethod("GetEntry", ALL);
                    s_mRsUpdateBars = s_tResearchScreen.GetMethod("UpdateProgressBars", ALL, null, Type.EmptyTypes, null);
                    s_mRsUpdatePoints = s_tResearchScreen.GetMethod("UpdatePointDisplay", ALL, null, Type.EmptyTypes, null);
                }
                s_tResearchEntry = s_asmCs.GetType("ResearchEntry", false);
                if (s_tResearchEntry != null) s_mReCompleted = s_tResearchEntry.GetMethod("ResearchCompleted", ALL);

                s_tPlanScreen = s_asmCs.GetType("PlanScreen", false);
                if (s_tPlanScreen != null)
                {
                    s_fPlanInst = s_tPlanScreen.GetField("<Instance>k__BackingField", ALL) ?? s_tPlanScreen.GetField("Instance", ALL);
                    s_fPlanResearchedDefs = s_tPlanScreen.GetField("_researchedDefs", ALL);
                    s_fPlanToggleEntries = s_tPlanScreen.GetField("toggleEntries", ALL);
                    s_mPlanRefreshStates = s_tPlanScreen.GetMethod("RefreshBuildableStates", ALL);
                    s_mPlanForceCats = s_tPlanScreen.GetMethod("ForceUpdateAllCategoryToggles", ALL);
                    s_mPlanRefresh = s_tPlanScreen.GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                    s_mPlanForceToggles = s_tPlanScreen.GetMethod("ForceRefreshAllBuildingToggles", ALL, null, Type.EmptyTypes, null);
                }
                s_coreResearchResolved = true;
            }
            catch { }
        }

        static object CoreGetResearchInstance()
        {
            EnsureResearchReflection();
            return s_fResearchInst != null ? s_fResearchInst.GetValue(null) : null;
        }

        static IList CoreGetTechResources()
        {
            EnsureResearchReflection();
            if (s_mDbGet == null || s_fDbTechs == null) return null;
            object db = s_mDbGet.Invoke(null, null);
            object techsDb = db != null ? s_fDbTechs.GetValue(db) : null;
            if (techsDb == null) return null;
            FieldInfo fRes = FindFieldChain(techsDb.GetType(), "resources");
            return fRes != null ? (fRes.GetValue(techsDb) as IList) : null;
        }

        static string ReadResourceId(object obj)
        {
            if (obj == null) return "";
            FieldInfo f = FindFieldChain(obj.GetType(), "Id");
            if (f != null) return f.GetValue(obj) as string ?? "";
            PropertyInfo p = obj.GetType().GetProperty("Id", ALL);
            return p != null ? (p.GetValue(obj, null) as string ?? "") : "";
        }

        static string CoreDumpTechs()
        {
            IList list = CoreGetTechResources();
            if (list == null || list.Count == 0) return "ERR empty";
            StringBuilder rows = new StringBuilder();
            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                object tech = list[i];
                string id = ReadResourceId(tech);
                if (string.IsNullOrEmpty(id)) continue;

                string reqStr = "";
                if (s_fTechReq != null)
                {
                    IList reqs = s_fTechReq.GetValue(tech) as IList;
                    if (reqs != null && reqs.Count > 0)
                    {
                        StringBuilder rsb = new StringBuilder();
                        for (int r = 0; r < reqs.Count; r++)
                        {
                            string rid = ReadResourceId(reqs[r]);
                            if (string.IsNullOrEmpty(rid)) continue;
                            if (rsb.Length > 0) rsb.Append(',');
                            rsb.Append(rid);
                        }
                        reqStr = rsb.ToString();
                    }
                }
                if (rows.Length + id.Length + reqStr.Length + 4 > 60000) break;
                rows.Append(id).Append('\t').Append(reqStr).Append('\n');
                count++;
            }
            return "OK techs:" + count.ToString(CultureInfo.InvariantCulture) + "\n" + rows.ToString();
        }

        static string CoreQueueTechById(string id)
        {
            IList list = CoreGetTechResources();
            object research = CoreGetResearchInstance();
            if (list == null || research == null || s_mResearchAddQueue == null) return "ERR no-research";
            object target = null;
            for (int i = 0; i < list.Count; i++)
            {
                object t = list[i];
                if (string.Equals(ReadResourceId(t), id, StringComparison.OrdinalIgnoreCase))
                {
                    target = t;
                    break;
                }
            }
            if (target == null) return "ERR no-tech";
            if (s_mResearchGetTi != null && s_fTiComplete != null)
            {
                try
                {
                    object ti = s_mResearchGetTi.Invoke(research, new object[] { ReadResourceId(target) });
                    if (ti != null) s_fTiComplete.SetValue(ti, false);
                }
                catch { }
            }
            s_mResearchAddQueue.Invoke(research, new object[] { target });
            return "OK queued";
        }

        static int CoreResetResearch()
        {
            object research = CoreGetResearchInstance();
            if (research == null || s_mResearchSetActive == null) return -1;
            try
            {
                s_mResearchSetActive.Invoke(research, new object[] { null, true });
                return 1;
            }
            catch { return -2; }
        }

        static void CoreTriggerGameEvent(int hash, object data)
        {
            if (s_mKMonoTrigger == null)
            {
                Type tMono = s_asmFp.GetType("KMonoBehaviour", false);
                if (tMono != null)
                    s_mKMonoTrigger = tMono.GetMethod("Trigger", ALL, null, new Type[] { typeof(int), typeof(object) }, null);
            }
            object game = GetGameInstanceSafe();
            if (IsUnityAlive(game) && s_mKMonoTrigger != null)
            {
                try { s_mKMonoTrigger.Invoke(game, new object[] { hash, data }); } catch { }
            }
        }

        static int CoreRefreshPlanScreen()
        {
            EnsureResearchReflection();
            if (s_fPlanInst == null) return -1;
            object inst = s_fPlanInst.GetValue(null);
            if (!IsUnityAlive(inst)) return -2;
            try
            {
                if (s_fPlanResearchedDefs != null)
                {
                    IDictionary dict = s_fPlanResearchedDefs.GetValue(inst) as IDictionary;
                    if (dict != null) dict.Clear();
                }
                if (s_fPlanToggleEntries != null)
                {
                    IList entries = s_fPlanToggleEntries.GetValue(inst) as IList;
                    if (entries != null)
                    {
                        MethodInfo teRef = null;
                        for (int i = 0; i < entries.Count; i++)
                        {
                            object te = entries[i];
                            if (te == null) continue;
                            if (teRef == null) teRef = te.GetType().GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                            if (teRef != null) { try { teRef.Invoke(te, null); } catch { } }
                        }
                    }
                }
                if (s_mPlanRefreshStates != null) { try { s_mPlanRefreshStates.Invoke(inst, new object[] { true }); } catch { } }
                if (s_mPlanForceCats != null) { try { s_mPlanForceCats.Invoke(inst, new object[] { null }); } catch { } }
                if (s_mPlanRefresh != null) { try { s_mPlanRefresh.Invoke(inst, null); } catch { } }
                if (s_mPlanForceToggles != null) { try { s_mPlanForceToggles.Invoke(inst, null); } catch { } }
                return 1;
            }
            catch { return -3; }
        }

        static object CoreGetResearchScreen()
        {
            EnsureResearchReflection();
            if (s_fMgmtInst == null || s_fMgmtResearchScreen == null) return null;
            object mm = s_fMgmtInst.GetValue(null);
            return IsUnityAlive(mm) ? s_fMgmtResearchScreen.GetValue(mm) : null;
        }

        static int CoreResearchCompleteAll()
        {
            InitInSaveReflection();
            IList list = CoreGetTechResources();
            object research = CoreGetResearchInstance();
            if (list == null || research == null || s_mResearchGetOrAdd == null || s_fTiComplete == null) return -1;

            CoreResetResearch();

            object rscreen = CoreGetResearchScreen();
            if (!IsUnityAlive(rscreen)) rscreen = null;

            int total = 0;
            for (int i = 0; i < list.Count; i++)
            {
                object tech = list[i];
                if (string.IsNullOrEmpty(ReadResourceId(tech))) continue;
                try
                {
                    object live = s_mResearchGetOrAdd.Invoke(research, new object[] { tech });
                    if (live == null) continue;
                    s_fTiComplete.SetValue(live, true);
                    total++;

                    if (rscreen != null && s_mRsGetEntry != null && s_mReCompleted != null)
                    {
                        try
                        {
                            object entry = s_mRsGetEntry.Invoke(rscreen, new object[] { tech });
                            if (entry != null) s_mReCompleted.Invoke(entry, new object[] { false });
                        }
                        catch { }
                    }
                }
                catch { }
            }

            if (rscreen != null)
            {
                if (s_mRsUpdateBars != null) { try { s_mRsUpdateBars.Invoke(rscreen, null); } catch { } }
                if (s_mRsUpdatePoints != null) { try { s_mRsUpdatePoints.Invoke(rscreen, null); } catch { } }
            }

            CoreTriggerGameEvent(-107300940, null);
            CoreRefreshPlanScreen();
            return total;
        }

        static int CoreResearchCompleteTechChain(object tech, HashSet<object> visited, int depth, object research)
        {
            if (tech == null || depth > 64 || !visited.Add(tech)) return 0;
            int count = 0;
            if (s_fTechReq != null)
            {
                IList reqs = s_fTechReq.GetValue(tech) as IList;
                if (reqs != null)
                {
                    for (int i = 0; i < reqs.Count; i++)
                        count += CoreResearchCompleteTechChain(reqs[i], visited, depth + 1, research);
                }
            }
            if (!string.IsNullOrEmpty(ReadResourceId(tech)))
            {
                try
                {
                    object live = s_mResearchGetOrAdd.Invoke(research, new object[] { tech });
                    if (live != null)
                    {
                        bool was = (bool)s_fTiComplete.GetValue(live);
                        s_fTiComplete.SetValue(live, true);
                        if (!was) CoreTriggerGameEvent(-107300940, tech);
                        count++;
                    }
                }
                catch { }
            }
            return count;
        }

        static string CoreResearchPathCurrent()
        {
            InitInSaveReflection();
            EnsureResearchReflection();
            object research = CoreGetResearchInstance();
            if (research == null || s_mResearchGetOrAdd == null || s_fTiComplete == null) return "ERR no-research";

            object sel = null;
            object rscreen = CoreGetResearchScreen();
            if (IsUnityAlive(rscreen) && s_fRsCurrentResearch != null)
            {
                object cand = s_fRsCurrentResearch.GetValue(rscreen);
                if (!string.IsNullOrEmpty(ReadResourceId(cand))) sel = cand;
            }
            if (sel == null && s_fTiTech != null)
            {
                if (s_fResearchQueued != null)
                {
                    IList qlist = s_fResearchQueued.GetValue(research) as IList;
                    if (qlist != null && qlist.Count > 0)
                    {
                        object lastTi = qlist[qlist.Count - 1];
                        object cand = lastTi != null ? s_fTiTech.GetValue(lastTi) : null;
                        if (!string.IsNullOrEmpty(ReadResourceId(cand))) sel = cand;
                    }
                }
                if (sel == null && s_fResearchActive != null)
                {
                    object act = s_fResearchActive.GetValue(research);
                    object cand = act != null ? s_fTiTech.GetValue(act) : null;
                    if (!string.IsNullOrEmpty(ReadResourceId(cand))) sel = cand;
                }
            }
            if (sel == null) return "ERR no-selection";

            HashSet<object> visited = new HashSet<object>();
            int count = CoreResearchCompleteTechChain(sel, visited, 0, research);
            CoreResetResearch();
            CoreTriggerGameEvent(-107300940, null);
            CoreRefreshPlanScreen();
            return "OK done:" + count.ToString(CultureInfo.InvariantCulture);
        }

        static int CoreRevealAll()
        {
            if (!InitInSaveReflection()) return -1;
            if (s_tGrid == null || s_fGridW == null || s_fGridC == null) return -1;

            FieldInfo fH = s_tGrid.GetField("HeightInCells", ALL);
            FieldInfo fVis = s_tGrid.GetField("Visible", ALL);
            FieldInfo fSp = s_tGrid.GetField("Spawnable", ALL);
            FieldInfo fMsk = s_tGrid.GetField("VisMasks", ALL);
            FieldInfo fWi = s_tGrid.GetField("WorldIdx", ALL);

            int gridW = (int)s_fGridW.GetValue(null);
            int gridH = fH != null ? (int)fH.GetValue(null) : 0;
            int cellCount = (int)s_fGridC.GetValue(null);
            byte[] visData = fVis != null ? (fVis.GetValue(null) as byte[]) : null;
            byte[] spData = fSp != null ? (fSp.GetValue(null) as byte[]) : null;
            byte[] wiData = fWi != null ? (fWi.GetValue(null) as byte[]) : null;
            object mskObj = fMsk != null ? fMsk.GetValue(null) : null;
            byte[] mskByteArr = mskObj as byte[];
            Array mskEnumArr = mskByteArr == null ? (mskObj as Array) : null;
            Type visEnumType = mskEnumArr != null ? mskEnumArr.GetType().GetElementType() : null;
            object[] visLut = mskEnumArr != null ? new object[256] : null;

            if (visData == null || visData.Length == 0) return -4;
            int n = visData.Length;
            if (cellCount > 0 && cellCount < n) n = cellCount;
            if (spData != null && spData.Length < n) spData = null;
            if (wiData != null && wiData.Length < n) wiData = null;
            if (mskByteArr != null && mskByteArr.Length < n) mskByteArr = null;
            if (mskEnumArr != null && mskEnumArr.Length < n) mskEnumArr = null;

            int cellsRevealed = 0;
            if (s_tClusterMgr != null && s_fClusterMgrInst != null && gridW > 0 && gridH > 0)
            {
                object cm = s_fClusterMgrInst.GetValue(null);
                FieldInfo fAw = s_tClusterMgr.GetField("activeWorldIdx", ALL);
                FieldInfo fWc = s_tClusterMgr.GetField("m_worldContainers", ALL);
                int activeIdx = (cm != null && fAw != null) ? (int)fAw.GetValue(cm) : -1;
                IList wlist = (cm != null && fWc != null) ? (fWc.GetValue(cm) as IList) : null;
                Type tWc = s_asmCs.GetType("WorldContainer", false);
                FieldInfo fId = tWc != null ? tWc.GetField("id", ALL) : null;
                FieldInfo fOff = tWc != null ? tWc.GetField("worldOffset", ALL) : null;
                FieldInfo fSz = tWc != null ? tWc.GetField("worldSize", ALL) : null;
                FieldInfo fDisc = tWc != null ? tWc.GetField("isDiscovered", ALL) : null;
                FieldInfo fMod = tWc != null ? tWc.GetField("isModuleInterior", ALL) : null;

                if (wlist != null && fId != null && fOff != null && fSz != null && fDisc != null && fMod != null && s_fV2ix != null && s_fV2iy != null)
                {
                    for (int i = 0; i < wlist.Count; i++)
                    {
                        object wc = wlist[i];
                        if (!IsUnityAlive(wc)) continue;
                        if ((bool)fMod.GetValue(wc)) continue;
                        int wid = (int)fId.GetValue(wc);
                        if (wid < 0 || wid >= 255) continue;
                        bool isDisc = (bool)fDisc.GetValue(wc);
                        if (!isDisc && wid != activeIdx) continue;

                        object offObj = fOff.GetValue(wc);
                        object szObj = fSz.GetValue(wc);
                        int ox = (int)s_fV2ix.GetValue(offObj);
                        int oy = (int)s_fV2iy.GetValue(offObj);
                        int sx = (int)s_fV2ix.GetValue(szObj);
                        int sy = (int)s_fV2iy.GetValue(szObj);
                        int x0 = ox < 0 ? 0 : ox;
                        int y0 = oy < 0 ? 0 : oy;
                        int x1 = ox + sx; if (x1 > gridW) x1 = gridW;
                        int y1 = oy + sy; if (y1 > gridH) y1 = gridH;

                        for (int y = y0; y < y1; y++)
                        {
                            int row = y * gridW;
                            for (int x = x0; x < x1; x++)
                            {
                                int c = row + x;
                                if (c < 0 || c >= n) continue;
                                if (wiData != null && wiData[c] != (byte)wid) continue;
                                visData[c] = 255;
                                if (spData != null) spData[c] = 255;
                                if (mskByteArr != null)
                                    mskByteArr[c] = (byte)((mskByteArr[c] & ~2) | 1);
                                else if (mskEnumArr != null && visEnumType != null)
                                {
                                    byte cur = Convert.ToByte(mskEnumArr.GetValue(c), CultureInfo.InvariantCulture);
                                    byte nv = (byte)((cur & ~2) | 1);
                                    if (nv != cur)
                                    {
                                        object boxed = visLut[nv];
                                        if (boxed == null) { boxed = Enum.ToObject(visEnumType, nv); visLut[nv] = boxed; }
                                        mskEnumArr.SetValue(boxed, c);
                                    }
                                }
                                cellsRevealed++;
                            }
                        }
                    }
                }
            }

            if (cellsRevealed == 0)
            {
                for (int c = 0; c < n; c++)
                {
                    if (wiData != null && wiData[c] == 255) continue;
                    visData[c] = 255;
                    if (spData != null) spData[c] = 255;
                    if (mskByteArr != null)
                        mskByteArr[c] = (byte)((mskByteArr[c] & ~2) | 1);
                    else if (mskEnumArr != null && visEnumType != null)
                    {
                        byte cur = Convert.ToByte(mskEnumArr.GetValue(c), CultureInfo.InvariantCulture);
                        byte nv = (byte)((cur & ~2) | 1);
                        if (nv != cur)
                        {
                            object boxed = visLut[nv];
                            if (boxed == null) { boxed = Enum.ToObject(visEnumType, nv); visLut[nv] = boxed; }
                            mskEnumArr.SetValue(boxed, c);
                        }
                    }
                    cellsRevealed++;
                }
            }

            int spawned = 0;
            object sg = s_fSaveGameInstance != null ? s_fSaveGameInstance.GetValue(null) : null;
            FieldInfo fWgs = s_tSaveGame != null ? s_tSaveGame.GetField("worldGenSpawner", ALL) : null;
            object spawner = (IsUnityAlive(sg) && fWgs != null) ? fWgs.GetValue(sg) : null;
            if (IsUnityAlive(spawner))
            {
                FieldInfo fList = spawner.GetType().GetField("spawnables", ALL);
                IList slist = fList != null ? (fList.GetValue(spawner) as IList) : null;
                if (slist != null && slist.Count > 0)
                {
                    FieldInfo fCell = null, fIsSp = null;
                    MethodInfo mTry = null;
                    for (int i = 0; i < slist.Count; i++)
                    {
                        object sp = slist[i];
                        if (sp == null) continue;
                        if (mTry == null)
                        {
                            Type spc = sp.GetType();
                            fCell = spc.GetField("<cell>k__BackingField", ALL);
                            fIsSp = spc.GetField("<isSpawned>k__BackingField", ALL);
                            mTry = spc.GetMethod("TrySpawn", ALL, null, Type.EmptyTypes, null);
                            if (fCell == null || fIsSp == null || mTry == null) break;
                        }
                        if ((bool)fIsSp.GetValue(sp)) continue;
                        int cell = (int)fCell.GetValue(sp);
                        if (cell < 0 || cell >= n) continue;
                        if (spData != null && spData[cell] == 0) continue;
                        try
                        {
                            mTry.Invoke(sp, null);
                            spawned++;
                        }
                        catch { }
                    }
                }
            }
            return spawned;
        }

        static int CoreSetSpeed(float speed)
        {
            if (speed < 0.1f) speed = 0.1f;
            if (speed > 100f) speed = 100f;
            bool isPaused = false;
            try
            {
                Type tScs = s_asmCs.GetType("SpeedControlScreen", false);
                if (tScs != null)
                {
                    MethodInfo mGetInst = tScs.GetMethod("get_Instance", ALL, null, Type.EmptyTypes, null);
                    MethodInfo mSetSpd = tScs.GetMethod("SetSpeed", ALL, null, new Type[] { typeof(int) }, null);
                    MethodInfo mOnChanged = tScs.GetMethod("OnChanged", ALL, null, Type.EmptyTypes, null);
                    MethodInfo mIsPaused = tScs.GetMethod("get_IsPaused", ALL, null, Type.EmptyTypes, null);
                    object inst = mGetInst != null ? mGetInst.Invoke(null, null) : null;
                    if (IsUnityAlive(inst))
                    {
                        FieldInfo fNorm = tScs.GetField("normalSpeed", ALL);
                        FieldInfo fFast = tScs.GetField("fastSpeed", ALL);
                        FieldInfo fUltra = tScs.GetField("ultraSpeed", ALL);
                        int slot;
                        if (Math.Abs(speed - 1f) < 0.01f)
                        {
                            if (fNorm != null) fNorm.SetValue(inst, 1f);
                            if (fFast != null) fFast.SetValue(inst, 2f);
                            if (fUltra != null) fUltra.SetValue(inst, 3f);
                            slot = 0;
                        }
                        else if (speed <= 1f)
                        {
                            if (fNorm != null) fNorm.SetValue(inst, speed);
                            slot = 0;
                        }
                        else if (speed <= 3f)
                        {
                            if (fFast != null) fFast.SetValue(inst, speed);
                            slot = 1;
                        }
                        else
                        {
                            if (fUltra != null) fUltra.SetValue(inst, speed);
                            slot = 2;
                        }
                        if (mSetSpd != null) mSetSpd.Invoke(inst, new object[] { slot });
                        if (mOnChanged != null) mOnChanged.Invoke(inst, null);
                        if (mIsPaused != null)
                        {
                            object pv = mIsPaused.Invoke(inst, null);
                            if (pv is bool) isPaused = (bool)pv;
                        }
                    }
                }
            }
            catch { }
            if (!isPaused)
            {
                try
                {
                    Type tTime = ResolveUnityType("UnityEngine.Time");
                    if (tTime != null)
                    {
                        PropertyInfo pTs = tTime.GetProperty("timeScale", ALL);
                        if (pTs != null) pTs.SetValue(null, speed, null);
                    }
                }
                catch { }
            }
            return (int)Math.Round(speed * 100f);
        }

        static int CoreClampStressAll(float cap)
        {
            if (!InitInSaveReflection()) return -1;
            IList minions = GetLiveMinions();
            if (minions == null || s_mGetComponent == null || s_tModifiers == null || s_fModAmounts == null ||
                s_mAmountsGet == null || s_mAmtSetVal == null) return 0;

            int clamped = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                try
                {
                    object mods = s_mGetComponent.Invoke(mi, new object[] { s_tModifiers });
                    object amounts = mods != null ? s_fModAmounts.GetValue(mods) : null;
                    object inst = amounts != null ? s_mAmountsGet.Invoke(amounts, new object[] { "Stress" }) : null;
                    if (inst != null)
                    {
                        s_mAmtSetVal.Invoke(inst, new object[] { cap });
                        clamped++;
                    }
                }
                catch { }
            }
            return clamped;
        }

        static void EnsureAttrReflection()
        {
            if (s_coreAttrResolved) return;
            InitInSaveReflection();
            EnsureResearchReflection();
            try
            {
                if (s_tDb != null) s_fDbAttrs = FindFieldChain(s_tDb, "Attributes");
                Type tAttrsSet = s_asmCs.GetType("Database.Attributes", false);
                if (tAttrsSet != null)
                {
                    s_fAttrsQol = tAttrsSet.GetField("QualityOfLife", ALL);
                    s_fAttrsQolExp = tAttrsSet.GetField("QualityOfLifeExpectation", ALL);
                }
                Type tAttr = s_asmCs.GetType("Klei.AI.Attribute", false);
                if (tAttr != null && s_tComponent != null)
                {
                    s_mAttrLookupCmp = tAttr.GetMethod("Lookup", ALL, null, new Type[] { s_tComponent }, null);
                    s_fAttrUpperBound = FindFieldChain(tAttr, "TotalValueUpperBound");
                }
                Type tAttrInst = s_asmCs.GetType("Klei.AI.AttributeInstance", false);
                if (tAttrInst != null) s_fAttrInstOnDirty = tAttrInst.GetField("OnDirty", ALL);
                if (s_tAttrMod != null)
                {
                    s_fAttrModId = s_tAttrMod.GetField("<AttributeId>k__BackingField", ALL);
                    s_fAttrModVal = s_tAttrMod.GetField("<Value>k__BackingField", ALL);
                    s_fAttrModRo = s_tAttrMod.GetField("<IsReadonly>k__BackingField", ALL);
                }
                s_coreAttrResolved = true;
            }
            catch { }
        }

        static object CoreGetAttrQol(bool expectation)
        {
            EnsureAttrReflection();
            if (s_mDbGet == null || s_fDbAttrs == null) return null;
            object db = s_mDbGet.Invoke(null, null);
            object attrs = db != null ? s_fDbAttrs.GetValue(db) : null;
            if (attrs == null) return null;
            FieldInfo f = expectation ? s_fAttrsQolExp : s_fAttrsQol;
            if (f == null) f = attrs.GetType().GetField(expectation ? "QualityOfLifeExpectation" : "QualityOfLife", ALL);
            return f != null ? f.GetValue(attrs) : null;
        }

        static object CoreCreateTrainerAttrModifier(string attrId, float value, string desc)
        {
            if (s_cAttrMod6 != null)
            {
                try { return s_cAttrMod6.Invoke(new object[] { attrId, value, desc, false, false, true }); }
                catch { }
            }
            if (s_tAttrMod == null) return null;
            object mod = FormatterServices.GetUninitializedObject(s_tAttrMod);
            if (s_fAttrModId != null) s_fAttrModId.SetValue(mod, attrId);
            if (s_fAttrModVal != null) s_fAttrModVal.SetValue(mod, value);
            if (s_fAttrModDesc != null) s_fAttrModDesc.SetValue(mod, desc);
            if (s_fAttrModRo != null) s_fAttrModRo.SetValue(mod, true);
            return mod;
        }

        static bool CoreMoraleApplyOne(object cmp, object qolAttr, float floor)
        {
            if (!IsUnityAlive(cmp) || qolAttr == null || s_mAttrLookupCmp == null || s_mAttrInstAdd == null || s_mAttrInstRemove == null)
                return false;
            try
            {
                object inst = s_mAttrLookupCmp.Invoke(qolAttr, new object[] { cmp });
                if (inst == null) return false;

                if (s_fAttrInstMods != null && s_fAttrModDesc != null)
                {
                    IList mods = s_fAttrInstMods.GetValue(inst) as IList;
                    if (mods != null)
                    {
                        List<object> stale = null;
                        for (int i = 0; i < mods.Count; i++)
                        {
                            object m = mods[i];
                            if (m == null) continue;
                            string d = s_fAttrModDesc.GetValue(m) as string;
                            if (string.Equals(d, "Trainer", StringComparison.Ordinal))
                            {
                                if (stale == null) stale = new List<object>(2);
                                stale.Add(m);
                            }
                        }
                        if (stale != null)
                        {
                            for (int i = 0; i < stale.Count; i++)
                                s_mAttrInstRemove.Invoke(inst, new object[] { stale[i] });
                        }
                    }
                }

                if (floor <= 0f) return true;

                object newMod = CoreCreateTrainerAttrModifier("QualityOfLife", floor, "Trainer");
                if (newMod == null) return false;
                s_mAttrInstAdd.Invoke(inst, new object[] { newMod });

                bool seen = false;
                for (int i = 0; i < s_moonoMoraleApplied.Count; i++)
                {
                    if (object.ReferenceEquals(s_moonoMoraleApplied[i], cmp)) { seen = true; break; }
                }
                if (!seen) s_moonoMoraleApplied.Add(cmp);
                return true;
            }
            catch { return false; }
        }

        static int CoreSetMoraleExpCap(float cap)
        {
            EnsureAttrReflection();
            object qolExp = CoreGetAttrQol(true);
            if (qolExp == null || s_fAttrUpperBound == null) return -5;
            if (!s_moraleExpSaved)
            {
                s_origMoraleExpUpper = Convert.ToSingle(s_fAttrUpperBound.GetValue(qolExp), CultureInfo.InvariantCulture);
                s_moraleExpSaved = true;
            }
            float target = (cap < 0f) ? s_origMoraleExpUpper : cap;
            s_fAttrUpperBound.SetValue(qolExp, target);

            IList minions = GetLiveMinions();
            if (minions != null && s_mAttrLookupCmp != null && s_fAttrInstOnDirty != null)
            {
                for (int i = 0; i < minions.Count; i++)
                {
                    object mi = minions[i];
                    if (!IsUnityAlive(mi)) continue;
                    try
                    {
                        object inst = s_mAttrLookupCmp.Invoke(qolExp, new object[] { mi });
                        if (inst == null) continue;
                        Delegate cb = s_fAttrInstOnDirty.GetValue(inst) as Delegate;
                        if (cb != null) cb.DynamicInvoke(null);
                    }
                    catch { }
                }
            }

            if (s_fMgmtInst != null && s_fMgmtSkillsScreen != null)
            {
                try
                {
                    object mm = s_fMgmtInst.GetValue(null);
                    object ss = IsUnityAlive(mm) ? s_fMgmtSkillsScreen.GetValue(mm) : null;
                    if (IsUnityAlive(ss))
                    {
                        FieldInfo df = ss.GetType().GetField("dirty", ALL);
                        if (df != null) df.SetValue(ss, true);
                    }
                }
                catch { }
            }
            return 1;
        }

        static string CoreCellInfo(int cell)
        {
            if (!InitInSaveReflection()) return "ERR init-insave";
            if (!IsValidGameCell(cell)) return "ERR cellinfo:-1";
            if (s_fElements == null || s_fGridElemIdx == null || s_mGridGetElemIdx == null ||
                s_fGridMass == null || s_mGridGetMass == null) return "ERR cellinfo:-2";
            IList elems = s_fElements.GetValue(null) as IList;
            object idxerE = s_fGridElemIdx.GetValue(null);
            object idxerM = s_fGridMass.GetValue(null);
            if (elems == null || idxerE == null || idxerM == null) return "ERR cellinfo:-3";
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerE, new object[] { cell });
            float mass = (float)s_mGridGetMass.Invoke(idxerM, new object[] { cell });
            if (idx >= elems.Count) return "ERR cellinfo:-4";
            int st = Convert.ToInt32(elems[idx].GetType().GetField("state", ALL).GetValue(elems[idx]), CultureInfo.InvariantCulture) & 0xFF;
            return string.Format(CultureInfo.InvariantCulture, "OK cell idx:{0} mass:{1:0.###} state:{2}", idx, mass, st);
        }

        static string CorePutSafe(string arg)
        {
            if (!InitInSaveReflection()) return "ERR init-insave";
            string[] a = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length < 2) return "ERR args";
            int cell, hash;
            float mass = 1000f, tempK = 293.15f;
            if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out cell) ||
                !int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash))
                return "ERR args";
            if (a.Length > 2) float.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out mass);
            if (a.Length > 3) float.TryParse(a[3], NumberStyles.Float, CultureInfo.InvariantCulture, out tempK);
            if (!IsValidGameCell(cell)) return "ERR cellinfo:-1";
            object elemId = FindElementByHash(hash);
            if (elemId == null) return "ERR unknown-element";

            IList elems = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
            object idxerE = s_fGridElemIdx != null ? s_fGridElemIdx.GetValue(null) : null;
            if (elems == null || idxerE == null || s_mGridGetElemIdx == null || s_mSimReplaceElem == null)
                return "ERR grid";
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerE, new object[] { cell });
            if (idx >= elems.Count) return "ERR elem-idx";
            int st = Convert.ToInt32(elems[idx].GetType().GetField("state", ALL).GetValue(elems[idx]), CultureInfo.InvariantCulture) & 0xFF;
            if ((st & 3) == 3) return "ERR solid idx:" + idx.ToString(CultureInfo.InvariantCulture);

            s_mSimReplaceElem.Invoke(null, new object[] { cell, elemId, null, mass, tempK, (byte)255, 0, -1 });
            return "OK done:1";
        }

        // ==================== Shared Pointer-Free Main-Thread Commands (Mono & CoreCLR) ====================

        static void EnsureSkillReflection()
        {
            if (s_coreSkillsResolved) return;
            EnsureResearchReflection();
            try
            {
                s_tMinionResume = s_asmCs.GetType("MinionResume", false);
                if (s_tMinionResume != null)
                {
                    s_fResumeXp = s_tMinionResume.GetField("totalExperienceGained", ALL);
                    s_fResumeIdentity = s_tMinionResume.GetField("identity", ALL);
                    s_fResumeMastery = s_tMinionResume.GetField("MasteryBySkillID", ALL);
                    s_mResumeForceSetPts = s_tMinionResume.GetMethod("ForceSetSkillPoints", ALL, null, new Type[] { typeof(int) }, null);
                    s_mResumeMasterSkill = s_tMinionResume.GetMethod("MasterSkill", ALL, null, new Type[] { typeof(string) }, null);
                }
                Type tSkillsTuning = s_asmCs.GetType("TUNING.SKILLS", false);
                if (tSkillsTuning != null)
                {
                    s_fTuningEarned = tSkillsTuning.GetField("TARGET_SKILLS_EARNED", ALL);
                    s_fTuningCycle = tSkillsTuning.GetField("TARGET_SKILLS_CYCLE", ALL);
                    s_fTuningPower = tSkillsTuning.GetField("EXPERIENCE_LEVEL_POWER", ALL);
                }
                Type tMi = s_asmCs.GetType("MinionIdentity", false);
                if (tMi != null) s_fMinionNameKey = tMi.GetField("<nameStringKey>k__BackingField", ALL);
                Type tStr = s_asmFp.GetType("Strings", false);
                if (tStr != null) s_mStringsGetStr = tStr.GetMethod("Get", ALL, null, new Type[] { typeof(string) }, null);
                s_coreSkillsResolved = true;
            }
            catch { }
        }

        static void ReadSkillTuning(out int earned, out int cycle, out float power)
        {
            EnsureSkillReflection();
            earned = s_fTuningEarned != null ? Convert.ToInt32(s_fTuningEarned.GetValue(null), CultureInfo.InvariantCulture) : 15;
            cycle = s_fTuningCycle != null ? Convert.ToInt32(s_fTuningCycle.GetValue(null), CultureInfo.InvariantCulture) : 250;
            power = s_fTuningPower != null ? Convert.ToSingle(s_fTuningPower.GetValue(null), CultureInfo.InvariantCulture) : 1.44f;
            if (earned <= 0) earned = 15;
            if (cycle <= 0) cycle = 250;
            if (power <= 0f) power = 1.44f;
        }

        static int PointsFromXp(float xp, int earned, int cycle, float power)
        {
            if (xp <= 0f) return 0;
            double v = Math.Pow(xp / (cycle * 600.0), 1.0 / power) * earned;
            return (int)Math.Floor(v);
        }

        static float XpForPoints(int n, int earned, int cycle, float power)
        {
            if (n <= 0) return 0f;
            double v = Math.Pow(n / (double)earned, power) * cycle * 600.0;
            return (float)v + 1f;
        }

        static string GetDupeNameWithFallback(object mi, out string model)
        {
            string name = GetDupeNameAndModel(mi, out model);
            if (!string.IsNullOrEmpty(name)) return name;
            EnsureSkillReflection();
            try
            {
                if (s_fMinionNameKey != null && s_mStringsGetStr != null)
                {
                    string key = s_fMinionNameKey.GetValue(mi) as string;
                    if (!string.IsNullOrEmpty(key))
                    {
                        object loc = s_mStringsGetStr.Invoke(null, new object[] { key });
                        if (loc != null) name = loc.ToString();
                    }
                }
            }
            catch { }
            return (name ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        static string CmdSkillAdd()
        {
            EnsureSkillReflection();
            if (s_tMinionResume == null || s_fResumeXp == null) return "ERR no-resume";
            IList minions = GetLiveMinions();
            if (minions == null || minions.Count == 0) return "ERR no-minions";

            int earned, cycle;
            float power;
            ReadSkillTuning(out earned, out cycle, out power);

            int ok = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                object resume = GetUnityComponent(mi, s_tMinionResume);
                if (!IsUnityAlive(resume)) continue;
                try
                {
                    float xp = Convert.ToSingle(s_fResumeXp.GetValue(resume), CultureInfo.InvariantCulture);
                    int pts = PointsFromXp(xp, earned, cycle, power);
                    int np = Math.Min(pts + 1, 50);
                    float nxp = XpForPoints(np, earned, cycle, power) + 1f;
                    s_fResumeXp.SetValue(resume, nxp);
                    ok++;
                }
                catch { }
            }
            return ok > 0 ? "OK done:" + ok.ToString(CultureInfo.InvariantCulture) : "ERR no-minions";
        }

        static string CmdSkillAll()
        {
            EnsureSkillReflection();
            if (s_tMinionResume == null || s_fResumeXp == null || s_fResumeMastery == null || s_mResumeMasterSkill == null)
                return "ERR no-resume";
            IList minions = GetLiveMinions();
            if (minions == null || minions.Count == 0) return "ERR no-minions";

            object db = s_mDbGet != null ? s_mDbGet.Invoke(null, null) : null;
            object skillsDb = (db != null && s_fDbSkills != null) ? s_fDbSkills.GetValue(db) : null;
            if (skillsDb == null) return "ERR no-skills-db";

            FieldInfo fRes = FindFieldChain(skillsDb.GetType(), "resources");
            IList skillList = fRes != null ? (fRes.GetValue(skillsDb) as IList) : null;
            if (skillList == null || skillList.Count == 0) return "ERR empty-skills";

            MethodInfo mExists = null;
            for (Type bt = skillsDb.GetType(); bt != null && mExists == null; bt = bt.BaseType)
                mExists = bt.GetMethod("Exists", ALL | BindingFlags.DeclaredOnly, null, new Type[] { typeof(string) }, null);

            Type tSkill = s_asmCs.GetType("Database.Skill", false);
            FieldInfo fReqModel = tSkill != null ? tSkill.GetField("requiredDuplicantModel", ALL) : null;
            FieldInfo fDeprecated = tSkill != null ? tSkill.GetField("deprecated", ALL) : null;

            int earned, cycle;
            float power;
            ReadSkillTuning(out earned, out cycle, out power);
            float xp50 = XpForPoints(50, earned, cycle, power);

            int okCount = 0;
            int totalCount = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                object resume = GetUnityComponent(mi, s_tMinionResume);
                if (!IsUnityAlive(resume)) continue;
                totalCount++;

                string model;
                GetDupeNameWithFallback(mi, out model);
                bool isBionic = !string.IsNullOrEmpty(model) && model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0;

                try
                {
                    s_fResumeXp.SetValue(resume, xp50);
                    if (s_mResumeForceSetPts != null)
                        s_mResumeForceSetPts.Invoke(resume, new object[] { 50 });

                    List<string> validIds = new List<string>();
                    for (int s = 0; s < skillList.Count; s++)
                    {
                        object sk = skillList[s];
                        if (sk == null) continue;
                        string id = ReadResourceId(sk);
                        if (string.IsNullOrEmpty(id)) continue;
                        if (fDeprecated != null && (bool)fDeprecated.GetValue(sk)) continue;

                        bool isBionicSkill = id.StartsWith("Bionics", StringComparison.OrdinalIgnoreCase);
                        if (isBionic != isBionicSkill) continue;

                        if (fReqModel != null)
                        {
                            string req = fReqModel.GetValue(sk) as string;
                            if (!string.IsNullOrEmpty(req) && (string.IsNullOrEmpty(model) || !string.Equals(req, model, StringComparison.OrdinalIgnoreCase)))
                                continue;
                        }
                        if (mExists != null && !(bool)mExists.Invoke(skillsDb, new object[] { id }))
                            continue;

                        validIds.Add(id);
                    }

                    // Atomically swap MasteryBySkillID so background AI readers never hit CollectionModified
                    Type dictType = s_fResumeMastery.FieldType;
                    if (dictType.IsAssignableFrom(typeof(Dictionary<string, bool>)))
                    {
                        Dictionary<string, bool> nd = new Dictionary<string, bool>(validIds.Count);
                        for (int k = 0; k < validIds.Count; k++) nd[validIds[k]] = true;
                        s_fResumeMastery.SetValue(resume, nd);
                    }
                    else
                    {
                        object nd = Activator.CreateInstance(dictType);
                        MethodInfo setItem = dictType.GetMethod("set_Item", ALL);
                        if (setItem != null)
                        {
                            for (int k = 0; k < validIds.Count; k++)
                                setItem.Invoke(nd, new object[] { validIds[k], true });
                        }
                        s_fResumeMastery.SetValue(resume, nd);
                    }

                    for (int k = 0; k < validIds.Count; k++)
                    {
                        try { s_mResumeMasterSkill.Invoke(resume, new object[] { validIds[k] }); } catch { }
                    }
                    okCount++;
                }
                catch { }
            }
            return string.Format(CultureInfo.InvariantCulture, "OK done:{0}/{1}", okCount, totalCount);
        }

        static string CmdDupeSkillList()
        {
            EnsureSkillReflection();
            if (s_tMinionResume == null || s_fResumeXp == null) return "ERR no-resume";
            IList minions = GetLiveMinions();
            if (minions == null || minions.Count == 0) return "ERR no-minions";

            int earned, cycle;
            float power;
            ReadSkillTuning(out earned, out cycle, out power);

            StringBuilder rows = new StringBuilder();
            int count = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                object resume = GetUnityComponent(mi, s_tMinionResume);
                if (!IsUnityAlive(resume)) continue;
                int instId = GetUnityInstanceId(resume);
                if (instId == 0) continue;
                string model;
                string name = GetDupeNameWithFallback(mi, out model);
                float xp = Convert.ToSingle(s_fResumeXp.GetValue(resume), CultureInfo.InvariantCulture);
                int pts = PointsFromXp(xp, earned, cycle, power);

                rows.Append('\n')
                    .Append(instId.ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(pts.ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append((model ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ')).Append('|')
                    .Append(name);
                count++;
            }
            return "OK dupes:" + count.ToString(CultureInfo.InvariantCulture) + rows.ToString();
        }

        static string CmdDupeSkillAdd(string arg)
        {
            EnsureSkillReflection();
            if (s_tMinionResume == null || s_fResumeXp == null) return "ERR no-resume";
            string[] a = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length != 2) return "ERR args";
            int targetId, add;
            if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out targetId) ||
                !int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out add) || add <= 0)
                return "ERR args";

            IList minions = GetLiveMinions();
            if (minions == null) return "ERR no-minions";

            object targetResume = null;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                object resume = GetUnityComponent(mi, s_tMinionResume);
                if (IsUnityAlive(resume) && GetUnityInstanceId(resume) == targetId)
                {
                    targetResume = resume;
                    break;
                }
            }
            if (targetResume == null) return "ERR not-found";

            int earned, cycle;
            float power;
            ReadSkillTuning(out earned, out cycle, out power);

            float xp = Convert.ToSingle(s_fResumeXp.GetValue(targetResume), CultureInfo.InvariantCulture);
            int pts = PointsFromXp(xp, earned, cycle, power);
            int np = Math.Min(pts + add, 50);
            if (np == pts) return "OK capped:50";

            float nxp = XpForPoints(np, earned, cycle, power) + 1f;
            s_fResumeXp.SetValue(targetResume, nxp);
            return "OK pts:" + np.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdMoraleAll(string arg)
        {
            EnsureAttrReflection();
            float floor = -1f;
            float.TryParse((arg ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out floor);
            object qol = CoreGetAttrQol(false);
            if (qol == null) return "ERR no-qol";

            int ok = 0;
            HashSet<object> processed = new HashSet<object>();
            IList minions = GetLiveMinions();
            if (minions != null)
            {
                for (int i = 0; i < minions.Count; i++)
                {
                    object mi = minions[i];
                    if (!IsUnityAlive(mi) || !processed.Add(mi)) continue;
                    if (CoreMoraleApplyOne(mi, qol, floor)) ok++;
                }
            }
            if (floor <= 0f)
            {
                for (int i = 0; i < s_moonoMoraleApplied.Count; i++)
                {
                    object prev = s_moonoMoraleApplied[i];
                    if (!IsUnityAlive(prev) || !processed.Add(prev)) continue;
                    if (CoreMoraleApplyOne(prev, qol, -1f)) ok++;
                }
                s_moonoMoraleApplied.Clear();
            }
            return "OK done:" + ok.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdCellSpawnCursor(string arg)
        {
            string[] a = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length != 3) return "ERR args";
            int hash;
            float mass, tempK;
            if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash) ||
                !float.TryParse(a[1], NumberStyles.Float, CultureInfo.InvariantCulture, out mass) ||
                !float.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out tempK))
                return "ERR args";

            int cell;
            if (!TryGetCursorCell(out cell)) return "ERR bad-cell";
            if (s_fElements == null || s_fGridElemIdx == null || s_mGridGetElemIdx == null) return "ERR grid";

            IList elems = s_fElements.GetValue(null) as IList;
            object idxerE = s_fGridElemIdx.GetValue(null);
            if (elems == null || idxerE == null) return "ERR grid";
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerE, new object[] { cell });
            if (idx >= elems.Count) return "ERR elem-idx";
            object curElem = elems[idx];
            int st = Convert.ToInt32(curElem.GetType().GetField("state", ALL).GetValue(curElem), CultureInfo.InvariantCulture) & 3;
            if (st == 3)
            {
                FieldInfo fnm = curElem.GetType().GetField("<name>k__BackingField", ALL);
                string curName = fnm != null ? (fnm.GetValue(curElem) as string) : null;
                if (string.IsNullOrEmpty(curName)) curName = "元素" + idx.ToString(CultureInfo.InvariantCulture);
                return "ERR solid|" + SanitizeFieldToken(curName);
            }

            return CmdCellSpawn(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3}", cell, hash, mass, tempK));
        }
    }
}
