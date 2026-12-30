// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WindowDockHub
{
    public class EmptySplitPlaceholder : Border
    {
        private readonly bool _isLeft;
        private readonly TextBlock _titleLbl;
        private readonly Button _pickBtn;
        private readonly Button _exitBtn;

        public EmptySplitPlaceholder(bool isLeft, UiPalette palette, Action<bool> onPick, Action onExitSplit)
        {
            _isLeft = isLeft;
            Background = palette.Paper;
            BorderBrush = palette.Divider;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Margin = new Thickness(6);
            UiFonts.ApplyTextOptions(this);

            StackPanel center = new StackPanel();
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.VerticalAlignment = VerticalAlignment.Center;

            _titleLbl = new TextBlock();
            _titleLbl.FontFamily = UiFonts.Primary;
            _titleLbl.Text = L.T("split.empty_title");
            _titleLbl.FontSize = 15;
            _titleLbl.FontWeight = FontWeights.SemiBold;
            _titleLbl.Foreground = palette.Minor;
            _titleLbl.HorizontalAlignment = HorizontalAlignment.Center;
            _titleLbl.Margin = new Thickness(0, 0, 0, 14);
            center.Children.Add(_titleLbl);

            _pickBtn = UiFactory.PillButton(L.T("split.empty_btn"), palette, true, false);
            _pickBtn.MinWidth = 170;
            _pickBtn.Height = 36;
            _pickBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (onPick != null) onPick(_isLeft);
            };
            center.Children.Add(_pickBtn);

            _exitBtn = UiFactory.LinkPillButton(L.T("split.exit_split"), palette);
            _exitBtn.Margin = new Thickness(0, 10, 0, 0);
            _exitBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _exitBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (onExitSplit != null) onExitSplit();
            };
            center.Children.Add(_exitBtn);

            Child = center;
        }

        public void ApplyPaletteAndText(UiPalette palette)
        {
            Background = palette.Paper;
            BorderBrush = palette.Divider;
            _titleLbl.Foreground = palette.Minor;
            _titleLbl.Text = L.T("split.empty_title");
            _pickBtn.Content = L.T("split.empty_btn");
            _exitBtn.Content = L.T("split.exit_split");
        }
    }
}
