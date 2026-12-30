// GravityCore v1.4.2 Setup - Copyright (c) 2026 ClariS
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("引力核 (GravityCore) 安装程序")]
[assembly: AssemblyDescription("引力核 (GravityCore) Windows 10/11 安装、覆盖升级与卸载程序")]
[assembly: AssemblyCompany("ClariS")]
[assembly: AssemblyProduct("引力核 (GravityCore)")]
[assembly: AssemblyCopyright("Copyright (C) 2026 ClariS")]
[assembly: AssemblyTrademark("ClariS")]
[assembly: AssemblyVersion("1.4.2.0")]
[assembly: AssemblyFileVersion("1.4.2.0")]
[assembly: AssemblyInformationalVersion("1.4.2")]

namespace GravityCoreSetup
{
    internal static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        public static bool HasRunningInstances()
        {
            try
            {
                Process[] p1 = Process.GetProcessesByName("GravityCore");
                if (p1 != null && p1.Length > 0) return true;
                Process[] p2 = Process.GetProcessesByName("窗口聚合助手");
                if (p2 != null && p2.Length > 0) return true;
            }
            catch { }
            return false;
        }

        public static bool BroadcastGracefulExitAndWait(int timeoutMs)
        {
            try
            {
                uint exitMsg = RegisterWindowMessage("WM_WINDOWDOCKHUB_GRACEFUL_EXIT_V1");
                if (exitMsg != 0)
                    PostMessage(HWND_BROADCAST, exitMsg, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (!HasRunningInstances())
                    return true;
                Thread.Sleep(150);
            }
            return !HasRunningInstances();
        }

        public static void ForceKillAllInstances()
        {
            ForceKillByName("GravityCore");
            ForceKillByName("窗口聚合助手");
            Thread.Sleep(450);
        }

        public static void RequestGracefulExit()
        {
            if (BroadcastGracefulExitAndWait(6000))
                return;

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
                ForceKillAllInstances();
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

        public static bool PointsToGravityCore(string lnkPath)
        {
            string target = ResolveTarget(lnkPath);
            if (string.IsNullOrEmpty(target)) return false;
            string name = Path.GetFileNameWithoutExtension(target);
            return string.Equals(name, "GravityCore", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "窗口聚合助手", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class ResourceHelper
    {
        public static void ExtractWithOverwrite(string resourceName, string destPath, bool isEnglish)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                {
                    string msg = isEnglish
                        ? ("Missing embedded resource: " + resourceName)
                        : ("缺少内嵌资源：" + resourceName);
                    throw new InvalidOperationException(msg);
                }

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

        public static void ExtractGZipWithOverwrite(string resourceName, string destPath, bool isEnglish)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                {
                    string msg = isEnglish
                        ? ("Missing embedded resource: " + resourceName)
                        : ("缺少内嵌资源：" + resourceName);
                    throw new InvalidOperationException(msg);
                }

                string dir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmpPath = destPath + ".new";
                using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
                using (FileStream fs = File.Create(tmpPath))
                {
                    gz.CopyTo(fs);
                }

                CopyWithRetry(tmpPath, destPath);
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }

        public static void CopyWithRetry(string sourcePath, string destPath)
        {
            Exception lastErr = null;
            for (int attempt = 0; attempt < 15; attempt++)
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
        public const string AppVersion = "1.4.2";
        public const string PublisherName = "ClariS";
        public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GravityCore";
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValueName = "GravityCore";

        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GravityCore");
            }
        }

        public static string LegacyDefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\GravityCore");
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (runKey != null)
                    {
                        object v1 = runKey.GetValue(RunValueName);
                        if (v1 != null && !string.IsNullOrEmpty(v1.ToString())) return true;
                        object v2 = runKey.GetValue("WindowDockHub");
                        if (v2 != null && !string.IsNullOrEmpty(v2.ToString())) return true;
                    }
                }
            }
            catch { }
            return false;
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

            // 2. Historical default path (%LOCALAPPDATA%\Programs\GravityCore)
            string legacyDir = LegacyDefaultInstallDir;
            string legacyExe = Path.Combine(legacyDir, "GravityCore.exe");
            if (File.Exists(legacyExe))
            {
                info.Found = true;
                info.InstallDir = legacyDir;
                info.Version = ReadExeVersion(legacyExe);
                return info;
            }

            // 3. New default path (%LOCALAPPDATA%\GravityCore)
            string defDir = DefaultInstallDir;
            string defExe = Path.Combine(defDir, "GravityCore.exe");
            if (File.Exists(defExe))
            {
                info.Found = true;
                info.InstallDir = defDir;
                info.Version = ReadExeVersion(defExe);
                return info;
            }

            // 4. Desktop shortcut target (new or legacy)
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

        public static bool ValidateAndProbeInstallDir(string rawPath, bool isEnglish, out string normalizedPath, out string errorMsg)
        {
            normalizedPath = string.Empty;
            errorMsg = string.Empty;

            string trimmed = (rawPath ?? string.Empty).Trim().Trim('"');
            if (string.IsNullOrEmpty(trimmed))
            {
                errorMsg = isEnglish
                    ? "Please select a valid installation directory."
                    : "请选择有效的安装目录。";
                return false;
            }

            if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                errorMsg = isEnglish
                    ? "The installation path contains invalid characters."
                    : "安装路径包含非法字符，请重新选择。";
                return false;
            }

            if (!Path.IsPathRooted(trimmed))
            {
                errorMsg = isEnglish
                    ? "Please enter an absolute path (for example, C:\\Users\\...\\GravityCore)."
                    : "请输入完整的绝对路径（例如 D:\\Apps\\GravityCore）。";
                return false;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(trimmed);
            }
            catch
            {
                errorMsg = isEnglish
                    ? "The specified installation path is invalid."
                    : "输入的安装路径格式不正确。";
                return false;
            }

            string root;
            try
            {
                root = Path.GetPathRoot(fullPath);
            }
            catch
            {
                root = string.Empty;
            }
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                errorMsg = isEnglish
                    ? "The selected drive or root path does not exist or is not accessible."
                    : "所选磁盘或根目录不存在，无法写入。";
                return false;
            }

            // Probe write permission on target directory or nearest existing parent directory
            string probeDir = fullPath;
            while (!string.IsNullOrEmpty(probeDir) && !Directory.Exists(probeDir))
            {
                DirectoryInfo parent = Directory.GetParent(probeDir);
                probeDir = parent != null ? parent.FullName : string.Empty;
            }
            if (string.IsNullOrEmpty(probeDir) || !Directory.Exists(probeDir))
            {
                errorMsg = isEnglish
                    ? "Cannot access the parent directory for the selected path."
                    : "无法访问所选路径的上级目录，请更换位置。";
                return false;
            }

            string probeFile = Path.Combine(probeDir, ".gc_perm_test_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream fs = new FileStream(probeFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(probeFile);
            }
            catch (UnauthorizedAccessException)
            {
                errorMsg = isEnglish
                    ? "No write permission for the selected directory. Choose another folder or run the installer as administrator."
                    : "当前目录没有写入权限，请更换有权限的文件夹或以管理员身份运行安装程序。";
                return false;
            }
            catch (SecurityException)
            {
                errorMsg = isEnglish
                    ? "Security policy denied write access to this directory. Choose another folder or run as administrator."
                    : "系统安全策略拒绝写入该目录，请更换文件夹或以管理员身份运行。";
                return false;
            }
            catch (IOException ex)
            {
                errorMsg = isEnglish
                    ? ("Cannot write to the selected directory: " + ex.Message)
                    : ("无法写入所选目录：" + ex.Message);
                return false;
            }
            finally
            {
                try { if (File.Exists(probeFile)) File.Delete(probeFile); } catch { }
            }

