// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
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
    public class BrowserNotificationInfo
    {
        public string AppId { get; set; }
        public string SiteName { get; set; }
        public string PageTitle { get; set; }
        public string Domain { get; set; }
        public string FaviconUrl { get; set; }
        public string FaviconLocalPath { get; set; }
        public int UnreadCount { get; set; }
        public DateTime TimestampUtc { get; set; }
    }

    public class BrowserAppMetrics
    {
        public bool HasActiveDownload { get; set; }
        public double DownloadProgress { get; set; } // 0..1 or -1 indeterminate
        public int ActiveDownloadCount { get; set; }
        public int UnreadCount { get; set; }
        public BrowserNotificationInfo LatestNotification { get; set; }

        public BrowserAppMetrics()
        {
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
        private readonly HashSet<string> _activeCrdownloadFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _faviconCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private Timer _pollTimer;
        private HttpListener _listener;
        private CancellationTokenSource _cts;
        private DateTime _lastBridgePushUtc = DateTime.MinValue;
        private bool _disposed;

        private DateTime _lastWpnWriteUtc = DateTime.MinValue;
        private long _lastWpnLen = -1;
        private int _lastWpnToastCount;

        private static readonly Regex TitleUnreadRegex = new Regex(@"^\((\d+)\)\s*(.+)$", RegexOptions.Compiled);
        private static readonly Regex UrlHostRegex = new Regex(@"https?://([a-zA-Z0-9\.\-]+)", RegexOptions.Compiled);

        public event Action<string, BrowserAppMetrics> MetricsChanged;
        public event Action<BrowserNotificationInfo> NewNotificationReceived;
        public event Action<string, string> DownloadCompleted;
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
            _pollTimer = new Timer(PollTick, null, 1200, 1500);
            StartBridgeListener();
        }

        public BrowserAppMetrics GetMetrics(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return new BrowserAppMetrics();
            lock (_lock)
            {
                BrowserAppMetrics m;
                if (_metrics.TryGetValue(appId, out m) && m != null)
                {
                    BrowserAppMetrics copy = new BrowserAppMetrics();
                    copy.HasActiveDownload = m.HasActiveDownload;
                    copy.DownloadProgress = m.DownloadProgress;
                    copy.ActiveDownloadCount = m.ActiveDownloadCount;
                    copy.UnreadCount = m.UnreadCount;
                    copy.LatestNotification = m.LatestNotification;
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
                bool changed = (m.HasActiveDownload != active) ||
                               (Math.Abs(m.DownloadProgress - progress) >= 0.01) ||
                               (m.ActiveDownloadCount != count);
                m.HasActiveDownload = active;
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
            c.DownloadProgress = m.DownloadProgress;
            c.ActiveDownloadCount = m.ActiveDownloadCount;
            c.UnreadCount = m.UnreadCount;
            c.LatestNotification = m.LatestNotification;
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
            BrowserNotificationInfo toastInfo = null;
            lock (_lock)
            {
                BrowserAppMetrics m = GetOrCreate(appId);
                bool activeDl = p.ActiveDownloads > 0;
                double prog = activeDl ? Math.Max(-1.0, Math.Min(1.0, p.Progress)) : -1.0;

                bool changed = (m.HasActiveDownload != activeDl) ||
                               (m.ActiveDownloadCount != p.ActiveDownloads) ||
                               (Math.Abs(m.DownloadProgress - prog) >= 0.01);

                m.HasActiveDownload = activeDl;
                m.ActiveDownloadCount = p.ActiveDownloads;
                m.DownloadProgress = prog;

                bool viewing = (_isAppBeingViewed != null && _isAppBeingViewed(appId));
                if (p.UnreadCount > m.UnreadCount && !viewing)
                {
                    int delta = p.UnreadCount - m.UnreadCount;
                    m.UnreadCount = p.UnreadCount;
                    changed = true;

                    toastInfo = new BrowserNotificationInfo();
                    toastInfo.AppId = appId;
                    toastInfo.SiteName = !string.IsNullOrEmpty(p.SiteName) ? p.SiteName : (p.Domain ?? browserApp.Config.Name);
                    toastInfo.PageTitle = p.PageTitle ?? string.Empty;
                    toastInfo.Domain = p.Domain ?? string.Empty;
                    toastInfo.FaviconUrl = p.FaviconUrl ?? string.Empty;
                    toastInfo.UnreadCount = delta;
                    toastInfo.TimestampUtc = DateTime.UtcNow;
                    toastInfo.FaviconLocalPath = TryGetCachedFavicon(toastInfo.Domain, toastInfo.FaviconUrl);
                    m.LatestNotification = toastInfo;
                }
                else if (p.UnreadCount == 0 && m.UnreadCount > 0)
                {
                    m.UnreadCount = 0;
                    changed = true;
                }

                if (changed) snap = CloneMetrics(m);
            }

            if (snap != null) RaiseMetricsChanged(appId, snap);
            if (toastInfo != null) EmitNotificationToast(toastInfo);

            if (!string.IsNullOrEmpty(p.CompletedDownloadFile))
            {
                EmitDownloadCompleted(appId, p.CompletedDownloadFile);
            }

            if (!string.IsNullOrEmpty(p.ProtocolUrl))
            {
                Action<string, string> protoH = BrowserProtocolObserved;
                if (protoH != null) protoH(appId, p.ProtocolUrl);
            }
            if (!string.IsNullOrEmpty(p.ActiveUrl) || !string.IsNullOrEmpty(p.ActiveTitle))
            {
                Action<string, string, string, bool> navH = BrowserNavigationObserved;
                if (navH != null) navH(appId, p.ActiveUrl ?? string.Empty, p.ActiveTitle ?? string.Empty, p.TabCreated);
            }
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
            try
            {
                List<ManagedAppState> apps = _getApps();
                if (apps == null || apps.Count == 0) return;

                // Native zero-config checks run whenever extension bridge hasn't pushed in last 4s
                bool bridgeFresh = (DateTime.UtcNow - _lastBridgePushUtc).TotalSeconds < 4.0;

                int crCount = 0;
                double estProgress = -1.0;
                if (!bridgeFresh)
                {
                    List<string> finishedDownloads;
                    ScanDownloadsDirectory(out crCount, out estProgress, out finishedDownloads);
                    if (finishedDownloads != null && finishedDownloads.Count > 0)
                    {
                        ManagedAppState targetBrowser = FindMatchingBrowserApp(null);
                        if (targetBrowser != null && targetBrowser.Config != null)
                        {
                            for (int k = 0; k < finishedDownloads.Count; k++)
                            {
                                EmitDownloadCompleted(targetBrowser.Config.Id, finishedDownloads[k]);
                            }
                        }
                    }
                }

                for (int i = 0; i < apps.Count; i++)
                {
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null || !st.IsRunning) continue;
                    if (!AppStatusRegistry.IsChromiumBrowserApp(st.Config)) continue;

                    string appId = st.Config.Id;
                    if (!bridgeFresh)
                    {
                        BrowserAppMetrics snapDl = null;
                        lock (_lock)
                        {
                            BrowserAppMetrics m = GetOrCreate(appId);
                            bool hasDl = crCount > 0;
                            if (m.HasActiveDownload != hasDl ||
                                m.ActiveDownloadCount != crCount ||
                                Math.Abs(m.DownloadProgress - estProgress) >= 0.02)
                            {
                                m.HasActiveDownload = hasDl;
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
                        CheckWindowTitleUnread(appId, st.Config.Name, title);
                    }
                }

                if (!bridgeFresh)
                {
                    CheckWindowsNotificationsDb();
                }
            }
            catch { }
        }

        private void ScanDownloadsDirectory(out int activeCount, out double progress, out List<string> finishedFiles)
        {
            activeCount = 0;
            progress = -1.0;
            finishedFiles = null;
            try
            {
                string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (!Directory.Exists(dlDir)) return;

                string[] crFiles = Directory.GetFiles(dlDir, "*.crdownload", SearchOption.TopDirectoryOnly);
                HashSet<string> currentSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                DateTime now = DateTime.UtcNow;

                if (crFiles != null && crFiles.Length > 0)
                {
                    int growing = 0;
                    double sumRatio = 0.0;
                    int ratioCount = 0;

                    for (int i = 0; i < crFiles.Length; i++)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(crFiles[i]);
                            if ((now - fi.LastWriteTimeUtc).TotalMinutes > 10.0) continue;
                            currentSet.Add(crFiles[i]);
                            activeCount++;

                            long prev = 0;
                            lock (_lock)
                            {
                                _crdownloadPrevBytes.TryGetValue(crFiles[i], out prev);
                                _crdownloadPrevBytes[crFiles[i]] = fi.Length;
                            }
                            if (fi.Length > prev && prev > 0)
                            {
                                growing++;
                                // Smoothly pulsing estimate when History DB lacks total_bytes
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

                // Detect completed downloads: previously active *.crdownload that disappeared while target file exists
                List<string> vanished = null;
                lock (_lock)
                {
                    if (_activeCrdownloadFiles.Count > 0)
                    {
                        foreach (string oldPath in _activeCrdownloadFiles)
                        {
                            if (!currentSet.Contains(oldPath))
                            {
                                if (vanished == null) vanished = new List<string>();
                                vanished.Add(oldPath);
                            }
                        }
                    }
                    _activeCrdownloadFiles.Clear();
                    foreach (string cur in currentSet) _activeCrdownloadFiles.Add(cur);
                    if (currentSet.Count == 0) _crdownloadPrevBytes.Clear();
                }

                if (vanished != null)
                {
                    for (int i = 0; i < vanished.Count; i++)
                    {
                        string oldCr = vanished[i];
                        if (oldCr.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase))
                        {
                            string finalPath = oldCr.Substring(0, oldCr.Length - ".crdownload".Length);
                            if (File.Exists(finalPath))
                            {
                                if (finishedFiles == null) finishedFiles = new List<string>();
                                finishedFiles.Add(Path.GetFileName(finalPath));
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void CheckWindowTitleUnread(string appId, string fallbackAppName, string title)
        {
            if (string.IsNullOrEmpty(title)) return;
            Match m = TitleUnreadRegex.Match(title.Trim());
            int count = 0;
            string restTitle = title.Trim();
            if (m.Success)
            {
                int.TryParse(m.Groups[1].Value, out count);
                restTitle = m.Groups[2].Value.Trim();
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

            bool viewing = (_isAppBeingViewed != null && _isAppBeingViewed(appId));
            if (viewing)
            {
                lock (_lock) { _lastTitleUnread[appId] = count; }
                return;
            }

            BrowserNotificationInfo toast = null;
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

                    string siteName = ExtractSiteName(restTitle, fallbackAppName);
                    toast = new BrowserNotificationInfo();
                    toast.AppId = appId;
                    toast.SiteName = siteName;
                    toast.PageTitle = restTitle;
                    toast.Domain = GuessDomainFromSite(siteName);
                    toast.UnreadCount = count - prev;
                    toast.TimestampUtc = DateTime.UtcNow;
                    toast.FaviconLocalPath = TryGetCachedFavicon(toast.Domain, null);
                    cur.LatestNotification = toast;
                    snapUp = CloneMetrics(cur);
                }
            }

            if (snapUp != null) RaiseMetricsChanged(appId, snapUp);
            if (toast != null) EmitNotificationToast(toast);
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

                // Read-only tail scan on a temporary copy to detect browser toast XML payload without locking WPN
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
                            Match um = UrlHostRegex.Match(txt);
                            string dom = um.Success ? um.Groups[1].Value : string.Empty;
                            ManagedAppState br = FindMatchingBrowserApp(txt.IndexOf("msedge", StringComparison.OrdinalIgnoreCase) >= 0 ? "msedge" : "chrome");
                            if (br != null && br.Config != null && (_isAppBeingViewed == null || !_isAppBeingViewed(br.Config.Id)))
                            {
                                BrowserNotificationInfo info = new BrowserNotificationInfo();
                                info.AppId = br.Config.Id;
                                info.Domain = dom;
                                info.SiteName = !string.IsNullOrEmpty(dom) ? dom : br.Config.Name;
                                info.PageTitle = br.Config.Name;
                                info.UnreadCount = 1;
                                info.TimestampUtc = DateTime.UtcNow;
                                info.FaviconLocalPath = TryGetCachedFavicon(dom, null);
                                lock (_lock)
                                {
                                    BrowserAppMetrics m = GetOrCreate(br.Config.Id);
                                    m.UnreadCount = Math.Max(1, m.UnreadCount + 1);
                                    m.LatestNotification = info;
                                }
                                RaiseMetricsChanged(br.Config.Id, GetMetrics(br.Config.Id));
                                EmitNotificationToast(info);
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

        private static string ExtractSiteName(string title, string fallback)
        {
            if (string.IsNullOrEmpty(title)) return fallback ?? string.Empty;
            string[] seps = new string[] { " - ", " — ", " | ", " · " };
            for (int i = 0; i < seps.Length; i++)
            {
                int idx = title.LastIndexOf(seps[i], StringComparison.Ordinal);
                if (idx > 0 && idx + seps[i].Length < title.Length)
                {
                    string tail = title.Substring(idx + seps[i].Length).Trim();
                    // Strip trailing "- Google Chrome" / "- Microsoft Edge"
                    if (tail.Equals("Google Chrome", StringComparison.OrdinalIgnoreCase) ||
                        tail.Equals("Microsoft Edge", StringComparison.OrdinalIgnoreCase))
                    {
                        return ExtractSiteName(title.Substring(0, idx).Trim(), fallback);
                    }
                    return tail;
                }
            }
            return title.Length > 28 ? title.Substring(0, 28) + "…" : title;
        }

        private static string GuessDomainFromSite(string siteName)
        {
            if (string.IsNullOrEmpty(siteName)) return string.Empty;
            string s = siteName.ToLowerInvariant();
            if (s.IndexOf("github") >= 0) return "github.com";
            if (s.IndexOf("youtube") >= 0) return "youtube.com";
            if (s.IndexOf("gmail") >= 0) return "mail.google.com";
            if (s.IndexOf("twitter") >= 0 || s == "x") return "x.com";
            if (s.IndexOf("discord") >= 0) return "discord.com";
            if (s.IndexOf("bilibili") >= 0 || s.IndexOf("哔哩") >= 0) return "bilibili.com";
            if (s.IndexOf("zhihu") >= 0 || s.IndexOf("知乎") >= 0) return "zhihu.com";
            if (s.IndexOf("slack") >= 0) return "slack.com";
            if (s.IndexOf("notion") >= 0) return "notion.so";
            if (s.IndexOf("reddit") >= 0) return "reddit.com";
            if (s.IndexOf(".") > 0 && s.IndexOf(" ") < 0) return s;
            return string.Empty;
        }

        private string TryGetCachedFavicon(string domain, string directUrl)
        {
            string key = !string.IsNullOrEmpty(domain) ? domain.ToLowerInvariant() : (directUrl ?? string.Empty);
            if (string.IsNullOrEmpty(key)) return string.Empty;

            lock (_lock)
            {
                string cached;
                if (_faviconCache.TryGetValue(key, out cached) && File.Exists(cached))
                    return cached;
            }

            string safeName = Regex.Replace(key, @"[^a-zA-Z0-9_\-\.]", "_");
            if (safeName.Length > 60) safeName = safeName.Substring(0, 60);
            string localPath = Path.Combine(AppPaths.FaviconsDir, safeName + ".png");
            if (File.Exists(localPath))
            {
                lock (_lock) { _faviconCache[key] = localPath; }
                return localPath;
            }

            // Download async in background so UI never blocks
            string fetchUrl = !string.IsNullOrEmpty(directUrl)
                ? directUrl
                : (!string.IsNullOrEmpty(domain) ? "https://www.google.com/s2/favicons?sz=64&domain=" + Uri.EscapeDataString(domain) : string.Empty);
            if (!string.IsNullOrEmpty(fetchUrl))
            {
                Task.Factory.StartNew(delegate()
                {
                    try
                    {
                        UpdateService.EnableTls12();
                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers.Add("User-Agent", "GravityCore/" + ConfigStore.AppVersion);
                            wc.DownloadFile(fetchUrl, localPath);
                        }
                        if (File.Exists(localPath) && new FileInfo(localPath).Length > 64)
                        {
                            lock (_lock) { _faviconCache[key] = localPath; }
                        }
                    }
                    catch { }
                });
            }
            return string.Empty;
        }

        private void EmitNotificationToast(BrowserNotificationInfo info)
        {
            if (_disposed || info == null) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.DoNotDisturb) return;

            Action<BrowserNotificationInfo> h = NewNotificationReceived;
            if (h != null) h(info);
        }

        private void EmitDownloadCompleted(string appId, string fileName)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.DoNotDisturb) return;

            Action<string, string> h = DownloadCompleted;
            if (h != null) h(appId, fileName ?? string.Empty);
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
