using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace ONITrainer.Features
{
    // M2-① 服务层：管理 NoManualDelivery + EfficientSupply 配置同步、主线程掩码切换与换档复位
    internal sealed class LogisticsService : IDisposable
    {
        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        int _epoch;
        bool _disposed;

        public LogisticsService(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
        }

        public void Dispose()
        {
            _disposed = true;
        }

        public void SyncAllAsync(bool noManualEnabled, bool effSupplyEnabled)
        {
            if (_disposed) return;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) return;
            int ep = Thread.VolatileRead(ref _epoch);

            ThreadPool.QueueUserWorkItem(delegate
            {
                if (_disposed || ep != Thread.VolatileRead(ref _epoch)) return;
                string err;
                NoManualDeliveryConfig nmCfg = LogisticsStore.GetNoManualConfig();
                EfficientSupplyConfig efCfg = LogisticsStore.GetEfficientSupplyConfig();
                if (!ApplyNoManual(noManualEnabled, nmCfg, out err) && _log != null && !string.IsNullOrEmpty(err))
                    _log("[工坊] 禁止人力运送同步失败：" + err);
                if (_disposed || ep != Thread.VolatileRead(ref _epoch)) return;
                if (!ApplyEfficientSupply(effSupplyEnabled, efCfg, out err) && _log != null && !string.IsNullOrEmpty(err))
                    _log("[工坊] 高效补给同步失败：" + err);
            });
        }

        public void SyncMaskAsync()
        {
            FeatureDefinition defNm = FeatureRegistry.Get(FeatureId.NoManualDelivery);
            FeatureDefinition defEff = FeatureRegistry.Get(FeatureId.EfficientSupply);
            bool nmOn = defNm != null && FeatureSettings.IsFeatureEnabled(defNm);
            bool effOn = defEff != null && FeatureSettings.IsFeatureEnabled(defEff);
            SyncAllAsync(nmOn, effOn);
        }

        public void ResetForSaveChange(string reason)
        {
            Interlocked.Increment(ref _epoch);
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    br.Cmd("LOGISTICSMASK 0", 600, 1500);
                    string err;
                    br.RunHelperCmd("LOGISTICS_RESET", out err, 1500);
                }
                catch { }
            });
        }

        public bool ApplyNoManual(bool enabled, NoManualDeliveryConfig cfg, out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null)
            {
                err = "尚未连接游戏存档";
                return false;
            }
            if (!br.EnsureHelperLoaded(out err)) return false;

            NoManualDeliveryConfig c = cfg ?? LogisticsStore.GetNoManualConfig();
            string resp = br.RunHelperCmd("NOMANUAL_SET " + c.EncodeHelperPayload(enabled), out err, 3500);
            if (resp == null)
            {
                err = err ?? "下发禁止人力运送规则失败";
                return false;
            }
            return UpdateBridgeMask(out err, enabled, null);
        }

        public bool ApplyEfficientSupply(bool enabled, EfficientSupplyConfig cfg, out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null)
            {
                err = "尚未连接游戏存档";
                return false;
            }
            if (!br.EnsureHelperLoaded(out err)) return false;

            EfficientSupplyConfig c = cfg ?? LogisticsStore.GetEfficientSupplyConfig();
            string resp = br.RunHelperCmd("EFFSUPPLY_SET " + c.EncodeHelperPayload(enabled), out err, 3500);
            if (resp == null)
            {
                err = err ?? "下发高效补给配置失败";
                return false;
            }
            return UpdateBridgeMask(out err, null, enabled);
        }

        bool UpdateBridgeMask(out string err, bool? nmOverride, bool? effOverride)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏"; return false; }

            FeatureDefinition defNm = FeatureRegistry.Get(FeatureId.NoManualDelivery);
            FeatureDefinition defEff = FeatureRegistry.Get(FeatureId.EfficientSupply);
            bool nmOn = nmOverride.HasValue ? nmOverride.Value : (defNm != null && FeatureSettings.IsFeatureEnabled(defNm));
            bool effOn = effOverride.HasValue ? effOverride.Value : (defEff != null && FeatureSettings.IsFeatureEnabled(defEff));
            int mask = 0;
            if (nmOn) mask |= 512;
            if (effOn) mask |= 1024;

            string mr = br.Cmd("LOGISTICSMASK " + mask.ToString(CultureInfo.InvariantCulture), 600, 2000);
            if (string.IsNullOrEmpty(mr) || !mr.StartsWith("OK", StringComparison.Ordinal))
            {
                err = string.IsNullOrEmpty(mr) ? "设置物流主循环失败" : mr;
                if (_log != null) _log("[工坊] 物流巡检掩码下发失败：" + err);
                return false;
            }
            return true;
        }

        public List<LogisticsBuildingDto> QueryBuildings(out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏存档"; return new List<LogisticsBuildingDto>(); }
            if (!br.EnsureHelperLoaded(out err)) return new List<LogisticsBuildingDto>();
            string resp = br.RunHelperCmd("LOGISTICS_BUILDINGS", out err, 3500);
            if (string.IsNullOrEmpty(resp))
            {
                err = err ?? "读取存档建筑列表失败";
                return new List<LogisticsBuildingDto>();
            }
            return ParseBuildingsResponse(resp);
        }

        public NoManualStatusDto QueryNoManualStatus(out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏存档"; return new NoManualStatusDto(); }
            if (!br.EnsureHelperLoaded(out err)) return new NoManualStatusDto();
            string resp = br.RunHelperCmd("NOMANUAL_STATUS", out err, 2500);
            if (string.IsNullOrEmpty(resp))
            {
                err = err ?? "读取状态失败";
                return new NoManualStatusDto();
            }
            return ParseNoManualStatusResponse(resp);
        }

        public bool ClearNoManualLog(out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) return true;
            if (!br.EnsureHelperLoaded(out err)) return false;
            string resp = br.RunHelperCmd("NOMANUAL_CLEARLOG", out err, 1500);
            return resp != null;
        }

        public EfficientSupplyStatusDto QueryEfficientSupplyStatus(out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏存档"; return new EfficientSupplyStatusDto(); }
            if (!br.EnsureHelperLoaded(out err)) return new EfficientSupplyStatusDto();
            string resp = br.RunHelperCmd("EFFSUPPLY_STATUS", out err, 2500);
            if (string.IsNullOrEmpty(resp))
            {
                err = err ?? "读取状态失败";
                return new EfficientSupplyStatusDto();
            }
            return ParseEffSupplyStatusResponse(resp);
        }

        public bool ClearEfficientSupplyLog(out string err)
        {
            err = null;
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) return true;
            if (!br.EnsureHelperLoaded(out err)) return false;
            string resp = br.RunHelperCmd("EFFSUPPLY_CLEARLOG", out err, 1500);
            return resp != null;
        }

        public bool FocusCellXY(int x, int y, out string err)
        {
            err = null;
            if (x < 0 || y < 0) { err = "无效坐标"; return false; }
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏存档"; return false; }
            if (!br.EnsureHelperLoaded(out err)) return false;
            string resp = br.RunHelperCmd(string.Format(CultureInfo.InvariantCulture, "FOCUSXY {0} {1}", x, y), out err, 2500);
            return resp != null;
        }

        public string RefillOneMachine(int mdInstId, bool allowSpawn, out string err)
        {
            err = null;
            if (mdInstId == 0) { err = "请先选择一台机器"; return null; }
            Bridge br = _getBridge != null ? _getBridge() : null;
            if (br == null) { err = "未连接游戏存档"; return null; }
            if (!br.EnsureHelperLoaded(out err)) return null;
            string cmd = string.Format(CultureInfo.InvariantCulture, "EFFSUPPLY_REFILLONE {0}|{1}", mdInstId, allowSpawn ? 1 : 0);
            return br.RunHelperCmd(cmd, out err, 4000);
        }

        internal static List<LogisticsBuildingDto> ParseBuildingsResponse(string resp)
        {
            List<LogisticsBuildingDto> list = new List<LogisticsBuildingDto>();
            if (string.IsNullOrEmpty(resp)) return list;
            string[] lines = resp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 6) continue;
                int count = 0, swCov = 0;
                int.TryParse(cols[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
                int.TryParse(cols[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out swCov);
                list.Add(new LogisticsBuildingDto
                {
                    PrefabId = cols[0].Trim(),
                    DisplayName = cols[1].Trim(),
                    Count = count,
                    HasManualDelivery = cols[3].Trim() == "1",
                    HasStorage = cols[4].Trim() == "1",
                    SweeperCoveredCount = swCov
                });
            }
            return list;
        }

        internal static Dictionary<string, string> ParseHeaderPairs(string headerLine)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(headerLine)) return map;
            string body = headerLine.StartsWith("OK", StringComparison.Ordinal) ? headerLine.Substring(2).Trim() : headerLine;
            string[] parts = body.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) continue;
                map[parts[i].Substring(0, colon).Trim()] = parts[i].Substring(colon + 1).Trim();
            }
            return map;
        }

        internal static NoManualStatusDto ParseNoManualStatusResponse(string resp)
        {
            NoManualStatusDto dto = new NoManualStatusDto();
            if (string.IsNullOrEmpty(resp)) return dto;
            string[] lines = resp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return dto;
            Dictionary<string, string> hdr = ParseHeaderPairs(lines[0]);
            string v;
            dto.Enabled = hdr.TryGetValue("nomanual", out v) && v == "1";
            if (hdr.TryGetValue("blocked", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.BlockedChores);
            if (hdr.TryGetValue("canceled", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.CanceledDupes);
            if (hdr.TryGetValue("white", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.WhitelistSkipped);
            if (hdr.TryGetValue("arms", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.OperationalArms);

            for (int i = 1; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('|');
                if (cols.Length < 7) continue;
                dto.Events.Add(new LogisticsEventDto
                {
                    Time = cols[0],
                    Title = cols[2] + " [" + cols[4] + "]",
                    Location = cols[3],
                    Detail = cols[5] + " · " + cols[6]
                });
            }
            return dto;
        }

        internal static EfficientSupplyStatusDto ParseEffSupplyStatusResponse(string resp)
        {
            EfficientSupplyStatusDto dto = new EfficientSupplyStatusDto();
            if (string.IsNullOrEmpty(resp)) return dto;
            string[] lines = resp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return dto;
            Dictionary<string, string> hdr = ParseHeaderPairs(lines[0]);
            string v;
            dto.Enabled = hdr.TryGetValue("eff", out v) && v == "1";
            if (hdr.TryGetValue("preset", out v) && !string.IsNullOrEmpty(v)) dto.Preset = v;
            if (hdr.TryGetValue("tuned", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.TunedMachines);
            if (hdr.TryGetValue("boosted", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.BoostedChores);
            if (hdr.TryGetValue("merged", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.MergedTotal);
            if (hdr.TryGetValue("arms", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.BoostedArms);
            if (hdr.TryGetValue("dupes", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.CarryDupes);
            if (hdr.TryGetValue("carry", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.CarryBonusKg);
            if (hdr.TryGetValue("magic", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.MagicRefills);
            if (hdr.TryGetValue("magicmode", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out dto.MagicMode);

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("R|", StringComparison.Ordinal))
                {
                    string[] cols = line.Split('|');
                    if (cols.Length < 11) continue;
                    float stored = 0f, cap = 0f;
                    int pct = 0, cx = -1, cy = -1, mdId = 0;
                    float.TryParse(cols[4], NumberStyles.Float, CultureInfo.InvariantCulture, out stored);
                    float.TryParse(cols[5], NumberStyles.Float, CultureInfo.InvariantCulture, out cap);
                    int.TryParse(cols[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out pct);
                    int.TryParse(cols[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out cx);
                    int.TryParse(cols[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out cy);
                    int.TryParse(cols[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out mdId);
                    dto.Shortages.Add(new ShortageRadarItem
                    {
                        PrefabId = cols[1],
                        DisplayName = cols[2],
                        MaterialName = cols[3],
                        StoredKg = stored,
                        CapacityKg = cap,
                        Pct = pct,
                        CellX = cx,
                        CellY = cy,
                        StatusText = cols[9],
                        MdInstId = mdId
                    });
                }
                else if (line.StartsWith("E|", StringComparison.Ordinal))
                {
                    string[] cols = line.Split('|');
                    if (cols.Length < 6) continue;
                    dto.Events.Add(new LogisticsEventDto
                    {
                        Time = cols[1],
                        Title = cols[2] + " · " + cols[3],
                        Location = cols[4],
                        Detail = cols[5]
                    });
                }
                else
                {
                    string[] cols = line.Split('|');
                    if (cols.Length < 5) continue;
                    dto.Events.Add(new LogisticsEventDto
                    {
                        Time = cols[0],
                        Title = cols[1] + " · " + cols[2],
                        Location = cols[3],
                        Detail = cols[4]
                    });
                }
            }
            return dto;
        }
    }
}
