using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ONITrainer.Features
{
    // 功能开关 + 收藏元素的持久化状态（与 settings.ini 分开，避免被设置窗口整体重写覆盖）
    internal static class FeatureSettings
    {
        static readonly object _lock = new object();
        static readonly Dictionary<string, bool> _toggles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static readonly List<int> _favorites = new List<int>();
        static readonly List<string> _researchQueue = new List<string>();
        static string _dupeProfileApplyMode = "manual";
        static string _dupeProfileDefaultName = "";
        static string _dupeProfileData = "";
        static string _noManualData = "";
        static string _effSupplyData = "";
        static bool _loaded;

        public static string FilePath
        {
            get
            {
                return Path.Combine(TrainerSettings.AppDataDir, "features.ini");
            }
        }

        static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        const string FileHeader = "# ONI-Trainer feature state";
        const string FileEndMarker = "# END";

        static void ResetLocked()
        {
            _toggles.Clear();
            _favorites.Clear();
            _researchQueue.Clear();
            _dupeProfileApplyMode = "manual";
            _dupeProfileDefaultName = "";
            _dupeProfileData = "";
            _noManualData = "";
            _effSupplyData = "";
        }

        public static void Load()
        {
            lock (_lock)
            {
                _loaded = true;
                ResetLocked();
                string path = FilePath;
                bool mainOk, mainComplete, mainAny;
                mainOk = TryLoadFileLocked(path, out mainComplete, out mainAny);
                if (mainOk && mainComplete && mainAny) return;

                // 主文件缺失/截断/损坏：优先回退最近一次成功保存留下的 .bak，其次 .tmp
                string[] fallbacks = new string[] { path + ".bak", path + ".tmp" };
                for (int i = 0; i < fallbacks.Length; i++)
                {
                    bool fbOk, fbComplete, fbAny;
                    ResetLocked();
                    fbOk = TryLoadFileLocked(fallbacks[i], out fbComplete, out fbAny);
                    if (fbOk && fbComplete && fbAny) return;
                }

                // 回退文件也不可用：若主文件本身尚可部分解析，则尽力保留可读字段（兼容旧格式/部分截断）
                ResetLocked();
                if (mainOk && mainAny)
                {
                    bool retryComplete, retryAny;
                    TryLoadFileLocked(path, out retryComplete, out retryAny);
                }
            }
        }

        // 解析单个 features.ini；complete=文件自描述完整（旧格式无 END 标记视为完整），anyKnown=至少识别到一个已知键
        static bool TryLoadFileLocked(string path, out bool complete, out bool anyKnown)
        {
            complete = true;
            anyKnown = false;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                bool hasHeader = false;
                bool hasEnd = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = (lines[i] ?? "").Trim();
                    if (s.Length == 0) continue;
                    if (s[0] == '#' || s[0] == ';')
                    {
                        if (string.Equals(s, FileHeader, StringComparison.Ordinal)) hasHeader = true;
                        else if (string.Equals(s, FileEndMarker, StringComparison.Ordinal)) hasEnd = true;
                        continue;
                    }
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    if (k.StartsWith("Feature.", StringComparison.OrdinalIgnoreCase))
                    {
                        _toggles[k.Substring(8)] = ParseBool(v, false);
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "FavElements", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int p = 0; p < parts.Length; p++)
                        {
                            int h;
                            if (int.TryParse(parts[p].Trim(), out h) && !_favorites.Contains(h))
                                _favorites.Add(h);
                        }
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "ResearchQueue", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int p = 0; p < parts.Length; p++)
                        {
                            string id = parts[p].Trim();
                            if (id.Length > 0 && !_researchQueue.Contains(id))
                                _researchQueue.Add(id);
                        }
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "DupeProfile.ApplyMode", StringComparison.OrdinalIgnoreCase))
                    {
                        _dupeProfileApplyMode = string.Equals(v, "auto", StringComparison.OrdinalIgnoreCase) ? "auto" : "manual";
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "DupeProfile.DefaultName", StringComparison.OrdinalIgnoreCase))
                    {
                        _dupeProfileDefaultName = v ?? "";
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "DupeProfile.Data", StringComparison.OrdinalIgnoreCase))
                    {
                        _dupeProfileData = v ?? "";
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "Logistics.NoManual", StringComparison.OrdinalIgnoreCase))
                    {
                        _noManualData = v ?? "";
                        anyKnown = true;
                    }
                    else if (string.Equals(k, "Logistics.EffSupply", StringComparison.OrdinalIgnoreCase))
                    {
                        _effSupplyData = v ?? "";
                        anyKnown = true;
                    }
                }
                complete = !hasHeader || hasEnd;
                return true;
            }
            catch
            {
                complete = false;
                return false;
            }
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

        public static bool IsFeatureEnabled(FeatureDefinition def)
        {
            if (def == null) return false;
            lock (_lock)
            {
                EnsureLoaded();
                return IsEnabledLocked(def);
            }
        }

        static bool IsEnabledLocked(FeatureDefinition def)
        {
            bool v;
            if (_toggles.TryGetValue(def.Key, out v)) return v;
            return def.DefaultEnabled;
        }

        public static void SetFeatureEnabled(string key, bool value)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock)
            {
                EnsureLoaded();
                _toggles[key] = value;
                SaveLocked();
            }
        }

        public static int[] GetFavorites()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _favorites.ToArray();
            }
        }

        public static string[] GetResearchQueue()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _researchQueue.ToArray();
            }
        }

        public static void SetResearchQueue(IEnumerable<string> ids)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _researchQueue.Clear();
                if (ids != null)
                {
                    foreach (string id in ids)
                    {
                        string v = (id ?? "").Trim();
                        if (v.Length > 0 && !_researchQueue.Contains(v)) _researchQueue.Add(v);
                    }
                }
                SaveLocked();
            }
        }

        public static void SetFavorites(IEnumerable<int> hashes)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _favorites.Clear();
                if (hashes != null)
                {
                    foreach (int h in hashes)
                        if (!_favorites.Contains(h)) _favorites.Add(h);
                }
                SaveLocked();
            }
        }

        public static string GetDupeProfileApplyMode()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _dupeProfileApplyMode;
            }
        }

        public static void SetDupeProfileApplyMode(string mode)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _dupeProfileApplyMode = string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase) ? "auto" : "manual";
                SaveLocked();
            }
        }

        public static string GetDupeProfileDefaultName()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _dupeProfileDefaultName ?? "";
            }
        }

        public static void SetDupeProfileDefaultName(string name)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _dupeProfileDefaultName = (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                SaveLocked();
            }
        }

        public static string GetDupeProfileDataBase64()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _dupeProfileData ?? "";
            }
        }

        public static void SetDupeProfileDataBase64(string base64)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _dupeProfileData = (base64 ?? "").Trim();
                SaveLocked();
            }
        }

        public static string GetNoManualDataBase64()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _noManualData ?? "";
            }
        }

        public static void SetNoManualDataBase64(string base64)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _noManualData = (base64 ?? "").Trim();
                SaveLocked();
            }
        }

        public static string GetEffSupplyDataBase64()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _effSupplyData ?? "";
            }
        }

        public static void SetEffSupplyDataBase64(string base64)
        {
            lock (_lock)
            {
                EnsureLoaded();
                _effSupplyData = (base64 ?? "").Trim();
                SaveLocked();
            }
        }

        static void SaveLocked()
        {
            string path = FilePath;
            string tmp = path + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine(FileHeader);
                foreach (FeatureDefinition def in FeatureRegistry.All)
                    sb.AppendLine("Feature." + def.Key + "=" + (IsEnabledLocked(def) ? "1" : "0"));
                string[] favs = new string[_favorites.Count];
                for (int i = 0; i < _favorites.Count; i++) favs[i] = _favorites[i].ToString();
                sb.AppendLine("FavElements=" + string.Join(",", favs));
                // FC-09：旧版 ResearchQueue= 键只读不写（仅保留 Load 兼容旧 features.ini 的一次性迁移）；
                // 迁移完成后由 ResearchPlanStore 调 SetResearchQueue(空) 清掉旧键，避免删除预案后旧队列被重新迁回。
                sb.AppendLine("DupeProfile.ApplyMode=" + _dupeProfileApplyMode);
                sb.AppendLine("DupeProfile.DefaultName=" + (_dupeProfileDefaultName ?? ""));
                sb.AppendLine("DupeProfile.Data=" + (_dupeProfileData ?? ""));
                sb.AppendLine("Logistics.NoManual=" + (_noManualData ?? ""));
                sb.AppendLine("Logistics.EffSupply=" + (_effSupplyData ?? ""));
                sb.AppendLine(FileEndMarker);

                byte[] bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    try
                    {
                        // 原子替换，并把旧版本保留为 .bak（失败则保留旧文件、清理临时文件）
                        File.Replace(tmp, path, path + ".bak", true);
                    }
                    catch
                    {
                        // 极少数文件系统不支持 Replace：先保留旧文件备份，再覆盖；失败时旧文件不被删除
                        try { File.Copy(path, path + ".bak", true); } catch { }
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }
}
