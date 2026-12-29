// GravityCore v1.3.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WindowDockHub
{
    public enum AgentWeChatConnectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Connected = 2,
        WaitingService = 3,
        AuthError = 4
    }

    public class StagedChatMessage
    {
        public long TimestampTicksLocal { get; set; }
        public string Hash { get; set; }
        public string Sender { get; set; }
        public string Text { get; set; }
    }

    public class StagedFileRecord
    {
        public long TimestampTicksLocal { get; set; }
        public string Category { get; set; } // "images" or "files"
        public string Sha256 { get; set; }
        public string LogicalKey { get; set; }
        public string StoredRelativePath { get; set; }
        public string OriginalFileName { get; set; }
        public long SizeBytes { get; set; }
    }

    public class AgentWeChatPreviewMessage
    {
        public string Id { get; set; }
        public DateTime TimestampLocal { get; set; }
        public string Sender { get; set; }
        public string Body { get; set; }
        public bool IsOutgoing { get; set; }
    }

    public class AgentWeChatGroupInfo
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Kind { get; set; } // "group" or "direct"
        public int UnreadCount { get; set; }

        public override string ToString()
        {
            string tag = string.Equals(Kind, "direct", StringComparison.OrdinalIgnoreCase) ? "[私聊] " : "[群聊] ";
            if (string.IsNullOrEmpty(DisplayName)) return tag + (Id ?? string.Empty);
            if (string.IsNullOrEmpty(Id) || string.Equals(DisplayName, Id, StringComparison.OrdinalIgnoreCase))
                return tag + DisplayName;
            return tag + DisplayName + " (" + Id + ")";
        }
    }

    public class AgentWeChatTestResult
    {
        public bool Success { get; set; }
        public string AccountId { get; set; }
        public string ResolvedBaseUrl { get; set; }
        public bool UsedLocalToken { get; set; }
        public string ErrorMessage { get; set; }
        public List<AgentWeChatGroupInfo> Groups { get; set; }

        public AgentWeChatTestResult()
        {
            Groups = new List<AgentWeChatGroupInfo>();
        }
    }

    public class AgentWeChatStatusSnapshot
    {
        public AgentWeChatConnectionState State { get; set; }
        public string AccountId { get; set; }
        public string Message { get; set; }
        public DateTime LastEventLocal { get; set; }
    }

    public class AgentWeChatQuickStatus
    {
        public bool ServiceOnline { get; set; }
        public bool HasToken { get; set; }
        public int AccountCount { get; set; }
        public string SignedInAccountId { get; set; }
        public string StatusSummary { get; set; }
    }

    public class AgentWeChatLoginSession
    {
        public bool Success { get; set; }
        public string AccountId { get; set; }
        public string OperationId { get; set; }
        public string State { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class AgentWeChatLoginPollResult
    {
        public string State { get; set; }
        public byte[] QrPngBytes { get; set; }
        public string AccountId { get; set; }
        public string ErrorMessage { get; set; }
        public bool IsTerminal { get; set; }
        public bool Succeeded { get; set; }
    }

    public class AgentWeChatClient : IDisposable
    {
        // ============================================================
        // Centralized agent-wechat v4.18.0 HTTP / SSE API endpoints
        // ============================================================
        public const string DefaultBaseUrl = "http://127.0.0.1:6174";
        private const string RouteHealth = "/health";
        private const string RouteAccounts = "/v1/accounts";
        private const int MaxFingerprintsPerApp = 4000;
        private const int MaxMediaPollSeconds = 25;

        private static readonly int[] ReconnectBackoffSeconds = new int[] { 5, 15, 30 };

        private class TargetSubscription
        {
            public string AppId;
            public string WindowName;
            public string TargetGroupId;
            public string TargetGroupName;
        }

        private class AppDedupCache
        {
            public readonly object SyncRoot = new object();
            public readonly HashSet<string> MessageKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly Queue<string> MessageOrder = new Queue<string>();
            public readonly HashSet<string> DownloadedMediaKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> FileSha256s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public DateTime LastActivityLocal = DateTime.MinValue;
            public bool Loaded;
        }

        private readonly Func<DockConfig> _getConfig;
        private readonly object _stateLock = new object();
        private readonly Dictionary<string, AppDedupCache> _dedupCaches = new Dictionary<string, AppDedupCache>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _senderNameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _groupNameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private CancellationTokenSource _loopCts;
        private Task _loopTask;
        private string _activeSignature = string.Empty;
        private string _lastCursor = string.Empty;
        private string _resolvedAccountId = string.Empty;
        private AgentWeChatConnectionState _connState = AgentWeChatConnectionState.Disconnected;
        private string _connMessage = string.Empty;
        private DateTime _lastEventLocal = DateTime.MinValue;
        private DateTime _lastGroupRefreshUtc = DateTime.MinValue;
        private bool _disposed;

        public event Action<string, string> MessageCaptured; // (appId, summary)
        public event Action<string, AgentWeChatPreviewMessage> LiveMessageReceived;
        public event Action<AgentWeChatStatusSnapshot> ConnectionStateChanged;
        public event Action<string, string> ErrorOccurred; // (appIdOrGlobal, err)
        public event Action<string> Recovered; // (appIdOrGlobal)

        public AgentWeChatClient(Func<DockConfig> getConfig)
        {
            _getConfig = getConfig;
        }

        public AgentWeChatStatusSnapshot GetStatusSnapshot()
        {
            lock (_stateLock)
            {
                AgentWeChatStatusSnapshot snap = new AgentWeChatStatusSnapshot();
                snap.State = _connState;
                snap.AccountId = _resolvedAccountId ?? string.Empty;
                snap.Message = _connMessage ?? string.Empty;
                snap.LastEventLocal = _lastEventLocal;
                return snap;
            }
        }

        public DateTime GetLastActivityLocal(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return DateTime.MinValue;
            lock (_stateLock)
            {
                AppDedupCache cache;
                if (_dedupCaches.TryGetValue(appId, out cache))
                {
                    return cache.LastActivityLocal;
                }
            }
            return DateTime.MinValue;
        }

        public bool IsConnected
        {
            get
            {
                lock (_stateLock)
                {
                    return _connState == AgentWeChatConnectionState.Connected;
                }
            }
        }

        public void SyncWithConfig()
        {
            if (_disposed) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            List<TargetSubscription> subs = BuildSubscriptions(cfg);
            bool shouldRun = cfg != null && cfg.ChatCollectionFeatureEnabled && subs.Count > 0;

            string baseUrl = NormalizeBaseUrl(cfg != null ? cfg.AgentWeChatBaseUrl : string.Empty);
            string wsOverride = cfg != null ? (cfg.AgentWeChatWsUrl ?? string.Empty).Trim() : string.Empty;
            string token = cfg != null ? (cfg.AgentWeChatApiToken ?? string.Empty).Trim() : string.Empty;
            string acctHint = cfg != null ? (cfg.AgentWeChatAccountId ?? string.Empty).Trim() : string.Empty;
            string sig = shouldRun ? (baseUrl + "|" + wsOverride + "|" + ComputeSha256Hex(token) + "|" + acctHint) : string.Empty;

            CancellationTokenSource oldCts = null;
            bool needStart = false;

            lock (_stateLock)
            {
                if (!shouldRun)
                {
                    if (_loopCts != null)
                    {
                        oldCts = _loopCts;
                        _loopCts = null;
                        _loopTask = null;
                        _activeSignature = string.Empty;
                        _connState = AgentWeChatConnectionState.Disconnected;
                        _connMessage = string.Empty;
                    }
                }
                else if (_loopCts == null || !string.Equals(_activeSignature, sig, StringComparison.Ordinal))
                {
                    oldCts = _loopCts;
                    _loopCts = new CancellationTokenSource();
                    _activeSignature = sig;
                    _lastCursor = string.Empty;
                    needStart = true;
                }
            }

            if (oldCts != null)
            {
                try { oldCts.Cancel(); oldCts.Dispose(); } catch { }
            }

            if (!shouldRun)
            {
                RaiseConnectionState(AgentWeChatConnectionState.Disconnected, string.Empty, string.Empty);
                return;
            }

            if (needStart)
            {
                CancellationToken ct;
                lock (_stateLock)
                {
                    if (_loopCts == null || _disposed) return;
                    ct = _loopCts.Token;
                    _loopTask = Task.Factory.StartNew(delegate()
                    {
                        RunEventLoop(baseUrl, wsOverride, token, acctHint, ct);
                    }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                }
            }
        }

        private List<TargetSubscription> BuildSubscriptions(DockConfig cfg)
        {
            List<TargetSubscription> list = new List<TargetSubscription>();
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || cfg.Apps == null) return list;

            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppItemConfig app = cfg.Apps[i];
                if (app == null || app.ChatCollector == null || !app.ChatCollector.Enabled) continue;
                string gid = (app.ChatCollector.AgentWeChatTargetGroupId ?? string.Empty).Trim();
                string gname = (app.ChatCollector.AgentWeChatTargetGroupName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(gid) && string.IsNullOrEmpty(gname)) continue;

                TargetSubscription s = new TargetSubscription();
                s.AppId = app.Id;
                s.WindowName = string.IsNullOrEmpty(app.Name) ? app.ProcessName : app.Name;
                s.TargetGroupId = gid;
                s.TargetGroupName = gname;
                list.Add(s);
            }
            return list;
        }

        private void RunEventLoop(string baseUrl, string streamUrlOverride, string configuredToken, string accountIdHint, CancellationToken ct)
        {
            int backoffIdx = 0;
            bool wasInError = false;

            while (!ct.IsCancellationRequested && !_disposed)
            {
                DateTime connectedAtUtc = DateTime.MinValue;
                try
                {
                    SetState(AgentWeChatConnectionState.Connecting, string.Empty, "正在连接 agent-wechat…");

                    bool usedLocal;
                    string token = ResolveApiToken(configuredToken, out usedLocal);
                    if (string.IsNullOrEmpty(token))
                    {
                        SetState(AgentWeChatConnectionState.AuthError, string.Empty, "未找到 agent-wechat API Token，请在设置中填写或先启动 wx serve");
                        RaiseError("agent-wechat", "未找到 API Token");
                        wasInError = true;
                        WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                        if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
                        continue;
                    }

                    using (HttpClient apiClient = CreateHttpClient(token, TimeSpan.FromSeconds(20)))
                    {
                        // 1. Check /health first (and auto-start local wx.exe daemon if offline on loopback)
                        bool healthy = CheckHealth(apiClient, baseUrl, ct);
                        if (!healthy)
                        {
                            string startErr;
                            if (EnsureLocalDaemonRunning(baseUrl, out startErr))
                            {
                                healthy = CheckHealth(apiClient, baseUrl, ct);
                            }
                        }
                        if (!healthy)
                        {
                            SetState(AgentWeChatConnectionState.WaitingService, string.Empty, "等待连接 agent-wechat");
                            if (!wasInError)
                            {
                                wasInError = true;
                                Logger.Info("AgentWeChatClient: service unreachable at " + baseUrl + ", retrying silently.");
                            }
                            WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                            if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
                            continue;
                        }

                        // 2. Resolve account ID
                        string resolveErr;
                        string accountId = ResolveAccountId(apiClient, baseUrl, accountIdHint, ct, out resolveErr);
                        if (string.IsNullOrEmpty(accountId))
                        {
                            bool isAuth = !string.IsNullOrEmpty(resolveErr) &&
                                          (resolveErr.IndexOf("401", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           resolveErr.IndexOf("403", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           resolveErr.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           resolveErr.IndexOf("unauth", StringComparison.OrdinalIgnoreCase) >= 0);
                            SetState(isAuth ? AgentWeChatConnectionState.AuthError : AgentWeChatConnectionState.WaitingService,
                                string.Empty,
                                resolveErr ?? "未获取到已登录微信账号");
                            RaiseError("agent-wechat", resolveErr ?? "未获取到已登录微信账号");
                            wasInError = true;
                            WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                            if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
                            continue;
                        }

                        lock (_stateLock)
                        {
                            _resolvedAccountId = accountId;
                        }

                        // 3. Refresh group name map for name-based matching
                        RefreshGroupCacheQuietly(apiClient, baseUrl, accountId, ct);

                        // 4. Connect to SSE event stream
                        string cursorToUse;
                        lock (_stateLock) { cursorToUse = _lastCursor; }
                        string streamUrl = BuildStreamUrl(baseUrl, streamUrlOverride, accountId, cursorToUse);

                        using (HttpClient sseClient = CreateHttpClient(token, TimeSpan.FromMilliseconds(Timeout.Infinite)))
                        {
                            sseClient.DefaultRequestHeaders.Accept.Clear();
                            sseClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

                            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, streamUrl);
                            using (HttpResponseMessage resp = sseClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult())
                            {
                                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                                {
                                    SetState(AgentWeChatConnectionState.AuthError, accountId, "agent-wechat 鉴权失败，请检查 Token");
                                    RaiseError("agent-wechat", "HTTP " + (int)resp.StatusCode + " 鉴权失败");
                                    wasInError = true;
                                    WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                                    if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
                                    continue;
                                }

                                if ((resp.StatusCode == HttpStatusCode.BadRequest || resp.StatusCode == HttpStatusCode.Gone) && !string.IsNullOrEmpty(cursorToUse))
                                {
                                    // Cursor expired -> reset to newest immediately
                                    Logger.Info("AgentWeChatClient: SSE cursor expired (" + (int)resp.StatusCode + "), resetting to newest=true.");
                                    lock (_stateLock) { _lastCursor = string.Empty; }
                                    continue;
                                }

                                if (!resp.IsSuccessStatusCode)
                                {
                                    string err = "事件流连接失败: HTTP " + (int)resp.StatusCode;
                                    SetState(AgentWeChatConnectionState.WaitingService, accountId, err);
                                    RaiseError("agent-wechat", err);
                                    wasInError = true;
                                    WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                                    if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
                                    continue;
                                }

                                connectedAtUtc = DateTime.UtcNow;
                                SetState(AgentWeChatConnectionState.Connected, accountId, "已连接");
                                if (wasInError)
                                {
                                    wasInError = false;
                                    RaiseRecovered("agent-wechat");
                                }
                                Logger.Info("AgentWeChatClient: SSE stream connected -> " + streamUrl);

                                using (Stream stream = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                                {
                                    string currentEvent = string.Empty;
                                    StringBuilder dataBuf = new StringBuilder();
                                    string currentId = string.Empty;

                                    while (!ct.IsCancellationRequested && !_disposed)
                                    {
                                        string line = reader.ReadLine();
                                        if (line == null) break;

                                        if (line.Length == 0)
                                        {
                                            if (dataBuf.Length > 0)
                                            {
                                                string payload = dataBuf.ToString();
                                                dataBuf.Length = 0;
                                                HandleSseFrame(apiClient, baseUrl, accountId, currentEvent, currentId, payload, ct);
                                            }
                                            currentEvent = string.Empty;
                                            currentId = string.Empty;
                                            continue;
                                        }

                                        if (line.StartsWith(":", StringComparison.Ordinal))
                                        {
                                            // Keep-alive comment
                                            continue;
                                        }

                                        if (line.StartsWith("event:", StringComparison.Ordinal))
                                        {
                                            currentEvent = line.Substring(6).Trim();
                                        }
                                        else if (line.StartsWith("id:", StringComparison.Ordinal))
                                        {
                                            currentId = line.Substring(3).Trim();
                                        }
                                        else if (line.StartsWith("data:", StringComparison.Ordinal))
                                        {
                                            string d = line.Substring(5);
                                            if (d.StartsWith(" ", StringComparison.Ordinal)) d = d.Substring(1);
                                            if (dataBuf.Length > 0) dataBuf.Append('\n');
                                            dataBuf.Append(d);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested || _disposed) break;
                }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested || _disposed) break;
                    string msg = ex.Message ?? "连接异常";
                    Logger.Info("AgentWeChatClient loop error: " + msg);
                    SetState(AgentWeChatConnectionState.WaitingService, _resolvedAccountId, "等待连接 agent-wechat");
                    if (!wasInError)
                    {
                        wasInError = true;
                        RaiseError("agent-wechat", msg);
                    }
                }

                if (ct.IsCancellationRequested || _disposed) break;

                if (connectedAtUtc != DateTime.MinValue && (DateTime.UtcNow - connectedAtUtc).TotalSeconds >= 30.0)
                {
                    backoffIdx = 0;
                }

                WaitWithCancel(ReconnectBackoffSeconds[backoffIdx], ct);
                if (backoffIdx < ReconnectBackoffSeconds.Length - 1) backoffIdx++;
            }
        }

        private void HandleSseFrame(
            HttpClient apiClient,
            string baseUrl,
            string accountId,
            string sseEvent,
            string sseId,
            string jsonPayload,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(jsonPayload)) return;

            try
            {
                Dictionary<string, object> root = ParseJsonDict(jsonPayload);
                if (root == null) return;

                string cursor = GetStr(root, "cursor");
                if (string.IsNullOrEmpty(cursor)) cursor = sseId;
                if (!string.IsNullOrEmpty(cursor))
                {
                    lock (_stateLock) { _lastCursor = cursor; }
                }

                string kind = GetStr(root, "kind");
                if (string.IsNullOrEmpty(kind)) kind = sseEvent;
                if (string.IsNullOrEmpty(kind)) return;

                if (string.Equals(kind, "group.updated", StringComparison.OrdinalIgnoreCase))
                {
                    RefreshGroupCacheQuietly(apiClient, baseUrl, accountId, ct);
                    return;
                }

                bool isCommitted = string.Equals(kind, "message.committed", StringComparison.OrdinalIgnoreCase);
                bool isUpdated = string.Equals(kind, "message.updated", StringComparison.OrdinalIgnoreCase);
                if (!isCommitted && !isUpdated) return;

                Dictionary<string, object> data = GetDict(root, "data");
                if (data == null) data = root;

                string messageId = GetStr(data, "messageId");
                if (string.IsNullOrEmpty(messageId)) messageId = GetStr(data, "id");
                string threadId = GetStr(data, "threadId");
                if (string.IsNullOrEmpty(messageId) || string.IsNullOrEmpty(threadId)) return;

                List<TargetSubscription> matched = MatchSubscriptions(threadId);
                if (matched.Count == 0)
                {
                    // Refresh group name cache occasionally if any subscription targets by group name
                    if ((DateTime.UtcNow - _lastGroupRefreshUtc).TotalMinutes >= 2.0)
                    {
                        RefreshGroupCacheQuietly(apiClient, baseUrl, accountId, ct);
                        matched = MatchSubscriptions(threadId);
                    }
                    if (matched.Count == 0) return;
                }

                // Fetch full message detail once and fan out to matched subscriptions
                string msgUrl = string.Format("{0}/v1/accounts/{1}/messages/{2}",
                    baseUrl,
                    Uri.EscapeDataString(accountId),
                    Uri.EscapeDataString(messageId));
                Dictionary<string, object> msg = GetJsonDict(apiClient, msgUrl, ct);
                if (msg == null) return;

                ProcessMessageForSubscriptions(apiClient, baseUrl, accountId, threadId, messageId, msg, matched, isUpdated, ct);
            }
            catch (Exception ex)
            {
                Logger.Info("AgentWeChatClient HandleSseFrame error: " + ex.Message);
            }
        }

        private List<TargetSubscription> MatchSubscriptions(string threadId)
        {
            List<TargetSubscription> matched = new List<TargetSubscription>();
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            List<TargetSubscription> all = BuildSubscriptions(cfg);
            if (all.Count == 0 || string.IsNullOrEmpty(threadId)) return matched;

            string groupName;
            lock (_stateLock)
            {
                _groupNameCache.TryGetValue(threadId, out groupName);
            }

            for (int i = 0; i < all.Count; i++)
            {
                TargetSubscription s = all[i];
                bool hit = false;
                if (!string.IsNullOrEmpty(s.TargetGroupId) &&
                    string.Equals(s.TargetGroupId, threadId, StringComparison.OrdinalIgnoreCase))
                {
                    hit = true;
                }
                else if (!string.IsNullOrEmpty(s.TargetGroupId) && !string.IsNullOrEmpty(groupName) &&
                         string.Equals(s.TargetGroupId, groupName, StringComparison.OrdinalIgnoreCase))
                {
                    hit = true;
                }
                else if (!string.IsNullOrEmpty(s.TargetGroupName) && !string.IsNullOrEmpty(groupName) &&
                         string.Equals(s.TargetGroupName, groupName, StringComparison.OrdinalIgnoreCase))
                {
                    hit = true;
                }
                if (hit) matched.Add(s);
            }
            return matched;
        }

        private void ProcessMessageForSubscriptions(
            HttpClient apiClient,
            string baseUrl,
            string accountId,
            string threadId,
            string messageId,
            Dictionary<string, object> msg,
            List<TargetSubscription> subs,
            bool isUpdatedEvent,
            CancellationToken ct)
        {
            int msgType = GetInt(msg, "type", 0);
            int appMsgType = GetInt(msg, "appMessageType", 0);
            string direction = GetStr(msg, "direction");
            string senderId = GetStr(msg, "senderId");
            string createdAtStr = GetStr(msg, "createdAt");
            string body = GetStr(msg, "body");
            string serverId = GetStr(msg, "serverId");

            // Skip recalled messages if body is empty
            Dictionary<string, object> recall = GetDict(msg, "recall");
            bool isRecalled = recall != null;

            DateTime tsLocal = ParseCreatedAtLocal(createdAtStr);
            string senderName = ResolveSenderDisplayName(apiClient, baseUrl, accountId, threadId, senderId, direction, ct);

            // Build readable markdown text line
            string textContent = FormatMessageText(msg, msgType, appMsgType, body, isRecalled);

            // Determine whether this message carries downloadable media (image / file / video)
            // Policy: download images -> images/, files -> files/, videos -> files/; skip voice & sticker binaries.
            bool shouldFetchMedia = !isRecalled &&
                (msgType == 3 || msgType == 43 || (msgType == 49 && (appMsgType == 6 || appMsgType == 51)));

            List<Dictionary<string, object>> fetchedAssets = null;
            if (shouldFetchMedia)
            {
                fetchedAssets = ListMessageMediaAssets(apiClient, baseUrl, accountId, messageId, ct);
            }

            string dedupId = !string.IsNullOrEmpty(messageId) ? messageId : serverId;
            if (string.IsNullOrEmpty(dedupId))
            {
                dedupId = ComputeSha256Hex((createdAtStr ?? string.Empty) + "|" + senderName + "|" + textContent);
            }

            // Prepare downloaded media once per message, then copy into each matching subscription staging dir
            string downloadedTempPath = null;
            string downloadedCategory = null;
            string downloadedOrigName = null;
            string downloadedSha = null;
            string downloadedLogicalKey = null;

            try
            {
                if (shouldFetchMedia && fetchedAssets != null && fetchedAssets.Count > 0)
                {
                    Dictionary<string, object> chosen = PickBestDownloadableAsset(fetchedAssets, msgType);
                    if (chosen != null)
                    {
                        string assetKind = (GetStr(chosen, "kind") ?? string.Empty).ToLowerInvariant();
                        if (assetKind == "image" || assetKind == "file" || assetKind == "video")
                        {
                            downloadedCategory = (assetKind == "image") ? "images" : "files";
                            downloadedLogicalKey = !string.IsNullOrEmpty(serverId) ? serverId : messageId;

                            string dlName;
                            string dlSha;
                            downloadedTempPath = DownloadMediaAssetToTemp(apiClient, baseUrl, accountId, messageId, chosen, ct, out dlName, out dlSha);
                            if (!string.IsNullOrEmpty(downloadedTempPath) && File.Exists(downloadedTempPath))
                            {
                                downloadedOrigName = dlName;
                                downloadedSha = dlSha;
                                if (msgType == 3)
                                    textContent = string.IsNullOrEmpty(dlName) ? "[图片]" : ("[图片] " + dlName);
                                else if (msgType == 43 || assetKind == "video")
                                    textContent = string.IsNullOrEmpty(dlName) ? "[视频]" : ("[视频] " + dlName);
                                else if (assetKind == "file")
                                    textContent = string.IsNullOrEmpty(dlName) ? "[文件]" : ("[文件] " + dlName);
                            }
                        }
                    }
                }

                for (int i = 0; i < subs.Count; i++)
                {
                    TargetSubscription sub = subs[i];
                    AppDedupCache cache = GetOrCreateDedupCache(sub.AppId);
                    bool logText = false;
                    bool saveMedia = false;

                    lock (cache.SyncRoot)
                    {
                        EnsureCacheLoadedLocked(sub.AppId, cache);

                        if (!isUpdatedEvent)
                        {
                            if (!cache.MessageKeys.Contains(dedupId))
                            {
                                AddMessageKeyLocked(cache, dedupId);
                                logText = true;
                            }
                        }
                        else if (!cache.MessageKeys.Contains(dedupId))
                        {
                            AddMessageKeyLocked(cache, dedupId);
                            logText = true;
                        }

                        if (!string.IsNullOrEmpty(downloadedTempPath) && !string.IsNullOrEmpty(downloadedSha))
                        {
                            string mediaKey = (downloadedLogicalKey ?? dedupId) + "|" + downloadedSha;
                            if (!cache.DownloadedMediaKeys.Contains(mediaKey) && !cache.FileSha256s.Contains(downloadedSha))
                            {
                                cache.DownloadedMediaKeys.Add(mediaKey);
                                cache.FileSha256s.Add(downloadedSha);
                                saveMedia = true;
                            }
                        }
                    }

                    if (saveMedia)
                    {
                        SaveMediaCopyForApp(sub.AppId, tsLocal, downloadedCategory, downloadedLogicalKey, downloadedOrigName, downloadedSha, downloadedTempPath);
                        if (!logText && isUpdatedEvent && !string.IsNullOrEmpty(textContent))
                        {
                            // File transitioned from upload notice to ready file; record readable note once
                            AppendStagedMessage(sub.AppId, tsLocal, dedupId + ":ready", senderName, textContent);
                        }
                    }

                    if (logText && !string.IsNullOrEmpty(textContent))
                    {
                        AppendStagedMessage(sub.AppId, tsLocal, dedupId, senderName, textContent);
                        lock (_stateLock)
                        {
                            _lastEventLocal = DateTime.Now;
                        }
                        cache.LastActivityLocal = DateTime.Now;

                        string summary = string.IsNullOrEmpty(senderName) ? textContent : (senderName + ": " + textContent);
                        if (summary.Length > 60) summary = summary.Substring(0, 60) + "…";
                        Action<string, string> h = MessageCaptured;
                        if (h != null) h(sub.AppId, summary);

                        Action<string, AgentWeChatPreviewMessage> lh = LiveMessageReceived;
                        if (lh != null)
                        {
                            AgentWeChatPreviewMessage pm = new AgentWeChatPreviewMessage();
                            pm.Id = dedupId;
                            pm.TimestampLocal = tsLocal;
                            pm.Sender = senderName;
                            pm.Body = textContent;
                            pm.IsOutgoing = string.Equals(direction, "outgoing", StringComparison.OrdinalIgnoreCase);
                            lh(sub.AppId, pm);
                        }
                    }
                    else if (saveMedia)
                    {
                        lock (_stateLock)
                        {
                            _lastEventLocal = DateTime.Now;
                        }
                        cache.LastActivityLocal = DateTime.Now;
                    }
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(downloadedTempPath))
                {
                    try { if (File.Exists(downloadedTempPath)) File.Delete(downloadedTempPath); } catch { }
                }
            }
        }

        private static string FormatMessageText(
            Dictionary<string, object> msg,
            int msgType,
            int appMsgType,
            string body,
            bool isRecalled)
        {
            if (isRecalled) return "[消息已撤回]";

            if (msgType == 3)
            {
                return string.IsNullOrEmpty(body) ? "[图片]" : body;
            }
            if (msgType == 34)
            {
                Dictionary<string, object> tr = GetDict(msg, "transcript");
                string trText = tr != null ? GetStr(tr, "text") : string.Empty;
                if (!string.IsNullOrEmpty(trText))
                    return "[语音] " + trText;
                return "[语音]";
            }
            if (msgType == 43)
            {
                return string.IsNullOrEmpty(body) ? "[视频]" : body;
            }
            if (msgType == 47)
            {
                return "[动画表情]";
            }
            if (msgType == 48)
            {
                Dictionary<string, object> loc = GetDict(msg, "location");
                if (loc != null)
                {
                    string name = GetStr(loc, "name");
                    string addr = GetStr(loc, "address");
                    if (!string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(addr))
                        return "[位置] " + (name ?? string.Empty) + (string.IsNullOrEmpty(addr) ? string.Empty : (" · " + addr));
                }
                return string.IsNullOrEmpty(body) ? "[位置]" : body;
            }
            if (msgType == 49 && appMsgType == 6)
            {
                return string.IsNullOrEmpty(body) ? "[文件]" : (body.StartsWith("[", StringComparison.Ordinal) ? body : ("[文件] " + body));
            }
            if (msgType == 49 && appMsgType == 5)
            {
                Dictionary<string, object> link = GetDict(msg, "link");
                if (link != null)
                {
                    string title = GetStr(link, "title");
                    string url = GetStr(link, "url");
                    if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(url))
                        return "[链接] " + title + " (" + url + ")";
                    if (!string.IsNullOrEmpty(title))
                        return "[链接] " + title;
                }
            }
            if (!string.IsNullOrEmpty(body))
                return body.Trim();
            return string.Empty;
        }

        private List<Dictionary<string, object>> ListMessageMediaAssets(
            HttpClient apiClient,
            string baseUrl,
            string accountId,
            string messageId,
            CancellationToken ct)
        {
            List<Dictionary<string, object>> result = new List<Dictionary<string, object>>();
            string url = string.Format("{0}/v1/accounts/{1}/messages/{2}/media",
                baseUrl,
                Uri.EscapeDataString(accountId),
                Uri.EscapeDataString(messageId));
            Dictionary<string, object> root = GetJsonDict(apiClient, url, ct);
            if (root == null) return result;
            object[] items = GetArray(root, "items");
            if (items == null) return result;
            for (int i = 0; i < items.Length; i++)
            {
                Dictionary<string, object> d = items[i] as Dictionary<string, object>;
                if (d != null) result.Add(d);
            }
            return result;
        }

        private static Dictionary<string, object> PickBestDownloadableAsset(List<Dictionary<string, object>> assets, int msgType)
        {
            if (assets == null || assets.Count == 0) return null;
            string expectedKind = msgType == 3 ? "image" : (msgType == 43 ? "video" : "file");

            Dictionary<string, object> best = null;
            int bestScore = -1;

            for (int i = 0; i < assets.Count; i++)
            {
                Dictionary<string, object> a = assets[i];
                string kind = (GetStr(a, "kind") ?? string.Empty).ToLowerInvariant();
                if (kind == "voice" || kind == "sticker") continue;

                string state = (GetStr(a, "state") ?? string.Empty).ToLowerInvariant();
                if (state == "expired" || state == "unsupported") continue;

                string variant = (GetStr(a, "variant") ?? string.Empty).ToLowerInvariant();
                int score = 0;
                if (kind == expectedKind) score += 100;
                if (variant == "original") score += 40;
                else if (variant == "best") score += 30;
                else if (variant == "standard" || variant == "normal") score += 20;
                else if (variant == "encoded") score += 10;
                else if (variant == "thumbnail") score += 1;

                if (state == "available") score += 5;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = a;
                }
            }
            return best;
        }

        private string DownloadMediaAssetToTemp(
            HttpClient apiClient,
            string baseUrl,
            string accountId,
            string messageId,
            Dictionary<string, object> asset,
            CancellationToken ct,
            out string originalFileName,
            out string sha256Hex)
        {
            originalFileName = GetStr(asset, "filename") ?? string.Empty;
            sha256Hex = string.Empty;

            string assetId = GetStr(asset, "id");
            string variant = GetStr(asset, "variant");
            string state = (GetStr(asset, "state") ?? string.Empty).ToLowerInvariant();
            string contentUrl = GetStr(asset, "contentUrl");

            if (state != "available" || string.IsNullOrEmpty(contentUrl))
            {
                // Request media transfer job
                string transferUrl = string.Format("{0}/v1/accounts/{1}/messages/{2}/media-transfers",
                    baseUrl,
                    Uri.EscapeDataString(accountId),
                    Uri.EscapeDataString(messageId));
                Dictionary<string, object> bodyObj = new Dictionary<string, object>();
                bodyObj["messageId"] = messageId;
                if (!string.IsNullOrEmpty(assetId)) bodyObj["assetId"] = assetId;
                bodyObj["quality"] = string.IsNullOrEmpty(variant) ? "original" : variant;

                Dictionary<string, object> job = PostJsonDict(apiClient, transferUrl, bodyObj, ct);
                string jobId = job != null ? GetStr(job, "id") : string.Empty;

                for (int sec = 0; sec < MaxMediaPollSeconds && !ct.IsCancellationRequested; sec++)
                {
                    WaitWithCancel(1, ct);
                    if (!string.IsNullOrEmpty(jobId))
                    {
                        string jobUrl = string.Format("{0}/v1/accounts/{1}/media-jobs/{2}",
                            baseUrl,
                            Uri.EscapeDataString(accountId),
                            Uri.EscapeDataString(jobId));
                        Dictionary<string, object> jSt = GetJsonDict(apiClient, jobUrl, ct);
                        string st = jSt != null ? (GetStr(jSt, "state") ?? string.Empty).ToLowerInvariant() : string.Empty;
                        if (st == "failed" || st == "cancelled" || st == "expired" || st == "unsupported")
                            return null;
                        if (st == "available")
                            break;
                    }
                    else
                    {
                        List<Dictionary<string, object>> refresh = ListMessageMediaAssets(apiClient, baseUrl, accountId, messageId, ct);
                        for (int k = 0; k < refresh.Count; k++)
                        {
                            if (string.Equals(GetStr(refresh[k], "id"), assetId, StringComparison.OrdinalIgnoreCase))
                            {
                                string rs = (GetStr(refresh[k], "state") ?? string.Empty).ToLowerInvariant();
                                if (rs == "available")
                                {
                                    contentUrl = GetStr(refresh[k], "contentUrl");
                                    if (string.IsNullOrEmpty(originalFileName))
                                        originalFileName = GetStr(refresh[k], "filename") ?? string.Empty;
                                    sec = MaxMediaPollSeconds;
                                    break;
                                }
                                if (rs == "failed" || rs == "cancelled" || rs == "expired" || rs == "unsupported")
                                    return null;
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(contentUrl) && !string.IsNullOrEmpty(assetId))
                {
                    string assetUrl = string.Format("{0}/v1/accounts/{1}/media/{2}",
                        baseUrl,
                        Uri.EscapeDataString(accountId),
                        Uri.EscapeDataString(assetId));
                    Dictionary<string, object> aInfo = GetJsonDict(apiClient, assetUrl, ct);
                    if (aInfo != null)
                    {
                        if (!string.Equals(GetStr(aInfo, "state"), "available", StringComparison.OrdinalIgnoreCase))
                            return null;
                        contentUrl = GetStr(aInfo, "contentUrl");
                        if (string.IsNullOrEmpty(originalFileName))
                            originalFileName = GetStr(aInfo, "filename") ?? string.Empty;
                    }
                }
            }

            if (string.IsNullOrEmpty(contentUrl))
            {
                if (string.IsNullOrEmpty(assetId)) return null;
                contentUrl = string.Format("/v1/accounts/{0}/media/{1}/content",
                    Uri.EscapeDataString(accountId),
                    Uri.EscapeDataString(assetId));
            }

            string fullUrl = contentUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? contentUrl
                : (baseUrl + (contentUrl.StartsWith("/", StringComparison.Ordinal) ? contentUrl : ("/" + contentUrl)));

            string ext = Path.GetExtension(originalFileName);
            if (string.IsNullOrEmpty(ext))
            {
                string ctHeader = GetStr(asset, "contentType") ?? string.Empty;
                ext = ExtensionFromContentType(ctHeader, (GetStr(asset, "kind") ?? string.Empty).ToLowerInvariant());
                if (string.IsNullOrEmpty(originalFileName))
                {
                    originalFileName = "media_" + SanitizeFolderName(messageId) + ext;
                }
            }

            string tmpPath = Path.Combine(Path.GetTempPath(), "gc_wx_" + Guid.NewGuid().ToString("N") + ext);
            try
            {
                using (HttpResponseMessage resp = apiClient.GetAsync(fullUrl, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    using (Stream src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (FileStream dst = File.Create(tmpPath))
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n);
                            sha.TransformBlock(buf, 0, n, null, 0);
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        sha256Hex = BytesToHexLower(sha.Hash);
                    }
                }
                return tmpPath;
            }
            catch (Exception ex)
            {
                Logger.Info("AgentWeChatClient media download failed: " + ex.Message);
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                return null;
            }
        }

        private string ResolveSenderDisplayName(
            HttpClient apiClient,
            string baseUrl,
            string accountId,
            string threadId,
            string senderId,
            string direction,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(senderId))
            {
                return string.Equals(direction, "outgoing", StringComparison.OrdinalIgnoreCase) ? "我" : string.Empty;
            }

            string cacheKey = accountId + "|" + threadId + "|" + senderId;
            lock (_stateLock)
            {
                string cached;
                if (_senderNameCache.TryGetValue(cacheKey, out cached) && !string.IsNullOrEmpty(cached))
                    return cached;
            }

            string name = string.Empty;
            try
            {
                if (!string.IsNullOrEmpty(threadId) && threadId.EndsWith("@chatroom", StringComparison.OrdinalIgnoreCase))
                {
                    string memberUrl = string.Format("{0}/v1/accounts/{1}/groups/{2}/members/{3}",
                        baseUrl,
                        Uri.EscapeDataString(accountId),
                        Uri.EscapeDataString(threadId),
                        Uri.EscapeDataString(senderId));
                    Dictionary<string, object> m = GetJsonDict(apiClient, memberUrl, ct);
                    if (m != null)
                    {
                        name = GetStr(m, "displayName");
                        if (string.IsNullOrEmpty(name)) name = GetStr(m, "groupNickname");
                        if (string.IsNullOrEmpty(name)) name = GetStr(m, "nickname");
                    }
                }

                if (string.IsNullOrEmpty(name))
                {
                    string contactUrl = string.Format("{0}/v1/accounts/{1}/contacts/{2}",
                        baseUrl,
                        Uri.EscapeDataString(accountId),
                        Uri.EscapeDataString(senderId));
                    Dictionary<string, object> c = GetJsonDict(apiClient, contactUrl, ct);
                    if (c != null)
                    {
                        name = GetStr(c, "displayName");
                        if (string.IsNullOrEmpty(name)) name = GetStr(c, "remark");
                        if (string.IsNullOrEmpty(name)) name = GetStr(c, "nickname");
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(name))
            {
                name = string.Equals(direction, "outgoing", StringComparison.OrdinalIgnoreCase) ? "我" : senderId;
            }

            lock (_stateLock)
            {
                _senderNameCache[cacheKey] = name;
            }
            return name;
        }

        private void RefreshGroupCacheQuietly(HttpClient apiClient, string baseUrl, string accountId, CancellationToken ct)
        {
            try
            {
                List<AgentWeChatGroupInfo> groups = FetchGroupsInternal(apiClient, baseUrl, accountId, ct);
                lock (_stateLock)
                {
                    for (int i = 0; i < groups.Count; i++)
                    {
                        AgentWeChatGroupInfo g = groups[i];
                        if (!string.IsNullOrEmpty(g.Id) && !string.IsNullOrEmpty(g.DisplayName))
                        {
                            _groupNameCache[g.Id] = g.DisplayName;
                        }
                    }
                    _lastGroupRefreshUtc = DateTime.UtcNow;
                }
            }
            catch { }
        }

        private static string BuildStreamUrl(string baseUrl, string streamUrlOverride, string accountId, string afterCursor)
        {
            if (!string.IsNullOrEmpty(streamUrlOverride))
            {
                string ov = streamUrlOverride.Trim();
                if (ov.IndexOf("{account}", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ov = ov.Replace("{account}", Uri.EscapeDataString(accountId));
                }
                if (ov.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    ov.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(afterCursor) && ov.IndexOf("after=", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        ov += (ov.IndexOf('?') >= 0 ? "&" : "?") + "after=" + Uri.EscapeDataString(afterCursor);
                    }
                    return ov;
                }
            }

            string query = !string.IsNullOrEmpty(afterCursor)
                ? ("after=" + Uri.EscapeDataString(afterCursor))
                : "newest=true";
            return string.Format("{0}/v1/accounts/{1}/events/stream?{2}",
                baseUrl,
                Uri.EscapeDataString(accountId),
                query);
        }

        // ============================================================
        // Local daemon auto-start & built-in QR login API (v1.3.1)
        // ============================================================
        private static bool IsLoopbackBaseUrl(string baseUrl)
        {
            if (string.IsNullOrEmpty(baseUrl)) return false;
            try
            {
                Uri u = new Uri(baseUrl);
                string h = (u.Host ?? string.Empty).ToLowerInvariant();
                return h == "127.0.0.1" || h == "localhost" || h == "::1";
            }
            catch
            {
                return baseUrl.IndexOf("127.0.0.1", StringComparison.Ordinal) >= 0 ||
                       baseUrl.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public static bool EnsureLocalDaemonRunning(string baseUrl, out string errorMsg)
        {
            errorMsg = null;
            string normBase = NormalizeBaseUrl(baseUrl);
            try
            {
                using (HttpClient probe = CreateHttpClient(string.Empty, TimeSpan.FromSeconds(2)))
                {
                    if (CheckHealth(probe, normBase, CancellationToken.None))
                        return true;
                }
            }
            catch { }

            if (!IsLoopbackBaseUrl(normBase))
            {
                errorMsg = "无法连接到远程服务: " + normBase;
                return false;
            }

            string wxDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "agent-wechat");
            string wxExe = Path.Combine(wxDir, "wx.exe");
            string dataDir = Path.Combine(wxDir, "data");
            if (!File.Exists(wxExe))
            {
                errorMsg = "未找到本地 agent-wechat 程序：" + wxExe;
                return false;
            }

            string listen = "127.0.0.1:6174";
            try
            {
                Uri u = new Uri(normBase);
                listen = string.Format("{0}:{1}", u.Host, u.Port > 0 ? u.Port : 6174);
            }
            catch { }

            try
            {
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = wxExe;
                psi.Arguments = string.Format("daemon start --data-dir \"{0}\" --listen \"{1}\"", dataDir, listen);
                psi.WorkingDirectory = wxDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(10000);
                    }
                }
            }
            catch (Exception ex)
            {
                errorMsg = "启动 agent-wechat 服务失败: " + ex.Message;
                return false;
            }

            using (HttpClient poll = CreateHttpClient(string.Empty, TimeSpan.FromSeconds(2)))
            {
                for (int i = 0; i < 8; i++)
                {
                    if (CheckHealth(poll, normBase, CancellationToken.None))
                        return true;
                    Thread.Sleep(500);
                }
            }

            errorMsg = "agent-wechat 服务启动超时，请检查端口 " + listen;
            return false;
        }

        public static Task<AgentWeChatQuickStatus> GetQuickStatusAsync(string baseUrl, string configuredToken)
        {
            return Task.Run(delegate()
            {
                AgentWeChatQuickStatus st = new AgentWeChatQuickStatus();
                string normBase = NormalizeBaseUrl(baseUrl);
                bool usedLocal;
                string token = ResolveApiToken(configuredToken, out usedLocal);
                st.HasToken = !string.IsNullOrEmpty(token);

                try
                {
                    using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(5)))
                    {
                        if (!CheckHealth(client, normBase, CancellationToken.None))
                        {
                            st.ServiceOnline = false;
                            st.StatusSummary = "服务未启动（点击登录将自动拉起）";
                            return st;
                        }
                        st.ServiceOnline = true;

                        if (!st.HasToken)
                        {
                            st.StatusSummary = "服务运行中 · 未找到 API Token";
                            return st;
                        }

                        Dictionary<string, object> root = GetJsonDict(client, normBase + RouteAccounts, CancellationToken.None);
                        if (root == null)
                        {
                            st.StatusSummary = "服务运行中 · 无法读取账号列表（请检查 Token）";
                            return st;
                        }

                        object[] items = GetArray(root, "items");
                        st.AccountCount = items != null ? items.Length : 0;
                        if (items != null)
                        {
                            for (int i = 0; i < items.Length; i++)
                            {
                                Dictionary<string, object> a = items[i] as Dictionary<string, object>;
                                if (a == null) continue;
                                if (GetBool(a, "authenticated"))
                                {
                                    string id = GetStr(a, "id");
                                    string alias = GetStr(a, "alias");
                                    string own = GetStr(a, "ownUsername");
                                    st.SignedInAccountId = id;
                                    string label = !string.IsNullOrEmpty(alias) ? alias : (!string.IsNullOrEmpty(own) ? own : id);
                                    st.StatusSummary = "服务运行中 · 已登录：" + label;
                                    return st;
                                }
                            }
                        }

                        st.StatusSummary = "服务运行中 · 尚未登录微信账号";
                        return st;
                    }
                }
                catch (Exception ex)
                {
                    st.ServiceOnline = false;
                    st.StatusSummary = "检测失败：" + ex.Message;
                    return st;
                }
            });
        }

        public static Task<AgentWeChatLoginSession> StartQrLoginAsync(string baseUrl, string configuredToken, string accountIdHint)
        {
            return Task.Run(delegate()
            {
                AgentWeChatLoginSession session = new AgentWeChatLoginSession();
                string normBase = NormalizeBaseUrl(baseUrl);

                string startErr;
                if (!EnsureLocalDaemonRunning(normBase, out startErr))
                {
                    session.ErrorMessage = startErr ?? "无法启动 agent-wechat 服务";
                    return session;
                }

                bool usedLocal;
                string token = ResolveApiToken(configuredToken, out usedLocal);
                if (string.IsNullOrEmpty(token))
                {
                    session.ErrorMessage = "未找到 API Token，请检查 %LOCALAPPDATA%\\agent-wechat\\data\\api-token 或手动填写";
                    return session;
                }

                try
                {
                    using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(15)))
                    {
                        string acctId = (accountIdHint ?? string.Empty).Trim();
                        if (string.IsNullOrEmpty(acctId))
                        {
                            Dictionary<string, object> listRoot = GetJsonDict(client, normBase + RouteAccounts, CancellationToken.None);
                            object[] items = listRoot != null ? GetArray(listRoot, "items") : null;
                            if (items != null && items.Length > 0)
                            {
                                // Prefer an existing account (authenticated or first available)
                                for (int i = 0; i < items.Length; i++)
                                {
                                    Dictionary<string, object> a = items[i] as Dictionary<string, object>;
                                    if (a == null) continue;
                                    string id = GetStr(a, "id");
                                    if (!string.IsNullOrEmpty(id))
                                    {
                                        acctId = id;
                                        break;
                                    }
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(acctId))
                        {
                            Dictionary<string, object> created = PostJsonDict(client, normBase + RouteAccounts, new Dictionary<string, object>(), CancellationToken.None);
                            if (created != null)
                            {
                                acctId = GetStr(created, "id");
                                if (string.IsNullOrEmpty(acctId))
                                {
                                    Dictionary<string, object> nested = GetDict(created, "account");
                                    if (nested != null) acctId = GetStr(nested, "id");
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(acctId))
                        {
                            session.ErrorMessage = "创建或获取 agent-wechat 账号失败，请确认 Token 具备 admin 权限";
                            return session;
                        }

                        string loginUrl = string.Format("{0}/v1/accounts/{1}/auth/login", normBase, Uri.EscapeDataString(acctId));
                        Dictionary<string, object> loginBody = new Dictionary<string, object>();
                        loginBody["strategy"] = "qr";
                        loginBody["timeoutSeconds"] = 300;

                        Dictionary<string, object> op = PostJsonDict(client, loginUrl, loginBody, CancellationToken.None);
                        if (op == null)
                        {
                            session.ErrorMessage = "发起二维码登录请求失败，请确认 Token 具备 login 权限";
                            return session;
                        }

                        string opId = GetStr(op, "id");
                        if (string.IsNullOrEmpty(opId))
                        {
                            session.ErrorMessage = "登录接口未返回操作 ID";
                            return session;
                        }

                        session.Success = true;
                        session.AccountId = acctId;
                        session.OperationId = opId;
                        session.State = GetStr(op, "state");
                        return session;
                    }
                }
                catch (Exception ex)
                {
                    session.ErrorMessage = ex.Message;
                    return session;
                }
            });
        }

        public static Task<AgentWeChatLoginPollResult> PollLoginOperationAsync(
            string baseUrl,
            string configuredToken,
            string accountId,
            string operationId,
            bool fetchQr)
        {
            return Task.Run(delegate()
            {
                AgentWeChatLoginPollResult res = new AgentWeChatLoginPollResult();
                res.AccountId = accountId ?? string.Empty;
                string normBase = NormalizeBaseUrl(baseUrl);
                bool usedLocal;
                string token = ResolveApiToken(configuredToken, out usedLocal);
                if (string.IsNullOrEmpty(token))
                {
                    res.IsTerminal = true;
                    res.ErrorMessage = "未找到 API Token";
                    return res;
                }

                try
                {
                    using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(10)))
                    {
                        string opUrl = string.Format("{0}/v1/accounts/{1}/account-operations/{2}",
                            normBase,
                            Uri.EscapeDataString(accountId),
                            Uri.EscapeDataString(operationId));
                        Dictionary<string, object> op = GetJsonDict(client, opUrl, CancellationToken.None);
                        if (op == null)
                        {
                            res.State = "unknown";
                            res.ErrorMessage = "无法查询登录状态";
                            return res;
                        }

                        string state = (GetStr(op, "state") ?? string.Empty).ToLowerInvariant();
                        res.State = state;

                        if (state == "succeeded")
                        {
                            res.IsTerminal = true;
                            res.Succeeded = true;
                            return res;
                        }
                        if (state == "failed" || state == "cancelled")
                        {
                            res.IsTerminal = true;
                            Dictionary<string, object> opRes = GetDict(op, "result");
                            string reason = opRes != null ? GetStr(opRes, "message") : string.Empty;
                            if (string.IsNullOrEmpty(reason) && opRes != null) reason = GetStr(opRes, "reason");
                            if (string.IsNullOrEmpty(reason) && opRes != null) reason = GetStr(opRes, "error");
                            res.ErrorMessage = !string.IsNullOrEmpty(reason) ? reason : (state == "cancelled" ? "登录已取消" : "登录失败，请刷新二维码重试");
                            return res;
                        }

                        if (fetchQr && (state == "awaiting_scan" || state == "awaiting_approval" || state == "running"))
                        {
                            string qrUrl = opUrl + "/qr";
                            using (HttpResponseMessage qrResp = client.GetAsync(qrUrl).GetAwaiter().GetResult())
                            {
                                if (qrResp.IsSuccessStatusCode)
                                {
                                    byte[] bytes = qrResp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                                    if (bytes != null && bytes.Length > 100)
                                    {
                                        res.QrPngBytes = bytes;
                                    }
                                }
                            }
                        }

                        return res;
                    }
                }
                catch (Exception ex)
                {
                    res.State = "error";
                    res.ErrorMessage = ex.Message;
                    return res;
                }
            });
        }

        public static void CancelLoginOperationBestEffort(string baseUrl, string configuredToken, string accountId, string operationId)
        {
            if (string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(operationId)) return;
            Task.Run(delegate()
            {
                try
                {
                    string normBase = NormalizeBaseUrl(baseUrl);
                    bool usedLocal;
                    string token = ResolveApiToken(configuredToken, out usedLocal);
                    if (string.IsNullOrEmpty(token)) return;
                    using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(5)))
                    {
                        string opUrl = string.Format("{0}/v1/accounts/{1}/account-operations/{2}",
                            normBase,
                            Uri.EscapeDataString(accountId),
                            Uri.EscapeDataString(operationId));
                        using (HttpResponseMessage unused = client.DeleteAsync(opUrl).GetAwaiter().GetResult()) { }
                    }
                }
                catch { }
            });
        }

        // ============================================================
        // Static test / group listing API (used by Collector Settings UI)
        // ============================================================
        public static Task<AgentWeChatTestResult> TestAndFetchGroupsAsync(string baseUrl, string configuredToken, string accountIdHint)
        {
            return Task.Run(delegate()
            {
                AgentWeChatTestResult res = new AgentWeChatTestResult();
                string normBase = NormalizeBaseUrl(baseUrl);
                res.ResolvedBaseUrl = normBase;

                string startErr;
                EnsureLocalDaemonRunning(normBase, out startErr);

                bool usedLocal;
                string token = ResolveApiToken(configuredToken, out usedLocal);
                res.UsedLocalToken = usedLocal;

                CancellationToken ct = CancellationToken.None;
                try
                {
                    using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(15)))
                    {
                        if (!CheckHealth(client, normBase, ct))
                        {
                            res.Success = false;
                            res.ErrorMessage = "无法连接到 " + normBase + "/health，请确认 agent-wechat 已在后台运行";
                            return res;
                        }

                        if (string.IsNullOrEmpty(token))
                        {
                            res.Success = false;
                            res.ErrorMessage = "服务已在线，但未找到 API Token；请在输入框填入 Token 或检查 wx serve 数据目录";
                            return res;
                        }

                        string acctErr;
                        string acctId = ResolveAccountId(client, normBase, accountIdHint, ct, out acctErr);
                        if (string.IsNullOrEmpty(acctId))
                        {
                            res.Success = false;
                            res.ErrorMessage = acctErr ?? "未检测到已登录账号，请先用微信小号扫码登录";
                            return res;
                        }

                        res.AccountId = acctId;
                        res.Groups = FetchGroupsInternal(client, normBase, acctId, ct);
                        res.Success = true;
                        return res;
                    }
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = ex.Message;
                    return res;
                }
            });
        }

        private static bool CheckHealth(HttpClient client, string baseUrl, CancellationToken ct)
        {
            try
            {
                using (HttpResponseMessage resp = client.GetAsync(baseUrl + RouteHealth, ct).GetAwaiter().GetResult())
                {
                    return resp.IsSuccessStatusCode;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveAccountId(HttpClient client, string baseUrl, string accountIdHint, CancellationToken ct, out string errorMsg)
        {
            errorMsg = null;
            if (!string.IsNullOrEmpty(accountIdHint)) return accountIdHint.Trim();

            try
            {
                using (HttpResponseMessage resp = client.GetAsync(baseUrl + RouteAccounts, ct).GetAwaiter().GetResult())
                {
                    if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        errorMsg = "API Token 鉴权失败 (HTTP " + (int)resp.StatusCode + ")";
                        return null;
                    }
                    if (!resp.IsSuccessStatusCode)
                    {
                        errorMsg = "获取账号列表失败 (HTTP " + (int)resp.StatusCode + ")";
                        return null;
                    }
                    string text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    Dictionary<string, object> root = ParseJsonDict(text);
                    if (root == null) return null;
                    object[] items = GetArray(root, "items");
                    if (items == null || items.Length == 0)
                    {
                        errorMsg = "agent-wechat 中暂无已注册账号，请先运行 wx auth login 扫码登录";
                        return null;
                    }

                    string firstId = null;
                    for (int i = 0; i < items.Length; i++)
                    {
                        Dictionary<string, object> a = items[i] as Dictionary<string, object>;
                        if (a == null) continue;
                        string id = GetStr(a, "id");
                        if (string.IsNullOrEmpty(id)) continue;
                        if (firstId == null) firstId = id;
                        string st = (GetStr(a, "state") ?? GetStr(a, "status") ?? GetStr(a, "connection") ?? string.Empty).ToLowerInvariant();
                        bool connected = GetBool(a, "authenticated") || GetBool(a, "connected") || GetBool(a, "signedIn") ||
                                         st.IndexOf("online", StringComparison.Ordinal) >= 0 ||
                                         st.IndexOf("ready", StringComparison.Ordinal) >= 0 ||
                                         st.IndexOf("connected", StringComparison.Ordinal) >= 0;
                        if (connected) return id;
                    }
                    return firstId;
                }
            }
            catch (Exception ex)
            {
                errorMsg = "连接账号接口失败: " + ex.Message;
                return null;
            }
        }

        public static Task<List<AgentWeChatPreviewMessage>> FetchRecentMessagesAsync(
            string baseUrl,
            string configuredToken,
            string accountIdHint,
            string threadId,
            int limit)
        {
            return Task.Run(delegate()
            {
                List<AgentWeChatPreviewMessage> list = new List<AgentWeChatPreviewMessage>();
                if (string.IsNullOrEmpty(threadId)) return list;
                string normBase = NormalizeBaseUrl(baseUrl);
                bool usedLocal;
                string token = ResolveApiToken(configuredToken, out usedLocal);
                if (string.IsNullOrEmpty(token)) return list;

                CancellationToken ct = CancellationToken.None;
                using (HttpClient client = CreateHttpClient(token, TimeSpan.FromSeconds(15)))
                {
                    string acctErr;
                    string acctId = ResolveAccountId(client, normBase, accountIdHint, ct, out acctErr);
                    if (string.IsNullOrEmpty(acctId)) return list;

                    Dictionary<string, string> localNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    int take = limit <= 0 ? 40 : Math.Min(100, limit);
                    string url = string.Format("{0}/v1/accounts/{1}/threads/{2}/messages?limit={3}",
                        normBase,
                        Uri.EscapeDataString(acctId),
                        Uri.EscapeDataString(threadId),
                        take);
                    Dictionary<string, object> root = GetJsonDict(client, url, ct);
                    object[] items = root != null ? GetArray(root, "items") : null;
                    if (items == null) return list;

                    bool isGroup = threadId.EndsWith("@chatroom", StringComparison.OrdinalIgnoreCase);
                    for (int i = 0; i < items.Length; i++)
                    {
                        Dictionary<string, object> m = items[i] as Dictionary<string, object>;
                        if (m == null) continue;
                        int mType = GetInt(m, "type", 0);
                        int appType = GetInt(m, "appMessageType", 0);
                        string dir = GetStr(m, "direction");
                        bool isOut = string.Equals(dir, "outgoing", StringComparison.OrdinalIgnoreCase);
                        string senderId = GetStr(m, "senderId");
                        string body = GetStr(m, "body");
                        bool isRecalled = GetDict(m, "recall") != null;
                        string text = FormatMessageText(m, mType, appType, body, isRecalled);
                        if (string.IsNullOrEmpty(text)) continue;

                        string senderName = isOut ? "我" : senderId;
                        if (!string.IsNullOrEmpty(senderId))
                        {
                            string cached;
                            if (localNames.TryGetValue(senderId, out cached))
                            {
                                senderName = cached;
                            }
                            else
                            {
                                string resolved = string.Empty;
                                if (isGroup)
                                {
                                    Dictionary<string, object> mem = GetJsonDict(client,
                                        string.Format("{0}/v1/accounts/{1}/groups/{2}/members/{3}",
                                            normBase, Uri.EscapeDataString(acctId), Uri.EscapeDataString(threadId), Uri.EscapeDataString(senderId)),
                                        ct);
                                    if (mem != null)
                                    {
                                        resolved = GetStr(mem, "displayName");
                                        if (string.IsNullOrEmpty(resolved)) resolved = GetStr(mem, "nickname");
                                    }
                                }
                                if (string.IsNullOrEmpty(resolved))
                                {
                                    Dictionary<string, object> ctObj = GetJsonDict(client,
                                        string.Format("{0}/v1/accounts/{1}/contacts/{2}",
                                            normBase, Uri.EscapeDataString(acctId), Uri.EscapeDataString(senderId)),
                                        ct);
                                    if (ctObj != null)
                                    {
                                        resolved = GetStr(ctObj, "displayName");
                                        if (string.IsNullOrEmpty(resolved)) resolved = GetStr(ctObj, "remark");
                                        if (string.IsNullOrEmpty(resolved)) resolved = GetStr(ctObj, "nickname");
                                    }
                                }
                                senderName = !string.IsNullOrEmpty(resolved) ? resolved : (isOut ? "我" : senderId);
                                localNames[senderId] = senderName;
                            }
                        }

                        AgentWeChatPreviewMessage pm = new AgentWeChatPreviewMessage();
                        pm.Id = GetStr(m, "id");
                        pm.TimestampLocal = ParseCreatedAtLocal(GetStr(m, "createdAt"));
                        pm.Sender = senderName;
                        pm.Body = text;
                        pm.IsOutgoing = isOut;
                        list.Add(pm);
                    }
                }

                list.Sort(delegate(AgentWeChatPreviewMessage a, AgentWeChatPreviewMessage b)
                {
                    return DateTime.Compare(a.TimestampLocal, b.TimestampLocal);
                });
                return list;
            });
        }

        public static void GetCapturedCountsForApp(string appId, out int msgCount, out int imgCount, out int fileCount)
        {
            msgCount = 0;
            imgCount = 0;
            fileCount = 0;
            if (string.IsNullOrEmpty(appId)) return;
            try
            {
                DateTime now = DateTime.Now;
                PackagerRuntimeState rt = SchedulePackager.LoadRuntimeState(appId);
                DateTime start = (rt != null && rt.LastPackTicksLocal > 0)
                    ? new DateTime(rt.LastPackTicksLocal)
                    : now.AddHours(-24);
                if (start >= now) start = now.AddMinutes(-5);
                List<StagedChatMessage> msgs = QueryMessagesForRange(appId, start, now);
                msgCount = msgs != null ? msgs.Count : 0;
                List<StagedFileRecord> files = QueryStagedFiles(appId, start, now);
                if (files != null)
                {
                    for (int i = 0; i < files.Count; i++)
                    {
                        if (files[i] != null && string.Equals(files[i].Category, "images", StringComparison.OrdinalIgnoreCase))
                            imgCount++;
                        else
                            fileCount++;
                    }
                }
            }
            catch { }
        }

        private static List<AgentWeChatGroupInfo> FetchGroupsInternal(HttpClient client, string baseUrl, string accountId, CancellationToken ct)
        {
            Dictionary<string, AgentWeChatGroupInfo> map = new Dictionary<string, AgentWeChatGroupInfo>(StringComparer.OrdinalIgnoreCase);

            // 1. Saved groups endpoint
            FetchPagedItems(client,
                string.Format("{0}/v1/accounts/{1}/groups?limit=200", baseUrl, Uri.EscapeDataString(accountId)),
                ct,
                delegate(Dictionary<string, object> g)
                {
                    string id = GetStr(g, "id");
                    if (string.IsNullOrEmpty(id)) id = GetStr(g, "roomId");
                    if (string.IsNullOrEmpty(id)) return;
                    string dn = GetStr(g, "displayName");
                    if (string.IsNullOrEmpty(dn)) dn = GetStr(g, "remark");
                    if (string.IsNullOrEmpty(dn)) dn = GetStr(g, "name");
                    if (string.IsNullOrEmpty(dn)) dn = id;

                    AgentWeChatGroupInfo info = new AgentWeChatGroupInfo();
                    info.Id = id;
                    info.DisplayName = dn;
                    info.Kind = "group";
                    map[id] = info;
                });

            // 2. Threads endpoint (captures ALL chats: groups + direct private chats + recent unsaved groups)
            FetchPagedItems(client,
                string.Format("{0}/v1/accounts/{1}/threads?limit=200", baseUrl, Uri.EscapeDataString(accountId)),
                ct,
                delegate(Dictionary<string, object> th)
                {
                    string kind = (GetStr(th, "kind") ?? string.Empty).ToLowerInvariant();
                    string id = GetStr(th, "id");
                    if (string.IsNullOrEmpty(id)) return;
                    bool isGroup = (kind == "group") || id.EndsWith("@chatroom", StringComparison.OrdinalIgnoreCase);
                    bool isDirect = (kind == "direct") || (!isGroup && kind != "system");
                    if (!isGroup && !isDirect && !string.Equals(id, "filehelper", StringComparison.OrdinalIgnoreCase))
                        return;

                    string dn = GetStr(th, "displayName");
                    if (string.IsNullOrEmpty(dn)) dn = id;
                    int unread = GetInt(th, "unreadCount", 0);

                    AgentWeChatGroupInfo existing;
                    if (map.TryGetValue(id, out existing))
                    {
                        if (string.IsNullOrEmpty(existing.DisplayName) || existing.DisplayName == existing.Id)
                            existing.DisplayName = dn;
                        existing.UnreadCount = unread;
                    }
                    else
                    {
                        AgentWeChatGroupInfo info = new AgentWeChatGroupInfo();
                        info.Id = id;
                        info.DisplayName = dn;
                        info.Kind = isGroup ? "group" : "direct";
                        info.UnreadCount = unread;
                        map[id] = info;
                    }
                });

            List<AgentWeChatGroupInfo> list = new List<AgentWeChatGroupInfo>(map.Values);
            list.Sort(delegate(AgentWeChatGroupInfo a, AgentWeChatGroupInfo b)
            {
                int ka = string.Equals(a.Kind, "group", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                int kb = string.Equals(b.Kind, "group", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                if (ka != kb) return ka - kb;
                return string.Compare(a.DisplayName ?? a.Id, b.DisplayName ?? b.Id, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void FetchPagedItems(HttpClient client, string firstUrl, CancellationToken ct, Action<Dictionary<string, object>> onItem)
        {
            string url = firstUrl;
            for (int page = 0; page < 10 && !string.IsNullOrEmpty(url) && !ct.IsCancellationRequested; page++)
            {
                Dictionary<string, object> root = GetJsonDict(client, url, ct);
                if (root == null) break;
                object[] items = GetArray(root, "items");
                if (items != null)
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        Dictionary<string, object> d = items[i] as Dictionary<string, object>;
                        if (d != null && onItem != null) onItem(d);
                    }
                }
                string nextCursor = GetStr(root, "nextCursor");
                if (string.IsNullOrEmpty(nextCursor)) break;
                url = firstUrl + "&cursor=" + Uri.EscapeDataString(nextCursor);
            }
        }

        public static string NormalizeBaseUrl(string raw)
        {
            string s = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(s)) return DefaultBaseUrl;
            while (s.EndsWith("/", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                s = "http://" + s;
            }
            return s;
        }

        public static string ResolveApiToken(string configuredToken, out bool usedLocalFile)
        {
            usedLocalFile = false;
            string explicitTok = (configuredToken ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(explicitTok)) return explicitTok;

            string localTok = TryReadLocalToken();
            if (!string.IsNullOrEmpty(localTok))
            {
                usedLocalFile = true;
                return localTok;
            }
            return string.Empty;
        }

        public static string TryReadLocalToken()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            string[] candidates = new string[]
            {
                Path.Combine(localAppData, @"agent-wechat\data\api-token"),
                Path.Combine(localAppData, @"agent-wechat\api-token"),
                Path.Combine(appData, @"agent-wechat\data\api-token"),
                Path.Combine(appData, @"agent-wechat\api-token"),
                Path.Combine(userProfile, @".agent-wechat\data\api-token"),
                Path.Combine(userProfile, @".agent-wechat\api-token")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    if (File.Exists(candidates[i]))
                    {
                        string t = File.ReadAllText(candidates[i], Encoding.UTF8).Trim();
                        if (!string.IsNullOrEmpty(t)) return t;
                    }
                }
                catch { }
            }
            return string.Empty;
        }

        // ============================================================
        // Staging storage helpers (seamless drop-in for SchedulePackager)
        // ============================================================
        public static string GetAppStagingDir(string appId)
        {
            string safe = SanitizeFolderName(appId);
            string dir = Path.Combine(AppPaths.ChatCollectorStagingDir, safe);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetMessagesLogPath(string appId)
        {
            return Path.Combine(GetAppStagingDir(appId), "messages.log");
        }

        public static string GetFilesIndexPath(string appId)
        {
            return Path.Combine(GetAppStagingDir(appId), "files_index.log");
        }

        public static string SanitizeFolderName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "default";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { bad = true; break; }
                }
                sb.Append(bad ? '_' : c);
            }
            string res = sb.ToString().Trim();
            return string.IsNullOrEmpty(res) ? "default" : res;
        }

        private static void AppendStagedMessage(string appId, DateTime tsLocal, string hash, string sender, string text)
        {
            try
            {
                string path = GetMessagesLogPath(appId);
                string escSender = (sender ?? string.Empty).Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
                string escText = (text ?? string.Empty).Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
                string line = string.Format("{0}\t{1}\t{2}\t{3}\r\n", tsLocal.Ticks, hash ?? string.Empty, escSender, escText);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("AgentWeChatClient append message failed for " + appId, ex);
            }
        }

        private static void SaveMediaCopyForApp(
            string appId,
            DateTime tsLocal,
            string category,
            string logicalKey,
            string originalFileName,
            string sha256Hex,
            string tempSrcPath)
        {
            try
            {
                string stageDir = GetAppStagingDir(appId);
                string subFolder = (category == "images") ? "images" : "files";
                string targetDir = Path.Combine(stageDir, subFolder);
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                string safeName = SanitizeFolderName(string.IsNullOrEmpty(originalFileName) ? Path.GetFileName(tempSrcPath) : originalFileName);
                string ext = Path.GetExtension(safeName);
                string stem = Path.GetFileNameWithoutExtension(safeName);
                if (string.IsNullOrEmpty(stem)) stem = "file";

                string destName = safeName;
                string destAbs = Path.Combine(targetDir, destName);
                int idx = 1;
                while (File.Exists(destAbs))
                {
                    destName = string.Format("{0}_{1}{2}", stem, idx, ext);
                    destAbs = Path.Combine(targetDir, destName);
                    idx++;
                }

                File.Copy(tempSrcPath, destAbs, true);
                long sz = new FileInfo(destAbs).Length;

                StagedFileRecord rec = new StagedFileRecord();
                rec.TimestampTicksLocal = tsLocal.Ticks;
                rec.Category = subFolder;
                rec.Sha256 = sha256Hex ?? string.Empty;
                rec.LogicalKey = logicalKey ?? string.Empty;
                rec.StoredRelativePath = subFolder + "/" + destName;
                rec.OriginalFileName = originalFileName ?? destName;
                rec.SizeBytes = sz;

                string line = string.Format(
                    "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\r\n",
                    rec.TimestampTicksLocal,
                    rec.Category,
                    rec.Sha256,
                    (rec.LogicalKey ?? string.Empty).Replace("\t", " "),
                    (rec.StoredRelativePath ?? string.Empty).Replace("\t", " "),
                    (rec.OriginalFileName ?? string.Empty).Replace("\t", " "),
                    rec.SizeBytes);
                File.AppendAllText(GetFilesIndexPath(appId), line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("AgentWeChatClient SaveMediaCopy failed for " + appId, ex);
            }
        }

        public static List<StagedChatMessage> QueryMessagesForRange(string appId, DateTime startLocal, DateTime endLocal)
        {
            List<StagedChatMessage> result = new List<StagedChatMessage>();
            try
            {
                string path = GetMessagesLogPath(appId);
                if (!File.Exists(path)) return result;
                long sTicks = startLocal.Ticks;
                long eTicks = endLocal.Ticks;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split(new char[] { '\t' }, 4);
                    if (parts.Length < 3) continue;
                    long ticks;
                    if (!long.TryParse(parts[0], out ticks)) continue;
                    if (ticks < sTicks || ticks > eTicks) continue;

                    StagedChatMessage m = new StagedChatMessage();
                    m.TimestampTicksLocal = ticks;
                    m.Hash = parts[1];
                    if (parts.Length >= 4)
                    {
                        m.Sender = parts[2];
                        m.Text = parts[3];
                    }
                    else
                    {
                        m.Sender = string.Empty;
                        m.Text = parts[2];
                    }
                    result.Add(m);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("AgentWeChatClient query messages failed for " + appId, ex);
            }
            return result;
        }

        public static int ExportMarkdownForRange(string appId, string windowName, DateTime startLocal, DateTime endLocal, string outputMdPath)
        {
            List<StagedChatMessage> msgs = QueryMessagesForRange(appId, startLocal, endLocal);
            if (msgs.Count == 0) return 0;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("# {0} 聊天记录 ({1:yyyy-MM-dd HH:mm} - {2:HH:mm})\r\n\r\n", windowName, startLocal, endLocal);
            sb.AppendFormat("> 采集时间：{0:yyyy-MM-dd HH:mm:ss}（系统本地时间） · 共 {1} 条记录\r\n\r\n", DateTime.Now, msgs.Count);
            for (int i = 0; i < msgs.Count; i++)
            {
                DateTime ts = new DateTime(msgs[i].TimestampTicksLocal);
                if (!string.IsNullOrEmpty(msgs[i].Sender))
                {
                    sb.AppendFormat("- **[{0:HH:mm}] {1}**：{2}\r\n", ts, msgs[i].Sender, msgs[i].Text);
                }
                else
                {
                    sb.AppendFormat("- **[{0:HH:mm}]**：{1}\r\n", ts, msgs[i].Text);
                }
            }
            string dir = Path.GetDirectoryName(outputMdPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outputMdPath, sb.ToString(), new UTF8Encoding(true));
            return msgs.Count;
        }

        public static List<StagedFileRecord> QueryStagedFiles(string appId, DateTime startLocal, DateTime endLocal)
        {
            Dictionary<string, StagedFileRecord> latestByPath = new Dictionary<string, StagedFileRecord>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = GetFilesIndexPath(appId);
                if (!File.Exists(path)) return new List<StagedFileRecord>();
                string stageDir = GetAppStagingDir(appId);
                long sTicks = startLocal.Ticks;
                long eTicks = endLocal.Ticks;

                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    StagedFileRecord rec = ParseIndexLine(lines[i]);
                    if (rec == null) continue;
                    if (rec.TimestampTicksLocal < sTicks || rec.TimestampTicksLocal > eTicks) continue;
                    string abs = Path.Combine(stageDir, rec.StoredRelativePath.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(abs)) continue;
                    string key = !string.IsNullOrEmpty(rec.Sha256) ? rec.Sha256 : rec.StoredRelativePath;
                    latestByPath[key] = rec;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("AgentWeChatClient query files failed for " + appId, ex);
            }
            return new List<StagedFileRecord>(latestByPath.Values);
        }

        private static StagedFileRecord ParseIndexLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] p = line.Split('\t');
            if (p.Length < 7) return null;
            long ticks;
            long sz;
            if (!long.TryParse(p[0], out ticks)) return null;
            if (!long.TryParse(p[6], out sz)) sz = 0;
            StagedFileRecord rec = new StagedFileRecord();
            rec.TimestampTicksLocal = ticks;
            rec.Category = p[1];
            rec.Sha256 = p[2];
            rec.LogicalKey = p[3];
            rec.StoredRelativePath = p[4];
            rec.OriginalFileName = p[5];
            rec.SizeBytes = sz;
            return rec;
        }

        private AppDedupCache GetOrCreateDedupCache(string appId)
        {
            lock (_stateLock)
            {
                AppDedupCache cache;
                if (!_dedupCaches.TryGetValue(appId, out cache))
                {
                    cache = new AppDedupCache();
                    _dedupCaches[appId] = cache;
                }
                return cache;
            }
        }

        private static void EnsureCacheLoadedLocked(string appId, AppDedupCache cache)
        {
            if (cache.Loaded) return;
            cache.Loaded = true;
            try
            {
                string msgPath = GetMessagesLogPath(appId);
                if (File.Exists(msgPath))
                {
                    string[] lines = File.ReadAllLines(msgPath, Encoding.UTF8);
                    int start = Math.Max(0, lines.Length - MaxFingerprintsPerApp);
                    for (int i = start; i < lines.Length; i++)
                    {
                        string[] parts = lines[i].Split(new char[] { '\t' }, 3);
                        if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                            AddMessageKeyLocked(cache, parts[1]);
                    }
                }
                string idxPath = GetFilesIndexPath(appId);
                if (File.Exists(idxPath))
                {
                    string[] lines = File.ReadAllLines(idxPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        StagedFileRecord rec = ParseIndexLine(lines[i]);
                        if (rec != null && !string.IsNullOrEmpty(rec.Sha256))
                            cache.FileSha256s.Add(rec.Sha256);
                    }
                }
            }
            catch { }
        }

        private static void AddMessageKeyLocked(AppDedupCache cache, string key)
        {
            if (string.IsNullOrEmpty(key) || cache.MessageKeys.Contains(key)) return;
            cache.MessageKeys.Add(key);
            cache.MessageOrder.Enqueue(key);
            while (cache.MessageOrder.Count > MaxFingerprintsPerApp)
            {
                string old = cache.MessageOrder.Dequeue();
                cache.MessageKeys.Remove(old);
            }
        }

        private void SetState(AgentWeChatConnectionState st, string accountId, string message)
        {
            bool changed;
            lock (_stateLock)
            {
                changed = (_connState != st) ||
                          !string.Equals(_connMessage, message ?? string.Empty, StringComparison.Ordinal) ||
                          (!string.IsNullOrEmpty(accountId) && !string.Equals(_resolvedAccountId, accountId, StringComparison.Ordinal));
                _connState = st;
                _connMessage = message ?? string.Empty;
                if (!string.IsNullOrEmpty(accountId)) _resolvedAccountId = accountId;
            }
            if (changed) RaiseConnectionState(st, accountId, message);
        }

        private void RaiseConnectionState(AgentWeChatConnectionState st, string accountId, string message)
        {
            Action<AgentWeChatStatusSnapshot> h = ConnectionStateChanged;
            if (h != null)
            {
                AgentWeChatStatusSnapshot snap = new AgentWeChatStatusSnapshot();
                snap.State = st;
                snap.AccountId = accountId ?? string.Empty;
                snap.Message = message ?? string.Empty;
                snap.LastEventLocal = _lastEventLocal;
                h(snap);
            }
        }

        private void RaiseError(string key, string err)
        {
            Action<string, string> h = ErrorOccurred;
            if (h != null) h(key, err);
        }

        private void RaiseRecovered(string key)
        {
            Action<string> h = Recovered;
            if (h != null) h(key);
        }

        // ============================================================
        // HTTP / JSON / utility helpers (strict C# 5.0, zero NuGet)
        // ============================================================
        private static HttpClient CreateHttpClient(string bearerToken, TimeSpan timeout)
        {
            HttpClient client = new HttpClient();
            client.Timeout = timeout;
            if (!string.IsNullOrEmpty(bearerToken))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            }
            return client;
        }

        private static Dictionary<string, object> GetJsonDict(HttpClient client, string url, CancellationToken ct)
        {
            try
            {
                using (HttpResponseMessage resp = client.GetAsync(url, ct).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    string text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return ParseJsonDict(text);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> PostJsonDict(HttpClient client, string url, Dictionary<string, object> body, CancellationToken ct)
        {
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                string json = js.Serialize(body);
                using (StringContent sc = new StringContent(json, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = client.PostAsync(url, sc, ct).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    string text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return ParseJsonDict(text);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> ParseJsonDict(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                return js.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return string.Empty;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return string.Empty;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null || string.IsNullOrEmpty(key)) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }

        private static object[] GetArray(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v as object[];
        }

        private static DateTime ParseCreatedAtLocal(string raw)
        {
            if (!string.IsNullOrEmpty(raw))
            {
                DateTimeOffset dto;
                if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dto))
                    return dto.LocalDateTime;
                long unix;
                if (long.TryParse(raw, out unix) && unix > 1000000000L)
                {
                    if (unix > 100000000000L) unix = unix / 1000L;
                    DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    return epoch.AddSeconds(unix).ToLocalTime();
                }
            }
            return DateTime.Now;
        }

        private static string ExtensionFromContentType(string ct, string kind)
        {
            string c = (ct ?? string.Empty).ToLowerInvariant();
            if (c.IndexOf("png", StringComparison.Ordinal) >= 0) return ".png";
            if (c.IndexOf("gif", StringComparison.Ordinal) >= 0) return ".gif";
            if (c.IndexOf("webp", StringComparison.Ordinal) >= 0) return ".webp";
            if (c.IndexOf("jpeg", StringComparison.Ordinal) >= 0 || c.IndexOf("jpg", StringComparison.Ordinal) >= 0) return ".jpg";
            if (c.IndexOf("mp4", StringComparison.Ordinal) >= 0) return ".mp4";
            if (c.IndexOf("pdf", StringComparison.Ordinal) >= 0) return ".pdf";
            if (kind == "image") return ".jpg";
            if (kind == "video") return ".mp4";
            return ".bin";
        }

        private static string ComputeSha256Hex(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
                return BytesToHexLower(sha.ComputeHash(bytes));
            }
        }

        private static string BytesToHexLower(byte[] hash)
        {
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        private static void WaitWithCancel(int seconds, CancellationToken ct)
        {
            if (seconds <= 0) return;
            try { ct.WaitHandle.WaitOne(seconds * 1000); }
            catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            CancellationTokenSource cts;
            lock (_stateLock)
            {
                cts = _loopCts;
                _loopCts = null;
                _loopTask = null;
            }
            if (cts != null)
            {
                try { cts.Cancel(); cts.Dispose(); } catch { }
            }
        }
    }
}
