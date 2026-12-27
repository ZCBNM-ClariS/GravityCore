// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace WindowDockHub
{
    /// <summary>
    /// Tracks recent snapshot capture cost and animation frame deltas to automatically
    /// degrade to ultra-fast short micro-slides on slow GPUs or overloaded hosts.
    /// </summary>
    public static class TransitionPerfGuard
    {
        private const long CaptureSlowThresholdMs = 35;
        private const double FrameDropThresholdMs = 45.0;
        private const int ConsecutiveDropLimit = 2;
        private const long DegradeDurationTicks = 15L * TimeSpan.TicksPerSecond;

        private static long _degradedUntilUtcTicks;
        private static int _consecutiveSlowFrames;

        public static bool ShouldUseLowOverhead(bool configLowOverhead)
        {
            if (configLowOverhead) return true;
            return DateTime.UtcNow.Ticks < _degradedUntilUtcTicks;
        }

        public static void RecordCaptureElapsedMs(long elapsedMs)
        {
            if (elapsedMs > CaptureSlowThresholdMs)
            {
                _degradedUntilUtcTicks = DateTime.UtcNow.Ticks + DegradeDurationTicks;
            }
        }

        public static void RecordFrameDeltaMs(double deltaMs)
        {
            if (deltaMs > FrameDropThresholdMs)
            {
                _consecutiveSlowFrames++;
                if (_consecutiveSlowFrames >= ConsecutiveDropLimit)
                {
                    _degradedUntilUtcTicks = DateTime.UtcNow.Ticks + DegradeDurationTicks;
                    _consecutiveSlowFrames = 0;
                }
            }
            else if (deltaMs > 0.0)
            {
                _consecutiveSlowFrames = 0;
            }
        }
    }

    /// <summary>
    /// Hardware-friendly short-stroke damped slide transition overlay (no overshoot bounce).
    /// Supports both single click switch transitions (old subtle drift + fade out, new short slide + fade in)
    /// and stacked Alt-cycle carousel mode using QuinticOut damping.
    /// </summary>
    public class SlideTransitionOverlay : Window
    {
        private readonly Canvas _canvas;
        private readonly List<System.Windows.Controls.Image> _stackImages = new List<System.Windows.Controls.Image>();
        private readonly TranslateTransform _stackTransform = new TranslateTransform(0, 0);
        private readonly Grid _stackHost = new Grid();
        private readonly System.Windows.Media.SolidColorBrush _backdropBrush;
        private readonly double _paneWidthDip;
        private readonly double _paneHeightDip;
        private int _currentStackIndex;
        private bool _closing;
        private bool _renderHooked;
        private DateTime _lastRenderUtc;
        private System.Windows.Controls.Image _stagedFromImg;
        private TranslateTransform _stagedFromTransform;
        private bool _singleAnimCompleted;

        public SlideTransitionOverlay(RectPx contentScreenRectPx, double dpiScale)
            : this(contentScreenRectPx, dpiScale, true)
        {
        }

        public SlideTransitionOverlay(RectPx contentScreenRectPx, double dpiScale, bool isDark)
        {
            if (dpiScale <= 0.01) dpiScale = 1.0;

            double leftDip = contentScreenRectPx.Left / dpiScale;
            double topDip = contentScreenRectPx.Top / dpiScale;
            double rightDip = Math.Ceiling(contentScreenRectPx.Right / dpiScale);
            double bottomDip = Math.Ceiling(contentScreenRectPx.Bottom / dpiScale);
            _paneWidthDip = Math.Max(64.0, rightDip - leftDip);
            _paneHeightDip = Math.Max(64.0, bottomDip - topDip);

            _backdropBrush = isDark ? UiPalette.Brush("#141518") : UiPalette.Brush("#F0F4FB");

            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = _backdropBrush;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            Left = leftDip;
            Top = topDip;
            Width = _paneWidthDip;
            Height = _paneHeightDip;

            _canvas = new Canvas();
            _canvas.Width = _paneWidthDip;
            _canvas.Height = _paneHeightDip;
            _canvas.ClipToBounds = true;
            _canvas.Background = _backdropBrush;

            _stackHost.Width = _paneWidthDip;
            _stackHost.RenderTransform = _stackTransform;
            _canvas.Children.Add(_stackHost);

            Content = _canvas;
            Closed += delegate(object s, EventArgs e) { DetachRenderMonitor(); };
        }

        public static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            if (bmp == null) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Bmp);
                    ms.Position = 0;
                    BitmapImage img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = ms;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
            catch
            {
                return null;
            }
        }

        private void AttachRenderMonitor()
        {
            if (_renderHooked || _closing) return;
            _lastRenderUtc = DateTime.UtcNow;
            CompositionTarget.Rendering += OnCompositionRendering;
            _renderHooked = true;
        }

        private void DetachRenderMonitor()
        {
            if (!_renderHooked) return;
            CompositionTarget.Rendering -= OnCompositionRendering;
            _renderHooked = false;
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double deltaMs = (now - _lastRenderUtc).TotalMilliseconds;
            _lastRenderUtc = now;
            if (deltaMs > 1.0 && deltaMs < 1000.0)
            {
                TransitionPerfGuard.RecordFrameDeltaMs(deltaMs);
            }
        }

        private System.Windows.Controls.Image CreateFullSizeImage(BitmapSource src, double topY)
        {
            System.Windows.Controls.Image im = new System.Windows.Controls.Image();
            im.Source = src;
            im.Width = _paneWidthDip;
            im.Height = _paneHeightDip;
            im.Stretch = Stretch.Fill;
            im.Opacity = 1.0;
            im.VerticalAlignment = VerticalAlignment.Top;
            im.HorizontalAlignment = HorizontalAlignment.Left;
            im.Margin = new Thickness(0, topY, 0, 0);
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.Linear);
            return im;
        }

        /// <summary>
        /// Immediately freezes the outgoing frame at Y=0 before calling SwitchToApp,
        /// eliminating any intermediate flicker during native/WebView2 activation.
        /// </summary>
        public void BeginWithSnapshot(BitmapSource fromBmp)
        {
            if (_closing || fromBmp == null) return;
            _canvas.Children.Clear();

            System.Windows.Controls.Image fromImg = CreateFullSizeImage(fromBmp, 0);
            TranslateTransform fromTf = new TranslateTransform(0, 0);
            fromImg.RenderTransform = fromTf;
            fromImg.Opacity = 1.0;
            Canvas.SetLeft(fromImg, 0);
            Canvas.SetTop(fromImg, 0);

            _canvas.Children.Add(fromImg);
            _stagedFromImg = fromImg;
            _stagedFromTransform = fromTf;

            if (!IsVisible) Show();
        }

        /// <summary>
        /// Plays a damped short-stroke slide transition with zero bounce.
        /// Standard: old drifts 50 DIP (170ms QuintOut) & fades out (110ms CubicOut);
        ///           new slides from +/-70 DIP (190ms QuintOut) & fades in (155ms CubicOut).
        /// Low-overhead: old drifts 20 DIP (100ms) & fades out (75ms);
        ///               new slides from +/-28 DIP (110ms) & fades in (95ms).
        /// </summary>
        public void PlayShortStrokeTransition(
            BitmapSource fromBmp,
            BitmapSource toBmp,
            bool moveDown,
            bool lowOverhead,
            Action onCompleted)
        {
            if (_closing)
            {
                if (onCompleted != null) onCompleted();
                return;
            }
            if (fromBmp == null && toBmp == null && _stagedFromImg == null)
            {
                SafeClose();
                if (onCompleted != null) onCompleted();
                return;
            }

            _singleAnimCompleted = false;

            double oldOffsetDip = lowOverhead ? 20.0 : 50.0;
            double newOffsetDip = lowOverhead ? 28.0 : 70.0;
            double oldMoveMs = lowOverhead ? 100.0 : 170.0;
            double oldFadeMs = lowOverhead ? 75.0 : 110.0;
            double newMoveMs = lowOverhead ? 110.0 : 190.0;
            double newFadeMs = lowOverhead ? 95.0 : 155.0;
            double newStartOpacity = lowOverhead ? 0.25 : 0.12;

            IEasingFunction moveEase = lowOverhead
                ? (IEasingFunction)new CubicEase { EasingMode = EasingMode.EaseOut }
                : (IEasingFunction)new QuinticEase { EasingMode = EasingMode.EaseOut };
            CubicEase fadeEase = new CubicEase { EasingMode = EasingMode.EaseOut };

            System.Windows.Controls.Image fromImg = _stagedFromImg;
            TranslateTransform fromTf = _stagedFromTransform;
            _stagedFromImg = null;
            _stagedFromTransform = null;

            if (fromImg == null && fromBmp != null)
            {
                _canvas.Children.Clear();
                fromImg = CreateFullSizeImage(fromBmp, 0);
                fromTf = new TranslateTransform(0, 0);
                fromImg.RenderTransform = fromTf;
                fromImg.Opacity = 1.0;
                Canvas.SetLeft(fromImg, 0);
                Canvas.SetTop(fromImg, 0);
                _canvas.Children.Add(fromImg);
            }

            System.Windows.Controls.Image toImg = null;
            TranslateTransform toTf = null;
            if (toBmp != null)
            {
                if (fromImg == null) _canvas.Children.Clear();
                toImg = CreateFullSizeImage(toBmp, 0);
                toTf = new TranslateTransform(0, moveDown ? newOffsetDip : -newOffsetDip);
                toImg.RenderTransform = toTf;
                toImg.Opacity = newStartOpacity;
                Canvas.SetLeft(toImg, 0);
                Canvas.SetTop(toImg, 0);
                _canvas.Children.Add(toImg);
            }

            if (!IsVisible) Show();
            AttachRenderMonitor();

            Action finishOnce = delegate()
            {
                if (_singleAnimCompleted) return;
                _singleAnimCompleted = true;
                DetachRenderMonitor();
                SafeClose();
                if (onCompleted != null) onCompleted();
            };

            if (fromImg != null && fromTf != null)
            {
                double fromTargetY = moveDown ? -oldOffsetDip : oldOffsetDip;
                DoubleAnimation oldMove = new DoubleAnimation(0.0, fromTargetY, TimeSpan.FromMilliseconds(oldMoveMs));
                oldMove.EasingFunction = moveEase;

                DoubleAnimation oldFade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(oldFadeMs));
                oldFade.EasingFunction = fadeEase;

                if (toImg == null)
                {
                    oldMove.Completed += delegate(object s, EventArgs e) { finishOnce(); };
                }

                fromTf.BeginAnimation(TranslateTransform.YProperty, oldMove);
                fromImg.BeginAnimation(UIElement.OpacityProperty, oldFade);
            }

            if (toImg != null && toTf != null)
            {
                double toStartY = moveDown ? newOffsetDip : -newOffsetDip;
                DoubleAnimation newMove = new DoubleAnimation(toStartY, 0.0, TimeSpan.FromMilliseconds(newMoveMs));
                newMove.EasingFunction = moveEase;
                newMove.Completed += delegate(object s, EventArgs e) { finishOnce(); };

                DoubleAnimation newFade = new DoubleAnimation(newStartOpacity, 1.0, TimeSpan.FromMilliseconds(newFadeMs));
                newFade.EasingFunction = fadeEase;

                toTf.BeginAnimation(TranslateTransform.YProperty, newMove);
                toImg.BeginAnimation(UIElement.OpacityProperty, newFade);
            }
            else if (fromImg == null)
            {
                finishOnce();
            }
        }

        public void PlaySingleTransition(BitmapSource fromBmp, BitmapSource toBmp, bool moveDown, Action onCompleted)
        {
            PlayShortStrokeTransition(fromBmp, toBmp, moveDown, false, onCompleted);
        }

        /// <summary>
        /// Enters or updates the stacked Alt-cycle vertical carousel with QuinticOut damping (no bounce).
        /// </summary>
        public void SetCarouselFrames(List<BitmapSource> frames, int targetIndex)
        {
            SetCarouselFrames(frames, targetIndex, false);
        }

        public void SetCarouselFrames(List<BitmapSource> frames, int targetIndex, bool lowOverhead)
        {
            if (_closing || frames == null || frames.Count == 0) return;
            if (targetIndex < 0) targetIndex = 0;
            if (targetIndex >= frames.Count) targetIndex = frames.Count - 1;

            if (!_canvas.Children.Contains(_stackHost))
            {
                _canvas.Children.Clear();
                _canvas.Children.Add(_stackHost);
            }

            if (_stackImages.Count != frames.Count)
            {
                _stackHost.Children.Clear();
                _stackImages.Clear();
                _stackHost.Height = _paneHeightDip * frames.Count;
                for (int i = 0; i < frames.Count; i++)
                {
                    System.Windows.Controls.Image im = CreateFullSizeImage(frames[i], i * _paneHeightDip);
                    _stackImages.Add(im);
                    _stackHost.Children.Add(im);
                }
                _currentStackIndex = targetIndex;
                _stackTransform.Y = -targetIndex * _paneHeightDip;
                if (!IsVisible) Show();
                return;
            }

            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] != null && _stackImages[i].Source == null)
                    _stackImages[i].Source = frames[i];
            }

            _currentStackIndex = targetIndex;
            double endY = -targetIndex * _paneHeightDip;
            QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation anim = new DoubleAnimation(_stackTransform.Y, endY, TimeSpan.FromMilliseconds(lowOverhead ? 100.0 : 160.0));
            anim.EasingFunction = ease;
            AttachRenderMonitor();
            _stackTransform.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        public void SettleAndClose(Action onCompleted)
        {
            SettleAndClose(false, onCompleted);
        }

        public void SettleAndClose(bool lowOverhead, Action onCompleted)
        {
            if (_closing)
            {
                if (onCompleted != null) onCompleted();
                return;
            }
            double targetY = -_currentStackIndex * _paneHeightDip;
            QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation anim = new DoubleAnimation(_stackTransform.Y, targetY, TimeSpan.FromMilliseconds(lowOverhead ? 100.0 : 160.0));
            anim.EasingFunction = ease;
            anim.Completed += delegate(object s, EventArgs e)
            {
                DetachRenderMonitor();
                SafeClose();
                if (onCompleted != null) onCompleted();
            };
            AttachRenderMonitor();
            _stackTransform.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            DetachRenderMonitor();
            try { Close(); } catch { }
        }
    }
}
