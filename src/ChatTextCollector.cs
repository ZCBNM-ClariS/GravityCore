// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace WindowDockHub
{
    public class StagedChatMessage
    {
        public long TimestampTicksLocal { get; set; }
        public string Hash { get; set; }
        public string Text { get; set; }
    }

    public class ChatTextCollector : IDisposable
    {
        private const int ScanIntervalMs = 5000;
        private const int MaxDepth = 12;
        private const int MaxNodes = 600;
        private const int MaxScanMs = 1500;
        private const int MaxFingerprintsPerApp = 4000;

        private class WindowTrackState
        {
            public string AppId;
            public string WindowName;
            public IntPtr LastHwnd;
            public bool BaselineSeeded;
            public bool UnsupportedLogged;
            public bool Scanning;
            public HashSet<string> SeenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Queue<string> HashOrder = new Queue<string>();
            public readonly object FileLock = new object();
        }

        private readonly Func<string, IntPtr> _getHwnd;
        private readonly Func<string, string> _getWindowName;
        private readonly Dictionary<string, WindowTrackState> _tracks = new Dictionary<string, WindowTrackState>(StringComparer.OrdinalIgnoreCase);
        private readonly object _tracksLock = new object();
        private Timer _timer;
        private bool _disposed;

        public event Action<string, List<string>> NewMessagesDetected;

        public ChatTextCollector(Func<string, IntPtr> getHwnd, Func<string, string> getWindowName)
        {
            _getHwnd = getHwnd;
            _getWindowName = getWindowName;
        }

        public void SyncEnabledApps(List<string> enabledAppIds)
        {
            lock (_tracksLock)
            {
                HashSet<string> desired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (enabledAppIds != null)
                {
                    for (int i = 0; i < enabledAppIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(enabledAppIds[i]))
                            desired.Add(enabledAppIds[i]);
                    }
                }

                List<string> toRemove = new List<string>();
                foreach (KeyValuePair<string, WindowTrackState> kv in _tracks)
                {
                    if (!desired.Contains(kv.Key)) toRemove.Add(kv.Key);
                }
                for (int i = 0; i < toRemove.Count; i++)
                {
                    _tracks.Remove(toRemove[i]);
                }

                foreach (string id in desired)
                {
                    if (!_tracks.ContainsKey(id))
                    {
                        WindowTrackState st = new WindowTrackState();
                        st.AppId = id;
                        st.WindowName = _getWindowName != null ? (_getWindowName(id) ?? id) : id;
                        LoadRecentFingerprints(st);
                        _tracks[id] = st;
                    }
                }

                if (_tracks.Count > 0 && _timer == null && !_disposed)
                {
                    _timer = new Timer(OnTimerTick, null, 1200, ScanIntervalMs);
                }
                else if (_tracks.Count == 0 && _timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
            }
        }

        public void ScanWindowNow(string appId)
        {
            if (string.IsNullOrEmpty(appId) || _disposed) return;
            WindowTrackState st = null;
            lock (_tracksLock)
            {
                _tracks.TryGetValue(appId, out st);
            }
            if (st != null)
            {
                ScanSingleTrack(st);
            }
        }

        private void OnTimerTick(object state)
        {
            if (_disposed) return;
            List<WindowTrackState> snapshot;
            lock (_tracksLock)
            {
                snapshot = new List<WindowTrackState>(_tracks.Values);
            }
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (_disposed) return;
                ScanSingleTrack(snapshot[i]);
            }
        }

        private void ScanSingleTrack(WindowTrackState st)
        {
            if (st == null || _disposed) return;
            lock (st)
            {
                if (st.Scanning) return;
                st.Scanning = true;
            }

            try
            {
                IntPtr hwnd = _getHwnd != null ? _getHwnd(st.AppId) : IntPtr.Zero;
                if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || NativeMethods.IsHungAppWindow(hwnd))
                    return;

                if (st.LastHwnd != hwnd)
                {
                    st.LastHwnd = hwnd;
                    st.BaselineSeeded = false;
                    st.UnsupportedLogged = false;
                }

                if (_getWindowName != null)
                {
                    string nm = _getWindowName(st.AppId);
                    if (!string.IsNullOrEmpty(nm)) st.WindowName = nm;
                }

                List<string> lines = ExtractVisibleTextLines(hwnd);
                if (lines.Count == 0)
                {
                    if (!st.UnsupportedLogged)
                    {
                        st.UnsupportedLogged = true;
                        Logger.Info("ChatTextCollector: UIA returned no readable text nodes for " + st.WindowName + " (hwnd=" + hwnd + "); skipping silently.");
                    }
                    return;
                }

                st.UnsupportedLogged = false;

                if (!st.BaselineSeeded)
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        AddFingerprint(st, ComputeTextHash(lines[i]));
                    }
                    st.BaselineSeeded = true;
                    return;
                }

                List<string> newlyAdded = new List<string>();
                List<StagedChatMessage> records = new List<StagedChatMessage>();
                DateTime nowLocal = DateTime.Now;

                for (int i = 0; i < lines.Count; i++)
                {
                    string text = lines[i];
                    string hash = ComputeTextHash(text);
                    if (st.SeenHashes.Contains(hash)) continue;

                    AddFingerprint(st, hash);
                    newlyAdded.Add(text);

                    StagedChatMessage rec = new StagedChatMessage();
                    rec.TimestampTicksLocal = nowLocal.Ticks;
                    rec.Hash = hash;
                    rec.Text = text;
                    records.Add(rec);
                }

                if (records.Count > 0)
                {
                    AppendMessages(st, records);
                    Action<string, List<string>> handler = NewMessagesDetected;
                    if (handler != null) handler(st.AppId, newlyAdded);
                }
            }
            catch (Exception ex)
            {
                if (!st.UnsupportedLogged)
                {
                    st.UnsupportedLogged = true;
                    Logger.Info("ChatTextCollector: UIA scan skipped for " + st.WindowName + ": " + ex.GetType().Name + " - " + ex.Message);
                }
            }
            finally
            {
                lock (st)
                {
                    st.Scanning = false;
                }
            }
        }

        private List<string> ExtractVisibleTextLines(IntPtr hwnd)
        {
            List<string> result = new List<string>();
            HashSet<string> batchDedup = new HashSet<string>(StringComparer.Ordinal);
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            if (root == null) return result;

            TreeWalker walker = TreeWalker.ControlViewWalker;
            Stack<KeyValuePair<AutomationElement, int>> stack = new Stack<KeyValuePair<AutomationElement, int>>();
            stack.Push(new KeyValuePair<AutomationElement, int>(root, 0));

            int visited = 0;
            int startTick = Environment.TickCount;

            while (stack.Count > 0 && visited < MaxNodes)
            {
                if (unchecked(Environment.TickCount - startTick) > MaxScanMs) break;
                KeyValuePair<AutomationElement, int> item = stack.Pop();
                AutomationElement el = item.Key;
                int depth = item.Value;
                if (el == null) continue;
                visited++;

                try
                {
                    bool offscreen = false;
                    try { offscreen = el.Current.IsOffscreen; } catch { }
                    if (offscreen) continue;

                    ControlType ct = null;
                    try { ct = el.Current.ControlType; } catch { }

                    // Skip editable chat composer input box to avoid recording unsent drafts
                    if (ct == ControlType.Edit || ct == ControlType.TitleBar || ct == ControlType.ScrollBar)
                    {
                        if (ct == ControlType.Edit) continue;
                    }

                    if (ct == ControlType.Text || ct == ControlType.ListItem || ct == ControlType.Document || ct == ControlType.DataItem)
                    {
                        string name = null;
                        try { name = el.Current.Name; } catch { }
                        if (!string.IsNullOrEmpty(name))
                        {
                            string normalized = NormalizeLine(name);
                            if (IsMeaningfulMessageLine(normalized) && batchDedup.Add(normalized))
                            {
                                result.Add(normalized);
                            }
                        }
                    }

                    if (depth < MaxDepth)
                    {
                        AutomationElement child = null;
                        try { child = walker.GetFirstChild(el); } catch { }
                        List<AutomationElement> children = new List<AutomationElement>();
                        while (child != null && children.Count < 120)
                        {
                            children.Add(child);
                            try { child = walker.GetNextSibling(child); } catch { break; }
                        }
                        for (int i = children.Count - 1; i >= 0; i--)
                        {
                            stack.Push(new KeyValuePair<AutomationElement, int>(children[i], depth + 1));
                        }
                    }
                }
                catch { }
            }

            return result;
        }

        private static string NormalizeLine(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw.Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0)
            {
                s = s.Replace("  ", " ");
            }
            if (s.Length > 1000) s = s.Substring(0, 1000);
            return s;
        }

        private static bool IsMeaningfulMessageLine(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2) return false;
            return true;
        }

        private static string ComputeTextHash(string text)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static void AddFingerprint(WindowTrackState st, string hash)
        {
            if (string.IsNullOrEmpty(hash) || st.SeenHashes.Contains(hash)) return;
            st.SeenHashes.Add(hash);
            st.HashOrder.Enqueue(hash);
            while (st.HashOrder.Count > MaxFingerprintsPerApp)
            {
                string old = st.HashOrder.Dequeue();
                st.SeenHashes.Remove(old);
            }
        }

        public static string GetAppStagingDir(string appId)
        {
            string safe = SanitizeFolderName(appId);
            string dir = Path.Combine(AppPaths.ChatCollectorStagingDir, safe);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetMessagesLogPath(string appId)
        {
            return Path.Combine(GetAppStagingDir(appId), "messages.log");
        }

        private void LoadRecentFingerprints(WindowTrackState st)
        {
            try
            {
                string path = GetMessagesLogPath(st.AppId);
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                int start = Math.Max(0, lines.Length - MaxFingerprintsPerApp);
                for (int i = start; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split(new char[] { '\t' }, 3);
                    if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                    {
                        AddFingerprint(st, parts[1]);
                    }
                }
            }
            catch { }
        }

        private void AppendMessages(WindowTrackState st, List<StagedChatMessage> records)
        {
            try
            {
                string path = GetMessagesLogPath(st.AppId);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < records.Count; i++)
                {
                    StagedChatMessage r = records[i];
                    string escaped = (r.Text ?? string.Empty).Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
                    sb.Append(r.TimestampTicksLocal);
                    sb.Append('\t');
                    sb.Append(r.Hash);
                    sb.Append('\t');
                    sb.Append(escaped);
                    sb.Append("\r\n");
                }
                lock (st.FileLock)
                {
                    File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ChatTextCollector append failed for " + st.AppId, ex);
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
                    string[] parts = line.Split(new char[] { '\t' }, 3);
                    if (parts.Length < 3) continue;
                    long ticks;
                    if (!long.TryParse(parts[0], out ticks)) continue;
                    if (ticks < sTicks || ticks > eTicks) continue;
                    StagedChatMessage m = new StagedChatMessage();
                    m.TimestampTicksLocal = ticks;
                    m.Hash = parts[1];
                    m.Text = parts[2];
                    result.Add(m);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ChatTextCollector query failed for " + appId, ex);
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
                sb.AppendFormat("- `[{0:HH:mm:ss}]` {1}\r\n", ts, msgs[i].Text);
            }
            string dir = Path.GetDirectoryName(outputMdPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outputMdPath, sb.ToString(), Encoding.UTF8);
            return msgs.Count;
        }

        public static string SanitizeFolderName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "default";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { bad = true; break; }
                }
                sb.Append(bad ? '_' : c);
            }
            string res = sb.ToString().Trim();
            return string.IsNullOrEmpty(res) ? "default" : res;
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_tracksLock)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
                _tracks.Clear();
            }
        }
    }
}
