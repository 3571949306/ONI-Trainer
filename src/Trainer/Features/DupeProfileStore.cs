using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ONITrainer.Features
{
    public enum DupeProfileApplyMode
    {
        Manual = 0,
        Auto = 1
    }

    public sealed class SkillGroupDto
    {
        public string Id = "";
        public string Name = "";
        public bool AllowAsAptitude = true;

        public override string ToString()
        {
            return string.IsNullOrEmpty(Name) ? Id : (Name + " (" + Id + ")");
        }
    }

    public sealed class TraitCatalogDto
    {
        public string Id = "";
        public string Name = "";
        public bool Positive;
        public string Category = "";
        public string Description = "";

        public override string ToString()
        {
            string tag = Positive ? "[+] " : "[-] ";
            string cat = string.IsNullOrEmpty(Category) ? "" : (" · " + Category);
            return tag + (string.IsNullOrEmpty(Name) ? Id : Name) + cat;
        }
    }

    public sealed class TraitRuleDto
    {
        public string Id = "";
        public string Category = "";
        public readonly HashSet<string> RequiredDlcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> ForbiddenDlcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> MutuallyExclusiveTraits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> MutuallyExclusiveAptitudes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class DupeProfile
    {
        public string Name = "";
        public string Model = "standard"; // "standard" | "bionic"
        public bool UseRandomRange;
        public readonly Dictionary<string, int> AttrMin = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> AttrMax = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Aptitudes = new List<string>();
        public readonly List<string> Traits = new List<string>();
        public string StressTrait = "";
        public string JoyTrait = "";
        public bool IsBuiltIn;

        public DupeProfile Clone()
        {
            DupeProfile copy = new DupeProfile
            {
                Name = Name,
                Model = Model,
                UseRandomRange = UseRandomRange,
                StressTrait = StressTrait,
                JoyTrait = JoyTrait,
                IsBuiltIn = IsBuiltIn
            };
            foreach (KeyValuePair<string, int> kv in AttrMin) copy.AttrMin[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, int> kv in AttrMax) copy.AttrMax[kv.Key] = kv.Value;
            copy.Aptitudes.AddRange(Aptitudes);
            copy.Traits.AddRange(Traits);
            return copy;
        }
    }

    // 打印舱方案存储、掷骰、Payload 编码与冲突校验（复用 features.ini 持久化）
    internal static class DupeProfileStore
    {
        public static readonly string[,] AttrDefs = new string[,]
        {
            { "Construction", "建造" },
            { "Digging", "挖掘" },
            { "Machinery", "机械" },
            { "Athletics", "运动" },
            { "Learning", "科学" },
            { "Cooking", "烹饪" },
            { "Caring", "医疗" },
            { "Strength", "力量" },
            { "Art", "创作" },
            { "Botanist", "农业" },
            { "Ranching", "畜牧" },
            { "SpaceNavigation", "驾驶" }
        };

        static readonly object _lock = new object();
        static readonly List<DupeProfile> _profiles = new List<DupeProfile>();
        static bool _loaded;

        public static event Action Changed;

        public static string ModelDisplay(string model)
        {
            return string.Equals(model, "bionic", StringComparison.OrdinalIgnoreCase) ? "仿生复制人" : "普通复制人";
        }

        public static string AttrLabel(string attrId)
        {
            for (int i = 0; i < AttrDefs.GetLength(0); i++)
            {
                if (string.Equals(AttrDefs[i, 0], attrId, StringComparison.OrdinalIgnoreCase))
                    return AttrDefs[i, 1];
            }
            return attrId ?? "";
        }

        public static DupeProfileApplyMode ApplyMode
        {
            get
            {
                return string.Equals(FeatureSettings.GetDupeProfileApplyMode(), "auto", StringComparison.OrdinalIgnoreCase)
                    ? DupeProfileApplyMode.Auto
                    : DupeProfileApplyMode.Manual;
            }
            set
            {
                FeatureSettings.SetDupeProfileApplyMode(value == DupeProfileApplyMode.Auto ? "auto" : "manual");
                RaiseChanged();
            }
        }

        public static string DefaultProfileName
        {
            get { return FeatureSettings.GetDupeProfileDefaultName(); }
            set
            {
                FeatureSettings.SetDupeProfileDefaultName(value ?? "");
                RaiseChanged();
            }
        }

        internal static void ResetCache()
        {
            lock (_lock)
            {
                _loaded = false;
                _profiles.Clear();
            }
        }

        static void EnsureLoadedLocked()
        {
            if (_loaded) return;
            _loaded = true;
            _profiles.Clear();

            string b64 = FeatureSettings.GetDupeProfileDataBase64();
            if (string.IsNullOrEmpty(b64))
            {
                SeedBuiltInsLocked();
                return;
            }

            try
            {
                string raw = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                if (raw.Trim() == "#EMPTY#") return;
                ParseSerializedLocked(raw);
            }
            catch
            {
                SeedBuiltInsLocked();
            }
        }

        static void SeedBuiltInsLocked()
        {
            _profiles.Clear();

            DupeProfile p1 = new DupeProfile
            {
                Name = "示例：万能建造工",
                Model = "standard",
                UseRandomRange = true,
                StressTrait = "UglyCrier",
                JoyTrait = "SuperProductive",
                IsBuiltIn = true
            };
            SetAttrRange(p1, "Construction", 8, 12);
            SetAttrRange(p1, "Digging", 8, 12);
            SetAttrRange(p1, "Machinery", 5, 9);
            SetAttrRange(p1, "Athletics", 4, 8);
            SetAttrRange(p1, "Learning", 3, 6);
            SetAttrRange(p1, "Strength", 5, 8);
            p1.Aptitudes.AddRange(new[] { "Building", "Mining", "Technicals" });
            p1.Traits.AddRange(new[] { "FastLearner", "StrongArm" });

            DupeProfile p2 = new DupeProfile
            {
                Name = "示例：初期科研专精",
                Model = "standard",
                UseRandomRange = true,
                StressTrait = "UglyCrier",
                JoyTrait = "BalloonArtist",
                IsBuiltIn = true
            };
            SetAttrRange(p2, "Learning", 10, 14);
            SetAttrRange(p2, "Athletics", 4, 8);
            SetAttrRange(p2, "Construction", 3, 6);
            SetAttrRange(p2, "Machinery", 3, 6);
            p2.Aptitudes.AddRange(new[] { "Research", "Building" });
            p2.Traits.AddRange(new[] { "FastLearner", "EarlyBird" });

            _profiles.Add(p1);
            _profiles.Add(p2);
        }

        static void SetAttrRange(DupeProfile p, string attrId, int mn, int mx)
        {
            p.AttrMin[attrId] = Math.Max(0, Math.Min(99, mn));
            p.AttrMax[attrId] = Math.Max(0, Math.Min(99, mx));
        }

        static void ParseSerializedLocked(string raw)
        {
            string[] blocks = raw.Split(new[] { "\n---PROFILE---\n", "\r\n---PROFILE---\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            for (int b = 0; b < blocks.Length; b++)
            {
                string block = blocks[b].Trim();
                if (block.Length == 0 || block == "#EMPTY#") continue;
                DupeProfile p = new DupeProfile();
                string[] lines = block.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    if (k == "Name") p.Name = v;
                    else if (k == "Model") p.Model = string.Equals(v, "bionic", StringComparison.OrdinalIgnoreCase) ? "bionic" : "standard";
                    else if (k == "Range") p.UseRandomRange = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "BuiltIn") p.IsBuiltIn = v == "1";
                    else if (k == "Stress") p.StressTrait = v;
                    else if (k == "Joy") p.JoyTrait = v;
                    else if (k == "Aptitudes")
                    {
                        foreach (string it in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string id = it.Trim();
                            if (id.Length > 0 && !p.Aptitudes.Contains(id)) p.Aptitudes.Add(id);
                        }
                    }
                    else if (k == "Traits")
                    {
                        foreach (string it in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string id = it.Trim();
                            if (id.Length > 0 && !p.Traits.Contains(id)) p.Traits.Add(id);
                        }
                    }
                    else if (k == "Attrs")
                    {
                        foreach (string pair in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int c = pair.IndexOf(':');
                            if (c <= 0) continue;
                            string aid = pair.Substring(0, c).Trim();
                            string rhs = pair.Substring(c + 1).Trim();
                            int tilde = rhs.IndexOf('~');
                            int mn = 0, mx = 0;
                            if (tilde >= 0)
                            {
                                int.TryParse(rhs.Substring(0, tilde), NumberStyles.Integer, CultureInfo.InvariantCulture, out mn);
                                int.TryParse(rhs.Substring(tilde + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out mx);
                            }
                            else
                            {
                                int.TryParse(rhs, NumberStyles.Integer, CultureInfo.InvariantCulture, out mn);
                                mx = mn;
                            }
                            SetAttrRange(p, aid, mn, mx);
                        }
                    }
                }
                if (!string.IsNullOrEmpty(p.Name)) _profiles.Add(p);
            }
        }

        static void SaveLocked()
        {
            if (_profiles.Count == 0)
            {
                FeatureSettings.SetDupeProfileDataBase64(Convert.ToBase64String(Encoding.UTF8.GetBytes("#EMPTY#")));
                return;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _profiles.Count; i++)
            {
                DupeProfile p = _profiles[i];
                if (i > 0) sb.Append("\n---PROFILE---\n");
                sb.Append("Name=").Append((p.Name ?? "").Replace('\r', ' ').Replace('\n', ' ')).Append('\n');
                sb.Append("Model=").Append(p.Model == "bionic" ? "bionic" : "standard").Append('\n');
                sb.Append("Range=").Append(p.UseRandomRange ? "1" : "0").Append('\n');
                sb.Append("BuiltIn=").Append(p.IsBuiltIn ? "1" : "0").Append('\n');
                sb.Append("Stress=").Append(p.StressTrait ?? "").Append('\n');
                sb.Append("Joy=").Append(p.JoyTrait ?? "").Append('\n');
                sb.Append("Aptitudes=").Append(string.Join(",", p.Aptitudes.ToArray())).Append('\n');
                sb.Append("Traits=").Append(string.Join(",", p.Traits.ToArray())).Append('\n');

                StringBuilder attrSb = new StringBuilder();
                int n = AttrDefs.GetLength(0);
                for (int a = 0; a < n; a++)
                {
                    string aid = AttrDefs[a, 0];
                    int mn, mx;
                    p.AttrMin.TryGetValue(aid, out mn);
                    if (!p.AttrMax.TryGetValue(aid, out mx)) mx = mn;
                    if (mn == 0 && mx == 0) continue;
                    if (attrSb.Length > 0) attrSb.Append(',');
                    attrSb.Append(aid).Append(':').Append(mn.ToString(CultureInfo.InvariantCulture))
                          .Append('~').Append(mx.ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("Attrs=").Append(attrSb.ToString()).Append('\n');
            }
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
            FeatureSettings.SetDupeProfileDataBase64(b64);
        }

        public static List<DupeProfile> GetAll()
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                List<DupeProfile> copy = new List<DupeProfile>(_profiles.Count);
                for (int i = 0; i < _profiles.Count; i++) copy.Add(_profiles[i].Clone());
                return copy;
            }
        }

        public static DupeProfile GetByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (_lock)
            {
                EnsureLoadedLocked();
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
                        return _profiles[i].Clone();
                }
                return null;
            }
        }

        public static DupeProfile GetDefaultProfile()
        {
            string defName = DefaultProfileName;
            if (string.IsNullOrEmpty(defName)) return null;
            return GetByName(defName);
        }

        public static void SaveOrUpdate(DupeProfile profile, string originalName = null)
        {
            if (profile == null || string.IsNullOrEmpty((profile.Name ?? "").Trim())) return;
            DupeProfile clean = profile.Clone();
            clean.Name = clean.Name.Replace('\r', ' ').Replace('\n', ' ').Trim();
            bool renamedDefault = false;

            lock (_lock)
            {
                EnsureLoadedLocked();
                int idx = -1;
                if (!string.IsNullOrEmpty(originalName))
                    idx = _profiles.FindIndex(x => string.Equals(x.Name, originalName, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                    idx = _profiles.FindIndex(x => string.Equals(x.Name, clean.Name, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) _profiles[idx] = clean;
                else _profiles.Add(clean);

                if (!string.IsNullOrEmpty(originalName) &&
                    !string.Equals(originalName, clean.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(FeatureSettings.GetDupeProfileDefaultName(), originalName, StringComparison.OrdinalIgnoreCase))
                {
                    renamedDefault = true;
                }
                SaveLocked();
            }

            if (renamedDefault) FeatureSettings.SetDupeProfileDefaultName(clean.Name);
            RaiseChanged();
        }

        public static bool Delete(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            bool removed;
            bool clearDefault = false;
            lock (_lock)
            {
                EnsureLoadedLocked();
                int before = _profiles.Count;
                _profiles.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                removed = _profiles.Count != before;
                if (removed)
                {
                    if (string.Equals(FeatureSettings.GetDupeProfileDefaultName(), name, StringComparison.OrdinalIgnoreCase))
                        clearDefault = true;
                    SaveLocked();
                }
            }
            if (clearDefault) FeatureSettings.SetDupeProfileDefaultName("");
            if (removed) RaiseChanged();
            return removed;
        }

        public static Dictionary<string, int> RollAttributes(DupeProfile p, Random rng)
        {
            Dictionary<string, int> res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (p == null) return res;
            if (rng == null) rng = new Random();
            int n = AttrDefs.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                string aid = AttrDefs[i, 0];
                int mn, mx;
                p.AttrMin.TryGetValue(aid, out mn);
                if (!p.AttrMax.TryGetValue(aid, out mx)) mx = mn;
                mn = Math.Max(0, Math.Min(99, mn));
                mx = Math.Max(0, Math.Min(99, mx));
                if (mn > mx)
                {
                    int t = mn; mn = mx; mx = t;
                }
                res[aid] = p.UseRandomRange ? rng.Next(mn, mx + 1) : mn;
            }
            return res;
        }

        public static string EncodePayloadBase64(DupeProfile p, Dictionary<string, int> rolledAttrs)
        {
            if (p == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("m=").Append(string.Equals(p.Model, "bionic", StringComparison.OrdinalIgnoreCase) ? "bionic" : "standard").Append('\n');
            StringBuilder attrSb = new StringBuilder();
            int n = AttrDefs.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                string aid = AttrDefs[i, 0];
                int val = 0;
                if (rolledAttrs != null) rolledAttrs.TryGetValue(aid, out val);
                else p.AttrMin.TryGetValue(aid, out val);
                val = Math.Max(0, Math.Min(99, val));
                if (attrSb.Length > 0) attrSb.Append(',');
                attrSb.Append(aid).Append(':').Append(val.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append("a=").Append(attrSb.ToString()).Append('\n');
            if (p.Aptitudes.Count > 0) sb.Append("p=").Append(string.Join(",", p.Aptitudes.ToArray())).Append('\n');
            if (p.Traits.Count > 0) sb.Append("t=").Append(string.Join(",", p.Traits.ToArray())).Append('\n');
            if (!string.IsNullOrEmpty(p.StressTrait)) sb.Append("s=").Append(p.StressTrait).Append('\n');
            if (!string.IsNullOrEmpty(p.JoyTrait)) sb.Append("j=").Append(p.JoyTrait).Append('\n');
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static List<string> ValidateProfile(
            DupeProfile p,
            bool dlc3Active,
            Dictionary<string, TraitRuleDto> rules,
            Dictionary<string, string> traitNames = null,
            Dictionary<string, string> skillGroupNames = null)
        {
            List<string> issues = new List<string>();
            if (p == null) return issues;

            bool isBionic = string.Equals(p.Model, "bionic", StringComparison.OrdinalIgnoreCase);
            if (isBionic && !dlc3Active)
                issues.Add("当前存档未启用仿生包（DLC3），无法套用「仿生复制人」模板。");

            if (rules != null)
            {
                HashSet<string> chosenTraits = new HashSet<string>(p.Traits, StringComparer.OrdinalIgnoreCase);
                HashSet<string> chosenApts = new HashSet<string>(p.Aptitudes, StringComparer.OrdinalIgnoreCase);
                HashSet<string> reportedPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string tid in p.Traits)
                {
                    TraitRuleDto rule;
                    if (!rules.TryGetValue(tid, out rule) || rule == null) continue;
                    string tLabel = ResolveLabel(tid, traitNames);

                    bool isBionicTrait = string.Equals(rule.Category, "BIONICUPGRADETRAITS", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(rule.Category, "BIONICBUGTRAITS", StringComparison.OrdinalIgnoreCase)
                        || rule.RequiredDlcs.Contains("DLC3_ID");
                    if (isBionicTrait && !isBionic)
                        issues.Add("特质「" + tLabel + "」仅适用于仿生复制人，普通复制人无法携带。");
                    if (isBionicTrait && !dlc3Active)
                        issues.Add("特质「" + tLabel + "」需要存档启用仿生包（DLC3）。");
                    if (isBionic && rule.ForbiddenDlcs.Contains("DLC3_ID"))
                        issues.Add("特质「" + tLabel + "」与仿生复制人（DLC3）不兼容。");

                    foreach (string mutTr in rule.MutuallyExclusiveTraits)
                    {
                        if (!chosenTraits.Contains(mutTr) || string.Equals(mutTr, tid, StringComparison.OrdinalIgnoreCase)) continue;
                        string pairKey = string.Compare(tid, mutTr, StringComparison.OrdinalIgnoreCase) <= 0
                            ? (tid + "|" + mutTr) : (mutTr + "|" + tid);
                        if (reportedPairs.Add(pairKey))
                            issues.Add("特质「" + tLabel + "」与「" + ResolveLabel(mutTr, traitNames) + "」互斥。");
                    }

                    foreach (string mutApt in rule.MutuallyExclusiveAptitudes)
                    {
                        if (!chosenApts.Contains(mutApt)) continue;
                        issues.Add("特质「" + tLabel + "」与技能兴趣「" + ResolveLabel(mutApt, skillGroupNames) + "」互斥。");
                    }
                }
            }
            return issues;
        }

        static string ResolveLabel(string id, Dictionary<string, string> map)
        {
            string nm;
            if (map != null && map.TryGetValue(id, out nm) && !string.IsNullOrEmpty(nm)) return nm;
            return id;
        }

        static void RaiseChanged()
        {
            Action cb = Changed;
            if (cb != null)
            {
                try { cb(); }
                catch { }
            }
        }
    }
}
