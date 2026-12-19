using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace ONITrainer.Features
{
    // 研究队列后台服务：拉取实时科技树、本地缓存、进档自动启动默认计划与自动顺延推进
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
        string _lastStepMsg = "";

        public event Action<string> StatusUpdated;

        public string LastStatusText { get { return _lastStepMsg; } }

        public ResearchQueueService(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
        }

        public bool FetchLiveGraph(Bridge bridge, out TechGraphData graph, out string err)
        {
            graph = null;
            err = null;
            if (bridge == null) { err = "未连接游戏"; return false; }
            if (!bridge.EnsureHelperLoaded(out err)) return false;

            string tmp = Path.Combine(Path.GetTempPath(), "oni_techgraph_" + Guid.NewGuid().ToString("N") + ".tsv");
            try
            {
                string resp = bridge.RunHelperCmd("TECHGRAPH " + tmp, out err, 8000);
                if (resp == null || !File.Exists(tmp))
                {
                    if (string.IsNullOrEmpty(err)) err = resp ?? "未生成科技树数据";
                    return false;
                }
                string raw = File.ReadAllText(tmp, Encoding.UTF8);
                TechGraphData parsed = TechGraphData.Parse(raw, true);
                if (parsed.Nodes.Count == 0)
                {
                    err = "科技树为空";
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

        public bool ApplyPlanStep(Bridge bridge, ResearchPlan plan, bool force, out string status, out string err)
        {
            status = "";
            err = null;
            if (bridge == null) { err = "未连接游戏"; return false; }
            if (plan == null || plan.TechIds.Count == 0) { status = "EMPTY"; return true; }
            if (!bridge.EnsureHelperLoaded(out err)) return false;

            string csv = string.Join(",", plan.TechIds.ToArray());
            string cmd = "RESEARCHPLAN_STEP " + csv + (force ? " 1" : " 0");
            string resp = bridge.RunHelperCmd(cmd, out err, 5000);
            if (resp == null) return false;
            status = resp.Trim();
            UpdateStatus(status, plan.Name);
            return true;
        }

        public bool CancelActiveResearch(Bridge bridge, out string err)
        {
            err = null;
            if (bridge == null) { err = "未连接游戏"; return false; }
            if (!bridge.EnsureHelperLoaded(out err)) return false;
            string resp = bridge.RunHelperCmd("RESEARCHCANCEL", out err, 4000);
            return resp != null;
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
            SyncTimer();
        }

        public void ResetForSaveChange()
        {
            _inSave = false;
            _lastStepMsg = "";
            SyncTimer();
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
                ResearchPlan plan = ResearchPlanStore.GetDefaultPlan();
                if (plan == null || plan.TechIds.Count == 0) return;
                string status, err;
                if (ApplyPlanStep(bridge, plan, false, out status, out err))
                {
                    if (status.StartsWith("SET:", StringComparison.OrdinalIgnoreCase))
                    {
                        string tid = status.Substring(4).Trim();
                        string disp = TechBilingualCatalog.TechName(tid, tid);
                        if (_log != null) _log("[研究计划] 自动推进：" + disp + "（方案：" + plan.Name + "）");
                    }
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _stepping, 0);
            }
        }

        void UpdateStatus(string status, string planName)
        {
            if (status.StartsWith("SET:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = status.Substring(4).Trim();
                _lastStepMsg = "正在研究：" + TechBilingualCatalog.TechName(tid, tid);
            }
            else if (status.StartsWith("BUSY:", StringComparison.OrdinalIgnoreCase))
            {
                string tid = status.Substring(5).Trim();
                _lastStepMsg = "当前进行中：" + TechBilingualCatalog.TechName(tid, tid);
            }
            else if (string.Equals(status, "ALLDONE", StringComparison.OrdinalIgnoreCase))
            {
                _lastStepMsg = "方案已完成：" + planName;
            }
            else if (string.Equals(status, "NONE", StringComparison.OrdinalIgnoreCase))
            {
                _lastStepMsg = "无可匹配科技";
            }
            Action<string> cb = StatusUpdated;
            if (cb != null)
            {
                try { cb(_lastStepMsg); } catch { }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            StopTimer();
        }
    }
}
