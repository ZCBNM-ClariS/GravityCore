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
        private DispatcherTimer _clientDragTimer;
        private AppStatusMonitor _statusMonitor;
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
            get { return _splitOrientation; }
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

        public int EffectiveSidebarWidthDip
        {
            get { return _config.RailExpanded ? 216 : 88; }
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
                    return _splitOrientation == SplitOrientation.Vertical
                        ? "引力核 - 上下并排"
                        : "引力核 - 左右并排";
                }
                ManagedAppState active = GetActiveState();
                if (active != null)
                    return "引力核 - " + active.Config.Name;
                return "引力核";
            }
        }

        public WindowDockManager(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            _selfPid = (uint)Process.GetCurrentProcess().Id;
            _config = ConfigStore.Load();
            _splitOrientation = string.Equals(_config.LastSplitOrientation, "vertical", StringComparison.OrdinalIgnoreCase)
                ? SplitOrientation.Vertical
                : SplitOrientation.Horizontal;
            RebuildStatesFromConfig();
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

        private WebViewPane EnsureWebPane(ManagedAppState st)
        {
            if (st == null || !st.Config.IsWebView) return null;
            if (st.WebPane != null && st.WebPane.IsValid) return st.WebPane;

            WebViewPane wp = new WebViewPane(
                st.Config.Id,
                st.Config.WebUrl,
                st.Config.ShouldApplyGeminiWidescreen(),
                IsDarkTheme,
                _config.GeminiWidescreenEnabled,
                _config.GeminiWidescreenWidthPercent,
                _config.GeminiWidescreenMaxWidthPx);

            st.WebPane = wp;
            wp.WorkStatusReported += OnWebViewWorkStatusReported;
            if (_attachWebElement != null)
                _attachWebElement(wp.RootElement);
            return wp;
        }

        private void OnWebViewWorkStatusReported(string appId, AppWorkStatus status)
        {
            if (_statusMonitor != null)
                _statusMonitor.ReportWebViewStatus(appId, status);
        }

        private void DisposeWebPane(ManagedAppState st)
        {
            if (st == null || st.WebPane == null) return;
            WebViewPane wp = st.WebPane;
            wp.WorkStatusReported -= OnWebViewWorkStatusReported;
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

            _clientDragTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher);
            _clientDragTimer.Interval = TimeSpan.FromMilliseconds(8);
            _clientDragTimer.Tick += ClientDragTimerTick;

            if (_statusMonitor == null)
            {
                _statusMonitor = new AppStatusMonitor(GetAppsSnapshot, IsAppBeingViewed, OnStatusesUpdatedFromMonitor);
                _statusMonitor.Start();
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
                                    (_isSplitScreen && string.Equals(_splitSecondaryAppId, appId, StringComparison.OrdinalIgnoreCase));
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
                    if (st.WorkStatus != next)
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
            if (_clientDragTimer != null) _clientDragTimer.Start();
        }

        private void ClientDragTimerTick(object sender, EventArgs e)
        {
            if (!_clientDragActive)
            {
                if (_clientDragTimer != null) _clientDragTimer.Stop();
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
            if (_clientDragTimer != null) _clientDragTimer.Stop();
            if (NativeMethods.GetCapture() == _hostHwnd)
                NativeMethods.ReleaseCapture();

            EmbeddedPane pane = _dragPane;
            _dragPane = null;
            RaiseClientDragChanged(false);

            if (pane != null && pane.IsValid)
            {
                pane.FitChildAsync();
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
                if (st.Config.IsWebView) continue;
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
                    IntPtr found = FindBestWindowForApp(st.Config);
                    if (found != IntPtr.Zero)
                    {
                        if (_config.AutoAttachOnStartup)
                        {
                            EmbedIntoHost(st, found);
                            changed = true;
                        }
                        else if (st.LooseHwnd != found)
                        {
                            st.LooseHwnd = found;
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
                    WebViewPane wp = EnsureWebPane(st);
                    if (wp != null && st.Config.AutoLaunch)
                    {
                        wp.EnsureInitializedAsync();
                    }
                    continue;
                }
                IntPtr found = FindBestWindowForApp(st.Config);
                if (found != IntPtr.Zero)
                {
                    EmbedIntoHost(st, found);
                }
                else if (_config.AutoAttachOnStartup && st.Config.AutoLaunch &&
                         !string.IsNullOrEmpty(st.Config.LaunchPath) && File.Exists(st.Config.LaunchPath))
                {
                    toLaunch.Add(st.Config);
                    st.IsLaunching = true;
                }
            }

            ManagedAppState initial = ChooseInitialActiveApp();
            if (initial != null && initial.IsRunning)
                _activeAppId = initial.Config.Id;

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

            if (st.IconSource == null)
            {
                string p = NativeMethods.GetProcessImagePath(pane.ChildPid);
                if (!string.IsNullOrEmpty(p))
                    st.IconSource = NativeMethods.ExtractAppIconSource(p);
            }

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

        public void LayoutEmbeddedPanes(bool resizing)
        {
            if (_hostHwnd == IntPtr.Zero || NativeMethods.IsIconic(_hostHwnd)) return;

            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(_hostHwnd, out cr)) return;
            int cw = cr.Right - cr.Left;
            int ch = cr.Bottom - cr.Top;
            if (cw <= 20 || ch <= 20) return;

            int leftMargin = _isImmersiveFullscreen ? 0 : EffectiveSidebarWidthPx;
            int availW = Math.Max(10, cw - leftMargin);

            ManagedAppState active = GetActiveState();
            ManagedAppState secondary = _isSplitScreen ? GetState(_splitSecondaryAppId) : null;
            bool needFitRetry = false;
            double dpiScale = GetDpiScaleSafe();

            for (int i = 0; i < _apps.Count; i++)
            {
                ManagedAppState st = _apps[i];
                if (!st.IsEmbedded) continue;

                RectPx targetRect = new RectPx();
                bool visible = false;
                bool isActivePane = false;

                if (_isSplitScreen && active != null && secondary != null && active.IsEmbedded && secondary.IsEmbedded)
                {
                    if (st.Config.Id == active.Config.Id)
                    {
                        visible = true;
                        isActivePane = true;
                        if (_splitOrientation == SplitOrientation.Vertical)
                            targetRect = new RectPx(leftMargin, 0, cw, ch / 2);
                        else
                            targetRect = new RectPx(leftMargin, 0, leftMargin + availW / 2, ch);
                    }
                    else if (st.Config.Id == secondary.Config.Id)
                    {
                        visible = true;
                        isActivePane = true;
                        if (_splitOrientation == SplitOrientation.Vertical)
                            targetRect = new RectPx(leftMargin, ch / 2, cw, ch);
                        else
                            targetRect = new RectPx(leftMargin + availW / 2, 0, cw, ch);
                    }
                }
                else
                {
                    isActivePane = (active != null && st.Config.Id == active.Config.Id);
                    visible = isActivePane;
                    if (visible)
                        targetRect = new RectPx(leftMargin, 0, cw, ch);
                }

                if (st.Config.IsWebView && st.WebPane != null && st.WebPane.IsValid)
                {
                    st.WebPane.Place(targetRect, dpiScale, visible, isActivePane);
                }
                else if (st.Pane != null && st.Pane.IsValid)
                {
                    if (!st.Pane.Place(targetRect, visible, isActivePane, resizing) && isActivePane)
                        needFitRetry = true;
                }
            }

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
                active.Pane.FocusChild();
                active.Pane.SyncScreenPos(false);
            }
        }

        private void SyncVisibleScreenPositions(bool force)
        {
            ManagedAppState active = GetActiveState();
            if (active != null && active.Pane != null && active.Pane.IsValid) active.Pane.SyncScreenPos(force);
            if (_isSplitScreen)
            {
                ManagedAppState sec = GetState(_splitSecondaryAppId);
                if (sec != null && sec.Pane != null && sec.Pane.IsValid) sec.Pane.SyncScreenPos(force);
            }
        }

        public void SwitchToApp(string appId)
        {
            ManagedAppState target = GetState(appId);
            if (target == null) return;

            if (target.Config.IsWebView)
            {
                WebViewPane wp = EnsureWebPane(target);
                if (wp != null) wp.EnsureInitializedAsync();
            }
            else if (!target.IsEmbedded)
            {
                IntPtr found = target.LooseHwnd != IntPtr.Zero && NativeMethods.IsWindow(target.LooseHwnd)
                    ? target.LooseHwnd
                    : FindBestWindowForApp(target.Config);
                if (found != IntPtr.Zero)
                    EmbedIntoHost(target, found);
            }

            if (!target.IsEmbedded)
            {
                LaunchAndSwitchAsync(target);
                return;
            }

            if (_isSplitScreen)
            {
                _isSplitScreen = false;
                _splitSecondaryAppId = null;
            }

            if (_activeAppId != target.Config.Id)
            {
                _previousAppId = _activeAppId;
                _activeAppId = target.Config.Id;
                _config.LastActiveAppId = _activeAppId;
                ConfigStore.Save(_config);
            }

            LayoutEmbeddedPanes(false);
            if (target.WebPane != null && target.WebPane.IsValid)
                target.WebPane.FocusContent();
            else if (target.Pane != null && target.Pane.IsValid)
                target.Pane.FocusChild();
            if (_statusMonitor != null)
                _statusMonitor.MarkAppViewed(target.Config.Id);
            NotifyStateChanged();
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
            _splitSecondaryAppId = null;
            LayoutEmbeddedPanes(false);
            NotifyStateChanged();
        }

        private ManagedAppState PickSecondaryForSplit(string primaryId)
        {
            if (!string.IsNullOrEmpty(_previousAppId) && _previousAppId != primaryId)
            {
                ManagedAppState prev = GetState(_previousAppId);
                if (prev != null) return prev;
            }
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id != primaryId && _apps[i].IsEmbedded) return _apps[i];
            }
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id != primaryId) return _apps[i];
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
            LayoutEmbeddedPanes(false);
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
                string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(st.WorkStatus) : string.Empty;
                if (st.IsRestarting)
                    v.StatusText = "正在重启…";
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

        public bool MoveApp(string appId, int newVisibleIndex)
        {
            int oldVisibleIndex = -1;
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Config.Id == appId)
                {
                    oldVisibleIndex = i;
                    break;
                }
            }
            if (oldVisibleIndex < 0 || _apps.Count <= 1) return false;

            if (newVisibleIndex < 0) newVisibleIndex = 0;
            if (newVisibleIndex >= _apps.Count) newVisibleIndex = _apps.Count - 1;
            if (oldVisibleIndex == newVisibleIndex) return false;

            AppItemConfig item = _apps[oldVisibleIndex].Config;
            AppItemConfig anchorItem = _apps[newVisibleIndex].Config;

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
                st.Pane.RestoreAndCleanup(false);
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
                DisposeWebPane(st);
                WebViewPane wp = EnsureWebPane(st);
                if (wp != null) wp.EnsureInitializedAsync();

                if (wasSplit && !string.IsNullOrEmpty(otherSplitId))
                {
                    _isSplitScreen = true;
                    _splitOrientation = savedOri;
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

            List<IntPtr> toClose;
            List<uint> extraPids;
            uint primaryPid;
            CollectAppWindowsAndPids(st, out toClose, out extraPids, out primaryPid);

            if (st.Pane != null)
            {
                st.Pane.RestoreAndCleanup(false);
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
                                    _splitOrientation = savedOri;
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

        private IntPtr FindBestWindowForApp(AppItemConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.ProcessName)) return IntPtr.Zero;
            List<WindowInfo> all = NativeMethods.EnumerateCandidateWindows(true, _selfPid);
            for (int i = 0; i < all.Count; i++)
            {
                WindowInfo w = all[i];
                if (string.Equals(w.ProcessName, cfg.ProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    // Avoid re-matching already-embedded windows
                    if (NativeMethods.GetAncestor(w.Hwnd, NativeMethods.GA_ROOT) == _hostHwnd) continue;
                    return w.Hwnd;
                }
            }
            return IntPtr.Zero;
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
            if (preferred != null && preferred.IsEmbedded) return preferred;
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].IsEmbedded) return _apps[i];
            }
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
            if (_inspectTimer != null) { _inspectTimer.Stop(); _inspectTimer = null; }
            if (_watchdogTimer != null) { _watchdogTimer.Stop(); _watchdogTimer = null; }
            if (_fitRetryTimer != null) { _fitRetryTimer.Stop(); _fitRetryTimer = null; }
            if (_clientDragTimer != null) { _clientDragTimer.Stop(); _clientDragTimer = null; }
            if (_statusMonitor != null) { _statusMonitor.Dispose(); _statusMonitor = null; }
            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].WebPane != null) DisposeWebPane(_apps[i]);
            }
        }
    }
}
