using System;
using System.Collections.Generic;
using System.Globalization;

namespace ONITrainer.Features
{
    // GEYSERLIST 单条记录（与 GeyserEditorForm 解析同一协议，只保留提示窗需要的字段）
    internal sealed class GeyserEntryLite
    {
        public int InstId;
        public int WorldId;
        public string WorldName = "";
        public int X;
        public int Y;
        public string PrefabId = "";
        public string RawTypeId = "";
        public string Category = "";
        public string DisplayName = "";
        public bool Studied;
        public float AvgGps;
        public float EmitGps;
        public float TempC;
        public float EruptSec;
        public float IdleSec;
        public float ActiveCycles;
        public float DormantCycles;
        public byte Grade;
        public float Percentile;
        public float MinAvgGps;
        public float MaxAvgGps;

        public string GradeText
        {
            get
            {
                if (Grade == 1) return "S级";
                if (Grade == 2) return "A级";
                if (Grade == 3) return "B级";
                return "C级";
            }
        }

        public string CategoryText
        {
            get { return PoiFilterCatalogEntry.CategoryLabel(Category); }
        }

        public override string ToString()
        {
            return DisplayName + " · " + WorldName + " (" + X.ToString(CultureInfo.InvariantCulture) + "," + Y.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    // GEYSERTRACK 实时状态（阶段按游戏时钟 + 配置周期推算）
    internal sealed class GeyserLiveState
    {
        public bool Ok;
        public int InstId;
        public int Phase;          // 1=喷发中 2=间隔中（活跃期） 3=休眠中 0=未知
        public float RemainSec;
        public int WorldId = -1;
        public int Cell = -1;
        public int CamCell = -1;
        public float DistCells = -1f;
        public int CenterPct = -1;
        public bool InRange;
        public string Error = "";
        public bool NotFound;      // ERR none：镜头附近没有喷泉（非故障）
        public bool NoCamera;      // ERR no-camera：本版本相机字段不可用

        public string PhaseText
        {
            get
            {
                switch (Phase)
                {
                    case 1: return "喷发中";
                    case 2: return "间隔中";
                    case 3: return "休眠中";
                    default: return "未知";
                }
            }
        }
    }

    // 喷泉周期提示数据服务：GEYSERLIST 缓存（30 s TTL / 换档失效）+ GEYSERTRACK 实时阶段
    internal sealed class GeyserTooltipService
    {
        public const float CacheTtlSeconds = 30f;
        public const float CameraNearRadiusCells = 6f;
        public const float CameraScreenRadiusFrac = 0.30f;

        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        readonly object _lock = new object();
        readonly List<GeyserEntryLite> _entries = new List<GeyserEntryLite>();

        bool _loaded;
        int _cacheEpoch = -1;
        DateTime _cacheAt = DateTime.MinValue;
        bool _degraded;
        string _lastError = "";

        public GeyserTooltipService(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
        }

        public bool Degraded
        {
            get { lock (_lock) { return _degraded; } }
        }

        public string LastError
        {
            get { lock (_lock) { return _lastError; } }
        }

        public DateTime CacheTime
        {
            get { lock (_lock) { return _cacheAt; } }
        }

        public int Count
        {
            get { lock (_lock) { return _entries.Count; } }
        }

        // 只读快照（调用方遍历时避免锁内回调）
        public IReadOnlyList<GeyserEntryLite> Entries
        {
            get
            {
                lock (_lock) { return new List<GeyserEntryLite>(_entries).AsReadOnly(); }
            }
        }

        public GeyserEntryLite FindEntry(int instId)
        {
            lock (_lock)
            {
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].InstId == instId) return _entries[i];
            }
            return null;
        }

        // 缓存有效期：30 s TTL，或存档代次（FeatureRuntime.Epoch）变化
        public bool EnsureLoaded(bool force)
        {
            lock (_lock)
            {
                bool epochChanged = _cacheEpoch != FeatureRuntime.Epoch;
                bool fresh = _loaded && !force && !epochChanged &&
                             (DateTime.UtcNow - _cacheAt).TotalSeconds < CacheTtlSeconds;
                if (fresh) return true;
            }
            return Fetch();
        }

        bool Fetch()
        {
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            if (bridge == null)
            {
                lock (_lock)
                {
                    _degraded = true;
                    _lastError = "未连接";
                }
                return false;
            }
            string err;
            string resp = null;
            try { resp = bridge.RunHelperCmd("GEYSERLIST", out err, 8000); }
            catch (Exception e) { err = e.Message; }
            if (resp == null)
            {
                lock (_lock)
                {
                    _degraded = true;
                    _lastError = err ?? "无响应";
                }
                // FO-06：本次拉取失败必须返回 false（即使旧缓存仍可显示）；手动刷新据此报“刷新失败”并保留旧列表，
                // 不能把旧的 _loaded=true 当成本次成功。旧条目仍留在 _entries 供界面继续展示。
                return false;
            }
            List<GeyserEntryLite> parsed = ParseGeyserList(resp);
            lock (_lock)
            {
                _entries.Clear();
                _entries.AddRange(parsed);
                _loaded = true;
                _degraded = false;
                _lastError = "";
                _cacheAt = DateTime.UtcNow;
                _cacheEpoch = FeatureRuntime.Epoch;
            }
            if (_log != null) _log("[工坊] 喷泉提示：已缓存 " + parsed.Count.ToString(CultureInfo.InvariantCulture) + " 处间歇泉/火山");
            return true;
        }

