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
    public class ChatMessageToastEventArgs
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public ImageSource IconSource { get; set; }
        public int Count { get; set; }
        public string Summary { get; set; }
    }

    public class ChatWindowCollector : IDisposable
    {
        private const int TitlePollMs = 3000;
        private const int ToastThrottleSeconds = 6;

        private class ToastBurstState
        {
            public int PendingCount;
            public string LatestSummary;
            public DateTime LastSentUtc = DateTime.MinValue;
            public DateTime FlushDueUtc = DateTime.MinValue;
            public bool HasPending;
        }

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

        private readonly object _lock = new object();
        private readonly Dictionary<string, int> _unreadCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _unreadSummaries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ToastBurstState> _bursts = new Dictionary<string, ToastBurstState>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TitleTrackState> _titleTracks = new Dictionary<string, TitleTrackState>(StringComparer.OrdinalIgnoreCase);

        private Timer _titleAndThrottleTimer;
        private bool _disposed;

        public event Action<ChatMessageToastEventArgs> ChatMessageToastRequested;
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

            _textCollector = new ChatTextCollector(GetHwndForApp, GetWindowNameForApp);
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
            List<AppItemConfig> apps = (cfg != null && cfg.Apps != null) ? cfg.Apps : new List<AppItemConfig>();

            List<string> collectorEnabledIds = new List<string>();
            bool anySchedules = false;
            bool anyMonitorTitle = false;

            for (int i = 0; i < apps.Count; i++)
            {
                AppItemConfig a = apps[i];
                if (a == null) continue;
                bool colOn = a.ChatCollector != null && a.ChatCollector.Enabled;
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
            _fileWatcher.SyncApps(apps);
            _weChatAutoBinder.SyncApps(apps);
            _packager.SyncTimer(anySchedules);

            lock (_lock)
            {
                if (anyMonitorTitle && _titleAndThrottleTimer == null && !_disposed)
                {
                    _titleAndThrottleTimer = new Timer(OnTitleAndThrottleTick, null, 1500, TitlePollMs);
                }
                else if (!anyMonitorTitle && _titleAndThrottleTimer != null)
                {
                    _titleAndThrottleTimer.Dispose();
                    _titleAndThrottleTimer = null;
                    _titleTracks.Clear();
                }
            }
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
                _bursts.Remove(appId);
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
            return _packager.TriggerManualPackAsync(appId);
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

        private void OnUiaNewMessages(string appId, List<string> newLines)
        {
            if (_disposed || newLines == null || newLines.Count == 0) return;
            string latest = newLines[newLines.Count - 1];
            if (latest.Length > 60) latest = latest.Substring(0, 60) + "…";
            RecordMessageSignal(appId, newLines.Count, latest);
        }

        private void OnTitleAndThrottleTick(object state)
        {
            if (_disposed) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.Apps != null)
            {
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppItemConfig app = cfg.Apps[i];
                    if (app == null || app.IsWebView) continue;

                    bool colOn = app.ChatCollector != null && app.ChatCollector.Enabled;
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

            FlushDueToasts();
        }

        private void RecordMessageSignal(string appId, int count, string summary)
        {
            if (_disposed || string.IsNullOrEmpty(appId) || count <= 0) return;

            bool viewed = _isAppBeingViewed != null && _isAppBeingViewed(appId);
            if (viewed) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (cfg == null || st == null || st.Config == null) return;

            bool toastAllowed = !cfg.DoNotDisturb;
            if (st.Config.ChatCollector != null && st.Config.ChatCollector.Enabled && !st.Config.ChatCollector.EnableNewMessageToast)
            {
                toastAllowed = false;
            }

            lock (_lock)
            {
                int prevUnread;
                _unreadCounts.TryGetValue(appId, out prevUnread);
                _unreadCounts[appId] = prevUnread + count;
                if (!string.IsNullOrEmpty(summary))
                    _unreadSummaries[appId] = summary;

                if (toastAllowed)
                {
                    ToastBurstState burst;
                    if (!_bursts.TryGetValue(appId, out burst))
                    {
                        burst = new ToastBurstState();
                        _bursts[appId] = burst;
                    }
                    burst.PendingCount += count;
                    if (!string.IsNullOrEmpty(summary))
                        burst.LatestSummary = summary;
                    burst.HasPending = true;

                    DateTime nowUtc = DateTime.UtcNow;
                    if ((nowUtc - burst.LastSentUtc).TotalSeconds >= ToastThrottleSeconds)
                    {
                        burst.FlushDueUtc = nowUtc;
                    }
                    else
                    {
                        burst.FlushDueUtc = burst.LastSentUtc.AddSeconds(ToastThrottleSeconds);
                    }
                }
            }

            Action unreadHandler = UnreadStateChanged;
            if (unreadHandler != null) unreadHandler();

            FlushDueToasts();
        }

        private void FlushDueToasts()
        {
            List<ChatMessageToastEventArgs> toFire = new List<ChatMessageToastEventArgs>();
            DateTime nowUtc = DateTime.UtcNow;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;

            lock (_lock)
            {
                foreach (KeyValuePair<string, ToastBurstState> kv in _bursts)
                {
                    ToastBurstState b = kv.Value;
                    if (!b.HasPending || b.FlushDueUtc > nowUtc) continue;

                    b.HasPending = false;
                    b.LastSentUtc = nowUtc;
                    int cnt = b.PendingCount;
                    string summary = b.LatestSummary;
                    b.PendingCount = 0;

                    if (cfg != null && cfg.DoNotDisturb) continue;
                    ManagedAppState st = _getState != null ? _getState(kv.Key) : null;
                    if (st == null || st.Config == null) continue;

                    ChatMessageToastEventArgs ev = new ChatMessageToastEventArgs();
                    ev.AppId = kv.Key;
                    ev.WindowName = string.IsNullOrEmpty(st.Config.Name) ? st.Config.ProcessName : st.Config.Name;
                    ev.IconSource = st.IconSource;
                    ev.Count = Math.Max(1, cnt);
                    ev.Summary = summary ?? string.Empty;
                    toFire.Add(ev);
                }
            }

            Action<ChatMessageToastEventArgs> handler = ChatMessageToastRequested;
            if (handler != null)
            {
                for (int i = 0; i < toFire.Count; i++)
                {
                    handler(toFire[i]);
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_lock)
            {
                if (_titleAndThrottleTimer != null)
                {
                    _titleAndThrottleTimer.Dispose();
                    _titleAndThrottleTimer = null;
                }
            }
            _packager.Dispose();
            _weChatAutoBinder.Dispose();
            _fileWatcher.Dispose();
            _textCollector.Dispose();
        }
    }
}
