// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace WindowDockHub
{
    public class ChatDialogBase : Window
    {
        protected Border ShellBorder;
        protected Grid RootGrid;
        protected StackPanel HeaderRight;
        protected TextBlock TitleBlock;
        protected ContentPresenter BodyPresenter;
        protected UiPalette Palette;

        protected ChatDialogBase(string title, double width, double height, bool isDark)
            : this(title, width, height, isDark, true)
        {
        }

        protected ChatDialogBase(string title, double width, double height, bool isDark, bool enableGlow)
        {
            Palette = UiPalette.ForDark(isDark, enableGlow);
            DialogStyles.ApplyTo(this, Palette);
            Title = title;
            Width = width + 28;
            Height = height + 28;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Microsoft YaHei UI");

            ShellBorder = new Border();
            ShellBorder.Margin = new Thickness(14);
            ShellBorder.CornerRadius = new CornerRadius(18);
            ShellBorder.Background = Palette.Paper;
            ShellBorder.BorderBrush = Palette.DialogRimBrush;
            ShellBorder.BorderThickness = new Thickness(1);
            ShellBorder.Effect = Palette.CreateShadow();

            RootGrid = new Grid();
            RootGrid.Margin = new Thickness(24, 18, 24, 20);
            RootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header bar (draggable)
            DockPanel header = new DockPanel();
            header.Background = Brushes.Transparent;
            header.Margin = new Thickness(0, 0, 0, 14);
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            HeaderRight = new StackPanel();
            HeaderRight.Orientation = Orientation.Horizontal;
            HeaderRight.Children.Add(UiFactory.CloseCircleButton(Palette, delegate() { Close(); }));
            DockPanel.SetDock(HeaderRight, Dock.Right);
            header.Children.Add(HeaderRight);

            TitleBlock = new TextBlock();
            TitleBlock.Text = title;
            TitleBlock.FontSize = 18;
            TitleBlock.FontWeight = FontWeights.Bold;
            TitleBlock.Foreground = Palette.Ink;
            TitleBlock.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(TitleBlock);

            Grid.SetRow(header, 0);
            RootGrid.Children.Add(header);

            BodyPresenter = new ContentPresenter();
            Grid.SetRow(BodyPresenter, 1);
            RootGrid.Children.Add(BodyPresenter);

            ShellBorder.Child = RootGrid;
            Content = ShellBorder;

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };
        }

        protected void RefreshShellPalette(bool isDark)
        {
            RefreshShellPalette(isDark, Palette == null || Palette.EnableGlow);
        }

        protected void RefreshShellPalette(bool isDark, bool enableGlow)
        {
            Palette = UiPalette.ForDark(isDark, enableGlow);
            DialogStyles.ApplyTo(this, Palette);
            ShellBorder.Background = Palette.Paper;
            ShellBorder.BorderBrush = Palette.DialogRimBrush;
            ShellBorder.BorderThickness = new Thickness(1);
            ShellBorder.Effect = Palette.CreateShadow();
            TitleBlock.Foreground = Palette.Ink;
            HeaderRight.Children.Clear();
            HeaderRight.Children.Add(UiFactory.CloseCircleButton(Palette, delegate() { Close(); }));
        }
    }

    public class ConfirmExitDialog : ChatDialogBase
    {
        public bool ExitConfirmed;
        public bool CloseAllApps;

        public ConfirmExitDialog(bool isDark) : base(L.T("exit.title"), 400, 210, isDark)
        {
            Grid body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock desc = new TextBlock();
            desc.Text = L.T("exit.msg");
            desc.TextWrapping = TextWrapping.Wrap;
            desc.LineHeight = 22;
            desc.FontSize = 13;
            desc.Foreground = Palette.Minor;
            Grid.SetRow(desc, 0);
            body.Children.Add(desc);

            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            btns.Margin = new Thickness(0, 14, 0, 0);

            Button cancelBtn = UiFactory.PillButton(L.T("common.cancel"), Palette, false, false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            btns.Children.Add(cancelBtn);

            Button keepBtn = UiFactory.PillButton(L.T("exit.confirm"), Palette, true, false);
            keepBtn.Margin = new Thickness(0, 0, 8, 0);
            keepBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                ExitConfirmed = true;
                CloseAllApps = false;
                Close();
            };
            btns.Children.Add(keepBtn);

            Button closeAllBtn = UiFactory.PillButton("关闭全部", Palette, false, false);
            closeAllBtn.Background = UiPalette.Brush("#C62948");
            closeAllBtn.Foreground = Brushes.White;
            closeAllBtn.Template = UiFactory.PillButtonTemplate(19, UiPalette.Brush("#D93654"));
            closeAllBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                ExitConfirmed = true;
                CloseAllApps = true;
                Close();
            };
            btns.Children.Add(closeAllBtn);

            Grid.SetRow(btns, 1);
            body.Children.Add(btns);

            BodyPresenter.Content = body;
        }
    }

    public class ShortcutsDialog : ChatDialogBase
    {
        public ShortcutsDialog(bool isDark) : base("全局快捷键", 380, 260, isDark)
        {
            Grid body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel list = new StackPanel();
            AddShortcutRow(list, "Alt + 1 ~ 9", "按顺序切换侧栏中的应用窗口");
            AddShortcutRow(list, "Alt + Q", "在最近两个应用间秒切");
            AddShortcutRow(list, "Alt + S", "并排显示（左右 / 上下）对照模式");
            Grid.SetRow(list, 0);
            body.Children.Add(list);

            Button ok = UiFactory.PillButton("知道了", Palette, true, false);
            ok.HorizontalAlignment = HorizontalAlignment.Right;
            ok.Width = 92;
            ok.Margin = new Thickness(0, 12, 0, 0);
            ok.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            Grid.SetRow(ok, 1);
            body.Children.Add(ok);

            BodyPresenter.Content = body;
        }

        private void AddShortcutRow(StackPanel parent, string keyText, string descText)
        {
            DockPanel row = new DockPanel();
            row.Margin = new Thickness(0, 6, 0, 6);

            Border keyBadge = new Border();
            keyBadge.Background = Palette.Muted;
            keyBadge.BorderBrush = Palette.Divider;
            keyBadge.BorderThickness = new Thickness(1);
            keyBadge.CornerRadius = new CornerRadius(8);
            keyBadge.Padding = new Thickness(10, 4, 10, 4);
            keyBadge.Width = 104;
            TextBlock kt = new TextBlock();
            kt.Text = keyText;
            kt.FontSize = 12.5;
            kt.FontWeight = FontWeights.SemiBold;
            kt.Foreground = Palette.Accent;
            kt.HorizontalAlignment = HorizontalAlignment.Center;
            keyBadge.Child = kt;
            DockPanel.SetDock(keyBadge, Dock.Left);
            row.Children.Add(keyBadge);

            TextBlock dt = new TextBlock();
            dt.Text = descText;
            dt.FontSize = 13;
            dt.Foreground = Palette.Ink;
            dt.VerticalAlignment = VerticalAlignment.Center;
            dt.Margin = new Thickness(14, 0, 0, 0);
            row.Children.Add(dt);

            parent.Children.Add(row);

            Border sep = new Border();
            sep.Height = 1;
            sep.Background = Palette.Divider;
            parent.Children.Add(sep);
        }
    }

    public class SettingsDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly Action _onRequestExit;
        private readonly Action _onOpenManage;
        private readonly Action _onOpenShortcuts;
        private readonly Action _onOpenUpdates;
        private ScrollViewer _scrollViewer;

        public SettingsDialog(WindowDockManager manager, Action onOpenManage, Action onOpenShortcuts, Action onRequestExit)
            : this(manager, onOpenManage, onOpenShortcuts, onRequestExit, null)
        {
        }

        public SettingsDialog(WindowDockManager manager, Action onOpenManage, Action onOpenShortcuts, Action onRequestExit, Action onOpenUpdates)
            : base(L.T("settings.title"), 486, 660, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _onOpenManage = onOpenManage;
            _onOpenShortcuts = onOpenShortcuts;
            _onRequestExit = onRequestExit;
            _onOpenUpdates = onOpenUpdates;
            BuildContent();
        }

        private void BuildContent()
        {
            double prevOffset = _scrollViewer != null ? _scrollViewer.VerticalOffset : 0.0;

            Grid body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.Padding = new Thickness(0, 0, 4, 0);
            _scrollViewer = sv;

            StackPanel stack = new StackPanel();

            // Section: Color Mode
            TextBlock modeLabel = new TextBlock();
            modeLabel.Text = L.T("settings.theme");
            modeLabel.FontSize = 14;
            modeLabel.FontWeight = FontWeights.SemiBold;
            modeLabel.Foreground = Palette.Ink;
            modeLabel.Margin = new Thickness(0, 0, 0, 10);
            stack.Children.Add(modeLabel);

            Grid cardsGrid = new Grid();
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.Margin = new Thickness(0, 0, 0, 14);

            string curMode = ThemeHelper.NormalizeMode(_manager.Config.ThemeMode);
            Border cSys = BuildThemeCard(ThemeHelper.ModeSystem, L.T("settings.theme_system"), curMode == ThemeHelper.ModeSystem);
            Grid.SetColumn(cSys, 0);
            cardsGrid.Children.Add(cSys);

            Border cLight = BuildThemeCard(ThemeHelper.ModeLight, L.T("settings.theme_light"), curMode == ThemeHelper.ModeLight);
            Grid.SetColumn(cLight, 2);
            cardsGrid.Children.Add(cLight);

            Border cDark = BuildThemeCard(ThemeHelper.ModeDark, L.T("settings.theme_dark"), curMode == ThemeHelper.ModeDark);
            Grid.SetColumn(cDark, 4);
            cardsGrid.Children.Add(cDark);

            stack.Children.Add(cardsGrid);

            // Language selector
            stack.Children.Add(BuildSegmentRow(
                L.T("settings.language"),
                new string[] { L.LangAuto, L.LangZhCn, L.LangEnUs },
                new string[] { L.T("settings.lang_auto"), L.T("settings.lang_zh"), L.T("settings.lang_en") },
                L.NormalizeMode(_manager.Config.Language),
                delegate(string val)
                {
                    _manager.SetLanguage(val);
                    TitleBlock.Text = L.T("settings.title");
                    BuildContent();
                }));

            // Sidebar dock side selector
            stack.Children.Add(BuildSegmentRow(
                L.T("settings.dock_side"),
                new string[] { "left", "right" },
                new string[] { L.T("settings.dock_left"), L.T("settings.dock_right") },
                _manager.IsSidebarOnRight ? "right" : "left",
                delegate(string val)
                {
                    _manager.SetSidebarDockSide(val);
                    BuildContent();
                }));

            // Backdrop Blur toggle (Item 5)
            stack.Children.Add(BuildSwitchRow(
                L.T("settings.backdrop_blur"),
                L.T("settings.backdrop_blur_desc"),
                _manager.Config.EnableBackdropBlur,
                delegate(bool val)
                {
                    _manager.SetBackdropBlurEnabled(val);
                    RefreshShellPalette(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
                    BuildContent();
                }));

            // Low-overhead lightweight transition toggle
            stack.Children.Add(BuildSwitchRow(
                L.T("settings.low_overhead"),
                L.T("settings.low_overhead_desc"),
                _manager.Config.LowOverheadMode,
                delegate(bool val)
                {
                    _manager.SetLowOverheadMode(val);
                    RefreshShellPalette(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
                    BuildContent();
                }));

            // Switch rows
            stack.Children.Add(BuildSwitchRow(
                L.T("sidebar.expand"),
                "显示应用名称、运行状态与底部文字标签",
                _manager.Config.RailExpanded,
                delegate(bool val)
                {
                    _manager.SetRailExpanded(val);
                }));

            stack.Children.Add(BuildSwitchRow(
                L.T("settings.autostart"),
                L.T("app.full_name"),
                _manager.Config.StartWithWindows,
                delegate(bool val)
                {
                    _manager.Config.StartWithWindows = val;
                    ConfigStore.ApplyAutoStart(val, Process.GetCurrentProcess().MainModule.FileName);
                    _manager.SaveConfigChanges();
                }));

            stack.Children.Add(BuildSwitchRow(
                L.T("settings.start_minimized"),
                L.T("tray.show_main"),
                _manager.Config.StartMinimizedToTray,
                delegate(bool val)
                {
                    _manager.Config.StartMinimizedToTray = val;
                    _manager.SaveConfigChanges();
                }));

            stack.Children.Add(BuildSwitchRow(
                L.T("settings.auto_attach"),
                "",
                _manager.Config.AutoAttachOnStartup,
                delegate(bool val)
                {
                    _manager.Config.AutoAttachOnStartup = val;
                    _manager.SaveConfigChanges();
                }));

            stack.Children.Add(BuildSwitchRow(
                L.T("settings.consolidate_tray"),
                "",
                _manager.Config.ConsolidateTrayIcons,
                delegate(bool val)
                {
                    _manager.SetConsolidateTrayIcons(val);
                }));

            // Do Not Disturb (Item 17)
            stack.Children.Add(BuildSwitchRow(
                L.T("settings.dnd"),
                L.T("settings.dnd_desc"),
                _manager.Config.DoNotDisturb,
                delegate(bool val)
                {
                    _manager.SetDoNotDisturb(val);
                }));

            // Radial Menu (Item 6)
            stack.Children.Add(BuildSwitchRow(
                L.T("settings.radial_enable"),
                L.T("hk.radial_note"),
                _manager.Config.RadialMenuEnabled,
                delegate(bool val)
                {
                    _manager.Config.RadialMenuEnabled = val;
                    _manager.SaveConfigChanges();
                }));

            stack.Children.Add(BuildSwitchRow(
                L.T("settings.radial_global"),
                L.T("settings.radial_global_desc"),
                _manager.Config.RadialMenuGlobalTrigger,
                delegate(bool val)
                {
                    _manager.Config.RadialMenuGlobalTrigger = val;
                    _manager.SaveConfigChanges();
                }));

            // Hibernation / Memory Protection card (Item 16)
            stack.Children.Add(BuildHibernationSection());

            // Global SMTP mail auth & recipient address book (ChatWindowCollector)
            stack.Children.Add(ChatCollectorUi.BuildGlobalMailAuthSection(_manager, Palette, this));

            // GitHub Updates card (Item 4)
            stack.Children.Add(BuildUpdateSection());

            // Link row
            WrapPanel links = new WrapPanel();
            links.Margin = new Thickness(-10, 12, 0, 8);

            Button manageBtn = UiFactory.LinkPillButton(L.T("settings.manage_apps"), Palette);
            manageBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onOpenManage != null) _onOpenManage();
            };
            links.Children.Add(manageBtn);

            Button hkBtn = UiFactory.LinkPillButton(L.T("settings.manage_shortcuts"), Palette);
            hkBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onOpenShortcuts != null) _onOpenShortcuts();
            };
            links.Children.Add(hkBtn);

            Button scBtn = UiFactory.LinkPillButton("重建桌面快捷方式", Palette);
            scBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                try
                {
                    ConfigStore.CreateDesktopShortcut(Process.GetCurrentProcess().MainModule.FileName);
                    scBtn.Content = "✓";
                }
                catch { }
            };
            links.Children.Add(scBtn);

            stack.Children.Add(links);

            // About footer (Item 20: ClariS & v1.1.0)
            Border aboutCard = new Border();
            aboutCard.Background = Palette.Muted;
            aboutCard.BorderBrush = Palette.Divider;
            aboutCard.BorderThickness = new Thickness(1);
            aboutCard.CornerRadius = new CornerRadius(12);
            aboutCard.Padding = new Thickness(12, 10, 12, 10);
            aboutCard.Margin = new Thickness(0, 6, 0, 4);
            StackPanel abSp = new StackPanel();
            TextBlock abLine = new TextBlock();
            abLine.Text = L.F("settings.about_line", ConfigStore.AppVersion, ConfigStore.DeveloperName);
            abLine.FontSize = 12.5;
            abLine.FontWeight = FontWeights.SemiBold;
            abLine.Foreground = Palette.Ink;
            abSp.Children.Add(abLine);
            TextBlock abCopy = new TextBlock();
            abCopy.Text = L.T("settings.about_copy");
            abCopy.FontSize = 11.2;
            abCopy.Foreground = Palette.Minor;
            abCopy.Margin = new Thickness(0, 2, 0, 0);
            abSp.Children.Add(abCopy);
            aboutCard.Child = abSp;
            stack.Children.Add(aboutCard);

            Grid.SetRow(sv, 0);
            sv.Content = stack;
            body.Children.Add(sv);

            // Footer buttons
            DockPanel footer = new DockPanel();
            footer.Margin = new Thickness(0, 12, 0, 0);

            Button exitBtn = UiFactory.PillButton(L.T("settings.exit_btn"), Palette, false, true);
            exitBtn.Padding = new Thickness(12, 8, 12, 8);
            exitBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onRequestExit != null) _onRequestExit();
            };
            DockPanel.SetDock(exitBtn, Dock.Left);
            footer.Children.Add(exitBtn);

            Button doneBtn = UiFactory.PillButton(L.T("common.ok"), Palette, true, false);
            doneBtn.Width = 84;
            doneBtn.HorizontalAlignment = HorizontalAlignment.Right;
            doneBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            DockPanel.SetDock(doneBtn, Dock.Right);
            footer.Children.Add(doneBtn);

            Grid.SetRow(footer, 1);
            body.Children.Add(footer);

            BodyPresenter.Content = body;

            if (prevOffset > 0.0)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    try { sv.ScrollToVerticalOffset(prevOffset); } catch { }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private Border BuildSegmentRow(string title, string[] values, string[] labels, string current, Action<string> onPick)
        {
            Border wrap = new Border();
            wrap.Margin = new Thickness(0, 0, 0, 10);
            DockPanel dp = new DockPanel();
            dp.LastChildFill = true;

            StackPanel btnWrap = new StackPanel();
            btnWrap.Orientation = Orientation.Horizontal;
            for (int i = 0; i < values.Length; i++)
            {
                bool active = string.Equals(values[i], current, StringComparison.OrdinalIgnoreCase);
                Button b = UiFactory.PillButton(labels[i], Palette, active, false);
                b.Height = 28;
                b.Padding = new Thickness(10, 0, 10, 0);
                b.FontSize = 11.5;
                b.Margin = new Thickness(i == 0 ? 0 : 6, 0, 0, 0);
                string capVal = values[i];
                b.Click += delegate(object s, RoutedEventArgs e)
                {
                    if (onPick != null) onPick(capVal);
                };
                btnWrap.Children.Add(b);
            }
            DockPanel.SetDock(btnWrap, Dock.Right);
            dp.Children.Add(btnWrap);

            TextBlock lbl = new TextBlock();
            lbl.Text = title;
            lbl.FontSize = 13.5;
            lbl.FontWeight = FontWeights.SemiBold;
            lbl.Foreground = Palette.Ink;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(lbl);

            wrap.Child = dp;
            return wrap;
        }

        private Border BuildHibernationSection()
        {
            Border card = new Border();
            card.Background = Palette.Muted;
            card.BorderBrush = Palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 6, 0, 10);

            StackPanel sp = new StackPanel();
            sp.Children.Add(BuildSwitchRow(
                L.T("settings.hibernate_enable"),
                L.T("settings.hibernate_desc"),
                _manager.Config.EnableAppHibernation,
                delegate(bool val)
                {
                    _manager.Config.EnableAppHibernation = val;
                    _manager.SaveConfigChanges();
                    if (!val && _manager.Hibernation != null) _manager.Hibernation.WakeAll();
                }));

            DockPanel timeoutRow = new DockPanel();
            TextBlock tVal = new TextBlock();
            tVal.Text = _manager.Config.HibernationTimeoutMinutes + " min";
            tVal.FontSize = 12;
            tVal.Foreground = Palette.Minor;
            DockPanel.SetDock(tVal, Dock.Right);
            timeoutRow.Children.Add(tVal);
            TextBlock tLbl = new TextBlock();
            tLbl.Text = L.T("settings.hibernate_timeout");
            tLbl.FontSize = 12;
            tLbl.Foreground = Palette.Minor;
            timeoutRow.Children.Add(tLbl);
            sp.Children.Add(timeoutRow);

            Slider sl = new Slider();
            sl.Minimum = 5;
            sl.Maximum = 120;
            sl.TickFrequency = 5;
            sl.IsSnapToTickEnabled = true;
            sl.Value = _manager.Config.HibernationTimeoutMinutes;
            sl.Margin = new Thickness(0, 4, 0, 0);
            sl.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                int m = (int)Math.Round(e.NewValue);
                if (m != _manager.Config.HibernationTimeoutMinutes)
                {
                    _manager.Config.HibernationTimeoutMinutes = m;
                    tVal.Text = m + " min";
                    _manager.SaveConfigChanges();
                }
            };
            sp.Children.Add(sl);
            card.Child = sp;
            return card;
        }

        private Border BuildUpdateSection()
        {
            Border card = new Border();
            card.Background = Palette.Muted;
            card.BorderBrush = Palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 0, 0, 10);

            StackPanel sp = new StackPanel();
            TextBlock hdr = new TextBlock();
            hdr.Text = L.T("settings.sec_update") + "  ·  v" + ConfigStore.AppVersion;
            hdr.FontSize = 13.5;
            hdr.FontWeight = FontWeights.SemiBold;
            hdr.Foreground = Palette.Accent;
            hdr.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(hdr);

            sp.Children.Add(BuildSwitchRow(
                L.T("settings.auto_check_update"),
                "",
                _manager.Config.AutoCheckUpdates,
                delegate(bool val)
                {
                    _manager.Config.AutoCheckUpdates = val;
                    _manager.SaveConfigChanges();
                }));

            sp.Children.Add(BuildSwitchRow(
                L.T("settings.auto_download_update"),
                "",
                _manager.Config.AutoDownloadUpdates,
                delegate(bool val)
                {
                    _manager.Config.AutoDownloadUpdates = val;
                    _manager.SaveConfigChanges();
                }));

            TextBlock repoLbl = new TextBlock();
            repoLbl.Text = L.T("settings.update_repo");
            repoLbl.FontSize = 11.5;
            repoLbl.Foreground = Palette.Minor;
            repoLbl.Margin = new Thickness(0, 2, 0, 4);
            sp.Children.Add(repoLbl);

            DockPanel repoRow = new DockPanel();
            Button chkBtn = UiFactory.PillButton(L.T("settings.check_update_now"), Palette, true, false);
            chkBtn.Height = 30;
            chkBtn.Margin = new Thickness(8, 0, 0, 0);
            chkBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onOpenUpdates != null) _onOpenUpdates();
            };
            DockPanel.SetDock(chkBtn, Dock.Right);
            repoRow.Children.Add(chkBtn);

            TextBox repoBox = new TextBox();
            repoBox.Text = _manager.Config.UpdateRepo ?? ConfigStore.DefaultUpdateRepo;
            repoBox.Height = 30;
            repoBox.VerticalContentAlignment = VerticalAlignment.Center;
            repoBox.Padding = new Thickness(8, 0, 8, 0);
            repoBox.TextChanged += delegate(object s, TextChangedEventArgs e)
            {
                _manager.Config.UpdateRepo = (repoBox.Text ?? string.Empty).Trim();
                _manager.SaveConfigChanges();
            };
            repoRow.Children.Add(repoBox);
            sp.Children.Add(repoRow);

            card.Child = sp;
            return card;
        }

        private Border BuildGeminiWidescreenSection()
        {
            // v1.1.0: Gemini widescreen patch disabled & hidden
            return new Border();
        }

        private Border BuildThemeCard(string mode, string label, bool active)
        {
            Border card = new Border();
            card.Height = 66;
            card.CornerRadius = new CornerRadius(14);
            card.Cursor = Cursors.Hand;
            card.Background = active ? (Brush)Palette.ThemeCardActiveBg : Palette.ThemeCardIdleBg;
            card.BorderBrush = active ? Palette.ThemeCardActiveBorder : Palette.ThemeCardIdleBorder;
            card.BorderThickness = new Thickness(active ? 1.5 : 1);
            if (active && Palette.EnableGlow)
            {
                card.Effect = Palette.CreateBlueGlow(Palette.IsDark ? 0.35 : 0.22, 12);
            }

            StackPanel sp = new StackPanel();
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            Brush fg = active ? Palette.ThemeCardActiveFg : Palette.Ink;
            UIElement icon;
            if (mode == ThemeHelper.ModeSystem) icon = VectorIcons.ThemeSystemIcon(fg);
            else if (mode == ThemeHelper.ModeLight) icon = VectorIcons.ThemeLightIcon(fg);
            else icon = VectorIcons.ThemeDarkIcon(fg);

            ContentControl cc = new ContentControl();
            cc.Content = icon;
            cc.HorizontalAlignment = HorizontalAlignment.Center;
            cc.Margin = new Thickness(0, 0, 0, 4);
            sp.Children.Add(cc);

            TextBlock tb = new TextBlock();
            tb.Text = label;
            tb.FontSize = 12.5;
            tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            tb.Foreground = fg;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(tb);

            card.Child = sp;
            card.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (!active)
                {
                    card.Background = Palette.Hover;
                    card.BorderBrush = Palette.InputHoverBorder;
                }
            };
            card.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (!active)
                {
                    card.Background = Palette.ThemeCardIdleBg;
                    card.BorderBrush = Palette.ThemeCardIdleBorder;
                }
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                _manager.SetThemeMode(mode);
                RefreshShellPalette(_manager.IsDarkTheme, !_manager.IsLowOverheadMode);
                BuildContent();
            };
            return card;
        }

        private StackPanel BuildSwitchRow(string title, string desc, bool initial, Action<bool> onToggle)
        {
            StackPanel wrap = new StackPanel();

            Border row = new Border();
            row.CornerRadius = new CornerRadius(12);
            row.Padding = new Thickness(6, 10, 6, 10);
            row.Margin = new Thickness(-6, 1, -6, 1);
            row.Background = Brushes.Transparent;
            row.Cursor = Cursors.Hand;

            DockPanel dp = new DockPanel();
            ChatSwitch sw = new ChatSwitch(initial, Palette);
            sw.VerticalAlignment = VerticalAlignment.Center;
            sw.Toggled += onToggle;
            DockPanel.SetDock(sw, Dock.Right);
            dp.Children.Add(sw);

            StackPanel textSp = new StackPanel();
            textSp.Margin = new Thickness(0, 0, 12, 0);
            TextBlock t = new TextBlock();
            t.Text = title;
            t.FontSize = 13.5;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Palette.Ink;
            textSp.Children.Add(t);

            TextBlock d = new TextBlock();
            d.Text = desc;
            d.FontSize = 12;
            d.Foreground = Palette.Minor;
            d.Margin = new Thickness(0, 3, 0, 0);
            textSp.Children.Add(d);

            dp.Children.Add(textSp);
            row.Child = dp;

            row.MouseEnter += delegate(object s, MouseEventArgs e) { row.Background = Palette.Hover; };
            row.MouseLeave += delegate(object s, MouseEventArgs e) { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                sw.IsOn = !sw.IsOn;
                if (onToggle != null) onToggle(sw.IsOn);
            };

            wrap.Children.Add(row);

            Border div = new Border();
            div.Height = 1;
            div.Background = Palette.Divider;
            wrap.Children.Add(div);
            return wrap;
        }
    }

    public class WindowManageDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly Action _onBackSettings;
        private readonly Action _onOpenAdd;
        private readonly StackPanel _listPanel;
        private readonly TextBlock _statusText;

        public WindowManageDialog(WindowDockManager manager, Action onBackSettings, Action onOpenAdd)
            : base("窗口管理", 500, 470, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _onBackSettings = onBackSettings;
            _onOpenAdd = onOpenAdd;

            Grid body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _statusText = new TextBlock();
            _statusText.FontSize = 12.5;
            _statusText.Foreground = Palette.Minor;
            _statusText.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(_statusText, 0);
            body.Children.Add(_statusText);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _listPanel = new StackPanel();
            sv.Content = _listPanel;
            Grid.SetRow(sv, 1);
            body.Children.Add(sv);

            DockPanel linksRow = new DockPanel();
            linksRow.Margin = new Thickness(-10, 10, -10, 6);
            Button releaseBtn = UiFactory.LinkPillButton("恢复窗口与托盘", Palette);
            releaseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _manager.ReleaseAllWindows();
                _statusText.Text = "已恢复显示全部隐藏窗口与托盘图标。";
                RebuildRows();
            };
            DockPanel.SetDock(releaseBtn, Dock.Left);
            linksRow.Children.Add(releaseBtn);

            Button addBtn = UiFactory.LinkPillButton("添加应用", Palette);
            addBtn.HorizontalAlignment = HorizontalAlignment.Right;
            addBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onOpenAdd != null) _onOpenAdd();
            };
            DockPanel.SetDock(addBtn, Dock.Right);
            linksRow.Children.Add(addBtn);

            Grid.SetRow(linksRow, 2);
            body.Children.Add(linksRow);

            StackPanel footer = new StackPanel();
            footer.Orientation = Orientation.Horizontal;
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Margin = new Thickness(0, 6, 0, 0);

            Button backBtn = UiFactory.PillButton("返回设置", Palette, false, false);
            backBtn.Margin = new Thickness(0, 0, 8, 0);
            backBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
                if (_onBackSettings != null) _onBackSettings();
            };
            footer.Children.Add(backBtn);

            Button doneBtn = UiFactory.PillButton("完成", Palette, true, false);
            doneBtn.Width = 88;
            doneBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            footer.Children.Add(doneBtn);

            Grid.SetRow(footer, 3);
            body.Children.Add(footer);

            BodyPresenter.Content = body;
            RebuildRows();
        }

        private void RebuildRows()
        {
            _listPanel.Children.Clear();
            List<ManagedAppState> apps = _manager.Apps;
            int runningCount = 0;
            for (int i = 0; i < apps.Count; i++)
            {
                if (apps[i].IsRunning) runningCount++;
            }
            _statusText.Text = string.Format("共 {0} 个已配置应用 · {1} 个运行中", apps.Count, runningCount);

            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                int idx = i;

                Grid row = new Grid();
                row.Height = 58;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border iconWrap = new Border();
                iconWrap.Width = 34;
                iconWrap.Height = 34;
                iconWrap.CornerRadius = new CornerRadius(17);
                iconWrap.Background = Palette.Muted;
                iconWrap.Margin = new Thickness(0, 0, 10, 0);
                iconWrap.VerticalAlignment = VerticalAlignment.Center;
                if (st.IconSource != null)
                {
                    Image img = new Image { Source = st.IconSource, Width = 22, Height = 22 };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    iconWrap.Child = img;
                }
                else if (st.Config.IsWebView)
                {
                    iconWrap.Child = st.Config.ShouldApplyGeminiWidescreen()
                        ? VectorIcons.GeminiSparkleIcon(20)
                        : VectorIcons.WebGlobeIcon(Palette.Accent, 19);
                }
                else
                {
                    TextBlock ch = new TextBlock();
                    ch.Text = string.IsNullOrEmpty(st.Config.Name) ? "?" : st.Config.Name.Substring(0, 1);
                    ch.Foreground = Palette.Ink;
                    ch.FontWeight = FontWeights.Bold;
                    ch.HorizontalAlignment = HorizontalAlignment.Center;
                    ch.VerticalAlignment = VerticalAlignment.Center;
                    iconWrap.Child = ch;
                }
                Grid.SetColumn(iconWrap, 0);
                row.Children.Add(iconWrap);

                StackPanel info = new StackPanel();
                info.VerticalAlignment = VerticalAlignment.Center;
                TextBlock name = new TextBlock();
                name.Text = st.Config.Name;
                name.FontSize = 13.5;
                name.FontWeight = FontWeights.SemiBold;
                name.Foreground = Palette.Ink;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                info.Children.Add(name);

                TextBlock sub = new TextBlock();
                string statusStr;
                if (st.Config.IsWebView)
                {
                    statusStr = L.T("status.webview") + " · " + (st.Config.WebUrl ?? string.Empty);
                    sub.Text = statusStr;
                }
                else
                {
                    statusStr = st.IsRunning ? ("已接入 · PID " + st.Pid) : (st.Config.AutoLaunch ? "未启动（自动拉起）" : "未启动");
                    sub.Text = st.Config.ProcessName + " · " + statusStr;
                }
                sub.FontSize = 11.5;
                sub.Foreground = Palette.Minor;
                sub.TextTrimming = TextTrimming.CharacterEllipsis;
                info.Children.Add(sub);
                Grid.SetColumn(info, 1);
                row.Children.Add(info);

                StackPanel ops = new StackPanel();
                ops.Orientation = Orientation.Horizontal;
                ops.VerticalAlignment = VerticalAlignment.Center;

                Button upBtn = new Button();
                upBtn.Width = 26;
                upBtn.Height = 26;
                upBtn.Background = Brushes.Transparent;
                upBtn.BorderThickness = new Thickness(0);
                upBtn.Cursor = Cursors.Hand;
                upBtn.ToolTip = "上移";
                upBtn.IsEnabled = idx > 0;
                upBtn.Content = VectorIcons.ArrowUpIcon(Palette.RailIcon);
                upBtn.Template = UiFactory.PillButtonTemplate(13, Palette.Hover);
                upBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _manager.MoveAppByDelta(st.Config.Id, -1);
                    RebuildRows();
                };
                ops.Children.Add(upBtn);

                Button downBtn = new Button();
                downBtn.Width = 26;
                downBtn.Height = 26;
                downBtn.Margin = new Thickness(0, 0, 4, 0);
                downBtn.Background = Brushes.Transparent;
                downBtn.BorderThickness = new Thickness(0);
                downBtn.Cursor = Cursors.Hand;
                downBtn.ToolTip = "下移";
                downBtn.IsEnabled = idx < apps.Count - 1;
                downBtn.Content = VectorIcons.ArrowDownIcon(Palette.RailIcon);
                downBtn.Template = UiFactory.PillButtonTemplate(13, Palette.Hover);
                downBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _manager.MoveAppByDelta(st.Config.Id, 1);
                    RebuildRows();
                };
                ops.Children.Add(downBtn);

                if (st.IsRunning)
                {
                    Button restartBtn = UiFactory.PillButton("重启", Palette, false, false);
                    restartBtn.Height = 28;
                    restartBtn.FontSize = 11.5;
                    restartBtn.Padding = new Thickness(9, 3, 9, 3);
                    restartBtn.Template = UiFactory.PillButtonTemplate(14, Palette.Hover);
                    restartBtn.Margin = new Thickness(2, 0, 0, 0);
                    restartBtn.IsEnabled = !st.IsRestarting;
                    restartBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        _manager.RestartApp(st.Config.Id);
                        RebuildRows();
                    };
                    ops.Children.Add(restartBtn);
                }

                Button actBtn = UiFactory.PillButton(st.Config.IsWebView ? (st.IsRunning ? "刷新" : "启动") : (st.IsRunning ? "弹出" : "启动"), Palette, false, false);
                actBtn.Height = 28;
                actBtn.FontSize = 11.5;
                actBtn.Padding = new Thickness(9, 3, 9, 3);
                actBtn.Template = UiFactory.PillButtonTemplate(14, Palette.Hover);
                actBtn.Margin = new Thickness(3, 0, 0, 0);
                actBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    if (st.Config.IsWebView)
                    {
                        if (st.IsRunning) _manager.ReloadWebApp(st.Config.Id);
                        else _manager.SwitchToApp(st.Config.Id);
                    }
                    else if (st.IsRunning) _manager.DetachApp(st.Config.Id);
                    else _manager.SwitchToApp(st.Config.Id);
                    RebuildRows();
                };
                ops.Children.Add(actBtn);

                if (st.IsRunning)
                {
                    Button quitBtn = UiFactory.PillButton("退出", Palette, false, true);
                    quitBtn.Height = 28;
                    quitBtn.FontSize = 11.5;
                    quitBtn.Padding = new Thickness(9, 3, 9, 3);
                    quitBtn.Template = UiFactory.PillButtonTemplate(14, Palette.Hover);
                    quitBtn.Margin = new Thickness(2, 0, 0, 0);
                    quitBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        _manager.QuitApp(st.Config.Id);
                        RebuildRows();
                    };
                    ops.Children.Add(quitBtn);
                }

                Button delBtn = UiFactory.PillButton("移除", Palette, false, true);
                delBtn.Height = 28;
                delBtn.FontSize = 11.5;
                delBtn.Padding = new Thickness(9, 3, 9, 3);
                delBtn.Template = UiFactory.PillButtonTemplate(14, Palette.Hover);
                delBtn.Margin = new Thickness(2, 0, 0, 0);
                delBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _manager.RemoveAppConfig(st.Config.Id);
                    RebuildRows();
                };
                ops.Children.Add(delBtn);

                Grid.SetColumn(ops, 2);
                row.Children.Add(ops);

                _listPanel.Children.Add(row);

                Border div = new Border();
                div.Height = 1;
                div.Background = Palette.Divider;
                _listPanel.Children.Add(div);
            }
        }
    }

    public class AddAppDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly Grid _runningPane;
        private readonly StackPanel _localPane;
        private readonly StackPanel _webPane;
        private readonly StackPanel _runningListPanel;
        private readonly Button _tabRunningBtn;
        private readonly Button _tabLocalBtn;
        private readonly Button _tabWebBtn;
        private readonly TextBox _nameBox;
        private readonly TextBox _pathBox;
        private readonly TextBox _argsBox;
        private readonly ChatSwitch _autoLaunchSwitch;
        private readonly TextBox _webNameBox;
        private readonly TextBox _webUrlBox;
        private readonly ChatSwitch _webWidescreenSwitch;

        public AddAppDialog(WindowDockManager manager) : base("添加应用", 460, 440, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;

            Grid body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Segmented pill switcher (3 modes: running native window, local exe, built-in webview)
            Border segWrap = new Border();
            segWrap.Background = Palette.Muted;
            segWrap.CornerRadius = new CornerRadius(14);
            segWrap.Padding = new Thickness(4);
            segWrap.Margin = new Thickness(0, 0, 0, 12);

            Grid segGrid = new Grid();
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _tabRunningBtn = CreateSegBtn("吸附当前窗口", true);
            _tabRunningBtn.Click += delegate(object s, RoutedEventArgs e) { SwitchTab(0); };
            Grid.SetColumn(_tabRunningBtn, 0);
            segGrid.Children.Add(_tabRunningBtn);

            _tabLocalBtn = CreateSegBtn("选择本地程序", false);
            _tabLocalBtn.Click += delegate(object s, RoutedEventArgs e) { SwitchTab(1); };
            Grid.SetColumn(_tabLocalBtn, 1);
            segGrid.Children.Add(_tabLocalBtn);

            _tabWebBtn = CreateSegBtn("添加网页应用", false);
            _tabWebBtn.Click += delegate(object s, RoutedEventArgs e) { SwitchTab(2); };
            Grid.SetColumn(_tabWebBtn, 2);
            segGrid.Children.Add(_tabWebBtn);

            segWrap.Child = segGrid;
            Grid.SetRow(segWrap, 0);
            body.Children.Add(segWrap);

            // Content host
            Grid contentHost = new Grid();

            // Pane 1: Running windows
            _runningPane = new Grid();
            _runningPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _runningPane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel tipRow = new DockPanel();
            tipRow.Margin = new Thickness(0, 0, 0, 8);
            Button refreshBtn = UiFactory.LinkPillButton("刷新列表", Palette);
            refreshBtn.Click += delegate(object s, RoutedEventArgs e) { RefreshRunningWindows(); };
            DockPanel.SetDock(refreshBtn, Dock.Right);
            tipRow.Children.Add(refreshBtn);

            TextBlock tip1 = new TextBlock();
            tip1.Text = "点击窗口右侧「接入」即可添加到悬浮侧栏：";
            tip1.FontSize = 12.5;
            tip1.Foreground = Palette.Minor;
            tip1.VerticalAlignment = VerticalAlignment.Center;
            tipRow.Children.Add(tip1);
            Grid.SetRow(tipRow, 0);
            _runningPane.Children.Add(tipRow);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _runningListPanel = new StackPanel();
            sv.Content = _runningListPanel;
            Grid.SetRow(sv, 1);
            _runningPane.Children.Add(sv);

            // Pane 2: Local executable
            _localPane = new StackPanel();
            _localPane.Visibility = Visibility.Collapsed;

            _localPane.Children.Add(CreateFieldLabel("程序路径（支持 .exe 或桌面 .lnk 快捷方式）"));
            DockPanel pathRow = new DockPanel();
            pathRow.Margin = new Thickness(0, 6, 0, 12);
            Button browseBtn = UiFactory.PillButton("浏览…", Palette, false, false);
            browseBtn.Height = 34;
            browseBtn.Margin = new Thickness(8, 0, 0, 0);
            browseBtn.Click += BrowseLocalProgram;
            DockPanel.SetDock(browseBtn, Dock.Right);
            pathRow.Children.Add(browseBtn);
            _pathBox = CreateInputBox();
            pathRow.Children.Add(_pathBox);
            _localPane.Children.Add(pathRow);

            _localPane.Children.Add(CreateFieldLabel("显示名称"));
            _nameBox = CreateInputBox();
            _nameBox.Margin = new Thickness(0, 6, 0, 12);
            _localPane.Children.Add(_nameBox);

            _localPane.Children.Add(CreateFieldLabel("启动参数（可选）"));
            _argsBox = CreateInputBox();
            _argsBox.Margin = new Thickness(0, 6, 0, 14);
            _localPane.Children.Add(_argsBox);

            DockPanel autoRow = new DockPanel();
            autoRow.Margin = new Thickness(0, 0, 0, 18);
            _autoLaunchSwitch = new ChatSwitch(true, Palette);
            DockPanel.SetDock(_autoLaunchSwitch, Dock.Right);
            autoRow.Children.Add(_autoLaunchSwitch);
            TextBlock autoLbl = new TextBlock();
            autoLbl.Text = "打开引力核时自动启动此软件";
            autoLbl.FontSize = 13;
            autoLbl.Foreground = Palette.Ink;
            autoLbl.VerticalAlignment = VerticalAlignment.Center;
            autoRow.Children.Add(autoLbl);
            _localPane.Children.Add(autoRow);

            Button addLocalBtn = UiFactory.PillButton("添加到侧栏", Palette, true, false);
            addLocalBtn.HorizontalAlignment = HorizontalAlignment.Right;
            addLocalBtn.Click += AddLocalProgram;
            _localPane.Children.Add(addLocalBtn);

            // Pane 3: Built-in WebView2 app (v1.1.0: AI quick templates, widescreen patch removed)
            _webPane = new StackPanel();
            _webPane.Visibility = Visibility.Collapsed;

            TextBlock tplLbl = CreateFieldLabel(L.T("add.templates"));
            _webPane.Children.Add(tplLbl);
            WrapPanel tplPanel = new WrapPanel();
            tplPanel.Margin = new Thickness(0, 6, 0, 12);
            string[] tNames = new string[] { "Gemini", "ChatGPT", "Claude", "DeepSeek", "Kimi" };
            string[] tUrls = new string[] { "https://gemini.google.com", "https://chatgpt.com", "https://claude.ai", "https://chat.deepseek.com", "https://kimi.moonshot.cn" };
            for (int ti = 0; ti < tNames.Length; ti++)
            {
                Button tb = UiFactory.PillButton(tNames[ti], Palette, false, false);
                tb.Height = 26;
                tb.FontSize = 11.5;
                tb.Padding = new Thickness(10, 0, 10, 0);
                tb.Margin = new Thickness(0, 0, 6, 6);
                string capN = tNames[ti];
                string capU = tUrls[ti];
                tb.Click += delegate(object s, RoutedEventArgs e)
                {
                    _webNameBox.Text = capN;
                    _webUrlBox.Text = capU;
                };
                tplPanel.Children.Add(tb);
            }
            _webPane.Children.Add(tplPanel);

            _webPane.Children.Add(CreateFieldLabel(L.T("add.name")));
            _webNameBox = CreateInputBox();
            _webNameBox.Margin = new Thickness(0, 6, 0, 12);
            _webPane.Children.Add(_webNameBox);

            _webPane.Children.Add(CreateFieldLabel(L.T("add.url")));
            _webUrlBox = CreateInputBox();
            _webUrlBox.Text = "https://";
            _webUrlBox.Margin = new Thickness(0, 6, 0, 14);
            _webPane.Children.Add(_webUrlBox);

            _webWidescreenSwitch = new ChatSwitch(false, Palette);
            _webWidescreenSwitch.Visibility = Visibility.Collapsed;

            TextBlock webTip = new TextBlock();
            webTip.Text = L.T("status.webview");
            webTip.FontSize = 11.5;
            webTip.Foreground = Palette.Minor;
            webTip.TextWrapping = TextWrapping.Wrap;
            webTip.Margin = new Thickness(0, 0, 0, 16);
            _webPane.Children.Add(webTip);

            Button addWebBtn = UiFactory.PillButton(L.T("common.add"), Palette, true, false);
            addWebBtn.HorizontalAlignment = HorizontalAlignment.Right;
            addWebBtn.Click += AddWebApp;
            _webPane.Children.Add(addWebBtn);

            contentHost.Children.Add(_runningPane);
            contentHost.Children.Add(_localPane);
            contentHost.Children.Add(_webPane);
            Grid.SetRow(contentHost, 1);
            body.Children.Add(contentHost);

            BodyPresenter.Content = body;
            RefreshRunningWindows();
        }

        private Button CreateSegBtn(string text, bool active)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Height = 32;
            btn.FontSize = 12.5;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Cursor = Cursors.Hand;
            btn.BorderThickness = new Thickness(0);
            btn.Background = active ? Palette.Paper : Brushes.Transparent;
            btn.Foreground = active ? Palette.Ink : Palette.Minor;
            btn.Template = UiFactory.PillButtonTemplate(10, active ? Palette.Paper : Palette.Hover);
            return btn;
        }

        private void SwitchTab(int tabIndex)
        {
            _runningPane.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            _localPane.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            _webPane.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

            _tabRunningBtn.Background = tabIndex == 0 ? Palette.Paper : Brushes.Transparent;
            _tabRunningBtn.Foreground = tabIndex == 0 ? Palette.Ink : Palette.Minor;
            _tabLocalBtn.Background = tabIndex == 1 ? Palette.Paper : Brushes.Transparent;
            _tabLocalBtn.Foreground = tabIndex == 1 ? Palette.Ink : Palette.Minor;
            _tabWebBtn.Background = tabIndex == 2 ? Palette.Paper : Brushes.Transparent;
            _tabWebBtn.Foreground = tabIndex == 2 ? Palette.Ink : Palette.Minor;
        }

        private TextBlock CreateFieldLabel(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 12;
            tb.Foreground = Palette.Minor;
            return tb;
        }

        private TextBox CreateInputBox()
        {
            TextBox tb = new TextBox();
            tb.Padding = new Thickness(10, 6, 10, 6);
            tb.Height = 34;
            tb.FontSize = 13;
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            return tb;
        }

        private void RefreshRunningWindows()
        {
            _runningListPanel.Children.Clear();
            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            List<WindowInfo> wins = NativeMethods.EnumerateCandidateWindows(true, selfPid);

            HashSet<string> existingProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _manager.Config.Apps.Count; i++)
            {
                string pn = _manager.Config.Apps[i].ProcessName;
                if (!string.IsNullOrEmpty(pn)) existingProcs.Add(pn);
            }
            HashSet<IntPtr> embeddedHwnds = new HashSet<IntPtr>();
            for (int i = 0; i < _manager.Apps.Count; i++)
            {
                ManagedAppState ast = _manager.Apps[i];
                if (ast != null && ast.Pane != null && ast.Pane.IsValid)
                    embeddedHwnds.Add(ast.Pane.ChildHwnd);
            }

            int shown = 0;
            for (int i = 0; i < wins.Count; i++)
            {
                WindowInfo w = wins[i];
                if (string.IsNullOrEmpty(w.ProcessName)) continue;
                bool alreadyAdded = embeddedHwnds.Contains(w.Hwnd);
                bool sameProcExists = existingProcs.Contains(w.ProcessName);
                shown++;

                Border card = new Border();
                card.Background = Palette.Muted;
                card.CornerRadius = new CornerRadius(12);
                card.Padding = new Thickness(10, 8, 10, 8);
                card.Margin = new Thickness(0, 0, 0, 6);

                DockPanel row = new DockPanel();
                WindowInfo captured = w;
                bool capSameProc = sameProcExists;
                Button addBtn = UiFactory.PillButton(alreadyAdded ? "已添加" : "接入", Palette, !alreadyAdded, false);
                addBtn.Height = 30;
                addBtn.FontSize = 12;
                addBtn.Padding = new Thickness(12, 4, 12, 4);
                addBtn.Template = UiFactory.PillButtonTemplate(15, !alreadyAdded ? Palette.Indicator : Palette.Muted);
                addBtn.IsEnabled = !alreadyAdded;
                addBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    AppItemConfig item = new AppItemConfig();
                    item.Id = Guid.NewGuid().ToString("N");
                    bool hasSiblingMain = false;
                    for (int wi = 0; wi < wins.Count; wi++)
                    {
                        WindowInfo sib = wins[wi];
                        if (sib.Hwnd == captured.Hwnd) continue;
                        if (string.Equals(sib.ProcessName, captured.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                            WindowRoleClassifier.IsMainWindow(sib.ProcessName, sib.Title, sib.ClassName))
                        {
                            hasSiblingMain = true;
                            break;
                        }
                    }
                    WindowRole detectedRole = WindowRoleClassifier.ClassifyWindow(
                        captured.ProcessName, captured.Title, captured.ClassName, false, hasSiblingMain);

                    string winName = captured.ProcessName;
                    if ((capSameProc || detectedRole == WindowRole.Chat) && !string.IsNullOrEmpty(captured.Title))
                    {
                        winName = captured.Title.Trim();
                        if (winName.Length > 28) winName = winName.Substring(0, 28) + "…";
                    }
                    item.Name = winName;
                    item.ProcessName = captured.ProcessName;
                    item.LaunchPath = captured.ExecutablePath ?? string.Empty;
                    item.AutoLaunch = false;
                    item.Enabled = true;
                    item.AccentHex = "#AABFFF";
                    item.WindowRole = detectedRole == WindowRole.Chat ? "Chat" : "Auto";
                    item.BoundTitle = captured.Title ?? string.Empty;
                    item.BoundClassName = captured.ClassName ?? string.Empty;
                    item.IsManualWindowBind = capSameProc || detectedRole == WindowRole.Chat;
                    _manager.AddAppConfig(item, captured.Hwnd);
                    Close();
                };
                DockPanel.SetDock(addBtn, Dock.Right);
                row.Children.Add(addBtn);

                Image img = new Image();
                img.Width = 24;
                img.Height = 24;
                img.Margin = new Thickness(0, 0, 10, 0);
                img.Source = NativeMethods.ExtractAppIconSource(w.ExecutablePath);
                DockPanel.SetDock(img, Dock.Left);
                row.Children.Add(img);

                StackPanel textSp = new StackPanel();
                textSp.VerticalAlignment = VerticalAlignment.Center;
                TextBlock title = new TextBlock();
                title.Text = w.Title;
                title.Foreground = Palette.Ink;
                title.FontSize = 12.5;
                title.FontWeight = FontWeights.SemiBold;
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                textSp.Children.Add(title);

                TextBlock sub = new TextBlock();
                sub.Text = w.ProcessName;
                sub.Foreground = Palette.Minor;
                sub.FontSize = 11;
                textSp.Children.Add(sub);

                row.Children.Add(textSp);
                card.Child = row;
                _runningListPanel.Children.Add(card);
            }

            if (shown == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = "未检测到其他打开的桌面窗口";
                empty.Foreground = Palette.Minor;
                empty.Margin = new Thickness(8, 28, 8, 8);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                _runningListPanel.Children.Add(empty);
            }
        }

        private void BrowseLocalProgram(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Filter = "程序与快捷方式 (*.exe;*.lnk)|*.exe;*.lnk|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog() == true)
            {
                string args;
                string target = NativeMethods.ResolveShortcutTarget(dlg.FileName, out args);
                _pathBox.Text = target;
                _argsBox.Text = args;
                if (string.IsNullOrEmpty(_nameBox.Text))
                {
                    _nameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
                }
            }
        }

        private void AddLocalProgram(object sender, RoutedEventArgs e)
        {
            string path = (_pathBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                MessageBox.Show("请选择有效的 .exe 或 .lnk 文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string name = (_nameBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(path);

            AppItemConfig item = new AppItemConfig();
            item.Id = Guid.NewGuid().ToString("N");
            item.Name = name;
            item.ProcessName = Path.GetFileNameWithoutExtension(path);
            item.LaunchPath = path;
            item.LaunchArgs = (_argsBox.Text ?? string.Empty).Trim();
            item.Kind = "native";
            item.AutoLaunch = _autoLaunchSwitch.IsOn;
            item.Enabled = true;
            item.AccentHex = "#AABFFF";
            _manager.AddAppConfig(item, IntPtr.Zero);
            Close();
        }

        private void AddWebApp(object sender, RoutedEventArgs e)
        {
            string url = WebViewPane.NormalizeUrl(_webUrlBox.Text);
            if (string.IsNullOrEmpty(url) || url == "https://")
            {
                MessageBox.Show("请输入有效的网页地址。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string name = (_webNameBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                Uri parsed;
                if (Uri.TryCreate(url, UriKind.Absolute, out parsed) && !string.IsNullOrEmpty(parsed.Host))
                    name = parsed.Host;
                else
                    name = "网页应用";
            }

            AppItemConfig item = new AppItemConfig();
            item.Id = Guid.NewGuid().ToString("N");
            item.Name = name;
            item.Kind = "webview";
            item.WebUrl = url;
            item.EnableWidescreenPatch = false;
            item.StatusRuleId = "auto";
            item.AutoLaunch = true;
            item.Enabled = true;
            item.AccentHex = "#8E75FF";
            _manager.AddAppConfig(item, IntPtr.Zero);
            Close();
        }
    }
}
