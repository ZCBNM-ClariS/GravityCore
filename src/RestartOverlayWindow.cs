// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace WindowDockHub
{
    public class RestartOverlayWindow : Window
    {
        private readonly RotateTransform _rotate;
        private bool _closing;

        public RestartOverlayWindow(string appName, RectPx screenRectPx, double dpiScale)
        {
            if (dpiScale <= 0.01) dpiScale = 1.0;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Black;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;

            Left = screenRectPx.Left / dpiScale;
            Top = screenRectPx.Top / dpiScale;
            Width = Math.Max(120, screenRectPx.Width / dpiScale);
            Height = Math.Max(120, screenRectPx.Height / dpiScale);
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            Grid root = new Grid();
            root.Background = Brushes.Black;

            StackPanel center = new StackPanel();
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.VerticalAlignment = VerticalAlignment.Center;

            Canvas spinner = new Canvas();
            spinner.Width = 44;
            spinner.Height = 44;
            spinner.HorizontalAlignment = HorizontalAlignment.Center;
            spinner.RenderTransformOrigin = new Point(0.5, 0.5);
            _rotate = new RotateTransform(0);
            spinner.RenderTransform = _rotate;

            Ellipse track = new Ellipse();
            track.Width = 40;
            track.Height = 40;
            track.Stroke = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
            track.StrokeThickness = 3.2;
            Canvas.SetLeft(track, 2);
            Canvas.SetTop(track, 2);
            spinner.Children.Add(track);

            Path arc = new Path();
            arc.Stroke = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            arc.StrokeThickness = 3.2;
            arc.StrokeStartLineCap = PenLineCap.Round;
            arc.StrokeEndLineCap = PenLineCap.Round;
            PathFigure fig = new PathFigure();
            fig.StartPoint = new Point(22, 2);
            fig.Segments.Add(new ArcSegment(new Point(42, 22), new Size(20, 20), 0, false, SweepDirection.Clockwise, true));
            PathGeometry geo = new PathGeometry();
            geo.Figures.Add(fig);
            arc.Data = geo;
            spinner.Children.Add(arc);

            center.Children.Add(spinner);

            TextBlock title = new TextBlock();
            title.Text = L.F("restart.title", appName ?? string.Empty);
            title.FontSize = 15;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Margin = new Thickness(0, 16, 0, 4);
            center.Children.Add(title);

            TextBlock sub = new TextBlock();
            sub.Text = L.T("restart.subtitle");
            sub.FontSize = 12;
            sub.Foreground = new SolidColorBrush(Color.FromArgb(180, 203, 213, 225));
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            center.Children.Add(sub);

            root.Children.Add(center);
            Content = root;

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                DoubleAnimation spin = new DoubleAnimation(0.0, 360.0, TimeSpan.FromMilliseconds(900));
                spin.RepeatBehavior = RepeatBehavior.Forever;
                _rotate.BeginAnimation(RotateTransform.AngleProperty, spin);
            };
        }

        public void SyncRect(RectPx screenRectPx, double dpiScale)
        {
            if (_closing) return;
            if (dpiScale <= 0.01) dpiScale = 1.0;
            Left = screenRectPx.Left / dpiScale;
            Top = screenRectPx.Top / dpiScale;
            Width = Math.Max(120, screenRectPx.Width / dpiScale);
            Height = Math.Max(120, screenRectPx.Height / dpiScale);
        }

        public void FadeOutAndClose()
        {
            if (_closing) return;
            _closing = true;
            DoubleAnimation anim = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(200));
            anim.Completed += delegate(object s, EventArgs e)
            {
                try { Close(); } catch { }
            };
            BeginAnimation(OpacityProperty, anim);
        }
    }
}
