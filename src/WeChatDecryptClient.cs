// GravityCore v1.4.0 - Copyright (c) 2026 ClariS
// Local read-only WeChat 4.x decryption bridge for sbgayhub/wechat_decrypt_go
// Strict C# 5.0 / .NET Framework 4.x, zero third-party NuGet dependencies.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WindowDockHub
{
    public enum WeChatDecryptConnectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Connected = 2,
        WaitingService = 3,
        MissingKeys = 4
    }

    public class StagedChatMessage
    {
        public long TimestampTicksLocal { get; set; }
        public string Hash { get; set; }
        public string Sender { get; set; }
        public string Text { get; set; }
    }

    public class StagedFileRecord
    {
        public long TimestampTicksLocal { get; set; }
        public string Category { get; set; } // "images" | "files"
        public string Sha256 { get; set; }
        public string LogicalKey { get; set; }
        public string StoredRelativePath { get; set; }
        public string OriginalFileName { get; set; }
        public long SizeBytes { get; set; }
    }

    public class WeChatDecryptSessionInfo
    {
        public string Username { get; set; }
        public string Name { get; set; }
        public bool IsGroup { get; set; }
        public long LastTimestamp { get; set; }

        public string DisplayLabel
        {
            get
            {
                string tag = IsGroup ? "[群]" : "[私]";
                string n = string.IsNullOrEmpty(Name) ? Username : Name;
                if (!string.IsNullOrEmpty(Username) && !string.Equals(n, Username, StringComparison.OrdinalIgnoreCase))
                    return string.Format("{0} {1} ({2})", tag, n, Username);
                return string.Format("{0} {1}", tag, n);
            }
        }

        public override string ToString()
        {
            return DisplayLabel;
        }
    }

    public class WeChatDecryptAccountRuntimeStatus
    {
        public string AccountId { get; set; }
        public string BaseUrl { get; set; }
        public int Port { get; set; }
        public bool HasDbKeys { get; set; }
        public bool HasImageKey { get; set; }
        public bool ServiceOnline { get; set; }
        public int SessionCount { get; set; }
        public DateTime LastActiveLocal { get; set; }
        public bool IsRecentlyActive { get; set; }
        public string Message { get; set; }
    }

    public class WeChatDecryptStatusSnapshot
    {
        public WeChatDecryptConnectionState State { get; set; }
        public string AccountId { get; set; }
        public string BaseUrl { get; set; }
        public string Message { get; set; }
        public DateTime LastEventLocal { get; set; }
        public int ActiveStreamCount { get; set; }
    }

    public class WeChatDecryptTestResult
    {
        public bool Success { get; set; }
        public string AccountId { get; set; }
        public string DbDir { get; set; }
        public string WeChatBaseDir { get; set; }
        public int Port { get; set; }
        public string ErrorMessage { get; set; }
        public List<WeChatDecryptSessionInfo> Sessions { get; set; }

        public WeChatDecryptTestResult()
        {
            Sessions = new List<WeChatDecryptSessionInfo>();
            ErrorMessage = string.Empty;
            AccountId = string.Empty;
            DbDir = string.Empty;
            WeChatBaseDir = string.Empty;
        }
    }

    public class WeChatDecryptKeyExtractResult
    {
        public bool Success { get; set; }
        public string AccountId { get; set; }
        public string Message { get; set; }
        public string LogPath { get; set; }

        public WeChatDecryptKeyExtractResult()
        {
            AccountId = string.Empty;
            Message = string.Empty;
            LogPath = string.Empty;
        }
    }

    public class EmbeddedWeChatAccountEntry
    {
        public WeChatDecryptAccountConfig Account { get; set; }
        public uint EmbeddedPid { get; set; }
        public List<string> EmbeddedWindowNames { get; set; }

        public EmbeddedWeChatAccountEntry()
        {
            EmbeddedWindowNames = new List<string>();
        }
    }

    internal static class RestartManagerFileProbe
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strAppName;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 64)]
            public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            public bool bRestartable;
        }

        [System.Runtime.InteropServices.DllImport("rstrtmgr.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [System.Runtime.InteropServices.DllImport("rstrtmgr.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, IntPtr rgApplications, uint nServices, string[] rgsServiceNames);

        [System.Runtime.InteropServices.DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] RM_PROCESS_INFO[] rgAffectedApps, ref uint lpdwRebootReasons);

        [System.Runtime.InteropServices.DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        private static readonly object _cacheLock = new object();
        private static readonly Dictionary<string, CachedPidSet> _cache = new Dictionary<string, CachedPidSet>(StringComparer.OrdinalIgnoreCase);

        private class CachedPidSet
        {
            public DateTime ExpireUtc;
            public HashSet<uint> Pids;
        }

        public static HashSet<uint> GetLockingPids(string[] filePaths)
        {
            HashSet<uint> pids = new HashSet<uint>();
            if (filePaths == null || filePaths.Length == 0) return pids;
            List<string> existing = new List<string>();
            for (int i = 0; i < filePaths.Length; i++)
            {
                string f = filePaths[i];
                if (!string.IsNullOrEmpty(f) && File.Exists(f))
                    existing.Add(f);
            }
            if (existing.Count == 0) return pids;

            uint handle = 0;
            try
            {
                int startRc = RmStartSession(out handle, 0, Guid.NewGuid().ToString("N"));
                if (startRc != 0) return pids;
                try
                {
                    int regRc = RmRegisterResources(handle, (uint)existing.Count, existing.ToArray(), 0, IntPtr.Zero, 0, null);
                    if (regRc != 0) return pids;
                    uint needed = 0;
                    uint count = 0;
                    uint reason = 0;
                    int listRc = RmGetList(handle, out needed, ref count, null, ref reason);
                    if (listRc == 234 && needed > 0)
                    {
                        RM_PROCESS_INFO[] infos = new RM_PROCESS_INFO[needed];
                        count = needed;
                        if (RmGetList(handle, out needed, ref count, infos, ref reason) == 0)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                if (infos[i].Process.dwProcessId > 0)
                                    pids.Add((uint)infos[i].Process.dwProcessId);
                            }
                        }
                    }
                }
                finally
                {
                    RmEndSession(handle);
                }
            }
            catch { }
            return pids;
        }

        public static HashSet<uint> GetAccountLockingPids(string dbDir, bool useCache)
        {
            if (string.IsNullOrEmpty(dbDir)) return new HashSet<uint>();
            if (useCache)
            {
                lock (_cacheLock)
                {
                    CachedPidSet cp;
                    if (_cache.TryGetValue(dbDir, out cp) && cp != null && DateTime.UtcNow < cp.ExpireUtc)
                        return new HashSet<uint>(cp.Pids);
                }
            }
            string[] files = new string[]
            {
                Path.Combine(dbDir, "session", "session.db"),
                Path.Combine(dbDir, "session", "session.db-wal"),
                Path.Combine(dbDir, "session", "session.db-shm")
            };
            HashSet<uint> res = GetLockingPids(files);
            lock (_cacheLock)
            {
                CachedPidSet nc = new CachedPidSet();
                nc.ExpireUtc = DateTime.UtcNow.AddSeconds(5);
                nc.Pids = new HashSet<uint>(res);
                _cache[dbDir] = nc;
            }
            return res;
        }
    }

    public class WeChatDecryptClient : IDisposable
    {
        public const int DefaultBasePort = 5678;
        public const string DefaultBaseUrl = "http://127.0.0.1:5678";
        private const int MaxFingerprintsPerApp = 4000;

        private class TargetSubscription
        {
            public string AppId;
            public string WindowName;
            public string AccountId;
            public string BaseUrl;
            public string WeChatBaseDir;
            public string TargetTalker;
            public string TargetGroupName;
        }

        private class StreamRunner
        {
            public string BaseUrl;
            public CancellationTokenSource Cts;
            public Task LoopTask;
            public bool Connected;
        }

        private class AppDedupCache
        {
            public bool Loaded;
            public readonly HashSet<string> MessageKeys = new HashSet<string>(StringComparer.Ordinal);
            public readonly Queue<string> MessageOrder = new Queue<string>();
            public readonly HashSet<string> FileSha256s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private readonly Func<DockConfig> _getConfig;
        private readonly Func<string, ManagedAppState> _getState;
        private readonly Func<AppItemConfig, WindowRole> _resolveRole;

        private readonly object _stateLock = new object();
        private readonly Dictionary<string, StreamRunner> _runners = new Dictionary<string, StreamRunner>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AppDedupCache> _dedupCaches = new Dictionary<string, AppDedupCache>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _lastActivityByApp = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<TargetSubscription>> _subsByBaseUrl = new Dictionary<string, List<TargetSubscription>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _daemonLock = new object();
        private static readonly Dictionary<string, Process> _managedDaemons = new Dictionary<string, Process>(StringComparer.OrdinalIgnoreCase);

        private string _activeSignature = string.Empty;
        private WeChatDecryptConnectionState _connState = WeChatDecryptConnectionState.Disconnected;
        private string _connMessage = string.Empty;
        private DateTime _lastEventLocal = DateTime.MinValue;
        private bool _disposed;

        public event Action<string, string> MessageCaptured;
        public event Action<WeChatDecryptStatusSnapshot> ConnectionStateChanged;
        public event Action<string, string> ErrorOccurred;
        public event Action<string> Recovered;

        public WeChatDecryptClient(
            Func<DockConfig> getConfig,
            Func<string, ManagedAppState> getState,
            Func<AppItemConfig, WindowRole> resolveRole)
        {
            _getConfig = getConfig;
            _getState = getState;
            _resolveRole = resolveRole;
        }

        public bool IsConnected
        {
            get
            {
                lock (_stateLock)
                {
                    foreach (KeyValuePair<string, StreamRunner> kv in _runners)
                    {
                        if (kv.Value != null && kv.Value.Connected) return true;
                    }
                    return _connState == WeChatDecryptConnectionState.Connected;
                }
            }
        }

        public WeChatDecryptStatusSnapshot GetStatusSnapshot()
        {
            lock (_stateLock)
            {
                int active = 0;
                foreach (KeyValuePair<string, StreamRunner> kv in _runners)
                {
                    if (kv.Value != null && kv.Value.Connected) active++;
                }
                WeChatDecryptStatusSnapshot snap = new WeChatDecryptStatusSnapshot();
                snap.State = _connState;
                snap.Message = _connMessage;
                snap.LastEventLocal = _lastEventLocal;
                snap.ActiveStreamCount = active;
                return snap;
            }
        }

        public DateTime GetLastActivityLocal(string appId)
        {
            lock (_stateLock)
            {
                if (!string.IsNullOrEmpty(appId))
                {
                    DateTime dt;
                    if (_lastActivityByApp.TryGetValue(appId, out dt)) return dt;
                    return DateTime.MinValue;
                }
                return _lastEventLocal;
            }
        }

        public static string GetDefaultInstallDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "wechat_decrypt_go");
        }

        public static string GetDefaultExePath()
        {
            return Path.Combine(GetDefaultInstallDir(), "wechat_decrypt_go.exe");
        }

        public static string GetEffectiveExePath(DockConfig cfg)
        {
            if (cfg != null && !string.IsNullOrEmpty(cfg.WeChatDecryptExePath))
                return cfg.WeChatDecryptExePath.Trim();
            return GetDefaultExePath();
        }

        public static string GetAccountConfigDir(string accountId)
        {
            string safe = SanitizeFolderName(string.IsNullOrEmpty(accountId) ? "default" : accountId);
            return Path.Combine(GetDefaultInstallDir(), "accounts", safe);
        }

        public static string GetAccountConfigPath(string accountId)
        {
            return Path.Combine(GetAccountConfigDir(accountId), "config.json");
        }

        public static string NormalizeBaseUrl(string url)
        {
            string u = (url ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(u)) return DefaultBaseUrl;
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                u = "http://" + u;
            }
            while (u.EndsWith("/", StringComparison.Ordinal))
            {
                u = u.Substring(0, u.Length - 1);
            }
            return u;
        }

        public static string BuildBaseUrlForPort(int port)
        {
            if (port <= 0 || port > 65535) port = DefaultBasePort;
            return "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
        }

        public static int ExtractPortFromBaseUrl(string baseUrl, int fallbackPort)
        {
            try
            {
                Uri uri;
                if (Uri.TryCreate(NormalizeBaseUrl(baseUrl), UriKind.Absolute, out uri))
                {
                    if (uri.Port > 0) return uri.Port;
                }
            }
            catch { }
            return fallbackPort > 0 ? fallbackPort : DefaultBasePort;
        }

        public static string SanitizeFolderName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "chat";
            StringBuilder sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                bool isBad = false;
                for (int j = 0; j < bad.Length; j++)
                {
                    if (c == bad[j]) { isBad = true; break; }
                }
                if (isBad || c == ' ') sb.Append('_');
                else sb.Append(c);
            }
            string s = sb.ToString().Trim('_', '.');
            if (string.IsNullOrEmpty(s)) s = "chat";
            if (s.Length > 64) s = s.Substring(0, 64);
            return s;
        }

        public static string GetAppStagingDir(string appId)
        {
            string safe = SanitizeFolderName(string.IsNullOrEmpty(appId) ? "default" : appId);
            string dir = Path.Combine(AppPaths.DataDir, "ChatCollector", safe);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetMessagesLogPath(string appId)
        {
            return Path.Combine(GetAppStagingDir(appId), "messages.tsv");
        }

        public static string GetFilesIndexPath(string appId)
        {
            return Path.Combine(GetAppStagingDir(appId), "files_index.tsv");
        }

        public static bool IsWeChatProcessName(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            string pn = processName.Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                pn = pn.Substring(0, pn.Length - 4);
            return string.Equals(pn, "Weixin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(pn, "WeChat", StringComparison.OrdinalIgnoreCase);
        }

        public static List<EmbeddedWeChatAccountEntry> DiscoverEmbeddedWeChatAccounts(
            WindowDockManager manager,
            DockConfig cfg,
            out bool configChanged)
        {
            configChanged = false;
            List<EmbeddedWeChatAccountEntry> entries = new List<EmbeddedWeChatAccountEntry>();
            if (manager == null || cfg == null) return entries;

            Dictionary<uint, List<string>> embeddedPidToNames = new Dictionary<uint, List<string>>();
            List<ManagedAppState> apps = manager.Apps;
            if (apps != null)
            {
                for (int i = 0; i < apps.Count; i++)
                {
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null || st.Config.IsWebView || st.Config.IsEphemeralSplit) continue;
                    if (st.Pane == null || !st.Pane.IsValid || st.Pane.ChildPid == 0) continue;
                    if (!IsWeChatProcessName(st.Config.ProcessName) && !IsWeChatProcessName(st.Pane.ProcessName)) continue;

                    uint pid = st.Pane.ChildPid;
                    string winName = !string.IsNullOrEmpty(st.Config.Name) ? st.Config.Name : st.Config.ProcessName;
                    if (string.IsNullOrEmpty(winName)) winName = "微信窗口";
                    List<string> names;
                    if (!embeddedPidToNames.TryGetValue(pid, out names))
                    {
                        names = new List<string>();
                        embeddedPidToNames[pid] = names;
                    }
                    bool exists = false;
                    for (int j = 0; j < names.Count; j++)
                    {
                        if (string.Equals(names[j], winName, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    }
                    if (!exists) names.Add(winName);
                }
            }

            if (embeddedPidToNames.Count == 0)
                return entries;

            List<WeChatDecryptAccountConfig> allLocal = DiscoverLocalWeChatAccounts(cfg.WeChatDecryptAccounts, out configChanged);
            cfg.WeChatDecryptAccounts = allLocal;

            HashSet<string> matchedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allLocal.Count; i++)
            {
                WeChatDecryptAccountConfig acct = allLocal[i];
                if (acct == null || string.IsNullOrEmpty(acct.DbDir)) continue;
                HashSet<uint> lockPids = RestartManagerFileProbe.GetAccountLockingPids(acct.DbDir, false);
                foreach (uint lp in lockPids)
                {
                    List<string> winNames;
                    if (embeddedPidToNames.TryGetValue(lp, out winNames))
                    {
                        if (matchedIds.Add(acct.AccountId))
                        {
                            EmbeddedWeChatAccountEntry entry = new EmbeddedWeChatAccountEntry();
                            entry.Account = acct;
                            entry.EmbeddedPid = lp;
                            entry.EmbeddedWindowNames.AddRange(winNames);
                            entries.Add(entry);
                        }
                        break;
                    }
                }
            }

            return entries;
        }

        public static List<WeChatDecryptAccountConfig> DiscoverLocalWeChatAccounts(List<WeChatDecryptAccountConfig> existing)
        {
            bool changed;
            return DiscoverLocalWeChatAccounts(existing, out changed);
        }

        public static List<WeChatDecryptAccountConfig> DiscoverLocalWeChatAccounts(List<WeChatDecryptAccountConfig> existing, out bool changed)
        {
            changed = false;
            List<WeChatDecryptAccountConfig> result = new List<WeChatDecryptAccountConfig>();
            Dictionary<string, WeChatDecryptAccountConfig> byId = new Dictionary<string, WeChatDecryptAccountConfig>(StringComparer.OrdinalIgnoreCase);
            HashSet<int> usedPorts = new HashSet<int>();

            if (existing != null)
            {
                for (int i = 0; i < existing.Count; i++)
                {
                    WeChatDecryptAccountConfig ex = existing[i];
                    if (ex == null || string.IsNullOrEmpty(ex.AccountId)) continue;
                    byId[ex.AccountId] = ex;
                    if (ex.Port > 0) usedPorts.Add(ex.Port);
                    result.Add(ex);
                }
            }

            List<string> roots = new List<string>();
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string cfgDir = Path.Combine(appData, "Tencent", "xwechat", "config");
                if (Directory.Exists(cfgDir))
                {
                    string[] inis = Directory.GetFiles(cfgDir, "*.ini");
                    for (int i = 0; i < inis.Length; i++)
                    {
                        try
                        {
                            string line = File.ReadAllText(inis[i], Encoding.UTF8).Trim();
                            if (!string.IsNullOrEmpty(line) && Directory.Exists(line))
                                roots.Add(Path.Combine(line, "xwechat_files"));
                        }
                        catch { }
                    }
                }
            }
            catch { }

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            roots.Add(Path.Combine(docs, "xwechat_files"));
            roots.Add(@"C:\xwechat_files");
            roots.Add(@"D:\xwechat_files");
            roots.Add(@"E:\xwechat_files");
            roots.Add(@"F:\xwechat_files");

            HashSet<string> seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int r = 0; r < roots.Count; r++)
            {
                string root = roots[r];
                if (string.IsNullOrEmpty(root) || !seenRoots.Add(root)) continue;
                if (!Directory.Exists(root)) continue;

                string[] subDirs;
                try { subDirs = Directory.GetDirectories(root); }
                catch { continue; }

                for (int i = 0; i < subDirs.Length; i++)
                {
                    string acctDir = subDirs[i];
                    string acctName = Path.GetFileName(acctDir);
                    if (string.IsNullOrEmpty(acctName)) continue;
                    if (string.Equals(acctName, "all_users", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "Backup", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "WMPF", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string dbStorage = Path.Combine(acctDir, "db_storage");
                    if (!Directory.Exists(dbStorage)) continue;

                    WeChatDecryptAccountConfig existingAcct;
                    if (byId.TryGetValue(acctName, out existingAcct))
                    {
                        if (string.IsNullOrEmpty(existingAcct.DbDir)) { existingAcct.DbDir = dbStorage; changed = true; }
                        if (string.IsNullOrEmpty(existingAcct.WeChatBaseDir)) { existingAcct.WeChatBaseDir = acctDir; changed = true; }
                        if (string.IsNullOrEmpty(existingAcct.BaseUrl)) { existingAcct.BaseUrl = BuildBaseUrlForPort(existingAcct.Port); changed = true; }
                        EnsureAccountConfigJson(existingAcct);
                        continue;
                    }

                    int port = DefaultBasePort;
                    while (usedPorts.Contains(port)) port++;
                    usedPorts.Add(port);

                    WeChatDecryptAccountConfig acct = new WeChatDecryptAccountConfig();
                    acct.AccountId = acctName;
                    acct.DisplayName = ShortAccountDisplayName(acctName);
                    acct.DbDir = dbStorage;
                    acct.WeChatBaseDir = acctDir;
                    acct.Port = port;
                    acct.BaseUrl = BuildBaseUrlForPort(port);
                    acct.AutoStart = true;

                    EnsureAccountConfigJson(acct);
                    byId[acctName] = acct;
                    result.Add(acct);
                    changed = true;
                }
            }

            result.Sort(delegate(WeChatDecryptAccountConfig a, WeChatDecryptAccountConfig b)
            {
                DateTime ta = GetAccountLastActiveLocal(a);
                DateTime tb = GetAccountLastActiveLocal(b);
                int cmp = tb.CompareTo(ta);
                if (cmp != 0) return cmp;
                return string.Compare(a != null ? a.AccountId : string.Empty, b != null ? b.AccountId : string.Empty, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public static DateTime GetAccountLastActiveLocal(WeChatDecryptAccountConfig acct)
        {
            if (acct == null || string.IsNullOrEmpty(acct.DbDir)) return DateTime.MinValue;
            try
            {
                string wal = Path.Combine(acct.DbDir, "session", "session.db-wal");
                if (File.Exists(wal)) return File.GetLastWriteTime(wal);
                string db = Path.Combine(acct.DbDir, "session", "session.db");
                if (File.Exists(db)) return File.GetLastWriteTime(db);
            }
            catch { }
            return DateTime.MinValue;
        }

        private static string ShortAccountDisplayName(string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return "微信账号";
            if (accountId.Length > 20)
                return accountId.Substring(0, 12) + "…" + accountId.Substring(accountId.Length - 4);
            return accountId;
        }

        public static void EnsureAccountConfigJson(WeChatDecryptAccountConfig acct)
        {
            if (acct == null || string.IsNullOrEmpty(acct.AccountId)) return;
            try
            {
                string dir = GetAccountConfigDir(acct.AccountId);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string cfgPath = Path.Combine(dir, "config.json");

                Dictionary<string, object> dict = null;
                if (File.Exists(cfgPath))
                {
                    try
                    {
                        string raw = File.ReadAllText(cfgPath, Encoding.UTF8);
                        dict = ParseJsonDict(raw);
                    }
                    catch { }
                }
                if (dict == null) dict = new Dictionary<string, object>();

                if (!string.IsNullOrEmpty(acct.DbDir))
                    dict["db_dir"] = acct.DbDir;
                if (!dict.ContainsKey("keys_file"))
                    dict["keys_file"] = "all_keys.json";
                if (!dict.ContainsKey("decrypted_dir"))
                    dict["decrypted_dir"] = "decrypted";
                if (!dict.ContainsKey("decoded_image_dir"))
                    dict["decoded_image_dir"] = "decoded_images";
                if (!dict.ContainsKey("wechat_process"))
                    dict["wechat_process"] = "Weixin.exe";

                if (!File.Exists(cfgPath))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    string json = js.Serialize(dict);
                    File.WriteAllText(cfgPath, json, new UTF8Encoding(false));
                }
            }
            catch (Exception ex)
            {
                Logger.Error("EnsureAccountConfigJson failed for " + acct.AccountId, ex);
            }
        }

        public static void CheckAccountKeys(WeChatDecryptAccountConfig acct, out bool hasDbKeys, out bool hasImageKey)
        {
            hasDbKeys = false;
            hasImageKey = false;
            if (acct == null || string.IsNullOrEmpty(acct.AccountId)) return;
            try
            {
                string dir = GetAccountConfigDir(acct.AccountId);
                string keysPath = Path.Combine(dir, "all_keys.json");
                if (File.Exists(keysPath) && new FileInfo(keysPath).Length > 20)
                {
                    hasDbKeys = true;
                }
                string cfgPath = Path.Combine(dir, "config.json");
                if (File.Exists(cfgPath))
                {
                    Dictionary<string, object> d = ParseJsonDict(File.ReadAllText(cfgPath, Encoding.UTF8));
                    if (d != null && !string.IsNullOrEmpty(GetStr(d, "image_aes_key")))
                        hasImageKey = true;
                }
            }
            catch { }
        }

        public static WeChatDecryptAccountRuntimeStatus GetLocalAccountStatusFast(WeChatDecryptAccountConfig acct)
        {
            WeChatDecryptAccountRuntimeStatus st = new WeChatDecryptAccountRuntimeStatus();
            if (acct == null)
            {
                st.Message = "未选择账号";
                return st;
            }
            st.AccountId = acct.AccountId ?? string.Empty;
            st.Port = acct.Port > 0 ? acct.Port : DefaultBasePort;
            st.BaseUrl = NormalizeBaseUrl(string.IsNullOrEmpty(acct.BaseUrl) ? BuildBaseUrlForPort(st.Port) : acct.BaseUrl);

            bool dbk;
            bool imgk;
            CheckAccountKeys(acct, out dbk, out imgk);
            st.HasDbKeys = dbk;
            st.HasImageKey = imgk;
            st.LastActiveLocal = GetAccountLastActiveLocal(acct);
            st.IsRecentlyActive = st.LastActiveLocal > DateTime.Now.AddHours(-24);

            if (!dbk) st.Message = "尚未提取数据库密钥";
            else st.Message = "密钥就绪，正在检测服务状态…";
            return st;
        }

        private static bool IsTcpPortOpenFast(string host, int port, int timeoutMs)
        {
            try
            {
                using (System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!ok) return false;
                    tcp.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static Task<WeChatDecryptAccountRuntimeStatus> ProbeAccountStatusAsync(WeChatDecryptAccountConfig acct)
        {
            return Task.Run(delegate() { return ProbeAccountStatus(acct); });
        }

        public static WeChatDecryptAccountRuntimeStatus ProbeAccountStatus(WeChatDecryptAccountConfig acct)
        {
            WeChatDecryptAccountRuntimeStatus st = GetLocalAccountStatusFast(acct);
            if (acct == null || !st.HasDbKeys)
            {
                return st;
            }

            try
            {
                Uri uri;
                string host = "127.0.0.1";
                int port = st.Port;
                if (Uri.TryCreate(st.BaseUrl, UriKind.Absolute, out uri))
                {
                    if (!string.IsNullOrEmpty(uri.Host)) host = uri.Host;
                    if (uri.Port > 0) port = uri.Port;
                }
                if (!IsTcpPortOpenFast(host, port, 250))
                {
                    st.Message = "密钥就绪，本地解密服务未启动";
                    return st;
                }

                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(1);
                    using (HttpResponseMessage resp = client.GetAsync(st.BaseUrl + "/api/health").GetAwaiter().GetResult())
                    {
                        if (resp.IsSuccessStatusCode)
                        {
                            string body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            Dictionary<string, object> d = ParseJsonDict(body);
                            st.ServiceOnline = d != null && GetBool(d, "ok");
                            st.SessionCount = GetInt(d, "sessions", 0);
                            st.Message = st.ServiceOnline
                                ? string.Format("服务在线 · {0} 个会话", st.SessionCount)
                                : "服务响应异常";
                            return st;
                        }
                    }
                }
            }
            catch { }

            st.Message = "密钥就绪，本地解密服务未启动";
            return st;
        }

        private static string ReadLogTailSummary(string logPath)
        {
            try
            {
                if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath)) return string.Empty;
                string[] lines = File.ReadAllLines(logPath, Encoding.UTF8);
                List<string> tail = new List<string>();
                for (int i = lines.Length - 1; i >= 0 && tail.Count < 3; i--)
                {
                    string s = (lines[i] ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(s)) tail.Insert(0, s);
                }
                return string.Join("\r\n", tail.ToArray());
            }
            catch { return string.Empty; }
        }

        private static int RunExtractionScript(string batPath, string acctDir, bool elevated)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "cmd.exe";
            psi.Arguments = "/c \"" + batPath + "\"";
            psi.WorkingDirectory = acctDir;
            if (elevated)
            {
                psi.Verb = "runas";
                psi.UseShellExecute = true;
            }
            else
            {
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
            }
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static Task<WeChatDecryptKeyExtractResult> RunElevatedKeyExtractionAsync(
            DockConfig cfg,
            WeChatDecryptAccountConfig acct,
            uint targetPid)
        {
            return Task.Run(delegate()
            {
                WeChatDecryptKeyExtractResult res = new WeChatDecryptKeyExtractResult();
                if (acct == null || string.IsNullOrEmpty(acct.AccountId))
                {
                    res.Message = "未指定微信账号";
                    return res;
                }
                res.AccountId = acct.AccountId;
                string exePath = GetEffectiveExePath(cfg);
                if (!File.Exists(exePath))
                {
                    res.Message = "未找到 wechat_decrypt_go.exe：" + exePath;
                    return res;
                }

                EnsureAccountConfigJson(acct);
                string acctDir = GetAccountConfigDir(acct.AccountId);
                string cfgPath = GetAccountConfigPath(acct.AccountId);
                string logPath = Path.Combine(acctDir, "extract_keys.log");
                string batPath = Path.Combine(acctDir, "extract_keys.cmd");
                res.LogPath = logPath;

                string pidArg = targetPid > 0 ? (" --pid " + targetPid.ToString(CultureInfo.InvariantCulture)) : string.Empty;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("echo [1/3] 正在提取数据库 SQLCipher 密钥... > \"" + logPath + "\"");
                sb.AppendLine("\"" + exePath + "\" find-keys --config \"" + cfgPath + "\"" + pidArg + " >> \"" + logPath + "\" 2>&1");
                sb.AppendLine("if errorlevel 1 exit /b 1");
                sb.AppendLine("echo [2/3] 正在解密初始数据库（含联系人与会话）... >> \"" + logPath + "\"");
                sb.AppendLine("\"" + exePath + "\" decrypt --config \"" + cfgPath + "\" >> \"" + logPath + "\" 2>&1");
                sb.AppendLine("if errorlevel 1 exit /b 2");
                sb.AppendLine("echo [3/3] 正在提取图片 XOR / V2 AES 密钥... >> \"" + logPath + "\"");
                sb.AppendLine("\"" + exePath + "\" find-image-key --config \"" + cfgPath + "\"" + pidArg + " >> \"" + logPath + "\" 2>&1");
                sb.AppendLine("exit /b 0");

                try
                {
                    File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    res.Message = "无法写入提密脚本：" + ex.Message;
                    return res;
                }

                try
                {
                    // Try normal same-user privilege first (works silently for non-elevated Weixin.exe 4.2+)
                    int exitCode = RunExtractionScript(batPath, acctDir, false);
                    bool dbk;
                    bool imgk;
                    CheckAccountKeys(acct, out dbk, out imgk);

                    if (!dbk && exitCode != 0)
                    {
                        string tailFirst = ReadLogTailSummary(logPath);
                        bool needElevation = tailFirst.IndexOf("无法打开", StringComparison.Ordinal) >= 0 ||
                                             tailFirst.IndexOf("Access", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                             tailFirst.IndexOf("管理员", StringComparison.Ordinal) >= 0;
                        if (needElevation)
                        {
                            exitCode = RunExtractionScript(batPath, acctDir, true);
                            CheckAccountKeys(acct, out dbk, out imgk);
                        }
                    }

                    if (exitCode == 0 && dbk)
                    {
                        res.Success = true;
                        res.Message = imgk
                            ? "密钥提取与初始解密全部完成（含图片 AES 密钥）"
                            : "数据库密钥提取完成（提示：如未获取到图片密钥，可在微信打开 2-3 张大图后重试）";
                    }
                    else if (dbk)
                    {
                        res.Success = true;
                        res.Message = "数据库密钥已提取（退出码 " + exitCode + "），图片密钥可稍后补提";
                    }
                    else
                    {
                        res.Success = false;
                        string tail = ReadLogTailSummary(logPath);
                        res.Message = "提取未成功（退出码 " + exitCode + "），请查看日志：" + logPath +
                                      (string.IsNullOrEmpty(tail) ? string.Empty : ("\r\n\r\n" + tail));
                    }
                }
                catch (System.ComponentModel.Win32Exception wex)
                {
                    res.Success = false;
                    res.Message = wex.NativeErrorCode == 1223
                        ? "已取消管理员授权（UAC）"
                        : ("管理员提权启动失败：" + wex.Message);
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.Message = "提密执行异常：" + ex.Message;
                }
                return res;
            });
        }

        public static bool EnsureAccountDaemonRunning(DockConfig cfg, WeChatDecryptAccountConfig acct, out string errorMsg)
        {
            errorMsg = string.Empty;
            if (acct == null || string.IsNullOrEmpty(acct.AccountId))
            {
                errorMsg = "未指定微信账号";
                return false;
            }
            int port = acct.Port > 0 ? acct.Port : ExtractPortFromBaseUrl(acct.BaseUrl, DefaultBasePort);
            string baseUrl = NormalizeBaseUrl(string.IsNullOrEmpty(acct.BaseUrl) ? BuildBaseUrlForPort(port) : acct.BaseUrl);

            // 1. Already online?
            WeChatDecryptAccountRuntimeStatus st = ProbeAccountStatus(acct);
            if (st.ServiceOnline) return true;

            if (!st.HasDbKeys)
            {
                errorMsg = "尚未提取密钥，请先点击「提取密钥(管理员)」";
                return false;
            }

            string exePath = GetEffectiveExePath(cfg);
            if (!File.Exists(exePath))
            {
                errorMsg = "未找到 wechat_decrypt_go.exe：" + exePath;
                return false;
            }

            EnsureAccountConfigJson(acct);
            string cfgPath = GetAccountConfigPath(acct.AccountId);

            lock (_daemonLock)
            {
                Process existing;
                if (_managedDaemons.TryGetValue(acct.AccountId, out existing))
                {
                    try
                    {
                        if (existing != null && !existing.HasExited)
                        {
                            // Wait briefly for startup
                            for (int i = 0; i < 15; i++)
                            {
                                Thread.Sleep(200);
                                if (ProbeAccountStatus(acct).ServiceOnline) return true;
                            }
                        }
                    }
                    catch { }
                    _managedDaemons.Remove(acct.AccountId);
                }

                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = exePath;
                    psi.Arguments = string.Format(
                        "web --config \"{0}\" --port {1} --no-open",
                        cfgPath,
                        port.ToString(CultureInfo.InvariantCulture));
                    psi.WorkingDirectory = GetAccountConfigDir(acct.AccountId);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    Process p = Process.Start(psi);
                    if (p == null)
                    {
                        errorMsg = "启动 wechat_decrypt_go 失败";
                        return false;
                    }
                    _managedDaemons[acct.AccountId] = p;
                }
                catch (Exception ex)
                {
                    errorMsg = "启动 wechat_decrypt_go 异常：" + ex.Message;
                    return false;
                }
            }

            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(250);
                if (ProbeAccountStatus(acct).ServiceOnline)
                    return true;
            }
            errorMsg = "已启动 wechat_decrypt_go，但端口 " + port + " 暂未响应，请确认数据库文件与密钥匹配";
            return false;
        }

        public static void StopAllManagedDaemons()
        {
            lock (_daemonLock)
            {
                foreach (KeyValuePair<string, Process> kv in _managedDaemons)
                {
                    try
                    {
                        if (kv.Value != null && !kv.Value.HasExited)
                            kv.Value.Kill();
                    }
                    catch { }
                    try
                    {
                        if (kv.Value != null) kv.Value.Dispose();
                    }
                    catch { }
                }
                _managedDaemons.Clear();
            }
        }

        public static Task<WeChatDecryptTestResult> TestAndFetchSessionsAsync(string baseUrl)
        {
            return Task.Run(delegate()
            {
                WeChatDecryptTestResult res = new WeChatDecryptTestResult();
                string norm = NormalizeBaseUrl(baseUrl);
                try
                {
                    using (HttpClient client = new HttpClient())
                    {
                        client.Timeout = TimeSpan.FromSeconds(5);
                        string healthJson = client.GetStringAsync(norm + "/api/health").GetAwaiter().GetResult();
                        Dictionary<string, object> hd = ParseJsonDict(healthJson);
                        if (hd == null || !GetBool(hd, "ok"))
                        {
                            res.ErrorMessage = "服务健康检查未通过：" + norm;
                            return res;
                        }
                        res.AccountId = GetStr(hd, "wxid");
                        res.DbDir = GetStr(hd, "db_dir");
                        res.WeChatBaseDir = GetStr(hd, "wechat_base_dir");
                        res.Port = GetInt(hd, "port", ExtractPortFromBaseUrl(norm, DefaultBasePort));

                        string sessJson = client.GetStringAsync(norm + "/api/sessions").GetAwaiter().GetResult();
                        JavaScriptSerializer js = new JavaScriptSerializer();
                        js.MaxJsonLength = 16 * 1024 * 1024;
                        object[] arr = js.DeserializeObject(sessJson) as object[];
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                                if (item == null) continue;
                                WeChatDecryptSessionInfo si = new WeChatDecryptSessionInfo();
                                si.Username = GetStr(item, "username");
                                si.Name = GetStr(item, "name");
                                si.IsGroup = GetBool(item, "is_group");
                                si.LastTimestamp = GetLong(item, "last_timestamp", 0);
                                if (!string.IsNullOrEmpty(si.Username))
                                    res.Sessions.Add(si);
                            }
                        }
                        res.Success = true;
                    }
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = "无法连接 " + norm + "：" + ex.Message;
                }
                return res;
            });
        }

        public static List<WeChatDecryptAccountConfig> GetConfiguredAccounts(DockConfig cfg)
        {
            if (cfg != null && cfg.WeChatDecryptAccounts != null)
                return cfg.WeChatDecryptAccounts;
            return new List<WeChatDecryptAccountConfig>();
        }

        public static WeChatDecryptAccountConfig FindAccountById(DockConfig cfg, string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return null;
            List<WeChatDecryptAccountConfig> list = GetConfiguredAccounts(cfg);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].AccountId, accountId, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            }
            return null;
        }

        public static WeChatDecryptAccountConfig FindAccountByBaseUrl(DockConfig cfg, string baseUrl)
        {
            string norm = NormalizeBaseUrl(baseUrl);
            List<WeChatDecryptAccountConfig> list = GetConfiguredAccounts(cfg);
            for (int i = 0; i < list.Count; i++)
            {
                WeChatDecryptAccountConfig a = list[i];
                if (a == null) continue;
                string aUrl = NormalizeBaseUrl(string.IsNullOrEmpty(a.BaseUrl) ? BuildBaseUrlForPort(a.Port) : a.BaseUrl);
                if (string.Equals(aUrl, norm, StringComparison.OrdinalIgnoreCase))
                    return a;
            }
            return null;
        }

        public static string GuessWeChatAccountIdForPid(uint pid, List<WeChatDecryptAccountConfig> accounts)
        {
            if (pid == 0 || accounts == null || accounts.Count == 0) return string.Empty;
            try
            {
                for (int i = 0; i < accounts.Count; i++)
                {
                    WeChatDecryptAccountConfig acct = accounts[i];
                    if (acct == null || string.IsNullOrEmpty(acct.DbDir)) continue;
                    HashSet<uint> lockingPids = RestartManagerFileProbe.GetAccountLockingPids(acct.DbDir, true);
                    if (lockingPids.Contains(pid))
                        return acct.AccountId ?? string.Empty;
                }
            }
            catch { }
            return string.Empty;
        }

        public void SyncWithConfig()
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            List<TargetSubscription> subs = BuildSubscriptions(cfg);

            Dictionary<string, List<TargetSubscription>> grouped = new Dictionary<string, List<TargetSubscription>>(StringComparer.OrdinalIgnoreCase);
            StringBuilder sigSb = new StringBuilder();
            for (int i = 0; i < subs.Count; i++)
            {
                TargetSubscription s = subs[i];
                List<TargetSubscription> bucket;
                if (!grouped.TryGetValue(s.BaseUrl, out bucket))
                {
                    bucket = new List<TargetSubscription>();
                    grouped[s.BaseUrl] = bucket;
                }
                bucket.Add(s);
                sigSb.Append(s.AppId).Append('|').Append(s.AccountId).Append('|').Append(s.BaseUrl).Append('|')
                     .Append(s.TargetTalker).Append('|').Append(s.TargetGroupName).Append(';');
            }
            string sig = sigSb.ToString();

            List<StreamRunner> toStop = new List<StreamRunner>();
            List<string> toStartUrls = new List<string>();
            lock (_stateLock)
            {
                if (string.Equals(_activeSignature, sig, StringComparison.Ordinal) &&
                    _runners.Count == grouped.Count)
                {
                    return;
                }
                _activeSignature = sig;
                _subsByBaseUrl.Clear();
                foreach (KeyValuePair<string, List<TargetSubscription>> kv in grouped)
                {
                    _subsByBaseUrl[kv.Key] = kv.Value;
                }

                List<string> removeKeys = new List<string>();
                foreach (KeyValuePair<string, StreamRunner> kv in _runners)
                {
                    if (!grouped.ContainsKey(kv.Key))
                    {
                        toStop.Add(kv.Value);
                        removeKeys.Add(kv.Key);
                    }
                }
                for (int i = 0; i < removeKeys.Count; i++) _runners.Remove(removeKeys[i]);

                foreach (string url in grouped.Keys)
                {
                    if (!_runners.ContainsKey(url))
                        toStartUrls.Add(url);
                }
            }

            for (int i = 0; i < toStop.Count; i++)
            {
                CancelRunner(toStop[i]);
            }

            if (grouped.Count == 0)
            {
                SetGlobalState(WeChatDecryptConnectionState.Disconnected, "未有已启用的独立聊天窗口采集任务");
                return;
            }

            for (int i = 0; i < toStartUrls.Count; i++)
            {
                string url = toStartUrls[i];
                StreamRunner runner = new StreamRunner();
                runner.BaseUrl = url;
                runner.Cts = new CancellationTokenSource();
                string capturedUrl = url;
                CancellationToken ct = runner.Cts.Token;
                lock (_stateLock)
                {
                    _runners[capturedUrl] = runner;
                }
                runner.LoopTask = Task.Run(delegate() { RunSseLoop(capturedUrl, runner, ct); });
            }
        }

        private List<TargetSubscription> BuildSubscriptions(DockConfig cfg)
        {
            List<TargetSubscription> list = new List<TargetSubscription>();
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || cfg.Apps == null)
                return list;

            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppItemConfig app = cfg.Apps[i];
                if (app == null || !app.Enabled || app.IsWebView || app.IsEphemeralSplit) continue;
                if (app.ChatCollector == null || !app.ChatCollector.Enabled) continue;

                // HARD BOUNDARY: Only allow capture for popped-out standalone Chat windows (WindowRole == Chat).
                // Never capture across an entire main WeChat window.
                WindowRole role = _resolveRole != null ? _resolveRole(app) : WindowRoleHelper.Parse(app.WindowRole);
                if (role != WindowRole.Chat) continue;

                string talker = (app.ChatCollector.WeChatDecryptTargetTalker ?? string.Empty).Trim();
                string gname = (app.ChatCollector.WeChatDecryptTargetGroupName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(talker) && string.IsNullOrEmpty(gname)) continue;

                string acctId = (app.ChatCollector.WeChatDecryptAccountId ?? string.Empty).Trim();
                string baseUrl = (app.ChatCollector.WeChatDecryptBaseUrl ?? string.Empty).Trim();
                WeChatDecryptAccountConfig acct = null;
                if (!string.IsNullOrEmpty(acctId))
                    acct = FindAccountById(cfg, acctId);
                if (acct == null && !string.IsNullOrEmpty(baseUrl))
                    acct = FindAccountByBaseUrl(cfg, baseUrl);
                if (string.IsNullOrEmpty(baseUrl) && acct != null)
                    baseUrl = string.IsNullOrEmpty(acct.BaseUrl) ? BuildBaseUrlForPort(acct.Port) : acct.BaseUrl;
                if (string.IsNullOrEmpty(baseUrl))
                    baseUrl = DefaultBaseUrl;

                // Strict multi-account PID check when the embedded chat window is currently alive
                ManagedAppState st = _getState != null ? _getState(app.Id) : null;
                if (st != null && st.Pane != null && st.Pane.IsValid && st.Pane.ChildPid > 0)
                {
                    string guessed = GuessWeChatAccountIdForPid(st.Pane.ChildPid, GetConfiguredAccounts(cfg));
                    if (!string.IsNullOrEmpty(guessed) && !string.IsNullOrEmpty(acctId) &&
                        !string.Equals(guessed, acctId, StringComparison.OrdinalIgnoreCase))
                    {
                        Logger.Info(string.Format(
                            "WeChatDecryptClient: skip mismatched PID account for {0} (bound={1}, pidAcct={2})",
                            app.Name, acctId, guessed));
                        continue;
                    }
                }

                TargetSubscription sub = new TargetSubscription();
                sub.AppId = app.Id;
                sub.WindowName = string.IsNullOrEmpty(app.Name) ? app.ProcessName : app.Name;
                sub.AccountId = acct != null ? acct.AccountId : acctId;
                sub.BaseUrl = NormalizeBaseUrl(baseUrl);
                sub.WeChatBaseDir = acct != null ? (acct.WeChatBaseDir ?? string.Empty) : string.Empty;
                sub.TargetTalker = talker;
                sub.TargetGroupName = gname;
                list.Add(sub);
            }
            return list;
        }

        private void RunSseLoop(string baseUrl, StreamRunner runner, CancellationToken ct)
        {
            int backoffSec = 2;
            while (!ct.IsCancellationRequested && !_disposed)
            {
                try
                {
                    DockConfig cfg = _getConfig != null ? _getConfig() : null;
                    WeChatDecryptAccountConfig acct = FindAccountByBaseUrl(cfg, baseUrl);
                    if (acct != null && acct.AutoStart)
                    {
                        string startErr;
                        EnsureAccountDaemonRunning(cfg, acct, out startErr);
                    }

                    SetGlobalState(WeChatDecryptConnectionState.Connecting, "正在连接 " + baseUrl);
                    string streamUrl = baseUrl + "/stream";

                    using (HttpClient client = new HttpClient())
                    {
                        client.Timeout = Timeout.InfiniteTimeSpan;
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, streamUrl))
                        using (HttpResponseMessage resp = client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult())
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                runner.Connected = false;
                                SetGlobalState(WeChatDecryptConnectionState.WaitingService, "等待解密服务：" + baseUrl);
                                RaiseError("wechat_decrypt_go", "SSE 返回 HTTP " + (int)resp.StatusCode + " (" + baseUrl + ")");
                                WaitWithCancel(backoffSec, ct);
                                backoffSec = Math.Min(15, backoffSec + 2);
                                continue;
                            }

                            runner.Connected = true;
                            backoffSec = 2;
                            SetGlobalState(WeChatDecryptConnectionState.Connected, "已连接 " + baseUrl);
                            RaiseRecovered("wechat_decrypt_go");

                            using (Stream st = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                            using (StreamReader reader = new StreamReader(st, Encoding.UTF8))
                            {
                                StringBuilder dataBuf = new StringBuilder();
                                while (!ct.IsCancellationRequested && !_disposed)
                                {
                                    string line = reader.ReadLine();
                                    if (line == null) break;
                                    if (line.Length == 0)
                                    {
                                        if (dataBuf.Length > 0)
                                        {
                                            string json = dataBuf.ToString();
                                            dataBuf.Clear();
                                            HandleSseMessage(baseUrl, json, ct);
                                        }
                                        continue;
                                    }
                                    if (line.StartsWith(":", StringComparison.Ordinal))
                                    {
                                        continue; // heartbeat comment ": hb"
                                    }
                                    if (line.StartsWith("data:", StringComparison.Ordinal))
                                    {
                                        string chunk = line.Substring(5).TrimStart();
                                        if (dataBuf.Length > 0) dataBuf.Append('\n');
                                        dataBuf.Append(chunk);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    runner.Connected = false;
                    if (!ct.IsCancellationRequested && !_disposed)
                    {
                        SetGlobalState(WeChatDecryptConnectionState.WaitingService, "连接断开，准备重连 " + baseUrl);
                        Logger.Info("WeChatDecryptClient SSE error (" + baseUrl + "): " + ex.Message);
                        WaitWithCancel(backoffSec, ct);
                        backoffSec = Math.Min(15, backoffSec + 2);
                    }
                }
            }
            runner.Connected = false;
        }

        private void HandleSseMessage(string sourceBaseUrl, string json, CancellationToken ct)
        {
            Dictionary<string, object> msg = ParseJsonDict(json);
            if (msg == null) return;

            string username = GetStr(msg, "username");
            string chatName = GetStr(msg, "chat");
            string sender = GetStr(msg, "sender");
            string content = GetStr(msg, "content");
            long tsUnix = GetLong(msg, "timestamp", 0);
            int msgType = GetInt(msg, "msg_type", 0);
            Dictionary<string, object> rich = GetDict(msg, "rich");

            DateTime tsLocal = tsUnix > 1000000000L
                ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(tsUnix).ToLocalTime()
                : DateTime.Now;

            List<TargetSubscription> matched = new List<TargetSubscription>();
            lock (_stateLock)
            {
                List<TargetSubscription> bucket;
                if (!_subsByBaseUrl.TryGetValue(sourceBaseUrl, out bucket) || bucket == null) return;
                for (int i = 0; i < bucket.Count; i++)
                {
                    TargetSubscription sub = bucket[i];
                    bool hit = false;
                    if (!string.IsNullOrEmpty(sub.TargetTalker))
                    {
                        hit = string.Equals(sub.TargetTalker, username, StringComparison.OrdinalIgnoreCase);
                    }
                    else if (!string.IsNullOrEmpty(sub.TargetGroupName))
                    {
                        hit = string.Equals(sub.TargetGroupName, chatName, StringComparison.OrdinalIgnoreCase);
                    }
                    if (hit) matched.Add(sub);
                }
            }
            if (matched.Count == 0) return;

            string cleanText = (content ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            string cleanSender = (sender ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            string msgKey = ComputeSha256Hex(string.Format("{0}|{1}|{2}|{3}|{4}", tsUnix, msgType, username, cleanSender, cleanText));

            for (int i = 0; i < matched.Count; i++)
            {
                TargetSubscription sub = matched[i];
                AppendMessageForSub(sub, tsLocal, msgKey, cleanSender, cleanText);

                if (rich != null)
                {
                    string richType = GetStr(rich, "type");
                    string localPath = GetStr(rich, "local_path");
                    string richUrl = GetStr(rich, "url");
                    string title = GetStr(rich, "title");

                    if (string.Equals(richType, "image", StringComparison.OrdinalIgnoreCase))
                    {
                        SaveImageAssetForSub(sub, tsLocal, localPath, richUrl, msgKey, ct);
                    }
                    else if (string.Equals(richType, "file", StringComparison.OrdinalIgnoreCase))
                    {
                        SaveDocumentAssetForSub(sub, tsLocal, localPath, title, msgKey, ct);
                    }
                }

                lock (_stateLock)
                {
                    _lastEventLocal = tsLocal;
                    _lastActivityByApp[sub.AppId] = tsLocal;
                }
                Action<string, string> h = MessageCaptured;
                if (h != null) h(sub.AppId, cleanText);
            }
        }

        private void AppendMessageForSub(TargetSubscription sub, DateTime tsLocal, string msgKey, string sender, string text)
        {
            AppDedupCache cache = GetOrCreateDedupCache(sub.AppId);
            lock (cache)
            {
                EnsureCacheLoadedLocked(sub.AppId, cache);
                if (cache.MessageKeys.Contains(msgKey)) return;
                AddMessageKeyLocked(cache, msgKey);
            }
            try
            {
                string line = string.Format(
                    "{0}\t{1}\t{2}\t{3}\r\n",
                    tsLocal.Ticks,
                    msgKey,
                    sender ?? string.Empty,
                    text ?? string.Empty);
                File.AppendAllText(GetMessagesLogPath(sub.AppId), line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient append message failed for " + sub.AppId, ex);
            }
        }

        private void SaveImageAssetForSub(
            TargetSubscription sub,
            DateTime tsLocal,
            string localPath,
            string richUrl,
            string logicalKey,
            CancellationToken ct)
        {
            try
            {
                string tempFile = null;
                bool deleteTemp = false;
                if (!string.IsNullOrEmpty(localPath) && File.Exists(localPath))
                {
                    tempFile = localPath;
                }
                else if (!string.IsNullOrEmpty(richUrl))
                {
                    string dlUrl = richUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? richUrl
                        : (sub.BaseUrl + (richUrl.StartsWith("/") ? richUrl : ("/" + richUrl)));
                    for (int attempt = 0; attempt < 3 && !ct.IsCancellationRequested; attempt++)
                    {
                        try
                        {
                            using (HttpClient client = new HttpClient())
                            {
                                client.Timeout = TimeSpan.FromSeconds(10);
                                byte[] bytes = client.GetByteArrayAsync(dlUrl).GetAwaiter().GetResult();
                                if (bytes != null && bytes.Length > 0)
                                {
                                    string ext = Path.GetExtension(richUrl);
                                    if (string.IsNullOrEmpty(ext)) ext = ".jpg";
                                    tempFile = Path.Combine(Path.GetTempPath(), "gc_wdg_img_" + Guid.NewGuid().ToString("N") + ext);
                                    File.WriteAllBytes(tempFile, bytes);
                                    deleteTemp = true;
                                    break;
                                }
                            }
                        }
                        catch
                        {
                            if (attempt < 2) WaitWithCancel(2, ct);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(tempFile) && File.Exists(tempFile))
                {
                    try
                    {
                        SaveMediaCopy(sub.AppId, tsLocal, "images", tempFile, Path.GetFileName(tempFile), logicalKey);
                    }
                    finally
                    {
                        if (deleteTemp)
                        {
                            try { File.Delete(tempFile); } catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient SaveImageAsset failed for " + sub.AppId, ex);
            }
        }

        private void SaveDocumentAssetForSub(
            TargetSubscription sub,
            DateTime tsLocal,
            string localPath,
            string fileTitle,
            string logicalKey,
            CancellationToken ct)
        {
            try
            {
                string src = null;
                if (!string.IsNullOrEmpty(localPath) && File.Exists(localPath))
                {
                    src = localPath;
                }
                else if (!string.IsNullOrEmpty(sub.WeChatBaseDir) && !string.IsNullOrEmpty(fileTitle))
                {
                    string safeTitle = Path.GetFileName(fileTitle.Trim());
                    for (int attempt = 0; attempt < 3 && !ct.IsCancellationRequested; attempt++)
                    {
                        string monthDir = Path.Combine(sub.WeChatBaseDir, "msg", "file", tsLocal.ToString("yyyy-MM"));
                        string cand1 = Path.Combine(monthDir, safeTitle);
                        if (File.Exists(cand1)) { src = cand1; break; }
                        string prevMonthDir = Path.Combine(sub.WeChatBaseDir, "msg", "file", tsLocal.AddMonths(-1).ToString("yyyy-MM"));
                        string cand2 = Path.Combine(prevMonthDir, safeTitle);
                        if (File.Exists(cand2)) { src = cand2; break; }
                        if (attempt < 2) WaitWithCancel(2, ct);
                    }
                }

                if (!string.IsNullOrEmpty(src) && File.Exists(src))
                {
                    string origName = !string.IsNullOrEmpty(fileTitle) ? Path.GetFileName(fileTitle) : Path.GetFileName(src);
                    SaveMediaCopy(sub.AppId, tsLocal, "files", src, origName, logicalKey);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient SaveDocumentAsset failed for " + sub.AppId, ex);
            }
        }

        private void SaveMediaCopy(
            string appId,
            DateTime tsLocal,
            string subFolder,
            string srcPath,
            string originalFileName,
            string logicalKey)
        {
            try
            {
                string shaHex;
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(srcPath))
                {
                    shaHex = BytesToHexLower(sha.ComputeHash(fs));
                }

                AppDedupCache cache = GetOrCreateDedupCache(appId);
                lock (cache)
                {
                    EnsureCacheLoadedLocked(appId, cache);
                    if (cache.FileSha256s.Contains(shaHex)) return;
                    cache.FileSha256s.Add(shaHex);
                }

                string stageDir = GetAppStagingDir(appId);
                string targetDir = Path.Combine(stageDir, subFolder);
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                string safeOrig = SanitizeFolderName(Path.GetFileNameWithoutExtension(originalFileName ?? "file"));
                string ext = Path.GetExtension(originalFileName ?? srcPath);
                if (string.IsNullOrEmpty(ext)) ext = Path.GetExtension(srcPath);
                string shortHash = shaHex.Length >= 8 ? shaHex.Substring(0, 8) : shaHex;
                string destName = string.Format("{0:HHmmss}_{1}_{2}{3}", tsLocal, safeOrig, shortHash, ext);
                string destAbs = Path.Combine(targetDir, destName);

                File.Copy(srcPath, destAbs, true);
                long sz = new FileInfo(destAbs).Length;

                StagedFileRecord rec = new StagedFileRecord();
                rec.TimestampTicksLocal = tsLocal.Ticks;
                rec.Category = subFolder;
                rec.Sha256 = shaHex;
                rec.LogicalKey = logicalKey ?? string.Empty;
                rec.StoredRelativePath = subFolder + "/" + destName;
                rec.OriginalFileName = originalFileName ?? destName;
                rec.SizeBytes = sz;

                string line = string.Format(
                    "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\r\n",
                    rec.TimestampTicksLocal,
                    rec.Category,
                    rec.Sha256,
                    (rec.LogicalKey ?? string.Empty).Replace("\t", " "),
                    (rec.StoredRelativePath ?? string.Empty).Replace("\t", " "),
                    (rec.OriginalFileName ?? string.Empty).Replace("\t", " "),
                    rec.SizeBytes);
                File.AppendAllText(GetFilesIndexPath(appId), line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient SaveMediaCopy failed for " + appId, ex);
            }
        }

        public static List<StagedChatMessage> QueryMessagesForRange(string appId, DateTime startLocal, DateTime endLocal)
        {
            List<StagedChatMessage> result = new List<StagedChatMessage>();
            try
            {
                string path = GetMessagesLogPath(appId);
                if (!File.Exists(path)) return result;
                long sTicks = startLocal.Ticks;
                long eTicks = endLocal.Ticks;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split(new char[] { '\t' }, 4);
                    if (parts.Length < 3) continue;
                    long ticks;
                    if (!long.TryParse(parts[0], out ticks)) continue;
                    if (ticks < sTicks || ticks > eTicks) continue;

                    StagedChatMessage m = new StagedChatMessage();
                    m.TimestampTicksLocal = ticks;
                    m.Hash = parts[1];
                    if (parts.Length >= 4)
                    {
                        m.Sender = parts[2];
                        m.Text = parts[3];
                    }
                    else
                    {
                        m.Sender = string.Empty;
                        m.Text = parts[2];
                    }
                    result.Add(m);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient query messages failed for " + appId, ex);
            }
            return result;
        }

        public static int ExportMarkdownForRange(string appId, string windowName, DateTime startLocal, DateTime endLocal, string outputMdPath)
        {
            List<StagedChatMessage> msgs = QueryMessagesForRange(appId, startLocal, endLocal);
            if (msgs.Count == 0) return 0;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("# {0} 聊天记录 ({1:yyyy-MM-dd HH:mm} - {2:HH:mm})\r\n\r\n", windowName, startLocal, endLocal);
            sb.AppendFormat("> 采集时间：{0:yyyy-MM-dd HH:mm:ss}（系统本地时间） · 共 {1} 条记录\r\n\r\n", DateTime.Now, msgs.Count);
            for (int i = 0; i < msgs.Count; i++)
            {
                DateTime ts = new DateTime(msgs[i].TimestampTicksLocal);
                if (!string.IsNullOrEmpty(msgs[i].Sender))
                {
                    sb.AppendFormat("- **[{0:HH:mm}] {1}**：{2}\r\n", ts, msgs[i].Sender, msgs[i].Text);
                }
                else
                {
                    sb.AppendFormat("- **[{0:HH:mm}]**：{1}\r\n", ts, msgs[i].Text);
                }
            }
            string dir = Path.GetDirectoryName(outputMdPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outputMdPath, sb.ToString(), new UTF8Encoding(true));
            return msgs.Count;
        }

        public static List<StagedFileRecord> QueryStagedFiles(string appId, DateTime startLocal, DateTime endLocal)
        {
            Dictionary<string, StagedFileRecord> latestByPath = new Dictionary<string, StagedFileRecord>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = GetFilesIndexPath(appId);
                if (!File.Exists(path)) return new List<StagedFileRecord>();
                string stageDir = GetAppStagingDir(appId);
                long sTicks = startLocal.Ticks;
                long eTicks = endLocal.Ticks;

                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    StagedFileRecord rec = ParseIndexLine(lines[i]);
                    if (rec == null) continue;
                    if (rec.TimestampTicksLocal < sTicks || rec.TimestampTicksLocal > eTicks) continue;
                    string abs = Path.Combine(stageDir, rec.StoredRelativePath.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(abs)) continue;
                    string key = !string.IsNullOrEmpty(rec.Sha256) ? rec.Sha256 : rec.StoredRelativePath;
                    latestByPath[key] = rec;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("WeChatDecryptClient query files failed for " + appId, ex);
            }
            return new List<StagedFileRecord>(latestByPath.Values);
        }

        private static StagedFileRecord ParseIndexLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] p = line.Split('\t');
            if (p.Length < 7) return null;
            long ticks;
            long sz;
            if (!long.TryParse(p[0], out ticks)) return null;
            if (!long.TryParse(p[6], out sz)) sz = 0;
            StagedFileRecord rec = new StagedFileRecord();
            rec.TimestampTicksLocal = ticks;
            rec.Category = p[1];
            rec.Sha256 = p[2];
            rec.LogicalKey = p[3];
            rec.StoredRelativePath = p[4];
            rec.OriginalFileName = p[5];
            rec.SizeBytes = sz;
            return rec;
        }

        private AppDedupCache GetOrCreateDedupCache(string appId)
        {
            lock (_stateLock)
            {
                AppDedupCache cache;
                if (!_dedupCaches.TryGetValue(appId, out cache))
                {
                    cache = new AppDedupCache();
                    _dedupCaches[appId] = cache;
                }
                return cache;
            }
        }

        private static void EnsureCacheLoadedLocked(string appId, AppDedupCache cache)
        {
            if (cache.Loaded) return;
            cache.Loaded = true;
            try
            {
                string msgPath = GetMessagesLogPath(appId);
                if (File.Exists(msgPath))
                {
                    string[] lines = File.ReadAllLines(msgPath, Encoding.UTF8);
                    int start = Math.Max(0, lines.Length - MaxFingerprintsPerApp);
                    for (int i = start; i < lines.Length; i++)
                    {
                        string[] parts = lines[i].Split(new char[] { '\t' }, 3);
                        if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                            AddMessageKeyLocked(cache, parts[1]);
                    }
                }
                string idxPath = GetFilesIndexPath(appId);
                if (File.Exists(idxPath))
                {
                    string[] lines = File.ReadAllLines(idxPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        StagedFileRecord rec = ParseIndexLine(lines[i]);
                        if (rec != null && !string.IsNullOrEmpty(rec.Sha256))
                            cache.FileSha256s.Add(rec.Sha256);
                    }
                }
            }
            catch { }
        }

        private static void AddMessageKeyLocked(AppDedupCache cache, string key)
        {
            if (string.IsNullOrEmpty(key) || cache.MessageKeys.Contains(key)) return;
            cache.MessageKeys.Add(key);
            cache.MessageOrder.Enqueue(key);
            while (cache.MessageOrder.Count > MaxFingerprintsPerApp)
            {
                string old = cache.MessageOrder.Dequeue();
                cache.MessageKeys.Remove(old);
            }
        }

        private void SetGlobalState(WeChatDecryptConnectionState st, string message)
        {
            bool changed;
            int activeCount;
            lock (_stateLock)
            {
                changed = (_connState != st) || !string.Equals(_connMessage, message ?? string.Empty, StringComparison.Ordinal);
                _connState = st;
                _connMessage = message ?? string.Empty;
                activeCount = 0;
                foreach (KeyValuePair<string, StreamRunner> kv in _runners)
                {
                    if (kv.Value != null && kv.Value.Connected) activeCount++;
                }
            }
            if (changed)
            {
                Action<WeChatDecryptStatusSnapshot> h = ConnectionStateChanged;
                if (h != null)
                {
                    WeChatDecryptStatusSnapshot snap = new WeChatDecryptStatusSnapshot();
                    snap.State = st;
                    snap.Message = message ?? string.Empty;
                    snap.LastEventLocal = _lastEventLocal;
                    snap.ActiveStreamCount = activeCount;
                    h(snap);
                }
            }
        }

        private void RaiseError(string key, string err)
        {
            Action<string, string> h = ErrorOccurred;
            if (h != null) h(key, err);
        }

        private void RaiseRecovered(string key)
        {
            Action<string> h = Recovered;
            if (h != null) h(key);
        }

        private static void CancelRunner(StreamRunner r)
        {
            if (r == null) return;
            r.Connected = false;
            try
            {
                if (r.Cts != null)
                {
                    r.Cts.Cancel();
                    r.Cts.Dispose();
                }
            }
            catch { }
        }

        private static Dictionary<string, object> ParseJsonDict(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                return js.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return string.Empty;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return string.Empty;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null || string.IsNullOrEmpty(key)) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static long GetLong(Dictionary<string, object> d, string key, long fallback)
        {
            if (d == null || string.IsNullOrEmpty(key)) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }

        private static string ComputeSha256Hex(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
                return BytesToHexLower(sha.ComputeHash(bytes));
            }
        }

        private static string BytesToHexLower(byte[] hash)
        {
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        private static void WaitWithCancel(int seconds, CancellationToken ct)
        {
            if (seconds <= 0) return;
            try { ct.WaitHandle.WaitOne(seconds * 1000); }
            catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            List<StreamRunner> all = new List<StreamRunner>();
            lock (_stateLock)
            {
                foreach (KeyValuePair<string, StreamRunner> kv in _runners)
                    all.Add(kv.Value);
                _runners.Clear();
            }
            for (int i = 0; i < all.Count; i++) CancelRunner(all[i]);
            StopAllManagedDaemons();
        }
    }
}
