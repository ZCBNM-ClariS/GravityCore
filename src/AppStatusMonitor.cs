using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace WindowDockHub
{
    public class AppStatusMonitor : IDisposable
    {
        private class AiTrackState
        {
            public AppWorkStatus RawStatus = AppWorkStatus.Idle;
            public AppWorkStatus EffectiveStatus = AppWorkStatus.Idle;
            public bool HasUnreadDone;
            public bool ShowingTransientDone;
            public DateTime TransientDoneUntilUtc = DateTime.MinValue;
            public DateTime WorkingSinceUtc = DateTime.MinValue;
            public long AckDoneSeq;
            public long LastSeenDoneSeq;
            public bool BaselineInitialized;
        }

        [DataContract]
        private class AntigravityStatusFileModel
        {
            [DataMember(Name = "updatedAt")]
            public long UpdatedAt { get; set; }

            [DataMember(Name = "sessions")]
            public Dictionary<string, AntigravitySessionModel> Sessions { get; set; }
        }

        [DataContract]
        private class AntigravitySessionModel
        {
            [DataMember(Name = "state")]
            public string State { get; set; }

            [DataMember(Name = "updatedAt")]
            public long UpdatedAt { get; set; }

            [DataMember(Name = "doneSeq")]
            public long DoneSeq { get; set; }
        }

        private readonly object _lock = new object();
        private readonly Func<List<ManagedAppState>> _getAppsSnapshot;
        private readonly Func<string, bool> _isAppBeingViewed;
        private readonly Action<Dictionary<string, AppWorkStatus>> _onStatusesUpdated;

        private readonly Dictionary<string, AiTrackState> _aiStates = new Dictionary<string, AiTrackState>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AppWorkStatus> _lastEmitted = new Dictionary<string, AppWorkStatus>(StringComparer.OrdinalIgnoreCase);

        private FileSystemWatcher _agyWatcher;
        private Timer _pollTimer;
        private int _tickBusy;
        private bool _disposed;

        // Antigravity hook snapshot
        private string _agyRawState = "idle";
        private long _agyMaxDoneSeq;
        private bool _agyBaselineSet;
        private long _agyAckDoneSeq;

        // Gemini desktop log tailing
        private string _geminiLogPath;
        private long _geminiLogOffset;
        private bool _geminiLogInitialized;
        private AppWorkStatus _geminiLogState = AppWorkStatus.Idle;
        private long _geminiLogDoneSeq;
        private DateTime _geminiLogWorkingSinceUtc = DateTime.MinValue;

        // FlClash probing cache
        private DateTime _flClashPrefsMtime = DateTime.MinValue;
        private int _flClashPort = 7890;
        private string _flClashTunDevice = "FlClash";
        private int _flClashPortFailCount;
        private int _flClashTickCounter;
        private AppWorkStatus _flClashCachedStatus = AppWorkStatus.Idle;

        private static readonly Regex IsoTimeRegex = new Regex(@"\[(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z?)\]", RegexOptions.Compiled);
        private static readonly Regex MixedPortRegex = new Regex("\"mixed-port\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex TunDeviceRegex = new Regex("\"device\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex ProxyPortRegex = new Regex(@":(\d{2,5})(?:\b|$)", RegexOptions.Compiled);
        private static readonly Regex JsonDoneSeqRegex = new Regex("\"doneSeq\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex JsonSessionBlockRegex = new Regex("\"state\"\\s*:\\s*\"([^\"]+)\"[^}]*\"updatedAt\"\\s*:\\s*(\\d+)(?:[^}]*\"doneSeq\"\\s*:\\s*(\\d+))?", RegexOptions.Compiled);

        public AppStatusMonitor(
            Func<List<ManagedAppState>> getAppsSnapshot,
            Func<string, bool> isAppBeingViewed,
            Action<Dictionary<string, AppWorkStatus>> onStatusesUpdated)
        {
            _getAppsSnapshot = getAppsSnapshot;
            _isAppBeingViewed = isAppBeingViewed;
            _onStatusesUpdated = onStatusesUpdated;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _geminiLogPath = Path.Combine(localAppData, @"Google\Gemini\logs\gemini.log");
        }

        public void Start()
        {
            if (_disposed) return;

            try
            {
                string statusDir = AppPaths.StatusDir;
                if (!Directory.Exists(statusDir)) Directory.CreateDirectory(statusDir);

                // Initialize Antigravity baseline so old historical sessions don't light up blue dot
                ReadAntigravityStatusFile(true);

                _agyWatcher = new FileSystemWatcher(statusDir);
                _agyWatcher.Filter = "antigravity.json";
                _agyWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime;
                _agyWatcher.Changed += OnAgyFileChanged;
                _agyWatcher.Created += OnAgyFileChanged;
                _agyWatcher.Renamed += OnAgyFileRenamed;
                _agyWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                Logger.Error("AppStatusMonitor FileSystemWatcher init failed", ex);
            }

            // Initialize Gemini log tailing at EOF (checking last 8KB for active turn_lifecycle=start)
            InitGeminiLogTail();

            _pollTimer = new Timer(PollTick, null, 250, 500);
        }

        private void OnAgyFileChanged(object sender, FileSystemEventArgs e)
        {
            ScheduleImmediateEval();
        }

        private void OnAgyFileRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleImmediateEval();
        }

        private void ScheduleImmediateEval()
        {
            if (_disposed) return;
            Task.Factory.StartNew(delegate()
            {
                try
                {
                    if (_disposed) return;
                    ReadAntigravityStatusFile(false);
                    EvaluateAndEmit(false);
                }
                catch { }
            });
        }

        private void PollTick(object state)
        {
            if (_disposed) return;
            if (Interlocked.CompareExchange(ref _tickBusy, 1, 0) != 0) return;

            try
            {
                ReadAntigravityStatusFile(false);
                TailGeminiLog();

                _flClashTickCounter++;
                bool checkFlClash = (_flClashTickCounter == 1 || _flClashTickCounter >= 3);
                if (checkFlClash)
                {
                    _flClashTickCounter = 1;
                    _flClashCachedStatus = ProbeFlClashStatus();
                }

                EvaluateAndEmit(false);
            }
            catch (Exception ex)
            {
                Logger.Error("AppStatusMonitor tick error", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _tickBusy, 0);
            }
        }

        public void ReportWebViewStatus(string appId, AppWorkStatus status)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            lock (_lock)
            {
                AiTrackState ai = GetOrCreateAiState(appId);
                if (status == AppWorkStatus.Done)
                {
                    long seq = DateTime.UtcNow.Ticks;
                    HandleAiDoneEvent(appId, ai, seq);
                }
                else if (status == AppWorkStatus.Working)
                {
                    if (ai.RawStatus != AppWorkStatus.Working)
                        ai.WorkingSinceUtc = DateTime.UtcNow;
                    ai.RawStatus = AppWorkStatus.Working;
                    ai.ShowingTransientDone = false;
                }
                else if (status == AppWorkStatus.Waiting)
                {
                    ai.RawStatus = AppWorkStatus.Waiting;
                    ai.ShowingTransientDone = false;
                }
                else
                {
                    ai.RawStatus = AppWorkStatus.Idle;
                    ai.WorkingSinceUtc = DateTime.MinValue;
                }
            }
            EvaluateAndEmit(false);
        }

        public void MarkAppViewed(string appId)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            bool changed = false;
            lock (_lock)
            {
                AiTrackState ai;
                if (_aiStates.TryGetValue(appId, out ai))
                {
                    if (ai.HasUnreadDone)
                    {
                        ai.HasUnreadDone = false;
                        ai.AckDoneSeq = Math.Max(ai.AckDoneSeq, ai.LastSeenDoneSeq);
                        if (ai.EffectiveStatus == AppWorkStatus.Done && !ai.ShowingTransientDone)
                        {
                            ai.EffectiveStatus = AppWorkStatus.Idle;
                            changed = true;
                        }
                    }
                }

                // Also advance Antigravity ack sequence if this is an Antigravity app
                List<ManagedAppState> apps = SafeGetApps();
                for (int i = 0; i < apps.Count; i++)
                {
                    if (apps[i].Config != null &&
                        string.Equals(apps[i].Config.Id, appId, StringComparison.OrdinalIgnoreCase) &&
                        AppStatusHelper.DetectKind(apps[i].Config) == AppStatusKind.Antigravity)
                    {
                        if (_agyMaxDoneSeq > _agyAckDoneSeq)
                        {
                            _agyAckDoneSeq = _agyMaxDoneSeq;
                            changed = true;
                        }
                        break;
                    }
                }
            }
            if (changed) EvaluateAndEmit(false);
        }

        public void NotifyAppRunningChanged(string appId, bool isRunning)
        {
            if (_disposed || string.IsNullOrEmpty(appId)) return;
            if (!isRunning)
            {
                lock (_lock)
                {
                    AiTrackState ai;
                    if (_aiStates.TryGetValue(appId, out ai))
                    {
                        ai.RawStatus = AppWorkStatus.Idle;
                        ai.EffectiveStatus = AppWorkStatus.Idle;
                        ai.HasUnreadDone = false;
                        ai.ShowingTransientDone = false;
                        ai.TransientDoneUntilUtc = DateTime.MinValue;
                        ai.WorkingSinceUtc = DateTime.MinValue;
                        ai.AckDoneSeq = Math.Max(ai.AckDoneSeq, ai.LastSeenDoneSeq);
                    }
                    _lastEmitted[appId] = AppWorkStatus.Idle;
                }
                EvaluateAndEmit(true);
            }
        }

        private List<ManagedAppState> SafeGetApps()
        {
            if (_getAppsSnapshot == null) return new List<ManagedAppState>();
            try { return _getAppsSnapshot() ?? new List<ManagedAppState>(); }
            catch { return new List<ManagedAppState>(); }
        }

        private bool SafeIsViewed(string appId)
        {
            if (_isAppBeingViewed == null || string.IsNullOrEmpty(appId)) return false;
            try { return _isAppBeingViewed(appId); }
            catch { return false; }
        }

        private AiTrackState GetOrCreateAiState(string appId)
        {
            AiTrackState ai;
            if (!_aiStates.TryGetValue(appId, out ai))
            {
                ai = new AiTrackState();
                _aiStates[appId] = ai;
            }
            return ai;
        }

        private void HandleAiDoneEvent(string appId, AiTrackState ai, long doneSeq)
        {
            if (doneSeq <= ai.LastSeenDoneSeq) return;
            ai.LastSeenDoneSeq = doneSeq;
            ai.RawStatus = AppWorkStatus.Idle;
            ai.WorkingSinceUtc = DateTime.MinValue;

            if (!ai.BaselineInitialized)
            {
                ai.AckDoneSeq = doneSeq;
                ai.BaselineInitialized = true;
                return;
            }

            if (SafeIsViewed(appId))
            {
                // User is watching this app: briefly show blue dot for 3 seconds then fade out
                ai.HasUnreadDone = false;
                ai.ShowingTransientDone = true;
                ai.TransientDoneUntilUtc = DateTime.UtcNow.AddSeconds(3);
                ai.AckDoneSeq = Math.Max(ai.AckDoneSeq, doneSeq);
            }
            else
            {
                // Background / unfocused: keep blue dot until user switches back
                ai.HasUnreadDone = true;
                ai.ShowingTransientDone = false;
                ai.TransientDoneUntilUtc = DateTime.MinValue;
            }
        }

        private void ReadAntigravityStatusFile(bool isBaseline)
        {
            string filePath = AppPaths.AntigravityStatusFile;
            if (!File.Exists(filePath)) return;

            string json = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        json = sr.ReadToEnd();
                    }
                    break;
                }
                catch
                {
                    Thread.Sleep(25);
                }
            }
            if (string.IsNullOrEmpty(json)) return;

            long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            bool hasWaiting = false;
            bool hasWorking = false;
            long maxDone = 0;

            try
            {
                // Manual lightweight regex parse avoids DataContract dictionary quirks on .NET 4.x
                MatchCollection matches = JsonSessionBlockRegex.Matches(json);
                if (matches.Count > 0)
                {
                    for (int i = 0; i < matches.Count; i++)
                    {
                        string st = matches[i].Groups[1].Value;
                        long upd = 0;
                        long.TryParse(matches[i].Groups[2].Value, out upd);
                        long dSeq = 0;
                        if (matches[i].Groups[3].Success)
                            long.TryParse(matches[i].Groups[3].Value, out dSeq);

                        long ageMs = nowMs - upd;
                        if (string.Equals(st, "waiting", StringComparison.OrdinalIgnoreCase))
                        {
                            if (ageMs <= 30L * 60L * 1000L) hasWaiting = true;
                        }
                        else if (string.Equals(st, "working", StringComparison.OrdinalIgnoreCase))
                        {
                            if (ageMs <= 15L * 60L * 1000L) hasWorking = true;
                        }
                        if (dSeq > maxDone) maxDone = dSeq;
                    }
                }
                else
                {
                    // Fallback: scan all doneSeq values
                    MatchCollection dMatches = JsonDoneSeqRegex.Matches(json);
                    for (int i = 0; i < dMatches.Count; i++)
                    {
                        long dSeq = 0;
                        if (long.TryParse(dMatches[i].Groups[1].Value, out dSeq) && dSeq > maxDone)
                            maxDone = dSeq;
                    }
                }
            }
            catch { return; }

            lock (_lock)
            {
                if (isBaseline || !_agyBaselineSet)
                {
                    _agyBaselineSet = true;
                    _agyAckDoneSeq = maxDone;
                    _agyMaxDoneSeq = maxDone;
                    _agyRawState = hasWaiting ? "waiting" : (hasWorking ? "working" : "idle");
                    return;
                }

                if (hasWaiting) _agyRawState = "waiting";
                else if (hasWorking) _agyRawState = "working";
                else _agyRawState = "idle";

                if (maxDone > _agyMaxDoneSeq)
                    _agyMaxDoneSeq = maxDone;
            }
        }

        private void InitGeminiLogTail()
        {
            if (_geminiLogInitialized) return;
            _geminiLogInitialized = true;

            try
            {
                if (!File.Exists(_geminiLogPath)) return;
                using (FileStream fs = new FileStream(_geminiLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    _geminiLogOffset = len;

                    long readStart = Math.Max(0, len - 8192);
                    int toRead = (int)(len - readStart);
                    if (toRead <= 0) return;

                    fs.Seek(readStart, SeekOrigin.Begin);
                    byte[] buf = new byte[toRead];
                    int read = fs.Read(buf, 0, toRead);
                    string tail = Encoding.UTF8.GetString(buf, 0, read);
                    string[] lines = tail.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i];
                        if (line.IndexOf("[turn_lifecycle]", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (line.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                DateTime ts;
                                if (TryParseLogTimestampUtc(line, out ts) && (DateTime.UtcNow - ts).TotalMinutes <= 2.0)
                                {
                                    _geminiLogState = AppWorkStatus.Working;
                                    _geminiLogWorkingSinceUtc = ts;
                                }
                            }
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private static bool TryParseLogTimestampUtc(string line, out DateTime utcTime)
        {
            utcTime = DateTime.MinValue;
            Match m = IsoTimeRegex.Match(line);
            if (!m.Success) return false;
            return DateTime.TryParse(
                m.Groups[1].Value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out utcTime);
        }

        private void TailGeminiLog()
        {
            try
            {
                if (!File.Exists(_geminiLogPath)) return;
                string chunk = null;
                using (FileStream fs = new FileStream(_geminiLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    if (len < _geminiLogOffset)
                    {
                        // Log rotated
                        _geminiLogOffset = 0;
                    }
                    if (len == _geminiLogOffset) return;

                    long delta = len - _geminiLogOffset;
                    if (delta > 65536)
                    {
                        fs.Seek(len - 65536, SeekOrigin.Begin);
                        delta = 65536;
                    }
                    else
                    {
                        fs.Seek(_geminiLogOffset, SeekOrigin.Begin);
                    }

                    byte[] buf = new byte[(int)delta];
                    int read = fs.Read(buf, 0, buf.Length);
                    _geminiLogOffset = fs.Position;
                    if (read <= 0) return;
                    chunk = Encoding.UTF8.GetString(buf, 0, read);
                }

                if (string.IsNullOrEmpty(chunk)) return;
                string[] lines = chunk.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                lock (_lock)
                {
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (line.IndexOf("[turn_lifecycle]", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (line.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _geminiLogState = AppWorkStatus.Working;
                                _geminiLogWorkingSinceUtc = DateTime.UtcNow;
                            }
                            else if (line.IndexOf("complete", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("finish", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("end", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _geminiLogState = AppWorkStatus.Idle;
                                _geminiLogWorkingSinceUtc = DateTime.MinValue;
                                _geminiLogDoneSeq = DateTime.UtcNow.Ticks + i;
                            }
                            else if (line.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     line.IndexOf("abort", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _geminiLogState = AppWorkStatus.Idle;
                                _geminiLogWorkingSinceUtc = DateTime.MinValue;
                            }
                        }
                        else if (line.IndexOf("kWaitingForBrowserOAuth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 line.IndexOf("PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _geminiLogState = AppWorkStatus.Waiting;
                            _geminiLogWorkingSinceUtc = DateTime.MinValue;
                        }
                        else if (line.IndexOf("HandleAuthStatus", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                 line.IndexOf("has_token=1", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (_geminiLogState == AppWorkStatus.Waiting)
                                _geminiLogState = AppWorkStatus.Idle;
                        }
                    }

                    // 10-minute working timeout guard
                    if (_geminiLogState == AppWorkStatus.Working &&
                        _geminiLogWorkingSinceUtc != DateTime.MinValue &&
                        (DateTime.UtcNow - _geminiLogWorkingSinceUtc).TotalMinutes > 10.0)
                    {
                        _geminiLogState = AppWorkStatus.Idle;
                        _geminiLogWorkingSinceUtc = DateTime.MinValue;
                    }
                }
            }
            catch { }
        }

        private void RefreshFlClashPrefsCache()
        {
            try
            {
                string prefsPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"com.follow\clash\shared_preferences.json");
                if (!File.Exists(prefsPath)) return;

                DateTime mtime = File.GetLastWriteTimeUtc(prefsPath);
                if (mtime == _flClashPrefsMtime) return;
                _flClashPrefsMtime = mtime;

                string raw = File.ReadAllText(prefsPath, Encoding.UTF8);
                // shared_preferences.json stores escaped JSON string inside "flutter.config"
                string unescaped = raw.Replace("\\\"", "\"").Replace("\\\\", "\\");

                Match pm = MixedPortRegex.Match(unescaped);
                if (pm.Success)
                {
                    int p;
                    if (int.TryParse(pm.Groups[1].Value, out p) && p > 0 && p < 65536)
                        _flClashPort = p;
                }

                Match dm = TunDeviceRegex.Match(unescaped);
                if (dm.Success && !string.IsNullOrEmpty(dm.Groups[1].Value))
                    _flClashTunDevice = dm.Groups[1].Value;
            }
            catch { }
        }

        private AppWorkStatus ProbeFlClashStatus()
        {
            try
            {
                RefreshFlClashPrefsCache();

                bool sysProxyOn = false;
                int probePort = _flClashPort;
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                    {
                        if (key != null)
                        {
                            object enObj = key.GetValue("ProxyEnable");
                            object srvObj = key.GetValue("ProxyServer");
                            string srv = srvObj as string;
                            int en = enObj is int ? (int)enObj : 0;
                            if (en == 1 && !string.IsNullOrEmpty(srv))
                            {
                                sysProxyOn = true;
                                Match pm = ProxyPortRegex.Match(srv);
                                if (pm.Success)
                                {
                                    int parsed;
                                    if (int.TryParse(pm.Groups[1].Value, out parsed) && parsed > 0 && parsed < 65536)
                                        probePort = parsed;
                                }
                            }
                        }
                    }
                }
                catch { }

                bool tunUp = false;
                bool physicalNetUp = false;
                try
                {
                    NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                    for (int i = 0; i < nics.Length; i++)
                    {
                        NetworkInterface nic = nics[i];
                        if (nic == null || nic.OperationalStatus != OperationalStatus.Up) continue;
                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                        string name = nic.Name ?? string.Empty;
                        string desc = nic.Description ?? string.Empty;
                        bool isTunLike =
                            (!string.IsNullOrEmpty(_flClashTunDevice) && name.IndexOf(_flClashTunDevice, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            name.IndexOf("FlClash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Clash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("Meta Tunnel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("Wintun", StringComparison.OrdinalIgnoreCase) >= 0;

                        if (isTunLike)
                        {
                            tunUp = true;
                            continue;
                        }

                        if (nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                            desc.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) < 0 &&
                            desc.IndexOf("Loopback", StringComparison.OrdinalIgnoreCase) < 0 &&
                            desc.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) < 0 &&
                            desc.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            physicalNetUp = true;
                        }
                        else if (!physicalNetUp &&
                                 nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                                 desc.IndexOf("Loopback", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            // Fallback for VMs / bridged virtual adapters
                            IPInterfaceProperties props = nic.GetIPProperties();
                            if (props != null && props.GatewayAddresses != null && props.GatewayAddresses.Count > 0)
                                physicalNetUp = true;
                        }
                    }
                }
                catch { physicalNetUp = true; }

                bool coreAlive = false;
                try
                {
                    Process[] procs = Process.GetProcessesByName("FlClashCore");
                    coreAlive = (procs != null && procs.Length > 0);
                    if (procs != null)
                    {
                        for (int i = 0; i < procs.Length; i++)
                        {
                            try { procs[i].Dispose(); } catch { }
                        }
                    }
                }
                catch { coreAlive = true; }

                bool portFailed = false;
                if (sysProxyOn || tunUp)
                {
                    bool ok = TcpProbeLocalhost(probePort, 400);
                    if (ok)
                    {
                        _flClashPortFailCount = 0;
                    }
                    else
                    {
                        _flClashPortFailCount++;
                        if (_flClashPortFailCount >= 2) portFailed = true;
                    }
                }
                else
                {
                    _flClashPortFailCount = 0;
                }

                // Priority: Error (yellow) > TUN (red) > System Proxy (blue) > Idle
                if (!physicalNetUp) return AppWorkStatus.Error;
                if ((sysProxyOn || tunUp) && (!coreAlive || portFailed)) return AppWorkStatus.Error;
                if (tunUp) return AppWorkStatus.Tun;
                if (sysProxyOn) return AppWorkStatus.Proxy;
                return AppWorkStatus.Idle;
            }
            catch
            {
                return AppWorkStatus.Idle;
            }
        }

        private static bool TcpProbeLocalhost(int port, int timeoutMs)
        {
            if (port <= 0 || port >= 65536) return false;
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool signaled = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!signaled) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private void EvaluateAndEmit(bool forceEmit)
        {
            List<ManagedAppState> apps = SafeGetApps();
            DateTime nowUtc = DateTime.UtcNow;
            Dictionary<string, AppWorkStatus> updates = new Dictionary<string, AppWorkStatus>(StringComparer.OrdinalIgnoreCase);
            bool anyChanged = forceEmit;

            lock (_lock)
            {
                for (int i = 0; i < apps.Count; i++)
                {
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null) continue;
                    string appId = st.Config.Id;

                    if (!st.IsRunning)
                    {
                        AiTrackState aiOff;
                        if (_aiStates.TryGetValue(appId, out aiOff))
                        {
                            aiOff.RawStatus = AppWorkStatus.Idle;
                            aiOff.EffectiveStatus = AppWorkStatus.Idle;
                            aiOff.HasUnreadDone = false;
                            aiOff.ShowingTransientDone = false;
                            aiOff.TransientDoneUntilUtc = DateTime.MinValue;
                            aiOff.WorkingSinceUtc = DateTime.MinValue;
                        }
                        updates[appId] = AppWorkStatus.Idle;
                        AppWorkStatus prevOff;
                        if (!_lastEmitted.TryGetValue(appId, out prevOff) || prevOff != AppWorkStatus.Idle)
                        {
                            _lastEmitted[appId] = AppWorkStatus.Idle;
                            anyChanged = true;
                        }
                        continue;
                    }

                    AppStatusKind kind = AppStatusHelper.DetectKind(st.Config);
                    AppWorkStatus resolved = AppWorkStatus.Idle;

                    if (kind == AppStatusKind.FlClash)
                    {
                        resolved = _flClashCachedStatus;
                    }
                    else if (kind == AppStatusKind.Antigravity)
                    {
                        AiTrackState ai = GetOrCreateAiState(appId);
                        if (!ai.BaselineInitialized)
                        {
                            ai.BaselineInitialized = true;
                            ai.AckDoneSeq = _agyMaxDoneSeq;
                            ai.LastSeenDoneSeq = _agyMaxDoneSeq;
                        }

                        if (_agyMaxDoneSeq > ai.LastSeenDoneSeq)
                        {
                            HandleAiDoneEvent(appId, ai, _agyMaxDoneSeq);
                        }

                        if (string.Equals(_agyRawState, "waiting", StringComparison.OrdinalIgnoreCase))
                        {
                            ai.RawStatus = AppWorkStatus.Waiting;
                            ai.ShowingTransientDone = false;
                        }
                        else if (string.Equals(_agyRawState, "working", StringComparison.OrdinalIgnoreCase))
                        {
                            ai.RawStatus = AppWorkStatus.Working;
                            ai.ShowingTransientDone = false;
                        }
                        else
                        {
                            ai.RawStatus = AppWorkStatus.Idle;
                        }

                        resolved = ResolveEffectiveAiStatus(appId, ai, nowUtc);
                    }
                    else if (kind == AppStatusKind.Gemini)
                    {
                        AiTrackState ai = GetOrCreateAiState(appId);
                        if (!st.Config.IsWebView)
                        {
                            // Native Gemini desktop app uses log tailing
                            if (!ai.BaselineInitialized)
                            {
                                ai.BaselineInitialized = true;
                                ai.AckDoneSeq = _geminiLogDoneSeq;
                                ai.LastSeenDoneSeq = _geminiLogDoneSeq;
                            }
                            if (_geminiLogDoneSeq > ai.LastSeenDoneSeq)
                            {
                                HandleAiDoneEvent(appId, ai, _geminiLogDoneSeq);
                            }
                            if (_geminiLogState == AppWorkStatus.Waiting)
                            {
                                ai.RawStatus = AppWorkStatus.Waiting;
                                ai.ShowingTransientDone = false;
                            }
                            else if (_geminiLogState == AppWorkStatus.Working)
                            {
                                ai.RawStatus = AppWorkStatus.Working;
                                ai.ShowingTransientDone = false;
                            }
                            else
                            {
                                ai.RawStatus = AppWorkStatus.Idle;
                            }
                        }
                        else
                        {
                            // Built-in WebView2 Gemini reports via ReportWebViewStatus
                            ai.BaselineInitialized = true;
                            if (ai.RawStatus == AppWorkStatus.Working &&
                                ai.WorkingSinceUtc != DateTime.MinValue &&
                                (nowUtc - ai.WorkingSinceUtc).TotalMinutes > 10.0)
                            {
                                ai.RawStatus = AppWorkStatus.Idle;
                                ai.WorkingSinceUtc = DateTime.MinValue;
                            }
                        }

                        resolved = ResolveEffectiveAiStatus(appId, ai, nowUtc);
                    }
                    else
                    {
                        resolved = (st.IsLaunching || st.IsRestarting) ? AppWorkStatus.Waiting : AppWorkStatus.Idle;
                    }

                    updates[appId] = resolved;
                    AppWorkStatus prev;
                    if (!_lastEmitted.TryGetValue(appId, out prev) || prev != resolved)
                    {
                        _lastEmitted[appId] = resolved;
                        anyChanged = true;
                    }
                }
            }

            if (anyChanged && _onStatusesUpdated != null)
            {
                try { _onStatusesUpdated(updates); }
                catch (Exception ex) { Logger.Error("AppStatusMonitor callback failed", ex); }
            }
        }

        private AppWorkStatus ResolveEffectiveAiStatus(string appId, AiTrackState ai, DateTime nowUtc)
        {
            if (ai.ShowingTransientDone && nowUtc >= ai.TransientDoneUntilUtc)
            {
                ai.ShowingTransientDone = false;
                ai.TransientDoneUntilUtc = DateTime.MinValue;
            }

            if (ai.HasUnreadDone && SafeIsViewed(appId))
            {
                ai.HasUnreadDone = false;
                ai.AckDoneSeq = Math.Max(ai.AckDoneSeq, ai.LastSeenDoneSeq);
            }

            // Priority: Waiting (yellow) > Working (spinner) > Done (blue) > Idle
            if (ai.RawStatus == AppWorkStatus.Waiting)
                ai.EffectiveStatus = AppWorkStatus.Waiting;
            else if (ai.RawStatus == AppWorkStatus.Working)
                ai.EffectiveStatus = AppWorkStatus.Working;
            else if (ai.HasUnreadDone || ai.ShowingTransientDone)
                ai.EffectiveStatus = AppWorkStatus.Done;
            else
                ai.EffectiveStatus = AppWorkStatus.Idle;

            return ai.EffectiveStatus;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_pollTimer != null)
            {
                try { _pollTimer.Dispose(); } catch { }
                _pollTimer = null;
            }
            if (_agyWatcher != null)
            {
                try { _agyWatcher.EnableRaisingEvents = false; _agyWatcher.Dispose(); } catch { }
                _agyWatcher = null;
            }
        }
    }
}
