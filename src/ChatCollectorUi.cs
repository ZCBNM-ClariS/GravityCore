// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WindowDockHub
{
    public static class ChatCollectorUi
    {
        internal sealed class WpfWin32Window : System.Windows.Forms.IWin32Window
        {
            private readonly IntPtr _hwnd;
            public WpfWin32Window(Window w)
            {
                _hwnd = (w != null) ? new System.Windows.Interop.WindowInteropHelper(w).Handle : IntPtr.Zero;
            }
            public IntPtr Handle { get { return _hwnd; } }
        }

        public static Border BuildGlobalMailAuthSection(WindowDockManager manager, UiPalette palette, Window owner)
        {
            ChatMailAuthConfig auth = manager.Config.ChatMailAuth;
            if (auth == null)
            {
                auth = new ChatMailAuthConfig();
                manager.Config.ChatMailAuth = auth;
            }
            if (auth.AddressBook == null) auth.AddressBook = new List<string>();

            Border card = new Border();
            card.Background = palette.Muted;
            card.BorderBrush = palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(12, 11, 12, 11);
            card.Margin = new Thickness(0, 6, 0, 8);

            StackPanel sp = new StackPanel();

            TextBlock header = new TextBlock();
            header.Text = L.T("mail.sec_title");
            header.FontSize = 13.5;
            header.FontWeight = FontWeights.SemiBold;
            header.Foreground = palette.Ink;
            sp.Children.Add(header);

            TextBlock note = new TextBlock();
            note.Text = L.T("mail.note_tls");
            note.FontSize = 10.8;
            note.Foreground = palette.Minor;
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 2, 0, 8);
            sp.Children.Add(note);

            TextBox senderTb = CreateInput(auth.SenderEmail ?? string.Empty, palette);
            PasswordBox pwBox = CreatePasswordBox(palette);
            TextBox hostTb = CreateInput(auth.SmtpHost ?? "smtp.gmail.com", palette);
            TextBox portTb = CreateInput((auth.SmtpPort > 0 ? auth.SmtpPort : 587).ToString(), palette);
            CheckBox sslCb = new CheckBox();
            sslCb.Content = L.T("mail.ssl");
            sslCb.IsChecked = auth.EnableSsl;
            sslCb.Foreground = palette.Ink;
            sslCb.FontSize = 11.5;
            sslCb.VerticalAlignment = VerticalAlignment.Center;
            sslCb.Margin = new Thickness(8, 0, 0, 0);

            // Preset provider pills
            TextBlock presetLbl = CreateMiniLabel(L.T("mail.preset"), palette);
            sp.Children.Add(presetLbl);

            WrapPanel presetsPanel = new WrapPanel();
            presetsPanel.Margin = new Thickness(0, 2, 0, 8);
            string selectedPreset = string.IsNullOrEmpty(auth.PresetProvider) ? "gmail" : auth.PresetProvider.ToLowerInvariant();
            string[] pVals = new string[] { "gmail", "qq", "163", "outlook", "custom" };
            string[] pNames = new string[] { "Gmail", "QQ", "163", "Outlook", L.T("mail.preset_custom") };
            List<Button> presetBtns = new List<Button>();

            Action refreshPresetStyles = delegate()
            {
                for (int i = 0; i < presetBtns.Count; i++)
                {
                    bool act = string.Equals((string)presetBtns[i].Tag, selectedPreset, StringComparison.OrdinalIgnoreCase);
                    Button pb = presetBtns[i];
                    if (act)
                    {
                        pb.Background = palette.PrimaryBtnBg;
                        pb.Foreground = palette.PrimaryBtnFg;
                        pb.BorderBrush = palette.PrimaryBtnBorder;
                        pb.Template = UiFactory.PillButtonTemplate(12, palette.PrimaryBtnHoverBg, palette.PrimaryBtnPressedBg, null, true);
                        pb.Effect = palette.EnableGlow ? palette.CreateBlueGlow(palette.IsDark ? 0.32 : 0.22, 8) : null;
                    }
                    else
                    {
                        pb.Background = palette.SecondaryBtnBg;
                        pb.Foreground = palette.Ink;
                        pb.BorderBrush = palette.SecondaryBtnBorder;
                        pb.Template = UiFactory.PillButtonTemplate(12, palette.SecondaryBtnHoverBg, palette.SecondaryBtnPressedBg, palette.InputHoverBorder, true);
                        pb.Effect = null;
                    }
                }
            };

            for (int i = 0; i < pVals.Length; i++)
            {
                string val = pVals[i];
                Button b = new Button();
                b.Content = pNames[i];
                b.Tag = val;
                b.FontSize = 11.2;
                b.FontWeight = FontWeights.SemiBold;
                b.Padding = new Thickness(10, 4, 10, 4);
                b.Margin = new Thickness(0, 0, 6, 5);
                b.BorderThickness = new Thickness(1);
                b.Cursor = Cursors.Hand;
                b.Click += delegate(object s, RoutedEventArgs e)
                {
                    selectedPreset = val;
                    if (val != "custom")
                    {
                        string h;
                        int pt;
                        bool ssl;
                        GroupMailSender.GetPresetSmtp(val, out h, out pt, out ssl);
                        hostTb.Text = h;
                        portTb.Text = pt.ToString();
                        sslCb.IsChecked = ssl;
                    }
                    refreshPresetStyles();
                };
                presetBtns.Add(b);
                presetsPanel.Children.Add(b);
            }
            refreshPresetStyles();
            sp.Children.Add(presetsPanel);

            sp.Children.Add(CreateMiniLabel(L.T("mail.sender"), palette));
            sp.Children.Add(senderTb);

            bool hasSavedPw = !string.IsNullOrEmpty(auth.EncryptedPasswordBase64);
            sp.Children.Add(CreateMiniLabel(L.T("mail.auth_code") + (hasSavedPw ? " (" + L.T("mail.auth_saved_hint") + ")" : string.Empty), palette));
            sp.Children.Add(pwBox);

            Grid smtpRow = new Grid();
            smtpRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            smtpRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            smtpRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            smtpRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel hostSp = new StackPanel();
            hostSp.Children.Add(CreateMiniLabel(L.T("mail.smtp_host"), palette));
            hostSp.Children.Add(hostTb);
            Grid.SetColumn(hostSp, 0);
            smtpRow.Children.Add(hostSp);

            StackPanel portSp = new StackPanel();
            portSp.Children.Add(CreateMiniLabel(L.T("mail.smtp_port"), palette));
            portSp.Children.Add(portTb);
            Grid.SetColumn(portSp, 2);
            smtpRow.Children.Add(portSp);

            sslCb.Margin = new Thickness(8, 16, 0, 0);
            Grid.SetColumn(sslCb, 3);
            smtpRow.Children.Add(sslCb);
            sp.Children.Add(smtpRow);

            TextBlock statusTb = new TextBlock();
            statusTb.FontSize = 11.2;
            statusTb.Foreground = palette.Minor;
            statusTb.TextWrapping = TextWrapping.Wrap;
            statusTb.Margin = new Thickness(0, 6, 0, 4);
            sp.Children.Add(statusTb);

            Action saveFields = delegate()
            {
                auth.PresetProvider = selectedPreset;
                auth.SenderEmail = (senderTb.Text ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(pwBox.Password))
                {
                    auth.EncryptedPasswordBase64 = GroupMailSender.ProtectSecret(pwBox.Password);
                }
                auth.SmtpHost = (hostTb.Text ?? string.Empty).Trim();
                int portVal;
                if (!int.TryParse(portTb.Text, out portVal) || portVal <= 0 || portVal > 65535) portVal = 587;
                auth.SmtpPort = portVal;
                auth.EnableSsl = sslCb.IsChecked == true;
                manager.SaveConfigChanges();
            };

            WrapPanel btnRow = new WrapPanel();
            btnRow.Margin = new Thickness(0, 2, 0, 10);

            Button saveMailBtn = UiFactory.PillButton(L.T("mail.save_btn"), palette, true, false);
            saveMailBtn.Height = 28;
            saveMailBtn.FontSize = 11.5;
            saveMailBtn.Padding = new Thickness(12, 3, 12, 3);
            saveMailBtn.Margin = new Thickness(0, 0, 8, 4);
            saveMailBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveFields();
                statusTb.Foreground = palette.Indicator;
                statusTb.Text = L.T("mail.saved");
            };
            btnRow.Children.Add(saveMailBtn);

            Button testBtn = UiFactory.PillButton(L.T("mail.test_btn"), palette, false, false);
            testBtn.Height = 28;
            testBtn.FontSize = 11.5;
            testBtn.Padding = new Thickness(12, 3, 12, 3);
            testBtn.Margin = new Thickness(0, 0, 0, 4);
            testBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveFields();
                testBtn.IsEnabled = false;
                statusTb.Foreground = palette.Minor;
                statusTb.Text = L.T("mail.testing");
                GroupMailSender.TestAuthAsync(auth).ContinueWith(delegate(Task<MailSendResult> t)
                {
                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        testBtn.IsEnabled = true;
                        MailSendResult res = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                        if (res != null && res.Success)
                        {
                            statusTb.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                            statusTb.Text = L.T("mail.test_ok");
                        }
                        else
                        {
                            string err = res != null ? res.ErrorMessage : (t.Exception != null ? t.Exception.Message : "Unknown error");
                            statusTb.Foreground = palette.Danger;
                            statusTb.Text = L.F("mail.test_fail", err);
                        }
                    }));
                });
            };
            btnRow.Children.Add(testBtn);
            sp.Children.Add(btnRow);

            // Address book
            TextBlock abTitle = CreateMiniLabel(L.T("mail.addr_book"), palette);
            abTitle.FontWeight = FontWeights.SemiBold;
            abTitle.Foreground = palette.Ink;
            sp.Children.Add(abTitle);

            DockPanel abAddRow = new DockPanel();
            abAddRow.Margin = new Thickness(0, 2, 0, 6);
            TextBox addrInput = CreateInput(string.Empty, palette);
            addrInput.ToolTip = L.T("mail.addr_placeholder");
            Button addAddrBtn = UiFactory.PillButton(L.T("mail.add_addr"), palette, false, false);
            addAddrBtn.Height = 28;
            addAddrBtn.FontSize = 11.2;
            addAddrBtn.Padding = new Thickness(10, 2, 10, 2);
            addAddrBtn.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(addAddrBtn, Dock.Right);
            abAddRow.Children.Add(addAddrBtn);
            abAddRow.Children.Add(addrInput);
            sp.Children.Add(abAddRow);

            StackPanel abList = new StackPanel();
            Action rebuildBook = null;
            rebuildBook = delegate()
            {
                abList.Children.Clear();
                for (int i = 0; i < auth.AddressBook.Count; i++)
                {
                    string email = auth.AddressBook[i];
                    Border row = new Border();
                    row.Background = palette.Paper;
                    row.BorderBrush = palette.Divider;
                    row.BorderThickness = new Thickness(1);
                    row.CornerRadius = new CornerRadius(8);
                    row.Padding = new Thickness(8, 4, 6, 4);
                    row.Margin = new Thickness(0, 0, 0, 4);

                    DockPanel dp = new DockPanel();
                    Button delBtn = UiFactory.PillButton(L.T("mail.remove_addr"), palette, false, true);
                    delBtn.Height = 22;
                    delBtn.FontSize = 10.5;
                    delBtn.Padding = new Thickness(8, 1, 8, 1);
                    string cap = email;
                    delBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        auth.AddressBook.Remove(cap);
                        manager.SaveConfigChanges();
                        rebuildBook();
                    };
                    DockPanel.SetDock(delBtn, Dock.Right);
                    dp.Children.Add(delBtn);

                    TextBlock tb = new TextBlock();
                    tb.Text = email;
                    tb.FontSize = 11.5;
                    tb.Foreground = palette.Ink;
                    tb.VerticalAlignment = VerticalAlignment.Center;
                    tb.TextTrimming = TextTrimming.CharacterEllipsis;
                    dp.Children.Add(tb);

                    row.Child = dp;
                    abList.Children.Add(row);
                }
            };
            addAddrBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                string val = (addrInput.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(val) || val.IndexOf('@') < 1) return;
                if (!auth.AddressBook.Contains(val))
                {
                    auth.AddressBook.Add(val);
                    manager.SaveConfigChanges();
                    addrInput.Text = string.Empty;
                    rebuildBook();
                }
            };
            rebuildBook();
            sp.Children.Add(abList);

            // Optional WeChat 4.x V2 AES key (no process injection)
            Border sepLine = new Border();
            sepLine.Height = 1;
            sepLine.Background = palette.Divider;
            sepLine.Margin = new Thickness(0, 10, 0, 8);
            sp.Children.Add(sepLine);

            TextBlock v2Title = new TextBlock();
            v2Title.Text = L.T("collector.v2_key_title");
            v2Title.FontSize = 12.2;
            v2Title.FontWeight = FontWeights.SemiBold;
            v2Title.Foreground = palette.Ink;
            sp.Children.Add(v2Title);

            TextBlock v2Desc = new TextBlock();
            v2Desc.Text = L.T("collector.v2_key_desc");
            v2Desc.FontSize = 10.6;
            v2Desc.Foreground = palette.Minor;
            v2Desc.TextWrapping = TextWrapping.Wrap;
            v2Desc.Margin = new Thickness(0, 2, 0, 6);
            sp.Children.Add(v2Desc);

            DockPanel v2Row = new DockPanel();
            TextBox v2Tb = CreateInput(manager.Config.WeChatV2AesKey ?? string.Empty, palette);
            v2Tb.ToolTip = L.T("collector.v2_key_placeholder");
            Button saveV2Btn = UiFactory.PillButton(L.T("common.save"), palette, false, false);
            saveV2Btn.Height = 28;
            saveV2Btn.FontSize = 11.2;
            saveV2Btn.Padding = new Thickness(12, 2, 12, 2);
            saveV2Btn.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(saveV2Btn, Dock.Right);
            v2Row.Children.Add(saveV2Btn);
            v2Row.Children.Add(v2Tb);
            sp.Children.Add(v2Row);

            TextBlock v2Status = new TextBlock();
            v2Status.FontSize = 10.8;
            v2Status.Foreground = palette.Indicator;
            v2Status.Margin = new Thickness(0, 4, 0, 0);
            v2Status.Visibility = Visibility.Collapsed;
            sp.Children.Add(v2Status);

            saveV2Btn.Click += delegate(object s, RoutedEventArgs e)
            {
                manager.Config.WeChatV2AesKey = (v2Tb.Text ?? string.Empty).Trim();
                manager.SaveConfigChanges();
                v2Status.Text = L.T("collector.v2_key_saved");
                v2Status.Visibility = Visibility.Visible;
            };

            card.Child = sp;
            return card;
        }

        internal static TextBlock CreateMiniLabel(string text, UiPalette p)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 11.2;
            tb.Foreground = p.Minor;
            tb.Margin = new Thickness(0, 4, 0, 2);
            return tb;
        }

        internal static TextBox CreateInput(string text, UiPalette p)
        {
            TextBox tb = new TextBox();
            tb.Text = text ?? string.Empty;
            tb.Height = 28;
            tb.FontSize = 12;
            tb.Padding = new Thickness(7, 3, 7, 3);
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            return tb;
        }

        internal static PasswordBox CreatePasswordBox(UiPalette p)
        {
            PasswordBox pb = new PasswordBox();
            pb.Height = 28;
            pb.FontSize = 12;
            pb.Padding = new Thickness(7, 3, 7, 3);
            pb.VerticalContentAlignment = VerticalAlignment.Center;
            return pb;
        }
    }

    public class ChatCollectorSettingsDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly AppItemConfig _appCfg;
        private readonly List<string> _watchDirs;
        private readonly List<ChatScheduleSlotConfig> _schedules;

        private bool _enabled;
        private bool _toastEnabled;
        private bool _scrollPreload;
        private string _editingSlotId;

        private StackPanel _dirsPanel;
        private Border _autoBindBanner;
        private TextBlock _autoBindText;
        private StackPanel _slotsPanel;
        private TextBox _startTb;
        private TextBox _endTb;
        private CheckBox _silentCb;
        private Button _saveSlotBtn;
        private TextBlock _slotErrTb;
        private ComboBox _recipientCb;
        private TextBox _archiveTb;
        private TextBox _retentionTb;

        public ChatCollectorSettingsDialog(WindowDockManager manager, AppItemConfig appCfg)
            : base(L.F("collector.title", appCfg.Name), 540, 680, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _appCfg = appCfg;
            if (_appCfg.ChatCollector == null) _appCfg.ChatCollector = new ChatCollectorAppConfig();
            ChatCollectorAppConfig src = _appCfg.ChatCollector;

            _enabled = src.Enabled;
            _toastEnabled = src.EnableNewMessageToast;
            _scrollPreload = src.EnableScrollPreload;
            _watchDirs = new List<string>(src.WatchDirectories ?? new List<string>());
            _schedules = new List<ChatScheduleSlotConfig>();
            if (src.Schedules != null)
            {
                for (int i = 0; i < src.Schedules.Count; i++)
                {
                    ChatScheduleSlotConfig s = src.Schedules[i];
                    if (s == null) continue;
                    ChatScheduleSlotConfig copy = new ChatScheduleSlotConfig();
                    copy.Id = string.IsNullOrEmpty(s.Id) ? Guid.NewGuid().ToString("N") : s.Id;
                    copy.StartTime = s.StartTime;
                    copy.EndTime = s.EndTime;
                    copy.SilentMode = s.SilentMode;
                    copy.Enabled = s.Enabled;
                    _schedules.Add(copy);
                }
            }

            BuildBody(src);

            if (_manager.ChatCollector != null)
            {
                _manager.ChatCollector.WeChatAutoBound += OnWeChatAutoBound;
            }
            Closed += delegate(object s, EventArgs e)
            {
                if (_manager.ChatCollector != null)
                {
                    _manager.ChatCollector.WeChatAutoBound -= OnWeChatAutoBound;
                }
            };
        }

        private void BuildBody(ChatCollectorAppConfig src)
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.Padding = new Thickness(0, 0, 4, 0);

            StackPanel stack = new StackPanel();

            // Master switch
            stack.Children.Add(BuildSwitchCard(L.T("collector.enable"), L.T("collector.enable_desc"), _enabled, delegate(bool v)
            {
                _enabled = v;
                UpdateAutoBindBanner();
            }));
            stack.Children.Add(BuildSwitchCard(L.T("collector.toast_enable"), string.Empty, _toastEnabled, delegate(bool v) { _toastEnabled = v; }));
            stack.Children.Add(BuildSwitchCard(L.T("collector.scroll_preload"), string.Empty, _scrollPreload, delegate(bool v) { _scrollPreload = v; }));

            // Watch directories (NO WeChat auto-detect button; auto-binding runs automatically with master switch)
            Border dirCard = CreateCard();
            StackPanel dirSp = new StackPanel();
            DockPanel dirHdr = new DockPanel();
            Button addDirBtn = UiFactory.PillButton(L.T("collector.add_dir"), Palette, false, false);
            addDirBtn.Height = 26;
            addDirBtn.FontSize = 11.2;
            addDirBtn.Padding = new Thickness(10, 2, 10, 2);
            addDirBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog())
                {
                    ChatCollectorUi.WpfWin32Window winOwner = new ChatCollectorUi.WpfWin32Window(this);
                    System.Windows.Forms.DialogResult dr = (winOwner.Handle != IntPtr.Zero) ? fbd.ShowDialog(winOwner) : fbd.ShowDialog();
                    if (dr == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        if (!_watchDirs.Contains(fbd.SelectedPath))
                        {
                            _watchDirs.Add(fbd.SelectedPath);
                            RebuildDirs();
                            UpdateAutoBindBanner();
                        }
                    }
                }
            };
            DockPanel.SetDock(addDirBtn, Dock.Right);
            dirHdr.Children.Add(addDirBtn);
            TextBlock dirTitle = new TextBlock();
            dirTitle.Text = L.T("collector.watch_dirs");
            dirTitle.FontSize = 12.8;
            dirTitle.FontWeight = FontWeights.SemiBold;
            dirTitle.Foreground = Palette.Ink;
            dirTitle.VerticalAlignment = VerticalAlignment.Center;
            dirHdr.Children.Add(dirTitle);
            dirSp.Children.Add(dirHdr);

            _autoBindBanner = new Border();
            _autoBindBanner.CornerRadius = new CornerRadius(8);
            _autoBindBanner.BorderThickness = new Thickness(1);
            _autoBindBanner.Padding = new Thickness(9, 5, 9, 5);
            _autoBindBanner.Margin = new Thickness(0, 7, 0, 2);
            _autoBindBanner.Visibility = Visibility.Collapsed;
            _autoBindText = new TextBlock();
            _autoBindText.FontSize = 11.0;
            _autoBindText.TextWrapping = TextWrapping.Wrap;
            _autoBindBanner.Child = _autoBindText;
            dirSp.Children.Add(_autoBindBanner);

            _dirsPanel = new StackPanel();
            _dirsPanel.Margin = new Thickness(0, 8, 0, 0);
            dirSp.Children.Add(_dirsPanel);
            RebuildDirs();
            UpdateAutoBindBanner();
            dirCard.Child = dirSp;
            stack.Children.Add(dirCard);

            // Schedule slots (empty by default)
            Border schCard = CreateCard();
            StackPanel schSp = new StackPanel();
            TextBlock schTitle = new TextBlock();
            schTitle.Text = L.T("collector.schedules");
            schTitle.FontSize = 12.8;
            schTitle.FontWeight = FontWeights.SemiBold;
            schTitle.Foreground = Palette.Ink;
            schSp.Children.Add(schTitle);

            _slotsPanel = new StackPanel();
            _slotsPanel.Margin = new Thickness(0, 8, 0, 8);
            schSp.Children.Add(_slotsPanel);

            Grid editorGrid = new Grid();
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel stBox = new StackPanel();
            stBox.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.start_time"), Palette));
            _startTb = ChatCollectorUi.CreateInput("09:00", Palette);
            stBox.Children.Add(_startTb);
            Grid.SetColumn(stBox, 0);
            editorGrid.Children.Add(stBox);

            StackPanel edBox = new StackPanel();
            edBox.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.end_time"), Palette));
            _endTb = ChatCollectorUi.CreateInput("12:00", Palette);
            edBox.Children.Add(_endTb);
            Grid.SetColumn(edBox, 2);
            editorGrid.Children.Add(edBox);

            _silentCb = new CheckBox();
            _silentCb.Content = L.T("collector.silent");
            _silentCb.Foreground = Palette.Ink;
            _silentCb.FontSize = 11.5;
            _silentCb.VerticalAlignment = VerticalAlignment.Bottom;
            _silentCb.VerticalContentAlignment = VerticalAlignment.Center;
            _silentCb.Height = 28;
            _silentCb.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(_silentCb, 4);
            editorGrid.Children.Add(_silentCb);

            _saveSlotBtn = UiFactory.PillButton(L.T("collector.add_slot"), Palette, true, false);
            _saveSlotBtn.Height = 28;
            _saveSlotBtn.FontSize = 11.2;
            _saveSlotBtn.Padding = new Thickness(10, 2, 10, 2);
            _saveSlotBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _saveSlotBtn.Click += OnAddOrUpdateSlot;
            Grid.SetColumn(_saveSlotBtn, 5);
            editorGrid.Children.Add(_saveSlotBtn);

            schSp.Children.Add(editorGrid);

            _slotErrTb = new TextBlock();
            _slotErrTb.FontSize = 10.8;
            _slotErrTb.Foreground = Palette.Danger;
            _slotErrTb.Margin = new Thickness(0, 4, 0, 0);
            _slotErrTb.Visibility = Visibility.Collapsed;
            schSp.Children.Add(_slotErrTb);

            RebuildSlots();
            schCard.Child = schSp;
            stack.Children.Add(schCard);

            // Recipient, Archive Dir, Retention
            Border outCard = CreateCard();
            StackPanel outSp = new StackPanel();

            outSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.recipient"), Palette));
            _recipientCb = new ComboBox();
            _recipientCb.IsEditable = true;
            _recipientCb.Height = 30;
            _recipientCb.FontSize = 12;
            if (_manager.Config.ChatMailAuth != null && _manager.Config.ChatMailAuth.AddressBook != null)
            {
                for (int i = 0; i < _manager.Config.ChatMailAuth.AddressBook.Count; i++)
                {
                    _recipientCb.Items.Add(_manager.Config.ChatMailAuth.AddressBook[i]);
                }
            }
            _recipientCb.Text = src.RecipientEmail ?? string.Empty;
            outSp.Children.Add(_recipientCb);

            TextBlock recHint = new TextBlock();
            recHint.Text = L.T("collector.recipient_hint");
            recHint.FontSize = 10.5;
            recHint.Foreground = Palette.Minor;
            recHint.Margin = new Thickness(0, 2, 0, 6);
            outSp.Children.Add(recHint);

            outSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.archive_dir"), Palette));
            DockPanel archRow = new DockPanel();
            Button browseArchBtn = UiFactory.PillButton(L.T("collector.browse"), Palette, false, false);
            browseArchBtn.Height = 28;
            browseArchBtn.FontSize = 11.2;
            browseArchBtn.Padding = new Thickness(10, 2, 10, 2);
            browseArchBtn.Margin = new Thickness(6, 0, 0, 0);
            browseArchBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog())
                {
                    ChatCollectorUi.WpfWin32Window winOwner = new ChatCollectorUi.WpfWin32Window(this);
                    System.Windows.Forms.DialogResult dr = (winOwner.Handle != IntPtr.Zero) ? fbd.ShowDialog(winOwner) : fbd.ShowDialog();
                    if (dr == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        _archiveTb.Text = fbd.SelectedPath;
                    }
                }
            };
            DockPanel.SetDock(browseArchBtn, Dock.Right);
            archRow.Children.Add(browseArchBtn);
            _archiveTb = ChatCollectorUi.CreateInput(
                string.IsNullOrEmpty(src.ArchiveDirectory) ? AppPaths.DefaultChatArchivesDir : src.ArchiveDirectory,
                Palette);
            archRow.Children.Add(_archiveTb);
            outSp.Children.Add(archRow);

            outSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.retention_days"), Palette));
            _retentionTb = ChatCollectorUi.CreateInput((src.RetentionDays > 0 ? src.RetentionDays : 15).ToString(), Palette);
            _retentionTb.Width = 90;
            _retentionTb.HorizontalAlignment = HorizontalAlignment.Left;
            outSp.Children.Add(_retentionTb);

            outCard.Child = outSp;
            stack.Children.Add(outCard);

            sv.Content = stack;
            Grid.SetRow(sv, 0);
            root.Children.Add(sv);

            // Footer
            DockPanel footer = new DockPanel();
            footer.Margin = new Thickness(0, 12, 0, 0);

            Button packBtn = UiFactory.PillButton(L.T("collector.pack_now"), Palette, false, false);
            packBtn.Height = 32;
            packBtn.Padding = new Thickness(12, 4, 12, 4);
            packBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                SaveToConfig();
                if (_manager.ChatCollector != null)
                {
                    Task unused = _manager.ChatCollector.TriggerManualPackAsync(_appCfg.Id);
                }
                Close();
            };
            DockPanel.SetDock(packBtn, Dock.Left);
            footer.Children.Add(packBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button cancelBtn = UiFactory.PillButton(L.T("collector.cancel"), Palette, false, false);
            cancelBtn.Height = 32;
            cancelBtn.Width = 76;
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            rightBtns.Children.Add(cancelBtn);

            Button saveBtn = UiFactory.PillButton(L.T("collector.save"), Palette, true, false);
            saveBtn.Height = 32;
            saveBtn.Width = 88;
            saveBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                SaveToConfig();
                Close();
            };
            rightBtns.Children.Add(saveBtn);
            DockPanel.SetDock(rightBtns, Dock.Right);
            footer.Children.Add(rightBtns);

            Grid.SetRow(footer, 1);
            root.Children.Add(footer);

            BodyPresenter.Content = root;
        }

        private Border CreateCard()
        {
            Border b = new Border();
            b.Background = Palette.Muted;
            b.BorderBrush = Palette.Divider;
            b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(12);
            b.Padding = new Thickness(12, 10, 12, 10);
            b.Margin = new Thickness(0, 0, 0, 8);
            return b;
        }

        private Border BuildSwitchCard(string title, string desc, bool initial, Action<bool> onChanged)
        {
            Border card = CreateCard();
            DockPanel dp = new DockPanel();
            ChatSwitch sw = new ChatSwitch(initial, Palette);
            sw.VerticalAlignment = VerticalAlignment.Center;
            sw.Toggled += delegate(bool v) { if (onChanged != null) onChanged(v); };
            DockPanel.SetDock(sw, Dock.Right);
            dp.Children.Add(sw);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock t = new TextBlock();
            t.Text = title;
            t.FontSize = 12.8;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Palette.Ink;
            texts.Children.Add(t);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = new TextBlock();
                d.Text = desc;
                d.FontSize = 10.8;
                d.Foreground = Palette.Minor;
                d.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(d);
            }
            dp.Children.Add(texts);
            card.Child = dp;
            return card;
        }

        private void RebuildDirs()
        {
            _dirsPanel.Children.Clear();
            if (_watchDirs.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = L.T("collector.no_dirs");
                empty.FontSize = 11;
                empty.Foreground = Palette.Minor;
                _dirsPanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < _watchDirs.Count; i++)
            {
                string dir = _watchDirs[i];
                Border row = new Border();
                row.Background = Palette.Paper;
                row.BorderBrush = Palette.Divider;
                row.BorderThickness = new Thickness(1);
                row.CornerRadius = new CornerRadius(8);
                row.Padding = new Thickness(8, 5, 6, 5);
                row.Margin = new Thickness(0, 0, 0, 4);

                DockPanel dp = new DockPanel();
                Button rm = UiFactory.PillButton(L.T("collector.remove_dir"), Palette, false, true);
                rm.Height = 22;
                rm.FontSize = 10.5;
                rm.Padding = new Thickness(8, 1, 8, 1);
                string cap = dir;
                rm.Click += delegate(object s, RoutedEventArgs e)
                {
                    _watchDirs.Remove(cap);
                    RebuildDirs();
                    UpdateAutoBindBanner();
                };
                DockPanel.SetDock(rm, Dock.Right);
                dp.Children.Add(rm);

                TextBlock tb = new TextBlock();
                tb.Text = dir;
                tb.FontSize = 11.2;
                tb.Foreground = Palette.Ink;
                tb.TextTrimming = TextTrimming.CharacterEllipsis;
                tb.VerticalAlignment = VerticalAlignment.Center;
                tb.ToolTip = dir;
                dp.Children.Add(tb);

                row.Child = dp;
                _dirsPanel.Children.Add(row);
            }
        }

        private void OnWeChatAutoBound(WeChatAutoBindCompletedEventArgs args)
        {
            if (args == null || !string.Equals(args.AppId, _appCfg.Id, StringComparison.OrdinalIgnoreCase))
                return;

            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (!string.IsNullOrEmpty(args.BoundImageDir) && !ContainsDirIgnoreCase(_watchDirs, args.BoundImageDir))
                {
                    _watchDirs.Add(args.BoundImageDir);
                }
                if (!string.IsNullOrEmpty(args.BoundFileDir) && !ContainsDirIgnoreCase(_watchDirs, args.BoundFileDir))
                {
                    _watchDirs.Add(args.BoundFileDir);
                }
                RebuildDirs();
                UpdateAutoBindBanner();
            }));
        }

        private static bool ContainsDirIgnoreCase(List<string> dirs, string target)
        {
            if (dirs == null || string.IsNullOrEmpty(target)) return false;
            for (int i = 0; i < dirs.Count; i++)
            {
                if (string.Equals(dirs[i], target, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string FormatCompactPath(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return string.Empty;
            string norm = fullPath.Replace('/', '\\').TrimEnd('\\');
            string[] segs = norm.Split('\\');
            if (segs.Length >= 3)
            {
                return "...\\" + segs[segs.Length - 2] + "\\" + segs[segs.Length - 1] + "\\";
            }
            return norm + "\\";
        }

        private void UpdateAutoBindBanner()
        {
            if (_autoBindBanner == null || _autoBindText == null || _manager.ChatCollector == null) return;
            WeChatAutoBindStatus st = _manager.ChatCollector.GetWeChatAutoBindStatus(_appCfg, _enabled, _watchDirs);
            if (st == null || st.State == WeChatAutoBindState.NotApplicable)
            {
                _autoBindBanner.Visibility = Visibility.Collapsed;
                return;
            }

            _autoBindBanner.Visibility = Visibility.Visible;
            if (st.State == WeChatAutoBindState.Bound)
            {
                _autoBindBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(42, 34, 197, 94))
                    : new SolidColorBrush(Color.FromArgb(26, 22, 163, 74));
                _autoBindBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(110, 34, 197, 94))
                    : new SolidColorBrush(Color.FromArgb(90, 22, 163, 74));
                _autoBindText.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC))
                    : new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
                _autoBindText.Text = L.F("collector.autobind_bound", FormatCompactPath(st.BoundImageDir));
                _autoBindBanner.ToolTip = st.BoundImageDir;
            }
            else if (st.State == WeChatAutoBindState.RootNotFound)
            {
                _autoBindBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(36, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(26, 217, 119, 6));
                _autoBindBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(100, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(80, 217, 119, 6));
                _autoBindText.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D))
                    : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
                _autoBindText.Text = L.T("collector.autobind_no_root");
                _autoBindBanner.ToolTip = null;
            }
            else if (!_enabled)
            {
                _autoBindBanner.Background = Palette.Paper;
                _autoBindBanner.BorderBrush = Palette.Divider;
                _autoBindText.Foreground = Palette.Minor;
                _autoBindText.Text = L.T("collector.autobind_pending_enable");
                _autoBindBanner.ToolTip = null;
            }
            else
            {
                _autoBindBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(40, 59, 130, 246))
                    : new SolidColorBrush(Color.FromArgb(24, 37, 99, 235));
                _autoBindBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(110, 96, 165, 250))
                    : new SolidColorBrush(Color.FromArgb(85, 59, 130, 246));
                _autoBindText.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD))
                    : new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8));
                _autoBindText.Text = L.T("collector.autobind_waiting");
                _autoBindBanner.ToolTip = null;
            }
        }

        private void RebuildSlots()
        {
            _slotsPanel.Children.Clear();
            if (_schedules.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = L.T("collector.no_slots");
                empty.FontSize = 11;
                empty.Foreground = Palette.Minor;
                _slotsPanel.Children.Add(empty);
                return;
            }

            for (int i = 0; i < _schedules.Count; i++)
            {
                ChatScheduleSlotConfig slot = _schedules[i];
                Border row = new Border();
                row.Background = Palette.Paper;
                row.BorderBrush = Palette.Divider;
                row.BorderThickness = new Thickness(1);
                row.CornerRadius = new CornerRadius(8);
                row.Padding = new Thickness(8, 5, 6, 5);
                row.Margin = new Thickness(0, 0, 0, 4);

                DockPanel dp = new DockPanel();

                StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                ChatSwitch enSw = new ChatSwitch(slot.Enabled, Palette);
                enSw.Margin = new Thickness(0, 0, 6, 0);
                ChatScheduleSlotConfig capSlot = slot;
                enSw.Toggled += delegate(bool v) { capSlot.Enabled = v; };
                actions.Children.Add(enSw);

                Button editBtn = UiFactory.PillButton("✎", Palette, false, false);
                editBtn.Height = 22;
                editBtn.Width = 26;
                editBtn.FontSize = 10.5;
                editBtn.Padding = new Thickness(0);
                editBtn.Margin = new Thickness(0, 0, 4, 0);
                editBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _editingSlotId = capSlot.Id;
                    _startTb.Text = capSlot.StartTime;
                    _endTb.Text = capSlot.EndTime;
                    _silentCb.IsChecked = capSlot.SilentMode;
                    _saveSlotBtn.Content = L.T("collector.edit_slot");
                };
                actions.Children.Add(editBtn);

                Button delBtn = UiFactory.PillButton(L.T("collector.del_slot"), Palette, false, true);
                delBtn.Height = 22;
                delBtn.FontSize = 10.5;
                delBtn.Padding = new Thickness(7, 1, 7, 1);
                delBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    _schedules.Remove(capSlot);
                    if (_editingSlotId == capSlot.Id)
                    {
                        _editingSlotId = null;
                        _saveSlotBtn.Content = L.T("collector.add_slot");
                    }
                    RebuildSlots();
                };
                actions.Children.Add(delBtn);

                DockPanel.SetDock(actions, Dock.Right);
                dp.Children.Add(actions);

                TextBlock info = new TextBlock();
                info.Text = string.Format(
                    "{0} - {1}  ·  {2}",
                    slot.StartTime,
                    slot.EndTime,
                    slot.SilentMode ? L.T("collector.slot_silent_tag") : L.T("collector.slot_prompt_tag"));
                info.FontSize = 11.8;
                info.Foreground = Palette.Ink;
                info.VerticalAlignment = VerticalAlignment.Center;
                dp.Children.Add(info);

                row.Child = dp;
                _slotsPanel.Children.Add(row);
            }
        }

        private void OnAddOrUpdateSlot(object sender, RoutedEventArgs e)
        {
            TimeSpan st;
            TimeSpan ed;
            if (!SchedulePackager.TryParseTimeOfDay(_startTb.Text, out st) ||
                !SchedulePackager.TryParseTimeOfDay(_endTb.Text, out ed))
            {
                _slotErrTb.Text = L.T("collector.invalid_time");
                _slotErrTb.Visibility = Visibility.Visible;
                return;
            }
            _slotErrTb.Visibility = Visibility.Collapsed;

            string stText = string.Format("{0:00}:{1:00}", st.Hours, st.Minutes);
            string edText = string.Format("{0:00}:{1:00}", ed.Hours, ed.Minutes);

            if (!string.IsNullOrEmpty(_editingSlotId))
            {
                for (int i = 0; i < _schedules.Count; i++)
                {
                    if (_schedules[i].Id == _editingSlotId)
                    {
                        _schedules[i].StartTime = stText;
                        _schedules[i].EndTime = edText;
                        _schedules[i].SilentMode = _silentCb.IsChecked == true;
                        break;
                    }
                }
                _editingSlotId = null;
                _saveSlotBtn.Content = L.T("collector.add_slot");
            }
            else
            {
                ChatScheduleSlotConfig slot = new ChatScheduleSlotConfig();
                slot.StartTime = stText;
                slot.EndTime = edText;
                slot.SilentMode = _silentCb.IsChecked == true;
                slot.Enabled = true;
                _schedules.Add(slot);
            }
            RebuildSlots();
        }

        private void SaveToConfig()
        {
            ChatCollectorAppConfig dst = _appCfg.ChatCollector;
            dst.Enabled = _enabled;
            dst.EnableNewMessageToast = _toastEnabled;
            dst.EnableScrollPreload = _scrollPreload;
            dst.WatchDirectories = new List<string>(_watchDirs);
            dst.Schedules = new List<ChatScheduleSlotConfig>(_schedules);
            dst.RecipientEmail = (_recipientCb.Text ?? string.Empty).Trim();
            dst.ArchiveDirectory = (_archiveTb.Text ?? string.Empty).Trim();
            int days;
            if (!int.TryParse(_retentionTb.Text, out days) || days <= 0) days = 15;
            dst.RetentionDays = days;
            _manager.SaveConfigChanges();
        }
    }

    public class HiddenDrawerPopup : Window
    {
        private readonly UiPalette _palette;
        private readonly Action<string> _onTempView;
        private readonly Action<string> _onRestore;
        private bool _closing;

        public HiddenDrawerPopup(
            List<ManagedAppState> hiddenApps,
            string activeAppId,
            ChatWindowCollector collector,
            UiPalette palette,
            Action<string> onTempView,
            Action<string> onRestore)
        {
            _palette = palette;
            DialogStyles.ApplyTo(this, palette);
            _onTempView = onTempView;
            _onRestore = onRestore;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 286;
            SizeToContent = SizeToContent.Height;

            Border shell = new Border();
            shell.CornerRadius = new CornerRadius(14);
            shell.Background = palette.IsDark
                ? new SolidColorBrush(Color.FromArgb(245, 28, 30, 36))
                : new SolidColorBrush(Color.FromArgb(248, 255, 255, 255));
            shell.BorderBrush = palette.DialogRimBrush;
            shell.BorderThickness = new Thickness(1);
            shell.Padding = new Thickness(12, 10, 12, 10);
            shell.Effect = palette.CreateShadow();

            StackPanel root = new StackPanel();
            TextBlock hdr = new TextBlock();
            hdr.Text = L.F("drawer.title", hiddenApps != null ? hiddenApps.Count : 0);
            hdr.FontSize = 12.8;
            hdr.FontWeight = FontWeights.SemiBold;
            hdr.Foreground = palette.Ink;
            hdr.Margin = new Thickness(2, 0, 2, 8);
            root.Children.Add(hdr);

            if (hiddenApps == null || hiddenApps.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = L.T("drawer.empty");
                empty.FontSize = 11.8;
                empty.Foreground = palette.Minor;
                empty.Margin = new Thickness(2, 8, 2, 10);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                root.Children.Add(empty);
            }
            else
            {
                ScrollViewer sv = new ScrollViewer();
                sv.MaxHeight = 320;
                sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                StackPanel list = new StackPanel();

                for (int i = 0; i < hiddenApps.Count; i++)
                {
                    ManagedAppState st = hiddenApps[i];
                    if (st == null || st.Config == null) continue;
                    string appId = st.Config.Id;
                    int unread = collector != null ? collector.GetUnreadCount(appId) : 0;
                    string summary = collector != null ? collector.GetUnreadSummary(appId) : string.Empty;
                    bool isViewing = string.Equals(activeAppId, appId, StringComparison.OrdinalIgnoreCase);

                    Border row = new Border();
                    row.CornerRadius = new CornerRadius(10);
                    row.Background = isViewing ? palette.RailHover : Brushes.Transparent;
                    row.Padding = new Thickness(8, 7, 6, 7);
                    row.Margin = new Thickness(0, 0, 0, 3);
                    row.Cursor = Cursors.Hand;

                    row.MouseEnter += delegate(object s, MouseEventArgs e) { row.Background = palette.RailHover; };
                    row.MouseLeave += delegate(object s, MouseEventArgs e) { row.Background = isViewing ? palette.RailHover : Brushes.Transparent; };
                    row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                    {
                        if (_onTempView != null) _onTempView(appId);
                        SafeClose();
                    };

                    DockPanel dp = new DockPanel();
                    Button restoreBtn = UiFactory.PillButton(L.T("drawer.restore"), palette, false, false);
                    restoreBtn.Height = 24;
                    restoreBtn.FontSize = 11;
                    restoreBtn.Padding = new Thickness(9, 1, 9, 1);
                    restoreBtn.VerticalAlignment = VerticalAlignment.Center;
                    restoreBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        if (_onRestore != null) _onRestore(appId);
                        SafeClose();
                    };
                    DockPanel.SetDock(restoreBtn, Dock.Right);
                    dp.Children.Add(restoreBtn);

                    Border iconHost = new Border();
                    iconHost.Width = 28;
                    iconHost.Height = 28;
                    iconHost.CornerRadius = new CornerRadius(7);
                    iconHost.Background = palette.Muted;
                    iconHost.Margin = new Thickness(0, 0, 9, 0);
                    iconHost.VerticalAlignment = VerticalAlignment.Center;
                    if (st.IconSource != null)
                    {
                        Image img = new Image { Source = st.IconSource, Width = 20, Height = 20 };
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                        iconHost.Child = img;
                    }
                    else
                    {
                        iconHost.Child = VectorIcons.MenuWindowIcon(palette.RailIcon);
                    }
                    DockPanel.SetDock(iconHost, Dock.Left);
                    dp.Children.Add(iconHost);

                    StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    StackPanel topLine = new StackPanel { Orientation = Orientation.Horizontal };
                    TextBlock nm = new TextBlock();
                    nm.Text = st.Config.Name;
                    nm.FontSize = 12.2;
                    nm.FontWeight = FontWeights.SemiBold;
                    nm.Foreground = palette.Ink;
                    nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    nm.MaxWidth = 118;
                    topLine.Children.Add(nm);

                    if (unread > 0)
                    {
                        Border pill = new Border();
                        pill.CornerRadius = new CornerRadius(7);
                        pill.Background = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                        pill.Padding = new Thickness(5, 0, 5, 0);
                        pill.Margin = new Thickness(6, 0, 0, 0);
                        pill.VerticalAlignment = VerticalAlignment.Center;
                        pill.Child = new TextBlock { Text = unread.ToString(), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
                        topLine.Children.Add(pill);
                    }
                    texts.Children.Add(topLine);

                    string subText;
                    if (isViewing)
                        subText = L.T("drawer.viewing");
                    else if (unread > 0 && !string.IsNullOrEmpty(summary))
                        subText = summary;
                    else if (unread > 0)
                        subText = L.F("drawer.unread_fmt", unread);
                    else if (st.Config.ChatCollector != null && st.Config.ChatCollector.Enabled)
                        subText = L.T("toast.collector_enabled_tag");
                    else
                        subText = L.T("toast.collector_paused_tag");

                    TextBlock sub = new TextBlock();
                    sub.Text = subText;
                    sub.FontSize = 10.6;
                    sub.Foreground = unread > 0 ? palette.Indicator : palette.Minor;
                    sub.TextTrimming = TextTrimming.CharacterEllipsis;
                    texts.Children.Add(sub);

                    dp.Children.Add(texts);
                    row.Child = dp;
                    list.Children.Add(row);
                }

                sv.Content = list;
                root.Children.Add(sv);
            }

            shell.Child = root;
            Content = shell;

            Deactivated += delegate(object s, EventArgs e) { SafeClose(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) SafeClose(); };
        }

        public void PositionNearAnchor(Rect anchorDip, bool sidebarOnRight)
        {
            Measure(new Size(Width, 600));
            double h = DesiredSize.Height;
            Rect wa = SystemParameters.WorkArea;
            double x = sidebarOnRight ? (anchorDip.Left - Width - 10) : (anchorDip.Right + 10);
            double y = anchorDip.Bottom - h;
            if (y < wa.Top + 10) y = wa.Top + 10;
            if (y + h > wa.Bottom - 10) y = wa.Bottom - h - 10;
            if (x < wa.Left + 8) x = wa.Left + 8;
            if (x + Width > wa.Right - 8) x = wa.Right - Width - 8;
            Left = x;
            Top = y;
        }

        public void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
        }
    }

    public class SchedulePromptToastWindow : Window
    {
        private readonly DispatcherTimer _tickTimer;
        private readonly SchedulePromptEventArgs _args;
        private readonly Action<SchedulePromptEventArgs> _onPackNow;
        private readonly Action<SchedulePromptEventArgs> _onSkip;
        private readonly TextBlock _countdownTb;
        private bool _decided;

        public SchedulePromptToastWindow(
            SchedulePromptEventArgs args,
            Action<SchedulePromptEventArgs> onPackNow,
            Action<SchedulePromptEventArgs> onSkip)
        {
            _args = args;
            _onPackNow = onPackNow;
            _onSkip = onSkip;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            Width = 340;
            SizeToContent = SizeToContent.Height;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = new SolidColorBrush(Color.FromArgb(245, 24, 26, 32));
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(100, 96, 165, 250));
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.5 };

            StackPanel sp = new StackPanel();
            DockPanel hdr = new DockPanel();
            _countdownTb = new TextBlock();
            _countdownTb.FontSize = 12;
            _countdownTb.FontWeight = FontWeights.Bold;
            _countdownTb.Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            DockPanel.SetDock(_countdownTb, Dock.Right);
            hdr.Children.Add(_countdownTb);

            TextBlock title = new TextBlock();
            title.Text = L.F("prompt.title", args.WindowName);
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            hdr.Children.Add(title);
            sp.Children.Add(hdr);

            TextBlock body = new TextBlock();
            body.Text = L.F("prompt.body", args.StartText, args.EndText);
            body.FontSize = 11.4;
            body.Foreground = new SolidColorBrush(Color.FromArgb(200, 226, 232, 240));
            body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 6, 0, 10);
            sp.Children.Add(body);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            UiPalette darkPal = UiPalette.ForDark(true);
            Button skipBtn = UiFactory.PillButton(L.T("prompt.skip_btn"), darkPal, false, false);
            skipBtn.Height = 28;
            skipBtn.FontSize = 11.2;
            skipBtn.Padding = new Thickness(10, 2, 10, 2);
            skipBtn.Margin = new Thickness(0, 0, 8, 0);
            skipBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_decided) return;
                _decided = true;
                _tickTimer.Stop();
                if (_onSkip != null) _onSkip(_args);
                Close();
            };
            btns.Children.Add(skipBtn);

            Button packBtn = UiFactory.PillButton(L.T("prompt.pack_btn"), darkPal, true, false);
            packBtn.Height = 28;
            packBtn.FontSize = 11.2;
            packBtn.Padding = new Thickness(12, 2, 12, 2);
            packBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_decided) return;
                _decided = true;
                _tickTimer.Stop();
                if (_onPackNow != null) _onPackNow(_args);
                Close();
            };
            btns.Children.Add(packBtn);
            sp.Children.Add(btns);

            card.Child = sp;
            Content = card;

            _tickTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _tickTimer.Interval = TimeSpan.FromSeconds(1);
            _tickTimer.Tick += delegate(object s, EventArgs e) { UpdateCountdown(); };

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                UpdateCountdown();
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 16;
                Top = wa.Bottom - ActualHeight - 16;
                _tickTimer.Start();
            };
        }

        private void UpdateCountdown()
        {
            TimeSpan rem = _args.WindowEndLocal - DateTime.Now;
            if (rem.TotalSeconds <= 0)
            {
                if (_decided) return;
                _decided = true;
                _tickTimer.Stop();
                if (_onPackNow != null) _onPackNow(_args);
                Close();
                return;
            }
            string txt = string.Format("{0:00}:{1:00}", (int)rem.TotalMinutes, rem.Seconds);
            _countdownTb.Text = L.F("prompt.countdown", txt);
        }
    }

    public class ChatMessageToastWindow : Window
    {
        public ChatMessageToastWindow(ChatMessageToastEventArgs info, Action<string> onClickApp)
        {
            BuildShell(
                info.IconSource,
                L.F("toast.chat_msg_count", info.WindowName, info.Count),
                info.Summary,
                false,
                null,
                null,
                delegate()
                {
                    if (onClickApp != null && !string.IsNullOrEmpty(info.AppId))
                        onClickApp(info.AppId);
                },
                6);
        }

        public ChatMessageToastWindow(MailToastEventArgs info, Action<MailRetryContext> onRetry)
        {
            BuildShell(
                null,
                info.WindowName,
                info.Message,
                info.IsError,
                info.ArchiveDirectory,
                info.RetryContext != null ? (Action)(delegate() { if (onRetry != null) onRetry(info.RetryContext); }) : null,
                null,
                info.IsError ? 12 : 6);
        }

        public ChatMessageToastWindow(WeChatAutoBindCompletedEventArgs info)
        {
            string body = !string.IsNullOrEmpty(info.BoundFileDir)
                ? L.F("toast.wechat_autobind_ok_with_file", info.WindowName)
                : L.F("toast.wechat_autobind_ok", info.WindowName);
            BuildShell(
                null,
                L.T("toast.wechat_autobind_title"),
                body,
                false,
                info.BoundImageDir,
                null,
                null,
                8);
        }

        private ChatMessageToastWindow()
        {
        }

        private void BuildShell(
            ImageSource iconSrc,
            string titleText,
            string bodyText,
            bool isError,
            string archiveDir,
            Action onRetry,
            Action onCardClick,
            int autoCloseSeconds)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            Width = 326;
            SizeToContent = SizeToContent.Height;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = new SolidColorBrush(Color.FromArgb(244, 24, 24, 30));
            card.BorderBrush = isError
                ? new SolidColorBrush(Color.FromArgb(140, 239, 68, 68))
                : new SolidColorBrush(Color.FromArgb(85, 255, 255, 255));
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(13, 11, 12, 11);
            card.Cursor = onCardClick != null ? Cursors.Hand : Cursors.Arrow;
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45 };

            StackPanel outer = new StackPanel();
            DockPanel row = new DockPanel();

            Border iconBox = new Border();
            iconBox.Width = 34;
            iconBox.Height = 34;
            iconBox.CornerRadius = new CornerRadius(8);
            iconBox.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            iconBox.Margin = new Thickness(0, 0, 11, 0);
            iconBox.VerticalAlignment = VerticalAlignment.Center;
            if (iconSrc != null)
            {
                Image img = new Image { Source = iconSrc, Width = 22, Height = 22 };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconBox.Child = img;
            }
            else
            {
                iconBox.Child = VectorIcons.ArchiveIcon(
                    isError ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)) : new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)),
                    18);
            }
            DockPanel.SetDock(iconBox, Dock.Left);
            row.Children.Add(iconBox);

            Button closeBtn = new Button();
            closeBtn.Content = VectorIcons.CloseIcon(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)));
            closeBtn.Width = 22;
            closeBtn.Height = 22;
            closeBtn.Background = Brushes.Transparent;
            closeBtn.BorderThickness = new Thickness(0);
            closeBtn.Cursor = Cursors.Hand;
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            closeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                FadeOutAndClose();
            };
            DockPanel.SetDock(closeBtn, Dock.Right);
            row.Children.Add(closeBtn);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock title = new TextBlock();
            title.Text = titleText ?? string.Empty;
            title.FontSize = 12.8;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);

            if (!string.IsNullOrEmpty(bodyText))
            {
                TextBlock sub = new TextBlock();
                sub.Text = bodyText;
                sub.FontSize = 11.3;
                sub.Foreground = new SolidColorBrush(Color.FromArgb(198, 226, 232, 240));
                sub.TextWrapping = TextWrapping.Wrap;
                sub.MaxHeight = 40;
                sub.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(sub);
            }
            row.Children.Add(texts);
            outer.Children.Add(row);

            if (onRetry != null || !string.IsNullOrEmpty(archiveDir))
            {
                UiPalette darkPal = UiPalette.ForDark(true);
                StackPanel actRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
                if (!string.IsNullOrEmpty(archiveDir))
                {
                    Button openBtn = UiFactory.PillButton(L.T("toast.open_dir"), darkPal, false, false);
                    openBtn.Height = 24;
                    openBtn.FontSize = 10.8;
                    openBtn.Padding = new Thickness(9, 1, 9, 1);
                    openBtn.Margin = new Thickness(0, 0, 6, 0);
                    openBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        try
                        {
                            if (Directory.Exists(archiveDir))
                                Process.Start("explorer.exe", "\"" + archiveDir + "\"");
                        }
                        catch { }
                        FadeOutAndClose();
                    };
                    actRow.Children.Add(openBtn);
                }
                if (onRetry != null)
                {
                    Button retryBtn = UiFactory.PillButton(L.T("toast.retry_send"), darkPal, true, false);
                    retryBtn.Height = 24;
                    retryBtn.FontSize = 10.8;
                    retryBtn.Padding = new Thickness(10, 1, 10, 1);
                    retryBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        onRetry();
                        FadeOutAndClose();
                    };
                    actRow.Children.Add(retryBtn);
                }
                outer.Children.Add(actRow);
            }

            card.Child = outer;
            Content = card;

            if (onCardClick != null)
            {
                MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    onCardClick();
                    FadeOutAndClose();
                };
            }

            DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            timer.Interval = TimeSpan.FromSeconds(autoCloseSeconds);
            timer.Tick += delegate(object s, EventArgs e)
            {
                timer.Stop();
                FadeOutAndClose();
            };
            _closeTimerField = timer;

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                TrayToastManager.RegisterToastWindow(this);
                Opacity = 0.0;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
                timer.Start();
            };
            Closed += delegate(object s, EventArgs e)
            {
                TrayToastManager.UnregisterToastWindow(this);
            };
        }

        private DispatcherTimer _closeTimerField;

        private void FadeOutAndClose()
        {
            if (_closeTimerField != null) _closeTimerField.Stop();
            DoubleAnimation anim = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(160));
            anim.Completed += delegate(object s, EventArgs e)
            {
                try { Close(); } catch { }
            };
            BeginAnimation(OpacityProperty, anim);
        }
    }
}
