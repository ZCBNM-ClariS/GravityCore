// GravityCore v1.3.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace WindowDockHub
{
    public class ChatWindowCollector : IDisposable
    {
        private const int TitlePollMs = 3000;

        private class TitleTrackState
        {
            public IntPtr LastHwnd;
            public string LastTitle = string.Empty;
        }

        private static readonly Regex UnreadRegex = new Regex(@"(\(\s*\d+\s*\)|\[\s*\d+\s*(条|new)?\s*\]|^\*|\u2022)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly Dispatcher _dispatcher;
        private readonly Func<DockConfig> _getConfig;
        private readonly Func<string, ManagedAppState> _getState;
        private readonly Func<string> _getActiveAppId;
        private readonly Func<string, bool> _isAppBeingViewed;
        private readonly Action<string, bool> _switchToApp;
        private readonly Action _layoutPanes;

        private readonly AgentWeChatClient _agentClient;
        private readonly SchedulePackager _packager;
        private readonly StatusHeartbeatMailer _heartbeatMailer;
        private readonly MailCommandListener _mailCommandListener;

        private readonly object _lock = new object();
        private readonly Dictionary<string, int> _unreadCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _unreadSummaries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TitleTrackState> _titleTracks = new Dictionary<string, TitleTrackState>(StringComparer.OrdinalIgnoreCase);

        private Timer _titlePollTimer;
        private bool _disposed;

        public event Action<SchedulePromptEventArgs> SchedulePromptRequested;
        public event Action<MailToastEventArgs> MailResultToastRequested;
        public event Action<AgentWeChatStatusSnapshot> AgentWeChatStatusChanged;
        public event Action<string, AgentWeChatPreviewMessage> LiveMessageReceived;
        public event Action UnreadStateChanged;

        public ChatWindowCollector(
            Dispatcher dispatcher,
            Func<DockConfig> getConfig,
            Func<string, ManagedAppState> getState,
            Func<string> getActiveAppId,
            Func<string, bool> isAppBeingViewed,
            Action<string, bool> switchToApp,
            Action layoutPanes,
            Func<AppItemConfig, WindowRole> resolveWindowRole,
            Action saveAndSyncConfig)
        {
            _dispatcher = dispatcher;
            _getConfig = getConfig;
            _getState = getState;
            _getActiveAppId = getActiveAppId;
            _isAppBeingViewed = isAppBeingViewed;
            _switchToApp = switchToApp;
            _layoutPanes = layoutPanes;

            _agentClient = new AgentWeChatClient(getConfig);
            _agentClient.MessageCaptured += OnAgentMessageCaptured;
            _agentClient.LiveMessageReceived += delegate(string appId, AgentWeChatPreviewMessage pm)
            {
                Action<string, AgentWeChatPreviewMessage> h = LiveMessageReceived;
                if (h != null) h(appId, pm);
            };
            _agentClient.ConnectionStateChanged += delegate(AgentWeChatStatusSnapshot snap)
            {
                Action<AgentWeChatStatusSnapshot> h = AgentWeChatStatusChanged;
                if (h != null) h(snap);
            };

            _packager = new SchedulePackager(getConfig, getState);
            _heartbeatMailer = new StatusHeartbeatMailer(getConfig, getState, _agentClient.GetLastActivityLocal, delegate()
            {
                return _agentClient.IsConnected;
            });
            _mailCommandListener = new MailCommandListener(
                getConfig,
                _heartbeatMailer,
                delegate(string appId, string fallbackRecipient, bool suppressToasts)
                {
                    return _packager.TriggerManualPackAsync(appId, fallbackRecipient, suppressToasts);
                });

            _agentClient.ErrorOccurred += delegate(string key, string err)
            {
                _heartbeatMailer.NotifyError(key, err);
            };
            _agentClient.Recovered += delegate(string key)
            {
                _heartbeatMailer.ClearError(key);
            };

            _packager.PackOrMailErrorOccurred += delegate(string appId, string err)
            {
                _heartbeatMailer.NotifyError(GetWindowNameForApp(appId), err);
            };
            _packager.PackOrMailSucceeded += delegate(string appId)
            {
                _heartbeatMailer.ClearError(GetWindowNameForApp(appId));
            };

            _packager.SchedulePromptRequested += delegate(SchedulePromptEventArgs args)
            {
                Action<SchedulePromptEventArgs> h = SchedulePromptRequested;
                if (h != null) h(args);
            };
            _packager.MailResultToastRequested += delegate(MailToastEventArgs args)
            {
                Action<MailToastEventArgs> h = MailResultToastRequested;
                if (h != null) h(args);
            };
        }

        public void Start()
        {
            SyncWithConfig();
        }

        public AgentWeChatStatusSnapshot GetAgentWeChatStatus()
        {
            return _agentClient.GetStatusSnapshot();
        }

        public void SyncWithConfig()
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            bool masterOn = cfg != null && cfg.ChatCollectionFeatureEnabled;
            List<AppItemConfig> apps = (cfg != null && cfg.Apps != null) ? cfg.Apps : new List<AppItemConfig>();

            bool anySchedules = false;
            bool anyMonitorTitle = false;
            bool unreadCleared = false;

            for (int i = 0; i < apps.Count; i++)
            {
                AppItemConfig a = apps[i];
                if (a == null) continue;
                bool colOn = masterOn && a.ChatCollector != null && a.ChatCollector.Enabled;
                if (colOn)
                {
                    if (a.ChatCollector.Schedules != null && a.ChatCollector.Schedules.Count > 0)
                    {
                        anySchedules = true;
                    }
                    lock (_lock)
                    {
                        if (_unreadCounts.Remove(a.Id)) unreadCleared = true;
                        _unreadSummaries.Remove(a.Id);
                    }
                }
                if (a.IsHiddenFromSidebar)
                {
                    // Lightweight Win32 title check ONLY for hidden apps (zero UIA / file watcher overhead)
                    anyMonitorTitle = true;
                }
            }

            if (unreadCleared)
            {
                Action unreadHandler = UnreadStateChanged;
                if (unreadHandler != null) unreadHandler();
            }

            _agentClient.SyncWithConfig();
            _packager.SyncTimer(masterOn && anySchedules);
            _heartbeatMailer.SyncWithConfig();
            _mailCommandListener.SyncWithConfig();

            lock (_lock)
            {
                if (anyMonitorTitle && _titlePollTimer == null && !_disposed)
                {
                    _titlePollTimer = new Timer(OnTitlePollTick, null, 1500, TitlePollMs);
                }
                else if (!anyMonitorTitle && _titlePollTimer != null)
                {
                    _titlePollTimer.Dispose();
                    _titlePollTimer = null;
                    _titleTracks.Clear();
                }
            }
        }

        public Task<MailSendResult> SendHeartbeatNowAsync(string recipientOverride, bool isCommandResponse)
        {
            return _heartbeatMailer.SendHeartbeatNowAsync(recipientOverride, isCommandResponse);
        }

        public bool IsAppAutoDoNotDisturb(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            return cfg != null && cfg.IsAppAutoDoNotDisturb(appId);
        }

        public int GetUnreadCount(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return 0;
            if (IsAppAutoDoNotDisturb(appId)) return 0;
            lock (_lock)
            {
                int cnt;
                return _unreadCounts.TryGetValue(appId, out cnt) ? cnt : 0;
            }
        }

        public string GetUnreadSummary(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return string.Empty;
            if (IsAppAutoDoNotDisturb(appId)) return string.Empty;
            lock (_lock)
            {
                string s;
                return _unreadSummaries.TryGetValue(appId, out s) ? s : string.Empty;
            }
        }

        public int GetTotalHiddenUnreadCount(List<ManagedAppState> hiddenApps)
        {
            if (hiddenApps == null || hiddenApps.Count == 0) return 0;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            int total = 0;
            lock (_lock)
            {
                for (int i = 0; i < hiddenApps.Count; i++)
                {
                    ManagedAppState st = hiddenApps[i];
                    if (st == null || st.Config == null) continue;
                    if (cfg != null && cfg.IsAppAutoDoNotDisturb(st.Config)) continue;
                    int cnt;
                    if (_unreadCounts.TryGetValue(st.Config.Id, out cnt)) total += cnt;
                }
            }
            return total;
        }

        public void ClearUnread(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            bool changed = false;
            lock (_lock)
            {
                if (_unreadCounts.Remove(appId)) changed = true;
                _unreadSummaries.Remove(appId);
            }
            if (changed)
            {
                Action h = UnreadStateChanged;
                if (h != null) h();
            }
        }

        public void ConfirmPromptSkip(string appId, string occKey)
        {
            _packager.ConfirmPromptSkip(appId, occKey);
        }

        public void ConfirmPromptPack(SchedulePromptEventArgs args)
        {
            _packager.ConfirmPromptPack(args);
        }

        public Task TriggerManualPackAsync(string appId)
        {
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled)
            {
                return Task.FromResult(false);
            }
            return _packager.TriggerManualPackAsync(appId, null, false);
        }

        public async Task RetrySendMailAsync(MailRetryContext ctx)
        {
            if (ctx == null) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null) return;

            MailSendResult res = await GroupMailSender.SendPackageAsync(cfg.ChatMailAuth, ctx);
            MailToastEventArgs ev = new MailToastEventArgs();
            ev.AppId = ctx.AppId;
            ev.WindowName = ctx.WindowName;
            ev.ArchiveDirectory = ctx.ArchiveDirectory;
            if (res.Success)
            {
                ev.IsError = false;
                ev.Message = L.F("toast.mail_sent", ctx.WindowName, res.PartCount);
                ev.RetryContext = null;
            }
            else
            {
                ev.IsError = true;
                ev.Message = L.F("toast.mail_failed", ctx.WindowName) + " (" + res.ErrorMessage + ")";
                ev.RetryContext = ctx;
            }
            Action<MailToastEventArgs> h = MailResultToastRequested;
            if (h != null) h(ev);
        }

        private string GetWindowNameForApp(string appId)
        {
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st == null || st.Config == null) return appId;
            return string.IsNullOrEmpty(st.Config.Name) ? st.Config.ProcessName : st.Config.Name;
        }

        private void OnAgentMessageCaptured(string appId, string summary)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            RecordMessageSignal(appId, 1, summary);
        }

        private void OnTitlePollTick(object state)
        {
            if (_disposed) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.Apps != null)
            {
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppItemConfig app = cfg.Apps[i];
                    if (app == null || app.IsWebView || !app.IsHiddenFromSidebar) continue;

                    ManagedAppState st = _getState != null ? _getState(app.Id) : null;
                    if (st == null || st.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(st.Hwnd)) continue;

                    string curTitle = NativeMethods.GetWindowTitleText(st.Hwnd) ?? string.Empty;
                    TitleTrackState tt;
                    lock (_lock)
                    {
                        if (!_titleTracks.TryGetValue(app.Id, out tt))
                        {
                            tt = new TitleTrackState();
                            tt.LastHwnd = st.Hwnd;
                            tt.LastTitle = curTitle;
                            _titleTracks[app.Id] = tt;
                            continue;
                        }
                    }

                    if (tt.LastHwnd != st.Hwnd)
                    {
                        tt.LastHwnd = st.Hwnd;
                        tt.LastTitle = curTitle;
                        continue;
                    }

                    if (!string.Equals(tt.LastTitle, curTitle, StringComparison.Ordinal))
                    {
                        string prev = tt.LastTitle;
                        tt.LastTitle = curTitle;
                        bool viewed = _isAppBeingViewed != null && _isAppBeingViewed(app.Id);
                        if (!viewed && (UnreadRegex.IsMatch(curTitle) || (!string.IsNullOrEmpty(curTitle) && curTitle != prev)))
                        {
                            string summary = curTitle.Length > 52 ? curTitle.Substring(0, 52) + "…" : curTitle;
                            RecordMessageSignal(app.Id, 1, summary);
                        }
                    }
                }
            }
        }

        private void RecordMessageSignal(string appId, int count, string summary)
        {
            if (_disposed || string.IsNullOrEmpty(appId) || count <= 0) return;

            bool viewed = _isAppBeingViewed != null && _isAppBeingViewed(appId);
            if (viewed) return;

            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st == null || st.Config == null) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.IsAppAutoDoNotDisturb(st.Config)) return;

            lock (_lock)
            {
                int prevUnread;
                _unreadCounts.TryGetValue(appId, out prevUnread);
                _unreadCounts[appId] = prevUnread + count;
                if (!string.IsNullOrEmpty(summary))
                    _unreadSummaries[appId] = summary;
            }

            Action unreadHandler = UnreadStateChanged;
            if (unreadHandler != null) unreadHandler();
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_lock)
            {
                if (_titlePollTimer != null)
                {
                    _titlePollTimer.Dispose();
                    _titlePollTimer = null;
                }
            }
            _mailCommandListener.Dispose();
            _heartbeatMailer.Dispose();
            _packager.Dispose();
            _agentClient.Dispose();
        }
    }
}
