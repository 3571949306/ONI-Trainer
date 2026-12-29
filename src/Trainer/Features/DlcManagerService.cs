using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ONITrainer.Features
{
    public sealed class DlcStatusRow
    {
        public string Id = "";
        public string SteamAppId = "";
        public bool IsCosmetic;
        public string DisplayName = "";
        public string DisplayNameEn = "";
        public bool Owned;
        public bool Installed;
        public bool Active;
        public bool Configured;
        public bool UsedBySave;
        public List<string> UsedByMods = new List<string>();

        public bool Dirty { get { return Installed && (Active != Configured); } }
    }

    public sealed class DlcPresetItem
    {
        public string Name = "";
        public List<string> EnabledIds = new List<string>();
    }

    public sealed class DlcDependencyInfo
    {
        public string SaveName = "";
        public HashSet<string> SaveDlcIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<string>> ModDepsByDlc = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    }

    internal static class DlcManagerService
    {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };

        public static string PresetsPath
        {
            get { return Path.Combine(TrainerSettings.AppDataDir, "dlc_presets.json"); }
        }

        public static List<DlcPresetItem> LoadPresets()
        {
            List<DlcPresetItem> list = new List<DlcPresetItem>();
            try
            {
                if (!File.Exists(PresetsPath)) return list;
                string raw = File.ReadAllText(PresetsPath, Encoding.UTF8);
                List<DlcPresetItem> parsed = Json.Deserialize<List<DlcPresetItem>>(raw);
                if (parsed != null)
                {
                    for (int i = 0; i < parsed.Count; i++)
                    {
                        DlcPresetItem p = parsed[i];
                        if (p != null && !string.IsNullOrEmpty(p.Name))
                        {
                            if (p.EnabledIds == null) p.EnabledIds = new List<string>();
                            list.Add(p);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static void SavePresets(List<DlcPresetItem> list)
        {
            try
            {
                Directory.CreateDirectory(TrainerSettings.AppDataDir);
                string json = Json.Serialize(list ?? new List<DlcPresetItem>());
                File.WriteAllText(PresetsPath, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool IsGameRunning()
        {
            string[] names = { "OxygenNotIncluded", "OniMoono" };
            for (int n = 0; n < names.Length; n++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[n]);
                    bool any = ps != null && ps.Length > 0;
                    if (ps != null)
                    {
                        for (int i = 0; i < ps.Length; i++)
                        {
                            try { ps[i].Dispose(); } catch { }
                        }
                    }
                    if (any) return true;
                }
                catch { }
            }
            return false;
        }

        public static List<DlcStatusRow> LoadDlcs(
            Bridge bridge,
            string gameDir,
            out bool liveMode,
            out bool dirty,
            out bool inSave,
            out string prefsPath,
            out DlcDependencyInfo deps,
            out string err)
        {
            liveMode = false;
            dirty = false;
            inSave = false;
            prefsPath = GameInstallationDetector.KPlayerPrefsPath;
            deps = new DlcDependencyInfo();
            err = "";

            List<DlcStatusRow> rows;
            if (bridge != null)
            {
                string hErr;
                string resp = bridge.RunHelperCmd("DLCLIST", out hErr, 5000);
                if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                {
                    liveMode = true;
                    rows = ParseLiveDlcList(resp, out dirty, out inSave, out prefsPath, deps);
                    if (deps.SaveDlcIds.Count == 0) ReadLatestOfflineSaveDeps(deps);
                    if (deps.ModDepsByDlc.Count == 0) ReadOfflineModDeps(deps);
                    ApplyDepsToRows(rows, deps);
                    return rows;
                }
                if (!string.IsNullOrEmpty(hErr)) err = hErr;
            }

            if (string.IsNullOrEmpty(gameDir) || !GameInstallationDetector.IsValidGameDir(gameDir))
                gameDir = GameInstallationDetector.DetectGameDir();

            List<DlcEntry> entries = GameInstallationDetector.DetectInstalledDlcs(gameDir);
            rows = new List<DlcStatusRow>();
            for (int i = 0; i < entries.Count; i++)
            {
                DlcEntry e = entries[i];
                rows.Add(new DlcStatusRow
                {
                    Id = e.Id,
                    SteamAppId = e.SteamDlcAppId,
                    IsCosmetic = e.IsCosmetic,
                    DisplayName = e.DisplayName,
                    DisplayNameEn = string.IsNullOrEmpty(e.DisplayNameEn) ? e.DisplayName : e.DisplayNameEn,
                    Owned = e.Installed,
                    Installed = e.Installed,
                    Active = e.Enabled,
                    Configured = e.Enabled
                });
            }
            ReadLatestOfflineSaveDeps(deps);
            ReadOfflineModDeps(deps);
            ApplyDepsToRows(rows, deps);
            return rows;
        }

        static void ApplyDepsToRows(List<DlcStatusRow> rows, DlcDependencyInfo deps)
        {
            if (rows == null || deps == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                DlcStatusRow r = rows[i];
                r.UsedBySave = deps.SaveDlcIds.Contains(r.Id);
                r.UsedByMods.Clear();
                List<string> mods;
                if (deps.ModDepsByDlc.TryGetValue(r.Id, out mods) && mods != null)
                    r.UsedByMods.AddRange(mods);
            }
        }

        static void ReadLatestOfflineSaveDeps(DlcDependencyInfo deps)
        {
            try
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string root = Path.Combine(docs, "Klei", "OxygenNotIncluded");
                if (!Directory.Exists(root)) return;
                string[] subDirs = new string[]
                {
                    Path.Combine(root, "cloud_save_files"),
                    Path.Combine(root, "save_files")
                };
                string bestFile = null;
                DateTime bestTime = DateTime.MinValue;
                for (int s = 0; s < subDirs.Length; s++)
                {
                    if (!Directory.Exists(subDirs[s])) continue;
                    string[] files = Directory.GetFiles(subDirs[s], "*.sav", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length; i++)
                    {
                        try
                        {
                            DateTime wt = File.GetLastWriteTimeUtc(files[i]);
                            if (wt > bestTime) { bestTime = wt; bestFile = files[i]; }
                        }
                        catch { }
                    }
                }
                if (string.IsNullOrEmpty(bestFile)) return;
                SaveHeaderInfo info;
                string err;
                if (SaveHeaderInspector.TryRead(bestFile, out info, out err) && info != null)
                {
                    deps.SaveName = string.IsNullOrEmpty(info.BaseName) ? Path.GetFileNameWithoutExtension(bestFile) : info.BaseName;
                    for (int i = 0; i < info.DlcIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(info.DlcIds[i]))
                            deps.SaveDlcIds.Add(info.DlcIds[i]);
                    }
                }
            }
            catch { }
        }

        static void ReadOfflineModDeps(DlcDependencyInfo deps)
        {
            try
            {
                bool live, dirty, steamReady;
                string modsDir, err;
                List<ModEntryRow> mods = ModManagerService.LoadMods(null, out live, out dirty, out steamReady, out modsDir, out err);
                for (int i = 0; i < mods.Count; i++)
                {
                    ModEntryRow m = mods[i];
                    if (m == null || !m.Enabled || string.IsNullOrEmpty(m.InstallPath)) continue;
                    string yamlPath = Path.Combine(m.InstallPath, "mod_info.yaml");
                    if (!File.Exists(yamlPath)) continue;
                    string txt = File.ReadAllText(yamlPath, Encoding.UTF8);
                    Match mInline = Regex.Match(txt, @"requiredDlcIds\s*:\s*\[([^\]]*)\]", RegexOptions.IgnoreCase);
                    if (mInline.Success)
                    {
                        string inner = mInline.Groups[1].Value;
                        MatchCollection ids = Regex.Matches(inner, @"([A-Z0-9_]+_ID)");
                        foreach (Match im in ids) AddModDep(deps, im.Groups[1].Value, m.Title);
                    }
                    else
                    {
                        Match mBlock = Regex.Match(txt, @"requiredDlcIds\s*:\s*\r?\n((?:\s*-\s*[^\r\n]+\r?\n?)+)", RegexOptions.IgnoreCase);
                        if (mBlock.Success)
                        {
                            MatchCollection ids = Regex.Matches(mBlock.Groups[1].Value, @"([A-Z0-9_]+_ID)");
                            foreach (Match im in ids) AddModDep(deps, im.Groups[1].Value, m.Title);
                        }
                    }
                }
            }
            catch { }
        }

        static void AddModDep(DlcDependencyInfo deps, string dlcId, string modTitle)
        {
            if (string.IsNullOrEmpty(dlcId) || string.IsNullOrEmpty(modTitle)) return;
            List<string> list;
            if (!deps.ModDepsByDlc.TryGetValue(dlcId, out list))
            {
                list = new List<string>();
                deps.ModDepsByDlc[dlcId] = list;
            }
            if (!list.Contains(modTitle)) list.Add(modTitle);
        }

        public static string BuildDisableWarning(List<DlcStatusRow> rows, Dictionary<string, bool> changes, DlcDependencyInfo deps, bool isEn)
        {
            if (rows == null || changes == null || changes.Count == 0) return "";
            List<string> saveHits = new List<string>();
            List<string> modHits = new List<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                DlcStatusRow r = rows[i];
                bool target;
                if (!changes.TryGetValue(r.Id, out target) || target || !r.Configured) continue;
                string nm = isEn && !string.IsNullOrEmpty(r.DisplayNameEn) ? r.DisplayNameEn : r.DisplayName;
                if (r.UsedBySave) saveHits.Add(nm);
                if (r.UsedByMods.Count > 0)
                    modHits.Add(nm + " (" + string.Join(", ", r.UsedByMods.ToArray()) + ")");
            }
            if (saveHits.Count == 0 && modHits.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            if (isEn)
            {
                sb.AppendLine("Warning: You are disabling DLC(s) currently required by your save or enabled mods:");
                if (saveHits.Count > 0)
                    sb.AppendLine("• Save \"" + (deps != null ? deps.SaveName : "") + "\": " + string.Join(", ", saveHits.ToArray()));
                if (modHits.Count > 0)
                    sb.AppendLine("• Enabled Mods: " + string.Join("; ", modHits.ToArray()));
                sb.Append("Continue disabling anyway?");
            }
            else
            {
                sb.AppendLine("提醒：即将关闭的 DLC 正被当前/最近存档或已启用模组依赖：");
                if (saveHits.Count > 0)
                    sb.AppendLine("• 存档「" + (deps != null ? deps.SaveName : "") + "」：" + string.Join("、", saveHits.ToArray()));
                if (modHits.Count > 0)
                    sb.AppendLine("• 已启用模组：" + string.Join("；", modHits.ToArray()));
                sb.Append("关闭后可能导致存档或模组无法正常加载，仍要继续吗？");
            }
            return sb.ToString();
        }

        static List<DlcStatusRow> ParseLiveDlcList(string resp, out bool dirty, out bool inSave, out string prefsPath, DlcDependencyInfo deps)
        {
            dirty = false;
            inSave = false;
            prefsPath = GameInstallationDetector.KPlayerPrefsPath;

            Dictionary<string, DlcEntry> knownMap = new Dictionary<string, DlcEntry>(StringComparer.OrdinalIgnoreCase);
            DlcEntry[] known = GameInstallationDetector.GetKnownDlcs();
            for (int i = 0; i < known.Length; i++) knownMap[known[i].Id] = known[i];

            List<DlcStatusRow> rows = new List<DlcStatusRow>();
            string[] lines = (resp ?? "").Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0)
            {
                string header = lines[0];
                if (header.StartsWith("OK ", StringComparison.OrdinalIgnoreCase))
                    header = header.Substring(3);
                string[] parts = header.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i];
                    if (p.StartsWith("dirty:", StringComparison.OrdinalIgnoreCase))
                        dirty = p.Substring(6).Trim() == "1";
                    else if (p.StartsWith("inSave:", StringComparison.OrdinalIgnoreCase))
                        inSave = p.Substring(7).Trim() == "1";
                    else if (p.StartsWith("prefs:", StringComparison.OrdinalIgnoreCase))
                    {
                        string pp = p.Substring(6).Trim();
                        if (!string.IsNullOrEmpty(pp)) prefsPath = pp;
                    }
                    else if (p.StartsWith("saveDeps:", StringComparison.OrdinalIgnoreCase))
                    {
                        string raw = p.Substring(9).Trim();
                        int eq = raw.IndexOf('=');
                        if (eq > 0)
                        {
                            deps.SaveName = raw.Substring(0, eq).Trim();
                            string[] ids = raw.Substring(eq + 1).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int k = 0; k < ids.Length; k++) deps.SaveDlcIds.Add(ids[k].Trim());
                        }
                    }
                    else if (p.StartsWith("modDeps:", StringComparison.OrdinalIgnoreCase))
                    {
                        string raw = p.Substring(8).Trim();
                        string[] entries = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int k = 0; k < entries.Length; k++)
                        {
                            int eq = entries[k].IndexOf('=');
                            if (eq <= 0) continue;
                            string did = entries[k].Substring(0, eq).Trim();
                            string[] titles = entries[k].Substring(eq + 1).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int t = 0; t < titles.Length; t++) AddModDep(deps, did, titles[t].Trim());
                        }
                    }
                }
            }

            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split('\t');
                if (c.Length < 8) continue;
                string id = c[0].Trim();
                DlcEntry meta;
                knownMap.TryGetValue(id, out meta);
                string title = c[7].Trim();
                rows.Add(new DlcStatusRow
                {
                    Id = id,
                    SteamAppId = c[1].Trim(),
                    IsCosmetic = c[2].Trim() == "1",
                    Owned = c[3].Trim() == "1",
                    Installed = c[4].Trim() == "1",
                    Active = c[5].Trim() == "1",
                    Configured = c[6].Trim() == "1",
                    DisplayName = meta != null ? meta.DisplayName : title,
                    DisplayNameEn = meta != null && !string.IsNullOrEmpty(meta.DisplayNameEn) ? meta.DisplayNameEn : title
                });
            }
            return rows;
        }

        public static bool SetDlcEnabled(
            Bridge bridge,
            bool liveMode,
            string gameDir,
            string dlcId,
            bool enabled,
            out bool dirty,
            out string err)
        {
            Dictionary<string, bool> changes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            changes[dlcId] = enabled;
            return SetBatchEnabled(bridge, liveMode, gameDir, changes, out dirty, out err);
        }

        public static bool SetBatchEnabled(
            Bridge bridge,
            bool liveMode,
            string gameDir,
            Dictionary<string, bool> changes,
            out bool dirty,
            out string err)
        {
            dirty = false;
            err = "";
            if (changes == null || changes.Count == 0) return true;

            if (liveMode && bridge != null)
            {
                List<string> pairs = new List<string>();
                foreach (KeyValuePair<string, bool> kv in changes)
                    pairs.Add(kv.Key + "=" + (kv.Value ? "1" : "0"));
                string hErr;
                string resp = bridge.RunHelperCmd("DLCSET " + string.Join(",", pairs.ToArray()), out hErr, 5000);
                if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = resp.IndexOf("dirty:", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0) dirty = resp.Substring(idx + 6).Trim().StartsWith("1", StringComparison.Ordinal);
                    return true;
                }
                err = !string.IsNullOrEmpty(resp) ? resp : (hErr ?? "DLCSET 失败");
                return false;
            }

            if (IsGameRunning())
            {
                err = "检测到游戏正在运行但未连接桥接：请等待桥接就绪后再切换，或先关闭游戏以避免退出时覆盖配置。";
                return false;
            }

            if (string.IsNullOrEmpty(gameDir) || !GameInstallationDetector.IsValidGameDir(gameDir))
                gameDir = GameInstallationDetector.DetectGameDir();

            List<DlcEntry> entries = GameInstallationDetector.DetectInstalledDlcs(gameDir);
            Dictionary<string, DlcEntry> byId = new Dictionary<string, DlcEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++) byId[entries[i].Id] = entries[i];

            foreach (KeyValuePair<string, bool> kv in changes)
            {
                DlcEntry entry;
                if (!byId.TryGetValue(kv.Key, out entry))
                {
                    err = "未知 DLC：" + kv.Key;
                    return false;
                }
                if (!entry.Installed)
                {
                    err = "未拥有或未安装该 DLC，无法启用：" + entry.DisplayName;
                    return false;
                }
            }

            if (!WriteKPlayerPrefsDlcFlags(GameInstallationDetector.KPlayerPrefsPath, changes, out err))
                return false;

            dirty = true;
            return true;
        }

        static bool WriteKPlayerPrefsDlcFlags(string path, Dictionary<string, bool> changes, out string err)
        {
            err = "";
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string nl = "\n";
                List<string> lines = new List<string>();
                if (File.Exists(path))
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    if (raw.IndexOf("\r\n", StringComparison.Ordinal) >= 0) nl = "\r\n";
                    string normalized = raw.Replace("\r\n", "\n");
                    string[] split = normalized.Split('\n');
                    for (int i = 0; i < split.Length; i++) lines.Add(split[i]);
                    while (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
                        lines.RemoveAt(lines.Count - 1);
                }
                else
                {
                    lines.Add("strings:");
                    lines.Add("ints:");
                    lines.Add("floats:");
                }

                int intsStart = -1;
                int intsEnd = lines.Count;
                for (int i = 0; i < lines.Count; i++)
                {
                    string t = lines[i].Trim();
                    if (intsStart < 0)
                    {
                        if (string.Equals(t, "ints:", StringComparison.OrdinalIgnoreCase))
                            intsStart = i;
                    }
                    else
                    {
                        if (lines[i].Length > 0 && !char.IsWhiteSpace(lines[i][0]) && t.EndsWith(":", StringComparison.Ordinal))
                        {
                            intsEnd = i;
                            break;
                        }
                    }
                }

                if (intsStart < 0)
                {
                    lines.Add("ints:");
                    intsStart = lines.Count - 1;
                    intsEnd = lines.Count;
                }

                HashSet<string> updated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = intsStart + 1; i < intsEnd; i++)
                {
                    Match m = Regex.Match(lines[i], @"^(\s*)([A-Z0-9_]+_ID)\.ENABLED:\s*\d+");
                    if (!m.Success) continue;
                    string id = m.Groups[2].Value;
                    bool val;
                    if (changes.TryGetValue(id, out val))
                    {
                        lines[i] = m.Groups[1].Value + id + ".ENABLED: " + (val ? "1" : "0");
                        updated.Add(id);
                    }
                }

                int insertAt = intsEnd;
                foreach (KeyValuePair<string, bool> kv in changes)
                {
                    if (updated.Contains(kv.Key)) continue;
                    lines.Insert(insertAt, "  " + kv.Key + ".ENABLED: " + (kv.Value ? "1" : "0"));
                    insertAt++;
                }

                string content = string.Join(nl, lines.ToArray()) + nl;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    string bak = path + ".bak";
                    try
                    {
                        if (File.Exists(bak)) File.Delete(bak);
                        File.Replace(tmp, path, bak);
                    }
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
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        public static bool RestartGame(Bridge bridge, out string err)
        {
            err = "";
            if (bridge == null)
            {
                err = "当前未连接游戏进程。";
                return false;
            }
            string hErr;
            string resp = bridge.RunHelperCmd("DLCRESTART", out hErr, 5000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                return true;
            err = !string.IsNullOrEmpty(resp) ? resp : (hErr ?? "重启命令失败");
            return false;
        }
    }
}
