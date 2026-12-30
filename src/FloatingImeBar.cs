// GravityCore v1.4.4 - Copyright (c) 2026 ClariS
// Native WPF floating IME fallback input bar (strict C# 5.0 / .NET 4.x, zero NuGet deps)
using System;
using System.Collections.Specialized;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WindowDockHub
{
    public class FloatingImeBar : Window
    {
        private readonly Action _onRestoreChatFocus;
        private readonly Action<double, double> _onCustomPositionChanged;
        private readonly Action<bool> _onToggleAutoSend;
        private readonly Action<bool> _onDismissed;

        private Border _shellBorder;
        private Border _dragGrip;
        private TextBox _inputBox;
        private TextBlock _placeholderText;
        private Button _modeBtn;
        private Button _sendBtn;
        private Button _closeBtn;
        private bool _autoSend;
        private bool _isDark = true;
        private bool _suppressDismissEvent;

        private class ClipboardSnapshot
        {
            public bool HasText;
            public string Text;
            public bool HasImage;
            public BitmapSource Image;
            public bool HasFileDrop;
            public StringCollection FileDropList;
        }

        public FloatingImeBar(
            Window owner,
            UiPalette palette,
            bool autoSend,
            Action onRestoreChatFocus,
            Action<double, double> onCustomPositionChanged,
            Action<bool> onToggleAutoSend,
            Action<bool> onDismissed)
        {
            Owner = owner;
            _autoSend = autoSend;
            _onRestoreChatFocus = onRestoreChatFocus;
            _onCustomPositionChanged = onCustomPositionChanged;
            _onToggleAutoSend = onToggleAutoSend;
            _onDismissed = onDismissed;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = 540;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

            BuildUi();
            ApplyPalette(palette, autoSend);

            Deactivated += delegate(object s, EventArgs e)
            {
                if (!IsVisible || _suppressDismissEvent) return;
                HideSilently(false);
            };
        }

        private void BuildUi()
        {
            Border marginWrap = new Border();
            marginWrap.Padding = new Thickness(12, 10, 12, 12);
            marginWrap.Background = Brushes.Transparent;

            _shellBorder = new Border();
            _shellBorder.CornerRadius = new CornerRadius(14);
            _shellBorder.BorderThickness = new Thickness(1.2);
            _shellBorder.MinHeight = 46;
            _shellBorder.MaxHeight = 116;
            _shellBorder.SnapsToDevicePixels = true;

            DropShadowEffect glow = new DropShadowEffect();
            glow.BlurRadius = 18;
            glow.ShadowDepth = 4;
            glow.Opacity = 0.42;
            glow.Color = Color.FromRgb(18, 42, 86);
            _shellBorder.Effect = glow;

            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Col 0: drag grip (double-click resets custom position)
            _dragGrip = new Border();
            _dragGrip.Width = 24;
            _dragGrip.Background = Brushes.Transparent;
            _dragGrip.Cursor = Cursors.SizeAll;
            _dragGrip.Margin = new Thickness(4, 0, 0, 0);
            _dragGrip.ToolTip = L.T("imebar.drag_tip");

            Canvas gripDots = new Canvas();
            gripDots.Width = 10;
            gripDots.Height = 16;
            gripDots.VerticalAlignment = VerticalAlignment.Center;
            gripDots.HorizontalAlignment = HorizontalAlignment.Center;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    Ellipse dot = new Ellipse();
                    dot.Width = 2.6;
                    dot.Height = 2.6;
                    dot.Fill = UiPalette.Brush("#64748B");
                    Canvas.SetLeft(dot, c * 5.0 + 1.0);
                    Canvas.SetTop(dot, r * 5.2 + 1.0);
                    gripDots.Children.Add(dot);
                }
            }
            _dragGrip.Child = gripDots;
            _dragGrip.MouseLeftButtonDown += OnDragGripMouseDown;
            Grid.SetColumn(_dragGrip, 0);
            root.Children.Add(_dragGrip);

            // Col 1: IME-enabled TextBox + placeholder overlay
            Grid inputWrap = new Grid();
            inputWrap.Margin = new Thickness(4, 6, 8, 6);
            inputWrap.VerticalAlignment = VerticalAlignment.Center;

            _placeholderText = new TextBlock();
            _placeholderText.FontSize = 13.5;
            _placeholderText.VerticalAlignment = VerticalAlignment.Center;
            _placeholderText.IsHitTestVisible = false;
            _placeholderText.TextTrimming = TextTrimming.CharacterEllipsis;
            _placeholderText.Margin = new Thickness(3, 0, 0, 0);
            inputWrap.Children.Add(_placeholderText);

            _inputBox = new TextBox();
            _inputBox.AcceptsReturn = false;
            _inputBox.TextWrapping = TextWrapping.Wrap;
            _inputBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _inputBox.Background = Brushes.Transparent;
            _inputBox.BorderThickness = new Thickness(0);
            _inputBox.FontSize = 14;
            _inputBox.Padding = new Thickness(2, 4, 2, 4);
            _inputBox.VerticalContentAlignment = VerticalAlignment.Center;
            _inputBox.CaretBrush = UiPalette.Brush("#60A5FA");
            _inputBox.SelectionBrush = UiPalette.Brush("#553B82F6");
            InputMethod.SetIsInputMethodEnabled(_inputBox, true);
            _inputBox.TextChanged += delegate(object s, TextChangedEventArgs e)
            {
                if (_placeholderText != null)
                {
                    _placeholderText.Visibility = string.IsNullOrEmpty(_inputBox.Text)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }
            };
            _inputBox.PreviewKeyDown += OnInputPreviewKeyDown;
            inputWrap.Children.Add(_inputBox);
            Grid.SetColumn(inputWrap, 1);
            root.Children.Add(inputWrap);

            // Col 2: mode pill + send button + close button
            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.VerticalAlignment = VerticalAlignment.Center;
            actions.Margin = new Thickness(0, 0, 8, 0);

            _modeBtn = new Button();
            _modeBtn.Height = 26;
            _modeBtn.Padding = new Thickness(8, 0, 8, 0);
            _modeBtn.Margin = new Thickness(0, 0, 6, 0);
            _modeBtn.FontSize = 11.5;
            _modeBtn.FontWeight = FontWeights.Medium;
            _modeBtn.Cursor = Cursors.Hand;
            _modeBtn.Focusable = false;
            _modeBtn.BorderThickness = new Thickness(1);
            _modeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _autoSend = !_autoSend;
                UpdateModeVisuals();
                if (_onToggleAutoSend != null) _onToggleAutoSend(_autoSend);
                FocusInputBoxAsync();
            };
            actions.Children.Add(_modeBtn);

            _sendBtn = new Button();
            _sendBtn.Width = 30;
            _sendBtn.Height = 30;
            _sendBtn.Margin = new Thickness(0, 0, 4, 0);
            _sendBtn.Cursor = Cursors.Hand;
            _sendBtn.Focusable = false;
            _sendBtn.BorderThickness = new Thickness(0);
            Path sendIcon = new Path();
            sendIcon.Data = Geometry.Parse("M 2,13 L 15,7.5 L 2,2 L 2,6.2 L 10.5,7.5 L 2,8.8 Z");
            sendIcon.Fill = Brushes.White;
            sendIcon.Width = 14;
            sendIcon.Height = 14;
            sendIcon.Stretch = Stretch.Uniform;
            sendIcon.Margin = new Thickness(1, 0, 0, 0);
            _sendBtn.Content = sendIcon;
            _sendBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                CommitAndDeliver();
            };
            actions.Children.Add(_sendBtn);

            _closeBtn = new Button();
            _closeBtn.Width = 24;
            _closeBtn.Height = 24;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.Focusable = false;
            _closeBtn.BorderThickness = new Thickness(0);
            _closeBtn.Background = Brushes.Transparent;
            _closeBtn.Content = "×";
            _closeBtn.FontSize = 15;
            _closeBtn.Padding = new Thickness(0);
            _closeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                CancelAndHide();
            };
            actions.Children.Add(_closeBtn);

            Grid.SetColumn(actions, 2);
            root.Children.Add(actions);

            _shellBorder.Child = root;
            marginWrap.Child = _shellBorder;
            Content = marginWrap;
        }

        private void OnDragGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (e.ClickCount == 2)
            {
                if (_onCustomPositionChanged != null) _onCustomPositionChanged(-1, -1);
                e.Handled = true;
                return;
            }
            bool prevSuppress = _suppressDismissEvent;
            _suppressDismissEvent = true;
            try
            {
                DragMove();
                if (_onCustomPositionChanged != null)
                {
                    _onCustomPositionChanged(Left, Top);
                }
            }
            catch { }
            finally
            {
                _suppressDismissEvent = prevSuppress;
                FocusInputBoxAsync();
            }
        }

        private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    int idx = _inputBox.CaretIndex;
                    _inputBox.SelectedText = Environment.NewLine;
                    _inputBox.CaretIndex = idx + Environment.NewLine.Length;
                    e.Handled = true;
                    return;
                }
                e.Handled = true;
                CommitAndDeliver();
                return;
            }
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelAndHide();
            }
        }

        public void ApplyPalette(UiPalette palette, bool autoSend)
        {
            _isDark = palette == null || palette.IsDark;
            _autoSend = autoSend;

            if (_shellBorder != null)
            {
                _shellBorder.Background = UiPalette.Brush(_isDark ? "#EB161B26" : "#F5FFFFFF");
                _shellBorder.BorderBrush = UiPalette.Brush(_isDark ? "#6660A5FA" : "#803B82F6");
                DropShadowEffect eff = _shellBorder.Effect as DropShadowEffect;
                if (eff != null)
                {
                    eff.Color = _isDark ? Color.FromRgb(16, 48, 108) : Color.FromRgb(59, 130, 246);
                    eff.Opacity = _isDark ? 0.50 : 0.24;
                }
            }
            if (_inputBox != null)
            {
                _inputBox.Foreground = UiPalette.Brush(_isDark ? "#F1F5F9" : "#0F172A");
                _inputBox.CaretBrush = UiPalette.Brush(_isDark ? "#60A5FA" : "#2563EB");
            }
            if (_placeholderText != null)
            {
                _placeholderText.Foreground = UiPalette.Brush(_isDark ? "#7C8AA5" : "#64748B");
            }
            if (_sendBtn != null)
            {
                _sendBtn.Background = UiPalette.Brush(_isDark ? "#2563EB" : "#3B82F6");
                _sendBtn.Template = UiFactory.PillButtonTemplate(15, UiPalette.Brush("#3B82F6"), UiPalette.Brush("#1D4ED8"), null, true);
            }
            if (_closeBtn != null)
            {
                _closeBtn.Foreground = UiPalette.Brush(_isDark ? "#94A3B8" : "#64748B");
                _closeBtn.Template = UiFactory.PillButtonTemplate(12, UiPalette.Brush(_isDark ? "#263044" : "#E2E8F0"));
            }
            if (_dragGrip != null)
            {
                _dragGrip.ToolTip = L.T("imebar.drag_tip");
            }
            UpdateModeVisuals();
        }

        private void UpdateModeVisuals()
        {
            if (_placeholderText != null)
            {
                _placeholderText.Text = _autoSend ? L.T("imebar.placeholder_autosend") : L.T("imebar.placeholder");
                _placeholderText.Visibility = (_inputBox != null && !string.IsNullOrEmpty(_inputBox.Text))
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
            if (_sendBtn != null)
            {
                _sendBtn.ToolTip = _autoSend ? L.T("imebar.send_tip_auto") : L.T("imebar.send_tip");
            }
            if (_modeBtn != null)
            {
                _modeBtn.Content = _autoSend ? L.T("imebar.mode_send") : L.T("imebar.mode_paste");
                if (_autoSend)
                {
                    Brush bg = UiPalette.Brush(_isDark ? "#223B82F6" : "#DBEAFE");
                    Brush hover = UiPalette.Brush(_isDark ? "#383B82F6" : "#BFDBFE");
                    Brush border = UiPalette.Brush(_isDark ? "#6660A5FA" : "#60A5FA");
                    _modeBtn.Background = bg;
                    _modeBtn.BorderBrush = border;
                    _modeBtn.Foreground = UiPalette.Brush(_isDark ? "#93C5FD" : "#1D4ED8");
                    _modeBtn.Template = UiFactory.PillButtonTemplate(7, hover, bg, border, true);
                }
                else
                {
                    Brush bg = UiPalette.Brush(_isDark ? "#222938" : "#F1F5F9");
                    Brush hover = UiPalette.Brush(_isDark ? "#2E384D" : "#E2E8F0");
                    Brush border = UiPalette.Brush(_isDark ? "#374151" : "#CBD5E1");
                    _modeBtn.Background = bg;
                    _modeBtn.BorderBrush = border;
                    _modeBtn.Foreground = UiPalette.Brush(_isDark ? "#CBD5E1" : "#475569");
                    _modeBtn.Template = UiFactory.PillButtonTemplate(7, hover, bg, border, true);
                }
            }
        }

        public void ShowForPane(RectPx paneScreenRectPx, double dpiScale, double customX, double customY)
        {
            if (dpiScale <= 0.01) dpiScale = 1.0;

            double barW = Width;
            double barH = 70.0;
            double targetLeft;
            double targetTop;

            if (customX >= 0 && customY >= 0)
            {
                targetLeft = customX;
                targetTop = customY;
            }
            else
            {
                double paneLeftDip = paneScreenRectPx.Left / dpiScale;
                double paneWidthDip = paneScreenRectPx.Width / dpiScale;
                double paneBottomDip = paneScreenRectPx.Bottom / dpiScale;
                targetLeft = paneLeftDip + (paneWidthDip - barW) / 2.0;
                targetTop = paneBottomDip - 104.0 - barH;
            }

            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;
            if (targetLeft < vsLeft + 4) targetLeft = vsLeft + 4;
            if (targetTop < vsTop + 4) targetTop = vsTop + 4;
            if (targetLeft + barW > vsRight - 4) targetLeft = vsRight - barW - 4;
            if (targetTop + barH > vsBottom - 4) targetTop = vsBottom - barH - 4;

            Left = targetLeft;
            Top = targetTop;

            _suppressDismissEvent = true;
            try
            {
                if (!IsVisible) Show();
                Activate();
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.SetForegroundWindow(hwnd);
                }
            }
            catch { }
            _suppressDismissEvent = false;

            FocusInputBoxAsync();
        }

        private void FocusInputBoxAsync()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate()
            {
                if (!IsVisible || _inputBox == null) return;
                _inputBox.Focus();
                Keyboard.Focus(_inputBox);
                _inputBox.CaretIndex = _inputBox.Text != null ? _inputBox.Text.Length : 0;
            }));
        }

        public void CancelAndHide()
        {
            if (_inputBox != null) _inputBox.Text = string.Empty;
            HideSilently(true);
        }

        public void HideSilently(bool notifyUserDismissed)
        {
            _suppressDismissEvent = true;
            try
            {
                if (IsVisible) Hide();
            }
            catch { }
            _suppressDismissEvent = false;

            if (_onDismissed != null)
            {
                _onDismissed(notifyUserDismissed);
            }
        }

        private void CommitAndDeliver()
        {
            string text = _inputBox != null ? _inputBox.Text : string.Empty;
            if (_inputBox != null) _inputBox.Text = string.Empty;

            _suppressDismissEvent = true;
            try
            {
                if (IsVisible) Hide();
            }
            catch { }
            _suppressDismissEvent = false;

            if (string.IsNullOrEmpty(text))
            {
                if (_onDismissed != null) _onDismissed(true);
                return;
            }

            bool doSend = _autoSend;
            Task unused = DeliverTextToChatAsync(text, doSend);
        }

        private async Task DeliverTextToChatAsync(string text, bool autoSend)
        {
            ClipboardSnapshot snap = CaptureClipboardWithRetry();
            bool wroteNew = TryClipboardOp(delegate()
            {
                Clipboard.SetText(text);
            });

            if (_onRestoreChatFocus != null)
            {
                _onRestoreChatFocus();
            }

            await Task.Delay(65);
            if (wroteNew)
            {
                NativeMethods.SendCtrlV();
                if (autoSend)
                {
                    await Task.Delay(75);
                    NativeMethods.SendEnterKey();
                }
            }

            await Task.Delay(200);
            RestoreClipboardWithRetry(snap);

            if (_onDismissed != null)
            {
                _onDismissed(false);
            }
        }

        private static bool TryClipboardOp(Action op)
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    op();
                    return true;
                }
                catch
                {
                    System.Threading.Thread.Sleep(25);
                }
            }
            return false;
        }

        private static ClipboardSnapshot CaptureClipboardWithRetry()
        {
            ClipboardSnapshot snap = new ClipboardSnapshot();
            TryClipboardOp(delegate()
            {
                if (Clipboard.ContainsText())
                {
                    snap.HasText = true;
                    snap.Text = Clipboard.GetText();
                }
                else if (Clipboard.ContainsFileDropList())
                {
                    snap.HasFileDrop = true;
                    snap.FileDropList = Clipboard.GetFileDropList();
                }
                else if (Clipboard.ContainsImage())
                {
                    snap.HasImage = true;
                    snap.Image = Clipboard.GetImage();
                }
            });
            return snap;
        }

        private static void RestoreClipboardWithRetry(ClipboardSnapshot snap)
        {
            if (snap == null) return;
            if (!snap.HasText && !snap.HasFileDrop && !snap.HasImage) return;
            TryClipboardOp(delegate()
            {
                if (snap.HasText)
                    Clipboard.SetText(snap.Text ?? string.Empty);
                else if (snap.HasFileDrop && snap.FileDropList != null)
                    Clipboard.SetFileDropList(snap.FileDropList);
                else if (snap.HasImage && snap.Image != null)
                    Clipboard.SetImage(snap.Image);
            });
        }
    }
}
