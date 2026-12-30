// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WindowDockHub
{
    public class SplitPickerDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly bool _assignLeft;
        private readonly StackPanel _presetsPanel;
        private readonly StackPanel _appsPanel;

        public SplitPickerDialog(WindowDockManager manager, bool assignLeft)
            : base(L.T("split.picker_title"), 510, 540, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _assignLeft = assignLeft;

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

            StackPanel root = new StackPanel();

            // Top: Chrome tab split quick actions (Scheme A + B)
            ManagedAppState primaryChrome = _manager.FindPrimaryChromeApp();
            List<WindowInfo> standaloneChromes = _manager.EnumerateStandaloneChromeWindows();
            if (primaryChrome != null || standaloneChromes.Count > 0)
            {
                TextBlock cLbl = new TextBlock();
                cLbl.Text = L.T("split.chrome_sec_header");
                cLbl.FontSize = 14.5;
                cLbl.FontWeight = FontWeights.Medium;
                cLbl.Foreground = Palette.Minor;
                cLbl.Margin = new Thickness(0, 0, 0, 8);
                root.Children.Add(cLbl);

                StackPanel chromePanel = new StackPanel();
                chromePanel.Margin = new Thickness(0, 0, 0, 14);

                if (primaryChrome != null)
                {
                    Button extractBtn = UiFactory.PillButton(L.T("split.chrome_extract_btn"), Palette, true, false);
                    extractBtn.Height = 34;
                    extractBtn.FontSize = 14;
                    extractBtn.HorizontalAlignment = HorizontalAlignment.Left;
                    extractBtn.Margin = new Thickness(0, 0, 0, standaloneChromes.Count > 0 ? 8 : 0);
                    string cid = primaryChrome.Config.Id;
                    extractBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        _manager.ExtractChromeTabToSplitAsync(cid, _assignLeft);
                        Close();
                    };
                    chromePanel.Children.Add(extractBtn);
                }

                if (standaloneChromes.Count > 0)
                {
                    TextBlock sh = new TextBlock();
                    sh.Text = L.T("split.chrome_standalone_hint");
                    sh.FontSize = 12.6;
                    sh.Foreground = Palette.Minor;
                    sh.Margin = new Thickness(0, 0, 0, 6);
                    chromePanel.Children.Add(sh);

                    for (int i = 0; i < standaloneChromes.Count; i++)
                    {
                        WindowInfo wi = standaloneChromes[i];
                        Border wcard = new Border();
                        wcard.Background = Palette.Muted;
                        wcard.BorderBrush = Palette.Divider;
                        wcard.BorderThickness = new Thickness(1);
                        wcard.CornerRadius = new CornerRadius(10);
                        wcard.Padding = new Thickness(10, 7, 10, 7);
                        wcard.Margin = new Thickness(0, 0, 0, 5);
                        wcard.Cursor = System.Windows.Input.Cursors.Hand;
                        TextBlock wt = new TextBlock();
                        wt.Text = string.IsNullOrEmpty(wi.Title) ? "Chrome 窗口" : wi.Title;
                        wt.FontSize = 14;
                        wt.Foreground = Palette.Ink;
                        wt.TextTrimming = TextTrimming.CharacterEllipsis;
                        wcard.Child = wt;
                        WindowInfo capWi = wi;
                        wcard.MouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                        {
                            _manager.SnapStandaloneChromeWindowToSplit(capWi.Hwnd, capWi.Title, _assignLeft);
                            Close();
                        };
                        chromePanel.Children.Add(wcard);
                    }
                }
                root.Children.Add(chromePanel);
            }

            // Split Presets section (no permanent sidebar button!)
            DockPanel presetHdr = new DockPanel();
            presetHdr.LastChildFill = false;
            presetHdr.Margin = new Thickness(0, 0, 0, 8);

            TextBlock pLbl = new TextBlock();
            pLbl.Text = L.T("split.presets_header");
            pLbl.FontSize = 14.5;
            pLbl.FontWeight = FontWeights.Medium;
            pLbl.Foreground = Palette.Minor;
            pLbl.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(pLbl, Dock.Left);
            presetHdr.Children.Add(pLbl);

            Button savePresetBtn = UiFactory.PillButton(L.T("split.save_preset_btn"), Palette, false, false);
            savePresetBtn.Height = 32;
            savePresetBtn.FontSize = 13.5;
            savePresetBtn.Click += OnSaveCurrentPreset;
            DockPanel.SetDock(savePresetBtn, Dock.Right);
            presetHdr.Children.Add(savePresetBtn);

            root.Children.Add(presetHdr);

            _presetsPanel = new StackPanel();
            _presetsPanel.Margin = new Thickness(0, 0, 0, 14);
            root.Children.Add(_presetsPanel);

            // Bottom: Individual apps list
            TextBlock aLbl = new TextBlock();
            aLbl.Text = L.T("split.single_apps_header");
            aLbl.FontSize = 14.5;
            aLbl.FontWeight = FontWeights.Medium;
            aLbl.Foreground = Palette.Minor;
            aLbl.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(aLbl);

            _appsPanel = new StackPanel();
            root.Children.Add(_appsPanel);

            sv.Content = root;
            BodyPresenter.Content = sv;

            PopulatePresets();
            PopulateApps();
        }

        private void PopulatePresets()
        {
            _presetsPanel.Children.Clear();
            List<SplitPresetConfig> presets = _manager.Config.SplitPresets;
            if (presets == null || presets.Count == 0)
            {
                Border emptyCard = new Border();
                emptyCard.Background = Palette.Muted;
                emptyCard.BorderBrush = Palette.Divider;
                emptyCard.BorderThickness = new Thickness(1);
                emptyCard.CornerRadius = new CornerRadius(10);
                emptyCard.Padding = new Thickness(12, 10, 12, 10);
                TextBlock t = new TextBlock();
                t.Text = L.T("tray.no_presets");
                t.FontSize = 14;
                t.Foreground = Palette.Minor;
                emptyCard.Child = t;
                _presetsPanel.Children.Add(emptyCard);
                return;
            }

            for (int i = 0; i < presets.Count; i++)
            {
                SplitPresetConfig pr = presets[i];
                if (pr == null) continue;

                Border card = new Border();
                card.Background = Palette.Muted;
                card.BorderBrush = Palette.Divider;
                card.BorderThickness = new Thickness(1);
                card.CornerRadius = new CornerRadius(10);
                card.Padding = new Thickness(12, 8, 8, 8);
                card.Margin = new Thickness(0, 0, 0, 6);

                DockPanel row = new DockPanel();
                row.LastChildFill = true;

                Button delBtn = UiFactory.PillButton(L.T("common.delete"), Palette, false, true);
                delBtn.Height = 30;
                delBtn.FontSize = 13;
                string pid = pr.Id;
                delBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _manager.DeleteSplitPreset(pid);
                    PopulatePresets();
                };
                DockPanel.SetDock(delBtn, Dock.Right);
                row.Children.Add(delBtn);

                Button applyBtn = UiFactory.PillButton(L.T("common.ok"), Palette, true, false);
                applyBtn.Height = 30;
                applyBtn.FontSize = 13;
                applyBtn.Margin = new Thickness(0, 0, 6, 0);
                SplitPresetConfig cap = pr;
                applyBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _manager.ApplySplitPreset(cap);
                    Close();
                };
                DockPanel.SetDock(applyBtn, Dock.Right);
                row.Children.Add(applyBtn);

                StackPanel texts = new StackPanel();
                TextBlock nm = new TextBlock();
                nm.Text = pr.Name;
                nm.FontSize = 15;
                nm.FontWeight = FontWeights.Medium;
                nm.Foreground = Palette.Ink;
                texts.Children.Add(nm);

                int leftPct = (int)Math.Round(pr.SplitRatio * 100);
                TextBlock desc = new TextBlock();
                desc.Text = string.Format("{0}% / {1}%", leftPct, 100 - leftPct);
                desc.FontSize = 13;
                desc.Foreground = Palette.Minor;
                texts.Children.Add(desc);
                row.Children.Add(texts);

                card.Child = row;
                _presetsPanel.Children.Add(card);
            }
        }

        private void PopulateApps()
        {
            _appsPanel.Children.Clear();
            List<ManagedAppState> apps = _manager.Apps;
            for (int i = 0; i < apps.Count; i++)
            {
                ManagedAppState st = apps[i];
                if (st == null || st.Config == null || !st.Config.Enabled || st.Config.IsEphemeralSplit) continue;
                if (_manager.IsSplitDisabledForApp(st)) continue;

                Border card = new Border();
                card.Background = Palette.Muted;
                card.BorderBrush = Palette.Divider;
                card.BorderThickness = new Thickness(1);
                card.CornerRadius = new CornerRadius(10);
                card.Padding = new Thickness(10, 7, 10, 7);
                card.Margin = new Thickness(0, 0, 0, 6);
                card.Cursor = System.Windows.Input.Cursors.Hand;

                DockPanel row = new DockPanel();
                row.LastChildFill = true;

                AppAvatarBadge av = new AppAvatarBadge(30, 26, 16, 8, 1.5, Palette.Muted);
                av.SetContent(st.IconSource, st.Config.IsWebView, false, st.Config.Name, Palette);
                av.UpdateState(st.IsRunning, st.WorkStatus, false, Palette, Palette.Muted, false);
                av.Margin = new Thickness(0, 0, 10, 0);
                DockPanel.SetDock(av, Dock.Left);
                row.Children.Add(av);

                TextBlock nm = new TextBlock();
                nm.Text = st.Config.Name;
                nm.FontSize = 15;
                nm.Foreground = Palette.Ink;
                nm.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(nm);

                card.Child = row;
                string appId = st.Config.Id;
                card.MouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                {
                    _manager.AssignToSplitSide(appId, _assignLeft);
                    Close();
                };
                _appsPanel.Children.Add(card);
            }
        }

        private void OnSaveCurrentPreset(object sender, RoutedEventArgs e)
        {
            string leftId = _manager.SplitLeftAppId;
            string rightId = _manager.SplitRightAppId;
            if (!_manager.IsSplitScreen || string.IsNullOrEmpty(leftId) || string.IsNullOrEmpty(rightId))
            {
                MessageBox.Show(L.T("split.preset_need_both"), L.T("common.warning"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ManagedAppState l = _manager.GetAppState(leftId);
            ManagedAppState r = _manager.GetAppState(rightId);
            string defaultName = (l != null ? l.Config.Name : leftId) + " + " + (r != null ? r.Config.Name : rightId);
            _manager.SaveCurrentSplitPreset(defaultName);
            PopulatePresets();
        }
    }
}
