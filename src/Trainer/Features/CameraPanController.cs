using System;
using System.Globalization;
using System.Threading;

namespace ONITrainer.Features
{
    // 工坊功能 · 固定镜头偏移：CAMOFFSET / CAMSTATUS 协议封装 + 1 Hz 状态轮询 + 失败即关
    internal sealed class CameraPanController : IDisposable
    {
        public const float MaxOffsetCells = 20f;
        public const float OffsetStepCells = 0.5f;
        const int PollPeriodMs = 1000;
        const int FailLimit = 3;

        readonly Func<Bridge> _getBridge;
        readonly Action<string> _log;
        readonly object _lock = new object();
        readonly Timer _pollTimer;

        bool _enabled;
        float _dx;
        float _dy;
        bool _unsupported;
        string _status = "未开启";
        int _failStreak;
        bool _disposed;
        bool _autoStopped;

        // 状态变化（可能在计时器线程触发；订阅方需要自行切回 UI 线程）
        public event Action Changed;

        public CameraPanController(Func<Bridge> getBridge, Action<string> log)
        {
            _getBridge = getBridge;
            _log = log;
            _pollTimer = new Timer(Poll, null, Timeout.Infinite, Timeout.Infinite);
        }

        public bool Enabled { get { lock (_lock) { return _enabled; } } }
        public float OffsetX { get { lock (_lock) { return _dx; } } }
        public float OffsetY { get { lock (_lock) { return _dy; } } }
        public bool Unsupported { get { lock (_lock) { return _unsupported; } } }
        public bool IsDisposed { get { lock (_lock) { return _disposed; } } }
        public bool AutoStopped { get { lock (_lock) { return _autoStopped; } } }
        public string StatusText { get { lock (_lock) { return _status; } } }
        public void ClearAutoStopped() { lock (_lock) { _autoStopped = false; } }

        public string BadgeText
        {
            get
            {
                lock (_lock)
                {
                    if (_unsupported) return "不支持";
                    if (!_enabled) return "未开启";
                    return "已开启 " + FormatOffset(_dx) + " , " + FormatOffset(_dy);
                }
            }
        }

        static string FormatOffset(float v)
        {
            if (v > 0.05f) return "+" + v.ToString("0.0", CultureInfo.InvariantCulture);
            if (v < -0.05f) return v.ToString("0.0", CultureInfo.InvariantCulture);
            return "0.0";
        }

