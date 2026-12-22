using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ONITrainer.Features
{
    public sealed class ImmigrantSlotDto
    {
        public int Index;
        public bool IsPackage;
        public bool Staged;
        public string Name = "";
        public string OriginalName = "";
        public string Model = "Minion";
        public readonly Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<KeyValuePair<string, string>> Aptitudes = new List<KeyValuePair<string, string>>();
        public readonly List<TraitCatalogDto> Traits = new List<TraitCatalogDto>();
        public string StressId = "";
        public string StressName = "";
        public string JoyId = "";
        public string JoyName = "";
        public string PackageItemId = "";
        public string PackageItemName = "";
        public string PackageQuantity = "";

        public bool IsBionic
        {
            get { return !string.IsNullOrEmpty(Model) && Model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0; }
        }
    }

    public sealed class ImmigrantScreenState
    {
        public bool Available;
        public float TimeBeforeSpawn;
        public bool ScreenOpen;
        public bool Dlc3Active;
        public int ScreenHash;
        public bool CanWrite;
        public int TotalCount;
        public bool BatchApplied;
        public readonly List<ImmigrantSlotDto> Slots = new List<ImmigrantSlotDto>();

        public int StagedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Slots.Count; i++)
                    if (!Slots[i].IsPackage && Slots[i].Staged) n++;
                return n;
            }
        }
    }

    public sealed class LiveDupeSummary
    {
        public int InstId;
        public string Name = "";
        public string Model = "Minion";

        public bool IsBionic
        {
            get { return !string.IsNullOrEmpty(Model) && Model.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        public override string ToString()
        {
            return (string.IsNullOrEmpty(Name) ? ("复制人#" + InstId) : Name) + (IsBionic ? " [仿生]" : " [普通]");
        }
    }

    // M1-③ 服务层：桥接协议解析 + 非阻塞打印舱自动套用守护
    internal sealed class ImmigrantsService : IDisposable
    {
        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        System.Windows.Forms.Timer _watchTimer;
        bool _featureEnabled;
        int _epoch;
        int _watcherBusy;
        readonly object _autoGate = new object();
        readonly HashSet<int> _autoAppliedHashes = new HashSet<int>();
        bool _disposed;

        List<SkillGroupDto> _cachedSkillGroups;
        List<TraitCatalogDto> _cachedTraitCatalog;
        Dictionary<string, TraitRuleDto> _cachedTraitRules;

        public ImmigrantsService(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
        }

        public void SyncAutoApplyState(bool featureEnabled)
        {
            _featureEnabled = featureEnabled;
            bool needWatch = !_disposed
                && featureEnabled
                && DupeProfileStore.ApplyMode == DupeProfileApplyMode.Auto
                && !string.IsNullOrEmpty(DupeProfileStore.DefaultProfileName)
                && _getBridge() != null;

            if (needWatch)
            {
                if (_watchTimer == null)
                {
                    _watchTimer = new System.Windows.Forms.Timer { Interval = 1200 };
                    _watchTimer.Tick += OnWatchTick;
                }
                if (!_watchTimer.Enabled) _watchTimer.Start();
            }
            else if (_watchTimer != null && _watchTimer.Enabled)
            {
                _watchTimer.Stop();
            }
        }

        public void ResetForSaveChange(string reason)
        {
            Interlocked.Increment(ref _epoch);
            lock (_autoGate) { _autoAppliedHashes.Clear(); }
            _cachedSkillGroups = null;
            _cachedTraitCatalog = null;
            _cachedTraitRules = null;
            if (_watchTimer != null && _watchTimer.Enabled) _watchTimer.Stop();

            Bridge br = _getBridge();
            if (br != null)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        string dummy;
                        br.RunHelperCmd("IMMIGRANT_CLEAR_STAGED", out dummy, 1500);
                    }
                    catch { }
                });
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_watchTimer != null)
            {
                try { _watchTimer.Stop(); _watchTimer.Dispose(); } catch { }
                _watchTimer = null;
            }
        }

        void OnWatchTick(object sender, EventArgs e)
        {
            if (_disposed || !_featureEnabled || DupeProfileStore.ApplyMode != DupeProfileApplyMode.Auto) return;
            if (string.IsNullOrEmpty(DupeProfileStore.DefaultProfileName)) return;
            Bridge br = _getBridge();
            if (br == null) return;
            if (Interlocked.CompareExchange(ref _watcherBusy, 1, 0) != 0) return;

            int epochSnap = _epoch;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    TryAutoApplyWorker(br, epochSnap);
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _watcherBusy, 0);
                }
            });
        }

        void TryAutoApplyWorker(Bridge br, int epochSnap)
        {
            if (_disposed || epochSnap != _epoch) return;
            string err;
            ImmigrantScreenState st;
            if (!QueryState(br, out st, out err) || st == null) return;
            if (epochSnap != _epoch) return;
            if (!st.ScreenOpen || !st.CanWrite || st.ScreenHash == 0 || st.BatchApplied)
                return;
            lock (_autoGate)
            {
                if (_autoAppliedHashes.Contains(st.ScreenHash)) return;
            }

            if (DupeProfileStore.ApplyMode != DupeProfileApplyMode.Auto) return;
            DupeProfile prof = DupeProfileStore.GetDefaultProfile();
            if (prof == null) return;

            ImmigrantSlotDto firstChar = null;
            for (int i = 0; i < st.Slots.Count; i++)
            {
                if (!st.Slots[i].IsPackage) { firstChar = st.Slots[i]; break; }
            }
            if (firstChar == null)
            {
                if (st.TotalCount > 0 && st.Slots.Count < st.TotalCount)
                    return; // Containers still finishing DelayedGeneration
                lock (_autoGate) { _autoAppliedHashes.Add(st.ScreenHash); }
                return;
            }

            if (string.Equals(prof.Model, "bionic", StringComparison.OrdinalIgnoreCase) && !st.Dlc3Active)
            {
                lock (_autoGate) { _autoAppliedHashes.Add(st.ScreenHash); }
                if (_log != null)
                    _log("[工坊] 自动套用已跳过：默认方案「" + prof.Name + "」为仿生型号，当前存档未启用仿生 DLC3");
                return;
            }

            Dictionary<string, int> rolled = DupeProfileStore.RollAttributes(prof, new Random());
            string b64 = DupeProfileStore.EncodePayloadBase64(prof, rolled);
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "IMMIGRANT_APPLY_PROFILE {0} 2 {1}", firstChar.Index, b64),
                out err, 5000);

            if (resp == null && err != null && err.IndexOf("container-initializing", StringComparison.OrdinalIgnoreCase) >= 0)
                return; // Retry once on next tick after DelayedGeneration finishes

            lock (_autoGate) { _autoAppliedHashes.Add(st.ScreenHash); }
            if (resp != null)
            {
                if (!resp.StartsWith("skipped-already-applied", StringComparison.OrdinalIgnoreCase) && _log != null)
                    _log("[工坊] 打印舱打开，已自动套用方案「" + prof.Name + "」→ 槽位 " + (firstChar.Index + 1));
            }
            else if (err != null && _log != null)
            {
                _log("[工坊] 自动套用方案失败：" + HumanizeHelperError(err));
            }
        }

        public bool QueryState(out ImmigrantScreenState state, out string err)
        {
            return QueryState(_getBridge(), out state, out err);
        }

        public bool QueryState(Bridge br, out ImmigrantScreenState state, out string err)
        {
            state = null;
            if (br == null) { err = "未连接游戏存档"; return false; }
            string resp = br.RunHelperCmd("IMMIGRANT_STATE", out err, 5000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            state = ParseState("OK " + resp);
            return state != null;
        }

        public List<SkillGroupDto> GetSkillGroups(out string err)
        {
            err = null;
            if (_cachedSkillGroups != null && _cachedSkillGroups.Count > 0) return _cachedSkillGroups;
            Bridge br = _getBridge();
            if (br != null)
            {
                string resp = br.RunHelperCmd("SKILLGROUPS", out err, 5000);
                if (resp == null && err != null && err.IndexOf("not-in-save", StringComparison.OrdinalIgnoreCase) >= 0)
                    resp = br.RunMenuCmd("SKILLGROUPS", out err, 5000);
                if (resp != null)
                {
                    List<SkillGroupDto> parsed = ParseSkillGroups("OK " + resp);
                    if (parsed.Count > 0) { _cachedSkillGroups = parsed; return parsed; }
                }
            }
            return DupeProfileStore.BuildDefaultSkillGroups();
        }

        public List<TraitCatalogDto> GetTraitCatalog(out string err)
        {
            err = null;
            if (_cachedTraitCatalog != null && _cachedTraitCatalog.Count > 0) return _cachedTraitCatalog;
            Bridge br = _getBridge();
            if (br != null)
            {
                string resp = br.RunHelperCmd("TRAITCATALOG", out err, 6000);
                if (resp == null && err != null && err.IndexOf("not-in-save", StringComparison.OrdinalIgnoreCase) >= 0)
                    resp = br.RunMenuCmd("TRAITCATALOG", out err, 6000);
                if (resp != null)
                {
                    List<TraitCatalogDto> parsed = ParseTraitCatalog("OK " + resp);
                    if (parsed.Count > 0) { _cachedTraitCatalog = parsed; return parsed; }
                }
            }
            return DupeProfileStore.BuildDefaultTraitCatalog();
        }

        public Dictionary<string, TraitRuleDto> GetTraitRules(out string err)
        {
            err = null;
            if (_cachedTraitRules != null && _cachedTraitRules.Count > 0) return _cachedTraitRules;
            Bridge br = _getBridge();
            if (br != null)
            {
                string resp = br.RunHelperCmd("TRAITRULES", out err, 5000);
                if (resp == null && err != null && err.IndexOf("not-in-save", StringComparison.OrdinalIgnoreCase) >= 0)
                    resp = br.RunMenuCmd("TRAITRULES", out err, 5000);
                if (resp != null)
                {
                    Dictionary<string, TraitRuleDto> parsed = ParseTraitRules("OK " + resp);
                    if (parsed.Count > 0) { _cachedTraitRules = parsed; return parsed; }
                }
            }
            return new Dictionary<string, TraitRuleDto>(StringComparer.OrdinalIgnoreCase);
        }

        public List<LiveDupeSummary> GetLiveDupes(out string err)
        {
            err = null;
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return new List<LiveDupeSummary>(); }
            string resp = br.RunHelperCmd("DUPELIST", out err, 5000);
            if (resp == null) { err = HumanizeHelperError(err); return new List<LiveDupeSummary>(); }
            return ParseLiveDupes("OK " + resp);
        }

        public bool ActivatePodNow(out string err)
        {
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return false; }
            string resp = br.RunHelperCmd("PRINTPOD", out err, 4000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            return true;
        }

        public ImmigrantSlotDto RerollPreview(int slotIndex, string modelArg, string aptId, out string err)
        {
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return null; }
            string m = string.IsNullOrEmpty(modelArg) ? "auto" : modelArg;
            string a = string.IsNullOrEmpty(aptId) ? "-" : aptId;
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "IMMIGRANT_REROLL_PREVIEW {0} {1} {2}", slotIndex, m, a),
                out err, 6000);
            if (resp == null) { err = HumanizeHelperError(err); return null; }
            string[] lines = resp.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                ImmigrantSlotDto dto = ParseSlotLine(lines[i].Trim());
                if (dto != null) return dto;
            }
            err = "重抽预览返回格式异常";
            return null;
        }

        public int Commit(string slotOrAll, out string err)
        {
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return -1; }
            string resp = br.RunHelperCmd("IMMIGRANT_COMMIT " + slotOrAll, out err, 5000);
            if (resp == null) { err = HumanizeHelperError(err); return -1; }
            int colon = resp.IndexOf(':');
            int n = 0;
            if (colon >= 0) int.TryParse(resp.Substring(colon + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            return n;
        }

        public bool Discard(string slotOrAll, out string err)
        {
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return false; }
            string resp = br.RunHelperCmd("IMMIGRANT_DISCARD " + slotOrAll, out err, 4000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            return true;
        }

        public bool ReshufflePackage(int slotIndex, out string err)
        {
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return false; }
            string resp = br.RunHelperCmd("IMMIGRANT_RESHUFFLE_PKG " + slotIndex.ToString(CultureInfo.InvariantCulture), out err, 5000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            return true;
        }

        public bool ApplyProfileToSlot(int slotIndex, bool commit, DupeProfile p, Dictionary<string, int> rolledAttrs, out string appliedSummary, out string err)
        {
            appliedSummary = "";
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return false; }
            string b64 = DupeProfileStore.EncodePayloadBase64(p, rolledAttrs);
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "IMMIGRANT_APPLY_PROFILE {0} {1} {2}", slotIndex, commit ? 1 : 0, b64),
                out err, 6000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            int c = resp.IndexOf(':');
            appliedSummary = c >= 0 ? resp.Substring(c + 1).Trim() : resp;
            return true;
        }

        public bool ApplyProfileToLive(int instId, DupeProfile p, Dictionary<string, int> rolledAttrs, out string appliedSummary, out string err)
        {
            appliedSummary = "";
            Bridge br = _getBridge();
            if (br == null) { err = "未连接游戏存档"; return false; }
            string b64 = DupeProfileStore.EncodePayloadBase64(p, rolledAttrs);
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "DUPPROFILE_APPLY_LIVE {0} {1}", instId, b64),
                out err, 6000);
            if (resp == null) { err = HumanizeHelperError(err); return false; }
            int c = resp.IndexOf(':');
            appliedSummary = c >= 0 ? resp.Substring(c + 1).Trim() : resp;
            return true;
        }

        public static string HumanizeHelperError(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "游戏进程未响应";
            if (raw.IndexOf("screen-closed", StringComparison.OrdinalIgnoreCase) >= 0)
                return "游戏内「选择殖民地补给 / 开局选人」界面未打开，请先激活打印舱并点开选人界面后再试";
            if (raw.IndexOf("dlc3-inactive", StringComparison.OrdinalIgnoreCase) >= 0)
                return "当前存档未启用仿生包（DLC3），无法使用仿生复制人";
            if (raw.IndexOf("model-mismatch", StringComparison.OrdinalIgnoreCase) >= 0)
                return "型号不匹配：不能把普通方案套用到仿生复制人，或反之";
            if (raw.IndexOf("readonly-unsupported", StringComparison.OrdinalIgnoreCase) >= 0)
                return "当前游戏版本暂不支持写入打印舱候选（已自动降级为只读预览）";
            if (raw.IndexOf("not-staged", StringComparison.OrdinalIgnoreCase) >= 0)
                return "该槽位暂无暂存的新候选";
            if (raw.IndexOf("not-char-slot", StringComparison.OrdinalIgnoreCase) >= 0)
                return "该槽位是补给包而不是复制人，无法套用复制人方案";
            if (raw.IndexOf("no-char-slot", StringComparison.OrdinalIgnoreCase) >= 0)
                return "当前打印舱没有可用的复制人槽位（全是补给包）";
            return Ui.UiMessage.Humanize(raw);
        }

        // ---------------- 协议解析器（静态，可单测） ----------------

        internal static ImmigrantScreenState ParseState(string raw)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("OK", StringComparison.Ordinal)) return null;
            ImmigrantScreenState st = new ImmigrantScreenState();
            string[] lines = raw.Split('\n');
            string hdr = lines[0].Length > 2 ? lines[0].Substring(2).Trim() : "";
            string[] tokens = hdr.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                int colon = tokens[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = tokens[i].Substring(0, colon).Trim();
                string v = tokens[i].Substring(colon + 1).Trim();
                int iv;
                float fv;
                if (k == "available") st.Available = v == "1";
                else if (k == "time" && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) st.TimeBeforeSpawn = fv;
                else if (k == "open") st.ScreenOpen = v == "1";
                else if (k == "dlc3") st.Dlc3Active = v == "1";
                else if (k == "screenHash" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) st.ScreenHash = iv;
                else if (k == "canWrite") st.CanWrite = v == "1";
                else if (k == "count" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) st.TotalCount = iv;
                else if (k == "batchApplied") st.BatchApplied = v == "1";
            }

            for (int i = 1; i < lines.Length; i++)
            {
                ImmigrantSlotDto slot = ParseSlotLine(lines[i].Trim());
                if (slot != null) st.Slots.Add(slot);
            }
            return st;
        }

        internal static ImmigrantSlotDto ParseSlotLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] cols = line.Split('|');
            if (cols.Length < 6) return null;
            int idx;
            if (!int.TryParse(cols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx)) return null;

            if (cols[0] == "PKG")
            {
                return new ImmigrantSlotDto
                {
                    Index = idx,
                    IsPackage = true,
                    PackageItemId = cols[3],
                    PackageItemName = cols[4],
                    PackageQuantity = cols[5]
                };
            }
            if (cols[0] != "CHAR" || cols.Length < 10) return null;

            ImmigrantSlotDto dto = new ImmigrantSlotDto
            {
                Index = idx,
                IsPackage = false,
                Staged = cols[2] == "1",
                Name = cols[3],
                Model = cols[4],
                OriginalName = cols.Length > 10 ? cols[10] : cols[3]
            };

            foreach (string pair in cols[5].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = pair.IndexOf(':');
                if (c <= 0) continue;
                int val;
                if (int.TryParse(pair.Substring(c + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                    dto.Attrs[pair.Substring(0, c).Trim()] = val;
            }

            foreach (string pair in cols[6].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = pair.IndexOf(':');
                if (c <= 0) continue;
                dto.Aptitudes.Add(new KeyValuePair<string, string>(
                    pair.Substring(0, c).Trim(),
                    pair.Substring(c + 1).Trim()));
            }

            foreach (string item in cols[7].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] tp = item.Split(':');
                if (tp.Length < 2) continue;
                dto.Traits.Add(new TraitCatalogDto
                {
                    Id = tp[0].Trim(),
                    Name = tp[1].Trim(),
                    Positive = tp.Length > 2 && tp[2] == "1"
                });
            }

            if (!string.IsNullOrEmpty(cols[8]))
            {
                int c = cols[8].IndexOf(':');
                dto.StressId = c > 0 ? cols[8].Substring(0, c).Trim() : cols[8];
                dto.StressName = c > 0 ? cols[8].Substring(c + 1).Trim() : cols[8];
            }
            if (!string.IsNullOrEmpty(cols[9]))
            {
                int c = cols[9].IndexOf(':');
                dto.JoyId = c > 0 ? cols[9].Substring(0, c).Trim() : cols[9];
                dto.JoyName = c > 0 ? cols[9].Substring(c + 1).Trim() : cols[9];
            }
            return dto;
        }

        internal static List<SkillGroupDto> ParseSkillGroups(string raw)
        {
            List<SkillGroupDto> list = new List<SkillGroupDto>();
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("OK", StringComparison.Ordinal)) return list;
            string[] lines = raw.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] cols = line.Split('|');
                if (cols.Length < 2 || string.IsNullOrEmpty(cols[0])) continue;
                list.Add(new SkillGroupDto
                {
                    Id = cols[0].Trim(),
                    Name = cols[1].Trim(),
                    AllowAsAptitude = cols.Length < 3 || cols[2] == "1"
                });
            }
            return list;
        }

        internal static Dictionary<string, TraitRuleDto> ParseTraitRules(string raw)
        {
            Dictionary<string, TraitRuleDto> map = new Dictionary<string, TraitRuleDto>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("OK", StringComparison.Ordinal)) return map;
            string[] lines = raw.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] cols = line.Split('|');
                if (cols.Length < 2 || string.IsNullOrEmpty(cols[0])) continue;
                TraitRuleDto r = new TraitRuleDto { Id = cols[0].Trim(), Category = cols[1].Trim() };
                if (cols.Length > 2) AddCsv(r.RequiredDlcs, cols[2]);
                if (cols.Length > 3) AddCsv(r.ForbiddenDlcs, cols[3]);
                if (cols.Length > 4) AddCsv(r.MutuallyExclusiveTraits, cols[4]);
                if (cols.Length > 5) AddCsv(r.MutuallyExclusiveAptitudes, cols[5]);
                map[r.Id] = r;
            }
            return map;
        }

        static void AddCsv(HashSet<string> set, string csv)
        {
            if (string.IsNullOrEmpty(csv)) return;
            foreach (string s in csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string v = s.Trim();
                if (v.Length > 0) set.Add(v);
            }
        }

        internal static List<TraitCatalogDto> ParseTraitCatalog(string raw)
        {
            List<TraitCatalogDto> list = new List<TraitCatalogDto>();
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("OK", StringComparison.Ordinal)) return list;
            string[] lines = raw.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] cols = line.Split('|');
                if (cols.Length < 3) continue;
                list.Add(new TraitCatalogDto
                {
                    Id = cols[0].Trim(),
                    Name = cols[1].Trim(),
                    Positive = cols[2] == "1",
                    Category = cols.Length > 3 ? cols[3].Trim() : "",
                    Description = cols.Length > 4 ? cols[4].Trim() : ""
                });
            }
            return list;
        }

        internal static List<LiveDupeSummary> ParseLiveDupes(string raw)
        {
            List<LiveDupeSummary> list = new List<LiveDupeSummary>();
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("OK", StringComparison.Ordinal)) return list;
            string[] lines = raw.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] cols = line.Split('|');
                if (cols.Length < 3) continue;
                int instId;
                if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out instId) || instId == 0) continue;
                list.Add(new LiveDupeSummary { InstId = instId, Name = cols[1].Trim(), Model = cols[2].Trim() });
            }
            return list;
        }
    }
}
