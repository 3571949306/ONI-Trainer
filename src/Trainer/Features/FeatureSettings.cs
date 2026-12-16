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
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ONITrainer");
                return Path.Combine(dir, "features.ini");
            }
        }

        static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        public static void Load()
        {
            lock (_lock)
            {
                _loaded = true;
                _toggles.Clear();
                _favorites.Clear();
                _researchQueue.Clear();
                _dupeProfileApplyMode = "manual";
                _dupeProfileDefaultName = "";
                _dupeProfileData = "";
                _noManualData = "";
                _effSupplyData = "";
                try
                {
                    string path = FilePath;
                    if (!File.Exists(path)) return;
                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string s = (lines[i] ?? "").Trim();
                        if (s.Length == 0 || s[0] == '#' || s[0] == ';') continue;
                        int eq = s.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = s.Substring(0, eq).Trim();
                        string v = s.Substring(eq + 1).Trim();
                        if (k.StartsWith("Feature.", StringComparison.OrdinalIgnoreCase))
                        {
                            _toggles[k.Substring(8)] = ParseBool(v, false);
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
                        }
                        else if (string.Equals(k, "DupeProfile.ApplyMode", StringComparison.OrdinalIgnoreCase))
                        {
                            _dupeProfileApplyMode = string.Equals(v, "auto", StringComparison.OrdinalIgnoreCase) ? "auto" : "manual";
                        }
                        else if (string.Equals(k, "DupeProfile.DefaultName", StringComparison.OrdinalIgnoreCase))
                        {
                            _dupeProfileDefaultName = v ?? "";
                        }
                        else if (string.Equals(k, "DupeProfile.Data", StringComparison.OrdinalIgnoreCase))
                        {
                            _dupeProfileData = v ?? "";
                        }
                        else if (string.Equals(k, "Logistics.NoManual", StringComparison.OrdinalIgnoreCase))
                        {
                            _noManualData = v ?? "";
                        }
                        else if (string.Equals(k, "Logistics.EffSupply", StringComparison.OrdinalIgnoreCase))
                        {
                            _effSupplyData = v ?? "";
                        }
                    }
                }
                catch { }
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
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# ONI-Trainer feature state");
                foreach (FeatureDefinition def in FeatureRegistry.All)
                    sb.AppendLine("Feature." + def.Key + "=" + (IsEnabledLocked(def) ? "1" : "0"));
                string[] favs = new string[_favorites.Count];
                for (int i = 0; i < _favorites.Count; i++) favs[i] = _favorites[i].ToString();
                sb.AppendLine("FavElements=" + string.Join(",", favs));
                sb.AppendLine("ResearchQueue=" + string.Join(",", _researchQueue.ToArray()));
                sb.AppendLine("DupeProfile.ApplyMode=" + _dupeProfileApplyMode);
                sb.AppendLine("DupeProfile.DefaultName=" + (_dupeProfileDefaultName ?? ""));
                sb.AppendLine("DupeProfile.Data=" + (_dupeProfileData ?? ""));
                sb.AppendLine("Logistics.NoManual=" + (_noManualData ?? ""));
                sb.AppendLine("Logistics.EffSupply=" + (_effSupplyData ?? ""));
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
