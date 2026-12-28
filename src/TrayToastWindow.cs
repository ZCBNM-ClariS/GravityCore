// GravityCore v1.2.4 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WindowDockHub
{
    public enum TrayToastCategory
    {
        BrowserWeb = 0,
        BrowserDownload = 1,
        AiDone = 2,
        AiWaiting = 3,
        ChatMessage = 4,
        AppError = 5
    }

    public class UnifiedTrayToastInfo
    {
        public string AppId { get; set; }
        public TrayToastCategory Category { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public ImageSource IconSource { get; set; }
        public string FaviconLocalPath { get; set; }
        public int DurationSeconds { get; set; }
        public string ThrottleKey { get; set; }

        public UnifiedTrayToastInfo()
        {
            DurationSeconds = 5;
        }
    }

    public static class TrayToastManager
    {
        private const int MaxVisibleToasts = 3;
        private const double StackGapDip = 10.0;
        private const double RightMarginDip = 16.0;
        private const double BottomMarginDip = 16.0;
        private const int DefaultThrottleSeconds = 6;

        private static readonly object _lock = new object();
        private static readonly List<Window> _activeToasts = new List<Window>();
        private static readonly Dictionary<string, DateTime> _lastShownUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public static bool CanShow(string throttleKey, int throttleSeconds, bool doNotDisturb)
        {
            if (doNotDisturb) return false;
            if (string.IsNullOrEmpty(throttleKey)) return true;

            int windowSec = throttleSeconds > 0 ? throttleSeconds : DefaultThrottleSeconds;
            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                DateTime last;
                if (_lastShownUtc.TryGetValue(throttleKey, out last))
                {
                    if ((nowUtc - last).TotalSeconds < windowSec)
                        return false;
                }
                _lastShownUtc[throttleKey] = nowUtc;
                if (_lastShownUtc.Count > 200)
                {
                    List<string> stale = new List<string>();
                    foreach (KeyValuePair<string, DateTime> kv in _lastShownUtc)
                    {
                        if ((nowUtc - kv.Value).TotalMinutes > 10.0)
                            stale.Add(kv.Key);
                    }
                    for (int i = 0; i < stale.Count; i++) _lastShownUtc.Remove(stale[i]);
                }
            }
            return true;
        }

        public static void Show(UnifiedTrayToastInfo info, bool doNotDisturb, Action<string> onClickApp)
        {
            Show(info, doNotDisturb, DefaultThrottleSeconds, onClickApp);
        }

        public static void Show(UnifiedTrayToastInfo info, bool doNotDisturb, int throttleSeconds, Action<string> onClickApp)
        {
            if (info == null || doNotDisturb) return;
            string key = !string.IsNullOrEmpty(info.ThrottleKey)
                ? info.ThrottleKey
                : ((info.AppId ?? string.Empty) + "|" + info.Category.ToString());
            if (!CanShow(key, throttleSeconds, doNotDisturb)) return;

            try
            {
                TrayToastWindow toast = new TrayToastWindow(info, onClickApp);
                toast.Show();
            }
            catch { }
        }

        public static void RegisterToastWindow(Window win)
        {
            if (win == null) return;
            Window evicted = null;
            lock (_lock)
            {
                if (!_activeToasts.Contains(win))
                    _activeToasts.Add(win);
                while (_activeToasts.Count > MaxVisibleToasts)
                {
                    evicted = _activeToasts[0];
                    _activeToasts.RemoveAt(0);
                    break;
                }
            }
            if (evicted != null)
            {
                try
                {
                    evicted.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        try { evicted.Close(); } catch { }
                    }));
                }
                catch { }
            }
            RepositionAll(win.Dispatcher);
        }

        public static void UnregisterToastWindow(Window win)
        {
            if (win == null) return;
            bool removed;
            lock (_lock)
            {
                removed = _activeToasts.Remove(win);
            }
            if (removed)
            {
                RepositionAll(win.Dispatcher);
            }
        }

        public static void RepositionAll(Dispatcher fallbackDispatcher)
        {
            List<Window> snapshot;
            lock (_lock)
            {
                for (int i = _activeToasts.Count - 1; i >= 0; i--)
                {
                    if (_activeToasts[i] == null || !_activeToasts[i].IsLoaded)
                        _activeToasts.RemoveAt(i);
                }
                snapshot = new List<Window>(_activeToasts);
            }
            if (snapshot.Count == 0) return;

            Dispatcher disp = fallbackDispatcher ?? snapshot[0].Dispatcher;
            if (disp == null) return;

            Action layout = delegate()
            {
                Rect wa = SystemParameters.WorkArea;
                double cursorBottom = wa.Bottom - BottomMarginDip;
                for (int i = snapshot.Count - 1; i >= 0; i--)
                {
                    Window w = snapshot[i];
                    if (w == null || !w.IsLoaded) continue;
                    double h = w.ActualHeight > 1 ? w.ActualHeight : (w.Height > 1 ? w.Height : 68.0);
                    double width = w.ActualWidth > 1 ? w.ActualWidth : (w.Width > 1 ? w.Width : 316.0);
                    w.Left = wa.Right - width - RightMarginDip;
                    w.Top = Math.Max(wa.Top + 12.0, cursorBottom - h);
                    cursorBottom = w.Top - StackGapDip;
                }
            };

            if (disp.CheckAccess()) layout();
            else disp.BeginInvoke(layout);
        }
    }

    public class TrayToastWindow : Window
    {
        private readonly DispatcherTimer _closeTimer;
        private readonly Action<string> _onClickApp;
        private readonly string _appId;
        private bool _closingAnim;

        public TrayToastWindow(BrowserNotificationInfo info, Action<string> onClickApp)
            : this(ConvertBrowserInfo(info), onClickApp)
        {
        }

        public TrayToastWindow(UnifiedTrayToastInfo info, Action<string> onClickApp)
        {
            _appId = info != null ? info.AppId : string.Empty;
            _onClickApp = onClickApp;

            TrayToastCategory category = info != null ? info.Category : TrayToastCategory.BrowserWeb;
            Color accentColor = GetAccentColor(category);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            Width = 318;
            SizeToContent = SizeToContent.Height;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = new SolidColorBrush(Color.FromArgb(244, 24, 24, 30));
            card.BorderBrush = category == TrayToastCategory.AppError
                ? new SolidColorBrush(Color.FromArgb(150, 239, 68, 68))
                : new SolidColorBrush(Color.FromArgb(82, 255, 255, 255));
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(0);
            card.ClipToBounds = true;
            card.Cursor = Cursors.Hand;
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.45
            };

            Grid shell = new Grid();
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3.5) });
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border stripe = new Border();
            stripe.Background = new SolidColorBrush(accentColor);
            Grid.SetColumn(stripe, 0);
            shell.Children.Add(stripe);

            DockPanel row = new DockPanel();
            row.LastChildFill = true;
            row.Margin = new Thickness(12, 11, 10, 11);

            Border iconBox = new Border();
            iconBox.Width = 34;
            iconBox.Height = 34;
            iconBox.CornerRadius = new CornerRadius(8);
            iconBox.Background = new SolidColorBrush(Color.FromArgb(38, accentColor.R, accentColor.G, accentColor.B));
            iconBox.Margin = new Thickness(0, 0, 11, 0);
            iconBox.VerticalAlignment = VerticalAlignment.Center;

            ImageSource iconImg = (info != null && info.IconSource != null)
                ? info.IconSource
                : LoadFavicon(info != null ? info.FaviconLocalPath : null);

            if (iconImg != null)
            {
                Image img = new Image();
                img.Source = iconImg;
                img.Width = 22;
                img.Height = 22;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconBox.Child = img;
            }
            else
            {
                SolidColorBrush fallbackBrush = new SolidColorBrush(accentColor);
                fallbackBrush.Freeze();
                iconBox.Child = CreateFallbackIcon(category, fallbackBrush);
            }
            DockPanel.SetDock(iconBox, Dock.Left);
            row.Children.Add(iconBox);

            Button closeBtn = new Button();
            closeBtn.Content = VectorIcons.CloseIcon(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)));
            closeBtn.Width = 22;
            closeBtn.Height = 22;
            closeBtn.Background = Brushes.Transparent;
            closeBtn.BorderThickness = new Thickness(0);
            closeBtn.Cursor = Cursors.Hand;
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            closeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                FadeOutAndClose();
            };
            DockPanel.SetDock(closeBtn, Dock.Right);
            row.Children.Add(closeBtn);

            StackPanel texts = new StackPanel();
            texts.VerticalAlignment = VerticalAlignment.Center;

            TextBlock title = new TextBlock();
            title.Text = info != null && !string.IsNullOrEmpty(info.Title) ? info.Title : L.T("app.name");
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);

            if (info != null && !string.IsNullOrEmpty(info.Subtitle))
            {
                TextBlock sub = new TextBlock();
                sub.Text = info.Subtitle;
                sub.FontSize = 11.4;
                sub.Foreground = new SolidColorBrush(Color.FromArgb(198, 226, 232, 240));
                sub.TextWrapping = TextWrapping.Wrap;
                sub.MaxHeight = 36;
                sub.TextTrimming = TextTrimming.CharacterEllipsis;
                sub.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(sub);
            }

            row.Children.Add(texts);
            Grid.SetColumn(row, 1);
            shell.Children.Add(row);

            card.Child = shell;
            Content = card;

            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_onClickApp != null && !string.IsNullOrEmpty(_appId))
                    _onClickApp(_appId);
                FadeOutAndClose();
            };

            int sec = (info != null && info.DurationSeconds >= 3) ? info.DurationSeconds : 5;
            _closeTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _closeTimer.Interval = TimeSpan.FromSeconds(sec);
            _closeTimer.Tick += delegate(object s, EventArgs e)
            {
                _closeTimer.Stop();
                FadeOutAndClose();
            };

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                TrayToastManager.RegisterToastWindow(this);
                Opacity = 0.0;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
                _closeTimer.Start();
            };
            Closed += delegate(object s, EventArgs e)
            {
                TrayToastManager.UnregisterToastWindow(this);
            };
        }

        private static UnifiedTrayToastInfo ConvertBrowserInfo(BrowserNotificationInfo info)
        {
            UnifiedTrayToastInfo u = new UnifiedTrayToastInfo();
            if (info == null) return u;
            u.AppId = info.AppId;
            u.Category = TrayToastCategory.BrowserWeb;
            string source = !string.IsNullOrEmpty(info.SiteName)
                ? info.SiteName
                : (!string.IsNullOrEmpty(info.Domain) ? info.Domain : "Browser");
            int cnt = Math.Max(1, info.UnreadCount);
            u.Title = L.F("tray.notif_count", source, cnt);
            if (!string.IsNullOrEmpty(info.PageTitle) &&
                !string.Equals(info.PageTitle, source, StringComparison.OrdinalIgnoreCase))
            {
                u.Subtitle = info.PageTitle;
            }
            u.FaviconLocalPath = info.FaviconLocalPath;
            u.DurationSeconds = 5;
            u.ThrottleKey = (info.AppId ?? string.Empty) + "|BrowserWeb|" + source;
            return u;
        }

        private static Color GetAccentColor(TrayToastCategory category)
        {
            switch (category)
            {
                case TrayToastCategory.AiDone: return Color.FromRgb(0x22, 0xC5, 0x5E);
                case TrayToastCategory.AiWaiting: return Color.FromRgb(0xF5, 0x9E, 0x0B);
                case TrayToastCategory.BrowserDownload: return Color.FromRgb(0x38, 0xBD, 0xF8);
                case TrayToastCategory.AppError: return Color.FromRgb(0xEF, 0x44, 0x44);
                case TrayToastCategory.ChatMessage: return Color.FromRgb(0x60, 0xA5, 0xFA);
                default: return Color.FromRgb(0x60, 0xA5, 0xFA);
            }
        }

        private static UIElement CreateFallbackIcon(TrayToastCategory category, Brush brush)
        {
            switch (category)
            {
                case TrayToastCategory.BrowserDownload:
                    return VectorIcons.DownloadDoneIcon(brush, 18);
                case TrayToastCategory.AppError:
                    return VectorIcons.ErrorAlertIcon(brush, 18);
                case TrayToastCategory.AiDone:
                case TrayToastCategory.AiWaiting:
                    return VectorIcons.AiSparkIcon(brush, 18);
                default:
                    return VectorIcons.WebGlobeIcon(brush, 18);
            }
        }

        private void FadeOutAndClose()
        {
            if (_closingAnim) return;
            _closingAnim = true;
            _closeTimer.Stop();
            DoubleAnimation anim = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(160));
            anim.Completed += delegate(object s, EventArgs e)
            {
                try { Close(); } catch { }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        private static ImageSource LoadFavicon(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }
    }
}
