// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace WindowDockHub
{
    public enum SplitOrientation
    {
        Horizontal,
        Vertical
    }

    public struct SplitLayoutPx
    {
        public RectPx LeftRect;
        public RectPx DividerRect;
        public RectPx RightRect;
    }

    public class ManagedAppState
    {
        public AppItemConfig Config { get; set; }
        public EmbeddedPane Pane { get; set; }
        public WebViewPane WebPane { get; set; }
        public IntPtr LooseHwnd { get; set; }
        public bool IsLaunching { get; set; }
        public bool IsRestarting { get; set; }
        public AppWorkStatus WorkStatus { get; set; }
        public DateTime SuppressWatchdogUntilUtc { get; set; }
        public ImageSource IconSource { get; set; }

        public bool IsWebView
        {
            get { return Config != null && Config.IsWebView; }
        }

        public bool IsEmbedded
        {
            get { return (Pane != null && Pane.IsValid) || (WebPane != null && WebPane.IsValid); }
        }

        public bool IsRunning
        {
            get { return IsEmbedded || (LooseHwnd != IntPtr.Zero && NativeMethods.IsWindow(LooseHwnd)); }
        }

        public IntPtr Hwnd
        {
            get { return (Pane != null && Pane.IsValid) ? Pane.ChildHwnd : LooseHwnd; }
        }

        public uint Pid
        {
            get
            {
                if (Pane != null && Pane.IsValid) return Pane.ChildPid;
                if (LooseHwnd != IntPtr.Zero && NativeMethods.IsWindow(LooseHwnd))
                {
                    uint p;
                    NativeMethods.GetWindowThreadProcessId(LooseHwnd, out p);
                    return p;
                }
                return 0;
            }
        }
    }

    public class WindowDockManager : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly uint _selfPid;
        private IntPtr _hostHwnd;

        private readonly List<ManagedAppState> _apps = new List<ManagedAppState>();
        private DockConfig _config;
        private string _activeAppId;
        private string _previousAppId;
        private string _splitSecondaryAppId;
        private bool _isSplitScreen;
        private SplitOrientation _splitOrientation = SplitOrientation.Horizontal;
        private bool _isImmersiveFullscreen;
        private bool _isHostResizing;

        private DispatcherTimer _inspectTimer;
        private DispatcherTimer _watchdogTimer;
        private DispatcherTimer _fitRetryTimer;
        private DispatcherTimer _focusVerifyTimer;
        private int _focusVerifyToken;
        private string _focusVerifyAppId;
        private bool _renderHooked;
        private AppStatusMonitor _statusMonitor;
        private BrowserMonitorService _browserMonitor;
        private LinkRedirectRouter _linkRouter;
        private HibernationManager _hibernation;
        private ChatWindowCollector _chatCollector;
        private readonly Dictionary<string, RestartOverlayWindow> _restartOverlays = new Dictionary<string, RestartOverlayWindow>(StringComparer.OrdinalIgnoreCase);
        private string _splitLeftAppId;
        private int _fitRetryCount;
        private bool _clientDragActive;
        private EmbeddedPane _dragPane;
        private NativeMethods.POINT _dragStartCursor;
        private NativeMethods.POINT _dragStartHost;
        private NativeMethods.POINT _dragLastHost;
        private DateTime _controlGuardUntilUtc = DateTime.MinValue;
        private bool _disposed;

        private Action<System.Windows.FrameworkElement> _attachWebElement;
        private Action<System.Windows.FrameworkElement> _detachWebElement;
        private Func<double> _getHostDpiScale;

        public event Action StateChanged;
        public event Action WorkStatusChanged;
        public event Action ThemeChanged;
        public event Action ImmersiveChanged;
        public event Action<bool> ClientDragChanged;
        public event Action<string> StatusMessage;
        public event Action LayoutConfigChanged;
        public event Action BackdropSettingChanged;
        public event Action HostRestoreRequested;
        public Func<bool> TryBringActiveModalToFront { get; set; }

        public DockConfig Config
        {
            get { return _config; }
        }

        public List<ManagedAppState> Apps
        {
            get { return _apps; }
        }

        public string ActiveAppId
        {
            get { return _activeAppId; }
        }

        public bool IsSplitScreen
        {
            get { return _isSplitScreen; }
        }

        public SplitOrientation CurrentSplitOrientation
        {
            get { return SplitOrientation.Horizontal; }
        }

        public string SplitLeftAppId
        {
            get { return _splitLeftAppId; }
        }

        public string SplitRightAppId
        {
            get { return _splitSecondaryAppId; }
        }

        public double SplitRatio
        {
            get { return (_config.SplitRatio >= 0.25 && _config.SplitRatio <= 0.75) ? _config.SplitRatio : 0.5; }
        }

        public bool IsSidebarOnRight
        {
            get { return string.Equals(_config.SidebarDockSide, "right", StringComparison.OrdinalIgnoreCase); }
        }

        public BrowserMonitorService BrowserMonitor
        {
            get { return _browserMonitor; }
        }

        public HibernationManager Hibernation
        {
            get { return _hibernation; }
        }

        public const double ChatCaptureBarHeightDip = 30.0;

        public ChatWindowCollector ChatCollector
        {
            get { return _chatCollector; }
        }

        public bool IsChatCollectorBarActiveForApp(ManagedAppState st)
        {
            return _config != null &&
                   _config.ChatCollectionFeatureEnabled &&
                   st != null &&
                   st.Config != null &&
                   !st.Config.IsWebView &&
                   st.Config.ChatCollector != null &&
                   st.Config.ChatCollector.Enabled &&
                   ResolveEffectiveRole(st.Config) == WindowRole.Chat;
        }

        public bool IsChatCollectorBarActiveForApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            return IsChatCollectorBarActiveForApp(GetState(appId));
        }

        public bool IsSplitDisabledForApp(ManagedAppState st)
        {
            return IsChatCollectorBarActiveForApp(st);
        }

        public bool IsSplitDisabledForApp(string appId)
        {
            return IsChatCollectorBarActiveForApp(appId);
        }

        public bool ShouldShowActiveCaptureBar(out ManagedAppState activeChatState)
        {
            activeChatState = null;
            if (_isSplitScreen) return false;
            ManagedAppState active = GetActiveState();
            if (active == null || !active.IsEmbedded) return false;
            if (!IsChatCollectorBarActiveForApp(active)) return false;
            activeChatState = active;
            return true;
        }

        public int GetCaptureBarHeightPxForActive(double dpiScale)
        {
            ManagedAppState st;
            if (!ShouldShowActiveCaptureBar(out st)) return 0;
            if (dpiScale <= 0.01) dpiScale = 1.0;
            return Math.Max(28, (int)Math.Round(ChatCaptureBarHeightDip * dpiScale));
        }

        public bool IsChatAppForImeFallback(ManagedAppState st)
        {
            if (st == null || st.Config == null || st.Config.IsWebView) return false;
            if (st.Pane == null || !st.Pane.IsValid) return false;
            return ResolveEffectiveRole(st.Config) == WindowRole.Chat ||
                   WindowRoleClassifier.IsChatProcess(st.Config.ProcessName);
        }

        public ManagedAppState GetActiveEmbeddedAppState()
        {
            ManagedAppState active = GetActiveState();
            if (active == null || active.Config == null || active.Config.IsWebView) return null;
            if (active.Pane == null || !active.Pane.IsValid) return null;
            return active;
        }

        public bool IsImmersiveFullscreen
        {
            get { return _isImmersiveFullscreen; }
        }

        public bool IsRailExpanded
        {
            get { return _config.RailExpanded; }
        }

        public bool IsDarkTheme
        {
            get { return ThemeHelper.ResolveIsDark(_config.ThemeMode); }
        }

        public bool IsHostMaximized
        {
            get { return _hostHwnd != IntPtr.Zero && NativeMethods.IsZoomed(_hostHwnd); }
        }

        public bool IsHostResizing
        {
            get { return _isHostResizing; }
        }

        public bool IsLowOverheadMode
        {
            get { return _config.LowOverheadMode || !_config.EnableBackdropBlur; }
        }

        public int EffectiveSidebarWidthDip
        {
            get { return _config.RailExpanded ? 236 : 88; }
        }

        public int EffectiveSidebarWidthPx
        {
            get
            {
                double scale = NativeMethods.GetDpiScaleForWindow(_hostHwnd);
                return (int)Math.Round(EffectiveSidebarWidthDip * scale);
            }
        }

        public string ActiveTitleSummary
        {
            get
            {
                if (_isSplitScreen)
                {
                    return L.T("app.name") + " - " + L.T("split.presets_header");
                }
                ManagedAppState active = GetActiveState();
                if (active != null)
                    return L.T("app.name") + " - " + active.Config.Name;
                return L.T("app.name");
            }
        }

        private DispatcherTimer _deferredClickFocusTimer;
        private EmbeddedPane _deferredClickPane;

        public WindowDockManager(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            _selfPid = (uint)Process.GetCurrentProcess().Id;
            _config = ConfigStore.Load();
            _splitOrientation = SplitOrientation.Horizontal;
            EmbeddedPane.OnParentNotifyNeedsFocus = OnPaneParentNotifyNeedsFocus;
            RebuildStatesFromConfig();
        }

        private void OnPaneParentNotifyNeedsFocus(EmbeddedPane pane)
        {
            if (_disposed || pane == null || !pane.IsValid) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_disposed || EmbeddedPane.ModalOpen || _clientDragActive) return;
                _deferredClickPane = pane;
                if (_deferredClickFocusTimer == null)
                {
                    _deferredClickFocusTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher);
                    _deferredClickFocusTimer.Interval = TimeSpan.FromMilliseconds(20);
                    _deferredClickFocusTimer.Tick += delegate(object s, EventArgs e)
                    {
                        _deferredClickFocusTimer.Stop();
                        EmbeddedPane p = _deferredClickPane;
                        _deferredClickPane = null;
                        if (_disposed || EmbeddedPane.ModalOpen || _clientDragActive) return;
                        if (p == null || !p.IsValid) return;
                        IntPtr fg = NativeMethods.GetForegroundWindow();
                        bool fgOk = (_hostHwnd != IntPtr.Zero && fg == _hostHwnd);
                        if (!fgOk && fg != IntPtr.Zero && p.ChildPid > 0)
                        {
                            uint fgPid;
                            NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                            if (fgPid == p.ChildPid) fgOk = true;
                        }
                        if (!fgOk && _hostHwnd != IntPtr.Zero)
                        {
                            try { NativeMethods.SetForegroundWindow(_hostHwnd); } catch { }
                            fgOk = true;
                        }
                        if (!fgOk) return;
                        try
                        {
                            if (System.Windows.Input.Keyboard.FocusedElement != null)
                                System.Windows.Input.Keyboard.ClearFocus();
                        }
                        catch { }
                        p.FocusChild(true);
                    };
                }
                _deferredClickFocusTimer.Stop();
                _deferredClickFocusTimer.Start();
            }), DispatcherPriority.Input);
        }

        public void SetHostHwnd(IntPtr hwnd)
        {
            _hostHwnd = hwnd;
            StartTimers();
        }

        public void SetWebViewHostCallbacks(
            Action<System.Windows.FrameworkElement> attach,
            Action<System.Windows.FrameworkElement> detach,
            Func<double> getDpiScale)
        {
            _attachWebElement = attach;
            _detachWebElement = detach;
            _getHostDpiScale = getDpiScale;
        }

        private double GetDpiScaleSafe()
        {
            if (_getHostDpiScale != null)
            {
                double s = _getHostDpiScale();
                if (s > 0.01) return s;
            }
            return NativeMethods.GetDpiScaleForWindow(_hostHwnd);
        }

        public event Action<AppItemConfig> CollectorSettingsRequested;

        private WebViewPane EnsureWebPane(ManagedAppState st)
        {
            if (st == null || !st.Config.IsWebView) return null;
            if (st.WebPane != null && st.WebPane.IsValid) return st.WebPane;

            WebViewPane wp = new WebViewPane(
                st.Config,
                st.Config.Id,
                st.Config.WebUrl,
                IsDarkTheme);

            st.WebPane = wp;
            wp.WorkStatusReported += OnWebViewWorkStatusReported;
            wp.DownloadStateReported += OnWebViewDownloadReported;
            wp.ExternalUrlRequested += OpenExternalUrl;
            wp.ExternalUrlFromAppRequested += OnWebViewExternalUrlFromApp;
            wp.CustomProtocolRequested += OnWebViewCustomProtocol;
            wp.NavigationStateReported += OnWebViewNavigationState;
            wp.ReadyNotified += OnWebViewReady;
            if (_attachWebElement != null)
                _attachWebElement(wp.RootElement);
            return wp;
        }

        private void OnWebViewDownloadReported(string appId, bool active, double progress, int count)
        {
            if (_browserMonitor != null)
                _browserMonitor.ReportWebViewDownload(appId, active, progress, count);
        }

        private void OnWebViewReady(string appId)
        {
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                CloseRestartOverlay(appId);
            }));
        }

        private void OnWebViewWorkStatusReported(string appId, AppWorkStatus status)
        {
            if (_statusMonitor != null)
                _statusMonitor.ReportWebViewStatus(appId, status);
        }

        private void OnWebViewExternalUrlFromApp(string sourceAppId, string url)
        {
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!_disposed) OpenExternalUrl(url, sourceAppId);
            }));
        }

        private void OnWebViewCustomProtocol(string sourceAppId, string protocolUri)
        {
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!_disposed && _linkRouter != null)
                    _linkRouter.HandleCustomProtocol(protocolUri);
            }));
        }

        private void OnWebViewNavigationState(string appId, string url, string title)
        {
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!_disposed && _linkRouter != null)
                    _linkRouter.EvaluateBrowserNavigation(appId, url, title, false);
            }));
        }

        private void DisposeWebPane(ManagedAppState st)
        {
            if (st == null || st.WebPane == null) return;
            WebViewPane wp = st.WebPane;
            wp.WorkStatusReported -= OnWebViewWorkStatusReported;
            wp.DownloadStateReported -= OnWebViewDownloadReported;
            wp.ExternalUrlRequested -= OpenExternalUrl;
            wp.ExternalUrlFromAppRequested -= OnWebViewExternalUrlFromApp;
            wp.CustomProtocolRequested -= OnWebViewCustomProtocol;
            wp.NavigationStateReported -= OnWebViewNavigationState;
            wp.ReadyNotified -= OnWebViewReady;
            st.WebPane = null;
            if (_detachWebElement != null)
            {
                try { _detachWebElement(wp.RootElement); } catch { }
            }
            wp.Dispose();
            st.WorkStatus = AppWorkStatus.Idle;
            if (_statusMonitor != null)
                _statusMonitor.NotifyAppRunningChanged(st.Config.Id, false);
        }

        public void ReloadWebApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || !st.Config.IsWebView) return;
            WebViewPane wp = EnsureWebPane(st);
            if (wp != null) wp.Reload();
        }

        public void SetGeminiWidescreen(bool enabled, int widthPercent, int maxWidthPx)
        {
            _config.GeminiWidescreenEnabled = enabled;
            _config.GeminiWidescreenWidthPercent = ConfigStore.ClampWidthPercent(widthPercent);
            _config.GeminiWidescreenMaxWidthPx = ConfigStore.NormalizeMaxWidthPx(maxWidthPx);
            _config.GeminiWidescreenInitialized = true;
            ConfigStore.Save(_config);

            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.WebPane != null && st.WebPane.IsValid && st.WebPane.AppliesGeminiWidescreen)
                {
                    st.WebPane.ApplyWidescreenConfig(
                        _config.GeminiWidescreenEnabled,
                        _config.GeminiWidescreenWidthPercent,
                        _config.GeminiWidescreenMaxWidthPx);
                }
            }
        }

        private void RebuildStatesFromConfig()
        {
            Dictionary<string, ManagedAppState> oldMap = new Dictionary<string, ManagedAppState>();
            for (int i = 0; i < _apps.Count; i++)
            {
                oldMap[_apps[i].Config.Id] = _apps[i];
            }

            _apps.Clear();
            for (int i = 0; i < _config.Apps.Count; i++)
            {
                AppItemConfig item = _config.Apps[i];
                if (!item.Enabled) continue;

                ManagedAppState st;
                if (oldMap.ContainsKey(item.Id))
                {
                    st = oldMap[item.Id];
                    st.Config = item;
                }
                else
                {
                    st = new ManagedAppState();
                    st.Config = item;
                }

                if (st.IconSource == null)
                    st.IconSource = LoadIconForApp(item);
                _apps.Add(st);
            }
        }

        private ImageSource LoadIconForApp(AppItemConfig item)
        {
            if (!string.IsNullOrEmpty(item.LaunchPath) && File.Exists(item.LaunchPath))
            {
                ImageSource src = NativeMethods.ExtractAppIconSource(item.LaunchPath);
                if (src != null) return src;
            }
            if (!string.IsNullOrEmpty(item.ProcessName))
            {
                List<WindowInfo> wins = EnumerateAppWindows(item.ProcessName);
                if (wins.Count > 0 && !string.IsNullOrEmpty(wins[0].ExecutablePath))
                    return NativeMethods.ExtractAppIconSource(wins[0].ExecutablePath);
            }
            return null;
        }

        private void StartTimers()
        {
            EmbeddedPane.IsDarkTheme = IsDarkTheme;

            _inspectTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher);
            _inspectTimer.Interval = TimeSpan.FromMilliseconds(50);
            _inspectTimer.Tick += InspectTimerTick;
            _inspectTimer.Start();

            _watchdogTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
            _watchdogTimer.Interval = TimeSpan.FromMilliseconds(1600);
            _watchdogTimer.Tick += WatchdogTick;
            _watchdogTimer.Start();

            _fitRetryTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
            _fitRetryTimer.Interval = TimeSpan.FromMilliseconds(120);
            _fitRetryTimer.Tick += FitRetryTick;

            if (_statusMonitor == null)
            {
                _statusMonitor = new AppStatusMonitor(GetAppsSnapshot, IsAppBeingViewed, OnStatusesUpdatedFromMonitor);
                _statusMonitor.Start();
            }

            if (_browserMonitor == null)
            {
                _browserMonitor = new BrowserMonitorService(
                    delegate() { return _config; },
                    GetAppsSnapshot,
                    IsAppBeingViewed);
                _browserMonitor.MetricsChanged += delegate(string id, BrowserAppMetrics m)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (!_disposed) NotifyWorkStatusChanged();
                    }));
                };
                _browserMonitor.BrowserNavigationObserved += delegate(string id, string url, string title, bool tabCreated)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (!_disposed && _linkRouter != null)
                            _linkRouter.EvaluateBrowserNavigation(id, url, title, tabCreated);
                    }));
                };
                _browserMonitor.BrowserProtocolObserved += delegate(string id, string protocolUrl)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (!_disposed && _linkRouter != null)
                            _linkRouter.HandleCustomProtocol(protocolUrl);
                    }));
                };
                _browserMonitor.ExternalOpenRequested += delegate(string url)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (!_disposed) OpenExternalUrl(url, _activeAppId);
                    }));
                };
                _browserMonitor.Start();
            }

            if (_linkRouter == null)
            {
                _linkRouter = new LinkRedirectRouter(
                    _dispatcher,
                    GetAppsSnapshot,
                    delegate() { return _activeAppId; },
                    IsAppBeingViewed,
                    SwitchAndFocusFromRouter,
                    EmitStatus);
                _linkRouter.Start();
            }

            if (_hibernation == null)
            {
                _hibernation = new HibernationManager(
                    delegate() { return _config; },
                    GetAppsSnapshot,
                    IsAppBeingViewed,
                    delegate(string id)
                    {
                        if (_browserMonitor != null && _browserMonitor.HasActiveTask(id)) return true;
                        ManagedAppState hs = GetState(id);
                        return _config != null && _config.ChatCollectionFeatureEnabled &&
                               hs != null && hs.Config != null && hs.Config.ChatCollector != null && hs.Config.ChatCollector.Enabled;
                    },
                    delegate(string msg) { _dispatcher.BeginInvoke(new Action(delegate() { EmitStatus(msg); })); });
                _hibernation.HibernationStateChanged += delegate()
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (!_disposed) NotifyWorkStatusChanged();
                    }));
                };
                _hibernation.Start();
            }

            if (_chatCollector == null)
            {
                _chatCollector = new ChatWindowCollector(
                    _dispatcher,
                    delegate() { return _config; },
                    GetState,
                    delegate() { return _activeAppId; },
                    IsAppBeingViewed,
                    delegate(string id, bool fromRouter) { SwitchToApp(id, fromRouter); },
                    delegate() { LayoutEmbeddedPanes(false); },
                    ResolveEffectiveRole,
                    SaveConfigChanges);
                _chatCollector.Start();
            }
        }

        private List<ManagedAppState> GetAppsSnapshot()
        {
            return new List<ManagedAppState>(_apps);
        }

        private bool IsAppBeingViewed(string appId)
        {
            if (_disposed || _hostHwnd == IntPtr.Zero || string.IsNullOrEmpty(appId)) return false;
            try
            {
                if (!NativeMethods.IsWindowVisible(_hostHwnd) || NativeMethods.IsIconic(_hostHwnd))
                    return false;

                bool isVisibleApp = string.Equals(_activeAppId, appId, StringComparison.OrdinalIgnoreCase) ||
                                    (_isSplitScreen && (string.Equals(_splitLeftAppId, appId, StringComparison.OrdinalIgnoreCase) ||
                                                        string.Equals(_splitSecondaryAppId, appId, StringComparison.OrdinalIgnoreCase)));
                if (!isVisibleApp) return false;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                if (fg == _hostHwnd) return true;
                if (NativeMethods.IsChild(_hostHwnd, fg)) return true;
                if (NativeMethods.GetAncestor(fg, NativeMethods.GA_ROOT) == _hostHwnd) return true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        private void OnStatusesUpdatedFromMonitor(Dictionary<string, AppWorkStatus> updates)
        {
            if (_disposed || updates == null || updates.Count == 0) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_disposed) return;
                bool changed = false;
                for (int i = 0; i < _apps.Count; i++)
                {
                    ManagedAppState st = _apps[i];
                    if (st == null || st.Config == null) continue;
                    AppWorkStatus next;
                    if (!updates.TryGetValue(st.Config.Id, out next)) continue;
                    if (!st.IsRunning) next = AppWorkStatus.Idle;
                    AppWorkStatus prev = st.WorkStatus;
                    if (prev != next)
                    {
                        st.WorkStatus = next;
                        changed = true;
                    }
                }
                if (changed) NotifyWorkStatusChanged();
            }));
        }

        public void NotifyHostForegroundActivated()
        {
            if (_statusMonitor == null) return;
            if (!string.IsNullOrEmpty(_activeAppId))
                _statusMonitor.MarkAppViewed(_activeAppId);
            if (_isSplitScreen && !string.IsNullOrEmpty(_splitSecondaryAppId))
                _statusMonitor.MarkAppViewed(_splitSecondaryAppId);
        }

        private void StartFitRetries()
        {
            if (_fitRetryTimer == null || _disposed) return;
            _fitRetryCount = 0;
            _fitRetryTimer.Stop();
            _fitRetryTimer.Start();
        }

        private void FitRetryTick(object sender, EventArgs e)
        {
            if (_disposed || _hostHwnd == IntPtr.Zero || NativeMethods.IsIconic(_hostHwnd))
            {
                if (_fitRetryTimer != null) _fitRetryTimer.Stop();
                return;
            }

            bool allAligned = true;
            ManagedAppState active = GetActiveState();
            if (active != null && active.Pane != null && active.Pane.IsValid)
            {
                if (!active.Pane.FitChildAsync()) allAligned = false;
            }
            if (_isSplitScreen)
            {
                ManagedAppState sec = GetState(_splitSecondaryAppId);
                if (sec != null && sec.Pane != null && sec.Pane.IsValid)
                {
                    if (!sec.Pane.FitChildAsync()) allAligned = false;
                }
            }

            _fitRetryCount++;
            if (allAligned || _fitRetryCount >= 10)
            {
                _fitRetryTimer.Stop();
                SyncVisibleScreenPositions(true);
            }
        }

        private void InspectTimerTick(object sender, EventArgs e)
        {
            if (_disposed || _isHostResizing || _clientDragActive || _hostHwnd == IntPtr.Zero) return;
            if (NativeMethods.IsIconic(_hostHwnd)) return;

            CheckPaneControl(GetActiveState());
            if (_isSplitScreen)
            {
                CheckPaneControl(GetState(_splitSecondaryAppId));
            }
        }

        private void CheckPaneControl(ManagedAppState st)
        {
            if (st == null || st.Pane == null || !st.Pane.IsValid || NativeMethods.IsHungAppWindow(st.Pane.ChildHwnd)) return;

            if (NativeMethods.IsIconic(st.Pane.ChildHwnd))
            {
                _controlGuardUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                NativeMethods.ShowWindowAsync(st.Pane.ChildHwnd, NativeMethods.SW_RESTORE);
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_MINIMIZE);
                return;
            }

            if (NativeMethods.IsZoomed(st.Pane.ChildHwnd))
            {
                _controlGuardUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                NativeMethods.ShowWindowAsync(st.Pane.ChildHwnd, NativeMethods.SW_RESTORE);
                ToggleHostMaximize();
                return;
            }

            // Fallback screen coordinate sync if async resize landed after FIT_TIMER completed
            st.Pane.SyncPendingScreenPos();

            if (_clientDragActive || _isHostResizing || EmbeddedPane.ModalOpen) return;
            if (DateTime.UtcNow < _controlGuardUntilUtc) return;
            if (!NativeMethods.IsPrimaryMouseDown()) return;

            int dx;
            int dy;
            if (!st.Pane.GetMoveOffset(out dx, out dy)) return;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            RectPx pr;
            if (!NativeMethods.GetRawRect(st.Pane.PaneHwnd, out pr)) return;
            NativeMethods.RECT prWin = new NativeMethods.RECT { Left = pr.Left, Top = pr.Top, Right = pr.Right, Bottom = pr.Bottom };
            if (!NativeMethods.PtInRect(ref prWin, pt)) return;

            RectPx hr;
            if (!NativeMethods.GetRawRect(_hostHwnd, out hr)) return;
            double scale = NativeMethods.GetDpiScaleForWindow(_hostHwnd);
            int edge = Math.Max(8, (int)Math.Round(8 * scale));
            if (!NativeMethods.IsZoomed(_hostHwnd))
            {
                bool onEdge = pt.X <= hr.Left + edge || pt.X >= hr.Right - edge ||
                              pt.Y <= hr.Top + edge || pt.Y >= hr.Bottom - edge;
                if (onEdge) return;
            }

            BeginClientDrag(st.Pane, pt, dx, dy, hr, scale);
        }

        private void BeginClientDrag(EmbeddedPane pane, NativeMethods.POINT pt, int dx, int dy, RectPx hr, double scale)
        {
            pane.CancelDragAndFit();

            if (NativeMethods.IsZoomed(_hostHwnd))
            {
                double ratio = (double)(pt.X - hr.Left) / Math.Max(1, hr.Width);
                if (ratio < 0.1) ratio = 0.1;
                if (ratio > 0.9) ratio = 0.9;
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_RESTORE);
                RectPx rr;
                if (NativeMethods.GetRawRect(_hostHwnd, out rr))
                {
                    int nx = pt.X - (int)Math.Round(rr.Width * ratio);
                    int ny = pt.Y - (int)Math.Round(18 * scale);
                    NativeMethods.SetWindowPos(_hostHwnd, IntPtr.Zero, nx, ny, 0, 0,
                        NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    LayoutEmbeddedPanes(false);
                    NativeMethods.GetRawRect(_hostHwnd, out hr);
                }
            }
            else
            {
                int nx = hr.Left + dx;
                int ny = hr.Top + dy;
                NativeMethods.SetWindowPos(_hostHwnd, IntPtr.Zero, nx, ny, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                hr.Left = nx;
                hr.Top = ny;
            }

            _dragPane = pane;
            _dragStartCursor = pt;
            _dragStartHost = new NativeMethods.POINT { X = hr.Left, Y = hr.Top };
            _dragLastHost = _dragStartHost;
            _clientDragActive = true;
            EmbeddedPane.ClientDragActive = true;
            RaiseClientDragChanged(true);
            NativeMethods.SetCapture(_hostHwnd);
            HookDragRendering(true);
        }

        private void HookDragRendering(bool enable)
        {
            if (enable && !_renderHooked)
            {
                _renderHooked = true;
                CompositionTarget.Rendering += OnDragRenderFrame;
            }
            else if (!enable && _renderHooked)
            {
                _renderHooked = false;
                CompositionTarget.Rendering -= OnDragRenderFrame;
            }
        }

        private void OnDragRenderFrame(object sender, EventArgs e)
        {
            if (!_clientDragActive)
            {
                HookDragRendering(false);
                return;
            }
            if (_disposed || _hostHwnd == IntPtr.Zero ||
                !NativeMethods.IsPrimaryMouseDown() ||
                !NativeMethods.IsWindowVisible(_hostHwnd) ||
                NativeMethods.IsIconic(_hostHwnd) ||
                EmbeddedPane.ModalOpen)
            {
                FinishClientDrag();
                return;
            }

            if (NativeMethods.GetCapture() != _hostHwnd)
                NativeMethods.SetCapture(_hostHwnd);

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            int nx = _dragStartHost.X + (pt.X - _dragStartCursor.X);
            int ny = _dragStartHost.Y + (pt.Y - _dragStartCursor.Y);
            if (nx != _dragLastHost.X || ny != _dragLastHost.Y)
            {
                NativeMethods.SetWindowPos(_hostHwnd, IntPtr.Zero, nx, ny, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                _dragLastHost = new NativeMethods.POINT { X = nx, Y = ny };
            }

            int dx;
            int dy;
            if (_dragPane != null && _dragPane.IsValid && _dragPane.GetMoveOffset(out dx, out dy))
            {
                _dragPane.CancelDragAndFit();
            }
        }

        private void FinishClientDrag()
        {
            if (!_clientDragActive) return;
            _clientDragActive = false;
            EmbeddedPane.ClientDragActive = false;
            HookDragRendering(false);
            if (NativeMethods.GetCapture() == _hostHwnd)
                NativeMethods.ReleaseCapture();

            EmbeddedPane pane = _dragPane;
            _dragPane = null;
            RaiseClientDragChanged(false);

            if (pane != null && pane.IsValid)
            {
                pane.FitChildAsync();
                pane.SyncScreenPos(true);
                StartFitRetries();
            }
            SyncVisibleScreenPositions(true);
        }

        private void RaiseClientDragChanged(bool dragging)
        {
            Action<bool> h = ClientDragChanged;
            if (h != null) h(dragging);
        }

        private void WatchdogTick(object sender, EventArgs e)
        {
            if (_disposed) return;

            if (_config.ConsolidateTrayIcons)
                ConsolidateTrayIconsNow();

            bool changed = false;
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.Config.IsWebView || st.Config.IsEphemeralSplit) continue;
                if (st.Config.IsDetached) continue; // Respect free detached standalone windows
                if (st.IsRestarting || DateTime.UtcNow < st.SuppressWatchdogUntilUtc) continue;
                if (st.Pane != null && !st.Pane.IsValid)
                {
                    st.Pane.RestoreAndCleanup(false);
                    st.Pane = null;
                    st.WorkStatus = AppWorkStatus.Idle;
                    if (_statusMonitor != null) _statusMonitor.NotifyAppRunningChanged(st.Config.Id, false);
                    changed = true;
                }
                else if (st.Pane == null && !string.IsNullOrEmpty(st.Config.ProcessName))
                {
                    if (_config.AutoAttachOnStartup && ResolveEffectiveRole(st.Config) != WindowRole.Chat)
                    {
                        bool dummyAlive;
                        IntPtr found = FindBestWindowForAppRole(st.Config, false, out dummyAlive);
                        if (found != IntPtr.Zero)
                        {
                            EmbedIntoHost(st, found);
                            changed = true;
                        }
                    }
                }
            }

            if (changed)
            {
                if (string.IsNullOrEmpty(_activeAppId) || GetState(_activeAppId) == null || !GetState(_activeAppId).IsRunning)
                {
                    for (int i = 0; i < _apps.Count; i++)
                    {
                        if (_apps[i].IsRunning)
                        {
                            _activeAppId = _apps[i].Config.Id;
                            break;
                        }
                    }
                }
                LayoutEmbeddedPanes(false);
                NotifyStateChanged();
            }
        }

        public void InitializeAndLaunchAsync()
        {
            HiddenStateStore.RecoverOrphanedHiddenWindows();

            List<AppItemConfig> toLaunch = new List<AppItemConfig>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.Config.IsWebView)
                {
                    if (_config.AutoAttachOnStartup && st.Config.AutoLaunch)
                    {
                        WebViewPane wp = EnsureWebPane(st);
                        if (wp != null)
                            wp.EnsureInitializedAsync();
                    }
                    continue;
                }
                if (!_config.AutoAttachOnStartup) continue;
                if (st.Config.IsDetached) continue;
                if (ResolveEffectiveRole(st.Config) == WindowRole.Chat) continue;

                bool dummyAlive;
                IntPtr found = FindBestWindowForAppRole(st.Config, false, out dummyAlive);
                if (found != IntPtr.Zero)
                {
                    EmbedIntoHost(st, found);
                }
                else if (!dummyAlive && st.Config.AutoLaunch &&
                         !string.IsNullOrEmpty(st.Config.LaunchPath) && File.Exists(st.Config.LaunchPath))
                {
                    toLaunch.Add(st.Config);
                    st.IsLaunching = true;
                }
            }

            ManagedAppState initial = ChooseInitialActiveApp();
            if (initial != null && initial.IsRunning)
                _activeAppId = initial.Config.Id;

            // Item 11: Restore remembered split-screen state & ratio on startup (skip if either pane is a collecting Chat window)
            if (_config.LastSplitEnabled &&
                (!string.IsNullOrEmpty(_config.LastSplitLeftAppId) || !string.IsNullOrEmpty(_config.LastSplitRightAppId)))
            {
                if (IsSplitDisabledForApp(_config.LastSplitLeftAppId) || IsSplitDisabledForApp(_config.LastSplitRightAppId))
                {
                    _isSplitScreen = false;
                    _splitLeftAppId = null;
                    _splitSecondaryAppId = null;
                    _config.LastSplitEnabled = false;
                    _config.LastSplitLeftAppId = string.Empty;
                    _config.LastSplitRightAppId = string.Empty;
                    ConfigStore.Save(_config);
                }
                else
                {
                    _splitLeftAppId = _config.LastSplitLeftAppId;
                    _splitSecondaryAppId = _config.LastSplitRightAppId;
                    _isSplitScreen = true;
                }
            }

            LayoutEmbeddedPanes(false);
            ConsolidateTrayIconsNow();
            NotifyStateChanged();

            if (toLaunch.Count > 0)
            {
                EmitStatus("正在自动启动缺失应用…");
                Task.Factory.StartNew(delegate()
                {
                    for (int i = 0; i < toLaunch.Count; i++)
                        LaunchProcess(toLaunch[i]);

                    DateTime deadline = DateTime.UtcNow.AddSeconds(25);
                    while (!_disposed && DateTime.UtcNow < deadline)
                    {
                        bool allReady = true;
                        for (int i = 0; i < toLaunch.Count; i++)
                        {
                            IntPtr hwnd = FindBestWindowForApp(toLaunch[i]);
                            if (hwnd == IntPtr.Zero)
                            {
                                allReady = false;
                            }
                            else
                            {
                                AppItemConfig cap = toLaunch[i];
                                IntPtr capHwnd = hwnd;
                                _dispatcher.Invoke(new Action(delegate()
                                {
                                    ManagedAppState st = GetState(cap.Id);
                                    if (st != null && !st.IsEmbedded)
                                    {
                                        EmbedIntoHost(st, capHwnd);
                                        st.IsLaunching = false;
                                        if (string.IsNullOrEmpty(_activeAppId) || GetActiveState() == null || !GetActiveState().IsEmbedded)
                                            _activeAppId = st.Config.Id;
                                        LayoutEmbeddedPanes(false);
                                        NotifyStateChanged();
                                    }
                                }));
                            }
                        }
                        if (allReady) break;
                        Thread.Sleep(300);
                    }

                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        for (int i = 0; i < _apps.Count; i++) _apps[i].IsLaunching = false;
                        ConsolidateTrayIconsNow();
                        NotifyStateChanged();
                        EmitStatus("就绪");
                    }));
                });
            }
            else
            {
                EmitStatus("就绪");
            }
        }

        private bool EmbedIntoHost(ManagedAppState st, IntPtr targetHwnd)
        {
            if (st == null || st.Config.IsWebView || _hostHwnd == IntPtr.Zero || targetHwnd == IntPtr.Zero) return false;
            if (st.Pane != null && st.Pane.IsValid && st.Pane.ChildHwnd == targetHwnd) return true;
            if (NativeMethods.GetAncestor(targetHwnd, NativeMethods.GA_ROOT) == _hostHwnd) return true;

            EmbeddedPane pane = EmbeddedPane.Embed(_hostHwnd, targetHwnd, st.Config.Id, st.Config.ProcessName);
            if (pane == null)
            {
                st.LooseHwnd = targetHwnd;
                return false;
            }

            if (st.Pane != null) st.Pane.RestoreAndCleanup(true);
            st.Pane = pane;
            st.LooseHwnd = IntPtr.Zero;

            // Persist chat window role, fingerprint & display name automatically when embedded as Chat
            EnsureRoleResolvedAndPersisted(st, targetHwnd);

            if (st.IconSource == null)
            {
                string p = NativeMethods.GetProcessImagePath(pane.ChildPid);
                if (!string.IsNullOrEmpty(p))
                    st.IconSource = NativeMethods.ExtractAppIconSource(p);
            }

            if (_linkRouter != null)
                _linkRouter.NotifyAppEmbedded();

            // Delayed WM_MOVE sync after Electron cold start finishes initializing internal coordinates
            DispatcherTimer coldSync = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
            coldSync.Interval = TimeSpan.FromMilliseconds(260);
            coldSync.Tick += delegate(object s, EventArgs e)
            {
                coldSync.Stop();
                if (!_disposed && pane.IsValid)
                {
                    pane.FitChildAsync();
                    pane.SyncScreenPos(true);
                }
            };
            coldSync.Start();
            return true;
        }

        public RectPx GetContentAreaClientRectPx()
        {
            if (_hostHwnd == IntPtr.Zero) return new RectPx(0, 0, 100, 100);
            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(_hostHwnd, out cr)) return new RectPx(0, 0, 100, 100);
            int cw = cr.Right - cr.Left;
            int ch = cr.Bottom - cr.Top;
            int sbW = _isImmersiveFullscreen ? 0 : EffectiveSidebarWidthPx;
            if (IsSidebarOnRight)
                return new RectPx(0, 0, Math.Max(10, cw - sbW), Math.Max(10, ch));
            return new RectPx(sbW, 0, Math.Max(sbW + 10, cw), Math.Max(10, ch));
        }

        public RectPx GetContentAreaScreenRectPx()
        {
            RectPx local = GetContentAreaClientRectPx();
            if (_hostHwnd == IntPtr.Zero) return local;
            NativeMethods.POINT pt = new NativeMethods.POINT { X = local.Left, Y = local.Top };
            NativeMethods.ClientToScreen(_hostHwnd, ref pt);
            return new RectPx(pt.X, pt.Y, pt.X + local.Width, pt.Y + local.Height);
        }

        public bool GetSplitLayoutClientPx(out SplitLayoutPx layout)
        {
            layout = new SplitLayoutPx();
            if (_hostHwnd == IntPtr.Zero) return false;
            RectPx content = GetContentAreaClientRectPx();
            if (content.Width <= 20 || content.Height <= 20) return false;

            double dpiScale = GetDpiScaleSafe();
            int dividerPx = Math.Max(6, (int)Math.Round(7.0 * dpiScale));
            int availW = Math.Max(20, content.Width);
            double ratio = SplitRatio;
            int leftW = Math.Max(40, (int)Math.Round((availW - dividerPx) * ratio));
            if (availW - dividerPx - leftW < 40)
                leftW = Math.Max(40, availW - dividerPx - 40);

            int divLeft = content.Left + leftW;
            int divRight = Math.Min(content.Right, divLeft + dividerPx);

            layout.LeftRect = new RectPx(content.Left, content.Top, divLeft, content.Bottom);
            layout.DividerRect = new RectPx(divLeft, content.Top, divRight, content.Bottom);
            layout.RightRect = new RectPx(divRight, content.Top, content.Right, content.Bottom);
            return true;
        }

        public bool GetSplitLayoutScreenPx(out SplitLayoutPx layout)
        {
            if (!GetSplitLayoutClientPx(out layout)) return false;
            NativeMethods.POINT pt = new NativeMethods.POINT { X = 0, Y = 0 };
            NativeMethods.ClientToScreen(_hostHwnd, ref pt);
            layout.LeftRect = new RectPx(layout.LeftRect.Left + pt.X, layout.LeftRect.Top + pt.Y, layout.LeftRect.Right + pt.X, layout.LeftRect.Bottom + pt.Y);
            layout.DividerRect = new RectPx(layout.DividerRect.Left + pt.X, layout.DividerRect.Top + pt.Y, layout.DividerRect.Right + pt.X, layout.DividerRect.Bottom + pt.Y);
            layout.RightRect = new RectPx(layout.RightRect.Left + pt.X, layout.RightRect.Top + pt.Y, layout.RightRect.Right + pt.X, layout.RightRect.Bottom + pt.Y);
            return true;
        }

        public void LayoutEmbeddedPanes(bool resizing)
        {
            if (_hostHwnd == IntPtr.Zero || NativeMethods.IsIconic(_hostHwnd)) return;

            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(_hostHwnd, out cr)) return;
            int cw = cr.Right - cr.Left;
            int ch = cr.Bottom - cr.Top;
            if (cw <= 20 || ch <= 20) return;

            RectPx content = GetContentAreaClientRectPx();
            double dpiScale = GetDpiScaleSafe();

            ManagedAppState active = GetActiveState();
            ManagedAppState leftSt = _isSplitScreen ? GetState(_splitLeftAppId) : null;
            ManagedAppState rightSt = _isSplitScreen ? GetState(_splitSecondaryAppId) : null;
            if (_isSplitScreen && leftSt == null && rightSt == null)
            {
                leftSt = active;
                _splitLeftAppId = active != null ? active.Config.Id : null;
            }

            SplitLayoutPx splitPx = new SplitLayoutPx();
            bool hasSplitPx = _isSplitScreen && GetSplitLayoutClientPx(out splitPx);

            bool needFitRetry = false;

            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (!st.IsEmbedded) continue;

                RectPx targetRect = new RectPx();
                bool visible = false;
                bool isActivePane = false;

                if (_isSplitScreen && hasSplitPx)
                {
                    if (leftSt != null && st.Config.Id == leftSt.Config.Id)
                    {
                        visible = true;
                        isActivePane = true;
                        targetRect = splitPx.LeftRect;
                    }
                    else if (rightSt != null && st.Config.Id == rightSt.Config.Id)
                    {
                        visible = true;
                        isActivePane = true;
                        targetRect = splitPx.RightRect;
                    }
                }
                else
                {
                    isActivePane = (active != null && st.Config.Id == active.Config.Id);
                    visible = isActivePane;
                    if (visible)
                        targetRect = content;
                }

                if (st.Config.IsWebView && st.WebPane != null && st.WebPane.IsValid)
                {
                    st.WebPane.Place(targetRect, dpiScale, visible, isActivePane);
                }
                else if (st.Pane != null && st.Pane.IsValid)
                {
                    int barPx = 0;
                    if (!_isSplitScreen && visible && isActivePane && IsChatCollectorBarActiveForApp(st))
                    {
                        double effScale = dpiScale <= 0.01 ? 1.0 : dpiScale;
                        barPx = Math.Max(28, (int)Math.Round(ChatCaptureBarHeightDip * effScale));
                        if (targetRect.Height > barPx + 40)
                        {
                            targetRect = new RectPx(targetRect.Left, targetRect.Top + barPx, targetRect.Right, targetRect.Bottom);
                        }
                        else
                        {
                            barPx = 0;
                        }
                    }
                    st.Pane.SuppressTopResizeEdge = (barPx > 0);
                    if (!st.Pane.Place(targetRect, visible, isActivePane, resizing) && isActivePane)
                        needFitRetry = true;
                }
            }

            SyncRestartOverlayBounds(dpiScale);

            if (needFitRetry && !resizing)
                StartFitRetries();
        }

        public void SetHostResizing(bool resizing)
        {
            _isHostResizing = resizing;
            if (!resizing)
            {
                LayoutEmbeddedPanes(false);
                SyncVisibleScreenPositions(true);
                SchedulePostFocusVerify(_activeAppId);
            }
        }

        public void HandleHostMoved()
        {
            SyncVisibleScreenPositions(false);
        }

        public void FocusActiveChild()
        {
            if (_disposed || EmbeddedPane.ModalOpen || _clientDragActive) return;
            ManagedAppState active = GetActiveState();
            if (active == null) return;
            if (active.WebPane != null && active.WebPane.IsValid)
            {
                active.WebPane.FocusContent();
            }
            else if (active.Pane != null && active.Pane.IsValid)
            {
                try
                {
                    if (System.Windows.Input.Keyboard.FocusedElement != null)
                        System.Windows.Input.Keyboard.ClearFocus();
                }
                catch { }
                active.Pane.FocusChild(true);
            }
        }

        public bool HasActiveChildKeyboardFocus()
        {
            if (_disposed) return false;
            ManagedAppState active = GetActiveState();
            if (active == null) return false;
            if (active.WebPane != null && active.WebPane.IsValid)
                return active.WebPane.HasKeyboardFocus();
            if (active.Pane != null && active.Pane.IsValid)
                return active.Pane.HasCorrectKeyboardFocus();
            return false;
        }

        public bool RefreshAppInputFocus(string appId)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return false;
            ManagedAppState target = GetState(appId);
            if (target == null) return false;
            if (!string.Equals(_activeAppId, target.Config.Id, StringComparison.OrdinalIgnoreCase))
            {
                SwitchToApp(target.Config.Id, false);
            }
            if (target.WebPane != null && target.WebPane.IsValid)
            {
                target.WebPane.RefreshInputFocus();
                return true;
            }
            if (target.Pane != null && target.Pane.IsValid)
            {
                try
                {
                    if (System.Windows.Input.Keyboard.FocusedElement != null)
                        System.Windows.Input.Keyboard.ClearFocus();
                }
                catch { }
                return target.Pane.RefreshInputFocusAndIme();
            }
            return false;
        }

        public void SchedulePostFocusVerify(string expectedAppId)
        {
            if (_disposed || string.IsNullOrEmpty(expectedAppId)) return;
            if (_focusVerifyTimer == null)
            {
                _focusVerifyTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher);
                _focusVerifyTimer.Interval = TimeSpan.FromMilliseconds(80);
                _focusVerifyTimer.Tick += OnPostFocusVerifyTick;
            }
            _focusVerifyToken++;
            _focusVerifyAppId = expectedAppId;
            _focusVerifyTimer.Stop();
            _focusVerifyTimer.Start();
        }

        private void OnPostFocusVerifyTick(object sender, EventArgs e)
        {
            if (_focusVerifyTimer != null) _focusVerifyTimer.Stop();
            if (_disposed || EmbeddedPane.ModalOpen || _clientDragActive) return;
            if (string.IsNullOrEmpty(_focusVerifyAppId) || _activeAppId != _focusVerifyAppId) return;
            if (_hostHwnd == IntPtr.Zero || NativeMethods.GetForegroundWindow() != _hostHwnd) return;

            ManagedAppState active = GetActiveState();
            if (active == null) return;
            if (active.WebPane != null && active.WebPane.IsValid)
            {
                if (!active.WebPane.HasKeyboardFocus())
                    active.WebPane.FocusContent();
            }
            else if (active.Pane != null && active.Pane.IsValid)
            {
                if (!active.Pane.HasCorrectKeyboardFocus())
                    active.Pane.FocusChild(true);
                else
                    active.Pane.SyncScreenPos(true);
            }
        }

        public void SyncVisibleScreenPositions(bool force)
        {
            ManagedAppState active = GetActiveState();
            if (active != null && active.Pane != null && active.Pane.IsValid) active.Pane.SyncScreenPos(force);
            if (_isSplitScreen)
            {
                ManagedAppState sec = GetState(_splitSecondaryAppId);
                if (sec != null && sec.Pane != null && sec.Pane.IsValid) sec.Pane.SyncScreenPos(force);
            }
        }

        public void ForceMaximizeRefit()
        {
            LayoutEmbeddedPanes(false);
            SyncVisibleScreenPositions(true);
            StartFitRetries();
        }

        public void SwitchToApp(string appId)
        {
            SwitchToApp(appId, false);
        }

        private void SwitchToApp(string appId, bool fromRouter)
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(delegate() { SwitchToApp(appId, fromRouter); }));
                return;
            }

            ManagedAppState target = GetState(appId);
            if (target == null) return;

            if (_browserMonitor != null)
            {
                _browserMonitor.ClearDownloadCompleted(target.Config.Id);
            }

            string prevActiveLog = _activeAppId;

            if (!fromRouter && _linkRouter != null && !string.Equals(appId, _activeAppId, StringComparison.OrdinalIgnoreCase))
            {
                _linkRouter.NotifyManualSwitch(appId);
            }

            if (target.Config.IsWebView)
            {
                WebViewPane wp = EnsureWebPane(target);
                if (wp != null) wp.EnsureInitializedAsync();
            }
            else if (!target.IsEmbedded)
            {
                bool handledAsync;
                if (!TryAttachExistingForApp(target, out handledAsync))
                {
                    if (!handledAsync)
                        LaunchAndSwitchAsync(target);
                    return;
                }
            }

            if (!target.IsEmbedded)
                return;

            if (_isSplitScreen)
            {
                _isSplitScreen = false;
                _splitLeftAppId = null;
                _splitSecondaryAppId = null;
                CleanupEphemeralSplitApps(null);
                SaveSplitMemory();
            }

            if (target.Config.IsDetached)
            {
                target.Config.IsDetached = false;
                ConfigStore.Save(_config);
            }

            if (_hibernation != null) _hibernation.TouchApp(target.Config.Id);
            if (_browserMonitor != null)
            {
                _browserMonitor.ClearUnread(target.Config.Id);
                _browserMonitor.ClearDownloadCompleted(target.Config.Id);
            }
            if (_chatCollector != null) _chatCollector.ClearUnread(target.Config.Id);

            if (_activeAppId != target.Config.Id)
            {
                _previousAppId = _activeAppId;
                _activeAppId = target.Config.Id;
                _config.LastActiveAppId = _activeAppId;
                ConfigStore.Save(_config);
            }

            LayoutEmbeddedPanes(false);
            FocusActiveChild();
            SchedulePostFocusVerify(target.Config.Id);
            if (_statusMonitor != null)
                _statusMonitor.MarkAppViewed(target.Config.Id);
            Logger.Info("SwitchToApp: from=" + (prevActiveLog ?? string.Empty) + " to=" + target.Config.Id + " fromRouter=" + (fromRouter ? "1" : "0"));
            NotifyStateChanged();
        }

        public void SetSplitRatio(double ratio, bool save)
        {
            if (ratio < 0.25) ratio = 0.25;
            if (ratio > 0.75) ratio = 0.75;
            _config.SplitRatio = ratio;
            LayoutEmbeddedPanes(true);
            if (save)
            {
                LayoutEmbeddedPanes(false);
                ConfigStore.Save(_config);
            }
        }

        public void SwapSplitPanes()
        {
            if (!_isSplitScreen) return;
            if (string.IsNullOrEmpty(_splitLeftAppId) && string.IsNullOrEmpty(_splitSecondaryAppId)) return;

            string tmp = _splitLeftAppId;
            _splitLeftAppId = _splitSecondaryAppId;
            _splitSecondaryAppId = tmp;

            if (string.IsNullOrEmpty(_activeAppId) ||
                (!string.Equals(_activeAppId, _splitLeftAppId, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(_activeAppId, _splitSecondaryAppId, StringComparison.OrdinalIgnoreCase)))
            {
                _activeAppId = !string.IsNullOrEmpty(_splitLeftAppId) ? _splitLeftAppId : _splitSecondaryAppId;
                _config.LastActiveAppId = _activeAppId;
            }

            SaveSplitMemory();
            LayoutEmbeddedPanes(false);
            SyncVisibleScreenPositions(true);
            FocusActiveChild();
            SchedulePostFocusVerify(_activeAppId);
            NotifyStateChanged();
        }

        public void AssignToSplitSide(string appId, bool isLeft)
        {
            ManagedAppState target = GetState(appId);
            if (target == null) return;
            if (IsSplitDisabledForApp(target))
            {
                EmitStatus(L.T("collector.split_disabled"));
                return;
            }
            EnsureAppStartedOrEmbedded(target);
            if (target.Config.IsDetached)
            {
                target.Config.IsDetached = false;
                ConfigStore.Save(_config);
            }

            if (!_isSplitScreen)
            {
                string prevActive = _activeAppId;
                if (!string.IsNullOrEmpty(prevActive) && IsSplitDisabledForApp(prevActive))
                    prevActive = null;
                _isSplitScreen = true;
                if (isLeft)
                {
                    _splitLeftAppId = appId;
                    _splitSecondaryAppId = (prevActive != appId) ? prevActive : null;
                }
                else
                {
                    _splitSecondaryAppId = appId;
                    _splitLeftAppId = (prevActive != appId) ? prevActive : null;
                }
            }
            else
            {
                if (isLeft)
                {
                    if (_splitSecondaryAppId == appId) _splitSecondaryAppId = _splitLeftAppId;
                    _splitLeftAppId = appId;
                }
                else
                {
                    if (_splitLeftAppId == appId) _splitLeftAppId = _splitSecondaryAppId;
                    _splitSecondaryAppId = appId;
                }
            }

            _isImmersiveFullscreen = false;
            _activeAppId = appId;
            _config.LastActiveAppId = _activeAppId;
            if (_hibernation != null) _hibernation.TouchApp(appId);
            if (_browserMonitor != null)
            {
                _browserMonitor.ClearUnread(appId);
                _browserMonitor.ClearDownloadCompleted(appId);
            }
            if (_statusMonitor != null) _statusMonitor.MarkAppViewed(appId);
            CleanupUnusedEphemeralSplitApps();
            SaveSplitMemory();
            RaiseImmersiveChanged();
            LayoutEmbeddedPanes(false);
            FocusActiveChild();
            SchedulePostFocusVerify(_activeAppId);
            NotifyStateChanged();
        }

        public void EnterSplitLeftRight(string leftAppId, string rightAppId, double ratio)
        {
            if (IsSplitDisabledForApp(leftAppId) || IsSplitDisabledForApp(rightAppId))
            {
                EmitStatus(L.T("collector.split_disabled"));
                return;
            }
            if (ratio < 0.25 || ratio > 0.75) ratio = 0.5;
            _config.SplitRatio = ratio;
            _splitLeftAppId = leftAppId;
            _splitSecondaryAppId = rightAppId;
            _isSplitScreen = true;
            _isImmersiveFullscreen = false;

            ManagedAppState l = GetState(leftAppId);
            ManagedAppState r = GetState(rightAppId);
            if (l != null) EnsureAppStartedOrEmbedded(l);
            if (r != null) EnsureAppStartedOrEmbedded(r);
            _activeAppId = (l != null) ? l.Config.Id : rightAppId;
            _config.LastActiveAppId = _activeAppId;
            if (_browserMonitor != null)
            {
                if (!string.IsNullOrEmpty(leftAppId)) _browserMonitor.ClearDownloadCompleted(leftAppId);
                if (!string.IsNullOrEmpty(rightAppId)) _browserMonitor.ClearDownloadCompleted(rightAppId);
            }
            SaveSplitMemory();
            RaiseImmersiveChanged();
            LayoutEmbeddedPanes(false);
            FocusActiveChild();
            SchedulePostFocusVerify(_activeAppId);
            NotifyStateChanged();
        }

        private void EnsureAppStartedOrEmbedded(ManagedAppState st)
        {
            if (st == null) return;
            if (st.Config.IsWebView)
            {
                WebViewPane wp = EnsureWebPane(st);
                if (wp != null) wp.EnsureInitializedAsync();
            }
            else if (!st.IsEmbedded)
            {
                bool handledAsync;
                if (!TryAttachExistingForApp(st, out handledAsync) && !handledAsync)
                {
                    if (ResolveEffectiveRole(st.Config) != WindowRole.Chat)
                        LaunchProcess(st.Config);
                }
            }
        }

        private void SaveSplitMemory()
        {
            _config.LastSplitEnabled = _isSplitScreen;
            _config.LastSplitLeftAppId = _splitLeftAppId ?? string.Empty;
            _config.LastSplitRightAppId = _splitSecondaryAppId ?? string.Empty;
            ConfigStore.Save(_config);
        }

        public void SaveCurrentSplitPreset(string name)
        {
            if (string.IsNullOrEmpty(_splitLeftAppId) || string.IsNullOrEmpty(_splitSecondaryAppId)) return;
            if (_config.SplitPresets == null) _config.SplitPresets = new List<SplitPresetConfig>();
            SplitPresetConfig pr = new SplitPresetConfig();
            pr.Name = string.IsNullOrEmpty(name) ? "Preset" : name;
            pr.LeftAppId = _splitLeftAppId;
            pr.RightAppId = _splitSecondaryAppId;
            pr.SplitRatio = SplitRatio;
            _config.SplitPresets.Add(pr);
            ConfigStore.Save(_config);
            EmitStatus(L.F("split.preset_saved", pr.Name));
            NotifyStateChanged();
        }

        public void DeleteSplitPreset(string presetId)
        {
            if (_config.SplitPresets == null) return;
            _config.SplitPresets.RemoveAll(delegate(SplitPresetConfig p) { return p != null && p.Id == presetId; });
            ConfigStore.Save(_config);
            NotifyStateChanged();
        }

        public void ApplySplitPreset(SplitPresetConfig preset)
        {
            if (preset == null) return;
            EnterSplitLeftRight(preset.LeftAppId, preset.RightAppId, preset.SplitRatio);
        }

        public void SetSidebarDockSide(string side)
        {
            string norm = string.Equals(side, "right", StringComparison.OrdinalIgnoreCase) ? "right" : "left";
            if (string.Equals(_config.SidebarDockSide, norm, StringComparison.OrdinalIgnoreCase)) return;
            _config.SidebarDockSide = norm;
            ConfigStore.Save(_config);
            Action lc = LayoutConfigChanged;
            if (lc != null) lc();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void SetBackdropBlurEnabled(bool enabled)
        {
            _config.EnableBackdropBlur = enabled;
            _config.BackdropBlurInitialized = true;
            ConfigStore.Save(_config);
            Action bc = BackdropSettingChanged;
            if (bc != null) bc();
        }

        public void SetLowOverheadMode(bool enabled)
        {
            _config.LowOverheadMode = enabled;
            ConfigStore.Save(_config);
        }

        public void SetDoNotDisturb(bool enabled)
        {
            _config.DoNotDisturb = enabled;
            ConfigStore.Save(_config);
            EmitStatus(enabled ? L.T("msg.dnd_on") : L.T("msg.dnd_off"));
            NotifyWorkStatusChanged();
            NotifyStateChanged();
        }

        public void SetLanguage(string langMode)
        {
            _config.Language = L.NormalizeMode(langMode);
            ConfigStore.Save(_config);
            L.ApplyLanguage(_config.Language, true);
            NotifyStateChanged();
        }

        public void ToggleMuteApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.Config == null) return;
            bool next = !st.Config.IsMuted;
            st.Config.IsMuted = next;
            ConfigStore.Save(_config);
            if (st.WebPane != null && st.WebPane.IsValid)
            {
                st.WebPane.SetMuted(next);
            }
            else
            {
                AudioMuteHelper.SetProcessMuteByNameOrPid(st.Config.ProcessName, st.Pid, next);
            }
            NotifyStateChanged();
        }

        private void EnsureHostVisibleAndFront()
        {
            Action restoreReq = HostRestoreRequested;
            if (restoreReq != null) restoreReq();
            RestoreHostToFront();
        }

        private void SwitchAndFocusFromRouter(string targetAppId, bool isReturnTrip)
        {
            if (_disposed || string.IsNullOrEmpty(targetAppId)) return;
            ManagedAppState st = GetState(targetAppId);
            if (st == null || st.Config == null) return;

            EnsureHostVisibleAndFront();
            if (_hibernation != null)
            {
                _hibernation.WakeApp(targetAppId);
                _hibernation.TouchApp(targetAppId);
            }

            SwitchToApp(targetAppId, true);
            SyncVisibleScreenPositions(true);
            FocusActiveChild();
            SchedulePostFocusVerify(targetAppId);

            if (isReturnTrip)
            {
                EmitStatus(L.F("msg.returned_source_app", st.Config.Name));
            }
        }

        private ManagedAppState FindPreferredBrowserForExternalLink()
        {
            ManagedAppState configuredNative = null;
            ManagedAppState webFallback = null;

            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st == null || st.Config == null) continue;

                if (LinkRedirectRouter.IsSupportedBrowserApp(st.Config) &&
                    !string.IsNullOrEmpty(st.Config.LaunchPath) &&
                    File.Exists(st.Config.LaunchPath))
                {
                    if (st.IsEmbedded && st.IsRunning)
                        return st;
                    if (configuredNative == null)
                        configuredNative = st;
                }
                else if (webFallback == null && LinkRedirectRouter.IsWebViewBrowserFallback(st.Config))
                {
                    webFallback = st;
                }
            }

            if (configuredNative != null) return configuredNative;
            return webFallback;
        }

        public void OpenExternalUrl(string url)
        {
            OpenExternalUrl(url, _activeAppId);
        }

        public void OpenExternalUrl(string url, string sourceAppId)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(delegate() { OpenExternalUrl(url, sourceAppId); }));
                return;
            }

            string scheme;
            if (LinkRedirectRouter.IsCustomProtocolUri(url, out scheme))
            {
                try
                {
                    ProcessStartInfo ppsi = new ProcessStartInfo();
                    ppsi.FileName = url;
                    ppsi.UseShellExecute = true;
                    Process.Start(ppsi);
                }
                catch (Exception ex)
                {
                    Logger.Error("Custom protocol launch failed: " + url, ex);
                }
                if (_linkRouter != null)
                {
                    _linkRouter.HandleCustomProtocol(url);
                }
                return;
            }

            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return;

            ManagedAppState browser = FindPreferredBrowserForExternalLink();
            if (browser != null && browser.Config != null)
            {
                string effectiveSource = !string.IsNullOrEmpty(sourceAppId) ? sourceAppId : _activeAppId;
                Logger.Info("OpenExternalUrl: source=" + (effectiveSource ?? string.Empty) + " target=" + browser.Config.Id + " url=" + url);
                if (_linkRouter != null)
                {
                    _linkRouter.BeginRedirect(effectiveSource, browser.Config.Id, url, false);
                }

                try
                {
                    EnsureHostVisibleAndFront();
                    if (_hibernation != null)
                    {
                        _hibernation.WakeApp(browser.Config.Id);
                        _hibernation.TouchApp(browser.Config.Id);
                    }

                    if (browser.Config.IsWebView)
                    {
                        WebViewPane wp = EnsureWebPane(browser);
                        if (wp != null)
                        {
                            wp.EnsureInitializedAsync();
                            wp.Navigate(url);
                        }
                    }
                    else
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = browser.Config.LaunchPath;
                        psi.Arguments = "\"" + url + "\"";
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }

                    SwitchToApp(browser.Config.Id, true);
                    SyncVisibleScreenPositions(true);
                    FocusActiveChild();
                    SchedulePostFocusVerify(browser.Config.Id);
                    EmitStatus(L.T("msg.opened_ext_browser"));
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Error("OpenExternalUrl in embedded browser failed", ex);
                    if (_linkRouter != null) _linkRouter.ClearContext();
                }
            }

            // Priority 2: fallback to system default browser
            Logger.Info("OpenExternalUrl fallback to system browser (no embedded browser available): url=" + url);
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
                EmitStatus(L.T("msg.opened_sys_browser"));
            }
            catch (Exception ex)
            {
                Logger.Error("OpenExternalUrl failed", ex);
            }
        }

        public bool IsAppAutoDoNotDisturb(AppItemConfig app)
        {
            return _config != null && _config.IsAppAutoDoNotDisturb(app);
        }

        public bool IsAppAutoDoNotDisturb(string appId)
        {
            return _config != null && _config.IsAppAutoDoNotDisturb(appId);
        }

        public void JumpToNextAlertApp()
        {
            string targetId = null;
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st == null || st.Config == null) continue;
                if (IsAppAutoDoNotDisturb(st.Config)) continue;
                if (_browserMonitor != null && _browserMonitor.GetMetrics(st.Config.Id).UnreadCount > 0)
                {
                    targetId = st.Config.Id;
                    break;
                }
                if (st.WorkStatus == AppWorkStatus.Waiting || st.WorkStatus == AppWorkStatus.Done)
                {
                    targetId = st.Config.Id;
                    break;
                }
            }
            if (!string.IsNullOrEmpty(targetId))
                SwitchToApp(targetId);
            else
                EmitStatus(L.T("msg.no_alert_app"));
        }

        public void RedockApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null) return;
            st.Config.IsDetached = false;
            ConfigStore.Save(_config);
            SwitchToApp(appId);
            EmitStatus(L.F("msg.redocked", st.Config.Name));
        }

        private void ShowRestartOverlay(string appId, string appName)
        {
            CloseRestartOverlay(appId);
            try
            {
                RectPx sr = GetContentAreaScreenRectPx();
                double dpi = GetDpiScaleSafe();
                RestartOverlayWindow ov = new RestartOverlayWindow(appName, sr, dpi);
                _restartOverlays[appId] = ov;
                ov.Show();

                // Safety timeout: never leave black loading overlay stuck if page/process hangs
                DispatcherTimer guard = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
                guard.Interval = TimeSpan.FromSeconds(8);
                guard.Tick += delegate(object s, EventArgs e)
                {
                    guard.Stop();
                    RestartOverlayWindow cur;
                    if (_restartOverlays.TryGetValue(appId, out cur) && cur == ov)
                    {
                        CloseRestartOverlay(appId);
                    }
                };
                guard.Start();
            }
            catch { }
        }

        private void CloseRestartOverlay(string appId)
        {
            RestartOverlayWindow ov;
            if (_restartOverlays.TryGetValue(appId, out ov))
            {
                _restartOverlays.Remove(appId);
                try { ov.FadeOutAndClose(); } catch { }
            }
        }

        private void SyncRestartOverlayBounds(double dpiScale)
        {
            if (_restartOverlays.Count == 0) return;
            RectPx sr = GetContentAreaScreenRectPx();
            foreach (KeyValuePair<string, RestartOverlayWindow> kv in _restartOverlays)
            {
                try { kv.Value.SyncRect(sr, dpiScale); } catch { }
            }
        }

        public void ExitSplitScreenPublic()
        {
            ExitSplitScreen();
        }

        public void QuickToggleLastTwo()
        {
            if (_apps.Count < 2) return;
            string targetId = null;
            if (!string.IsNullOrEmpty(_previousAppId) && _previousAppId != _activeAppId && GetState(_previousAppId) != null)
            {
                targetId = _previousAppId;
            }
            else
            {
                for (int i = 0; i < _apps.Count; i++)
                {
                    if (_apps[i].Config.Id != _activeAppId)
                    {
                        targetId = _apps[i].Config.Id;
                        break;
                    }
                }
            }
            if (!string.IsNullOrEmpty(targetId))
                SwitchToApp(targetId);
        }

        public void SwitchByIndex(int oneBasedIndex)
        {
            int idx = oneBasedIndex - 1;
            if (idx >= 0 && idx < _apps.Count)
                SwitchToApp(_apps[idx].Config.Id);
        }

        public void SwitchAppSubWindow(string appId, IntPtr newHwnd)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || !NativeMethods.IsWindow(newHwnd)) return;

            if (st.Pane != null && st.Pane.ChildHwnd != newHwnd)
            {
                st.Pane.RestoreAndCleanup(true);
                st.Pane = null;
            }
            EmbedIntoHost(st, newHwnd);
            _activeAppId = appId;
            if (_statusMonitor != null) _statusMonitor.MarkAppViewed(appId);
            LayoutEmbeddedPanes(false);
            FocusActiveChild();
            SchedulePostFocusVerify(_activeAppId);
            NotifyStateChanged();
        }

        public void ToggleSplitScreen()
        {
            if (_isSplitScreen)
            {
                ExitSplitScreen();
                return;
            }
            EnterSplitScreen(_splitOrientation);
        }

        public void EnterSplitScreen(SplitOrientation orientation)
        {
            _splitOrientation = orientation;
            _config.LastSplitOrientation = (orientation == SplitOrientation.Vertical) ? "vertical" : "horizontal";
            ConfigStore.Save(_config);

            ManagedAppState primary = GetActiveState();
            if (primary == null || !primary.IsEmbedded)
            {
                EmitStatus("请先启动并接入一个应用");
                return;
            }
            if (IsSplitDisabledForApp(primary))
            {
                EmitStatus(L.T("collector.split_disabled"));
                return;
            }

            ManagedAppState secondary = PickSecondaryForSplit(primary.Config.Id);
            if (secondary == null)
            {
                EmitStatus("请至少添加两个应用后再使用并排显示");
                return;
            }

            if (!secondary.IsEmbedded)
            {
                if (secondary.Config.IsWebView)
                {
                    WebViewPane wp = EnsureWebPane(secondary);
                    if (wp != null) wp.EnsureInitializedAsync();
                }
                else
                {
                    IntPtr found = FindBestWindowForApp(secondary.Config);
                    if (found != IntPtr.Zero) EmbedIntoHost(secondary, found);
                }
            }

            if (!secondary.IsEmbedded)
            {
                EmitStatus("正在启动 " + secondary.Config.Name + " 以进入并排显示…");
                LaunchProcess(secondary.Config);
                SplitOrientation capOri = orientation;
                Task.Factory.StartNew(delegate()
                {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                    IntPtr found = IntPtr.Zero;
                    while (!_disposed && DateTime.UtcNow < deadline)
                    {
                        found = FindBestWindowForApp(secondary.Config);
                        if (found != IntPtr.Zero) break;
                        Thread.Sleep(250);
                    }
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (found != IntPtr.Zero && EmbedIntoHost(secondary, found))
                        {
                            _isImmersiveFullscreen = false;
                            _isSplitScreen = true;
                            _splitOrientation = capOri;
                            _splitSecondaryAppId = secondary.Config.Id;
                            RaiseImmersiveChanged();
                            LayoutEmbeddedPanes(false);
                            NotifyStateChanged();
                        }
                    }));
                });
                return;
            }

            _isImmersiveFullscreen = false;
            _isSplitScreen = true;
            _splitSecondaryAppId = secondary.Config.Id;
            if (_statusMonitor != null)
            {
                _statusMonitor.MarkAppViewed(primary.Config.Id);
                _statusMonitor.MarkAppViewed(secondary.Config.Id);
            }
            RaiseImmersiveChanged();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        private void ExitSplitScreen()
        {
            _isSplitScreen = false;
            string oldLeft = _splitLeftAppId;
            string oldRight = _splitSecondaryAppId;
            _splitLeftAppId = null;
            _splitSecondaryAppId = null;
            CleanupEphemeralSplitApps(null);
            ManagedAppState remain = GetState(_activeAppId);
            if (remain == null || remain.Config.IsEphemeralSplit)
            {
                ManagedAppState l = GetState(oldLeft);
                ManagedAppState r = GetState(oldRight);
                if (l != null && !l.Config.IsEphemeralSplit) _activeAppId = l.Config.Id;
                else if (r != null && !r.Config.IsEphemeralSplit) _activeAppId = r.Config.Id;
            }
            SaveSplitMemory();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public bool HasActiveEphemeralSplit
        {
            get
            {
                for (int i = 0; i < _apps.Count; i++)
                {
                    if (_apps[i] != null && _apps[i].Config != null && _apps[i].Config.IsEphemeralSplit)
                        return true;
                }
                return false;
            }
        }

        public void CloseEphemeralSplitPane()
        {
            string survivingId = null;
            if (_isSplitScreen)
            {
                ManagedAppState l = GetState(_splitLeftAppId);
                ManagedAppState r = GetState(_splitSecondaryAppId);
                if (l != null && !l.Config.IsEphemeralSplit) survivingId = l.Config.Id;
                else if (r != null && !r.Config.IsEphemeralSplit) survivingId = r.Config.Id;
            }
            CleanupEphemeralSplitApps(null);
            _isSplitScreen = false;
            _splitLeftAppId = null;
            _splitSecondaryAppId = null;
            if (!string.IsNullOrEmpty(survivingId))
                _activeAppId = survivingId;
            SaveSplitMemory();
            LayoutEmbeddedPanes(false);
            FocusActiveChild();
            NotifyStateChanged();
        }

        private void CleanupUnusedEphemeralSplitApps()
        {
            List<ManagedAppState> toRemove = new List<ManagedAppState>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st == null || st.Config == null || !st.Config.IsEphemeralSplit) continue;
                bool inUse = _isSplitScreen &&
                             (string.Equals(st.Config.Id, _splitLeftAppId, StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(st.Config.Id, _splitSecondaryAppId, StringComparison.OrdinalIgnoreCase));
                if (!inUse) toRemove.Add(st);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                ManagedAppState st = toRemove[i];
                IntPtr childHwnd = st.Pane != null ? st.Pane.ChildHwnd : st.Config.EphemeralTargetHwnd;
                bool closeOnExit = st.Config.EphemeralCloseOnExit;
                if (st.Pane != null)
                {
                    try { st.Pane.RestoreAndCleanup(!closeOnExit); } catch { }
                    st.Pane = null;
                }
                if (closeOnExit && childHwnd != IntPtr.Zero && NativeMethods.IsWindow(childHwnd))
                {
                    try { NativeMethods.PostMessage(childHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                _apps.Remove(st);
                if (_config.Apps != null)
                    _config.Apps.RemoveAll(delegate(AppItemConfig c) { return c != null && c.Id == st.Config.Id; });
            }
        }

        private void CleanupEphemeralSplitApps(string keepAppId)
        {
            List<ManagedAppState> toRemove = new List<ManagedAppState>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st == null || st.Config == null || !st.Config.IsEphemeralSplit) continue;
                if (!string.IsNullOrEmpty(keepAppId) && string.Equals(st.Config.Id, keepAppId, StringComparison.OrdinalIgnoreCase)) continue;
                toRemove.Add(st);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                ManagedAppState st = toRemove[i];
                IntPtr childHwnd = st.Pane != null ? st.Pane.ChildHwnd : st.Config.EphemeralTargetHwnd;
                bool closeOnExit = st.Config.EphemeralCloseOnExit;
                if (st.Pane != null)
                {
                    try { st.Pane.RestoreAndCleanup(!closeOnExit); } catch { }
                    st.Pane = null;
                }
                if (closeOnExit && childHwnd != IntPtr.Zero && NativeMethods.IsWindow(childHwnd))
                {
                    try { NativeMethods.PostMessage(childHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                _apps.Remove(st);
                if (_config.Apps != null)
                    _config.Apps.RemoveAll(delegate(AppItemConfig c) { return c != null && c.Id == st.Config.Id; });
            }
        }

        public bool IsChromeApp(AppItemConfig cfg)
        {
            if (cfg == null || cfg.IsWebView) return false;
            string pn = (cfg.ProcessName ?? string.Empty).ToLowerInvariant();
            string lp = (cfg.LaunchPath ?? string.Empty).ToLowerInvariant();
            return pn.IndexOf("chrome", StringComparison.Ordinal) >= 0 || lp.IndexOf("chrome.exe", StringComparison.Ordinal) >= 0;
        }

        public ManagedAppState FindPrimaryChromeApp()
        {
            ManagedAppState fallback = null;
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st == null || st.Config == null || st.Config.IsEphemeralSplit) continue;
                if (IsChromeApp(st.Config))
                {
                    if (st.IsEmbedded) return st;
                    if (fallback == null) fallback = st;
                }
            }
            return fallback;
        }

        public List<WindowInfo> EnumerateStandaloneChromeWindows()
        {
            List<WindowInfo> list = new List<WindowInfo>();
            HashSet<IntPtr> embedded = new HashSet<IntPtr>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st != null && st.Pane != null && st.Pane.IsValid)
                    embedded.Add(st.Pane.ChildHwnd);
            }
            List<WindowInfo> candidates = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            for (int i = 0; i < candidates.Count; i++)
            {
                WindowInfo wi = candidates[i];
                if (wi == null || wi.Hwnd == IntPtr.Zero) continue;
                if (embedded.Contains(wi.Hwnd)) continue;
                if (!string.IsNullOrEmpty(wi.ClassName) &&
                    wi.ClassName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(wi.ProcessName) &&
                    wi.ProcessName.IndexOf("chrome", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    list.Add(wi);
                }
            }
            return list;
        }

        public void SnapStandaloneChromeWindowToSplit(IntPtr hwnd, string title, bool assignLeft)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            string partnerId = _activeAppId;
            if (_isSplitScreen)
            {
                string existingOther = assignLeft ? _splitSecondaryAppId : _splitLeftAppId;
                if (!string.IsNullOrEmpty(existingOther)) partnerId = existingOther;
            }
            if (string.IsNullOrEmpty(partnerId))
            {
                ManagedAppState ch = FindPrimaryChromeApp();
                if (ch != null) partnerId = ch.Config.Id;
            }

            AppItemConfig ephCfg = new AppItemConfig();
            ephCfg.Id = "eph_chrome_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            ephCfg.Name = string.IsNullOrEmpty(title) ? "Chrome 网页" : (title.Length > 24 ? title.Substring(0, 24) + "…" : title);
            ephCfg.ProcessName = "chrome";
            ephCfg.WindowRole = "App";
            ephCfg.IsEphemeralSplit = true;
            ephCfg.EphemeralCloseOnExit = false;
            ephCfg.EphemeralTargetHwnd = hwnd;

            ManagedAppState ephSt = new ManagedAppState();
            ephSt.Config = ephCfg;
            try
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                string img = NativeMethods.GetProcessImagePath(pid);
                if (!string.IsNullOrEmpty(img)) ephSt.IconSource = NativeMethods.ExtractAppIconSource(img);
            }
            catch { }

            CleanupEphemeralSplitApps(null);
            _apps.Add(ephSt);
            if (!EmbedIntoHost(ephSt, hwnd))
            {
                _apps.Remove(ephSt);
                EmitStatus("无法吸附该独立 Chrome 窗口");
                return;
            }

            if (!string.IsNullOrEmpty(partnerId) && partnerId != ephCfg.Id)
            {
                if (assignLeft) EnterSplitLeftRight(ephCfg.Id, partnerId, SplitRatio);
                else EnterSplitLeftRight(partnerId, ephCfg.Id, SplitRatio);
            }
            else
            {
                AssignToSplitSide(ephCfg.Id, assignLeft);
            }
            EmitStatus("已将独立 Chrome 窗口吸附至分屏");
        }

        private string ResolveChromeExePath(ManagedAppState chromeSt)
        {
            if (chromeSt != null)
            {
                if (chromeSt.Config != null && !string.IsNullOrEmpty(chromeSt.Config.LaunchPath) && File.Exists(chromeSt.Config.LaunchPath))
                    return chromeSt.Config.LaunchPath;
                if (chromeSt.Pane != null && chromeSt.Pane.IsValid)
                {
                    string p = NativeMethods.GetProcessImagePath(chromeSt.Pane.ChildPid);
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
            }
            string[] candidates = new string[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return string.Empty;
        }

        private static string TryReadChromeAddressBarUrl(IntPtr chromeHwnd)
        {
            if (chromeHwnd == IntPtr.Zero || !NativeMethods.IsWindow(chromeHwnd)) return string.Empty;
            try
            {
                System.Windows.Automation.AutomationElement root = System.Windows.Automation.AutomationElement.FromHandle(chromeHwnd);
                if (root == null) return string.Empty;
                System.Windows.Automation.Condition cond = new System.Windows.Automation.PropertyCondition(
                    System.Windows.Automation.AutomationElement.ControlTypeProperty,
                    System.Windows.Automation.ControlType.Edit);
                System.Windows.Automation.AutomationElementCollection edits = root.FindAll(
                    System.Windows.Automation.TreeScope.Descendants, cond);
                for (int i = 0; i < edits.Count; i++)
                {
                    System.Windows.Automation.AutomationElement el = edits[i];
                    string nm = string.Empty;
                    try { nm = el.Current.Name ?? string.Empty; } catch { }
                    if (nm.IndexOf("Address", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        nm.IndexOf("地址", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        nm.IndexOf("搜索栏", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        object patObj;
                        if (el.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out patObj))
                        {
                            System.Windows.Automation.ValuePattern vp = patObj as System.Windows.Automation.ValuePattern;
                            if (vp != null)
                            {
                                string val = (vp.Current.Value ?? string.Empty).Trim();
                                if (!string.IsNullOrEmpty(val))
                                {
                                    if (!val.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                                        !val.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                                        !val.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase) &&
                                        val.IndexOf('.') > 0)
                                    {
                                        val = "https://" + val;
                                    }
                                    return val;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        public void ExtractChromeTabToSplitAsync(string chromeAppId, bool putExtractedOnLeft)
        {
            ManagedAppState chromeSt = !string.IsNullOrEmpty(chromeAppId) ? GetState(chromeAppId) : FindPrimaryChromeApp();
            if (chromeSt == null)
            {
                EmitStatus("未找到已配置的 Chrome 应用");
                return;
            }
            string chromeExe = ResolveChromeExePath(chromeSt);
            if (string.IsNullOrEmpty(chromeExe) || !File.Exists(chromeExe))
            {
                EmitStatus("未找到 chrome.exe 路径，无法拆分网页窗口");
                return;
            }

            string url = string.Empty;
            string title = string.Empty;
            if (_browserMonitor != null)
            {
                _browserMonitor.GetLastActiveTabInfo(chromeSt.Config.Id, out url, out title);
            }
            if (string.IsNullOrEmpty(url) && chromeSt.Hwnd != IntPtr.Zero)
            {
                url = TryReadChromeAddressBarUrl(chromeSt.Hwnd);
            }
            if (string.IsNullOrEmpty(url))
            {
                EmitStatus("未能读取 Chrome 当前网页地址，请确保已安装引力核浏览器扩展或先点击地址栏");
                return;
            }

            HashSet<IntPtr> beforeHwnds = new HashSet<IntPtr>();
            List<WindowInfo> beforeWins = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            for (int i = 0; i < beforeWins.Count; i++) beforeHwnds.Add(beforeWins[i].Hwnd);
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i] != null && _apps[i].Pane != null && _apps[i].Pane.IsValid)
                    beforeHwnds.Add(_apps[i].Pane.ChildHwnd);
            }

            EmitStatus("正在提取当前网页到独立分屏窗口…");
            string capturedUrl = url;
            string capturedTitle = title;
            string mainChromeId = chromeSt.Config.Id;

            Task.Run(delegate()
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = chromeExe;
                    psi.Arguments = "--app=\"" + capturedUrl + "\"";
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        EmitStatus("启动独立 Chrome 网页窗口失败：" + ex.Message);
                    }));
                    return;
                }

                IntPtr newHwnd = IntPtr.Zero;
                for (int attempt = 0; attempt < 38; attempt++)
                {
                    Thread.Sleep(120);
                    List<WindowInfo> cur = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
                    for (int i = 0; i < cur.Count; i++)
                    {
                        WindowInfo wi = cur[i];
                        if (wi == null || wi.Hwnd == IntPtr.Zero) continue;
                        if (beforeHwnds.Contains(wi.Hwnd)) continue;
                        if (!string.IsNullOrEmpty(wi.ClassName) &&
                            wi.ClassName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(wi.ProcessName) &&
                            wi.ProcessName.IndexOf("chrome", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            newHwnd = wi.Hwnd;
                            if (string.IsNullOrEmpty(capturedTitle)) capturedTitle = wi.Title;
                            break;
                        }
                    }
                    if (newHwnd != IntPtr.Zero) break;
                }

                _dispatcher.BeginInvoke(new Action(delegate()
                {
                    if (_disposed) return;
                    if (newHwnd == IntPtr.Zero || !NativeMethods.IsWindow(newHwnd))
                    {
                        EmitStatus("未捕获到新创建的 Chrome 网页窗口，也可手动拖出标签页后从分屏选择器吸附");
                        return;
                    }

                    string label = string.IsNullOrEmpty(capturedTitle) ? capturedUrl : capturedTitle;
                    if (label.Length > 24) label = label.Substring(0, 24) + "…";

                    AppItemConfig ephCfg = new AppItemConfig();
                    ephCfg.Id = "eph_chrome_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    ephCfg.Name = label;
                    ephCfg.ProcessName = "chrome";
                    ephCfg.WindowRole = "App";
                    ephCfg.WebUrl = capturedUrl;
                    ephCfg.IsEphemeralSplit = true;
                    ephCfg.EphemeralCloseOnExit = true;
                    ephCfg.EphemeralTargetHwnd = newHwnd;

                    ManagedAppState ephSt = new ManagedAppState();
                    ephSt.Config = ephCfg;
                    try
                    {
                        string img = NativeMethods.GetProcessImagePath(0);
                        if (File.Exists(chromeExe)) ephSt.IconSource = NativeMethods.ExtractAppIconSource(chromeExe);
                        if (img == null) { }
                    }
                    catch { }

                    CleanupEphemeralSplitApps(null);
                    _apps.Add(ephSt);
                    if (!EmbedIntoHost(ephSt, newHwnd))
                    {
                        _apps.Remove(ephSt);
                        EmitStatus("独立 Chrome 网页窗口已打开，但嵌入分屏失败");
                        return;
                    }

                    if (putExtractedOnLeft) EnterSplitLeftRight(ephCfg.Id, mainChromeId, SplitRatio);
                    else EnterSplitLeftRight(mainChromeId, ephCfg.Id, SplitRatio);
                    EmitStatus("已将当前 Chrome 网页提取至分屏");
                }));
            });
        }

        private ManagedAppState PickSecondaryForSplit(string primaryId)
        {
            if (!string.IsNullOrEmpty(_previousAppId) && _previousAppId != primaryId)
            {
                ManagedAppState prev = GetState(_previousAppId);
                if (prev != null && !IsSplitDisabledForApp(prev)) return prev;
            }
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id != primaryId && _apps[i].IsEmbedded && !IsSplitDisabledForApp(_apps[i])) return _apps[i];
            }
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id != primaryId && !IsSplitDisabledForApp(_apps[i])) return _apps[i];
            }
            return null;
        }

        public void ToggleHostMaximize()
        {
            if (_hostHwnd == IntPtr.Zero) return;
            if (_isImmersiveFullscreen)
            {
                SetImmersiveFullscreen(false);
                return;
            }
            if (NativeMethods.IsZoomed(_hostHwnd))
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_RESTORE);
            else
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_MAXIMIZE);
            ForceMaximizeRefit();
            NotifyStateChanged();
        }

        public void ToggleImmersiveFullscreen()
        {
            SetImmersiveFullscreen(!_isImmersiveFullscreen);
        }

        public void SetImmersiveFullscreen(bool enable)
        {
            if (_isImmersiveFullscreen == enable) return;
            _isImmersiveFullscreen = enable;

            if (_hostHwnd != IntPtr.Zero)
            {
                if (enable)
                {
                    if (!NativeMethods.IsZoomed(_hostHwnd))
                        NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_MAXIMIZE);
                }
                else
                {
                    if (NativeMethods.IsZoomed(_hostHwnd))
                        NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_RESTORE);
                }
            }

            RaiseImmersiveChanged();
            ForceMaximizeRefit();
            NotifyStateChanged();
        }

        public void ToggleCollapse()
        {
            _config.RailExpanded = !_config.RailExpanded;
            ConfigStore.Save(_config);
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void SetRailExpanded(bool expanded)
        {
            if (_config.RailExpanded == expanded) return;
            ToggleCollapse();
        }

        public void SetThemeMode(string mode)
        {
            _config.ThemeMode = ThemeHelper.NormalizeMode(mode);
            ConfigStore.Save(_config);
            EmbeddedPane.IsDarkTheme = IsDarkTheme;
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Pane != null && _apps[i].Pane.IsValid) _apps[i].Pane.RefreshTheme();
                if (_apps[i].WebPane != null && _apps[i].WebPane.IsValid) _apps[i].WebPane.RefreshTheme(IsDarkTheme);
            }
            Action h = ThemeChanged;
            if (h != null) h();
            NotifyStateChanged();
        }

        public void SetConsolidateTrayIcons(bool enable)
        {
            _config.ConsolidateTrayIcons = enable;
            ConfigStore.Save(_config);
            if (enable) ConsolidateTrayIconsNow();
            else TrayConsolidator.RestoreAll();
        }

        public void ConsolidateTrayIconsNow()
        {
            if (!_config.ConsolidateTrayIcons) return;
            try
            {
                TrayConsolidator.HideMatchingTrayIcons(_config.Apps, _selfPid, _hostHwnd);
            }
            catch (Exception ex)
            {
                Logger.Error("ConsolidateTrayIconsNow failed", ex);
            }
        }

        public List<TrayAppItemView> BuildTrayAppItems()
        {
            List<TrayAppItemView> list = new List<TrayAppItemView>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                TrayAppItemView v = new TrayAppItemView();
                v.AppId = st.Config.Id;
                v.Name = st.Config.Name;
                v.IconSource = st.IconSource;
                v.IsRunning = st.IsRunning;
                v.IsRestarting = st.IsRestarting;
                v.WorkStatus = st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle;
                v.IsWebView = st.Config.IsWebView;
                v.IsGeminiWidescreen = st.Config.ShouldApplyGeminiWidescreen();
                v.WidescreenOn = _config.GeminiWidescreenEnabled;
                v.WebUrl = st.Config.WebUrl;
                v.HasNativeTrayMenu = !st.Config.IsWebView && st.IsRunning &&
                    TrayConsolidator.HasLiveTrayIconForApp(st.Config.Id, st.Config, _selfPid, _hostHwnd);
                v.IsActive = (st.Config.Id == _activeAppId) || (_isSplitScreen && st.Config.Id == _splitSecondaryAppId);
                v.DoNotDisturb = _config.DoNotDisturb;
                bool autoDnd = IsAppAutoDoNotDisturb(st.Config);
                if (_browserMonitor != null)
                {
                    BrowserAppMetrics bm = _browserMonitor.GetMetrics(st.Config.Id);
                    v.HasActiveDownload = bm.HasActiveDownload;
                    v.DownloadProgress = bm.DownloadProgress;
                    v.UnreadCount = autoDnd ? 0 : bm.UnreadCount;
                }
                string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(st.WorkStatus) : string.Empty;
                if (st.IsRestarting)
                    v.StatusText = "正在重启…";
                else if (autoDnd)
                    v.StatusText = string.IsNullOrEmpty(workLbl)
                        ? L.T("toast.collector_dnd_tag")
                        : (workLbl + " · " + L.T("toast.collector_dnd_tag"));
                else if (!string.IsNullOrEmpty(workLbl))
                    v.StatusText = (v.IsActive ? (_isSplitScreen ? "并排 · " : "当前 · ") : string.Empty) + workLbl;
                else if (v.IsActive)
                    v.StatusText = _isSplitScreen ? "并排显示中" : "当前显示";
                else if (st.Config.IsWebView && st.IsEmbedded)
                    v.StatusText = "内置网页容器 · 运行中";
                else if (st.Config.IsWebView)
                    v.StatusText = "内置网页容器 · 未加载";
                else if (st.IsEmbedded)
                    v.StatusText = "已内嵌 · 点击切换";
                else if (st.IsLaunching)
                    v.StatusText = "正在启动…";
                else
                    v.StatusText = "未启动 · 点击启动";
                list.Add(v);
            }
            return list;
        }

        public ManagedAppState GetAppState(string appId)
        {
            return GetState(appId);
        }

        public List<ManagedAppState> GetVisibleSidebarApps()
        {
            List<ManagedAppState> list = new List<ManagedAppState>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st != null && st.Config != null && !st.Config.IsHiddenFromSidebar && !st.Config.IsEphemeralSplit)
                    list.Add(st);
            }
            return list;
        }

        public List<ManagedAppState> GetHiddenSidebarApps()
        {
            List<ManagedAppState> list = new List<ManagedAppState>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st != null && st.Config != null && st.Config.IsHiddenFromSidebar && !st.Config.IsEphemeralSplit)
                    list.Add(st);
            }
            return list;
        }

        public void SetHiddenFromSidebar(string appId, bool hidden)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.Config == null) return;
            st.Config.IsHiddenFromSidebar = hidden;
            ConfigStore.Save(_config);

            if (hidden)
            {
                if (_isSplitScreen && (_splitLeftAppId == appId || _splitSecondaryAppId == appId))
                {
                    if (_splitLeftAppId == appId) _splitLeftAppId = null;
                    if (_splitSecondaryAppId == appId) _splitSecondaryAppId = null;
                    if (_splitLeftAppId == null && _splitSecondaryAppId == null) _isSplitScreen = false;
                    SaveSplitMemory();
                }
                if (_activeAppId == appId)
                {
                    List<ManagedAppState> vis = GetVisibleSidebarApps();
                    _activeAppId = vis.Count > 0 ? vis[0].Config.Id : null;
                }
            }

            if (_chatCollector != null) _chatCollector.SyncWithConfig();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public bool MoveApp(string appId, int newVisibleIndex)
        {
            List<ManagedAppState> visible = GetVisibleSidebarApps();
            int oldVisibleIndex = -1;
            for (int i = 0; i < visible.Count; i++)
            {
                if (visible[i].Config.Id == appId)
                {
                    oldVisibleIndex = i;
                    break;
                }
            }
            if (oldVisibleIndex < 0 || visible.Count <= 1) return false;

            if (newVisibleIndex < 0) newVisibleIndex = 0;
            if (newVisibleIndex >= visible.Count) newVisibleIndex = visible.Count - 1;
            if (oldVisibleIndex == newVisibleIndex) return false;

            AppItemConfig item = visible[oldVisibleIndex].Config;
            AppItemConfig anchorItem = visible[newVisibleIndex].Config;

            _config.Apps.Remove(item);
            int anchorIdx = _config.Apps.IndexOf(anchorItem);
            if (anchorIdx < 0)
            {
                _config.Apps.Add(item);
            }
            else
            {
                int insertAt = newVisibleIndex > oldVisibleIndex ? anchorIdx + 1 : anchorIdx;
                if (insertAt > _config.Apps.Count) insertAt = _config.Apps.Count;
                _config.Apps.Insert(insertAt, item);
            }

            ConfigStore.Save(_config);
            RebuildStatesFromConfig();
            NotifyStateChanged();
            return true;
        }

        public bool MoveAppByDelta(string appId, int delta)
        {
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id == appId)
                {
                    return MoveApp(appId, i + delta);
                }
            }
            return false;
        }

        public bool HasNativeTrayMenu(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.Config.IsWebView) return false;
            return TrayConsolidator.HasLiveTrayIconForApp(st.Config.Id, st.Config, _selfPid, _hostHwnd);
        }

        public bool TriggerEmbeddedAppNativeTrayMenu(string appId, NativeMethods.POINT screenPt)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.Config.IsWebView) return false;
            return TrayConsolidator.TriggerNativeTrayContextMenu(st.Config.Id, st.Config, _selfPid, _hostHwnd, screenPt);
        }

        public void OpenWebAppInBrowser(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || !st.Config.IsWebView) return;
            if (st.WebPane != null && st.WebPane.IsValid)
            {
                st.WebPane.OpenInDefaultBrowser();
                return;
            }
            string url = WebViewPane.NormalizeUrl(st.Config.WebUrl);
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.Error("OpenWebAppInBrowser failed", ex);
            }
        }

        public void OpenWebAppDevTools(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || !st.Config.IsWebView || st.WebPane == null || !st.WebPane.IsValid) return;
            st.WebPane.OpenDevTools();
        }

        private List<Process> FindMatchingProcessesForApp(AppItemConfig cfg, uint primaryPid, List<uint> extraPids)
        {
            List<Process> result = new List<Process>();
            HashSet<int> seenPids = new HashSet<int>();
            HashSet<uint> targetPids = new HashSet<uint>();
            if (primaryPid != 0 && primaryPid != _selfPid) targetPids.Add(primaryPid);
            if (extraPids != null)
            {
                for (int i = 0; i < extraPids.Count; i++)
                {
                    uint ep = extraPids[i];
                    if (ep != 0 && ep != _selfPid) targetPids.Add(ep);
                }
            }

            string targetProcName = (cfg != null && !string.IsNullOrEmpty(cfg.ProcessName)) ? cfg.ProcessName : string.Empty;
            string targetFullPath = string.Empty;
            if (cfg != null && !string.IsNullOrEmpty(cfg.LaunchPath))
            {
                try { targetFullPath = Path.GetFullPath(cfg.LaunchPath); } catch { targetFullPath = cfg.LaunchPath; }
            }

            Process[] allProcs;
            try { allProcs = Process.GetProcesses(); }
            catch { return result; }

            for (int i = 0; i < allProcs.Length; i++)
            {
                Process p = allProcs[i];
                bool matched = false;
                try
                {
                    int id = p.Id;
                    if (id == (int)_selfPid || seenPids.Contains(id))
                    {
                        p.Dispose();
                        continue;
                    }
                    if (targetPids.Contains((uint)id))
                    {
                        matched = true;
                    }
                    else if (!string.IsNullOrEmpty(targetProcName) &&
                             string.Equals(p.ProcessName, targetProcName, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                    }
                    else if (!string.IsNullOrEmpty(targetFullPath))
                    {
                        string imgPath = NativeMethods.GetProcessImagePath((uint)id);
                        if (!string.IsNullOrEmpty(imgPath))
                        {
                            try
                            {
                                if (string.Equals(Path.GetFullPath(imgPath), targetFullPath, StringComparison.OrdinalIgnoreCase))
                                    matched = true;
                            }
                            catch { }
                        }
                    }

                    if (matched)
                    {
                        seenPids.Add(id);
                        result.Add(p);
                    }
                    else
                    {
                        p.Dispose();
                    }
                }
                catch
                {
                    try { p.Dispose(); } catch { }
                }
            }
            return result;
        }

        private static void DisposeProcessList(List<Process> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                try { list[i].Dispose(); } catch { }
            }
        }

        private void CollectAppWindowsAndPids(ManagedAppState st, out List<IntPtr> toClose, out List<uint> extraPids, out uint primaryPid)
        {
            toClose = new List<IntPtr>();
            extraPids = new List<uint>();
            primaryPid = st.Pid;

            if (!string.IsNullOrEmpty(st.Config.ProcessName))
            {
                List<WindowInfo> wins = EnumerateAppWindows(st.Config.ProcessName);
                for (int i = 0; i < wins.Count; i++)
                {
                    if (wins[i].Hwnd != IntPtr.Zero && !toClose.Contains(wins[i].Hwnd))
                        toClose.Add(wins[i].Hwnd);
                    if (wins[i].Pid != 0 && wins[i].Pid != _selfPid && !extraPids.Contains(wins[i].Pid))
                        extraPids.Add(wins[i].Pid);
                }
            }

            List<HiddenTrayEntry> trays = HiddenStateStore.GetHiddenTraysByAppId(st.Config.Id);
            for (int i = 0; i < trays.Count; i++)
            {
                IntPtr th = new IntPtr(trays[i].OwnerHwndValue);
                if (th != IntPtr.Zero && NativeMethods.IsWindow(th))
                {
                    uint tp;
                    NativeMethods.GetWindowThreadProcessId(th, out tp);
                    if (tp != 0 && tp != _selfPid && !extraPids.Contains(tp))
                        extraPids.Add(tp);
                }
            }

            if (st.Pane != null && st.Pane.ChildHwnd != IntPtr.Zero && !toClose.Contains(st.Pane.ChildHwnd))
                toClose.Add(st.Pane.ChildHwnd);
            if (st.LooseHwnd != IntPtr.Zero && !toClose.Contains(st.LooseHwnd))
                toClose.Add(st.LooseHwnd);
        }

        public void QuitApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null) return;

            if (st.Config.IsWebView)
            {
                DisposeWebPane(st);
                if (_isSplitScreen && (_splitSecondaryAppId == appId || _activeAppId == appId))
                {
                    _isSplitScreen = false;
                    _splitSecondaryAppId = null;
                }
                if (_activeAppId == appId)
                {
                    _activeAppId = null;
                    ManagedAppState next = ChooseInitialActiveApp();
                    if (next != null && next.IsEmbedded) _activeAppId = next.Config.Id;
                }
                LayoutEmbeddedPanes(false);
                NotifyStateChanged();
                EmitStatus("已退出网页容器：" + st.Config.Name);
                return;
            }

            st.SuppressWatchdogUntilUtc = DateTime.UtcNow.AddSeconds(6);
            List<IntPtr> toClose;
            List<uint> extraPids;
            uint primaryPid;
            CollectAppWindowsAndPids(st, out toClose, out extraPids, out primaryPid);

            if (st.Pane != null)
            {
                st.Pane.RestoreAndCleanup(true);
                st.Pane = null;
            }
            st.LooseHwnd = IntPtr.Zero;
            st.IsLaunching = false;
            st.IsRestarting = false;
            st.WorkStatus = AppWorkStatus.Idle;
            if (_statusMonitor != null) _statusMonitor.NotifyAppRunningChanged(appId, false);

            TrayConsolidator.RestoreByAppId(appId);

            if (_isSplitScreen && (_splitSecondaryAppId == appId || _activeAppId == appId))
            {
                _isSplitScreen = false;
                _splitSecondaryAppId = null;
            }
            if (_activeAppId == appId)
            {
                _activeAppId = null;
                ManagedAppState next = ChooseInitialActiveApp();
                if (next != null && next.IsEmbedded) _activeAppId = next.Config.Id;
            }

            LayoutEmbeddedPanes(false);
            NotifyStateChanged();

            for (int i = 0; i < toClose.Count; i++)
            {
                if (NativeMethods.IsWindow(toClose[i]))
                    NativeMethods.PostMessage(toClose[i], NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }

            AppItemConfig capCfg = st.Config;
            string capId = st.Config.Id;
            string capName = st.Config.Name;
            Task.Factory.StartNew(delegate()
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(2500);
                while (!_disposed && DateTime.UtcNow < deadline)
                {
                    List<Process> alive = FindMatchingProcessesForApp(capCfg, primaryPid, extraPids);
                    int count = alive.Count;
                    DisposeProcessList(alive);
                    if (count == 0) break;
                    Thread.Sleep(150);
                }

                List<Process> stubborn = FindMatchingProcessesForApp(capCfg, primaryPid, extraPids);
                for (int i = 0; i < stubborn.Count; i++)
                {
                    try
                    {
                        if (!stubborn[i].HasExited) stubborn[i].Kill();
                    }
                    catch { }
                }
                DisposeProcessList(stubborn);

                if (!_disposed)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        ManagedAppState cur = GetState(capId);
                        if (cur != null) cur.SuppressWatchdogUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
                        NotifyStateChanged();
                        EmitStatus("已退出 " + capName);
                    }));
                }
            });
        }

        public void RestartApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.IsRestarting) return;

            bool wasActive = (_activeAppId == appId);
            bool wasSplit = _isSplitScreen && (_activeAppId == appId || _splitSecondaryAppId == appId);
            string otherSplitId = null;
            SplitOrientation savedOri = _splitOrientation;
            if (wasSplit)
            {
                otherSplitId = (_activeAppId == appId) ? _splitSecondaryAppId : _activeAppId;
            }

            if (st.Config.IsWebView)
            {
                ShowRestartOverlay(appId, st.Config.Name);
                DisposeWebPane(st);
                WebViewPane wp = EnsureWebPane(st);
                if (wp != null) wp.EnsureInitializedAsync();

                if (wasSplit && !string.IsNullOrEmpty(otherSplitId))
                {
                    _isSplitScreen = true;
                    _splitOrientation = SplitOrientation.Horizontal;
                    if (_activeAppId != otherSplitId && _activeAppId != appId)
                        _activeAppId = appId;
                    _splitSecondaryAppId = (_activeAppId == appId) ? otherSplitId : appId;
                }
                else if (wasActive || string.IsNullOrEmpty(_activeAppId))
                {
                    _activeAppId = appId;
                }

                LayoutEmbeddedPanes(false);
                FocusActiveChild();
                NotifyStateChanged();
                EmitStatus("已重启网页容器：" + st.Config.Name);
                return;
            }

            // Ensure launch path exists; attempt live PID lookup before closing
            if (string.IsNullOrEmpty(st.Config.LaunchPath) || !File.Exists(st.Config.LaunchPath))
            {
                uint livePid = st.Pid;
                if (livePid != 0)
                {
                    string resolved = NativeMethods.GetProcessImagePath(livePid);
                    if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                    {
                        st.Config.LaunchPath = resolved;
                        ConfigStore.Save(_config);
                    }
                }
            }
            if (string.IsNullOrEmpty(st.Config.LaunchPath) || !File.Exists(st.Config.LaunchPath))
            {
                EmitStatus("无法重启：未找到 " + st.Config.Name + " 的可执行文件");
                return;
            }

            st.IsRestarting = true;
            st.IsLaunching = true;
            st.WorkStatus = AppWorkStatus.Idle;
            st.SuppressWatchdogUntilUtc = DateTime.UtcNow.AddSeconds(30);
            if (_statusMonitor != null) _statusMonitor.NotifyAppRunningChanged(appId, false);
            ShowRestartOverlay(appId, st.Config.Name);

            List<IntPtr> toClose;
            List<uint> extraPids;
            uint primaryPid;
            CollectAppWindowsAndPids(st, out toClose, out extraPids, out primaryPid);

            if (st.Pane != null)
            {
                st.Pane.RestoreAndCleanup(true);
                st.Pane = null;
            }
            st.LooseHwnd = IntPtr.Zero;
            TrayConsolidator.RestoreByAppId(appId);

            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
            EmitStatus("正在重启 " + st.Config.Name + "…");

            for (int i = 0; i < toClose.Count; i++)
            {
                if (NativeMethods.IsWindow(toClose[i]))
                    NativeMethods.PostMessage(toClose[i], NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }

            AppItemConfig capCfg = st.Config;
            string capId = st.Config.Id;
            string capName = st.Config.Name;
            Task.Factory.StartNew(delegate()
            {
                DateTime closeDeadline = DateTime.UtcNow.AddMilliseconds(2500);
                while (!_disposed && DateTime.UtcNow < closeDeadline)
                {
                    List<Process> alive = FindMatchingProcessesForApp(capCfg, primaryPid, extraPids);
                    int count = alive.Count;
                    DisposeProcessList(alive);
                    if (count == 0) break;
                    Thread.Sleep(150);
                }

                List<Process> stubborn = FindMatchingProcessesForApp(capCfg, primaryPid, extraPids);
                for (int i = 0; i < stubborn.Count; i++)
                {
                    try
                    {
                        if (!stubborn[i].HasExited) stubborn[i].Kill();
                    }
                    catch { }
                }
                DisposeProcessList(stubborn);

                if (stubborn.Count > 0)
                {
                    DateTime killWait = DateTime.UtcNow.AddMilliseconds(1000);
                    while (!_disposed && DateTime.UtcNow < killWait)
                    {
                        List<Process> still = FindMatchingProcessesForApp(capCfg, primaryPid, extraPids);
                        int cnt = still.Count;
                        DisposeProcessList(still);
                        if (cnt == 0) break;
                        Thread.Sleep(100);
                    }
                }

                if (_disposed) return;
                Thread.Sleep(300);
                LaunchProcess(capCfg);

                DateTime launchDeadline = DateTime.UtcNow.AddSeconds(25);
                IntPtr found = IntPtr.Zero;
                while (!_disposed && DateTime.UtcNow < launchDeadline)
                {
                    found = FindBestWindowForApp(capCfg);
                    if (found != IntPtr.Zero) break;
                    Thread.Sleep(250);
                }

                if (!_disposed)
                {
                    _dispatcher.BeginInvoke(new Action(delegate()
                    {
                        ManagedAppState cur = GetState(capId);
                        if (cur == null) return;
                        cur.IsRestarting = false;
                        cur.IsLaunching = false;
                        cur.SuppressWatchdogUntilUtc = DateTime.MinValue;

                        if (found != IntPtr.Zero && EmbedIntoHost(cur, found))
                        {
                            if (wasSplit && !string.IsNullOrEmpty(otherSplitId))
                            {
                                ManagedAppState other = GetState(otherSplitId);
                                if (other != null && other.IsEmbedded)
                                {
                                    _isSplitScreen = true;
                                    _splitOrientation = SplitOrientation.Horizontal;
                                    if (_activeAppId != otherSplitId && _activeAppId != capId)
                                        _activeAppId = capId;
                                    _splitSecondaryAppId = (_activeAppId == capId) ? otherSplitId : capId;
                                }
                                else if (wasActive || string.IsNullOrEmpty(_activeAppId))
                                {
                                    _activeAppId = capId;
                                }
                            }
                            else if (wasActive || string.IsNullOrEmpty(_activeAppId))
                            {
                                _activeAppId = capId;
                            }
                            LayoutEmbeddedPanes(false);
                            FocusActiveChild();
                            ConsolidateTrayIconsNow();
                            EmitStatus("已重启并重新接入 " + capName);
                        }
                        else
                        {
                            EmitStatus("已重启 " + capName);
                        }
                        CloseRestartOverlay(capId);
                        NotifyStateChanged();
                    }));
                }
            });
        }

        public string BuildTrayFallbackTip()
        {
            if (_apps.Count == 0) return "引力核";
            List<string> names = new List<string>();
            for (int i = 0; i < _apps.Count; i++) names.Add(_apps[i].Config.Name);
            return "引力核\n已整合：" + string.Join("、", names.ToArray());
        }

        public void RestoreHostToFront()
        {
            if (_hostHwnd == IntPtr.Zero) return;
            if (NativeMethods.IsIconic(_hostHwnd))
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_RESTORE);
            else if (!NativeMethods.IsWindowVisible(_hostHwnd))
                NativeMethods.ShowWindow(_hostHwnd, NativeMethods.SW_SHOW);

            if (TryBringActiveModalToFront != null && TryBringActiveModalToFront())
                return;

            NativeMethods.ForceForeground(_hostHwnd);
        }

        public List<WindowInfo> EnumerateAppWindows(string processName)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            if (string.IsNullOrEmpty(processName)) return result;

            // Include already embedded windows for this app
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.Pane != null && st.Pane.IsValid && string.Equals(st.Config.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                {
                    WindowInfo wi = new WindowInfo();
                    wi.Hwnd = st.Pane.ChildHwnd;
                    wi.Pid = st.Pane.ChildPid;
                    wi.ProcessName = st.Config.ProcessName;
                    wi.Title = NativeMethods.GetWindowTitleText(st.Pane.ChildHwnd);
                    wi.IsVisible = true;
                    result.Add(wi);
                }
            }

            List<WindowInfo> all = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            for (int i = 0; i < all.Count; i++)
            {
                WindowInfo w = all[i];
                if (string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                {
                    bool dup = false;
                    for (int j = 0; j < result.Count; j++)
                    {
                        if (result[j].Hwnd == w.Hwnd) { dup = true; break; }
                    }
                    if (!dup) result.Add(w);
                }
            }
            return result;
        }

        public WindowRole ResolveEffectiveRole(AppItemConfig cfg)
        {
            return ResolveEffectiveRole(cfg, IntPtr.Zero);
        }

        public WindowRole ResolveEffectiveRole(AppItemConfig cfg, IntPtr liveHwnd)
        {
            if (cfg == null) return WindowRole.App;
            WindowRole explicitRole = WindowRoleHelper.Parse(cfg.WindowRole);
            if (explicitRole == WindowRole.App) return WindowRole.App;
            if (explicitRole == WindowRole.Chat) return WindowRole.Chat;

            bool collectorOn = cfg.ChatCollector != null && cfg.ChatCollector.Enabled;
            string title = cfg.BoundTitle ?? string.Empty;
            string cls = cfg.BoundClassName ?? string.Empty;
            if (liveHwnd != IntPtr.Zero && NativeMethods.IsWindow(liveHwnd))
            {
                string lt = NativeMethods.GetWindowTitleText(liveHwnd);
                string lc = NativeMethods.GetWindowClassText(liveHwnd);
                if (!string.IsNullOrEmpty(lt)) title = lt;
                if (!string.IsNullOrEmpty(lc)) cls = lc;
            }
            if (string.IsNullOrEmpty(title)) title = cfg.Name ?? string.Empty;

            bool hasSiblingMain = false;
            if (WindowRoleClassifier.IsChatProcess(cfg.ProcessName) &&
                !WindowRoleClassifier.IsMainWindow(cfg.ProcessName, title, cls))
            {
                List<WindowInfo> sibs = EnumerateAppWindows(cfg.ProcessName);
                for (int i = 0; i < sibs.Count; i++)
                {
                    if (liveHwnd != IntPtr.Zero && sibs[i].Hwnd == liveHwnd) continue;
                    if (WindowRoleClassifier.IsMainWindow(sibs[i].ProcessName, sibs[i].Title, sibs[i].ClassName))
                    {
                        hasSiblingMain = true;
                        break;
                    }
                }
            }
            return WindowRoleClassifier.ClassifyWindow(cfg.ProcessName, title, cls, collectorOn, hasSiblingMain);
        }

        public WindowRole EnsureRoleResolvedAndPersisted(ManagedAppState st, IntPtr liveHwnd)
        {
            if (st == null || st.Config == null) return WindowRole.App;
            WindowRole role = ResolveEffectiveRole(st.Config, liveHwnd);
            if (role != WindowRole.Chat) return role;

            bool cfgDirty = false;
            if (!string.Equals(st.Config.WindowRole, "Chat", StringComparison.OrdinalIgnoreCase))
            {
                st.Config.WindowRole = "Chat";
                st.Config.IsManualWindowBind = true;
                st.Config.AutoLaunch = false;
                cfgDirty = true;
            }

            string chatTitle = string.Empty;
            if (liveHwnd != IntPtr.Zero && NativeMethods.IsWindow(liveHwnd))
            {
                string liveTitle = NativeMethods.GetWindowTitleText(liveHwnd);
                string liveCls = NativeMethods.GetWindowClassText(liveHwnd);
                if (!string.IsNullOrEmpty(liveTitle) && !WindowRoleClassifier.IsMainWindow(st.Config.ProcessName, liveTitle, liveCls))
                {
                    chatTitle = liveTitle.Trim();
                    if (!string.Equals(st.Config.BoundTitle, chatTitle, StringComparison.Ordinal))
                    {
                        st.Config.BoundTitle = chatTitle;
                        cfgDirty = true;
                    }
                }
                if (!string.IsNullOrEmpty(liveCls) && !string.Equals(st.Config.BoundClassName, liveCls, StringComparison.Ordinal))
                {
                    st.Config.BoundClassName = liveCls;
                    cfgDirty = true;
                }
            }

            if (string.IsNullOrEmpty(chatTitle) && !string.IsNullOrEmpty(st.Config.BoundTitle))
            {
                chatTitle = st.Config.BoundTitle.Trim();
            }

            if (!string.IsNullOrEmpty(chatTitle) &&
                !WindowRoleClassifier.IsMainWindow(st.Config.ProcessName, chatTitle, st.Config.BoundClassName) &&
                WindowRoleClassifier.IsGenericAppName(st.Config.Name, st.Config.ProcessName))
            {
                string newName = WindowRoleClassifier.TrimDisplayName(chatTitle);
                if (!string.IsNullOrEmpty(newName) && !string.Equals(st.Config.Name, newName, StringComparison.Ordinal))
                {
                    st.Config.Name = newName;
                    cfgDirty = true;
                }
            }

            if (cfgDirty)
            {
                ConfigStore.Save(_config);
                if (_chatCollector != null) _chatCollector.SyncWithConfig();
                NotifyStateChanged();
            }
            return WindowRole.Chat;
        }

        public void SetAppWindowRole(string appId, WindowRole newRole)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || st.Config == null) return;
            st.Config.WindowRole = WindowRoleHelper.ToValue(newRole);
            if (newRole == WindowRole.Chat)
            {
                st.Config.AutoLaunch = false;
                st.Config.IsManualWindowBind = true;
                EnsureRoleResolvedAndPersisted(st, st.Hwnd);
                if (string.IsNullOrEmpty(st.Config.BoundTitle))
                    st.Config.BoundTitle = st.Config.Name ?? string.Empty;
                EmitStatus(L.F("msg.marked_as_chat", st.Config.Name));
            }
            else
            {
                EmitStatus(L.F("msg.marked_as_app", st.Config.Name));
            }
            ConfigStore.Save(_config);
            if (_chatCollector != null) _chatCollector.SyncWithConfig();
            NotifyStateChanged();
        }

        public void AttachOrReconnectApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null) return;
            if (st.IsEmbedded)
            {
                SwitchToApp(appId);
                ForceMaximizeRefit();
                return;
            }
            SwitchToApp(appId);
        }

        private bool TryAttachExistingForApp(ManagedAppState target, out bool handledAsyncOrBlocked)
        {
            handledAsyncOrBlocked = false;
            if (target == null || target.Config == null) return false;

            WindowRole role = ResolveEffectiveRole(target.Config);
            if (role == WindowRole.Chat)
            {
                IntPtr chatHwnd = FindMatchingChatWindow(target.Config);
                if (chatHwnd != IntPtr.Zero)
                {
                    WakeHiddenWindow(chatHwnd);
                    return EmbedIntoHost(target, chatHwnd);
                }
                handledAsyncOrBlocked = true;
                string disp = !string.IsNullOrEmpty(target.Config.BoundTitle)
                    ? target.Config.BoundTitle
                    : target.Config.Name;
                EmitStatus(L.F("msg.chat_window_not_found", disp));
                return false;
            }

            if (target.LooseHwnd != IntPtr.Zero && NativeMethods.IsWindow(target.LooseHwnd))
            {
                string lTitle = NativeMethods.GetWindowTitleText(target.LooseHwnd);
                string lCls = NativeMethods.GetWindowClassText(target.LooseHwnd);
                if (NativeMethods.GetAncestor(target.LooseHwnd, NativeMethods.GA_ROOT) != _hostHwnd &&
                    !WindowRoleClassifier.IsKnownChatWindowClass(lCls))
                {
                    WakeHiddenWindow(target.LooseHwnd);
                    if (EmbedIntoHost(target, target.LooseHwnd))
                        return true;
                }
            }

            bool hasAliveProcess;
            IntPtr found = FindBestWindowForAppRole(target.Config, true, out hasAliveProcess);
            if (found != IntPtr.Zero)
            {
                WakeHiddenWindow(found);
                return EmbedIntoHost(target, found);
            }

            if (hasAliveProcess)
            {
                handledAsyncOrBlocked = true;
                TryWakeTrayAndAttachAsync(target);
                return false;
            }

            return false;
        }

        private static void WakeHiddenWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            try
            {
                if (!NativeMethods.IsWindowVisible(hwnd))
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                if (NativeMethods.IsIconic(hwnd))
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                else
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
            }
            catch { }
        }

        private void TryWakeTrayAndAttachAsync(ManagedAppState target)
        {
            if (target == null || target.IsLaunching) return;
            target.IsLaunching = true;
            NotifyStateChanged();

            bool sentTrayActivate = false;
            try
            {
                sentTrayActivate = TrayConsolidator.TriggerNativeTrayActivate(
                    target.Config.Id, target.Config, _selfPid, _hostHwnd);
            }
            catch { }

            if (!sentTrayActivate)
            {
                target.IsLaunching = false;
                NotifyStateChanged();
                EmitStatus(L.F("msg.tray_app_running_hidden", target.Config.Name));
                return;
            }

            string capId = target.Config.Id;
            AppItemConfig capCfg = target.Config;
            string capName = target.Config.Name;
            Task.Factory.StartNew(delegate()
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(2500);
                IntPtr found = IntPtr.Zero;
                while (!_disposed && DateTime.UtcNow < deadline)
                {
                    bool alive;
                    found = FindBestWindowForAppRole(capCfg, true, out alive);
                    if (found != IntPtr.Zero) break;
                    Thread.Sleep(200);
                }
                _dispatcher.BeginInvoke(new Action(delegate()
                {
                    ManagedAppState cur = GetState(capId);
                    if (cur == null) return;
                    cur.IsLaunching = false;
                    if (found != IntPtr.Zero)
                    {
                        WakeHiddenWindow(found);
                        if (EmbedIntoHost(cur, found))
                        {
                            _activeAppId = cur.Config.Id;
                            if (cur.Config.IsDetached)
                            {
                                cur.Config.IsDetached = false;
                                ConfigStore.Save(_config);
                            }
                            LayoutEmbeddedPanes(false);
                            FocusActiveChild();
                            SchedulePostFocusVerify(_activeAppId);
                            ConsolidateTrayIconsNow();
                            NotifyStateChanged();
                            return;
                        }
                    }
                    NotifyStateChanged();
                    EmitStatus(L.F("msg.tray_app_running_hidden", capName));
                }));
            });
        }

        private IntPtr FindMatchingChatWindow(AppItemConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.ProcessName)) return IntPtr.Zero;

            List<WindowInfo> visible = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            for (int i = 0; i < visible.Count; i++)
            {
                WindowInfo w = visible[i];
                if (NativeMethods.GetAncestor(w.Hwnd, NativeMethods.GA_ROOT) == _hostHwnd) continue;
                int s = WindowRoleClassifier.ScoreChatWindowMatch(cfg, w);
                if (s > bestScore)
                {
                    bestScore = s;
                    bestHwnd = w.Hwnd;
                }
            }
            if (bestHwnd != IntPtr.Zero) return bestHwnd;

            // Also inspect hidden top-level windows of matching processes (never match main window)
            List<Process> alive = FindMatchingProcessesForApp(cfg, 0, null);
            HashSet<uint> pids = new HashSet<uint>();
            for (int i = 0; i < alive.Count; i++) pids.Add((uint)alive[i].Id);
            DisposeProcessList(alive);
            if (pids.Count == 0) return IntPtr.Zero;

            List<WindowInfo> allTop = NativeMethods.EnumerateProcessTopLevelWindows(pids, _hostHwnd);
            for (int i = 0; i < allTop.Count; i++)
            {
                WindowInfo w = allTop[i];
                int s = WindowRoleClassifier.ScoreChatWindowMatch(cfg, w);
                if (s > bestScore)
                {
                    bestScore = s;
                    bestHwnd = w.Hwnd;
                }
            }
            return bestHwnd;
        }

        private IntPtr FindBestWindowForAppRole(AppItemConfig cfg, bool includeHiddenIfAlive, out bool hasAliveProcess)
        {
            hasAliveProcess = false;
            if (cfg == null || string.IsNullOrEmpty(cfg.ProcessName)) return IntPtr.Zero;
            if (ResolveEffectiveRole(cfg) == WindowRole.Chat)
            {
                return FindMatchingChatWindow(cfg);
            }

            List<WindowInfo> all = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            IntPtr fallbackVisible = IntPtr.Zero;
            bool isChatProc = WindowRoleClassifier.IsChatProcess(cfg.ProcessName);
            for (int i = 0; i < all.Count; i++)
            {
                WindowInfo w = all[i];
                if (!string.Equals(w.ProcessName, cfg.ProcessName, StringComparison.OrdinalIgnoreCase)) continue;
                if (NativeMethods.GetAncestor(w.Hwnd, NativeMethods.GA_ROOT) == _hostHwnd) continue;
                if (WindowRoleClassifier.IsMainWindow(w.ProcessName, w.Title, w.ClassName))
                    return w.Hwnd;
                if (WindowRoleClassifier.IsKnownChatWindowClass(w.ClassName))
                    continue;
                if (isChatProc && WindowRoleClassifier.ClassifyWindow(w.ProcessName, w.Title, w.ClassName, false, false) == WindowRole.Chat)
                    continue;
                if (fallbackVisible == IntPtr.Zero) fallbackVisible = w.Hwnd;
            }
            if (fallbackVisible != IntPtr.Zero) return fallbackVisible;

            List<Process> alive = FindMatchingProcessesForApp(cfg, 0, null);
            HashSet<uint> pids = new HashSet<uint>();
            for (int i = 0; i < alive.Count; i++) pids.Add((uint)alive[i].Id);
            DisposeProcessList(alive);
            hasAliveProcess = pids.Count > 0;

            if (!hasAliveProcess || !includeHiddenIfAlive) return IntPtr.Zero;

            List<WindowInfo> hiddenWins = NativeMethods.EnumerateProcessTopLevelWindows(pids, _hostHwnd);
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = -1;
            for (int i = 0; i < hiddenWins.Count; i++)
            {
                WindowInfo w = hiddenWins[i];
                if (WindowRoleClassifier.IsKnownChatWindowClass(w.ClassName)) continue;
                if (isChatProc && WindowRoleClassifier.ClassifyWindow(w.ProcessName, w.Title, w.ClassName, false, false) == WindowRole.Chat)
                    continue;

                int score = 10;
                if (WindowRoleClassifier.IsMainWindow(w.ProcessName, w.Title, w.ClassName)) score += 60;
                if (!string.IsNullOrEmpty(w.ClassName))
                {
                    if (w.ClassName.IndexOf("FLUTTER_RUNNER_WIN32_WINDOW", StringComparison.OrdinalIgnoreCase) >= 0) score += 55;
                    else if (w.ClassName.IndexOf("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) >= 0) score += 35;
                }
                if (!string.IsNullOrEmpty(w.Title))
                {
                    score += 20;
                    if (!string.IsNullOrEmpty(cfg.Name) && w.Title.IndexOf(cfg.Name, StringComparison.OrdinalIgnoreCase) >= 0)
                        score += 25;
                    if (!string.IsNullOrEmpty(cfg.ProcessName) && w.Title.IndexOf(cfg.ProcessName, StringComparison.OrdinalIgnoreCase) >= 0)
                        score += 20;
                }
                RectPx r;
                if (NativeMethods.GetRawRect(w.Hwnd, out r))
                {
                    if (r.Width >= 400 && r.Height >= 300) score += 20;
                    else if (r.Width >= 200 && r.Height >= 150) score += 10;
                }
                if (w.IsVisible) score += 15;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestHwnd = w.Hwnd;
                }
            }
            return bestHwnd;
        }

        private IntPtr FindBestWindowForApp(AppItemConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.ProcessName)) return IntPtr.Zero;
            if (ResolveEffectiveRole(cfg) == WindowRole.Chat)
                return FindMatchingChatWindow(cfg);
            if (cfg.IsManualWindowBind) return IntPtr.Zero;
            bool dummyAlive;
            return FindBestWindowForAppRole(cfg, true, out dummyAlive);
        }

        public void LaunchNewInstanceOfApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null || string.IsNullOrEmpty(st.Config.LaunchPath) || !File.Exists(st.Config.LaunchPath))
            {
                EmitStatus("未找到有效的启动路径");
                return;
            }
            LaunchProcess(st.Config);
            EmitStatus("正在启动 " + st.Config.Name + "…");
        }

        private void LaunchAndSwitchAsync(ManagedAppState st)
        {
            if (string.IsNullOrEmpty(st.Config.LaunchPath) || !File.Exists(st.Config.LaunchPath))
            {
                EmitStatus("未找到 " + st.Config.Name + " 的可执行文件");
                return;
            }
            st.IsLaunching = true;
            NotifyStateChanged();
            LaunchProcess(st.Config);

            Task.Factory.StartNew(delegate()
            {
                DateTime deadline = DateTime.UtcNow.AddSeconds(20);
                IntPtr found = IntPtr.Zero;
                while (!_disposed && DateTime.UtcNow < deadline)
                {
                    found = FindBestWindowForApp(st.Config);
                    if (found != IntPtr.Zero) break;
                    Thread.Sleep(250);
                }
                _dispatcher.BeginInvoke(new Action(delegate()
                {
                    st.IsLaunching = false;
                    if (found != IntPtr.Zero && EmbedIntoHost(st, found))
                    {
                        _activeAppId = st.Config.Id;
                        LayoutEmbeddedPanes(false);
                        FocusActiveChild();
                        SchedulePostFocusVerify(_activeAppId);
                        ConsolidateTrayIconsNow();
                    }
                    NotifyStateChanged();
                }));
            });
        }

        private void LaunchProcess(AppItemConfig item)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = item.LaunchPath;
                if (!string.IsNullOrEmpty(item.LaunchArgs)) psi.Arguments = item.LaunchArgs;
                psi.WorkingDirectory = Path.GetDirectoryName(item.LaunchPath);
                psi.UseShellExecute = true;
                Process.Start(psi);
                Logger.Info("Launched app: " + item.Name);
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to launch " + item.Name, ex);
            }
        }

        public void DetachApp(string appId)
        {
            ManagedAppState st = GetState(appId);
            if (st == null) return;
            st.Config.IsDetached = true;
            ConfigStore.Save(_config);
            if (st.Pane != null)
            {
                st.Pane.RestoreAndCleanup(true);
                st.Pane = null;
            }
            if (st.WebPane != null)
            {
                DisposeWebPane(st);
            }
            TrayConsolidator.RestoreByAppId(appId);
            if (_isSplitScreen && (_splitSecondaryAppId == appId || _splitLeftAppId == appId || _activeAppId == appId))
            {
                if (_splitLeftAppId == appId) _splitLeftAppId = null;
                if (_splitSecondaryAppId == appId) _splitSecondaryAppId = null;
                if (_splitLeftAppId == null && _splitSecondaryAppId == null) _isSplitScreen = false;
                SaveSplitMemory();
            }
            if (_activeAppId == appId)
            {
                _activeAppId = null;
                ManagedAppState next = ChooseInitialActiveApp();
                if (next != null && next.IsEmbedded) _activeAppId = next.Config.Id;
            }
            EmitStatus(L.F("msg.detached", st.Config.Name));
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void AddAppConfig(AppItemConfig newItem, IntPtr optionalBindHwnd)
        {
            if (newItem == null) return;
            _config.Apps.Add(newItem);
            ConfigStore.Save(_config);
            RebuildStatesFromConfig();

            if (optionalBindHwnd != IntPtr.Zero && NativeMethods.IsWindow(optionalBindHwnd))
            {
                ManagedAppState st = GetState(newItem.Id);
                if (st != null && EmbedIntoHost(st, optionalBindHwnd))
                {
                    _activeAppId = newItem.Id;
                }
            }
            else if (newItem.IsWebView)
            {
                ManagedAppState st = GetState(newItem.Id);
                if (st != null)
                {
                    WebViewPane wp = EnsureWebPane(st);
                    if (wp != null) wp.EnsureInitializedAsync();
                    _activeAppId = newItem.Id;
                }
            }
            LayoutEmbeddedPanes(false);
            ConsolidateTrayIconsNow();
            NotifyStateChanged();
        }

        public void RemoveAppConfig(string appId)
        {
            DetachApp(appId);
            _config.Apps.RemoveAll(delegate(AppItemConfig c) { return c.Id == appId; });
            ConfigStore.Save(_config);
            RebuildStatesFromConfig();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void SaveConfigChanges()
        {
            ConfigStore.Save(_config);
            RebuildStatesFromConfig();
            if (_browserMonitor != null && _config != null && _config.Apps != null)
            {
                for (int i = 0; i < _config.Apps.Count; i++)
                {
                    AppItemConfig app = _config.Apps[i];
                    if (app != null && _config.IsAppAutoDoNotDisturb(app))
                    {
                        _browserMonitor.ClearUnread(app.Id);
                    }
                }
            }
            if (_chatCollector != null) _chatCollector.SyncWithConfig();
            if (_isSplitScreen && (IsSplitDisabledForApp(_splitLeftAppId) || IsSplitDisabledForApp(_splitSecondaryAppId)))
            {
                ExitSplitScreen();
                return;
            }
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void ReleaseAllWindows()
        {
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.Pane != null)
                {
                    st.Pane.RestoreAndCleanup(true);
                    st.Pane = null;
                }
                if (st.WebPane != null)
                {
                    DisposeWebPane(st);
                }
                if (st.LooseHwnd != IntPtr.Zero && NativeMethods.IsWindow(st.LooseHwnd))
                {
                    NativeMethods.ShowWindow(st.LooseHwnd, NativeMethods.SW_SHOW);
                    TaskbarHelper.RestoreToTaskbar(st.LooseHwnd);
                }
            }
            TrayConsolidator.RestoreAll();
            HiddenStateStore.RecoverOrphanedHiddenWindows();
            HiddenStateStore.Clear();
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        public void CloseAllManagedApps()
        {
            List<IntPtr> toClose = new List<IntPtr>();
            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (st.Pane != null)
                {
                    IntPtr ch = st.Pane.ChildHwnd;
                    st.Pane.RestoreAndCleanup(true);
                    st.Pane = null;
                    if (ch != IntPtr.Zero) toClose.Add(ch);
                }
                if (st.WebPane != null)
                {
                    DisposeWebPane(st);
                }
                if (st.Config.IsWebView || string.IsNullOrEmpty(st.Config.ProcessName)) continue;
                List<WindowInfo> wins = EnumerateAppWindows(st.Config.ProcessName);
                for (int j = 0; j < wins.Count; j++)
                {
                    if (!toClose.Contains(wins[j].Hwnd)) toClose.Add(wins[j].Hwnd);
                }
            }
            TrayConsolidator.RestoreAll();
            HiddenStateStore.Clear();
            for (int i = 0; i < toClose.Count; i++)
            {
                if (NativeMethods.IsWindow(toClose[i]))
                    NativeMethods.PostMessage(toClose[i], NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        }

        private ManagedAppState ChooseInitialActiveApp()
        {
            ManagedAppState preferred = GetState(_config.LastActiveAppId);
            if (preferred != null && preferred.IsEmbedded && !preferred.Config.IsHiddenFromSidebar) return preferred;
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].IsEmbedded && !_apps[i].Config.IsHiddenFromSidebar) return _apps[i];
            }
            List<ManagedAppState> vis = GetVisibleSidebarApps();
            if (vis.Count > 0) return vis[0];
            return _apps.Count > 0 ? _apps[0] : null;
        }

        private ManagedAppState GetState(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return null;
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id == appId) return _apps[i];
            }
            return null;
        }

        private ManagedAppState GetActiveState()
        {
            return GetState(_activeAppId);
        }

        private void RaiseImmersiveChanged()
        {
            Action h = ImmersiveChanged;
            if (h != null) h();
        }

        private void NotifyStateChanged()
        {
            Action h = StateChanged;
            if (h != null) h();
        }

        private void NotifyWorkStatusChanged()
        {
            Action h = WorkStatusChanged;
            if (h != null) h();
        }

        private void EmitStatus(string msg)
        {
            Action<string> h = StatusMessage;
            if (h != null) h(msg);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            HookDragRendering(false);
            if (_inspectTimer != null) { _inspectTimer.Stop(); _inspectTimer = null; }
            if (_watchdogTimer != null) { _watchdogTimer.Stop(); _watchdogTimer = null; }
            if (_fitRetryTimer != null) { _fitRetryTimer.Stop(); _fitRetryTimer = null; }
            if (_focusVerifyTimer != null) { _focusVerifyTimer.Stop(); _focusVerifyTimer = null; }
            if (_statusMonitor != null) { _statusMonitor.Dispose(); _statusMonitor = null; }
            if (_linkRouter != null) { _linkRouter.Dispose(); _linkRouter = null; }
            if (_browserMonitor != null) { _browserMonitor.Dispose(); _browserMonitor = null; }
            if (_hibernation != null) { _hibernation.Dispose(); _hibernation = null; }
            if (_chatCollector != null) { _chatCollector.Dispose(); _chatCollector = null; }
            foreach (KeyValuePair<string, RestartOverlayWindow> kv in _restartOverlays)
            {
                try { kv.Value.Close(); } catch { }
            }
            _restartOverlays.Clear();
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Pane != null)
                {
                    try { _apps[i].Pane.RestoreAndCleanup(true); } catch { }
                    _apps[i].Pane = null;
                }
                if (_apps[i].WebPane != null) DisposeWebPane(_apps[i]);
            }
            try { TrayConsolidator.RestoreAll(); } catch { }
        }
    }
}
