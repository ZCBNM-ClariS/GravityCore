// GravityCore v1.2.2 - Copyright (c) 2026 ClariS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WindowDockHub
{
    public class SplitSwapOverlayWindow : Window
    {
        private const double WindowWidthDip = 36.0;
        private const double WindowHeightDip = 46.0;
        private const double PillWidthDip = 22.0;
        private const double PillHeightDip = 32.0;

        private readonly Action _onSwap;
        private readonly Action<NativeMethods.POINT> _onRightClickMenu;
        private readonly Border _pill;
        private UiPalette _palette;
        private bool _isHovered;
        private bool _closing;

        public SplitSwapOverlayWindow(
            Window owner,
            UiPalette palette,
            Action onSwap,
            Action<NativeMethods.POINT> onRightClickMenu)
        {
            _palette = palette ?? UiPalette.ForDark(true, true);
            _onSwap = onSwap;
            _onRightClickMenu = onRightClickMenu;

            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = false;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Width = WindowWidthDip;
            Height = WindowHeightDip;

            Grid root = new Grid();
            root.Background = Brushes.Transparent;

            _pill = new Border();
            _pill.Width = PillWidthDip;
            _pill.Height = PillHeightDip;
            _pill.CornerRadius = new CornerRadius(11.0);
            _pill.BorderThickness = new Thickness(1.0);
            _pill.Cursor = Cursors.Hand;
            _pill.HorizontalAlignment = HorizontalAlignment.Center;
            _pill.VerticalAlignment = VerticalAlignment.Center;
            _pill.SnapsToDevicePixels = true;

            ToolTipService.SetInitialShowDelay(_pill, 260);
            ToolTipService.SetBetweenShowDelay(_pill, 80);

            _pill.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                _isHovered = true;
                RefreshPillStyle();
            };
            _pill.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                _isHovered = false;
                RefreshPillStyle();
            };
            _pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_onSwap != null) _onSwap();
            };
            _pill.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_onRightClickMenu != null)
                {
                    NativeMethods.POINT pt;
                    if (NativeMethods.GetCursorPos(out pt))
                    {
                        _onRightClickMenu(pt);
                    }
                }
            };

            root.Children.Add(_pill);
            Content = root;

            SourceInitialized += delegate(object s, EventArgs e)
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    long ex = NativeMethods.GetWindowLongPtrValue(hwnd, NativeMethods.GWL_EXSTYLE);
                    ex |= (long)(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
                    NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_EXSTYLE, ex);
                }
            };

            ApplyPaletteAndText(_palette);
        }

        public void ApplyPaletteAndText(UiPalette palette)
        {
            _palette = palette ?? UiPalette.ForDark(true, true);
            DialogStyles.ApplySidebarToolTipStyle(this, _palette, false);
            _pill.ToolTip = L.T("split.swap_tooltip");
            RefreshPillStyle();
        }

        private void RefreshPillStyle()
        {
            bool dark = _palette.IsDark;
            Brush iconBrush;
            if (_isHovered)
            {
                if (dark)
                {
                    _pill.Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2E, 0x3F));
                    _pill.BorderBrush = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
                    iconBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xF9, 0xFF));
                }
                else
                {
                    _pill.Background = Brushes.White;
                    _pill.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
                    iconBrush = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                }

                if (_palette.EnableGlow)
                {
                    _pill.Effect = new DropShadowEffect
                    {
                        Color = dark ? Color.FromRgb(0x60, 0xA5, 0xFA) : Color.FromRgb(0x3B, 0x82, 0xF6),
                        BlurRadius = 10,
                        ShadowDepth = 0,
                        Opacity = dark ? 0.55 : 0.35
                    };
                }
                else
                {
                    _pill.Effect = null;
                }
            }
            else
            {
                if (dark)
                {
                    _pill.Background = new SolidColorBrush(Color.FromArgb(226, 30, 34, 44));
                    _pill.BorderBrush = new SolidColorBrush(Color.FromArgb(145, 76, 86, 106));
                    iconBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
                }
                else
                {
                    _pill.Background = new SolidColorBrush(Color.FromArgb(236, 248, 250, 252));
                    _pill.BorderBrush = new SolidColorBrush(Color.FromArgb(185, 148, 163, 184));
                    iconBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
                }
                _pill.Effect = null;
            }

            _pill.Child = VectorIcons.SwapHorizontalIcon(iconBrush, 13);
        }

        public void UpdatePosition(RectPx dividerScreenRectPx, double dpiScale)
        {
            if (_closing) return;
            if (dpiScale <= 0.01) dpiScale = 1.0;

            double centerXPx = dividerScreenRectPx.Left + dividerScreenRectPx.Width * 0.5;
            double centerYPx = dividerScreenRectPx.Top + dividerScreenRectPx.Height * 0.5;

            double leftDip = Math.Round((centerXPx / dpiScale) - (WindowWidthDip * 0.5));
            double topDip = Math.Round((centerYPx / dpiScale) - (WindowHeightDip * 0.5));

            if (Math.Abs(Left - leftDip) > 0.4) Left = leftDip;
            if (Math.Abs(Top - topDip) > 0.4) Top = topDip;
        }

        public void SetOverlayVisible(bool visible)
        {
            if (_closing) return;
            if (visible)
            {
                if (!IsVisible)
                {
                    try { Show(); } catch { }
                }
            }
            else
            {
                _isHovered = false;
                RefreshPillStyle();
                if (IsVisible)
                {
                    try { Hide(); } catch { }
                }
            }
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
        }
    }
}
