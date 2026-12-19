using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 研究队列后台服务：拉取实时科技树与存档身份、预案模式后台自动推进、存档模式记忆隔离、精确报错上报
    internal sealed class ResearchQueueService : IDisposable
    {
        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        System.Threading.Timer _autoTimer;
        int _stepping;
        bool _enabled;
        bool _inSave;
        bool _disposed;
        long _saveStartTick;
        SaveIdentity _currentSave;
        string _lastStepMsg = "";
        string _lastWarning = "";
        string _lastError = "";
        string _lastLoggedKey = "";

        public event Action<string> StatusUpdated;
        public event Action DiagnosticsChanged;

        public string LastStatusText { get { return _lastStepMsg; } }
        public string LastWarning { get { return _lastWarning; } }
        public string LastError { get { return _lastError; } }
        public SaveIdentity CurrentSave { get { return _currentSave; } }

        public ResearchQueueService(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
        }

        public bool FetchSaveIdentity(Bridge bridge, bool inSave, out SaveIdentity info, out string err)
        {
            info = null;
            err = null;
            if (bridge == null || !inSave)
            {
                err = TrainerL10n.T("当前未进入存档，请先加载游戏存档。", "Not in a save. Please load a colony first.");
                return false;
            }
            if (!bridge.EnsureHelperLoaded(out err))
            {
                err = HumanizeErr(err);
                return false;
            }

            string resp = bridge.RunHelperCmd("SAVEINFO", out err, 4000);
            if (!string.IsNullOrEmpty(resp) && resp.StartsWith("saveinfo|", StringComparison.OrdinalIgnoreCase))
            {
                SaveIdentity parsed = ParseSaveInfoPayload(resp);
                if (parsed != null && parsed.IsValid)
                {
                    info = parsed;
                    _currentSave = parsed;
                    ResearchPlanStore.GetOrCreateSavePlan(parsed, null, false);
                    return true;
                }
            }

            // Fallback: SAVEPATH + SaveHeaderInspector (compatible with older helpers)
            string spErr;
            string sp = bridge.RunHelperCmd("SAVEPATH", out spErr, 3000);
            if (!string.IsNullOrEmpty(sp))
            {
                sp = sp.Trim();
                SaveHeaderInfo hdr;
                string hErr;
                if (SaveHeaderInspector.TryRead(sp, out hdr, out hErr) && hdr != null)
                {
                    string key = !string.IsNullOrEmpty(hdr.ColonyGuid)
                        ? ("guid_" + hdr.ColonyGuid.Replace("-", "").ToLowerInvariant())
                        : ("path_" + ShortHash8(sp.ToLowerInvariant()));
                    string name = !string.IsNullOrEmpty(hdr.BaseName) ? hdr.BaseName.Trim() : Path.GetFileNameWithoutExtension(sp);
                    info = new SaveIdentity { Key = key, Name = name, Path = sp, Guid = hdr.ColonyGuid ?? "" };
                    _currentSave = info;
                    ResearchPlanStore.GetOrCreateSavePlan(info, null, false);
                    err = null;
                    return true;
                }
                info = new SaveIdentity
                {
                    Key = "path_" + ShortHash8(sp.ToLowerInvariant()),
                    Name = Path.GetFileNameWithoutExtension(sp),
                    Path = sp
                };
                _currentSave = info;
                ResearchPlanStore.GetOrCreateSavePlan(info, null, false);
                err = null;
                return true;
            }

            err = HumanizeErr(err ?? spErr ?? "not-in-save");
            return false;
        }

        static SaveIdentity ParseSaveInfoPayload(string payload)
        {
            SaveIdentity s = new SaveIdentity();
            string[] parts = payload.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int c = parts[i].IndexOf(':');
                if (c <= 0) continue;
                string k = parts[i].Substring(0, c);
                string v = parts[i].Substring(c + 1);
                if (k == "key") s.Key = v.Trim();
                else if (k == "name") s.Name = DecodeB64(v).Trim();
                else if (k == "path") s.Path = DecodeB64(v).Trim();
                else if (k == "guid") s.Guid = v.Trim();
            }
            return s.IsValid ? s : null;
        }

        static string DecodeB64(string b64)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String((b64 ?? "").Trim())); }
            catch { return ""; }
        }

        static string ShortHash8(string text)
        {
            uint h = 2166136261u;
            byte[] data = Encoding.UTF8.GetBytes(text ?? "");
            for (int i = 0; i < data.Length; i++) { h ^= data[i]; h *= 16777619u; }
            return h.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }

        public bool FetchLiveGraph(Bridge bridge, out TechGraphData graph, out string err)
        {
            return FetchLiveGraph(bridge, true, out graph, out err);
        }

        public bool FetchLiveGraph(Bridge bridge, bool inSave, out TechGraphData graph, out string err)
        {
            graph = null;
            err = null;
            if (bridge == null) { err = TrainerL10n.T("未连接游戏", "Game not connected"); return false; }
            if (!bridge.EnsureHelperLoaded(out err)) { err = HumanizeErr(err); return false; }

            string tmp = Path.Combine(Path.GetTempPath(), "oni_techgraph_" + Guid.NewGuid().ToString("N") + ".tsv");
            try
            {
                string resp = inSave ? bridge.RunHelperCmd("TECHGRAPH " + tmp, out err, 8000) : null;
                if (resp == null || !File.Exists(tmp))
                {
                    string menuErr;
                    resp = bridge.RunMenuCmd("TECHGRAPH " + tmp, out menuErr);
                    if (resp == null || !File.Exists(tmp))
                    {
                        err = HumanizeErr(err ?? menuErr ?? resp ?? "未生成科技树数据");
                        return false;
                    }
                    err = null;
                }
                string raw = File.ReadAllText(tmp, Encoding.UTF8);
                TechGraphData parsed = TechGraphData.Parse(raw, true);
                if (parsed.Nodes.Count == 0)
                {
                    err = TrainerL10n.T("科技树为空", "Tech tree is empty");
                    return false;
                }
                ResearchPlanStore.SaveGraphCache(parsed.DlcMode, raw);
                graph = parsed;
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        public int CachedIconCount()
        {
            try
            {
                string dir = ResearchPlanStore.IconCacheDir;
                if (!Directory.Exists(dir)) return 0;
                return Directory.GetFiles(dir, "*.png").Length;
            }
            catch { return 0; }
        }

        public bool SyncNativeIcons(Bridge bridge, bool inSave, out int exported, out string err)
        {
            exported = 0;
            err = null;
            if (bridge == null) { err = TrainerL10n.T("未连接游戏", "Game not connected"); return false; }
            if (!bridge.EnsureHelperLoaded(out err)) { err = HumanizeErr(err); return false; }
            string dir = ResearchPlanStore.IconCacheDir;
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); }
            catch (Exception ex) { err = ex.Message; return false; }

            string resp = inSave ? bridge.RunHelperCmd("TECHICONS " + dir, out err, 25000) : null;
            if (resp == null)
            {
                string menuErr;
                resp = bridge.RunMenuCmd("TECHICONS " + dir, out menuErr, 45000);
                if (resp == null)
                {
                    err = HumanizeErr(err ?? menuErr ?? "导出原生图标失败");
                    return false;
                }
                err = null;
            }
            string s = resp.Trim();
            int idx = s.IndexOf("exported=", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int start = idx + 9;
                int end = s.IndexOf(',', start);
                string num = end > start ? s.Substring(start, end - start) : s.Substring(start);
                int.TryParse(num.Trim(), out exported);
            }
            return true;
        }

        public bool ApplyPlanStep(Bridge bridge, ResearchPlan plan, bool force, out string status, out string err)
        {
            status = "";
            err = null;
            if (bridge == null)
            {
                err = SetError(TrainerL10n.T("未连接游戏，无法后台研发。", "Game not connected — cannot start research."));
                return false;
            }
            if (plan == null || plan.TechIds.Count == 0)
            {
                status = "EMPTY";
                _lastError = "";
                _lastWarning = "";
                _lastStepMsg = TrainerL10n.T("当前方案为空，请点击科技节点添加。", "Plan is empty — click nodes to add.");
                RaiseDiag();
                return true;
            }
            if (!bridge.EnsureHelperLoaded(out err))
            {
                err = SetError(HumanizeErr(err));
                return false;
            }

            List<string> ordered = new List<string>(plan.TechIds);
            try
            {
                TechGraphData cached = ResearchPlanStore.LoadCachedOrFallbackGraph(plan.DlcScope == "base" ? "base" : "exp1");
                ResearchPlanStore.EnforceTopologicalOrder(cached, ordered);
            }
            catch { }

            string csv = string.Join(",", ordered.ToArray());
            string cmd = "RESEARCHPLAN_STEP " + csv + (force ? " 1" : " 0");
            string resp = bridge.RunHelperCmd(cmd, out err, 5000);
            if (resp == null)
            {
                err = SetError(HumanizeErr(err));
                return false;
            }
            status = resp.Trim();
            ParseAndApplyStepStatus(status, plan);
            return true;
        }

        public bool CancelActiveResearch(Bridge bridge, out string err)
        {
            err = null;
            if (bridge == null) { err = TrainerL10n.T("未连接游戏", "Game not connected"); return false; }
            if (!bridge.EnsureHelperLoaded(out err)) { err = HumanizeErr(err); return false; }
            string resp = bridge.RunHelperCmd("RESEARCHCANCEL", out err, 4000);
            if (resp == null) { err = HumanizeErr(err); return false; }
            return true;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            SyncTimer();
        }

        public void OnConnected(Bridge bridge, bool featureEnabled)
        {
            _inSave = (bridge != null);
            _enabled = featureEnabled;
            _saveStartTick = Environment.TickCount;
            _currentSave = null;
            _lastError = "";
            _lastWarning = "";
            _lastLoggedKey = "";
            if (bridge != null)
            {
                Bridge capBridge = bridge;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        SaveIdentity si;
                        string err;
                        if (FetchSaveIdentity(capBridge, true, out si, out err) && si != null)
                        {
                            ResearchPlan eff = ResearchPlanStore.GetEffectivePlanForSave(si);
                            if (_log != null && eff != null)
                            {
                                _log("[研究计划] 当前存档：" + si.DisplayName + " · 模式：" +
                                    (eff.IsSaveMode ? "存档模式" : "预案模式") + "（" + eff.Name + "）");
                            }
                            RaiseDiag();
                        }
                        if (CachedIconCount() < 60)
                        {
                            TechGraphData g;
                            FetchLiveGraph(capBridge, true, out g, out err);
                            int exp;
                            SyncNativeIcons(capBridge, true, out exp, out err);
                        }
                    }
                    catch { }
                });
            }
            SyncTimer();
        }

        public void ResetForSaveChange()
        {
            _inSave = false;
            _currentSave = null;
            _lastStepMsg = "";
            _lastWarning = "";
            _lastError = "";
            _lastLoggedKey = "";
            SyncTimer();
            RaiseDiag();
        }

        void SyncTimer()
        {
            if (_disposed) return;
            if (_enabled && _inSave)
            {
                if (_autoTimer == null)
                    _autoTimer = new System.Threading.Timer(OnAutoTick, null, 1200, 2500);
            }
            else
            {
                StopTimer();
            }
        }

        void StopTimer()
        {
            System.Threading.Timer t = _autoTimer;
            _autoTimer = null;
            if (t != null)
            {
                try { t.Dispose(); } catch { }
            }
        }

        void OnAutoTick(object state)
        {
            if (_disposed || !_enabled || !_inSave) return;
            if (unchecked(Environment.TickCount - _saveStartTick) < 1000) return;
            if (Interlocked.Exchange(ref _stepping, 1) != 0) return;
            try
            {
                Bridge bridge = _getBridge != null ? _getBridge() : null;
                if (bridge == null) return;
                if (_currentSave == null || !_currentSave.IsValid)
                {
                    SaveIdentity si;
                    string sErr;
                    if (!FetchSaveIdentity(bridge, true, out si, out sErr))
                    {
                        LogOnce("saveinfo_err:" + sErr, "[研究计划] 警告：暂无法读取存档名称：" + sErr);
                    }
                }

                ResearchPlan plan = ResearchPlanStore.GetEffectivePlanForSave(_currentSave);
                if (plan == null || plan.TechIds.Count == 0) return;
                string status, err;
                if (ApplyPlanStep(bridge, plan, false, out status, out err))
                {
                    string modeTag = plan.IsSaveMode ? "存档模式" : "预案模式";
                    if (status.StartsWith("SET:", StringComparison.OrdinalIgnoreCase))
                    {
                        string head = ExtractMainToken(status.Substring(4));
                        string disp = TechBilingualCatalog.TechName(head, head);
                        LogOnce("set:" + plan.Name + ":" + head, "[研究计划·" + modeTag + "] 后台自动研发：" + disp + "（" + plan.Name + "）");
                    }
                    else if (status.StartsWith("NONE:", StringComparison.OrdinalIgnoreCase))
                    {
                        LogOnce("none:" + plan.Name + ":" + status, "[研究计划·" + modeTag + "] 错误：" + _lastError);
                    }
                    else if (!string.IsNullOrEmpty(_lastWarning))
                    {
                        LogOnce("warn:" + plan.Name + ":" + _lastWarning, "[研究计划·" + modeTag + "] 提示：" + _lastWarning);
                    }
                }
                else
                {
                    LogOnce("err:" + err, "[研究计划] 错误：" + err);
                }
            }
            catch (Exception ex)
            {
                SetError(ex.Message);
                LogOnce("ex:" + ex.Message, "[研究计划] 异常：" + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _stepping, 0);
            }
        }

        void ParseAndApplyStepStatus(string status, ResearchPlan plan)
        {
            _lastError = "";
            _lastWarning = "";

            string[] segs = (status ?? "").Split('|');
            string main = segs.Length > 0 ? segs[0].Trim() : "";
            string skippedCsv = "";
            string pendingPrereqCsv = "";
            for (int i = 1; i < segs.Length; i++)
            {
                if (segs[i].StartsWith("skipped:", StringComparison.OrdinalIgnoreCase))
                    skippedCsv = segs[i].Substring(8).Trim();
                else if (segs[i].StartsWith("prereq_pending:", StringComparison.OrdinalIgnoreCase))
                    pendingPrereqCsv = segs[i].Substring(15).Trim();
            }

            if (!string.IsNullOrEmpty(skippedCsv))
            {
                _lastWarning = TrainerL10n.F(
                    "已跳过当前 DLC 不存在的科技：{0}",
                    "Skipped techs unavailable in this DLC: {0}",
                    FormatTechList(skippedCsv));
            }
            if (!string.IsNullOrEmpty(pendingPrereqCsv))
            {
                string pw = TrainerL10n.F(
                    "前置科技未完成，游戏将先研究：{0}",
                    "Unmet prerequisite(s) queued first: {0}",
                    FormatTechList(pendingPrereqCsv));
                _lastWarning = string.IsNullOrEmpty(_lastWarning) ? pw : (_lastWarning + " · " + pw);
            }

            if (main.StartsWith("SET:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = main.Substring(4).Trim();
                _lastStepMsg = TrainerL10n.F("后台研发中：{0}", "Auto-researching: {0}", TechBilingualCatalog.TechName(tid, tid));
            }
            else if (main.StartsWith("BUSY:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = main.Substring(5).Trim();
                _lastStepMsg = TrainerL10n.F("等待当前完成：{0}", "Waiting for current: {0}", TechBilingualCatalog.TechName(tid, tid));
            }
            else if (string.Equals(main, "ALLDONE", StringComparison.OrdinalIgnoreCase))
            {
                _lastStepMsg = TrainerL10n.F("方案已全部完成：{0}", "Plan completed: {0}", plan.Name);
            }
            else if (main.StartsWith("NONE", StringComparison.OrdinalIgnoreCase))
            {
                string missing = main.Length > 5 && main[4] == ':' ? main.Substring(5).Trim() : "";
                string msg = !string.IsNullOrEmpty(missing)
                    ? TrainerL10n.F("当前存档/DLC 中均找不到方案科技：{0}", "None of the plan's techs exist in this save/DLC: {0}", FormatTechList(missing))
                    : TrainerL10n.T("当前存档中没有可匹配的科技。", "No matching techs found in this save.");
                _lastError = msg;
                _lastStepMsg = msg;
            }
            else if (main.StartsWith("ERR", StringComparison.OrdinalIgnoreCase))
            {
                _lastError = HumanizeErr(main);
                _lastStepMsg = _lastError;
            }

            RaiseDiag();
        }

        string SetError(string msg)
        {
            _lastError = msg ?? "";
            _lastStepMsg = _lastError;
            RaiseDiag();
            return _lastError;
        }

        void LogOnce(string key, string message)
        {
            if (string.IsNullOrEmpty(message) || string.Equals(_lastLoggedKey, key, StringComparison.Ordinal)) return;
            _lastLoggedKey = key;
            if (_log != null) _log(message);
        }

        void RaiseDiag()
        {
            Action<string> cb = StatusUpdated;
            if (cb != null) { try { cb(_lastStepMsg); } catch { } }
            Action dc = DiagnosticsChanged;
            if (dc != null) { try { dc(); } catch { } }
        }

        static string ExtractMainToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int pipe = s.IndexOf('|');
            return (pipe >= 0 ? s.Substring(0, pipe) : s).Trim();
        }

        static string FormatTechList(string csv)
        {
            if (string.IsNullOrEmpty(csv)) return "";
            string[] parts = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> names = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (id.Length > 0) names.Add(TechBilingualCatalog.TechName(id, id));
            }
            return string.Join("、", names.ToArray());
        }

        public static string HumanizeErr(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return TrainerL10n.T("研究操作失败（未知原因）。", "Research operation failed (unknown error).");
            if (s.IndexOf("not-in-save", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrainerL10n.T("当前未进入存档，请先加载游戏存档。", "Not inside a colony save — please load a save first.");
            if (s.IndexOf("no-research", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrainerL10n.T("研究系统尚未就绪，请进入存档几秒后重试。", "Research system is not ready yet — retry after entering colony.");
            if (s.IndexOf("no-techs", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("no-db", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrainerL10n.T("游戏科技数据尚未加载完成。", "Game tech database is not ready yet.");
            if (s.IndexOf("set-failed:", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrainerL10n.F("设置研发目标失败：{0}", "Failed to start research: {0}", s.Substring(s.IndexOf("set-failed:", StringComparison.OrdinalIgnoreCase) + 11));
            if (s.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
                return TrainerL10n.T("游戏响应超时，请稍后再试。", "Game command timed out — please retry.");
            return s;
        }

        public void Dispose()
        {
            _disposed = true;
            StopTimer();
        }
    }
}
