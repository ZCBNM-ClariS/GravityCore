// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WindowDockHub
{
    public class WebViewPane : IDisposable
    {
        private const string WebView2RuntimeDownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

        private readonly string _appId;
        private readonly string _targetUrl;
        private readonly AppItemConfig _appConfig;
        private readonly Border _rootBorder;
        private readonly Grid _rootGrid;
        private readonly WebView2 _webView;
        private Border _fallbackPanel;

        private bool _isDark;
        private bool _isMuted;
        private bool _isHibernated;

        private bool _initialized;
        private bool _initializing;
        private bool _disposed;
        private string _statusScriptId;
        private readonly List<CoreWebView2DownloadOperation> _activeDownloads = new List<CoreWebView2DownloadOperation>();
        private static Task<CoreWebView2Environment> _sharedEnvTask;

        public event Action<string, AppWorkStatus> WorkStatusReported;
        public event Action<string, bool, double, int> DownloadStateReported;
        public event Action<string, string> DownloadCompletedReported;
        public event Action<string> ExternalUrlRequested;
        public event Action<string, string> ExternalUrlFromAppRequested;
        public event Action<string, string> CustomProtocolRequested;
        public event Action<string, string, string> NavigationStateReported;
        public event Action<string> ReadyNotified;

        public string AppId
        {
            get { return _appId; }
        }

        public string TargetUrl
        {
            get { return _targetUrl; }
        }

        public string CurrentUrl
        {
            get
            {
                try
                {
                    if (!_disposed && _webView.CoreWebView2 != null && !string.IsNullOrEmpty(_webView.CoreWebView2.Source))
                        return _webView.CoreWebView2.Source;
                }
                catch { }
                return _targetUrl;
            }
        }

        public bool AppliesGeminiWidescreen
        {
            get { return false; }
        }

        public bool IsHibernated
        {
            get { return _isHibernated; }
        }

        public FrameworkElement RootElement
        {
            get { return _rootBorder; }
        }

        public bool IsReady
        {
            get { return _initialized && !_disposed && _webView.CoreWebView2 != null; }
        }

        public bool IsValid
        {
            get { return !_disposed; }
        }

        public WebViewPane(
            string appId,
            string url,
            bool applyGeminiWidescreen,
            bool isDark,
            bool widescreenEnabled,
            int widthPercent,
            int maxWidthPx)
            : this(null, appId, url, isDark)
        {
        }

        public WebViewPane(AppItemConfig appConfig, string appId, string url, bool isDark)
        {
            _appConfig = appConfig;
            _appId = appId ?? string.Empty;
            _targetUrl = NormalizeUrl(url);
            _isDark = isDark;
            _isMuted = appConfig != null && appConfig.IsMuted;

            _rootBorder = new Border();
            _rootBorder.Background = GetBackdropBrush(isDark);
            _rootBorder.Visibility = Visibility.Collapsed;
            _rootBorder.SnapsToDevicePixels = true;
            _rootBorder.UseLayoutRounding = true;
            _rootBorder.BorderThickness = new Thickness(0);

            _rootGrid = new Grid();
            _rootGrid.Background = GetBackdropBrush(isDark);
            _webView = new WebView2();
            _webView.Margin = new Thickness(0);
            _webView.DefaultBackgroundColor = isDark
                ? System.Drawing.Color.FromArgb(255, 19, 19, 20)
                : System.Drawing.Color.FromArgb(255, 240, 244, 251);
            _webView.HorizontalAlignment = HorizontalAlignment.Stretch;
            _webView.VerticalAlignment = VerticalAlignment.Stretch;

            _rootGrid.Children.Add(_webView);
            _rootBorder.Child = _rootGrid;
        }

        public static string NormalizeUrl(string url)
        {
            string u = (url ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(u)) return ConfigStore.DefaultGeminiUrl;
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                u = "https://" + u;
            }
            return u;
        }

        private static Brush GetBackdropBrush(bool isDark)
        {
            return isDark ? UiPalette.Brush("#131314") : UiPalette.Brush("#F0F4FB");
        }

        public void EnsureInitializedAsync()
        {
            if (_initialized || _initializing || _disposed) return;
            _initializing = true;
            InitializeInternalAsync();
        }

        private async void InitializeInternalAsync()
        {
            try
            {
                if (_sharedEnvTask == null)
                {
                    CoreWebView2EnvironmentOptions options = new CoreWebView2EnvironmentOptions();
                    _sharedEnvTask = CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2UserDataDir, options);
                }

                CoreWebView2Environment env = await _sharedEnvTask;
                if (_disposed) return;

                await _webView.EnsureCoreWebView2Async(env);
                if (_disposed || _webView.CoreWebView2 == null) return;

                CoreWebView2 core = _webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = true;
                core.Settings.IsWebMessageEnabled = true;

                core.NewWindowRequested += OnNewWindowRequested;
                core.NavigationStarting += OnNavigationStarting;
                core.SourceChanged += OnSourceChanged;
                core.DocumentTitleChanged += OnDocumentTitleChanged;
                core.NavigationCompleted += OnNavigationCompleted;
                core.WebMessageReceived += OnWebMessageReceived;
                core.DownloadStarting += OnDownloadStarting;
                core.IsMuted = _isMuted;

                _initialized = true;

                // v1.1.0: Gemini widescreen patch permanently disabled; only attach configurable AI status probes
                await RegisterStatusMonitorScriptAsync(core);

                ApplyCoreTheme();
                core.Navigate(_targetUrl);
                Logger.Info("WebViewPane initialized: appId=" + _appId + " url=" + _targetUrl);
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                Logger.Error("WebView2 runtime not found", ex);
                ShowRuntimeMissingFallback();
            }
            catch (Exception ex)
            {
                Logger.Error("WebViewPane initialization failed", ex);
                ShowErrorFallback("无法初始化内置网页容器：" + ex.Message);
            }
            finally
            {
                _initializing = false;
            }
        }

        private static string ExtractRootDomain(string host)
        {
            if (string.IsNullOrEmpty(host)) return string.Empty;
            string h = host.Trim('.').ToLowerInvariant();
            string[] parts = h.Split('.');
            if (parts.Length <= 2) return h;
            return parts[parts.Length - 2] + "." + parts[parts.Length - 1];
        }

        private static bool IsSameSiteOrAuthHost(string baseHost, string navHost)
        {
            if (string.IsNullOrEmpty(navHost)) return true;
            string n = navHost.ToLowerInvariant();
            string b = (baseHost ?? string.Empty).ToLowerInvariant();

            if (!string.IsNullOrEmpty(b))
            {
                if (n == b || n.EndsWith("." + b, StringComparison.Ordinal)) return true;
                string br = ExtractRootDomain(b);
                string nr = ExtractRootDomain(n);
                if (!string.IsNullOrEmpty(br) && br == nr) return true;
            }

            string[] allowedAuthHosts = new string[]
            {
                "accounts.google.com", "myaccount.google.com", "accounts.youtube.com",
                "login.microsoftonline.com", "login.live.com", "appleid.apple.com",
                "auth0.com", "okta.com"
            };
            for (int i = 0; i < allowedAuthHosts.Length; i++)
            {
                string ah = allowedAuthHosts[i];
                if (n == ah || n.EndsWith("." + ah, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string TryUnwrapGoogleRedirect(Uri uri)
        {
            if (uri == null) return null;
            string host = (uri.Host ?? string.Empty).ToLowerInvariant();
            if ((host == "www.google.com" || host == "google.com") &&
                string.Equals(uri.AbsolutePath, "/url", StringComparison.OrdinalIgnoreCase))
            {
                string query = (uri.Query ?? string.Empty).TrimStart('?');
                string[] pairs = query.Split('&');
                for (int i = 0; i < pairs.Length; i++)
                {
                    int eq = pairs[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = pairs[i].Substring(0, eq).ToLowerInvariant();
                    if (k == "q" || k == "url")
                    {
                        string val = Uri.UnescapeDataString(pairs[i].Substring(eq + 1));
                        if (val.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            val.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            return val;
                    }
                }
            }
            return null;
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (_disposed || e == null) return;
            try
            {
                string uriText = e.Uri ?? string.Empty;
                string scheme;
                if (LinkRedirectRouter.IsCustomProtocolUri(uriText, out scheme))
                {
                    Action<string, string> proto = CustomProtocolRequested;
                    if (proto != null) proto(_appId, uriText);
                    return;
                }

                // Intercept user-clicked cross-origin links inside non-browser WebView2 apps
                if (e.IsUserInitiated &&
                    !LinkRedirectRouter.IsWebViewBrowserFallback(_appConfig) &&
                    (uriText.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     uriText.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    Uri navUri;
                    Uri baseUri;
                    if (Uri.TryCreate(uriText, UriKind.Absolute, out navUri) &&
                        Uri.TryCreate(_targetUrl, UriKind.Absolute, out baseUri))
                    {
                        string unwrapped = TryUnwrapGoogleRedirect(navUri);
                        string effectiveUrl = !string.IsNullOrEmpty(unwrapped) ? unwrapped : uriText;
                        Uri effUri;
                        if (Uri.TryCreate(effectiveUrl, UriKind.Absolute, out effUri) &&
                            !IsSameSiteOrAuthHost(baseUri.Host, effUri.Host))
                        {
                            e.Cancel = true;
                            Logger.Info("WebViewPane.NavigationStarting external: appId=" + _appId + " url=" + effectiveUrl);
                            Action<string, string> extApp = ExternalUrlFromAppRequested;
                            if (extApp != null)
                            {
                                extApp(_appId, effectiveUrl);
                            }
                            else
                            {
                                Action<string> ext = ExternalUrlRequested;
                                if (ext != null) ext(effectiveUrl);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void OnSourceChanged(object sender, CoreWebView2SourceChangedEventArgs e)
        {
            ReportNavigationState();
        }

        private void OnDocumentTitleChanged(object sender, object e)
        {
            ReportNavigationState();
        }

        private void ReportNavigationState()
        {
            if (_disposed || _webView.CoreWebView2 == null) return;
            try
            {
                string url = _webView.CoreWebView2.Source ?? string.Empty;
                string title = _webView.CoreWebView2.DocumentTitle ?? string.Empty;
                Action<string, string, string> nav = NavigationStateReported;
                if (nav != null) nav(_appId, url, title);
            }
            catch { }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            try
            {
                string uriText = e.Uri ?? string.Empty;
                Logger.Info("WebViewPane.NewWindowRequested: appId=" + _appId + " uri=" + uriText);
                string scheme;
                if (LinkRedirectRouter.IsCustomProtocolUri(uriText, out scheme))
                {
                    e.Handled = true;
                    Action<string, string> proto = CustomProtocolRequested;
                    if (proto != null) proto(_appId, uriText);
                    try
                    {
                        ProcessStartInfo ppsi = new ProcessStartInfo();
                        ppsi.FileName = uriText;
                        ppsi.UseShellExecute = true;
                        Process.Start(ppsi);
                    }
                    catch { }
                    return;
                }

                Uri uri;
                if (Uri.TryCreate(uriText, UriKind.Absolute, out uri))
                {
                    string host = (uri.Host ?? string.Empty).ToLowerInvariant();
                    // Allow Google OAuth login popups natively so login succeeds seamlessly
                    if (host == "accounts.google.com" || host.EndsWith(".accounts.google.com") ||
                        host == "accounts.youtube.com" || host == "myaccount.google.com")
                    {
                        return;
                    }
                    // Navigate Gemini internal links in the same pane
                    if (host == "gemini.google.com" || host.EndsWith(".gemini.google.com"))
                    {
                        e.Handled = true;
                        _webView.CoreWebView2.Navigate(uriText);
                        return;
                    }
                }

                // External links route through host priority handler (embedded browser first, fallback to system browser)
                e.Handled = true;
                if (!string.IsNullOrEmpty(uriText) &&
                    (uriText.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     uriText.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    Action<string, string> extApp = ExternalUrlFromAppRequested;
                    if (extApp != null)
                    {
                        extApp(_appId, uriText);
                    }
                    else
                    {
                        Action<string> ext = ExternalUrlRequested;
                        if (ext != null)
                        {
                            ext(uriText);
                        }
                        else
                        {
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = uriText;
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("NewWindowRequested handling error", ex);
            }
        }

        private void OnDownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            if (_disposed || e == null || e.DownloadOperation == null) return;
            CoreWebView2DownloadOperation op = e.DownloadOperation;
            lock (_activeDownloads)
            {
                _activeDownloads.Add(op);
            }
            op.BytesReceivedChanged += OnDownloadProgressChanged;
            op.StateChanged += OnDownloadStateChanged;
            ReportDownloads();
        }

        private void OnDownloadProgressChanged(object sender, object e)
        {
            ReportDownloads();
        }

        private void OnDownloadStateChanged(object sender, object e)
        {
            CoreWebView2DownloadOperation op = sender as CoreWebView2DownloadOperation;
            bool completed = false;
            string completedFile = string.Empty;
            if (op != null && op.State != CoreWebView2DownloadState.InProgress)
            {
                if (op.State == CoreWebView2DownloadState.Completed)
                {
                    completed = true;
                    try
                    {
                        if (!string.IsNullOrEmpty(op.ResultFilePath))
                            completedFile = Path.GetFileName(op.ResultFilePath);
                    }
                    catch { }
                }
                op.BytesReceivedChanged -= OnDownloadProgressChanged;
                op.StateChanged -= OnDownloadStateChanged;
                lock (_activeDownloads)
                {
                    _activeDownloads.Remove(op);
                }
            }
            ReportDownloads();
            if (completed)
            {
                Action<string, string> ch = DownloadCompletedReported;
                if (ch != null) ch(_appId, completedFile ?? string.Empty);
            }
        }

        private void ReportDownloads()
        {
            int count = 0;
            double sum = 0.0;
            int known = 0;
            lock (_activeDownloads)
            {
                for (int i = _activeDownloads.Count - 1; i >= 0; i--)
                {
                    CoreWebView2DownloadOperation op = _activeDownloads[i];
                    if (op == null || op.State != CoreWebView2DownloadState.InProgress)
                    {
                        _activeDownloads.RemoveAt(i);
                        continue;
                    }
                    count++;
                    if (op.TotalBytesToReceive.HasValue && op.TotalBytesToReceive.Value > 0)
                    {
                        sum += Math.Max(0.0, Math.Min(1.0, (double)op.BytesReceived / (double)op.TotalBytesToReceive.Value));
                        known++;
                    }
                }
            }
            Action<string, bool, double, int> h = DownloadStateReported;
            if (h != null)
            {
                h(_appId, count > 0, known > 0 ? (sum / known) : -1.0, count);
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            // v1.1.0: Gemini widescreen patch and DOM scan removed for cleaner runtime performance
            if (_disposed) return;
            ReportNavigationState();
            Action<string> ready = ReadyNotified;
            if (ready != null) ready(_appId);
        }

        public void Place(RectPx area, double dpiScale, bool visible, bool active)
        {
            if (_disposed) return;
            if (dpiScale <= 0.01) dpiScale = 1.0;

            if (!visible || area.Width <= 4 || area.Height <= 4)
            {
                _rootBorder.Visibility = Visibility.Collapsed;
                return;
            }

            double leftDip = Math.Floor(area.Left / dpiScale);
            double topDip = Math.Floor(area.Top / dpiScale);
            double widthDip = Math.Max(1.0, Math.Ceiling(area.Right / dpiScale) - leftDip);
            double heightDip = Math.Max(1.0, Math.Ceiling(area.Bottom / dpiScale) - topDip);

            Canvas.SetLeft(_rootBorder, leftDip);
            Canvas.SetTop(_rootBorder, topDip);
            _rootBorder.Width = widthDip;
            _rootBorder.Height = heightDip;
            _rootBorder.Visibility = Visibility.Visible;

            if (active && !_initialized && !_initializing)
            {
                EnsureInitializedAsync();
            }
        }

        public System.Drawing.Bitmap CaptureSnapshot()
        {
            if (_disposed) return null;
            try
            {
                IntPtr h = _webView.Handle;
                if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                {
                    return TaskbarThumbnailHelper.CaptureVisibleWindowBitmap(h);
                }
            }
            catch { }
            return null;
        }

        public bool HasKeyboardFocus()
        {
            if (_disposed || _rootBorder.Visibility != Visibility.Visible) return false;
            try
            {
                return _webView.IsKeyboardFocusWithin || _webView.IsFocused;
            }
            catch
            {
                return false;
            }
        }

        public void FocusContent()
        {
            if (_disposed || _rootBorder.Visibility != Visibility.Visible) return;
            try
            {
                _webView.Focus();
                System.Windows.Input.Keyboard.Focus(_webView);
                if (_webView.CoreWebView2 != null)
                {
                    try
                    {
                        _webView.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
                    }
                    catch { }
                }
            }
            catch { }
        }

        public void Reload()
        {
            if (_disposed) return;
            try
            {
                if (_webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.Reload();
                }
                else
                {
                    EnsureInitializedAsync();
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WebViewPane reload failed", ex);
            }
        }

        public void Navigate(string url)
        {
            if (_disposed) return;
            string normalized = NormalizeUrl(url);
            try
            {
                if (_webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.Navigate(normalized);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WebViewPane navigate failed", ex);
            }
        }

        public void OpenDevTools()
        {
            if (_disposed || _webView.CoreWebView2 == null) return;
            try
            {
                _webView.CoreWebView2.OpenDevToolsWindow();
            }
            catch (Exception ex)
            {
                Logger.Error("WebViewPane OpenDevTools failed", ex);
            }
        }

        public void OpenInDefaultBrowser()
        {
            if (_disposed) return;
            string url = CurrentUrl;
            if (string.IsNullOrEmpty(url)) return;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.Error("WebViewPane OpenInDefaultBrowser failed", ex);
            }
        }

        public void RefreshTheme(bool isDark)
        {
            if (_disposed) return;
            _isDark = isDark;
            Brush bg = GetBackdropBrush(isDark);
            _rootBorder.Background = bg;
            _rootGrid.Background = bg;
            try
            {
                _webView.DefaultBackgroundColor = isDark
                    ? System.Drawing.Color.FromArgb(255, 19, 19, 20)
                    : System.Drawing.Color.FromArgb(255, 240, 244, 251);
            }
            catch { }
            ApplyCoreTheme();
        }

        private void ApplyCoreTheme()
        {
            try
            {
                if (_webView.CoreWebView2 != null && _webView.CoreWebView2.Profile != null)
                {
                    _webView.CoreWebView2.Profile.PreferredColorScheme = _isDark
                        ? CoreWebView2PreferredColorScheme.Dark
                        : CoreWebView2PreferredColorScheme.Light;
                }
            }
            catch { }
        }

        public void SetMuted(bool muted)
        {
            _isMuted = muted;
            try
            {
                if (!_disposed && _webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.IsMuted = muted;
                }
            }
            catch { }
        }

        public async void TryHibernateAsync()
        {
            if (_disposed || _isHibernated || _webView.CoreWebView2 == null) return;
            try
            {
                if (_rootBorder.Visibility == Visibility.Visible) return;
                bool ok = await _webView.CoreWebView2.TrySuspendAsync();
                if (ok) _isHibernated = true;
            }
            catch { }
        }

        public void WakeFromHibernation()
        {
            if (_disposed || !_isHibernated) return;
            _isHibernated = false;
            try
            {
                if (_webView.CoreWebView2 != null)
                    _webView.CoreWebView2.Resume();
            }
            catch { }
        }

        public void ApplyWidescreenConfig(bool enabled, int widthPercent, int maxWidthPx)
        {
            // v1.1.0: No-op (Gemini widescreen patch disabled)
        }

        private async Task RegisterStatusMonitorScriptAsync(CoreWebView2 core)
        {
            if (core == null || _disposed) return;
            try
            {
                AppItemConfig cfg = _appConfig;
                if (cfg == null)
                {
                    cfg = new AppItemConfig();
                    cfg.Id = _appId;
                    cfg.Kind = "webview";
                    cfg.WebUrl = _targetUrl;
                }
                string script = AppStatusRegistry.BuildWebViewScriptForApp(cfg);
                if (string.IsNullOrEmpty(script)) return;

                string oldId = _statusScriptId;
                string newId = await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
                _statusScriptId = newId;
                if (!string.IsNullOrEmpty(oldId))
                {
                    try { core.RemoveScriptToExecuteOnDocumentCreated(oldId); } catch { }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to register AI status monitor script", ex);
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (_disposed) return;
            try
            {
                string raw = e.TryGetWebMessageAsString();
                if (string.IsNullOrEmpty(raw) || raw.IndexOf("gc_status", StringComparison.Ordinal) < 0)
                    return;

                AppWorkStatus status = AppWorkStatus.Idle;
                if (raw.IndexOf("\"waiting\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    status = AppWorkStatus.Waiting;
                else if (raw.IndexOf("\"working\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    status = AppWorkStatus.Working;
                else if (raw.IndexOf("\"done\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    status = AppWorkStatus.Done;
                else if (raw.IndexOf("\"idle\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    status = AppWorkStatus.Idle;
                else
                    return;

                Action<string, AppWorkStatus> handler = WorkStatusReported;
                if (handler != null) handler(_appId, status);
            }
            catch { }
        }

        public static string BuildGeminiStatusMonitorScript()
        {
            return @"(function() {
  'use strict';
  if (window.__gcStatusMonitorInstalled) return;
  window.__gcStatusMonitorInstalled = true;

  var lastState = 'idle';
  var checkTimer = null;

  function isVisible(el) {
    if (!el || el.nodeType !== 1) return false;
    var r = el.getBoundingClientRect ? el.getBoundingClientRect() : null;
    if (!r || r.width < 2 || r.height < 2) return false;
    try {
      var cs = window.getComputedStyle(el);
      if (cs && (cs.display === 'none' || cs.visibility === 'hidden' || parseFloat(cs.opacity) === 0))
        return false;
    } catch (e) {}
    return true;
  }

  function postStatus(st) {
    try {
      if (window.chrome && window.chrome.webview && window.chrome.webview.postMessage) {
        window.chrome.webview.postMessage(JSON.stringify({ type: 'gc_status', status: st }));
      }
    } catch (e) {}
  }

  function detectWaiting() {
    try {
      var host = (location && location.hostname ? location.hostname : '').toLowerCase();
      if (host === 'accounts.google.com' || host.endsWith('.accounts.google.com')) return true;
      var dialogs = document.querySelectorAll('[role=""dialog""], [aria-modal=""true""], mat-dialog-container');
      for (var i = 0; i < dialogs.length; i++) {
        var d = dialogs[i];
        if (!isVisible(d)) continue;
        var txt = (d.innerText || d.textContent || '').toLowerCase();
        if (txt.indexOf('confirm') >= 0 || txt.indexOf('allow') >= 0 || txt.indexOf('sign in') >= 0 ||
            txt.indexOf('login') >= 0 || txt.indexOf('确认') >= 0 || txt.indexOf('允许') >= 0 ||
            txt.indexOf('登录') >= 0 || txt.indexOf('权限') >= 0) {
          return true;
        }
      }
    } catch (e) {}
    return false;
  }

  function detectWorking() {
    try {
      var stopBtns = document.querySelectorAll('button[aria-label*=""Stop""], button[aria-label*=""停止""], .stop-icon, [data-test-id*=""stop""]');
      for (var i = 0; i < stopBtns.length; i++) {
        if (isVisible(stopBtns[i])) return true;
      }
      var busy = document.querySelectorAll('model-response[aria-busy=""true""], mat-progress-spinner');
      for (var j = 0; j < busy.length; j++) {
        if (isVisible(busy[j])) return true;
      }
    } catch (e) {}
    return false;
  }

  function evaluate() {
    try {
      var host = (location && location.hostname ? location.hostname : '').toLowerCase();
      var onGemini = host === 'gemini.google.com' || host.endsWith('.gemini.google.com');
      var onAccounts = host === 'accounts.google.com' || host.endsWith('.accounts.google.com');
      if (!onGemini && !onAccounts) return;

      var next = 'idle';
      if (detectWaiting()) {
        next = 'waiting';
      } else if (detectWorking()) {
        next = 'working';
      }

      if (next !== lastState) {
        if (lastState === 'working' && next === 'idle') {
          lastState = 'idle';
          postStatus('done');
        } else {
          lastState = next;
          postStatus(next);
        }
      }
    } catch (e) {}
  }

  function scheduleEvaluate() {
    if (checkTimer) return;
    checkTimer = setTimeout(function() {
      checkTimer = null;
      evaluate();
    }, 200);
  }

  function boot() {
    evaluate();
    try {
      var mo = new MutationObserver(scheduleEvaluate);
      mo.observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['aria-busy', 'aria-label', 'class', 'style'] });
    } catch (e) {}
    setInterval(evaluate, 1000);
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot, { once: true });
  } else {
    boot();
  }
})();";
        }

        // ExecuteLiveWidescreenUpdateAsync removed in v1.1.0

        /// <summary>
        /// Builds the self-contained Gemini responsive widescreen CSS/JS patch.
        /// Preserves Gemini's native dark theme colors and scrollbar behavior.
        /// Avoids hardcoding brittle obfuscated class hashes by combining semantic
        /// custom-element selectors with a throttled structural layout scanner.
        /// </summary>
        public static string BuildWidescreenBootstrapScript(bool enabled, int widthPercent, int maxWidthPx)
        {
            int pct = ConfigStore.ClampWidthPercent(widthPercent);
            int maxPx = ConfigStore.NormalizeMaxWidthPx(maxWidthPx);

            string template = @"(function() {
  'use strict';
  var STYLE_ID = 'gc-gemini-widescreen-style';
  var ATTR_MODE = 'data-gc-widescreen';
  var ATTR_TARGET = 'data-gc-wide-target';
  var CSS_VAR = '--gc-chat-width';

  var DEFAULT_ENABLED = __ENABLED__;
  var DEFAULT_PERCENT = __PERCENT__;
  var DEFAULT_MAX_PX = __MAX_PX__;

  window.__gcWidescreenState = {
    enabled: DEFAULT_ENABLED,
    widthPercent: DEFAULT_PERCENT,
    maxWidthPx: DEFAULT_MAX_PX
  };

  function isGeminiPage() {
    try {
      var host = (location && location.hostname ? location.hostname : '').toLowerCase();
      return host === 'gemini.google.com' || host.endsWith('.gemini.google.com');
    } catch (e) {
      return true;
    }
  }

  function computeWidthExpr(percent, maxPx) {
    var p = parseInt(percent, 10);
    if (isNaN(p)) p = 92;
    if (p < 75) p = 75;
    if (p > 98) p = 98;
    var m = parseInt(maxPx, 10);
    if (isNaN(m) || m < 0) m = 1200;
    return m > 0 ? ('min(' + m + 'px, ' + p + '%)') : (p + '%');
  }

  function buildCss() {
    return [
      '/* GravityCore Gemini Responsive Widescreen Patch */',
      '/* Preserves original dark theme palette and native scrollbar behavior */',
      'html[' + ATTR_MODE + '=""on""] main conversation-container,',
      'html[' + ATTR_MODE + '=""on""] main [role=""main""] conversation-container,',
      'html[' + ATTR_MODE + '=""on""] main user-query,',
      'html[' + ATTR_MODE + '=""on""] main model-response,',
      'html[' + ATTR_MODE + '=""on""] main response-container,',
      'html[' + ATTR_MODE + '=""on""] main response-container-content,',
      'html[' + ATTR_MODE + '=""on""] main .chat-history,',
      'html[' + ATTR_MODE + '=""on""] main .user-query-container,',
      'html[' + ATTR_MODE + '=""on""] main [class*=""conversation-container""],',
      'html[' + ATTR_MODE + '=""on""] main [class*=""response-container""],',
      'html[' + ATTR_MODE + '=""on""] main [class*=""chat-history""] > div,',
      'html[' + ATTR_MODE + '=""on""] main [class*=""bottom-container""],',
      'html[' + ATTR_MODE + '=""on""] main input-container,',
      'html[' + ATTR_MODE + '=""on""] input-container,',
      'html[' + ATTR_MODE + '=""on""] main input-area-v2,',
      'html[' + ATTR_MODE + '=""on""] main [class*=""input-area-container""],',
      'html[' + ATTR_MODE + '=""on""] main [class*=""input-container""],',
      'html[' + ATTR_MODE + '=""on""] main form:has(textarea),',
      'html[' + ATTR_MODE + '=""on""] main form:has([contenteditable=""true""]),',
      'html[' + ATTR_MODE + '=""on""] [' + ATTR_TARGET + '=""1""] {',
      '  max-width: var(' + CSS_VAR + ') !important;',
      '  width: min(100%, var(' + CSS_VAR + ')) !important;',
      '  box-sizing: border-box;',
      '}',
      'html[' + ATTR_MODE + '=""on""] main model-response message-content,',
      'html[' + ATTR_MODE + '=""on""] main model-response .markdown,',
      'html[' + ATTR_MODE + '=""on""] main user-query .query-content {',
      '  max-width: 100% !important;',
      '}'
    ].join('\n');
  }

  function ensureStyleTag() {
    var root = document.documentElement || document.head || document.body;
    if (!root) return null;
    var style = document.getElementById(STYLE_ID);
    if (!style) {
      style = document.createElement('style');
      style.id = STYLE_ID;
      style.setAttribute('data-source', 'gravitycore');
      (document.head || document.documentElement).appendChild(style);
    }
    var cssText = buildCss();
    if (style.textContent !== cssText) {
      style.textContent = cssText;
    }
    return style;
  }

  function shouldSkipElement(el) {
    if (!el || el.nodeType !== 1) return true;
    var tag = el.tagName ? el.tagName.toLowerCase() : '';
    if (tag === 'script' || tag === 'style' || tag === 'svg' || tag === 'path' ||
        tag === 'nav' || tag === 'aside' || tag === 'header' || tag === 'footer' ||
        tag === 'pre' || tag === 'code' || tag === 'button' || tag === 'mat-dialog-container') {
      return true;
    }
    if (el.closest && el.closest('nav, aside, [role=""dialog""], [role=""menu""], [role=""listbox""], [role=""tooltip""], [aria-modal=""true""], mat-dialog-container, .cdk-overlay-container, .cdk-overlay-pane')) {
      return true;
    }
    return false;
  }

  function containsChatOrInput(el) {
    if (!el || !el.querySelector) return false;
    return !!el.querySelector(
      'user-query, model-response, message-content, input-container, rich-textarea, textarea, [contenteditable=""true""], [role=""textbox""]'
    );
  }

  function isChatOrInputNode(el) {
    if (!el || !el.matches) return false;
    try {
      return el.matches('user-query, model-response, response-container, response-container-content, conversation-container, input-container, input-area-v2, form');
    } catch (e) {
      return false;
    }
  }

  function clearTargetAttrs() {
    if (!document.querySelectorAll) return;
    var marked = document.querySelectorAll('[' + ATTR_TARGET + '=""1""]');
    for (var i = 0; i < marked.length; i++) {
      try { marked[i].removeAttribute(ATTR_TARGET); } catch (e) {}
    }
  }

  function processCandidateNode(el) {
    if (shouldSkipElement(el)) return;

    var cs;
    try {
      cs = window.getComputedStyle(el);
    } catch (e) {
      return;
    }
    if (!cs) return;

    var mw = cs.maxWidth || '';
    if (!mw || mw === 'none' || mw.indexOf('px') === -1) return;
    var px = parseFloat(mw);
    if (isNaN(px) || px < 580 || px > 980) return;

    if (typeof el.getBoundingClientRect === 'function') {
      try {
        var rect = el.getBoundingClientRect();
        if (rect && rect.width > 0 && rect.width < 480) return;
      } catch (e) {}
    }

    if (isChatOrInputNode(el) || containsChatOrInput(el)) {
      if (el.getAttribute(ATTR_TARGET) !== '1') {
        el.setAttribute(ATTR_TARGET, '1');
      }
    }
  }

  function scanLayoutContainers() {
    if (!isGeminiPage()) return;
    if (!window.__gcWidescreenState || !window.__gcWidescreenState.enabled) return;

    var scope = document.querySelector('main') || document.querySelector('[role=""main""]') || document.body;
    if (!scope || !scope.querySelectorAll) return;

    var selector = 'div, section, article, form, main > *, conversation-container, input-container, input-area-v2, response-container, response-container-content, user-query, model-response';
    var nodes = scope.querySelectorAll(selector);
    var limit = Math.min(nodes.length, 600);
    for (var i = 0; i < limit; i++) {
      var el = nodes[i];
      processCandidateNode(el);
      if (el && el.shadowRoot && el.shadowRoot.querySelectorAll) {
        var inner = el.shadowRoot.querySelectorAll(selector);
        var innerLimit = Math.min(inner.length, 80);
        for (var j = 0; j < innerLimit; j++) {
          processCandidateNode(inner[j]);
        }
      }
    }
  }

  var scanTimer = null;
  function scheduleScan() {
    if (scanTimer) clearTimeout(scanTimer);
    scanTimer = setTimeout(function() {
      scanTimer = null;
      scanLayoutContainers();
    }, 120);
  }

  window.__gcApplyWidescreen = function(enabled, widthPercent, maxWidthPx) {
    var st = {
      enabled: !!enabled,
      widthPercent: parseInt(widthPercent, 10) || 92,
      maxWidthPx: isNaN(parseInt(maxWidthPx, 10)) ? 1200 : parseInt(maxWidthPx, 10)
    };
    window.__gcWidescreenState = st;

    if (!document.documentElement) return;
    var expr = computeWidthExpr(st.widthPercent, st.maxWidthPx);
    document.documentElement.style.setProperty(CSS_VAR, expr);
    document.documentElement.setAttribute(ATTR_MODE, st.enabled ? 'on' : 'off');

    ensureStyleTag();
    if (st.enabled) {
      scanLayoutContainers();
      scheduleScan();
    } else {
      clearTargetAttrs();
    }
  };

  function boot() {
    window.__gcApplyWidescreen(
      window.__gcWidescreenState.enabled,
      window.__gcWidescreenState.widthPercent,
      window.__gcWidescreenState.maxWidthPx
    );

    if (window.__gcWidescreenPatched) return;
    window.__gcWidescreenPatched = true;

    try {
      var mo = new MutationObserver(function(mutations) {
        if (!window.__gcWidescreenState || !window.__gcWidescreenState.enabled) return;
        for (var i = 0; i < mutations.length; i++) {
          if (mutations[i].addedNodes && mutations[i].addedNodes.length > 0) {
            scheduleScan();
            return;
          }
        }
      });
      mo.observe(document.documentElement, { childList: true, subtree: true });
    } catch (e) {}

    try {
      if (typeof ResizeObserver !== 'undefined') {
        var ro = new ResizeObserver(function() {
          if (window.__gcWidescreenState && window.__gcWidescreenState.enabled) {
            scheduleScan();
          }
        });
        var target = document.querySelector('main') || document.body || document.documentElement;
        if (target) ro.observe(target);
      }
    } catch (e) {}

    try {
      var origPush = history.pushState;
      if (typeof origPush === 'function') {
        history.pushState = function() {
          var r = origPush.apply(this, arguments);
          scheduleScan();
          return r;
        };
      }
      var origReplace = history.replaceState;
      if (typeof origReplace === 'function') {
        history.replaceState = function() {
          var r = origReplace.apply(this, arguments);
          scheduleScan();
          return r;
        };
      }
      window.addEventListener('popstate', scheduleScan);
    } catch (e) {}
  }

  if (document.documentElement) {
    window.__gcApplyWidescreen(DEFAULT_ENABLED, DEFAULT_PERCENT, DEFAULT_MAX_PX);
  }
  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot, { once: true });
  } else {
    boot();
  }
})();";

            return template
                .Replace("__ENABLED__", enabled ? "true" : "false")
                .Replace("__PERCENT__", pct.ToString())
                .Replace("__MAX_PX__", maxPx.ToString());
        }

        private void ShowRuntimeMissingFallback()
        {
            _webView.Visibility = Visibility.Collapsed;
            UiPalette p = UiPalette.ForDark(_isDark);
            Border panel = new Border();
            panel.Background = GetBackdropBrush(_isDark);

            StackPanel sp = new StackPanel();
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.MaxWidth = 420;
            sp.Margin = new Thickness(24);

            TextBlock title = new TextBlock();
            title.Text = L.T("wv.runtime_missing");
            title.FontSize = 18;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = p.Ink;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(title);

            TextBlock desc = new TextBlock();
            desc.Text = L.T("wv.runtime_desc");
            desc.FontSize = 13;
            desc.Foreground = p.Minor;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.TextAlignment = TextAlignment.Center;
            desc.LineHeight = 21;
            desc.Margin = new Thickness(0, 12, 0, 20);
            sp.Children.Add(desc);

            Button dlBtn = UiFactory.PillButton(L.T("wv.download_rt"), p, true, false);
            dlBtn.HorizontalAlignment = HorizontalAlignment.Center;
            dlBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = WebView2RuntimeDownloadUrl;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch { }
            };
            sp.Children.Add(dlBtn);

            panel.Child = sp;
            _fallbackPanel = panel;
            _rootGrid.Children.Add(panel);
        }

        private void ShowErrorFallback(string message)
        {
            _webView.Visibility = Visibility.Collapsed;
            UiPalette p = UiPalette.ForDark(_isDark);
            Border panel = new Border();
            panel.Background = GetBackdropBrush(_isDark);

            StackPanel sp = new StackPanel();
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.MaxWidth = 420;
            sp.Margin = new Thickness(24);

            TextBlock title = new TextBlock();
            title.Text = L.T("wv.load_failed");
            title.FontSize = 17;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = p.Ink;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(title);

            TextBlock desc = new TextBlock();
            desc.Text = message;
            desc.FontSize = 12.5;
            desc.Foreground = p.Minor;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.TextAlignment = TextAlignment.Center;
            desc.Margin = new Thickness(0, 10, 0, 18);
            sp.Children.Add(desc);

            Button retryBtn = UiFactory.PillButton(L.T("wv.retry"), p, true, false);
            retryBtn.HorizontalAlignment = HorizontalAlignment.Center;
            retryBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_fallbackPanel != null)
                {
                    _rootGrid.Children.Remove(_fallbackPanel);
                    _fallbackPanel = null;
                }
                _webView.Visibility = Visibility.Visible;
                EnsureInitializedAsync();
            };
            sp.Children.Add(retryBtn);

            panel.Child = sp;
            _fallbackPanel = panel;
            _rootGrid.Children.Add(panel);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_activeDownloads)
            {
                for (int i = 0; i < _activeDownloads.Count; i++)
                {
                    try
                    {
                        _activeDownloads[i].BytesReceivedChanged -= OnDownloadProgressChanged;
                        _activeDownloads[i].StateChanged -= OnDownloadStateChanged;
                    }
                    catch { }
                }
                _activeDownloads.Clear();
            }
            try
            {
                if (_webView.CoreWebView2 != null)
                {
                    if (!string.IsNullOrEmpty(_statusScriptId))
                    {
                        try { _webView.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(_statusScriptId); } catch { }
                    }
                    _webView.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
                    _webView.CoreWebView2.NavigationStarting -= OnNavigationStarting;
                    _webView.CoreWebView2.SourceChanged -= OnSourceChanged;
                    _webView.CoreWebView2.DocumentTitleChanged -= OnDocumentTitleChanged;
                    _webView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                    _webView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
                    _webView.CoreWebView2.DownloadStarting -= OnDownloadStarting;
                }
                _webView.Dispose();
            }
            catch { }
        }
    }
}
