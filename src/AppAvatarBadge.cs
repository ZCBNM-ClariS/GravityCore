// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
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
        private readonly Grid _topLeftHost;
        private readonly Ellipse _topLeftCutout;
        private readonly Ellipse _topLeftDot;
        private readonly SolidColorBrush _topLeftFill;

        // Top-left active audio playback badge: dark micro disc + animated #3B82F6 3-bar equalizer + opaque cutout base
        private readonly Grid _audioPlayHost;
        private readonly Ellipse _audioPlayCutout;
        private readonly Ellipse _audioPlayBg;
        private readonly ScaleTransform _audioBar1Scale;
        private readonly ScaleTransform _audioBar2Scale;
        private readonly ScaleTransform _audioBar3Scale;
        private bool _isPlayingAudio;
        private bool _audioWaveRunning;

        // Top-right badge: persistent mode / switch status (e.g., proxy active/off/error) with opaque cutout base
        private readonly Grid _topRightHost;
        private readonly ScaleTransform _topRightScale;
        private readonly Ellipse _topRightCutout;
        private readonly Ellipse _topRightDot;
        private readonly SolidColorBrush _topRightFill;

        private readonly Grid _bottomRightHost;
        private readonly ScaleTransform _bottomRightScale;
        private readonly Ellipse _bottomRightCutout;
        private readonly Ellipse _workDot;
        private readonly SolidColorBrush _workDotFill;

        private readonly Grid _spinnerHost;
        private readonly RotateTransform _spinnerRotate;
        private readonly Ellipse _spinnerTrack;
        private readonly Path _spinnerArc;

        // v1.1.0: Bottom-left download progress ring + downward arrow
        private readonly Grid _dlRingHost;
        private readonly Ellipse _dlRingCutout;
        private readonly Ellipse _dlRingBg;
        private readonly Ellipse _dlRingTrack;
        private readonly Path _dlRingArc;
        private readonly Path _dlArrow;
        private readonly RotateTransform _dlSpinRotate;
        private bool _dlSpinning;

        // v1.3.0: Bottom-left download completed blue dot (#3B82F6) with opaque cutout base
        private readonly Grid _dlDoneHost;
        private readonly Ellipse _dlDoneCutout;
        private readonly Ellipse _dlDoneDot;

        // v1.1.0: Bottom-right red unread notification count badge
        private readonly Border _unreadHost;
        private readonly Border _unreadBadge;
        private readonly TextBlock _unreadText;
        private bool _unreadVisible;

        private bool _isActive;
        private bool _isSelected;
        private AppWorkStatus _workStatus;
        private AppWorkStatus _persistentStatus;
        private AppWorkStatus _transientStatus;
        private bool _stateInitialized;
        private bool _spinnerRunning;
        private int _hideAnimToken;
        private int _trHideAnimToken;
        private bool _bottomBadgesSuppressed;
        private readonly double _dlInnerSize;
        private readonly double _dlOuterSize;

        public bool IsActive
        {
            get { return _isActive; }
        }

        public AppWorkStatus WorkStatus
        {
            get { return _workStatus; }
        }

        public AppWorkStatus PersistentStatus
        {
            get { return _persistentStatus; }
        }

        public AppWorkStatus TransientStatus
        {
            get { return _transientStatus; }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
        }

        public bool UseExternalSelectionRing { get; set; }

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
            _persistentStatus = AppWorkStatus.Idle;
            _transientStatus = AppWorkStatus.Idle;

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
            Panel.SetZIndex(_circleBorder, 1);
            Children.Add(_circleBorder);

            _selectionRing = new Ellipse();
            _selectionRing.Width = _circleSize;
            _selectionRing.Height = _circleSize;
            _selectionRing.StrokeThickness = _ringThickness;
            _selectionRing.HorizontalAlignment = HorizontalAlignment.Center;
            _selectionRing.VerticalAlignment = VerticalAlignment.Center;
            _selectionRing.IsHitTestVisible = false;
            _selectionRing.Opacity = 0.0;
            Panel.SetZIndex(_selectionRing, 5);
            Children.Add(_selectionRing);

            double cutoutPad = circleSize >= 36.0 ? 2.2 : 1.6;
            double badgeOffset = circleSize >= 36.0 ? -1.5 : -1.0;

            // Top-left badge: running / stopped status (green #22c55e or gray #6b7280) with opaque cutout base
            double tlOuter = _badgeSize + cutoutPad * 2.0;
            _topLeftHost = new Grid();
            _topLeftHost.Width = tlOuter;
            _topLeftHost.Height = tlOuter;
            _topLeftHost.HorizontalAlignment = HorizontalAlignment.Left;
            _topLeftHost.VerticalAlignment = VerticalAlignment.Top;
            _topLeftHost.Margin = new Thickness(badgeOffset, badgeOffset, 0, 0);
            _topLeftHost.IsHitTestVisible = false;
            Panel.SetZIndex(_topLeftHost, 20);

            _topLeftCutout = new Ellipse();
            _topLeftCutout.Width = tlOuter;
            _topLeftCutout.Height = tlOuter;
            _topLeftCutout.Fill = badgeStrokeBrush;
            _topLeftCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _topLeftCutout.VerticalAlignment = VerticalAlignment.Center;
            _topLeftHost.Children.Add(_topLeftCutout);

            _topLeftFill = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            _topLeftDot = new Ellipse();
            _topLeftDot.Width = _badgeSize;
            _topLeftDot.Height = _badgeSize;
            _topLeftDot.Fill = _topLeftFill;
            _topLeftDot.HorizontalAlignment = HorizontalAlignment.Center;
            _topLeftDot.VerticalAlignment = VerticalAlignment.Center;
            _topLeftHost.Children.Add(_topLeftDot);
            Children.Add(_topLeftHost);

            // Top-left audio playback indicator (replaces online dot while Chromium browser is playing audio)
            double audioInner = Math.Max(12.0, _badgeSize + 2.5);
            double audioOuter = audioInner + cutoutPad * 2.0;
            _audioPlayHost = new Grid();
            _audioPlayHost.Width = audioOuter;
            _audioPlayHost.Height = audioOuter;
            _audioPlayHost.HorizontalAlignment = HorizontalAlignment.Left;
            _audioPlayHost.VerticalAlignment = VerticalAlignment.Top;
            _audioPlayHost.Margin = new Thickness(badgeOffset, badgeOffset, 0, 0);
            _audioPlayHost.IsHitTestVisible = false;
            _audioPlayHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_audioPlayHost, 22);

            _audioPlayCutout = new Ellipse();
            _audioPlayCutout.Width = audioOuter;
            _audioPlayCutout.Height = audioOuter;
            _audioPlayCutout.Fill = badgeStrokeBrush;
            _audioPlayCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _audioPlayCutout.VerticalAlignment = VerticalAlignment.Center;
            _audioPlayHost.Children.Add(_audioPlayCutout);

            _audioPlayBg = new Ellipse();
            _audioPlayBg.Width = audioInner;
            _audioPlayBg.Height = audioInner;
            _audioPlayBg.Fill = new SolidColorBrush(Color.FromArgb(238, 16, 20, 26));
            _audioPlayBg.HorizontalAlignment = HorizontalAlignment.Center;
            _audioPlayBg.VerticalAlignment = VerticalAlignment.Center;
            _audioPlayHost.Children.Add(_audioPlayBg);

            double barMaxH = Math.Round(audioInner * 0.56);
            double barW = circleSize >= 36.0 ? 1.8 : 1.5;
            SolidColorBrush barBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
            StackPanel wavePanel = new StackPanel();
            wavePanel.Orientation = Orientation.Horizontal;
            wavePanel.HorizontalAlignment = HorizontalAlignment.Center;
            wavePanel.VerticalAlignment = VerticalAlignment.Center;
            wavePanel.Height = barMaxH;

            _audioBar1Scale = new ScaleTransform(1.0, 0.35);
            Border bar1 = new Border();
            bar1.Width = barW;
            bar1.Height = barMaxH;
            bar1.CornerRadius = new CornerRadius(0.9);
            bar1.Background = barBrush;
            bar1.VerticalAlignment = VerticalAlignment.Bottom;
            bar1.Margin = new Thickness(0, 0, 0.65, 0);
            bar1.RenderTransformOrigin = new Point(0.5, 1.0);
            bar1.RenderTransform = _audioBar1Scale;
            wavePanel.Children.Add(bar1);

            _audioBar2Scale = new ScaleTransform(1.0, 0.72);
            Border bar2 = new Border();
            bar2.Width = barW;
            bar2.Height = barMaxH;
            bar2.CornerRadius = new CornerRadius(0.9);
            bar2.Background = barBrush;
            bar2.VerticalAlignment = VerticalAlignment.Bottom;
            bar2.Margin = new Thickness(0.65, 0, 0.65, 0);
            bar2.RenderTransformOrigin = new Point(0.5, 1.0);
            bar2.RenderTransform = _audioBar2Scale;
            wavePanel.Children.Add(bar2);

            _audioBar3Scale = new ScaleTransform(1.0, 0.45);
            Border bar3 = new Border();
            bar3.Width = barW;
            bar3.Height = barMaxH;
            bar3.CornerRadius = new CornerRadius(0.9);
            bar3.Background = barBrush;
            bar3.VerticalAlignment = VerticalAlignment.Bottom;
            bar3.Margin = new Thickness(0.65, 0, 0, 0);
            bar3.RenderTransformOrigin = new Point(0.5, 1.0);
            bar3.RenderTransform = _audioBar3Scale;
            wavePanel.Children.Add(bar3);

            _audioPlayHost.Children.Add(wavePanel);
            Children.Add(_audioPlayHost);

            // Top-right badge: persistent mode / switch status (proxy on/off/error, etc.) with opaque cutout base
            double trOuter = _badgeSize + cutoutPad * 2.0;
            _topRightHost = new Grid();
            _topRightHost.Width = trOuter;
            _topRightHost.Height = trOuter;
            _topRightHost.HorizontalAlignment = HorizontalAlignment.Right;
            _topRightHost.VerticalAlignment = VerticalAlignment.Top;
            _topRightHost.Margin = new Thickness(0, badgeOffset, badgeOffset, 0);
            _topRightHost.IsHitTestVisible = false;
            _topRightHost.Visibility = Visibility.Collapsed;
            _topRightHost.Opacity = 0.0;
            _topRightHost.RenderTransformOrigin = new Point(0.5, 0.5);
            _topRightScale = new ScaleTransform(0.5, 0.5);
            _topRightHost.RenderTransform = _topRightScale;
            Panel.SetZIndex(_topRightHost, 20);

            _topRightCutout = new Ellipse();
            _topRightCutout.Width = trOuter;
            _topRightCutout.Height = trOuter;
            _topRightCutout.Fill = badgeStrokeBrush;
            _topRightCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _topRightCutout.VerticalAlignment = VerticalAlignment.Center;
            _topRightHost.Children.Add(_topRightCutout);

            _topRightFill = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
            _topRightDot = new Ellipse();
            _topRightDot.Width = _badgeSize;
            _topRightDot.Height = _badgeSize;
            _topRightDot.Fill = _topRightFill;
            _topRightDot.HorizontalAlignment = HorizontalAlignment.Center;
            _topRightDot.VerticalAlignment = VerticalAlignment.Center;
            _topRightHost.Children.Add(_topRightDot);
            Children.Add(_topRightHost);

            // Bottom-right badge container: transient task / alert status with fixed unified cutout base
            double brInner = _badgeSize + 1.4;
            double brOuter = brInner + cutoutPad * 2.0;
            _bottomRightHost = new Grid();
            _bottomRightHost.Width = brOuter;
            _bottomRightHost.Height = brOuter;
            _bottomRightHost.HorizontalAlignment = HorizontalAlignment.Right;
            _bottomRightHost.VerticalAlignment = VerticalAlignment.Bottom;
            _bottomRightHost.Margin = new Thickness(0, 0, badgeOffset, badgeOffset);
            _bottomRightHost.IsHitTestVisible = false;
            _bottomRightHost.Visibility = Visibility.Collapsed;
            _bottomRightHost.Opacity = 0.0;
            _bottomRightHost.RenderTransformOrigin = new Point(0.5, 0.5);
            _bottomRightScale = new ScaleTransform(0.5, 0.5);
            _bottomRightHost.RenderTransform = _bottomRightScale;

            _bottomRightCutout = new Ellipse();
            _bottomRightCutout.Width = brOuter;
            _bottomRightCutout.Height = brOuter;
            _bottomRightCutout.Fill = badgeStrokeBrush;
            _bottomRightCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _bottomRightCutout.VerticalAlignment = VerticalAlignment.Center;
            _bottomRightHost.Children.Add(_bottomRightCutout);

            _workDotFill = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
            _workDot = new Ellipse();
            _workDot.Width = _badgeSize;
            _workDot.Height = _badgeSize;
            _workDot.Fill = _workDotFill;
            _workDot.HorizontalAlignment = HorizontalAlignment.Center;
            _workDot.VerticalAlignment = VerticalAlignment.Center;
            _workDot.Visibility = Visibility.Collapsed;
            _bottomRightHost.Children.Add(_workDot);

            // Spinner layer (for AppWorkStatus.Working)
            double spinnerRingSize = Math.Max(7.0, brInner - 2.0);
            double spinnerStroke = circleSize >= 36.0 ? 1.85 : 1.55;
            double trackStroke = circleSize >= 36.0 ? 1.7 : 1.4;

            _spinnerHost = new Grid();
            _spinnerHost.Width = brInner;
            _spinnerHost.Height = brInner;
            _spinnerHost.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerHost.VerticalAlignment = VerticalAlignment.Center;
            _spinnerHost.Visibility = Visibility.Collapsed;

            _spinnerTrack = new Ellipse();
            _spinnerTrack.Width = spinnerRingSize;
            _spinnerTrack.Height = spinnerRingSize;
            _spinnerTrack.StrokeThickness = trackStroke;
            _spinnerTrack.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerTrack.VerticalAlignment = VerticalAlignment.Center;
            _spinnerHost.Children.Add(_spinnerTrack);

            Canvas arcCanvas = new Canvas();
            arcCanvas.Width = brInner;
            arcCanvas.Height = brInner;
            arcCanvas.RenderTransformOrigin = new Point(0.5, 0.5);
            _spinnerRotate = new RotateTransform(0.0);
            arcCanvas.RenderTransform = _spinnerRotate;

            _spinnerArc = new Path();
            _spinnerArc.Data = BuildArcGeometry(brInner / 2.0, brInner / 2.0, spinnerRingSize / 2.0, -90.0, 260.0);
            _spinnerArc.StrokeThickness = spinnerStroke;
            _spinnerArc.StrokeStartLineCap = PenLineCap.Round;
            _spinnerArc.StrokeEndLineCap = PenLineCap.Round;
            arcCanvas.Children.Add(_spinnerArc);
            _spinnerHost.Children.Add(arcCanvas);

            _bottomRightHost.Children.Add(_spinnerHost);
            Panel.SetZIndex(_bottomRightHost, 20);
            Children.Add(_bottomRightHost);

            // Bottom-left: cyan-blue download progress ring + downward arrow with opaque cutout base
            _dlInnerSize = Math.Max(12.0, _badgeSize + 2.5);
            _dlOuterSize = _dlInnerSize + cutoutPad * 2.0;
            double dlRadius = (_dlInnerSize - 2.0) / 2.0;
            _dlRingHost = new Grid();
            _dlRingHost.Width = _dlOuterSize;
            _dlRingHost.Height = _dlOuterSize;
            _dlRingHost.HorizontalAlignment = HorizontalAlignment.Left;
            _dlRingHost.VerticalAlignment = VerticalAlignment.Bottom;
            _dlRingHost.Margin = new Thickness(badgeOffset, 0, 0, badgeOffset);
            _dlRingHost.IsHitTestVisible = false;
            _dlRingHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_dlRingHost, 20);

            _dlRingCutout = new Ellipse();
            _dlRingCutout.Width = _dlOuterSize;
            _dlRingCutout.Height = _dlOuterSize;
            _dlRingCutout.Fill = badgeStrokeBrush;
            _dlRingCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _dlRingCutout.VerticalAlignment = VerticalAlignment.Center;
            _dlRingHost.Children.Add(_dlRingCutout);

            _dlRingBg = new Ellipse();
            _dlRingBg.Width = _dlInnerSize;
            _dlRingBg.Height = _dlInnerSize;
            _dlRingBg.Fill = new SolidColorBrush(Color.FromArgb(235, 16, 20, 26));
            _dlRingBg.HorizontalAlignment = HorizontalAlignment.Center;
            _dlRingBg.VerticalAlignment = VerticalAlignment.Center;
            _dlRingHost.Children.Add(_dlRingBg);

            _dlRingTrack = new Ellipse();
            _dlRingTrack.Width = dlRadius * 2.0;
            _dlRingTrack.Height = dlRadius * 2.0;
            _dlRingTrack.Stroke = new SolidColorBrush(Color.FromArgb(80, 56, 189, 248));
            _dlRingTrack.StrokeThickness = 1.8;
            _dlRingTrack.HorizontalAlignment = HorizontalAlignment.Center;
            _dlRingTrack.VerticalAlignment = VerticalAlignment.Center;
            _dlRingHost.Children.Add(_dlRingTrack);

            Canvas dlArcCanvas = new Canvas();
            dlArcCanvas.Width = _dlOuterSize;
            dlArcCanvas.Height = _dlOuterSize;
            dlArcCanvas.RenderTransformOrigin = new Point(0.5, 0.5);
            _dlSpinRotate = new RotateTransform(0.0);
            dlArcCanvas.RenderTransform = _dlSpinRotate;

            _dlRingArc = new Path();
            _dlRingArc.Stroke = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
            _dlRingArc.StrokeThickness = 1.9;
            _dlRingArc.StrokeStartLineCap = PenLineCap.Round;
            _dlRingArc.StrokeEndLineCap = PenLineCap.Round;
            _dlRingArc.Data = BuildArcGeometry(_dlOuterSize / 2.0, _dlOuterSize / 2.0, dlRadius, -90.0, 180.0);
            dlArcCanvas.Children.Add(_dlRingArc);
            _dlRingHost.Children.Add(dlArcCanvas);

            _dlArrow = new Path();
            double m = _dlOuterSize / 2.0;
            double arrowHalfH = _dlInnerSize * 0.22;
            double arrowHalfW = _dlInnerSize * 0.18;
            _dlArrow.Data = Geometry.Parse(string.Format("M {0},{1} L {0},{2} M {3},{4} L {0},{2} L {5},{4}",
                m.ToString(System.Globalization.CultureInfo.InvariantCulture),
                (m - arrowHalfH).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (m + arrowHalfH - 0.3).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (m - arrowHalfW).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (m + arrowHalfH * 0.18).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (m + arrowHalfW).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            _dlArrow.Stroke = new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC));
            _dlArrow.StrokeThickness = circleSize >= 36.0 ? 1.45 : 1.25;
            _dlArrow.StrokeStartLineCap = PenLineCap.Round;
            _dlArrow.StrokeEndLineCap = PenLineCap.Round;
            _dlRingHost.Children.Add(_dlArrow);
            Children.Add(_dlRingHost);

            // Bottom-left completed download blue dot (#3B82F6) with opaque cutout base matching corner dots
            double dlDoneOuter = _badgeSize + cutoutPad * 2.0;
            _dlDoneHost = new Grid();
            _dlDoneHost.Width = dlDoneOuter;
            _dlDoneHost.Height = dlDoneOuter;
            _dlDoneHost.HorizontalAlignment = HorizontalAlignment.Left;
            _dlDoneHost.VerticalAlignment = VerticalAlignment.Bottom;
            _dlDoneHost.Margin = new Thickness(badgeOffset, 0, 0, badgeOffset);
            _dlDoneHost.IsHitTestVisible = false;
            _dlDoneHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_dlDoneHost, 20);

            _dlDoneCutout = new Ellipse();
            _dlDoneCutout.Width = dlDoneOuter;
            _dlDoneCutout.Height = dlDoneOuter;
            _dlDoneCutout.Fill = badgeStrokeBrush;
            _dlDoneCutout.HorizontalAlignment = HorizontalAlignment.Center;
            _dlDoneCutout.VerticalAlignment = VerticalAlignment.Center;
            _dlDoneHost.Children.Add(_dlDoneCutout);

            _dlDoneDot = new Ellipse();
            _dlDoneDot.Width = _badgeSize;
            _dlDoneDot.Height = _badgeSize;
            _dlDoneDot.Fill = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
            _dlDoneDot.HorizontalAlignment = HorizontalAlignment.Center;
            _dlDoneDot.VerticalAlignment = VerticalAlignment.Center;
            _dlDoneHost.Children.Add(_dlDoneDot);
            Children.Add(_dlDoneHost);

            // Bottom-right red unread notification count badge (for Chromium browsers) with capsule cutout base
            double pillH = Math.Max(13.0, _badgeSize + 2.5);
            _unreadHost = new Border();
            _unreadHost.Background = badgeStrokeBrush;
            _unreadHost.Padding = new Thickness(cutoutPad);
            _unreadHost.CornerRadius = new CornerRadius((pillH + cutoutPad * 2.0) / 2.0);
            _unreadHost.HorizontalAlignment = HorizontalAlignment.Right;
            _unreadHost.VerticalAlignment = VerticalAlignment.Bottom;
            _unreadHost.Margin = new Thickness(0, 0, badgeOffset, badgeOffset);
            _unreadHost.IsHitTestVisible = false;
            _unreadHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_unreadHost, 25);

            _unreadBadge = new Border();
            _unreadBadge.MinWidth = pillH;
            _unreadBadge.Height = pillH;
            _unreadBadge.CornerRadius = new CornerRadius(pillH / 2.0);
            _unreadBadge.Padding = new Thickness(3.5, 0, 3.5, 0);
            _unreadBadge.Background = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            _unreadBadge.BorderThickness = new Thickness(0);

            _unreadText = new TextBlock();
            _unreadText.FontFamily = UiFonts.Primary;
            _unreadText.FontSize = circleSize >= 36.0 ? 9.6 : 8.6;
            _unreadText.FontWeight = FontWeights.Medium;
            _unreadText.Foreground = Brushes.White;
            _unreadText.HorizontalAlignment = HorizontalAlignment.Center;
            _unreadText.VerticalAlignment = VerticalAlignment.Center;
            _unreadBadge.Child = _unreadText;
            _unreadHost.Child = _unreadBadge;
            Children.Add(_unreadHost);

            Unloaded += delegate(object s, RoutedEventArgs e) { StopSpinner(); StopDlSpin(); StopAudioWaveAnim(); };
            Loaded += delegate(object s, RoutedEventArgs e)
            {
                if (_isActive && _transientStatus == AppWorkStatus.Working && !_unreadVisible)
                {
                    _spinnerRunning = false;
                    StartSpinner();
                }
                if (_isActive && _isPlayingAudio)
                {
                    _audioWaveRunning = false;
                    StartAudioWaveAnim();
                }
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
                letter.FontFamily = UiFonts.Primary;
                letter.Text = string.IsNullOrEmpty(appName) ? "?" : appName.Substring(0, 1);
                letter.FontSize = _circleSize >= 36.0 ? 17.5 : 13.5;
                letter.FontWeight = FontWeights.Medium;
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
            AppWorkStatus persistentStatus = AppStatusHelper.IsPersistentStatus(workStatus) ? workStatus : AppWorkStatus.Idle;
            AppWorkStatus transientStatus = AppStatusHelper.IsTransientStatus(workStatus) ? workStatus : AppWorkStatus.Idle;
            UpdateState(isActive, persistentStatus, transientStatus, isSelected, palette, badgeStrokeBrush, animate);
        }

        public void UpdateState(
            bool isActive,
            AppWorkStatus persistentStatus,
            AppWorkStatus transientStatus,
            bool isSelected,
            UiPalette palette,
            Brush badgeStrokeBrush,
            bool animate)
        {
            bool useAnim = animate && _stateInitialized;
            _stateInitialized = true;
            _isActive = isActive;
            _isSelected = isSelected;
            _persistentStatus = persistentStatus;
            _transientStatus = transientStatus;
            _workStatus = (persistentStatus != AppWorkStatus.Idle) ? persistentStatus : transientStatus;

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

            // Selection ring (suppressed when sidebar renders a shared sliding ring)
            _selectionRing.Stroke = palette.Indicator;
            double targetRingOpacity = (isSelected && !UseExternalSelectionRing) ? 1.0 : 0.0;
            if (useAnim && !UseExternalSelectionRing)
            {
                _selectionRing.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetRingOpacity, dur) { EasingFunction = ease });
            }
            else
            {
                _selectionRing.BeginAnimation(UIElement.OpacityProperty, null);
                _selectionRing.Opacity = targetRingOpacity;
            }

            // Cutout base brushes matching current host surface
            ApplyCutoutBrush(badgeStrokeBrush);
            _spinnerTrack.Stroke = palette.BadgeSpinnerTrack;
            _spinnerArc.Stroke = palette.BadgeSpinnerArc;

            // Top-left dot color transition (running / stopped)
            Color topLeftTarget = isActive ? palette.BadgeOnline.Color : palette.BadgeOffline.Color;
            AnimateBrushColor(_topLeftFill, topLeftTarget, useAnim, dur, ease);
            ApplyTopLeftAudioVisibility();

            // Top-right persistent mode/switch badge (remains visible even when bottom split buttons show on hover)
            UpdateTopRightPersistentBadge(isActive, persistentStatus, palette, useAnim, dur, ease);

            // Bottom-right transient work/alert badge (hidden when idle/inactive or overridden by unread badge)
            bool showBottomRight = isActive && transientStatus != AppWorkStatus.Idle && !_unreadVisible;
            if (!showBottomRight)
            {
                StopSpinner();
                if (useAnim && !_unreadVisible && _bottomRightHost.Visibility == Visibility.Visible)
                {
                    int token = ++_hideAnimToken;
                    DoubleAnimation opAnim = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
                    opAnim.Completed += delegate(object s, EventArgs e)
                    {
                        if (_hideAnimToken == token && (!_isActive || _transientStatus == AppWorkStatus.Idle || _unreadVisible))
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

            if (transientStatus == AppWorkStatus.Working)
            {
                _workDot.Visibility = Visibility.Collapsed;
                _spinnerHost.Visibility = Visibility.Visible;
                StartSpinner(wasCollapsed);
            }
            else
            {
                StopSpinner();
                _spinnerHost.Visibility = Visibility.Collapsed;
                _workDot.Visibility = Visibility.Visible;
                Color dotColor = ResolveTransientDotColor(transientStatus, palette);
                AnimateBrushColor(_workDotFill, dotColor, useAnim && !wasCollapsed, dur, ease);
            }

            double targetBrOp = _bottomBadgesSuppressed ? 0.0 : 1.0;
            if (useAnim)
            {
                _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetBrOp, dur) { EasingFunction = ease });
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
            }
            else
            {
                _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _bottomRightHost.Opacity = targetBrOp;
                _bottomRightScale.ScaleX = 1.0;
                _bottomRightScale.ScaleY = 1.0;
            }
        }

        private void UpdateTopRightPersistentBadge(
            bool isActive,
            AppWorkStatus persistentStatus,
            UiPalette palette,
            bool useAnim,
            TimeSpan dur,
            IEasingFunction ease)
        {
            bool showTopRight = isActive && persistentStatus != AppWorkStatus.Idle;
            if (!showTopRight)
            {
                if (useAnim && _topRightHost.Visibility == Visibility.Visible)
                {
                    int token = ++_trHideAnimToken;
                    DoubleAnimation opAnim = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
                    opAnim.Completed += delegate(object s, EventArgs e)
                    {
                        if (_trHideAnimToken == token && (!_isActive || _persistentStatus == AppWorkStatus.Idle))
                        {
                            _topRightHost.Visibility = Visibility.Collapsed;
                        }
                    };
                    _topRightHost.BeginAnimation(UIElement.OpacityProperty, opAnim);
                    _topRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.5, dur) { EasingFunction = ease });
                    _topRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.5, dur) { EasingFunction = ease });
                }
                else
                {
                    _trHideAnimToken++;
                    _topRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                    _topRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    _topRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    _topRightHost.Opacity = 0.0;
                    _topRightScale.ScaleX = 0.5;
                    _topRightScale.ScaleY = 0.5;
                    _topRightHost.Visibility = Visibility.Collapsed;
                }
                return;
            }

            _trHideAnimToken++;
            bool wasCollapsed = (_topRightHost.Visibility != Visibility.Visible);
            _topRightHost.Visibility = Visibility.Visible;

            Color dotColor = ResolvePersistentDotColor(persistentStatus, palette);
            AnimateBrushColor(_topRightFill, dotColor, useAnim && !wasCollapsed, dur, ease);

            if (useAnim)
            {
                _topRightHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                _topRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                _topRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
            }
            else
            {
                _topRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                _topRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _topRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _topRightHost.Opacity = 1.0;
                _topRightScale.ScaleX = 1.0;
                _topRightScale.ScaleY = 1.0;
            }
        }

        public void SetBottomBadgesSuppressed(bool suppressed, bool animate)
        {
            if (_bottomBadgesSuppressed == suppressed) return;
            _bottomBadgesSuppressed = suppressed;

            double targetOp = suppressed ? 0.0 : 1.0;
            TimeSpan dur = TimeSpan.FromMilliseconds(140);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            ApplyElementOpacity(_dlRingHost, targetOp, animate, dur, ease);
            ApplyElementOpacity(_dlDoneHost, targetOp, animate, dur, ease);
            ApplyElementOpacity(_unreadHost, targetOp, animate, dur, ease);

            bool brShouldBeVisible = _isActive && _transientStatus != AppWorkStatus.Idle && !_unreadVisible && _bottomRightHost.Visibility == Visibility.Visible;
            if (brShouldBeVisible)
            {
                ApplyElementOpacity(_bottomRightHost, targetOp, animate, dur, ease);
            }
        }

        private static void ApplyElementOpacity(UIElement el, double targetOp, bool animate, TimeSpan dur, IEasingFunction ease)
        {
            if (el == null) return;
            if (animate)
            {
                DoubleAnimation anim = new DoubleAnimation(targetOp, dur);
                anim.EasingFunction = ease;
                el.BeginAnimation(UIElement.OpacityProperty, anim);
            }
            else
            {
                el.BeginAnimation(UIElement.OpacityProperty, null);
                el.Opacity = targetOp;
            }
        }

        private void ApplyCutoutBrush(Brush badgeStrokeBrush)
        {
            if (badgeStrokeBrush == null) return;
            _topLeftCutout.Fill = badgeStrokeBrush;
            _audioPlayCutout.Fill = badgeStrokeBrush;
            _topRightCutout.Fill = badgeStrokeBrush;
            _bottomRightCutout.Fill = badgeStrokeBrush;
            _dlRingCutout.Fill = badgeStrokeBrush;
            _dlDoneCutout.Fill = badgeStrokeBrush;
            _unreadHost.Background = badgeStrokeBrush;
        }

        private static Color ResolvePersistentDotColor(AppWorkStatus status, UiPalette palette)
        {
            switch (status)
            {
                case AppWorkStatus.Proxy:
                    return palette.BadgeDone.Color;
                case AppWorkStatus.Tun:
                    return palette.BadgeTun.Color;
                case AppWorkStatus.ProxyOff:
                    return palette.BadgeProxyOff.Color;
                case AppWorkStatus.Error:
                    return palette.BadgeWaiting.Color;
                default:
                    return palette.BadgeDone.Color;
            }
        }

        private static Color ResolveTransientDotColor(AppWorkStatus status, UiPalette palette)
        {
            switch (status)
            {
                case AppWorkStatus.Waiting:
                    return palette.BadgeWaiting.Color;
                case AppWorkStatus.Done:
                    return palette.BadgeDone.Color;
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
            StartSpinner(false);
        }

        private void StartSpinner(bool forceRestart)
        {
            if (_spinnerRunning && !forceRestart) return;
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

        public void UpdateBrowserBadges(bool hasDownload, double progress, int unreadCount, bool doNotDisturb, Brush badgeStrokeBrush)
        {
            UpdateBrowserBadges(
                hasDownload ? BrowserDownloadVisualState.Downloading : BrowserDownloadVisualState.Idle,
                progress,
                unreadCount,
                doNotDisturb,
                badgeStrokeBrush);
        }

        public void UpdateBrowserBadges(BrowserDownloadVisualState downloadState, double progress, int unreadCount, bool doNotDisturb, Brush badgeStrokeBrush)
        {
            UpdateBrowserBadges(downloadState, progress, unreadCount, doNotDisturb, badgeStrokeBrush, false);
        }

        public void UpdateBrowserBadges(BrowserDownloadVisualState downloadState, double progress, int unreadCount, bool doNotDisturb, Brush badgeStrokeBrush, bool isPlayingAudio)
        {
            ApplyCutoutBrush(badgeStrokeBrush);
            _isPlayingAudio = isPlayingAudio;
            ApplyTopLeftAudioVisibility();

            // Bottom-left 3-state download indicator: Downloading (progress ring) / Completed (#3B82F6 dot) / Idle (hidden)
            if (downloadState == BrowserDownloadVisualState.Downloading)
            {
                _dlDoneHost.Visibility = Visibility.Collapsed;
                _dlRingHost.Visibility = Visibility.Visible;
                _dlRingHost.BeginAnimation(UIElement.OpacityProperty, null);
                _dlRingHost.Opacity = _bottomBadgesSuppressed ? 0.0 : 1.0;
                double dlRadius = (_dlInnerSize - 2.0) / 2.0;
                if (progress >= 0.0)
                {
                    StopDlSpin();
                    double sweep = Math.Max(14.0, Math.Min(359.0, progress * 360.0));
                    _dlRingArc.Data = BuildArcGeometry(_dlOuterSize / 2.0, _dlOuterSize / 2.0, dlRadius, -90.0, sweep);
                }
                else
                {
                    _dlRingArc.Data = BuildArcGeometry(_dlOuterSize / 2.0, _dlOuterSize / 2.0, dlRadius, -90.0, 120.0);
                    StartDlSpin();
                }
            }
            else if (downloadState == BrowserDownloadVisualState.Completed)
            {
                StopDlSpin();
                _dlRingHost.Visibility = Visibility.Collapsed;
                _dlDoneHost.Visibility = Visibility.Visible;
                _dlDoneHost.BeginAnimation(UIElement.OpacityProperty, null);
                _dlDoneHost.Opacity = _bottomBadgesSuppressed ? 0.0 : 1.0;
            }
            else
            {
                StopDlSpin();
                _dlRingHost.Visibility = Visibility.Collapsed;
                _dlDoneHost.Visibility = Visibility.Collapsed;
            }

            // Bottom-right unread count badge (remains visible even when Do Not Disturb mutes tray popups)
            bool showUnread = (unreadCount > 0);
            bool wasUnread = _unreadVisible;
            _unreadVisible = showUnread;
            if (showUnread)
            {
                _unreadText.Text = unreadCount > 99 ? "99+" : unreadCount.ToString();
                _unreadHost.Visibility = Visibility.Visible;
                _unreadHost.BeginAnimation(UIElement.OpacityProperty, null);
                _unreadHost.Opacity = _bottomBadgesSuppressed ? 0.0 : 1.0;
                _hideAnimToken++;
                StopSpinner();
                _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _bottomRightHost.Opacity = 0.0;
                _bottomRightScale.ScaleX = 0.5;
                _bottomRightScale.ScaleY = 0.5;
                _bottomRightHost.Visibility = Visibility.Collapsed;
            }
            else
            {
                _unreadHost.BeginAnimation(UIElement.OpacityProperty, null);
                _unreadHost.Opacity = 0.0;
                _unreadHost.Visibility = Visibility.Collapsed;
                if (wasUnread && _isActive && _transientStatus != AppWorkStatus.Idle)
                {
                    _hideAnimToken++;
                    _bottomRightHost.BeginAnimation(UIElement.OpacityProperty, null);
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    _bottomRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    _bottomRightHost.Opacity = _bottomBadgesSuppressed ? 0.0 : 1.0;
                    _bottomRightScale.ScaleX = 1.0;
                    _bottomRightScale.ScaleY = 1.0;
                    _bottomRightHost.Visibility = Visibility.Visible;
                    if (_transientStatus == AppWorkStatus.Working)
                    {
                        _workDot.Visibility = Visibility.Collapsed;
                        _spinnerHost.Visibility = Visibility.Visible;
                        StartSpinner(true);
                    }
                    else
                    {
                        StopSpinner();
                        _spinnerHost.Visibility = Visibility.Collapsed;
                        _workDot.Visibility = Visibility.Visible;
                    }
                }
            }
        }

        private void ApplyTopLeftAudioVisibility()
        {
            bool showAudio = _isActive && _isPlayingAudio;
            if (showAudio)
            {
                _topLeftHost.Visibility = Visibility.Collapsed;
                _audioPlayHost.Visibility = Visibility.Visible;
                StartAudioWaveAnim();
            }
            else
            {
                StopAudioWaveAnim();
                _audioPlayHost.Visibility = Visibility.Collapsed;
                _topLeftHost.Visibility = Visibility.Visible;
            }
        }

        private void StartAudioWaveAnim()
        {
            if (_audioWaveRunning) return;
            _audioWaveRunning = true;
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };

            DoubleAnimation a1 = new DoubleAnimation(0.30, 0.88, TimeSpan.FromMilliseconds(420));
            a1.AutoReverse = true;
            a1.RepeatBehavior = RepeatBehavior.Forever;
            a1.BeginTime = TimeSpan.FromMilliseconds(0);
            a1.EasingFunction = ease;

            DoubleAnimation a2 = new DoubleAnimation(0.45, 1.00, TimeSpan.FromMilliseconds(340));
            a2.AutoReverse = true;
            a2.RepeatBehavior = RepeatBehavior.Forever;
            a2.BeginTime = TimeSpan.FromMilliseconds(110);
            a2.EasingFunction = ease;

            DoubleAnimation a3 = new DoubleAnimation(0.28, 0.82, TimeSpan.FromMilliseconds(480));
            a3.AutoReverse = true;
            a3.RepeatBehavior = RepeatBehavior.Forever;
            a3.BeginTime = TimeSpan.FromMilliseconds(210);
            a3.EasingFunction = ease;

            _audioBar1Scale.BeginAnimation(ScaleTransform.ScaleYProperty, a1);
            _audioBar2Scale.BeginAnimation(ScaleTransform.ScaleYProperty, a2);
            _audioBar3Scale.BeginAnimation(ScaleTransform.ScaleYProperty, a3);
        }

        private void StopAudioWaveAnim()
        {
            if (!_audioWaveRunning) return;
            _audioWaveRunning = false;
            _audioBar1Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _audioBar2Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _audioBar3Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _audioBar1Scale.ScaleY = 0.35;
            _audioBar2Scale.ScaleY = 0.72;
            _audioBar3Scale.ScaleY = 0.45;
        }

        private void StartDlSpin()
        {
            if (_dlSpinning) return;
            _dlSpinning = true;
            DoubleAnimation spin = new DoubleAnimation(0.0, 360.0, TimeSpan.FromMilliseconds(1100));
            spin.RepeatBehavior = RepeatBehavior.Forever;
            _dlSpinRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        private void StopDlSpin()
        {
            if (!_dlSpinning) return;
            _dlSpinning = false;
            _dlSpinRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _dlSpinRotate.Angle = 0.0;
        }
    }
}
