// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public class HibernationManager : IDisposable
    {
        private readonly object _lock = new object();
        private readonly Func<DockConfig> _getConfig;
        private readonly Func<List<ManagedAppState>> _getApps;
        private readonly Func<string, bool> _isVisible;
        private readonly Func<string, bool> _hasActiveTask;
        private readonly Action<string> _onStatusMessage;

        private readonly Dictionary<string, DateTime> _lastActiveUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _hibernatedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Timer _timer;
        private bool _disposed;

        public event Action HibernationStateChanged;

        public HibernationManager(
            Func<DockConfig> getConfig,
            Func<List<ManagedAppState>> getApps,
            Func<string, bool> isVisible,
            Func<string, bool> hasActiveTask,
            Action<string> onStatusMessage)
        {
            _getConfig = getConfig;
            _getApps = getApps;
            _isVisible = isVisible;
            _hasActiveTask = hasActiveTask;
            _onStatusMessage = onStatusMessage;
        }

        public void Start()
        {
            if (_disposed || _timer != null) return;
            _timer = new Timer(SweepTick, null, 60000, 60000);
        }

        public bool IsHibernated(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            lock (_lock)
            {
                return _hibernatedIds.Contains(appId);
            }
        }

        public void TouchApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            bool shouldWake = false;
            lock (_lock)
            {
                _lastActiveUtc[appId] = DateTime.UtcNow;
                if (_hibernatedIds.Contains(appId))
                {
                    shouldWake = true;
                }
            }
            if (shouldWake) WakeApp(appId);
        }

        public void WakeApp(string appId)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            bool wasHibernated;
            lock (_lock)
            {
                wasHibernated = _hibernatedIds.Remove(appId);
                _lastActiveUtc[appId] = DateTime.UtcNow;
            }
            if (!wasHibernated) return;

            ManagedAppState target = FindApp(appId);
            if (target != null)
            {
                try
                {
                    if (target.WebPane != null && target.WebPane.IsValid)
                    {
                        target.WebPane.WakeFromHibernation();
                    }
                    else if (target.Pane != null && target.Pane.IsValid && target.Pane.ChildPid != 0)
                    {
                        uint pid = target.Pane.ChildPid;
                        Task.Factory.StartNew(delegate()
                        {
                            NativeMethods.SetProcessEcoQoS(pid, false, false);
                        });
                    }
                }
                catch { }
            }
            RaiseChanged();
        }

        public void WakeAll()
        {
            List<string> ids;
            lock (_lock)
            {
                ids = new List<string>(_hibernatedIds);
            }
            for (int i = 0; i < ids.Count; i++)
            {
                WakeApp(ids[i]);
            }
        }

        private ManagedAppState FindApp(string appId)
        {
            if (_getApps == null) return null;
            List<ManagedAppState> list = _getApps();
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].Config != null &&
                    string.Equals(list[i].Config.Id, appId, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            }
            return null;
        }

        private void SweepTick(object state)
        {
            if (_disposed || _getConfig == null || _getApps == null) return;
            DockConfig cfg = _getConfig();
            if (cfg == null || !cfg.EnableAppHibernation)
            {
                WakeAll();
                return;
            }

            int timeoutMin = cfg.HibernationTimeoutMinutes;
            if (timeoutMin < 5) timeoutMin = 5;

            List<ManagedAppState> apps = _getApps();
            if (apps == null || apps.Count == 0) return;
            DateTime nowUtc = DateTime.UtcNow;

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !st.IsRunning) continue;
                string id = st.Config.Id;

                if (st.Config.ExcludeFromHibernation ||
                    (cfg.HibernationWhitelistAppIds != null && cfg.HibernationWhitelistAppIds.Contains(id)))
                {
                    if (IsHibernated(id)) WakeApp(id);
                    continue;
                }

                // Never hibernate visible / active apps or apps with active downloads/notifications/AI tasks
                if ((_isVisible != null && _isVisible(id)) || st.Config.IsDetached)
                {
                    TouchApp(id);
                    continue;
                }
                if (_hasActiveTask != null && _hasActiveTask(id))
                {
                    TouchApp(id);
                    continue;
                }
                if (st.WorkStatus == AppWorkStatus.Working || st.WorkStatus == AppWorkStatus.Waiting ||
                    st.WorkStatus == AppWorkStatus.Proxy || st.WorkStatus == AppWorkStatus.Tun)
                {
                    TouchApp(id);
                    continue;
                }

                DateTime lastUtc;
                bool already;
                lock (_lock)
                {
                    if (!_lastActiveUtc.TryGetValue(id, out lastUtc))
                    {
                        _lastActiveUtc[id] = nowUtc;
                        continue;
                    }
                    already = _hibernatedIds.Contains(id);
                }

                if (already) continue;
                if ((nowUtc - lastUtc).TotalMinutes < timeoutMin) continue;

                TryHibernate(st);
            }
        }

        private void TryHibernate(ManagedAppState st)
        {
            if (st == null || st.Config == null) return;
            string id = st.Config.Id;
            bool ok = false;
            try
            {
                if (st.WebPane != null && st.WebPane.IsReady)
                {
                    st.WebPane.TryHibernateAsync();
                    ok = true;
                }
                else if (st.Pane != null && st.Pane.IsValid && st.Pane.ChildPid != 0)
                {
                    ok = NativeMethods.SetProcessEcoQoS(st.Pane.ChildPid, true, true);
                    // Also gently trim child renderer processes of same executable name
                    string pn = st.Config.ProcessName;
                    if (!string.IsNullOrEmpty(pn))
                    {
                        try
                        {
                            Process[] procs = Process.GetProcessesByName(pn);
                            for (int i = 0; i < procs.Length; i++)
                            {
                                try { NativeMethods.SetProcessEcoQoS((uint)procs[i].Id, true, true); } catch { }
                                try { procs[i].Dispose(); } catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (ok)
            {
                lock (_lock) { _hibernatedIds.Add(id); }
                Logger.Info("Hibernated background app: " + st.Config.Name + " (" + id + ")");
                if (_onStatusMessage != null)
                    _onStatusMessage(L.F("msg.hibernated", st.Config.Name));
                RaiseChanged();
            }
        }

        private void RaiseChanged()
        {
            Action h = HibernationStateChanged;
            if (h != null) h();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_timer != null)
            {
                try { _timer.Dispose(); } catch { }
                _timer = null;
            }
            WakeAll();
        }
    }
}
