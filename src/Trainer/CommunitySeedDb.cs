using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ONITrainer
{
    public sealed class CommunityPoiEntry
    {
        public string PrefabId = "";
        public string DisplayName = "";
        public string Category = "geyser";
        public int X;
        public int Y;
        public int DistFromStart;
        public double AvgYieldGps;
        public char Grade = ' ';
        public double Percentile;
    }

    public sealed class CommunityPlanetEntry
    {
        public int WorldIndex;
        public string WorldId = "";
        public string WorldName = "";
        public bool PoisScanned;
        public List<string> Traits = new List<string>();
        public List<string> TraitIds = new List<string>();
        public List<CommunityPoiEntry> Pois = new List<CommunityPoiEntry>();
    }

    public sealed class CommunitySeedEntry
    {
        public int SchemaVersion = 1;
        public string ClusterPrefix = "";
        public string ClusterPath = "";
        public string ClusterName = "";
        public int Seed;
        public string Coordinate = "";
        public string StoryCode = "0";
        public string MixingCode = "0";
        public string DlcFlags = "";
        public string Author = "";
        public string SubmittedAt = "";
        public string TraitSummary = "";
        public string PoiSummary = "";
        public string Note = "";
        public List<CommunityPlanetEntry> Planets = new List<CommunityPlanetEntry>();

        public string GetClusterFileKey()
        {
            string p = (ClusterPrefix ?? "").Trim().ToUpperInvariant();
            if (CommunitySeedDb.IsValidClusterPrefix(p)) return p;
            if (!string.IsNullOrEmpty(Coordinate))
            {
                Match m = Regex.Match(Coordinate.Trim().ToUpperInvariant(), @"^([A-Z0-9-]{2,24})-(\d+)(?:-.*)?$");
                if (m.Success && CommunitySeedDb.IsValidClusterPrefix(m.Groups[1].Value))
                    return m.Groups[1].Value;
            }
            return "";
        }
    }

    public sealed class CommunityManifestItem
    {
        public string ClusterPrefix = "";
        public string File = "";
        public int Count;
        public string Sha256 = "";
        public string GzipFile = "";
        public string GzipSha256 = "";
        public long GzipBytes;
        public string BadFile = "";
        public int BadCount;
        public string BadSha256 = "";
    }

    public sealed class CommunityManifest
    {
        public int SchemaVersion = 1;
        public string UpdatedAt = "";
        public int TotalSeeds;
        public List<CommunityManifestItem> Clusters = new List<CommunityManifestItem>();
    }

    // 同步状态机（S1-B5：就绪/同步中/完成/失败/已取消）
    public enum CommunitySyncState
    {
        Idle = 0,
        Syncing = 1,
        Done = 2,
        Error = 3,
        Canceled = 4
    }

    public sealed class CommunitySyncResult
    {
        public bool Success;
        public int UpdatedClusters;
        public int TotalSeeds;
        public string UsedSource = "";
        public string Error = "";
        public CommunityManifest Manifest;
        // 以下为 S1 新增（向后兼容：旧调用方只读 Success/Error/UpdatedClusters 不受影响）
        public bool Busy;                               // true = 本次请求因“已在同步中”被直接忽略
        public bool Canceled;                           // true = 本次同步被用户取消
        public CommunitySyncState State = CommunitySyncState.Idle;
    }

    // 字节级同步进度模型（S1-B5）：阶段 + 分片序号/总数 + 已下载字节/总字节 + 单片进度
    public sealed class CommunitySyncProgress
    {
        public CommunitySyncState State = CommunitySyncState.Idle;
        public string Stage = "";       // 阶段中文文案（获取索引 / 本地校验 / 下载分片 / 写入…）
        public int ShardIndex;          // 当前正在下载的分片序号（1 起）
        public int ShardDone;           // 已完成分片数
        public int ShardTotal;          // 本次需下载的分片总数
        public long BytesDone;          // 本次已下载字节
        public long BytesTotal;         // 本次需下载总字节（manifest 声明；未知为 0）
        public int ShardPercent = -1;   // 单片进度 0-100（未知 -1）
        public int TotalPercent = -1;   // 总体字节进度 0-100（未知 -1）
        public string ClusterPrefix = "";
        public string Text = "";        // 可直接上屏的短文案，如「同步分片 3/41 · 12.3 MB / 73.1 MB（17%）」
    }

    public sealed class CommunityQueryResult
    {
        public CommunitySeedEntry Entry;
        public Dictionary<int, List<WorldTraitDef>> EvalTraits;
    }

    public static class CommunitySeedDb
    {
        static readonly Regex PrefixRegex = new Regex(@"^[A-Z0-9-]{2,24}$", RegexOptions.Compiled);
        static readonly Regex RepoRegex = new Regex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.Compiled);
        static readonly object _syncLock = new object();
        static readonly object _dbLock = new object();
        static readonly object _badFileLock = new object();
        static readonly object _flushLock = new object();   // 串行化「快照并清脏 → 写盘 → 失败重脏」全过程
        static int _bgPullRunning;

        // In-memory shards for instant (< 2 ms) screening index lookups & lock-free worker batch ingestion
        static readonly Dictionary<string, Dictionary<string, CommunitySeedEntry>> _localMem =
            new Dictionary<string, Dictionary<string, CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Dictionary<string, CommunitySeedEntry>> _pendingMem =
            new Dictionary<string, Dictionary<string, CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, List<CommunitySeedEntry>> _mergedCache =
            new Dictionary<string, List<CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Dictionary<string, HashSet<int>>> _badCache =
            new Dictionary<string, Dictionary<string, HashSet<int>>>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> _dirtyLocalPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> _dirtyPendingPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool _pendingLoadedAll;

        // ===== 同步状态机 / 进度 / 取消（S1-B5） =====
        static readonly object _stateLock = new object();
        static CommunitySyncState _syncState = CommunitySyncState.Idle;
        static string _syncStateError = "";
        static CancellationTokenSource _syncCts;
        static CommunitySyncProgress _lastProgress = new CommunitySyncProgress();

        public static event Action StateChanged;

        // 同步进度事件：任意入口（手动同步/后台自动同步）触发的进度都会广播，UI 需自行封送到主线程
        public static event Action<CommunitySyncProgress> SyncProgress;

        public const int MaxParallelDownloads = 3;   // 并行下载通道数（2–4，默认 3）
        public const int MaxDownloadRetries = 2;     // 单分片网络失败重试次数（sha 不符另有 1 次额外重试）
        public const int SupportedSchemaVersion = 1; // 社区数据包当前唯一受支持的 schema 版本（旧数据缺省字段按 v1 兼容）

        public static string CacheDir
        {
            get
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(app, "ONITrainer"), "seed-db");
            }
        }

        public static string DataCacheDir
        {
            get { return Path.Combine(CacheDir, "data"); }
        }

        public static string BadDataCacheDir
        {
            get { return Path.Combine(DataCacheDir, "bad"); }
        }

        public static string LocalBadDir
        {
            get { return Path.Combine(CacheDir, "local_bad"); }
        }

        public static string LocalRecordedDir
        {
            get { return Path.Combine(CacheDir, "local"); }
        }

        public static string PendingUploadDir
        {
            get { return Path.Combine(CacheDir, "pending"); }
        }

        static void NotifyStateChanged()
        {
            Action cb = StateChanged;
            if (cb != null)
            {
                try { cb(); } catch { }
            }
        }

        public static bool IsValidClusterPrefix(string prefix)
        {
            return !string.IsNullOrEmpty(prefix) && PrefixRegex.IsMatch(prefix);
        }

        public static bool IsValidRepoSlug(string repo)
        {
            return !string.IsNullOrEmpty(repo) && RepoRegex.IsMatch(repo.Trim());
        }

        public static string NormalizeDlcKey(string dlcFlags)
        {
            if (string.IsNullOrEmpty(dlcFlags)) return "";
            string[] ps = dlcFlags.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length == 0) return "";
            List<string> list = new List<string>(ps.Length);
            for (int i = 0; i < ps.Length; i++)
            {
                string u = ps[i].Trim().ToUpperInvariant();
                // DLC3 (Bionic Booster Pack) does not alter generic geyser pool; keep canonical IDs sorted
                if (u.Length > 0 && !list.Contains(u)) list.Add(u);
            }
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list.ToArray());
        }

        static string NormalizeWorldGenDlcKey(string dlcFlags)
        {
            if (string.IsNullOrEmpty(dlcFlags)) return "";
            string[] ps = dlcFlags.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < ps.Length; i++)
            {
                if (string.Equals(ps[i].Trim(), "EXPANSION1_ID", StringComparison.OrdinalIgnoreCase))
                    return "EXPANSION1_ID";
            }
            return "";
        }

        static string NormCode(string c)
        {
            if (string.IsNullOrEmpty(c)) return "0";
            string t = c.Trim();
            return t.Length == 0 ? "0" : t;
        }

        public static string ComputeSha256Hex(byte[] data)
        {
            if (data == null) return "";
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static DateTime? GetLastSyncUtc()
        {
            try
            {
                string p = Path.Combine(CacheDir, "last_sync.txt");
                if (!File.Exists(p)) return null;
                string txt = File.ReadAllText(p, Encoding.UTF8).Trim();
                DateTime dt;
                if (DateTime.TryParse(txt, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
                    return dt;
            }
            catch { }
            return null;
        }

        static void WriteLastSyncUtc(DateTime utc)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                File.WriteAllText(Path.Combine(CacheDir, "last_sync.txt"),
                    utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    new UTF8Encoding(false));
            }
            catch { }
        }

        public static CommunityManifest LoadLocalManifest()
        {
            try
            {
                string p = Path.Combine(CacheDir, "manifest.json");
                if (!File.Exists(p)) return new CommunityManifest();
                string raw = File.ReadAllText(p, Encoding.UTF8);
                return ParseManifestJson(raw);
            }
            catch
            {
                return new CommunityManifest();
            }
        }

        static string DedupKey(CommunitySeedEntry e)
        {
            return e.Seed.ToString(CultureInfo.InvariantCulture) + "|" +
                   NormalizeWorldGenDlcKey(e.DlcFlags) + "|" +
                   NormCode(e.StoryCode) + "|" +
                   NormCode(e.MixingCode);
        }

        static CommunitySeedEntry CloneEntry(CommunitySeedEntry src)
        {
            CommunitySeedEntry dst = new CommunitySeedEntry
            {
                SchemaVersion = src.SchemaVersion,
                ClusterPrefix = src.ClusterPrefix,
                ClusterPath = src.ClusterPath,
                ClusterName = src.ClusterName,
                Seed = src.Seed,
                Coordinate = src.Coordinate,
                StoryCode = src.StoryCode,
                MixingCode = src.MixingCode,
                DlcFlags = src.DlcFlags,
                Author = src.Author,
                SubmittedAt = src.SubmittedAt,
                TraitSummary = src.TraitSummary,
                PoiSummary = src.PoiSummary,
                Note = src.Note
            };
            if (src.Planets != null)
            {
                for (int i = 0; i < src.Planets.Count; i++)
                {
                    CommunityPlanetEntry sp = src.Planets[i];
                    CommunityPlanetEntry dp = new CommunityPlanetEntry
                    {
                        WorldIndex = sp.WorldIndex,
                        WorldId = sp.WorldId,
                        WorldName = sp.WorldName,
                        PoisScanned = sp.PoisScanned,
                        Traits = new List<string>(sp.Traits),
                        TraitIds = new List<string>(sp.TraitIds)
                    };
                    for (int k = 0; k < sp.Pois.Count; k++)
                    {
                        CommunityPoiEntry o = sp.Pois[k];
                        dp.Pois.Add(new CommunityPoiEntry
                        {
                            PrefabId = o.PrefabId,
                            DisplayName = o.DisplayName,
                            Category = o.Category,
                            X = o.X,
                            Y = o.Y,
                            DistFromStart = o.DistFromStart,
                            AvgYieldGps = o.AvgYieldGps,
                            Grade = o.Grade,
                            Percentile = o.Percentile
                        });
                    }
                    dst.Planets.Add(dp);
                }
            }
            return dst;
        }

        static void MergeIntoEntry(CommunitySeedEntry target, CommunitySeedEntry inc)
        {
            if (string.IsNullOrEmpty(target.ClusterPath) && !string.IsNullOrEmpty(inc.ClusterPath))
                target.ClusterPath = inc.ClusterPath;
            if (string.IsNullOrEmpty(target.ClusterName) && !string.IsNullOrEmpty(inc.ClusterName))
                target.ClusterName = inc.ClusterName;
            if (string.IsNullOrEmpty(target.DlcFlags) && !string.IsNullOrEmpty(inc.DlcFlags))
                target.DlcFlags = inc.DlcFlags;
            if (string.IsNullOrEmpty(target.TraitSummary) && !string.IsNullOrEmpty(inc.TraitSummary))
                target.TraitSummary = inc.TraitSummary;
            if (!string.IsNullOrEmpty(inc.PoiSummary) &&
                (string.IsNullOrEmpty(target.PoiSummary) || inc.PoiSummary.Length > target.PoiSummary.Length))
                target.PoiSummary = inc.PoiSummary;
            if (!string.IsNullOrEmpty(inc.Note) && (string.IsNullOrEmpty(target.Note) || target.Note.IndexOf(inc.Note, StringComparison.Ordinal) < 0))
                target.Note = string.IsNullOrEmpty(target.Note) ? inc.Note : (target.Note + "; " + inc.Note);

            Dictionary<int, CommunityPlanetEntry> byWorld = new Dictionary<int, CommunityPlanetEntry>();
            for (int i = 0; i < target.Planets.Count; i++)
                byWorld[target.Planets[i].WorldIndex] = target.Planets[i];

            for (int i = 0; i < inc.Planets.Count; i++)
            {
                CommunityPlanetEntry ip = inc.Planets[i];
                CommunityPlanetEntry cur;
                if (!byWorld.TryGetValue(ip.WorldIndex, out cur))
                {
                    byWorld[ip.WorldIndex] = ClonePlanet(ip);
                }
                else
                {
                    if (!cur.PoisScanned && (ip.PoisScanned || ip.Pois.Count > 0))
                    {
                        cur.PoisScanned = true;
                        cur.Pois = ClonePois(ip.Pois);
                    }
                    else if (ip.Pois.Count > cur.Pois.Count)
                    {
                        cur.PoisScanned = cur.PoisScanned || ip.PoisScanned;
                        cur.Pois = ClonePois(ip.Pois);
                    }
                    if (cur.Traits.Count == 0 && ip.Traits.Count > 0)
                        cur.Traits = new List<string>(ip.Traits);
                    if (cur.TraitIds.Count == 0 && ip.TraitIds.Count > 0)
                        cur.TraitIds = new List<string>(ip.TraitIds);
                    if (string.IsNullOrEmpty(cur.WorldName) && !string.IsNullOrEmpty(ip.WorldName))
                        cur.WorldName = ip.WorldName;
                    if (string.IsNullOrEmpty(cur.WorldId) && !string.IsNullOrEmpty(ip.WorldId))
                        cur.WorldId = ip.WorldId;
                }
            }

            List<int> keys = new List<int>(byWorld.Keys);
            keys.Sort();
            target.Planets.Clear();
            for (int i = 0; i < keys.Count; i++)
                target.Planets.Add(byWorld[keys[i]]);

            // Refresh PoiSummary from merged scanned planets
            RebuildPoiSummary(target);
        }

        static CommunityPlanetEntry ClonePlanet(CommunityPlanetEntry sp)
        {
            return new CommunityPlanetEntry
            {
                WorldIndex = sp.WorldIndex,
                WorldId = sp.WorldId,
                WorldName = sp.WorldName,
                PoisScanned = sp.PoisScanned || sp.Pois.Count > 0,
                Traits = new List<string>(sp.Traits),
                TraitIds = new List<string>(sp.TraitIds),
                Pois = ClonePois(sp.Pois)
            };
        }

        static List<CommunityPoiEntry> ClonePois(List<CommunityPoiEntry> src)
        {
            List<CommunityPoiEntry> list = new List<CommunityPoiEntry>(src != null ? src.Count : 0);
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                CommunityPoiEntry o = src[i];
                list.Add(new CommunityPoiEntry
                {
                    PrefabId = o.PrefabId,
                    DisplayName = o.DisplayName,
                    Category = o.Category,
                    X = o.X,
                    Y = o.Y,
                    DistFromStart = o.DistFromStart,
                    AvgYieldGps = o.AvgYieldGps,
                    Grade = o.Grade,
                    Percentile = o.Percentile
                });
            }
            return list;
        }

        static void RebuildPoiSummary(CommunitySeedEntry ent)
        {
            if (ent == null || ent.Planets == null) return;
            List<string> poiParts = new List<string>();
            for (int i = 0; i < ent.Planets.Count; i++)
            {
                CommunityPlanetEntry pe = ent.Planets[i];
                if (pe.Pois == null || pe.Pois.Count == 0) continue;
                Dictionary<string, int> gCount = new Dictionary<string, int>(StringComparer.CurrentCulture);
                Dictionary<string, char> bestGrade = new Dictionary<string, char>(StringComparer.CurrentCulture);
                for (int pi = 0; pi < pe.Pois.Count; pi++)
                {
                    CommunityPoiEntry item = pe.Pois[pi];
                    if (item.Category == "metal_volcano" ||
                        item.Category == "volcano" ||
                        item.Category == "water_geyser" ||
                        item.Category == "gas_geyser" ||
                        item.Category == "geyser")
                    {
                        string nm = !string.IsNullOrEmpty(item.DisplayName) ? item.DisplayName : MapPreviewData.GetPoiFriendlyName(item.PrefabId);
                        int prevC;
                        gCount.TryGetValue(nm, out prevC);
                        gCount[nm] = prevC + 1;
                        char prevG;
                        bestGrade.TryGetValue(nm, out prevG);
                        if (GradeRank(item.Grade) > GradeRank(prevG))
                            bestGrade[nm] = item.Grade;
                    }
                }
                if (gCount.Count > 0)
                {
                    List<string> gps = new List<string>();
                    foreach (KeyValuePair<string, int> gkv in gCount)
                    {
                        char bg = bestGrade.ContainsKey(gkv.Key) ? bestGrade[gkv.Key] : ' ';
                        string gSuffix = (bg == 'S' || bg == 'A' || bg == 'B' || bg == 'C') ? ("(" + bg + ")") : "";
                        gps.Add((gkv.Value > 1 ? (gkv.Key + "×" + gkv.Value) : gkv.Key) + gSuffix);
                    }
                    string wn = !string.IsNullOrEmpty(pe.WorldName) ? pe.WorldName : ("行星#" + pe.WorldIndex);
                    poiParts.Add(wn + "：" + string.Join("、", gps.ToArray()));
                }
            }
            if (poiParts.Count > 0)
                ent.PoiSummary = string.Join("；", poiParts.ToArray());
        }

        static Dictionary<string, CommunitySeedEntry> EnsureShardLoadedLocked(
            Dictionary<string, Dictionary<string, CommunitySeedEntry>> store,
            string dirPath,
            string prefix)
        {
            Dictionary<string, CommunitySeedEntry> map;
            if (store.TryGetValue(prefix, out map)) return map;
            map = new Dictionary<string, CommunitySeedEntry>(StringComparer.Ordinal);
            string fpath = Path.Combine(dirPath, prefix + ".json");
            List<CommunitySeedEntry> disk = LoadClusterSeedsFromFile(fpath);
            for (int i = 0; i < disk.Count; i++)
            {
                string dk = DedupKey(disk[i]);
                CommunitySeedEntry ex;
                if (map.TryGetValue(dk, out ex)) MergeIntoEntry(ex, disk[i]);
                else map[dk] = disk[i];
            }
            store[prefix] = map;
            return map;
        }

        static void EnsureAllPendingLoadedLocked()
        {
            if (_pendingLoadedAll) return;
            _pendingLoadedAll = true;
            try
            {
                if (!Directory.Exists(PendingUploadDir)) return;
                string[] files = Directory.GetFiles(PendingUploadDir, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    string pref = Path.GetFileNameWithoutExtension(files[i]).ToUpperInvariant();
                    if (IsValidClusterPrefix(pref))
                        EnsureShardLoadedLocked(_pendingMem, PendingUploadDir, pref);
                }
            }
            catch { }
        }

        public static int GetPendingUploadCount()
        {
            lock (_dbLock)
            {
                EnsureAllPendingLoadedLocked();
                int total = 0;
                foreach (Dictionary<string, CommunitySeedEntry> m in _pendingMem.Values)
                    total += m.Count;
                return total;
            }
        }

        public static Dictionary<string, int> GetPendingCountsByCluster()
        {
            lock (_dbLock)
            {
                EnsureAllPendingLoadedLocked();
                Dictionary<string, int> res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, Dictionary<string, CommunitySeedEntry>> kv in _pendingMem)
                {
                    if (kv.Value.Count > 0) res[kv.Key] = kv.Value.Count;
                }
                return res;
            }
        }

        public static List<CommunitySeedEntry> LoadAllPendingSeeds()
        {
            FlushPendingToDisk();
            lock (_dbLock)
            {
                EnsureAllPendingLoadedLocked();
                List<CommunitySeedEntry> all = new List<CommunitySeedEntry>();
                foreach (KeyValuePair<string, Dictionary<string, CommunitySeedEntry>> kv in _pendingMem)
                {
                    foreach (CommunitySeedEntry e in kv.Value.Values)
                        all.Add(CloneEntry(e));
                }
                all.Sort((a, b) =>
                {
                    int c = string.Compare(a.ClusterPrefix, b.ClusterPrefix, StringComparison.OrdinalIgnoreCase);
                    return c != 0 ? c : a.Seed.CompareTo(b.Seed);
                });
                return all;
            }
        }

        static string ReadUtf8TextMaybeGzip(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            if (data.Length >= 2 && data[0] == 0x1F && data[1] == 0x8B)
            {
                using (MemoryStream msIn = new MemoryStream(data))
                using (GZipStream gzs = new GZipStream(msIn, CompressionMode.Decompress))
                using (MemoryStream msOut = new MemoryStream())
                {
                    byte[] buf = new byte[32768];
                    int n;
                    while ((n = gzs.Read(buf, 0, buf.Length)) > 0)
                    {
                        msOut.Write(buf, 0, n);
                        if (msOut.Length > 256L * 1024 * 1024)
                            throw new InvalidOperationException("解压后分片体积过大 (>256MB)");
                    }
                    return Encoding.UTF8.GetString(msOut.ToArray());
                }
            }
            return Encoding.UTF8.GetString(data);
        }

        static string ResolveCachedClusterFilePath(string prefix)
        {
            string gz = Path.Combine(DataCacheDir, prefix + ".json.gz");
            if (File.Exists(gz)) return gz;
            string js = Path.Combine(DataCacheDir, prefix + ".json");
            if (File.Exists(js)) return js;
            return null;
        }

        static void LoadBadMapFromFile(string path, Dictionary<string, HashSet<int>> dst)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                string raw = ReadUtf8TextMaybeGzip(File.ReadAllBytes(path));
                JsonVal root = JsonVal.Parse(raw);
                if (root == null || root.Kind != JsonKind.Object) return;
                JsonVal byDlc = root.Get("byDlc");
                if (byDlc == null || byDlc.Kind != JsonKind.Object || byDlc.Obj == null) return;
                foreach (KeyValuePair<string, JsonVal> kv in byDlc.Obj)
                {
                    if (kv.Value == null || kv.Value.Kind != JsonKind.Array) continue;
                    string dk = NormalizeWorldGenDlcKey(kv.Key);
                    HashSet<int> set;
                    if (!dst.TryGetValue(dk, out set))
                    {
                        set = new HashSet<int>();
                        dst[dk] = set;
                    }
                    for (int i = 0; i < kv.Value.Arr.Count; i++)
                    {
                        int sv = (int)Math.Round(kv.Value.Arr[i].Num);
                        if (sv > 0) set.Add(sv);
                    }
                }
            }
            catch { }
        }

        static Dictionary<string, HashSet<int>> EnsureBadMapLoadedLocked(string prefix)
        {
            Dictionary<string, HashSet<int>> byDlc;
            if (_badCache.TryGetValue(prefix, out byDlc)) return byDlc;
            byDlc = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            LoadBadMapFromFile(Path.Combine(BadDataCacheDir, prefix + ".json"), byDlc);
            LoadBadMapFromFile(Path.Combine(LocalBadDir, prefix + ".json"), byDlc);
            _badCache[prefix] = byDlc;
            return byDlc;
        }

        static bool IsBadSeedInMap(Dictionary<string, HashSet<int>> badMap, string dlcFlags, int seed)
        {
            if (seed <= 0 || badMap == null || badMap.Count == 0) return false;
            string dk = NormalizeWorldGenDlcKey(dlcFlags);
            HashSet<int> set;
            return badMap.TryGetValue(dk, out set) && set.Contains(seed);
        }

        static bool IsBadSeedLocked(string prefix, string dlcFlags, int seed)
        {
            if (seed <= 0 || !IsValidClusterPrefix(prefix)) return false;
            Dictionary<string, HashSet<int>> badMap = EnsureBadMapLoadedLocked(prefix.Trim().ToUpperInvariant());
            return IsBadSeedInMap(badMap, dlcFlags, seed);
        }

        public static HashSet<int> LoadBadSeeds(string clusterPrefix, string dlcFlags)
        {
            string key = (clusterPrefix ?? "").Trim().ToUpperInvariant();
            if (!IsValidClusterPrefix(key)) return new HashSet<int>();
            string dk = NormalizeWorldGenDlcKey(dlcFlags);
            lock (_dbLock)
            {
                Dictionary<string, HashSet<int>> badMap = EnsureBadMapLoadedLocked(key);
                HashSet<int> set;
                return badMap.TryGetValue(dk, out set) ? new HashSet<int>(set) : new HashSet<int>();
            }
        }

        public static bool IsBadSeed(string clusterPrefix, string dlcFlags, int seed)
        {
            string key = (clusterPrefix ?? "").Trim().ToUpperInvariant();
            if (seed <= 0 || !IsValidClusterPrefix(key)) return false;
            lock (_dbLock)
            {
                return IsBadSeedLocked(key, dlcFlags, seed);
            }
        }

        static void PurgeBadSeedFromMemMapLocked(
            Dictionary<string, Dictionary<string, CommunitySeedEntry>> store,
            string dirPath,
            HashSet<string> dirtySet,
            string prefix,
            string dk,
            int seed)
        {
            Dictionary<string, CommunitySeedEntry> map = EnsureShardLoadedLocked(store, dirPath, prefix);
            List<string> toDel = null;
            foreach (KeyValuePair<string, CommunitySeedEntry> kv in map)
            {
                if (kv.Value != null && kv.Value.Seed == seed &&
                    string.Equals(NormalizeWorldGenDlcKey(kv.Value.DlcFlags), dk, StringComparison.Ordinal))
                {
                    if (toDel == null) toDel = new List<string>();
                    toDel.Add(kv.Key);
                }
            }
            if (toDel != null)
            {
                for (int i = 0; i < toDel.Count; i++)
                    map.Remove(toDel[i]);
                dirtySet.Add(prefix);
            }
        }

        static string SerializeBadDoc(string prefix, Dictionary<string, HashSet<int>> badMap)
        {
            List<string> keys = new List<string>(badMap.Keys);
            keys.Sort(StringComparer.Ordinal);
            int total = 0;
            for (int i = 0; i < keys.Count; i++)
                total += badMap[keys[i]].Count;

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schemaVersion\": 1,\n");
            sb.Append("  \"clusterPrefix\": ").Append(JsonStr(prefix)).Append(",\n");
            sb.Append("  \"updatedAt\": ").Append(JsonStr(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("  \"count\": ").Append(total.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"byDlc\": {\n");
            bool firstKey = true;
            for (int i = 0; i < keys.Count; i++)
            {
                HashSet<int> s = badMap[keys[i]];
                if (s == null || s.Count == 0) continue;
                if (!firstKey) sb.Append(",\n");
                firstKey = false;
                List<int> vals = new List<int>(s);
                vals.Sort();
                sb.Append("    ").Append(JsonStr(keys[i])).Append(": [");
                for (int vi = 0; vi < vals.Count; vi++)
                {
                    if (vi > 0) sb.Append(',');
                    sb.Append(vals[vi].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append(']');
            }
            sb.Append("\n  }\n}\n");
            return sb.ToString();
        }

        public static void RecordBadSeed(string clusterPrefix, string dlcFlags, int seed)
        {
            if (seed <= 0) return;
            string key = (clusterPrefix ?? "").Trim().ToUpperInvariant();
            if (!IsValidClusterPrefix(key)) return;
            string dk = NormalizeWorldGenDlcKey(dlcFlags);
            Dictionary<string, HashSet<int>> localBadMap = null;
            bool changedLocal = false;
            bool purgedGood = false;

            lock (_dbLock)
            {
                Dictionary<string, HashSet<int>> cached = EnsureBadMapLoadedLocked(key);
                HashSet<int> cset;
                if (!cached.TryGetValue(dk, out cset))
                {
                    cset = new HashSet<int>();
                    cached[dk] = cset;
                }
                cset.Add(seed);

                localBadMap = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
                LoadBadMapFromFile(Path.Combine(LocalBadDir, key + ".json"), localBadMap);
                HashSet<int> lset;
                if (!localBadMap.TryGetValue(dk, out lset))
                {
                    lset = new HashSet<int>();
                    localBadMap[dk] = lset;
                }
                if (lset.Add(seed))
                    changedLocal = true;

                int prevDirtyLoc = _dirtyLocalPrefixes.Count;
                int prevDirtyPend = _dirtyPendingPrefixes.Count;
                PurgeBadSeedFromMemMapLocked(_localMem, LocalRecordedDir, _dirtyLocalPrefixes, key, dk, seed);
                PurgeBadSeedFromMemMapLocked(_pendingMem, PendingUploadDir, _dirtyPendingPrefixes, key, dk, seed);
                purgedGood = (_dirtyLocalPrefixes.Count > prevDirtyLoc || _dirtyPendingPrefixes.Count > prevDirtyPend);
                _mergedCache.Remove(key);
            }

            if (changedLocal)
            {
                lock (_badFileLock)
                {
                    try
                    {
                        Dictionary<string, HashSet<int>> diskMap = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
                        string localBadPath = Path.Combine(LocalBadDir, key + ".json");
                        LoadBadMapFromFile(localBadPath, diskMap);
                        HashSet<int> dset;
                        if (!diskMap.TryGetValue(dk, out dset))
                        {
                            dset = new HashSet<int>();
                            diskMap[dk] = dset;
                        }
                        dset.Add(seed);
                        Directory.CreateDirectory(LocalBadDir);
                        WriteBytesAtomic(localBadPath, Encoding.UTF8.GetBytes(SerializeBadDoc(key, diskMap)));
                    }
                    catch { }
                }
            }
            if (purgedGood) FlushPendingToDisk();
            else if (changedLocal) NotifyStateChanged();
        }

        public static int GetCachedTotalCount()
        {
            CommunityManifest m = LoadLocalManifest();
            HashSet<string> countedFromManifest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int total = 0;

            if (m != null && m.Clusters != null)
            {
                for (int i = 0; i < m.Clusters.Count; i++)
                {
                    CommunityManifestItem item = m.Clusters[i];
                    if (!IsValidClusterPrefix(item.ClusterPrefix)) continue;
                    string up = item.ClusterPrefix.ToUpperInvariant();
                    List<CommunitySeedEntry> memCached;
                    lock (_dbLock)
                    {
                        _mergedCache.TryGetValue(up, out memCached);
                    }
                    if (memCached != null)
                    {
                        total += memCached.Count;
                        countedFromManifest.Add(up);
                    }
                    else if (ResolveCachedClusterFilePath(up) != null)
                    {
                        total += item.Count;
                        countedFromManifest.Add(up);
                    }
                }
            }

            try
            {
                if (Directory.Exists(LocalRecordedDir))
                {
                    string[] fs = Directory.GetFiles(LocalRecordedDir, "*.json");
                    for (int i = 0; i < fs.Length; i++)
                    {
                        string pref = Path.GetFileNameWithoutExtension(fs[i]).ToUpperInvariant();
                        if (!IsValidClusterPrefix(pref) || countedFromManifest.Contains(pref)) continue;
                        total += LoadClusterSeeds(pref).Count;
                        countedFromManifest.Add(pref);
                    }
                }
            }
            catch { }

            lock (_dbLock)
            {
                foreach (KeyValuePair<string, Dictionary<string, CommunitySeedEntry>> kv in _localMem)
                {
                    string up = kv.Key.ToUpperInvariant();
                    if (!countedFromManifest.Contains(up))
                        total += kv.Value.Count;
                }
            }

            if (total == 0 && m != null && m.TotalSeeds > 0)
                return m.TotalSeeds;
            return total;
        }

        // Returns merged (Remote GitHub data/<PREFIX>.json(.gz) + Local recorded local/<PREFIX>.json) sorted by Seed ascending.
        public static List<CommunitySeedEntry> LoadClusterSeeds(string clusterPrefix)
        {
            string key = (clusterPrefix ?? "").Trim().ToUpperInvariant();
            if (!IsValidClusterPrefix(key)) return new List<CommunitySeedEntry>();
            lock (_dbLock)
            {
                List<CommunitySeedEntry> cached;
                if (_mergedCache.TryGetValue(key, out cached))
                    return cached;

                Dictionary<string, HashSet<int>> badMap = EnsureBadMapLoadedLocked(key);
                Dictionary<string, CommunitySeedEntry> merged =
                    new Dictionary<string, CommunitySeedEntry>(StringComparer.Ordinal);

                string remotePath = ResolveCachedClusterFilePath(key);
                List<CommunitySeedEntry> rem = LoadClusterSeedsFromFile(remotePath);
                for (int i = 0; i < rem.Count; i++)
                {
                    if (IsBadSeedInMap(badMap, rem[i].DlcFlags, rem[i].Seed)) continue;
                    string dk = DedupKey(rem[i]);
                    CommunitySeedEntry ex;
                    if (merged.TryGetValue(dk, out ex)) MergeIntoEntry(ex, rem[i]);
                    else merged[dk] = rem[i];
                }

                Dictionary<string, CommunitySeedEntry> locMap = EnsureShardLoadedLocked(_localMem, LocalRecordedDir, key);
                foreach (KeyValuePair<string, CommunitySeedEntry> kv in locMap)
                {
                    if (IsBadSeedInMap(badMap, kv.Value.DlcFlags, kv.Value.Seed)) continue;
                    CommunitySeedEntry ex;
                    if (merged.TryGetValue(kv.Key, out ex)) MergeIntoEntry(ex, kv.Value);
                    else merged[kv.Key] = CloneEntry(kv.Value);
                }

                List<CommunitySeedEntry> list = new List<CommunitySeedEntry>(merged.Values);
                list.Sort((a, b) => a.Seed.CompareTo(b.Seed));
                _mergedCache[key] = list;
                return list;
            }
        }

        public static List<CommunitySeedEntry> LoadClusterSeedsFromFile(string path)
        {
            List<CommunitySeedEntry> result = new List<CommunitySeedEntry>();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;
                string raw = ReadUtf8TextMaybeGzip(File.ReadAllBytes(path));
                JsonVal root = JsonVal.Parse(raw);
                if (root == null || root.Kind != JsonKind.Object) return result;
                JsonVal arr = root.Get("seeds");
                if (arr == null || arr.Kind != JsonKind.Array) return result;
                for (int i = 0; i < arr.Arr.Count; i++)
                {
                    CommunitySeedEntry ent = ParseSeedEntry(arr.Arr[i]);
                    if (ent != null && ent.Seed > 0) result.Add(ent);
                }
            }
            catch { }
            return result;
        }

        // ==================== Automatic Screening Recording (Zero Preview Images) ====================

        static void RecordEntryInternalLocked(CommunitySeedEntry entry)
        {
            if (entry == null || entry.Seed <= 0) return;
            string prefix = entry.GetClusterFileKey();
            if (!IsValidClusterPrefix(prefix)) return;
            if (IsBadSeedLocked(prefix, entry.DlcFlags, entry.Seed)) return;
            entry.ClusterPrefix = prefix;

            Dictionary<string, CommunitySeedEntry> loc = EnsureShardLoadedLocked(_localMem, LocalRecordedDir, prefix);
            Dictionary<string, CommunitySeedEntry> pend = EnsureShardLoadedLocked(_pendingMem, PendingUploadDir, prefix);
            string dk = DedupKey(entry);

            CommunitySeedEntry exLoc;
            if (loc.TryGetValue(dk, out exLoc)) MergeIntoEntry(exLoc, entry);
            else loc[dk] = CloneEntry(entry);

            CommunitySeedEntry exPend;
            if (pend.TryGetValue(dk, out exPend)) MergeIntoEntry(exPend, entry);
            else pend[dk] = CloneEntry(entry);

            _dirtyLocalPrefixes.Add(prefix);
            _dirtyPendingPrefixes.Add(prefix);
            _mergedCache.Remove(prefix);
        }

        public static int RecordScreenedBatchFile(
            string tsvPath,
            ClusterDef cluster,
            string dlcFlags,
            string storyCode,
            string mixingCode,
            string tplCoord,
            WorldGenCatalog catalog)
        {
            if (string.IsNullOrEmpty(tsvPath) || !File.Exists(tsvPath) || cluster == null) return 0;
            string[] lines;
            try { lines = File.ReadAllLines(tsvPath, Encoding.UTF8); }
            catch { return 0; }
            if (lines == null || lines.Length == 0) return 0;

            string normDlc = NormalizeDlcKey(dlcFlags);
            string normStory = NormCode(storyCode);
            string normMix = NormCode(mixingCode);
            string author = string.IsNullOrEmpty(Environment.UserName) ? "Player" : Environment.UserName;
            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            List<CommunitySeedEntry> parsedEntries = new List<CommunitySeedEntry>(lines.Length);
            for (int li = 0; li < lines.Length; li++)
            {
                string ln = lines[li];
                if (string.IsNullOrEmpty(ln)) continue;
                if (ln.StartsWith("BAD\t", StringComparison.OrdinalIgnoreCase))
                {
                    string[] bcols = ln.Split('\t');
                    int badSeed;
                    if (bcols.Length >= 2 && int.TryParse(bcols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out badSeed) && badSeed > 0)
                        RecordBadSeed(cluster.CoordinatePrefix, dlcFlags, badSeed);
                    continue;
                }
                string[] cols = ln.Split('\t');
                if (cols.Length < 5) continue;

                int seed, wIdx;
                if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed <= 0) continue;
                if (!int.TryParse(cols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out wIdx) || wIdx < 0) continue;
                string targetWorldId = cols[2];
                string poiSpec = cols[4];

                List<CommunityPoiEntry> pois = new List<CommunityPoiEntry>();
                if (!string.IsNullOrEmpty(poiSpec))
                {
                    string[] pItems = poiSpec.Split(';');
                    for (int pi = 0; pi < pItems.Length; pi++)
                    {
                        if (string.IsNullOrEmpty(pItems[pi])) continue;
                        string[] seg = pItems[pi].Split('~');
                        if (seg.Length < 8) continue;
                        string pid = seg[0];
                        string cat = seg[1];
                        int px, py, dist;
                        double avg, pct;
                        byte grd;
                        int.TryParse(seg[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out px);
                        int.TryParse(seg[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out py);
                        int.TryParse(seg[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out dist);
                        double.TryParse(seg[5], NumberStyles.Float, CultureInfo.InvariantCulture, out avg);
                        byte.TryParse(seg[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out grd);
                        double.TryParse(seg[7], NumberStyles.Float, CultureInfo.InvariantCulture, out pct);
                        pois.Add(new CommunityPoiEntry
                        {
                            PrefabId = pid,
                            DisplayName = MapPreviewData.GetPoiFriendlyName(pid),
                            Category = cat,
                            X = px,
                            Y = py,
                            DistFromStart = dist,
                            AvgYieldGps = avg,
                            Grade = ByteGradeToChar(grd),
                            Percentile = pct
                        });
                    }
                }

                CommunitySeedEntry ent = BuildMetadataEntry(
                    cluster, seed, tplCoord, normStory, normMix, normDlc, catalog, author, nowIso);

                bool attached = false;
                for (int k = 0; k < ent.Planets.Count; k++)
                {
                    if (ent.Planets[k].WorldIndex == wIdx)
                    {
                        ent.Planets[k].PoisScanned = true;
                        ent.Planets[k].Pois = pois;
                        if (string.IsNullOrEmpty(ent.Planets[k].WorldId)) ent.Planets[k].WorldId = targetWorldId;
                        attached = true;
                        break;
                    }
                }
                if (!attached)
                {
                    ent.Planets.Add(new CommunityPlanetEntry
                    {
                        WorldIndex = wIdx,
                        WorldId = targetWorldId ?? "",
                        WorldName = "行星#" + wIdx,
                        PoisScanned = true,
                        Pois = pois
                    });
                }
                RebuildPoiSummary(ent);
                parsedEntries.Add(ent);
            }

            if (parsedEntries.Count == 0) return 0;
            lock (_dbLock)
            {
                for (int i = 0; i < parsedEntries.Count; i++)
                    RecordEntryInternalLocked(parsedEntries[i]);
            }
            NotifyStateChanged();
            return parsedEntries.Count;
        }

        public static void RecordScreenedMap(
            MapPreviewData md,
            ClusterDef cluster,
            string dlcFlags,
            string storyCode,
            string mixingCode,
            string tplCoord,
            WorldGenCatalog catalog,
            bool flushNow)
        {
            if (md == null || md.Seed <= 0 || cluster == null) return;
            Dictionary<int, MapPreviewData> one = new Dictionary<int, MapPreviewData>();
            one[md.WorldIndex] = md;
            RecordScreenedMaps(one, md.Seed, cluster, dlcFlags, storyCode, mixingCode, tplCoord, catalog, flushNow);
        }

        public static void RecordScreenedMaps(
            Dictionary<int, MapPreviewData> maps,
            int seed,
            ClusterDef cluster,
            string dlcFlags,
            string storyCode,
            string mixingCode,
            string tplCoord,
            WorldGenCatalog catalog,
            bool flushNow)
        {
            if (seed <= 0 || cluster == null) return;
            string author = string.IsNullOrEmpty(Environment.UserName) ? "Player" : Environment.UserName;
            string coord = SeedSearcher.FormatCoordinate(cluster.CoordinatePrefix, seed, tplCoord);
            CommunitySeedEntry ent = BuildEntryFromContext(
                cluster, seed, coord, NormCode(storyCode), NormCode(mixingCode),
                NormalizeDlcKey(dlcFlags), maps, catalog, author, "");
            lock (_dbLock)
            {
                RecordEntryInternalLocked(ent);
            }
            if (flushNow) FlushPendingToDisk();
            else NotifyStateChanged();
        }

        public static void RecordTraitMatchSeed(
            SeedSearchResult res,
            ClusterDef cluster,
            string dlcFlags,
            string storyCode,
            string mixingCode,
            WorldGenCatalog catalog,
            bool flushNow)
        {
            if (res == null || res.Seed <= 0 || cluster == null) return;
            string author = string.IsNullOrEmpty(Environment.UserName) ? "Player" : Environment.UserName;
            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            CommunitySeedEntry ent = BuildMetadataEntry(
                cluster, res.Seed, "", NormCode(storyCode), NormCode(mixingCode),
                NormalizeDlcKey(dlcFlags), catalog, author, nowIso);
            if (!string.IsNullOrEmpty(res.Coordinate)) ent.Coordinate = res.Coordinate;
            lock (_dbLock)
            {
                RecordEntryInternalLocked(ent);
            }
            if (flushNow) FlushPendingToDisk();
            else NotifyStateChanged();
        }

        static CommunitySeedEntry BuildMetadataEntry(
            ClusterDef cluster,
            int seed,
            string tplCoord,
            string normStory,
            string normMix,
            string normDlc,
            WorldGenCatalog catalog,
            string author,
            string nowIso)
        {
            Dictionary<int, List<WorldTraitDef>> tmap = (catalog != null && cluster != null)
                ? catalog.EvaluateClusterSeed(cluster, seed)
                : null;
            List<string> traitParts = new List<string>();
            List<CommunityPlanetEntry> planets = new List<CommunityPlanetEntry>();

            if (cluster != null)
            {
                List<WorldPlacementDef> ordered = cluster.GetOrderedPlacements();
                for (int i = 0; i < ordered.Count; i++)
                {
                    WorldPlacementDef wp = ordered[i];
                    CommunityPlanetEntry pe = new CommunityPlanetEntry
                    {
                        WorldIndex = wp.PlacementIndex,
                        WorldId = wp.WorldId ?? "",
                        WorldName = wp.World != null ? wp.World.DisplayName : (wp.WorldId ?? ""),
                        PoisScanned = false
                    };
                    List<WorldTraitDef> wts;
                    if (tmap != null && tmap.TryGetValue(wp.PlacementIndex, out wts) && wts != null)
                    {
                        for (int k = 0; k < wts.Count; k++)
                        {
                            pe.Traits.Add(wts[k].DisplayName);
                            pe.TraitIds.Add(wts[k].Id);
                        }
                        if (wts.Count > 0)
                            traitParts.Add(string.Format("[{0}] {1}：{2}", wp.GroupLabel(), pe.WorldName, string.Join("、", pe.Traits.ToArray())));
                    }
                    planets.Add(pe);
                }
            }

            string suffix = !string.IsNullOrEmpty(tplCoord) ? tplCoord : ("0-" + normStory + "-" + normMix);
            return new CommunitySeedEntry
            {
                SchemaVersion = 1,
                ClusterPrefix = cluster != null ? cluster.CoordinatePrefix : "",
                ClusterPath = cluster != null ? cluster.FilePath : "",
                ClusterName = cluster != null ? cluster.DisplayName : "",
                Seed = seed,
                Coordinate = SeedSearcher.FormatCoordinate(cluster != null ? cluster.CoordinatePrefix : "", seed, suffix),
                StoryCode = normStory,
                MixingCode = normMix,
                DlcFlags = normDlc,
                Author = author,
                SubmittedAt = nowIso,
                TraitSummary = string.Join(" | ", traitParts.ToArray()),
                PoiSummary = "",
                Note = "",
                Planets = planets
            };
        }

        public static void FlushPendingToDisk()
        {
            // 整个「取快照并清脏 → 写盘 → 失败重脏」过程由 _flushLock 串行化：
            // 并发 flush 不会再同时写同一文件；失败项重新标脏，等下一次 flush 重试，绝不静默丢更新。
            lock (_flushLock)
            {
                Dictionary<string, List<CommunitySeedEntry>> locToSave = null;
                Dictionary<string, List<CommunitySeedEntry>> pendToSave = null;
                HashSet<string> emptyPendingToDelete = null;

                lock (_dbLock)
                {
                    if (_dirtyLocalPrefixes.Count > 0)
                    {
                        locToSave = new Dictionary<string, List<CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
                        foreach (string pref in _dirtyLocalPrefixes)
                        {
                            Dictionary<string, CommunitySeedEntry> m;
                            if (_localMem.TryGetValue(pref, out m))
                            {
                                List<CommunitySeedEntry> list = new List<CommunitySeedEntry>(m.Values);
                                list.Sort((a, b) => a.Seed.CompareTo(b.Seed));
                                locToSave[pref] = list;
                            }
                        }
                        _dirtyLocalPrefixes.Clear();
                    }
                    if (_dirtyPendingPrefixes.Count > 0)
                    {
                        pendToSave = new Dictionary<string, List<CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
                        emptyPendingToDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string pref in _dirtyPendingPrefixes)
                        {
                            Dictionary<string, CommunitySeedEntry> m;
                            if (_pendingMem.TryGetValue(pref, out m) && m.Count > 0)
                            {
                                List<CommunitySeedEntry> list = new List<CommunitySeedEntry>(m.Values);
                                list.Sort((a, b) => a.Seed.CompareTo(b.Seed));
                                pendToSave[pref] = list;
                            }
                            else
                            {
                                emptyPendingToDelete.Add(pref);
                            }
                        }
                        _dirtyPendingPrefixes.Clear();
                    }
                }

                if (locToSave != null)
                {
                    foreach (KeyValuePair<string, List<CommunitySeedEntry>> kv in locToSave)
                    {
                        try
                        {
                            Directory.CreateDirectory(LocalRecordedDir);
                            string p = Path.Combine(LocalRecordedDir, kv.Key + ".json");
                            WriteBytesAtomic(p, Encoding.UTF8.GetBytes(SerializeClusterDocCompact(kv.Key, kv.Value)));
                        }
                        catch
                        {
                            lock (_dbLock) { _dirtyLocalPrefixes.Add(kv.Key); }
                        }
                    }
                }
                if (pendToSave != null)
                {
                    foreach (KeyValuePair<string, List<CommunitySeedEntry>> kv in pendToSave)
                    {
                        try
                        {
                            Directory.CreateDirectory(PendingUploadDir);
                            string p = Path.Combine(PendingUploadDir, kv.Key + ".json");
                            WriteBytesAtomic(p, Encoding.UTF8.GetBytes(SerializeClusterDocCompact(kv.Key, kv.Value)));
                        }
                        catch
                        {
                            lock (_dbLock) { _dirtyPendingPrefixes.Add(kv.Key); }
                        }
                    }
                }
                if (emptyPendingToDelete != null)
                {
                    foreach (string pref in emptyPendingToDelete)
                    {
                        try
                        {
                            string p = Path.Combine(PendingUploadDir, pref + ".json");
                            if (File.Exists(p)) File.Delete(p);
                        }
                        catch
                        {
                            lock (_dbLock) { _dirtyPendingPrefixes.Add(pref); }
                        }
                    }
                }
            }
            NotifyStateChanged();
        }

        // ==================== Fast Screening Index Engine ====================

        static bool MatchesEntryTraitConstraints(
            WorldGenCatalog catalog,
            ClusterDef cluster,
            int seed,
            List<PlanetConstraint> constraints,
            bool hasTraitConstraint,
            out Dictionary<int, List<WorldTraitDef>> evalTraits)
        {
            evalTraits = (catalog != null && cluster != null && seed > 0)
                ? catalog.EvaluateClusterSeed(cluster, seed)
                : null;
            if (!hasTraitConstraint || constraints == null || evalTraits == null)
                return true;

            for (int ci = 0; ci < constraints.Count; ci++)
            {
                PlanetConstraint pc = constraints[ci];
                if (pc.RequiredMask == 0 && pc.ForbiddenMask == 0 && !pc.RequireNoTraits) continue;
                List<WorldTraitDef> got;
                if (!evalTraits.TryGetValue(pc.PlacementIndex, out got)) got = new List<WorldTraitDef>();
                ulong gotMask = 0;
                for (int k = 0; k < got.Count; k++) gotMask |= (1UL << got[k].Index);
                if (pc.RequireNoTraits && got.Count != 0) return false;
                if ((gotMask & pc.RequiredMask) != pc.RequiredMask) return false;
                if ((gotMask & pc.ForbiddenMask) != 0) return false;
            }
            return true;
        }

        static CommunityPlanetEntry FindScannedPlanet(CommunitySeedEntry ent, int worldIndex)
        {
            if (ent == null || ent.Planets == null) return null;
            for (int i = 0; i < ent.Planets.Count; i++)
            {
                CommunityPlanetEntry p = ent.Planets[i];
                if (p.WorldIndex == worldIndex && (p.PoisScanned || p.Pois.Count > 0))
                    return p;
            }
            return null;
        }

        public static bool TryFastIndexMatch(
            WorldGenCatalog catalog,
            ClusterDef cluster,
            List<PlanetConstraint> constraints,
            bool hasTraitConstraint,
            List<KeyValuePair<int, List<PoiFilterRule>>> orderedPoiGroups,
            string dlcCsv,
            string mixingCode,
            string tplCoord,
            int minSeedExclusive,
            out SeedSearchResult matchedResult,
            out Dictionary<int, MapPreviewData> synthMaps,
            out int totalIndexMatches)
        {
            matchedResult = null;
            synthMaps = null;
            totalIndexMatches = 0;
            if (cluster == null || catalog == null) return false;

            List<CommunitySeedEntry> entries = LoadClusterSeeds(cluster.CoordinatePrefix);
            if (entries.Count == 0) return false;

            string wantMix = NormCode(mixingCode);
            string wantDlc = NormalizeWorldGenDlcKey(dlcCsv);
            bool needPoi = orderedPoiGroups != null && orderedPoiGroups.Count > 0;

            CommunitySeedEntry chosen = null;
            Dictionary<int, List<WorldTraitDef>> chosenTraits = null;

            for (int i = 0; i < entries.Count; i++)
            {
                CommunitySeedEntry ent = entries[i];
                if (ent.Seed <= 0) continue;
                if (IsBadSeed(cluster.CoordinatePrefix, ent.DlcFlags, ent.Seed)) continue;
                if (cluster.FixedCoordinate > 0 && ent.Seed != cluster.FixedCoordinate) continue;
                if (!string.Equals(NormCode(ent.MixingCode), wantMix, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (needPoi && !string.IsNullOrEmpty(ent.DlcFlags))
                {
                    if (!string.Equals(NormalizeWorldGenDlcKey(ent.DlcFlags), wantDlc, StringComparison.Ordinal))
                        continue;
                }

                Dictionary<int, List<WorldTraitDef>> evalTraits;
                if (!MatchesEntryTraitConstraints(catalog, cluster, ent.Seed, constraints, hasTraitConstraint, out evalTraits))
                    continue;

                if (needPoi)
                {
                    bool allPoiOk = true;
                    for (int gi = 0; gi < orderedPoiGroups.Count; gi++)
                    {
                        KeyValuePair<int, List<PoiFilterRule>> grp = orderedPoiGroups[gi];
                        CommunityPlanetEntry pe = FindScannedPlanet(ent, grp.Key);
                        if (pe == null) { allPoiOk = false; break; }
                        for (int ri = 0; ri < grp.Value.Count; ri++)
                        {
                            if (!MatchesPoiRule(pe, grp.Value[ri]))
                            {
                                allPoiOk = false;
                                break;
                            }
                        }
                        if (!allPoiOk) break;
                    }
                    if (!allPoiOk) continue;
                }

                totalIndexMatches++;
                if (chosen == null && ent.Seed > minSeedExclusive)
                {
                    chosen = ent;
                    chosenTraits = evalTraits;
                }
            }

            if (chosen == null) return false;

            synthMaps = new Dictionary<int, MapPreviewData>();
            for (int i = 0; i < chosen.Planets.Count; i++)
            {
                CommunityPlanetEntry pe = chosen.Planets[i];
                if (!pe.PoisScanned && pe.Pois.Count == 0) continue;
                MapPreviewData md = new MapPreviewData
                {
                    ClusterFilePath = cluster.FilePath,
                    Seed = chosen.Seed,
                    WorldIndex = pe.WorldIndex,
                    WorldName = !string.IsNullOrEmpty(pe.WorldName) ? pe.WorldName : ("行星#" + pe.WorldIndex),
                    IsPoiOnly = true,
                    TraitsSummary = pe.Traits.Count > 0 ? string.Join("、", pe.Traits.ToArray()) : "无特质"
                };
                for (int k = 0; k < pe.Pois.Count; k++)
                {
                    CommunityPoiEntry cp = pe.Pois[k];
                    bool hasStats = cp.Grade == 'S' || cp.Grade == 'A' || cp.Grade == 'B' || cp.Grade == 'C' || cp.AvgYieldGps > 0.001;
                    md.Pois.Add(new MapPoiItem
                    {
                        PrefabId = cp.PrefabId,
                        DisplayName = !string.IsNullOrEmpty(cp.DisplayName) ? cp.DisplayName : MapPreviewData.GetPoiFriendlyName(cp.PrefabId),
                        Category = cp.Category,
                        X = cp.X,
                        Y = cp.Y,
                        DistFromStart = cp.DistFromStart,
                        HasGeyserStats = hasStats,
                        AvgYieldGps = (float)cp.AvgYieldGps,
                        Grade = CharGradeToByte(cp.Grade),
                        Percentile = (float)cp.Percentile
                    });
                }
                synthMaps[pe.WorldIndex] = md;
            }

            matchedResult = new SeedSearchResult
            {
                Seed = chosen.Seed,
                Coordinate = SeedSearcher.FormatCoordinate(cluster.CoordinatePrefix, chosen.Seed, tplCoord),
                SeedsTested = entries.Count,
                ElapsedMs = 0.0,
                PlanetTraits = chosenTraits ?? catalog.EvaluateClusterSeed(cluster, chosen.Seed)
            };
            return true;
        }

        // Pre-filters partial multi-planet index hits & builds O(1) skip set of already-indexed primary-planet seeds.
        public static void CollectIndexAcceleration(
            WorldGenCatalog catalog,
            ClusterDef cluster,
            List<PlanetConstraint> constraints,
            bool hasTraitConstraint,
            List<KeyValuePair<int, List<PoiFilterRule>>> orderedPoiGroups,
            string dlcCsv,
            string mixingCode,
            int minSeedInclusive,
            out List<int> partialPrimaryPassSeeds,
            out HashSet<int> skipPrimarySeeds)
        {
            partialPrimaryPassSeeds = new List<int>();
            skipPrimarySeeds = new HashSet<int>();
            if (cluster == null) return;

            HashSet<int> badSeeds = LoadBadSeeds(cluster.CoordinatePrefix, dlcCsv);
            foreach (int bs in badSeeds) skipPrimarySeeds.Add(bs);

            if (orderedPoiGroups == null || orderedPoiGroups.Count == 0) return;

            List<CommunitySeedEntry> entries = LoadClusterSeeds(cluster.CoordinatePrefix);
            if (entries.Count == 0) return;

            string wantMix = NormCode(mixingCode);
            string wantDlc = NormalizeWorldGenDlcKey(dlcCsv);
            int primaryWorldIdx = orderedPoiGroups[0].Key;
            List<PoiFilterRule> primaryRules = orderedPoiGroups[0].Value;

            for (int i = 0; i < entries.Count; i++)
            {
                CommunitySeedEntry ent = entries[i];
                if (ent.Seed <= 0) continue;
                if (!string.Equals(NormCode(ent.MixingCode), wantMix, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(ent.DlcFlags) &&
                    !string.Equals(NormalizeWorldGenDlcKey(ent.DlcFlags), wantDlc, StringComparison.Ordinal))
                    continue;

                CommunityPlanetEntry p0 = FindScannedPlanet(ent, primaryWorldIdx);
                if (p0 == null) continue;

                // This seed's primary planet is ALREADY in the index; live workers never need to regenerate p0!
                skipPrimarySeeds.Add(ent.Seed);

                if (ent.Seed < minSeedInclusive || orderedPoiGroups.Count <= 1) continue;

                Dictionary<int, List<WorldTraitDef>> evalTraits;
                if (!MatchesEntryTraitConstraints(catalog, cluster, ent.Seed, constraints, hasTraitConstraint, out evalTraits))
                    continue;

                bool p0Ok = true;
                for (int ri = 0; ri < primaryRules.Count; ri++)
                {
                    if (!MatchesPoiRule(p0, primaryRules[ri])) { p0Ok = false; break; }
                }
                if (!p0Ok) continue;

                // Check any other already-scanned secondary planets before scheduling unscanned ones
                bool secKnownFail = false;
                bool hasMissingPlanet = false;
                for (int gi = 1; gi < orderedPoiGroups.Count; gi++)
                {
                    CommunityPlanetEntry sp = FindScannedPlanet(ent, orderedPoiGroups[gi].Key);
                    if (sp == null) { hasMissingPlanet = true; continue; }
                    for (int ri = 0; ri < orderedPoiGroups[gi].Value.Count; ri++)
                    {
                        if (!MatchesPoiRule(sp, orderedPoiGroups[gi].Value[ri])) { secKnownFail = true; break; }
                    }
                    if (secKnownFail) break;
                }
                if (!secKnownFail && hasMissingPlanet)
                    partialPrimaryPassSeeds.Add(ent.Seed);
            }
        }

        // ==================== Batch Upload & Sync ====================

        public static string BuildCompressedBatchPayload(List<CommunitySeedEntry> seeds)
        {
            string json = BuildBatchSubmissionJson(seeds);
            byte[] raw = Encoding.UTF8.GetBytes(json);
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true))
                {
                    gz.Write(raw, 0, raw.Length);
                }
                string b64 = Convert.ToBase64String(ms.ToArray());
                return "[seed-db-gzip]\n" + b64 + "\n[/seed-db-gzip]\n";
            }
        }

        public static string BuildBatchSubmissionJson(List<CommunitySeedEntry> seeds)
        {
            StringBuilder sb = new StringBuilder((seeds != null ? seeds.Count : 1) * 420 + 64);
            sb.Append("{\"schemaVersion\":1,\"seeds\":[\n");
            if (seeds != null)
            {
                for (int i = 0; i < seeds.Count; i++)
                {
                    AppendSeedJsonCompact(sb, seeds[i]);
                    if (i < seeds.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static string BuildBatchBrowserIssueUrl(
            string repo,
            List<CommunitySeedEntry> seeds,
            out string clipboardPayload,
            out bool bodyTooLongForUrl)
        {
            string cleanRepo = IsValidRepoSlug(repo) ? repo.Trim() : "3571949306/ONI-Seed-DB";
            int n = seeds != null ? seeds.Count : 0;
            string title = string.Format(CultureInfo.InvariantCulture, "[seed-batch] 批量上传 {0} 条筛选种子索引", n);
            clipboardPayload = BuildCompressedBatchPayload(seeds);

            string fullUrl = string.Format("https://github.com/{0}/issues/new?labels=seed-submission&title={1}&body={2}",
                cleanRepo, Uri.EscapeDataString(title), Uri.EscapeDataString(clipboardPayload));

            if (fullUrl.Length <= 7200)
            {
                bodyTooLongForUrl = false;
                return fullUrl;
            }

            bodyTooLongForUrl = true;
            string shortBody = "<!-- 压缩索引数据包已自动复制到剪贴板，请直接按 Ctrl+V 粘贴到下方空白处后点击 Submit new issue -->\n\n";
            return string.Format("https://github.com/{0}/issues/new?labels=seed-submission&title={1}&body={2}",
                cleanRepo, Uri.EscapeDataString(title), Uri.EscapeDataString(shortBody));
        }

        public static bool UploadAllPendingViaGitHubApi(
            string repo,
            string token,
            string author,
            Action<string> onProgress,
            out int uploadedCount,
            out List<string> issueUrls,
            out string err)
        {
            uploadedCount = 0;
            issueUrls = new List<string>();
            err = null;

            AppUpdater.EnsureTls12();
            if (!IsValidRepoSlug(repo)) { err = "仓库格式无效，请使用 owner/repo 格式。"; return false; }
            if (string.IsNullOrEmpty(token)) { err = "未配置 GitHub Personal Access Token。"; return false; }

            List<CommunitySeedEntry> allPending = LoadAllPendingSeeds();
            if (allPending.Count == 0) { err = "当前没有待上传的种子记录。"; return false; }

            string cleanAuthor = string.IsNullOrEmpty(author) ? "Player" : author.Trim();
            for (int i = 0; i < allPending.Count; i++)
                allPending[i].Author = cleanAuthor;

            const int chunkSize = 400;
            int totalChunks = (allPending.Count + chunkSize - 1) / chunkSize;

            for (int ci = 0; ci < totalChunks; ci++)
            {
                int start = ci * chunkSize;
                int count = Math.Min(chunkSize, allPending.Count - start);
                List<CommunitySeedEntry> chunk = allPending.GetRange(start, count);

                if (onProgress != null)
                    onProgress(string.Format("正在上传第 {0}/{1} 批（{2} 条种子记录）…", ci + 1, totalChunks, count));

                string gzBody = BuildCompressedBatchPayload(chunk);
                string title = totalChunks == 1
                    ? string.Format(CultureInfo.InvariantCulture, "[seed-batch] {0} 贡献 {1} 条筛选索引", cleanAuthor, count)
                    : string.Format(CultureInfo.InvariantCulture, "[seed-batch] {0} 贡献 {1} 条筛选索引 ({2}/{3})", cleanAuthor, count, ci + 1, totalChunks);

                string iUrl, iErr;
                if (!PostSubmissionIssue(repo, token, title, gzBody, out iUrl, out iErr))
                {
                    err = iErr;
                    FlushPendingToDisk();
                    return false;
                }
                if (!string.IsNullOrEmpty(iUrl)) issueUrls.Add(iUrl);
                RemoveUploadedFromPending(chunk);
                uploadedCount += count;
            }

            FlushPendingToDisk();
            return true;
        }

        public static void ClearAllPendingAfterManualUpload()
        {
            lock (_dbLock)
            {
                EnsureAllPendingLoadedLocked();
                foreach (string pref in _pendingMem.Keys)
                    _dirtyPendingPrefixes.Add(pref);
                _pendingMem.Clear();
            }
            FlushPendingToDisk();
        }

        static void RemoveUploadedFromPending(List<CommunitySeedEntry> uploaded)
        {
            if (uploaded == null || uploaded.Count == 0) return;
            lock (_dbLock)
            {
                for (int i = 0; i < uploaded.Count; i++)
                {
                    string pref = uploaded[i].GetClusterFileKey();
                    Dictionary<string, CommunitySeedEntry> m;
                    if (_pendingMem.TryGetValue(pref, out m))
                    {
                        if (m.Remove(DedupKey(uploaded[i])))
                            _dirtyPendingPrefixes.Add(pref);
                    }
                }
            }
        }

        static bool PostSubmissionIssue(string repo, string token, string title, string body, out string issueUrl, out string err)
        {
            issueUrl = "";
            err = null;
            try
            {
                StringBuilder json = new StringBuilder(body.Length + 256);
                json.Append('{');
                json.Append("\"title\":").Append(JsonStr(title)).Append(',');
                json.Append("\"body\":").Append(JsonStr(body)).Append(',');
                json.Append("\"labels\":[\"seed-submission\"]");
                json.Append('}');

                string apiUrl = string.Format("https://api.github.com/repos/{0}/issues", repo.Trim());
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(apiUrl);
                req.Method = "POST";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.ContentType = "application/json; charset=utf-8";
                req.UserAgent = "ONI-Trainer/2.0";
                req.Headers.Add("Authorization", "Bearer " + token.Trim());
                byte[] payload = Encoding.UTF8.GetBytes(json.ToString());
                req.ContentLength = payload.Length;
                using (Stream rs = req.GetRequestStream())
                    rs.Write(payload, 0, payload.Length);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                {
                    string rtxt = sr.ReadToEnd();
                    JsonVal rv = JsonVal.Parse(rtxt);
                    if (rv != null) issueUrl = rv.GetStr("html_url");
                    return true;
                }
            }
            catch (WebException wex)
            {
                string msg = wex.Message;
                try
                {
                    if (wex.Response != null)
                        using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                            msg += " " + sr.ReadToEnd();
                }
                catch { }
                err = msg;
                return false;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        public static void TryAutoPullBackground(Action<CommunitySyncResult> onDone)
        {
            TryAutoPullBackground(null, onDone);
        }

        public static void TryAutoPullBackground(string activeClusterPrefix, Action<CommunitySyncResult> onDone)
        {
            if (!TrainerSettings.SeedDbAutoPull) return;
            DateTime? last = GetLastSyncUtc();
            string pref = !string.IsNullOrEmpty(activeClusterPrefix) ? activeClusterPrefix.Trim().ToUpperInvariant() : "";
            if (last.HasValue && (DateTime.UtcNow - last.Value).TotalHours < 6.0)
            {
                if (IsValidClusterPrefix(pref))
                    EnsureClusterSyncedBackground(pref, onDone);
                return;
            }
            if (Interlocked.CompareExchange(ref _bgPullRunning, 1, 0) != 0) return;
            Thread t = new Thread(() =>
            {
                try
                {
                    // 后台自动拉取同样走统一状态机；若已有同步在进行会立即返回 Busy，不排队阻塞
                    CommunitySyncResult res = SyncInternal(pref, false, false, null, CancellationToken.None);
                    if (onDone != null) onDone(res);
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _bgPullRunning, 0);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ==================== 分片校验 sidecar（S1-R2：避免每次同步整读全部分片） ====================
        // 每片旁路文件 <分片>.meta 记录 sha256/size/mtime/etag/last-modified：
        //   快速路径只比较 sidecar 与 FileInfo（0 次全文件读取）；sidecar 缺失或时间戳变化时才流式算一次 SHA 并回写。

        sealed class LocalShardMeta
        {
            public string Sha256 = "";
            public long Size;
            public long MtimeTicks;
            public string ETag = "";
            public string LastModified = "";
        }

        sealed class LocalShardState
        {
            public bool UpToDate;
            public bool HasLocal;
            public long Size;
            public long MtimeTicks;
            public string KnownSha = "";
            public string ETag = "";
            public string LastModified = "";
        }

        static string ShardMetaPath(string localPath)
        {
            return localPath + ".meta";
        }

        static bool TryReadShardMeta(string localPath, out LocalShardMeta meta)
        {
            meta = null;
            try
            {
                if (string.IsNullOrEmpty(localPath)) return false;
                string p = ShardMetaPath(localPath);
                if (!File.Exists(p)) return false;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                LocalShardMeta m = new LocalShardMeta();
                bool any = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = lines[i];
                    if (string.IsNullOrEmpty(s)) continue;
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    if (string.Equals(k, "sha256", StringComparison.OrdinalIgnoreCase)) { m.Sha256 = v; any = true; }
                    else if (string.Equals(k, "size", StringComparison.OrdinalIgnoreCase))
                    {
                        long lv;
                        if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) m.Size = lv;
                    }
                    else if (string.Equals(k, "mtime", StringComparison.OrdinalIgnoreCase))
                    {
                        long lv;
                        if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) m.MtimeTicks = lv;
                    }
                    else if (string.Equals(k, "etag", StringComparison.OrdinalIgnoreCase)) { m.ETag = v; any = true; }
                    else if (string.Equals(k, "lastmodified", StringComparison.OrdinalIgnoreCase)) { m.LastModified = v; any = true; }
                }
                if (!any) return false;
                meta = m;
                return true;
            }
            catch { return false; }
        }

        static void WriteShardMeta(string localPath, string sha, long size, long mtimeTicks, string etag, string lastModified)
        {
            try
            {
                if (string.IsNullOrEmpty(localPath)) return;
                StringBuilder sb = new StringBuilder(192);
                sb.AppendLine("version=1");
                sb.AppendLine("sha256=" + (sha ?? ""));
                sb.AppendLine("size=" + size.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("mtime=" + mtimeTicks.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("etag=" + (etag ?? ""));
                sb.AppendLine("lastmodified=" + (lastModified ?? ""));
                WriteBytesAtomic(ShardMetaPath(localPath), Encoding.UTF8.GetBytes(sb.ToString()));
            }
            catch { }
        }

        static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        static bool GetFileSizeMtime(string path, out long size, out long mtimeTicks)
        {
            size = 0;
            mtimeTicks = 0;
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return false;
                size = fi.Length;
                mtimeTicks = fi.LastWriteTimeUtc.Ticks;
                return true;
            }
            catch { return false; }
        }

        // 流式读取整文件计算 SHA-256（不把分片整体读进内存；只在 sidecar 缺失/失效时调用）
        static string ComputeFileSha256Hex(string path, out long size, out long mtimeTicks)
        {
            size = 0;
            mtimeTicks = 0;
            GetFileSizeMtime(path, out size, out mtimeTicks);
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        // 判定本地分片是否已是最新：先查 sidecar（O(1)），必要时才流式算一次 SHA 并回写 sidecar
        static bool TryCheckLocalShard(string localPath, string wantSha, out LocalShardState state)
        {
            state = new LocalShardState();
            try
            {
                if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath)) return false;
                long size, mtime;
                if (!GetFileSizeMtime(localPath, out size, out mtime)) return false;
                state.HasLocal = true;
                state.Size = size;
                state.MtimeTicks = mtime;

                LocalShardMeta meta;
                bool hasMeta = TryReadShardMeta(localPath, out meta);
                if (hasMeta)
                {
                    state.KnownSha = meta.Sha256 ?? "";
                    state.ETag = meta.ETag ?? "";
                    state.LastModified = meta.LastModified ?? "";
                }
                if (string.IsNullOrEmpty(wantSha))
                {
                    // manifest v1 未提供 sha：保持旧行为（文件存在即视为已缓存），不做全文件读取
                    state.UpToDate = true;
                    return true;
                }
                if (hasMeta && string.Equals(meta.Sha256, wantSha, StringComparison.OrdinalIgnoreCase) &&
                    meta.Size == size && meta.MtimeTicks == mtime)
                {
                    state.UpToDate = true;
                    state.KnownSha = wantSha;
                    return true;
                }
                long shaSize, shaMtime;
                string cur = ComputeFileSha256Hex(localPath, out shaSize, out shaMtime);
                state.Size = shaSize;
                state.MtimeTicks = shaMtime;
                state.KnownSha = cur;
                if (!string.Equals(cur, wantSha, StringComparison.OrdinalIgnoreCase)) return false;
                WriteShardMeta(localPath, cur, shaSize, shaMtime, state.ETag, state.LastModified);
                state.UpToDate = true;
                return true;
            }
            catch { return false; }
        }

        // 304 条件请求命中后：用一次完整校验确认本地文件确实可用
        static bool TryVerifyLocalShard(string localPath, string wantSha, out LocalShardState state)
        {
            state = null;
            try
            {
                if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath)) return false;
                long size, mtime;
                if (!GetFileSizeMtime(localPath, out size, out mtime)) return false;
                LocalShardMeta old;
                string etag = "";
                string lastMod = "";
                if (TryReadShardMeta(localPath, out old))
                {
                    etag = old.ETag ?? "";
                    lastMod = old.LastModified ?? "";
                }
                LocalShardState st = new LocalShardState();
                st.HasLocal = true;
                st.Size = size;
                st.MtimeTicks = mtime;
                st.ETag = etag;
                st.LastModified = lastMod;
                if (string.IsNullOrEmpty(wantSha))
                {
                    st.KnownSha = "";
                    state = st;
                    return true;
                }
                long shaSize, shaMtime;
                string cur = ComputeFileSha256Hex(localPath, out shaSize, out shaMtime);
                st.Size = shaSize;
                st.MtimeTicks = shaMtime;
                st.KnownSha = cur;
                state = st;
                return string.Equals(cur, wantSha, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static bool IsClusterItemUpToDateLocally(CommunityManifestItem item)
        {
            if (item == null || !IsValidClusterPrefix(item.ClusterPrefix)) return true;
            string up = item.ClusterPrefix.ToUpperInvariant();
            bool hasRemoteGood = !string.IsNullOrEmpty(item.GzipFile) || !string.IsNullOrEmpty(item.File);
            if (hasRemoteGood)
            {
                string wantRel = !string.IsNullOrEmpty(item.GzipFile) ? item.GzipFile : item.File;
                string wantSha = !string.IsNullOrEmpty(item.GzipFile) ? item.GzipSha256 : item.Sha256;
                string localGoodPath = Path.Combine(DataCacheDir, up + (wantRel.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? ".json.gz" : ".json"));
                LocalShardState st;
                if (!TryCheckLocalShard(localGoodPath, wantSha, out st)) return false;
            }
            if (!string.IsNullOrEmpty(item.BadFile))
            {
                string localBadPath = Path.Combine(BadDataCacheDir, up + ".json");
                LocalShardState st;
                if (!TryCheckLocalShard(localBadPath, item.BadSha256, out st)) return false;
            }
            return true;
        }

        public static void EnsureClusterSyncedBackground(string clusterPrefix, Action<CommunitySyncResult> onDone)
        {
            if (!TrainerSettings.SeedDbAutoPull) return;
            string up = (clusterPrefix ?? "").Trim().ToUpperInvariant();
            if (!IsValidClusterPrefix(up)) return;
            if (IsSyncInProgress) return;

            Thread t = new Thread(() =>
            {
                try
                {
                    // 本地已是最新的判定（含 sidecar 快速路径/必要时一次 SHA 慢路径）全部放到后台线程，
                    // 避免首次升级后 sidecar 缺失时在 UI 线程整读 19MB 分片造成卡顿
                    CommunityManifest localMan = LoadLocalManifest();
                    if (localMan != null && localMan.Clusters != null && localMan.Clusters.Count > 0)
                    {
                        CommunityManifestItem target = null;
                        for (int i = 0; i < localMan.Clusters.Count; i++)
                        {
                            if (string.Equals(localMan.Clusters[i].ClusterPrefix, up, StringComparison.OrdinalIgnoreCase))
                            {
                                target = localMan.Clusters[i];
                                break;
                            }
                        }
                        if (target == null) return;
                        if (IsClusterItemUpToDateLocally(target)) return;
                    }
                    CommunitySyncResult res = SyncInternal(up, false, false, null, CancellationToken.None);
                    if (onDone != null) onDone(res);
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ==================== 同步状态机 / 字节级进度 / 取消（S1-B5） ====================

        static void SetSyncState(CommunitySyncState state, string error)
        {
            lock (_stateLock)
            {
                _syncState = state;
                _syncStateError = error ?? "";
            }
        }

        public static CommunitySyncState SyncState
        {
            get { lock (_stateLock) return _syncState; }
        }

        public static string SyncStateError
        {
            get { lock (_stateLock) return _syncStateError; }
        }

        public static bool IsSyncInProgress
        {
            get { return SyncState == CommunitySyncState.Syncing; }
        }

        public static CommunitySyncProgress CurrentSyncProgress
        {
            get { lock (_stateLock) return _lastProgress; }
        }

        // 请求取消当前同步（手动同步/后台自动同步都适用）。取消后已下载分片保留，下次自动增量续传。
        public static void RequestCancelSync()
        {
            CancellationTokenSource cts;
            lock (_stateLock) { cts = _syncCts; }
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024.0) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024.0) return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        static string BuildProgressText(CommunitySyncProgress p)
        {
            if (p == null) return "";
            if (p.State == CommunitySyncState.Canceled) return string.IsNullOrEmpty(p.Stage) ? "同步已取消" : p.Stage;
            if (p.State == CommunitySyncState.Error) return string.IsNullOrEmpty(p.Stage) ? "同步失败" : p.Stage;
            if (p.State == CommunitySyncState.Done) return string.IsNullOrEmpty(p.Stage) ? "同步完成" : p.Stage;
            if (p.ShardTotal > 0)
            {
                int cur = p.ShardIndex > 0 ? p.ShardIndex : p.ShardDone;
                if (cur > p.ShardTotal) cur = p.ShardTotal;
                StringBuilder sb = new StringBuilder(72);
                sb.AppendFormat(CultureInfo.InvariantCulture, "同步分片 {0}/{1} · {2}", cur, p.ShardTotal, FormatBytes(p.BytesDone));
                if (p.BytesTotal > 0)
                {
                    int pct = p.TotalPercent > 0 ? p.TotalPercent : (p.ShardPercent > 0 ? p.ShardPercent : 0);
                    sb.Append(" / ").Append(FormatBytes(p.BytesTotal));
                    sb.AppendFormat(CultureInfo.InvariantCulture, "（{0}%）", pct);
                }
                return sb.ToString();
            }
            return string.IsNullOrEmpty(p.Stage) ? "同步进行中…" : p.Stage;
        }

        static CommunitySyncProgress MakeProgress(SyncContext ctx, CommunitySyncState state, string stage, string prefix)
        {
            CommunitySyncProgress p = new CommunitySyncProgress();
            p.State = state;
            p.Stage = stage ?? "";
            p.ClusterPrefix = prefix ?? "";
            if (ctx != null)
            {
                p.ShardTotal = ctx.ShardTotal;
                p.ShardDone = Interlocked.CompareExchange(ref ctx.ShardDone, 0, 0);
                p.BytesDone = Interlocked.Read(ref ctx.BytesDone);
                p.BytesTotal = ctx.BytesTotal;
                p.ShardIndex = Interlocked.CompareExchange(ref ctx.ActiveShardIndex, 0, 0);
                long shardExpected = Interlocked.Read(ref ctx.ActiveShardExpected);
                long shardGot = Interlocked.Read(ref ctx.ActiveShardGot);
                if (shardExpected > 0)
                {
                    long sp = shardGot * 100L / shardExpected;
                    if (sp < 0) sp = 0;
                    if (sp > 100) sp = 100;
                    p.ShardPercent = (int)sp;
                }
                if (p.BytesTotal > 0)
                {
                    long tp = p.BytesDone * 100L / p.BytesTotal;
                    if (tp < 0) tp = 0;
                    if (tp > 100) tp = 100;
                    p.ShardPercent = p.ShardPercent >= 0 ? p.ShardPercent : 0;
                    p.TotalPercent = (int)tp;
                }
            }
            return p;
        }

        static void PublishProgress(CommunitySyncProgress p, Action<CommunitySyncProgress> onProgress)
        {
            if (p == null) return;
            try { p.Text = BuildProgressText(p); } catch { }
            lock (_stateLock)
            {
                _lastProgress = p;
                if (p.State == CommunitySyncState.Syncing || p.State == CommunitySyncState.Idle)
                    _syncState = p.State;
            }
            Action<CommunitySyncProgress> ev = SyncProgress;
            if (ev != null)
            {
                try { ev(p); } catch { }
            }
            if (onProgress != null)
            {
                try { onProgress(p); } catch { }
            }
        }

        static void PublishStage(SyncContext ctx, string stage)
        {
            PublishProgress(MakeProgress(ctx, CommunitySyncState.Syncing, stage, ""), ctx != null ? ctx.OnProgress : null);
        }

        static void ReportShardProgress(SyncContext ctx, SyncShardPlan plan, long shardGot, bool force)
        {
            if (ctx == null || plan == null) return;
            Interlocked.Exchange(ref ctx.ActiveShardIndex, plan.Index);
            Interlocked.Exchange(ref ctx.ActiveShardExpected, plan.ExpectedBytes);
            long prev = Interlocked.Exchange(ref plan.ReportedBytes, shardGot);
            if (shardGot > prev) Interlocked.Add(ref ctx.BytesDone, shardGot - prev);
            if (!force)
            {
                long now = DateTime.UtcNow.Ticks;
                if (now - Interlocked.Read(ref ctx.LastProgressTicks) < TimeSpan.TicksPerMillisecond * 120) return;
            }
            Interlocked.Exchange(ref ctx.LastProgressTicks, DateTime.UtcNow.Ticks);
            PublishProgress(MakeProgress(ctx, CommunitySyncState.Syncing, "正在下载社区索引分片…", plan.Prefix), ctx.OnProgress);
        }

        // 单次同步的下载计划条目（好分片 / 坏种黑名单分片）
        sealed class SyncShardPlan
        {
            public string Prefix = "";
            public bool IsBad;
            public string RelPath = "";
            public string LocalPath = "";
            public string AltPath = "";
            public string WantSha = "";
            public long ExpectedBytes;
            public int Index;
            public string ETag = "";
            public string LastModified = "";
            public long ReportedBytes;
        }

        // 单次同步的运行上下文（并行下载线程共享）
        sealed class SyncContext
        {
            public string Repo = "";
            public string Branch = "";
            public string Mirror = "";
            public string PreferredSource = "";
            public readonly object SourceLock = new object();
            public CancellationToken Token;
            public Action<CommunitySyncProgress> OnProgress;
            public List<SyncShardPlan> Plans;
            public int NextPlanIndex = -1;
            public long BytesDone;
            public long BytesTotal;
            public int ShardTotal;
            public int ShardDone;
            public int ActiveShardIndex;
            public long ActiveShardGot;
            public long ActiveShardExpected;
            public int UpdatedCount;
            public volatile bool AbortAll;
            public volatile bool CancelObserved;
            public string FatalError = "";
            public readonly object FatalLock = new object();
            public long LastProgressTicks;
        }

        sealed class HttpFetchInfo
        {
            public bool Ok;
            public bool NotModified;
            public long Bytes;
            public long ContentLength;
            public string ETag = "";
            public string LastModified = "";
        }

        public static CommunitySyncResult SyncNow(bool forceAll, Action<string> onStatus)
        {
            Action<CommunitySyncProgress> progress = null;
            if (onStatus != null)
            {
                progress = delegate(CommunitySyncProgress p)
                {
                    if (p != null && !string.IsNullOrEmpty(p.Text)) onStatus(p.Text);
                };
            }
            return SyncInternal(null, true, forceAll, progress, CancellationToken.None);
        }

        public static CommunitySyncResult SyncNow(bool forceAll, Action<CommunitySyncProgress> onProgress, CancellationToken cancellationToken)
        {
            return SyncInternal(null, true, forceAll, onProgress, cancellationToken);
        }

        static CommunitySyncResult SyncInternal(string targetClusterPrefix, bool syncAllClusters, bool forceAll,
            Action<CommunitySyncProgress> onProgress, CancellationToken cancellationToken)
        {
            bool taken = false;
            try
            {
                Monitor.TryEnter(_syncLock, 0, ref taken);
                if (!taken)
                {
                    // 状态机：同步中重复调用直接返回当前状态，不阻塞调用线程（尤其是 UI 线程）
                    CommunitySyncResult busy = new CommunitySyncResult();
                    busy.Success = false;
                    busy.Busy = true;
                    busy.State = SyncState;
                    busy.Error = "社区索引正在同步中，请稍候或点击「取消同步」。";
                    return busy;
                }
                return SyncInternalLocked(targetClusterPrefix, syncAllClusters, forceAll, onProgress, cancellationToken);
            }
            finally
            {
                if (taken) Monitor.Exit(_syncLock);
            }
        }

        // 早期失败（仓库配置 / manifest 下载 / 解析）同样广播终态与 StateChanged，
        // 避免已切到「取消同步」的 UI 卡在 Syncing（SA-05）。
        static void FailSyncEarly(CommunitySyncResult res, string error, Action<CommunitySyncProgress> onProgress)
        {
            res.Success = false;
            res.Error = error ?? "";
            res.State = CommunitySyncState.Error;
            SetSyncState(CommunitySyncState.Error, res.Error);
            CommunitySyncProgress ep = new CommunitySyncProgress();
            ep.State = CommunitySyncState.Error;
            ep.Stage = res.Error;
            PublishProgress(ep, onProgress);
            NotifyStateChanged();
        }

        static CommunitySyncResult SyncInternalLocked(string targetClusterPrefix, bool syncAllClusters, bool forceAll,
            Action<CommunitySyncProgress> onProgress, CancellationToken cancellationToken)
        {
            CommunitySyncResult res = new CommunitySyncResult();
            CancellationTokenSource cts = null;
            try
            {
                cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                lock (_stateLock) { _syncCts = cts; }
                SetSyncState(CommunitySyncState.Syncing, "");

                AppUpdater.EnsureTls12();
                string repo = (TrainerSettings.SeedDbRepo ?? "").Trim();
                string branch = (TrainerSettings.SeedDbBranch ?? "main").Trim();
                string mirror = (TrainerSettings.SeedDbMirror ?? "").Trim();
                if (!IsValidRepoSlug(repo))
                {
                    FailSyncEarly(res, "仓库地址格式无效，请使用 owner/repo 格式（例如 3571949306/ONI-Seed-DB）。", onProgress);
                    return res;
                }
                if (string.IsNullOrEmpty(branch)) branch = "main";

                Directory.CreateDirectory(CacheDir);
                Directory.CreateDirectory(DataCacheDir);
                Directory.CreateDirectory(BadDataCacheDir);
                CleanupStalePartFiles(CacheDir, 24);

                SyncContext ctx = new SyncContext();
                ctx.Repo = repo;
                ctx.Branch = branch;
                ctx.Mirror = mirror;
                ctx.Token = cts.Token;
                ctx.OnProgress = onProgress;

                PublishStage(ctx, "正在获取社区索引 manifest.json…");

                byte[] manifestBytes;
                string usedSource;
                string manifestErr;
                bool manifestNotModified;
                string manifestETag;
                string manifestLastMod;
                if (!DownloadManifestFile(ctx, out manifestBytes, out usedSource, out manifestErr, out manifestNotModified,
                    out manifestETag, out manifestLastMod))
                {
                    FailSyncEarly(res, string.IsNullOrEmpty(manifestErr) ? "无法连接社区仓库获取索引。" : manifestErr, onProgress);
                    return res;
                }

                CommunityManifest manifest;
                try
                {
                    manifest = ParseManifestJson(Encoding.UTF8.GetString(manifestBytes));
                }
                catch (Exception ex)
                {
                    FailSyncEarly(res, "解析 manifest.json 失败：" + ex.Message, onProgress);
                    return res;
                }

                string targetUp = !string.IsNullOrEmpty(targetClusterPrefix) ? targetClusterPrefix.Trim().ToUpperInvariant() : "";
                PublishStage(ctx, "正在校验本地分片缓存…");
                int scannedClusters;
                List<SyncShardPlan> plans = BuildSyncPlan(ctx, manifest, syncAllClusters, forceAll, targetUp, out scannedClusters);
                ctx.Plans = plans;
                ctx.NextPlanIndex = -1;

                if (plans.Count > 0)
                {
                    PublishStage(ctx, string.Format(CultureInfo.InvariantCulture,
                        "本地校验完成：{0} 个分片需下载（{1} 路并发）…", plans.Count, Math.Min(MaxParallelDownloads, plans.Count)));
                    RunDownloadWorkers(ctx);
                    if (ctx.CancelObserved || cts.IsCancellationRequested)
                        throw new OperationCanceledException(cts.Token);
                    if (!string.IsNullOrEmpty(ctx.FatalError))
                    {
                        res.Error = ctx.FatalError;
                        res.UpdatedClusters = ctx.UpdatedCount;
                        res.State = CommunitySyncState.Error;
                        SetSyncState(CommunitySyncState.Error, res.Error);
                        CommunitySyncProgress fp = new CommunitySyncProgress();
                        fp.State = CommunitySyncState.Error;
                        fp.Stage = ctx.FatalError;
                        PublishProgress(fp, onProgress);
                        NotifyStateChanged();
                        try { CleanupStalePartFiles(CacheDir, 0); } catch { }
                        return res;
                    }
                }

                // 仅在同步成功后统一落盘 manifest + sidecar，取消/失败不会留下半成品索引
                string manifestLocalPath = Path.Combine(CacheDir, "manifest.json");
                WriteBytesAtomic(manifestLocalPath, manifestBytes);
                long manifestSize, manifestMtime;
                if (!GetFileSizeMtime(manifestLocalPath, out manifestSize, out manifestMtime))
                {
                    manifestSize = manifestBytes.LongLength;
                    manifestMtime = 0;
                }
                WriteShardMeta(manifestLocalPath, ComputeSha256Hex(manifestBytes), manifestBytes.LongLength, manifestMtime,
                    manifestETag, manifestLastMod);
                WriteLastSyncUtc(DateTime.UtcNow);

                res.Success = true;
                res.UpdatedClusters = ctx.UpdatedCount;
                res.TotalSeeds = manifest.TotalSeeds;
                res.UsedSource = !string.IsNullOrEmpty(ctx.PreferredSource) ? ctx.PreferredSource : (usedSource ?? "");
                res.Manifest = manifest;
                res.State = CommunitySyncState.Done;
                SetSyncState(CommunitySyncState.Done, "");
                CommunitySyncProgress dp = new CommunitySyncProgress();
                dp.State = CommunitySyncState.Done;
                dp.Stage = string.Format(CultureInfo.InvariantCulture, "同步完成：更新 {0} 个分片，远端共 {1} 条种子",
                    ctx.UpdatedCount, manifest.TotalSeeds);
                dp.ShardTotal = ctx.ShardTotal;
                dp.ShardDone = ctx.ShardTotal;
                dp.BytesDone = Interlocked.Read(ref ctx.BytesDone);
                dp.BytesTotal = ctx.BytesTotal;
                PublishProgress(dp, onProgress);
                NotifyStateChanged();
                return res;
            }
            catch (OperationCanceledException)
            {
                res.Success = false;
                res.Canceled = true;
                res.State = CommunitySyncState.Canceled;
                res.Error = "同步已取消（已下载的分片会保留，下次同步会自动增量续传）。";
                SetSyncState(CommunitySyncState.Canceled, "");
                try { CleanupStalePartFiles(CacheDir, 0); } catch { }
                CommunitySyncProgress cp = new CommunitySyncProgress();
                cp.State = CommunitySyncState.Canceled;
                cp.Stage = "同步已取消（已下载的分片会保留）";
                PublishProgress(cp, onProgress);
                return res;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.State = CommunitySyncState.Error;
                res.Error = "同步失败：" + ex.Message;
                SetSyncState(CommunitySyncState.Error, res.Error);
                try { CleanupStalePartFiles(CacheDir, 0); } catch { }
                CommunitySyncProgress ep = new CommunitySyncProgress();
                ep.State = CommunitySyncState.Error;
                ep.Stage = res.Error;
                PublishProgress(ep, onProgress);
                return res;
            }
            finally
            {
                lock (_stateLock)
                {
                    if (_syncCts == cts) _syncCts = null;
                }
                if (cts != null)
                {
                    try { cts.Dispose(); } catch { }
                }
            }
        }

        // 依据 manifest 生成需下载分片清单；forceAll 时全部重下，否则先用 sidecar 做增量判定
        static List<SyncShardPlan> BuildSyncPlan(SyncContext ctx, CommunityManifest manifest, bool syncAllClusters,
            bool forceAll, string targetUp, out int scannedClusters)
        {
            List<SyncShardPlan> plans = new List<SyncShardPlan>();
            long bytesTotal = 0;
            int scan = 0;
            for (int i = 0; i < manifest.Clusters.Count; i++)
            {
                CommunityManifestItem item = manifest.Clusters[i];
                if (!IsValidClusterPrefix(item.ClusterPrefix)) continue;
                string up = item.ClusterPrefix.ToUpperInvariant();

                bool shouldSyncThis = syncAllClusters ||
                    (!string.IsNullOrEmpty(targetUp) && string.Equals(up, targetUp, StringComparison.OrdinalIgnoreCase)) ||
                    (ResolveCachedClusterFilePath(up) != null) ||
                    File.Exists(Path.Combine(BadDataCacheDir, up + ".json"));
                if (!shouldSyncThis) continue;
                scan++;

                bool hasRemoteGood = !string.IsNullOrEmpty(item.GzipFile) || !string.IsNullOrEmpty(item.File);
                if (hasRemoteGood)
                {
                    bool useGz = !string.IsNullOrEmpty(item.GzipFile);
                    string rel = useGz
                        ? item.GzipFile.TrimStart('/')
                        : (string.IsNullOrEmpty(item.File) ? ("data/" + up + ".json") : item.File.TrimStart('/'));
                    string wantSha = useGz ? item.GzipSha256 : item.Sha256;
                    bool isGzTarget = rel.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);
                    string localPath = Path.Combine(DataCacheDir, up + (isGzTarget ? ".json.gz" : ".json"));
                    LocalShardState st = null;
                    bool upToDate = !forceAll && TryCheckLocalShard(localPath, wantSha, out st);
                    if (!upToDate)
                    {
                        SyncShardPlan plan = new SyncShardPlan();
                        plan.Prefix = up;
                        plan.IsBad = false;
                        plan.RelPath = rel;
                        plan.LocalPath = localPath;
                        plan.AltPath = Path.Combine(DataCacheDir, up + (isGzTarget ? ".json" : ".json.gz"));
                        plan.WantSha = wantSha ?? "";
                        plan.ExpectedBytes = useGz ? item.GzipBytes : 0;
                        if (st != null)
                        {
                            plan.ETag = st.ETag ?? "";
                            plan.LastModified = st.LastModified ?? "";
                        }
                        plans.Add(plan);
                        if (plan.ExpectedBytes > 0) bytesTotal += plan.ExpectedBytes;
                    }
                }

                if (!string.IsNullOrEmpty(item.BadFile))
                {
                    string badPath = Path.Combine(BadDataCacheDir, up + ".json");
                    LocalShardState st2 = null;
                    bool badUpToDate = !forceAll && TryCheckLocalShard(badPath, item.BadSha256, out st2);
                    if (!badUpToDate)
                    {
                        SyncShardPlan plan = new SyncShardPlan();
                        plan.Prefix = up;
                        plan.IsBad = true;
                        plan.RelPath = item.BadFile.TrimStart('/');
                        plan.LocalPath = badPath;
                        plan.AltPath = "";
                        plan.WantSha = item.BadSha256 ?? "";
                        plan.ExpectedBytes = 0;
                        if (st2 != null)
                        {
                            plan.ETag = st2.ETag ?? "";
                            plan.LastModified = st2.LastModified ?? "";
                        }
                        plans.Add(plan);
                    }
                }
            }

            // 大分片优先：并行时先铺满各条通道，缩短整体墙钟时间
            plans.Sort(delegate(SyncShardPlan a, SyncShardPlan b) { return b.ExpectedBytes.CompareTo(a.ExpectedBytes); });
            for (int i = 0; i < plans.Count; i++) plans[i].Index = i + 1;
            ctx.ShardTotal = plans.Count;
            ctx.BytesTotal = bytesTotal;
            scannedClusters = scan;
            return plans;
        }

        static void RunDownloadWorkers(SyncContext ctx)
        {
            int workerCount = MaxParallelDownloads;
            if (workerCount > ctx.Plans.Count) workerCount = ctx.Plans.Count;
            if (workerCount < 1) workerCount = 1;
            Thread[] threads = new Thread[workerCount];
            for (int i = 0; i < workerCount; i++)
            {
                Thread th = new Thread(delegate() { DownloadWorkerLoop(ctx); });
                th.IsBackground = true;
                th.Name = "社区索引同步" + (i + 1).ToString(CultureInfo.InvariantCulture);
                threads[i] = th;
            }
            for (int i = 0; i < threads.Length; i++) threads[i].Start();
            for (int i = 0; i < threads.Length; i++) threads[i].Join();
        }

        static void DownloadWorkerLoop(SyncContext ctx)
        {
            try
            {
                while (true)
                {
                    if (ctx.Token.IsCancellationRequested) { ctx.CancelObserved = true; return; }
                    if (ctx.AbortAll) return;
                    int idx = Interlocked.Increment(ref ctx.NextPlanIndex);
                    if (idx < 0 || idx >= ctx.Plans.Count) return;
                    DownloadOneShard(ctx, ctx.Plans[idx]);
                }
            }
            catch (OperationCanceledException)
            {
                ctx.CancelObserved = true;
            }
            catch (Exception ex)
            {
                lock (ctx.FatalLock)
                {
                    if (string.IsNullOrEmpty(ctx.FatalError)) ctx.FatalError = "同步线程异常：" + ex.Message;
                }
                ctx.AbortAll = true;
            }
        }

        // 下载单个分片：URL 候选顺序沿用 BuildCandidateUrls；网络失败重试 2 次，SHA 不符额外重试 1 次
        static bool DownloadOneShard(SyncContext ctx, SyncShardPlan plan)
        {
            string lastErr = "";
            string ifNoneMatch = !string.IsNullOrEmpty(plan.ETag) ? plan.ETag : null;
            string ifModifiedSince = !string.IsNullOrEmpty(plan.LastModified) ? plan.LastModified : null;
            bool shaRetried = false;
            bool giveUp = false;
            for (int attempt = 0; attempt <= MaxDownloadRetries && !giveUp; attempt++)
            {
                if (ctx.Token.IsCancellationRequested) { ctx.CancelObserved = true; return false; }
                if (ctx.AbortAll) return false;

                List<string> urls;
                lock (ctx.SourceLock)
                {
                    urls = BuildCandidateUrls(plan.RelPath, ctx.Repo, ctx.Branch, ctx.Mirror, ctx.PreferredSource);
                }
                for (int u = 0; u < urls.Count; u++)
                {
                    if (ctx.Token.IsCancellationRequested) { ctx.CancelObserved = true; return false; }
                    string url = urls[u];
                    string partPath = plan.LocalPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
                    try
                    {
                        Interlocked.Exchange(ref plan.ReportedBytes, 0);
                        ReportShardProgress(ctx, plan, 0, true);

                        HttpFetchInfo info;
                        string ferr;
                        bool ok = HttpFetchToFile(url, partPath, plan.ExpectedBytes, ifNoneMatch, ifModifiedSince,
                            ctx.Token,
                            delegate(long got) { ReportShardProgress(ctx, plan, got, false); },
                            out info, out ferr);
                        if (!ok)
                        {
                            lastErr = ferr ?? "网络异常";
                            TryDeleteFile(partPath);
                            continue;
                        }

                        if (info.NotModified)
                        {
                            TryDeleteFile(partPath);
                            // 304：远端未变化 → 完整校验一次本地文件，通过则刷新 sidecar 并跳过下载
                            LocalShardState verify;
                            if (TryVerifyLocalShard(plan.LocalPath, plan.WantSha, out verify))
                            {
                                string etag304 = !string.IsNullOrEmpty(info.ETag) ? info.ETag : verify.ETag;
                                string lm304 = !string.IsNullOrEmpty(info.LastModified) ? info.LastModified : verify.LastModified;
                                WriteShardMeta(plan.LocalPath, verify.KnownSha, verify.Size, verify.MtimeTicks, etag304, lm304);
                                CompleteShard(ctx, plan, 0, false);
                                return true;
                            }
                            // 本地文件与远端声明不一致 → 去掉条件头，按正常流程重新下载
                            ifNoneMatch = null;
                            ifModifiedSince = null;
                            continue;
                        }

                        string gotSha = "";
                        if (!string.IsNullOrEmpty(plan.WantSha))
                        {
                            long pSize, pMtime;
                            gotSha = ComputeFileSha256Hex(partPath, out pSize, out pMtime);
                            if (!string.Equals(gotSha, plan.WantSha, StringComparison.OrdinalIgnoreCase))
                            {
                                TryDeleteFile(partPath);
                                lastErr = "SHA-256 校验失败";
                                if (!shaRetried)
                                {
                                    shaRetried = true;
                                    break; // 重新下一遍（B5：sha 不符重试 1 次）
                                }
                                giveUp = true; // 重试后仍不符：判定该分片损坏，不再继续重试
                                break;
                            }
                        }

                        ReplaceFileAtomic(partPath, plan.LocalPath);
                        if (!string.IsNullOrEmpty(plan.AltPath)) TryDeleteFile(plan.AltPath);
                        long fSize, fMtime;
                        GetFileSizeMtime(plan.LocalPath, out fSize, out fMtime);
                        WriteShardMeta(plan.LocalPath, gotSha, fSize, fMtime, info.ETag, info.LastModified);
                        lock (ctx.SourceLock)
                        {
                            if (string.IsNullOrEmpty(ctx.PreferredSource))
                                ctx.PreferredSource = DetectSourceLabel(url, ctx.Mirror);
                        }
                        CompleteShard(ctx, plan, info.Bytes, true);
                        return true;
                    }
                    catch (OperationCanceledException)
                    {
                        TryDeleteFile(partPath);
                        ctx.CancelObserved = true;
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lastErr = ex.Message;
                        TryDeleteFile(partPath);
                    }
                }
                if (!giveUp && attempt < MaxDownloadRetries) CancellableSleep(ctx.Token, 400 * (attempt + 1));
            }
            lock (ctx.FatalLock)
            {
                if (string.IsNullOrEmpty(ctx.FatalError))
                    ctx.FatalError = string.Format("下载分片 {0}{1} 失败：{2}",
                        plan.Prefix, plan.IsBad ? "（坏种黑名单）" : "",
                        string.IsNullOrEmpty(lastErr) ? "网络异常" : lastErr);
            }
            ctx.AbortAll = true;
            return false;
        }

        static void CompleteShard(SyncContext ctx, SyncShardPlan plan, long bytes, bool countAsUpdated)
        {
            Interlocked.Exchange(ref plan.ReportedBytes, bytes);
            Interlocked.Exchange(ref ctx.ActiveShardExpected, plan.ExpectedBytes);
            Interlocked.Exchange(ref ctx.ActiveShardGot, bytes);
            Interlocked.Increment(ref ctx.ShardDone);
            if (countAsUpdated) Interlocked.Increment(ref ctx.UpdatedCount);
            InvalidateClusterCache(plan);
            Interlocked.Exchange(ref ctx.ActiveShardIndex, plan.Index);
            PublishProgress(MakeProgress(ctx, CommunitySyncState.Syncing, "正在下载社区索引分片…", plan.Prefix), ctx.OnProgress);
        }

        static void InvalidateClusterCache(SyncShardPlan plan)
        {
            lock (_dbLock)
            {
                _mergedCache.Remove(plan.Prefix);
                if (plan.IsBad) _badCache.Remove(plan.Prefix);
            }
        }

        // 拉取 manifest.json：本地有 sidecar 时先发条件请求（If-None-Match / If-Modified-Since），304 直接复用本地文件
        // 注意：这里只负责“取到字节 + ETag”，真正的落盘在同步成功收尾时统一做，避免取消/失败留下半成品 manifest
        static bool DownloadManifestFile(SyncContext ctx, out byte[] manifestBytes, out string usedSource,
            out string err, out bool notModified, out string manifestETag, out string manifestLastMod)
        {
            manifestBytes = null;
            usedSource = "";
            err = null;
            notModified = false;
            manifestETag = "";
            manifestLastMod = "";
            string localPath = Path.Combine(CacheDir, "manifest.json");
            bool hasLocal = File.Exists(localPath);
            string ifNoneMatch = null;
            string ifModifiedSince = null;
            if (hasLocal)
            {
                LocalShardMeta lm;
                if (TryReadShardMeta(localPath, out lm))
                {
                    if (!string.IsNullOrEmpty(lm.ETag)) ifNoneMatch = lm.ETag;
                    if (!string.IsNullOrEmpty(lm.LastModified)) ifModifiedSince = lm.LastModified;
                }
            }
            List<string> urls = BuildCandidateUrls("manifest.json", ctx.Repo, ctx.Branch, ctx.Mirror, null);
            StringBuilder errs = new StringBuilder();
            int passes = (ifNoneMatch != null || ifModifiedSince != null) ? 2 : 1;
            for (int pass = 0; pass < passes; pass++)
            {
                string inm = pass == 0 ? ifNoneMatch : null;
                string ims = pass == 0 ? ifModifiedSince : null;
                for (int i = 0; i < urls.Count; i++)
                {
                    string url = urls[i];
                    string tmpPath = Path.Combine(CacheDir, "manifest." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part");
                    HttpFetchInfo info;
                    string ferr;
                    bool ok = HttpFetchToFile(url, tmpPath, 0, inm, ims, ctx.Token, null, out info, out ferr);
                    if (!ok)
                    {
                        TryDeleteFile(tmpPath);
                        if (errs.Length > 0) errs.Append("; ");
                        errs.Append(ferr ?? "fail");
                        continue;
                    }
                    usedSource = DetectSourceLabel(url, ctx.Mirror);
                    if (info.NotModified)
                    {
                        TryDeleteFile(tmpPath);
                        if (hasLocal)
                        {
                            byte[] cached = null;
                            try { cached = File.ReadAllBytes(localPath); } catch { cached = null; }
                            if (cached != null && cached.Length > 0)
                            {
                                long lsize, lmtime;
                                if (!GetFileSizeMtime(localPath, out lsize, out lmtime)) { lsize = cached.LongLength; lmtime = 0; }
                                LocalShardMeta old;
                                string etag = info.ETag ?? "";
                                string lastMod = info.LastModified ?? "";
                                if (TryReadShardMeta(localPath, out old))
                                {
                                    if (string.IsNullOrEmpty(etag)) etag = old.ETag;
                                    if (string.IsNullOrEmpty(lastMod)) lastMod = old.LastModified;
                                }
                                WriteShardMeta(localPath, ComputeSha256Hex(cached), lsize, lmtime, etag, lastMod);
                                manifestBytes = cached;
                                manifestETag = etag;
                                manifestLastMod = lastMod;
                                notModified = true;
                                return true;
                            }
                        }
                        // 304 但本地副本不可用 → 去掉条件头重新请求一次
                        hasLocal = false;
                        if (inm != null || ims != null)
                        {
                            inm = null;
                            ims = null;
                            i = -1;
                        }
                        continue;
                    }

                    byte[] data;
                    try
                    {
                        data = File.ReadAllBytes(tmpPath);
                    }
                    catch (Exception ex)
                    {
                        TryDeleteFile(tmpPath);
                        err = "读取 manifest 缓存失败：" + ex.Message;
                        return false;
                    }
                    TryDeleteFile(tmpPath);
                    if (data == null || data.Length == 0)
                    {
                        err = "manifest.json 内容为空";
                        return false;
                    }
                    manifestETag = info.ETag ?? "";
                    manifestLastMod = info.LastModified ?? "";
                    manifestBytes = data;
                    return true;
                }
            }
            err = errs.Length > 0 ? errs.ToString() : "无法连接社区仓库获取索引。";
            return false;
        }

        static string DetectSourceLabel(string url, string mirror)
        {
            if (string.IsNullOrEmpty(url)) return "";
            if (url.IndexOf("cdn.jsdelivr.net", StringComparison.OrdinalIgnoreCase) >= 0) return "jsdelivr";
            if (url.IndexOf("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0)
                return string.IsNullOrEmpty(mirror) ? "GitHub Raw" : "镜像源";
            return "镜像源";
        }

        // 流式下载到 .part 文件：支持 If-None-Match / If-Modified-Since 条件请求与 CancellationToken 中止
        static bool HttpFetchToFile(
            string url, string partPath, long expectedTotal,
            string ifNoneMatch, string ifModifiedSince,
            CancellationToken token,
            Action<long> onBytes,
            out HttpFetchInfo info, out string err)
        {
            info = new HttpFetchInfo();
            err = null;
            HttpWebRequest req = null;
            bool conditional = false;
            try
            {
                req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.UserAgent = "ONI-Trainer/2.0";
                req.AllowAutoRedirect = true;
                // .NET 默认每主机并发连接数为 2，会架空多路并行下载；按并行度放宽该主机的连接上限
                try
                {
                    if (req.ServicePoint.ConnectionLimit < MaxParallelDownloads + 1)
                        req.ServicePoint.ConnectionLimit = MaxParallelDownloads + 1;
                }
                catch { }
                if (!url.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                    req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (!string.IsNullOrEmpty(ifNoneMatch))
                {
                    try { req.Headers.Add("If-None-Match", ifNoneMatch); conditional = true; } catch { }
                }
                if (!string.IsNullOrEmpty(ifModifiedSince))
                {
                    try { req.Headers.Add("If-Modified-Since", ifModifiedSince); conditional = true; } catch { }
                }
                using (token.Register(delegate { try { if (req != null) req.Abort(); } catch { } }))
                {
                    HttpWebResponse resp = null;
                    try
                    {
                        resp = (HttpWebResponse)req.GetResponse();
                        int code = (int)resp.StatusCode;
                        info.ETag = resp.Headers["ETag"] ?? "";
                        info.LastModified = resp.Headers["Last-Modified"] ?? "";
                        if (conditional && code == 304)
                        {
                            info.NotModified = true;
                            info.Ok = true;
                            return true;
                        }
                        info.ContentLength = resp.ContentLength;
                        string dir = Path.GetDirectoryName(partPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        using (Stream st = resp.GetResponseStream())
                        using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                        {
                            byte[] buf = new byte[65536];
                            long got = 0;
                            int n;
                            while ((n = st.Read(buf, 0, buf.Length)) > 0)
                            {
                                token.ThrowIfCancellationRequested();
                                fs.Write(buf, 0, n);
                                got += n;
                                if (got > 128L * 1024 * 1024)
                                    throw new InvalidOperationException("响应体积过大 (>128MB)");
                                if (onBytes != null)
                                {
                                    try { onBytes(got); } catch { }
                                }
                            }
                            fs.Flush();
                            info.Bytes = got;
                        }
                        info.Ok = true;
                        return true;
                    }
                    finally
                    {
                        if (resp != null)
                        {
                            try { resp.Close(); } catch { }
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (WebException wex)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                // .NET Framework 会把条件请求命中的 304 当作 WebException(ProtocolError) 抛出，这里按 NotModified 处理
                HttpWebResponse wresp = wex.Response as HttpWebResponse;
                if (conditional && wresp != null && (int)wresp.StatusCode == 304)
                {
                    try
                    {
                        info.ETag = wresp.Headers["ETag"] ?? "";
                        info.LastModified = wresp.Headers["Last-Modified"] ?? "";
                    }
                    catch { }
                    info.NotModified = true;
                    info.Ok = true;
                    try { wresp.Close(); } catch { }
                    return true;
                }
                err = wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                err = ex.Message;
                return false;
            }
            finally
            {
                try { if (req != null) req.Abort(); } catch { }
            }
        }

        static List<string> BuildCandidateUrls(string relPath, string repo, string branch, string mirror, string preferredBase)
        {
            List<string> urls = new List<string>();
            string cleanRel = relPath.TrimStart('/');
            string rawDirect = string.Format("https://raw.githubusercontent.com/{0}/{1}/{2}", repo, branch, cleanRel);
            string jsdUrl = string.Format("https://cdn.jsdelivr.net/gh/{0}@{1}/{2}", repo, branch, cleanRel);

            if (!string.IsNullOrEmpty(mirror))
            {
                string m = mirror.Trim();
                if (m.IndexOf("{url}", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    urls.Add(m.Replace("{url}", Uri.EscapeUriString(rawDirect)));
                }
                else if (m.IndexOf("{path}", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    urls.Add(m.Replace("{repo}", repo).Replace("{branch}", branch).Replace("{path}", cleanRel));
                }
                else
                {
                    string mTrim = m.TrimEnd('/');
                    bool isLocal = mTrim.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                                   mTrim.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase);
                    urls.Add(mTrim + "/" + cleanRel);
                    if (!isLocal)
                        urls.Add(mTrim + "/" + rawDirect);
                }
            }

            if (!string.IsNullOrEmpty(preferredBase) && string.Equals(preferredBase, "jsdelivr", StringComparison.Ordinal))
            {
                urls.Add(jsdUrl);
                urls.Add(rawDirect);
            }
            else
            {
                urls.Add(rawDirect);
                urls.Add(jsdUrl);
            }
            return urls;
        }
        static void ReplaceFileAtomic(string sourcePath, string targetPath)
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            if (!File.Exists(targetPath))
            {
                File.Move(sourcePath, targetPath);
                return;
            }
            try
            {
                File.Replace(sourcePath, targetPath, null, true);
                return;
            }
            catch { }
            // 保留旧目标直到新文件就位；失败时回滚，不先删除目标。
            string bak = targetPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak";
            File.Move(targetPath, bak);
            try
            {
                File.Move(sourcePath, targetPath);
            }
            catch
            {
                try { if (File.Exists(bak) && !File.Exists(targetPath)) File.Move(bak, targetPath); } catch { }
                throw;
            }
            try { if (File.Exists(bak)) File.Delete(bak); } catch { }
        }

        static void CancellableSleep(CancellationToken token, int milliseconds)
        {
            int waited = 0;
            while (waited < milliseconds)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                Thread.Sleep(100);
                waited += 100;
            }
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
        }

        // 清理残留 .part（崩溃/取消留下的临时文件）；olderThanHours<=0 表示全部清理
        static void CleanupStalePartFiles(string rootDir, int olderThanHours)
        {
            try
            {
                if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return;
                string[] files = Directory.GetFiles(rootDir, "*.part", SearchOption.AllDirectories);
                DateTime cutoff = DateTime.UtcNow.AddHours(-Math.Max(0, olderThanHours));
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        if (olderThanHours <= 0 || File.GetLastWriteTimeUtc(files[i]) < cutoff)
                            File.Delete(files[i]);
                    }
                    catch { }
                }
            }
            catch { }
        }

        static void WriteBytesAtomic(string targetPath, byte[] data)
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string tmp = targetPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (!File.Exists(targetPath))
                {
                    File.Move(tmp, targetPath);
                    return;
                }
                try
                {
                    File.Replace(tmp, targetPath, null, true);
                    return;
                }
                catch { }
                // 某些文件系统不支持 File.Replace：先把旧目标改名为 .bak（不删除），新文件就位失败则回滚。
                string bak = targetPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak";
                File.Move(targetPath, bak);
                try
                {
                    File.Move(tmp, targetPath);
                }
                catch
                {
                    try { if (File.Exists(bak) && !File.Exists(targetPath)) File.Move(bak, targetPath); } catch { }
                    throw;
                }
                try { if (File.Exists(bak)) File.Delete(bak); } catch { }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
        static string ExtractPayloadJsonText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            Match gz = Regex.Match(raw, @"\[seed-db-gzip\]\s*([\s\S]*?)\s*\[/seed-db-gzip\]", RegexOptions.IgnoreCase);
            if (gz.Success)
            {
                string b64 = Regex.Replace(gz.Groups[1].Value, @"\s+", "");
                byte[] comp = Convert.FromBase64String(b64);
                using (MemoryStream msIn = new MemoryStream(comp))
                using (GZipStream gzs = new GZipStream(msIn, CompressionMode.Decompress))
                using (MemoryStream msOut = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int n;
                    while ((n = gzs.Read(buf, 0, buf.Length)) > 0)
                        msOut.Write(buf, 0, n);
                    return Encoding.UTF8.GetString(msOut.ToArray());
                }
            }
            Match jm = Regex.Match(raw, @"\[seed-db-json\]\s*([\s\S]*?)\s*\[/seed-db-json\]", RegexOptions.IgnoreCase);
            if (jm.Success) return jm.Groups[1].Value.Trim();
            return raw;
        }

        public static int ImportLocalJsonFile(string filePath, out string err)
        {
            err = null;
            try
            {
                string rawFile = ReadUtf8TextMaybeGzip(File.ReadAllBytes(filePath));
                string raw = ExtractPayloadJsonText(rawFile);
                JsonVal root = JsonVal.Parse(raw);
                if (root == null || root.Kind != JsonKind.Object)
                {
                    err = "JSON 根节点必须是对象";
                    return 0;
                }

                List<CommunitySeedEntry> imported = new List<CommunitySeedEntry>();
                JsonVal arr = root.Get("seeds");
                if (arr != null && arr.Kind == JsonKind.Array)
                {
                    for (int i = 0; i < arr.Arr.Count; i++)
                    {
                        CommunitySeedEntry ent = ParseSeedEntry(arr.Arr[i]);
                        if (ent != null && ent.Seed > 0) imported.Add(ent);
                    }
                }
                else
                {
                    CommunitySeedEntry single = ParseSeedEntry(root);
                    if (single != null && single.Seed > 0) imported.Add(single);
                }

                if (imported.Count == 0)
                {
                    err = "文件中未包含有效种子记录";
                    return 0;
                }

                Dictionary<string, List<CommunitySeedEntry>> byPrefix =
                    new Dictionary<string, List<CommunitySeedEntry>>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < imported.Count; i++)
                {
                    string key = imported[i].GetClusterFileKey();
                    if (string.IsNullOrEmpty(key)) continue;
                    List<CommunitySeedEntry> list;
                    if (!byPrefix.TryGetValue(key, out list))
                    {
                        list = new List<CommunitySeedEntry>();
                        byPrefix[key] = list;
                    }
                    list.Add(imported[i]);
                }

                if (byPrefix.Count == 0)
                {
                    err = "记录缺少有效的 clusterPrefix 或坐标前缀";
                    return 0;
                }

                Directory.CreateDirectory(CacheDir);
                Directory.CreateDirectory(DataCacheDir);
                int totalMerged = 0;
                foreach (KeyValuePair<string, List<CommunitySeedEntry>> kv in byPrefix)
                {
                    string uKey = kv.Key.ToUpperInvariant();
                    string cpath = Path.Combine(DataCacheDir, uKey + ".json");
                    string existingPath = ResolveCachedClusterFilePath(uKey) ?? cpath;
                    List<CommunitySeedEntry> existing = LoadClusterSeedsFromFile(existingPath);
                    Dictionary<string, int> keyIdx = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (int i = 0; i < existing.Count; i++)
                        keyIdx[DedupKey(existing[i])] = i;

                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        CommunitySeedEntry inc = kv.Value[i];
                        inc.ClusterPrefix = uKey;
                        if (IsBadSeed(uKey, inc.DlcFlags, inc.Seed)) continue;
                        string dk = DedupKey(inc);
                        int pos;
                        if (keyIdx.TryGetValue(dk, out pos))
                        {
                            MergeIntoEntry(existing[pos], inc);
                        }
                        else
                        {
                            keyIdx[dk] = existing.Count;
                            existing.Add(inc);
                        }
                        totalMerged++;
                    }
                    existing.Sort((a, b) => a.Seed.CompareTo(b.Seed));
                    string outJson = SerializeClusterDocCompact(uKey, existing);
                    WriteBytesAtomic(cpath, Encoding.UTF8.GetBytes(outJson));
                    // 本地覆盖写后分片内容已变化，必须让 sidecar 失效，避免下次同步按旧 sha 误判为最新
                    TryDeleteFile(ShardMetaPath(cpath));
                    string gzOld = Path.Combine(DataCacheDir, uKey + ".json.gz");
                    if (File.Exists(gzOld)) { try { File.Delete(gzOld); } catch { } }
                    TryDeleteFile(ShardMetaPath(gzOld));
                    lock (_dbLock) { _mergedCache.Remove(uKey); }
                }

                UpdateLocalManifestCounts();
                NotifyStateChanged();
                return totalMerged;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return 0;
            }
        }

        static void UpdateLocalManifestCounts()
        {
            try
            {
                CommunityManifest man = LoadLocalManifest();
                HashSet<string> prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(DataCacheDir))
                {
                    foreach (string f in Directory.GetFiles(DataCacheDir, "*.json"))
                    {
                        string p = Path.GetFileNameWithoutExtension(f).ToUpperInvariant();
                        if (IsValidClusterPrefix(p)) prefixes.Add(p);
                    }
                    foreach (string f in Directory.GetFiles(DataCacheDir, "*.json.gz"))
                    {
                        string nm = Path.GetFileName(f);
                        string p = nm.Substring(0, nm.Length - 8).ToUpperInvariant();
                        if (IsValidClusterPrefix(p)) prefixes.Add(p);
                    }
                }
                List<string> sorted = new List<string>(prefixes);
                sorted.Sort(StringComparer.Ordinal);
                int total = 0;
                List<CommunityManifestItem> items = new List<CommunityManifestItem>();
                for (int i = 0; i < sorted.Count; i++)
                {
                    string pref = sorted[i];
                    string fpath = ResolveCachedClusterFilePath(pref);
                    if (string.IsNullOrEmpty(fpath)) continue;
                    List<CommunitySeedEntry> list = LoadClusterSeedsFromFile(fpath);
                    byte[] raw = File.ReadAllBytes(fpath);
                    bool isGz = fpath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);
                    total += list.Count;
                    string sha = ComputeSha256Hex(raw);
                    // 顺手刷新 sidecar（保留原有 ETag/Last-Modified），下次同步可走 O(1) 快速判定
                    LocalShardMeta oldMeta;
                    string oldEtag = "";
                    string oldLastMod = "";
                    if (TryReadShardMeta(fpath, out oldMeta))
                    {
                        oldEtag = oldMeta.ETag ?? "";
                        oldLastMod = oldMeta.LastModified ?? "";
                    }
                    long fsize, fmtime;
                    if (!GetFileSizeMtime(fpath, out fsize, out fmtime)) fmtime = 0;
                    WriteShardMeta(fpath, sha, raw.LongLength, fmtime, oldEtag, oldLastMod);
                    items.Add(new CommunityManifestItem
                    {
                        ClusterPrefix = pref,
                        File = "data/" + pref + (isGz ? ".json.gz" : ".json"),
                        Count = list.Count,
                        Sha256 = sha,
                        GzipFile = isGz ? ("data/" + pref + ".json.gz") : "",
                        GzipSha256 = isGz ? sha : "",
                        GzipBytes = isGz ? raw.LongLength : 0
                    });
                }
                man.TotalSeeds = total;
                man.UpdatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                man.Clusters = items;
                string mJson = SerializeManifest(man);
                WriteBytesAtomic(Path.Combine(CacheDir, "manifest.json"), Encoding.UTF8.GetBytes(mJson));
            }
            catch { }
        }

        public static CommunitySeedEntry BuildEntryFromContext(
            ClusterDef cluster,
            int seed,
            string coord,
            string storyCode,
            string mixingCode,
            string dlcFlags,
            Dictionary<int, MapPreviewData> maps,
            WorldGenCatalog catalog,
            string author,
            string note)
        {
            string prefix = cluster != null ? cluster.CoordinatePrefix : "";
            string cPath = cluster != null ? cluster.FilePath : "";
            string cName = cluster != null ? cluster.DisplayName : "";
            if (string.IsNullOrEmpty(prefix) && !string.IsNullOrEmpty(coord))
            {
                Match m = Regex.Match(coord.Trim().ToUpperInvariant(), @"^([A-Z0-9-]{2,24})-(\d+)");
                if (m.Success) prefix = m.Groups[1].Value;
            }

            Dictionary<int, List<WorldTraitDef>> tmap = null;
            if (catalog != null && cluster != null && seed > 0)
                tmap = catalog.EvaluateClusterSeed(cluster, seed);

            List<string> traitParts = new List<string>();
            List<CommunityPlanetEntry> planets = new List<CommunityPlanetEntry>();

            if (cluster != null)
            {
                List<WorldPlacementDef> ordered = cluster.GetOrderedPlacements();
                for (int i = 0; i < ordered.Count; i++)
                {
                    WorldPlacementDef wp = ordered[i];
                    CommunityPlanetEntry pe = new CommunityPlanetEntry
                    {
                        WorldIndex = wp.PlacementIndex,
                        WorldId = wp.WorldId ?? "",
                        WorldName = wp.World != null ? wp.World.DisplayName : (wp.WorldId ?? "")
                    };
                    List<WorldTraitDef> wts;
                    if (tmap != null && tmap.TryGetValue(wp.PlacementIndex, out wts) && wts != null)
                    {
                        for (int k = 0; k < wts.Count; k++)
                        {
                            pe.Traits.Add(wts[k].DisplayName);
                            pe.TraitIds.Add(wts[k].Id);
                        }
                        if (wts.Count > 0)
                            traitParts.Add(string.Format("[{0}] {1}：{2}", wp.GroupLabel(), pe.WorldName, string.Join("、", pe.Traits.ToArray())));
                    }

                    MapPreviewData md;
                    if (maps != null && maps.TryGetValue(wp.PlacementIndex, out md) && md != null)
                    {
                        pe.PoisScanned = true;
                        if (!string.IsNullOrEmpty(md.WorldName)) pe.WorldName = md.WorldName;
                        for (int pi = 0; pi < md.Pois.Count; pi++)
                        {
                            MapPoiItem item = md.Pois[pi];
                            if (item.Category == "start") continue;
                            pe.Pois.Add(new CommunityPoiEntry
                            {
                                PrefabId = item.PrefabId ?? "",
                                DisplayName = item.DisplayName ?? "",
                                Category = item.Category ?? "geyser",
                                X = item.X,
                                Y = item.Y,
                                DistFromStart = item.DistFromStart,
                                AvgYieldGps = Math.Round(item.AvgYieldGps, 2),
                                Grade = ByteGradeToChar(item.Grade),
                                Percentile = Math.Round(item.Percentile, 1)
                            });
                        }
                    }

                    if (pe.Traits.Count > 0 || pe.PoisScanned || pe.Pois.Count > 0)
                        planets.Add(pe);
                }
            }

            CommunitySeedEntry res = new CommunitySeedEntry
            {
                SchemaVersion = 1,
                ClusterPrefix = prefix,
                ClusterPath = cPath,
                ClusterName = cName,
                Seed = seed,
                Coordinate = !string.IsNullOrEmpty(coord)
                    ? coord
                    : SeedSearcher.FormatCoordinate(prefix, seed, "0-" + NormCode(storyCode) + "-" + NormCode(mixingCode)),
                StoryCode = NormCode(storyCode),
                MixingCode = NormCode(mixingCode),
                DlcFlags = NormalizeDlcKey(dlcFlags),
                Author = string.IsNullOrEmpty(author) ? "Player" : author.Trim(),
                SubmittedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                TraitSummary = string.Join(" | ", traitParts.ToArray()),
                PoiSummary = "",
                Note = (note ?? "").Trim(),
                Planets = planets
            };
            RebuildPoiSummary(res);
            return res;
        }

        static char ByteGradeToChar(byte g)
        {
            if (g == 1) return 'S';
            if (g == 2) return 'A';
            if (g == 3) return 'B';
            if (g == 4) return 'C';
            return ' ';
        }

        static byte CharGradeToByte(char g)
        {
            if (g == 'S') return 1;
            if (g == 'A') return 2;
            if (g == 'B') return 3;
            if (g == 'C') return 4;
            return 0;
        }

        static int GradeRank(char g)
        {
            if (g == 'S') return 4;
            if (g == 'A') return 3;
            if (g == 'B') return 2;
            if (g == 'C') return 1;
            return 0;
        }

        public static string BuildSubmissionJson(CommunitySeedEntry entry)
        {
            List<CommunitySeedEntry> one = new List<CommunitySeedEntry>();
            if (entry != null) one.Add(entry);
            return BuildBatchSubmissionJson(one);
        }

        public static string BuildGitHubIssueUrl(
            string repo,
            CommunitySeedEntry entry,
            string submissionJson,
            out bool bodyTooLongForUrl)
        {
            string cleanRepo = IsValidRepoSlug(repo) ? repo.Trim() : "3571949306/ONI-Seed-DB";
            string title = string.Format(CultureInfo.InvariantCulture,
                "[seed-submit] {0} {1}", entry != null ? entry.Coordinate : "", entry != null ? entry.Note : "").Trim();
            if (title.Length > 100) title = title.Substring(0, 100);

            string fullBody = "[seed-db-json]\n" + (submissionJson ?? "") + "\n[/seed-db-json]\n";
            string fullUrl = string.Format("https://github.com/{0}/issues/new?labels=seed-submission&title={1}&body={2}",
                cleanRepo, Uri.EscapeDataString(title), Uri.EscapeDataString(fullBody));

            if (fullUrl.Length <= 6500)
            {
                bodyTooLongForUrl = false;
                return fullUrl;
            }

            bodyTooLongForUrl = true;
            string shortBody = "<!-- 完整 JSON 已自动复制到剪贴板，请直接全选粘贴替换下方占位块后点击 Submit new issue -->\n[seed-db-json]\n请在此处按 Ctrl+V 粘贴完整 JSON\n[/seed-db-json]\n";
            return string.Format("https://github.com/{0}/issues/new?labels=seed-submission&title={1}&body={2}",
                cleanRepo, Uri.EscapeDataString(title), Uri.EscapeDataString(shortBody));
        }

        public static bool SubmitViaGitHubApi(
            string repo,
            string token,
            CommunitySeedEntry entry,
            string submissionJson,
            out string issueUrl,
            out string err)
        {
            issueUrl = "";
            err = null;
            AppUpdater.EnsureTls12();
            if (!IsValidRepoSlug(repo)) { err = "仓库格式无效"; return false; }
            if (string.IsNullOrEmpty(token)) { err = "未配置 GitHub Personal Access Token"; return false; }
            string title = string.Format(CultureInfo.InvariantCulture,
                "[seed-submit] {0} {1}", entry != null ? entry.Coordinate : "", entry != null ? entry.Note : "").Trim();
            string body = "[seed-db-json]\n" + (submissionJson ?? "") + "\n[/seed-db-json]\n";
            return PostSubmissionIssue(repo, token, title, body, out issueUrl, out err);
        }

        public static bool MatchesPoiRule(CommunityPlanetEntry planet, PoiFilterRule rule)
        {
            if (rule == null) return true;
            if (planet == null) return false;
            bool isWildcard = !string.IsNullOrEmpty(rule.PrefabId) && rule.PrefabId.StartsWith("@", StringComparison.Ordinal);
            string wildCat = isWildcard ? rule.PrefabId.Substring(1) : null;
            int minGradeRank = 0;
            if (rule.MinGrade == 1) minGradeRank = 4;      // S
            else if (rule.MinGrade == 2) minGradeRank = 3; // A+
            else if (rule.MinGrade == 3) minGradeRank = 2; // B+

            int count = 0;
            for (int i = 0; i < planet.Pois.Count; i++)
            {
                CommunityPoiEntry p = planet.Pois[i];
                if (isWildcard)
                {
                    if (!string.Equals(p.Category, wildCat, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                else
                {
                    if (!string.Equals(p.PrefabId, rule.PrefabId, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                if (rule.MaxDist > 0 && p.DistFromStart > rule.MaxDist)
                    continue;
                if (rule.MinYieldGps > 0.001 && p.AvgYieldGps + 0.01 < rule.MinYieldGps)
                    continue;
                if (minGradeRank > 0 && GradeRank(p.Grade) < minGradeRank)
                    continue;
                count++;
            }
            return rule.CompareAtMost ? (count <= rule.MinCount) : (count >= rule.MinCount);
        }

        public static List<CommunityQueryResult> Query(
            WorldGenCatalog catalog,
            ClusterDef cluster,
            List<PlanetConstraint> constraints,
            bool hasTraitConstraint,
            Dictionary<int, List<PoiFilterRule>> groupedPoiRules,
            string keyword)
        {
            List<CommunityQueryResult> results = new List<CommunityQueryResult>();
            if (cluster == null) return results;

            List<CommunitySeedEntry> raw = LoadClusterSeeds(cluster.CoordinatePrefix);
            string kw = string.IsNullOrEmpty(keyword) ? "" : keyword.Trim();

            for (int i = 0; i < raw.Count; i++)
            {
                CommunitySeedEntry ent = raw[i];
                if (IsBadSeed(cluster.CoordinatePrefix, ent.DlcFlags, ent.Seed)) continue;
                Dictionary<int, List<WorldTraitDef>> evalTraits;
                if (!MatchesEntryTraitConstraints(catalog, cluster, ent.Seed, constraints, hasTraitConstraint, out evalTraits))
                    continue;

                if (groupedPoiRules != null && groupedPoiRules.Count > 0)
                {
                    bool poiOk = true;
                    foreach (KeyValuePair<int, List<PoiFilterRule>> kv in groupedPoiRules)
                    {
                        CommunityPlanetEntry targetPlanet = FindScannedPlanet(ent, kv.Key);
                        if (targetPlanet == null)
                        {
                            poiOk = false;
                            break;
                        }
                        for (int ri = 0; ri < kv.Value.Count; ri++)
                        {
                            if (!MatchesPoiRule(targetPlanet, kv.Value[ri]))
                            {
                                poiOk = false;
                                break;
                            }
                        }
                        if (!poiOk) break;
                    }
                    if (!poiOk) continue;
                }

                if (!string.IsNullOrEmpty(kw))
                {
                    bool kwHit =
                        ContainsIc(ent.Coordinate, kw) ||
                        ContainsIc(ent.Seed.ToString(CultureInfo.InvariantCulture), kw) ||
                        ContainsIc(ent.TraitSummary, kw) ||
                        ContainsIc(ent.PoiSummary, kw) ||
                        ContainsIc(ent.Note, kw) ||
                        ContainsIc(ent.Author, kw);
                    if (!kwHit) continue;
                }

                results.Add(new CommunityQueryResult { Entry = ent, EvalTraits = evalTraits });
            }
            return results;
        }

        static bool ContainsIc(string hay, string needle)
        {
            return !string.IsNullOrEmpty(hay) &&
                   hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ==================== Compact Serialization & Recursive-Descent Parser ====================

        static string JsonStr(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '"') sb.Append("\\\"");
                else if (ch == '\\') sb.Append("\\\\");
                else if (ch == '\r') sb.Append("\\r");
                else if (ch == '\n') sb.Append("\\n");
                else if (ch == '\t') sb.Append("\\t");
                else if (ch < ' ') sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(ch);
            }
            sb.Append('"');
            return sb.ToString();
        }

        static void AppendSeedJsonCompact(StringBuilder sb, CommunitySeedEntry e)
        {
            sb.Append("{\"schemaVersion\":1")
              .Append(",\"clusterPrefix\":").Append(JsonStr(e.ClusterPrefix))
              .Append(",\"clusterPath\":").Append(JsonStr(e.ClusterPath))
              .Append(",\"clusterName\":").Append(JsonStr(e.ClusterName))
              .Append(",\"seed\":").Append(e.Seed.ToString(CultureInfo.InvariantCulture))
              .Append(",\"coordinate\":").Append(JsonStr(e.Coordinate))
              .Append(",\"storyCode\":").Append(JsonStr(e.StoryCode))
              .Append(",\"mixingCode\":").Append(JsonStr(e.MixingCode))
              .Append(",\"dlcFlags\":").Append(JsonStr(e.DlcFlags))
              .Append(",\"author\":").Append(JsonStr(e.Author))
              .Append(",\"submittedAt\":").Append(JsonStr(e.SubmittedAt))
              .Append(",\"traitSummary\":").Append(JsonStr(e.TraitSummary))
              .Append(",\"poiSummary\":").Append(JsonStr(e.PoiSummary))
              .Append(",\"note\":").Append(JsonStr(e.Note))
              .Append(",\"planets\":[");
            if (e.Planets != null)
            {
                for (int pi = 0; pi < e.Planets.Count; pi++)
                {
                    if (pi > 0) sb.Append(',');
                    CommunityPlanetEntry p = e.Planets[pi];
                    sb.Append("{\"worldIndex\":").Append(p.WorldIndex.ToString(CultureInfo.InvariantCulture))
                      .Append(",\"worldId\":").Append(JsonStr(p.WorldId))
                      .Append(",\"worldName\":").Append(JsonStr(p.WorldName))
                      .Append(",\"poisScanned\":").Append(p.PoisScanned || (p.Pois != null && p.Pois.Count > 0) ? "true" : "false")
                      .Append(",\"traits\":[");
                    for (int ti = 0; ti < p.Traits.Count; ti++)
                    {
                        if (ti > 0) sb.Append(',');
                        sb.Append(JsonStr(p.Traits[ti]));
                    }
                    sb.Append("],\"traitIds\":[");
                    for (int ti = 0; ti < p.TraitIds.Count; ti++)
                    {
                        if (ti > 0) sb.Append(',');
                        sb.Append(JsonStr(p.TraitIds[ti]));
                    }
                    sb.Append("],\"pois\":[");
                    if (p.Pois != null)
                    {
                        for (int oi = 0; oi < p.Pois.Count; oi++)
                        {
                            if (oi > 0) sb.Append(',');
                            CommunityPoiEntry o = p.Pois[oi];
                            sb.Append("{\"prefabId\":").Append(JsonStr(o.PrefabId))
                              .Append(",\"displayName\":").Append(JsonStr(o.DisplayName))
                              .Append(",\"category\":").Append(JsonStr(o.Category))
                              .Append(",\"x\":").Append(o.X.ToString(CultureInfo.InvariantCulture))
                              .Append(",\"y\":").Append(o.Y.ToString(CultureInfo.InvariantCulture))
                              .Append(",\"dist\":").Append(o.DistFromStart.ToString(CultureInfo.InvariantCulture))
                              .Append(",\"avgYieldGps\":").Append(o.AvgYieldGps.ToString("0.##", CultureInfo.InvariantCulture))
                              .Append(",\"grade\":").Append(JsonStr(o.Grade == ' ' ? "" : o.Grade.ToString()))
                              .Append(",\"percentile\":").Append(o.Percentile.ToString("0.#", CultureInfo.InvariantCulture))
                              .Append('}');
                        }
                    }
                    sb.Append("]}");
                }
            }
            sb.Append("]}");
        }

        static string SerializeClusterDocCompact(string prefix, List<CommunitySeedEntry> seeds)
        {
            StringBuilder sb = new StringBuilder((seeds != null ? seeds.Count : 0) * 420 + 128);
            sb.Append("{\n");
            sb.Append("  \"schemaVersion\": 1,\n");
            sb.Append("  \"clusterPrefix\": ").Append(JsonStr(prefix)).Append(",\n");
            sb.Append("  \"updatedAt\": ").Append(JsonStr(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("  \"count\": ").Append(seeds.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"seeds\": [\n");
            for (int i = 0; i < seeds.Count; i++)
            {
                sb.Append("    ");
                AppendSeedJsonCompact(sb, seeds[i]);
                if (i < seeds.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        static string SerializeManifest(CommunityManifest m)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schemaVersion\": 1,\n");
            sb.Append("  \"updatedAt\": ").Append(JsonStr(m.UpdatedAt)).Append(",\n");
            sb.Append("  \"totalSeeds\": ").Append(m.TotalSeeds.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"clusters\": [\n");
            for (int i = 0; i < m.Clusters.Count; i++)
            {
                CommunityManifestItem c = m.Clusters[i];
                sb.Append("    { ")
                  .Append("\"clusterPrefix\": ").Append(JsonStr(c.ClusterPrefix)).Append(", ")
                  .Append("\"file\": ").Append(JsonStr(c.File)).Append(", ")
                  .Append("\"count\": ").Append(c.Count.ToString(CultureInfo.InvariantCulture)).Append(", ")
                  .Append("\"sha256\": ").Append(JsonStr(c.Sha256));
                if (!string.IsNullOrEmpty(c.GzipFile))
                {
                    sb.Append(", \"gzipFile\": ").Append(JsonStr(c.GzipFile))
                      .Append(", \"gzipSha256\": ").Append(JsonStr(c.GzipSha256))
                      .Append(", \"gzipBytes\": ").Append(c.GzipBytes.ToString(CultureInfo.InvariantCulture));
                }
                if (!string.IsNullOrEmpty(c.BadFile))
                {
                    sb.Append(", \"badFile\": ").Append(JsonStr(c.BadFile))
                      .Append(", \"badCount\": ").Append(c.BadCount.ToString(CultureInfo.InvariantCulture))
                      .Append(", \"badSha256\": ").Append(JsonStr(c.BadSha256));
                }
                sb.Append(" }");
                if (i < m.Clusters.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        enum JsonKind { Null, Bool, Number, String, Array, Object }

        sealed class JsonVal
        {
            public JsonKind Kind;
            public double Num;
            public string Str;
            public List<JsonVal> Arr;
            public Dictionary<string, JsonVal> Obj;

            public JsonVal Get(string key)
            {
                if (Kind != JsonKind.Object || Obj == null) return null;
                JsonVal v;
                return Obj.TryGetValue(key, out v) ? v : null;
            }

            public string GetStr(string key)
            {
                JsonVal v = Get(key);
                if (v == null || v.Kind == JsonKind.Null) return "";
                if (v.Kind == JsonKind.String) return v.Str ?? "";
                if (v.Kind == JsonKind.Number) return v.Num.ToString(CultureInfo.InvariantCulture);
                return "";
            }

            public int GetInt(string key, int defVal)
            {
                JsonVal v = Get(key);
                if (v == null) return defVal;
                if (v.Kind == JsonKind.Number) return (int)Math.Round(v.Num);
                if (v.Kind == JsonKind.String)
                {
                    int iv;
                    if (int.TryParse(v.Str, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) return iv;
                }
                return defVal;
            }

            public long GetLong(string key, long defVal)
            {
                JsonVal v = Get(key);
                if (v == null) return defVal;
                if (v.Kind == JsonKind.Number) return (long)Math.Round(v.Num);
                if (v.Kind == JsonKind.String)
                {
                    long lv;
                    if (long.TryParse(v.Str, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
                }
                return defVal;
            }

            public bool GetBool(string key, bool defVal)
            {
                JsonVal v = Get(key);
                if (v == null) return defVal;
                if (v.Kind == JsonKind.Bool || v.Kind == JsonKind.Number) return Math.Abs(v.Num) > 0.5;
                if (v.Kind == JsonKind.String) return string.Equals(v.Str, "true", StringComparison.OrdinalIgnoreCase) || v.Str == "1";
                return defVal;
            }

            public double GetDbl(string key, double defVal)
            {
                JsonVal v = Get(key);
                if (v == null) return defVal;
                if (v.Kind == JsonKind.Number) return v.Num;
                if (v.Kind == JsonKind.String)
                {
                    double dv;
                    if (double.TryParse(v.Str, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
                }
                return defVal;
            }

            public static JsonVal Parse(string raw)
            {
                if (string.IsNullOrEmpty(raw)) return null;
                int p = 0;
                return ReadValue(raw, ref p);
            }

            static void SkipWs(string s, ref int p)
            {
                while (p < s.Length)
                {
                    char c = s[p];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') p++;
                    else break;
                }
            }

            static JsonVal ReadValue(string s, ref int p)
            {
                SkipWs(s, ref p);
                if (p >= s.Length) return null;
                char c = s[p];
                if (c == '{') return ReadObject(s, ref p);
                if (c == '[') return ReadArray(s, ref p);
                if (c == '"') return new JsonVal { Kind = JsonKind.String, Str = ReadString(s, ref p) };
                if (c == 't' && p + 4 <= s.Length && string.CompareOrdinal(s, p, "true", 0, 4) == 0)
                {
                    p += 4;
                    return new JsonVal { Kind = JsonKind.Bool, Num = 1 };
                }
                if (c == 'f' && p + 5 <= s.Length && string.CompareOrdinal(s, p, "false", 0, 5) == 0)
                {
                    p += 5;
                    return new JsonVal { Kind = JsonKind.Bool, Num = 0 };
                }
                if (c == 'n' && p + 4 <= s.Length && string.CompareOrdinal(s, p, "null", 0, 4) == 0)
                {
                    p += 4;
                    return new JsonVal { Kind = JsonKind.Null };
                }
                int start = p;
                if (s[p] == '-') p++;
                while (p < s.Length)
                {
                    char nc = s[p];
                    if ((nc >= '0' && nc <= '9') || nc == '.' || nc == 'e' || nc == 'E' || nc == '+' || nc == '-') p++;
                    else break;
                }
                if (p > start)
                {
                    double dv;
                    if (double.TryParse(s.Substring(start, p - start), NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
                        return new JsonVal { Kind = JsonKind.Number, Num = dv };
                }
                throw new FormatException("Invalid JSON token at index " + p);
            }

            static string ReadString(string s, ref int p)
            {
                if (s[p] != '"') throw new FormatException("Expected string quote");
                p++;
                StringBuilder sb = new StringBuilder();
                while (p < s.Length)
                {
                    char c = s[p++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\')
                    {
                        if (p >= s.Length) break;
                        char esc = s[p++];
                        if (esc == '"' || esc == '\\' || esc == '/') sb.Append(esc);
                        else if (esc == 'b') sb.Append('\b');
                        else if (esc == 'f') sb.Append('\f');
                        else if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'u' && p + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            p += 4;
                        }
                    }
                    else sb.Append(c);
                }
                throw new FormatException("Unterminated JSON string");
            }

            static JsonVal ReadArray(string s, ref int p)
            {
                p++;
                List<JsonVal> list = new List<JsonVal>();
                SkipWs(s, ref p);
                if (p < s.Length && s[p] == ']') { p++; return new JsonVal { Kind = JsonKind.Array, Arr = list }; }
                while (p < s.Length)
                {
                    list.Add(ReadValue(s, ref p));
                    SkipWs(s, ref p);
                    if (p < s.Length && s[p] == ',') { p++; continue; }
                    if (p < s.Length && s[p] == ']') { p++; break; }
                    throw new FormatException("Malformed JSON array at " + p);
                }
                return new JsonVal { Kind = JsonKind.Array, Arr = list };
            }

            static JsonVal ReadObject(string s, ref int p)
            {
                p++;
                Dictionary<string, JsonVal> dict = new Dictionary<string, JsonVal>(StringComparer.Ordinal);
                SkipWs(s, ref p);
                if (p < s.Length && s[p] == '}') { p++; return new JsonVal { Kind = JsonKind.Object, Obj = dict }; }
                while (p < s.Length)
                {
                    SkipWs(s, ref p);
                    string key = ReadString(s, ref p);
                    SkipWs(s, ref p);
                    if (p >= s.Length || s[p] != ':') throw new FormatException("Expected ':' at " + p);
                    p++;
                    dict[key] = ReadValue(s, ref p);
                    SkipWs(s, ref p);
                    if (p < s.Length && s[p] == ',') { p++; continue; }
                    if (p < s.Length && s[p] == '}') { p++; break; }
                    throw new FormatException("Malformed JSON object at " + p);
                }
                return new JsonVal { Kind = JsonKind.Object, Obj = dict };
            }
        }

        // schemaVersion 门禁：缺失字段仅用于兼容旧数据（视为 v1）；显式给出时必须为受支持的整数版本 1。
        static bool TryGetSupportedSchemaVersion(JsonVal obj, out int version)
        {
            version = 1;
            if (obj == null) return false;
            JsonVal v = obj.Get("schemaVersion");
            if (v == null || v.Kind == JsonKind.Null) return true;
            if (v.Kind == JsonKind.Number)
            {
                double d = v.Num;
                if (double.IsNaN(d) || double.IsInfinity(d) || d != Math.Floor(d)) return false;
                if (d < int.MinValue || d > int.MaxValue) return false;
                version = (int)d;
                return version == SupportedSchemaVersion;
            }
            if (v.Kind == JsonKind.String)
            {
                int iv;
                if (!int.TryParse(v.Str ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) return false;
                version = iv;
                return version == SupportedSchemaVersion;
            }
            return false;
        }

        static CommunityManifest ParseManifestJson(string raw)
        {
            JsonVal root = JsonVal.Parse(raw);
            if (root == null || root.Kind != JsonKind.Object)
                throw new FormatException("manifest.json 根节点不是 JSON 对象");
            int schemaVersion;
            if (!TryGetSupportedSchemaVersion(root, out schemaVersion))
                throw new FormatException("manifest.json 的 schemaVersion 不受支持（当前仅支持 " + SupportedSchemaVersion + "）");
            JsonVal cls = root.Get("clusters");
            if (cls == null || cls.Kind != JsonKind.Array)
                throw new FormatException("manifest.json 缺少 clusters 数组");

            CommunityManifest m = new CommunityManifest();
            m.SchemaVersion = schemaVersion;
            m.UpdatedAt = root.GetStr("updatedAt");
            m.TotalSeeds = root.GetInt("totalSeeds", 0);
            for (int i = 0; i < cls.Arr.Count; i++)
            {
                JsonVal item = cls.Arr[i];
                if (item == null || item.Kind != JsonKind.Object) continue;
                m.Clusters.Add(new CommunityManifestItem
                {
                    ClusterPrefix = item.GetStr("clusterPrefix").ToUpperInvariant(),
                    File = item.GetStr("file"),
                    Count = item.GetInt("count", 0),
                    Sha256 = item.GetStr("sha256"),
                    GzipFile = item.GetStr("gzipFile"),
                    GzipSha256 = item.GetStr("gzipSha256"),
                    GzipBytes = item.GetLong("gzipBytes", 0),
                    BadFile = item.GetStr("badFile"),
                    BadCount = item.GetInt("badCount", 0),
                    BadSha256 = item.GetStr("badSha256")
                });
            }
            return m;
        }

        static CommunitySeedEntry ParseSeedEntry(JsonVal obj)
        {
            if (obj == null || obj.Kind != JsonKind.Object) return null;
            int schemaVersion;
            if (!TryGetSupportedSchemaVersion(obj, out schemaVersion)) return null;
            CommunitySeedEntry e = new CommunitySeedEntry
            {
                SchemaVersion = schemaVersion,
                ClusterPrefix = obj.GetStr("clusterPrefix").ToUpperInvariant(),
                ClusterPath = obj.GetStr("clusterPath"),
                ClusterName = obj.GetStr("clusterName"),
                Seed = obj.GetInt("seed", 0),
                Coordinate = obj.GetStr("coordinate"),
                StoryCode = obj.GetStr("storyCode"),
                MixingCode = obj.GetStr("mixingCode"),
                DlcFlags = obj.GetStr("dlcFlags"),
                Author = obj.GetStr("author"),
                SubmittedAt = obj.GetStr("submittedAt"),
                TraitSummary = obj.GetStr("traitSummary"),
                PoiSummary = obj.GetStr("poiSummary"),
                Note = obj.GetStr("note")
            };
            if (string.IsNullOrEmpty(e.StoryCode)) e.StoryCode = "0";
            if (string.IsNullOrEmpty(e.MixingCode)) e.MixingCode = "0";
            if (string.IsNullOrEmpty(e.ClusterPrefix)) e.ClusterPrefix = e.GetClusterFileKey();

            JsonVal planets = obj.Get("planets");
            if (planets != null && planets.Kind == JsonKind.Array)
            {
                for (int i = 0; i < planets.Arr.Count; i++)
                {
                    JsonVal pv = planets.Arr[i];
                    if (pv.Kind != JsonKind.Object) continue;
                    CommunityPlanetEntry pe = new CommunityPlanetEntry
                    {
                        WorldIndex = pv.GetInt("worldIndex", 0),
                        WorldId = pv.GetStr("worldId"),
                        WorldName = pv.GetStr("worldName")
                    };
                    JsonVal ts = pv.Get("traits");
                    if (ts != null && ts.Kind == JsonKind.Array)
                        for (int k = 0; k < ts.Arr.Count; k++)
                            if (ts.Arr[k].Kind == JsonKind.String) pe.Traits.Add(ts.Arr[k].Str);
                    JsonVal tids = pv.Get("traitIds");
                    if (tids != null && tids.Kind == JsonKind.Array)
                        for (int k = 0; k < tids.Arr.Count; k++)
                            if (tids.Arr[k].Kind == JsonKind.String) pe.TraitIds.Add(tids.Arr[k].Str);
                    JsonVal pois = pv.Get("pois");
                    if (pois != null && pois.Kind == JsonKind.Array)
                    {
                        for (int k = 0; k < pois.Arr.Count; k++)
                        {
                            JsonVal ov = pois.Arr[k];
                            if (ov.Kind != JsonKind.Object) continue;
                            string gs = ov.GetStr("grade");
                            pe.Pois.Add(new CommunityPoiEntry
                            {
                                PrefabId = ov.GetStr("prefabId"),
                                DisplayName = ov.GetStr("displayName"),
                                Category = ov.GetStr("category"),
                                X = ov.GetInt("x", 0),
                                Y = ov.GetInt("y", 0),
                                DistFromStart = ov.GetInt("dist", 0),
                                AvgYieldGps = ov.GetDbl("avgYieldGps", 0.0),
                                Grade = string.IsNullOrEmpty(gs) ? ' ' : gs[0],
                                Percentile = ov.GetDbl("percentile", 0.0)
                            });
                        }
                    }
                    pe.PoisScanned = pv.GetBool("poisScanned", pe.Pois.Count > 0);
                    e.Planets.Add(pe);
                }
            }
            return e;
        }
    }
}
