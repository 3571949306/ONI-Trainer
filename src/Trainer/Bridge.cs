using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ONITrainer
{
    // Metadata resolved from the injected helper DLL (native Mono API only).
    public class MonoInfo
    {
        public ulong VtTech, VtSkill, VtResearchScreen;
        public int OffComplete, OffXp, OffMouse, OffIdentity, OffIdentityName, OffCurrentResearch, OffTech;
        public List<long> ResearchScreenObjects = new List<long>();
        public int OffElemId, OffElemIdx, OffElemMaxMass, OffElemName, OffElemState, OffElemTag;
        public int OffMoraleMod, OffMoraleVal;

        public long GridElemField, GridMassField, GridWidthField, GridCellCountField;
        public long PlayerField, ElementsField;
        public long EarnedField, CycleField, PowerField;

        public long ElemData, MassData, PlayerInstance, ElemList;
        public int Width, CellCount, Earned, Cycle, ElemCount;
        public float Power;

        public List<long> TechObjects = new List<long>();
        public List<long> SkillObjects = new List<long>();
    }

    public enum GameRuntimeKind
    {
        None = 0,
        Mono = 1,
        CoreClr = 2
    }

    public sealed class GameProcessInfo
    {
        public int Pid;
        public GameRuntimeKind Runtime;
        public bool ProcessFound;
        public bool IsLauncherOnly;
        public bool IsSandboxed;
        public bool AccessDenied;
    }

    // 桥接能力握手（CAPS 命令）解析结果
    public sealed class BridgeCapabilities
    {
        public int Proto;
        public bool QueueReady;
        public bool HookReady;
        public bool HelperReady;
        public bool InSave;
        public string Runtime = "";
        public string[] Features = new string[0];
        public string Raw = "";

        public static BridgeCapabilities Parse(string resp)
        {
            BridgeCapabilities caps = new BridgeCapabilities();
            caps.Raw = resp ?? "";
            if (string.IsNullOrEmpty(resp) || !resp.StartsWith("OK", StringComparison.Ordinal))
                return caps;
            string body = resp.Length > 2 ? resp.Substring(2).Trim() : "";
            string[] parts = body.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = parts[i].Substring(0, colon).Trim();
                string v = parts[i].Substring(colon + 1).Trim();
                int iv;
                if (string.Equals(k, "proto", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) caps.Proto = iv;
                }
                else if (string.Equals(k, "queue", StringComparison.OrdinalIgnoreCase)) caps.QueueReady = v == "1";
                else if (string.Equals(k, "hook", StringComparison.OrdinalIgnoreCase)) caps.HookReady = v == "1";
                else if (string.Equals(k, "helper", StringComparison.OrdinalIgnoreCase)) caps.HelperReady = v == "1";
                else if (string.Equals(k, "save", StringComparison.OrdinalIgnoreCase)) caps.InSave = v == "1";
                else if (string.Equals(k, "runtime", StringComparison.OrdinalIgnoreCase)) caps.Runtime = v;
                else if (string.Equals(k, "features", StringComparison.OrdinalIgnoreCase))
                {
                    caps.Features = v.Length == 0
                        ? new string[0]
                        : v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                }
            }
            return caps;
        }
    }

    // 科技目录条目（TECHLIST 返回）
    public sealed class TechEntry
    {
        public string Id = "";
        public string Required = "";
        public bool InQueue;
    }

    public class Bridge
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, UIntPtr size, out UIntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateRemoteThread(IntPtr h, IntPtr sa, UIntPtr stack, IntPtr start, IntPtr arg, uint flags, out uint tid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, UIntPtr size, uint type);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr CreateFileA(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern bool WaitNamedPipeA(string name, uint timeoutMs);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetNamedPipeHandleState(IntPtr h, ref uint mode, IntPtr maxCollection, IntPtr collectTimeout);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, IntPtr buf, uint n, out uint written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, uint n, out uint read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out uint transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CancelIoEx(IntPtr h, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateEventA(IntPtr sa, bool manualReset, bool initialState, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ResetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Module32FirstW(IntPtr snap, ref MODULEENTRY32W me);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Module32NextW(IntPtr snap, ref MODULEENTRY32W me);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr proc, uint desiredAccess, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int retLen);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MODULEENTRY32W
        {
            public uint dwSize;
            public uint th32ModuleID;
            public uint th32ProcessID;
            public uint GlblcntUsage;
            public uint ProccntUsage;
            public IntPtr modBaseAddr;
            public uint modBaseSize;
            public IntPtr hModule;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szModule;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExePath;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern int GetShortPathNameW(string lpszLongPath, StringBuilder lpszShortPath, int cchBuffer);

        const uint TH32CS_SNAPMODULE = 0x00000008;
        const uint TH32CS_SNAPMODULE32 = 0x00000010;
        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        const uint PIPE_READMODE_MESSAGE = 0x00000002;
        const int ERROR_IO_PENDING = 997;
        const int ERROR_PIPE_BUSY = 231;
        const int ERROR_MORE_DATA = 234;
        static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        readonly object _ioLock = new object();
        string _name;
        bool _helperLoaded;
        public bool IsCoreClr { get; private set; }

        public static string RuntimeDir
        {
            get
            {
                string dir = Path.Combine(Path.GetTempPath(), "ONITrainer");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string EnsureBridgeDll(out string err)
        {
            err = null;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("ONIBridge.dll"))
                {
                    if (s != null)
                    {
                        byte[] data;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            data = ms.ToArray();
                        }
                        string hash8;
                        using (SHA256 sha = SHA256.Create())
                        {
                            byte[] h = sha.ComputeHash(data);
                            StringBuilder sb = new StringBuilder(8);
                            for (int i = 0; i < 4; i++) sb.Append(h[i].ToString("x2"));
                            hash8 = sb.ToString();
                        }
                        string dir = RuntimeDir;
                        string dst = Path.Combine(dir, "ONIBridge_" + hash8 + ".dll");
                        if (!File.Exists(dst) || new FileInfo(dst).Length != data.Length)
                            File.WriteAllBytes(dst, data);
                        try
                        {
                            foreach (string old in Directory.GetFiles(dir, "ONIBridge_*.dll"))
                            {
                                if (!string.Equals(old, dst, StringComparison.OrdinalIgnoreCase))
                                    try { File.Delete(old); } catch { }
                            }
                        }
                        catch { }
                        return dst;
                    }
                }
                string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ONIBridge.dll");
                if (File.Exists(local)) return local;
                err = "缺少内部组件 ONIBridge.dll";
                return null;
            }
            catch (Exception e)
            {
                err = "解压内部组件失败：" + e.Message;
                return null;
            }
        }

        public static string EnsurePreviewHelperDll(out string err)
        {
            return EnsureEmbeddedDll("ONIPreviewHelper.dll", "ONIPreviewHelper_", "缺少内置预览组件 ONIPreviewHelper.dll", out err);
        }

        static string EnsureEmbeddedDll(string resourceName, string filePrefix, string missingMsg, out string err)
        {
            err = null;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        byte[] data;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            data = ms.ToArray();
                        }
                        string hash8;
                        using (SHA256 sha = SHA256.Create())
                        {
                            byte[] h = sha.ComputeHash(data);
                            StringBuilder sb = new StringBuilder(8);
                            for (int i = 0; i < 4; i++) sb.Append(h[i].ToString("x2"));
                            hash8 = sb.ToString();
                        }
                        string dir = RuntimeDir;
                        string dst = Path.Combine(dir, filePrefix + hash8 + ".dll");
                        if (!File.Exists(dst) || new FileInfo(dst).Length != data.Length)
                            File.WriteAllBytes(dst, data);
                        try
                        {
                            foreach (string old in Directory.GetFiles(dir, filePrefix + "*.dll"))
                            {
                                if (!string.Equals(old, dst, StringComparison.OrdinalIgnoreCase))
                                    try { File.Delete(old); } catch { }
                            }
                        }
                        catch { }
                        return dst;
                    }
                }
                string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, resourceName);
                if (File.Exists(local)) return local;
                err = missingMsg;
                return null;
            }
            catch (Exception e)
            {
                err = "释放组件失败：" + e.Message;
                return null;
            }
        }

        static bool IsProcessAppContainer(int pid)
        {
            if (pid <= 0) return false;
            IntPtr hProc = IntPtr.Zero;
            IntPtr hTok = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
                if (hProc == IntPtr.Zero) return false;
                if (!OpenProcessToken(hProc, 0x0008 /* TOKEN_QUERY */, out hTok)) return false;
                int isAppContainer;
                int retLen;
                if (!GetTokenInformation(hTok, 29 /* TokenIsAppContainer */, out isAppContainer, 4, out retLen))
                    return false;
                return isAppContainer != 0;
            }
            catch { return false; }
            finally
            {
                if (hTok != IntPtr.Zero) CloseHandle(hTok);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        static bool ScanProcessModules(
            int pid,
            out bool hasMono,
            out bool hasCoreClr,
            out bool hasHostfxr,
            out bool hasMoonoGameNative,
            out bool hasSdl3,
            out bool accessDenied)
        {
            hasMono = false;
            hasCoreClr = false;
            hasHostfxr = false;
            hasMoonoGameNative = false;
            hasSdl3 = false;
            accessDenied = false;
            if (pid <= 0) return false;

            IntPtr snap = INVALID_HANDLE_VALUE;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
                if (snap != INVALID_HANDLE_VALUE && snap != IntPtr.Zero) break;
                int err = Marshal.GetLastWin32Error();
                if (err == 5) { accessDenied = true; return false; }
                if (err == 24) { Thread.Sleep(15); continue; } // ERROR_BAD_LENGTH during process init
                return false;
            }
            if (snap == INVALID_HANDLE_VALUE || snap == IntPtr.Zero) return false;

            try
            {
                MODULEENTRY32W me = new MODULEENTRY32W();
                me.dwSize = (uint)Marshal.SizeOf(typeof(MODULEENTRY32W));
                if (!Module32FirstW(snap, ref me)) return false;
                do
                {
                    string mod = me.szModule ?? "";
                    if (string.Equals(mod, "mono-2.0-bdwgc.dll", StringComparison.OrdinalIgnoreCase))
                        hasMono = true;
                    else if (string.Equals(mod, "coreclr.dll", StringComparison.OrdinalIgnoreCase))
                        hasCoreClr = true;
                    else if (string.Equals(mod, "hostfxr.dll", StringComparison.OrdinalIgnoreCase))
                        hasHostfxr = true;
                    else if (string.Equals(mod, "glfw3.dll", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(mod, "SimDLL.dll", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(mod, "fmodstudio.dll", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(mod, "moono_steam_api64.dll", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(mod, "steam_api64.dll", StringComparison.OrdinalIgnoreCase))
                        hasMoonoGameNative = true;
                    else if (string.Equals(mod, "SDL3.dll", StringComparison.OrdinalIgnoreCase))
                        hasSdl3 = true;
                }
                while (Module32NextW(snap, ref me));
                return true;
            }
            catch { return false; }
            finally { CloseHandle(snap); }
        }

        public static bool HasMonoModule(int pid)
        {
            bool hasMono, hasCoreClr, hasHostfxr, hasMoonoGameNative, hasSdl3, accessDenied;
            if (!ScanProcessModules(pid, out hasMono, out hasCoreClr, out hasHostfxr, out hasMoonoGameNative, out hasSdl3, out accessDenied))
                return false;
            return hasMono;
        }

        public static GameProcessInfo FindGameProcess()
        {
            GameProcessInfo info = new GameProcessInfo();
            Process[] oniProcs = null;
            try
            {
                oniProcs = Process.GetProcessesByName("OxygenNotIncluded");
                if (oniProcs.Length > 0)
                {
                    for (int i = 0; i < oniProcs.Length; i++)
                    {
                        int pid = oniProcs[i].Id;
                        bool hasMono, hasCoreClr, hasHostfxr, hasMoonoGameNative, hasSdl3, accessDenied;
                        ScanProcessModules(pid, out hasMono, out hasCoreClr, out hasHostfxr, out hasMoonoGameNative, out hasSdl3, out accessDenied);
                        if (hasMono)
                        {
                            info.Pid = pid;
                            info.Runtime = GameRuntimeKind.Mono;
                            info.ProcessFound = true;
                            return info;
                        }
                        if (accessDenied && info.Pid == 0)
                        {
                            info.Pid = pid;
                            info.ProcessFound = true;
                            info.AccessDenied = true;
                        }
                        else if (info.Pid == 0)
                        {
                            info.Pid = pid;
                            info.ProcessFound = true;
                        }
                    }
                    return info;
                }
            }
            catch { }
            finally
            {
                if (oniProcs != null)
                {
                    for (int i = 0; i < oniProcs.Length; i++)
                        try { oniProcs[i].Dispose(); } catch { }
                }
            }

            Process[] moonoProcs = null;
            try
            {
                moonoProcs = Process.GetProcessesByName("OniMoono");
                if (moonoProcs.Length == 0) return info;

                int startingPid = 0;
                int launcherPid = 0;
                int sandboxPid = 0;
                int deniedPid = 0;

                for (int i = 0; i < moonoProcs.Length; i++)
                {
                    int pid = moonoProcs[i].Id;
                    bool sandboxed = IsProcessAppContainer(pid);
                    bool hasMono, hasCoreClr, hasHostfxr, hasMoonoGameNative, hasSdl3, accessDenied;
                    ScanProcessModules(pid, out hasMono, out hasCoreClr, out hasHostfxr, out hasMoonoGameNative, out hasSdl3, out accessDenied);

                    // Ignore helper processes like --crash-watch (no CoreCLR/hostfxr and not sandboxed)
                    if (!hasCoreClr && !hasHostfxr && !sandboxed && !accessDenied)
                        continue;

                    if (sandboxed)
                    {
                        if (sandboxPid == 0) sandboxPid = pid;
                        continue;
                    }
                    if (accessDenied)
                    {
                        if (deniedPid == 0) deniedPid = pid;
                        continue;
                    }
                    if (hasCoreClr && hasHostfxr && hasMoonoGameNative && !hasSdl3)
                    {
                        info.Pid = pid;
                        info.Runtime = GameRuntimeKind.CoreClr;
                        info.ProcessFound = true;
                        return info;
                    }
                    if (hasSdl3)
                    {
                        if (launcherPid == 0) launcherPid = pid;
                    }
                    else if (hasCoreClr || hasHostfxr)
                    {
                        if (startingPid == 0) startingPid = pid;
                    }
                }

                if (sandboxPid != 0)
                {
                    info.Pid = sandboxPid;
                    info.ProcessFound = true;
                    info.IsSandboxed = true;
                    return info;
                }
                if (startingPid != 0)
                {
                    info.Pid = startingPid;
                    info.ProcessFound = true;
                    return info;
                }
                if (deniedPid != 0)
                {
                    info.Pid = deniedPid;
                    info.ProcessFound = true;
                    info.AccessDenied = true;
                    return info;
                }
                if (launcherPid != 0)
                {
                    info.Pid = launcherPid;
                    info.ProcessFound = true;
                    info.IsLauncherOnly = true;
                    return info;
                }
            }
            catch { }
            finally
            {
                if (moonoProcs != null)
                {
                    for (int i = 0; i < moonoProcs.Length; i++)
                        try { moonoProcs[i].Dispose(); } catch { }
                }
            }
            return info;
        }

        public static bool IsProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    return !p.HasExited;
            }
            catch { return false; }
        }

        public bool QuerySaveState(out bool inSave, out long gamePtr, out int width, out int height)
        {
            bool busy;
            return QuerySaveState(out inSave, out gamePtr, out width, out height, out busy);
        }

        public bool QuerySaveState(out bool inSave, out long gamePtr, out int width, out int height, out bool busy)
        {
            inSave = false; gamePtr = 0; width = 0; height = 0; busy = false;
            string r = Cmd("SAVESTATE", 400, 1000);
            if (r == "ERR busy") { busy = true; return true; }
            if (string.IsNullOrEmpty(r) || !r.StartsWith("OK")) return false;
            if (!r.StartsWith("OK insave")) return true;
            Match mg = Regex.Match(r, @"game:([0-9a-fA-F]+)");
            Match mw = Regex.Match(r, @"w:(\d+)");
            Match mh = Regex.Match(r, @"h:(\d+)");
            if (mg.Success) long.TryParse(mg.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out gamePtr);
            if (mw.Success) int.TryParse(mw.Groups[1].Value, out width);
            if (mh.Success) int.TryParse(mh.Groups[1].Value, out height);
            inSave = (gamePtr != 0 && width > 0);
            return true;
        }

        static string ToShortPath(string path)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int len = GetShortPathNameW(path, sb, sb.Capacity);
                if (len > 0 && len < sb.Capacity) return sb.ToString();
            }
            catch { }
            return path;
        }

        static string ToSafeMonoPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            bool hasNonAscii = false;
            for (int i = 0; i < path.Length; i++)
            {
                if (path[i] > 127) { hasNonAscii = true; break; }
            }
            if (!hasNonAscii) return path;
            string dir = Path.GetDirectoryName(path);
            string fn = Path.GetFileName(path);
            if (string.IsNullOrEmpty(dir)) return path;
            string sdir = ToShortPath(dir);
            return string.IsNullOrEmpty(fn) ? sdir : Path.Combine(sdir, fn);
        }

        public bool EnsureHelperLoaded(out string err)
        {
            err = null;
            if (_helperLoaded) return true;
            string path = EnsurePreviewHelperDll(out err);
            if (string.IsNullOrEmpty(path)) return false;
            string req;
            if (IsCoreClr)
            {
                string asmName = AssemblyName.GetAssemblyName(path).Name;
                req = "LOADHELPER " + path + "|" + asmName;
            }
            else
            {
                req = "LOADHELPER " + ToSafeMonoPath(path);
            }
            string resp = Cmd(req, 2500, 12000);
            if (resp != null && resp.StartsWith("OK"))
            {
                _helperLoaded = true;
                return true;
            }
            err = "加载地图预览模块失败：" + (resp ?? "无响应");
            return false;
        }

        public sealed class BatchPoiScreenResult
        {
            public int MatchedSeed;
            public int CheckedCount;
            public int SkippedBadSeeds;
            public bool FallbackNeeded;
        }

        public BatchPoiScreenResult ScreenPoiBatch(
            string clusterFilePath,
            int worldIndex,
            string activeDlcCsv,
            string storyTraitCsv,
            string mixingCsv,
            List<PoiFilterRule> rules,
            int[] seeds,
            int seedCount,
            out string err,
            Action<string> onBatchRecordFile = null)
        {
            err = null;
            BatchPoiScreenResult res = new BatchPoiScreenResult();
            if (!EnsureHelperLoaded(out err)) return res;
            if (rules == null || rules.Count == 0 || seeds == null || seedCount <= 0)
            {
                res.FallbackNeeded = true;
                return res;
            }

            StringBuilder rsb = new StringBuilder();
            for (int i = 0; i < rules.Count; i++)
            {
                PoiFilterRule r = rules[i];
                if (i > 0) rsb.Append(';');
                rsb.Append(r.PrefabId ?? "").Append('~')
                   .Append(r.CompareAtMost ? '1' : '0').Append('~')
                   .Append(r.MinCount).Append('~')
                   .Append(r.MaxDist).Append('~')
                   .Append(r.MinYieldGps.ToString(CultureInfo.InvariantCulture)).Append('~')
                   .Append(r.MinGrade);
            }

            StringBuilder ssb = new StringBuilder();
            int nSeeds = Math.Min(seedCount, seeds.Length);
            for (int i = 0; i < nSeeds; i++)
            {
                if (i > 0) ssb.Append(',');
                ssb.Append(seeds[i].ToString(CultureInfo.InvariantCulture));
            }

            string recPath = "";
            if (onBatchRecordFile != null)
            {
                string recName = "brec_" + Guid.NewGuid().ToString("N") + ".tsv";
                string safeDir = ToShortPath(RuntimeDir);
                recPath = Path.Combine(string.IsNullOrEmpty(safeDir) ? RuntimeDir : safeDir, recName);
            }

            try
            {
                string req = string.Format(CultureInfo.InvariantCulture,
                    "PREVIEW {0}|0|{1}|{2}|{3}|BATCHPOI|{4}|{5}|{6}|{7}",
                    clusterFilePath ?? "",
                    worldIndex,
                    activeDlcCsv ?? "",
                    storyTraitCsv ?? "",
                    mixingCsv ?? "",
                    rsb.ToString(),
                    ssb.ToString(),
                    recPath);

                string resp = Cmd(req, 15000, 60000);
                if (!string.IsNullOrEmpty(recPath) && File.Exists(recPath))
                {
                    try { onBatchRecordFile(recPath); } catch { }
                }
                if (string.IsNullOrEmpty(resp))
                {
                    err = "游戏进程未响应批量筛选请求";
                    return res;
                }

            if (resp.StartsWith("OK bmatch:", StringComparison.Ordinal) ||
                resp.StartsWith("OK bmiss:", StringComparison.Ordinal))
            {
                int colon = resp.IndexOf(':');
                string[] f = resp.Substring(colon + 1).Split('|');
                if (f.Length >= 3)
                {
                    int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out res.MatchedSeed);
                    int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out res.CheckedCount);
                    int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out res.SkippedBadSeeds);
                }
                return res;
            }

            string cleanResp = resp.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleanResp.IndexOf("batch-fallback", StringComparison.OrdinalIgnoreCase) >= 0 ||
                cleanResp.IndexOf("bad-seed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res.FallbackNeeded = true;
                return res;
            }
            if (cleanResp.Contains("in-save"))
                err = "存档内无法执行极速批量筛选，将自动切换兼容模式。";
            else if (cleanResp.Contains("gen-offline:") || cleanResp.Contains("render-offline:"))
                err = "该批种子地形生成失败：" + cleanResp;
            else
                err = "地图生成失败：" + cleanResp;
                return res;
            }
            finally
            {
                if (!string.IsNullOrEmpty(recPath))
                {
                    try { if (File.Exists(recPath)) File.Delete(recPath); } catch { }
                }
            }
        }

        public StarmapData GenerateStarmap(
            string clusterFilePath,
            int seed,
            string activeDlcCsv,
            string storyTraitCsv,
            string mixingCsv,
            out string err)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return null;
            string fileName = "starmap_" + Guid.NewGuid().ToString("N") + ".txt";
            string outPath = Path.Combine(RuntimeDir, fileName);
            string safeOut = ToShortPath(RuntimeDir);
            if (!string.IsNullOrEmpty(safeOut)) outPath = Path.Combine(safeOut, fileName);
            try
            {
                string req = string.Format(CultureInfo.InvariantCulture,
                    "STARMAP {0}|{1}|{2}|{3}|{4}|{5}",
                    clusterFilePath ?? "", seed, activeDlcCsv ?? "", storyTraitCsv ?? "", mixingCsv ?? "", outPath);
                string resp = Cmd(req, 15000, 60000);
                if (string.IsNullOrEmpty(resp)) { err = "游戏进程未响应星图请求"; return null; }
                if (!resp.StartsWith("OK", StringComparison.Ordinal))
                {
                    err = resp.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    return null;
                }
                if (!File.Exists(outPath)) { err = "未找到生成的星图文件"; return null; }
                return StarmapData.LoadFromFile(outPath);
            }
            catch (Exception ex)
            {
                err = "读取星图数据失败：" + ex.Message;
                return null;
            }
            finally
            {
                try { if (File.Exists(outPath)) File.Delete(outPath); } catch { }
            }
        }

        public MapPreviewData GenerateMapPreview(
            string clusterFilePath,
            int seed,
            int worldIndex,
            string activeDlcCsv,
            string storyTraitCsv,
            out string err)
        {
            return GenerateMapPreview(clusterFilePath, seed, worldIndex, activeDlcCsv, storyTraitCsv, "", out err);
        }

        public MapPreviewData GenerateMapPreview(
            string clusterFilePath,
            int seed,
            int worldIndex,
            string activeDlcCsv,
            string storyTraitCsv,
            string mixingCsv,
            out string err)
        {
            return GenerateMapPreviewInternal(clusterFilePath, seed, worldIndex, activeDlcCsv, storyTraitCsv, mixingCsv, false, out err);
        }

        public MapPreviewData GenerateFastPoiPreview(
            string clusterFilePath,
            int seed,
            int worldIndex,
            string activeDlcCsv,
            string storyTraitCsv,
            string mixingCsv,
            out string err)
        {
            return GenerateMapPreviewInternal(clusterFilePath, seed, worldIndex, activeDlcCsv, storyTraitCsv, mixingCsv, true, out err);
        }

        MapPreviewData GenerateMapPreviewInternal(
            string clusterFilePath,
            int seed,
            int worldIndex,
            string activeDlcCsv,
            string storyTraitCsv,
            string mixingCsv,
            bool fastPoi,
            out string err)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return null;

            string fileName = "preview_" + Guid.NewGuid().ToString("N") + ".bin";
            string outPath = Path.Combine(RuntimeDir, fileName);
            string safeOut = ToShortPath(RuntimeDir);
            if (!string.IsNullOrEmpty(safeOut))
                outPath = Path.Combine(safeOut, fileName);

            try
            {
                string req = string.Format(CultureInfo.InvariantCulture,
                    fastPoi ? "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}|FASTPOI" : "PREVIEW {0}|{1}|{2}|{3}|{4}|{5}|{6}",
                    clusterFilePath ?? "",
                    seed,
                    worldIndex,
                    activeDlcCsv ?? "",
                    storyTraitCsv ?? "",
                    outPath,
                    mixingCsv ?? "");

                string resp = Cmd(req, 15000, 50000);
                if (string.IsNullOrEmpty(resp))
                {
                    err = "游戏进程未响应地图预览请求";
                    return null;
                }
                if (!resp.StartsWith("OK"))
                {
                    string cleanResp = resp.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (cleanResp.Contains("in-save"))
                        err = "存档内生成地图预览未能完成，请重试或返回主菜单再试。";
                    else if (cleanResp.Contains("no-hook"))
                        err = "游戏连接尚未就绪，请稍等 1 秒后重试。";
                    else if (cleanResp.Contains("gen-offline:") || cleanResp.Contains("render-offline:"))
                        err = "该种子地形生成失败（多特质冲突导致游戏坏种子）：" + cleanResp;
                    else
                        err = "地图生成失败：" + cleanResp;
                    return null;
                }
                if (!File.Exists(outPath))
                {
                    err = "未找到生成的预览数据文件";
                    return null;
                }
                return MapPreviewData.LoadFromFile(outPath);
            }
            catch (Exception ex)
            {
                err = "读取地图预览数据失败：" + ex.Message;
                return null;
            }
            finally
            {
                try { if (File.Exists(outPath)) File.Delete(outPath); }
                catch { }
            }
        }

        public string RunMenuCmd(string payload, out string err)
        {
            return RunMenuCmd(payload, out err, 12000);
        }

        public string RunMenuCmd(string payload, out string err, int timeoutMs)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return null;
            string resp = Cmd("MENUCMD " + (payload ?? ""), 3000, timeoutMs);
            if (string.IsNullOrEmpty(resp)) { err = "游戏进程未响应"; return null; }
            if (resp == "OK") return "";
            if (resp.StartsWith("OK ") || resp.StartsWith("OK:")) return resp.Substring(3);
            err = resp;
            return null;
        }

        public string RunHelperCmd(string payload, out string err)
        {
            return RunHelperCmd(payload, out err, 6000);
        }

        public string RunHelperCmd(string payload, out string err, int timeoutMs)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return null;
            string resp = Cmd("HELPERCMD " + (payload ?? ""), 2500, timeoutMs);
            if (string.IsNullOrEmpty(resp)) { err = "游戏进程未响应"; return null; }
            if (resp == "OK") return "";
            if (resp.StartsWith("OK ") || resp.StartsWith("OK:")) return resp.Substring(3);
            err = resp;
            return null;
        }

        // 读取科技目录（Db.Get().Techs.resources，纯字段读取）
        public List<TechEntry> TechList(out string err)
        {
            err = null;
            string resp = Cmd("TECHLIST", 900, 5000);
            if (string.IsNullOrEmpty(resp)) { err = "游戏进程未响应"; return null; }
            if (!resp.StartsWith("OK", StringComparison.Ordinal)) { err = resp; return null; }
            List<TechEntry> list = new List<TechEntry>();
            string[] lines = resp.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split('\t');
                if (p.Length < 1 || p[0].Trim().Length == 0) continue;
                TechEntry e = new TechEntry();
                e.Id = p[0].Trim();
                if (p.Length > 1) e.Required = p[1].Trim();
                list.Add(e);
            }
            return list;
        }

        // 按 Id 把科技加入游戏原生研究队列（AddTechToQueue）
        public bool QueueTech(string techId, out string err)
        {
            err = null;
            string resp = Cmd("QUEUETECHID " + (techId ?? ""), 900, 4000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.Ordinal)) return true;
            err = string.IsNullOrEmpty(resp) ? "游戏进程未响应" : resp;
            return false;
        }

        // 喷泉实时追踪（GEYSERTRACK，经 Helper 主线程）：instId=0 表示取镜头中心 radius 格内最近喷泉
        public string GeyserTrack(int instId, float radiusCells, out string err)
        {
            return RunHelperCmd(string.Format(CultureInfo.InvariantCulture, "GEYSERTRACK {0} {1:0.##}",
                instId, radiusCells), out err, 6500);
        }

        // 喷泉实时追踪（按屏幕尺寸比例半径，例如 0.30 = 距屏幕中心 30% 范围内）
        public string GeyserTrackScreen(int instId, float screenRadiusFrac, out string err)
        {
            return RunHelperCmd(string.Format(CultureInfo.InvariantCulture, "GEYSERTRACK {0} SCREEN:{1:0.##}",
                instId, screenRadiusFrac), out err, 6500);
        }

        public bool SetSurvivalMask(int mask, out string err)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return false;
            string resp = Cmd("SURVIVAL " + mask, 2000, 4000);
            if (resp != null && resp.StartsWith("OK")) return true;
            err = resp ?? "未响应";
            return false;
        }

        public bool SetPrintPodLock(bool enabled, out string err)
        {
            err = null;
            if (!EnsureHelperLoaded(out err)) return false;
            string resp = Cmd("PRINTPODLOCK " + (enabled ? "1" : "0"), 1000, 2500);
            if (resp != null && resp.StartsWith("OK")) return true;
            err = resp ?? "未响应";
            return false;
        }

        bool Ping()
        {
            string pong = Cmd("PING", 400, 1200);
            if (pong == null || !pong.StartsWith("OK")) return false;
            if (pong.IndexOf("coreclr", StringComparison.OrdinalIgnoreCase) >= 0)
                IsCoreClr = true;
            return true;
        }

        static bool WaitPing(Bridge b, int attempts, int delayMs)
        {
            for (int i = 0; i < attempts; i++)
            {
                if (b.Ping()) return true;
                Thread.Sleep(delayMs);
            }
            return false;
        }

        static IntPtr FindLoadedModuleBase(int pid, string moduleFileName)
        {
            if (pid <= 0 || string.IsNullOrEmpty(moduleFileName)) return IntPtr.Zero;
            IntPtr snap = INVALID_HANDLE_VALUE;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
                if (snap != INVALID_HANDLE_VALUE && snap != IntPtr.Zero) break;
                int err = Marshal.GetLastWin32Error();
                if (err == 5) return IntPtr.Zero;
                if (err == 24) { Thread.Sleep(15); continue; }
                return IntPtr.Zero;
            }
            if (snap == INVALID_HANDLE_VALUE || snap == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                MODULEENTRY32W me = new MODULEENTRY32W();
                me.dwSize = (uint)Marshal.SizeOf(typeof(MODULEENTRY32W));
                if (!Module32FirstW(snap, ref me)) return IntPtr.Zero;
                do
                {
                    if (string.Equals(me.szModule ?? "", moduleFileName, StringComparison.OrdinalIgnoreCase))
                        return me.modBaseAddr;
                }
                while (Module32NextW(snap, ref me));
            }
            catch { }
            finally { CloseHandle(snap); }
            return IntPtr.Zero;
        }

        static string PipeNameForBase(int pid, IntPtr modBase)
        {
            ulong addr = unchecked((ulong)modBase.ToInt64());
            return "oni_trainer_" + pid.ToString(CultureInfo.InvariantCulture) + "_" + addr.ToString("x", CultureInfo.InvariantCulture);
        }

        static bool PipeExists(string pipeName)
        {
            if (string.IsNullOrEmpty(pipeName)) return false;
            try
            {
                foreach (string f in Directory.GetFiles(@"\\.\pipe\"))
                {
                    if (string.Equals(Path.GetFileName(f), pipeName, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static Bridge Connect(int pid, string dllPath, out string err)
        {
            err = null;
            string dllDir = string.IsNullOrEmpty(dllPath) ? RuntimeDir : Path.GetDirectoryName(dllPath);
            string dllName = string.IsNullOrEmpty(dllPath) ? null : Path.GetFileName(dllPath);
            string pipe = null;
            string skipPipe = null;

            if (!string.IsNullOrEmpty(dllName))
            {
                IntPtr ownBase = FindLoadedModuleBase(pid, dllName);
                if (ownBase != IntPtr.Zero)
                {
                    string ownPipe = PipeNameForBase(pid, ownBase);
                    for (int i = 0; i < 50; i++)
                    {
                        if (!IsProcessAlive(pid)) { err = "游戏进程已退出"; return null; }
                        if (PipeExists(ownPipe)) { pipe = ownPipe; break; }
                        Thread.Sleep(200);
                    }
                    if (pipe == null) { err = "未能连接到游戏（可能被安全软件拦截）"; return null; }
                    Bridge own = new Bridge { _name = pipe };
                    if (!WaitPing(own, 20, 250)) { err = "游戏连接无响应"; return null; }
                    return own;
                }
            }

            string oldPipe = FindPipe(pid, dllDir, null);
            if (oldPipe != null)
            {
                Bridge old = new Bridge { _name = oldPipe };
                if (WaitPing(old, 6, 200))
                {
                    string capsResp = old.Cmd("CAPS", 600, 1500);
                    BridgeCapabilities caps = BridgeCapabilities.Parse(capsResp);
                    if (caps.HookReady) return old;
                }
                skipPipe = oldPipe;
            }

            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                err = "缺少内部组件 ONIBridge.dll";
                return null;
            }
            if (!Inject(pid, dllPath, out err)) return null;

            for (int i = 0; i < 50 && pipe == null; i++)
            {
                if (!IsProcessAlive(pid)) { err = "游戏进程已退出"; return null; }
                Thread.Sleep(200);
                if (!string.IsNullOrEmpty(dllName))
                {
                    IntPtr newBase = FindLoadedModuleBase(pid, dllName);
                    if (newBase != IntPtr.Zero)
                    {
                        string newPipe = PipeNameForBase(pid, newBase);
                        if (PipeExists(newPipe)) pipe = newPipe;
                    }
                }
                if (pipe == null) pipe = FindPipe(pid, dllDir, skipPipe);
            }
            if (pipe == null) { err = "未能连接到游戏（可能被安全软件拦截）"; return null; }

            Bridge b = new Bridge { _name = pipe };
            if (!WaitPing(b, 20, 250))
            {
                err = "游戏连接无响应";
                return null;
            }
            return b;
        }

        static string FindPipe(int pid, string dllDir, string excludePipe)
        {
            string prefix = "oni_trainer_" + pid + "_";
            // Prefer live kernel pipe directory first (never stale).
            try
            {
                string best = null;
                foreach (string f in Directory.GetFiles(@"\\.\pipe\"))
                {
                    string n = Path.GetFileName(f);
                    if (n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(excludePipe) && string.Equals(n, excludePipe, StringComparison.OrdinalIgnoreCase))
                            continue;
                        best = n;
                    }
                }
                if (best != null) return best;
            }
            catch { }
            // Fallback to bridge.log beside extracted DLL or EXE.
            string[] dirs = { dllDir, AppDomain.CurrentDomain.BaseDirectory };
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                try
                {
                    string log = Path.Combine(d, "bridge.log");
                    if (!File.Exists(log)) continue;
                    string last = null;
                    foreach (string line in File.ReadAllLines(log))
                        if (line.Contains("pipe:")) last = line.Substring(line.IndexOf("pipe:") + 5).Trim();
                    if (!string.IsNullOrEmpty(last) && last.StartsWith(@"\\.\pipe\"))
                    {
                        string n = last.Substring(9);
                        if (n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            if (!string.IsNullOrEmpty(excludePipe) && string.Equals(n, excludePipe, StringComparison.OrdinalIgnoreCase))
                                continue;
                            return n;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        static bool Inject(int pid, string dll, out string err)
        {
            err = null;
            IntPtr h = OpenProcess(0x1F0FFF, false, pid);
            if (h == IntPtr.Zero)
            {
                err = "打开游戏进程失败，请尝试右键以管理员身份运行";
                return false;
            }
            // Use Unicode LoadLibraryW so Chinese / non-ASCII Windows usernames & paths work on any PC.
            byte[] path = Encoding.Unicode.GetBytes(dll + "\0");
            IntPtr mem = VirtualAllocEx(h, IntPtr.Zero, (UIntPtr)path.Length, 0x3000, 0x04);
            if (mem == IntPtr.Zero)
            {
                err = "内存分配失败（错误码 " + Marshal.GetLastWin32Error() + "）";
                CloseHandle(h);
                return false;
            }
            UIntPtr written;
            if (!WriteProcessMemory(h, mem, path, (UIntPtr)path.Length, out written))
            {
                err = "写入组件路径失败（错误码 " + Marshal.GetLastWin32Error() + "）";
                VirtualFreeEx(h, mem, UIntPtr.Zero, 0x8000);
                CloseHandle(h);
                return false;
            }
            IntPtr k32 = GetModuleHandle("kernel32.dll");
            IntPtr load = GetProcAddress(k32, "LoadLibraryW");
            uint tid;
            IntPtr th = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, load, mem, 0, out tid);
            if (th == IntPtr.Zero)
            {
                err = "加载组件失败（错误码 " + Marshal.GetLastWin32Error() + "，可能被安全软件拦截）";
                VirtualFreeEx(h, mem, UIntPtr.Zero, 0x8000);
                CloseHandle(h);
                return false;
            }
            WaitForSingleObject(th, 15000);
            CloseHandle(th);
            VirtualFreeEx(h, mem, UIntPtr.Zero, 0x8000);
            CloseHandle(h);
            return true;
        }

        static bool OverlappedIo(IntPtr hPipe, IntPtr hEvent, IntPtr ovPtr, bool isWrite, byte[] buf, int len, int timeoutMs, out uint transferred)
        {
            transferred = 0;
            ResetEvent(hEvent);
            NativeOverlapped ov = new NativeOverlapped { EventHandle = hEvent };
            Marshal.StructureToPtr(ov, ovPtr, false);

            GCHandle pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = pin.AddrOfPinnedObject();
                uint syncBytes;
                bool ok = isWrite
                    ? WriteFile(hPipe, ptr, (uint)len, out syncBytes, ovPtr)
                    : ReadFile(hPipe, ptr, (uint)len, out syncBytes, ovPtr);
                if (ok)
                {
                    transferred = syncBytes;
                    return true;
                }
                int err = Marshal.GetLastWin32Error();
                if (err == ERROR_MORE_DATA && !isWrite)
                {
                    transferred = syncBytes;
                    return true;
                }
                if (err != ERROR_IO_PENDING) return false;

                uint wr = WaitForSingleObject(hEvent, (uint)Math.Max(1, timeoutMs));
                if (wr == 0) // WAIT_OBJECT_0
                {
                    if (GetOverlappedResult(hPipe, ovPtr, out transferred, false)) return true;
                    return !isWrite && Marshal.GetLastWin32Error() == ERROR_MORE_DATA && transferred > 0;
                }

                // Timeout or error: cancel overlapped I/O and wait for kernel acknowledgement
                // before unpinning the managed buffer or freeing OVERLAPPED.
                CancelIoEx(hPipe, ovPtr);
                uint dummy;
                GetOverlappedResult(hPipe, ovPtr, out dummy, true);
                return false;
            }
            finally
            {
                pin.Free();
            }
        }

        public string Cmd(string cmd) { return Cmd(cmd, 2000, 8000); }

        public string Cmd(string cmd, int connectTimeoutMs, int ioTimeoutMs)
        {
            if (string.IsNullOrEmpty(_name)) return "ERR no-pipe";
            string fullPath = @"\\.\pipe\" + _name;
            bool taken = false;
            try
            {
                Monitor.TryEnter(_ioLock, Math.Max(1, connectTimeoutMs), ref taken);
                if (!taken) return "ERR busy";
                IntPtr hPipe = INVALID_HANDLE_VALUE;
                IntPtr hEvent = IntPtr.Zero;
                IntPtr ovPtr = IntPtr.Zero;
                try
                {
                    int deadline = Environment.TickCount + Math.Max(1, connectTimeoutMs);
                    while (true)
                    {
                        hPipe = CreateFileA(fullPath, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                        if (hPipe != INVALID_HANDLE_VALUE) break;
                        int err = Marshal.GetLastWin32Error();
                        int rem = deadline - Environment.TickCount;
                        if (rem <= 0) return "ERR timeout";
                        if (err == ERROR_PIPE_BUSY)
                        {
                            WaitNamedPipeA(fullPath, (uint)Math.Min(rem, 100));
                        }
                        else if (err == 2) // ERROR_FILE_NOT_FOUND
                        {
                            // Pipe does not exist (game exited or not yet created); brief wait only if time remains.
                            Thread.Sleep(Math.Min(rem, 25));
                        }
                        else
                        {
                            return "ERR connect:" + err;
                        }
                    }

                    uint mode = PIPE_READMODE_MESSAGE;
                    SetNamedPipeHandleState(hPipe, ref mode, IntPtr.Zero, IntPtr.Zero);

                    hEvent = CreateEventA(IntPtr.Zero, true, false, null);
                    if (hEvent == IntPtr.Zero) return "ERR event";
                    ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));

                    byte[] req = Encoding.UTF8.GetBytes(cmd);
                    uint written;
                    if (!OverlappedIo(hPipe, hEvent, ovPtr, true, req, req.Length, ioTimeoutMs, out written))
                        return "ERR write-timeout";

                    byte[] buf = new byte[65536];
                    uint read;
                    if (!OverlappedIo(hPipe, hEvent, ovPtr, false, buf, buf.Length, ioTimeoutMs, out read))
                        return "ERR timeout";
                    if (read == 0) return null;
                    int end = Array.IndexOf(buf, (byte)0, 0, (int)read);
                    if (end < 0) end = (int)read;
                    return Encoding.UTF8.GetString(buf, 0, end);
                }
                catch (Exception e) { return "ERR " + e.Message; }
                finally
                {
                    if (hPipe != INVALID_HANDLE_VALUE) CloseHandle(hPipe);
                    if (hEvent != IntPtr.Zero) CloseHandle(hEvent);
                    if (ovPtr != IntPtr.Zero) Marshal.FreeHGlobal(ovPtr);
                }
            }
            finally
            {
                if (taken) Monitor.Exit(_ioLock);
            }
        }

        ulong QPtr(string cmd)
        {
            string s = Cmd(cmd);
            if (string.IsNullOrEmpty(s) || !s.StartsWith("OK")) return 0;
            foreach (string token in s.Split(' '))
            {
                string x = token.Trim();
                if (x.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) x = x.Substring(2);
                if (x.Length < 6) continue;
                ulong v;
                if (ulong.TryParse(x, System.Globalization.NumberStyles.HexNumber, null, out v)) return v;
            }
            return 0;
        }

        int QOff(string cmd)
        {
            string s = Cmd(cmd);
            if (string.IsNullOrEmpty(s)) return -1;
            Match m = Regex.Match(s, "@(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        public bool Init(MonoInfo m)
        {
            m.VtTech = QPtr("VTABLE TechInstance");
            m.VtSkill = QPtr("VTABLE MinionResume");
            m.VtResearchScreen = QPtr("VTABLE ResearchScreen");
            m.OffComplete = QOff("FIELD TechInstance complete");
            m.OffXp = QOff("FIELD MinionResume totalExperienceGained");
            m.OffIdentity = QOff("FIELD MinionResume identity");
            m.OffIdentityName = QOff("FIELD MinionIdentity name");
            m.OffCurrentResearch = QOff("FIELD ResearchScreen currentResearch");
            m.OffTech = QOff("FIELD TechInstance tech");
            m.OffMouse = QOff("FIELD PlayerController prevMousePos");
            m.OffElemId = QOff("FIELD Element id");
            m.OffElemIdx = QOff("FIELD Element idx");
            m.OffElemMaxMass = QOff("FIELD Element maxMass");
            m.OffElemName = QOff("FIELD Element <name>k__BackingField");
            m.OffElemState = QOff("FIELD Element state");
            m.OffElemTag = QOff("FIELD Element tag");
            m.OffMoraleMod = QOff("FIELD MinionResume skillsMoraleModifier");
            m.OffMoraleVal = QOff("FIELD Klei.AI.AttributeModifier <Value>k__BackingField");

            m.GridElemField = (long)QPtr("STATIC Grid elementIdx");
            m.GridMassField = (long)QPtr("STATIC Grid mass");
            m.GridWidthField = (long)QPtr("STATIC Grid WidthInCells");
            m.GridCellCountField = (long)QPtr("STATIC Grid CellCount");
            m.PlayerField = (long)QPtr("STATIC PlayerController <Instance>k__BackingField");
            m.ElementsField = (long)QPtr("STATIC ElementLoader elements");
            m.EarnedField = (long)QPtr("STATIC TUNING.SKILLS TARGET_SKILLS_EARNED");
            m.CycleField = (long)QPtr("STATIC TUNING.SKILLS TARGET_SKILLS_CYCLE");
            m.PowerField = (long)QPtr("STATIC TUNING.SKILLS EXPERIENCE_LEVEL_POWER");

            if (m.VtTech == 0 || m.VtSkill == 0 || m.GridElemField == 0 || m.ElementsField == 0)
                return false;

            m.ElemData = Mem.ReadU64(m.GridElemField);
            m.MassData = Mem.ReadU64(m.GridMassField);
            m.Width = Mem.ReadInt(m.GridWidthField);
            m.CellCount = Mem.ReadInt(m.GridCellCountField);
            m.Earned = Mem.ReadInt(m.EarnedField);
            m.Cycle = Mem.ReadInt(m.CycleField);
            m.Power = Mem.ReadFloat(m.PowerField);
            m.PlayerInstance = Mem.ReadU64(m.PlayerField);

            long p = Mem.ReadU64(m.ElementsField);
            m.ElemList = p;
            m.ElemCount = Mem.ReadInt(p + 24);
            if (m.ElemCount < 0 || m.ElemCount > 1000)
            {
                long arr = Mem.ReadU64(p + 16);
                m.ElemCount = Mem.ReadInt(arr + 24);
                m.ElemList = arr;
            }

            return m.Width > 0 && m.ElemData != 0 && m.MassData != 0;
        }
    }
}