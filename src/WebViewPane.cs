using System;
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
        private readonly bool _applyGeminiWidescreen;
        private readonly Border _rootBorder;
        private readonly Grid _rootGrid;
        private readonly WebView2 _webView;
        private Border _fallbackPanel;

        private bool _isDark;
        private bool _widescreenEnabled;
        private int _widescreenWidthPercent;
        private int _widescreenMaxWidthPx;

        private bool _initialized;
        private bool _initializing;
        private bool _disposed;
        private string _documentScriptId;
        private string _statusScriptId;
        private static Task<CoreWebView2Environment> _sharedEnvTask;

        public event Action<string, AppWorkStatus> WorkStatusReported;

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
            get { return _applyGeminiWidescreen; }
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
        {
            _appId = appId ?? string.Empty;
            _targetUrl = NormalizeUrl(url);
            _applyGeminiWidescreen = applyGeminiWidescreen;
            _isDark = isDark;
            _widescreenEnabled = widescreenEnabled;
            _widescreenWidthPercent = ConfigStore.ClampWidthPercent(widthPercent);
            _widescreenMaxWidthPx = ConfigStore.NormalizeMaxWidthPx(maxWidthPx);

            _rootBorder = new Border();
            _rootBorder.Background = GetBackdropBrush(isDark);
            _rootBorder.Visibility = Visibility.Collapsed;
            _rootBorder.SnapsToDevicePixels = true;

            _rootGrid = new Grid();
            _webView = new WebView2();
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
                core.NavigationCompleted += OnNavigationCompleted;
                core.WebMessageReceived += OnWebMessageReceived;

                _initialized = true;

                if (_applyGeminiWidescreen)
                {
                    await RegisterDocumentScriptAsync(core);
                }

                if (ShouldAttachGeminiStatusMonitor())
                {
                    await RegisterStatusMonitorScriptAsync(core);
                }

                ApplyCoreTheme();
                core.Navigate(_targetUrl);
                Logger.Info("WebViewPane initialized: appId=" + _appId + " url=" + _targetUrl + " widescreenPatch=" + _applyGeminiWidescreen);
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

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            try
            {
                string uriText = e.Uri ?? string.Empty;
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

                // External links open in the user's default system browser
                e.Handled = true;
                if (!string.IsNullOrEmpty(uriText) &&
                    (uriText.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     uriText.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = uriText;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("NewWindowRequested handling error", ex);
            }
        }

        private async void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_disposed || !_applyGeminiWidescreen || _webView.CoreWebView2 == null) return;
            try
            {
                await ExecuteLiveWidescreenUpdateAsync();
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to sync widescreen patch on NavigationCompleted", ex);
            }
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

            double leftDip = area.Left / dpiScale;
            double topDip = area.Top / dpiScale;
            double widthDip = Math.Max(1.0, area.Width / dpiScale);
            double heightDip = Math.Max(1.0, area.Height / dpiScale);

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

        public void FocusContent()
        {
            if (_disposed || _rootBorder.Visibility != Visibility.Visible) return;
            try
            {
                _webView.Focus();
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
            _rootBorder.Background = GetBackdropBrush(isDark);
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

        public async void ApplyWidescreenConfig(bool enabled, int widthPercent, int maxWidthPx)
        {
            _widescreenEnabled = enabled;
            _widescreenWidthPercent = ConfigStore.ClampWidthPercent(widthPercent);
            _widescreenMaxWidthPx = ConfigStore.NormalizeMaxWidthPx(maxWidthPx);

            if (_disposed || !_applyGeminiWidescreen || _webView.CoreWebView2 == null)
                return;

            try
            {
                await RegisterDocumentScriptAsync(_webView.CoreWebView2);
                await ExecuteLiveWidescreenUpdateAsync();
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to apply widescreen config", ex);
            }
        }

        private async Task RegisterDocumentScriptAsync(CoreWebView2 core)
        {
            if (core == null || _disposed) return;
            string oldId = _documentScriptId;
            string script = BuildWidescreenBootstrapScript(_widescreenEnabled, _widescreenWidthPercent, _widescreenMaxWidthPx);
            string newId = await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
            _documentScriptId = newId;
            if (!string.IsNullOrEmpty(oldId))
            {
                try { core.RemoveScriptToExecuteOnDocumentCreated(oldId); } catch { }
            }
        }

        private bool ShouldAttachGeminiStatusMonitor()
        {
            if (_applyGeminiWidescreen) return true;
            if (!string.IsNullOrEmpty(_targetUrl) && _targetUrl.IndexOf("gemini.google.com", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        private async Task RegisterStatusMonitorScriptAsync(CoreWebView2 core)
        {
            if (core == null || _disposed) return;
            try
            {
                string oldId = _statusScriptId;
                string newId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildGeminiStatusMonitorScript());
                _statusScriptId = newId;
                if (!string.IsNullOrEmpty(oldId))
                {
                    try { core.RemoveScriptToExecuteOnDocumentCreated(oldId); } catch { }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to register Gemini status monitor script", ex);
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

        private async Task ExecuteLiveWidescreenUpdateAsync()
        {
            if (_disposed || _webView.CoreWebView2 == null) return;
            string callJs = string.Format(
                "if (window.__gcApplyWidescreen) {{ window.__gcApplyWidescreen({0}, {1}, {2}); }} else {{ {3} }}",
                _widescreenEnabled ? "true" : "false",
                _widescreenWidthPercent,
                _widescreenMaxWidthPx,
                BuildWidescreenBootstrapScript(_widescreenEnabled, _widescreenWidthPercent, _widescreenMaxWidthPx));
            await _webView.CoreWebView2.ExecuteScriptAsync(callJs);
        }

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
            title.Text = "未检测到 Microsoft Edge WebView2 运行时";
            title.FontSize = 18;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = p.Ink;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(title);

            TextBlock desc = new TextBlock();
            desc.Text = "引力核使用系统内置的 WebView2 组件承载 Gemini 网页版并启用宽屏聊天补丁。请先安装免费的 Evergreen WebView2 运行时，或通过侧栏「+ → 选择本地程序」手动接入本地 Gemini.exe。";
            desc.FontSize = 13;
            desc.Foreground = p.Minor;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.TextAlignment = TextAlignment.Center;
            desc.LineHeight = 21;
            desc.Margin = new Thickness(0, 12, 0, 20);
            sp.Children.Add(desc);

            Button dlBtn = UiFactory.PillButton("下载 WebView2 运行时", p, true, false);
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
            title.Text = "网页容器加载失败";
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

            Button retryBtn = UiFactory.PillButton("重试加载", p, true, false);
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
            try
            {
                if (_webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
                    _webView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                }
                _webView.Dispose();
            }
            catch { }
        }
    }
}
