using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace WindowDockHub
{
    public enum AppWorkStatus
    {
        Idle,
        Working,
        Waiting,
        Done,
        Proxy,
        Tun,
        Error
    }

    public enum AppStatusKind
    {
        Generic,
        Antigravity,
        Gemini,
        FlClash
    }

    public static class AppStatusHelper
    {
        public static AppStatusKind DetectKind(AppItemConfig cfg)
        {
            if (cfg == null) return AppStatusKind.Generic;
            string hay = ((cfg.Id ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty) + " " +
                          (cfg.ProcessName ?? string.Empty) + " " +
                          (cfg.LaunchPath ?? string.Empty) + " " +
                          (cfg.WebUrl ?? string.Empty)).ToLowerInvariant();

            if (hay.IndexOf("antigravity") >= 0 || hay.IndexOf("反重力") >= 0)
                return AppStatusKind.Antigravity;
            if (hay.IndexOf("gemini") >= 0)
                return AppStatusKind.Gemini;
            if (hay.IndexOf("flclash") >= 0 || hay.IndexOf("clash") >= 0)
                return AppStatusKind.FlClash;
            return AppStatusKind.Generic;
        }

        public static string GetLabel(AppWorkStatus status)
        {
            switch (status)
            {
                case AppWorkStatus.Working: return "工作中…";
                case AppWorkStatus.Waiting: return "等待交互";
                case AppWorkStatus.Done: return "新结果待查看";
                case AppWorkStatus.Proxy: return "系统代理中";
                case AppWorkStatus.Tun: return "TUN 模式";
                case AppWorkStatus.Error: return "代理异常";
                default: return string.Empty;
            }
        }
    }

    [DataContract]
    public class AppItemConfig
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string LaunchPath { get; set; }

        [DataMember]
        public string LaunchArgs { get; set; }

        [DataMember]
        public bool AutoLaunch { get; set; }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string AccentHex { get; set; }

        [DataMember]
        public string Kind { get; set; }

        [DataMember]
        public string WebUrl { get; set; }

        [DataMember]
        public bool EnableWidescreenPatch { get; set; }

        public bool IsWebView
        {
            get { return string.Equals(Kind, "webview", StringComparison.OrdinalIgnoreCase); }
        }

        public bool ShouldApplyGeminiWidescreen()
        {
            if (!IsWebView) return false;
            if (EnableWidescreenPatch) return true;
            if (!string.IsNullOrEmpty(WebUrl) && WebUrl.IndexOf("gemini.google.com", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        public AppItemConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = string.Empty;
            ProcessName = string.Empty;
            LaunchPath = string.Empty;
            LaunchArgs = string.Empty;
            AutoLaunch = false;
            Enabled = true;
            AccentHex = "#4C8BF5";
            Kind = "native";
            WebUrl = string.Empty;
            EnableWidescreenPatch = false;
        }
    }

    [DataContract]
    public class DockConfig
    {
        [DataMember]
        public List<AppItemConfig> Apps { get; set; }

        [DataMember]
        public string LastActiveAppId { get; set; }

        [DataMember]
        public int SidebarWidth { get; set; }

        [DataMember]
        public bool IsCollapsed { get; set; }

        [DataMember]
        public bool StartWithWindows { get; set; }

        [DataMember]
        public string QuickToggleKey { get; set; }

        [DataMember]
        public string SplitScreenKey { get; set; }

        [DataMember]
        public string ThemeMode { get; set; }

        [DataMember]
        public bool RailExpanded { get; set; }

        [DataMember]
        public bool AutoAttachOnStartup { get; set; }

        [DataMember]
        public string LastSplitOrientation { get; set; }

        [DataMember]
        public bool ConsolidateTrayIcons { get; set; }

        [DataMember]
        public bool TrayConsolidateInitialized { get; set; }

        [DataMember]
        public bool HasSavedNormalRect { get; set; }

        [DataMember]
        public int HostLeft { get; set; }

        [DataMember]
        public int HostTop { get; set; }

        [DataMember]
        public int HostWidth { get; set; }

        [DataMember]
        public int HostHeight { get; set; }

        [DataMember]
        public bool HostMaximized { get; set; }

        [DataMember]
        public int SavedNormalLeft { get; set; }

        [DataMember]
        public int SavedNormalTop { get; set; }

        [DataMember]
        public int SavedNormalWidth { get; set; }

        [DataMember]
        public int SavedNormalHeight { get; set; }

        [DataMember]
        public bool GeminiWidescreenEnabled { get; set; }

        [DataMember]
        public int GeminiWidescreenWidthPercent { get; set; }

        [DataMember]
        public int GeminiWidescreenMaxWidthPx { get; set; }

        [DataMember]
        public bool GeminiWidescreenInitialized { get; set; }

        public DockConfig()
        {
            Apps = new List<AppItemConfig>();
            LastActiveAppId = "gemini";
            SidebarWidth = 56;
            IsCollapsed = false;
            StartWithWindows = false;
            QuickToggleKey = "Q";
            SplitScreenKey = "S";
            ThemeMode = "dark";
            RailExpanded = false;
            AutoAttachOnStartup = true;
            LastSplitOrientation = "horizontal";
            ConsolidateTrayIcons = true;
            TrayConsolidateInitialized = true;
            HasSavedNormalRect = false;
            HostWidth = 1440;
            HostHeight = 900;
            HostMaximized = false;
            GeminiWidescreenEnabled = true;
            GeminiWidescreenWidthPercent = 92;
            GeminiWidescreenMaxWidthPx = 1200;
            GeminiWidescreenInitialized = true;
        }
    }

    public static class ThemeHelper
    {
        public const string ModeSystem = "system";
        public const string ModeLight = "light";
        public const string ModeDark = "dark";

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, ModeLight, StringComparison.OrdinalIgnoreCase)) return ModeLight;
            if (string.Equals(mode, ModeSystem, StringComparison.OrdinalIgnoreCase)) return ModeSystem;
            return ModeDark;
        }

        public static bool IsSystemDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        public static bool ResolveIsDark(string mode)
        {
            string m = NormalizeMode(mode);
            if (m == ModeLight) return false;
            if (m == ModeDark) return true;
            return IsSystemDark();
        }
    }

    [DataContract]
    public class HiddenWindowEntry
    {
        [DataMember]
        public long HwndValue { get; set; }

        [DataMember]
        public uint Pid { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string Title { get; set; }
    }

    [DataContract]
    public class HiddenTrayEntry
    {
        [DataMember]
        public long TbHwndValue { get; set; }

        [DataMember]
        public int IdCommand { get; set; }

        [DataMember]
        public long OwnerHwndValue { get; set; }

        [DataMember]
        public uint Uid { get; set; }

        [DataMember]
        public uint CallbackMessage { get; set; }

        [DataMember]
        public bool UsedShellApi { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string AppId { get; set; }
    }

    [DataContract]
    public class EmbeddedWindowEntry
    {
        [DataMember]
        public long HwndValue { get; set; }

        [DataMember]
        public uint Pid { get; set; }

        [DataMember]
        public long OrigStyle { get; set; }

        [DataMember]
        public long OrigExStyle { get; set; }

        [DataMember]
        public int OrigLeft { get; set; }

        [DataMember]
        public int OrigTop { get; set; }

        [DataMember]
        public int OrigWidth { get; set; }

        [DataMember]
        public int OrigHeight { get; set; }

        [DataMember]
        public string ProcessName { get; set; }
    }

    [DataContract]
    public class HiddenStateData
    {
        [DataMember]
        public List<HiddenWindowEntry> Entries { get; set; }

        [DataMember]
        public List<HiddenTrayEntry> TrayEntries { get; set; }

        [DataMember]
        public List<EmbeddedWindowEntry> EmbeddedEntries { get; set; }

        public HiddenStateData()
        {
            Entries = new List<HiddenWindowEntry>();
            TrayEntries = new List<HiddenTrayEntry>();
            EmbeddedEntries = new List<EmbeddedWindowEntry>();
        }
    }

    public static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WindowDockHub");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string ConfigFile
        {
            get { return Path.Combine(DataDir, "config.json"); }
        }

        public static string HiddenStateFile
        {
            get { return Path.Combine(DataDir, "hidden_state.json"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(DataDir, "app.log"); }
        }

        public static string WebView2UserDataDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "WebView2Data");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string StatusDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "status");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string AntigravityStatusFile
        {
            get { return Path.Combine(StatusDir, "antigravity.json"); }
        }
    }

    public static class Logger
    {
        private static readonly object _lock = new object();

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (ex != null)
                Write("ERROR", message + " | " + ex.GetType().Name + ": " + ex.Message + "\r\n" + ex.StackTrace);
            else
                Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (_lock)
                {
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] {2}\r\n", DateTime.Now, level, message);
                    File.AppendAllText(AppPaths.LogFile, line, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    public static class ConfigStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "GravityCore";

        public const string DefaultGeminiUrl = "https://gemini.google.com";

        public static int NormalizeMaxWidthPx(int maxWidthPx)
        {
            if (maxWidthPx == 0 || maxWidthPx == 960 || maxWidthPx == 1200 || maxWidthPx == 1440)
                return maxWidthPx;
            return 1200;
        }

        public static int ClampWidthPercent(int widthPercent)
        {
            if (widthPercent < 75) return 75;
            if (widthPercent > 98) return 98;
            return widthPercent;
        }

        public static string FormatWidescreenCssWidth(int widthPercent, int maxWidthPx)
        {
            int pct = ClampWidthPercent(widthPercent);
            int maxPx = NormalizeMaxWidthPx(maxWidthPx);
            if (maxPx > 0)
                return string.Format("min({0}px, {1}%)", maxPx, pct);
            return string.Format("{0}%", pct);
        }

        public static DockConfig CreateDefault()
        {
            DockConfig cfg = new DockConfig();
            cfg.SidebarWidth = 56;
            cfg.LastActiveAppId = "gemini";
            cfg.QuickToggleKey = "Q";
            cfg.SplitScreenKey = "S";
            cfg.GeminiWidescreenEnabled = true;
            cfg.GeminiWidescreenWidthPercent = 92;
            cfg.GeminiWidescreenMaxWidthPx = 1200;
            cfg.GeminiWidescreenInitialized = true;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string agyPath = Path.Combine(localAppData, @"Programs\antigravity\Antigravity.exe");

            AppItemConfig gemini = new AppItemConfig();
            gemini.Id = "gemini";
            gemini.Name = "Gemini";
            gemini.Kind = "webview";
            gemini.WebUrl = DefaultGeminiUrl;
            gemini.EnableWidescreenPatch = true;
            gemini.ProcessName = string.Empty;
            gemini.LaunchPath = string.Empty;
            gemini.LaunchArgs = string.Empty;
            gemini.AutoLaunch = true;
            gemini.Enabled = true;
            gemini.AccentHex = "#8E75FF";

            AppItemConfig agy = new AppItemConfig();
            agy.Id = "antigravity";
            agy.Name = "反重力";
            agy.Kind = "native";
            agy.ProcessName = "Antigravity";
            agy.LaunchPath = agyPath;
            agy.LaunchArgs = "--remote-debugging-port=0";
            agy.AutoLaunch = File.Exists(agyPath);
            agy.Enabled = true;
            agy.AccentHex = "#4C8BF5";

            cfg.Apps.Add(gemini);
            cfg.Apps.Add(agy);
            return cfg;
        }

        public static DockConfig Load()
        {
            return LoadFromFile(AppPaths.ConfigFile, true);
        }

        public static DockConfig LoadFromFile(string filePath, bool saveIfMissing)
        {
            try
            {
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    byte[] bytes = File.ReadAllBytes(filePath);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DockConfig));
                        DockConfig cfg = ser.ReadObject(ms) as DockConfig;
                        if (cfg != null)
                        {
                            NormalizeAndMigrate(cfg);
                            return cfg;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to load config.json, creating default.", ex);
            }

            DockConfig def = CreateDefault();
            if (saveIfMissing) Save(def);
            return def;
        }

        public static bool NormalizeAndMigrate(DockConfig cfg)
        {
            bool changed = false;
            if (cfg.Apps == null)
            {
                cfg.Apps = new List<AppItemConfig>();
                changed = true;
            }
            if (cfg.SidebarWidth < 46 || cfg.SidebarWidth > 84)
            {
                cfg.SidebarWidth = 56;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.QuickToggleKey)) cfg.QuickToggleKey = "Q";
            if (string.IsNullOrEmpty(cfg.SplitScreenKey)) cfg.SplitScreenKey = "S";
            if (string.IsNullOrEmpty(cfg.ThemeMode))
            {
                cfg.ThemeMode = ThemeHelper.ModeDark;
                cfg.AutoAttachOnStartup = true;
                changed = true;
            }
            else
            {
                cfg.ThemeMode = ThemeHelper.NormalizeMode(cfg.ThemeMode);
            }
            if (string.IsNullOrEmpty(cfg.LastSplitOrientation))
                cfg.LastSplitOrientation = "horizontal";
            if (!cfg.TrayConsolidateInitialized)
            {
                cfg.ConsolidateTrayIcons = true;
                cfg.TrayConsolidateInitialized = true;
                changed = true;
            }

            // Initialize Gemini widescreen defaults for configs upgraded from older versions
            if (!cfg.GeminiWidescreenInitialized)
            {
                cfg.GeminiWidescreenEnabled = true;
                cfg.GeminiWidescreenWidthPercent = 92;
                cfg.GeminiWidescreenMaxWidthPx = 1200;
                cfg.GeminiWidescreenInitialized = true;
                changed = true;
            }
            else
            {
                int pct = ClampWidthPercent(cfg.GeminiWidescreenWidthPercent == 0 ? 92 : cfg.GeminiWidescreenWidthPercent);
                int maxPx = NormalizeMaxWidthPx(cfg.GeminiWidescreenMaxWidthPx);
                if (pct != cfg.GeminiWidescreenWidthPercent)
                {
                    cfg.GeminiWidescreenWidthPercent = pct;
                    changed = true;
                }
                if (maxPx != cfg.GeminiWidescreenMaxWidthPx)
                {
                    cfg.GeminiWidescreenMaxWidthPx = maxPx;
                    changed = true;
                }
            }

            // Smooth migration: built-in Gemini entry upgrades to built-in WebView2 container
            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppItemConfig item = cfg.Apps[i];
                if (item == null) continue;
                if (string.Equals(item.Id, "gemini", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(item.Kind))
                {
                    item.Kind = "webview";
                    if (string.IsNullOrEmpty(item.WebUrl)) item.WebUrl = DefaultGeminiUrl;
                    item.EnableWidescreenPatch = true;
                    changed = true;
                }
                else if (string.IsNullOrEmpty(item.Kind))
                {
                    item.Kind = "native";
                }
            }

            return changed;
        }

        public static void Save(DockConfig cfg)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DockConfig));
                    ser.WriteObject(ms, cfg);
                    string tmp = AppPaths.ConfigFile + ".tmp";
                    File.WriteAllBytes(tmp, ms.ToArray());
                    if (File.Exists(AppPaths.ConfigFile))
                    {
                        File.Replace(tmp, AppPaths.ConfigFile, null);
                    }
                    else
                    {
                        File.Move(tmp, AppPaths.ConfigFile);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to save config.json", ex);
            }
        }

        public static void ApplyAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enable && !string.IsNullOrEmpty(exePath))
                    {
                        key.DeleteValue("WindowDockHub", false);
                        key.SetValue(RunValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue("WindowDockHub", false);
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to update auto-start registry key", ex);
            }
        }

        public static void CreateDesktopShortcut(string exePath)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktop, "引力核.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (sc != null)
            {
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exePath });
                st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exePath) });
                st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "引力核 (GravityCore) - 多应用原生窗口聚合工作台" });
                st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exePath + ",0" });
                st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
            }
        }
    }

    public static class HiddenStateStore
    {
        private static readonly object _lock = new object();

        public static HiddenStateData Load()
        {
            lock (_lock)
            {
                try
                {
                    if (File.Exists(AppPaths.HiddenStateFile))
                    {
                        byte[] bytes = File.ReadAllBytes(AppPaths.HiddenStateFile);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(HiddenStateData));
                            HiddenStateData data = ser.ReadObject(ms) as HiddenStateData;
                            if (data != null && data.Entries != null) return data;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to read hidden_state.json", ex);
                }
                return new HiddenStateData();
            }
        }

        public static void Save(HiddenStateData data)
        {
            lock (_lock)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(HiddenStateData));
                        ser.WriteObject(ms, data);
                        File.WriteAllBytes(AppPaths.HiddenStateFile, ms.ToArray());
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to save hidden_state.json", ex);
                }
            }
        }

        public static void AddHidden(IntPtr hwnd, uint pid, string procName, string title)
        {
            HiddenStateData data = Load();
            long val = hwnd.ToInt64();
            bool exists = false;
            for (int i = 0; i < data.Entries.Count; i++)
            {
                if (data.Entries[i].HwndValue == val)
                {
                    data.Entries[i].Pid = pid;
                    data.Entries[i].ProcessName = procName;
                    data.Entries[i].Title = title;
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                HiddenWindowEntry e = new HiddenWindowEntry();
                e.HwndValue = val;
                e.Pid = pid;
                e.ProcessName = procName;
                e.Title = title;
                data.Entries.Add(e);
            }
            Save(data);
        }

        public static void RemoveHidden(IntPtr hwnd)
        {
            HiddenStateData data = Load();
            long val = hwnd.ToInt64();
            int removed = data.Entries.RemoveAll(delegate(HiddenWindowEntry e) { return e.HwndValue == val; });
            if (removed > 0) Save(data);
        }

        public static void Clear()
        {
            Save(new HiddenStateData());
        }

        public static void AddHiddenTray(IntPtr tbHwnd, int idCmd, IntPtr ownerHwnd, uint uid, uint callbackMsg, bool usedShellApi, string procName, string appId)
        {
            HiddenStateData data = Load();
            if (data.TrayEntries == null) data.TrayEntries = new List<HiddenTrayEntry>();
            long ownerVal = ownerHwnd.ToInt64();
            bool exists = false;
            for (int i = 0; i < data.TrayEntries.Count; i++)
            {
                HiddenTrayEntry e = data.TrayEntries[i];
                if (e.OwnerHwndValue == ownerVal && e.Uid == uid)
                {
                    e.TbHwndValue = tbHwnd.ToInt64();
                    e.IdCommand = idCmd;
                    e.CallbackMessage = callbackMsg;
                    e.UsedShellApi = usedShellApi;
                    e.ProcessName = procName;
                    e.AppId = appId;
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                HiddenTrayEntry e = new HiddenTrayEntry();
                e.TbHwndValue = tbHwnd.ToInt64();
                e.IdCommand = idCmd;
                e.OwnerHwndValue = ownerVal;
                e.Uid = uid;
                e.CallbackMessage = callbackMsg;
                e.UsedShellApi = usedShellApi;
                e.ProcessName = procName;
                e.AppId = appId;
                data.TrayEntries.Add(e);
            }
            Save(data);
        }

        public static List<HiddenTrayEntry> GetHiddenTraysByAppId(string appId)
        {
            List<HiddenTrayEntry> matched = new List<HiddenTrayEntry>();
            if (string.IsNullOrEmpty(appId)) return matched;
            HiddenStateData data = Load();
            if (data.TrayEntries == null || data.TrayEntries.Count == 0) return matched;
            for (int i = 0; i < data.TrayEntries.Count; i++)
            {
                if (string.Equals(data.TrayEntries[i].AppId, appId, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(data.TrayEntries[i]);
                }
            }
            return matched;
        }

        public static List<HiddenTrayEntry> PopHiddenTraysByAppId(string appId)
        {
            List<HiddenTrayEntry> matched = new List<HiddenTrayEntry>();
            HiddenStateData data = Load();
            if (data.TrayEntries == null || data.TrayEntries.Count == 0) return matched;
            for (int i = data.TrayEntries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(data.TrayEntries[i].AppId, appId, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(data.TrayEntries[i]);
                    data.TrayEntries.RemoveAt(i);
                }
            }
            if (matched.Count > 0) Save(data);
            return matched;
        }

        public static List<HiddenTrayEntry> PopAllHiddenTrays()
        {
            HiddenStateData data = Load();
            List<HiddenTrayEntry> all = data.TrayEntries != null ? new List<HiddenTrayEntry>(data.TrayEntries) : new List<HiddenTrayEntry>();
            if (all.Count > 0)
            {
                data.TrayEntries = new List<HiddenTrayEntry>();
                Save(data);
            }
            return all;
        }

        public static void AddEmbedded(EmbeddedWindowEntry entry)
        {
            if (entry == null) return;
            HiddenStateData data = Load();
            if (data.EmbeddedEntries == null) data.EmbeddedEntries = new List<EmbeddedWindowEntry>();
            data.EmbeddedEntries.RemoveAll(delegate(EmbeddedWindowEntry x) { return x.HwndValue == entry.HwndValue; });
            data.EmbeddedEntries.Add(entry);
            Save(data);
        }

        public static void RemoveEmbedded(IntPtr hwnd)
        {
            HiddenStateData data = Load();
            if (data.EmbeddedEntries == null) return;
            long val = hwnd.ToInt64();
            int removed = data.EmbeddedEntries.RemoveAll(delegate(EmbeddedWindowEntry x) { return x.HwndValue == val; });
            if (removed > 0) Save(data);
        }

        public static void RecoverOrphanedHiddenWindows()
        {
            HiddenStateData data = Load();
            if (data.EmbeddedEntries != null)
            {
                for (int i = 0; i < data.EmbeddedEntries.Count; i++)
                {
                    EmbeddedWindowEntry e = data.EmbeddedEntries[i];
                    IntPtr hwnd = new IntPtr(e.HwndValue);
                    if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == e.Pid || e.Pid == 0)
                        {
                            long curStyle = NativeMethods.GetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE);
                            if ((curStyle & NativeMethods.WS_CHILD) != 0)
                            {
                                Logger.Info("Recovering orphaned embedded window: " + e.ProcessName + " hwnd=" + e.HwndValue);
                                NativeMethods.SetParent(hwnd, IntPtr.Zero);
                                int pol = NativeMethods.DWMNCRP_USEWINDOWSTYLE;
                                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_NCRENDERING_POLICY, ref pol, sizeof(int));
                                NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_EXSTYLE, e.OrigExStyle);
                                NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE, e.OrigStyle | NativeMethods.WS_VISIBLE);
                                int w = e.OrigWidth >= 200 ? e.OrigWidth : 1200;
                                int h = e.OrigHeight >= 150 ? e.OrigHeight : 800;
                                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, Math.Max(0, e.OrigLeft), Math.Max(0, e.OrigTop), w, h,
                                    NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_SHOWWINDOW);
                                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                            }
                            TaskbarHelper.RestoreToTaskbar(hwnd);
                        }
                    }
                }
            }
            if (data.Entries != null)
            {
                for (int i = 0; i < data.Entries.Count; i++)
                {
                    HiddenWindowEntry e = data.Entries[i];
                    IntPtr hwnd = new IntPtr(e.HwndValue);
                    if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == e.Pid || e.Pid == 0)
                        {
                            if (!NativeMethods.IsWindowVisible(hwnd))
                            {
                                Logger.Info("Recovering orphaned hidden window: " + e.ProcessName + " hwnd=" + e.HwndValue);
                                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                            }
                            TaskbarHelper.RestoreToTaskbar(hwnd);
                        }
                    }
                }
            }
            if (data.TrayEntries != null && data.TrayEntries.Count > 0)
            {
                for (int i = 0; i < data.TrayEntries.Count; i++)
                {
                    TrayConsolidator.RestoreEntry(data.TrayEntries[i]);
                }
            }
            Clear();
        }
    }
}
