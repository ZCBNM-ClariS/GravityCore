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
        private const int HOTKEY_BASE_ID = 9000;
        private const int HOTKEY_QUICK_TOGGLE = 9100;
        private const int HOTKEY_SPLIT_SCREEN = 9101;
        private const double CIRCLE_SIZE = 42.0;

        private readonly WindowDockManager _manager;
        private readonly uint _wakeMessageId;
        private readonly uint _exitMessageId;
        private UiPalette _palette;

        private Grid _hostGrid;
        private ColumnDefinition _sidebarCol;
        private Border _outerGlassBorder;
        private Border _capsuleBorder;
        private Grid _headerGrid;
        private StackPanel _brandPanel;
        private TextBlock _railTitleBlock;
        private Button _foldBtn;
        private StackPanel _appIconsPanel;
        private Canvas _dragOverlayCanvas;
        private Border _dragInsertLine;
        private string _dragAppId;
        private int _dragStartIndex = -1;
        private int _dragTargetIndex = -1;
        private Point _dragStartPoint;
        private bool _isDraggingApp;
        private Border _dragSourceRow;
        private bool _isHoverRailDragging;
        private Border _addRow;
        private Border _botDivider;
        private Button _splitBtn;
        private Button _maxBtn;
        private Button _settingsBtn;

        private Border _contentGround;
        private Canvas _webViewHostCanvas;
        private TextBlock _vacantTitle;
        private TextBlock _vacantSub;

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
        private bool _isAnyModalOpen;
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
        {
            _wakeMessageId = wakeMessageId;
            _exitMessageId = exitMessageId;
            _manager = new WindowDockManager(Dispatcher);
            _palette = UiPalette.ForDark(_manager.IsDarkTheme);

            _manager.StateChanged += OnManagerStateChanged;
            _manager.ThemeChanged += OnThemeChanged;
            _manager.ImmersiveChanged += OnImmersiveChanged;
            _manager.ClientDragChanged += OnClientDragChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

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

            _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");

            Title = "引力核";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;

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
            FontFamily = new FontFamily("Microsoft YaHei UI");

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
        }

        private void BuildUi()
        {
            _hostGrid = new Grid();
            _sidebarCol = new ColumnDefinition { Width = new GridLength(_manager.EffectiveSidebarWidthDip) };
            _hostGrid.ColumnDefinitions.Add(_sidebarCol);
            _hostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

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
            _railTitleBlock.Text = "引力核";
            _railTitleBlock.FontSize = 15.5;
            _railTitleBlock.FontWeight = FontWeights.Bold;
            _railTitleBlock.Foreground = _palette.Ink;
            _railTitleBlock.VerticalAlignment = VerticalAlignment.Center;
            _brandPanel.Children.Add(_railTitleBlock);
            _headerGrid.Children.Add(_brandPanel);

            _foldBtn = CreateRailActionButton(null, "展开 / 折叠侧栏", 40);
            _foldBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.ToggleCollapse(); };
            _headerGrid.Children.Add(_foldBtn);

            Grid.SetRow(_headerGrid, 0);
            railRoot.Children.Add(_headerGrid);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            StackPanel midStack = new StackPanel();
            midStack.Margin = new Thickness(0, 4, 0, 4);

            Grid appsHost = new Grid();
            _appIconsPanel = new StackPanel();
            appsHost.Children.Add(_appIconsPanel);

            _dragOverlayCanvas = new Canvas();
            _dragOverlayCanvas.IsHitTestVisible = false;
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

            _splitBtn = CreateRailActionButton(null, "并排显示（悬停选择左右 / 上下，Alt+S）", 40);
            _splitBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                CloseSplitPopover();
                _manager.ToggleSplitScreen();
            };
            _splitBtn.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                _hoverSplitBtn = true;
                _splitPopoverHideTimer.Stop();
                if (_splitAnimIcon != null) _splitAnimIcon.SetHovered(true);
                ShowSplitPopover(_splitBtn);
            };
            _splitBtn.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                _hoverSplitBtn = false;
                if (_splitAnimIcon != null) _splitAnimIcon.SetHovered(false);
                _splitPopoverHideTimer.Stop();
                _splitPopoverHideTimer.Start();
            };
            bottom.Children.Add(_splitBtn);

            _maxBtn = CreateRailActionButton(null, "全屏显示 / 还原窗口", 40);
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

            _botDivider = new Border();
            _botDivider.Height = 1;
            _botDivider.Margin = new Thickness(14, 7, 14, 7);
            _botDivider.Background = _palette.Divider;
            bottom.Children.Add(_botDivider);

            _settingsBtn = CreateRailActionButton(null, "设置与管理", 40);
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
            _contentGround.Background = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
            StackPanel vacantSp = new StackPanel();
            vacantSp.VerticalAlignment = VerticalAlignment.Center;
            vacantSp.HorizontalAlignment = HorizontalAlignment.Center;
            _vacantTitle = new TextBlock();
            _vacantTitle.Text = "正在接入应用窗口…";
            _vacantTitle.FontSize = 20;
            _vacantTitle.FontWeight = FontWeights.Bold;
            _vacantTitle.Foreground = _palette.Ink;
            _vacantTitle.HorizontalAlignment = HorizontalAlignment.Center;
            vacantSp.Children.Add(_vacantTitle);
            _vacantSub = new TextBlock();
            _vacantSub.Text = "点击左侧应用图标即可无缝切换，或点「+」添加更多桌面软件。";
            _vacantSub.FontSize = 13;
            _vacantSub.Foreground = _palette.Minor;
            _vacantSub.Margin = new Thickness(0, 8, 0, 0);
            _vacantSub.HorizontalAlignment = HorizontalAlignment.Center;
            vacantSp.Children.Add(_vacantSub);
            _contentGround.Child = vacantSp;
            Grid.SetColumn(_contentGround, 1);
            _hostGrid.Children.Add(_contentGround);

            // Overlay host canvas for built-in WebView2 containers (positioned strictly in right pane / split area)
            _webViewHostCanvas = new Canvas();
            _webViewHostCanvas.Background = null;
            _webViewHostCanvas.ClipToBounds = true;
            Grid.SetColumn(_webViewHostCanvas, 0);
            Grid.SetColumnSpan(_webViewHostCanvas, 2);
            _hostGrid.Children.Add(_webViewHostCanvas);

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
            _palette = UiPalette.ForDark(_manager.IsDarkTheme);

            _sidebarCol.Width = new GridLength(immersive ? 0 : _manager.EffectiveSidebarWidthDip);
            _outerGlassBorder.Visibility = immersive ? Visibility.Collapsed : Visibility.Visible;
            _outerGlassBorder.Background = _palette.OuterGlassTint;
            UpdateWindowChromeBorder();
            _capsuleBorder.Background = _palette.CapsuleBg;
            _capsuleBorder.BorderBrush = _palette.CapsuleRimBrush;
            _capsuleBorder.CornerRadius = new CornerRadius(expanded ? 22 : 34);
            _botDivider.Background = _palette.Divider;
            _contentGround.Background = _palette.IsDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");
            _vacantTitle.Foreground = _palette.Ink;
            _vacantSub.Foreground = _palette.Minor;

            int embeddedCount = 0;
            for (int i = 0; i < _manager.Apps.Count; i++)
            {
                if (_manager.Apps[i].IsEmbedded) embeddedCount++;
            }
            if (embeddedCount == 0)
            {
                _vacantTitle.Text = "暂无已接入窗口";
                _vacantSub.Text = "点击左侧应用图标启动，或点「+」添加更多桌面软件。";
            }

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
            _foldBtn.Content = VectorIcons.FoldIcon(expanded, _palette.RailIcon);
            _foldBtn.ToolTip = expanded ? "收起应用侧栏" : "展开应用侧栏";
            if (expanded)
            {
                _foldBtn.HorizontalAlignment = HorizontalAlignment.Right;
                _foldBtn.Margin = new Thickness(0, 0, 10, 0);
            }
            else
            {
                _foldBtn.HorizontalAlignment = HorizontalAlignment.Center;
                _foldBtn.Margin = new Thickness(0);
            }

            RebuildAppRows(_appIconsPanel, expanded);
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

        private void RebuildAppRows(StackPanel panel, bool expanded)
        {
            ResetAppDragState();
            panel.Children.Clear();
            List<ManagedAppState> apps = _manager.Apps;

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                bool isActive = (st.Config.Id == _manager.ActiveAppId);
                string hotkeyHint = i < 9 ? string.Format(" (Alt+{0})", i + 1) : string.Empty;

                Border row = new Border();
                row.Height = expanded ? 60 : 56;
                row.Margin = expanded ? new Thickness(6, 2, 6, 2) : new Thickness(0, 2, 0, 2);
                row.CornerRadius = new CornerRadius(expanded ? 12 : 0);
                row.Cursor = Cursors.Hand;
                row.Background = (expanded && isActive) ? _palette.RailHover : Brushes.Transparent;
                string tipState = st.IsRestarting
                    ? " · 正在重启…"
                    : (st.Config.IsWebView
                        ? (st.IsEmbedded ? " · 内置网页容器" : " · 网页容器未加载")
                        : (st.IsEmbedded ? " · 已内嵌" : (st.IsLaunching ? " · 启动中…" : " · 点击启动")));
                row.ToolTip = st.Config.Name + hotkeyHint + tipState + "（拖拽可排序，右键更多）";

                Grid g = new Grid();
                if (expanded)
                {
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }

                Grid tileHost = new Grid();
                tileHost.Width = 46;
                tileHost.Height = 46;
                tileHost.HorizontalAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                if (expanded) tileHost.Margin = new Thickness(6, 0, 0, 0);
                tileHost.VerticalAlignment = VerticalAlignment.Center;

                ScaleTransform stf = new ScaleTransform(1.0, 1.0);
                tileHost.RenderTransform = stf;
                tileHost.RenderTransformOrigin = new Point(0.5, 0.5);

                Border circle = new Border();
                circle.Width = CIRCLE_SIZE;
                circle.Height = CIRCLE_SIZE;
                circle.CornerRadius = new CornerRadius(CIRCLE_SIZE / 2.0);
                circle.Background = _palette.AvatarDiscBg;
                circle.BorderBrush = isActive ? Brushes.Transparent : _palette.AvatarDiscBorder;
                circle.BorderThickness = new Thickness(isActive ? 0 : 1);
                circle.HorizontalAlignment = HorizontalAlignment.Center;
                circle.VerticalAlignment = VerticalAlignment.Center;
                circle.Opacity = (st.IsRunning || isActive) ? 1.0 : 0.72;

                if (st.IconSource != null)
                {
                    Image img = new Image { Source = st.IconSource, Width = 24, Height = 24 };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    circle.Child = img;
                }
                else if (st.Config.IsWebView)
                {
                    circle.Child = st.Config.ShouldApplyGeminiWidescreen()
                        ? VectorIcons.GeminiSparkleIcon(22)
                        : VectorIcons.WebGlobeIcon(_palette.Accent, 21);
                }
                else
                {
                    TextBlock letter = new TextBlock();
                    letter.Text = string.IsNullOrEmpty(st.Config.Name) ? "?" : st.Config.Name.Substring(0, 1);
                    letter.FontSize = 15.5;
                    letter.FontWeight = FontWeights.Bold;
                    letter.Foreground = _palette.Ink;
                    letter.HorizontalAlignment = HorizontalAlignment.Center;
                    letter.VerticalAlignment = VerticalAlignment.Center;
                    circle.Child = letter;
                }
                tileHost.Children.Add(circle);

                if (isActive)
                {
                    Ellipse ring = new Ellipse();
                    ring.Width = CIRCLE_SIZE;
                    ring.Height = CIRCLE_SIZE;
                    ring.Stroke = _palette.Indicator;
                    ring.StrokeThickness = 2.4;
                    ring.HorizontalAlignment = HorizontalAlignment.Center;
                    ring.VerticalAlignment = VerticalAlignment.Center;
                    ring.IsHitTestVisible = false;
                    tileHost.Children.Add(ring);
                }

                if (st.IsRunning || st.IsLaunching || st.IsRestarting)
                {
                    Ellipse dot = new Ellipse();
                    dot.Width = 10;
                    dot.Height = 10;
                    dot.Fill = (st.IsLaunching || st.IsRestarting) ? _palette.Warning : _palette.Success;
                    dot.Stroke = _palette.CapsuleBg;
                    dot.StrokeThickness = 1.8;
                    dot.HorizontalAlignment = HorizontalAlignment.Right;
                    dot.VerticalAlignment = VerticalAlignment.Bottom;
                    dot.Margin = new Thickness(0, 0, 2, 2);
                    tileHost.Children.Add(dot);
                }

                Grid.SetColumn(tileHost, 0);
                g.Children.Add(tileHost);

                if (expanded)
                {
                    StackPanel textSp = new StackPanel();
                    textSp.VerticalAlignment = VerticalAlignment.Center;
                    textSp.HorizontalAlignment = HorizontalAlignment.Left;
                    textSp.Margin = new Thickness(2, 0, 10, 0);

                    TextBlock nameTb = new TextBlock();
                    nameTb.Text = st.Config.Name;
                    nameTb.FontSize = 14;
                    nameTb.FontWeight = isActive ? FontWeights.Bold : FontWeights.SemiBold;
                    nameTb.Foreground = _palette.Ink;
                    nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    textSp.Children.Add(nameTb);

                    TextBlock statusTb = new TextBlock();
                    if (st.IsRestarting)
                    {
                        statusTb.Text = "正在重启…";
                    }
                    else if (st.Config.IsWebView)
                    {
                        if (!st.IsEmbedded)
                            statusTb.Text = "未启动 · 点击加载";
                        else
                            statusTb.Text = st.Config.ShouldApplyGeminiWidescreen()
                                ? (_manager.Config.GeminiWidescreenEnabled ? "内置网页 · 宽屏已开启" : "内置网页 · 默认宽度")
                                : "内置网页容器";
                    }
                    else
                    {
                        statusTb.Text = st.IsEmbedded ? "已接入 · 运行中" : (st.IsLaunching ? "正在启动…" : "未启动 · 点击拉起");
                    }
                    statusTb.FontSize = 11.5;
                    statusTb.Foreground = _palette.Minor;
                    statusTb.Margin = new Thickness(0, 2, 0, 0);
                    statusTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    textSp.Children.Add(statusTb);

                    Grid.SetColumn(textSp, 1);
                    g.Children.Add(textSp);
                }

                row.Child = g;

                ManagedAppState captured = st;
                int capturedIdx = i;
                bool capActive = isActive;
                row.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    if (_isDraggingApp) return;
                    if (expanded && !capActive) row.Background = _palette.RailHover;
                    AnimateScale(stf, 1.07, 140);
                };
                row.MouseLeave += delegate(object s, MouseEventArgs e)
                {
                    if (_isDraggingApp) return;
                    if (expanded && !capActive) row.Background = Brushes.Transparent;
                    AnimateScale(stf, 1.0, 140);
                };
                row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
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
                    if (!_isDraggingApp)
                    {
                        if (Math.Abs(curPt.Y - _dragStartPoint.Y) >= 6.0 || Math.Abs(curPt.X - _dragStartPoint.X) >= 6.0)
                        {
                            _isDraggingApp = true;
                            row.Opacity = 0.45;
                            AnimateScale(stf, 1.0, 80);
                        }
                    }
                    if (_isDraggingApp)
                    {
                        int dropBefore = ComputeDropIndex(panel, curPt);
                        UpdateDragInsertLine(panel, dropBefore, expanded);
                        int targetIdx = dropBefore > _dragStartIndex ? dropBefore - 1 : dropBefore;
                        if (targetIdx < 0) targetIdx = 0;
                        if (targetIdx >= panel.Children.Count) targetIdx = panel.Children.Count - 1;
                        _dragTargetIndex = targetIdx;
                    }
                };
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    bool wasOurDrag = (_dragAppId == captured.Config.Id);
                    bool didDragMove = _isDraggingApp;
                    int fromIdx = _dragStartIndex;
                    int toIdx = _dragTargetIndex;
                    string dragId = _dragAppId;
                    if (row.IsMouseCaptured) row.ReleaseMouseCapture();
                    ResetAppDragState();

                    if (!wasOurDrag) return;
                    e.Handled = true;

                    if (didDragMove)
                    {
                        if (toIdx != fromIdx && !string.IsNullOrEmpty(dragId))
                        {
                            _manager.MoveApp(dragId, toIdx);
                        }
                    }
                    else
                    {
                        AnimateScale(stf, 1.07, 100);
                        _manager.SwitchToApp(captured.Config.Id);
                    }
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
                    ShowFloatingAppMenu(captured, PointToScreen(e.GetPosition(this)));
                    e.Handled = true;
                };

                panel.Children.Add(row);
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
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            Grid tileHost = new Grid();
            tileHost.Width = 46;
            tileHost.Height = 46;
            tileHost.HorizontalAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            if (expanded) tileHost.Margin = new Thickness(6, 0, 0, 0);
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
                lbl.FontSize = 13.5;
                lbl.FontWeight = FontWeights.SemiBold;
                lbl.Foreground = _palette.RailIcon;
                lbl.HorizontalAlignment = HorizontalAlignment.Left;
                lbl.VerticalAlignment = VerticalAlignment.Center;
                lbl.Margin = new Thickness(2, 0, 10, 0);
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
        }

        private void ConfigureBottomButton(Button btn, UIElement glyph, string label, Brush textFg, bool expanded, bool activeRing)
        {
            btn.Template = UiFactory.PillButtonTemplate(expanded ? 14 : 20, _palette.RailHover);
            btn.BorderBrush = activeRing ? _palette.Indicator : Brushes.Transparent;
            btn.BorderThickness = new Thickness(activeRing ? 1.5 : 0);
            btn.Background = activeRing ? _palette.RailHover : Brushes.Transparent;

            if (expanded)
            {
                btn.Width = double.NaN;
                btn.Margin = new Thickness(6, 2, 6, 2);
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.HorizontalContentAlignment = HorizontalAlignment.Left;

                StackPanel sp = new StackPanel();
                sp.Orientation = Orientation.Horizontal;
                sp.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Margin = new Thickness(16, 0, 12, 0);

                ContentControl ic = new ContentControl();
                ic.Content = glyph;
                ic.Width = 20;
                ic.Height = 20;
                ic.VerticalAlignment = VerticalAlignment.Center;
                ic.Margin = new Thickness(0, 0, 14, 0);
                sp.Children.Add(ic);

                TextBlock tb = new TextBlock();
                tb.Text = label;
                tb.FontSize = 13.5;
                tb.FontWeight = FontWeights.SemiBold;
                tb.Foreground = textFg;
                tb.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(tb);

                btn.Content = sp;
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
            Rect wa = SystemParameters.WorkArea;
            _edgeTriggerWin.Left = wa.Left;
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
            Rect wa = SystemParameters.WorkArea;
            _hoverRailWin.Left = wa.Left;
            _hoverRailWin.Top = wa.Top;
            _hoverRailWin.Height = wa.Height;
            _hoverRailWin.Show();
        }

        private void HideHoverRail()
        {
            if (_hoverRailWin != null) _hoverRailWin.Hide();
        }

        private void ShowFloatingAppMenu(ManagedAppState st, Point screenPtPx)
        {
            List<ContextMenuEntry> items = new List<ContextMenuEntry>();
            string sub = st.Config.IsWebView
                ? (st.IsEmbedded ? (st.Config.WebUrl ?? "内置网页容器") : "内置网页容器 · 未启动")
                : (st.Config.ProcessName + (st.IsRestarting ? " · 正在重启…" : (st.IsEmbedded ? " · 已内嵌" : (st.IsRunning ? " · 运行中" : " · 未启动"))));
            items.Add(ContextMenuEntry.Header(st.Config.Name, sub));
            items.Add(ContextMenuEntry.Divider());

            if (st.Config.IsWebView)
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
                items.Add(ContextMenuEntry.Item("从侧栏移除", VectorIcons.CloseIcon(_palette.Danger), true, delegate() { _manager.RemoveAppConfig(st.Config.Id); }));
            }
            else
            {
                List<WindowInfo> wins = _manager.EnumerateAppWindows(st.Config.ProcessName);
                if (wins.Count > 1)
                {
                    for (int i = 0; i < wins.Count; i++)
                    {
                        WindowInfo w = wins[i];
                        string t = w.Title.Length > 26 ? w.Title.Substring(0, 26) + "…" : w.Title;
                        IntPtr capHwnd = w.Hwnd;
                        items.Add(ContextMenuEntry.SubWindow(t, w.Hwnd == st.Hwnd, delegate()
                        {
                            _manager.SwitchAppSubWindow(st.Config.Id, capHwnd);
                        }));
                    }
                    items.Add(ContextMenuEntry.Divider());
                }

                if (st.IsRunning)
                {
                    items.Add(ContextMenuEntry.Item(
                        "软件内重启",
                        VectorIcons.RestartIcon(_palette.Accent, 14),
                        false,
                        delegate() { _manager.RestartApp(st.Config.Id); }));
                }

                if (_manager.HasNativeTrayMenu(st.Config.Id))
                {
                    Point capPt = screenPtPx;
                    items.Add(ContextMenuEntry.Item(
                        "打开软件自带托盘菜单",
                        VectorIcons.MoreDotsIcon(_palette.Accent, 14),
                        false,
                        delegate()
                        {
                            _manager.TriggerEmbeddedAppNativeTrayMenu(
                                st.Config.Id,
                                new NativeMethods.POINT { X = (int)Math.Round(capPt.X), Y = (int)Math.Round(capPt.Y) });
                        }));
                }

                if (!string.IsNullOrEmpty(st.Config.LaunchPath))
                {
                    items.Add(ContextMenuEntry.Item(
                        st.IsRunning ? "新开一个窗口" : "启动应用",
                        VectorIcons.MenuLaunchIcon(_palette.RailIcon),
                        false,
                        delegate() { _manager.LaunchNewInstanceOfApp(st.Config.Id); }));
                }

                if (st.IsEmbedded)
                {
                    items.Add(ContextMenuEntry.Item(
                        "弹出为独立窗口",
                        VectorIcons.MenuDetachIcon(_palette.RailIcon),
                        false,
                        delegate() { _manager.DetachApp(st.Config.Id); }));
                }

                items.Add(ContextMenuEntry.Item("窗口管理", VectorIcons.MenuWindowIcon(_palette.RailIcon), false, delegate() { OpenManageDialog(); }));
                items.Add(ContextMenuEntry.Divider());
                if (st.IsRunning)
                {
                    items.Add(ContextMenuEntry.Item(
                        "退出软件",
                        VectorIcons.PowerQuitIcon(_palette.Danger, 14),
                        true,
                        delegate() { _manager.QuitApp(st.Config.Id); }));
                }
                items.Add(ContextMenuEntry.Item("从侧栏移除", VectorIcons.CloseIcon(_palette.Danger), true, delegate() { _manager.RemoveAppConfig(st.Config.Id); }));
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

        private void OpenSettingsDialog()
        {
            _isAnyModalOpen = true;
            EmbeddedPane.ModalOpen = true;
            try
            {
                SettingsDialog dlg = new SettingsDialog(
                    _manager,
                    delegate() { OpenManageDialog(); },
                    delegate() { OpenShortcutsDialog(); },
                    delegate() { PromptExitDialog(); });
                dlg.ShowDialog();
            }
            finally { _isAnyModalOpen = false; EmbeddedPane.ModalOpen = false; }
        }

        private void OpenManageDialog()
        {
            _isAnyModalOpen = true;
            EmbeddedPane.ModalOpen = true;
            try
            {
                WindowManageDialog dlg = new WindowManageDialog(
                    _manager,
                    delegate() { OpenSettingsDialog(); },
                    delegate() { OpenAddDialog(); });
                dlg.ShowDialog();
            }
            finally { _isAnyModalOpen = false; EmbeddedPane.ModalOpen = false; }
        }

        private void OpenAddDialog()
        {
            _isAnyModalOpen = true;
            EmbeddedPane.ModalOpen = true;
            try
            {
                AddAppDialog dlg = new AddAppDialog(_manager);
                dlg.ShowDialog();
            }
            finally { _isAnyModalOpen = false; EmbeddedPane.ModalOpen = false; }
        }

        private void OpenShortcutsDialog()
        {
            _isAnyModalOpen = true;
            EmbeddedPane.ModalOpen = true;
            try
            {
                ShortcutsDialog dlg = new ShortcutsDialog(_manager.IsDarkTheme);
                dlg.ShowDialog();
            }
            finally { _isAnyModalOpen = false; EmbeddedPane.ModalOpen = false; }
        }

        private void PromptExitDialog()
        {
            _isAnyModalOpen = true;
            EmbeddedPane.ModalOpen = true;
            try
            {
                ConfirmExitDialog dlg = new ConfirmExitDialog(_manager.IsDarkTheme);
                dlg.ShowDialog();
                if (dlg.ExitConfirmed)
                {
                    _closeAllOnExit = dlg.CloseAllApps;
                    _exiting = true;
                    Close();
                }
            }
            finally { _isAnyModalOpen = false; EmbeddedPane.ModalOpen = false; }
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
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null && src.CompositionTarget != null)
            {
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
            NativeMethods.ExtendGlassFrame(hwnd);
            NativeMethods.EnableAcrylicBackdrop(hwnd, _manager.IsDarkTheme, true);
            UpdateWindowChromeBorder();
            if (_outerGlassBorder != null)
            {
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
            Dispatcher.BeginInvoke(new Action(delegate() { RebuildVisuals(); }));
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

            NativeMethods.ExtendGlassFrame(hwnd);
            NativeMethods.EnableAcrylicBackdrop(hwnd, _manager.IsDarkTheme, false);
            RegisterHotKeys(hwnd);
            InitShellTray(hwnd);
            _manager.SetHostHwnd(hwnd);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RebuildVisuals();
            _manager.InitializeAndLaunchAsync();
        }

        private void RegisterHotKeys(IntPtr hwnd)
        {
            try
            {
                for (int i = 0; i < 9; i++)
                    NativeMethods.RegisterHotKey(hwnd, HOTKEY_BASE_ID + i, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, (uint)(0x31 + i));
                NativeMethods.RegisterHotKey(hwnd, HOTKEY_QUICK_TOGGLE, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x51);
                NativeMethods.RegisterHotKey(hwnd, HOTKEY_SPLIT_SCREEN, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x53);
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to register hotkeys", ex);
            }
        }

        private void UnregisterHotKeys(IntPtr hwnd)
        {
            try
            {
                for (int i = 0; i < 9; i++)
                    NativeMethods.UnregisterHotKey(hwnd, HOTKEY_BASE_ID + i);
                NativeMethods.UnregisterHotKey(hwnd, HOTKEY_QUICK_TOGGLE);
                NativeMethods.UnregisterHotKey(hwnd, HOTKEY_SPLIT_SCREEN);
            }
            catch { }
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

            if (umsg == NativeMethods.WM_NCCALCSIZE && wParam != IntPtr.Zero)
            {
                if (NativeMethods.IsZoomed(hwnd))
                {
                    int fx = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSIZEFRAME) + NativeMethods.GetSystemMetrics(NativeMethods.SM_CXPADDEDBORDER);
                    int fy = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSIZEFRAME) + NativeMethods.GetSystemMetrics(NativeMethods.SM_CXPADDEDBORDER);
                    NCCALCSIZE_PARAMS p = (NCCALCSIZE_PARAMS)Marshal.PtrToStructure(lParam, typeof(NCCALCSIZE_PARAMS));
                    p.rgrc0.Left += fx;
                    p.rgrc0.Top += fy;
                    p.rgrc0.Right -= fx;
                    p.rgrc0.Bottom -= fy;
                    Marshal.StructureToPtr(p, lParam, false);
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
                if (wParam.ToInt32() != 1) // SIZE_MINIMIZED
                {
                    UpdateWindowChromeBorder();
                    ScheduleGlassRefresh();
                    _manager.LayoutEmbeddedPanes(true);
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
            }
            else if (umsg == NativeMethods.WM_ACTIVATE)
            {
                if ((wParam.ToInt32() & 0xFFFF) != 0 && !_isAnyModalOpen)
                {
                    ScheduleGlassRefresh();
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _manager.FocusActiveChild();
                        _manager.HandleHostMoved();
                    }));
                }
            }
            else if (umsg == NativeMethods.WM_DWMCOMPOSITIONCHANGED)
            {
                ScheduleGlassRefresh();
            }
            else if (umsg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id >= HOTKEY_BASE_ID && id < HOTKEY_BASE_ID + 9)
                {
                    _manager.SwitchByIndex(id - HOTKEY_BASE_ID + 1);
                    handled = true;
                }
                else if (id == HOTKEY_QUICK_TOGGLE)
                {
                    _manager.QuickToggleLastTwo();
                    handled = true;
                }
                else if (id == HOTKEY_SPLIT_SCREEN)
                {
                    _manager.ToggleSplitScreen();
                    handled = true;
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
            items.Add(ContextMenuEntry.Header("引力核", "已整合 " + _manager.Apps.Count + " 个应用"));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item("显示并置前聚合窗口", VectorIcons.MenuWindowIcon(_palette.RailIcon), false, delegate() { _manager.RestoreHostToFront(); }));
            items.Add(ContextMenuEntry.Item("左右并排显示", VectorIcons.SplitIcon(_palette, false), false, delegate() { _manager.RestoreHostToFront(); _manager.EnterSplitScreen(SplitOrientation.Horizontal); }));
            items.Add(ContextMenuEntry.Item("上下并排显示", VectorIcons.SplitIconVertical(_palette, false), false, delegate() { _manager.RestoreHostToFront(); _manager.EnterSplitScreen(SplitOrientation.Vertical); }));
            items.Add(ContextMenuEntry.Item(_manager.IsRailExpanded ? "收起应用侧栏" : "展开应用侧栏", VectorIcons.FoldIcon(_manager.IsRailExpanded, _palette.RailIcon), false, delegate() { _manager.ToggleCollapse(); }));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item("设置…", VectorIcons.SettingsGearIcon(_palette.RailIcon), false, delegate() { OpenSettingsDialog(); }));
            items.Add(ContextMenuEntry.Item("窗口管理…", VectorIcons.MenuDetachIcon(_palette.RailIcon), false, delegate() { OpenManageDialog(); }));
            items.Add(ContextMenuEntry.Item("弹出全部窗口与托盘", VectorIcons.MenuLaunchIcon(_palette.RailIcon), false, delegate() { _manager.ReleaseAllWindows(); }));
            items.Add(ContextMenuEntry.Divider());
            items.Add(ContextMenuEntry.Item("退出（保留软件独立运行）", VectorIcons.CloseIcon(_palette.Minor), false, delegate()
            {
                _closeAllOnExit = false;
                _exiting = true;
                Close();
            }));
            items.Add(ContextMenuEntry.Item("退出并关闭全部软件", VectorIcons.CloseIcon(_palette.Danger), true, delegate()
            {
                _closeAllOnExit = true;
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
                // Prompt user cleanly on X button click (default releases windows safely!)
                PromptExitDialog();
                if (!_exiting)
                {
                    e.Cancel = true;
                    return;
                }
            }

            SaveHostBounds();
            _acrylicRestoreTimer.Stop();
            if (_glassRefreshTimer != null) _glassRefreshTimer.Stop();
            _splitPopoverHideTimer.Stop();
            _trayHoverHideTimer.Stop();
            _hoverRailHideTimer.Stop();
            CloseSplitPopover();
            CloseTrayHoverCard();
            HideHoverRail();
            HideEdgeTrigger();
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
        private readonly Border _shell;
        private readonly StackPanel _appsPanel;
        private readonly Canvas _dragOverlay;
        private readonly Border _dragLine;
        private string _dragAppId;
        private int _dragStartIndex = -1;
        private int _dragTargetIndex = -1;
        private Point _dragStartPoint;
        private bool _isDragging;
        private Grid _dragSourceHost;
        private readonly Button _splitBtn;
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
            Action<bool> onDragChanged)
        {
            _manager = manager;
            _onSettings = onSettings;
            _onAdd = onAdd;
            _onAppMenu = onAppMenu;
            _onSplitEnter = onSplitEnter;
            _onSplitLeave = onSplitLeave;
            _onDragChanged = onDragChanged;

            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = 88;
            FontFamily = new FontFamily("Microsoft YaHei UI");

            _shell = new Border();
            _shell.Margin = new Thickness(10, 10, 10, 10);
            _shell.CornerRadius = new CornerRadius(34);
            _shell.BorderThickness = new Thickness(1);
            _shell.Effect = initialPalette.CreateShadow();

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel mid = new StackPanel { Margin = new Thickness(0, 14, 0, 8) };
            Grid appsHost = new Grid();
            _appsPanel = new StackPanel();
            appsHost.Children.Add(_appsPanel);
            _dragOverlay = new Canvas { IsHitTestVisible = false };
            _dragLine = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = initialPalette.Indicator, Visibility = Visibility.Collapsed };
            _dragOverlay.Children.Add(_dragLine);
            appsHost.Children.Add(_dragOverlay);
            mid.Children.Add(appsHost);

            _addBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "添加应用" };
            _addBtn.Click += delegate(object s, RoutedEventArgs e) { if (_onAdd != null) _onAdd(); };
            mid.Children.Add(_addBtn);
            Grid.SetRow(mid, 0);
            root.Children.Add(mid);

            StackPanel bot = new StackPanel { Margin = new Thickness(0, 6, 0, 14) };
            _splitBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "并排显示" };
            _splitBtn.Click += delegate(object s, RoutedEventArgs e) { Hide(); _manager.ToggleSplitScreen(); };
            _splitBtn.MouseEnter += delegate(object s, MouseEventArgs e) { if (_onSplitEnter != null) _onSplitEnter(_splitBtn); };
            _splitBtn.MouseLeave += delegate(object s, MouseEventArgs e) { if (_onSplitLeave != null) _onSplitLeave(); };
            bot.Children.Add(_splitBtn);

            _restoreBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "退出全屏" };
            _restoreBtn.Click += delegate(object s, RoutedEventArgs e) { _manager.SetImmersiveFullscreen(false); };
            bot.Children.Add(_restoreBtn);

            _settingsBtn = new Button { Width = 42, Height = 42, Margin = new Thickness(0, 6, 0, 2), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "设置" };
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

        public void Refresh(WindowDockManager manager, UiPalette p)
        {
            ResetDrag();
            _shell.Background = p.IsDark ? UiPalette.BrushA("#24262C", 0.92) : UiPalette.BrushA("#FFFFFF", 0.94);
            _shell.BorderBrush = p.DialogRimBrush;
            _shell.Effect = p.CreateShadow();

            _appsPanel.Children.Clear();
            for (int i = 0; i < manager.Apps.Count; i++)
            {
                ManagedAppState st = manager.Apps[i];
                bool isActive = (st.Config.Id == manager.ActiveAppId);
                Grid host = new Grid { Width = 42, Height = 42, Margin = new Thickness(0, 6, 0, 6), Cursor = Cursors.Hand, ToolTip = st.Config.Name + "（拖拽可排序，右键更多）" };
                Border disc = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = p.AvatarDiscBg, BorderBrush = isActive ? p.Indicator : p.AvatarDiscBorder, BorderThickness = new Thickness(isActive ? 2.4 : 1) };
                if (st.IconSource != null)
                {
                    Image img = new Image { Source = st.IconSource, Width = 24, Height = 24 };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    disc.Child = img;
                }
                else if (st.Config.IsWebView)
                {
                    disc.Child = st.Config.ShouldApplyGeminiWidescreen()
                        ? VectorIcons.GeminiSparkleIcon(21)
                        : VectorIcons.WebGlobeIcon(p.Accent, 20);
                }
                else
                {
                    disc.Child = new TextBlock { Text = string.IsNullOrEmpty(st.Config.Name) ? "?" : st.Config.Name.Substring(0, 1), FontWeight = FontWeights.Bold, Foreground = p.Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
                host.Children.Add(disc);
                if (st.IsRunning || st.IsLaunching || st.IsRestarting)
                {
                    Ellipse dot = new Ellipse
                    {
                        Width = 9,
                        Height = 9,
                        Fill = (st.IsLaunching || st.IsRestarting) ? p.Warning : p.Success,
                        Stroke = p.Paper,
                        StrokeThickness = 1.5,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom
                    };
                    host.Children.Add(dot);
                }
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
                        manager.SwitchToApp(cap.Config.Id);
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

            _addBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _addBtn.Content = VectorIcons.PlusIcon(p.RailIcon, 6.5);

            _splitBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _splitBtn.Content = new AnimatedSplitIcon(p, manager.IsSplitScreen, manager.CurrentSplitOrientation == SplitOrientation.Vertical);

            _restoreBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _restoreBtn.Content = new AnimatedFullscreenIcon(true, p);

            _settingsBtn.Template = UiFactory.PillButtonTemplate(21, p.RailHover);
            _settingsBtn.Content = new AnimatedGearIcon(p.RailIcon);
        }
    }
}
