// GravityCore v1.1.4 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WindowDockHub
{
    public class LinkRedirectContext
    {
        public string SourceAppId { get; set; }
        public string TargetBrowserAppId { get; set; }
        public string TargetUrl { get; set; }
        public DateTime TimestampUtc { get; set; }
        public bool IsAuthFlow { get; set; }
        public bool ReturnScheduled { get; set; }

        public bool IsExpired(TimeSpan ttl)
        {
            return (DateTime.UtcNow - TimestampUtc) > ttl;
        }
    }

    public class LinkRedirectRouter : IDisposable
    {
        private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);
        private const int DefaultDelayedReturnMs = 650;
        private const uint NativeRedirectInputWindowMs = 4000;
        private const double EmbedCooldownSeconds = 3.0;
        private const int BridgePort = 47892;

        private static readonly HashSet<string> StandardNonCustomSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "http", "https", "about", "data", "blob", "javascript",
            "file", "edge", "chrome", "chrome-extension", "devtools",
            "view-source", "mailto", "tel"
        };

        private static readonly string[] AuthUrlKeywords = new string[]
        {
            "oauth", "authorize", "authorization", "login", "signin", "sign-in", "log-in",
            "auth/", "/auth", "sso", "saml", "openid", "oidc", "callback",
            "redirect_uri=", "return_url=", "continue=", "state=", "response_type=",
            "client_id=", "code_challenge=", "token=", "consent", "authenticate",
            "device/activate", "login/device"
        };

        private static readonly string[] AuthTitleKeywords = new string[]
        {
            "sign in", "log in", "authorize", "authorization", "oauth", "authenticate",
            "single sign-on", "sso", "登录", "授权", "身份验证", "账号认证"
        };

        private static readonly string[] AuthCompletionKeywords = new string[]
        {
            "authorized", "authorization successful", "authorization complete",
            "authentication complete", "authentication successful", "authenticated",
            "login successful", "sign-in successful", "signed in successfully",
            "you can close this window", "you may close this window",
            "you can now close", "close this tab", "close this window",
            "successfully connected", "successfully signed in", "successfully logged in",
            "oauth callback",
            "授权成功", "认证成功", "登录成功", "验证成功", "绑定成功",
            "可以关闭此窗口", "可以关闭此页面", "可关闭此窗口", "可关闭此页面",
            "请关闭此窗口", "返回应用"
        };

        private static readonly string[] MediaSiteKeywords = new string[]
        {
            "youtube", "bilibili", "哔哩哔哩", "spotify", "网易云音乐", "qq音乐",
            "apple music", "twitch", "斗鱼", "虎牙", "soundcloud", "tiktok", "抖音"
        };

        private static readonly string[] NewTabOrLoadingKeywords = new string[]
        {
            "untitled", "无标题", "new tab", "新标签页", "loading", "正在加载"
        };

        private static readonly Regex TitleUnreadPrefixRegex = new Regex(@"^\(\d+\)\s*", RegexOptions.Compiled);
        private static readonly Regex ExePathFromCmdRegex = new Regex("^\\s*\"([^\"]+\\.exe)\"|^\\s*([^\\s\"]+\\.exe)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private class BrowserTitleState
        {
            public string BaseTitle = string.Empty;
            public string SiteName = string.Empty;
        }

        private readonly Dispatcher _dispatcher;
        private readonly Func<List<ManagedAppState>> _getApps;
        private readonly Func<string> _getActiveAppId;
        private readonly Func<string, bool> _isAppBeingViewed;
        private readonly Action<string, bool> _switchAndFocusApp;
        private readonly Action<string> _emitStatus;

        private readonly Dictionary<string, BrowserTitleState> _titleStates = new Dictionary<string, BrowserTitleState>(StringComparer.OrdinalIgnoreCase);
        private volatile IntPtr[] _trackedBrowserHwnds = new IntPtr[0];
        private DateTime _suppressUntilUtc = DateTime.MinValue;

        private LinkRedirectContext _context;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _returnTimer;
        private int _returnToken;

        private NativeMethods.WinEventDelegate _winEventDelegate;
        private IntPtr _fgHook;
        private IntPtr _nameHook;
        private bool _disposed;

        public LinkRedirectContext CurrentContext
        {
            get
            {
                if (_context != null && _context.IsExpired(DefaultTtl))
                {
                    ClearContext();
                    return null;
                }
                return _context;
            }
        }

        public LinkRedirectRouter(
            Dispatcher dispatcher,
            Func<List<ManagedAppState>> getApps,
            Func<string> getActiveAppId,
            Func<string, bool> isAppBeingViewed,
            Action<string, bool> switchAndFocusApp,
            Action<string> emitStatus)
        {
            _dispatcher = dispatcher;
            _getApps = getApps;
            _getActiveAppId = getActiveAppId;
            _isAppBeingViewed = isAppBeingViewed;
            _switchAndFocusApp = switchAndFocusApp;
            _emitStatus = emitStatus;
        }

        public void Start()
        {
            if (_disposed) return;

            _suppressUntilUtc = DateTime.UtcNow.AddSeconds(EmbedCooldownSeconds);
            RefreshTrackedBrowserHwnds();

            if (_winEventDelegate == null)
            {
                _winEventDelegate = new NativeMethods.WinEventDelegate(OnWinEvent);
                try
                {
                    _fgHook = NativeMethods.SetWinEventHook(
                        NativeMethods.EVENT_SYSTEM_FOREGROUND,
                        NativeMethods.EVENT_SYSTEM_FOREGROUND,
                        IntPtr.Zero,
                        _winEventDelegate,
                        0,
                        0,
                        NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
                }
                catch { }
                try
                {
                    _nameHook = NativeMethods.SetWinEventHook(
                        NativeMethods.EVENT_OBJECT_NAMECHANGE,
                        NativeMethods.EVENT_OBJECT_NAMECHANGE,
                        IntPtr.Zero,
                        _winEventDelegate,
                        0,
                        0,
                        NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
                }
                catch { }
            }

            if (_pollTimer == null && _dispatcher != null)
            {
                _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
                _pollTimer.Interval = TimeSpan.FromMilliseconds(250);
                _pollTimer.Tick += OnPollTick;
                _pollTimer.Start();
            }
        }

        public void NotifyAppEmbedded()
        {
            if (_disposed) return;
            _suppressUntilUtc = DateTime.UtcNow.AddSeconds(EmbedCooldownSeconds);
            if (_dispatcher != null && !_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(RefreshTrackedBrowserHwnds));
            }
            else
            {
                RefreshTrackedBrowserHwnds();
            }
        }

        private void RefreshTrackedBrowserHwnds()
        {
            if (_disposed || _getApps == null) return;
            List<ManagedAppState> apps = _getApps();
            if (apps == null || apps.Count == 0)
            {
                _trackedBrowserHwnds = new IntPtr[0];
                return;
            }

            List<IntPtr> list = new List<IntPtr>();
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !st.IsRunning) continue;
                if (st.Config.IsWebView || !IsSupportedBrowserApp(st.Config)) continue;
                if (st.Pane != null && st.Pane.IsValid && st.Pane.ChildHwnd != IntPtr.Zero)
                {
                    list.Add(st.Pane.ChildHwnd);
                }
            }
            _trackedBrowserHwnds = list.ToArray();
        }

        private bool IsTrackedBrowserHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr[] arr = _trackedBrowserHwnds;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] == hwnd) return true;
            }
            return false;
        }

        public void BeginRedirect(string sourceAppId, string targetBrowserAppId, string targetUrl, bool forceAuthFlow)
        {
            if (_disposed || string.IsNullOrEmpty(targetBrowserAppId)) return;
            if (string.Equals(sourceAppId, targetBrowserAppId, StringComparison.OrdinalIgnoreCase)) return;

            StopReturnTimer();
            _returnToken++;

            bool isAuth = forceAuthFlow || IsAuthFlowUrl(targetUrl);
            _context = new LinkRedirectContext
            {
                SourceAppId = sourceAppId ?? string.Empty,
                TargetBrowserAppId = targetBrowserAppId,
                TargetUrl = targetUrl ?? string.Empty,
                TimestampUtc = DateTime.UtcNow,
                IsAuthFlow = isAuth,
                ReturnScheduled = false
            };

            Logger.Info("LinkRedirectContext started: source=" + _context.SourceAppId +
                        " browser=" + _context.TargetBrowserAppId +
                        " auth=" + (_context.IsAuthFlow ? "1" : "0") +
                        " url=" + _context.TargetUrl);
        }

        public void ClearContext()
        {
            _context = null;
            _returnToken++;
            StopReturnTimer();
        }

        public void NotifyManualSwitch(string newActiveAppId)
        {
            if (_context == null) return;
            if (!string.Equals(newActiveAppId, _context.TargetBrowserAppId, StringComparison.OrdinalIgnoreCase))
            {
                ClearContext();
            }
        }

        public void HandleCustomProtocol(string protocolUri)
        {
            if (_disposed || string.IsNullOrEmpty(protocolUri)) return;
            string scheme;
            if (!IsCustomProtocolUri(protocolUri, out scheme)) return;

            List<ManagedAppState> apps = _getApps != null ? _getApps() : null;
            if (apps == null || apps.Count == 0) return;

            LinkRedirectContext ctx = CurrentContext;
            string fallbackSource = (ctx != null) ? ctx.SourceAppId : null;
            string matchedAppId = ResolveAppIdForCustomScheme(scheme, apps, fallbackSource);
            if (string.IsNullOrEmpty(matchedAppId)) return;

            Logger.Info("Custom protocol redirect return: scheme=" + scheme + " -> app=" + matchedAppId);
            ClearContext();
            if (_switchAndFocusApp != null)
            {
                _switchAndFocusApp(matchedAppId, true);
            }
        }

        public void EvaluateBrowserNavigation(string browserAppId, string url, string title, bool isNewTab)
        {
            if (_disposed || string.IsNullOrEmpty(browserAppId)) return;

            string activeId = _getActiveAppId != null ? _getActiveAppId() : null;
            bool isBrowserViewed = (_isAppBeingViewed != null && _isAppBeingViewed(browserAppId)) ||
                                   string.Equals(activeId, browserAppId, StringComparison.OrdinalIgnoreCase);

            // Outbound detection when a new tab opens inside a background embedded browser
            if (isNewTab && !string.IsNullOrEmpty(url) && !isBrowserViewed && !string.IsNullOrEmpty(activeId))
            {
                List<ManagedAppState> apps = _getApps != null ? _getApps() : null;
                ManagedAppState activeApp = FindAppById(apps, activeId);
                if (activeApp != null && activeApp.Config != null &&
                    !IsSupportedBrowserApp(activeApp.Config) &&
                    !string.Equals(activeId, browserAppId, StringComparison.OrdinalIgnoreCase))
                {
                    BeginRedirect(activeId, browserAppId, url, false);
                    Logger.Info("LinkRedirect outbound (Extension:NewTab): source=" + activeId + " -> browser=" + browserAppId + " url=" + url);
                    if (_switchAndFocusApp != null)
                    {
                        _switchAndFocusApp(browserAppId, false);
                    }
                    return;
                }
            }

            LinkRedirectContext ctx = CurrentContext;
            if (ctx == null) return;
            if (!string.Equals(ctx.TargetBrowserAppId, browserAppId, StringComparison.OrdinalIgnoreCase)) return;

            if (!string.IsNullOrEmpty(url) && IsAuthFlowUrl(url))
            {
                ctx.IsAuthFlow = true;
            }
            if (!ctx.IsAuthFlow && !string.IsNullOrEmpty(title) && LooksLikeAuthTitle(title))
            {
                ctx.IsAuthFlow = true;
            }

            if (ctx.IsAuthFlow && !ctx.ReturnScheduled && IsAuthCompletionSignal(url, title))
            {
                ScheduleDelayedReturn(DefaultDelayedReturnMs);
            }
        }

        private void ScheduleDelayedReturn(int delayMs)
        {
            LinkRedirectContext ctx = CurrentContext;
            if (ctx == null || string.IsNullOrEmpty(ctx.SourceAppId) || _dispatcher == null) return;

            ctx.ReturnScheduled = true;
            int token = ++_returnToken;
            string sourceId = ctx.SourceAppId;

            StopReturnTimer();
            _returnTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher);
            _returnTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(150, delayMs));
            _returnTimer.Tick += delegate(object s, EventArgs e)
            {
                StopReturnTimer();
                if (_disposed || _returnToken != token) return;
                LinkRedirectContext cur = CurrentContext;
                if (cur == null || !string.Equals(cur.SourceAppId, sourceId, StringComparison.OrdinalIgnoreCase)) return;

                ClearContext();
                Logger.Info("Auth completion delayed return -> app=" + sourceId);
                if (_switchAndFocusApp != null)
                {
                    _switchAndFocusApp(sourceId, true);
                }
            };
            _returnTimer.Start();
        }

        private void StopReturnTimer()
        {
            if (_returnTimer != null)
            {
                try { _returnTimer.Stop(); } catch { }
                _returnTimer = null;
            }
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed || hwnd == IntPtr.Zero || idObject != NativeMethods.OBJID_WINDOW) return;

            if (eventType == NativeMethods.EVENT_OBJECT_NAMECHANGE)
            {
                // Fast lock-free filter: only handle title changes on tracked embedded browser HWNDs
                if (!IsTrackedBrowserHwnd(hwnd)) return;
                if (_dispatcher == null) return;
                IntPtr capHwnd = hwnd;
                _dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate()
                {
                    if (_disposed) return;
                    HandleBrowserTitleChangedByHwnd(capHwnd, "WinEvent:NameChange");
                }));
                return;
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_FOREGROUND)
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || _dispatcher == null) return;
                _dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate()
                {
                    if (_disposed) return;
                    HandleForegroundEventOnUiThread(pid);
                }));
            }
        }

        private void HandleBrowserTitleChangedByHwnd(IntPtr hwnd, string triggerSource)
        {
            if (_disposed || _getApps == null || hwnd == IntPtr.Zero) return;
            List<ManagedAppState> apps = _getApps();
            if (apps == null || apps.Count == 0) return;

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !st.IsRunning) continue;
                if (st.Config.IsWebView || !IsSupportedBrowserApp(st.Config)) continue;
                if (st.Pane != null && st.Pane.IsValid && st.Pane.ChildHwnd == hwnd)
                {
                    InspectBrowserState(st, apps, triggerSource);
                    return;
                }
            }
        }

        private void HandleForegroundEventOnUiThread(uint pid)
        {
            if (_disposed || _getApps == null) return;
            if (DateTime.UtcNow < _suppressUntilUtc) return;

            List<ManagedAppState> apps = _getApps();
            if (apps == null || apps.Count == 0) return;

            ManagedAppState hit = FindAppByPid(apps, pid);
            if (hit == null || hit.Config == null) return;

            string hitId = hit.Config.Id;
            string activeId = _getActiveAppId != null ? _getActiveAppId() : null;
            bool isHitViewed = (_isAppBeingViewed != null && _isAppBeingViewed(hitId)) ||
                               string.Equals(activeId, hitId, StringComparison.OrdinalIgnoreCase);

            LinkRedirectContext ctx = CurrentContext;

            // Strict return rule: only when IsAuthFlow == true AND hit app is strictly the recorded SourceAppId
            if (ctx != null && ctx.IsAuthFlow && !string.IsNullOrEmpty(ctx.SourceAppId) && !string.IsNullOrEmpty(ctx.TargetBrowserAppId))
            {
                bool viewingTargetBrowser = (_isAppBeingViewed != null && _isAppBeingViewed(ctx.TargetBrowserAppId)) ||
                                            string.Equals(activeId, ctx.TargetBrowserAppId, StringComparison.OrdinalIgnoreCase);
                if (viewingTargetBrowser && string.Equals(hitId, ctx.SourceAppId, StringComparison.OrdinalIgnoreCase))
                {
                    Logger.Info("WinEvent foreground return -> source app=" + hitId);
                    ClearContext();
                    if (_switchAndFocusApp != null)
                    {
                        _switchAndFocusApp(hitId, true);
                    }
                    return;
                }
            }

            // Outbound supplement: background embedded browser itself gained foreground right after user input
            if (!isHitViewed &&
                IsSupportedBrowserApp(hit.Config) &&
                hit.IsEmbedded &&
                !string.IsNullOrEmpty(activeId) &&
                !string.Equals(activeId, hitId, StringComparison.OrdinalIgnoreCase) &&
                NativeMethods.GetLastInputAgeMs() <= NativeRedirectInputWindowMs)
            {
                ManagedAppState activeApp = FindAppById(apps, activeId);
                if (activeApp != null && activeApp.Config != null && !IsSupportedBrowserApp(activeApp.Config))
                {
                    string title = (hit.Pane != null && hit.Pane.IsValid)
                        ? NativeMethods.GetWindowTitleText(hit.Pane.ChildHwnd)
                        : string.Empty;
                    bool looksAuth = !string.IsNullOrEmpty(title) && LooksLikeAuthTitle(title);
                    BeginRedirect(activeId, hitId, string.Empty, looksAuth);
                    Logger.Info("LinkRedirect outbound (WinEvent:Foreground): source=" + activeId + " -> browser=" + hitId + " auth=" + (looksAuth ? "1" : "0"));
                    if (_switchAndFocusApp != null)
                    {
                        _switchAndFocusApp(hitId, false);
                    }
                }
            }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (_disposed || _getApps == null) return;

            LinkRedirectContext unused = CurrentContext; // Expire stale context automatically
            RefreshTrackedBrowserHwnds();

            List<ManagedAppState> apps = _getApps();
            if (apps == null || apps.Count == 0) return;

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !st.IsRunning) continue;
                if (st.Config.IsWebView || !IsSupportedBrowserApp(st.Config)) continue;
                if (st.Pane == null || !st.Pane.IsValid) continue;

                InspectBrowserState(st, apps, "Poll");
            }
        }

        private void InspectBrowserState(ManagedAppState st, List<ManagedAppState> apps, string triggerSource)
        {
            if (st == null || st.Config == null || st.Pane == null || !st.Pane.IsValid) return;

            string appId = st.Config.Id;
            string rawTitle = NativeMethods.GetWindowTitleText(st.Pane.ChildHwnd);
            if (string.IsNullOrEmpty(rawTitle)) return;

            string siteName;
            string baseTitle = NormalizeBrowserTitle(rawTitle, out siteName);

            BrowserTitleState prev;
            if (!_titleStates.TryGetValue(appId, out prev) || prev == null)
            {
                prev = new BrowserTitleState();
                prev.BaseTitle = baseTitle;
                prev.SiteName = siteName;
                _titleStates[appId] = prev;
                return;
            }

            if (string.Equals(prev.BaseTitle, baseTitle, StringComparison.Ordinal))
                return;

            string prevSite = prev.SiteName;
            prev.BaseTitle = baseTitle;
            prev.SiteName = siteName;

            // During startup / embed cooldown, only update baseline without switching views
            if (DateTime.UtcNow < _suppressUntilUtc)
                return;

            string activeId = _getActiveAppId != null ? _getActiveAppId() : null;
            bool isBrowserViewed = (_isAppBeingViewed != null && _isAppBeingViewed(appId)) ||
                                   string.Equals(activeId, appId, StringComparison.OrdinalIgnoreCase);

            // Outbound: background embedded browser title changed (new tab / external link) right after user input
            if (!isBrowserViewed)
            {
                if (string.IsNullOrEmpty(activeId) || string.Equals(activeId, appId, StringComparison.OrdinalIgnoreCase))
                    return;
                if (NativeMethods.GetLastInputAgeMs() > NativeRedirectInputWindowMs)
                    return;

                ManagedAppState activeApp = FindAppById(apps, activeId);
                if (activeApp == null || activeApp.Config == null || IsSupportedBrowserApp(activeApp.Config))
                    return;

                bool isNewTab = IsNewTabOrLoadingTitle(baseTitle);
                bool isSameMediaSite = !string.IsNullOrEmpty(siteName) &&
                                       string.Equals(prevSite, siteName, StringComparison.OrdinalIgnoreCase) &&
                                       IsMediaSiteName(siteName);

                if (isNewTab || !isSameMediaSite)
                {
                    bool looksAuth = LooksLikeAuthTitle(baseTitle);
                    BeginRedirect(activeId, appId, string.Empty, looksAuth);
                    Logger.Info("LinkRedirect outbound (" + triggerSource + "): source=" + activeId +
                                " -> browser=" + appId +
                                " title=" + baseTitle +
                                " auth=" + (looksAuth ? "1" : "0"));
                    if (_switchAndFocusApp != null)
                    {
                        _switchAndFocusApp(appId, false);
                    }
                }
                return;
            }

            // Active browser with valid redirect context -> track auth promotion & completion
            LinkRedirectContext ctx = CurrentContext;
            if (ctx != null && string.Equals(ctx.TargetBrowserAppId, appId, StringComparison.OrdinalIgnoreCase))
            {
                if (!ctx.IsAuthFlow && LooksLikeAuthTitle(baseTitle))
                {
                    ctx.IsAuthFlow = true;
                }
                if (ctx.IsAuthFlow && !ctx.ReturnScheduled && IsAuthCompletionSignal(string.Empty, rawTitle))
                {
                    ScheduleDelayedReturn(DefaultDelayedReturnMs);
                }
            }
        }

        private static bool IsMediaSiteName(string siteName)
        {
            if (string.IsNullOrEmpty(siteName)) return false;
            string lower = siteName.ToLowerInvariant();
            for (int i = 0; i < MediaSiteKeywords.Length; i++)
            {
                if (lower.IndexOf(MediaSiteKeywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        public static bool IsNewTabOrLoadingTitle(string baseTitle)
        {
            if (string.IsNullOrEmpty(baseTitle)) return false;
            string lower = baseTitle.Trim().ToLowerInvariant();
            if (lower.StartsWith("http://", StringComparison.Ordinal) ||
                lower.StartsWith("https://", StringComparison.Ordinal))
                return true;

            for (int i = 0; i < NewTabOrLoadingKeywords.Length; i++)
            {
                if (lower.IndexOf(NewTabOrLoadingKeywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }

            // Domain/path loading text like "github.com/owner/repo"
            if (lower.IndexOf(' ') < 0 && lower.IndexOf('.') > 0 && lower.IndexOf('/') > 0)
                return true;

            return false;
        }

        private static ManagedAppState FindAppById(List<ManagedAppState> apps, string appId)
        {
            if (apps == null || string.IsNullOrEmpty(appId)) return null;
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st != null && st.Config != null && string.Equals(st.Config.Id, appId, StringComparison.OrdinalIgnoreCase))
                    return st;
            }
            return null;
        }

        private static ManagedAppState FindAppByPid(List<ManagedAppState> apps, uint pid)
        {
            if (apps == null || pid == 0) return null;
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || st.Config.IsWebView) continue;
                if (st.Pane != null && st.Pane.IsValid && st.Pane.ChildPid == pid) return st;
                if (st.Pid == pid) return st;
            }
            return null;
        }

        public static bool IsCustomProtocolUri(string uriText, out string scheme)
        {
            scheme = string.Empty;
            if (string.IsNullOrEmpty(uriText)) return false;
            string s = uriText.Trim();
            int colon = s.IndexOf(':');
            if (colon <= 1) return false;

            string candidate = s.Substring(0, colon).ToLowerInvariant();
            char c0 = candidate[0];
            if (c0 < 'a' || c0 > 'z') return false;
            for (int i = 1; i < candidate.Length; i++)
            {
                char c = candidate[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '-' || c == '.';
                if (!ok) return false;
            }

            if (StandardNonCustomSchemes.Contains(candidate)) return false;
            scheme = candidate;
            return true;
        }

        public static bool IsAuthFlowUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string lower = url.ToLowerInvariant();
            for (int i = 0; i < AuthUrlKeywords.Length; i++)
            {
                if (lower.IndexOf(AuthUrlKeywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        public static bool LooksLikeAuthTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            string lower = title.ToLowerInvariant();
            for (int i = 0; i < AuthTitleKeywords.Length; i++)
            {
                if (lower.IndexOf(AuthTitleKeywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        public static bool IsLocalCallbackUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
                return false;

            string host = (uri.Host ?? string.Empty).ToLowerInvariant();
            bool isLoopback = host == "localhost" || host == "127.0.0.1" || host == "::1";
            if (!isLoopback) return false;

            // Ignore GravityCore's own browser extension bridge port
            if (uri.Port == BridgePort) return false;
            return true;
        }

        public static bool IsAuthCompletionSignal(string url, string title)
        {
            if (!string.IsNullOrEmpty(url) && IsLocalCallbackUrl(url))
                return true;

            if (!string.IsNullOrEmpty(title))
            {
                string tLower = title.ToLowerInvariant();
                if ((tLower.IndexOf("localhost:", StringComparison.Ordinal) >= 0 ||
                     tLower.IndexOf("127.0.0.1:", StringComparison.Ordinal) >= 0) &&
                    tLower.IndexOf(":" + BridgePort.ToString(), StringComparison.Ordinal) < 0)
                {
                    return true;
                }

                for (int i = 0; i < AuthCompletionKeywords.Length; i++)
                {
                    if (tLower.IndexOf(AuthCompletionKeywords[i], StringComparison.Ordinal) >= 0)
                        return true;
                }
            }

            if (!string.IsNullOrEmpty(url))
            {
                string uLower = url.ToLowerInvariant();
                if (uLower.IndexOf("/success", StringComparison.Ordinal) >= 0 &&
                    (uLower.IndexOf("auth", StringComparison.Ordinal) >= 0 ||
                     uLower.IndexOf("login", StringComparison.Ordinal) >= 0 ||
                     uLower.IndexOf("oauth", StringComparison.Ordinal) >= 0))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsSupportedBrowserApp(AppItemConfig cfg)
        {
            if (cfg == null || cfg.IsWebView) return false;
            if (AppStatusRegistry.IsChromiumBrowserApp(cfg)) return true;
            string hay = ((cfg.ProcessName ?? string.Empty) + " " +
                          (cfg.LaunchPath ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty)).ToLowerInvariant();
            return hay.IndexOf("firefox") >= 0;
        }

        public static bool IsWebViewBrowserFallback(AppItemConfig cfg)
        {
            if (cfg == null || !cfg.IsWebView) return false;
            AppStatusKind kind = AppStatusRegistry.DetectKind(cfg);
            if (AppStatusRegistry.IsAiKind(kind)) return false;

            string hay = ((cfg.Id ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty) + " " +
                          (cfg.WebUrl ?? string.Empty)).ToLowerInvariant();
            return hay.IndexOf("browser") >= 0 ||
                   hay.IndexOf("浏览器") >= 0 ||
                   hay.IndexOf("google.com") >= 0 ||
                   hay.IndexOf("bing.com") >= 0;
        }

        public static string NormalizeBrowserTitle(string rawTitle, out string siteName)
        {
            siteName = string.Empty;
            if (string.IsNullOrEmpty(rawTitle)) return string.Empty;

            string t = rawTitle.Trim();
            t = TitleUnreadPrefixRegex.Replace(t, string.Empty).Trim();

            string[] browserSuffixes = new string[]
            {
                " - Google Chrome",
                " - Microsoft Edge",
                " - Brave",
                " - Mozilla Firefox",
                " - Opera",
                " - Vivaldi",
                " — Mozilla Firefox"
            };
            for (int i = 0; i < browserSuffixes.Length; i++)
            {
                if (t.EndsWith(browserSuffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - browserSuffixes[i].Length).Trim();
                    break;
                }
            }

            string[] seps = new string[] { " - ", " — ", " | ", " · " };
            siteName = t;
            for (int i = 0; i < seps.Length; i++)
            {
                int idx = t.LastIndexOf(seps[i], StringComparison.Ordinal);
                if (idx > 0 && idx + seps[i].Length < t.Length)
                {
                    siteName = t.Substring(idx + seps[i].Length).Trim();
                    break;
                }
            }
            return t;
        }

        public static string ResolveAppIdForCustomScheme(string scheme, List<ManagedAppState> apps, string fallbackSourceAppId)
        {
            if (string.IsNullOrEmpty(scheme) || apps == null || apps.Count == 0)
                return null;

            // 1. Generic Windows registry lookup: HKCU\Software\Classes\<scheme> then HKCR\<scheme>
            string regExe = TryReadSchemeExePath(Registry.CurrentUser, @"Software\Classes\" + scheme + @"\shell\open\command");
            if (string.IsNullOrEmpty(regExe))
            {
                regExe = TryReadSchemeExePath(Registry.ClassesRoot, scheme + @"\shell\open\command");
            }
            if (!string.IsNullOrEmpty(regExe))
            {
                string regProc = string.Empty;
                try { regProc = System.IO.Path.GetFileNameWithoutExtension(regExe); } catch { }
                for (int i = 0; i < apps.Count; i++)
                {
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null || st.Config.IsWebView) continue;
                    if (!string.IsNullOrEmpty(st.Config.LaunchPath) &&
                        string.Equals(st.Config.LaunchPath, regExe, StringComparison.OrdinalIgnoreCase))
                    {
                        return st.Config.Id;
                    }
                    if (!string.IsNullOrEmpty(regProc) &&
                        !string.IsNullOrEmpty(st.Config.ProcessName) &&
                        string.Equals(st.Config.ProcessName, regProc, StringComparison.OrdinalIgnoreCase))
                    {
                        return st.Config.Id;
                    }
                }
            }

            // 2. Direct scheme-to-app name / process / id matching
            string normScheme = scheme.Replace("-", string.Empty).Replace("_", string.Empty).Replace(".", string.Empty).ToLowerInvariant();
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || st.Config.IsWebView) continue;

                string pn = (st.Config.ProcessName ?? string.Empty).Replace("-", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
                string id = (st.Config.Id ?? string.Empty).Replace("-", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
                string nm = (st.Config.Name ?? string.Empty).Replace("-", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();

                if (MatchesSchemeToken(normScheme, pn) || MatchesSchemeToken(normScheme, id) || MatchesSchemeToken(normScheme, nm))
                    return st.Config.Id;
            }

            // 3. Fallback to active unexpired source app
            if (!string.IsNullOrEmpty(fallbackSourceAppId))
            {
                ManagedAppState src = FindAppById(apps, fallbackSourceAppId);
                if (src != null && src.Config != null)
                    return src.Config.Id;
            }

            return null;
        }

        private static bool MatchesSchemeToken(string scheme, string token)
        {
            if (string.IsNullOrEmpty(scheme) || string.IsNullOrEmpty(token)) return false;
            if (string.Equals(scheme, token, StringComparison.OrdinalIgnoreCase)) return true;
            if (scheme.Length >= 3 && token.IndexOf(scheme, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (token.Length >= 3 && scheme.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            // Common short scheme aliases
            if (scheme == "tg" && token.IndexOf("telegram", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if ((scheme == "wechat" || scheme == "weixin") &&
                (token.IndexOf("wechat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 token.IndexOf("weixin", StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            if (scheme == "qq" && token.IndexOf("qq", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string TryReadSchemeExePath(RegistryKey root, string subKeyPath)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKeyPath, false))
                {
                    if (key == null) return string.Empty;
                    object val = key.GetValue(string.Empty);
                    string cmd = val != null ? val.ToString() : string.Empty;
                    if (string.IsNullOrEmpty(cmd)) return string.Empty;
                    Match m = ExePathFromCmdRegex.Match(cmd);
                    if (m.Success)
                    {
                        string g1 = m.Groups[1].Value;
                        return !string.IsNullOrEmpty(g1) ? g1 : m.Groups[2].Value;
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopReturnTimer();
            if (_pollTimer != null)
            {
                try { _pollTimer.Stop(); } catch { }
                _pollTimer = null;
            }
            if (_fgHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWinEvent(_fgHook); } catch { }
                _fgHook = IntPtr.Zero;
            }
            if (_nameHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWinEvent(_nameHook); } catch { }
                _nameHook = IntPtr.Zero;
            }
            _trackedBrowserHwnds = new IntPtr[0];
            _winEventDelegate = null;
            _context = null;
            _titleStates.Clear();
        }
    }
}
