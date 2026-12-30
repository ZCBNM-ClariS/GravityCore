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
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 0, 0, 12);

            StackPanel sp = new StackPanel();

            TextBlock header = new TextBlock();
            header.Text = L.T("mail.sec_title");
            header.FontSize = 15.5;
            header.FontWeight = FontWeights.Medium;
            header.Foreground = palette.Ink;
            sp.Children.Add(header);

            TextBlock note = new TextBlock();
            note.Text = L.T("mail.note_tls");
            note.FontSize = 12.8;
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
            sslCb.FontSize = 13.5;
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
                b.FontSize = 13.2;
                b.FontWeight = FontWeights.Medium;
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

                        string imapH;
                        int imapP;
                        GroupMailSender.GetPresetImap(senderTb.Text, val, out imapH, out imapP);
                        if (!string.IsNullOrEmpty(imapH) && IsEmptyOrKnownPresetImap(manager.Config.ImapServer))
                        {
                            manager.Config.ImapServer = imapH;
                            if (manager.Config.ImapPort <= 0 || manager.Config.ImapPort > 65535)
                                manager.Config.ImapPort = imapP;
                        }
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

            sslCb.Margin = new Thickness(10, 0, 0, 6);
            sslCb.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(sslCb, 3);
            smtpRow.Children.Add(sslCb);
            sp.Children.Add(smtpRow);

            TextBlock statusTb = new TextBlock();
            statusTb.FontSize = 13.2;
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
                string autoImapHost;
                int autoImapPort;
                GroupMailSender.GetPresetImap(auth.SenderEmail, auth.PresetProvider, out autoImapHost, out autoImapPort);
                if (!string.IsNullOrEmpty(autoImapHost) && IsEmptyOrKnownPresetImap(manager.Config.ImapServer))
                {
                    manager.Config.ImapServer = autoImapHost;
                    if (manager.Config.ImapPort <= 0 || manager.Config.ImapPort > 65535)
                        manager.Config.ImapPort = autoImapPort;
                }
                manager.SaveConfigChanges();
            };

            WrapPanel btnRow = new WrapPanel();
            btnRow.Margin = new Thickness(0, 2, 0, 10);

            Button saveMailBtn = UiFactory.PillButton(L.T("mail.save_btn"), palette, true, false);
            saveMailBtn.Height = 34;
            saveMailBtn.FontSize = 13.8;
            saveMailBtn.Padding = new Thickness(14, 0, 14, 0);
            saveMailBtn.Margin = new Thickness(0, 0, 8, 4);
            saveMailBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveFields();
                statusTb.Foreground = palette.Indicator;
                statusTb.Text = L.T("mail.saved");
            };
            btnRow.Children.Add(saveMailBtn);

            Button testBtn = UiFactory.PillButton(L.T("mail.test_btn"), palette, false, false);
            testBtn.Height = 34;
            testBtn.FontSize = 13.8;
            testBtn.Padding = new Thickness(14, 0, 14, 0);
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
            abTitle.FontWeight = FontWeights.Medium;
            abTitle.Foreground = palette.Ink;
            sp.Children.Add(abTitle);

            DockPanel abAddRow = new DockPanel();
            abAddRow.Margin = new Thickness(0, 2, 0, 6);
            TextBox addrInput = CreateInput(string.Empty, palette);
            addrInput.ToolTip = L.T("mail.addr_placeholder");
            Button addAddrBtn = UiFactory.PillButton(L.T("mail.add_addr"), palette, false, false);
            addAddrBtn.Height = 34;
            addAddrBtn.FontSize = 13.6;
            addAddrBtn.Padding = new Thickness(12, 0, 12, 0);
            addAddrBtn.Margin = new Thickness(8, 0, 0, 0);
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
                    delBtn.Height = 28;
                    delBtn.FontSize = 13;
                    delBtn.Padding = new Thickness(8, 0, 8, 0);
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
                    tb.FontSize = 13.5;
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

            card.Child = sp;
            return card;
        }

        private static bool IsEmptyOrKnownPresetImap(string host)
        {
            string h = (host ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(h)) return true;
            return h == "imap.gmail.com" || h == "imap.qq.com" || h == "imap.163.com" || h == "outlook.office365.com";
        }

        public static Border BuildChatCollectionControlSection(WindowDockManager manager, UiPalette palette, Window owner)
        {
            DockConfig cfg = manager.Config;

            Border card = new Border();
            card.Background = palette.Muted;
            card.BorderBrush = palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 0, 0, 12);

            StackPanel sp = new StackPanel();

            TextBlock header = new TextBlock();
            header.Text = L.T("cc.sec_title");
            header.FontSize = 15.5;
            header.FontWeight = FontWeights.Medium;
            header.Foreground = palette.Accent;
            header.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(header);

            // Top master switch row
            Border masterRow = new Border();
            masterRow.CornerRadius = new CornerRadius(10);
            masterRow.Background = palette.Paper;
            masterRow.BorderBrush = palette.Divider;
            masterRow.BorderThickness = new Thickness(1);
            masterRow.Padding = new Thickness(10, 9, 10, 9);
            masterRow.Margin = new Thickness(0, 0, 0, 8);

            DockPanel masterDp = new DockPanel();
            ChatSwitch masterSw = new ChatSwitch(cfg.ChatCollectionFeatureEnabled, palette);
            masterSw.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(masterSw, Dock.Right);
            masterDp.Children.Add(masterSw);

            StackPanel masterTextSp = new StackPanel();
            masterTextSp.Margin = new Thickness(0, 0, 10, 0);
            TextBlock masterTitle = new TextBlock();
            masterTitle.Text = L.T("cc.master_enable");
            masterTitle.FontSize = 14.8;
            masterTitle.FontWeight = FontWeights.Medium;
            masterTitle.Foreground = palette.Ink;
            masterTextSp.Children.Add(masterTitle);

            TextBlock masterDesc = new TextBlock();
            masterDesc.Text = L.T("cc.master_desc");
            masterDesc.FontSize = 12.8;
            masterDesc.Foreground = palette.Minor;
            masterDesc.TextWrapping = TextWrapping.Wrap;
            masterDesc.Margin = new Thickness(0, 2, 0, 0);
            masterTextSp.Children.Add(masterDesc);
            masterDp.Children.Add(masterTextSp);
            masterRow.Child = masterDp;
            sp.Children.Add(masterRow);

            // Dependent container for heartbeat & remote IMAP controls
            StackPanel subContainer = new StackPanel();

            // --- Sub-group 0: wechat_decrypt_go Local Decrypt Accounts ---
            Border wdgCard = new Border();
            wdgCard.Background = palette.Paper;
            wdgCard.BorderBrush = palette.Divider;
            wdgCard.BorderThickness = new Thickness(1);
            wdgCard.CornerRadius = new CornerRadius(10);
            wdgCard.Padding = new Thickness(10, 9, 10, 10);
            wdgCard.Margin = new Thickness(0, 0, 0, 8);
            StackPanel wdgSp = new StackPanel();

            DockPanel wdgHdr = new DockPanel();
            Button wdgRefreshBtn = UiFactory.PillButton(L.T("cc.wdg_refresh_accounts"), palette, false, false);
            wdgRefreshBtn.Height = 26;
            wdgRefreshBtn.FontSize = 12.8;
            wdgRefreshBtn.Padding = new Thickness(10, 2, 10, 2);
            DockPanel.SetDock(wdgRefreshBtn, Dock.Right);
            wdgHdr.Children.Add(wdgRefreshBtn);

            TextBlock wdgTitle = new TextBlock();
            wdgTitle.Text = L.T("cc.wdg_card_title");
            wdgTitle.FontSize = 14.2;
            wdgTitle.FontWeight = FontWeights.Medium;
            wdgTitle.Foreground = palette.Ink;
            wdgTitle.VerticalAlignment = VerticalAlignment.Center;
            wdgHdr.Children.Add(wdgTitle);
            wdgSp.Children.Add(wdgHdr);

            TextBlock wdgExeTb = new TextBlock();
            string curExe = WeChatDecryptClient.GetEffectiveExePath(cfg);
            wdgExeTb.Text = "解密内核：" + curExe + (File.Exists(curExe) ? "（已就绪）" : "（未找到）");
            wdgExeTb.FontSize = 12.4;
            wdgExeTb.Foreground = File.Exists(curExe)
                ? (Brush)new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E))
                : palette.Danger;
            wdgExeTb.TextWrapping = TextWrapping.Wrap;
            wdgExeTb.Margin = new Thickness(0, 5, 0, 6);
            wdgSp.Children.Add(wdgExeTb);

            StackPanel wdgAcctsPanel = new StackPanel();
            wdgSp.Children.Add(wdgAcctsPanel);

            int wdgRefreshVersion = 0;
            bool wdgOwnerClosed = false;
            owner.Closed += delegate(object s, EventArgs e) { wdgOwnerClosed = true; };

            Action rebuildWdgAccounts = null;
            rebuildWdgAccounts = delegate()
            {
                wdgRefreshVersion++;
                int myVer = wdgRefreshVersion;
                wdgAcctsPanel.Children.Clear();

                TextBlock loadingTb = new TextBlock();
                loadingTb.Text = "正在识别已嵌入引力核的微信窗口…";
                loadingTb.FontSize = 12.6;
                loadingTb.Foreground = palette.Minor;
                wdgAcctsPanel.Children.Add(loadingTb);

                Task.Run(delegate()
                {
                    bool changed;
                    List<EmbeddedWeChatAccountEntry> found = WeChatDecryptClient.DiscoverEmbeddedWeChatAccounts(manager, cfg, out changed);
                    if (changed)
                    {
                        try { ConfigStore.Save(cfg); } catch { }
                    }
                    return found;
                }).ContinueWith(delegate(Task<List<EmbeddedWeChatAccountEntry>> dt)
                {
                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        if (wdgOwnerClosed || myVer != wdgRefreshVersion) return;
                        wdgAcctsPanel.Children.Clear();
                        List<EmbeddedWeChatAccountEntry> list = (!dt.IsFaulted && dt.Result != null)
                            ? dt.Result
                            : new List<EmbeddedWeChatAccountEntry>();

                        if (list.Count == 0)
                        {
                            TextBlock empty = new TextBlock();
                            empty.Text = "当前未检测到已嵌入引力核的微信窗口（已屏蔽外部未嵌入微信与历史离线账号）。请先将目标微信群聊单独弹出成独立窗口并嵌入引力核，再点击刷新。";
                            empty.FontSize = 12.6;
                            empty.Foreground = palette.Minor;
                            empty.TextWrapping = TextWrapping.Wrap;
                            wdgAcctsPanel.Children.Add(empty);
                            return;
                        }

                        for (int i = 0; i < list.Count; i++)
                        {
                            EmbeddedWeChatAccountEntry entry = list[i];
                            WeChatDecryptAccountConfig acct = entry.Account;
                            WeChatDecryptAccountRuntimeStatus rs = WeChatDecryptClient.GetLocalAccountStatusFast(acct);

                            Border row = new Border();
                            row.Background = palette.Muted;
                            row.BorderBrush = palette.Divider;
                            row.BorderThickness = new Thickness(1);
                            row.CornerRadius = new CornerRadius(8);
                            row.Padding = new Thickness(9, 6, 8, 6);
                            row.Margin = new Thickness(0, 0, 0, 5);

                            DockPanel dp = new DockPanel();
                            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                            WeChatDecryptAccountConfig capAcct = acct;
                            uint capPid = entry.EmbeddedPid;
                            Button extractBtn = UiFactory.PillButton(L.T("collector.wdg_extract_btn"), palette, !rs.HasDbKeys, false);
                            extractBtn.Height = 25;
                            extractBtn.FontSize = 12.4;
                            extractBtn.Padding = new Thickness(9, 0, 9, 0);
                            extractBtn.Margin = new Thickness(0, 0, 5, 0);
                            extractBtn.Click += delegate(object s, RoutedEventArgs e)
                            {
                                extractBtn.IsEnabled = false;
                                WeChatDecryptClient.RunElevatedKeyExtractionAsync(cfg, capAcct, capPid)
                                    .ContinueWith(delegate(Task<WeChatDecryptKeyExtractResult> t)
                                    {
                                        owner.Dispatcher.BeginInvoke(new Action(delegate()
                                        {
                                            if (wdgOwnerClosed) return;
                                            extractBtn.IsEnabled = true;
                                            WeChatDecryptKeyExtractResult er = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                                            string msg = er != null ? er.Message : (t.Exception != null ? t.Exception.Message : "提取异常");
                                            MessageBox.Show(msg, "wechat_decrypt_go 密钥提取", MessageBoxButton.OK,
                                                (er != null && er.Success) ? MessageBoxImage.Information : MessageBoxImage.Warning);
                                            rebuildWdgAccounts();
                                        }));
                                    });
                            };
                            btns.Children.Add(extractBtn);

                            Button startBtn = UiFactory.PillButton(L.T("collector.wdg_start_btn"), palette, false, false);
                            startBtn.Height = 25;
                            startBtn.FontSize = 12.4;
                            startBtn.Padding = new Thickness(9, 0, 9, 0);
                            startBtn.IsEnabled = false;
                            startBtn.Click += delegate(object s, RoutedEventArgs e)
                            {
                                startBtn.IsEnabled = false;
                                Task.Run(delegate()
                                {
                                    string err;
                                    bool ok = WeChatDecryptClient.EnsureAccountDaemonRunning(cfg, capAcct, out err);
                                    return ok ? string.Empty : err;
                                }).ContinueWith(delegate(Task<string> t)
                                {
                                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                                    {
                                        if (wdgOwnerClosed) return;
                                        string err = !t.IsFaulted ? t.Result : (t.Exception != null ? t.Exception.Message : "启动异常");
                                        if (!string.IsNullOrEmpty(err))
                                            MessageBox.Show(err, "wechat_decrypt_go", MessageBoxButton.OK, MessageBoxImage.Warning);
                                        rebuildWdgAccounts();
                                    }));
                                });
                            };
                            btns.Children.Add(startBtn);
                            DockPanel.SetDock(btns, Dock.Right);
                            dp.Children.Add(btns);

                            StackPanel info = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                            string winLabel = (entry.EmbeddedWindowNames != null && entry.EmbeddedWindowNames.Count > 0)
                                ? string.Join("、", entry.EmbeddedWindowNames.ToArray())
                                : "微信窗口";
                            TextBlock nm = new TextBlock();
                            nm.Text = string.Format("嵌入窗口：{0}  ·  PID {1}  ·  端口 {2}", winLabel, entry.EmbeddedPid, acct.Port);
                            nm.FontSize = 13.3;
                            nm.FontWeight = FontWeights.Medium;
                            nm.Foreground = palette.Ink;
                            nm.TextWrapping = TextWrapping.Wrap;
                            info.Children.Add(nm);

                            TextBlock stTb = new TextBlock();
                            stTb.Text = string.Format("{0}  ·  DB密钥:{1} · 图片密钥:{2} · {3}",
                                acct.AccountId,
                                rs.HasDbKeys ? "已提取" : "未提取",
                                rs.HasImageKey ? "已提取" : "未提取",
                                rs.Message);
                            stTb.FontSize = 11.9;
                            stTb.Foreground = palette.Minor;
                            stTb.TextWrapping = TextWrapping.Wrap;
                            info.Children.Add(stTb);

                            dp.Children.Add(info);
                            row.Child = dp;
                            wdgAcctsPanel.Children.Add(row);

                            if (rs.HasDbKeys)
                            {
                                TextBlock capStTb = stTb;
                                Button capStartBtn = startBtn;
                                string capAcctId = acct.AccountId;
                                WeChatDecryptClient.ProbeAccountStatusAsync(capAcct).ContinueWith(delegate(Task<WeChatDecryptAccountRuntimeStatus> pt)
                                {
                                    if (pt.IsFaulted || pt.Result == null) return;
                                    WeChatDecryptAccountRuntimeStatus prs = pt.Result;
                                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                                    {
                                        if (wdgOwnerClosed || myVer != wdgRefreshVersion) return;
                                        capStTb.Text = string.Format("{0}  ·  DB密钥:{1} · 图片密钥:{2} · {3}",
                                            capAcctId,
                                            prs.HasDbKeys ? "已提取" : "未提取",
                                            prs.HasImageKey ? "已提取" : "未提取",
                                            prs.Message);
                                        capStTb.Foreground = prs.ServiceOnline
                                            ? (Brush)new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E))
                                            : palette.Minor;
                                        capStartBtn.Content = prs.ServiceOnline ? "在线" : L.T("collector.wdg_start_btn");
                                        capStartBtn.IsEnabled = !prs.ServiceOnline && prs.HasDbKeys;
                                    }));
                                });
                            }
                        }
                    }));
                });
            };

            wdgRefreshBtn.Click += delegate(object s, RoutedEventArgs e) { rebuildWdgAccounts(); };
            rebuildWdgAccounts();
            wdgCard.Child = wdgSp;
            subContainer.Children.Add(wdgCard);

            // --- Sub-group 1: Scheduled Status Heartbeat ---
            Border hbCard = new Border();
            hbCard.Background = palette.Paper;
            hbCard.BorderBrush = palette.Divider;
            hbCard.BorderThickness = new Thickness(1);
            hbCard.CornerRadius = new CornerRadius(10);
            hbCard.Padding = new Thickness(10, 9, 10, 9);
            hbCard.Margin = new Thickness(0, 0, 0, 8);
            StackPanel hbSp = new StackPanel();

            TextBlock hbHdr = new TextBlock();
            hbHdr.Text = L.T("cc.hb_title");
            hbHdr.FontSize = 14.2;
            hbHdr.FontWeight = FontWeights.Medium;
            hbHdr.Foreground = palette.Ink;
            hbHdr.Margin = new Thickness(0, 0, 0, 6);
            hbSp.Children.Add(hbHdr);

            DockPanel hbSwRow = new DockPanel();
            hbSwRow.Margin = new Thickness(0, 0, 0, 6);
            ChatSwitch hbSw = new ChatSwitch(cfg.HeartbeatEnabled, palette);
            hbSw.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(hbSw, Dock.Right);
            hbSwRow.Children.Add(hbSw);
            TextBlock hbSwLbl = new TextBlock();
            hbSwLbl.Text = L.T("cc.hb_enable");
            hbSwLbl.FontSize = 14;
            hbSwLbl.Foreground = palette.Ink;
            hbSwLbl.VerticalAlignment = VerticalAlignment.Center;
            hbSwRow.Children.Add(hbSwLbl);
            hbSp.Children.Add(hbSwRow);

            // Time range row
            Grid timeGrid = new Grid();
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel startSp = new StackPanel();
            startSp.Children.Add(CreateMiniLabel(L.T("cc.hb_start"), palette));
            TextBox hbStartTb = CreateInput(string.IsNullOrEmpty(cfg.HeartbeatStartTime) ? "22:00" : cfg.HeartbeatStartTime, palette);
            startSp.Children.Add(hbStartTb);
            Grid.SetColumn(startSp, 0);
            timeGrid.Children.Add(startSp);

            TextBlock tilde = new TextBlock();
            tilde.Text = "～";
            tilde.FontSize = 15;
            tilde.Foreground = palette.Minor;
            tilde.VerticalAlignment = VerticalAlignment.Bottom;
            tilde.Margin = new Thickness(8, 0, 8, 5);
            Grid.SetColumn(tilde, 1);
            timeGrid.Children.Add(tilde);

            StackPanel endSp = new StackPanel();
            endSp.Children.Add(CreateMiniLabel(L.T("cc.hb_end"), palette));
            TextBox hbEndTb = CreateInput(string.IsNullOrEmpty(cfg.HeartbeatEndTime) ? "08:00" : cfg.HeartbeatEndTime, palette);
            endSp.Children.Add(hbEndTb);
            Grid.SetColumn(endSp, 2);
            timeGrid.Children.Add(endSp);
            hbSp.Children.Add(timeGrid);

            TextBlock crossHint = new TextBlock();
            crossHint.Text = L.T("cc.hb_cross_hint");
            crossHint.FontSize = 12.4;
            crossHint.Foreground = palette.Minor;
            crossHint.TextWrapping = TextWrapping.Wrap;
            crossHint.Margin = new Thickness(0, 3, 0, 6);
            hbSp.Children.Add(crossHint);

            // Interval quick pills + custom box
            hbSp.Children.Add(CreateMiniLabel(L.T("cc.hb_interval"), palette));
            WrapPanel intervalRow = new WrapPanel();
            intervalRow.Margin = new Thickness(0, 2, 0, 6);
            int curInterval = cfg.HeartbeatIntervalMinutes < 5 ? 60 : cfg.HeartbeatIntervalMinutes;
            TextBox intervalTb = CreateInput(curInterval.ToString(), palette);
            intervalTb.Width = 58;
            intervalTb.Height = 26;
            intervalTb.Margin = new Thickness(2, 0, 0, 4);

            int[] presetMins = new int[] { 15, 30, 60, 120 };
            List<Button> intBtns = new List<Button>();
            Action refreshIntPills = delegate()
            {
                int parsed;
                bool ok = int.TryParse(intervalTb.Text, out parsed);
                for (int i = 0; i < intBtns.Count; i++)
                {
                    int v = (int)intBtns[i].Tag;
                    bool act = ok && parsed == v;
                    Button pb = intBtns[i];
                    if (act)
                    {
                        pb.Background = palette.PrimaryBtnBg;
                        pb.Foreground = palette.PrimaryBtnFg;
                        pb.BorderBrush = palette.PrimaryBtnBorder;
                        pb.Template = UiFactory.PillButtonTemplate(12, palette.PrimaryBtnHoverBg, palette.PrimaryBtnPressedBg, null, true);
                        pb.Effect = palette.EnableGlow ? palette.CreateBlueGlow(palette.IsDark ? 0.30 : 0.20, 7) : null;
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
            for (int i = 0; i < presetMins.Length; i++)
            {
                int val = presetMins[i];
                Button pb = new Button();
                pb.Content = val + "m";
                pb.Tag = val;
                pb.Height = 26;
                pb.FontSize = 13;
                pb.FontWeight = FontWeights.Medium;
                pb.Padding = new Thickness(10, 2, 10, 2);
                pb.Margin = new Thickness(0, 0, 6, 4);
                pb.BorderThickness = new Thickness(1);
                pb.Cursor = Cursors.Hand;
                pb.Click += delegate(object s, RoutedEventArgs e)
                {
                    intervalTb.Text = val.ToString();
                    refreshIntPills();
                };
                intBtns.Add(pb);
                intervalRow.Children.Add(pb);
            }
            intervalTb.TextChanged += delegate(object s, TextChangedEventArgs e) { refreshIntPills(); };
            intervalRow.Children.Add(intervalTb);
            refreshIntPills();
            hbSp.Children.Add(intervalRow);

            // Recipient email dropdown
            hbSp.Children.Add(CreateMiniLabel(L.T("cc.hb_recipient"), palette));
            ComboBox hbRecipCb = new ComboBox();
            hbRecipCb.IsEditable = true;
            hbRecipCb.Height = 28;
            hbRecipCb.FontSize = 14;
            hbRecipCb.VerticalContentAlignment = VerticalAlignment.Center;
            if (cfg.ChatMailAuth != null && cfg.ChatMailAuth.AddressBook != null)
            {
                for (int i = 0; i < cfg.ChatMailAuth.AddressBook.Count; i++)
                {
                    string addr = cfg.ChatMailAuth.AddressBook[i];
                    if (!string.IsNullOrEmpty(addr)) hbRecipCb.Items.Add(addr);
                }
            }
            hbRecipCb.Text = cfg.HeartbeatRecipientEmail ?? string.Empty;
            hbSp.Children.Add(hbRecipCb);

            CheckBox onErrCb = new CheckBox();
            onErrCb.Content = L.T("cc.hb_on_error");
            onErrCb.IsChecked = cfg.HeartbeatOnErrorImmediate;
            onErrCb.Foreground = palette.Ink;
            onErrCb.FontSize = 13.4;
            onErrCb.Margin = new Thickness(0, 8, 0, 3);
            hbSp.Children.Add(onErrCb);

            CheckBox onlyChangeCb = new CheckBox();
            onlyChangeCb.Content = L.T("cc.hb_only_change");
            onlyChangeCb.IsChecked = cfg.HeartbeatOnlyOnChangeOrError;
            onlyChangeCb.Foreground = palette.Ink;
            onlyChangeCb.FontSize = 13.4;
            onlyChangeCb.Margin = new Thickness(0, 2, 0, 8);
            hbSp.Children.Add(onlyChangeCb);

            TextBlock hbStatusTb = new TextBlock();
            hbStatusTb.FontSize = 13;
            hbStatusTb.Foreground = palette.Minor;
            hbStatusTb.TextWrapping = TextWrapping.Wrap;
            hbStatusTb.Margin = new Thickness(0, 0, 0, 5);

            Button testHbBtn = UiFactory.PillButton(L.T("cc.hb_test_btn"), palette, false, false);
            testHbBtn.Height = 28;
            testHbBtn.FontSize = 13.4;
            testHbBtn.Padding = new Thickness(12, 2, 12, 2);
            testHbBtn.HorizontalAlignment = HorizontalAlignment.Left;
            hbSp.Children.Add(testHbBtn);
            hbSp.Children.Add(hbStatusTb);
            hbCard.Child = hbSp;
            subContainer.Children.Add(hbCard);

            // --- Sub-group 2: Remote Mail Command Listener (IMAP) ---
            Border cmdCard = new Border();
            cmdCard.Background = palette.Paper;
            cmdCard.BorderBrush = palette.Divider;
            cmdCard.BorderThickness = new Thickness(1);
            cmdCard.CornerRadius = new CornerRadius(10);
            cmdCard.Padding = new Thickness(10, 9, 10, 9);
            cmdCard.Margin = new Thickness(0, 0, 0, 8);
            StackPanel cmdSp = new StackPanel();

            TextBlock cmdHdr = new TextBlock();
            cmdHdr.Text = L.T("cc.cmd_title");
            cmdHdr.FontSize = 14.2;
            cmdHdr.FontWeight = FontWeights.Medium;
            cmdHdr.Foreground = palette.Ink;
            cmdHdr.Margin = new Thickness(0, 0, 0, 6);
            cmdSp.Children.Add(cmdHdr);

            DockPanel cmdSwRow = new DockPanel();
            cmdSwRow.Margin = new Thickness(0, 0, 0, 4);
            ChatSwitch cmdSw = new ChatSwitch(cfg.MailCommandEnabled, palette);
            cmdSw.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(cmdSw, Dock.Right);
            cmdSwRow.Children.Add(cmdSw);
            TextBlock cmdSwLbl = new TextBlock();
            cmdSwLbl.Text = L.T("cc.cmd_enable");
            cmdSwLbl.FontSize = 13.8;
            cmdSwLbl.Foreground = palette.Ink;
            cmdSwLbl.TextWrapping = TextWrapping.Wrap;
            cmdSwLbl.Margin = new Thickness(0, 0, 8, 0);
            cmdSwLbl.VerticalAlignment = VerticalAlignment.Center;
            cmdSwRow.Children.Add(cmdSwLbl);
            cmdSp.Children.Add(cmdSwRow);

            TextBlock cmdDesc = new TextBlock();
            cmdDesc.Text = L.T("cc.cmd_desc");
            cmdDesc.FontSize = 12.6;
            cmdDesc.Foreground = palette.Minor;
            cmdDesc.TextWrapping = TextWrapping.Wrap;
            cmdDesc.Margin = new Thickness(0, 0, 0, 6);
            cmdSp.Children.Add(cmdDesc);

            // Collapsible IMAP settings panel
            Button imapToggleBtn = UiFactory.LinkPillButton("▸ " + L.T("cc.imap_toggle_show"), palette);
            imapToggleBtn.HorizontalAlignment = HorizontalAlignment.Left;
            imapToggleBtn.FontSize = 13.2;
            imapToggleBtn.Padding = new Thickness(4, 2, 8, 2);
            cmdSp.Children.Add(imapToggleBtn);

            StackPanel imapPanel = new StackPanel();
            imapPanel.Visibility = Visibility.Collapsed;
            imapPanel.Margin = new Thickness(0, 4, 0, 2);

            string defaultImapHost = (cfg.ImapServer ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(defaultImapHost) && cfg.ChatMailAuth != null)
            {
                int unusedP;
                GroupMailSender.GetPresetImap(cfg.ChatMailAuth.SenderEmail, cfg.ChatMailAuth.PresetProvider, out defaultImapHost, out unusedP);
            }
            TextBox imapHostTb = CreateInput(defaultImapHost ?? string.Empty, palette);
            TextBox imapPortTb = CreateInput((cfg.ImapPort > 0 && cfg.ImapPort <= 65535 ? cfg.ImapPort : 993).ToString(), palette);

            Grid imapGrid = new Grid();
            imapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            imapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            imapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

            StackPanel ihSp = new StackPanel();
            ihSp.Children.Add(CreateMiniLabel(L.T("cc.imap_server"), palette));
            ihSp.Children.Add(imapHostTb);
            Grid.SetColumn(ihSp, 0);
            imapGrid.Children.Add(ihSp);

            StackPanel ipSp = new StackPanel();
            ipSp.Children.Add(CreateMiniLabel(L.T("cc.imap_port"), palette));
            ipSp.Children.Add(imapPortTb);
            Grid.SetColumn(ipSp, 2);
            imapGrid.Children.Add(ipSp);

            imapPanel.Children.Add(imapGrid);
            cmdSp.Children.Add(imapPanel);

            bool imapExpanded = false;
            imapToggleBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                imapExpanded = !imapExpanded;
                imapPanel.Visibility = imapExpanded ? Visibility.Visible : Visibility.Collapsed;
                imapToggleBtn.Content = (imapExpanded ? "▾ " + L.T("cc.imap_toggle_hide") : "▸ " + L.T("cc.imap_toggle_show"));
            };

            cmdCard.Child = cmdSp;
            subContainer.Children.Add(cmdCard);

            // Save button + status feedback
            TextBlock ctrlStatusTb = new TextBlock();
            ctrlStatusTb.FontSize = 13;
            ctrlStatusTb.Foreground = palette.Indicator;
            ctrlStatusTb.Margin = new Thickness(0, 4, 0, 0);
            ctrlStatusTb.TextWrapping = TextWrapping.Wrap;

            Button saveCtrlBtn = UiFactory.PillButton(L.T("cc.save_btn"), palette, true, false);
            saveCtrlBtn.Height = 28;
            saveCtrlBtn.FontSize = 13.5;
            saveCtrlBtn.Padding = new Thickness(12, 3, 12, 3);
            saveCtrlBtn.HorizontalAlignment = HorizontalAlignment.Left;
            subContainer.Children.Add(saveCtrlBtn);
            subContainer.Children.Add(ctrlStatusTb);

            Action saveAll = delegate()
            {
                bool timeAdjusted = false;
                TimeSpan parsedTs;
                string sText = (hbStartTb.Text ?? string.Empty).Trim();
                if (!SchedulePackager.TryParseTimeOfDay(sText, out parsedTs))
                {
                    sText = "22:00";
                    hbStartTb.Text = sText;
                    timeAdjusted = true;
                }
                string eText = (hbEndTb.Text ?? string.Empty).Trim();
                if (!SchedulePackager.TryParseTimeOfDay(eText, out parsedTs))
                {
                    eText = "08:00";
                    hbEndTb.Text = eText;
                    timeAdjusted = true;
                }

                int intervalVal;
                if (!int.TryParse((intervalTb.Text ?? string.Empty).Trim(), out intervalVal))
                    intervalVal = 60;
                if (intervalVal < 5) intervalVal = 5;
                intervalTb.Text = intervalVal.ToString();

                int imapPortVal;
                if (!int.TryParse((imapPortTb.Text ?? string.Empty).Trim(), out imapPortVal) || imapPortVal <= 0 || imapPortVal > 65535)
                    imapPortVal = 993;
                imapPortTb.Text = imapPortVal.ToString();

                string imapHostVal = (imapHostTb.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(imapHostVal) && cfg.ChatMailAuth != null)
                {
                    int unusedPort;
                    GroupMailSender.GetPresetImap(cfg.ChatMailAuth.SenderEmail, cfg.ChatMailAuth.PresetProvider, out imapHostVal, out unusedPort);
                    if (!string.IsNullOrEmpty(imapHostVal)) imapHostTb.Text = imapHostVal;
                }

                cfg.ChatCollectionFeatureEnabled = masterSw.IsOn;
                cfg.ChatCollectionFeatureInitialized = true;
                cfg.HeartbeatEnabled = hbSw.IsOn;
                cfg.HeartbeatStartTime = sText;
                cfg.HeartbeatEndTime = eText;
                cfg.HeartbeatIntervalMinutes = intervalVal;
                cfg.HeartbeatRecipientEmail = (hbRecipCb.Text ?? string.Empty).Trim();
                cfg.HeartbeatOnErrorImmediate = onErrCb.IsChecked == true;
                cfg.HeartbeatOnErrorImmediateInitialized = true;
                cfg.HeartbeatOnlyOnChangeOrError = onlyChangeCb.IsChecked == true;
                cfg.MailCommandEnabled = cmdSw.IsOn;
                cfg.ImapServer = imapHostVal ?? string.Empty;
                cfg.ImapPort = imapPortVal;
                manager.SaveConfigChanges();

                ctrlStatusTb.Foreground = timeAdjusted ? palette.Danger : palette.Indicator;
                ctrlStatusTb.Text = timeAdjusted ? L.T("cc.invalid_time") : L.T("cc.saved");
            };

            Action applySubEnabled = delegate()
            {
                bool on = masterSw.IsOn;
                subContainer.IsEnabled = on;
                subContainer.Opacity = on ? 1.0 : 0.45;
            };
            applySubEnabled();

            masterSw.Toggled += delegate(bool on)
            {
                cfg.ChatCollectionFeatureEnabled = on;
                cfg.ChatCollectionFeatureInitialized = true;
                applySubEnabled();
                manager.SaveConfigChanges();
            };

            hbSw.Toggled += delegate(bool on)
            {
                cfg.HeartbeatEnabled = on;
                manager.SaveConfigChanges();
            };

            cmdSw.Toggled += delegate(bool on)
            {
                cfg.MailCommandEnabled = on;
                manager.SaveConfigChanges();
            };

            saveCtrlBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveAll();
            };

            testHbBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveAll();
                if (manager.ChatCollector == null)
                {
                    hbStatusTb.Foreground = palette.Danger;
                    hbStatusTb.Text = L.F("cc.hb_test_fail", "Collector not initialized");
                    return;
                }
                testHbBtn.IsEnabled = false;
                hbStatusTb.Foreground = palette.Minor;
                hbStatusTb.Text = L.T("cc.hb_testing");
                manager.ChatCollector.SendHeartbeatNowAsync(null, false).ContinueWith(delegate(Task<MailSendResult> t)
                {
                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        testHbBtn.IsEnabled = true;
                        MailSendResult res = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                        if (res != null && res.Success)
                        {
                            hbStatusTb.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                            hbStatusTb.Text = L.T("cc.hb_test_ok");
                        }
                        else
                        {
                            string err = res != null ? res.ErrorMessage : (t.Exception != null ? t.Exception.Message : "Unknown error");
                            hbStatusTb.Foreground = palette.Danger;
                            hbStatusTb.Text = L.F("cc.hb_test_fail", err);
                        }
                    }));
                });
            };

            sp.Children.Add(subContainer);
            card.Child = sp;
            return card;
        }

        public static Border BuildGeminiCliSummarySection(WindowDockManager manager, UiPalette palette, Window owner)
        {
            DockConfig cfg = manager.Config;
            if (cfg.GeminiCliPath == null) cfg.GeminiCliPath = string.Empty;
            if (string.IsNullOrEmpty(cfg.GeminiCliModel)) cfg.GeminiCliModel = GeminiCliHelper.DefaultModel;
            if (string.IsNullOrEmpty(cfg.GeminiCliPromptTemplate)) cfg.GeminiCliPromptTemplate = GeminiCliHelper.DefaultPromptTemplate;

            Border card = new Border();
            card.Background = palette.Muted;
            card.BorderBrush = palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Margin = new Thickness(0, 0, 0, 12);

            StackPanel sp = new StackPanel();

            TextBlock header = new TextBlock();
            header.Text = L.T("gemini_cli.sec_title");
            header.FontSize = 15.5;
            header.FontWeight = FontWeights.Medium;
            header.Foreground = palette.Accent;
            header.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(header);

            // Top enable switch row
            Border enableRow = new Border();
            enableRow.CornerRadius = new CornerRadius(10);
            enableRow.Background = palette.Paper;
            enableRow.BorderBrush = palette.Divider;
            enableRow.BorderThickness = new Thickness(1);
            enableRow.Padding = new Thickness(10, 9, 10, 9);
            enableRow.Cursor = Cursors.Hand;

            DockPanel enableDp = new DockPanel();
            ChatSwitch enableSw = new ChatSwitch(cfg.GeminiCliEnabled, palette);
            enableSw.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(enableSw, Dock.Right);
            enableDp.Children.Add(enableSw);

            StackPanel enableTextSp = new StackPanel();
            enableTextSp.Margin = new Thickness(0, 0, 10, 0);
            TextBlock enableTitle = new TextBlock();
            enableTitle.Text = L.T("gemini_cli.enable");
            enableTitle.FontSize = 14.6;
            enableTitle.FontWeight = FontWeights.Medium;
            enableTitle.Foreground = palette.Ink;
            enableTextSp.Children.Add(enableTitle);

            TextBlock enableDesc = new TextBlock();
            enableDesc.Text = L.T("gemini_cli.enable_desc");
            enableDesc.FontSize = 12.8;
            enableDesc.Foreground = palette.Minor;
            enableDesc.TextWrapping = TextWrapping.Wrap;
            enableDesc.Margin = new Thickness(0, 2, 0, 0);
            enableTextSp.Children.Add(enableDesc);
            enableDp.Children.Add(enableTextSp);
            enableRow.Child = enableDp;
            sp.Children.Add(enableRow);

            // Expandable detail container
            StackPanel detailSp = new StackPanel();
            detailSp.Margin = new Thickness(0, 8, 0, 0);
            detailSp.Visibility = cfg.GeminiCliEnabled ? Visibility.Visible : Visibility.Collapsed;

            Border innerCard = new Border();
            innerCard.Background = palette.Paper;
            innerCard.BorderBrush = palette.Divider;
            innerCard.BorderThickness = new Thickness(1);
            innerCard.CornerRadius = new CornerRadius(10);
            innerCard.Padding = new Thickness(10, 9, 10, 10);

            StackPanel innerSp = new StackPanel();

            // CLI path
            innerSp.Children.Add(CreateMiniLabel(L.T("gemini_cli.path_lbl"), palette));
            DockPanel pathRow = new DockPanel();
            pathRow.Margin = new Thickness(0, 0, 0, 4);
            TextBox pathTb = CreateInput(cfg.GeminiCliPath ?? string.Empty, palette);
            pathTb.ToolTip = L.T("gemini_cli.path_lbl");
            Button browseBtn = UiFactory.PillButton(L.T("gemini_cli.browse"), palette, false, false);
            browseBtn.Height = 28;
            browseBtn.FontSize = 13.2;
            browseBtn.Padding = new Thickness(10, 2, 10, 2);
            browseBtn.Margin = new Thickness(6, 0, 0, 0);
            browseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = L.T("gemini_cli.path_lbl");
                dlg.Filter = "CLI 可执行文件 (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                bool? ok = dlg.ShowDialog(owner);
                if (ok == true && !string.IsNullOrEmpty(dlg.FileName))
                {
                    pathTb.Text = dlg.FileName;
                }
            };
            DockPanel.SetDock(browseBtn, Dock.Right);
            pathRow.Children.Add(browseBtn);
            pathRow.Children.Add(pathTb);
            innerSp.Children.Add(pathRow);

            // Model name
            innerSp.Children.Add(CreateMiniLabel(L.T("gemini_cli.model_lbl"), palette));
            TextBox modelTb = CreateInput(string.IsNullOrEmpty(cfg.GeminiCliModel) ? GeminiCliHelper.DefaultModel : cfg.GeminiCliModel, palette);
            modelTb.Margin = new Thickness(0, 0, 0, 4);
            innerSp.Children.Add(modelTb);

            // Prompt template
            innerSp.Children.Add(CreateMiniLabel(L.T("gemini_cli.prompt_lbl"), palette));
            TextBox promptTb = new TextBox();
            promptTb.Text = string.IsNullOrEmpty(cfg.GeminiCliPromptTemplate) ? GeminiCliHelper.DefaultPromptTemplate : cfg.GeminiCliPromptTemplate;
            promptTb.Height = 112;
            promptTb.FontSize = 13.6;
            promptTb.Padding = new Thickness(8, 6, 8, 6);
            promptTb.AcceptsReturn = true;
            promptTb.TextWrapping = TextWrapping.Wrap;
            promptTb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            promptTb.VerticalContentAlignment = VerticalAlignment.Top;
            promptTb.Margin = new Thickness(0, 0, 0, 6);
            innerSp.Children.Add(promptTb);

            TextBlock authNote = new TextBlock();
            authNote.Text = L.T("gemini_cli.auth_note");
            authNote.FontSize = 12.6;
            authNote.Foreground = palette.Minor;
            authNote.TextWrapping = TextWrapping.Wrap;
            authNote.Margin = new Thickness(0, 0, 0, 6);
            innerSp.Children.Add(authNote);

            TextBlock statusTb = new TextBlock();
            statusTb.FontSize = 13.1;
            statusTb.Foreground = palette.Minor;
            statusTb.TextWrapping = TextWrapping.Wrap;
            statusTb.Margin = new Thickness(0, 0, 0, 6);
            innerSp.Children.Add(statusTb);

            Action saveFields = delegate()
            {
                cfg.GeminiCliEnabled = enableSw.IsOn;
                cfg.GeminiCliPath = (pathTb.Text ?? string.Empty).Trim();
                string m = (modelTb.Text ?? string.Empty).Trim();
                cfg.GeminiCliModel = string.IsNullOrEmpty(m) ? GeminiCliHelper.DefaultModel : m;
                string p = (promptTb.Text ?? string.Empty).Trim();
                cfg.GeminiCliPromptTemplate = string.IsNullOrEmpty(p) ? GeminiCliHelper.DefaultPromptTemplate : p;
                modelTb.Text = cfg.GeminiCliModel;
                promptTb.Text = cfg.GeminiCliPromptTemplate;
                manager.SaveConfigChanges();
            };

            WrapPanel btnRow = new WrapPanel();

            Button saveBtn = UiFactory.PillButton(L.T("gemini_cli.save_btn"), palette, true, false);
            saveBtn.Height = 28;
            saveBtn.FontSize = 13.4;
            saveBtn.Padding = new Thickness(12, 3, 12, 3);
            saveBtn.Margin = new Thickness(0, 0, 8, 4);
            saveBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveFields();
                statusTb.Foreground = palette.Indicator;
                statusTb.Text = L.T("gemini_cli.saved");
            };
            btnRow.Children.Add(saveBtn);

            Button checkBtn = UiFactory.PillButton(L.T("gemini_cli.check_btn"), palette, false, false);
            checkBtn.Height = 28;
            checkBtn.FontSize = 13.4;
            checkBtn.Padding = new Thickness(12, 3, 12, 3);
            checkBtn.Margin = new Thickness(0, 0, 8, 4);
            checkBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                saveFields();
                checkBtn.IsEnabled = false;
                statusTb.Foreground = palette.Minor;
                statusTb.Text = L.T("gemini_cli.checking");
                string checkPath = cfg.GeminiCliPath;
                GeminiCliHelper.CheckCliAsync(checkPath).ContinueWith(delegate(Task<GeminiCliCheckResult> t)
                {
                    owner.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        checkBtn.IsEnabled = true;
                        GeminiCliCheckResult res = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                        if (res == null)
                        {
                            statusTb.Foreground = palette.Danger;
                            statusTb.Text = "检测异常：" + (t.Exception != null ? t.Exception.Message : "Unknown error");
                            return;
                        }
                        if (!res.Found)
                        {
                            statusTb.Foreground = palette.Danger;
                            statusTb.Text = "未找到 CLI：" + res.ErrorMessage;
                            return;
                        }
                        if (!string.IsNullOrEmpty(res.ErrorMessage))
                        {
                            statusTb.Foreground = palette.Danger;
                            statusTb.Text = "已定位 " + res.ExecutablePath + "，但执行异常：" + res.ErrorMessage;
                            return;
                        }
                        statusTb.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                        statusTb.Text = string.Format(
                            "已找到：{0}\r\n版本：{1} · 认证：{2}",
                            res.ExecutablePath,
                            string.IsNullOrEmpty(res.VersionText) ? "-" : res.VersionText,
                            string.IsNullOrEmpty(res.AuthText) ? "-" : res.AuthText);
                    }));
                });
            };
            btnRow.Children.Add(checkBtn);

            Button resetBtn = UiFactory.PillButton(L.T("gemini_cli.reset_btn"), palette, false, false);
            resetBtn.Height = 28;
            resetBtn.FontSize = 13.4;
            resetBtn.Padding = new Thickness(12, 3, 12, 3);
            resetBtn.Margin = new Thickness(0, 0, 0, 4);
            resetBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                promptTb.Text = GeminiCliHelper.DefaultPromptTemplate;
                saveFields();
                statusTb.Foreground = palette.Indicator;
                statusTb.Text = L.T("gemini_cli.reset_done");
            };
            btnRow.Children.Add(resetBtn);

            innerSp.Children.Add(btnRow);
            innerCard.Child = innerSp;
            detailSp.Children.Add(innerCard);
            sp.Children.Add(detailSp);

            Action<bool> applyToggle = delegate(bool isOn)
            {
                cfg.GeminiCliEnabled = isOn;
                detailSp.Visibility = isOn ? Visibility.Visible : Visibility.Collapsed;
                manager.SaveConfigChanges();
            };

            enableSw.Toggled += applyToggle;
            enableRow.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == enableSw) return;
                enableSw.IsOn = !enableSw.IsOn;
                applyToggle(enableSw.IsOn);
            };

            card.Child = sp;
            return card;
        }

        internal static TextBlock CreateMiniLabel(string text, UiPalette p)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 13.2;
            tb.Foreground = p.Minor;
            tb.Margin = new Thickness(0, 4, 0, 2);
            return tb;
        }

        internal static TextBox CreateInput(string text, UiPalette p)
        {
            TextBox tb = new TextBox();
            tb.Text = text ?? string.Empty;
            tb.Height = 34;
            tb.FontSize = 14.2;
            tb.Padding = new Thickness(8, 2, 8, 2);
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            return tb;
        }

        internal static PasswordBox CreatePasswordBox(UiPalette p)
        {
            PasswordBox pb = new PasswordBox();
            pb.Height = 34;
            pb.FontSize = 14.2;
            pb.Padding = new Thickness(8, 2, 8, 2);
            pb.VerticalContentAlignment = VerticalAlignment.Center;
            return pb;
        }
    }

    public class ChatCollectorSettingsDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly AppItemConfig _appCfg;
        private readonly List<ChatScheduleSlotConfig> _schedules;

        private bool _enabled;
        private string _editingSlotId;

        private ComboBox _accountCb;
        private TextBox _baseUrlTb;
        private ComboBox _groupCb;
        private TextBlock _connStatusTb;
        private Border _connStatusBanner;
        private Button _testGroupsBtn;
        private Button _extractKeysBtn;
        private Button _startSvcBtn;
        private string _selectedAccountId;
        private string _selectedGroupId;
        private string _selectedGroupName;
        private readonly bool _isStandaloneChatWindow;
        private readonly uint _embeddedPid;
        private readonly List<WeChatDecryptAccountConfig> _accounts = new List<WeChatDecryptAccountConfig>();
        private readonly List<WeChatDecryptSessionInfo> _fetchedGroups = new List<WeChatDecryptSessionInfo>();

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
            : base(L.F("collector.title", appCfg.Name), 620, 740, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _appCfg = appCfg;
            if (_appCfg.ChatCollector == null) _appCfg.ChatCollector = new ChatCollectorAppConfig();
            ChatCollectorAppConfig src = _appCfg.ChatCollector;

            WindowRole role = _manager.ResolveEffectiveRole(_appCfg);
            _isStandaloneChatWindow = (role == WindowRole.Chat);
            ManagedAppState appState = _manager.GetAppState(_appCfg.Id);
            _embeddedPid = (appState != null && appState.Pane != null && appState.Pane.IsValid) ? appState.Pane.ChildPid : 0;

            _enabled = src.Enabled && _isStandaloneChatWindow;
            _selectedAccountId = src.WeChatDecryptAccountId ?? string.Empty;
            _selectedGroupId = src.WeChatDecryptTargetTalker ?? string.Empty;
            _selectedGroupName = src.WeChatDecryptTargetGroupName ?? string.Empty;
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

            bool discChanged;
            List<EmbeddedWeChatAccountEntry> embeddedEntries = WeChatDecryptClient.DiscoverEmbeddedWeChatAccounts(_manager, _manager.Config, out discChanged);
            if (discChanged)
            {
                try { ConfigStore.Save(_manager.Config); } catch { }
            }
            for (int i = 0; i < embeddedEntries.Count; i++)
            {
                if (embeddedEntries[i] != null && embeddedEntries[i].Account != null)
                    _accounts.Add(embeddedEntries[i].Account);
            }
            // Fallback: keep previously bound account if window is temporarily offline
            if (!string.IsNullOrEmpty(_selectedAccountId))
            {
                bool alreadyListed = false;
                for (int i = 0; i < _accounts.Count; i++)
                {
                    if (string.Equals(_accounts[i].AccountId, _selectedAccountId, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyListed = true;
                        break;
                    }
                }
                if (!alreadyListed)
                {
                    WeChatDecryptAccountConfig bound = WeChatDecryptClient.FindAccountById(_manager.Config, _selectedAccountId);
                    if (bound != null) _accounts.Add(bound);
                }
            }

            BuildBody(src);

            if (_manager.ChatCollector != null)
            {
                _manager.ChatCollector.WeChatDecryptStatusChanged += OnDecryptStatusChanged;
            }
            Closed += delegate(object s, EventArgs e)
            {
                if (_manager.ChatCollector != null)
                {
                    _manager.ChatCollector.WeChatDecryptStatusChanged -= OnDecryptStatusChanged;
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

            // Boundary warning if not a standalone popped-out Chat window
            if (!_isStandaloneChatWindow)
            {
                Border warnCard = new Border();
                warnCard.CornerRadius = new CornerRadius(10);
                warnCard.BorderThickness = new Thickness(1);
                warnCard.Padding = new Thickness(12, 9, 12, 9);
                warnCard.Margin = new Thickness(0, 0, 0, 10);
                warnCard.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(44, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(26, 217, 119, 6));
                warnCard.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(120, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(90, 217, 119, 6));
                TextBlock wt = new TextBlock();
                wt.Text = L.T("collector.wdg_role_warning");
                wt.FontSize = 13.2;
                wt.TextWrapping = TextWrapping.Wrap;
                wt.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D))
                    : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
                warnCard.Child = wt;
                stack.Children.Add(warnCard);
            }

            // Master switch (synced with global ChatCollectionFeatureEnabled, hard-gated by WindowRole == Chat)
            bool masterOn = _manager.Config != null && _manager.Config.ChatCollectionFeatureEnabled;
            string enableDesc = !_isStandaloneChatWindow
                ? L.T("collector.enable_desc_not_chat")
                : (masterOn ? L.T("collector.enable_desc_wdg") : L.T("collector.enable_desc_master_off"));
            Border enableCard = BuildSwitchCard(L.T("collector.enable"), enableDesc, _enabled, delegate(bool v)
            {
                if (!_isStandaloneChatWindow)
                {
                    _enabled = false;
                    return;
                }
                _enabled = v;
                if (v && _manager.Config != null && !_manager.Config.ChatCollectionFeatureEnabled)
                {
                    _manager.Config.ChatCollectionFeatureEnabled = true;
                    _manager.Config.ChatCollectionFeatureInitialized = true;
                }
                RefreshConnBannerFromClient();
            });
            enableCard.IsEnabled = _isStandaloneChatWindow;
            enableCard.Opacity = _isStandaloneChatWindow ? 1.0 : 0.6;
            stack.Children.Add(enableCard);

            // wechat_decrypt_go connection, account isolation & target group card
            Border wdgCard = CreateCard();
            StackPanel wdgSp = new StackPanel();

            DockPanel wdgHdr = new DockPanel();
            _testGroupsBtn = UiFactory.PillButton(L.T("collector.wdg_test_btn"), Palette, false, false);
            _testGroupsBtn.Height = 26;
            _testGroupsBtn.FontSize = 13.0;
            _testGroupsBtn.Padding = new Thickness(10, 2, 10, 2);
            _testGroupsBtn.Click += OnTestAndFetchGroups;
            DockPanel.SetDock(_testGroupsBtn, Dock.Right);
            wdgHdr.Children.Add(_testGroupsBtn);

            TextBlock wdgTitle = new TextBlock();
            wdgTitle.Text = L.T("collector.wdg_sec_title");
            wdgTitle.FontSize = 14.8;
            wdgTitle.FontWeight = FontWeights.Medium;
            wdgTitle.Foreground = Palette.Ink;
            wdgTitle.VerticalAlignment = VerticalAlignment.Center;
            wdgHdr.Children.Add(wdgTitle);
            wdgSp.Children.Add(wdgHdr);

            _connStatusBanner = new Border();
            _connStatusBanner.CornerRadius = new CornerRadius(8);
            _connStatusBanner.BorderThickness = new Thickness(1);
            _connStatusBanner.Padding = new Thickness(9, 5, 9, 5);
            _connStatusBanner.Margin = new Thickness(0, 7, 0, 4);
            _connStatusTb = new TextBlock();
            _connStatusTb.FontSize = 13;
            _connStatusTb.TextWrapping = TextWrapping.Wrap;
            _connStatusBanner.Child = _connStatusTb;
            wdgSp.Children.Add(_connStatusBanner);

            // Account / instance selector (multi-WeChat isolation)
            wdgSp.Children.Add(ChatCollectorUi.CreateMiniLabel(
                L.T("collector.wdg_account_lbl") + (_embeddedPid > 0 ? string.Format("  [当前嵌入 PID: {0}]", _embeddedPid) : string.Empty),
                Palette));
            _accountCb = new ComboBox();
            _accountCb.Height = 32;
            _accountCb.FontSize = 13.8;
            _accountCb.VerticalContentAlignment = VerticalAlignment.Center;
            for (int i = 0; i < _accounts.Count; i++)
            {
                WeChatDecryptAccountConfig a = _accounts[i];
                _accountCb.Items.Add(string.Format("{0} (端口 {1})", a.AccountId, a.Port));
            }
            wdgSp.Children.Add(_accountCb);

            // Quick actions row: Extract keys (UAC) + Start service
            WrapPanel acctBtns = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
            _extractKeysBtn = UiFactory.PillButton(L.T("collector.wdg_extract_btn"), Palette, false, false);
            _extractKeysBtn.Height = 26;
            _extractKeysBtn.FontSize = 12.8;
            _extractKeysBtn.Padding = new Thickness(10, 2, 10, 2);
            _extractKeysBtn.Margin = new Thickness(0, 0, 8, 0);
            _extractKeysBtn.Click += OnExtractKeysClick;
            acctBtns.Children.Add(_extractKeysBtn);

            _startSvcBtn = UiFactory.PillButton(L.T("collector.wdg_start_btn"), Palette, false, false);
            _startSvcBtn.Height = 26;
            _startSvcBtn.FontSize = 12.8;
            _startSvcBtn.Padding = new Thickness(10, 2, 10, 2);
            _startSvcBtn.Click += OnStartServiceClick;
            acctBtns.Children.Add(_startSvcBtn);
            wdgSp.Children.Add(acctBtns);

            wdgSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.wdg_http_url"), Palette));
            string initUrl = src.WeChatDecryptBaseUrl;
            if (string.IsNullOrEmpty(initUrl)) initUrl = WeChatDecryptClient.DefaultBaseUrl;
            _baseUrlTb = ChatCollectorUi.CreateInput(initUrl, Palette);
            wdgSp.Children.Add(_baseUrlTb);

            int preIdx = -1;
            string guessedAcct = WeChatDecryptClient.GuessWeChatAccountIdForPid(_embeddedPid, _accounts);
            string targetAcct = !string.IsNullOrEmpty(_selectedAccountId) ? _selectedAccountId : guessedAcct;
            for (int i = 0; i < _accounts.Count; i++)
            {
                if (!string.IsNullOrEmpty(targetAcct) &&
                    string.Equals(_accounts[i].AccountId, targetAcct, StringComparison.OrdinalIgnoreCase))
                {
                    preIdx = i;
                    break;
                }
            }
            if (preIdx < 0 && _accounts.Count > 0) preIdx = 0;
            if (preIdx >= 0)
            {
                _accountCb.SelectedIndex = preIdx;
                _selectedAccountId = _accounts[preIdx].AccountId;
                if (string.IsNullOrEmpty(src.WeChatDecryptBaseUrl))
                    _baseUrlTb.Text = WeChatDecryptClient.BuildBaseUrlForPort(_accounts[preIdx].Port);
            }
            _accountCb.SelectionChanged += delegate(object s, SelectionChangedEventArgs e)
            {
                int idx = _accountCb.SelectedIndex;
                if (idx >= 0 && idx < _accounts.Count)
                {
                    _selectedAccountId = _accounts[idx].AccountId;
                    _baseUrlTb.Text = string.IsNullOrEmpty(_accounts[idx].BaseUrl)
                        ? WeChatDecryptClient.BuildBaseUrlForPort(_accounts[idx].Port)
                        : _accounts[idx].BaseUrl;
                }
            };

            wdgSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.wdg_target_group"), Palette));
            _groupCb = new ComboBox();
            _groupCb.IsEditable = true;
            _groupCb.Height = 32;
            _groupCb.FontSize = 14;
            _groupCb.VerticalContentAlignment = VerticalAlignment.Center;
            if (!string.IsNullOrEmpty(_selectedGroupName) && !string.IsNullOrEmpty(_selectedGroupId) &&
                !string.Equals(_selectedGroupName, _selectedGroupId, StringComparison.OrdinalIgnoreCase))
            {
                _groupCb.Text = _selectedGroupName + " (" + _selectedGroupId + ")";
            }
            else
            {
                _groupCb.Text = !string.IsNullOrEmpty(_selectedGroupId) ? _selectedGroupId : (_selectedGroupName ?? string.Empty);
            }
            _groupCb.SelectionChanged += delegate(object s, SelectionChangedEventArgs e)
            {
                WeChatDecryptSessionInfo g = _groupCb.SelectedItem as WeChatDecryptSessionInfo;
                if (g != null)
                {
                    _selectedGroupId = g.Username ?? string.Empty;
                    _selectedGroupName = g.Name ?? string.Empty;
                }
            };
            wdgSp.Children.Add(_groupCb);

            TextBlock wdgHint = new TextBlock();
            wdgHint.Text = L.T("collector.wdg_group_hint");
            wdgHint.FontSize = 12.4;
            wdgHint.Foreground = Palette.Minor;
            wdgHint.TextWrapping = TextWrapping.Wrap;
            wdgHint.Margin = new Thickness(0, 3, 0, 0);
            wdgSp.Children.Add(wdgHint);

            RefreshConnBannerFromClient();
            wdgCard.Child = wdgSp;
            stack.Children.Add(wdgCard);

            // Schedule slots (empty by default)
            Border schCard = CreateCard();
            StackPanel schSp = new StackPanel();
            TextBlock schTitle = new TextBlock();
            schTitle.Text = L.T("collector.schedules");
            schTitle.FontSize = 14.8;
            schTitle.FontWeight = FontWeights.Medium;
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
            _silentCb.FontSize = 13.5;
            _silentCb.VerticalAlignment = VerticalAlignment.Bottom;
            _silentCb.VerticalContentAlignment = VerticalAlignment.Center;
            _silentCb.Height = 28;
            _silentCb.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(_silentCb, 4);
            editorGrid.Children.Add(_silentCb);

            _saveSlotBtn = UiFactory.PillButton(L.T("collector.add_slot"), Palette, true, false);
            _saveSlotBtn.Height = 28;
            _saveSlotBtn.FontSize = 13.2;
            _saveSlotBtn.Padding = new Thickness(10, 2, 10, 2);
            _saveSlotBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _saveSlotBtn.Click += OnAddOrUpdateSlot;
            Grid.SetColumn(_saveSlotBtn, 5);
            editorGrid.Children.Add(_saveSlotBtn);

            schSp.Children.Add(editorGrid);

            _slotErrTb = new TextBlock();
            _slotErrTb.FontSize = 12.8;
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
            _recipientCb.FontSize = 14;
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
            recHint.FontSize = 12.5;
            recHint.Foreground = Palette.Minor;
            recHint.Margin = new Thickness(0, 2, 0, 6);
            outSp.Children.Add(recHint);

            outSp.Children.Add(ChatCollectorUi.CreateMiniLabel(L.T("collector.archive_dir"), Palette));
            DockPanel archRow = new DockPanel();
            Button browseArchBtn = UiFactory.PillButton(L.T("collector.browse"), Palette, false, false);
            browseArchBtn.Height = 28;
            browseArchBtn.FontSize = 13.2;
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
            t.FontSize = 14.8;
            t.FontWeight = FontWeights.Medium;
            t.Foreground = Palette.Ink;
            texts.Children.Add(t);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = new TextBlock();
                d.Text = desc;
                d.FontSize = 12.8;
                d.Foreground = Palette.Minor;
                d.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(d);
            }
            dp.Children.Add(texts);
            card.Child = dp;
            return card;
        }

        private void OnDecryptStatusChanged(WeChatDecryptStatusSnapshot snap)
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                ApplyStatusBanner(snap);
            }));
        }

        private void RefreshConnBannerFromClient()
        {
            if (_connStatusBanner == null || _connStatusTb == null) return;
            WeChatDecryptStatusSnapshot snap = _manager.ChatCollector != null
                ? _manager.ChatCollector.GetWeChatDecryptStatus()
                : null;
            ApplyStatusBanner(snap);
        }

        private void ApplyStatusBanner(WeChatDecryptStatusSnapshot snap)
        {
            if (_connStatusBanner == null || _connStatusTb == null) return;
            if (snap == null || snap.State == WeChatDecryptConnectionState.Disconnected)
            {
                SetBannerStyle(false, false, false, L.T("collector.wdg_status_offline"));
                return;
            }
            if (snap.State == WeChatDecryptConnectionState.Connected)
            {
                string extra = string.IsNullOrEmpty(snap.Message) ? string.Empty : (" · " + snap.Message);
                SetBannerStyle(true, false, false, L.T("collector.wdg_status_connected") + extra);
                return;
            }
            if (snap.State == WeChatDecryptConnectionState.Connecting)
            {
                SetBannerStyle(false, false, true, L.T("collector.wdg_status_connecting"));
                return;
            }
            SetBannerStyle(false, true, false, string.IsNullOrEmpty(snap.Message) ? L.T("collector.wdg_status_offline") : snap.Message);
        }

        private void SetBannerStyle(bool ok, bool warn, bool info, string text)
        {
            if (ok)
            {
                _connStatusBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(42, 34, 197, 94))
                    : new SolidColorBrush(Color.FromArgb(26, 22, 163, 74));
                _connStatusBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(110, 34, 197, 94))
                    : new SolidColorBrush(Color.FromArgb(90, 22, 163, 74));
                _connStatusTb.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC))
                    : new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
            }
            else if (warn)
            {
                _connStatusBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(36, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(26, 217, 119, 6));
                _connStatusBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(100, 245, 158, 11))
                    : new SolidColorBrush(Color.FromArgb(80, 217, 119, 6));
                _connStatusTb.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D))
                    : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
            }
            else if (info)
            {
                _connStatusBanner.Background = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(40, 59, 130, 246))
                    : new SolidColorBrush(Color.FromArgb(24, 37, 99, 235));
                _connStatusBanner.BorderBrush = Palette.IsDark
                    ? new SolidColorBrush(Color.FromArgb(110, 96, 165, 250))
                    : new SolidColorBrush(Color.FromArgb(85, 59, 130, 246));
                _connStatusTb.Foreground = Palette.IsDark
                    ? new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD))
                    : new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8));
            }
            else
            {
                _connStatusBanner.Background = Palette.Paper;
                _connStatusBanner.BorderBrush = Palette.Divider;
                _connStatusTb.Foreground = Palette.Minor;
            }
            _connStatusTb.Text = text ?? string.Empty;
        }

        private WeChatDecryptAccountConfig GetSelectedAccount()
        {
            int idx = _accountCb != null ? _accountCb.SelectedIndex : -1;
            if (idx >= 0 && idx < _accounts.Count) return _accounts[idx];
            return WeChatDecryptClient.FindAccountById(_manager.Config, _selectedAccountId);
        }

        private void OnExtractKeysClick(object sender, RoutedEventArgs e)
        {
            WeChatDecryptAccountConfig acct = GetSelectedAccount();
            if (acct == null)
            {
                SetBannerStyle(false, true, false, "请先选择一个本机微信账号");
                return;
            }
            _extractKeysBtn.IsEnabled = false;
            SetBannerStyle(false, false, true, "正在发起管理员提权提取密钥，请在 UAC 弹窗点击「是」…");
            WeChatDecryptClient.RunElevatedKeyExtractionAsync(_manager.Config, acct, _embeddedPid)
                .ContinueWith(delegate(Task<WeChatDecryptKeyExtractResult> t)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _extractKeysBtn.IsEnabled = true;
                        WeChatDecryptKeyExtractResult er = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                        if (er != null && er.Success)
                            SetBannerStyle(true, false, false, er.Message);
                        else
                            SetBannerStyle(false, true, false, er != null ? er.Message : (t.Exception != null ? t.Exception.Message : "提取失败"));
                    }));
                });
        }

        private void OnStartServiceClick(object sender, RoutedEventArgs e)
        {
            WeChatDecryptAccountConfig acct = GetSelectedAccount();
            if (acct == null)
            {
                SetBannerStyle(false, true, false, "请先选择一个本机微信账号");
                return;
            }
            _startSvcBtn.IsEnabled = false;
            SetBannerStyle(false, false, true, string.Format("正在启动 {0} 本地解密服务（端口 {1}）…", acct.AccountId, acct.Port));
            Task.Run(delegate()
            {
                string err;
                bool ok = WeChatDecryptClient.EnsureAccountDaemonRunning(_manager.Config, acct, out err);
                return ok ? string.Empty : err;
            }).ContinueWith(delegate(Task<string> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _startSvcBtn.IsEnabled = true;
                    string err = !t.IsFaulted ? t.Result : (t.Exception != null ? t.Exception.Message : "启动失败");
                    if (string.IsNullOrEmpty(err))
                    {
                        SetBannerStyle(true, false, false, "本地解密服务已启动，点击「刷新群列表 / 测试连接」选择目标群");
                        OnTestAndFetchGroups(null, null);
                    }
                    else
                    {
                        SetBannerStyle(false, true, false, err);
                    }
                }));
            });
        }

        private void OnTestAndFetchGroups(object sender, RoutedEventArgs e)
        {
            string baseUrl = WeChatDecryptClient.NormalizeBaseUrl(_baseUrlTb.Text);

            _testGroupsBtn.IsEnabled = false;
            SetBannerStyle(false, false, true, L.T("collector.wdg_testing"));

            WeChatDecryptClient.TestAndFetchSessionsAsync(baseUrl).ContinueWith(delegate(Task<WeChatDecryptTestResult> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _testGroupsBtn.IsEnabled = true;
                    WeChatDecryptTestResult res = (!t.IsFaulted && t.Result != null) ? t.Result : null;
                    if (res == null || !res.Success)
                    {
                        string err = res != null ? res.ErrorMessage : (t.Exception != null ? t.Exception.Message : "Unknown error");
                        SetBannerStyle(false, true, false, err);
                        return;
                    }

                    if (!string.IsNullOrEmpty(res.AccountId))
                        _selectedAccountId = res.AccountId;
                    _fetchedGroups.Clear();
                    _groupCb.Items.Clear();
                    for (int i = 0; i < res.Sessions.Count; i++)
                    {
                        _fetchedGroups.Add(res.Sessions[i]);
                        _groupCb.Items.Add(res.Sessions[i]);
                    }

                    SetBannerStyle(true, false, false, L.F("collector.wdg_test_ok", res.AccountId, res.Sessions.Count));

                    if (!string.IsNullOrEmpty(_selectedGroupId))
                    {
                        for (int i = 0; i < _fetchedGroups.Count; i++)
                        {
                            if (string.Equals(_fetchedGroups[i].Username, _selectedGroupId, StringComparison.OrdinalIgnoreCase))
                            {
                                _groupCb.SelectedIndex = i;
                                break;
                            }
                        }
                    }
                    else if (_fetchedGroups.Count > 0)
                    {
                        _groupCb.IsDropDownOpen = true;
                    }
                }));
            });
        }

        private void RebuildSlots()
        {
            _slotsPanel.Children.Clear();
            if (_schedules.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = L.T("collector.no_slots");
                empty.FontSize = 13;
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
                editBtn.FontSize = 12.5;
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
                delBtn.FontSize = 12.5;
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
                info.FontSize = 13.8;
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
            dst.Enabled = _enabled && _isStandaloneChatWindow;

            WeChatDecryptAccountConfig acct = GetSelectedAccount();
            dst.WeChatDecryptAccountId = acct != null ? (acct.AccountId ?? string.Empty) : (_selectedAccountId ?? string.Empty);
            dst.WeChatDecryptBaseUrl = WeChatDecryptClient.NormalizeBaseUrl(_baseUrlTb.Text);

            WeChatDecryptSessionInfo picked = _groupCb.SelectedItem as WeChatDecryptSessionInfo;
            if (picked != null)
            {
                dst.WeChatDecryptTargetTalker = picked.Username ?? string.Empty;
                dst.WeChatDecryptTargetGroupName = picked.Name ?? string.Empty;
            }
            else
            {
                string rawText = (_groupCb.Text ?? string.Empty).Trim();
                int lp = rawText.LastIndexOf('(');
                int rp = rawText.LastIndexOf(')');
                if (lp >= 0 && rp > lp && rawText.IndexOf("@chatroom", lp, StringComparison.OrdinalIgnoreCase) > lp)
                {
                    string nm = rawText.Substring(0, lp).Trim();
                    if (nm.StartsWith("[群]")) nm = nm.Substring(3).Trim();
                    if (nm.StartsWith("[私]")) nm = nm.Substring(3).Trim();
                    dst.WeChatDecryptTargetGroupName = nm;
                    dst.WeChatDecryptTargetTalker = rawText.Substring(lp + 1, rp - lp - 1).Trim();
                }
                else
                {
                    dst.WeChatDecryptTargetTalker = rawText;
                    dst.WeChatDecryptTargetGroupName = string.Equals(rawText, _selectedGroupId, StringComparison.OrdinalIgnoreCase)
                        ? (_selectedGroupName ?? string.Empty)
                        : string.Empty;
                }
            }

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
            Width = 326;
            SizeToContent = SizeToContent.Height;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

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
            hdr.FontSize = 14.8;
            hdr.FontWeight = FontWeights.Medium;
            hdr.Foreground = palette.Ink;
            hdr.Margin = new Thickness(2, 0, 2, 8);
            root.Children.Add(hdr);

            if (hiddenApps == null || hiddenApps.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = L.T("drawer.empty");
                empty.FontSize = 13.8;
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
                    bool autoDnd = collector != null && collector.IsAppAutoDoNotDisturb(appId);
                    int unread = autoDnd ? 0 : (collector != null ? collector.GetUnreadCount(appId) : 0);
                    string summary = autoDnd ? string.Empty : (collector != null ? collector.GetUnreadSummary(appId) : string.Empty);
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
                    restoreBtn.Height = 30;
                    restoreBtn.FontSize = 13.2;
                    restoreBtn.Padding = new Thickness(10, 0, 10, 0);
                    restoreBtn.Margin = new Thickness(8, 0, 0, 0);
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
                    Grid topLine = new Grid();
                    topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBlock nm = new TextBlock();
                    nm.Text = st.Config.Name;
                    nm.FontSize = 14.6;
                    nm.FontWeight = FontWeights.Medium;
                    nm.Foreground = palette.Ink;
                    nm.VerticalAlignment = VerticalAlignment.Center;
                    nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    Grid.SetColumn(nm, 0);
                    topLine.Children.Add(nm);

                    if (unread > 0)
                    {
                        Border pill = new Border();
                        pill.CornerRadius = new CornerRadius(7.5);
                        pill.Background = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                        pill.Padding = new Thickness(5.5, 1, 5.5, 1);
                        pill.Margin = new Thickness(6, 0, 0, 0);
                        pill.VerticalAlignment = VerticalAlignment.Center;
                        pill.Child = new TextBlock { Text = unread.ToString(), FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(pill, 1);
                        topLine.Children.Add(pill);
                    }
                    texts.Children.Add(topLine);

                    string subText;
                    if (isViewing)
                        subText = L.T("drawer.viewing");
                    else if (autoDnd)
                        subText = L.T("toast.collector_dnd_tag");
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
                    sub.FontSize = 12.6;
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
            Width = 380;
            SizeToContent = SizeToContent.Height;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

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
            _countdownTb.FontSize = 14;
            _countdownTb.FontWeight = FontWeights.Medium;
            _countdownTb.Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            DockPanel.SetDock(_countdownTb, Dock.Right);
            hdr.Children.Add(_countdownTb);

            TextBlock title = new TextBlock();
            title.Text = L.F("prompt.title", args.WindowName);
            title.FontSize = 15;
            title.FontWeight = FontWeights.Medium;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            hdr.Children.Add(title);
            sp.Children.Add(hdr);

            TextBlock body = new TextBlock();
            body.Text = L.F("prompt.body", args.StartText, args.EndText);
            body.FontSize = 13.4;
            body.Foreground = new SolidColorBrush(Color.FromArgb(200, 226, 232, 240));
            body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 6, 0, 10);
            sp.Children.Add(body);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            UiPalette darkPal = UiPalette.ForDark(true);
            Button skipBtn = UiFactory.PillButton(L.T("prompt.skip_btn"), darkPal, false, false);
            skipBtn.Height = 34;
            skipBtn.FontSize = 13.6;
            skipBtn.Padding = new Thickness(12, 0, 12, 0);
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
            packBtn.Height = 34;
            packBtn.FontSize = 13.6;
            packBtn.Padding = new Thickness(14, 0, 14, 0);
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
            Width = 368;
            SizeToContent = SizeToContent.Height;
            FontFamily = UiFonts.Primary;
            UiFonts.ApplyTextOptions(this);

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
            title.FontSize = 14.8;
            title.FontWeight = FontWeights.Medium;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);

            if (!string.IsNullOrEmpty(bodyText))
            {
                TextBlock sub = new TextBlock();
                sub.Text = bodyText;
                sub.FontSize = 13.3;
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
                    openBtn.FontSize = 12.8;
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
                    retryBtn.FontSize = 12.8;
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
