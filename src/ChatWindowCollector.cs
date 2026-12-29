// GravityCore v1.2.1 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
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

        private readonly ChatTextCollector _textCollector;
        private readonly ChatFileWatcher _fileWatcher;
        private readonly WeChatAutoBinder _weChatAutoBinder;
        private readonly ChatImagePreloader _preloader;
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
        public event Action<WeChatAutoBindCompletedEventArgs> WeChatAutoBound;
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

            _textCollector = new ChatTextCollector(GetHwndForApp, GetWindowNameForApp, GetProcessNameForApp);
            _textCollector.NewMessagesDetected += OnUiaNewMessages;

            _fileWatcher = new ChatFileWatcher(
                _textCollector.HasMatchingFileAnchor,
                _textCollector.ScanWindowNow,
                delegate()
                {
                    DockConfig c = _getConfig != null ? _getConfig() : null;
                    return c != null ? (c.WeChatV2AesKey ?? string.Empty) : string.Empty;
                });
            _weChatAutoBinder = new WeChatAutoBinder(dispatcher, getConfig, resolveWindowRole, _textCollector, saveAndSyncConfig);
            _weChatAutoBinder.BindingCompleted += delegate(WeChatAutoBindCompletedEventArgs args)
            {
                if (args != null && !string.IsNullOrEmpty(args.TriggerFilePath))
                {
                    _fileWatcher.EnqueueExternalPath(args.AppId, args.TriggerFilePath);
                }
                Action<WeChatAutoBindCompletedEventArgs> h = WeChatAutoBound;
                if (h != null) h(args);
            };
            _preloader = new ChatImagePreloader(dispatcher, getState, getActiveAppId, switchToApp, layoutPanes);
            _packager = new SchedulePackager(getConfig, getState, _textCollector, _preloader);
            _heartbeatMailer = new StatusHeartbeatMailer(getConfig, getState, _textCollector.GetLastScanLocal);
            _mailCommandListener = new MailCommandListener(
                getConfig,
                _heartbeatMailer,
                delegate(string appId, string fallbackRecipient, bool suppressToasts)
                {
                    return _packager.TriggerManualPackAsync(appId, fallbackRecipient, suppressToasts);
                });

            _textCollector.ScanErrorOccurred += delegate(string appId, string err)
            {
                _heartbeatMailer.NotifyError(GetWindowNameForApp(appId), err);
            };
            _textCollector.ScanSucceeded += delegate(string appId)
            {
                _heartbeatMailer.ClearError(GetWindowNameForApp(appId));
            };
            _fileWatcher.WatchErrorOccurred += delegate(string appId, string err)
            {
                _heartbeatMailer.NotifyError(GetWindowNameForApp(appId), err);
            };
            _fileWatcher.WatchHealthy += delegate(string appId)
            {
                _heartbeatMailer.ClearError(GetWindowNameForApp(appId));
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

        public void SyncWithConfig()
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            bool masterOn = cfg != null && cfg.ChatCollectionFeatureEnabled;
            List<AppItemConfig> apps = (cfg != null && cfg.Apps != null) ? cfg.Apps : new List<AppItemConfig>();

            List<string> collectorEnabledIds = new List<string>();
            bool anySchedules = false;
            bool anyMonitorTitle = false;

            for (int i = 0; i < apps.Count; i++)
            {
                AppItemConfig a = apps[i];
                if (a == null) continue;
                bool colOn = masterOn && a.ChatCollector != null && a.ChatCollector.Enabled;
                if (colOn)
                {
                    collectorEnabledIds.Add(a.Id);
                    if (a.ChatCollector.Schedules != null && a.ChatCollector.Schedules.Count > 0)
                        anySchedules = true;
                    anyMonitorTitle = true;
                }
                else if (a.IsHiddenFromSidebar)
                {
                    // Lightweight Win32 title check ONLY for hidden apps (zero UIA / file watcher overhead)
                    anyMonitorTitle = true;
                }
            }

            _textCollector.SyncEnabledApps(collectorEnabledIds);
            _fileWatcher.SyncApps(masterOn ? apps : new List<AppItemConfig>());
            _weChatAutoBinder.SyncApps(masterOn ? apps : new List<AppItemConfig>());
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

        public WeChatAutoBindStatus GetWeChatAutoBindStatus(AppItemConfig app, bool effectiveEnabled, List<string> watchDirs)
        {
            return _weChatAutoBinder.GetStatusForApp(app, effectiveEnabled, watchDirs);
        }

        public int GetUnreadCount(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return 0;
            lock (_lock)
            {
                int cnt;
                return _unreadCounts.TryGetValue(appId, out cnt) ? cnt : 0;
            }
        }

        public string GetUnreadSummary(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return string.Empty;
            lock (_lock)
            {
                string s;
                return _unreadSummaries.TryGetValue(appId, out s) ? s : string.Empty;
            }
        }

        public int GetTotalHiddenUnreadCount(List<ManagedAppState> hiddenApps)
        {
            if (hiddenApps == null || hiddenApps.Count == 0) return 0;
            int total = 0;
            lock (_lock)
            {
                for (int i = 0; i < hiddenApps.Count; i++)
                {
                    ManagedAppState st = hiddenApps[i];
                    if (st == null || st.Config == null) continue;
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

        private IntPtr GetHwndForApp(string appId)
        {
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st == null || st.Config == null || st.Config.IsWebView) return IntPtr.Zero;
            return st.Hwnd;
        }

        private string GetWindowNameForApp(string appId)
        {
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st == null || st.Config == null) return appId;
            return string.IsNullOrEmpty(st.Config.Name) ? st.Config.ProcessName : st.Config.Name;
        }

        private string GetProcessNameForApp(string appId)
        {
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st == null || st.Config == null) return string.Empty;
            return st.Config.ProcessName ?? string.Empty;
        }

        private void OnUiaNewMessages(string appId, List<string> newLines)
        {
            if (_disposed || newLines == null || newLines.Count == 0) return;
            string latest = newLines[newLines.Count - 1];
            if (latest.Length > 60) latest = latest.Substring(0, 60) + "…";
            RecordMessageSignal(appId, newLines.Count, latest);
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
                    if (app == null || app.IsWebView) continue;

                    bool colOn = cfg.ChatCollectionFeatureEnabled && app.ChatCollector != null && app.ChatCollector.Enabled;
                    bool monitor = colOn || app.IsHiddenFromSidebar;
                    if (!monitor) continue;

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
                        _textCollector.NotifyExternalWindowActivity(app.Id);
                        bool viewed = _isAppBeingViewed != null && _isAppBeingViewed(app.Id);
                        if (!viewed && (UnreadRegex.IsMatch(curTitle) || (app.IsHiddenFromSidebar && !string.IsNullOrEmpty(curTitle) && curTitle != prev)))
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
            _weChatAutoBinder.Dispose();
            _fileWatcher.Dispose();
            _textCollector.Dispose();
        }
    }
}
