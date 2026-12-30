// GravityCore v1.3.2 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WindowDockHub
{
    public class AgentWeChatPane : IDisposable
    {
        private readonly WindowDockManager _manager;
        private readonly AppItemConfig _appConfig;
        private readonly Action<AppItemConfig> _onOpenSettings;

        private readonly Border _rootBorder;
        private readonly Border _headerBar;
        private readonly Border _avatarCircle;
        private readonly TextBlock _avatarGlyph;
        private readonly TextBlock _titleTb;
        private readonly Border _kindPill;
        private readonly TextBlock _kindPillTb;
        private readonly Ellipse _connDot;
        private readonly TextBlock _connTextTb;
        private readonly Button _settingsBtn;
        private readonly Button _packBtn;
        private readonly Button _refreshBtn;
        private readonly Border _statsBar;
        private readonly TextBlock _statsTb;
        private readonly TextBlock _threadIdTb;
        private readonly ScrollViewer _scrollViewer;
        private readonly StackPanel _msgPanel;
        private readonly TextBlock _emptyTb;
        private readonly Border _footerBar;
        private readonly TextBlock _footerTb;

        private readonly HashSet<string> _renderedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _isDark;
        private bool _loading;
        private bool _initialLoaded;
        private bool _disposed;

        public string AppId
        {
            get { return _appConfig != null ? (_appConfig.Id ?? string.Empty) : string.Empty; }
        }

        public FrameworkElement RootElement
        {
            get { return _rootBorder; }
        }

        public bool IsValid
        {
            get { return !_disposed; }
        }

        public AgentWeChatPane(
            WindowDockManager manager,
            AppItemConfig appConfig,
            bool isDark,
            Action<AppItemConfig> onOpenSettings)
        {
            _manager = manager;
            _appConfig = appConfig;
            _isDark = isDark;
            _onOpenSettings = onOpenSettings;

            _rootBorder = new Border();
            _rootBorder.Visibility = Visibility.Collapsed;
            _rootBorder.SnapsToDevicePixels = true;
            _rootBorder.UseLayoutRounding = true;
            _rootBorder.BorderThickness = new Thickness(0);
            TextElement.SetFontFamily(_rootBorder, UiFonts.Primary);
            UiFonts.ApplyTextOptions(_rootBorder);

            Grid mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // stats strip
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // messages
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer

            // Header bar
            _headerBar = new Border();
            _headerBar.Padding = new Thickness(18, 12, 18, 12);
            _headerBar.BorderThickness = new Thickness(0, 0, 0, 1);

            DockPanel hdrDp = new DockPanel();
            hdrDp.LastChildFill = true;

            StackPanel actionPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _settingsBtn = new Button { Content = L.T("wxpane.settings"), Height = 28, Padding = new Thickness(12, 0, 12, 0), FontSize = 11.8, Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand };
            _settingsBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_onOpenSettings != null) _onOpenSettings(_appConfig);
            };
            actionPanel.Children.Add(_settingsBtn);

            _packBtn = new Button { Content = L.T("wxpane.pack_now"), Height = 28, Padding = new Thickness(12, 0, 12, 0), FontSize = 11.8, Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand };
            _packBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_manager != null && _manager.ChatCollector != null)
                {
                    Task unused = _manager.ChatCollector.TriggerManualPackAsync(AppId);
                }
            };
            actionPanel.Children.Add(_packBtn);

            _refreshBtn = new Button { Content = L.T("wxpane.refresh"), Height = 28, Padding = new Thickness(10, 0, 10, 0), FontSize = 11.8, Cursor = System.Windows.Input.Cursors.Hand };
            _refreshBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                RefreshMessagesAsync();
            };
            actionPanel.Children.Add(_refreshBtn);

            DockPanel.SetDock(actionPanel, Dock.Right);
            hdrDp.Children.Add(actionPanel);

            StackPanel leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _avatarCircle = new Border();
            _avatarCircle.Width = 36;
            _avatarCircle.Height = 36;
            _avatarCircle.CornerRadius = new CornerRadius(18);
            _avatarCircle.Background = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
            _avatarCircle.Margin = new Thickness(0, 0, 12, 0);
            _avatarGlyph = new TextBlock();
            _avatarGlyph.Text = "微";
            _avatarGlyph.FontSize = 15;
            _avatarGlyph.FontWeight = FontWeights.Bold;
            _avatarGlyph.Foreground = Brushes.White;
            _avatarGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            _avatarGlyph.VerticalAlignment = VerticalAlignment.Center;
            _avatarCircle.Child = _avatarGlyph;
            leftInfo.Children.Add(_avatarCircle);

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel titleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _titleTb = new TextBlock();
            _titleTb.FontSize = 14.5;
            _titleTb.FontWeight = FontWeights.SemiBold;
            _titleTb.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleTb.MaxWidth = 320;
            titleLine.Children.Add(_titleTb);

            _kindPill = new Border();
            _kindPill.CornerRadius = new CornerRadius(6);
            _kindPill.Padding = new Thickness(6, 1, 6, 1);
            _kindPill.Margin = new Thickness(8, 0, 0, 0);
            _kindPill.VerticalAlignment = VerticalAlignment.Center;
            _kindPillTb = new TextBlock { FontSize = 10.2, FontWeight = FontWeights.SemiBold };
            _kindPill.Child = _kindPillTb;
            titleLine.Children.Add(_kindPill);
            titleStack.Children.Add(titleLine);

            StackPanel connLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _connDot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            connLine.Children.Add(_connDot);
            _connTextTb = new TextBlock { FontSize = 11.0, VerticalAlignment = VerticalAlignment.Center };
            connLine.Children.Add(_connTextTb);
            titleStack.Children.Add(connLine);

            leftInfo.Children.Add(titleStack);
            hdrDp.Children.Add(leftInfo);
            _headerBar.Child = hdrDp;
            Grid.SetRow(_headerBar, 0);
            mainGrid.Children.Add(_headerBar);

            // Stats bar
            _statsBar = new Border();
            _statsBar.Padding = new Thickness(18, 7, 18, 7);
            _statsBar.BorderThickness = new Thickness(0, 0, 0, 1);
            DockPanel statsDp = new DockPanel();
            _threadIdTb = new TextBlock { FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_threadIdTb, Dock.Right);
            statsDp.Children.Add(_threadIdTb);
            _statsTb = new TextBlock { FontSize = 11.2, VerticalAlignment = VerticalAlignment.Center };
            statsDp.Children.Add(_statsTb);
            _statsBar.Child = statsDp;
            Grid.SetRow(_statsBar, 1);
            mainGrid.Children.Add(_statsBar);

            // Message list area
            Grid bodyGrid = new Grid();
            _scrollViewer = new ScrollViewer();
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scrollViewer.Padding = new Thickness(18, 14, 18, 14);
            _msgPanel = new StackPanel();
            _scrollViewer.Content = _msgPanel;
            bodyGrid.Children.Add(_scrollViewer);

            _emptyTb = new TextBlock();
            _emptyTb.FontSize = 12.5;
            _emptyTb.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyTb.VerticalAlignment = VerticalAlignment.Center;
            _emptyTb.TextAlignment = TextAlignment.Center;
            _emptyTb.TextWrapping = TextWrapping.Wrap;
            _emptyTb.Margin = new Thickness(32);
            bodyGrid.Children.Add(_emptyTb);

            Grid.SetRow(bodyGrid, 2);
            mainGrid.Children.Add(bodyGrid);

            // Subtle read-only footer
            _footerBar = new Border();
            _footerBar.Padding = new Thickness(18, 7, 18, 7);
            _footerBar.BorderThickness = new Thickness(0, 1, 0, 0);
            _footerTb = new TextBlock();
            _footerTb.Text = L.T("wxpane.readonly_hint");
            _footerTb.FontSize = 10.8;
            _footerTb.HorizontalAlignment = HorizontalAlignment.Center;
            _footerBar.Child = _footerTb;
            Grid.SetRow(_footerBar, 3);
            mainGrid.Children.Add(_footerBar);

            _rootBorder.Child = mainGrid;

            ApplyTheme(isDark);
            UpdateHeaderLabels();
            UpdateStats();
            UpdateConnectionStatus(null);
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

            if (active && !_initialLoaded && !_loading)
            {
                RefreshMessagesAsync();
            }
        }

        public void ApplyTheme(bool isDark)
        {
            _isDark = isDark;
            UiPalette p = UiPalette.ForDark(isDark, false);

            _rootBorder.Background = isDark ? new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D)) : new SolidColorBrush(Color.FromRgb(0xF6, 0xF7, 0xF9));
            _headerBar.Background = isDark ? new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26)) : Brushes.White;
            _headerBar.BorderBrush = p.Divider;
            _statsBar.Background = isDark ? new SolidColorBrush(Color.FromRgb(0x1A, 0x1C, 0x22)) : new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF5));
            _statsBar.BorderBrush = p.Divider;
            _footerBar.Background = _headerBar.Background;
            _footerBar.BorderBrush = p.Divider;

            _titleTb.Foreground = p.Ink;
            _connTextTb.Foreground = p.Minor;
            _statsTb.Foreground = p.Minor;
            _threadIdTb.Foreground = p.Minor;
            _emptyTb.Foreground = p.Minor;
            _footerTb.Foreground = p.Minor;

            _kindPill.Background = isDark ? new SolidColorBrush(Color.FromArgb(46, 34, 197, 94)) : new SolidColorBrush(Color.FromArgb(26, 22, 163, 74));
            _kindPillTb.Foreground = isDark ? new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC)) : new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));

            StyleHeaderBtn(_settingsBtn, p, false);
            StyleHeaderBtn(_packBtn, p, true);
            StyleHeaderBtn(_refreshBtn, p, false);
        }

        private static void StyleHeaderBtn(Button b, UiPalette p, bool primary)
        {
            b.BorderThickness = new Thickness(1);
            b.FontWeight = FontWeights.SemiBold;
            if (primary)
            {
                b.Background = p.PrimaryBtnBg;
                b.Foreground = p.PrimaryBtnFg;
                b.BorderBrush = p.PrimaryBtnBorder;
                b.Template = UiFactory.PillButtonTemplate(12, p.PrimaryBtnHoverBg, p.PrimaryBtnPressedBg, null, true);
            }
            else
            {
                b.Background = p.SecondaryBtnBg;
                b.Foreground = p.Ink;
                b.BorderBrush = p.SecondaryBtnBorder;
                b.Template = UiFactory.PillButtonTemplate(12, p.SecondaryBtnHoverBg, p.SecondaryBtnPressedBg, p.InputHoverBorder, true);
            }
        }

        public void UpdateHeaderLabels()
        {
            if (_appConfig == null) return;
            string name = !string.IsNullOrEmpty(_appConfig.Name) ? _appConfig.Name : "微信会话";
            string targetId = _appConfig.ChatCollector != null ? (_appConfig.ChatCollector.AgentWeChatTargetGroupId ?? string.Empty) : string.Empty;
            bool isGroup = targetId.EndsWith("@chatroom", StringComparison.OrdinalIgnoreCase);

            _titleTb.Text = name;
            _kindPillTb.Text = isGroup ? L.T("wxpane.kind_group") : L.T("wxpane.kind_direct");
            _threadIdTb.Text = targetId;
            if (!string.IsNullOrEmpty(name))
            {
                _avatarGlyph.Text = name.Substring(0, 1);
            }
        }

        public void UpdateConnectionStatus(AgentWeChatStatusSnapshot snap)
        {
            if (_disposed) return;
            if (snap == null && _manager != null && _manager.ChatCollector != null)
            {
                snap = _manager.ChatCollector.GetAgentWeChatStatus();
            }

            if (snap != null && snap.State == AgentWeChatConnectionState.Connected)
            {
                _connDot.Fill = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                _connTextTb.Text = L.T("collector.aw_status_connected");
            }
            else if (snap != null && snap.State == AgentWeChatConnectionState.Connecting)
            {
                _connDot.Fill = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
                _connTextTb.Text = L.T("collector.aw_status_connecting");
            }
            else if (snap != null && snap.State == AgentWeChatConnectionState.AuthError)
            {
                _connDot.Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                _connTextTb.Text = string.IsNullOrEmpty(snap.Message) ? L.T("collector.aw_status_auth_err") : snap.Message;
            }
            else
            {
                _connDot.Fill = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
                _connTextTb.Text = L.T("collector.aw_status_offline");
            }
        }

        public void UpdateStats()
        {
            if (_disposed) return;
            int msgs, imgs, files;
            AgentWeChatClient.GetCapturedCountsForApp(AppId, out msgs, out imgs, out files);
            _statsTb.Text = L.F("wxpane.stats_fmt", msgs, imgs, files);
        }

        public void RefreshMessagesAsync()
        {
            if (_disposed || _loading || _appConfig == null || _manager == null) return;
            string threadId = _appConfig.ChatCollector != null ? (_appConfig.ChatCollector.AgentWeChatTargetGroupId ?? string.Empty) : string.Empty;
            if (string.IsNullOrEmpty(threadId))
            {
                _emptyTb.Text = "尚未绑定微信会话，请点击右上角「打包设置」选择目标聊天。";
                _emptyTb.Visibility = Visibility.Visible;
                return;
            }

            _loading = true;
            _initialLoaded = true;
            _refreshBtn.IsEnabled = false;
            UpdateHeaderLabels();
            UpdateStats();
            UpdateConnectionStatus(null);
            if (_msgPanel.Children.Count == 0)
            {
                _emptyTb.Text = L.T("wxpane.loading");
                _emptyTb.Visibility = Visibility.Visible;
            }

            DockConfig cfg = _manager.Config;
            string baseUrl = cfg != null ? cfg.AgentWeChatBaseUrl : AgentWeChatClient.DefaultBaseUrl;
            string token = cfg != null ? cfg.AgentWeChatApiToken : string.Empty;
            string acctHint = cfg != null ? cfg.AgentWeChatAccountId : string.Empty;

            AgentWeChatClient.FetchRecentMessagesAsync(baseUrl, token, acctHint, threadId, 40)
                .ContinueWith(delegate(Task<List<AgentWeChatPreviewMessage>> t)
                {
                    _rootBorder.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _loading = false;
                        _refreshBtn.IsEnabled = true;
                        if (_disposed) return;

                        List<AgentWeChatPreviewMessage> list = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                        _msgPanel.Children.Clear();
                        _renderedIds.Clear();

                        if (list == null || list.Count == 0)
                        {
                            _emptyTb.Text = t.IsFaulted
                                ? "拉取历史消息失败，请确认 agent-wechat 已登录且在线。"
                                : L.T("wxpane.empty");
                            _emptyTb.Visibility = Visibility.Visible;
                            return;
                        }

                        _emptyTb.Visibility = Visibility.Collapsed;
                        for (int i = 0; i < list.Count; i++)
                        {
                            AddMessageBubble(list[i]);
                        }
                        _scrollViewer.ScrollToEnd();
                        UpdateStats();
                        UpdateConnectionStatus(null);
                    }));
                });
        }

        public void AppendLiveMessage(AgentWeChatPreviewMessage msg)
        {
            if (_disposed || msg == null) return;
            if (!_rootBorder.Dispatcher.CheckAccess())
            {
                _rootBorder.Dispatcher.BeginInvoke(new Action(delegate() { AppendLiveMessage(msg); }));
                return;
            }

            AddMessageBubble(msg);
            _emptyTb.Visibility = Visibility.Collapsed;
            while (_msgPanel.Children.Count > 150)
            {
                _msgPanel.Children.RemoveAt(0);
            }
            _scrollViewer.ScrollToEnd();
            UpdateStats();
        }

        private void AddMessageBubble(AgentWeChatPreviewMessage msg)
        {
            if (msg == null) return;
            string key = !string.IsNullOrEmpty(msg.Id) ? msg.Id : (msg.TimestampLocal.Ticks + "|" + msg.Sender + "|" + msg.Body);
            if (!_renderedIds.Add(key)) return;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(10);
            card.Padding = new Thickness(12, 8, 12, 8);
            card.Margin = new Thickness(msg.IsOutgoing ? 48 : 0, 0, msg.IsOutgoing ? 0 : 48, 8);
            card.HorizontalAlignment = msg.IsOutgoing ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            card.MaxWidth = 580;

            if (msg.IsOutgoing)
            {
                card.Background = _isDark
                    ? new SolidColorBrush(Color.FromArgb(62, 59, 130, 246))
                    : new SolidColorBrush(Color.FromArgb(30, 59, 130, 246));
                card.BorderBrush = _isDark
                    ? new SolidColorBrush(Color.FromArgb(95, 96, 165, 250))
                    : new SolidColorBrush(Color.FromArgb(70, 59, 130, 246));
            }
            else
            {
                card.Background = _isDark
                    ? new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x2E))
                    : Brushes.White;
                card.BorderBrush = _isDark
                    ? new SolidColorBrush(Color.FromArgb(30, 255, 255, 255))
                    : new SolidColorBrush(Color.FromArgb(20, 0, 0, 0));
            }
            card.BorderThickness = new Thickness(1);

            StackPanel sp = new StackPanel();
            TextBlock meta = new TextBlock();
            meta.Text = string.Format("[{0:HH:mm}]  {1}", msg.TimestampLocal, string.IsNullOrEmpty(msg.Sender) ? "对方" : msg.Sender);
            meta.FontSize = 10.6;
            meta.FontWeight = FontWeights.SemiBold;
            meta.Foreground = _isDark ? new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD)) : new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
            if (!msg.IsOutgoing)
            {
                meta.Foreground = _isDark ? new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF)) : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            }
            sp.Children.Add(meta);

            TextBlock body = new TextBlock();
            body.Text = msg.Body ?? string.Empty;
            body.FontSize = 12.6;
            body.Foreground = _isDark ? new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)) : new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27));
            body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 3, 0, 0);
            sp.Children.Add(body);

            card.Child = sp;
            _msgPanel.Children.Add(card);
        }

        public void Dispose()
        {
            _disposed = true;
            _rootBorder.Visibility = Visibility.Collapsed;
        }
    }
}