        static bool IsNoCamera(string err)
        {
            return !string.IsNullOrEmpty(err) &&
                   err.IndexOf("no-camera", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsNotReady(string err)
        {
            if (string.IsNullOrEmpty(err)) return false;
            return err.IndexOf("no-hook", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   err.IndexOf("not-in-save", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   err.IndexOf("no-helper", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // 开启：即使偏移为 0,0 也保持锁定（force=1，锁在当前位置）
        public bool Enable()
        {
            Bridge b = _getBridge != null ? _getBridge() : null;
            if (b == null)
            {
                SetStatus("未连接（进入存档后再开启）");
                return false;
            }
            float dx, dy;
            lock (_lock)
            {
                dx = _dx;
                dy = _dy;
                _failStreak = 0;
            }
            string err;
            string resp = null;
            try { resp = b.CamOffset(dx, dy, true, out err); }
            catch (Exception e) { err = e.Message; }
            if (resp == null)
            {
                // 双保险：pipe 超时可能导致本地判失败而桥接侧已生效，主动清零一次
                string clearErr;
                try { b.CamOffset(0f, 0f, false, out clearErr); } catch { }
                if (IsNoCamera(err))
                {
                    lock (_lock) { _enabled = false; _unsupported = true; _status = "本版本不支持（相机字段缺失）"; }
                    if (_log != null) _log("[工坊] 固定镜头偏移：本版本不支持（ERR no-camera），已自动关闭");
                }
                else
                {
                    lock (_lock)
                    {
                        _enabled = false;
                        _status = IsNotReady(err) ? "进入存档后即可开启（当前未就绪）" : ("开启失败：" + (err ?? "无响应"));
                    }
                }
                RaiseChanged();
                return false;
            }
            lock (_lock)
            {
                _enabled = true;
                _unsupported = false;
                _autoStopped = false;
                _status = BuildStatusLocked();
            }
            try { _pollTimer.Change(PollPeriodMs, PollPeriodMs); } catch { }
            RaiseChanged();
            return true;
        }

        // 调整偏移；未开启时只记录数值，等开启时一起应用
        public void SetOffset(float dx, float dy)
        {
            if (dx > MaxOffsetCells) dx = MaxOffsetCells;
            else if (dx < -MaxOffsetCells) dx = -MaxOffsetCells;
            if (dy > MaxOffsetCells) dy = MaxOffsetCells;
            else if (dy < -MaxOffsetCells) dy = -MaxOffsetCells;
            bool enabled;
            lock (_lock)
            {
                _dx = dx;
                _dy = dy;
                enabled = _enabled;
                _status = _enabled ? BuildStatusLocked() : "未开启";
            }
            if (enabled) Apply(dx, dy);
            RaiseChanged();
        }

        public void ZeroOffset()
        {
            SetOffset(0f, 0f);
        }

        void Apply(float dx, float dy)
        {
            Bridge b = _getBridge != null ? _getBridge() : null;
            if (b == null) { HardFail("未连接", false); return; }
            string err;
            string resp = null;
            try { resp = b.CamOffset(dx, dy, true, out err); }
            catch (Exception e) { err = e.Message; }
            if (resp == null)
            {
                string clearErr;
                try { b.CamOffset(0f, 0f, false, out clearErr); } catch { }
                if (IsNoCamera(err)) HardFail("本版本不支持（相机字段缺失）", true);
                else if (IsNotReady(err)) SetStatus("进入存档后即可应用偏移（当前未就绪）");
                else SetStatus("偏移应用失败：" + (err ?? "无响应"));
                return;
            }
            lock (_lock)
            {
                _failStreak = 0;
                _status = BuildStatusLocked();
            }
            RaiseChanged();
        }

        // 关闭并恢复默认跟随（restore=true 时向 Helper 发送 0 0）
        public void Disable(bool restore)
        {
            StopTimer();
            bool was;
            lock (_lock)
            {
                was = _enabled;
                _enabled = false;
                _failStreak = 0;
                _autoStopped = false;
                _status = "未开启";
            }
            if (restore)
            {
                Bridge b = _getBridge != null ? _getBridge() : null;
                if (b != null)
                {
                    string err;
                    try { b.CamOffset(0f, 0f, false, out err); }
                    catch { }
                }
            }
            if (was && _log != null) _log("[工坊] 固定镜头偏移 已关闭，镜头恢复默认跟随");
            RaiseChanged();
        }

        // 换档/断线：清零恢复默认跟随（不等待用户操作）
        public void ResetForSaveChange(string reason)
        {
            StopTimer();
            bool was;
            lock (_lock)
            {
                was = _enabled;
                _enabled = false;
                _dx = 0f;
                _dy = 0f;
                _unsupported = false;
                _failStreak = 0;
                _autoStopped = false;
                _status = "未开启";
            }
            Bridge b = _getBridge != null ? _getBridge() : null;
            if (b != null)
            {
                string err;
                try { b.CamOffset(0f, 0f, false, out err); }
                catch { }
            }
            if (was && _log != null) _log("[工坊] 固定镜头偏移：已清零（" + (reason ?? "存档变化") + "）");
            RaiseChanged();
        }

        void Poll(object state)
        {
            bool enabled;
            lock (_lock) { enabled = _enabled; }
            if (!enabled || IsDisposed) return;
            Bridge b = _getBridge != null ? _getBridge() : null;
            if (b == null)
            {
                StopTimer();
                return;
            }
            string err;
            string resp = null;
            try { resp = b.CamStatus(out err); }
            catch (Exception e) { err = e.Message; }
            if (resp == null)
            {
                if (IsNoCamera(err)) { HardFail("本版本不支持（相机字段缺失）", true); return; }
                int fails;
                lock (_lock)
                {
                    _failStreak = _failStreak + 1;
                    fails = _failStreak;
                }
                if (fails >= FailLimit) HardFail("状态读取连续失败：" + (err ?? "无响应"), false);
                else SetStatus("状态读取失败：" + (err ?? "无响应"));
                return;
            }
            bool helperEnabled = resp.IndexOf("enabled:1", StringComparison.Ordinal) >= 0;
            lock (_lock)
            {
                _failStreak = 0;
                if (!helperEnabled)
                {
                    _enabled = false;
                    _autoStopped = true;
                    _status = "已自动关闭（Helper 报告已停用）";
                }
                else
                {
                    _status = BuildStatusLocked();
                }
            }
            if (!helperEnabled)
            {
                StopTimer();
                if (_log != null) _log("[工坊] 固定镜头偏移：Helper 报告已停用，开关已自动关闭");
            }
            RaiseChanged();
        }

        void HardFail(string msg, bool noCamera)
        {
            StopTimer();
            lock (_lock)
            {
                _enabled = false;
                _unsupported = noCamera;
                _failStreak = 0;
                _autoStopped = true;
                _status = msg;
            }
            if (_log != null) _log("[工坊] 固定镜头偏移：" + msg + "，已自动关闭开关");
            RaiseChanged();
        }

        void SetStatus(string s)
        {
            lock (_lock) { _status = s; }
            RaiseChanged();
        }

        string BuildStatusLocked()
        {
            if (_unsupported) return "本版本不支持（相机字段缺失）";
            if (!_enabled) return "未开启";
            return "已开启 X" + FormatOffset(_dx) + " Y" + FormatOffset(_dy) + "（镜头已锁定）";
        }

        void StopTimer()
        {
            try { _pollTimer.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
        }

        void RaiseChanged()
        {
            Action cb = Changed;
            if (cb == null) return;
            try { cb(); } catch { }
        }

        public void Dispose()
        {
            lock (_lock) { _disposed = true; _enabled = false; }
            StopTimer();
            try { _pollTimer.Dispose(); } catch { }
        }
    }
}
