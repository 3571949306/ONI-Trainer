using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using ONITrainer;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class ModCommunitySeedItem
        {
            public string ClusterPrefix = "";
            public string ClusterPath = "";
            public string ClusterName = "";
            public int Seed;
            public string Coordinate = "";
            public string DlcFlags = "";
            public string TraitSummary = "";
            public string PoiSummary = "";
            public string Author = "";
        }

        // ---- Community DB state ----
        readonly List<ModCommunitySeedItem> _commAll = new List<ModCommunitySeedItem>();
        string _commLoadedPrefix = "";
        string _commSearch = "";
        int _commPage;
        string _commStatus = "";
        volatile bool _commSyncing;
        volatile string _commSyncResultMsg = "";
        volatile bool _commReloadNeeded;
        Vector2 _commScroll;

        // ---- Full Resource Ledger state ----
        int _ledgerO2ProfileIdx = 1; // 0=50g/s, 1=100g/s, 2=150g/s

        // ---- Seed Report PNG Export ----
        bool _pendingSeedReportExport;

        static string GetSharedSeedDbDir()
        {
            try
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(app, "ONITrainer"), "seed-db");
            }
            catch { return ""; }
        }

        void EnsureCommunityShardLoaded(bool force)
        {
            string prefix = _seedCurCluster != null ? (_seedCurCluster.CoordinatePrefix ?? "").Trim().ToUpperInvariant() : "";
            if (prefix.Length == 0) return;
            if (!force && string.Equals(_commLoadedPrefix, prefix, StringComparison.OrdinalIgnoreCase) && !_commReloadNeeded)
                return;
            _commReloadNeeded = false;
            _commLoadedPrefix = prefix;
            _commPage = 0;
            _commAll.Clear();

            string root = GetSharedSeedDbDir();
            if (string.IsNullOrEmpty(root)) { _commStatus = ModL10n.T("无法定位缓存目录", "Cache dir unavailable"); return; }

            string gzPath = Path.Combine(Path.Combine(root, "data"), prefix + ".json.gz");
            string jsPath = Path.Combine(Path.Combine(root, "data"), prefix + ".json");
            string locPath = Path.Combine(Path.Combine(root, "local"), prefix + ".json");

            try
            {
                if (File.Exists(gzPath))
                {
                    using (FileStream fs = File.OpenRead(gzPath))
                    using (GZipStream gz = new GZipStream(fs, CompressionMode.Decompress))
                    using (StreamReader sr = new StreamReader(gz, Encoding.UTF8))
                        ParseCommunityShardStream(sr, _commAll, 1500);
                }
                else if (File.Exists(jsPath))
                {
                    using (StreamReader sr = new StreamReader(jsPath, Encoding.UTF8))
                        ParseCommunityShardStream(sr, _commAll, 1500);
                }
                if (File.Exists(locPath))
                {
                    using (StreamReader sr = new StreamReader(locPath, Encoding.UTF8))
                        ParseCommunityShardStream(sr, _commAll, 500);
                }
            }
            catch (Exception ex)
            {
                _commStatus = ModL10n.T("读取索引失败：", "Read shard failed: ") + ex.Message;
                return;
            }
            _commStatus = _commAll.Count > 0
                ? ModL10n.F("当前星群已载入 {0} 条索引（与 EXE 共享缓存）", "Loaded {0} seeds (shared with EXE)", _commAll.Count)
                : ModL10n.T("当前星群暂无本地索引，请点击「同步当前星群」拉取。", "No local index for this cluster. Click Sync Shard.");
        }

        static void ParseCommunityShardStream(StreamReader sr, List<ModCommunitySeedItem> dst, int maxItems)
        {
            string line;
            int added = 0;
            // Supports both minified per-object lines and full JSON array containing {"schemaVersion":...}
            StringBuilder buf = new StringBuilder(65536);
            int n;
            char[] chunk = new char[16384];
            while ((n = sr.Read(chunk, 0, chunk.Length)) > 0)
            {
                buf.Append(chunk, 0, n);
                if (buf.Length > 8 * 1024 * 1024) break;
            }
            string raw = buf.ToString();
            int seedsKey = raw.IndexOf("\"seeds\"", StringComparison.OrdinalIgnoreCase);
            int pos = seedsKey >= 0 ? raw.IndexOf('[', seedsKey) : 0;
            if (pos < 0) pos = 0;

            while (added < maxItems)
            {
                int objStart = raw.IndexOf("{\"schemaVersion\"", pos, StringComparison.Ordinal);
                if (objStart < 0) objStart = raw.IndexOf("{\"clusterPrefix\"", pos, StringComparison.Ordinal);
                if (objStart < 0) break;
                int objEnd = raw.IndexOf(",\"planets\"", objStart, StringComparison.Ordinal);
                if (objEnd < 0) objEnd = raw.IndexOf('}', objStart);
                if (objEnd < 0) break;
                int scanLen = Math.Min(objEnd - objStart + 1, 2048);
                string head = raw.Substring(objStart, scanLen);
                ModCommunitySeedItem item = new ModCommunitySeedItem
                {
                    ClusterPrefix = ExtractJsonStr(head, "clusterPrefix"),
                    ClusterPath = ExtractJsonStr(head, "clusterPath"),
                    ClusterName = ExtractJsonStr(head, "clusterName"),
                    Coordinate = ExtractJsonStr(head, "coordinate"),
                    DlcFlags = ExtractJsonStr(head, "dlcFlags"),
                    TraitSummary = ExtractJsonStr(head, "traitSummary"),
                    PoiSummary = ExtractJsonStr(head, "poiSummary"),
                    Author = ExtractJsonStr(head, "author"),
                    Seed = ExtractJsonInt(head, "seed")
                };
                if (!string.IsNullOrEmpty(item.Coordinate) && item.Seed > 0)
                {
                    dst.Add(item);
                    added++;
                }
                int nextPos = raw.IndexOf("{\"schemaVersion\"", objStart + 16, StringComparison.Ordinal);
                if (nextPos < 0) break;
                pos = nextPos;
            }
            line = null;
            if (line != null) dst.Clear();
        }

        static string ExtractJsonStr(string src, string key)
        {
            string needle = "\"" + key + "\":\"";
            int idx = src.IndexOf(needle, StringComparison.Ordinal);
            if (idx < 0) return "";
            int s = idx + needle.Length;
            StringBuilder sb = new StringBuilder();
            for (int i = s; i < src.Length; i++)
            {
                char ch = src[i];
                if (ch == '\\' && i + 1 < src.Length)
                {
                    char nx = src[i + 1];
                    if (nx == '"' || nx == '\\' || nx == '/') { sb.Append(nx); i++; continue; }
                    if (nx == 'n') { sb.Append(' '); i++; continue; }
                }
                if (ch == '"') break;
                sb.Append(ch);
            }
            return sb.ToString();
        }

        static int ExtractJsonInt(string src, string key)
        {
            string needle = "\"" + key + "\":";
            int idx = src.IndexOf(needle, StringComparison.Ordinal);
            if (idx < 0) return 0;
            int s = idx + needle.Length;
            int e = s;
            while (e < src.Length && (src[e] == '-' || (src[e] >= '0' && src[e] <= '9'))) e++;
            int val;
            return int.TryParse(src.Substring(s, e - s), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : 0;
        }

        void StartCommunitySyncForCluster()
        {
            if (_commSyncing || _seedCurCluster == null) return;
            string prefix = (_seedCurCluster.CoordinatePrefix ?? "").Trim().ToUpperInvariant();
            if (prefix.Length == 0) return;
            _commSyncing = true;
            _commStatus = ModL10n.F("正在联网同步 {0} 索引分片…", "Syncing {0} shard…", prefix);

            Thread t = new Thread(delegate()
            {
                try
                {
                    string root = GetSharedSeedDbDir();
                    string dataDir = Path.Combine(root, "data");
                    Directory.CreateDirectory(dataDir);
                    string[] bases = new string[]
                    {
                        "https://cdn.jsdelivr.net/gh/3571949306/ONI-Seed-DB@main/",
                        "https://raw.githubusercontent.com/3571949306/ONI-Seed-DB/main/"
                    };
                    bool got = false;
                    string lastErr = "";
                    for (int b = 0; b < bases.Length && !got; b++)
                    {
                        try
                        {
                            using (WebClient wc = new WebClient())
                            {
                                wc.Headers[HttpRequestHeader.UserAgent] = "ONI-Trainer-Mod";
                                byte[] data = wc.DownloadData(bases[b] + "data/" + prefix + ".json.gz");
                                if (data != null && data.Length > 64)
                                {
                                    string dst = Path.Combine(dataDir, prefix + ".json.gz");
                                    string tmp = dst + ".tmp";
                                    File.WriteAllBytes(tmp, data);
                                    if (File.Exists(dst)) File.Delete(dst);
                                    File.Move(tmp, dst);
                                    got = true;
                                }
                            }
                        }
                        catch (Exception ex) { lastErr = ex.Message; }
                    }
                    _commSyncResultMsg = got
                        ? ModL10n.F("同步完成：{0}.json.gz 已更新", "Synced: {0}.json.gz", prefix)
                        : ModL10n.T("同步失败：", "Sync failed: ") + lastErr;
                    _commReloadNeeded = got;
                }
                catch (Exception ex)
                {
                    _commSyncResultMsg = ModL10n.T("同步异常：", "Sync error: ") + ex.Message;
                }
                finally { _commSyncing = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        void DrawSeedCommunityTab()
        {
            if (!_commSyncing && !string.IsNullOrEmpty(_commSyncResultMsg))
            {
                _commStatus = _commSyncResultMsg;
                _commSyncResultMsg = "";
                if (_commReloadNeeded) EnsureCommunityShardLoaded(true);
            }
            EnsureCommunityShardLoaded(false);

            ModUiTheme.BeginCard(ModL10n.T("GitHub 社区种子库（与独立 EXE 共享缓存）", "GitHub Community Seed DB (Shared Cache with EXE)"));
            GUILayout.BeginHorizontal();
            GUI.enabled = !_commSyncing && _seedCurCluster != null;
            if (GUILayout.Button(_commSyncing ? ModL10n.T("同步中…", "Syncing…") : ModL10n.T("同步当前星群", "Sync Shard"), ModUiTheme.AccButtonStyle, GUILayout.Width(116f)))
                StartCommunitySyncForCluster();
            GUI.enabled = true;
            if (GUILayout.Button(ModL10n.T("刷新缓存", "Reload"), ModUiTheme.ChipOffStyle, GUILayout.Width(76f)))
                EnsureCommunityShardLoaded(true);
            _commSearch = ModUiTheme.LabeledInput(ModL10n.T("搜索", "Search"), _commSearch, 38f, 200f);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            ModUiTheme.DrawBadge(ModL10n.T(
                "提示：社区库为无混搭（-0-0-0）种子；应用时保留你已勾选的寒霜/仿生/史前/水生行星包。",
                "Note: Community seeds use -0-0-0 suffix; applying preserves your checked DLCs."), 2, GUILayout.ExpandWidth(true));
            if (!string.IsNullOrEmpty(_commStatus))
                GUILayout.Label(_commStatus, ModUiTheme.SubLabelStyle);
            ModUiTheme.EndCard();

            string kw = (_commSearch ?? "").Trim();
            List<ModCommunitySeedItem> filtered = new List<ModCommunitySeedItem>();
            for (int i = 0; i < _commAll.Count; i++)
            {
                ModCommunitySeedItem it = _commAll[i];
                if (kw.Length > 0
                    && it.Coordinate.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && it.TraitSummary.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0
                    && it.PoiSummary.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(it);
            }

            const int PageSize = 40;
            int totalPages = Math.Max(1, (filtered.Count + PageSize - 1) / PageSize);
            if (_commPage >= totalPages) _commPage = totalPages - 1;
            if (_commPage < 0) _commPage = 0;

            GUILayout.BeginHorizontal();
            ModUiTheme.DrawBadge(ModL10n.F("匹配 {0} 条 · 第 {1}/{2} 页", "{0} matched · Page {1}/{2}", filtered.Count, _commPage + 1, totalPages), 0, GUILayout.Width(220f));
            if (GUILayout.Button("◀", ModUiTheme.ChipOffStyle, GUILayout.Width(30f)) && _commPage > 0) _commPage--;
            if (GUILayout.Button("▶", ModUiTheme.ChipOffStyle, GUILayout.Width(30f)) && _commPage + 1 < totalPages) _commPage++;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            int start = _commPage * PageSize;
            int end = Math.Min(filtered.Count, start + PageSize);
            _commScroll = GUILayout.BeginScrollView(_commScroll, GUILayout.ExpandHeight(true));
            for (int i = start; i < end; i++)
            {
                ModCommunitySeedItem it = filtered[i];
                GUILayout.BeginHorizontal(ModUiTheme.CardStyle);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label(it.Coordinate + "  ·  " + it.TraitSummary, ModUiTheme.BoldLabelStyle);
                if (!string.IsNullOrEmpty(it.PoiSummary))
                    GUILayout.Label(it.PoiSummary, ModUiTheme.SubLabelStyle);
                GUILayout.EndVertical();
                if (GUILayout.Button(ModL10n.T("填入筛选器", "Use"), ModUiTheme.ButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
                    ApplyCommunitySeedToFinder(it, false);
                GUI.enabled = !_inSave;
                if (GUILayout.Button(ModL10n.T("预览", "Preview"), ModUiTheme.AccButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f)))
                    ApplyCommunitySeedToFinder(it, true);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }

        void ApplyCommunitySeedToFinder(ModCommunitySeedItem item, bool openPreview)
        {
            if (item == null) return;
            _seedCoordInput = item.Coordinate;
            _seedActiveSeed = item.Seed;
            _seedPreviewText = item.TraitSummary + (string.IsNullOrEmpty(item.PoiSummary) ? "" : ("\n" + item.PoiSummary));
            SetSeedStatus(ModL10n.T("已应用社区种子：", "Applied community seed: ") + item.Coordinate, 1);
            if (openPreview && !_inSave)
            {
                _seedSubTab = 1;
                GenerateSeedPreviewForWorld(_seedCurCluster != null ? _seedCurCluster.StartWorldIndex : 0, false);
            }
            else
            {
                _seedSubTab = 0;
            }
        }

        // ==================== FULL RESOURCE LEDGER (EXE ResourceLedger.cs PARITY) ====================

        void ComputeFullClusterLedger(
            out double grossWater,
            out double oilWellWater,
            out double netWater,
            out double byproductWater,
            out double powerWatts,
            out double metalGps,
            out int metalCount,
            out int oilWellCount,
            out int waterCount,
            out int gasCount,
            out int scannedWorlds)
        {
            grossWater = 0; oilWellWater = 0; netWater = 0; byproductWater = 0;
            powerWatts = 0; metalGps = 0;
            metalCount = 0; oilWellCount = 0; waterCount = 0; gasCount = 0; scannedWorlds = 0;

            if (_seedPreviewCacheSeed != _seedActiveSeed) return;
            foreach (KeyValuePair<int, ModMapPreviewData> kv in _seedPreviewCache)
            {
                ModMapPreviewData md = kv.Value;
                if (md == null) continue;
                scannedWorlds++;
                for (int i = 0; i < md.Pois.Count; i++)
                {
                    ModPreviewPoi poi = md.Pois[i];
                    string pid = (poi.PrefabId ?? "").ToLowerInvariant();
                    string cat = (poi.Category ?? "").ToLowerInvariant();
                    string nm = (poi.DisplayName ?? "").ToLowerInvariant();

                    if (pid == "oilwell" || nm.Contains("储油石"))
                    {
                        oilWellCount++;
                        oilWellWater += 1.0;
                        powerWatts += 2467.0;
                        byproductWater += 0.0675;
                        continue;
                    }
                    if (!poi.HasGeyserStats) continue;
                    double kg = poi.AvgYieldGps * 0.001;
                    if (cat == "metal_volcano" || pid.Contains("molten_"))
                    {
                        metalCount++;
                        metalGps += poi.AvgYieldGps;
                    }
                    else if (pid.Contains("methane") || nm.Contains("天然气"))
                    {
                        gasCount++;
                        powerWatts += kg * (800.0 / 0.09);
                        byproductWater += kg * (0.0675 / 0.09);
                    }
                    else if (pid.Contains("hydrogen") || nm.Contains("氢气"))
                    {
                        gasCount++;
                        powerWatts += kg * (800.0 / 0.10);
                    }
                    else if (pid.Contains("murky_brine") || nm.Contains("浓盐"))
                    {
                        waterCount++;
                        grossWater += kg * 0.30;
                    }
                    else if (pid.Contains("salt_water") || pid.Contains("smallreefgeyser") || nm.Contains("盐水") || nm.Contains("潮汐泉"))
                    {
                        waterCount++;
                        grossWater += kg * 0.70;
                    }
                    else if (cat == "water_geyser" && !pid.Contains("sulfur") && !pid.Contains("oil_drip"))
                    {
                        waterCount++;
                        grossWater += kg * 1.0;
                    }
                }
            }
            netWater = Math.Max(0.0, grossWater - oilWellWater);
        }

        void DrawFullLedgerSection()
        {
            string[] o2Labels = new string[]
            {
                ModL10n.T("低耗 50g/s", "Low 50g/s"),
                ModL10n.T("标准 100g/s", "Std 100g/s"),
                ModL10n.T("深呼吸 150g/s", "Deep 150g/s")
            };
            _ledgerO2ProfileIdx = ModUiTheme.DrawPillTabs(_ledgerO2ProfileIdx, o2Labels, 22f);
            float o2Gps = _ledgerO2ProfileIdx == 0 ? 50f : (_ledgerO2ProfileIdx == 2 ? 150f : 100f);

            double grossW, oilW, netW, bypW, pwrW, metalG;
            int metalN, oilN, waterN, gasN, scanned;
            ComputeFullClusterLedger(out grossW, out oilW, out netW, out bypW, out pwrW, out metalG, out metalN, out oilN, out waterN, out gasN, out scanned);

            double waterPerDupe = (o2Gps / 1000.0) / 0.888;
            int consDupes = Math.Max(0, (int)Math.Floor(netW * 0.85 / waterPerDupe));
            int extDupes = Math.Max(0, (int)Math.Floor((netW + bypW) / waterPerDupe));

            GUILayout.Label(ModL10n.F("全星群资源总账（已扫 {0}/{1} 星）", "Cluster Ledger ({0}/{1} scanned)",
                scanned, _seedOrderedPlacements.Count), ModUiTheme.BoldLabelStyle);
            GUILayout.Label(ModL10n.F("净水：{0:0.##} kg/s（毛 {1:0.##} − 油井注水 {2:0.##}）", "Net Water: {0:0.##} kg/s (gross {1:0.##} − oil {2:0.##})",
                netW, grossW, oilW), ModUiTheme.LabelStyle);
            GUILayout.Label(ModL10n.F("理论承载：{0} 人（保守 15% 冗余）/ {1} 人（极限）", "Capacity: {0} Dupes (15% res.) / {1} (max)",
                consDupes, extDupes), ModUiTheme.LabelStyle);
            GUILayout.Label(ModL10n.F("发电潜能：{0:0.#} kW · 副产水 {1:0.##} kg/s", "Power: {0:0.#} kW · Byprod {1:0.##} kg/s",
                pwrW * 0.001, bypW), ModUiTheme.LabelStyle);
            GUILayout.Label(ModL10n.F("可再生金属：{0:0.#} g/s（{1} 处）· 水泉 {2} · 气泉 {3} · 油井 {4}", "Metal: {0:0.#} g/s ({1}) · W:{2} G:{3} Oil:{4}",
                metalG, metalN, waterN, gasN, oilN), ModUiTheme.SubLabelStyle);
        }

        // ==================== SEED REPORT PNG EXPORT (OFFSCREEN RT) ====================

        void ExecutePendingSeedReportExport()
        {
            if (!_pendingSeedReportExport) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            _pendingSeedReportExport = false;

            const int W = 1200;
            const int H = 1080;
            RenderTexture rt = null;
            RenderTexture prevActive = RenderTexture.active;
            Matrix4x4 prevMatrix = GUI.matrix;
            try
            {
                rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32);
                RenderTexture.active = rt;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, W, H, 0);
                GL.Clear(true, true, ModUiTheme.Hex(0x0E1015));
                GUI.matrix = Matrix4x4.identity;

                // Header
                ModUiTheme.DrawSolidRect(new Rect(0, 0, W, 112), ModUiTheme.Hex(0x1B1F28));
                ModUiTheme.DrawSolidRect(new Rect(0, 0, 8, 112), ModUiTheme.Acc);
                string clName = _seedCurCluster != null ? _seedCurCluster.DisplayName : "Cluster";
                GUIStyle hTitle = new GUIStyle(ModUiTheme.BrandTitleStyle) { fontSize = 24 };
                GUI.Label(new Rect(28, 16, W - 56, 36), ModL10n.T("《缺氧》种子战报", "ONI Seed Report"), hTitle);
                GUI.Label(new Rect(28, 56, W - 56, 26), clName + "  ·  " + (_seedCoordInput ?? ""), ModUiTheme.BoldLabelStyle);
                GUI.Label(new Rect(28, 82, W - 56, 22), ModL10n.F("种子 {0}  |  生成时间 {1}", "Seed {0}  |  {1}",
                    _seedActiveSeed, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), ModUiTheme.SubLabelStyle);

                // Ledger card
                double grossW, oilW, netW, bypW, pwrW, metalG;
                int metalN, oilN, waterN, gasN, scanned;
                ComputeFullClusterLedger(out grossW, out oilW, out netW, out bypW, out pwrW, out metalG, out metalN, out oilN, out waterN, out gasN, out scanned);
                float o2Gps = _ledgerO2ProfileIdx == 0 ? 50f : (_ledgerO2ProfileIdx == 2 ? 150f : 100f);
                double wpd = (o2Gps / 1000.0) / 0.888;
                int consD = Math.Max(0, (int)Math.Floor(netW * 0.85 / wpd));
                int extD = Math.Max(0, (int)Math.Floor((netW + bypW) / wpd));

                ModUiTheme.DrawSolidRect(new Rect(28, 128, W - 56, 86), ModUiTheme.Hex(0x1B1F28));
                GUI.Label(new Rect(44, 138, W - 88, 24), ModL10n.F("全星群资源总账（已扫 {0}/{1} 颗行星 · 耗氧口径 {2:0} g/s）", "Cluster Ledger ({0}/{1} scanned · {2:0} g/s O2)",
                    scanned, _seedOrderedPlacements.Count, o2Gps), ModUiTheme.BoldLabelStyle);
                GUI.Label(new Rect(44, 166, W - 88, 22), ModL10n.F("净水 {0:0.##} kg/s（毛 {1:0.##} − 油井 {2:0.##}）  |  发电 {3:0.#} kW  |  金属 {4:0.#} g/s ({5} 处)  |  理论人口 {6} / {7} 人",
                    "Net Water {0:0.##} kg/s (gross {1:0.##} - oil {2:0.##}) | Power {3:0.#} kW | Metal {4:0.#} g/s ({5}) | Dupes {6}/{7}",
                    netW, grossW, oilW, pwrW * 0.001, metalG, metalN, consD, extD), ModUiTheme.LabelStyle);

                // Map image (left) + Top POIs (right)
                Rect mapBox = new Rect(28, 232, 700, 816);
                ModUiTheme.DrawSolidRect(mapBox, ModUiTheme.Hex(0x111318));
                if (_seedPreviewTex != null && _seedPreviewTex.width > 0 && _seedPreviewTex.height > 0)
                {
                    float sc = Math.Min((mapBox.width - 16) / _seedPreviewTex.width, (mapBox.height - 16) / _seedPreviewTex.height);
                    float dw = _seedPreviewTex.width * sc;
                    float dh = _seedPreviewTex.height * sc;
                    GUI.DrawTexture(new Rect(mapBox.x + (mapBox.width - dw) * 0.5f, mapBox.y + (mapBox.height - dh) * 0.5f, dw, dh), _seedPreviewTex, ScaleMode.ScaleToFit, false);
                }
                else
                {
                    GUI.Label(new Rect(mapBox.x + 20, mapBox.y + 40, mapBox.width - 40, 30), ModL10n.T("尚未生成当前行星地图预览", "No planet map generated yet"), ModUiTheme.SubLabelStyle);
                }

                ModUiTheme.DrawSolidRect(new Rect(744, 232, 428, 816), ModUiTheme.Hex(0x1B1F28));
                GUI.Label(new Rect(760, 244, 396, 26), ModL10n.T("间歇泉 / 火山 / 遗迹摘要", "Geysers / Volcanoes / POIs"), ModUiTheme.BoldLabelStyle);
                if (_seedPreviewData != null)
                {
                    float py = 278;
                    int lim = Math.Min(_seedPreviewData.Pois.Count, 30);
                    for (int i = 0; i < lim; i++)
                    {
                        ModPreviewPoi poi = _seedPreviewData.Pois[i];
                        GUI.Label(new Rect(760, py, 396, 22), poi.DisplayName + " · " + poi.FormatDetailLine(), ModUiTheme.SubLabelStyle);
                        py += 24;
                    }
                }

                GL.PopMatrix();

                Texture2D outTex = new Texture2D(W, H, TextureFormat.RGB24, false);
                outTex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                outTex.Apply();

                string path = ModStorage.ExportPng(outTex, "seed_report_" + _seedActiveSeed);
                UnityEngine.Object.Destroy(outTex);
                if (!string.IsNullOrEmpty(path))
                    Log(ModL10n.T("[完成] 种子战报已导出：", "[Done] Seed report exported: ") + path, true);
                else
                    Log(ModL10n.T("[失败] 导出种子战报失败", "[Failed] Export seed report failed"), true);
            }
            catch (Exception ex)
            {
                Log(ModL10n.T("[失败] 种子战报渲染异常：", "[Failed] Report render error: ") + ex.Message, true);
            }
            finally
            {
                GUI.matrix = prevMatrix;
                RenderTexture.active = prevActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
