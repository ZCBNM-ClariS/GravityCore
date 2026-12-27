// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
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
    public class TrayToastWindow : Window
    {
        private readonly DispatcherTimer _closeTimer;
        private readonly Action<string> _onClickApp;
        private readonly string _appId;

        public TrayToastWindow(BrowserNotificationInfo info, Action<string> onClickApp)
        {
            _appId = info != null ? info.AppId : string.Empty;
            _onClickApp = onClickApp;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            Width = 312;
            SizeToContent = SizeToContent.Height;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = new SolidColorBrush(Color.FromArgb(242, 24, 24, 29));
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(14, 12, 12, 12);
            card.Cursor = Cursors.Hand;
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.45
            };

            DockPanel row = new DockPanel();
            row.LastChildFill = true;

            Border iconBox = new Border();
            iconBox.Width = 34;
            iconBox.Height = 34;
            iconBox.CornerRadius = new CornerRadius(8);
            iconBox.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            iconBox.Margin = new Thickness(0, 0, 12, 0);
            iconBox.VerticalAlignment = VerticalAlignment.Center;

            ImageSource fav = LoadFavicon(info != null ? info.FaviconLocalPath : null);
            if (fav != null)
            {
                Image img = new Image();
                img.Source = fav;
                img.Width = 22;
                img.Height = 22;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconBox.Child = img;
            }
            else
            {
                iconBox.Child = VectorIcons.WebGlobeIcon(new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)), 18);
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

            string source = (info != null && !string.IsNullOrEmpty(info.SiteName))
                ? info.SiteName
                : (info != null && !string.IsNullOrEmpty(info.Domain) ? info.Domain : "Browser");
            int cnt = info != null ? Math.Max(1, info.UnreadCount) : 1;

            TextBlock title = new TextBlock();
            title.Text = L.F("tray.notif_count", source, cnt);
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);

            if (info != null && !string.IsNullOrEmpty(info.PageTitle) &&
                !string.Equals(info.PageTitle, source, StringComparison.OrdinalIgnoreCase))
            {
                TextBlock sub = new TextBlock();
                sub.Text = info.PageTitle;
                sub.FontSize = 11.5;
                sub.Foreground = new SolidColorBrush(Color.FromArgb(190, 226, 232, 240));
                sub.TextTrimming = TextTrimming.CharacterEllipsis;
                sub.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(sub);
            }

            row.Children.Add(texts);
            card.Child = row;
            Content = card;

            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_onClickApp != null && !string.IsNullOrEmpty(_appId))
                    _onClickApp(_appId);
                FadeOutAndClose();
            };

            _closeTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _closeTimer.Interval = TimeSpan.FromSeconds(5);
            _closeTimer.Tick += delegate(object s, EventArgs e)
            {
                _closeTimer.Stop();
                FadeOutAndClose();
            };

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                PositionBottomRight();
                Opacity = 0.0;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
                _closeTimer.Start();
            };
        }

        private void PositionBottomRight()
        {
            Rect wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 16;
            Top = wa.Bottom - ActualHeight - 16;
        }

        private void FadeOutAndClose()
        {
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
