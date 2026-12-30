// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace WindowDockHub
{
    public class RadialMenuWindow : Window
    {
        private class SlotItem
        {
            public ManagedAppState State;
            public Border Disc;
            public ScaleTransform Scale;
            public Point Center;
            public double Radius;
        }

        private const int MaxRing1 = 10;
        private const int MaxPerPage = 20;
        private const double CanvasSize = 230.0;
        private const double ItemSize = 26.0;

        private readonly List<ManagedAppState> _allApps;
        private readonly UiPalette _palette;
        private readonly Action<string> _onSelect;
        private readonly Action _onClosedCallback;

        private readonly Canvas _canvas;
        private readonly List<SlotItem> _slots = new List<SlotItem>();
        private int _page;
        private int _hoveredIndex = -1;
        private bool _closing;

        public RadialMenuWindow(
            List<ManagedAppState> apps,
            UiPalette palette,
            double centerScreenDipX,
            double centerScreenDipY,
            Action<string> onSelect,
            Action onClosedCallback)
        {
            _allApps = apps ?? new List<ManagedAppState>();
            _palette = palette;
            _onSelect = onSelect;
            _onClosedCallback = onClosedCallback;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = CanvasSize;
            Height = CanvasSize;
            Left = centerScreenDipX - CanvasSize / 2.0;
            Top = centerScreenDipY - CanvasSize / 2.0;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            _canvas = new Canvas();
            _canvas.Width = CanvasSize;
            _canvas.Height = CanvasSize;
            _canvas.Background = Brushes.Transparent;
            Content = _canvas;

            BuildPage();

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                UpdateHover(e.GetPosition(_canvas));
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                CommitHoverAndClose();
            };
            MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                int pageCount = Math.Max(1, (int)Math.Ceiling(_allApps.Count / (double)MaxPerPage));
                if (pageCount <= 1) return;
                _page = (_page + (e.Delta > 0 ? -1 : 1) + pageCount) % pageCount;
                BuildPage();
            };
            Deactivated += delegate(object s, EventArgs e)
            {
                SafeClose();
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) SafeClose();
            };
            Loaded += delegate(object s, RoutedEventArgs e)
            {
                Opacity = 0.0;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(110)));
            };
        }

        private void BuildPage()
        {
            _canvas.Children.Clear();
            _slots.Clear();
            _hoveredIndex = -1;

            double cx = CanvasSize / 2.0;
            double cy = CanvasSize / 2.0;

            // Subtle compact center anchor dot (no text, no chrome)
            Ellipse centerDot = new Ellipse();
            centerDot.Width = 6;
            centerDot.Height = 6;
            centerDot.Fill = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
            Canvas.SetLeft(centerDot, cx - 3);
            Canvas.SetTop(centerDot, cy - 3);
            _canvas.Children.Add(centerDot);

            int start = _page * MaxPerPage;
            int count = Math.Min(MaxPerPage, Math.Max(0, _allApps.Count - start));
            if (count == 0) return;

            int ring1Count = Math.Min(count, MaxRing1);
            int ring2Count = Math.Max(0, count - MaxRing1);

            double r1 = ring1Count <= 6 ? 34.0 : 44.0;
            double r2 = 76.0;

            // Subtle translucent ring guide behind icons
            AddRingBackdrop(cx, cy, r1);
            if (ring2Count > 0) AddRingBackdrop(cx, cy, r2);

            for (int i = 0; i < ring1Count; i++)
            {
                double angle = -Math.PI / 2.0 + (2.0 * Math.PI * i / ring1Count);
                AddSlot(_allApps[start + i], cx + r1 * Math.Cos(angle), cy + r1 * Math.Sin(angle));
            }
            for (int i = 0; i < ring2Count; i++)
            {
                double angle = -Math.PI / 2.0 + (2.0 * Math.PI * i / ring2Count);
                AddSlot(_allApps[start + MaxRing1 + i], cx + r2 * Math.Cos(angle), cy + r2 * Math.Sin(angle));
            }
        }

        private void AddRingBackdrop(double cx, double cy, double r)
        {
            Ellipse guide = new Ellipse();
            guide.Width = r * 2.0;
            guide.Height = r * 2.0;
            guide.Stroke = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));
            guide.StrokeThickness = 1.0;
            guide.IsHitTestVisible = false;
            Canvas.SetLeft(guide, cx - r);
            Canvas.SetTop(guide, cy - r);
            _canvas.Children.Add(guide);
        }

        private void AddSlot(ManagedAppState st, double x, double y)
        {
            Border disc = new Border();
            disc.Width = ItemSize;
            disc.Height = ItemSize;
            disc.CornerRadius = new CornerRadius(ItemSize / 2.0);
            disc.Background = new SolidColorBrush(Color.FromArgb(230, 26, 28, 34));
            disc.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            disc.BorderThickness = new Thickness(1.2);
            disc.RenderTransformOrigin = new Point(0.5, 0.5);
            ScaleTransform sc = new ScaleTransform(1.0, 1.0);
            disc.RenderTransform = sc;
            disc.Cursor = Cursors.Hand;

            if (st != null && st.IconSource != null)
            {
                Image img = new Image();
                img.Source = st.IconSource;
                img.Width = 17;
                img.Height = 17;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                disc.Child = img;
            }
            else if (st != null && st.Config != null && st.Config.IsWebView)
            {
                disc.Child = VectorIcons.WebGlobeIcon(_palette.Accent, 14);
            }
            else
            {
                TextBlock tb = new TextBlock();
                string nm = (st != null && st.Config != null) ? st.Config.Name : "?";
                tb.Text = string.IsNullOrEmpty(nm) ? "?" : nm.Substring(0, 1);
                tb.FontSize = 13;
                tb.FontWeight = FontWeights.Medium;
                tb.Foreground = Brushes.White;
                tb.HorizontalAlignment = HorizontalAlignment.Center;
                tb.VerticalAlignment = VerticalAlignment.Center;
                disc.Child = tb;
            }

            Canvas.SetLeft(disc, x - ItemSize / 2.0);
            Canvas.SetTop(disc, y - ItemSize / 2.0);
            _canvas.Children.Add(disc);

            SlotItem item = new SlotItem();
            item.State = st;
            item.Disc = disc;
            item.Scale = sc;
            item.Center = new Point(x, y);
            item.Radius = ItemSize / 2.0;
            _slots.Add(item);
        }

        public void UpdateHoverFromScreenPx(int screenPxX, int screenPxY, double dpiScale)
        {
            if (dpiScale <= 0.01) dpiScale = 1.0;
            double dipX = screenPxX / dpiScale - Left;
            double dipY = screenPxY / dpiScale - Top;
            UpdateHover(new Point(dipX, dipY));
        }

        private void UpdateHover(Point posInCanvas)
        {
            int best = -1;
            double bestDist = 26.0; // forgiving hit radius around compact icon
            for (int i = 0; i < _slots.Count; i++)
            {
                double dx = posInCanvas.X - _slots[i].Center.X;
                double dy = posInCanvas.Y - _slots[i].Center.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }

            if (best == _hoveredIndex) return;
            _hoveredIndex = best;

            TimeSpan dur = TimeSpan.FromMilliseconds(95);
            for (int i = 0; i < _slots.Count; i++)
            {
                SlotItem s = _slots[i];
                bool isHit = (i == _hoveredIndex);
                double target = isHit ? 1.24 : 1.0;
                s.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, dur));
                s.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(target, dur));
                s.Disc.BorderBrush = isHit
                    ? _palette.Indicator
                    : new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
                s.Disc.BorderThickness = new Thickness(isHit ? 2.0 : 1.2);
                Panel.SetZIndex(s.Disc, isHit ? 20 : 1);
            }
        }

        public void CommitHoverAndClose()
        {
            if (_closing) return;
            string pickedId = null;
            if (_hoveredIndex >= 0 && _hoveredIndex < _slots.Count &&
                _slots[_hoveredIndex].State != null && _slots[_hoveredIndex].State.Config != null)
            {
                pickedId = _slots[_hoveredIndex].State.Config.Id;
            }
            SafeClose();
            if (!string.IsNullOrEmpty(pickedId) && _onSelect != null)
            {
                _onSelect(pickedId);
            }
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
            if (_onClosedCallback != null) _onClosedCallback();
        }
    }
}