        public void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
                _loaded = false;
                _degraded = false;
                _lastError = "";
                _cacheAt = DateTime.MinValue;
                _cacheEpoch = -1;
            }
        }

        // 实时阶段：instId=0 取镜头中心最近喷泉
        public GeyserLiveState Track(int instId)
        {
            GeyserLiveState st = new GeyserLiveState();
            Bridge bridge = _getBridge != null ? _getBridge() : null;
            if (bridge == null) { st.Error = "未连接"; return st; }
            string err;
            string resp = null;
            try { resp = bridge.GeyserTrackScreen(instId, CameraScreenRadiusFrac, out err); }
            catch (Exception e) { err = e.Message; resp = null; }
            if (resp == null)
            {
                string e = err ?? "无响应";
                st.Error = e;
                if (e.IndexOf("no-camera", StringComparison.OrdinalIgnoreCase) >= 0) st.NoCamera = true;
                else if (e.IndexOf("none", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         e.IndexOf("no-geyser", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    st.NotFound = true;
                    st.Error = "";
                }
                return st;
            }
            ParseLive(resp, st);
            if (!st.Ok) st.Error = "解析失败：" + resp;
            return st;
        }

        static void ParseLive(string resp, GeyserLiveState st)
        {
            string[] parts = resp.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = parts[i].Substring(0, colon).Trim();
                string v = parts[i].Substring(colon + 1).Trim();
                if (k.Equals("inst", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) { st.InstId = n; st.Ok = true; }
                }
                else if (k.Equals("phase", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) st.Phase = n;
                }
                else if (k.Equals("remain", StringComparison.OrdinalIgnoreCase))
                {
                    float f;
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) st.RemainSec = f;
                }
                else if (k.Equals("world", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) st.WorldId = n;
                }
                else if (k.Equals("cell", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) st.Cell = n;
                }
                else if (k.Equals("camcell", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) st.CamCell = n;
                }
                else if (k.Equals("dist", StringComparison.OrdinalIgnoreCase))
                {
                    float f;
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) st.DistCells = f;
                }
                else if (k.Equals("pct", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) st.CenterPct = n;
                }
                else if (k.Equals("inrange", StringComparison.OrdinalIgnoreCase))
                {
                    st.InRange = v == "1";
                }
            }
        }

        static int IntField(string[] c, int idx)
        {
            if (idx < 0 || idx >= c.Length) return 0;
            int n;
            int.TryParse(c[idx], NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            return n;
        }

        static float FloatField(string[] c, int idx)
        {
            if (idx < 0 || idx >= c.Length) return 0f;
            float f;
            float.TryParse(c[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out f);
            return f;
        }

        // 与 GeyserEditorForm.ParseGeyserList 完全一致的协议解析（GEYSERLIST 36 列）
        static List<GeyserEntryLite> ParseGeyserList(string resp)
        {
            List<GeyserEntryLite> list = new List<GeyserEntryLite>();
            if (string.IsNullOrEmpty(resp)) return list;
            string[] lines = resp.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;
                string[] c = lines[i].Split('\t');
                if (c.Length < 26) continue;
                GeyserEntryLite g = new GeyserEntryLite();
                g.InstId = IntField(c, 0);
                g.WorldId = IntField(c, 1);
                g.WorldName = c[2];
                g.X = IntField(c, 3);
                g.Y = IntField(c, 4);
                g.PrefabId = c[5];
                g.RawTypeId = c[6];
                g.Category = c[7];
                g.DisplayName = c[8];
                g.Studied = c[9] == "1";
                g.AvgGps = FloatField(c, 10);
                g.EmitGps = FloatField(c, 11);
                g.TempC = FloatField(c, 12);
                g.EruptSec = FloatField(c, 13);
                g.IdleSec = FloatField(c, 14);
                g.ActiveCycles = FloatField(c, 15);
                g.DormantCycles = FloatField(c, 16);
                byte grade;
                byte.TryParse(c[17], NumberStyles.Integer, CultureInfo.InvariantCulture, out grade);
                g.Grade = grade;
                g.Percentile = FloatField(c, 18);
                g.MinAvgGps = FloatField(c, 24);
                g.MaxAvgGps = FloatField(c, 25);
                list.Add(g);
            }
            return list;
        }
    }
}
