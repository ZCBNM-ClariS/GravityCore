using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace WindowDockHub
{
    public class AppAvatarBadge : Grid
    {
        private readonly double _circleSize;
        private readonly double _iconSize;
        private readonly double _badgeSize;
        private readonly double _badgeStrokeThickness;
        private readonly double _ringThickness;

        private readonly Border _circleBorder;
        private readonly Ellipse _selectionRing;
        private readonly Ellipse _topLeftDot;
        private readonly SolidColorBrush _topLeftFill;

        private readonly Grid _bottomRightHost;
        private readonly ScaleTransform _bottomRightScale;
        private readonly Ellipse _workDot;
        private readonly SolidColorBrush _workDotFill;

        private readonly Grid _spinnerHost;
        private readonly RotateTransform _spinnerRotate;
        private readonly Ellipse _spinnerBg;
        private readonly Ellipse _spinnerTrack;
        private readonly Path _spinnerArc;

        private bool _isActive;
        private bool _isSelected;
        private AppWorkStatus _workStatus;
        private bool _stateInitialized;
        private bool _spinnerRunning;
        private int _hideAnimToken;

        public bool IsActive
        {
            get { return _isActive; }
        }

        public AppWorkStatus WorkStatus
        {
            get { return _workStatus; }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
        }

        public AppAvatarBadge(
            double hostSize,
            double circleSize,
            double iconSize,
            double badgeSize,
            double badgeStrokeThickness,
            Brush badgeStrokeBrush)
        {
            _circleSize = circleSize;
            _iconSize = iconSize;
            _badgeSize = badgeSize;
            _badgeStrokeThickness = badgeStrokeThickness;
            _ringThickness = circleSize >= 36.0 ? 2.4 : 1.6;
            _workStatus = AppWorkStatus.Idle;

            Width = hostSize;
            Height = hostSize;
            ClipToBounds = false;

            _circleBorder = new Border();
            _circleBorder.Width = _circleSize;
            _circleBorder.Height = _circleSize;
            _circleBorder.CornerRadius = new CornerRadius(_circleSize / 2.0);
            _circleBorder.HorizontalAlignment = HorizontalAlignment.Center;
            _circleBorder.VerticalAlignment = VerticalAlignment.Center;
            _circleBorder.SnapsToDevicePixels = true;
            Children.Add(_circleBorder);

            _selectionRing = new Ellipse();
            _selectionRing.Width = _circleSize;
            _selectionRing.Height = _circleSize;
            _selectionRing.StrokeThickness = _ringThickness;
            _selectionRing.HorizontalAlignment = HorizontalAlignment.Center;
            _selectionRing.VerticalAlignment = VerticalAlignment.Center;
            _selectionRing.IsHitTestVisible = false;
            _selectionRing.Opacity = 0.0;
            Children.Add(_selectionRing);

            double edgeMargin = circleSize >= 36.0 ? 1.0 : 0.5;

            // Top-left badge: running / stopped status (green #22c55e or gray #6b7280)
            _topLeftFill = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            _topLeftDot = new Ellipse();
            _topLeftDot.Width = _badgeSize;
            _topLeftDot.Height = _badgeSize;
            _topLeftDot.Fill = _topLeftFill;
            _topLeftDot.Stroke = badgeStrokeBrush;
            _topLeftDot.StrokeThickness = _badgeStrokeThickness;
            _topLeftDot.HorizontalAlignment = HorizontalAlignment.Left;
            _topLeftDot.VerticalAlignment = VerticalAlignment.Top;
            _topLeftDot.Margin = new Thickness(edgeMargin, edgeMargin, 0, 0);
            _topLeftDot.IsHitTestVisible = false;
            Children.Add(_topLeftDot);

            // Bottom-right badge container: work / mode status
            _bottomRightHost = new Grid();
            _bottomRightHost.HorizontalAlignment = HorizontalAlignment.Right;
            _bottomRightHost.VerticalAlignment = VerticalAlignment.Bottom;
            _bottomRightHost.Margin = new Thickness(0, 0, edgeMargin * 0.5, edgeMargin * 0.5);
            _bottomRightHost.IsHitTestVisible = false;
            _bottomRightHost.Visibility = Visibility.Collapsed;
            _bottomRightHost.Opacity = 0.0;
            _bottomRightHost.RenderTransformOrigin = new Point(0.5, 0.5);
            _bottomRightScale = new ScaleTransform(0.5, 0.5);
            _bottomRightHost.RenderTransform = _bottomRightScale;

            _workDotFill = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
            _workDot = new Ellipse();
            _workDot.Width = _badgeSize;
            _workDot.Height = _badgeSize;
            _workDot.Fill = _workDotFill;
            _workDot.Stroke = badgeStrokeBrush;
            _workDot.StrokeThickness = _badgeStrokeThickness;
            _workDot.HorizontalAlignment = HorizontalAlignment.Center;
            _workDot.VerticalAlignment = VerticalAlignment.Center;
            _workDot.Visibility = Visibility.Collapsed;
            _bottomRightHost.Children.Add(_workDot);

            // Spinner layer (for AppWorkStatus.Working)
            double spinnerOuter = _badgeSize + 2.6;
            double spinnerRingSize = Math.Max(6.5, _badgeSize - 1.2);
            double spinnerStroke = circleSize >= 36.0 ? 1.85 : 1.55;
            double trackStroke = circleSize >= 36.0 ? 1.7 : 1.4;

            _spinnerHost = new Grid();
            _spinnerHost.Width = spinnerOuter;
            _spinnerHost.Height = spinnerOuter;
            _spinnerHost.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerHost.VerticalAlignment = VerticalAlignment.Center;
            _spinnerHost.Visibility = Visibility.Collapsed;

            _spinnerBg = new Ellipse();
            _spinnerBg.Width = spinnerOuter;
            _spinnerBg.Height = spinnerOuter;
            _spinnerBg.Fill = badgeStrokeBrush;
            _spinnerBg.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerBg.VerticalAlignment = VerticalAlignment.Center;
            _spinnerHost.Children.Add(_spinnerBg);

            _spinnerTrack = new Ellipse();
            _spinnerTrack.Width = spinnerRingSize;
            _spinnerTrack.Height = spinnerRingSize;
            _spinnerTrack.StrokeThickness = trackStroke;
            _spinnerTrack.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerTrack.VerticalAlignment = VerticalAlignment.Center;
            _spinnerHost.Children.Add(_spinnerTrack);

            Canvas arcCanvas = new Canvas();
            arcCanvas.Width = spinnerOuter;
            arcCanvas.Height = spinnerOuter;
            arcCanvas.RenderTransformOrigin = new Point(0.5, 0.5);
            _spinnerRotate = new RotateTransform(0.0);
            arcCanvas.RenderTransform = _spinnerRotate;

            _spinnerArc = new Path();
            _spinnerArc.Data = BuildArcGeometry(spinnerOuter / 2.0, spinnerOuter / 2.0, spinnerRingSize / 2.0, -90.0, 260.0);
            _spinnerArc.StrokeThickness = spinnerStroke;
            _spinnerArc.StrokeStartLineCap = PenLineCap.Round;
            _spinnerArc.StrokeEndLineCap = PenLineCap.Round;
            arcCanvas.Children.Add(_spinnerArc);
            _spinnerHost.Children.Add(arcCanvas);

            _bottomRightHost.Children.Add(_spinnerHost);
            Children.Add(_bottomRightHost);

            Unloaded += delegate(object s, RoutedEventArgs e) { StopSpinner(); };
            Loaded += delegate(object s, RoutedEventArgs e)
            {
                if (_isActive && _workStatus == AppWorkStatus.Working)
                    StartSpinner();
            };
        }

        private static Geometry BuildArcGeometry(double cx, double cy, double radius, double startDeg, double sweepDeg)
        {
            double startRad = startDeg * Math.PI / 180.0;
            double endRad = (startDeg + sweepDeg) * Math.PI / 180.0;
            Point startPt = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
            Point endPt = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

            ArcSegment seg = new ArcSegment();
            seg.Point = endPt;
            seg.Size = new Size(radius, radius);
            seg.SweepDirection = SweepDirection.Clockwise;
            seg.IsLargeArc = Math.Abs(sweepDeg) > 180.0;

            PathFigure fig = new PathFigure();
            fig.StartPoint = startPt;
            fig.IsClosed = false;
            fig.Segments.Add(seg);

            PathGeometry geo = new PathGeometry();
            geo.Figures.Add(fig);
            geo.Freeze();
            return geo;
        }

        public void SetContent(ImageSource iconSource, bool isWebView, bool isGeminiWidescreen, string appName, UiPalette palette)
        {
            _circleBorder.Background = palette.AvatarDiscBg;
            if (iconSource != null)
            {
                Image img = new Image();
                img.Source = iconSource;
                img.Width = _iconSize;
                img.Height = _iconSize;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                _circleBorder.Child = img;
            }
            else if (isWebView)
            {
                double vecSize = Math.Max(14.0, _iconSize - 2.0);
                _circleBorder.Child = isGeminiWidescreen
                    ? VectorIcons.GeminiSparkleIcon(vecSize)
                    : VectorIcons.WebGlobeIcon(palette.Accent, vecSize - 1.0);
            }
            else
            {
                TextBlock letter = new TextBlock();
                letter.Text = string.IsNullOrEmpty(appName) ? "?" : appName.Substring(0, 1);
                letter.FontSize = _circleSize >= 36.0 ? 15.5 : 11.5;
                letter.FontWeight = FontWeights.Bold;
                letter.Foreground = palette.Ink;
                letter.HorizontalAlignment = HorizontalAlignment.Center;
                letter.VerticalAlignment = VerticalAlignment.Center;
                _circleBorder.Child = letter;
            }
        }

        public void UpdateState(
            bool isActive,
            AppWorkStatus workStatus,
            bool isSelected,
            UiPalette palette,
            Brush badgeStrokeBrush,
            bool animate)
        {
            bool useAnim = animate && _stateInitialized;
            _stateInitialized = true;
            _isActive = isActive;
            _isSelected = isSelected;
            _workStatus = workStatus;

            TimeSpan dur = TimeSpan.FromMilliseconds(180);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            // Disc background, border & opacity
            _circleBorder.Background = palette.AvatarDiscBg;
            _circleBorder.BorderBrush = isSelected ? Brushes.Transparent : palette.AvatarDiscBorder;
            _circleBorder.BorderThickness = new Thickness(isSelected ? 0 : 1);

            double targetDiscOpacity = (isActive || isSelected) ? 1.0 : 0.72;
            if (useAnim)
            {
                _circleBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetDiscOpacity, dur) { EasingFunction = ease });
            }
            else
            {
                _circleBorder.BeginAnimation(UIElement.OpacityProperty, null);
                _circleBorder.Opacity = targetDiscOpacity;
            }

            // Selection ring
            _selectionRing.Stroke = palette.Indicator;
            double targetRingOpacity = isSelected ? 1.0 : 0.0;
            if (useAnim)
            {
                _selectionRing.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetRingOpacity, dur) { EasingFunction = ease });
            }
            else
            {
                _selectionRing.BeginAnimation(UIElement.OpacityProperty, null);
                _selectionRing.Opacity = targetRingOpacity;
            }

            // Stroke brushes matching current host surface
            if (badgeStrokeBrush != null)
            {
                _topLeftDot.Stroke = badgeStrokeBrush;
                _workDot.Stroke = badgeStrokeBrush;
                _spinnerBg.Fill = badgeStrokeBrush;
            }
            _spinnerTrack.Stroke = palette.BadgeSpinnerTrack;
            _spinnerArc.Stroke = palette.BadgeSpinnerArc;

            // Top-left dot color transition
            Color topLeftTarget = isActive ? palette.BadgeOnline.Color : palette.BadgeOffline.Color;
            AnimateBrushColor(_topLeftFill, topLeftTarget, useAnim, dur, ease);

            // Bottom-right work/mode badge
            bool showBottomRight = isActive && workStatus != AppWorkStatus.Idle;
            if (!showBottomRight)
            {
                StopSpinner();
                if (useAnim && _bottomRightHost.Visibility == Visibility.Visible)
                {
                    int token = ++_hideAnimToken;
                    DoubleAnimation opAnim = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
                    opAnim.Completed += delegate(object s, EventArgs e)
                    {
                        if (_hideAnimToken == token && (!_isActive || _workStatus == AppWorkStatus.Idle))
                        {
                            _bottomRightHost.Visibility = Visibility.Collapsed;
                            _workDot.Visibility = Visibility.Collapsed;
                            _spinnerHost.Visibility = Visibility.Collapsed;
                        }
                    };
                    _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, opAnim);
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.5, dur) { EasingFunction = ease });
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.5, dur) { EasingFunction = ease });
                }
                else
                {
                    _hideAnimToken++;
                    _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    _bottomRightHost.Opacity = 0.0;
                    _bottomRightScale.ScaleX = 0.5;
                    _bottomRightScale.ScaleY = 0.5;
                    _bottomRightHost.Visibility = Visibility.Collapsed;
                    _workDot.Visibility = Visibility.Collapsed;
                    _spinnerHost.Visibility = Visibility.Collapsed;
                }
                return;
            }

            _hideAnimToken++;
            bool wasCollapsed = (_bottomRightHost.Visibility != Visibility.Visible);
            _bottomRightHost.Visibility = Visibility.Visible;

            if (workStatus == AppWorkStatus.Working)
            {
                _workDot.Visibility = Visibility.Collapsed;
                _spinnerHost.Visibility = Visibility.Visible;
                StartSpinner();
            }
            else
            {
                StopSpinner();
                _spinnerHost.Visibility = Visibility.Collapsed;
                _workDot.Visibility = Visibility.Visible;
                Color dotColor = ResolveWorkDotColor(workStatus, palette);
                AnimateBrushColor(_workDotFill, dotColor, useAnim && !wasCollapsed, dur, ease);
            }

            if (useAnim)
            {
                _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
            }
            else
            {
                _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _bottomRightHost.Opacity = 1.0;
                _bottomRightScale.ScaleX = 1.0;
                _bottomRightScale.ScaleY = 1.0;
            }
        }

        private static Color ResolveWorkDotColor(AppWorkStatus status, UiPalette palette)
        {
            switch (status)
            {
                case AppWorkStatus.Waiting:
                case AppWorkStatus.Error:
                    return palette.BadgeWaiting.Color;
                case AppWorkStatus.Done:
                case AppWorkStatus.Proxy:
                    return palette.BadgeDone.Color;
                case AppWorkStatus.Tun:
                    return palette.BadgeTun.Color;
                default:
                    return palette.BadgeDone.Color;
            }
        }

        private static void AnimateBrushColor(SolidColorBrush brush, Color target, bool animate, TimeSpan dur, IEasingFunction ease)
        {
            if (animate)
            {
                if (brush.Color == target) return;
                ColorAnimation anim = new ColorAnimation(target, dur);
                anim.EasingFunction = ease;
                brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
            }
            else
            {
                brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                brush.Color = target;
            }
        }

        private void StartSpinner()
        {
            if (_spinnerRunning) return;
            _spinnerRunning = true;
            DoubleAnimation spin = new DoubleAnimation(0.0, 360.0, TimeSpan.FromMilliseconds(850));
            spin.RepeatBehavior = RepeatBehavior.Forever;
            _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        private void StopSpinner()
        {
            if (!_spinnerRunning) return;
            _spinnerRunning = false;
            _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _spinnerRotate.Angle = 0.0;
        }
    }
}
