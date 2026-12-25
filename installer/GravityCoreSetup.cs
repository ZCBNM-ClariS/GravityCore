using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("引力核 (GravityCore) 安装程序")]
[assembly: AssemblyDescription("引力核 (GravityCore) Windows 10/11 安装、覆盖升级与卸载程序")]
[assembly: AssemblyCompany("GravityCore")]
[assembly: AssemblyProduct("引力核 (GravityCore)")]
[assembly: AssemblyCopyright("Copyright (C) 2026 GravityCore")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace GravityCoreSetup
{
    internal static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        public static void RequestGracefulExit()
        {
            try
            {
                uint exitMsg = RegisterWindowMessage("WM_WINDOWDOCKHUB_GRACEFUL_EXIT_V1");
                if (exitMsg != 0)
                    PostMessage(HWND_BROADCAST, exitMsg, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }

            DateTime deadline = DateTime.UtcNow.AddSeconds(6);
            while (DateTime.UtcNow < deadline)
            {
                Process[] p1 = Process.GetProcessesByName("GravityCore");
                Process[] p2 = Process.GetProcessesByName("窗口聚合助手");
                if ((p1 == null || p1.Length == 0) && (p2 == null || p2.Length == 0))
                    return;
                Thread.Sleep(150);
            }

            // Fallback: only terminate residual processes if no embedded windows are recorded
            bool hasEmbedded = false;
            try
            {
                string hsPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"WindowDockHub\hidden_state.json");
                if (File.Exists(hsPath))
                {
                    string txt = File.ReadAllText(hsPath, System.Text.Encoding.UTF8);
                    if (txt.IndexOf("\"EmbeddedEntries\":[{", StringComparison.Ordinal) >= 0)
                        hasEmbedded = true;
                }
            }
            catch { }

            if (!hasEmbedded)
            {
                ForceKillByName("GravityCore");
                ForceKillByName("窗口聚合助手");
                Thread.Sleep(400);
            }
        }

        private static void ForceKillByName(string procName)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(procName);
                for (int i = 0; i < procs.Length; i++)
                {
                    try { procs[i].Kill(); } catch { }
                }
            }
            catch { }
        }
    }

    internal static class ShortcutHelper
    {
        public static void Create(string lnkPath, string targetPath, string workDir, string description, string iconLocation)
        {
            string dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (sc != null)
            {
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetPath });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
                if (!string.IsNullOrEmpty(iconLocation))
                    st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconLocation });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
        }

        public static string ResolveTarget(string lnkPath)
        {
            try
            {
                if (!File.Exists(lnkPath)) return string.Empty;
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return string.Empty;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (sc != null)
                {
                    object target = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                    return target != null ? target.ToString() : string.Empty;
                }
            }
            catch { }
            return string.Empty;
        }
    }

    internal static class ResourceHelper
    {
        public static void ExtractWithOverwrite(string resourceName, string destPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                    throw new InvalidOperationException("缺少内嵌资源: " + resourceName);

                string dir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmpPath = destPath + ".new";
                using (FileStream fs = File.Create(tmpPath))
                {
                    s.CopyTo(fs);
                }

                CopyWithRetry(tmpPath, destPath);
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }

        public static void CopyWithRetry(string sourcePath, string destPath)
        {
            Exception lastErr = null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    File.Copy(sourcePath, destPath, true);
                    return;
                }
                catch (IOException ex)
                {
                    lastErr = ex;
                    Thread.Sleep(300);
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastErr = ex;
                    Thread.Sleep(300);
                }
            }
            if (lastErr != null) throw lastErr;
        }

        public static BitmapImage LoadPng(string resourceName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                MemoryStream ms = new MemoryStream();
                s.CopyTo(ms);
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
    }

    internal class ExistingInstallInfo
    {
        public bool Found;
        public string InstallDir = string.Empty;
        public string Version = string.Empty;
        public bool IsLegacy;
    }

    internal static class InstallEngine
    {
        public const string AppDisplayName = "引力核 (GravityCore)";
        public const string AppVersion = "1.0.1";
        public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GravityCore";
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValueName = "GravityCore";

        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\GravityCore");
            }
        }

        public static ExistingInstallInfo DetectExistingInstall()
        {
            ExistingInstallInfo info = new ExistingInstallInfo();

            // 1. Uninstall registry key
            try
            {
                using (RegistryKey unKey = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, false))
                {
                    if (unKey != null)
                    {
                        object loc = unKey.GetValue("InstallLocation");
                        object ver = unKey.GetValue("DisplayVersion");
                        string dir = loc != null ? loc.ToString() : string.Empty;
                        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        {
                            info.Found = true;
                            info.InstallDir = dir;
                            info.Version = ver != null ? ver.ToString() : ReadExeVersion(Path.Combine(dir, "GravityCore.exe"));
                            return info;
                        }
                    }
                }
            }
            catch { }

            // 2. Default install path
            string defDir = DefaultInstallDir;
            string defExe = Path.Combine(defDir, "GravityCore.exe");
            if (File.Exists(defExe))
            {
                info.Found = true;
                info.InstallDir = defDir;
                info.Version = ReadExeVersion(defExe);
                return info;
            }

            // 3. Desktop shortcut target (new or legacy)
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string[] lnks = new string[]
            {
                Path.Combine(desktopDir, "引力核.lnk")
            };
            for (int i = 0; i < lnks.Length; i++)
            {
                string target = ShortcutHelper.ResolveTarget(lnks[i]);
                if (!string.IsNullOrEmpty(target) && File.Exists(target))
                {
                    string name = Path.GetFileNameWithoutExtension(target);
                    bool isGc = string.Equals(name, "GravityCore", StringComparison.OrdinalIgnoreCase);
                    bool isOld = string.Equals(name, "窗口聚合助手", StringComparison.OrdinalIgnoreCase);
                    if (isGc || isOld)
                    {
                        info.Found = true;
                        info.InstallDir = Path.GetDirectoryName(target);
                        info.Version = ReadExeVersion(target);
                        info.IsLegacy = isOld;
                        return info;
                    }
                }
            }

            return info;
        }

        public static string ReadExeVersion(string exePath)
        {
            try
            {
                if (!File.Exists(exePath)) return string.Empty;
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrEmpty(fvi.FileVersion)) return fvi.FileVersion;
            }
            catch { }
            return string.Empty;
        }

        public static bool HasExistingBinariesInDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            return File.Exists(Path.Combine(dir, "GravityCore.exe")) ||
                   File.Exists(Path.Combine(dir, "窗口聚合助手.exe"));
        }

        public static void ExecuteInstall(
            string targetDir,
            bool overwriteExisting,
            bool makeDesktop,
            bool makeStartMenu,
            bool autoStart,
            Action<int, string> onProgress)
        {
            if (onProgress != null) onProgress(15, "正在安全退出旧版实例（保护已内嵌应用）…");
            Native.RequestGracefulExit();

            if (!Directory.Exists(targetDir))
                Directory.CreateDirectory(targetDir);

            if (onProgress != null) onProgress(42, overwriteExisting ? "正在覆盖升级引力核程序文件…" : "正在释放引力核程序文件…");

            string exePath = Path.Combine(targetDir, "GravityCore.exe");
            string wv2CorePath = Path.Combine(targetDir, "Microsoft.Web.WebView2.Core.dll");
            string wv2WpfPath = Path.Combine(targetDir, "Microsoft.Web.WebView2.Wpf.dll");
            string wv2LoaderPath = Path.Combine(targetDir, "WebView2Loader.dll");
            string oldExePath = Path.Combine(targetDir, "窗口聚合助手.exe");
            string icoPath = Path.Combine(targetDir, "app.ico");
            string uninstPath = Path.Combine(targetDir, "Uninstall.exe");

            ResourceHelper.ExtractWithOverwrite("GravityCore.exe", exePath);
            ResourceHelper.ExtractWithOverwrite("Microsoft.Web.WebView2.Core.dll", wv2CorePath);
            ResourceHelper.ExtractWithOverwrite("Microsoft.Web.WebView2.Wpf.dll", wv2WpfPath);
            ResourceHelper.ExtractWithOverwrite("WebView2Loader.dll", wv2LoaderPath);
            ResourceHelper.ExtractWithOverwrite("app.ico", icoPath);

            // Clean legacy binary in target directory if present
            if (File.Exists(oldExePath) && !string.Equals(Path.GetFullPath(oldExePath), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(oldExePath); } catch { }
            }

            string selfExe = Process.GetCurrentProcess().MainModule.FileName;
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstPath), StringComparison.OrdinalIgnoreCase))
            {
                ResourceHelper.CopyWithRetry(selfExe, uninstPath);
            }

            if (onProgress != null) onProgress(78, "正在更新快捷方式与注册卸载信息…");

            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            if (makeDesktop)
            {
                ShortcutHelper.Create(
                    Path.Combine(desktopDir, "引力核.lnk"),
                    exePath,
                    targetDir,
                    "引力核 (GravityCore) - 多应用原生窗口聚合工作台",
                    exePath + ",0");
            }

            if (makeStartMenu)
            {
                string smDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    @"Programs\引力核");
                ShortcutHelper.Create(
                    Path.Combine(smDir, "引力核.lnk"),
                    exePath,
                    targetDir,
                    "引力核 (GravityCore) - 多应用原生窗口聚合工作台",
                    exePath + ",0");
                ShortcutHelper.Create(
                    Path.Combine(smDir, "卸载引力核.lnk"),
                    uninstPath,
                    targetDir,
                    "卸载引力核 (GravityCore)",
                    icoPath);
            }

            using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (runKey != null)
                {
                    runKey.DeleteValue("WindowDockHub", false);
                    if (autoStart) runKey.SetValue(RunValueName, "\"" + exePath + "\"");
                    else runKey.DeleteValue(RunValueName, false);
                }
            }

            using (RegistryKey unKey = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
            {
                if (unKey != null)
                {
                    unKey.SetValue("DisplayName", AppDisplayName);
                    unKey.SetValue("DisplayVersion", AppVersion);
                    unKey.SetValue("Publisher", "GravityCore");
                    unKey.SetValue("DisplayIcon", exePath + ",0");
                    unKey.SetValue("InstallLocation", targetDir);
                    unKey.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                    unKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    unKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            if (onProgress != null) onProgress(100, "完成！原有应用与配置已完整保留。");
        }
    }

    public class InstallerWindow : Window
    {
        private TextBox _pathBox;
        private CheckBox _chkOverwrite;
        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkAutoStart;
        private CheckBox _chkLaunchNow;
        private Button _btnInstall;
        private Button _btnBrowse;
        private TextBlock _statusText;
        private ProgressBar _progress;
        private readonly ExistingInstallInfo _existing;

        public InstallerWindow()
        {
            _existing = InstallEngine.DetectExistingInstall();

            Title = "引力核 (GravityCore) 安装程序";
            Width = 530;
            Height = _existing.Found ? 492 : 458;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(20, 22, 28));
            Foreground = new SolidColorBrush(Color.FromRgb(242, 244, 248));
            FontFamily = new FontFamily("Microsoft YaHei UI");

            BitmapImage iconImg = ResourceHelper.LoadPng("icon.png");
            if (iconImg != null) Icon = iconImg;

            Grid root = new Grid();
            root.Margin = new Thickness(28, 22, 28, 20);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            StackPanel header = new StackPanel();
            header.Orientation = Orientation.Horizontal;
            header.Margin = new Thickness(0, 0, 0, _existing.Found ? 12 : 18);
            if (iconImg != null)
            {
                Image img = new Image();
                img.Source = iconImg;
                img.Width = 56;
                img.Height = 56;
                img.Margin = new Thickness(0, 0, 16, 0);
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                header.Children.Add(img);
            }
            StackPanel titleSp = new StackPanel();
            titleSp.VerticalAlignment = VerticalAlignment.Center;
            TextBlock t1 = new TextBlock();
            t1.Text = "引力核  GravityCore";
            t1.FontSize = 21;
            t1.FontWeight = FontWeights.Bold;
            t1.Foreground = Brushes.White;
            titleSp.Children.Add(t1);
            TextBlock t2 = new TextBlock();
            t2.Text = "版本 1.0.1  ·  适用于 Windows 10 / Windows 11 (x64)";
            t2.FontSize = 12;
            t2.Foreground = new SolidColorBrush(Color.FromRgb(168, 178, 198));
            t2.Margin = new Thickness(0, 4, 0, 0);
            titleSp.Children.Add(t2);
            header.Children.Add(titleSp);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Upgrade banner when existing version is detected
            if (_existing.Found)
            {
                Border badge = new Border();
                badge.Background = new SolidColorBrush(Color.FromArgb(46, 76, 139, 245));
                badge.BorderBrush = new SolidColorBrush(Color.FromArgb(120, 106, 160, 255));
                badge.BorderThickness = new Thickness(1);
                badge.CornerRadius = new CornerRadius(8);
                badge.Padding = new Thickness(12, 8, 12, 8);
                badge.Margin = new Thickness(0, 0, 0, 14);
                TextBlock badgeTxt = new TextBlock();
                string verStr = string.IsNullOrEmpty(_existing.Version) ? "旧版本" : ("v" + _existing.Version);
                badgeTxt.Text = "检测到已安装版本（" + verStr + "）· 将直接覆盖升级并保留全部应用与配置";
                badgeTxt.FontSize = 12;
                badgeTxt.Foreground = new SolidColorBrush(Color.FromRgb(190, 214, 255));
                badgeTxt.TextWrapping = TextWrapping.Wrap;
                badge.Child = badgeTxt;
                Grid.SetRow(badge, 1);
                root.Children.Add(badge);
            }

            // Install path
            StackPanel pathPanel = new StackPanel();
            pathPanel.Margin = new Thickness(0, 0, 0, 14);
            TextBlock pathLbl = new TextBlock();
            pathLbl.Text = "安装位置";
            pathLbl.FontSize = 12.5;
            pathLbl.Foreground = new SolidColorBrush(Color.FromRgb(196, 204, 220));
            pathLbl.Margin = new Thickness(0, 0, 0, 6);
            pathPanel.Children.Add(pathLbl);

            Grid pathGrid = new Grid();
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _pathBox = new TextBox();
            _pathBox.Text = (_existing.Found && !string.IsNullOrEmpty(_existing.InstallDir))
                ? _existing.InstallDir
                : InstallEngine.DefaultInstallDir;
            _pathBox.Height = 34;
            _pathBox.VerticalContentAlignment = VerticalAlignment.Center;
            _pathBox.Padding = new Thickness(10, 0, 10, 0);
            _pathBox.FontSize = 12.5;
            _pathBox.Background = new SolidColorBrush(Color.FromRgb(32, 36, 46));
            _pathBox.Foreground = Brushes.White;
            _pathBox.BorderBrush = new SolidColorBrush(Color.FromRgb(64, 72, 92));
            _pathBox.BorderThickness = new Thickness(1);
            Grid.SetColumn(_pathBox, 0);
            pathGrid.Children.Add(_pathBox);

            _btnBrowse = new Button();
            _btnBrowse.Content = "浏览…";
            _btnBrowse.Width = 76;
            _btnBrowse.Height = 34;
            _btnBrowse.Margin = new Thickness(8, 0, 0, 0);
            _btnBrowse.Cursor = Cursors.Hand;
            _btnBrowse.Background = new SolidColorBrush(Color.FromRgb(44, 50, 64));
            _btnBrowse.Foreground = Brushes.White;
            _btnBrowse.BorderBrush = new SolidColorBrush(Color.FromRgb(70, 79, 100));
            _btnBrowse.BorderThickness = new Thickness(1);
            _btnBrowse.Click += OnBrowseClick;
            Grid.SetColumn(_btnBrowse, 1);
            pathGrid.Children.Add(_btnBrowse);

            pathPanel.Children.Add(pathGrid);
            Grid.SetRow(pathPanel, 2);
            root.Children.Add(pathPanel);

            // Options
            Border optBox = new Border();
            optBox.Background = new SolidColorBrush(Color.FromRgb(27, 30, 38));
            optBox.BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 68));
            optBox.BorderThickness = new Thickness(1);
            optBox.CornerRadius = new CornerRadius(10);
            optBox.Padding = new Thickness(16, 10, 16, 10);
            StackPanel opts = new StackPanel();
            _chkOverwrite = MakeCheck("覆盖旧版本（自动安全退出旧版、替换程序并保留配置）", true);
            _chkDesktop = MakeCheck("创建桌面快捷方式（引力核）", true);
            _chkStartMenu = MakeCheck("创建开始菜单快捷方式", true);
            _chkAutoStart = MakeCheck("登录 Windows 时自动启动引力核", false);
            _chkLaunchNow = MakeCheck("安装完成后立即启动引力核", true);
            opts.Children.Add(_chkOverwrite);
            opts.Children.Add(_chkDesktop);
            opts.Children.Add(_chkStartMenu);
            opts.Children.Add(_chkAutoStart);
            opts.Children.Add(_chkLaunchNow);
            optBox.Child = opts;
            Grid.SetRow(optBox, 3);
            root.Children.Add(optBox);

            // Status / progress
            StackPanel statusSp = new StackPanel();
            statusSp.VerticalAlignment = VerticalAlignment.Bottom;
            statusSp.Margin = new Thickness(0, 12, 0, 12);
            _statusText = new TextBlock();
            _statusText.Text = _existing.Found
                ? "准备就绪，点击「覆盖升级」即可平滑更新至新版。"
                : "准备就绪，点击「立即安装」开始部署。";
            _statusText.FontSize = 12;
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(164, 174, 194));
            _statusText.Margin = new Thickness(0, 0, 0, 6);
            statusSp.Children.Add(_statusText);

            _progress = new ProgressBar();
            _progress.Height = 6;
            _progress.Minimum = 0;
            _progress.Maximum = 100;
            _progress.Value = 0;
            _progress.Background = new SolidColorBrush(Color.FromRgb(38, 43, 54));
            _progress.Foreground = new SolidColorBrush(Color.FromRgb(106, 160, 255));
            _progress.BorderThickness = new Thickness(0);
            statusSp.Children.Add(_progress);
            Grid.SetRow(statusSp, 4);
            root.Children.Add(statusSp);

            // Action buttons
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;

            Button btnCancel = new Button();
            btnCancel.Content = "取消";
            btnCancel.Width = 88;
            btnCancel.Height = 36;
            btnCancel.Margin = new Thickness(0, 0, 10, 0);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Background = new SolidColorBrush(Color.FromRgb(42, 46, 58));
            btnCancel.Foreground = new SolidColorBrush(Color.FromRgb(220, 224, 232));
            btnCancel.BorderThickness = new Thickness(0);
            btnCancel.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            btns.Children.Add(btnCancel);

            _btnInstall = new Button();
            _btnInstall.Content = _existing.Found ? "覆盖升级" : "立即安装";
            _btnInstall.Width = 124;
            _btnInstall.Height = 36;
            _btnInstall.Cursor = Cursors.Hand;
            _btnInstall.FontWeight = FontWeights.SemiBold;
            _btnInstall.Background = new SolidColorBrush(Color.FromRgb(76, 139, 245));
            _btnInstall.Foreground = Brushes.White;
            _btnInstall.BorderThickness = new Thickness(0);
            _btnInstall.Click += OnInstallClick;
            btns.Children.Add(_btnInstall);

            Grid.SetRow(btns, 5);
            root.Children.Add(btns);

            Content = root;
        }

        private CheckBox MakeCheck(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Content = text;
            cb.IsChecked = isChecked;
            cb.Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 242));
            cb.FontSize = 12.5;
            cb.Margin = new Thickness(0, 4, 0, 4);
            cb.Cursor = Cursors.Hand;
            return cb;
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "请选择引力核 (GravityCore) 安装目录";
                dlg.SelectedPath = _pathBox.Text;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string selected = dlg.SelectedPath;
                    if (!InstallEngine.HasExistingBinariesInDir(selected) &&
                        !selected.EndsWith("GravityCore", StringComparison.OrdinalIgnoreCase))
                    {
                        selected = Path.Combine(selected, "GravityCore");
                    }
                    _pathBox.Text = selected;
                }
            }
        }

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            string targetDir = (_pathBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(targetDir))
            {
                MessageBox.Show("请选择有效的安装目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool overwrite = _chkOverwrite.IsChecked == true;
            if (!overwrite && InstallEngine.HasExistingBinariesInDir(targetDir))
            {
                MessageBox.Show(
                    "目标目录已存在旧版本程序文件。\n请勾选「覆盖旧版本」或选择其他空目录进行安装。",
                    "目录已存在旧版本",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            bool makeDesktop = _chkDesktop.IsChecked == true;
            bool makeStartMenu = _chkStartMenu.IsChecked == true;
            bool autoStart = _chkAutoStart.IsChecked == true;
            bool launchNow = _chkLaunchNow.IsChecked == true;

            _btnInstall.IsEnabled = false;
            _btnBrowse.IsEnabled = false;
            _pathBox.IsEnabled = false;
            _chkOverwrite.IsEnabled = false;

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    InstallEngine.ExecuteInstall(
                        targetDir,
                        overwrite,
                        makeDesktop,
                        makeStartMenu,
                        autoStart,
                        delegate(int pct, string msg)
                        {
                            Dispatcher.Invoke(new Action(delegate()
                            {
                                _progress.Value = pct;
                                _statusText.Text = msg;
                            }));
                        });

                    Dispatcher.Invoke(new Action(delegate()
                    {
                        string exePath = Path.Combine(targetDir, "GravityCore.exe");
                        if (launchNow)
                        {
                            try
                            {
                                ProcessStartInfo psi = new ProcessStartInfo();
                                psi.FileName = exePath;
                                psi.WorkingDirectory = targetDir;
                                psi.UseShellExecute = true;
                                Process.Start(psi);
                            }
                            catch { }
                        }
                        else
                        {
                            MessageBox.Show(
                                overwrite ? "引力核 (GravityCore) 已完成覆盖升级，原有应用与配置已保留！" : "引力核 (GravityCore) 已成功安装！",
                                "完成",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                        }
                        Close();
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(new Action(delegate()
                    {
                        _btnInstall.IsEnabled = true;
                        _btnBrowse.IsEnabled = true;
                        _pathBox.IsEnabled = true;
                        _chkOverwrite.IsEnabled = true;
                        _statusText.Text = "安装失败：" + ex.Message;
                        MessageBox.Show("安装过程中发生错误：\n" + ex.Message, "安装失败", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    RunUninstall();
                    return;
                }
                if (string.Equals(args[0], "--upgrade", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[0], "--silent", StringComparison.OrdinalIgnoreCase))
                {
                    ExistingInstallInfo info = InstallEngine.DetectExistingInstall();
                    string dir = (info.Found && !string.IsNullOrEmpty(info.InstallDir))
                        ? info.InstallDir
                        : InstallEngine.DefaultInstallDir;
                    InstallEngine.ExecuteInstall(dir, true, true, true, false, null);
                    return;
                }
            }

            // Windows 10 / 11 check (Major >= 10)
            try
            {
                using (RegistryKey cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (cv != null)
                    {
                        object majorObj = cv.GetValue("CurrentMajorVersionNumber");
                        if (majorObj is int && (int)majorObj < 10)
                        {
                            MessageBox.Show("本安装包仅支持 Windows 10 / Windows 11 系统。", "系统不兼容", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }
                }
            }
            catch { }

            Application app = new Application();
            app.Run(new InstallerWindow());
        }

        private static void RunUninstall()
        {
            MessageBoxResult res = MessageBox.Show(
                "确定要卸载「引力核 (GravityCore)」吗？\n（已内嵌的应用窗口会先安全弹出并保留运行）",
                "卸载 引力核",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;

            Native.RequestGracefulExit();

            string installDir = string.Empty;
            try
            {
                using (RegistryKey unKey = Registry.CurrentUser.OpenSubKey(InstallEngine.UninstallKeyPath, false))
                {
                    if (unKey != null)
                    {
                        object loc = unKey.GetValue("InstallLocation");
                        if (loc != null) installDir = loc.ToString();
                    }
                }
            }
            catch { }

            try
            {
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "引力核.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);
            }
            catch { }

            try
            {
                string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), @"Programs\引力核");
                if (Directory.Exists(smDir)) Directory.Delete(smDir, true);
            }
            catch { }

            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(InstallEngine.RunKeyPath, true))
                {
                    if (runKey != null)
                    {
                        runKey.DeleteValue(InstallEngine.RunValueName, false);
                        runKey.DeleteValue("WindowDockHub", false);
                    }
                }
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(InstallEngine.UninstallKeyPath, false);
            }
            catch { }

            if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/C timeout /t 2 /nobreak >nul & rmdir /s /q \"" + installDir + "\"";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.CreateNoWindow = true;
                    Process.Start(psi);
                }
                catch { }
            }

            MessageBox.Show("引力核 (GravityCore) 已卸载完成。", "卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
