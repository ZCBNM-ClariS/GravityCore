// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WindowDockHub
{
    public class SidebarWindow : Window
    {
        private const double CIRCLE_SIZE = 42.0;

        private readonly WindowDockManager _manager;
        private readonly uint _wakeMessageId;
        private readonly uint _exitMessageId;
        private readonly bool _startMinimized;
        private UiPalette _palette;

        // v1.1.0 controllers
        private readonly HotkeyManager _hotkeys = new HotkeyManager();
        private RadialMenuWindow _radialMenu;
        private SlideTransitionOverlay _slideOverlay;
        private SlideTransitionOverlay _activeSingleOverlay;
        private bool _altCycleActive;
        private readonly Dictionary<string, System.Windows.Media.Imaging.BitmapSource> _cycleFrameCache = new Dictionary<string, System.Windows.Media.Imaging.BitmapSource>(StringComparer.OrdinalIgnoreCase);

        // v1.1.0 split UI overlays
        private EmptySplitPlaceholder _emptyLeftHolder;
        private EmptySplitPlaceholder _emptyRightHolder;
        private Border _splitDivider;
        private Border _splitDividerHairline;
        private SplitSwapOverlayWindow _splitSwapOverlay;
        private bool _draggingSplitDivider;
        private Border _snapPreviewOverlay;
        private bool _dragIsSnapOut;
        private bool _dragSnapLeft;
        private DispatcherTimer _dragHoverSwitchTimer;
        private string _dragHoverTargetAppId;
        private ColumnDefinition _contentCol;
        private bool _silentStartupDone;

        private Grid _hostGrid;
        private ColumnDefinition _sidebarCol;
        private Border _outerGlassBorder;
        private Border _capsuleBorder;
        private Grid _headerGrid;
        private StackPanel _brandPanel;
        private TextBlock _railTitleBlock;
        private Button _foldBtn;
        private class AppRowVisualRefs
        {
            public string AppId;
            public Border Row;
            public AppAvatarBadge Badge;
            public Grid SplitOverlay;
            public TextBlock NameTb;
            public TextBlock StatusTb;
            public int Index;
        }

        private DispatcherTimer _splitHoverShowTimer;
        private DispatcherTimer _splitHoverHideTimer;
        private string _splitHoverCandidateAppId;
        private string _splitHoverVisibleAppId;
        private int _splitHoverAnimToken;

        private readonly Dictionary<string, AppRowVisualRefs> _appRowRefs = new Dictionary<string, AppRowVisualRefs>(StringComparer.OrdinalIgnoreCase);

        private StackPanel _appIconsPanel;
        private Canvas _dragOverlayCanvas;
        private Border _dragInsertLine;
        private Border _activeSlidePill;
        private double _lastActivePillY = -1.0;
        private Ellipse _activeSlideRing;
        private double _lastActiveRingY = -1.0;
        private string _lastRowsSignature;
        private string _dragAppId;
        private int _dragStartIndex = -1;
        private int _dragTargetIndex = -1;
        private Point _dragStartPoint;
        private bool _isDraggingApp;
        private Border _dragSourceRow;
        private bool _isHoverRailDragging;
        private Border _addRow;
        private Border _botDivider;
        private Button _minBtn;
        private Button _splitBtn;
        private Button _dndBtn;
        private Button _maxBtn;
        private Button _drawerBtn;
        private Button _settingsBtn;
        private HiddenDrawerPopup _drawerPopup;
        private bool _collectorEventsHooked;

        private Border _contentGround;
        private Canvas _webViewHostCanvas;
        private StackPanel _vacantPanel;
        private TextBlock _vacantTitle;
        private TextBlock _vacantSub;

        private Border _captureBarBorder;
        private Ellipse _captureStatusDot;
        private TextBlock _captureStatusLabel;
        private TextBlock _captureSepDot;
        private TextBlock _captureStatsText;
        private TextBlock _capturePeriodText;
        private Button _capturePackBtn;
        private Button _captureImeBtn;
        private DispatcherTimer _captureStatsTimer;
        private string _captureBarAppId;
        private int _captureStatsToken;
        private ChatCaptureStatsSnapshot _lastCaptureSnap;

        private FloatingImeBar _floatingImeBar;
        private string _floatingImeTargetAppId;
        private DateTime _lastImeCheckUtc = DateTime.MinValue;
        private DateTime _imeFallbackCooldownUntilUtc = DateTime.MinValue;
        private int _consecutiveImeFailCount;
        private string _lastImeFailAppId;

        private SplitModePopover _splitPopover;
        private DispatcherTimer _splitPopoverHideTimer;
        private bool _hoverSplitBtn;
        private bool _hoverSplitPopover;

        private AnimatedSplitIcon _splitAnimIcon;
        private AnimatedFullscreenIcon _fullAnimIcon;
        private AnimatedGearIcon _gearAnimIcon;

        private FullscreenEdgeTriggerWindow _edgeTriggerWin;
        private FullscreenHoverRailWindow _hoverRailWin;
        private DispatcherTimer _hoverRailHideTimer;
        private bool _hoverEdgeOrRail;
        private readonly List<Window> _activeModals = new List<Window>();
        private bool _bringingModalToFront;
        private bool _isAnyModalOpen
        {
            get { return _activeModals.Count > 0; }
        }
        private bool _isContextMenuOpen;

        private ShellTrayIcon _trayIcon;
        private uint _taskbarCreatedMsg;
        private TrayHoverCard _trayHoverCard;
        private DispatcherTimer _trayHoverHideTimer;
        private bool _hoverTrayCard;

        private bool _exiting;
        private bool _closeAllOnExit;
        private bool _fastBlurActive;
        private DispatcherTimer _acrylicRestoreTimer;
        private DispatcherTimer _glassRefreshTimer;

        public SidebarWindow(uint wakeMessageId, uint exitMessageId)
            : this(wakeMessageId, exitMessageId, false)
        {
        }

        public SidebarWindow(uint wakeMessageId, uint exitMessageId, bool startMinimized)
        {
            _wakeMessageId = wakeMessageId;
            _exitMessageId = exitMessageId;
            _startMinimized = startMinimized;
            _manager = new WindowDockManager(Dispatcher);
            _palette = UiPalette.ForDark(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
            DialogStyles.ApplySidebarToolTipStyle(this, _palette, _manager.IsSidebarOnRight);
            ToolTipService.SetInitialShowDelay(this, 280);
            ToolTipService.SetBetweenShowDelay(this, 100);

            _manager.StateChanged += OnManagerStateChanged;
            _manager.WorkStatusChanged += OnWorkStatusChanged;
            _manager.ThemeChanged += OnThemeChanged;
            _manager.ImmersiveChanged += OnImmersiveChanged;
            _manager.ClientDragChanged += OnClientDragChanged;
            _manager.LayoutConfigChanged += OnLayoutConfigChanged;
            _manager.BackdropSettingChanged += OnBackdropSettingChanged;
            _manager.HostRestoreRequested += OnHostRestoreRequested;
            _manager.TryBringActiveModalToFront = BringActiveModalToFront;
            _manager.StatusMessage += ShowStatusBanner;
            L.LanguageChanged += OnLanguageChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            _dragHoverSwitchTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
            _dragHoverSwitchTimer.Interval = TimeSpan.FromMilliseconds(380);
            _dragHoverSwitchTimer.Tick += delegate(object s, EventArgs e)
            {
                _dragHoverSwitchTimer.Stop();
                if (!string.IsNullOrEmpty(_dragHoverTargetAppId))
                {
                    SwitchWithSlide(_dragHoverTargetAppId, false);
                }
            };

            _splitHoverShowTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
            _splitHoverShowTimer.Interval = TimeSpan.FromMilliseconds(480);
            _splitHoverShowTimer.Tick += delegate(object s, EventArgs e)
            {
                _splitHoverShowTimer.Stop();
                if (_isDraggingApp || !string.IsNullOrEmpty(_dragHoverTargetAppId)) return;
                string candId = _splitHoverCandidateAppId;
                if (string.IsNullOrEmpty(candId)) return;
                AppRowVisualRefs refs;
                if (_appRowRefs.TryGetValue(candId, out refs) && refs != null && refs.Row != null && refs.Row.IsMouseOver)
                {
                    ShowSplitOverlayForApp(candId);
                }
            };

            _splitHoverHideTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
            _splitHoverHideTimer.Interval = TimeSpan.FromMilliseconds(180);
            _splitHoverHideTimer.Tick += delegate(object s, EventArgs e)
            {
                _splitHoverHideTimer.Stop();
                string visId = _splitHoverVisibleAppId;
                if (string.IsNullOrEmpty(visId)) return;
                AppRowVisualRefs refs;
                if (!_appRowRefs.TryGetValue(visId, out refs) || refs == null || refs.Row == null || !refs.Row.IsMouseOver)
                {
                    HideSplitOverlayForApp(visId, true);
                }
            };

            _acrylicRestoreTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _acrylicRestoreTimer.Interval = TimeSpan.FromMilliseconds(150);
            _acrylicRestoreTimer.Tick += delegate(object s, EventArgs e)
            {
                _acrylicRestoreTimer.Stop();
                if (_fastBlurActive && !_manager.IsImmersiveFullscreen)
                {
                    IntPtr h = new WindowInteropHelper(this).Handle;
                    NativeMethods.EnableAcrylicBackdrop(h, _manager.IsDarkTheme, false);
                    _fastBlurActive = false;
                }
            };

            _glassRefreshTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _glassRefreshTimer.Interval = TimeSpan.FromMilliseconds(80);
            _glassRefreshTimer.Tick += delegate(object s, EventArgs e)
            {
                _glassRefreshTimer.Stop();
                ApplyGlassBackdropNow();
            };

            _splitPopoverHideTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _splitPopoverHideTimer.Interval = TimeSpan.FromMilliseconds(180);
            _splitPopoverHideTimer.Tick += delegate(object s, EventArgs e)
            {
                _splitPopoverHideTimer.Stop();
                if (!_hoverSplitBtn && !_hoverSplitPopover) CloseSplitPopover();
            };

            _trayHoverHideTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _trayHoverHideTimer.Interval = TimeSpan.FromMilliseconds(380);
            _trayHoverHideTimer.Tick += delegate(object s, EventArgs e)
            {
                _trayHoverHideTimer.Stop();
                if (!_hoverTrayCard) CloseTrayHoverCard();
            };

            _hoverRailHideTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _hoverRailHideTimer.Interval = TimeSpan.FromMilliseconds(260);
            _hoverRailHideTimer.Tick += delegate(object s, EventArgs e)
            {
                _hoverRailHideTimer.Stop();
                if (!_hoverEdgeOrRail && !_hoverSplitBtn && !_hoverSplitPopover && !_isAnyModalOpen && !_isContextMenuOpen && !_isHoverRailDragging)
                {
                    HideHoverRail();
                }
            };

            _captureStatsTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _captureStatsTimer.Interval = TimeSpan.FromSeconds(4);
            _captureStatsTimer.Tick += delegate(object s, EventArgs e)
            {
                if (!string.IsNullOrEmpty(_captureBarAppId))
                {
                    RequestCaptureStatsRefresh(_captureBarAppId);
                }
            };

            _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");

            Title = "引力核";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            // Enable WPF glass frame composition properly for Win10 Acrylic
            System.Windows.Shell.WindowChrome chrome = new System.Windows.Shell.WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(0);
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.UseAeroCaptionButtons = false;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, chrome);

            DockConfig cfg = _manager.Config;
            double waW = SystemParameters.WorkArea.Width;
            double waH = SystemParameters.WorkArea.Height;
            Width = cfg.HostWidth >= 780 ? Math.Min(cfg.HostWidth, waW) : Math.Min(1440, waW - 80);
            Height = cfg.HostHeight >= 540 ? Math.Min(cfg.HostHeight, waH) : Math.Min(900, waH - 60);
            if (cfg.HostLeft >= 0 && cfg.HostTop >= 0 && cfg.HostLeft + Width <= waW + 40 && cfg.HostTop + Height <= waH + 40)
            {
                Left = cfg.HostLeft;
                Top = cfg.HostTop;
                WindowStartupLocation = WindowStartupLocation.Manual;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                Icon = NativeMethods.ExtractAppIconSource(exePath);
            }
            catch { }

            BuildUi();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
            Activated += delegate(object s, EventArgs e)
            {
                if (_isAnyModalOpen)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        BringActiveModalToFront();
                    }));
                }
            };
            StateChanged += delegate(object s, EventArgs e)
            {
                SyncSplitSwapOverlayVisibilityAndPos();
                if (_isAnyModalOpen && WindowState != WindowState.Minimized)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        BringActiveModalToFront();
                    }));
                }
            };
            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e) { SyncSplitSwapOverlayVisibilityAndPos(); };
        }

        private void BuildUi()
        {
            _hostGrid = new Grid();
            _hostGrid.UseLayoutRounding = true;
            _hostGrid.SnapsToDevicePixels = true;
            _sidebarCol = new ColumnDefinition { Width = new GridLength(_manager.EffectiveSidebarWidthDip) };
            _contentCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _hostGrid.ColumnDefinitions.Add(_sidebarCol);
            _hostGrid.ColumnDefinitions.Add(_contentCol);

            // Left column: full-coverage outer frosted glass + inner floating capsule
            _outerGlassBorder = new Border();
            _outerGlassBorder.Background = _palette.OuterGlassTint;
            _outerGlassBorder.BorderBrush = _palette.OuterRimBrush;
            _outerGlassBorder.BorderThickness = new Thickness(1, 1, 0, 1);
            _outerGlassBorder.SnapsToDevicePixels = true;

            _capsuleBorder = new Border();
            _capsuleBorder.Margin = new Thickness(10, 10, 10, 10);
            _capsuleBorder.CornerRadius = new CornerRadius(_manager.IsRailExpanded ? 22 : 34);
            _capsuleBorder.Background = _palette.CapsuleBg;
            _capsuleBorder.BorderBrush = _palette.CapsuleRimBrush;
            _capsuleBorder.BorderThickness = new Thickness(1);
            _capsuleBorder.SnapsToDevicePixels = true;

            Grid railRoot = new Grid();
            railRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            railRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            railRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Draggable header -> native HTCAPTION drag with full Aero Snap support!
            _headerGrid = new Grid();
            _headerGrid.Height = 58;
            _headerGrid.Background = Brushes.Transparent;
            _headerGrid.MouseLeftButtonDown += OnHeaderMouseDown;

            _brandPanel = new StackPanel();
            _brandPanel.Orientation = Orientation.Horizontal;
            _brandPanel.VerticalAlignment = VerticalAlignment.Center;
            _brandPanel.Margin = new Thickness(16, 0, 56, 0);

            if (Icon != null)
            {
                Image brandImg = new Image();
                brandImg.Source = Icon;
                brandImg.Width = 20;
                brandImg.Height = 20;
                brandImg.VerticalAlignment = VerticalAlignment.Center;
                brandImg.Margin = new Thickness(0, 0, 8, 0);
                RenderOptions.SetBitmapScalingMode(brandImg, BitmapScalingMode.HighQuality);
                _brandPanel.Children.Add(brandImg);
            }

            _railTitleBlock = new TextBlock();
            _railTitleBlock.Text = L.T("app.name");
            _railTitleBlock.FontSize = 17.5;
            _railTitleBlock.FontWeight = FontWeights.Medium;
            _railTitleBlock.Foreground = _palette.Ink;
            _railTitleBlock.VerticalAlignment = VerticalAlignment.Center;
            _brandPanel.Children.Add(_railTitleBlock);
            _headerGrid.Children.Add(_brandPanel);

            _foldBtn = CreateRailActionButton(null, L.T("sidebar.collapse"), 40);
            _foldBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.ToggleCollapse(); };
            _headerGrid.Children.Add(_foldBtn);

            _minBtn = CreateRailActionButton(null, L.T("sidebar.minimize"), 32);
            _minBtn.Click += delegate(object s, RoutedEventArgs e) { MinimizeHostWindow(); };
            _headerGrid.Children.Add(_minBtn);

            Grid.SetRow(_headerGrid, 0);
            railRoot.Children.Add(_headerGrid);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            StackPanel midStack = new StackPanel();
            midStack.Margin = new Thickness(0, 4, 0, 4);

            Grid appsHost = new Grid();
            appsHost.ClipToBounds = false;
            _appIconsPanel = new StackPanel();
            _appIconsPanel.ClipToBounds = false;
            appsHost.Children.Add(_appIconsPanel);

            _dragOverlayCanvas = new Canvas();
            _dragOverlayCanvas.IsHitTestVisible = false;
            _activeSlidePill = new Border();
            _activeSlidePill.Width = 3.5;
            _activeSlidePill.Height = 26;
            _activeSlidePill.CornerRadius = new CornerRadius(1.75);
            _activeSlidePill.Background = _palette.Indicator;
            _activeSlidePill.Visibility = Visibility.Collapsed;
            Canvas.SetLeft(_activeSlidePill, 2);
            Canvas.SetTop(_activeSlidePill, 0);
            _dragOverlayCanvas.Children.Add(_activeSlidePill);
            _activeSlideRing = new Ellipse();
            _activeSlideRing.Width = CIRCLE_SIZE;
            _activeSlideRing.Height = CIRCLE_SIZE;
            _activeSlideRing.StrokeThickness = 2.4;
            _activeSlideRing.Stroke = _palette.Indicator;
            _activeSlideRing.IsHitTestVisible = false;
            _activeSlideRing.Visibility = Visibility.Collapsed;
            Canvas.SetLeft(_activeSlideRing, 0);
            Canvas.SetTop(_activeSlideRing, 0);
            _dragOverlayCanvas.Children.Add(_activeSlideRing);
            _dragInsertLine = new Border();
            _dragInsertLine.Height = 3;
            _dragInsertLine.CornerRadius = new CornerRadius(1.5);
            _dragInsertLine.Background = _palette.Indicator;
            _dragInsertLine.Visibility = Visibility.Collapsed;
            _dragOverlayCanvas.Children.Add(_dragInsertLine);
            appsHost.Children.Add(_dragOverlayCanvas);

            midStack.Children.Add(appsHost);

            _addRow = BuildAddRow();
            midStack.Children.Add(_addRow);

            sv.Content = midStack;
            Grid.SetRow(sv, 1);
            railRoot.Children.Add(sv);

            StackPanel bottom = new StackPanel();
            bottom.Margin = new Thickness(0, 6, 0, 14);

            _splitBtn = CreateRailActionButton(null, L.T("sidebar.dock_side_tip"), 40);
            _splitBtn.Visibility = Visibility.Collapsed; // v1.1.0: removed legacy split button
            bottom.Children.Add(_splitBtn);

            _dndBtn = CreateRailActionButton(null, L.T("sidebar.dnd_off_tip"), 42);
            _dndBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.SetDoNotDisturb(!_manager.Config.DoNotDisturb); };
            bottom.Children.Add(_dndBtn);

            _maxBtn = CreateRailActionButton(null, "全屏显示 / 还原窗口", 42);
            _maxBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.ToggleImmersiveFullscreen(); };
            _maxBtn.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (_fullAnimIcon != null) _fullAnimIcon.SetHovered(true);
            };
            _maxBtn.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (_fullAnimIcon != null) _fullAnimIcon.SetHovered(false);
            };
            bottom.Children.Add(_maxBtn);

            _drawerBtn = CreateRailActionButton(null, L.T("drawer.tooltip"), 42);
            _drawerBtn.Click += delegate(object s, RoutedEventArgs e) { ToggleDrawerPopup(); };
            bottom.Children.Add(_drawerBtn);

            _botDivider = new Border();
            _botDivider.Height = 1;
            _botDivider.Margin = new Thickness(14, 7, 14, 7);
            _botDivider.Background = _palette.Divider;
            bottom.Children.Add(_botDivider);

            _settingsBtn = CreateRailActionButton(null, "设置与管理", 42);
            _settingsBtn.Click += delegate(object s, RoutedEventArgs e) { OpenSettingsDialog(); };
            _settingsBtn.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (_gearAnimIcon != null) _gearAnimIcon.SetHovered(true);
            };
            _settingsBtn.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (_gearAnimIcon != null) _gearAnimIcon.SetHovered(false);
            };
            bottom.Children.Add(_settingsBtn);

            Grid.SetRow(bottom, 2);
            railRoot.Children.Add(bottom);

            _capsuleBorder.Child = railRoot;
            _outerGlassBorder.Child = _capsuleBorder;
            Grid.SetColumn(_outerGlassBorder, 0);
            _hostGrid.Children.Add(_outerGlassBorder);

            // Right column: fallback vacant/loading background behind native SetParent panes
            _contentGround = new Border();
            _contentGround.BorderThickness = new Thickness(0);
            _contentGround.Margin = new Thickness(0);
            _contentGround.Background = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
            _vacantPanel = new StackPanel();
            _vacantPanel.VerticalAlignment = VerticalAlignment.Center;
            _vacantPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _vacantTitle = new TextBlock();
            _vacantTitle.Text = "正在接入应用窗口…";
            _vacantTitle.FontSize = 22;
            _vacantTitle.FontWeight = FontWeights.Medium;
            _vacantTitle.Foreground = _palette.Ink;
            _vacantTitle.HorizontalAlignment = HorizontalAlignment.Center;
            _vacantPanel.Children.Add(_vacantTitle);
            _vacantSub = new TextBlock();
            _vacantSub.Text = "点击左侧应用图标即可无缝切换，或点「+」添加更多桌面软件。";
            _vacantSub.FontSize = 15;
            _vacantSub.Foreground = _palette.Minor;
            _vacantSub.Margin = new Thickness(0, 8, 0, 0);
            _vacantSub.HorizontalAlignment = HorizontalAlignment.Center;
            _vacantPanel.Children.Add(_vacantSub);
            _contentGround.Child = _vacantPanel;
            Grid.SetColumn(_contentGround, 1);
            _hostGrid.Children.Add(_contentGround);

            // Overlay host canvas for built-in WebView2 containers, empty split placeholders, divider & snap preview
            _webViewHostCanvas = new Canvas();
            _webViewHostCanvas.Background = null;
            _webViewHostCanvas.ClipToBounds = true;
            Grid.SetColumn(_webViewHostCanvas, 0);
            Grid.SetColumnSpan(_webViewHostCanvas, 2);
            _hostGrid.Children.Add(_webViewHostCanvas);

            _captureBarBorder = BuildCaptureStatsBar();
            _webViewHostCanvas.Children.Add(_captureBarBorder);

            _snapPreviewOverlay = new Border();
            _snapPreviewOverlay.Background = new SolidColorBrush(Color.FromArgb(65, 96, 165, 250));
            _snapPreviewOverlay.BorderBrush = new SolidColorBrush(Color.FromArgb(200, 96, 165, 250));
            _snapPreviewOverlay.BorderThickness = new Thickness(2);
            _snapPreviewOverlay.CornerRadius = new CornerRadius(12);
            _snapPreviewOverlay.IsHitTestVisible = false;
            _snapPreviewOverlay.Visibility = Visibility.Collapsed;
            TextBlock snapLbl = new TextBlock();
            snapLbl.FontSize = 18;
            snapLbl.FontWeight = FontWeights.Medium;
            snapLbl.Foreground = Brushes.White;
            snapLbl.HorizontalAlignment = HorizontalAlignment.Center;
            snapLbl.VerticalAlignment = VerticalAlignment.Center;
            _snapPreviewOverlay.Child = snapLbl;
            _webViewHostCanvas.Children.Add(_snapPreviewOverlay);

            _emptyLeftHolder = new EmptySplitPlaceholder(true, _palette, OpenSplitPicker, delegate() { _manager.ExitSplitScreenPublic(); });
            _emptyLeftHolder.Visibility = Visibility.Collapsed;
            _webViewHostCanvas.Children.Add(_emptyLeftHolder);

            _emptyRightHolder = new EmptySplitPlaceholder(false, _palette, OpenSplitPicker, delegate() { _manager.ExitSplitScreenPublic(); });
            _emptyRightHolder.Visibility = Visibility.Collapsed;
            _webViewHostCanvas.Children.Add(_emptyRightHolder);

            _splitDivider = new Border();
            _splitDivider.Width = 7;
            _splitDivider.Background = _palette.IsDark ? UiPalette.Brush("#181A20") : UiPalette.Brush("#E2E8F0");
            _splitDivider.Cursor = Cursors.SizeWE;
            _splitDivider.SnapsToDevicePixels = true;
            _splitDivider.UseLayoutRounding = true;
            _splitDivider.Visibility = Visibility.Collapsed;
            _splitDividerHairline = new Border();
            _splitDividerHairline.Width = 1;
            _splitDividerHairline.HorizontalAlignment = HorizontalAlignment.Center;
            _splitDividerHairline.Background = _palette.IsDark ? UiPalette.Brush("#2A2F3D") : UiPalette.Brush("#CBD5E1");
            _splitDividerHairline.IsHitTestVisible = false;
            _splitDivider.Child = _splitDividerHairline;
            _splitDivider.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _draggingSplitDivider = true;
                _splitDivider.CaptureMouse();
                e.Handled = true;
            };
            _splitDivider.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!_draggingSplitDivider || e.LeftButton != MouseButtonState.Pressed) return;
                RectPx cr = _manager.GetContentAreaClientRectPx();
                double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
                if (dpi <= 0.01) dpi = 1.0;
                Point pt = e.GetPosition(_webViewHostCanvas);
                double localX = pt.X * dpi - cr.Left;
                double ratio = localX / Math.Max(1.0, cr.Width);
                _manager.SetSplitRatio(ratio, false);
                SyncSplitChromeOverlays();
            };
            _splitDivider.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_draggingSplitDivider) return;
                _draggingSplitDivider = false;
                if (_splitDivider.IsMouseCaptured) _splitDivider.ReleaseMouseCapture();
                _manager.SetSplitRatio(_manager.SplitRatio, true);
                SyncSplitChromeOverlays();
            };
            _webViewHostCanvas.Children.Add(_splitDivider);

            _manager.SetWebViewHostCallbacks(
                delegate(FrameworkElement el)
                {
                    if (_webViewHostCanvas != null && el != null && !_webViewHostCanvas.Children.Contains(el))
                        _webViewHostCanvas.Children.Add(el);
                },
                delegate(FrameworkElement el)
                {
                    if (_webViewHostCanvas != null && el != null && _webViewHostCanvas.Children.Contains(el))
                        _webViewHostCanvas.Children.Remove(el);
                },
                delegate()
                {
                    IntPtr h = new WindowInteropHelper(this).Handle;
                    return NativeMethods.GetDpiScaleForWindow(h);
                });

            Content = _hostGrid;
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (e.ClickCount == 2)
            {
                _manager.ToggleHostMaximize();
                return;
            }
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.POINT pt;
            if (NativeMethods.GetCursorPos(out pt))
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(hwnd, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), NativeMethods.PackLParam(pt.X, pt.Y));
            }
        }

        private Button CreateRailActionButton(UIElement content, string tooltip, double height)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.Height = height;
            btn.Margin = new Thickness(8, 2, 8, 2);
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Focusable = false;
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.Template = UiFactory.PillButtonTemplate(20, _palette.RailHover);
            return btn;
        }

        private Border BuildAddRow()
        {
            Border row = new Border();
            row.Cursor = Cursors.Hand;
            row.Background = Brushes.Transparent;
            row.Margin = new Thickness(0, 4, 0, 2);
            row.ToolTip = "添加或吸附其他桌面软件";

            row.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (_manager.IsRailExpanded)
                {
                    row.Background = _palette.RailHover;
                }
                else
                {
                    Grid g = row.Child as Grid;
                    if (g != null && g.Children.Count > 0)
                    {
                        Grid tileHost = g.Children[0] as Grid;
                        if (tileHost != null)
                        {
                            ScaleTransform stf = tileHost.RenderTransform as ScaleTransform;
                            if (stf != null) AnimateScale(stf, 1.07, 140);
                        }
                    }
                }
            };
            row.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                row.Background = Brushes.Transparent;
                Grid g = row.Child as Grid;
                if (g != null && g.Children.Count > 0)
                {
                    Grid tileHost = g.Children[0] as Grid;
                    if (tileHost != null)
                    {
                        ScaleTransform stf = tileHost.RenderTransform as ScaleTransform;
                        if (stf != null) AnimateScale(stf, 1.0, 140);
                    }
                }
            };
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { OpenAddDialog(); };
            return row;
        }

        private void RebuildVisuals()
        {
            bool expanded = _manager.IsRailExpanded;
            bool immersive = _manager.IsImmersiveFullscreen;
            _palette = UiPalette.ForDark(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
            DialogStyles.ApplySidebarToolTipStyle(this, _palette, _manager.IsSidebarOnRight);

            _sidebarCol.Width = new GridLength(immersive ? 0 : _manager.EffectiveSidebarWidthDip);
            ApplyDockSideLayout();
            _outerGlassBorder.Visibility = immersive ? Visibility.Collapsed : Visibility.Visible;
            _outerGlassBorder.Background = _manager.Config.EnableBackdropBlur
                ? _palette.OuterGlassTint
                : (_palette.IsDark ? UiPalette.Brush("#18191D") : UiPalette.Brush("#ECEFF4"));
            UpdateWindowChromeBorder();
            _capsuleBorder.Background = _palette.CapsuleBg;
            _capsuleBorder.BorderBrush = _palette.CapsuleRimBrush;
            _capsuleBorder.CornerRadius = new CornerRadius(expanded ? 22 : 34);
            _botDivider.Background = _palette.Divider;
            _contentGround.Background = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
            _vacantTitle.Foreground = _palette.Ink;
            _vacantSub.Foreground = _palette.Minor;
            if (_emptyLeftHolder != null) _emptyLeftHolder.ApplyPaletteAndText(_palette);
            if (_emptyRightHolder != null) _emptyRightHolder.ApplyPaletteAndText(_palette);
            if (_splitDivider != null)
                _splitDivider.Background = _palette.IsDark ? UiPalette.Brush("#181A20") : UiPalette.Brush("#E2E8F0");
            if (_splitDividerHairline != null)
                _splitDividerHairline.Background = _palette.IsDark ? UiPalette.Brush("#2A2F3D") : UiPalette.Brush("#CBD5E1");
            if (_splitSwapOverlay != null)
                _splitSwapOverlay.ApplyPaletteAndText(_palette);
            if (_floatingImeBar != null)
                _floatingImeBar.ApplyPalette(_palette, _manager.Config.FloatingImeAutoSend);

            int embeddedCount = 0;
            for (int i = 0; i < _manager.Apps.Count; i++)
            {
                if (_manager.Apps[i].IsEmbedded) embeddedCount++;
            }
            if (_vacantPanel != null)
            {
                _vacantPanel.Visibility = (_manager.IsSplitScreen || embeddedCount > 0)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
            if (embeddedCount == 0)
            {
                _vacantTitle.Text = "暂无已接入窗口";
                _vacantSub.Text = "点击左侧应用图标启动，或点「+」添加更多桌面软件。";
            }
            SyncSplitChromeOverlays();
            SyncCaptureStatsBarLayout();

            ApplyGlassBackdropNow();

            Title = _manager.ActiveTitleSummary;
            if (_trayIcon != null)
                _trayIcon.UpdateTip(_manager.BuildTrayFallbackTip(), _trayIcon.IsV4);

            _railTitleBlock.Foreground = _palette.Ink;
            if (_brandPanel != null)
                _brandPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;

            _foldBtn.Template = UiFactory.PillButtonTemplate(20, _palette.RailHover);
            _foldBtn.Width = 40;
            _foldBtn.HorizontalContentAlignment = HorizontalAlignment.Center;
            _foldBtn.Content = VectorIcons.FoldIcon(expanded, _manager.IsSidebarOnRight, _palette.RailIcon);
            if (_railTitleBlock != null) _railTitleBlock.Text = L.T("app.name");
            _foldBtn.ToolTip = expanded ? L.T("sidebar.collapse") : L.T("sidebar.expand");
            if (expanded)
            {
                _headerGrid.Height = 58;
                _brandPanel.Margin = new Thickness(46, 0, 52, 0);
                _foldBtn.HorizontalAlignment = HorizontalAlignment.Right;
                _foldBtn.VerticalAlignment = VerticalAlignment.Center;
                _foldBtn.Margin = new Thickness(0, 0, 10, 0);
                if (_minBtn != null)
                {
                    _minBtn.Template = UiFactory.PillButtonTemplate(16, _palette.RailHover);
                    _minBtn.Width = 32;
                    _minBtn.Height = 32;
                    _minBtn.HorizontalAlignment = HorizontalAlignment.Left;
                    _minBtn.VerticalAlignment = VerticalAlignment.Center;
                    _minBtn.Margin = new Thickness(10, 0, 0, 0);
                    _minBtn.ToolTip = L.T("sidebar.minimize");
                    _minBtn.Content = VectorIcons.MinimizeIcon(_palette.RailIcon, 15);
                }
            }
            else
            {
                _headerGrid.Height = 78;
                _foldBtn.HorizontalAlignment = HorizontalAlignment.Center;
                _foldBtn.VerticalAlignment = VerticalAlignment.Bottom;
                _foldBtn.Margin = new Thickness(0, 0, 0, 4);
                if (_minBtn != null)
                {
                    _minBtn.Template = UiFactory.PillButtonTemplate(15, _palette.RailHover);
                    _minBtn.Width = 40;
                    _minBtn.Height = 30;
                    _minBtn.HorizontalAlignment = HorizontalAlignment.Center;
                    _minBtn.VerticalAlignment = VerticalAlignment.Top;
                    _minBtn.Margin = new Thickness(0, 8, 0, 0);
                    _minBtn.ToolTip = L.T("sidebar.minimize");
                    _minBtn.Content = VectorIcons.MinimizeIcon(_palette.RailIcon, 15);
                }
            }

            string rowsSig = BuildRowsSignature(expanded);
            List<ManagedAppState> visibleApps = _manager.GetVisibleSidebarApps();
            if (_lastRowsSignature == rowsSig && _appRowRefs.Count == visibleApps.Count && _appIconsPanel.Children.Count == visibleApps.Count)
            {
                RefreshAppRowsInPlace(expanded);
            }
            else
            {
                RebuildAppRows(_appIconsPanel, expanded);
                _lastRowsSignature = rowsSig;
            }
            RebuildAddRowContent(_addRow, expanded);
            RebuildBottomButtons(expanded);

            if (_hoverRailWin != null && _hoverRailWin.IsVisible)
            {
                _hoverRailWin.Refresh(_manager, _palette);
            }
        }

        private void ResetAppDragState()
        {
            if (_dragSourceRow != null)
            {
                _dragSourceRow.Opacity = 1.0;
                _dragSourceRow = null;
            }
            if (_dragInsertLine != null)
            {
                _dragInsertLine.Visibility = Visibility.Collapsed;
            }
            _dragAppId = null;
            _dragStartIndex = -1;
            _dragTargetIndex = -1;
            _isDraggingApp = false;
        }

        private int ComputeDropIndex(StackPanel panel, Point posInPanel)
        {
            int count = panel.Children.Count;
            if (count <= 1) return 0;
            double y = posInPanel.Y;
            for (int i = 0; i < count; i++)
            {
                FrameworkElement child = panel.Children[i] as FrameworkElement;
                if (child == null) continue;
                Point topLeft = child.TranslatePoint(new Point(0, 0), panel);
                double midY = topLeft.Y + child.ActualHeight / 2.0;
                if (y < midY) return i;
            }
            return count;
        }

        private void UpdateDragInsertLine(StackPanel panel, int insertBeforeIndex, bool expanded)
        {
            if (_dragInsertLine == null || panel.Children.Count == 0) return;
            double y = 0;
            if (insertBeforeIndex <= 0)
            {
                FrameworkElement first = panel.Children[0] as FrameworkElement;
                y = first != null ? first.TranslatePoint(new Point(0, 0), panel).Y : 0;
            }
            else if (insertBeforeIndex >= panel.Children.Count)
            {
                FrameworkElement last = panel.Children[panel.Children.Count - 1] as FrameworkElement;
                if (last != null) y = last.TranslatePoint(new Point(0, 0), panel).Y + last.ActualHeight;
            }
            else
            {
                FrameworkElement cur = panel.Children[insertBeforeIndex] as FrameworkElement;
                if (cur != null) y = cur.TranslatePoint(new Point(0, 0), panel).Y;
            }

            double pad = expanded ? 12.0 : 12.0;
            double w = Math.Max(20.0, panel.ActualWidth - pad * 2.0);
            _dragInsertLine.Width = w;
            _dragInsertLine.Background = _palette.Indicator;
            Canvas.SetLeft(_dragInsertLine, pad);
            Canvas.SetTop(_dragInsertLine, Math.Max(0, y - 1.5));
            _dragInsertLine.Visibility = Visibility.Visible;
        }

        private string FormatAppTooltip(ManagedAppState st, int index)
        {
            string hotkeyHint = index < 9 ? string.Format(" (Alt+{0})", index + 1) : string.Empty;
            string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(st.WorkStatus) : string.Empty;
            string tipState;
            if (st.IsRestarting)
                tipState = L.T("status.restarting");
            else if (st.Config.IsWebView)
                tipState = st.IsEmbedded ? L.T("status.embedded") : L.T("status.unconnected");
            else if (st.IsEmbedded)
                tipState = L.T("status.embedded");
            else if (st.Config.IsDetached)
                tipState = L.T("status.detached");
            else if (st.IsLaunching)
                tipState = "启动中…";
            else
                tipState = L.T("status.unconnected");

            WindowRole role = _manager.ResolveEffectiveRole(st.Config, st.Hwnd);
            string displayName = (role == WindowRole.Chat && !string.IsNullOrEmpty(st.Config.BoundTitle))
                ? st.Config.BoundTitle
                : st.Config.Name;

            string result = displayName + hotkeyHint + " · " + tipState;
            if (!string.IsNullOrEmpty(workLbl))
                result += " · " + workLbl;
            if (st.IsRunning && _manager.BrowserMonitor != null && _manager.BrowserMonitor.GetMetrics(st.Config.Id).IsPlayingAudio)
                result += " · " + L.T("status.playing_audio");
            if (_manager.IsAppAutoDoNotDisturb(st.Config))
                result += " · " + L.T("toast.collector_dnd_tag");
            return result;
        }

        private string FormatExpandedSubtitle(ManagedAppState st)
        {
            if (st.IsRestarting)
                return "正在重启…";

            string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(st.WorkStatus) : string.Empty;
            if (_manager.IsAppAutoDoNotDisturb(st.Config))
            {
                string dndTag = L.T("toast.collector_dnd_tag");
                return !string.IsNullOrEmpty(workLbl) ? (workLbl + " · " + dndTag) : dndTag;
            }
            if (st.Config.IsWebView)
            {
                if (!st.IsEmbedded)
                    return "未启动 · 点击加载";
                if (!string.IsNullOrEmpty(workLbl))
                    return workLbl + " · 内置网页";
                return st.Config.ShouldApplyGeminiWidescreen()
                    ? (_manager.Config.GeminiWidescreenEnabled ? "内置网页 · 宽屏已开启" : "内置网页 · 默认宽度")
                    : "内置网页容器";
            }

            if (st.IsEmbedded)
            {
                bool playingAudio = _manager.BrowserMonitor != null && _manager.BrowserMonitor.GetMetrics(st.Config.Id).IsPlayingAudio;
                if (!string.IsNullOrEmpty(workLbl))
                    return "已接入 · " + workLbl + (playingAudio ? (" · " + L.T("status.playing_audio")) : string.Empty);
                return playingAudio ? ("已接入 · " + L.T("status.playing_audio")) : "已接入 · 运行中";
            }
            if (st.IsLaunching)
                return "正在启动…";
            return "未启动 · 点击拉起";
        }

        private Button CreateCornerSplitButton(bool isLeft, string appId)
        {
            Brush normalBg = _palette.IsDark ? UiPalette.BrushA("#1E222D", 0.92) : UiPalette.BrushA("#FFFFFF", 0.96);
            Brush hoverBg = _palette.IsDark ? UiPalette.BrushA("#2E436E", 0.96) : UiPalette.Brush("#EBF2FF");
            Brush normalBorder = _palette.IsDark ? UiPalette.BrushA("#FFFFFF", 0.18) : UiPalette.Brush("#CBD5E1");
            Brush hoverBorder = _palette.IsDark ? UiPalette.Brush("#5B8AF7") : UiPalette.Brush("#3B82F6");

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.BackgroundProperty, normalBg);
            border.SetValue(Border.BorderBrushProperty, normalBorder);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            tpl.VisualTree = border;

            Trigger hoverTrig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrig.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            hoverTrig.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "bd"));
            tpl.Triggers.Add(hoverTrig);

            Button btn = new Button();
            btn.Width = 20;
            btn.Height = 20;
            btn.Padding = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Template = tpl;
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.ToolTip = L.T(isLeft ? "sidebar.split_left" : "sidebar.split_right");
            btn.Content = isLeft ? VectorIcons.SplitLeftIcon(_palette.Ink, 12) : VectorIcons.SplitRightIcon(_palette.Ink, 12);
            btn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                CancelAllSplitHover(true);
                _manager.AssignToSplitSide(appId, isLeft);
            };
            return btn;
        }

        private void ShowSplitOverlayForApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            if (_manager.IsSplitDisabledForApp(appId)) return;
            if (!string.IsNullOrEmpty(_splitHoverVisibleAppId) && _splitHoverVisibleAppId != appId)
            {
                HideSplitOverlayForApp(_splitHoverVisibleAppId, false);
            }

            AppRowVisualRefs refs;
            if (!_appRowRefs.TryGetValue(appId, out refs) || refs == null || refs.SplitOverlay == null)
                return;

            _splitHoverAnimToken++;
            _splitHoverVisibleAppId = appId;
            refs.SplitOverlay.Visibility = Visibility.Visible;
            refs.SplitOverlay.IsHitTestVisible = true;
            DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140));
            fadeIn.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            refs.SplitOverlay.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            if (refs.Badge != null) refs.Badge.SetBottomBadgesSuppressed(true, true);
        }

        private void HideSplitOverlayForApp(string appId, bool animate)
        {
            if (string.IsNullOrEmpty(appId)) return;
            if (_splitHoverVisibleAppId == appId) _splitHoverVisibleAppId = null;

            AppRowVisualRefs refs;
            if (!_appRowRefs.TryGetValue(appId, out refs) || refs == null || refs.SplitOverlay == null)
                return;

            Grid overlay = refs.SplitOverlay;
            overlay.IsHitTestVisible = false;
            if (refs.Badge != null) refs.Badge.SetBottomBadgesSuppressed(false, animate);

            int token = ++_splitHoverAnimToken;
            if (animate && overlay.Visibility == Visibility.Visible)
            {
                DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(120));
                fadeOut.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                fadeOut.Completed += delegate(object s, EventArgs e)
                {
                    if (_splitHoverAnimToken == token || _splitHoverVisibleAppId != appId)
                    {
                        overlay.Visibility = Visibility.Collapsed;
                    }
                };
                overlay.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            }
            else
            {
                overlay.BeginAnimation(UIElement.OpacityProperty, null);
                overlay.Opacity = 0.0;
                overlay.Visibility = Visibility.Collapsed;
            }
        }

        private void CancelAllSplitHover(bool immediate)
        {
            if (_splitHoverShowTimer != null) _splitHoverShowTimer.Stop();
            if (_splitHoverHideTimer != null) _splitHoverHideTimer.Stop();
            _splitHoverCandidateAppId = null;
            if (!string.IsNullOrEmpty(_splitHoverVisibleAppId))
            {
                HideSplitOverlayForApp(_splitHoverVisibleAppId, !immediate);
            }
        }

        private void RebuildAppRows(StackPanel panel, bool expanded)
        {
            CancelAllSplitHover(true);
            ResetAppDragState();
            panel.Children.Clear();
            _appRowRefs.Clear();
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                bool isActive = (st.Config.Id == _manager.ActiveAppId);

                Border row = new Border();
                row.Height = expanded ? 66 : 58;
                row.Margin = expanded ? new Thickness(6, 2, 6, 2) : new Thickness(0, 2, 0, 2);
                row.CornerRadius = new CornerRadius(expanded ? 12 : 0);
                row.Cursor = Cursors.Hand;
                row.ClipToBounds = false;
                row.Background = (expanded && isActive) ? _palette.RailHover : Brushes.Transparent;
                row.ToolTip = FormatAppTooltip(st, i);

                Grid g = new Grid();
                g.ClipToBounds = false;
                if (expanded)
                {
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }

                AppAvatarBadge badge = new AppAvatarBadge(46, CIRCLE_SIZE, 24, 10.5, 1.8, _palette.SidebarBadgeStroke);
                badge.UseExternalSelectionRing = false;
                badge.HorizontalAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                if (expanded) badge.Margin = new Thickness(6, 0, 0, 0);
                badge.VerticalAlignment = VerticalAlignment.Center;
                badge.SetContent(st.IconSource, st.Config.IsWebView, st.Config.ShouldApplyGeminiWidescreen(), st.Config.Name, _palette);
                badge.UpdateState(st.IsRunning, st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle, isActive, _palette, _palette.SidebarBadgeStroke, false);
                if (_manager.BrowserMonitor != null)
                {
                    BrowserAppMetrics bm = _manager.BrowserMonitor.GetMetrics(st.Config.Id);
                    badge.UpdateBrowserBadges(
                        bm.DownloadState,
                        bm.DownloadProgress,
                        _manager.IsAppAutoDoNotDisturb(st.Config) ? 0 : bm.UnreadCount,
                        _manager.Config.DoNotDisturb,
                        _palette.SidebarBadgeStroke,
                        st.IsRunning && bm.IsPlayingAudio);
                }

                ScaleTransform stf = new ScaleTransform(1.0, 1.0);
                badge.RenderTransform = stf;
                badge.RenderTransformOrigin = new Point(0.5, 0.5);

                Grid iconSlot = new Grid();
                iconSlot.Width = 56;
                iconSlot.Height = 50;
                iconSlot.HorizontalAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                iconSlot.VerticalAlignment = VerticalAlignment.Center;
                if (expanded) iconSlot.Margin = new Thickness(2, 0, 0, 0);
                iconSlot.ClipToBounds = false;

                badge.HorizontalAlignment = HorizontalAlignment.Center;
                badge.VerticalAlignment = VerticalAlignment.Center;
                badge.Margin = new Thickness(0);
                Panel.SetZIndex(badge, 1);
                iconSlot.Children.Add(badge);

                // Symmetric corner quick-split buttons aligned to bottom-left / bottom-right of icon disc
                string capSplitId = st.Config.Id;
                Grid splitOverlay = new Grid();
                splitOverlay.Width = 56;
                splitOverlay.Height = 48;
                splitOverlay.HorizontalAlignment = HorizontalAlignment.Center;
                splitOverlay.VerticalAlignment = VerticalAlignment.Center;
                splitOverlay.ClipToBounds = false;
                splitOverlay.Opacity = 0.0;
                splitOverlay.Visibility = Visibility.Collapsed;
                splitOverlay.IsHitTestVisible = false;
                Panel.SetZIndex(splitOverlay, 30);

                Button btnSplitL = CreateCornerSplitButton(true, capSplitId);
                btnSplitL.HorizontalAlignment = HorizontalAlignment.Left;
                btnSplitL.VerticalAlignment = VerticalAlignment.Bottom;
                btnSplitL.Margin = new Thickness(0, 0, 0, -1);
                splitOverlay.Children.Add(btnSplitL);

                Button btnSplitR = CreateCornerSplitButton(false, capSplitId);
                btnSplitR.HorizontalAlignment = HorizontalAlignment.Right;
                btnSplitR.VerticalAlignment = VerticalAlignment.Bottom;
                btnSplitR.Margin = new Thickness(0, 0, 0, -1);
                splitOverlay.Children.Add(btnSplitR);

                iconSlot.Children.Add(splitOverlay);
                Grid.SetColumn(iconSlot, 0);
                g.Children.Add(iconSlot);

                TextBlock nameTb = null;
                TextBlock statusTb = null;
                if (expanded)
                {
                    StackPanel textSp = new StackPanel();
                    textSp.VerticalAlignment = VerticalAlignment.Center;
                    textSp.HorizontalAlignment = HorizontalAlignment.Left;
                    textSp.Margin = new Thickness(6, 0, 12, 0);

                    nameTb = new TextBlock();
                    nameTb.Text = st.Config.Name;
                    nameTb.FontSize = 16;
                    nameTb.LineHeight = 22;
                    nameTb.FontWeight = isActive ? FontWeights.Medium : FontWeights.Medium;
                    nameTb.Foreground = _palette.Ink;
                    nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    textSp.Children.Add(nameTb);

                    statusTb = new TextBlock();
                    statusTb.Text = FormatExpandedSubtitle(st);
                    statusTb.FontSize = 13.5;
                    statusTb.LineHeight = 19;
                    statusTb.Foreground = _palette.Minor;
                    statusTb.Margin = new Thickness(0, 2, 0, 0);
                    statusTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    textSp.Children.Add(statusTb);

                    Grid.SetColumn(textSp, 1);
                    g.Children.Add(textSp);
                }

                AppRowVisualRefs visualRef = new AppRowVisualRefs();
                visualRef.AppId = st.Config.Id;
                visualRef.Row = row;
                visualRef.Badge = badge;
                visualRef.SplitOverlay = splitOverlay;
                visualRef.NameTb = nameTb;
                visualRef.StatusTb = statusTb;
                visualRef.Index = i;
                _appRowRefs[st.Config.Id] = visualRef;

                row.Child = g;

                ManagedAppState captured = st;
                int capturedIdx = i;
                bool capActive = isActive;
                row.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    if (_isDraggingApp || !string.IsNullOrEmpty(_dragHoverTargetAppId)) return;
                    if (expanded && !capActive) row.Background = _palette.RailHover;
                    AnimateScale(stf, 1.07, 140);

                    if (_splitHoverVisibleAppId == captured.Config.Id)
                    {
                        _splitHoverHideTimer.Stop();
                    }
                    else if (!_manager.IsSplitDisabledForApp(captured.Config.Id))
                    {
                        _splitHoverHideTimer.Stop();
                        _splitHoverCandidateAppId = captured.Config.Id;
                        _splitHoverShowTimer.Stop();
                        _splitHoverShowTimer.Start();
                    }
                };
                row.MouseLeave += delegate(object s, MouseEventArgs e)
                {
                    if (_splitHoverCandidateAppId == captured.Config.Id)
                    {
                        _splitHoverShowTimer.Stop();
                        _splitHoverCandidateAppId = null;
                    }
                    if (_splitHoverVisibleAppId == captured.Config.Id)
                    {
                        _splitHoverHideTimer.Stop();
                        _splitHoverHideTimer.Start();
                    }
                    if (_isDraggingApp) return;
                    if (expanded && !capActive) row.Background = Brushes.Transparent;
                    AnimateScale(stf, 1.0, 140);
                };
                row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    CancelAllSplitHover(true);
                    AnimateScale(stf, 0.96, 80);
                    _dragAppId = captured.Config.Id;
                    _dragStartIndex = capturedIdx;
                    _dragTargetIndex = capturedIdx;
                    _dragStartPoint = e.GetPosition(panel);
                    _isDraggingApp = false;
                    _dragSourceRow = row;
                    row.CaptureMouse();
                    e.Handled = true;
                };
                row.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (_dragAppId != captured.Config.Id || e.LeftButton != MouseButtonState.Pressed) return;
                    Point curPt = e.GetPosition(panel);
                    Point hostPt = e.GetPosition(_hostGrid);
                    if (!_isDraggingApp)
                    {
                        if (Math.Abs(curPt.Y - _dragStartPoint.Y) >= 6.0 || Math.Abs(curPt.X - _dragStartPoint.X) >= 6.0)
                        {
                            _isDraggingApp = true;
                            CancelAllSplitHover(true);
                            row.Opacity = 0.45;
                            AnimateScale(stf, 1.0, 80);
                        }
                    }
                    if (_isDraggingApp)
                    {
                        double sbW = _manager.EffectiveSidebarWidthDip;
                        bool outsideSidebar = _manager.IsSidebarOnRight
                            ? (hostPt.X < _hostGrid.ActualWidth - sbW - 12.0)
                            : (hostPt.X > sbW + 12.0);
                        if (outsideSidebar && _hostGrid.ActualWidth > sbW + 80.0 && !_manager.IsSplitDisabledForApp(_dragAppId))
                        {
                            _dragIsSnapOut = true;
                            _dragInsertLine.Visibility = Visibility.Collapsed;
                            double contentStart = _manager.IsSidebarOnRight ? 0.0 : sbW;
                            double contentW = Math.Max(1.0, _hostGrid.ActualWidth - sbW);
                            _dragSnapLeft = (hostPt.X - contentStart) < (contentW / 2.0);
                            ShowSnapPreview(contentStart, contentW, _dragSnapLeft);
                        }
                        else
                        {
                            _dragIsSnapOut = false;
                            HideSnapPreview();
                            int dropBefore = ComputeDropIndex(panel, curPt);
                            UpdateDragInsertLine(panel, dropBefore, expanded);
                            int targetIdx = dropBefore > _dragStartIndex ? dropBefore - 1 : dropBefore;
                            if (targetIdx < 0) targetIdx = 0;
                            if (targetIdx >= panel.Children.Count) targetIdx = panel.Children.Count - 1;
                            _dragTargetIndex = targetIdx;
                        }
                    }
                };
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    bool wasOurDrag = (_dragAppId == captured.Config.Id);
                    bool didDragMove = _isDraggingApp;
                    bool wasSnapOut = _dragIsSnapOut;
                    bool snapLeft = _dragSnapLeft;
                    int fromIdx = _dragStartIndex;
                    int toIdx = _dragTargetIndex;
                    string dragId = _dragAppId;
                    _dragIsSnapOut = false;
                    HideSnapPreview();
                    if (row.IsMouseCaptured) row.ReleaseMouseCapture();
                    ResetAppDragState();

                    if (!wasOurDrag) return;
                    e.Handled = true;

                    if (didDragMove)
                    {
                        if (wasSnapOut && !string.IsNullOrEmpty(dragId))
                        {
                            _manager.AssignToSplitSide(dragId, snapLeft);
                        }
                        else if (toIdx != fromIdx && !string.IsNullOrEmpty(dragId))
                        {
                            _manager.MoveApp(dragId, toIdx);
                        }
                    }
                    else
                    {
                        AnimateScale(stf, 1.07, 100);
                        SwitchWithSlide(captured.Config.Id, false);
                    }
                };
                row.AllowDrop = true;
                row.DragEnter += delegate(object s, DragEventArgs e)
                {
                    CancelAllSplitHover(true);
                    if (_isDraggingApp) return;
                    _dragHoverTargetAppId = captured.Config.Id;
                    _dragHoverSwitchTimer.Stop();
                    _dragHoverSwitchTimer.Start();
                };
                row.DragLeave += delegate(object s, DragEventArgs e)
                {
                    if (_dragHoverTargetAppId == captured.Config.Id)
                    {
                        _dragHoverSwitchTimer.Stop();
                        _dragHoverTargetAppId = null;
                    }
                };
                row.Drop += delegate(object s, DragEventArgs e)
                {
                    _dragHoverSwitchTimer.Stop();
                    _dragHoverTargetAppId = null;
                };
                row.LostMouseCapture += delegate(object s, MouseEventArgs e)
                {
                    if (_dragAppId == captured.Config.Id)
                    {
                        ResetAppDragState();
                    }
                };
                row.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    CancelAllSplitHover(true);
                    ShowFloatingAppMenu(captured, PointToScreen(e.GetPosition(this)));
                    e.Handled = true;
                };

                panel.Children.Add(row);
            }
            UpdateActiveSlidePill(expanded, true);
        }

        private string BuildRowsSignature(bool expanded)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(expanded ? "E|" : "C|");
            sb.Append(_palette.IsDark ? "D|" : "L|");
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null) continue;
                sb.Append(st.Config.Id);
                sb.Append('|');
                sb.Append(st.Config.Name);
                sb.Append('|');
                sb.Append(st.IconSource != null ? "1" : "0");
                sb.Append(';');
            }
            return sb.ToString();
        }

        private void RefreshAppRowsInPlace(bool expanded)
        {
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null) continue;
                AppRowVisualRefs refs;
                if (_appRowRefs.TryGetValue(st.Config.Id, out refs) && refs != null)
                {
                    bool isActive = (st.Config.Id == _manager.ActiveAppId);
                    refs.Row.Background = (expanded && isActive) ? _palette.RailHover : Brushes.Transparent;
                    refs.Row.ToolTip = FormatAppTooltip(st, i);
                    refs.Badge.UseExternalSelectionRing = false;
                    refs.Badge.UpdateState(
                        st.IsRunning,
                        st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle,
                        isActive,
                        _palette,
                        _palette.SidebarBadgeStroke,
                        true);
                    if (_manager.BrowserMonitor != null)
                    {
                        BrowserAppMetrics bm = _manager.BrowserMonitor.GetMetrics(st.Config.Id);
                        refs.Badge.UpdateBrowserBadges(
                            bm.DownloadState,
                            bm.DownloadProgress,
                            _manager.IsAppAutoDoNotDisturb(st.Config) ? 0 : bm.UnreadCount,
                            _manager.Config.DoNotDisturb,
                            _palette.SidebarBadgeStroke,
                            st.IsRunning && bm.IsPlayingAudio);
                    }
                    if (refs.NameTb != null)
                        refs.NameTb.FontWeight = isActive ? FontWeights.Medium : FontWeights.Medium;
                    if (refs.StatusTb != null)
                        refs.StatusTb.Text = FormatExpandedSubtitle(st);
                }
            }
            UpdateDrawerButtonVisual(expanded);
            UpdateActiveSlidePill(expanded, true);
        }

        private void UpdateActiveSlidePill(bool expanded, bool animate)
        {
            if (_activeSlidePill == null) return;
            int activeIdx = -1;
            ManagedAppState activeState = null;
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();
            for (int i = 0; i < apps.Count; i++)
            {
                if (apps[i] != null && apps[i].Config != null && apps[i].Config.Id == _manager.ActiveAppId)
                {
                    activeIdx = i;
                    activeState = apps[i];
                    break;
                }
            }
            if (activeIdx < 0)
            {
                _activeSlidePill.Visibility = Visibility.Collapsed;
                if (_activeSlideRing != null) _activeSlideRing.Visibility = Visibility.Collapsed;
                return;
            }

            bool lowOverhead = TransitionPerfGuard.ShouldUseLowOverhead(_manager.IsLowOverheadMode);
            double animMs = lowOverhead ? 110.0 : 190.0;
            QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };

            double rowStride = expanded ? 70.0 : 62.0;
            double rowH = expanded ? 66.0 : 58.0;
            double targetY = activeIdx * rowStride + 2.0 + (rowH - _activeSlidePill.Height) / 2.0;
            _activeSlidePill.Background = _palette.Indicator;
            _activeSlidePill.Visibility = Visibility.Visible;

            double curPillY = Canvas.GetTop(_activeSlidePill);
            double startPillY = !double.IsNaN(curPillY) && _lastActivePillY >= 0.0 ? curPillY : _lastActivePillY;
            if (animate && startPillY >= 0.0 && Math.Abs(startPillY - targetY) > 0.5)
            {
                DoubleAnimation anim = new DoubleAnimation(startPillY, targetY, TimeSpan.FromMilliseconds(animMs));
                anim.EasingFunction = ease;
                _activeSlidePill.BeginAnimation(Canvas.TopProperty, anim);
            }
            else
            {
                _activeSlidePill.BeginAnimation(Canvas.TopProperty, null);
                Canvas.SetTop(_activeSlidePill, targetY);
            }
            _lastActivePillY = targetY;

            if (_activeSlideRing != null)
            {
                _activeSlideRing.BeginAnimation(Canvas.TopProperty, null);
                _activeSlideRing.Visibility = Visibility.Collapsed;
            }
        }

        private void RebuildAddRowContent(Border row, bool expanded)
        {
            row.Height = expanded ? 56 : 52;
            row.Margin = expanded ? new Thickness(6, 4, 6, 2) : new Thickness(0, 4, 0, 2);
            row.CornerRadius = new CornerRadius(expanded ? 12 : 0);
            row.Background = Brushes.Transparent;

            Grid g = new Grid();
            if (expanded)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            Grid tileHost = new Grid();
            tileHost.Width = 56;
            tileHost.Height = 46;
            tileHost.HorizontalAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            if (expanded) tileHost.Margin = new Thickness(2, 0, 0, 0);
            tileHost.VerticalAlignment = VerticalAlignment.Center;
            tileHost.RenderTransform = new ScaleTransform(1.0, 1.0);
            tileHost.RenderTransformOrigin = new Point(0.5, 0.5);

            Border discBg = new Border();
            discBg.Width = CIRCLE_SIZE;
            discBg.Height = CIRCLE_SIZE;
            discBg.CornerRadius = new CornerRadius(CIRCLE_SIZE / 2.0);
            discBg.Background = _palette.PlusDiscBg;
            tileHost.Children.Add(discBg);

            Ellipse dashed = new Ellipse();
            dashed.Width = CIRCLE_SIZE;
            dashed.Height = CIRCLE_SIZE;
            dashed.Stroke = _palette.RailIcon;
            dashed.Opacity = 0.62;
            dashed.StrokeThickness = 1.45;
            dashed.StrokeDashArray = new DoubleCollection(new double[] { 3.5, 3.0 });
            tileHost.Children.Add(dashed);

            ContentControl pc = new ContentControl();
            pc.Content = VectorIcons.PlusIcon(_palette.RailIcon, 6.5);
            pc.HorizontalAlignment = HorizontalAlignment.Center;
            pc.VerticalAlignment = VerticalAlignment.Center;
            tileHost.Children.Add(pc);

            Grid.SetColumn(tileHost, 0);
            g.Children.Add(tileHost);

            if (expanded)
            {
                TextBlock lbl = new TextBlock();
                lbl.Text = "添加应用";
                lbl.FontSize = 15.5;
                lbl.FontWeight = FontWeights.Medium;
                lbl.Foreground = _palette.RailIcon;
                lbl.HorizontalAlignment = HorizontalAlignment.Left;
                lbl.VerticalAlignment = VerticalAlignment.Center;
                lbl.Margin = new Thickness(6, 0, 12, 0);
                Grid.SetColumn(lbl, 1);
                g.Children.Add(lbl);
            }

            row.Child = g;
        }

        private void RebuildBottomButtons(bool expanded)
        {
            bool splitOn = _manager.IsSplitScreen;
            bool isVert = (_manager.CurrentSplitOrientation == SplitOrientation.Vertical);
            _splitAnimIcon = new AnimatedSplitIcon(_palette, splitOn, isVert);
            ConfigureBottomButton(_splitBtn, _splitAnimIcon, "并排显示", splitOn ? _palette.Indicator : _palette.Ink, expanded, splitOn);

            bool dndOn = _manager.Config.DoNotDisturb;
            if (_dndBtn != null)
            {
                Brush dndFg = dndOn ? _palette.Indicator : _palette.RailIcon;
                string dndTip = dndOn ? L.T("sidebar.dnd_on_tip") : L.T("sidebar.dnd_off_tip");
                string dndLabel = dndOn ? L.T("sidebar.dnd_on_short") : L.T("sidebar.dnd_off_short");
                _dndBtn.ToolTip = dndTip;
                ConfigureBottomButton(
                    _dndBtn,
                    VectorIcons.BellIcon(dndOn, dndFg, 19),
                    dndLabel,
                    dndOn ? _palette.Indicator : _palette.Ink,
                    expanded,
                    dndOn);
            }

            _fullAnimIcon = new AnimatedFullscreenIcon(_manager.IsImmersiveFullscreen, _palette);
            ConfigureBottomButton(
                _maxBtn,
                _fullAnimIcon,
                _manager.IsImmersiveFullscreen ? "还原窗口" : "全屏显示",
                _manager.IsImmersiveFullscreen ? _palette.Indicator : _palette.Ink,
                expanded,
                false);

            _gearAnimIcon = new AnimatedGearIcon(_palette.RailIcon);
            ConfigureBottomButton(_settingsBtn, _gearAnimIcon, "设置", _palette.Ink, expanded, false);

            UpdateDrawerButtonVisual(expanded);
        }

        private void UpdateDrawerButtonVisual(bool expanded)
        {
            if (_drawerBtn == null) return;
            List<ManagedAppState> hidden = _manager.GetHiddenSidebarApps();
            int hiddenCount = hidden.Count;
            int unreadTotal = _manager.ChatCollector != null ? _manager.ChatCollector.GetTotalHiddenUnreadCount(hidden) : 0;
            bool viewingHidden = false;
            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null && hidden[i].Config != null && hidden[i].Config.Id == _manager.ActiveAppId)
                {
                    viewingHidden = true;
                    break;
                }
            }

            bool highlight = hiddenCount > 0 || viewingHidden;
            Brush iconFg = highlight ? _palette.Indicator : _palette.RailIcon;
            Grid glyphHost = new Grid { Width = 24, Height = 24, ClipToBounds = false };
            UIElement ico = VectorIcons.DrawerIcon(iconFg, 18);
            if (ico is FrameworkElement)
            {
                FrameworkElement fe = (FrameworkElement)ico;
                fe.HorizontalAlignment = HorizontalAlignment.Center;
                fe.VerticalAlignment = VerticalAlignment.Center;
            }
            glyphHost.Children.Add(ico);

            if (unreadTotal > 0 || hiddenCount > 0)
            {
                Border badge = new Border();
                badge.CornerRadius = new CornerRadius(7.5);
                badge.Background = unreadTotal > 0
                    ? new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44))
                    : _palette.Indicator;
                badge.BorderBrush = _palette.SidebarBadgeStroke;
                badge.BorderThickness = new Thickness(1.2);
                badge.MinWidth = 15;
                badge.Height = 15;
                badge.Padding = new Thickness(3.5, 0, 3.5, 0);
                badge.HorizontalAlignment = HorizontalAlignment.Right;
                badge.VerticalAlignment = VerticalAlignment.Top;
                badge.Margin = new Thickness(0, -3, -4, 0);
                Panel.SetZIndex(badge, 10);
                TextBlock bt = new TextBlock();
                bt.Text = unreadTotal > 0 ? (unreadTotal > 99 ? "99+" : unreadTotal.ToString()) : hiddenCount.ToString();
                bt.FontFamily = UiFonts.Primary;
                bt.FontSize = 9.4;
                bt.FontWeight = FontWeights.Medium;
                bt.Foreground = Brushes.White;
                bt.HorizontalAlignment = HorizontalAlignment.Center;
                bt.VerticalAlignment = VerticalAlignment.Center;
                badge.Child = bt;
                glyphHost.Children.Add(badge);
            }

            string lbl = hiddenCount > 0 ? string.Format("{0} ({1})", L.T("drawer.tooltip"), hiddenCount) : L.T("drawer.tooltip");
            _drawerBtn.ToolTip = lbl;
            ConfigureBottomButton(_drawerBtn, glyphHost, lbl, highlight ? _palette.Indicator : _palette.Ink, expanded, viewingHidden);
        }

        private void ToggleDrawerPopup()
        {
            if (_drawerPopup != null)
            {
                _drawerPopup.SafeClose();
                _drawerPopup = null;
                return;
            }
            if (_drawerBtn == null || !_drawerBtn.IsVisible) return;

            List<ManagedAppState> hidden = _manager.GetHiddenSidebarApps();
            _drawerPopup = new HiddenDrawerPopup(
                hidden,
                _manager.ActiveAppId,
                _manager.ChatCollector,
                _palette,
                delegate(string appId)
                {
                    _manager.RestoreHostToFront();
                    SwitchWithSlide(appId, false);
                },
                delegate(string appId)
                {
                    _manager.SetHiddenFromSidebar(appId, false);
                });
            _drawerPopup.Closed += delegate(object s, EventArgs e) { _drawerPopup = null; };

            try
            {
                Point ptPx = _drawerBtn.PointToScreen(new Point(0, 0));
                double scale = 1.0;
                PresentationSource src = PresentationSource.FromVisual(_drawerBtn);
                if (src != null && src.CompositionTarget != null)
                    scale = src.CompositionTarget.TransformToDevice.M11;
                Rect anchorDip = new Rect(ptPx.X / scale, ptPx.Y / scale, _drawerBtn.ActualWidth, _drawerBtn.ActualHeight);
                _drawerPopup.PositionNearAnchor(anchorDip, _manager.IsSidebarOnRight);
                _drawerPopup.Show();
            }
            catch
            {
                if (_drawerPopup != null) { _drawerPopup.SafeClose(); _drawerPopup = null; }
            }
        }

        private void ConfigureBottomButton(Button btn, UIElement glyph, string label, Brush textFg, bool expanded, bool activeRing)
        {
            btn.Template = UiFactory.PillButtonTemplate(expanded ? 14 : 20, _palette.RailHover);
            btn.BorderBrush = activeRing ? _palette.Indicator : Brushes.Transparent;
            btn.BorderThickness = new Thickness(activeRing ? 1.5 : 0);
            btn.Background = activeRing ? _palette.RailHover : Brushes.Transparent;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.ClipToBounds = false;

            if (expanded)
            {
                btn.Width = double.NaN;
                btn.Margin = new Thickness(6, 2, 6, 2);
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;

                Grid row = new Grid();
                row.Margin = new Thickness(14, 0, 12, 0);
                row.ClipToBounds = false;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                ContentControl ic = new ContentControl();
                ic.Content = glyph;
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                ic.VerticalAlignment = VerticalAlignment.Center;
                ic.ClipToBounds = false;
                Grid.SetColumn(ic, 0);
                row.Children.Add(ic);

                TextBlock tb = new TextBlock();
                tb.Text = label;
                tb.FontSize = 15.2;
                tb.FontWeight = FontWeights.Medium;
                tb.Foreground = textFg;
                tb.VerticalAlignment = VerticalAlignment.Center;
                tb.TextTrimming = TextTrimming.CharacterEllipsis;
                Grid.SetColumn(tb, 2);
                row.Children.Add(tb);

                btn.Content = row;
            }
            else
            {
                btn.Width = 42;
                btn.Height = 42;
                btn.Margin = new Thickness(0, 2, 0, 2);
                btn.HorizontalAlignment = HorizontalAlignment.Center;
                btn.HorizontalContentAlignment = HorizontalAlignment.Center;
                btn.Content = glyph;
            }
        }

        private void AnimateScale(ScaleTransform stf, double target, int ms)
        {
            DoubleAnimation anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(ms));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            stf.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            stf.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private void ShowSplitPopover(FrameworkElement anchorBtn)
        {
            if (_splitPopover != null || anchorBtn == null || !anchorBtn.IsVisible) return;

            bool isSplit = _manager.IsSplitScreen;
            bool isVert = (_manager.CurrentSplitOrientation == SplitOrientation.Vertical);
            _splitPopover = new SplitModePopover(_palette, isSplit, isVert, delegate(bool selectVertical)
            {
                _hoverSplitPopover = false;
                _hoverSplitBtn = false;
                CloseSplitPopover();
                HideHoverRail();
                _manager.EnterSplitScreen(selectVertical ? SplitOrientation.Vertical : SplitOrientation.Horizontal);
            });
            _splitPopover.HoverChanged += delegate(bool inside)
            {
                _hoverSplitPopover = inside;
                if (inside) _splitPopoverHideTimer.Stop();
                else { _splitPopoverHideTimer.Stop(); _splitPopoverHideTimer.Start(); }
            };

            try
            {
                Point ptPx = anchorBtn.PointToScreen(new Point(0, 0));
                double scale = 1.0;
                PresentationSource src = PresentationSource.FromVisual(anchorBtn);
                if (src != null && src.CompositionTarget != null)
                    scale = src.CompositionTarget.TransformToDevice.M11;

                Rect anchorDip = new Rect(ptPx.X / scale, ptPx.Y / scale, anchorBtn.ActualWidth, anchorBtn.ActualHeight);
                _splitPopover.PositionAboveAnchor(anchorDip);
                _splitPopover.Show();
            }
            catch
            {
                CloseSplitPopover();
            }
        }

        private void CloseSplitPopover()
        {
            if (_splitPopover != null)
            {
                SplitModePopover p = _splitPopover;
                _splitPopover = null;
                p.SafeClose();
            }
        }

        private void OnImmersiveChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_manager.IsImmersiveFullscreen)
                {
                    ShowEdgeTrigger();
                }
                else
                {
                    HideHoverRail();
                    HideEdgeTrigger();
                }
                RebuildVisuals();
                ScheduleGlassRefresh();
            }));
        }

        private Rect GetCurrentMonitorWorkAreaDip()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                RectPx waPx = NativeMethods.GetMonitorWorkArea(hwnd);
                double dpi = NativeMethods.GetDpiScaleForWindow(hwnd);
                if (dpi <= 0.01) dpi = 1.0;
                return new Rect(waPx.Left / dpi, waPx.Top / dpi, waPx.Width / dpi, waPx.Height / dpi);
            }
            return SystemParameters.WorkArea;
        }

        private void ShowEdgeTrigger()
        {
            if (_edgeTriggerWin == null)
            {
                _edgeTriggerWin = new FullscreenEdgeTriggerWindow(this);
                _edgeTriggerWin.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    _hoverEdgeOrRail = true;
                    _hoverRailHideTimer.Stop();
                    ShowHoverRail();
                };
            }
            Rect wa = GetCurrentMonitorWorkAreaDip();
            _edgeTriggerWin.Left = _manager.IsSidebarOnRight ? (wa.Right - _edgeTriggerWin.Width) : wa.Left;
            _edgeTriggerWin.Top = wa.Top;
            _edgeTriggerWin.Height = wa.Height;
            _edgeTriggerWin.Show();
        }

        private void HideEdgeTrigger()
        {
            if (_edgeTriggerWin != null) _edgeTriggerWin.Hide();
        }

        private void ShowHoverRail()
        {
            if (_hoverRailWin == null)
            {
                _hoverRailWin = new FullscreenHoverRailWindow(this, _manager, _palette,
                    delegate() { HideHoverRail(); OpenSettingsDialog(); },
                    delegate() { HideHoverRail(); OpenAddDialog(); },
                    delegate(ManagedAppState st, Point pt) { ShowFloatingAppMenu(st, pt); },
                    delegate(FrameworkElement anchor)
                    {
                        _hoverSplitBtn = true;
                        _splitPopoverHideTimer.Stop();
                        ShowSplitPopover(anchor);
                    },
                    delegate()
                    {
                        _hoverSplitBtn = false;
                        _splitPopoverHideTimer.Stop();
                        _splitPopoverHideTimer.Start();
                    },
                    delegate(bool dragging)
                    {
                        _isHoverRailDragging = dragging;
                        if (dragging) _hoverRailHideTimer.Stop();
                        else if (!_hoverEdgeOrRail && _manager.IsImmersiveFullscreen)
                        {
                            _hoverRailHideTimer.Stop();
                            _hoverRailHideTimer.Start();
                        }
                    },
                    delegate(string appId)
                    {
                        SwitchWithSlide(appId, false);
                    });
                _hoverRailWin.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    _hoverEdgeOrRail = true;
                    _hoverRailHideTimer.Stop();
                };
                _hoverRailWin.MouseLeave += delegate(object s, MouseEventArgs e)
                {
                    _hoverEdgeOrRail = false;
                    _hoverRailHideTimer.Stop();
                    _hoverRailHideTimer.Start();
                };
            }
            _hoverRailWin.Refresh(_manager, _palette);
            Rect wa = GetCurrentMonitorWorkAreaDip();
            _hoverRailWin.Left = _manager.IsSidebarOnRight ? (wa.Right - _hoverRailWin.ActualWidth - 4) : wa.Left;
            if (_manager.IsSidebarOnRight && _hoverRailWin.ActualWidth <= 1) _hoverRailWin.Left = wa.Right - 92;
            _hoverRailWin.Top = wa.Top;
            _hoverRailWin.Height = wa.Height;
            _hoverRailWin.Show();
        }

        private void HideHoverRail()
        {
            if (_hoverRailWin != null) _hoverRailWin.Hide();
        }

        private StatusToastWindow _statusToast;

        private void ShowStatusBanner(string message)
        {
            if (string.IsNullOrEmpty(message) || string.Equals(message, "就绪", StringComparison.Ordinal)) return;
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                try
                {
                    if (_statusToast == null || !_statusToast.IsLoaded)
                    {
                        UiPalette pal = UiPalette.ForDark(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
                        _statusToast = new StatusToastWindow(pal);
                        StatusToastWindow cap = _statusToast;
                        cap.Closed += delegate(object s, EventArgs e)
                        {
                            if (_statusToast == cap) _statusToast = null;
                        };
                    }
                    _statusToast.ShowMessage(message, this);
                }
                catch { }
            }));
        }

        private void ShowFloatingAppMenu(ManagedAppState st, Point screenPtPx)
        {
            List<ContextMenuEntry> items = new List<ContextMenuEntry>();
            bool isWeb = st.Config.IsWebView;
            string statusText;
            if (st.IsRestarting) statusText = L.T("status.restarting");
            else if (st.IsEmbedded) statusText = L.T("status.embedded");
            else if (st.Config.IsDetached) statusText = L.T("status.detached");
            else statusText = L.T("status.unconnected");

            string sub = isWeb
                ? (st.IsEmbedded ? (st.Config.WebUrl ?? "内置网页容器") : L.T("status.unconnected"))
                : (st.Config.Name + " · " + statusText);
            items.Add(ContextMenuEntry.Header(st.Config.Name, sub));
            items.Add(ContextMenuEntry.Divider());

            if (isWeb)
            {
                if (st.IsRunning)
                {
                    items.Add(ContextMenuEntry.Item(
                        "刷新网页",
                        VectorIcons.RestartIcon(_palette.RailIcon, 14),
                        false,
                        delegate() { _manager.ReloadWebApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        "重启网页容器",
                        VectorIcons.RestartIcon(_palette.Accent, 14),
                        false,
                        delegate() { _manager.RestartApp(st.Config.Id); }));
                }
                else
                {
                    items.Add(ContextMenuEntry.Item(
                        "启动网页容器",
                        VectorIcons.MenuLaunchIcon(_palette.RailIcon),
                        false,
                        delegate() { _manager.SwitchToApp(st.Config.Id); }));
                }
                if (st.Config.ShouldApplyGeminiWidescreen())
                {
                    bool wsOn = _manager.Config.GeminiWidescreenEnabled;
                    items.Add(ContextMenuEntry.Item(
                        wsOn ? "关闭宽屏聊天模式" : "开启宽屏聊天模式",
                        VectorIcons.SplitIcon(_palette, wsOn),
                        false,
                        delegate()
                        {
                            _manager.SetGeminiWidescreen(
                                !wsOn,
                                _manager.Config.GeminiWidescreenWidthPercent,
                                _manager.Config.GeminiWidescreenMaxWidthPx);
                        }));
                }
                items.Add(ContextMenuEntry.Item(
                    "在系统浏览器中打开",
                    VectorIcons.ExternalOpenIcon(_palette.RailIcon),
                    false,
                    delegate() { _manager.OpenWebAppInBrowser(st.Config.Id); }));
                if (st.IsRunning)
                {
                    items.Add(ContextMenuEntry.Item(
                        "开发者工具 (DevTools)",
                        VectorIcons.DevToolsIcon(_palette.RailIcon),
                        false,
                        delegate() { _manager.OpenWebAppDevTools(st.Config.Id); }));
                }
                items.Add(ContextMenuEntry.Divider());
                items.Add(ContextMenuEntry.Item("宽屏与设置…", VectorIcons.SettingsGearIcon(_palette.RailIcon), false, delegate() { OpenSettingsDialog(); }));
                items.Add(ContextMenuEntry.Item("窗口管理", VectorIcons.MenuWindowIcon(_palette.RailIcon), false, delegate() { OpenManageDialog(); }));
                items.Add(ContextMenuEntry.Divider());
                if (st.IsRunning)
                {
                    items.Add(ContextMenuEntry.Item(
                        "退出网页容器",
                        VectorIcons.PowerQuitIcon(_palette.Minor, 14),
                        false,
                        delegate() { _manager.QuitApp(st.Config.Id); }));
                }
                items.Add(ContextMenuEntry.Item(L.T("menu.remove_sidebar"), VectorIcons.CloseIcon(_palette.Danger), true, delegate() { _manager.RemoveAppConfig(st.Config.Id); }));
            }
            else
            {
                WindowRole role = _manager.EnsureRoleResolvedAndPersisted(st, st.Hwnd);

                // Build secondary submenu: 窗口管理 ▸
                List<ContextMenuEntry> winSub = new List<ContextMenuEntry>();
                winSub.Add(ContextMenuEntry.Item(
                    L.T("menu.attach_reconnect"),
                    VectorIcons.MenuLaunchIcon(_palette.Accent),
                    false,
                    delegate() { _manager.AttachOrReconnectApp(st.Config.Id); }));
                winSub.Add(ContextMenuEntry.Item(
                    L.T("imebar.menu_open"),
                    VectorIcons.MenuWindowIcon(_palette.Accent),
                    false,
                    delegate()
                    {
                        ShowFloatingImeBarForApp(st.Config.Id);
                    }));
                if (role == WindowRole.Chat)
                {
                    winSub.Add(ContextMenuEntry.Item(
                        L.T("menu.unmark_as_chat"),
                        VectorIcons.MenuWindowIcon(_palette.RailIcon),
                        false,
                        delegate() { _manager.SetAppWindowRole(st.Config.Id, WindowRole.App); }));
                }
                else
                {
                    winSub.Add(ContextMenuEntry.Item(
                        L.T("menu.mark_as_chat"),
                        VectorIcons.ArchiveIcon(_palette.RailIcon, 14),
                        false,
                        delegate() { _manager.SetAppWindowRole(st.Config.Id, WindowRole.Chat); }));
                }

                if (role == WindowRole.App)
                {
                    List<WindowInfo> wins = _manager.EnumerateAppWindows(st.Config.ProcessName);
                    List<WindowInfo> appWins = new List<WindowInfo>();
                    for (int i = 0; i < wins.Count; i++)
                    {
                        if (!WindowRoleClassifier.IsKnownChatWindowClass(wins[i].ClassName))
                            appWins.Add(wins[i]);
                    }
                    if (appWins.Count > 1)
                    {
                        winSub.Add(ContextMenuEntry.Divider());
                        for (int i = 0; i < appWins.Count; i++)
                        {
                            WindowInfo w = appWins[i];
                            string t = w.Title.Length > 26 ? w.Title.Substring(0, 26) + "…" : w.Title;
                            IntPtr capHwnd = w.Hwnd;
                            winSub.Add(ContextMenuEntry.SubWindow(t, w.Hwnd == st.Hwnd, delegate()
                            {
                                _manager.SwitchAppSubWindow(st.Config.Id, capHwnd);
                            }));
                        }
                    }
                }

                winSub.Add(ContextMenuEntry.Divider());
                winSub.Add(ContextMenuEntry.Item(
                    L.T("menu.open_win_mgr"),
                    VectorIcons.SettingsGearIcon(_palette.RailIcon),
                    false,
                    delegate() { OpenManageDialog(); }));

                if (role == WindowRole.App)
                {
                    // Set 1: Normal App / Chat Client Main Window Menu (NO collector / hide items)
                    bool hasLaunchPath = !string.IsNullOrEmpty(st.Config.LaunchPath) && System.IO.File.Exists(st.Config.LaunchPath);
                    bool canRestart = st.IsRunning || hasLaunchPath;
                    bool hasTray = _manager.HasNativeTrayMenu(st.Config.Id);
                    Point capPt = screenPtPx;

                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.restart_in_app"),
                        VectorIcons.RestartIcon(_palette.Accent, 14),
                        false,
                        !canRestart,
                        delegate() { _manager.RestartApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.native_tray"),
                        VectorIcons.MoreDotsIcon(_palette.Accent, 14),
                        false,
                        !hasTray,
                        delegate()
                        {
                            _manager.TriggerEmbeddedAppNativeTrayMenu(
                                st.Config.Id,
                                new NativeMethods.POINT { X = (int)Math.Round(capPt.X), Y = (int)Math.Round(capPt.Y) });
                        }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.new_window_app"),
                        VectorIcons.MenuLaunchIcon(_palette.RailIcon),
                        false,
                        !hasLaunchPath,
                        delegate() { _manager.LaunchNewInstanceOfApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.detach"),
                        VectorIcons.MenuDetachIcon(_palette.RailIcon),
                        false,
                        !st.IsEmbedded,
                        delegate() { _manager.DetachApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        st.Config.IsMuted ? L.T("menu.unmute") : L.T("menu.mute"),
                        st.Config.IsMuted ? VectorIcons.VolumeIcon(_palette.RailIcon, 14) : VectorIcons.MuteIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.ToggleMuteApp(st.Config.Id); }));

                    items.Add(ContextMenuEntry.Divider());

                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.split_left"),
                        VectorIcons.SplitLeftIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.AssignToSplitSide(st.Config.Id, true); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.split_right"),
                        VectorIcons.SplitRightIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.AssignToSplitSide(st.Config.Id, false); }));
                    if (_manager.IsChromeApp(st.Config))
                    {
                        items.Add(ContextMenuEntry.Item(
                            L.T("split.chrome_extract_left"),
                            VectorIcons.SplitLeftIcon(_palette.Accent, 14),
                            false,
                            false,
                            delegate() { _manager.ExtractChromeTabToSplitAsync(st.Config.Id, true); }));
                        items.Add(ContextMenuEntry.Item(
                            L.T("split.chrome_extract_right"),
                            VectorIcons.SplitRightIcon(_palette.Accent, 14),
                            false,
                            false,
                            delegate() { _manager.ExtractChromeTabToSplitAsync(st.Config.Id, false); }));
                    }
                    items.Add(ContextMenuEntry.SubMenu(
                        L.T("menu.win_manage"),
                        VectorIcons.MenuWindowIcon(_palette.RailIcon),
                        winSub));

                    items.Add(ContextMenuEntry.Divider());

                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.quit_software"),
                        VectorIcons.PowerQuitIcon(_palette.Danger, 14),
                        true,
                        !st.IsRunning,
                        delegate() { _manager.QuitApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.remove_sidebar"),
                        VectorIcons.CloseIcon(_palette.Danger),
                        true,
                        false,
                        delegate() { _manager.RemoveAppConfig(st.Config.Id); }));
                }
                else
                {
                    // Set 2: Standalone Chat Window Menu (NO restart / tray / new window / quit items)
                    bool masterChatColOn = _manager.Config != null && _manager.Config.ChatCollectionFeatureEnabled;
                    bool collectorOn = masterChatColOn && st.Config.ChatCollector != null && st.Config.ChatCollector.Enabled;

                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.detach"),
                        VectorIcons.MenuDetachIcon(_palette.RailIcon),
                        false,
                        !st.IsEmbedded,
                        delegate() { _manager.DetachApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        st.Config.IsMuted ? L.T("menu.unmute") : L.T("menu.mute"),
                        st.Config.IsMuted ? VectorIcons.VolumeIcon(_palette.RailIcon, 14) : VectorIcons.MuteIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.ToggleMuteApp(st.Config.Id); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.split_left"),
                        VectorIcons.SplitLeftIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.AssignToSplitSide(st.Config.Id, true); }));
                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.split_right"),
                        VectorIcons.SplitRightIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.AssignToSplitSide(st.Config.Id, false); }));
                    if (_manager.IsChromeApp(st.Config))
                    {
                        items.Add(ContextMenuEntry.Item(
                            L.T("split.chrome_extract_left"),
                            VectorIcons.SplitLeftIcon(_palette.Accent, 14),
                            false,
                            false,
                            delegate() { _manager.ExtractChromeTabToSplitAsync(st.Config.Id, true); }));
                        items.Add(ContextMenuEntry.Item(
                            L.T("split.chrome_extract_right"),
                            VectorIcons.SplitRightIcon(_palette.Accent, 14),
                            false,
                            false,
                            delegate() { _manager.ExtractChromeTabToSplitAsync(st.Config.Id, false); }));
                    }
                    items.Add(ContextMenuEntry.SubMenu(
                        L.T("menu.win_manage"),
                        VectorIcons.MenuWindowIcon(_palette.RailIcon),
                        winSub));

                    items.Add(ContextMenuEntry.Divider());

                    if (masterChatColOn)
                    {
                        items.Add(ContextMenuEntry.Item(
                            L.T("menu.chat_collector"),
                            VectorIcons.ArchiveIcon(_palette.Accent, 14),
                            false,
                            false,
                            delegate() { OpenChatCollectorDialog(st.Config); }));
                        items.Add(ContextMenuEntry.Item(
                            L.T("menu.pack_now"),
                            VectorIcons.MailSendIcon(_palette.RailIcon, 14),
                            false,
                            !collectorOn,
                            delegate()
                            {
                                if (_manager.ChatCollector != null)
                                {
                                    System.Threading.Tasks.Task unused = _manager.ChatCollector.TriggerManualPackAsync(st.Config.Id);
                                }
                            }));
                    }
                    items.Add(ContextMenuEntry.Item(
                        st.Config.IsHiddenFromSidebar ? L.T("menu.restore_sidebar") : L.T("menu.hide_sidebar"),
                        st.Config.IsHiddenFromSidebar ? VectorIcons.RestoreSidebarIcon(_palette.Accent, 14) : VectorIcons.EyeOffIcon(_palette.RailIcon, 14),
                        false,
                        false,
                        delegate() { _manager.SetHiddenFromSidebar(st.Config.Id, !st.Config.IsHiddenFromSidebar); }));

                    items.Add(ContextMenuEntry.Divider());

                    items.Add(ContextMenuEntry.Item(
                        L.T("menu.remove_sidebar"),
                        VectorIcons.CloseIcon(_palette.Danger),
                        true,
                        false,
                        delegate() { _manager.RemoveAppConfig(st.Config.Id); }));
                }
            }

            FloatingContextMenu menu = new FloatingContextMenu(items, _palette, screenPtPx);
            _isContextMenuOpen = true;
            menu.Closed += delegate(object s, EventArgs e)
            {
                _isContextMenuOpen = false;
                if (_manager.IsImmersiveFullscreen) { _hoverRailHideTimer.Stop(); _hoverRailHideTimer.Start(); }
            };
            menu.Show();
        }

        private Window GetTopActiveModal()
        {
            for (int i = _activeModals.Count - 1; i >= 0; i--)
            {
                Window w = _activeModals[i];
                if (w != null) return w;
            }
            return null;
        }

        private bool BringActiveModalToFront()
        {
            Window modal = GetTopActiveModal();
            if (modal == null) return false;
            if (_bringingModalToFront) return true;
            _bringingModalToFront = true;
            try
            {
                if (modal.WindowState == WindowState.Minimized)
                {
                    modal.WindowState = WindowState.Normal;
                }
                IntPtr mh = new WindowInteropHelper(modal).Handle;
                if (mh != IntPtr.Zero && NativeMethods.IsWindow(mh))
                {
                    if (NativeMethods.IsIconic(mh))
                        NativeMethods.ShowWindow(mh, NativeMethods.SW_RESTORE);
                    NativeMethods.SetWindowPos(
                        mh,
                        NativeMethods.HWND_TOP,
                        0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_SHOWWINDOW);
                    NativeMethods.ForceForeground(mh);
                }
                modal.Activate();
                modal.BringIntoView();
                modal.Focus();
                return true;
            }
            catch
            {
                return true;
            }
            finally
            {
                _bringingModalToFront = false;
            }
        }

        private bool? ShowOwnedModal(Window dlg)
        {
            if (dlg == null) return null;

            Window owner = GetTopActiveModal();
            if (owner == null || owner == dlg)
            {
                IntPtr hostH = new WindowInteropHelper(this).Handle;
                if (hostH != IntPtr.Zero && IsVisible && WindowState != WindowState.Minimized)
                    owner = this;
                else
                    owner = null;
            }

            if (owner != null && owner != dlg)
            {
                try
                {
                    IntPtr ownerH = new WindowInteropHelper(owner).Handle;
                    if (ownerH != IntPtr.Zero)
                    {
                        dlg.Owner = owner;
                        dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    }
                    else
                    {
                        dlg.ShowInTaskbar = true;
                        dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    }
                }
                catch
                {
                    dlg.ShowInTaskbar = true;
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
            }
            else
            {
                dlg.ShowInTaskbar = true;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            _activeModals.Add(dlg);
            EmbeddedPane.ModalOpen = true;
            CloseSplitPopover();
            HideHoverRail();
            SyncSplitSwapOverlayVisibilityAndPos();
            try
            {
                return dlg.ShowDialog();
            }
            finally
            {
                _activeModals.Remove(dlg);
                EmbeddedPane.ModalOpen = (_activeModals.Count > 0);
                SyncSplitSwapOverlayVisibilityAndPos();
                if (_activeModals.Count > 0)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        BringActiveModalToFront();
                    }));
                }
            }
        }

        private void OpenChatCollectorDialog(AppItemConfig appCfg)
        {
            if (appCfg == null) return;
            ChatCollectorSettingsDialog dlg = new ChatCollectorSettingsDialog(_manager, appCfg);
            ShowOwnedModal(dlg);
        }

        private void EnsureCollectorEventsHooked()
        {
            if (_collectorEventsHooked || _manager.ChatCollector == null) return;
            _collectorEventsHooked = true;

            _manager.CollectorSettingsRequested += delegate(AppItemConfig cfg)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    OpenChatCollectorDialog(cfg);
                }));
            };

            _manager.ChatCollector.UnreadStateChanged += delegate()
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    UpdateDrawerButtonVisual(_manager.IsRailExpanded);
                }));
            };
            _manager.ChatCollector.CaptureStatsChanged += delegate(string changedAppId)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    if (!string.IsNullOrEmpty(_captureBarAppId) &&
                        (string.IsNullOrEmpty(changedAppId) || string.Equals(changedAppId, _captureBarAppId, StringComparison.OrdinalIgnoreCase)))
                    {
                        RequestCaptureStatsRefresh(_captureBarAppId);
                    }
                }));
            };
            _manager.ChatCollector.SchedulePromptRequested += delegate(SchedulePromptEventArgs args)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    if (args == null) return;
                    try
                    {
                        SchedulePromptToastWindow prompt = new SchedulePromptToastWindow(
                            args,
                            delegate(SchedulePromptEventArgs a)
                            {
                                if (_manager.ChatCollector != null) _manager.ChatCollector.ConfirmPromptPack(a);
                            },
                            delegate(SchedulePromptEventArgs a)
                            {
                                if (_manager.ChatCollector != null) _manager.ChatCollector.ConfirmPromptSkip(a.AppId, a.OccurrenceKey);
                            });
                        prompt.Show();
                    }
                    catch { }
                }));
            };
            _manager.ChatCollector.MailResultToastRequested += delegate(MailToastEventArgs args)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    if (args == null) return;
                    if (_manager.Config.DoNotDisturb && !args.IsError) return;
                    try
                    {
                        ChatMessageToastWindow toast = new ChatMessageToastWindow(args, delegate(MailRetryContext ctx)
                        {
                            if (_manager.ChatCollector != null)
                            {
                                System.Threading.Tasks.Task unused = _manager.ChatCollector.RetrySendMailAsync(ctx);
                            }
                        });
                        toast.Show();
                    }
                    catch { }
                }));
            };
        }

        private void OpenSettingsDialog()
        {
            SettingsDialog dlg = new SettingsDialog(
                _manager,
                delegate() { OpenManageDialog(); },
                delegate() { OpenShortcutsDialog(); },
                delegate() { PromptExitDialog(); },
                delegate() { OpenUpdateDialog(null); });
            ShowOwnedModal(dlg);
        }

        private void OpenUpdateDialog(UpdateCheckResult preloaded)
        {
            UpdateDialog dlg = new UpdateDialog(_manager, preloaded, delegate()
            {
                _closeAllOnExit = false;
                _exiting = true;
                Close();
            });
            ShowOwnedModal(dlg);
        }

        private void OpenSplitPicker(bool assignLeft)
        {
            SplitPickerDialog dlg = new SplitPickerDialog(_manager, assignLeft);
            ShowOwnedModal(dlg);
        }

        private void OpenManageDialog()
        {
            WindowManageDialog dlg = new WindowManageDialog(
                _manager,
                delegate() { OpenSettingsDialog(); },
                delegate() { OpenAddDialog(); });
            ShowOwnedModal(dlg);
        }

        private void OpenAddDialog()
        {
            AddAppDialog dlg = new AddAppDialog(_manager);
            ShowOwnedModal(dlg);
        }

        private void OpenShortcutsDialog()
        {
            HotkeySettingsDialog dlg = new HotkeySettingsDialog(_manager, delegate()
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero) RegisterHotKeys(h);
            });
            ShowOwnedModal(dlg);
        }

        private void PromptExitDialog()
        {
            ConfirmExitDialog dlg = new ConfirmExitDialog(_manager.IsDarkTheme);
            ShowOwnedModal(dlg);
            if (dlg.ExitConfirmed)
            {
                _closeAllOnExit = dlg.CloseAllApps;
                _exiting = true;
                Close();
            }
        }

        private void UpdateWindowChromeBorder()
        {
            if (_outerGlassBorder == null) return;
            IntPtr h = new WindowInteropHelper(this).Handle;
            bool maxed = h != IntPtr.Zero && NativeMethods.IsZoomed(h);
            if (maxed || _manager.IsImmersiveFullscreen)
            {
                _outerGlassBorder.BorderThickness = new Thickness(0);
            }
            else
            {
                _outerGlassBorder.BorderBrush = _palette.OuterRimBrush;
                _outerGlassBorder.BorderThickness = new Thickness(1, 1, 0, 1);
            }
        }

        private void ApplyGlassBackdropNow()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            bool maxedOrFull = NativeMethods.IsZoomed(hwnd) || _manager.IsImmersiveFullscreen;
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (!_manager.Config.EnableBackdropBlur)
            {
                // Solid opaque downgrade with matching theme surface and zero white border seams
                Color solidCol = _palette.IsDark
                    ? Color.FromRgb(0x14, 0x15, 0x18)
                    : Color.FromRgb(0xF0, 0xF4, 0xFB);
                Brush solidBrush = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
                Background = solidBrush;
                if (_hostGrid != null) _hostGrid.Background = solidBrush;
                if (_contentGround != null) _contentGround.Background = solidBrush;
                if (src != null && src.CompositionTarget != null)
                {
                    src.CompositionTarget.BackgroundColor = solidCol;
                }
                NativeMethods.DisableBackdrop(hwnd, _palette.IsDark, maxedOrFull);
                UpdateWindowChromeBorder();
                if (_outerGlassBorder != null)
                {
                    _outerGlassBorder.Background = _palette.IsDark ? UiPalette.Brush("#18191D") : UiPalette.Brush("#ECEFF4");
                    _outerGlassBorder.InvalidateVisual();
                }
                return;
            }
            Background = Brushes.Transparent;
            if (_hostGrid != null) _hostGrid.Background = null;
            if (_contentGround != null)
                _contentGround.Background = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
            if (src != null && src.CompositionTarget != null)
            {
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
            NativeMethods.ExtendGlassFrame(hwnd);
            NativeMethods.EnableAcrylicBackdrop(hwnd, _manager.IsDarkTheme, true);
            NativeMethods.ApplyDarkFrameAttributes(hwnd, _palette.IsDark, maxedOrFull);
            UpdateWindowChromeBorder();
            if (_outerGlassBorder != null)
            {
                _outerGlassBorder.Background = _palette.OuterGlassTint;
                _outerGlassBorder.InvalidateVisual();
            }
        }

        private void ScheduleGlassRefresh()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate()
            {
                ApplyGlassBackdropNow();
            }));
            if (_glassRefreshTimer != null)
            {
                _glassRefreshTimer.Stop();
                _glassRefreshTimer.Start();
            }
        }

        private void OnClientDragChanged(bool dragging)
        {
            // ACCENT_ENABLE_BLURBEHIND is permanently enabled (60fps, never turns white on Win10).
        }

        private void OnThemeChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate() { RebuildVisuals(); }));
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (string.Equals(_manager.Config.ThemeMode, ThemeHelper.ModeSystem, StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(new Action(delegate() { RebuildVisuals(); }));
            }
        }

        private void OnManagerStateChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!string.Equals(_lastImeFailAppId, _manager.ActiveAppId, StringComparison.OrdinalIgnoreCase))
                {
                    _consecutiveImeFailCount = 0;
                    _lastImeFailAppId = _manager.ActiveAppId;
                    if (_floatingImeBar != null && _floatingImeBar.IsVisible &&
                        !string.Equals(_floatingImeTargetAppId, _manager.ActiveAppId, StringComparison.OrdinalIgnoreCase))
                    {
                        _floatingImeBar.HideSilently(false);
                    }
                }
                RebuildVisuals();
            }));
        }

        private void OnWorkStatusChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate() { RefreshAppStatusesInPlace(); }));
        }

        private void RefreshAppStatusesInPlace()
        {
            EnsureCollectorEventsHooked();
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null) continue;
                AppRowVisualRefs refs;
                if (_appRowRefs.TryGetValue(st.Config.Id, out refs) && refs != null)
                {
                    bool isSelected = (st.Config.Id == _manager.ActiveAppId);
                    refs.Badge.UpdateState(
                        st.IsRunning,
                        st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle,
                        isSelected,
                        _palette,
                        _palette.SidebarBadgeStroke,
                        true);
                    if (_manager.BrowserMonitor != null)
                    {
                        BrowserAppMetrics bm = _manager.BrowserMonitor.GetMetrics(st.Config.Id);
                        refs.Badge.UpdateBrowserBadges(
                            bm.DownloadState,
                            bm.DownloadProgress,
                            _manager.IsAppAutoDoNotDisturb(st.Config) ? 0 : bm.UnreadCount,
                            _manager.Config.DoNotDisturb,
                            _palette.SidebarBadgeStroke,
                            st.IsRunning && bm.IsPlayingAudio);
                    }
                    refs.Row.ToolTip = FormatAppTooltip(st, i);
                    if (refs.StatusTb != null)
                        refs.StatusTb.Text = FormatExpandedSubtitle(st);
                }
            }

            UpdateDrawerButtonVisual(_manager.IsRailExpanded);

            if (_hoverRailWin != null && _hoverRailWin.IsVisible)
            {
                _hoverRailWin.UpdateStatusesInPlace(_manager, _palette);
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            HwndSource source = HwndSource.FromHwnd(hwnd);
            if (source != null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                source.AddHook(WndProc);
            }

            // Ensure WS_CLIPCHILDREN and strip WS_CAPTION so embedded child panes never get painted over and glass frame stays clean
            long style = NativeMethods.GetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE);
            long newStyle = (style & ~NativeMethods.WS_CAPTION) | NativeMethods.WS_CLIPCHILDREN | NativeMethods.WS_THICKFRAME | NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_MAXIMIZEBOX | NativeMethods.WS_SYSMENU;
            NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE, newStyle);
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

            RegisterHotKeys(hwnd);
            InitShellTray(hwnd);
            _manager.SetHostHwnd(hwnd);
            ApplyGlassBackdropNow();
        }

        public void StartSilentInTray()
        {
            _silentStartupDone = true;
            WindowInteropHelper helper = new WindowInteropHelper(this);
            helper.EnsureHandle();
            Hide();
            ShowInTaskbar = false;
            _manager.InitializeAndLaunchAsync();
            ScheduleAutoUpdateCheck();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RebuildVisuals();
            if (!_silentStartupDone)
            {
                _manager.InitializeAndLaunchAsync();
                if (_startMinimized || _manager.Config.StartMinimizedToTray)
                {
                    _silentStartupDone = true;
                    Hide();
                    ShowInTaskbar = false;
                }
                ScheduleAutoUpdateCheck();
            }
        }

        private void ScheduleAutoUpdateCheck()
        {
            if (!_manager.Config.AutoCheckUpdates) return;
            DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            t.Interval = TimeSpan.FromSeconds(5);
            t.Tick += delegate(object s, EventArgs e)
            {
                t.Stop();
                UpdateService.CheckLatestAsync(_manager.Config.UpdateRepo).ContinueWith(delegate(System.Threading.Tasks.Task<UpdateCheckResult> task)
                {
                    if (task.IsFaulted || task.Result == null || !task.Result.Success || !task.Result.HasUpdate) return;
                    if (string.Equals(task.Result.LatestVersion, _manager.Config.IgnoredUpdateVersion, StringComparison.OrdinalIgnoreCase)) return;
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        OpenUpdateDialog(task.Result);
                    }));
                });
            };
            t.Start();
        }

        private void RegisterHotKeys(IntPtr hwnd)
        {
            try
            {
                _hotkeys.RegisterAll(hwnd, _manager.Config.Hotkeys);
                _hotkeys.InstallHooks(
                    delegate() { return _manager.Config; },
                    delegate() { return new WindowInteropHelper(this).Handle; },
                    delegate() { return IsActive; },
                    OnRadialTriggerFromHook,
                    OnAltReleasedFromHook);
                _hotkeys.SetTypingKeyObserver(OnTypingKeyObservedFromHook);
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to register hotkeys", ex);
            }
        }

        private void OnTypingKeyObservedFromHook(uint vkCode)
        {
            if (_exiting || !_manager.Config.EnableFloatingImeFallback) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastImeCheckUtc).TotalMilliseconds < 350.0) return;
            _lastImeCheckUtc = now;

            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate()
            {
                EvaluateChatImeHealthOnTyping();
            }));
        }

        private void EvaluateChatImeHealthOnTyping()
        {
            if (_exiting || _isAnyModalOpen || !IsVisible || WindowState == WindowState.Minimized) return;
            if (!_manager.Config.EnableFloatingImeFallback) return;
            if (_floatingImeBar != null && _floatingImeBar.IsVisible) return;

            ManagedAppState active = _manager.GetActiveEmbeddedAppState();
            if (!_manager.IsChatAppForImeFallback(active))
            {
                _consecutiveImeFailCount = 0;
                return;
            }

            IntPtr hostHwnd = new WindowInteropHelper(this).Handle;
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != hostHwnd && fg != active.Pane.ChildHwnd && !NativeMethods.IsChild(hostHwnd, fg))
                return;

            if (!string.Equals(_lastImeFailAppId, active.Config.Id, StringComparison.OrdinalIgnoreCase))
            {
                _consecutiveImeFailCount = 0;
                _lastImeFailAppId = active.Config.Id;
            }

            bool focusInvalid;
            bool caretOutOfBounds;
            bool immFixed;
            bool anomalous = active.Pane.CheckAndRepairImeState(out focusInvalid, out caretOutOfBounds, out immFixed);
            if (!anomalous)
            {
                _consecutiveImeFailCount = 0;
                return;
            }

            _consecutiveImeFailCount++;
            if (_consecutiveImeFailCount >= 3 && DateTime.UtcNow >= _imeFallbackCooldownUntilUtc)
            {
                _consecutiveImeFailCount = 0;
                Logger.Info("FloatingImeBar auto-opened for " + active.Config.Name +
                            " (focusInvalid=" + focusInvalid + ", caretOOB=" + caretOutOfBounds + ", immFixed=" + immFixed + ")");
                ShowFloatingImeBarForApp(active.Config.Id);
            }
        }

        private void ToggleFloatingImeBar()
        {
            if (_floatingImeBar != null && _floatingImeBar.IsVisible)
            {
                _floatingImeBar.CancelAndHide();
                return;
            }
            ManagedAppState active = _manager.GetActiveEmbeddedAppState();
            if (active == null)
            {
                ShowStatusBanner(L.T("imebar.no_embedded"));
                return;
            }
            ShowFloatingImeBarForApp(active.Config.Id);
        }

        private void ShowFloatingImeBarForApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            ManagedAppState target = _manager.GetAppState(appId);
            if (target == null || target.Config == null || target.Config.IsWebView || target.Pane == null || !target.Pane.IsValid)
            {
                ShowStatusBanner(L.T("imebar.no_embedded"));
                return;
            }
            if (!string.Equals(_manager.ActiveAppId, target.Config.Id, StringComparison.OrdinalIgnoreCase))
            {
                _manager.SwitchToApp(target.Config.Id);
            }

            _floatingImeTargetAppId = target.Config.Id;
            EnsureFloatingImeBarCreated();
            _floatingImeBar.ApplyPalette(_palette, _manager.Config.FloatingImeAutoSend);

            RectPx paneScreen;
            if (!NativeMethods.GetClientScreenRect(target.Pane.PaneHwnd, out paneScreen) || paneScreen.Width <= 20)
            {
                paneScreen = _manager.GetContentAreaScreenRectPx();
            }
            double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
            if (dpi <= 0.01) dpi = 1.0;

            _floatingImeBar.ShowForPane(paneScreen, dpi, _manager.Config.FloatingImeCustomX, _manager.Config.FloatingImeCustomY);
        }

        private void EnsureFloatingImeBarCreated()
        {
            if (_floatingImeBar != null) return;
            _floatingImeBar = new FloatingImeBar(
                this,
                _palette,
                _manager.Config.FloatingImeAutoSend,
                delegate()
                {
                    ManagedAppState st = !string.IsNullOrEmpty(_floatingImeTargetAppId) ? _manager.GetAppState(_floatingImeTargetAppId) : _manager.GetActiveEmbeddedAppState();
                    if (st != null && st.Pane != null && st.Pane.IsValid)
                    {
                        try
                        {
                            if (Keyboard.FocusedElement != null)
                                Keyboard.ClearFocus();
                        }
                        catch { }
                        st.Pane.FocusChild(true);
                    }
                },
                delegate(double x, double y)
                {
                    _manager.Config.FloatingImeCustomX = x;
                    _manager.Config.FloatingImeCustomY = y;
                    _manager.SaveConfigChanges();
                    if (x < 0 && y < 0 && _floatingImeBar != null && _floatingImeBar.IsVisible)
                    {
                        ManagedAppState st = !string.IsNullOrEmpty(_floatingImeTargetAppId) ? _manager.GetAppState(_floatingImeTargetAppId) : _manager.GetActiveEmbeddedAppState();
                        if (st != null && st.Pane != null && st.Pane.IsValid)
                        {
                            RectPx paneScreen;
                            if (!NativeMethods.GetClientScreenRect(st.Pane.PaneHwnd, out paneScreen) || paneScreen.Width <= 20)
                                paneScreen = _manager.GetContentAreaScreenRectPx();
                            double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
                            _floatingImeBar.ShowForPane(paneScreen, dpi, -1, -1);
                        }
                    }
                },
                delegate(bool autoSend)
                {
                    _manager.Config.FloatingImeAutoSend = autoSend;
                    _manager.SaveConfigChanges();
                },
                delegate(bool userDismissed)
                {
                    _imeFallbackCooldownUntilUtc = DateTime.UtcNow.AddSeconds(userDismissed ? 12 : 4);
                    if (userDismissed)
                    {
                        ManagedAppState st = !string.IsNullOrEmpty(_floatingImeTargetAppId) ? _manager.GetAppState(_floatingImeTargetAppId) : _manager.GetActiveEmbeddedAppState();
                        if (st != null && st.Pane != null && st.Pane.IsValid)
                        {
                            st.Pane.FocusChild(true);
                        }
                    }
                });
        }

        private void UnregisterHotKeys(IntPtr hwnd)
        {
            try
            {
                _hotkeys.Dispose();
            }
            catch { }
        }

        private void OnRadialTriggerFromHook(int screenPxX, int screenPxY, bool isRelease)
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (isRelease)
                {
                    if (_radialMenu != null)
                    {
                        double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
                        _radialMenu.UpdateHoverFromScreenPx(screenPxX, screenPxY, dpi);
                        _radialMenu.CommitHoverAndClose();
                    }
                    return;
                }

                if (_radialMenu != null)
                {
                    _radialMenu.SafeClose();
                }

                double scale = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
                if (scale <= 0.01) scale = 1.0;
                _radialMenu = new RadialMenuWindow(
                    _manager.GetVisibleSidebarApps(),
                    _palette,
                    screenPxX / scale,
                    screenPxY / scale,
                    delegate(string appId)
                    {
                        _manager.RestoreHostToFront();
                        SwitchWithSlide(appId, false);
                    },
                    delegate()
                    {
                        _radialMenu = null;
                        _hotkeys.NotifyRadialClosed();
                    });
                _radialMenu.Show();
            }));
        }

        private void OnAltReleasedFromHook()
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_altCycleActive)
                {
                    _altCycleActive = false;
                    if (_slideOverlay != null)
                    {
                        SlideTransitionOverlay ov = _slideOverlay;
                        _slideOverlay = null;
                        bool lowOverhead = TransitionPerfGuard.ShouldUseLowOverhead(_manager.IsLowOverheadMode);
                        ov.SettleAndClose(lowOverhead, delegate()
                        {
                            _manager.FocusActiveChild();
                            _manager.SchedulePostFocusVerify(_manager.ActiveAppId);
                        });
                    }
                }
            }));
        }

        private System.Drawing.Bitmap CaptureAppSnapshot(ManagedAppState st)
        {
            if (st == null) return null;
            if (st.Pane != null && st.Pane.IsValid) return st.Pane.CaptureSnapshot();
            if (st.WebPane != null && st.WebPane.IsValid) return st.WebPane.CaptureSnapshot();
            return null;
        }

        private void SwitchWithSlide(string targetAppId, bool isAltCycle)
        {
            if (string.IsNullOrEmpty(targetAppId)) return;
            List<ManagedAppState> apps = _manager.Apps;
            int fromIdx = -1;
            int toIdx = -1;
            for (int i = 0; i < apps.Count; i++)
            {
                if (apps[i].Config.Id == _manager.ActiveAppId) fromIdx = i;
                if (apps[i].Config.Id == targetAppId) toIdx = i;
            }

            if (fromIdx == toIdx || toIdx < 0)
            {
                _manager.SwitchToApp(targetAppId);
                return;
            }

            if (_activeSingleOverlay != null)
            {
                SlideTransitionOverlay prevOv = _activeSingleOverlay;
                _activeSingleOverlay = null;
                prevOv.SafeClose();
            }

            RectPx contentScreen = _manager.GetContentAreaScreenRectPx();
            double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
            bool isDark = _manager.IsDarkTheme;
            bool lowOverhead = TransitionPerfGuard.ShouldUseLowOverhead(_manager.IsLowOverheadMode);

            if (isAltCycle)
            {
                _altCycleActive = true;
                ManagedAppState curSt = fromIdx >= 0 ? apps[fromIdx] : null;
                using (var bmp = CaptureAppSnapshot(curSt))
                {
                    if (bmp != null)
                        _cycleFrameCache[curSt.Config.Id] = SlideTransitionOverlay.ToBitmapSource(bmp);
                }
                _manager.SwitchToApp(targetAppId);
                ManagedAppState nextSt = apps[toIdx];
                using (var nb = CaptureAppSnapshot(nextSt))
                {
                    if (nb != null)
                        _cycleFrameCache[nextSt.Config.Id] = SlideTransitionOverlay.ToBitmapSource(nb);
                }
                List<System.Windows.Media.Imaging.BitmapSource> frames = new List<System.Windows.Media.Imaging.BitmapSource>();
                for (int i = 0; i < apps.Count; i++)
                {
                    System.Windows.Media.Imaging.BitmapSource bs;
                    _cycleFrameCache.TryGetValue(apps[i].Config.Id, out bs);
                    frames.Add(bs);
                }
                if (_slideOverlay == null) _slideOverlay = new SlideTransitionOverlay(contentScreen, dpi, isDark);
                _slideOverlay.SetCarouselFrames(frames, toIdx, lowOverhead);
                return;
            }

            // Short-stroke damped slide transition (no bounce) for both native SetParent and WebView2 panes
            bool moveDown = toIdx > fromIdx;
            Stopwatch sw = Stopwatch.StartNew();
            System.Windows.Media.Imaging.BitmapSource fromBmp = null;
            using (var b = NativeMethods.CaptureScreenRectBitmap(contentScreen))
            {
                if (b != null) fromBmp = SlideTransitionOverlay.ToBitmapSource(b);
            }
            sw.Stop();
            TransitionPerfGuard.RecordCaptureElapsedMs(sw.ElapsedMilliseconds);
            if (TransitionPerfGuard.ShouldUseLowOverhead(_manager.IsLowOverheadMode))
                lowOverhead = true;

            SlideTransitionOverlay ov = null;
            if (fromBmp != null)
            {
                ov = new SlideTransitionOverlay(contentScreen, dpi, isDark);
                _activeSingleOverlay = ov;
                ov.BeginWithSnapshot(fromBmp);
            }

            _manager.SwitchToApp(targetAppId);

            System.Windows.Media.Imaging.BitmapSource toBmp = null;
            ManagedAppState toState = apps[toIdx];
            sw.Restart();
            using (var b = CaptureAppSnapshot(toState))
            {
                if (b != null) toBmp = SlideTransitionOverlay.ToBitmapSource(b);
            }
            sw.Stop();
            TransitionPerfGuard.RecordCaptureElapsedMs(sw.ElapsedMilliseconds);
            if (TransitionPerfGuard.ShouldUseLowOverhead(_manager.IsLowOverheadMode))
                lowOverhead = true;

            if (fromBmp != null || toBmp != null)
            {
                if (ov == null)
                {
                    ov = new SlideTransitionOverlay(contentScreen, dpi, isDark);
                    _activeSingleOverlay = ov;
                }
                SlideTransitionOverlay capOv = ov;
                ov.PlayShortStrokeTransition(fromBmp, toBmp, moveDown, lowOverhead, delegate()
                {
                    if (_activeSingleOverlay == capOv) _activeSingleOverlay = null;
                    _manager.FocusActiveChild();
                    _manager.SchedulePostFocusVerify(targetAppId);
                });
            }
            else
            {
                _manager.SchedulePostFocusVerify(targetAppId);
            }
        }

        private void CycleApp(int delta)
        {
            List<ManagedAppState> apps = _manager.GetVisibleSidebarApps();
            if (apps == null || apps.Count == 0) return;
            int idx = 0;
            for (int i = 0; i < apps.Count; i++)
            {
                if (apps[i].Config.Id == _manager.ActiveAppId) { idx = i; break; }
            }
            int next = (idx + delta + apps.Count) % apps.Count;
            SwitchWithSlide(apps[next].Config.Id, true);
        }

        private void ApplyDockSideLayout()
        {
            if (_hostGrid == null || _outerGlassBorder == null || _contentGround == null) return;
            bool onRight = _manager.IsSidebarOnRight;
            _hostGrid.ColumnDefinitions.Clear();
            if (onRight)
            {
                _hostGrid.ColumnDefinitions.Add(_contentCol);
                _hostGrid.ColumnDefinitions.Add(_sidebarCol);
                Grid.SetColumn(_contentGround, 0);
                Grid.SetColumn(_outerGlassBorder, 1);
            }
            else
            {
                _hostGrid.ColumnDefinitions.Add(_sidebarCol);
                _hostGrid.ColumnDefinitions.Add(_contentCol);
                Grid.SetColumn(_outerGlassBorder, 0);
                Grid.SetColumn(_contentGround, 1);
            }
        }

        private void ShowSnapPreview(double contentStart, double contentW, bool leftHalf)
        {
            if (_snapPreviewOverlay == null) return;
            double halfW = Math.Max(40, contentW / 2.0 - 8.0);
            Canvas.SetLeft(_snapPreviewOverlay, contentStart + (leftHalf ? 6.0 : contentW / 2.0 + 2.0));
            Canvas.SetTop(_snapPreviewOverlay, 6.0);
            _snapPreviewOverlay.Width = halfW;
            _snapPreviewOverlay.Height = Math.Max(40, _hostGrid.ActualHeight - 12.0);
            TextBlock tb = _snapPreviewOverlay.Child as TextBlock;
            if (tb != null) tb.Text = leftHalf ? L.T("sidebar.drop_left") : L.T("sidebar.drop_right");
            _snapPreviewOverlay.Visibility = Visibility.Visible;
        }

        private void HideSnapPreview()
        {
            if (_snapPreviewOverlay != null) _snapPreviewOverlay.Visibility = Visibility.Collapsed;
        }

        private Border BuildCaptureStatsBar()
        {
            Border bar = new Border();
            bar.Visibility = Visibility.Collapsed;
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.SnapsToDevicePixels = true;
            bar.UseLayoutRounding = true;
            bar.Cursor = Cursors.Arrow;
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_capturePackBtn != null && _capturePackBtn.IsMouseOver) return;
                if (_captureImeBtn != null && _captureImeBtn.IsMouseOver) return;
                OnHeaderMouseDown(s, e);
            };

            DockPanel dock = new DockPanel();
            dock.Margin = new Thickness(12, 0, 10, 0);
            dock.VerticalAlignment = VerticalAlignment.Center;
            dock.LastChildFill = true;

            StackPanel rightPanel = new StackPanel();
            rightPanel.Orientation = Orientation.Horizontal;
            rightPanel.VerticalAlignment = VerticalAlignment.Center;

            _capturePeriodText = new TextBlock();
            _capturePeriodText.FontSize = 11.5;
            _capturePeriodText.VerticalAlignment = VerticalAlignment.Center;
            _capturePeriodText.Margin = new Thickness(8, 0, 0, 0);
            rightPanel.Children.Add(_capturePeriodText);

            _captureImeBtn = new Button();
            _captureImeBtn.Height = 22;
            _captureImeBtn.Padding = new Thickness(8, 0, 8, 0);
            _captureImeBtn.Margin = new Thickness(10, 0, 0, 0);
            _captureImeBtn.FontSize = 11.5;
            _captureImeBtn.FontWeight = FontWeights.Medium;
            _captureImeBtn.Focusable = false;
            _captureImeBtn.Cursor = Cursors.Hand;
            _captureImeBtn.BorderThickness = new Thickness(1);
            _captureImeBtn.Content = L.T("imebar.bar_btn");
            _captureImeBtn.ToolTip = L.T("imebar.bar_btn_tip");
            _captureImeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                ToggleFloatingImeBar();
            };
            rightPanel.Children.Add(_captureImeBtn);

            _capturePackBtn = new Button();
            _capturePackBtn.Height = 22;
            _capturePackBtn.MinWidth = 68;
            _capturePackBtn.Padding = new Thickness(10, 0, 10, 0);
            _capturePackBtn.Margin = new Thickness(10, 0, 0, 0);
            _capturePackBtn.FontSize = 11.5;
            _capturePackBtn.FontWeight = FontWeights.Medium;
            _capturePackBtn.Focusable = false;
            _capturePackBtn.Cursor = Cursors.Hand;
            _capturePackBtn.BorderThickness = new Thickness(1);
            _capturePackBtn.Content = L.T("collector.bar_pack_now");
            _capturePackBtn.ToolTip = L.T("collector.bar_pack_tip");
            _capturePackBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                string targetId = _captureBarAppId;
                if (string.IsNullOrEmpty(targetId) || _manager.ChatCollector == null) return;
                if (!_capturePackBtn.IsEnabled) return;
                _capturePackBtn.IsEnabled = false;
                _capturePackBtn.Content = L.T("collector.bar_packing");
                System.Threading.Tasks.Task t = _manager.ChatCollector.TriggerManualPackAsync(targetId);
                if (t != null)
                {
                    t.ContinueWith(delegate(System.Threading.Tasks.Task done)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate()
                        {
                            if (!string.IsNullOrEmpty(_captureBarAppId) &&
                                string.Equals(_captureBarAppId, targetId, StringComparison.OrdinalIgnoreCase))
                            {
                                RequestCaptureStatsRefresh(targetId);
                            }
                        }));
                    });
                }
            };
            rightPanel.Children.Add(_capturePackBtn);

            DockPanel.SetDock(rightPanel, Dock.Right);
            dock.Children.Add(rightPanel);

            StackPanel leftPanel = new StackPanel();
            leftPanel.Orientation = Orientation.Horizontal;
            leftPanel.VerticalAlignment = VerticalAlignment.Center;

            _captureStatusDot = new Ellipse();
            _captureStatusDot.Width = 7;
            _captureStatusDot.Height = 7;
            _captureStatusDot.VerticalAlignment = VerticalAlignment.Center;
            _captureStatusDot.Margin = new Thickness(0, 0, 7, 0);
            leftPanel.Children.Add(_captureStatusDot);

            _captureStatusLabel = new TextBlock();
            _captureStatusLabel.FontSize = 12.5;
            _captureStatusLabel.FontWeight = FontWeights.SemiBold;
            _captureStatusLabel.VerticalAlignment = VerticalAlignment.Center;
            leftPanel.Children.Add(_captureStatusLabel);

            _captureSepDot = new TextBlock();
            _captureSepDot.Text = " · ";
            _captureSepDot.FontSize = 12.5;
            _captureSepDot.VerticalAlignment = VerticalAlignment.Center;
            leftPanel.Children.Add(_captureSepDot);

            _captureStatsText = new TextBlock();
            _captureStatsText.FontSize = 12.5;
            _captureStatsText.VerticalAlignment = VerticalAlignment.Center;
            _captureStatsText.TextTrimming = TextTrimming.CharacterEllipsis;
            leftPanel.Children.Add(_captureStatsText);

            dock.Children.Add(leftPanel);
            bar.Child = dock;
            return bar;
        }

        private void SyncCaptureStatsBarLayout()
        {
            if (_captureBarBorder == null) return;
            ManagedAppState activeChat;
            bool show = _manager.ShouldShowActiveCaptureBar(out activeChat);
            if (!show || activeChat == null || activeChat.Config == null)
            {
                _captureBarBorder.Visibility = Visibility.Collapsed;
                if (_captureStatsTimer != null && _captureStatsTimer.IsEnabled)
                    _captureStatsTimer.Stop();
                _captureBarAppId = null;
                _lastCaptureSnap = null;
                return;
            }

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            double dpi = NativeMethods.GetDpiScaleForWindow(hwnd);
            if (dpi <= 0.01) dpi = 1.0;

            RectPx content = _manager.GetContentAreaClientRectPx();
            int barPx = _manager.GetCaptureBarHeightPxForActive(dpi);
            if (barPx <= 0 || content.Height <= barPx + 40)
            {
                _captureBarBorder.Visibility = Visibility.Collapsed;
                if (_captureStatsTimer != null && _captureStatsTimer.IsEnabled)
                    _captureStatsTimer.Stop();
                return;
            }

            double barW = Math.Max(40.0, content.Width / dpi);
            Canvas.SetLeft(_captureBarBorder, content.Left / dpi);
            Canvas.SetTop(_captureBarBorder, content.Top / dpi);
            _captureBarBorder.Width = barW;
            _captureBarBorder.Height = barPx / dpi;

            bool isDark = _palette.IsDark;
            _captureBarBorder.Background = UiPalette.Brush(isDark ? "#181A20" : "#F1F5F9");
            _captureBarBorder.BorderBrush = UiPalette.Brush(isDark ? "#2A3040" : "#CBD5E1");
            Brush inkBrush = UiPalette.Brush(isDark ? "#E8EDF5" : "#0F172A");
            Brush mutedBrush = UiPalette.Brush(isDark ? "#94A3B8" : "#475569");
            if (_captureStatsText != null) _captureStatsText.Foreground = inkBrush;
            if (_captureSepDot != null) _captureSepDot.Foreground = mutedBrush;
            if (_capturePeriodText != null)
            {
                _capturePeriodText.Foreground = mutedBrush;
                _capturePeriodText.Visibility = barW < 680.0 ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_capturePackBtn != null)
            {
                Brush btnBg = UiPalette.Brush(isDark ? "#242B3B" : "#E2E8F0");
                Brush btnHover = UiPalette.Brush(isDark ? "#303A50" : "#CBD5E1");
                Brush btnPressed = UiPalette.Brush(isDark ? "#1E2533" : "#B8C4D4");
                Brush btnBorder = UiPalette.Brush(isDark ? "#38445E" : "#94A3B8");
                Brush btnFg = UiPalette.Brush(isDark ? "#E2E8F0" : "#0F172A");
                _capturePackBtn.Background = btnBg;
                _capturePackBtn.BorderBrush = btnBorder;
                _capturePackBtn.Foreground = btnFg;
                _capturePackBtn.Template = UiFactory.PillButtonTemplate(6, btnHover, btnPressed, btnBorder, true);
                _capturePackBtn.ToolTip = L.T("collector.bar_pack_tip");
                if (_captureImeBtn != null)
                {
                    _captureImeBtn.Background = btnBg;
                    _captureImeBtn.BorderBrush = btnBorder;
                    _captureImeBtn.Foreground = btnFg;
                    _captureImeBtn.Template = UiFactory.PillButtonTemplate(6, btnHover, btnPressed, btnBorder, true);
                    _captureImeBtn.Content = L.T("imebar.bar_btn");
                    _captureImeBtn.ToolTip = L.T("imebar.bar_btn_tip");
                }
            }

            _captureBarBorder.Visibility = Visibility.Visible;

            if (!string.Equals(_captureBarAppId, activeChat.Config.Id, StringComparison.OrdinalIgnoreCase))
            {
                _captureBarAppId = activeChat.Config.Id;
                _lastCaptureSnap = null;
                if (_captureStatusDot != null) _captureStatusDot.Fill = UiPalette.Brush("#F59E0B");
                if (_captureStatusLabel != null)
                {
                    _captureStatusLabel.Text = L.T("collector.bar_waiting");
                    _captureStatusLabel.Foreground = UiPalette.Brush("#F59E0B");
                }
                if (_captureStatsText != null)
                    _captureStatsText.Text = L.F("collector.bar_stats_fmt", 0, 0, 0);
                if (_capturePeriodText != null)
                    _capturePeriodText.Text = string.Empty;
                if (_capturePackBtn != null)
                {
                    _capturePackBtn.IsEnabled = true;
                    _capturePackBtn.Content = L.T("collector.bar_pack_now");
                }
                RequestCaptureStatsRefresh(_captureBarAppId);
            }
            else if (_lastCaptureSnap != null)
            {
                ApplyCaptureStatsSnapshot(_lastCaptureSnap);
            }

            if (_captureStatsTimer != null && !_captureStatsTimer.IsEnabled)
                _captureStatsTimer.Start();
        }

        private void RequestCaptureStatsRefresh(string appId)
        {
            if (string.IsNullOrEmpty(appId) || _manager.ChatCollector == null) return;
            int token = ++_captureStatsToken;
            string capAppId = appId;
            ChatWindowCollector col = _manager.ChatCollector;
            System.Threading.Tasks.Task.Factory.StartNew(delegate()
            {
                ChatCaptureStatsSnapshot snap = null;
                try
                {
                    snap = col.GetCaptureStatsSnapshot(capAppId);
                }
                catch { }
                if (snap == null) return;
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    if (_exiting || token != _captureStatsToken) return;
                    if (!string.Equals(_captureBarAppId, capAppId, StringComparison.OrdinalIgnoreCase)) return;
                    ApplyCaptureStatsSnapshot(snap);
                }));
            });
        }

        private void ApplyCaptureStatsSnapshot(ChatCaptureStatsSnapshot snap)
        {
            if (snap == null || _captureBarBorder == null) return;
            _lastCaptureSnap = snap;

            string dotHex;
            string statusText;
            if (!snap.HasTargetGroup)
            {
                dotHex = "#F59E0B";
                statusText = L.T("collector.bar_no_target");
            }
            else if (snap.HasError || snap.ConnectionState == WeChatDecryptConnectionState.MissingKeys)
            {
                dotHex = "#EF4444";
                statusText = L.T("collector.bar_error");
            }
            else if (snap.ConnectionState == WeChatDecryptConnectionState.Connected)
            {
                dotHex = "#22C55E";
                statusText = L.T("collector.bar_collecting");
            }
            else if (snap.ConnectionState == WeChatDecryptConnectionState.Connecting)
            {
                dotHex = "#F59E0B";
                statusText = L.T("collector.bar_connecting");
            }
            else
            {
                dotHex = "#F59E0B";
                statusText = L.T("collector.bar_waiting");
            }

            Brush statusBrush = UiPalette.Brush(dotHex);
            if (_captureStatusDot != null) _captureStatusDot.Fill = statusBrush;
            if (_captureStatusLabel != null)
            {
                _captureStatusLabel.Text = statusText;
                _captureStatusLabel.Foreground = statusBrush;
                string tip = snap.HasError ? snap.ErrorMessage : snap.ConnectionMessage;
                _captureStatusLabel.ToolTip = string.IsNullOrEmpty(tip) ? null : tip;
            }
            if (_captureStatsText != null)
            {
                _captureStatsText.Text = L.F("collector.bar_stats_fmt", snap.MessageCount, snap.ImageCount, snap.FileCount);
            }
            if (_capturePeriodText != null)
            {
                string sinceStr = snap.PeriodStartLocal.ToString("HH:mm");
                if (snap.NextPackLocal.HasValue)
                    _capturePeriodText.Text = L.F("collector.bar_since_next_fmt", sinceStr, snap.NextPackLocal.Value.ToString("HH:mm"));
                else
                    _capturePeriodText.Text = L.F("collector.bar_since_fmt", sinceStr);
            }
            if (_capturePackBtn != null)
            {
                _capturePackBtn.IsEnabled = !snap.IsPacking;
                _capturePackBtn.Content = snap.IsPacking ? L.T("collector.bar_packing") : L.T("collector.bar_pack_now");
                _capturePackBtn.ToolTip = L.T("collector.bar_pack_tip");
            }
        }

        private void SyncSplitChromeOverlays()
        {
            if (_splitDivider == null || _emptyLeftHolder == null || _emptyRightHolder == null) return;
            if (!_manager.IsSplitScreen)
            {
                _splitDivider.Visibility = Visibility.Collapsed;
                _emptyLeftHolder.Visibility = Visibility.Collapsed;
                _emptyRightHolder.Visibility = Visibility.Collapsed;
                if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
                return;
            }

            if (_vacantPanel != null) _vacantPanel.Visibility = Visibility.Collapsed;

            SplitLayoutPx splitPx;
            if (!_manager.GetSplitLayoutClientPx(out splitPx))
            {
                _splitDivider.Visibility = Visibility.Collapsed;
                _emptyLeftHolder.Visibility = Visibility.Collapsed;
                _emptyRightHolder.Visibility = Visibility.Collapsed;
                if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
                return;
            }

            double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
            if (dpi <= 0.01) dpi = 1.0;

            double divLeftDip = Math.Floor(splitPx.DividerRect.Left / dpi);
            double divRightDip = Math.Ceiling(splitPx.DividerRect.Right / dpi);
            double divTopDip = Math.Floor(splitPx.DividerRect.Top / dpi);
            double divBottomDip = Math.Ceiling(splitPx.DividerRect.Bottom / dpi);

            Canvas.SetLeft(_splitDivider, divLeftDip);
            Canvas.SetTop(_splitDivider, divTopDip);
            _splitDivider.Width = Math.Max(6.0, divRightDip - divLeftDip);
            _splitDivider.Height = Math.Max(20.0, divBottomDip - divTopDip);
            _splitDivider.Background = _palette.IsDark ? UiPalette.Brush("#181A20") : UiPalette.Brush("#E2E8F0");
            if (_splitDividerHairline != null)
                _splitDividerHairline.Background = _palette.IsDark ? UiPalette.Brush("#2A2F3D") : UiPalette.Brush("#CBD5E1");
            _splitDivider.Visibility = Visibility.Visible;

            bool leftEmpty = string.IsNullOrEmpty(_manager.SplitLeftAppId) || _manager.GetAppState(_manager.SplitLeftAppId) == null;
            bool rightEmpty = string.IsNullOrEmpty(_manager.SplitRightAppId) || _manager.GetAppState(_manager.SplitRightAppId) == null;

            if (leftEmpty)
            {
                double llDip = Math.Floor(splitPx.LeftRect.Left / dpi);
                double lrDip = Math.Ceiling(splitPx.LeftRect.Right / dpi);
                double ltDip = Math.Floor(splitPx.LeftRect.Top / dpi);
                double lbDip = Math.Ceiling(splitPx.LeftRect.Bottom / dpi);
                Canvas.SetLeft(_emptyLeftHolder, llDip);
                Canvas.SetTop(_emptyLeftHolder, ltDip);
                _emptyLeftHolder.Width = Math.Max(40.0, lrDip - llDip);
                _emptyLeftHolder.Height = Math.Max(20.0, lbDip - ltDip);
                _emptyLeftHolder.Visibility = Visibility.Visible;
            }
            else _emptyLeftHolder.Visibility = Visibility.Collapsed;

            if (rightEmpty)
            {
                double rlDip = Math.Floor(splitPx.RightRect.Left / dpi);
                double rrDip = Math.Ceiling(splitPx.RightRect.Right / dpi);
                double rtDip = Math.Floor(splitPx.RightRect.Top / dpi);
                double rbDip = Math.Ceiling(splitPx.RightRect.Bottom / dpi);
                Canvas.SetLeft(_emptyRightHolder, rlDip);
                Canvas.SetTop(_emptyRightHolder, rtDip);
                _emptyRightHolder.Width = Math.Max(40.0, rrDip - rlDip);
                _emptyRightHolder.Height = Math.Max(20.0, rbDip - rtDip);
                _emptyRightHolder.Visibility = Visibility.Visible;
            }
            else _emptyRightHolder.Visibility = Visibility.Collapsed;

            SyncSplitSwapOverlayVisibilityAndPos();
        }

        private void SyncSplitSwapOverlayVisibilityAndPos()
        {
            bool shouldShow = _manager.IsSplitScreen &&
                              IsVisible &&
                              WindowState != WindowState.Minimized &&
                              !_isAnyModalOpen &&
                              !_exiting;
            if (!shouldShow)
            {
                if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
                return;
            }

            SplitLayoutPx screenSplit;
            if (!_manager.GetSplitLayoutScreenPx(out screenSplit))
            {
                if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
                return;
            }

            double dpi = NativeMethods.GetDpiScaleForWindow(new WindowInteropHelper(this).Handle);
            if (dpi <= 0.01) dpi = 1.0;

            if (_splitSwapOverlay == null)
            {
                _splitSwapOverlay = new SplitSwapOverlayWindow(
                    this,
                    _palette,
                    delegate()
                    {
                        _manager.SwapSplitPanes();
                        SyncSplitChromeOverlays();
                    },
                    ShowSplitSwapContextMenu);
            }

            _splitSwapOverlay.UpdatePosition(screenSplit.DividerRect, dpi);
            _splitSwapOverlay.SetOverlayVisible(true);
        }

        private void ShowSplitSwapContextMenu(NativeMethods.POINT screenPtPx)
        {
            List<ContextMenuEntry> items = new List<ContextMenuEntry>();
            items.Add(ContextMenuEntry.Item(
                L.T("split.replace_left"),
                VectorIcons.SplitLeftIcon(_palette.RailIcon, 14),
                false,
                false,
                delegate() { OpenSplitPicker(true); }));
            items.Add(ContextMenuEntry.Item(
                L.T("split.replace_right"),
                VectorIcons.SplitRightIcon(_palette.RailIcon, 14),
                false,
                false,
                delegate() { OpenSplitPicker(false); }));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item(
                L.T("split.reset_ratio"),
                VectorIcons.SwapHorizontalIcon(_palette.RailIcon, 14),
                false,
                false,
                delegate()
                {
                    _manager.SetSplitRatio(0.5, true);
                    SyncSplitChromeOverlays();
                }));
            if (_manager.HasActiveEphemeralSplit)
            {
                items.Add(ContextMenuEntry.Item(
                    L.T("split.close_ephemeral"),
                    VectorIcons.CloseIcon(_palette.Accent),
                    false,
                    false,
                    delegate() { _manager.CloseEphemeralSplitPane(); }));
            }
            items.Add(ContextMenuEntry.Item(
                L.T("split.exit_split"),
                VectorIcons.CloseIcon(_palette.Danger),
                true,
                false,
                delegate() { _manager.ExitSplitScreenPublic(); }));

            FloatingContextMenu menu = new FloatingContextMenu(items, _palette, new Point(screenPtPx.X, screenPtPx.Y));
            _isContextMenuOpen = true;
            menu.Closed += delegate(object s, EventArgs e)
            {
                _isContextMenuOpen = false;
                if (_manager.IsImmersiveFullscreen) { _hoverRailHideTimer.Stop(); _hoverRailHideTimer.Start(); }
            };
            menu.Show();
        }

        private void MinimizeHostWindow()
        {
            CloseSplitPopover();
            if (_drawerPopup != null)
            {
                _drawerPopup.SafeClose();
                _drawerPopup = null;
            }
            if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
            WindowState = WindowState.Minimized;
        }

        private void OnLayoutConfigChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate() { RebuildVisuals(); }));
        }

        private void OnBackdropSettingChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate() { ApplyGlassBackdropNow(); }));
        }

        private void OnHostRestoreRequested()
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!IsVisible)
                {
                    Show();
                    ShowInTaskbar = true;
                }
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
                Activate();
                try
                {
                    IntPtr h = new WindowInteropHelper(this).Handle;
                    if (h != IntPtr.Zero) NativeMethods.SetForegroundWindow(h);
                }
                catch { }
                SyncSplitSwapOverlayVisibilityAndPos();
            }));
        }

        private void OnLanguageChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate() { RebuildVisuals(); }));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NCCALCSIZE_PARAMS
        {
            public NativeMethods.RECT rgrc0;
            public NativeMethods.RECT rgrc1;
            public NativeMethods.RECT rgrc2;
            public IntPtr lppos;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            uint umsg = (uint)msg;

            if (_exitMessageId != 0 && umsg == _exitMessageId)
            {
                Logger.Info("Received graceful exit broadcast; detaching embedded windows.");
                _closeAllOnExit = false;
                _exiting = true;
                Dispatcher.BeginInvoke(new Action(delegate() { Close(); }));
                handled = true;
                return IntPtr.Zero;
            }

            if (_wakeMessageId != 0 && umsg == _wakeMessageId)
            {
                _manager.RestoreHostToFront();
                handled = true;
                return IntPtr.Zero;
            }

            if (_taskbarCreatedMsg != 0 && umsg == _taskbarCreatedMsg)
            {
                if (_trayIcon != null) _trayIcon.Recreate();
                _manager.ConsolidateTrayIconsNow();
                return IntPtr.Zero;
            }

            if (umsg == ShellTrayIcon.WM_TRAY_CALLBACK)
            {
                HandleTrayCallback(wParam, lParam);
                handled = true;
                return IntPtr.Zero;
            }

            if (umsg == NativeMethods.WM_ERASEBKGND)
            {
                if (!_manager.Config.EnableBackdropBlur)
                {
                    IntPtr hdc = wParam;
                    NativeMethods.RECT cr;
                    if (hdc != IntPtr.Zero && NativeMethods.GetClientRect(hwnd, out cr))
                    {
                        uint col = _palette.IsDark ? 0x00181514u : 0x00FBF4F0u;
                        IntPtr brush = NativeMethods.CreateSolidBrush(col);
                        NativeMethods.FillRect(hdc, ref cr, brush);
                        NativeMethods.DeleteObject(brush);
                    }
                }
                handled = true;
                return new IntPtr(1);
            }

            if (umsg == NativeMethods.WM_NCCALCSIZE && wParam != IntPtr.Zero)
            {
                if (NativeMethods.IsZoomed(hwnd))
                {
                    IntPtr mon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                    NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
                    if (NativeMethods.GetMonitorInfo(mon, ref mi))
                    {
                        NCCALCSIZE_PARAMS p = (NCCALCSIZE_PARAMS)Marshal.PtrToStructure(lParam, typeof(NCCALCSIZE_PARAMS));
                        // Clamp only if overflowing rcWork; never shrink inward (prevents white/DWM top & bottom seams)
                        if (p.rgrc0.Left < mi.rcWork.Left) p.rgrc0.Left = mi.rcWork.Left;
                        if (p.rgrc0.Top < mi.rcWork.Top) p.rgrc0.Top = mi.rcWork.Top;
                        if (p.rgrc0.Right > mi.rcWork.Right) p.rgrc0.Right = mi.rcWork.Right;
                        if (p.rgrc0.Bottom > mi.rcWork.Bottom) p.rgrc0.Bottom = mi.rcWork.Bottom;
                        Marshal.StructureToPtr(p, lParam, false);
                    }
                }
                handled = true;
                return IntPtr.Zero;
            }

            if (umsg == NativeMethods.WM_GETMINMAXINFO)
            {
                NativeMethods.MINMAXINFO mmi = (NativeMethods.MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MINMAXINFO));
                IntPtr mon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
                if (NativeMethods.GetMonitorInfo(mon, ref mi))
                {
                    mmi.ptMaxPosition.X = mi.rcWork.Left - mi.rcMonitor.Left;
                    mmi.ptMaxPosition.Y = mi.rcWork.Top - mi.rcMonitor.Top;
                    mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                    mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                }
                double scale = NativeMethods.GetDpiScaleForWindow(hwnd);
                mmi.ptMinTrackSize.X = (int)Math.Round(780 * scale);
                mmi.ptMinTrackSize.Y = (int)Math.Round(540 * scale);
                Marshal.StructureToPtr(mmi, lParam, false);
                handled = true;
                return IntPtr.Zero;
            }

            if (umsg == NativeMethods.WM_NCHITTEST && !NativeMethods.IsZoomed(hwnd))
            {
                int sx = (short)(lParam.ToInt64() & 0xFFFF);
                int sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                NativeMethods.POINT pt = new NativeMethods.POINT { X = sx, Y = sy };
                NativeMethods.ScreenToClient(hwnd, ref pt);
                NativeMethods.RECT cr;
                if (NativeMethods.GetClientRect(hwnd, out cr))
                {
                    double scale = NativeMethods.GetDpiScaleForWindow(hwnd);
                    int b = (int)Math.Round(6 * scale);
                    int c = (int)Math.Round(12 * scale);
                    bool left = pt.X < b;
                    bool right = pt.X >= cr.Right - b;
                    bool top = pt.Y < b;
                    bool bottom = pt.Y >= cr.Bottom - b;

                    int hit = 0;
                    if (left && pt.Y < c) hit = NativeMethods.HTTOPLEFT;
                    else if (left && pt.Y >= cr.Bottom - c) hit = NativeMethods.HTBOTTOMLEFT;
                    else if (right && pt.Y < c) hit = NativeMethods.HTTOPRIGHT;
                    else if (right && pt.Y >= cr.Bottom - c) hit = NativeMethods.HTBOTTOMRIGHT;
                    else if (left) hit = NativeMethods.HTLEFT;
                    else if (right) hit = NativeMethods.HTRIGHT;
                    else if (top) hit = NativeMethods.HTTOP;
                    else if (bottom) hit = NativeMethods.HTBOTTOM;

                    if (hit != 0)
                    {
                        handled = true;
                        return new IntPtr(hit);
                    }
                }
            }

            if (umsg == NativeMethods.WM_ENTERSIZEMOVE)
            {
                _manager.SetHostResizing(true);
            }
            else if (umsg == NativeMethods.WM_EXITSIZEMOVE)
            {
                _manager.SetHostResizing(false);
            }
            else if (umsg == NativeMethods.WM_SIZE)
            {
                int sizeType = wParam.ToInt32();
                if (sizeType != 1) // SIZE_MINIMIZED
                {
                    bool isDraggingResize = _manager.IsHostResizing;
                    UpdateWindowChromeBorder();
                    ScheduleGlassRefresh();
                    _manager.LayoutEmbeddedPanes(isDraggingResize);
                    SyncCaptureStatsBarLayout();
                    if (sizeType == 2 || !isDraggingResize) // SIZE_MAXIMIZED or settled resize
                    {
                        SyncSplitChromeOverlays();
                        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate()
                        {
                            UpdateWindowChromeBorder();
                            _manager.ForceMaximizeRefit();
                            SyncSplitChromeOverlays();
                            SyncCaptureStatsBarLayout();
                        }));
                    }
                    if (!NativeMethods.IsZoomed(hwnd) && _manager.IsImmersiveFullscreen)
                    {
                        // User restored window externally
                        _manager.SetImmersiveFullscreen(false);
                    }
                }
            }
            else if (umsg == NativeMethods.WM_MOVE)
            {
                _manager.HandleHostMoved();
                SyncSplitSwapOverlayVisibilityAndPos();
            }
            else if (umsg == NativeMethods.WM_ACTIVATE)
            {
                if ((wParam.ToInt32() & 0xFFFF) != 0)
                {
                    if (_isAnyModalOpen)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate()
                        {
                            BringActiveModalToFront();
                        }));
                    }
                    else
                    {
                        ScheduleGlassRefresh();
                        Dispatcher.BeginInvoke(new Action(delegate()
                        {
                            if (!_manager.HasActiveChildKeyboardFocus())
                                _manager.FocusActiveChild();
                            _manager.HandleHostMoved();
                            _manager.NotifyHostForegroundActivated();
                        }));
                    }
                }
            }
            else if (umsg == NativeMethods.WM_DWMCOMPOSITIONCHANGED)
            {
                ScheduleGlassRefresh();
            }
            else if (umsg == NativeMethods.WM_DPICHANGED)
            {
                _manager.SetHostResizing(false);
                SyncCaptureStatsBarLayout();
            }
            else if (umsg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                string act = _hotkeys.ResolveAction(id);
                if (!string.IsNullOrEmpty(act))
                {
                    handled = true;
                    if (act == HotkeyManager.ActToggleWindow)
                    {
                        if (IsVisible && WindowState != WindowState.Minimized && IsActive)
                        {
                            Hide();
                            ShowInTaskbar = false;
                        }
                        else
                        {
                            Show();
                            ShowInTaskbar = true;
                            _manager.RestoreHostToFront();
                        }
                    }
                    else if (act == HotkeyManager.ActPrevApp || act == HotkeyManager.ActPrevAppAlt)
                    {
                        CycleApp(-1);
                    }
                    else if (act == HotkeyManager.ActNextApp || act == HotkeyManager.ActNextAppAlt)
                    {
                        CycleApp(1);
                    }
                    else if (act == HotkeyManager.ActToggleSidebar)
                    {
                        _manager.ToggleCollapse();
                    }
                    else if (act == HotkeyManager.ActOpenSettings)
                    {
                        OpenSettingsDialog();
                    }
                    else if (act == HotkeyManager.ActJumpUnread)
                    {
                        _manager.RestoreHostToFront();
                        _manager.JumpToNextAlertApp();
                    }
                    else if (act == HotkeyManager.ActToggleFloatingIme)
                    {
                        ToggleFloatingImeBar();
                    }
                }
            }

            return IntPtr.Zero;
        }

        private void InitShellTray(IntPtr hwnd)
        {
            _trayIcon = new ShellTrayIcon();
            string exePath = string.Empty;
            try { exePath = Process.GetCurrentProcess().MainModule.FileName; } catch { }
            _trayIcon.Add(hwnd, exePath, _manager.BuildTrayFallbackTip());
        }

        private void HandleTrayCallback(IntPtr wParam, IntPtr lParam)
        {
            long lp = lParam.ToInt64();
            uint loMsg = (uint)(lp & 0xFFFF);
            uint hiUid = (uint)((lp >> 16) & 0xFFFF);

            if (_trayIcon != null && _trayIcon.IsV4)
            {
                if (hiUid != ShellTrayIcon.TRAY_UID && !(hiUid == 0 && (uint)wParam.ToInt64() == ShellTrayIcon.TRAY_UID))
                    return;
            }
            else
            {
                if ((uint)wParam.ToInt64() != ShellTrayIcon.TRAY_UID) return;
                loMsg = (uint)(lp & 0xFFFFFFFF);
            }

            if (loMsg == NativeMethods.NIN_POPUPOPEN)
            {
                _trayHoverHideTimer.Stop();
                ShowTrayHoverCard();
            }
            else if (loMsg == NativeMethods.NIN_POPUPCLOSE)
            {
                _trayHoverHideTimer.Stop();
                _trayHoverHideTimer.Start();
            }
            else if (loMsg == NativeMethods.NIN_SELECT || loMsg == NativeMethods.NIN_KEYSELECT ||
                     loMsg == NativeMethods.WM_LBUTTONUP || loMsg == NativeMethods.WM_LBUTTONDBLCLK)
            {
                CloseTrayHoverCard();
                _manager.RestoreHostToFront();
            }
            else if (loMsg == NativeMethods.WM_RBUTTONUP || loMsg == NativeMethods.WM_CONTEXTMENU)
            {
                CloseTrayHoverCard();
                ShowFloatingTrayMenu();
            }
        }

        private void ShowTrayHoverCard()
        {
            if (_trayHoverCard != null) return;
            List<TrayAppItemView> items = _manager.BuildTrayAppItems();
            _trayHoverCard = new TrayHoverCard(
                items,
                _palette,
                delegate(string appId)
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    _manager.RestoreHostToFront();
                    _manager.SwitchToApp(appId);
                },
                delegate(string appId)
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    ManagedAppState st = _manager.GetAppState(appId);
                    if (st != null && !st.Config.IsWebView && !st.IsRunning)
                    {
                        _manager.RestoreHostToFront();
                        _manager.SwitchToApp(appId);
                    }
                    else
                    {
                        _manager.RestartApp(appId);
                    }
                },
                delegate(string appId)
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    _manager.QuitApp(appId);
                },
                delegate(string appId, Point pt)
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    ManagedAppState st = _manager.GetAppState(appId);
                    if (st == null) return;
                    if (!st.Config.IsWebView && _manager.HasNativeTrayMenu(appId))
                    {
                        bool ok = _manager.TriggerEmbeddedAppNativeTrayMenu(
                            appId,
                            new NativeMethods.POINT { X = (int)Math.Round(pt.X), Y = (int)Math.Round(pt.Y) });
                        if (!ok) ShowFloatingAppMenu(st, pt);
                    }
                    else
                    {
                        ShowFloatingAppMenu(st, pt);
                    }
                },
                delegate(string appId, Point pt)
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    ManagedAppState st = _manager.GetAppState(appId);
                    if (st != null) ShowFloatingAppMenu(st, pt);
                },
                delegate()
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    _manager.RestoreHostToFront();
                },
                delegate()
                {
                    _hoverTrayCard = false;
                    CloseTrayHoverCard();
                    _manager.RestoreHostToFront();
                    OpenSettingsDialog();
                });
            _trayHoverCard.HoverChanged += delegate(bool inside)
            {
                _hoverTrayCard = inside;
                if (inside) _trayHoverHideTimer.Stop();
                else { _trayHoverHideTimer.Stop(); _trayHoverHideTimer.Start(); }
            };

            RectPx anchorPx;
            if (_trayIcon != null && _trayIcon.TryGetIconRect(out anchorPx))
                _trayHoverCard.PositionNearAnchorPx(anchorPx);
            else
            {
                NativeMethods.POINT cp;
                if (NativeMethods.GetCursorPos(out cp))
                    _trayHoverCard.PositionNearAnchorPx(new RectPx(cp.X - 12, cp.Y - 12, cp.X + 12, cp.Y + 12));
            }
            _trayHoverCard.Show();
        }

        private void CloseTrayHoverCard()
        {
            if (_trayHoverCard != null)
            {
                TrayHoverCard c = _trayHoverCard;
                _trayHoverCard = null;
                c.SafeClose();
            }
        }

        private void ShowFloatingTrayMenu()
        {
            NativeMethods.POINT cp;
            Point pt = NativeMethods.GetCursorPos(out cp) ? new Point(cp.X, cp.Y) : new Point(0, 0);

            List<ContextMenuEntry> items = new List<ContextMenuEntry>();
            items.Add(ContextMenuEntry.Header(L.T("app.name") + " v" + ConfigStore.AppVersion, ConfigStore.DeveloperName));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item(L.T("tray.show_main"), VectorIcons.MenuWindowIcon(_palette.RailIcon), false, delegate()
            {
                Show();
                ShowInTaskbar = true;
                _manager.RestoreHostToFront();
            }));
            items.Add(ContextMenuEntry.Item(
                (_manager.Config.DoNotDisturb ? "✓ " : "") + L.T("tray.dnd"),
                VectorIcons.BellIcon(_manager.Config.DoNotDisturb, _manager.Config.DoNotDisturb ? _palette.Indicator : _palette.RailIcon, 14),
                false,
                delegate() { _manager.SetDoNotDisturb(!_manager.Config.DoNotDisturb); }));
            if (_manager.Config.SplitPresets != null && _manager.Config.SplitPresets.Count > 0)
            {
                items.Add(ContextMenuEntry.Divider());
                for (int i = 0; i < Math.Min(4, _manager.Config.SplitPresets.Count); i++)
                {
                    SplitPresetConfig pr = _manager.Config.SplitPresets[i];
                    SplitPresetConfig cap = pr;
                    items.Add(ContextMenuEntry.Item(pr.Name, VectorIcons.SplitIcon(_palette, false), false, delegate()
                    {
                        Show();
                        ShowInTaskbar = true;
                        _manager.RestoreHostToFront();
                        _manager.ApplySplitPreset(cap);
                    }));
                }
            }
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item(L.T("tray.settings"), VectorIcons.SettingsGearIcon(_palette.RailIcon), false, delegate() { OpenSettingsDialog(); }));
            items.Add(ContextMenuEntry.Item(L.T("tray.check_update"), VectorIcons.UpdateArrowIcon(_palette.RailIcon, 14), false, delegate() { OpenUpdateDialog(null); }));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item(L.T("tray.exit_full"), VectorIcons.CloseIcon(_palette.Danger), true, delegate()
            {
                _closeAllOnExit = false;
                _exiting = true;
                Close();
            }));

            FloatingContextMenu menu = new FloatingContextMenu(items, _palette, pt);
            menu.Show();
        }

        public void ForceReleaseOnCrash()
        {
            try { _manager.ReleaseAllWindows(); } catch { }
            try { TrayConsolidator.RestoreAll(); } catch { }
            try { if (_trayIcon != null) _trayIcon.Dispose(); } catch { }
        }

        private void SaveHostBounds()
        {
            try
            {
                if (WindowState == WindowState.Normal)
                {
                    _manager.Config.HostLeft = (int)Math.Round(Left);
                    _manager.Config.HostTop = (int)Math.Round(Top);
                    _manager.Config.HostWidth = (int)Math.Round(Width);
                    _manager.Config.HostHeight = (int)Math.Round(Height);
                    _manager.Config.HostMaximized = false;
                    ConfigStore.Save(_manager.Config);
                }
            }
            catch { }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_exiting)
            {
                // Item 11: Clicking X minimizes to system tray instead of exiting process
                e.Cancel = true;
                SaveHostBounds();
                CloseSplitPopover();
                if (_drawerPopup != null) { _drawerPopup.SafeClose(); _drawerPopup = null; }
                if (_splitSwapOverlay != null) _splitSwapOverlay.SetOverlayVisible(false);
                Hide();
                ShowInTaskbar = false;
                return;
            }

            SaveHostBounds();
            _acrylicRestoreTimer.Stop();
            if (_glassRefreshTimer != null) _glassRefreshTimer.Stop();
            if (_dragHoverSwitchTimer != null) _dragHoverSwitchTimer.Stop();
            if (_captureStatsTimer != null) _captureStatsTimer.Stop();
            _splitPopoverHideTimer.Stop();
            _trayHoverHideTimer.Stop();
            _hoverRailHideTimer.Stop();
            CloseSplitPopover();
            CloseTrayHoverCard();
            HideHoverRail();
            HideEdgeTrigger();
            if (_radialMenu != null) { try { _radialMenu.SafeClose(); } catch { } }
            if (_splitSwapOverlay != null) { try { _splitSwapOverlay.SafeClose(); } catch { } }
            if (_slideOverlay != null) { try { _slideOverlay.SafeClose(); } catch { } }
            if (_activeSingleOverlay != null) { try { _activeSingleOverlay.SafeClose(); } catch { } }
            if (_floatingImeBar != null) { try { _floatingImeBar.Close(); } catch { } }
            L.LanguageChanged -= OnLanguageChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            UnregisterHotKeys(hwnd);

            if (_closeAllOnExit) _manager.CloseAllManagedApps();
            else _manager.ReleaseAllWindows();

            _manager.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            Application.Current.Shutdown();
        }
    }

    public class FullscreenEdgeTriggerWindow : Window
    {
        public FullscreenEdgeTriggerWindow(Window owner)
        {
            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = 6;

            Grid g = new Grid { Background = UiPalette.BrushA("#000000", 0.01), Cursor = Cursors.Hand };
            Border pill = new Border();
            pill.Width = 3.5;
            pill.Height = 64;
            pill.CornerRadius = new CornerRadius(1.75);
            pill.Background = UiPalette.BrushA("#AABFFF", 0.72);
            pill.HorizontalAlignment = HorizontalAlignment.Left;
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.Margin = new Thickness(1, 0, 0, 0);
            g.Children.Add(pill);
            Content = g;
        }
    }

    public class FullscreenHoverRailWindow : Window
    {
        private readonly WindowDockManager _manager;
        private readonly Action _onSettings;
        private readonly Action _onAdd;
        private readonly Action<ManagedAppState, Point> _onAppMenu;
        private readonly Action<FrameworkElement> _onSplitEnter;
        private readonly Action _onSplitLeave;
        private readonly Action<bool> _onDragChanged;
        private readonly Action<string> _onSwitchApp;
        private readonly Border _shell;
        private readonly StackPanel _appsPanel;
        private readonly Dictionary<string, AppAvatarBadge> _hoverBadges = new Dictionary<string, AppAvatarBadge>(StringComparer.OrdinalIgnoreCase);
        private readonly Canvas _dragOverlay;
        private readonly Border _dragLine;
        private readonly Ellipse _activeRing;
        private double _lastActiveRingY = -1.0;
        private string _dragAppId;
        private int _dragStartIndex = -1;
        private int _dragTargetIndex = -1;
        private Point _dragStartPoint;
        private bool _isDragging;
        private Grid _dragSourceHost;
        private readonly Button _splitBtn;
        private readonly Button _dndBtn;
        private readonly Button _restoreBtn;
        private readonly Button _settingsBtn;
        private readonly Button _addBtn;

        public FullscreenHoverRailWindow(
            Window owner,
            WindowDockManager manager,
            UiPalette initialPalette,
            Action onSettings,
            Action onAdd,
            Action<ManagedAppState, Point> onAppMenu,
            Action<FrameworkElement> onSplitEnter,
            Action onSplitLeave,
            Action<bool> onDragChanged,
            Action<string> onSwitchApp)
        {
            _manager = manager;
            _onSettings = onSettings;
            _onAdd = onAdd;
            _onAppMenu = onAppMenu;
            _onSplitEnter = onSplitEnter;
            _onSplitLeave = onSplitLeave;
            _onDragChanged = onDragChanged;
            _onSwitchApp = onSwitchApp;

            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = 88;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            _shell = new Border();
            _shell.Margin = new Thickness(10, 10, 10, 10);
            _shell.CornerRadius = new CornerRadius(34);
            _shell.BorderThickness = new Thickness(1);
            _shell.Effect = initialPalette.CreateShadow();
            DialogStyles.ApplySidebarToolTipStyle(this, initialPalette, _manager.IsSidebarOnRight);
            ToolTipService.SetInitialShowDelay(this, 280);
            ToolTipService.SetBetweenShowDelay(this, 100);

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel mid = new StackPanel { Margin = new Thickness(0, 14, 0, 8) };
            Grid appsHost = new Grid();
            appsHost.ClipToBounds = false;
            _appsPanel = new StackPanel();
            _appsPanel.ClipToBounds = false;
            appsHost.Children.Add(_appsPanel);
            _dragOverlay = new Canvas { IsHitTestVisible = false };
            _dragLine = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = initialPalette.Indicator, Visibility = Visibility.Collapsed };
            _dragOverlay.Children.Add(_dragLine);
            _activeRing = new Ellipse { Width = 42, Height = 42, StrokeThickness = 2.4, Stroke = initialPalette.Indicator, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            _dragOverlay.Children.Add(_activeRing);
            appsHost.Children.Add(_dragOverlay);
            mid.Children.Add(appsHost);

            _addBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false, ToolTip = "添加应用" };
            _addBtn.Click += delegate(object s, RoutedEventArgs e) { if (_onAdd != null) _onAdd(); };
            mid.Children.Add(_addBtn);
            Grid.SetRow(mid, 0);
            root.Children.Add(mid);

            StackPanel bot = new StackPanel { Margin = new Thickness(0, 6, 0, 14) };
            _splitBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false, ToolTip = "并排显示" };
            _splitBtn.Click += delegate(object s, RoutedEventArgs e) { Hide(); _manager.ToggleSplitScreen(); };
            _splitBtn.MouseEnter += delegate(object s, MouseEventArgs e) { if (_onSplitEnter != null) _onSplitEnter(_splitBtn); };
            _splitBtn.MouseLeave += delegate(object s, MouseEventArgs e) { if (_onSplitLeave != null) _onSplitLeave(); };
            bot.Children.Add(_splitBtn);

            _dndBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false, ToolTip = L.T("sidebar.dnd_off_tip") };
            _dndBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.SetDoNotDisturb(!_manager.Config.DoNotDisturb); };
            bot.Children.Add(_dndBtn);

            _restoreBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false, ToolTip = "退出全屏" };
            _restoreBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.SetImmersiveFullscreen(false); };
            bot.Children.Add(_restoreBtn);

            _settingsBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 6, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false, ToolTip = "设置" };
            _settingsBtn.Click += delegate(object s, RoutedEventArgs e) { if (_onSettings != null) _onSettings(); };
            bot.Children.Add(_settingsBtn);

            Grid.SetRow(bot, 1);
            root.Children.Add(bot);

            _shell.Child = root;
            Content = _shell;
        }

        private void ResetDrag()
        {
            bool wasDragging = _isDragging;
            if (_dragSourceHost != null)
            {
                _dragSourceHost.Opacity = 1.0;
                _dragSourceHost = null;
            }
            if (_dragLine != null) _dragLine.Visibility = Visibility.Collapsed;
            _dragAppId = null;
            _dragStartIndex = -1;
            _dragTargetIndex = -1;
            _isDragging = false;
            if (wasDragging && _onDragChanged != null) _onDragChanged(false);
        }

        private int ComputeHoverDropIndex(Point posInPanel)
        {
            int count = _appsPanel.Children.Count;
            if (count <= 1) return 0;
            for (int i = 0; i < count; i++)
            {
                FrameworkElement child = _appsPanel.Children[i] as FrameworkElement;
                if (child == null) continue;
                Point tl = child.TranslatePoint(new Point(0, 0), _appsPanel);
                double midY = tl.Y + child.ActualHeight / 2.0;
                if (posInPanel.Y < midY) return i;
            }
            return count;
        }

        private void UpdateHoverDragLine(int dropBefore, UiPalette p)
        {
            if (_dragLine == null || _appsPanel.Children.Count == 0) return;
            double y = 0;
            if (dropBefore <= 0)
            {
                FrameworkElement first = _appsPanel.Children[0] as FrameworkElement;
                y = first != null ? first.TranslatePoint(new Point(0, 0), _appsPanel).Y : 0;
            }
            else if (dropBefore >= _appsPanel.Children.Count)
            {
                FrameworkElement last = _appsPanel.Children[_appsPanel.Children.Count - 1] as FrameworkElement;
                if (last != null) y = last.TranslatePoint(new Point(0, 0), _appsPanel).Y + last.ActualHeight;
            }
            else
            {
                FrameworkElement cur = _appsPanel.Children[dropBefore] as FrameworkElement;
                if (cur != null) y = cur.TranslatePoint(new Point(0, 0), _appsPanel).Y;
            }
            _dragLine.Width = 42;
            _dragLine.Background = p.Indicator;
            Canvas.SetLeft(_dragLine, 12);
            Canvas.SetTop(_dragLine, Math.Max(0, y - 1.5));
            _dragLine.Visibility = Visibility.Visible;
        }

        public void UpdateStatusesInPlace(WindowDockManager manager, UiPalette p)
        {
            List<ManagedAppState> apps = manager.Apps;
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null) continue;
                AppAvatarBadge badge;
                if (_hoverBadges.TryGetValue(st.Config.Id, out badge) && badge != null)
                {
                    bool isActive = (st.Config.Id == manager.ActiveAppId);
                    AppWorkStatus ws = st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle;
                    badge.UpdateState(st.IsRunning, ws, isActive, p, p.HoverRailBadgeStroke, true);
                    bool hoverAudioPlaying = false;
                    if (manager.BrowserMonitor != null)
                    {
                        BrowserAppMetrics bm = manager.BrowserMonitor.GetMetrics(st.Config.Id);
                        hoverAudioPlaying = st.IsRunning && bm.IsPlayingAudio;
                        badge.UpdateBrowserBadges(
                            bm.DownloadState,
                            bm.DownloadProgress,
                            manager.IsAppAutoDoNotDisturb(st.Config) ? 0 : bm.UnreadCount,
                            manager.Config.DoNotDisturb,
                            p.HoverRailBadgeStroke,
                            hoverAudioPlaying);
                    }
                    string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(ws) : string.Empty;
                    string tipSt = st.IsRestarting ? L.T("status.restarting") : (st.IsEmbedded ? L.T("status.embedded") : (st.Config.IsDetached ? L.T("status.detached") : L.T("status.unconnected")));
                    string tipName = (manager.ResolveEffectiveRole(st.Config, st.Hwnd) == WindowRole.Chat && !string.IsNullOrEmpty(st.Config.BoundTitle)) ? st.Config.BoundTitle : st.Config.Name;
                    string hoverTip = tipName + " · " + tipSt + (!string.IsNullOrEmpty(workLbl) ? (" · " + workLbl) : string.Empty);
                    if (hoverAudioPlaying)
                        hoverTip += " · " + L.T("status.playing_audio");
                    if (manager.IsAppAutoDoNotDisturb(st.Config))
                        hoverTip += " · " + L.T("toast.collector_dnd_tag");
                    badge.ToolTip = hoverTip;
                }
            }
            UpdateHoverDndButton(manager, p);
        }

        private void UpdateHoverDndButton(WindowDockManager manager, UiPalette p)
        {
            if (_dndBtn == null || manager == null || p == null) return;
            bool dndOn = manager.Config.DoNotDisturb;
            _dndBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _dndBtn.BorderBrush = dndOn ? p.Indicator : Brushes.Transparent;
            _dndBtn.BorderThickness = new Thickness(dndOn ? 1.5 : 0);
            _dndBtn.Background = dndOn ? p.RailHover : Brushes.Transparent;
            _dndBtn.ToolTip = dndOn ? L.T("sidebar.dnd_on_tip") : L.T("sidebar.dnd_off_tip");
            _dndBtn.Content = VectorIcons.BellIcon(dndOn, dndOn ? p.Indicator : p.RailIcon, 19);
        }

        private void UpdateHoverActiveRing(WindowDockManager manager, UiPalette p, bool animate)
        {
            if (_activeRing != null)
            {
                _activeRing.BeginAnimation(Canvas.TopProperty, null);
                _activeRing.Visibility = Visibility.Collapsed;
            }
        }

        public void Refresh(WindowDockManager manager, UiPalette p)
        {
            ResetDrag();
            _shell.Background = p.IsDark ? UiPalette.BrushA("#24262C", 0.92) : UiPalette.BrushA("#FFFFFF", 0.94);
            _shell.BorderBrush = p.DialogRimBrush;
            _shell.Effect = p.CreateShadow();
            DialogStyles.ApplySidebarToolTipStyle(this, p, manager.IsSidebarOnRight);

            _appsPanel.Children.Clear();
            _hoverBadges.Clear();
            List<ManagedAppState> visibleHoverApps = manager.GetVisibleSidebarApps();
            for (int i = 0; i < visibleHoverApps.Count; i++)
            {
                ManagedAppState st = visibleHoverApps[i];
                bool isActive = (st.Config.Id == manager.ActiveAppId);
                AppWorkStatus ws = st.IsRunning ? st.WorkStatus : AppWorkStatus.Idle;
                string workLbl = st.IsRunning ? AppStatusHelper.GetLabel(ws) : string.Empty;
                AppAvatarBadge host = new AppAvatarBadge(46, 42, 24, 10.5, 1.8, p.HoverRailBadgeStroke);
                host.UseExternalSelectionRing = false;
                host.Margin = new Thickness(0, 4, 0, 4);
                host.Cursor = Cursors.Hand;
                bool hostAudioPlaying = false;
                if (manager.BrowserMonitor != null)
                {
                    BrowserAppMetrics bm = manager.BrowserMonitor.GetMetrics(st.Config.Id);
                    hostAudioPlaying = st.IsRunning && bm.IsPlayingAudio;
                }
                string tipSt = st.IsRestarting ? L.T("status.restarting") : (st.IsEmbedded ? L.T("status.embedded") : (st.Config.IsDetached ? L.T("status.detached") : L.T("status.unconnected")));
                string tipName = (manager.ResolveEffectiveRole(st.Config, st.Hwnd) == WindowRole.Chat && !string.IsNullOrEmpty(st.Config.BoundTitle)) ? st.Config.BoundTitle : st.Config.Name;
                string hoverTip = tipName + " · " + tipSt + (!string.IsNullOrEmpty(workLbl) ? (" · " + workLbl) : string.Empty);
                if (hostAudioPlaying)
                    hoverTip += " · " + L.T("status.playing_audio");
                if (manager.IsAppAutoDoNotDisturb(st.Config))
                    hoverTip += " · " + L.T("toast.collector_dnd_tag");
                host.ToolTip = hoverTip;
                host.SetContent(st.IconSource, st.Config.IsWebView, st.Config.ShouldApplyGeminiWidescreen(), st.Config.Name, p);
                host.UpdateState(st.IsRunning, ws, isActive, p, p.HoverRailBadgeStroke, false);
                if (manager.BrowserMonitor != null)
                {
                    BrowserAppMetrics bm = manager.BrowserMonitor.GetMetrics(st.Config.Id);
                    host.UpdateBrowserBadges(
                        bm.DownloadState,
                        bm.DownloadProgress,
                        manager.IsAppAutoDoNotDisturb(st.Config) ? 0 : bm.UnreadCount,
                        manager.Config.DoNotDisturb,
                        p.HoverRailBadgeStroke,
                        hostAudioPlaying);
                }
                _hoverBadges[st.Config.Id] = host;
                ManagedAppState cap = st;
                int capIdx = i;
                UiPalette capPalette = p;
                host.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _dragAppId = cap.Config.Id;
                    _dragStartIndex = capIdx;
                    _dragTargetIndex = capIdx;
                    _dragStartPoint = e.GetPosition(_appsPanel);
                    _isDragging = false;
                    _dragSourceHost = host;
                    host.CaptureMouse();
                    e.Handled = true;
                };
                host.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (_dragAppId != cap.Config.Id || e.LeftButton != MouseButtonState.Pressed) return;
                    Point curPt = e.GetPosition(_appsPanel);
                    if (!_isDragging && (Math.Abs(curPt.Y - _dragStartPoint.Y) >= 6.0 || Math.Abs(curPt.X - _dragStartPoint.X) >= 6.0))
                    {
                        _isDragging = true;
                        host.Opacity = 0.45;
                        if (_onDragChanged != null) _onDragChanged(true);
                    }
                    if (_isDragging)
                    {
                        int dropBefore = ComputeHoverDropIndex(curPt);
                        UpdateHoverDragLine(dropBefore, capPalette);
                        int targetIdx = dropBefore > _dragStartIndex ? dropBefore - 1 : dropBefore;
                        if (targetIdx < 0) targetIdx = 0;
                        if (targetIdx >= _appsPanel.Children.Count) targetIdx = _appsPanel.Children.Count - 1;
                        _dragTargetIndex = targetIdx;
                    }
                };
                host.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    bool wasOurDrag = (_dragAppId == cap.Config.Id);
                    bool didDrag = _isDragging;
                    int fromIdx = _dragStartIndex;
                    int toIdx = _dragTargetIndex;
                    string dragId = _dragAppId;
                    if (host.IsMouseCaptured) host.ReleaseMouseCapture();
                    ResetDrag();
                    if (!wasOurDrag) return;
                    e.Handled = true;
                    if (didDrag)
                    {
                        if (toIdx != fromIdx && !string.IsNullOrEmpty(dragId))
                            manager.MoveApp(dragId, toIdx);
                    }
                    else
                    {
                        if (_onSwitchApp != null) _onSwitchApp(cap.Config.Id);
                        else manager.SwitchToApp(cap.Config.Id);
                    }
                };
                host.LostMouseCapture += delegate(object s, MouseEventArgs e)
                {
                    if (_dragAppId == cap.Config.Id) ResetDrag();
                };
                host.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (_onAppMenu != null) _onAppMenu(cap, PointToScreen(e.GetPosition(this)));
                    e.Handled = true;
                };
                _appsPanel.Children.Add(host);
            }
            UpdateHoverActiveRing(manager, p, true);

            _addBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _addBtn.Content = VectorIcons.PlusIcon(p.RailIcon, 6.5);

            _splitBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _splitBtn.Content = new AnimatedSplitIcon(p, manager.IsSplitScreen, manager.CurrentSplitOrientation == SplitOrientation.Vertical);

            UpdateHoverDndButton(manager, p);

            _restoreBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _restoreBtn.Content = new AnimatedFullscreenIcon(true, p);

            _settingsBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _settingsBtn.Content = new AnimatedGearIcon(p.RailIcon);
        }
    }
}
