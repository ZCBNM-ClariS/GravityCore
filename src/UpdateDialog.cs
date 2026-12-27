// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace WindowDockHub
{
    public class UpdateDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly Action _requestExit;
        private readonly TextBlock _statusText;
        private readonly TextBox _notesBox;
        private readonly ProgressBar _progress;
        private readonly Button _actionBtn;
        private readonly Button _openReleaseBtn;
        private readonly Button _ignoreBtn;

        private UpdateCheckResult _result;
        private bool _busy;

        public UpdateDialog(WindowDockManager manager, UpdateCheckResult preloaded, Action requestExit)
            : base(L.T("upd.title"), 480, 380, manager.IsDarkTheme)
        {
            _manager = manager;
            _requestExit = requestExit;
            _result = preloaded;

            StackPanel root = new StackPanel();

            TextBlock verLbl = new TextBlock();
            verLbl.Text = L.F("upd.current_ver", ConfigStore.AppVersion) + "  ·  " + UpdateService.NormalizeRepoSlug(_manager.Config.UpdateRepo);
            verLbl.FontSize = 12;
            verLbl.Foreground = Palette.Minor;
            verLbl.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(verLbl);

            _statusText = new TextBlock();
            _statusText.Text = L.T("upd.checking");
            _statusText.FontSize = 14;
            _statusText.FontWeight = FontWeights.SemiBold;
            _statusText.Foreground = Palette.Ink;
            _statusText.TextWrapping = TextWrapping.Wrap;
            _statusText.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(_statusText);

            _notesBox = new TextBox();
            _notesBox.IsReadOnly = true;
            _notesBox.TextWrapping = TextWrapping.Wrap;
            _notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _notesBox.Height = 145;
            _notesBox.Background = Palette.Muted;
            _notesBox.Foreground = Palette.Ink;
            _notesBox.BorderBrush = Palette.Divider;
            _notesBox.BorderThickness = new Thickness(1);
            _notesBox.Padding = new Thickness(10);
            _notesBox.FontSize = 12;
            _notesBox.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(_notesBox);

            _progress = new ProgressBar();
            _progress.Minimum = 0;
            _progress.Maximum = 100;
            _progress.Value = 0;
            _progress.Height = 6;
            _progress.Visibility = Visibility.Collapsed;
            _progress.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(_progress);

            DockPanel footer = new DockPanel();
            footer.LastChildFill = false;

            _ignoreBtn = UiFactory.PillButton(L.T("upd.ignore_btn"), Palette, false, false);
            _ignoreBtn.Visibility = Visibility.Collapsed;
            _ignoreBtn.Margin = new Thickness(0, 0, 8, 0);
            _ignoreBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_result != null && !string.IsNullOrEmpty(_result.LatestVersion))
                {
                    _manager.Config.IgnoredUpdateVersion = _result.LatestVersion;
                    _manager.SaveConfigChanges();
                }
                Close();
            };
            DockPanel.SetDock(_ignoreBtn, Dock.Left);
            footer.Children.Add(_ignoreBtn);

            _openReleaseBtn = UiFactory.PillButton(L.T("upd.open_release"), Palette, false, false);
            _openReleaseBtn.Visibility = Visibility.Collapsed;
            _openReleaseBtn.Margin = new Thickness(0, 0, 8, 0);
            _openReleaseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                string url = (_result != null && !string.IsNullOrEmpty(_result.HtmlUrl))
                    ? _result.HtmlUrl
                    : "https://github.com/" + UpdateService.NormalizeRepoSlug(_manager.Config.UpdateRepo) + "/releases";
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = url;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch { }
            };
            DockPanel.SetDock(_openReleaseBtn, Dock.Left);
            footer.Children.Add(_openReleaseBtn);

            Button closeBtn = UiFactory.PillButton(L.T("common.close"), Palette, false, false);
            closeBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            DockPanel.SetDock(closeBtn, Dock.Right);
            footer.Children.Add(closeBtn);

            _actionBtn = UiFactory.PillButton(L.T("upd.download_btn"), Palette, true, false);
            _actionBtn.Visibility = Visibility.Collapsed;
            _actionBtn.Margin = new Thickness(0, 0, 8, 0);
            _actionBtn.Click += OnActionClick;
            DockPanel.SetDock(_actionBtn, Dock.Right);
            footer.Children.Add(_actionBtn);

            root.Children.Add(footer);
            BodyPresenter.Content = root;

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                if (_result != null)
                {
                    ApplyResult(_result);
                }
                else
                {
                    StartCheck();
                }
            };
        }

        private void StartCheck()
        {
            if (_busy) return;
            _busy = true;
            _statusText.Text = L.T("upd.checking");
            _actionBtn.Visibility = Visibility.Collapsed;
            _ignoreBtn.Visibility = Visibility.Collapsed;
            _openReleaseBtn.Visibility = Visibility.Collapsed;

            string repo = _manager.Config.UpdateRepo;
            UpdateService.CheckLatestAsync(repo).ContinueWith(delegate(System.Threading.Tasks.Task<UpdateCheckResult> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _busy = false;
                    if (t.IsFaulted || t.Result == null)
                    {
                        _statusText.Text = L.F("upd.err_network", t.Exception != null ? t.Exception.GetBaseException().Message : "Unknown");
                        _openReleaseBtn.Visibility = Visibility.Visible;
                        return;
                    }
                    ApplyResult(t.Result);
                }));
            });
        }

        private void ApplyResult(UpdateCheckResult res)
        {
            _result = res;
            if (!res.Success)
            {
                _statusText.Text = res.ErrorMessage;
                _notesBox.Text = string.Empty;
                _openReleaseBtn.Visibility = Visibility.Visible;
                return;
            }

            _openReleaseBtn.Visibility = Visibility.Visible;
            if (!res.HasUpdate)
            {
                _statusText.Text = L.F("upd.up_to_date", res.CurrentVersion);
                _notesBox.Text = string.IsNullOrEmpty(res.ReleaseNotes)
                    ? L.F("upd.up_to_date", res.CurrentVersion)
                    : res.ReleaseNotes;
                return;
            }

            _statusText.Text = L.F("upd.new_found", res.LatestVersion);
            _notesBox.Text = string.IsNullOrEmpty(res.ReleaseNotes) ? "-" : res.ReleaseNotes;
            _ignoreBtn.Visibility = Visibility.Visible;

            if (!string.IsNullOrEmpty(res.InstallerUrl))
            {
                _actionBtn.Visibility = Visibility.Visible;
                _actionBtn.IsEnabled = true;
            }
            else
            {
                _statusText.Text += "\n" + L.T("upd.no_asset");
            }
        }

        private void OnActionClick(object sender, RoutedEventArgs e)
        {
            if (_busy || _result == null || string.IsNullOrEmpty(_result.InstallerUrl)) return;
            _busy = true;
            _actionBtn.IsEnabled = false;
            _progress.Visibility = Visibility.Visible;
            _progress.Value = 0;
            _statusText.Text = L.F("upd.downloading", 0);

            UpdateService.DownloadInstallerAsync(_result, delegate(int pct)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _progress.Value = pct;
                    _statusText.Text = L.F("upd.downloading", pct);
                }));
            }).ContinueWith(delegate(System.Threading.Tasks.Task<string> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _busy = false;
                    if (t.IsFaulted || string.IsNullOrEmpty(t.Result))
                    {
                        Exception ex = t.Exception != null ? t.Exception.GetBaseException() : new Exception("Unknown");
                        if (ex is UnauthorizedAccessException || ex is IOException)
                            _statusText.Text = L.F("upd.err_perm", ex.Message);
                        else
                            _statusText.Text = ex.Message;
                        _actionBtn.IsEnabled = true;
                        return;
                    }

                    try
                    {
                        _statusText.Text = L.T("upd.launching");
                        UpdateService.LaunchInstallerAndExit(t.Result, _requestExit);
                    }
                    catch (Exception ex)
                    {
                        _statusText.Text = L.F("upd.err_perm", ex.Message);
                        _actionBtn.IsEnabled = true;
                    }
                }));
            });
        }
    }
}
