using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ONITrainer.Features
{
    public sealed class ModEntryRow
    {
        public int Index;
        public string Platform = "Local"; // Steam | Local | Dev
        public string Id = "";
        public string StaticId = "";
        public bool Enabled;
        public bool Active;
        public string Status = "Installed";
        public string Compat = "OK";
        public int Crashes;
        public string VerStr = "";
        public long InstTs;
        public long SteamTs;
        public string UpdState = "local"; // ok | outdated | downloading | local
        public string InstallPath = "";
        public string Title = "";
    }

    public sealed class ModPresetItem
    {
        public string Name = "";
        public List<string> ModKeys = new List<string>();
    }

    internal static class ModManagerService
    {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static string DefaultModsDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Klei", "OxygenNotIncluded", "mods");
            }
        }

        public static string ModsJsonPath
        {
            get { return Path.Combine(DefaultModsDir, "mods.json"); }
        }

        public static string PresetsPath
        {
            get { return Path.Combine(TrainerSettings.AppDataDir, "mod_presets.json"); }
        }

        public static bool IsSelfMod(string id, string staticId)
        {
            return string.Equals(staticId, "ONITrainerMod", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "3858103753", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "ONITrainer", StringComparison.OrdinalIgnoreCase);
        }

        public static List<ModPresetItem> LoadPresets()
        {
            List<ModPresetItem> list = new List<ModPresetItem>();
            try
            {
                if (!File.Exists(PresetsPath)) return list;
                string raw = File.ReadAllText(PresetsPath, Encoding.UTF8);
                List<ModPresetItem> parsed = Json.Deserialize<List<ModPresetItem>>(raw);
                if (parsed != null)
                {
                    foreach (ModPresetItem p in parsed)
                    {
                        if (p != null && !string.IsNullOrEmpty(p.Name))
                        {
                            if (p.ModKeys == null) p.ModKeys = new List<string>();
                            list.Add(p);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static void SavePresets(List<ModPresetItem> list)
        {
            try
            {
                Directory.CreateDirectory(TrainerSettings.AppDataDir);
                string json = Json.Serialize(list ?? new List<ModPresetItem>());
                File.WriteAllText(PresetsPath, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<ModEntryRow> LoadMods(Bridge bridge, out bool liveMode, out bool dirty, out bool steamReady, out string modsDir, out string err)
        {
            liveMode = false;
            dirty = false;
            steamReady = false;
            modsDir = DefaultModsDir;
            err = "";

            if (bridge != null)
            {
                string hErr;
                string resp = bridge.RunHelperCmd("MODLIST", out hErr, 5000);
                if (resp != null && resp.Length > 0)
                {
                    liveMode = true;
                    return ParseLiveModList(resp, out dirty, out steamReady, out modsDir);
                }
            }
            return LoadModsOffline(out steamReady, out err);
        }

        static List<ModEntryRow> ParseLiveModList(string payload, out bool dirty, out bool steamReady, out string modsDir)
        {
            dirty = false;
            steamReady = false;
            modsDir = DefaultModsDir;
            List<ModEntryRow> rows = new List<ModEntryRow>();
            string[] lines = payload.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string[] parts = lines[0].Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("dirty:", StringComparison.OrdinalIgnoreCase))
                        dirty = parts[i].Substring(6).Trim() == "1";
                    else if (parts[i].StartsWith("steamReady:", StringComparison.OrdinalIgnoreCase))
                        steamReady = parts[i].Substring(11).Trim() == "1";
                    else if (parts[i].StartsWith("dir:", StringComparison.OrdinalIgnoreCase))
                        modsDir = parts[i].Substring(4).Trim();
                }
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 15) continue;
                int idx = 0, crashes = 0;
                long instTs = 0, steamTs = 0;
                int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx);
                int.TryParse(c[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out crashes);
                long.TryParse(c[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out instTs);
                long.TryParse(c[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out steamTs);
                rows.Add(new ModEntryRow
                {
                    Index = idx,
                    Platform = c[1],
                    Id = c[2],
                    StaticId = c[3],
                    Enabled = c[4] == "1",
                    Active = c[5] == "1",
                    Status = c[6],
                    Compat = c[7],
                    Crashes = crashes,
                    VerStr = c[9],
                    InstTs = instTs,
                    SteamTs = steamTs,
                    UpdState = c[12],
                    InstallPath = c[13],
                    Title = c[14]
                });
            }
            return rows;
        }

        static string FindSteamWorkshopRoot()
        {
            List<string> libs = new List<string>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    string sp = k != null ? (k.GetValue("SteamPath") as string) : null;
                    if (!string.IsNullOrEmpty(sp))
                    {
                        sp = sp.Replace('/', '\\');
                        libs.Add(sp);
                        string vdf = Path.Combine(sp, "steamapps", "libraryfolders.vdf");
                        if (File.Exists(vdf))
                        {
                            string txt = File.ReadAllText(vdf, Encoding.UTF8);
                            foreach (Match m in Regex.Matches(txt, "\"path\"\\s+\"([^\"]+)\""))
                                libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                        }
                    }
                }
            }
            catch { }
            foreach (string drv in new string[] { "C", "D", "E", "F" })
            {
                libs.Add(drv + @":\SteamLibrary");
                libs.Add(drv + @":\Program Files (x86)\Steam");
            }
            foreach (string lib in libs)
            {
                string ws = Path.Combine(lib, "steamapps", "workshop", "content", "457140");
                if (Directory.Exists(ws)) return ws;
            }
            return "";
        }

        static string ReadVersionFromModInfo(string folder)
        {
            try
            {
                string p = Path.Combine(folder, "mod_info.yaml");
                if (!File.Exists(p)) return "";
                foreach (string ln in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string t = ln.Trim();
                    if (t.StartsWith("version:", StringComparison.OrdinalIgnoreCase))
                        return t.Substring(8).Trim().Trim('"', '\'');
                }
            }
            catch { }
            return "";
        }

        static long DirLastWriteUnix(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return 0;
                DateTime latest = Directory.GetLastWriteTimeUtc(dir);
                foreach (string f in Directory.GetFiles(dir))
                {
                    DateTime ft = File.GetLastWriteTimeUtc(f);
                    if (ft > latest) latest = ft;
                }
                return (long)(latest - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            }
            catch { return 0; }
        }

        static string PlatName(int code)
        {
            if (code == 1) return "Steam";
            if (code == 2) return "Epic";
            if (code == 3) return "Rail";
            if (code == 4) return "Dev";
            return "Local";
        }

        static string ResolveOfflineInstallPath(string plat, string id)
        {
            if (plat == "Steam") return Path.Combine(DefaultModsDir, "Steam", id);
            if (plat == "Dev") return Path.Combine(DefaultModsDir, "dev", id);
            return Path.Combine(DefaultModsDir, "Local", id);
        }

        static List<ModEntryRow> LoadModsOffline(out bool steamReady, out string err)
        {
            err = "";
            string wsRoot = FindSteamWorkshopRoot();
            steamReady = !string.IsNullOrEmpty(wsRoot);
            List<ModEntryRow> rows = new List<ModEntryRow>();
            if (!File.Exists(ModsJsonPath))
            {
                err = "未找到 mods.json：" + ModsJsonPath;
                return rows;
            }
            try
            {
                Dictionary<string, object> root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(ModsJsonPath, Encoding.UTF8));
                if (root == null || !root.ContainsKey("mods")) return rows;
                System.Collections.ArrayList arr = root["mods"] as System.Collections.ArrayList;
                if (arr == null) return rows;

                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                    if (m == null) continue;
                    Dictionary<string, object> lbl = m.ContainsKey("label") ? (m["label"] as Dictionary<string, object>) : null;
                    if (lbl == null) continue;
                    int platCode = lbl.ContainsKey("distribution_platform") ? Convert.ToInt32(lbl["distribution_platform"], CultureInfo.InvariantCulture) : 0;
                    string plat = PlatName(platCode);
                    string id = lbl.ContainsKey("id") ? (lbl["id"] as string ?? "") : "";
                    string title = lbl.ContainsKey("title") ? (lbl["title"] as string ?? id) : id;
                    long instVer = lbl.ContainsKey("version") ? Convert.ToInt64(lbl["version"], CultureInfo.InvariantCulture) : 0;
                    string staticId = m.ContainsKey("staticID") ? (m["staticID"] as string ?? "") : "";
                    bool en = m.ContainsKey("enabled") && Convert.ToBoolean(m["enabled"], CultureInfo.InvariantCulture);
                    if (m.ContainsKey("enabledForDlc") && m["enabledForDlc"] is System.Collections.ArrayList)
                    {
                        System.Collections.ArrayList dlcs = (System.Collections.ArrayList)m["enabledForDlc"];
                        if (dlcs.Count > 0) en = true;
                    }
                    int crashes = m.ContainsKey("crash_count") ? Convert.ToInt32(m["crash_count"], CultureInfo.InvariantCulture) : 0;
                    string instPath = ResolveOfflineInstallPath(plat, id);
                    string verStr = ReadVersionFromModInfo(instPath);
                    long steamTs = 0;
                    string updState = plat == "Steam" ? "ok" : "local";
                    if (plat == "Steam" && steamReady)
                    {
                        string wsDir = Path.Combine(wsRoot, id);
                        if (Directory.Exists(wsDir))
                        {
                            steamTs = DirLastWriteUnix(wsDir);
                            long localTs = DirLastWriteUnix(instPath);
                            if (steamTs > 0 && localTs > 0 && steamTs > localTs + 5)
                                updState = "outdated";
                        }
                    }
                    rows.Add(new ModEntryRow
                    {
                        Index = i,
                        Platform = plat,
                        Id = id,
                        StaticId = staticId,
                        Enabled = en,
                        Active = false,
                        Status = "Offline",
                        Compat = "OK",
                        Crashes = crashes,
                        VerStr = verStr,
                        InstTs = instVer,
                        SteamTs = steamTs,
                        UpdState = updState,
                        InstallPath = instPath,
                        Title = title
                    });
                }
            }
            catch (Exception ex) { err = ex.Message; }
            return rows;
        }

        static bool SaveOfflineModsJson(Action<System.Collections.ArrayList> mutator, out string err)
        {
            err = "";
            try
            {
                if (!File.Exists(ModsJsonPath)) { err = "未找到 mods.json"; return false; }
                File.Copy(ModsJsonPath, ModsJsonPath + ".bak", true);
                Dictionary<string, object> root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(ModsJsonPath, Encoding.UTF8));
                System.Collections.ArrayList arr = root != null && root.ContainsKey("mods") ? (root["mods"] as System.Collections.ArrayList) : null;
                if (arr == null) { err = "mods.json 格式无效"; return false; }
                mutator(arr);
                File.WriteAllText(ModsJsonPath, Json.Serialize(root), new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        public static bool ToggleMod(Bridge bridge, bool liveMode, ModEntryRow row, bool enable, out string err)
        {
            err = "";
            if (liveMode && bridge != null)
            {
                string resp = bridge.RunHelperCmd("MODTOGGLE " + row.Platform + "|" + row.Id + "|" + (enable ? "1" : "0"), out err, 5000);
                return resp != null;
            }
            return SaveOfflineModsJson(delegate(System.Collections.ArrayList arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                    Dictionary<string, object> lbl = m != null && m.ContainsKey("label") ? (m["label"] as Dictionary<string, object>) : null;
                    if (lbl == null) continue;
                    string id = lbl.ContainsKey("id") ? (lbl["id"] as string ?? "") : "";
                    if (!string.Equals(id, row.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    m["enabled"] = enable;
                    if (enable) m["enabledForDlc"] = new string[] { "", "VANILLA_ID", "EXPANSION1_ID" };
                    else m["enabledForDlc"] = new string[0];
                    break;
                }
            }, out err);
        }

        public static bool EnableAll(Bridge bridge, bool liveMode, bool enable, bool keepSelf, out string err)
        {
            err = "";
            if (liveMode && bridge != null)
            {
                string resp = bridge.RunHelperCmd("MODENABLEALL " + (enable ? "1" : "0") + "|" + (keepSelf ? "1" : "0"), out err, 5000);
                return resp != null;
            }
            return SaveOfflineModsJson(delegate(System.Collections.ArrayList arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                    Dictionary<string, object> lbl = m != null && m.ContainsKey("label") ? (m["label"] as Dictionary<string, object>) : null;
                    if (lbl == null) continue;
                    string id = lbl.ContainsKey("id") ? (lbl["id"] as string ?? "") : "";
                    string staticId = m.ContainsKey("staticID") ? (m["staticID"] as string ?? "") : "";
                    if (!enable && keepSelf && IsSelfMod(id, staticId)) continue;
                    m["enabled"] = enable;
                    if (enable) m["enabledForDlc"] = new string[] { "", "VANILLA_ID", "EXPANSION1_ID" };
                    else m["enabledForDlc"] = new string[0];
                }
            }, out err);
        }

        public static bool MoveMod(Bridge bridge, bool liveMode, int fromIdx, int toIdx, out string err)
        {
            err = "";
            if (liveMode && bridge != null)
            {
                string resp = bridge.RunHelperCmd("MODMOVE " + fromIdx + "|" + toIdx, out err, 5000);
                return resp != null;
            }
            return SaveOfflineModsJson(delegate(System.Collections.ArrayList arr)
            {
                if (fromIdx < 0 || fromIdx >= arr.Count || toIdx < 0 || toIdx >= arr.Count) return;
                object item = arr[fromIdx];
                arr.RemoveAt(fromIdx);
                arr.Insert(toIdx, item);
            }, out err);
        }

        public static bool ApplyPreset(Bridge bridge, bool liveMode, ModPresetItem preset, bool keepSelf, out string err)
        {
            err = "";
            if (preset == null) { err = "无效方案"; return false; }
            if (liveMode && bridge != null)
            {
                string resp = bridge.RunHelperCmd("MODPRESET_APPLY " + (keepSelf ? "1" : "0") + "|" + string.Join(",", preset.ModKeys.ToArray()), out err, 5000);
                return resp != null;
            }
            HashSet<string> set = new HashSet<string>(preset.ModKeys, StringComparer.OrdinalIgnoreCase);
            return SaveOfflineModsJson(delegate(System.Collections.ArrayList arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                    Dictionary<string, object> lbl = m != null && m.ContainsKey("label") ? (m["label"] as Dictionary<string, object>) : null;
                    if (lbl == null) continue;
                    string id = lbl.ContainsKey("id") ? (lbl["id"] as string ?? "") : "";
                    string staticId = m.ContainsKey("staticID") ? (m["staticID"] as string ?? "") : "";
                    bool want = set.Contains(id) || (!string.IsNullOrEmpty(staticId) && set.Contains(staticId));
                    if (!want && keepSelf && IsSelfMod(id, staticId)) want = true;
                    m["enabled"] = want;
                    if (want) m["enabledForDlc"] = new string[] { "", "VANILLA_ID", "EXPANSION1_ID" };
                    else m["enabledForDlc"] = new string[0];
                }
            }, out err);
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src))
                CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        public static string UpdateMods(Bridge bridge, bool liveMode, string mode, List<ModEntryRow> rows, out string err)
        {
            err = "";
            if (liveMode && bridge != null)
            {
                string resp = bridge.RunHelperCmd("MODUPDATE " + mode, out err, 15000);
                return resp;
            }
            string wsRoot = FindSteamWorkshopRoot();
            if (string.IsNullOrEmpty(wsRoot)) { err = "未找到 Steam 创意工坊缓存目录"; return null; }
            int synced = 0;
            foreach (ModEntryRow r in rows)
            {
                if (!string.Equals(r.Platform, "Steam", StringComparison.OrdinalIgnoreCase)) continue;
                bool single = string.Equals(r.Id, mode, StringComparison.OrdinalIgnoreCase);
                if (!single && mode != "all" && !(mode == "outdated" && r.UpdState == "outdated")) continue;
                string src = Path.Combine(wsRoot, r.Id);
                if (!Directory.Exists(src)) continue;
                try { CopyDir(src, r.InstallPath); synced++; }
                catch (Exception ex) { err = ex.Message; }
            }
            return "synced:" + synced.ToString(CultureInfo.InvariantCulture);
        }
    }
}