            normalizedPath = fullPath;
            return true;
        }

        public static bool IsDirectoryNonEmpty(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string[] entries = Directory.GetFileSystemEntries(dir);
                return entries != null && entries.Length > 0;
            }
            catch
            {
                return false;
            }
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
            bool isEnglish,
            bool handleExitInEngine,
            Action<int, string> onProgress)
        {
            if (handleExitInEngine)
            {
                if (onProgress != null)
                    onProgress(15, isEnglish
                        ? "Safely closing existing instance (preserving embedded apps)..."
                        : "正在安全退出旧版实例（保护已内嵌应用）…");
                Native.RequestGracefulExit();
            }
            else
            {
                if (onProgress != null)
                    onProgress(20, isEnglish
                        ? "Preparing installation directory..."
                        : "正在准备安装目录…");
            }

            if (!Directory.Exists(targetDir))
                Directory.CreateDirectory(targetDir);

            if (onProgress != null)
                onProgress(42, isEnglish
                    ? (overwriteExisting ? "Overwriting GravityCore v1.4.2 binaries..." : "Extracting GravityCore v1.4.2 files...")
                    : (overwriteExisting ? "正在覆盖升级引力核 v1.4.2 程序文件…" : "正在释放引力核 v1.4.2 程序文件…"));

            string exePath = Path.Combine(targetDir, "GravityCore.exe");
            string wv2CorePath = Path.Combine(targetDir, "Microsoft.Web.WebView2.Core.dll");
            string wv2WpfPath = Path.Combine(targetDir, "Microsoft.Web.WebView2.Wpf.dll");
            string wv2LoaderPath = Path.Combine(targetDir, "WebView2Loader.dll");
            string oldExePath = Path.Combine(targetDir, "窗口聚合助手.exe");
            string icoPath = Path.Combine(targetDir, "app.ico");
            string uninstPath = Path.Combine(targetDir, "Uninstall.exe");

            // Overwrite binaries only; never touch %APPDATA%\WindowDockHub or any user *.json config files
            ResourceHelper.ExtractWithOverwrite("GravityCore.exe", exePath, isEnglish);
            ResourceHelper.ExtractWithOverwrite("Microsoft.Web.WebView2.Core.dll", wv2CorePath, isEnglish);
            ResourceHelper.ExtractWithOverwrite("Microsoft.Web.WebView2.Wpf.dll", wv2WpfPath, isEnglish);
            ResourceHelper.ExtractWithOverwrite("WebView2Loader.dll", wv2LoaderPath, isEnglish);
            ResourceHelper.ExtractWithOverwrite("app.ico", icoPath, isEnglish);

            string fontsDir = Path.Combine(targetDir, "Fonts");
            if (!Directory.Exists(fontsDir)) Directory.CreateDirectory(fontsDir);
            string legacyScreenFont = Path.Combine(fontsDir, "LXGWWenKaiScreen.ttf");
            try { if (File.Exists(legacyScreenFont)) File.Delete(legacyScreenFont); } catch { }
            ResourceHelper.ExtractGZipWithOverwrite("LXGWWenKaiLite-Regular.ttf.gz", Path.Combine(fontsDir, "LXGWWenKaiLite-Regular.ttf"), isEnglish);
            ResourceHelper.ExtractGZipWithOverwrite("LXGWWenKaiLite-Medium.ttf.gz", Path.Combine(fontsDir, "LXGWWenKaiLite-Medium.ttf"), isEnglish);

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

            if (onProgress != null)
                onProgress(78, isEnglish
                    ? "Updating shortcuts and uninstall registry..."
                    : "正在更新快捷方式与注册卸载信息…");

            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string desktopLnk = Path.Combine(desktopDir, "引力核.lnk");
            string desc = isEnglish
                ? "GravityCore - Multi-App Native Window Workspace"
                : "引力核 (GravityCore) - 多应用原生窗口聚合工作台";

            if (makeDesktop || ShortcutHelper.PointsToGravityCore(desktopLnk))
            {
                ShortcutHelper.Create(desktopLnk, exePath, targetDir, desc, exePath + ",0");
            }

            string smDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                @"Programs\引力核");
            string smAppLnk = Path.Combine(smDir, "引力核.lnk");
            string smUninstLnk = Path.Combine(smDir, "卸载引力核.lnk");
            if (makeStartMenu || ShortcutHelper.PointsToGravityCore(smAppLnk))
            {
                ShortcutHelper.Create(smAppLnk, exePath, targetDir, desc, exePath + ",0");
                ShortcutHelper.Create(
                    smUninstLnk,
                    uninstPath,
                    targetDir,
                    isEnglish ? "Uninstall GravityCore" : "卸载引力核 (GravityCore)",
                    icoPath);
            }

            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath))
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
                    unKey.SetValue("Publisher", PublisherName);
                    unKey.SetValue("DisplayIcon", exePath + ",0");
                    unKey.SetValue("InstallLocation", targetDir);
                    unKey.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                    unKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    unKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            if (onProgress != null)
                onProgress(100, isEnglish
                    ? "Done! Your apps, presets, and config have been preserved."
                    : "完成！原有应用、分屏预设与配置已完整保留。");
        }
    }

    internal static class UiHelpers
    {
        private static BitmapImage _cachedIcon;
        private static FontFamily _cachedFont;

        public static FontFamily GetAppFontFamily()
        {
            if (_cachedFont != null) return _cachedFont;
            const string fallback = "LXGW WenKai Lite, LXGW WenKai Screen, LXGW WenKai, Microsoft YaHei UI, Segoe UI";
            try
            {
                string fontsDir = null;
                try
                {
                    ExistingInstallInfo info = InstallEngine.DetectExistingInstall();
                    if (info != null && !string.IsNullOrEmpty(info.InstallDir))
                    {
                        string existingFontsDir = Path.Combine(info.InstallDir, "Fonts");
                        string existingReg = Path.Combine(existingFontsDir, "LXGWWenKaiLite-Regular.ttf");
                        string existingMed = Path.Combine(existingFontsDir, "LXGWWenKaiLite-Medium.ttf");
                        if (File.Exists(existingReg) && new FileInfo(existingReg).Length > 8388608 &&
                            File.Exists(existingMed) && new FileInfo(existingMed).Length > 8388608)
                        {
                            fontsDir = existingFontsDir;
                        }
                    }
                }
                catch { }

                if (string.IsNullOrEmpty(fontsDir))
                {
                    string tempFontsDir = Path.Combine(Path.GetTempPath(), "GravityCoreSetupFonts");
                    if (!Directory.Exists(tempFontsDir)) Directory.CreateDirectory(tempFontsDir);
                    string tempReg = Path.Combine(tempFontsDir, "LXGWWenKaiLite-Regular.ttf");
                    string tempMed = Path.Combine(tempFontsDir, "LXGWWenKaiLite-Medium.ttf");
                    if (!File.Exists(tempReg) || new FileInfo(tempReg).Length <= 8388608)
                        ResourceHelper.ExtractGZipWithOverwrite("LXGWWenKaiLite-Regular.ttf.gz", tempReg, false);
                    if (!File.Exists(tempMed) || new FileInfo(tempMed).Length <= 8388608)
                        ResourceHelper.ExtractGZipWithOverwrite("LXGWWenKaiLite-Medium.ttf.gz", tempMed, false);
                    if (File.Exists(tempReg) || File.Exists(tempMed)) fontsDir = tempFontsDir;
                }

                if (!string.IsNullOrEmpty(fontsDir))
                {
                    string dirWithSlash = fontsDir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    Uri dirUri = new Uri(dirWithSlash, UriKind.Absolute);
                    string detected = null;
                    foreach (FontFamily ff in Fonts.GetFontFamilies(dirUri))
                    {
                        string src = ff.Source ?? string.Empty;
                        int hashIdx = src.IndexOf('#');
                        string cand = (hashIdx >= 0 && hashIdx + 1 < src.Length) ? src.Substring(hashIdx + 1) : src;
                        if (!string.IsNullOrWhiteSpace(cand))
                        {
                            string trimmed = cand.Trim();
                            if (trimmed.IndexOf("WenKai Lite", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                detected = trimmed;
                                break;
                            }
                            if (detected == null) detected = trimmed;
                        }
                    }
                    if (string.IsNullOrEmpty(detected)) detected = "LXGW WenKai Lite";
                    _cachedFont = new FontFamily(dirUri, "./#" + detected + ", " + fallback);
                    return _cachedFont;
                }
            }
            catch { }

            _cachedFont = new FontFamily(fallback);
            return _cachedFont;
        }

        public static BitmapImage GetAppIcon()
        {
            if (_cachedIcon == null)
            {
                try { _cachedIcon = ResourceHelper.LoadPng("icon.png"); }
                catch { }
            }
            return _cachedIcon;
        }

        public static SolidColorBrush Hex(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush HexA(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public static ControlTemplate BuildRoundedButtonTemplate(
            double cornerRadius,
            Brush normalBg,
            Brush hoverBg,
            Brush pressedBg,
            Brush disabledBg,
            Brush normalBorder,
            Brush hoverBorder,
            double borderThickness)
        {
            return BuildRoundedButtonTemplate(
                cornerRadius,
                normalBg,
                hoverBg,
                pressedBg,
                disabledBg,
                normalBorder,
                hoverBorder,
                null,
                borderThickness);
        }

        public static ControlTemplate BuildRoundedButtonTemplate(
            double cornerRadius,
            Brush normalBg,
            Brush hoverBg,
            Brush pressedBg,
            Brush disabledBg,
            Brush normalBorder,
            Brush hoverBorder,
            Brush hoverFg,
            double borderThickness)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            bd.SetValue(Border.BackgroundProperty, normalBg);
            bd.SetValue(Border.BorderBrushProperty, normalBorder != null ? normalBorder : Brushes.Transparent);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(borderThickness));
            bd.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            if (hoverBorder != null)
                hover.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "bd"));
            if (hoverFg != null)
                hover.Setters.Add(new Setter(Control.ForegroundProperty, hoverFg));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger();
            pressed.Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty;
            pressed.Value = true;
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, pressedBg, "bd"));
            if (hoverBorder != null)
                pressed.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "bd"));
            if (hoverFg != null)
                pressed.Setters.Add(new Setter(Control.ForegroundProperty, hoverFg));
            tpl.Triggers.Add(pressed);

            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(Border.BackgroundProperty, disabledBg, "bd"));
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48, "bd"));
            tpl.Triggers.Add(disabled);

            return tpl;
        }

        public static ControlTemplate BuildDarkTextBoxTemplate(double cornerRadius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(TextBox));

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            bd.SetValue(Border.BackgroundProperty, Hex("#161A24"));
            bd.SetValue(Border.BorderBrushProperty, Hex("#2A3040"));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.Name = "PART_ContentHost";
            sv.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));
            sv.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(sv);

            tpl.VisualTree = bd;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#3C465D"), "bd"));
            tpl.Triggers.Add(hover);

            Trigger focus = new Trigger();
            focus.Property = UIElement.IsKeyboardFocusedProperty;
            focus.Value = true;
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#3B82F6"), "bd"));
            focus.Setters.Add(new Setter(Border.BackgroundProperty, Hex("#181D28"), "bd"));
            tpl.Triggers.Add(focus);

            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "bd"));
            tpl.Triggers.Add(disabled);

            return tpl;
        }

        public static ControlTemplate BuildDarkCheckBoxTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(CheckBox));

            FrameworkElementFactory row = new FrameworkElementFactory(typeof(Grid));
            row.Name = "row";
            row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            row.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            row.SetValue(FrameworkElement.MinHeightProperty, 30.0);

            FrameworkElementFactory colBox = new FrameworkElementFactory(typeof(ColumnDefinition));
            colBox.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            FrameworkElementFactory colTxt = new FrameworkElementFactory(typeof(ColumnDefinition));
            colTxt.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            row.AppendChild(colBox);
            row.AppendChild(colTxt);

            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.Name = "box";
            box.SetValue(Grid.ColumnProperty, 0);
            box.SetValue(FrameworkElement.WidthProperty, 17.0);
            box.SetValue(FrameworkElement.HeightProperty, 17.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4.5));
            box.SetValue(Border.BackgroundProperty, Hex("#1B202C"));
            box.SetValue(Border.BorderBrushProperty, Hex("#353E52"));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            check.Name = "check";
            check.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 3.2,8.4 L 6.6,11.8 L 13.0,4.6"));
            check.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Brushes.White);
            check.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.9);
            check.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            check.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            check.SetValue(System.Windows.Shapes.Shape.StrokeLineJoinProperty, PenLineJoin.Round);
            check.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(check);

            row.AppendChild(box);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.Name = "label";
            cp.SetValue(Grid.ColumnProperty, 1);
            cp.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            row.AppendChild(cp);

            tpl.VisualTree = row;

            Trigger checkedTrig = new Trigger();
            checkedTrig.Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty;
            checkedTrig.Value = true;
            checkedTrig.Setters.Add(new Setter(Border.BackgroundProperty, Hex("#3B82F6"), "box"));
            checkedTrig.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#3B82F6"), "box"));
            checkedTrig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "check"));
            tpl.Triggers.Add(checkedTrig);

            MultiTrigger hoverUnchecked = new MultiTrigger();
            hoverUnchecked.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            hoverUnchecked.Conditions.Add(new Condition(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false));
            hoverUnchecked.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#4D5975"), "box"));
            hoverUnchecked.Setters.Add(new Setter(Border.BackgroundProperty, Hex("#232A3A"), "box"));
            tpl.Triggers.Add(hoverUnchecked);

            MultiTrigger hoverChecked = new MultiTrigger();
            hoverChecked.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            hoverChecked.Conditions.Add(new Condition(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true));
            hoverChecked.Setters.Add(new Setter(Border.BackgroundProperty, Hex("#4F90F8"), "box"));
            hoverChecked.Setters.Add(new Setter(Border.BorderBrushProperty, Hex("#4F90F8"), "box"));
            tpl.Triggers.Add(hoverChecked);

            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "row"));
            tpl.Triggers.Add(disabled);

            return tpl;
        }

        public static ControlTemplate BuildRoundedProgressBarTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(ProgressBar));

            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));
            root.SetValue(UIElement.ClipToBoundsProperty, true);

            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "PART_Track";
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            track.SetValue(Border.BackgroundProperty, Hex("#1F2430"));
            track.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);
            root.AppendChild(track);

            LinearGradientBrush fill = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#3B82F6"),
                (Color)ColorConverter.ConvertFromString("#60A5FA"),
                new Point(0, 0),
                new Point(1, 0));
            fill.Freeze();

            FrameworkElementFactory ind = new FrameworkElementFactory(typeof(Border));
            ind.Name = "PART_Indicator";
            ind.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            ind.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            ind.SetValue(Border.BackgroundProperty, fill);
            ind.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);
            root.AppendChild(ind);

            tpl.VisualTree = root;
            return tpl;
        }

        public static UIElement BuildDialogIconBadge(MessageBoxImage icon)
        {
            string colorHex = "#3B82F6";
            byte bgR = 59, bgG = 130, bgB = 246;
            string glyph = "i";

            if (icon == MessageBoxImage.Warning || icon == MessageBoxImage.Exclamation)
            {
                colorHex = "#F59E0B";
                bgR = 245; bgG = 158; bgB = 11;
                glyph = "!";
            }
            else if (icon == MessageBoxImage.Error || icon == MessageBoxImage.Hand || icon == MessageBoxImage.Stop)
            {
                colorHex = "#EF4444";
                bgR = 239; bgG = 68; bgB = 68;
                glyph = "×";
            }
            else if (icon == MessageBoxImage.Question)
            {
                colorHex = "#60A5FA";
                bgR = 96; bgG = 165; bgB = 250;
                glyph = "?";
            }

            Grid g = new Grid();
            g.Width = 28;
            g.Height = 28;
            g.VerticalAlignment = VerticalAlignment.Top;
            g.Margin = new Thickness(0, 1, 14, 0);

            System.Windows.Shapes.Ellipse ring = new System.Windows.Shapes.Ellipse();
            ring.Fill = HexA(36, bgR, bgG, bgB);
            ring.Stroke = HexA(110, bgR, bgG, bgB);
            ring.StrokeThickness = 1;
            g.Children.Add(ring);

            TextBlock tb = new TextBlock();
            tb.Text = glyph;
            tb.FontSize = glyph == "×" ? 18 : 16.5;
            tb.FontWeight = FontWeights.Medium;
            tb.Foreground = Hex(colorHex);
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.Margin = new Thickness(0, glyph == "×" ? -1.5 : -0.5, 0, 0);
            g.Children.Add(tb);

            return g;
        }
    }

    internal class DarkDialog : Window
    {
        public MessageBoxResult Result { get; private set; }

        private DarkDialog(
            string message,
            string title,
            MessageBoxButton buttons,
            MessageBoxImage icon,
            bool isEnglish)
        {
            Result = (buttons == MessageBoxButton.YesNo) ? MessageBoxResult.No : MessageBoxResult.Cancel;

            Title = title ?? string.Empty;
            Width = 476;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            FontFamily = UiHelpers.GetAppFontFamily();
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BitmapImage appIcon = UiHelpers.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            Border shell = new Border();
            shell.Margin = new Thickness(14);
            shell.CornerRadius = new CornerRadius(12);
            shell.Background = UiHelpers.Hex("#0F1117");
            shell.BorderBrush = UiHelpers.Hex("#242B3A");
            shell.BorderThickness = new Thickness(1);
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 20;
            shadow.ShadowDepth = 6;
            shadow.Opacity = 0.55;
            shadow.Direction = 270;
            shell.Effect = shadow;

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Draggable header bar
            Border titleBar = new Border();
            titleBar.Background = Brushes.Transparent;
            titleBar.CornerRadius = new CornerRadius(12, 12, 0, 0);
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            DockPanel titleDock = new DockPanel();
            titleDock.Margin = new Thickness(14, 0, 8, 0);
            titleDock.LastChildFill = true;

            Button btnClose = new Button();
            btnClose.Content = "×";
            btnClose.Width = 28;
            btnClose.Height = 24;
            btnClose.FontSize = 16;
            btnClose.Foreground = UiHelpers.Hex("#8A94A8");
            btnClose.Cursor = Cursors.Hand;
            btnClose.VerticalAlignment = VerticalAlignment.Center;
            btnClose.Template = UiHelpers.BuildRoundedButtonTemplate(
                6,
                Brushes.Transparent,
                UiHelpers.Hex("#DC2626"),
                UiHelpers.Hex("#B91C1C"),
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.White,
                0);
            btnClose.Click += delegate(object s, RoutedEventArgs e)
            {
                Result = (buttons == MessageBoxButton.OK) ? MessageBoxResult.OK :
                         (buttons == MessageBoxButton.YesNo) ? MessageBoxResult.No : MessageBoxResult.Cancel;
                DialogResult = false;
                Close();
            };
            DockPanel.SetDock(btnClose, Dock.Right);
            titleDock.Children.Add(btnClose);

            StackPanel titleLeft = new StackPanel();
            titleLeft.Orientation = Orientation.Horizontal;
            titleLeft.VerticalAlignment = VerticalAlignment.Center;
            if (appIcon != null)
            {
                Image smIcon = new Image();
                smIcon.Source = appIcon;
                smIcon.Width = 15;
                smIcon.Height = 15;
                smIcon.Margin = new Thickness(0, 0, 8, 0);
                RenderOptions.SetBitmapScalingMode(smIcon, BitmapScalingMode.HighQuality);
                titleLeft.Children.Add(smIcon);
            }
            TextBlock titleLbl = new TextBlock();
            titleLbl.Text = title ?? string.Empty;
            titleLbl.FontSize = 13.5;
            titleLbl.Foreground = UiHelpers.Hex("#8A94A8");
            titleLbl.VerticalAlignment = VerticalAlignment.Center;
            titleLeft.Children.Add(titleLbl);
            titleDock.Children.Add(titleLeft);
            titleBar.Child = titleDock;
            Grid.SetRow(titleBar, 0);
            layout.Children.Add(titleBar);

            // Body
            Grid body = new Grid();
            body.Margin = new Thickness(20, 8, 20, 18);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement badge = UiHelpers.BuildDialogIconBadge(icon);
            Grid.SetColumn(badge, 0);
            body.Children.Add(badge);

            TextBlock msgTb = new TextBlock();
            msgTb.Text = message ?? string.Empty;
            msgTb.FontSize = 14.5;
            msgTb.LineHeight = 20;
            msgTb.Foreground = UiHelpers.Hex("#D5DBE7");
            msgTb.TextWrapping = TextWrapping.Wrap;
            msgTb.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(msgTb, 1);
            body.Children.Add(msgTb);

            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            // Footer buttons
            Border footer = new Border();
            footer.Background = UiHelpers.Hex("#131720");
            footer.BorderBrush = UiHelpers.Hex("#1E2433");
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.CornerRadius = new CornerRadius(0, 0, 12, 12);
            footer.Padding = new Thickness(18, 12, 18, 12);

            StackPanel btnRow = new StackPanel();
            btnRow.Orientation = Orientation.Horizontal;
            btnRow.HorizontalAlignment = HorizontalAlignment.Right;

            if (buttons == MessageBoxButton.OK)
            {
                Button okBtn = MakeDialogButton(isEnglish ? "OK" : "确定", true, MessageBoxResult.OK);
                okBtn.IsDefault = true;
                okBtn.IsCancel = true;
                btnRow.Children.Add(okBtn);
            }
            else if (buttons == MessageBoxButton.YesNo)
            {
                Button noBtn = MakeDialogButton(isEnglish ? "No" : "否", false, MessageBoxResult.No);
                noBtn.Margin = new Thickness(0, 0, 8, 0);
                noBtn.IsCancel = true;
                Button yesBtn = MakeDialogButton(isEnglish ? "Yes" : "是", true, MessageBoxResult.Yes);
                yesBtn.IsDefault = true;
                btnRow.Children.Add(noBtn);
                btnRow.Children.Add(yesBtn);
            }
            else
            {
                Button cancelBtn = MakeDialogButton(isEnglish ? "Cancel" : "取消", false, MessageBoxResult.Cancel);
                cancelBtn.Margin = new Thickness(0, 0, 8, 0);
                cancelBtn.IsCancel = true;
                Button noBtn = MakeDialogButton(isEnglish ? "No" : "否", false, MessageBoxResult.No);
                noBtn.Margin = new Thickness(0, 0, 8, 0);
                Button yesBtn = MakeDialogButton(isEnglish ? "Yes" : "是", true, MessageBoxResult.Yes);
                yesBtn.IsDefault = true;
                btnRow.Children.Add(cancelBtn);
                btnRow.Children.Add(noBtn);
                btnRow.Children.Add(yesBtn);
            }

            footer.Child = btnRow;
            Grid.SetRow(footer, 2);
            layout.Children.Add(footer);

            shell.Child = layout;
            Content = shell;
        }

        private Button MakeDialogButton(string text, bool isPrimary, MessageBoxResult resValue)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.MinWidth = 76;
            btn.Height = 32;
            btn.Padding = new Thickness(16, 0, 16, 0);
            btn.FontSize = 14.5;
            btn.Cursor = Cursors.Hand;

            if (isPrimary)
            {
                btn.FontWeight = FontWeights.Medium;
                btn.Foreground = Brushes.White;
                btn.Template = UiHelpers.BuildRoundedButtonTemplate(
                    7,
                    UiHelpers.Hex("#3B82F6"),
                    UiHelpers.Hex("#4F90F8"),
                    UiHelpers.Hex("#2563EB"),
                    UiHelpers.Hex("#2A3B5E"),
                    Brushes.Transparent,
                    Brushes.Transparent,
                    0);
            }
            else
            {
                btn.Foreground = UiHelpers.Hex("#CBD5E1");
                btn.Template = UiHelpers.BuildRoundedButtonTemplate(
                    7,
                    UiHelpers.Hex("#181D28"),
                    UiHelpers.Hex("#222838"),
                    UiHelpers.Hex("#141821"),
                    UiHelpers.Hex("#141821"),
                    UiHelpers.Hex("#2D3548"),
                    UiHelpers.Hex("#3D4862"),
                    1);
            }

            btn.Click += delegate(object s, RoutedEventArgs e)
            {
                Result = resValue;
                DialogResult = true;
                Close();
            };
            return btn;
        }

        public static MessageBoxResult Show(
            Window owner,
            string message,
            string title,
            MessageBoxButton buttons,
            MessageBoxImage icon,
            bool isEnglish)
        {
            DarkDialog dlg = new DarkDialog(message, title, buttons, icon, isEnglish);
            if (owner != null && owner.IsLoaded && owner.IsVisible)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            dlg.ShowDialog();
            return dlg.Result;
        }
    }

    public class InstallerWindow : Window
    {
        private TextBox _pathBox;
        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkAutoStart;
        private CheckBox _chkLaunchNow;
        private Button _btnInstall;
        private Button _btnBrowse;
        private Button _btnCancel;
        private Button _btnLang;
        private Button _btnMin;
        private Button _btnClose;
        private TextBlock _winTitleLbl;
        private TextBlock _subTitleLbl;
        private TextBlock _badgeTxtLbl;
        private TextBlock _pathLbl;
        private TextBlock _statusText;
        private ProgressBar _progress;
        private readonly ExistingInstallInfo _existing;
        private bool _isEnglish;
        private bool _isInstalling;

        private string Tr(string zh, string en) { return _isEnglish ? en : zh; }

        public InstallerWindow()
        {
            _existing = InstallEngine.DetectExistingInstall();
            try
            {
                _isEnglish = !System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch { _isEnglish = false; }

            Title = Tr("引力核 (GravityCore) 安装程序", "GravityCore Installer");
            Width = 596;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Foreground = UiHelpers.Hex("#F2F4F8");
            FontFamily = UiHelpers.GetAppFontFamily();
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (_isInstalling) e.Cancel = true;
            };

            BitmapImage iconImg = UiHelpers.GetAppIcon();
            if (iconImg != null) Icon = iconImg;

            Border shell = new Border();
            shell.Margin = new Thickness(14);
            shell.CornerRadius = new CornerRadius(12);
            shell.Background = UiHelpers.Hex("#0F1117");
            shell.BorderBrush = UiHelpers.Hex("#242B3A");
            shell.BorderThickness = new Thickness(1);
            DropShadowEffect winShadow = new DropShadowEffect();
            winShadow.Color = Colors.Black;
            winShadow.BlurRadius = 24;
            winShadow.ShadowDepth = 8;
            winShadow.Opacity = 0.58;
            winShadow.Direction = 270;
            shell.Effect = winShadow;

            Grid outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Custom dark draggable titlebar
            Border titleBar = new Border();
            titleBar.Background = Brushes.Transparent;
            titleBar.CornerRadius = new CornerRadius(12, 12, 0, 0);
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            DockPanel titleDock = new DockPanel();
            titleDock.Margin = new Thickness(16, 0, 10, 0);
            titleDock.LastChildFill = true;

            StackPanel topRightControls = new StackPanel();
            topRightControls.Orientation = Orientation.Horizontal;
            topRightControls.VerticalAlignment = VerticalAlignment.Center;

            _btnLang = new Button();
            _btnLang.Width = 46;
            _btnLang.Height = 24;
            _btnLang.Margin = new Thickness(0, 0, 6, 0);
            _btnLang.FontSize = 13;
            _btnLang.FontWeight = FontWeights.Medium;
            _btnLang.Foreground = UiHelpers.Hex("#CBD5E1");
            _btnLang.Cursor = Cursors.Hand;
            _btnLang.Template = UiHelpers.BuildRoundedButtonTemplate(
                6,
                UiHelpers.Hex("#1B202C"),
                UiHelpers.Hex("#252C3D"),
                UiHelpers.Hex("#161B26"),
                UiHelpers.Hex("#161A23"),
                UiHelpers.Hex("#2B3345"),
                UiHelpers.Hex("#3B465F"),
                1);
            _btnLang.Click += delegate(object s, RoutedEventArgs e)
            {
                _isEnglish = !_isEnglish;
                ApplyLanguage();
            };
            topRightControls.Children.Add(_btnLang);

            _btnMin = new Button();
            _btnMin.Content = "─";
            _btnMin.Width = 30;
            _btnMin.Height = 26;
            _btnMin.Margin = new Thickness(0, 0, 2, 0);
            _btnMin.FontSize = 12.5;
            _btnMin.Foreground = UiHelpers.Hex("#94A0B8");
            _btnMin.Cursor = Cursors.Hand;
            _btnMin.Template = UiHelpers.BuildRoundedButtonTemplate(
                6,
                Brushes.Transparent,
                UiHelpers.Hex("#232938"),
                UiHelpers.Hex("#1B202C"),
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.White,
                0);
            _btnMin.Click += delegate(object s, RoutedEventArgs e) { WindowState = WindowState.Minimized; };
            topRightControls.Children.Add(_btnMin);

            _btnClose = new Button();
            _btnClose.Content = "×";
            _btnClose.Width = 30;
            _btnClose.Height = 26;
            _btnClose.FontSize = 16.5;
            _btnClose.Foreground = UiHelpers.Hex("#94A0B8");
            _btnClose.Cursor = Cursors.Hand;
            _btnClose.Template = UiHelpers.BuildRoundedButtonTemplate(
                6,
                Brushes.Transparent,
                UiHelpers.Hex("#DC2626"),
                UiHelpers.Hex("#B91C1C"),
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.Transparent,
                Brushes.White,
                0);
            _btnClose.Click += delegate(object s, RoutedEventArgs e) { if (!_isInstalling) Close(); };
            topRightControls.Children.Add(_btnClose);

            DockPanel.SetDock(topRightControls, Dock.Right);
            titleDock.Children.Add(topRightControls);

            StackPanel titleLeft = new StackPanel();
            titleLeft.Orientation = Orientation.Horizontal;
            titleLeft.VerticalAlignment = VerticalAlignment.Center;
            if (iconImg != null)
            {
                Image smImg = new Image();
                smImg.Source = iconImg;
                smImg.Width = 16;
                smImg.Height = 16;
                smImg.Margin = new Thickness(0, 0, 8, 0);
                RenderOptions.SetBitmapScalingMode(smImg, BitmapScalingMode.HighQuality);
                titleLeft.Children.Add(smImg);
            }
            _winTitleLbl = new TextBlock();
            _winTitleLbl.FontSize = 13.5;
            _winTitleLbl.Foreground = UiHelpers.Hex("#8A94A8");
            _winTitleLbl.VerticalAlignment = VerticalAlignment.Center;
            titleLeft.Children.Add(_winTitleLbl);
            titleDock.Children.Add(titleLeft);
            titleBar.Child = titleDock;
            Grid.SetRow(titleBar, 0);
            outer.Children.Add(titleBar);

            // Body container
            Grid root = new Grid();
            root.Margin = new Thickness(26, 12, 26, 22);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Brand Header
            StackPanel header = new StackPanel();
            header.Orientation = Orientation.Horizontal;
            header.Margin = new Thickness(0, 0, 0, _existing.Found ? 14 : 18);

            Border iconBackdrop = new Border();
            iconBackdrop.Width = 60;
            iconBackdrop.Height = 60;
            iconBackdrop.CornerRadius = new CornerRadius(14);
            iconBackdrop.Margin = new Thickness(0, 0, 15, 0);
            LinearGradientBrush glowBg = new LinearGradientBrush(
                Color.FromArgb(38, 59, 130, 246),
                Color.FromArgb(30, 99, 102, 241),
                new Point(0, 0),
                new Point(1, 1));
            glowBg.Freeze();
            iconBackdrop.Background = glowBg;
            iconBackdrop.BorderBrush = UiHelpers.HexA(56, 96, 165, 250);
            iconBackdrop.BorderThickness = new Thickness(1);
            DropShadowEffect iconGlow = new DropShadowEffect();
            iconGlow.Color = (Color)ColorConverter.ConvertFromString("#3B82F6");
            iconGlow.BlurRadius = 18;
            iconGlow.ShadowDepth = 0;
            iconGlow.Opacity = 0.25;
            iconBackdrop.Effect = iconGlow;

            if (iconImg != null)
            {
                Image img = new Image();
                img.Source = iconImg;
                img.Width = 46;
                img.Height = 46;
                img.HorizontalAlignment = HorizontalAlignment.Center;
                img.VerticalAlignment = VerticalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconBackdrop.Child = img;
            }
            header.Children.Add(iconBackdrop);

            StackPanel titleSp = new StackPanel();
            titleSp.VerticalAlignment = VerticalAlignment.Center;
            TextBlock t1 = new TextBlock();
            t1.Text = "引力核  GravityCore";
            t1.FontSize = 22;
            t1.FontWeight = FontWeights.Medium;
            t1.Foreground = UiHelpers.Hex("#F8FAFC");
            titleSp.Children.Add(t1);
            _subTitleLbl = new TextBlock();
            _subTitleLbl.FontSize = 14;
            _subTitleLbl.Foreground = UiHelpers.Hex("#8B95A8");
            _subTitleLbl.Margin = new Thickness(0, 4, 0, 0);
            titleSp.Children.Add(_subTitleLbl);
            header.Children.Add(titleSp);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Soft upgrade capsule banner when existing version is detected
            if (_existing.Found)
            {
                Border badge = new Border();
                badge.Background = UiHelpers.HexA(30, 59, 130, 246);
                badge.BorderBrush = UiHelpers.HexA(55, 96, 165, 250);
                badge.BorderThickness = new Thickness(1);
                badge.CornerRadius = new CornerRadius(10);
                badge.Padding = new Thickness(12, 9, 12, 9);
                badge.Margin = new Thickness(0, 0, 0, 14);

                Grid badgeGrid = new Grid();
                badgeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                badgeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
                dot.Width = 7;
                dot.Height = 7;
                dot.Fill = UiHelpers.Hex("#3B82F6");
                dot.Margin = new Thickness(0, 0, 9, 0);
                dot.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(dot, 0);
                badgeGrid.Children.Add(dot);

                _badgeTxtLbl = new TextBlock();
                _badgeTxtLbl.FontSize = 14;
                _badgeTxtLbl.Foreground = UiHelpers.Hex("#BFDBFE");
                _badgeTxtLbl.TextWrapping = TextWrapping.Wrap;
                _badgeTxtLbl.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(_badgeTxtLbl, 1);
                badgeGrid.Children.Add(_badgeTxtLbl);

                badge.Child = badgeGrid;
                Grid.SetRow(badge, 1);
                root.Children.Add(badge);
            }

            // Install path
            StackPanel pathPanel = new StackPanel();
            pathPanel.Margin = new Thickness(0, 0, 0, 14);
            _pathLbl = new TextBlock();
            _pathLbl.FontSize = 14;
            _pathLbl.Foreground = UiHelpers.Hex("#9AA4B8");
            _pathLbl.Margin = new Thickness(0, 0, 0, 7);
            pathPanel.Children.Add(_pathLbl);

            Grid pathGrid = new Grid();
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _pathBox = new TextBox();
            _pathBox.Text = (_existing.Found && !string.IsNullOrEmpty(_existing.InstallDir))
                ? _existing.InstallDir
                : InstallEngine.DefaultInstallDir;
            _pathBox.Height = 36;
            _pathBox.Padding = new Thickness(10, 0, 10, 0);
            _pathBox.FontSize = 14.5;
            _pathBox.Foreground = UiHelpers.Hex("#D0D5DD");
            _pathBox.CaretBrush = UiHelpers.Hex("#60A5FA");
            _pathBox.SelectionBrush = UiHelpers.HexA(90, 59, 130, 246);
            _pathBox.Template = UiHelpers.BuildDarkTextBoxTemplate(7);
            Grid.SetColumn(_pathBox, 0);
            pathGrid.Children.Add(_pathBox);

            _btnBrowse = new Button();
            _btnBrowse.Width = 84;
            _btnBrowse.Height = 36;
            _btnBrowse.Margin = new Thickness(8, 0, 0, 0);
            _btnBrowse.FontSize = 14.5;
            _btnBrowse.Foreground = UiHelpers.Hex("#D0D5DD");
            _btnBrowse.Cursor = Cursors.Hand;
            _btnBrowse.Template = UiHelpers.BuildRoundedButtonTemplate(
                7,
                UiHelpers.Hex("#1B202C"),
                UiHelpers.Hex("#252D3F"),
                UiHelpers.Hex("#161B26"),
                UiHelpers.Hex("#161A23"),
                UiHelpers.Hex("#2A3040"),
                UiHelpers.Hex("#3D475E"),
                1);
            _btnBrowse.Click += OnBrowseClick;
            Grid.SetColumn(_btnBrowse, 1);
            pathGrid.Children.Add(_btnBrowse);

            pathPanel.Children.Add(pathGrid);
            Grid.SetRow(pathPanel, 2);
            root.Children.Add(pathPanel);

            // Options card (4 choices only; upgrade always gracefully exits old version & keeps config)
            Border optBox = new Border();
            optBox.Background = UiHelpers.Hex("#151923");
            optBox.BorderBrush = UiHelpers.Hex("#222836");
            optBox.BorderThickness = new Thickness(1);
            optBox.CornerRadius = new CornerRadius(10);
            optBox.Padding = new Thickness(14, 8, 14, 8);
            StackPanel opts = new StackPanel();
            _chkDesktop = MakeCheck(string.Empty, true);
            _chkStartMenu = MakeCheck(string.Empty, true);
            _chkAutoStart = MakeCheck(string.Empty, InstallEngine.IsAutoStartEnabled());
            _chkLaunchNow = MakeCheck(string.Empty, true);
            opts.Children.Add(_chkDesktop);
            opts.Children.Add(_chkStartMenu);
            opts.Children.Add(_chkAutoStart);
            opts.Children.Add(_chkLaunchNow);
            optBox.Child = opts;
            Grid.SetRow(optBox, 3);
            root.Children.Add(optBox);

            // Status / progress
            StackPanel statusSp = new StackPanel();
            statusSp.Margin = new Thickness(0, 18, 0, 18);
            _statusText = new TextBlock();
            _statusText.FontSize = 14;
            _statusText.Foreground = UiHelpers.Hex("#94A0B8");
            _statusText.Margin = new Thickness(0, 0, 0, 7);
            _statusText.TextTrimming = TextTrimming.CharacterEllipsis;
            statusSp.Children.Add(_statusText);

            _progress = new ProgressBar();
            _progress.Height = 6;
            _progress.Minimum = 0;
            _progress.Maximum = 100;
            _progress.Value = 0;
            _progress.Template = UiHelpers.BuildRoundedProgressBarTemplate();
            statusSp.Children.Add(_progress);
            Grid.SetRow(statusSp, 4);
            root.Children.Add(statusSp);

            // Action buttons
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;

            _btnCancel = new Button();
            _btnCancel.Width = 88;
            _btnCancel.Height = 36;
            _btnCancel.Margin = new Thickness(0, 0, 10, 0);
            _btnCancel.FontSize = 14.5;
            _btnCancel.Foreground = UiHelpers.Hex("#CBD5E1");
            _btnCancel.Cursor = Cursors.Hand;
            _btnCancel.Template = UiHelpers.BuildRoundedButtonTemplate(
                8,
                UiHelpers.Hex("#141821"),
                UiHelpers.Hex("#1F2535"),
                UiHelpers.Hex("#11151D"),
                UiHelpers.Hex("#141821"),
                UiHelpers.Hex("#2D3548"),
                UiHelpers.Hex("#3F4B66"),
                1);
            _btnCancel.Click += delegate(object s, RoutedEventArgs e) { if (!_isInstalling) Close(); };
            btns.Children.Add(_btnCancel);

            _btnInstall = new Button();
            _btnInstall.Width = 128;
            _btnInstall.Height = 36;
            _btnInstall.FontSize = 14.5;
            _btnInstall.FontWeight = FontWeights.Medium;
            _btnInstall.Foreground = Brushes.White;
            _btnInstall.Cursor = Cursors.Hand;
            _btnInstall.Template = UiHelpers.BuildRoundedButtonTemplate(
                8,
                UiHelpers.Hex("#3B82F6"),
                UiHelpers.Hex("#4F90F8"),
                UiHelpers.Hex("#2563EB"),
                UiHelpers.Hex("#2A3B5E"),
                Brushes.Transparent,
                Brushes.Transparent,
                0);
            _btnInstall.Click += OnInstallClick;
            btns.Children.Add(_btnInstall);

            Grid.SetRow(btns, 5);
            root.Children.Add(btns);

            Grid.SetRow(root, 1);
            outer.Children.Add(root);
            shell.Child = outer;
            Content = shell;

            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            string winTitle = Tr("引力核 (GravityCore) 安装程序", "GravityCore Installer");
            Title = winTitle;
            if (_winTitleLbl != null) _winTitleLbl.Text = winTitle;
            if (_btnLang != null) _btnLang.Content = _isEnglish ? "中文" : "EN";
            if (_subTitleLbl != null)
                _subTitleLbl.Text = Tr(
                    "版本 1.4.2  ·  ClariS  ·  Windows 10/11 (x64)",
                    "Version 1.4.2  ·  ClariS  ·  Windows 10/11 (x64)");
            if (_badgeTxtLbl != null)
            {
                string verStr = string.IsNullOrEmpty(_existing.Version) ? Tr("旧版本", "older version") : ("v" + _existing.Version);
                _badgeTxtLbl.Text = Tr(
                    "已检测到旧版 " + verStr + "，本次将平滑覆盖升级并保留全部配置",
                    "Existing version " + verStr + " detected — will upgrade smoothly and preserve all config");
            }
            if (_pathLbl != null) _pathLbl.Text = Tr("安装路径", "Install Location");
            if (_btnBrowse != null) _btnBrowse.Content = Tr("浏览…", "Browse…");
            if (_chkDesktop != null)
                _chkDesktop.Content = Tr("创建桌面快捷方式（引力核）", "Create desktop shortcut (GravityCore)");
            if (_chkStartMenu != null)
                _chkStartMenu.Content = Tr("创建开始菜单快捷方式", "Create Start Menu shortcut");
            if (_chkAutoStart != null)
                _chkAutoStart.Content = Tr("登录 Windows 时自动启动引力核", "Launch GravityCore at Windows startup");
            if (_chkLaunchNow != null)
                _chkLaunchNow.Content = Tr("安装完成后立即启动引力核", "Launch GravityCore after installation");
            if (_btnCancel != null) _btnCancel.Content = Tr("取消", "Cancel");
            if (_btnInstall != null)
                _btnInstall.Content = _existing.Found ? Tr("覆盖升级", "Upgrade Now") : Tr("立即安装", "Install Now");
            if (_statusText != null && _progress != null && _progress.Value == 0)
            {
                _statusText.Text = _existing.Found
                    ? Tr("准备就绪，点击「覆盖升级」即可平滑更新至新版。", "Ready. Click \"Upgrade Now\" to update smoothly.")
                    : Tr("准备就绪，点击「立即安装」开始部署。", "Ready. Click \"Install Now\" to begin.");
            }
        }

        private CheckBox MakeCheck(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Content = text;
            cb.IsChecked = isChecked;
            cb.Foreground = UiHelpers.Hex("#D5DBE7");
            cb.FontSize = 14.5;
            cb.Margin = new Thickness(0, 2, 0, 2);
            cb.HorizontalAlignment = HorizontalAlignment.Stretch;
            cb.Cursor = Cursors.Hand;
            cb.Template = UiHelpers.BuildDarkCheckBoxTemplate();
            return cb;
        }

        private void SetUiEnabled(bool enabled)
        {
            _isInstalling = !enabled;
            _btnInstall.IsEnabled = enabled;
            _btnBrowse.IsEnabled = enabled;
            _pathBox.IsEnabled = enabled;
            _chkDesktop.IsEnabled = enabled;
            _chkStartMenu.IsEnabled = enabled;
            _chkAutoStart.IsEnabled = enabled;
            _chkLaunchNow.IsEnabled = enabled;
            _btnLang.IsEnabled = enabled;
            _btnCancel.IsEnabled = enabled;
            _btnClose.IsEnabled = enabled;
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = Tr(
                    "请选择引力核 (GravityCore) 安装目录",
                    "Select the installation folder for GravityCore");
                if (!string.IsNullOrEmpty(_pathBox.Text) && Directory.Exists(_pathBox.Text))
                {
                    dlg.SelectedPath = _pathBox.Text;
                }
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string selected = dlg.SelectedPath;
                    if (!InstallEngine.HasExistingBinariesInDir(selected) &&
                        !selected.EndsWith("GravityCore", StringComparison.OrdinalIgnoreCase) &&
                        InstallEngine.IsDirectoryNonEmpty(selected))
                    {
                        selected = Path.Combine(selected, "GravityCore");
                    }
                    _pathBox.Text = selected;
                }
            }
        }

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            bool isEng = _isEnglish;
            string targetDir;
            string errMsg;
            if (!InstallEngine.ValidateAndProbeInstallDir(_pathBox.Text, isEng, out targetDir, out errMsg))
            {
                DarkDialog.Show(
                    this,
                    errMsg,
                    Tr("路径校验失败", "Invalid Path"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning,
                    isEng);
                return;
            }
            _pathBox.Text = targetDir;

            bool overwrite = _existing.Found || InstallEngine.HasExistingBinariesInDir(targetDir);

            bool needCloseRunning = Native.HasRunningInstances();
            if (needCloseRunning)
            {
                MessageBoxResult confirm = DarkDialog.Show(
                    this,
                    Tr(
                        "检测到正在运行的引力核 (GravityCore)。\n安装前将安全弹出已内嵌窗口并关闭旧实例，是否继续？",
                        "GravityCore is currently running.\nThe installer will safely detach embedded windows and close the old instance before installing. Continue?"),
                    Tr("关闭运行中的旧实例", "Close Running Instance"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    isEng);
                if (confirm != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            bool makeDesktop = _chkDesktop.IsChecked == true;
            bool makeStartMenu = _chkStartMenu.IsChecked == true;
            bool autoStart = _chkAutoStart.IsChecked == true;
            bool launchNow = _chkLaunchNow.IsChecked == true;

            SetUiEnabled(false);
            _progress.Value = 8;
            _statusText.Text = needCloseRunning
                ? Tr("正在安全退出旧版实例（保护已内嵌应用）…", "Safely closing existing instance (preserving embedded apps)...")
                : Tr("正在准备安装…", "Preparing installation...");

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    while (Native.HasRunningInstances())
                    {
                        bool exited = Native.BroadcastGracefulExitAndWait(6000);
                        if (exited) break;

                        MessageBoxResult choice = MessageBoxResult.Cancel;
                        Dispatcher.Invoke(new Action(delegate()
                        {
                            choice = DarkDialog.Show(
                                this,
                                Tr(
                                    "旧版本 GravityCore 在 6 秒内仍未完全退出。\n\n· 点击「是」继续等待重试\n· 点击「否」强制结束残留进程（请先保存未保存内容）\n· 点击「取消」中止本次安装",
                                    "The running GravityCore instance did not exit within 6 seconds.\n\n- Click Yes to retry waiting\n- Click No to force close remaining processes\n- Click Cancel to abort installation"),
                                Tr("旧版本尚未退出", "Old Instance Still Running"),
                                MessageBoxButton.YesNoCancel,
                                MessageBoxImage.Warning,
                                isEng);
                        }));

                        if (choice == MessageBoxResult.Yes)
                        {
                            continue;
                        }
                        else if (choice == MessageBoxResult.No)
                        {
                            Native.ForceKillAllInstances();
                            break;
                        }
                        else
                        {
                            Dispatcher.Invoke(new Action(delegate()
                            {
                                SetUiEnabled(true);
                                _progress.Value = 0;
                                _statusText.Text = Tr("已取消安装。", "Installation cancelled.");
                            }));
                            return;
                        }
                    }

                    InstallEngine.ExecuteInstall(
                        targetDir,
                        overwrite,
                        makeDesktop,
                        makeStartMenu,
                        autoStart,
                        isEng,
                        false,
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
                            DarkDialog.Show(
                                this,
                                overwrite
                                    ? Tr("引力核 (GravityCore) v1.4.2 已完成覆盖升级，原有应用与配置已保留！", "GravityCore v1.4.2 has been upgraded in-place. Your apps and config have been preserved!")
                                    : Tr("引力核 (GravityCore) v1.4.2 已成功安装！", "GravityCore v1.4.2 has been installed successfully!"),
                                Tr("完成", "Complete"),
                                MessageBoxButton.OK,
                                MessageBoxImage.Information,
                                isEng);
                        }
                        _isInstalling = false;
                        Close();
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(new Action(delegate()
                    {
                        SetUiEnabled(true);
                        _statusText.Text = Tr("安装失败：", "Installation failed: ") + ex.Message;
                        DarkDialog.Show(
                            this,
                            Tr("安装过程中发生错误：\n", "An error occurred during installation:\n") + ex.Message,
                            Tr("安装失败", "Installation Failed"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Error,
                            isEng);
                    }));
                }
            });
        }
    }

    public static class Program
    {
        private static bool IsEnglishUi()
        {
            try
            {
                return !System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            bool isEng = IsEnglishUi();

            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    RunUninstall(isEng);
                    return;
                }
                if (string.Equals(args[0], "--upgrade", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[0], "--silent", StringComparison.OrdinalIgnoreCase))
                {
                    ExistingInstallInfo info = InstallEngine.DetectExistingInstall();
                    string dir = (info.Found && !string.IsNullOrEmpty(info.InstallDir))
                        ? info.InstallDir
                        : InstallEngine.DefaultInstallDir;
                    InstallEngine.ExecuteInstall(
                        dir,
                        true,
                        true,
                        true,
                        InstallEngine.IsAutoStartEnabled(),
                        isEng,
                        true,
                        null);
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
                            DarkDialog.Show(
                                null,
                                isEng
                                    ? "This installer supports Windows 10 / Windows 11 only."
                                    : "本安装包仅支持 Windows 10 / Windows 11 系统。",
                                isEng ? "Unsupported OS" : "系统不兼容",
                                MessageBoxButton.OK,
                                MessageBoxImage.Warning,
                                isEng);
                            return;
                        }
                    }
                }
            }
            catch { }

            Application app = new Application();
            app.Run(new InstallerWindow());
        }

        private static void RunUninstall(bool isEng)
        {
            MessageBoxResult res = DarkDialog.Show(
                null,
                isEng
                    ? "Are you sure you want to uninstall GravityCore?\n(Embedded app windows will be safely detached first and keep running.)"
                    : "确定要卸载「引力核 (GravityCore)」吗？\n（已内嵌的应用窗口会先安全弹出并保留运行）",
                isEng ? "Uninstall GravityCore" : "卸载 引力核",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                isEng);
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

            DarkDialog.Show(
                null,
                isEng ? "GravityCore has been uninstalled." : "引力核 (GravityCore) 已卸载完成。",
                isEng ? "Uninstall Complete" : "卸载完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information,
                isEng);
        }
    }
}
