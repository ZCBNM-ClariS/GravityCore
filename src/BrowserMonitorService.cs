// GravityCore v1.2.5 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public enum BrowserDownloadVisualState
    {
        Idle = 0,
        Downloading = 1,
        Completed = 2
    }

    public class BrowserAppMetrics
    {
        public bool HasActiveDownload { get; set; }
        public BrowserDownloadVisualState DownloadState { get; set; }
        public double DownloadProgress { get; set; } // 0..1 or -1 indeterminate
        public int ActiveDownloadCount { get; set; }
        public int UnreadCount { get; set; }
        public bool IsPlayingAudio { get; set; }

        public BrowserAppMetrics()
        {
            DownloadState = BrowserDownloadVisualState.Idle;
            DownloadProgress = -1.0;
        }
    }

    [DataContract]
    internal class BridgePayload
    {
        [DataMember(Name = "browser")]
        public string Browser { get; set; }

        [DataMember(Name = "activeDownloads")]
        public int ActiveDownloads { get; set; }

        [DataMember(Name = "progress")]
        public double Progress { get; set; }

        [DataMember(Name = "unreadCount")]
        public int UnreadCount { get; set; }

        [DataMember(Name = "siteName")]
        public string SiteName { get; set; }

        [DataMember(Name = "pageTitle")]
        public string PageTitle { get; set; }

        [DataMember(Name = "domain")]
        public string Domain { get; set; }

        [DataMember(Name = "faviconUrl")]
        public string FaviconUrl { get; set; }

        [DataMember(Name = "activeUrl")]
        public string ActiveUrl { get; set; }

        [DataMember(Name = "activeTitle")]
        public string ActiveTitle { get; set; }

        [DataMember(Name = "tabCreated")]
        public bool TabCreated { get; set; }

        [DataMember(Name = "protocolUrl")]
        public string ProtocolUrl { get; set; }

        [DataMember(Name = "completedDownloadFile")]
        public string CompletedDownloadFile { get; set; }

        [DataMember(Name = "isAudible")]
        public bool IsAudible { get; set; }
    }

    [DataContract]
    internal class OpenUrlPayload
    {
        [DataMember(Name = "url")]
        public string Url { get; set; }
    }

    public class BrowserMonitorService : IDisposable
    {
        private const string BridgePrefix = "http://127.0.0.1:47892/";

        private readonly object _lock = new object();
        private readonly Func<DockConfig> _getConfig;
        private readonly Func<List<ManagedAppState>> _getApps;
        private readonly Func<string, bool> _isAppBeingViewed;

        private readonly Dictionary<string, BrowserAppMetrics> _metrics = new Dictionary<string, BrowserAppMetrics>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _lastTitleUnread = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _crdownloadPrevBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastActiveUrlByApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastActiveTitleByApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _lastAudioActiveUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private const double AudioHoldSeconds = 1.8;
        private Timer _pollTimer;
        private HttpListener _listener;
        private CancellationTokenSource _cts;
        private DateTime _lastBridgePushUtc = DateTime.MinValue;
        private DateTime _lastSlowPollUtc = DateTime.MinValue;
        private int _pollBusy;
        private bool _disposed;

        private DateTime _lastWpnWriteUtc = DateTime.MinValue;
        private long _lastWpnLen = -1;
        private int _lastWpnToastCount;

        private static readonly Regex TitleUnreadRegex = new Regex(@"^\((\d+)\)\s*(.+)$", RegexOptions.Compiled);

        public event Action<string, BrowserAppMetrics> MetricsChanged;
        public event Action<string, string, string, bool> BrowserNavigationObserved;
        public event Action<string, string> BrowserProtocolObserved;
        public event Action<string> ExternalOpenRequested;

        public BrowserMonitorService(
            Func<DockConfig> getConfig,
            Func<List<ManagedAppState>> getApps,
            Func<string, bool> isAppBeingViewed)
        {
            _getConfig = getConfig;
            _getApps = getApps;
            _isAppBeingViewed = isAppBeingViewed;
        }

        public void Start()
        {
            if (_disposed) return;
            _cts = new CancellationTokenSource();
            _pollTimer = new Timer(PollTick, null, 1000, 1000);
            StartBridgeListener();
        }

        private bool IsAutoDoNotDisturb(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            return cfg != null && cfg.IsAppAutoDoNotDisturb(appId);
        }

        public BrowserAppMetrics GetMetrics(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return new BrowserAppMetrics();
            bool autoDnd = IsAutoDoNotDisturb(appId);
            lock (_lock)
            {
                BrowserAppMetrics m;
                if (_metrics.TryGetValue(appId, out m) && m != null)
                {
                    BrowserAppMetrics copy = CloneMetrics(m);
                    if (autoDnd) copy.UnreadCount = 0;
                    return copy;
                }
            }
            return new BrowserAppMetrics();
        }

        public void ClearUnread(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            BrowserAppMetrics snapshot = null;
            lock (_lock)
            {
                BrowserAppMetrics m;
                if (_metrics.TryGetValue(appId, out m) && m != null && m.UnreadCount > 0)
                {
                    m.UnreadCount = 0;
                    snapshot = CloneMetrics(m);
                }
                _lastTitleUnread[appId] = 0;
            }
            if (snapshot != null) RaiseMetricsChanged(appId, snapshot);
        }

        public void ClearDownloadCompleted(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            BrowserAppMetrics snapshot = null;
            lock (_lock)
            {
                BrowserAppMetrics m;
                if (_metrics.TryGetValue(appId, out m) && m != null && m.DownloadState == BrowserDownloadVisualState.Completed)
                {
                    m.DownloadState = BrowserDownloadVisualState.Idle;
                    snapshot = CloneMetrics(m);
                }
            }
            if (snapshot != null) RaiseMetricsChanged(appId, snapshot);
        }

        public bool HasActiveTask(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            lock (_lock)
            {
                BrowserAppMetrics m;
                if (_metrics.TryGetValue(appId, out m) && m != null)
                {
                    return m.HasActiveDownload || m.UnreadCount > 0;
                }
            }
            return false;
        }

        public void ReportWebViewDownload(string appId, bool active, double progress, int count)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            BrowserAppMetrics snap = null;
            lock (_lock)
            {
                BrowserAppMetrics m = GetOrCreate(appId);
                BrowserDownloadVisualState nextState = active ? BrowserDownloadVisualState.Downloading : BrowserDownloadVisualState.Idle;
                bool changed = (m.HasActiveDownload != active) ||
                               (m.DownloadState != nextState) ||
                               (Math.Abs(m.DownloadProgress - progress) >= 0.01) ||
                               (m.ActiveDownloadCount != count);
                m.HasActiveDownload = active;
                m.DownloadState = nextState;
                m.DownloadProgress = active ? progress : -1.0;
                m.ActiveDownloadCount = active ? Math.Max(1, count) : 0;
                if (changed) snap = CloneMetrics(m);
            }
            if (snap != null) RaiseMetricsChanged(appId, snap);
        }

        private BrowserAppMetrics GetOrCreate(string appId)
        {
            BrowserAppMetrics m;
            if (!_metrics.TryGetValue(appId, out m) || m == null)
            {
                m = new BrowserAppMetrics();
                _metrics[appId] = m;
            }
            return m;
        }

        private static BrowserAppMetrics CloneMetrics(BrowserAppMetrics m)
        {
            BrowserAppMetrics c = new BrowserAppMetrics();
            c.HasActiveDownload = m.HasActiveDownload;
            c.DownloadState = m.DownloadState;
            c.DownloadProgress = m.DownloadProgress;
            c.ActiveDownloadCount = m.ActiveDownloadCount;
            c.UnreadCount = m.UnreadCount;
            c.IsPlayingAudio = m.IsPlayingAudio;
            return c;
        }

        private void StartBridgeListener()
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(BridgePrefix);
                _listener.Start();
                Logger.Info("BrowserMonitorService HTTP bridge listening at " + BridgePrefix);
                Task.Factory.StartNew(ListenLoop, TaskCreationOptions.LongRunning);
            }
            catch (Exception ex)
            {
                Logger.Info("BrowserMonitorService HTTP bridge unavailable (falling back to zero-config native mode): " + ex.Message);
                _listener = null;
            }
        }

        private void ListenLoop()
        {
            while (!_disposed && _listener != null && _listener.IsListening)
            {
                HttpListenerContext ctx = null;
                try
                {
                    ctx = _listener.GetContext();
                    HandleBridgeRequest(ctx);
                }
                catch
                {
                    if (_disposed) break;
                }
            }
        }

        private void HandleBridgeRequest(HttpListenerContext ctx)
        {
            if (ctx == null) return;
            HttpListenerResponse resp = ctx.Response;
            try
            {
                resp.Headers.Add("Access-Control-Allow-Origin", "*");
                resp.Headers.Add("Access-Control-Allow-Methods", "POST, GET, OPTIONS");
                resp.Headers.Add("Access-Control-Allow-Headers", "Content-Type");

                if (string.Equals(ctx.Request.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    resp.StatusCode = 204;
                    resp.Close();
                    return;
                }

                if (ctx.Request.Url != null &&
                    ctx.Request.Url.AbsolutePath.StartsWith("/ping", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] ok = Encoding.UTF8.GetBytes("{\"ok\":true,\"version\":\"" + ConfigStore.AppVersion + "\"}");
                    resp.ContentType = "application/json";
                    resp.OutputStream.Write(ok, 0, ok.Length);
                    resp.Close();
                    return;
                }

                if (string.Equals(ctx.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    if (ctx.Request.Url != null &&
                        ctx.Request.Url.AbsolutePath.StartsWith("/open", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream st = ctx.Request.InputStream)
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(OpenUrlPayload));
                            OpenUrlPayload op = ser.ReadObject(st) as OpenUrlPayload;
                            if (op != null && !string.IsNullOrEmpty(op.Url))
                            {
                                Action<string> openH = ExternalOpenRequested;
                                if (openH != null) openH(op.Url);
                            }
                        }
                        byte[] openAck = Encoding.UTF8.GetBytes("{\"ok\":true}");
                        resp.ContentType = "application/json";
                        resp.OutputStream.Write(openAck, 0, openAck.Length);
                        resp.Close();
                        return;
                    }

                    using (Stream st = ctx.Request.InputStream)
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(BridgePayload));
                        BridgePayload p = ser.ReadObject(st) as BridgePayload;
                        if (p != null) ApplyBridgePayload(p);
                    }
                    byte[] ack = Encoding.UTF8.GetBytes("{\"ok\":true}");
                    resp.ContentType = "application/json";
                    resp.OutputStream.Write(ack, 0, ack.Length);
                    resp.Close();
                    return;
                }

                resp.StatusCode = 404;
                resp.Close();
            }
            catch
            {
                try { resp.StatusCode = 400; resp.Close(); } catch { }
            }
        }

        private void ApplyBridgePayload(BridgePayload p)
        {
            if (_disposed || p == null) return;
            _lastBridgePushUtc = DateTime.UtcNow;

            ManagedAppState browserApp = FindMatchingBrowserApp(p.Browser);
            if (browserApp == null || browserApp.Config == null) return;
            string appId = browserApp.Config.Id;

            BrowserAppMetrics snap = null;
            lock (_lock)
            {
                BrowserAppMetrics m = GetOrCreate(appId);
                bool wasDownloading = m.HasActiveDownload || m.DownloadState == BrowserDownloadVisualState.Downloading;
                bool viewing = (_isAppBeingViewed != null && _isAppBeingViewed(appId));

                bool activeDl = p.ActiveDownloads > 0;
                double prog = activeDl ? Math.Max(-1.0, Math.Min(1.0, p.Progress)) : -1.0;

                BrowserDownloadVisualState nextState = m.DownloadState;
                if (activeDl)
                {
                    nextState = BrowserDownloadVisualState.Downloading;
                }
                else if (!string.IsNullOrEmpty(p.CompletedDownloadFile) || wasDownloading)
                {
                    nextState = viewing ? BrowserDownloadVisualState.Idle : BrowserDownloadVisualState.Completed;
                }

                bool changed = (m.HasActiveDownload != activeDl) ||
                               (m.DownloadState != nextState) ||
                               (m.ActiveDownloadCount != p.ActiveDownloads) ||
                               (Math.Abs(m.DownloadProgress - prog) >= 0.01);

                m.HasActiveDownload = activeDl;
                m.DownloadState = nextState;
                m.ActiveDownloadCount = p.ActiveDownloads;
                m.DownloadProgress = prog;

                if (IsAutoDoNotDisturb(appId))
                {
                    if (m.UnreadCount > 0)
                    {
                        m.UnreadCount = 0;
                        changed = true;
                    }
                }
                else if (p.UnreadCount > m.UnreadCount && !viewing)
                {
                    m.UnreadCount = p.UnreadCount;
                    changed = true;
                }
                else if (p.UnreadCount == 0 && m.UnreadCount > 0)
                {
                    m.UnreadCount = 0;
                    changed = true;
                }

                if (p.IsAudible && browserApp.IsRunning && !browserApp.Config.IsMuted)
                {
                    _lastAudioActiveUtc[appId] = DateTime.UtcNow;
                    if (!m.IsPlayingAudio)
                    {
                        m.IsPlayingAudio = true;
                        changed = true;
                    }
                }

                if (changed) snap = CloneMetrics(m);
            }

            if (snap != null) RaiseMetricsChanged(appId, snap);

            if (!string.IsNullOrEmpty(p.ProtocolUrl))
            {
                Action<string, string> protoH = BrowserProtocolObserved;
                if (protoH != null) protoH(appId, p.ProtocolUrl);
            }
            if (!string.IsNullOrEmpty(p.ActiveUrl) || !string.IsNullOrEmpty(p.ActiveTitle))
            {
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(p.ActiveUrl)) _lastActiveUrlByApp[appId] = p.ActiveUrl;
                    if (!string.IsNullOrEmpty(p.ActiveTitle)) _lastActiveTitleByApp[appId] = p.ActiveTitle;
                }
                Action<string, string, string, bool> navH = BrowserNavigationObserved;
                if (navH != null) navH(appId, p.ActiveUrl ?? string.Empty, p.ActiveTitle ?? string.Empty, p.TabCreated);
            }
        }

        public bool GetLastActiveTabInfo(string appId, out string url, out string title)
        {
            url = string.Empty;
            title = string.Empty;
            if (string.IsNullOrEmpty(appId)) return false;
            lock (_lock)
            {
                _lastActiveUrlByApp.TryGetValue(appId, out url);
                _lastActiveTitleByApp.TryGetValue(appId, out title);
            }
            return !string.IsNullOrEmpty(url);
        }

        private ManagedAppState FindMatchingBrowserApp(string browserHint)
        {
            if (_getApps == null) return null;
            List<ManagedAppState> apps = _getApps();
            if (apps == null) return null;

            string h = (browserHint ?? string.Empty).ToLowerInvariant();
            ManagedAppState fallback = null;
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !AppStatusRegistry.IsChromiumBrowserApp(st.Config)) continue;
                if (fallback == null) fallback = st;
                string pn = (st.Config.ProcessName ?? string.Empty).ToLowerInvariant();
                if (!string.IsNullOrEmpty(h) && (pn.IndexOf(h) >= 0 || h.IndexOf(pn) >= 0))
                    return st;
            }
            return fallback;
        }

        private void PollTick(object state)
        {
            if (_disposed || _getApps == null) return;
            if (Interlocked.CompareExchange(ref _pollBusy, 1, 0) != 0) return;
            try
            {
                List<ManagedAppState> apps = _getApps();
                if (apps == null || apps.Count == 0) return;

                DateTime nowUtc = DateTime.UtcNow;
                bool bridgeFresh = (nowUtc - _lastBridgePushUtc).TotalSeconds < 4.0;
                bool runSlowPoll = !bridgeFresh && (nowUtc - _lastSlowPollUtc).TotalMilliseconds >= 1450.0;

                int crCount = 0;
                double estProgress = -1.0;
                if (runSlowPoll)
                {
                    _lastSlowPollUtc = nowUtc;
                    ScanDownloadsDirectory(out crCount, out estProgress);
                }

                List<ManagedAppState> runningChromium = new List<ManagedAppState>();
                for (int i = 0; i < apps.Count; i++)
                {
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null) continue;
                    if (!AppStatusRegistry.IsChromiumBrowserApp(st.Config)) continue;

                    if (st.IsRunning)
                    {
                        runningChromium.Add(st);
                    }
                    else
                    {
                        // Clear residual audio/download indicators when browser exits
                        string exitAppId = st.Config.Id;
                        BrowserAppMetrics snapExit = null;
                        lock (_lock)
                        {
                            _lastAudioActiveUtc.Remove(exitAppId);
                            BrowserAppMetrics m;
                            if (_metrics.TryGetValue(exitAppId, out m) && m != null)
                            {
                                if (m.IsPlayingAudio || m.HasActiveDownload || m.DownloadState != BrowserDownloadVisualState.Idle)
                                {
                                    m.IsPlayingAudio = false;
                                    m.HasActiveDownload = false;
                                    m.DownloadState = BrowserDownloadVisualState.Idle;
                                    m.ActiveDownloadCount = 0;
                                    m.DownloadProgress = -1.0;
                                    snapExit = CloneMetrics(m);
                                }
                            }
                        }
                        if (snapExit != null) RaiseMetricsChanged(exitAppId, snapExit);
                    }
                }

                HashSet<string> audibleNow = AudioMuteHelper.DetectAudibleAppIds(runningChromium);

                for (int i = 0; i < runningChromium.Count; i++)
                {
                    ManagedAppState st = runningChromium[i];
                    string appId = st.Config.Id;
                    bool isMuted = st.Config.IsMuted;
                    bool coreAudible = (!isMuted && audibleNow.Contains(appId));

                    BrowserAppMetrics snapAudio = null;
                    lock (_lock)
                    {
                        if (isMuted)
                        {
                            _lastAudioActiveUtc.Remove(appId);
                        }
                        else if (coreAudible)
                        {
                            _lastAudioActiveUtc[appId] = nowUtc;
                        }

                        DateTime lastAud;
                        bool holdActive = !isMuted &&
                                          _lastAudioActiveUtc.TryGetValue(appId, out lastAud) &&
                                          (nowUtc - lastAud).TotalSeconds <= AudioHoldSeconds;

                        BrowserAppMetrics m = GetOrCreate(appId);
                        if (m.IsPlayingAudio != holdActive)
                        {
                            m.IsPlayingAudio = holdActive;
                            snapAudio = CloneMetrics(m);
                        }
                    }
                    if (snapAudio != null) RaiseMetricsChanged(appId, snapAudio);

                    if (runSlowPoll)
                    {
                        BrowserAppMetrics snapDl = null;
                        lock (_lock)
                        {
                            BrowserAppMetrics m = GetOrCreate(appId);
                            bool wasDownloading = m.HasActiveDownload || m.DownloadState == BrowserDownloadVisualState.Downloading;
                            bool viewing = (_isAppBeingViewed != null && _isAppBeingViewed(appId));
                            bool hasDl = crCount > 0;
                            BrowserDownloadVisualState nextState = m.DownloadState;
                            if (hasDl)
                            {
                                nextState = BrowserDownloadVisualState.Downloading;
                            }
                            else if (wasDownloading)
                            {
                                nextState = viewing ? BrowserDownloadVisualState.Idle : BrowserDownloadVisualState.Completed;
                            }

                            if (m.HasActiveDownload != hasDl ||
                                m.DownloadState != nextState ||
                                m.ActiveDownloadCount != crCount ||
                                Math.Abs(m.DownloadProgress - estProgress) >= 0.02)
                            {
                                m.HasActiveDownload = hasDl;
                                m.DownloadState = nextState;
                                m.ActiveDownloadCount = crCount;
                                m.DownloadProgress = hasDl ? estProgress : -1.0;
                                snapDl = CloneMetrics(m);
                            }
                        }
                        if (snapDl != null) RaiseMetricsChanged(appId, snapDl);
                    }

                    // Window title unread count detection: e.g. "(3) GitHub - Notifications"
                    if (st.Pane != null && st.Pane.IsValid)
                    {
                        string title = NativeMethods.GetWindowTitleText(st.Pane.ChildHwnd);
                        CheckWindowTitleUnread(appId, title);
                    }
                }

                if (runSlowPoll)
                {
                    // Read-only badge counter sync; never intercepts or suppresses native Windows notifications
                    CheckWindowsNotificationsDb();
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _pollBusy, 0);
            }
        }

        private void ScanDownloadsDirectory(out int activeCount, out double progress)
        {
            activeCount = 0;
            progress = -1.0;
            try
            {
                string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (!Directory.Exists(dlDir)) return;

                string[] crFiles = Directory.GetFiles(dlDir, "*.crdownload", SearchOption.TopDirectoryOnly);
                DateTime now = DateTime.UtcNow;

                if (crFiles != null && crFiles.Length > 0)
                {
                    double sumRatio = 0.0;
                    int ratioCount = 0;

                    for (int i = 0; i < crFiles.Length; i++)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(crFiles[i]);
                            if ((now - fi.LastWriteTimeUtc).TotalMinutes > 10.0) continue;
                            activeCount++;

                            long prev = 0;
                            lock (_lock)
                            {
                                _crdownloadPrevBytes.TryGetValue(crFiles[i], out prev);
                                _crdownloadPrevBytes[crFiles[i]] = fi.Length;
                            }
                            if (fi.Length > prev && prev > 0)
                            {
                                double est = Math.Min(0.95, (fi.Length % (50L * 1024L * 1024L)) / (50.0 * 1024.0 * 1024.0));
                                sumRatio += Math.Max(0.08, est);
                                ratioCount++;
                            }
                        }
                        catch { }
                    }

                    if (ratioCount > 0)
                        progress = sumRatio / ratioCount;
                    else if (activeCount > 0)
                        progress = -1.0;
                }
                else
                {
                    lock (_lock) { _crdownloadPrevBytes.Clear(); }
                }
            }
            catch { }
        }

        private void CheckWindowTitleUnread(string appId, string title)
        {
            if (string.IsNullOrEmpty(title)) return;
            Match m = TitleUnreadRegex.Match(title.Trim());
            int count = 0;
            if (m.Success)
            {
                int.TryParse(m.Groups[1].Value, out count);
            }

            if (count == 0)
            {
                bool shouldClear = false;
                BrowserAppMetrics snap = null;
                lock (_lock)
                {
                    int prev;
                    _lastTitleUnread.TryGetValue(appId, out prev);
                    _lastTitleUnread[appId] = 0;
                    BrowserAppMetrics cur;
                    if (prev > 0 && _metrics.TryGetValue(appId, out cur) && cur != null && cur.UnreadCount > 0)
                    {
                        cur.UnreadCount = 0;
                        snap = CloneMetrics(cur);
                        shouldClear = true;
                    }
                }
                if (shouldClear && snap != null) RaiseMetricsChanged(appId, snap);
                return;
            }

            if (IsAutoDoNotDisturb(appId))
            {
                BrowserAppMetrics snapClear = null;
                lock (_lock)
                {
                    _lastTitleUnread[appId] = count;
                    BrowserAppMetrics cur;
                    if (_metrics.TryGetValue(appId, out cur) && cur != null && cur.UnreadCount > 0)
                    {
                        cur.UnreadCount = 0;
                        snapClear = CloneMetrics(cur);
                    }
                }
                if (snapClear != null) RaiseMetricsChanged(appId, snapClear);
                return;
            }

            bool viewing = (_isAppBeingViewed != null && _isAppBeingViewed(appId));
            if (viewing)
            {
                lock (_lock) { _lastTitleUnread[appId] = count; }
                return;
            }

            BrowserAppMetrics snapUp = null;
            lock (_lock)
            {
                int prev = 0;
                _lastTitleUnread.TryGetValue(appId, out prev);
                if (count > prev)
                {
                    _lastTitleUnread[appId] = count;
                    BrowserAppMetrics cur = GetOrCreate(appId);
                    cur.UnreadCount = count;
                    snapUp = CloneMetrics(cur);
                }
            }

            if (snapUp != null) RaiseMetricsChanged(appId, snapUp);
        }

        private void CheckWindowsNotificationsDb()
        {
            try
            {
                string dbPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\Notifications\wpndatabase.db");
                if (!File.Exists(dbPath)) return;
                FileInfo fi = new FileInfo(dbPath);
                if (fi.LastWriteTimeUtc == _lastWpnWriteUtc && fi.Length == _lastWpnLen) return;
                bool firstScan = (_lastWpnLen < 0);
                _lastWpnWriteUtc = fi.LastWriteTimeUtc;
                _lastWpnLen = fi.Length;
                if (firstScan) return;

                // Read-only tail scan on a temporary copy to update sidebar unread badge count without locking WPN
                string tmp = Path.Combine(Path.GetTempPath(), "gc_wpn_snap_" + Guid.NewGuid().ToString("N") + ".db");
                try
                {
                    File.Copy(dbPath, tmp, true);
                    byte[] raw;
                    using (FileStream fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        long start = Math.Max(0, fs.Length - 262144);
                        int len = (int)(fs.Length - start);
                        fs.Seek(start, SeekOrigin.Begin);
                        raw = new byte[len];
                        fs.Read(raw, 0, len);
                    }
                    string txt = Encoding.UTF8.GetString(raw);
                    int toastHits = CountOccurrences(txt, "<toast");
                    if (toastHits > _lastWpnToastCount && _lastWpnToastCount > 0)
                    {
                        if (txt.IndexOf("chrome", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            txt.IndexOf("msedge", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            ManagedAppState br = FindMatchingBrowserApp(txt.IndexOf("msedge", StringComparison.OrdinalIgnoreCase) >= 0 ? "msedge" : "chrome");
                            if (br != null && br.Config != null && !IsAutoDoNotDisturb(br.Config.Id) && (_isAppBeingViewed == null || !_isAppBeingViewed(br.Config.Id)))
                            {
                                BrowserAppMetrics snap = null;
                                lock (_lock)
                                {
                                    BrowserAppMetrics m = GetOrCreate(br.Config.Id);
                                    m.UnreadCount = Math.Max(1, m.UnreadCount + 1);
                                    snap = CloneMetrics(m);
                                }
                                RaiseMetricsChanged(br.Config.Id, snap);
                            }
                        }
                    }
                    _lastWpnToastCount = toastHits;
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
            catch { }
        }

        private static int CountOccurrences(string text, string needle)
        {
            int count = 0;
            int idx = 0;
            while ((idx = text.IndexOf(needle, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                count++;
                idx += needle.Length;
            }
            return count;
        }

        private void RaiseMetricsChanged(string appId, BrowserAppMetrics m)
        {
            Action<string, BrowserAppMetrics> h = MetricsChanged;
            if (h != null) h(appId, m);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_pollTimer != null)
            {
                try { _pollTimer.Dispose(); } catch { }
                _pollTimer = null;
            }
            if (_cts != null)
            {
                try { _cts.Cancel(); _cts.Dispose(); } catch { }
                _cts = null;
            }
            if (_listener != null)
            {
                try { _listener.Stop(); _listener.Close(); } catch { }
                _listener = null;
            }
        }
    }
}
