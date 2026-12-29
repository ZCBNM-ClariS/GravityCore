// GravityCore v1.2.1 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        private const int MaxDepth = 18;
        private const int MaxNodes = 1500;
        private const int MaxScanMs = 2200;
        private const int OcrFallbackIntervalSec = 15;
        private const int MaxFingerprintsPerApp = 4000;
        private const int AnchorRetentionHours = 24;

        private static readonly HashSet<string> UiNoiseLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "发送", "发送(S)", "表情", "发送文件", "聊天记录", "截图", "语音", "视频", "图片",
            "最小化", "最大化", "还原", "关闭", "置顶", "聊天信息", "更多", "搜索",
            "Minimize", "Maximize", "Restore", "Close", "Send"
        };

        private static readonly HashSet<string> SupportedAnchorExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".txt", ".csv", ".rtf", ".md", ".wps", ".et", ".dps",
            ".zip", ".rar", ".7z", ".tar", ".gz",
            ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".flac", ".amr",
            ".mp4", ".mov", ".mkv", ".avi", ".webm",
            ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
        };

        private static readonly Regex FileAnchorRegex = new Regex(
            @"(?:^|[\s\[\]\(\)（）【】""'<>《》:：,，;；/\\|])(?<fname>[^\\/:*?""<>|\r\n]{1,180}\.(?:docx?|xlsx?|pptx?|pdf|txt|csv|rtf|md|wps|et|dps|zip|rar|7z|tar|gz|mp3|wav|m4a|aac|ogg|flac|amr|mp4|mov|mkv|avi|webm|jpe?g|png|webp|gif|bmp))(?=$|[\s\[\]\(\)（）【】""'<>《》,，;；|·]|\d+(?:\.\d+)?\s*(?:[KMGT]?B|字节)|已接收|已下载|已发送|已保存|已打开|未下载|下载中|发送中|Received|Downloaded|Sent|Saved)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UrlLikeRegex = new Regex(
            @"https?://\S+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LeadingNoiseRegex = new Regex(
            @"^(?:\s*(?:昨天|今天|前天|Yesterday|Today)?\s*\d{1,2}:\d{2}(?::\d{2})?\s*|\s*(?:\[文件\]|\[File\]|【文件】|\[文档\]|\[图片\]|\[Image\])\s*|\s*(?:文件|File)\s*[:：]\s*|\s*(?:发送了文件|收到文件|已接收|已下载|已发送|已保存|Received|Downloaded|Sent|Saved)\s*[:：]?\s*|\s*[""'《【\[]+\s*)+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LeadingTagNoiseRegex = new Regex(
            @"^.*?(?:\[文件\]|\[File\]|【文件】|\[文档\]|(?:文件|File)\s*[:：]|已接收|已下载|已发送|已保存|Received|Downloaded|Sent|Saved|发送了文件|收到文件)\s*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LeadingTimePrefixRegex = new Regex(
            @"^(?:(?:昨天|今天|前天|Yesterday|Today)\s+)?\d{1,2}:\d{2}(?::\d{2})?\s*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LeadingSpeakerNoiseRegex = new Regex(
            @"^.{1,28}?(?:\s+(?:发送了|发来|上传了|分享了)\s*(?:文件)?|\s*[:：])\s*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrailingDupSuffixRegex = new Regex(
            @"(?:\s*-\s*(?:副本|Copy)(?:\s*[\(（]\d+[\)）])?|\s*[\(（]\d+[\)）]|_\d+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ImageBubbleRegex = new Regex(
            @"(\[图片\]|\[Image\]|\[Photo\]|^图片$|^Image$|^Photo$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private class WindowTrackState
        {
            public string AppId;
            public string WindowName;
            public IntPtr LastHwnd;
            public bool BaselineSeeded;
            public bool UnsupportedLogged;
            public bool Scanning;
            public string LastDiagSignature = string.Empty;
            public DateTime LastOcrUtc = DateTime.MinValue;
            public DateTime LastScanLocal = DateTime.MinValue;
            public int ConsecutiveErrorCount;
            public bool A11yWakeAttempted;
            public string LastVisibleSignature = string.Empty;
            public int LastVisibleCount;
            public HashSet<string> SeenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Queue<string> HashOrder = new Queue<string>();
            public readonly object FileLock = new object();
        }

        private readonly Func<string, IntPtr> _getHwnd;
        private readonly Func<string, string> _getWindowName;
        private readonly Func<string, string> _getProcessName;
        private readonly Dictionary<string, WindowTrackState> _tracks = new Dictionary<string, WindowTrackState>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, DateTime>> _fileAnchorsByApp =
            new ConcurrentDictionary<string, ConcurrentDictionary<string, DateTime>>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTime> _lastVisualActivityUtc =
            new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTime> _lastImageSignalUtc =
            new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly object _tracksLock = new object();
        private Timer _timer;
        private bool _disposed;
        private bool _enabledScreenReaderFlag;
        private readonly object _a11yLock = new object();

        public event Action<string, List<string>> NewMessagesDetected;
        public event Action<string, string> ScanErrorOccurred;
        public event Action<string> ScanSucceeded;

        public DateTime GetLastScanLocal(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return DateTime.MinValue;
            lock (_tracksLock)
            {
                WindowTrackState st;
                if (_tracks.TryGetValue(appId, out st) && st != null)
                    return st.LastScanLocal;
            }
            return DateTime.MinValue;
        }

        public ChatTextCollector(Func<string, IntPtr> getHwnd, Func<string, string> getWindowName)
            : this(getHwnd, getWindowName, null)
        {
        }

        public ChatTextCollector(Func<string, IntPtr> getHwnd, Func<string, string> getWindowName, Func<string, string> getProcessName)
        {
            _getHwnd = getHwnd;
            _getWindowName = getWindowName;
            _getProcessName = getProcessName;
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
                    string rmId = toRemove[i];
                    _tracks.Remove(rmId);
                    ConcurrentDictionary<string, DateTime> unusedAnchors;
                    _fileAnchorsByApp.TryRemove(rmId, out unusedAnchors);
                    DateTime unusedDt;
                    _lastVisualActivityUtc.TryRemove(rmId, out unusedDt);
                    _lastImageSignalUtc.TryRemove(rmId, out unusedDt);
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
                ScanSingleTrack(st, true);
            }
        }

        public void NotifyExternalWindowActivity(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            _lastVisualActivityUtc[appId] = DateTime.UtcNow;
        }

        public DateTime GetLastVisualActivityUtc(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return DateTime.MinValue;
            DateTime dt;
            return _lastVisualActivityUtc.TryGetValue(appId, out dt) ? dt : DateTime.MinValue;
        }

        public DateTime GetLastImageSignalUtc(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return DateTime.MinValue;
            DateTime dt;
            return _lastImageSignalUtc.TryGetValue(appId, out dt) ? dt : DateTime.MinValue;
        }

        public void RecordFileAnchors(string appId, IList<string> lines)
        {
            if (string.IsNullOrEmpty(appId) || lines == null || lines.Count == 0) return;
            ConcurrentDictionary<string, DateTime> map = _fileAnchorsByApp.GetOrAdd(
                appId,
                delegate(string k) { return new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); });

            DateTime nowUtc = DateTime.UtcNow;
            PruneExpiredAnchors(map, nowUtc);

            for (int i = 0; i < lines.Count; i++)
            {
                List<string> extracted = ExtractFileNamesFromText(lines[i]);
                for (int j = 0; j < extracted.Count; j++)
                {
                    map[extracted[j]] = nowUtc;
                }
            }
        }

        public bool HasMatchingFileAnchor(string appId, string diskFileName)
        {
            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(diskFileName)) return false;
            ConcurrentDictionary<string, DateTime> map;
            if (!_fileAnchorsByApp.TryGetValue(appId, out map)) return false;

            DateTime nowUtc = DateTime.UtcNow;
            PruneExpiredAnchors(map, nowUtc);

            foreach (KeyValuePair<string, DateTime> kv in map)
            {
                if (IsFileNameAnchorMatch(kv.Key, diskFileName))
                    return true;
            }
            return false;
        }

        public static List<string> ExtractFileNamesFromText(string text)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(text)) return results;

            HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string normalized = NormalizeLine(text);
            if (string.IsNullOrEmpty(normalized)) return results;

            // Strip URLs before scanning so links like https://example.com/test.pdf are not treated as file anchors
            normalized = UrlLikeRegex.Replace(normalized, " ").Trim();
            if (string.IsNullOrEmpty(normalized)) return results;

            // Prefer splitting on known bracket/status markers first so leading sender/time noise is stripped cleanly
            string strippedByTag = LeadingTagNoiseRegex.Replace(normalized, string.Empty).Trim();
            if (!string.IsNullOrEmpty(strippedByTag) && strippedByTag != normalized)
            {
                MatchCollection tagMatches = FileAnchorRegex.Matches(strippedByTag);
                for (int i = 0; i < tagMatches.Count; i++)
                {
                    string cleaned = CleanCandidateFileName(tagMatches[i].Groups["fname"].Value);
                    if (!string.IsNullOrEmpty(cleaned) && dedup.Add(cleaned))
                        results.Add(cleaned);
                }
                if (results.Count > 0) return results;
            }

            MatchCollection matches = FileAnchorRegex.Matches(normalized);
            for (int i = 0; i < matches.Count; i++)
            {
                string raw = matches[i].Groups["fname"].Value;
                string cleaned = CleanCandidateFileName(raw);
                if (!string.IsNullOrEmpty(cleaned) && dedup.Add(cleaned))
                {
                    results.Add(cleaned);
                }
            }

            // Secondary fallback: whole line may look like a filename followed by size/status noise
            if (results.Count == 0)
            {
                string fallback = CleanWholeLineForFileName(normalized);
                if (!string.IsNullOrEmpty(fallback) && dedup.Add(fallback))
                {
                    results.Add(fallback);
                }
            }

            return results;
        }

        private static string CleanCandidateFileName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw.Trim();
            s = LeadingNoiseRegex.Replace(s, string.Empty).Trim();
            s = LeadingTimePrefixRegex.Replace(s, string.Empty).Trim();

            string byTag = LeadingTagNoiseRegex.Replace(s, string.Empty).Trim();
            if (!string.IsNullOrEmpty(byTag) && HasSupportedExtension(byTag))
                s = byTag;

            // Strip leftover leading "22 " from timestamps like "14:22 文件名.pptx" when regex split at ':'
            if (Regex.IsMatch(s, @"^\d{1,2}\s+"))
            {
                string withoutNum = Regex.Replace(s, @"^\d{1,2}\s+", string.Empty).Trim();
                if (!string.IsNullOrEmpty(withoutNum) && HasSupportedExtension(withoutNum))
                    s = withoutNum;
            }

            // Strip speaker/prefix noise if it clearly precedes a filename phrase
            if (s.IndexOf(' ') >= 0 || s.IndexOf(':') >= 0 || s.IndexOf('：') >= 0)
            {
                string stripped = LeadingSpeakerNoiseRegex.Replace(s, string.Empty).Trim();
                if (!string.IsNullOrEmpty(stripped) && HasSupportedExtension(stripped))
                {
                    s = stripped;
                }
            }

            s = LeadingNoiseRegex.Replace(s, string.Empty).Trim();
            s = TrimWrappingPunctuation(s);
            if (s.Length < 4 || s.Length > 200) return string.Empty;

            // Reject URLs/domains accidentally ending with a known ext
            if (s.IndexOf("://", StringComparison.OrdinalIgnoreCase) >= 0) return string.Empty;
            if (!HasSupportedExtension(s)) return string.Empty;

            int dotIdx = s.LastIndexOf('.');
            if (dotIdx <= 0) return string.Empty;
            string stem = s.Substring(0, dotIdx).Trim();
            if (string.IsNullOrEmpty(stem)) return string.Empty;

            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) return string.Empty;
                }
            }

            return s;
        }

        private static string CleanWholeLineForFileName(string line)
        {
            if (string.IsNullOrEmpty(line)) return string.Empty;
            string s = line.Trim();
            s = LeadingNoiseRegex.Replace(s, string.Empty).Trim();
            s = Regex.Replace(s, @"\s+(?:\d+(?:\.\d+)?\s*(?:[KMGT]?B|字节)|已接收|已下载|已发送|已保存|已打开|未下载|下载中|发送中|Received|Downloaded|Sent|Saved).*$", string.Empty, RegexOptions.IgnoreCase).Trim();
            return CleanCandidateFileName(s);
        }

        private static string TrimWrappingPunctuation(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            char[] trimChars = new char[] { ' ', '\t', '"', '\'', '“', '”', '‘', '’', '《', '》', '【', '】', '[', ']', '(', ')', '（', '）', '<', '>', ',', '，', ';', '；', '|', '·', ':' , '：' };
            string res = s.Trim();
            // Do not strip closing ')' when it belongs to duplicate suffix like "报价单(1).pdf" (extension is at end anyway)
            int start = 0;
            while (start < res.Length && Array.IndexOf(trimChars, res[start]) >= 0) start++;
            int end = res.Length - 1;
            while (end >= start && Array.IndexOf(trimChars, res[end]) >= 0) end--;
            if (start > end) return string.Empty;
            return res.Substring(start, end - start + 1).Trim();
        }

        private static bool HasSupportedExtension(string fileName)
        {
            try
            {
                string ext = Path.GetExtension(fileName);
                return !string.IsNullOrEmpty(ext) && SupportedAnchorExtensions.Contains(ext);
            }
            catch
            {
                return false;
            }
        }

        private static string NormalizeExtensionForCompare(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return string.Empty;
            string e = ext.ToLowerInvariant();
            if (e == ".jpeg") return ".jpg";
            return e;
        }

        public static bool IsFileNameAnchorMatch(string anchorFileName, string diskFileName)
        {
            if (string.IsNullOrEmpty(anchorFileName) || string.IsNullOrEmpty(diskFileName)) return false;

            string anchorClean = anchorFileName.Trim();
            string diskClean = Path.GetFileName(diskFileName).Trim();
            if (string.IsNullOrEmpty(anchorClean) || string.IsNullOrEmpty(diskClean)) return false;

            string anchorExt;
            string diskExt;
            string anchorStem;
            string diskStem;
            try
            {
                anchorExt = NormalizeExtensionForCompare(Path.GetExtension(anchorClean));
                diskExt = NormalizeExtensionForCompare(Path.GetExtension(diskClean));
                anchorStem = Path.GetFileNameWithoutExtension(anchorClean).Trim();
                diskStem = Path.GetFileNameWithoutExtension(diskClean).Trim();
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrEmpty(anchorExt) || !string.Equals(anchorExt, diskExt, StringComparison.OrdinalIgnoreCase))
                return false;

            // 1. Exact match (case-insensitive)
            if (string.Equals(anchorStem, diskStem, StringComparison.OrdinalIgnoreCase))
                return true;

            // 2. Normalized duplicate suffix match: e.g. 报价单.pdf <-> 报价单(1).pdf / 报价单 (2).pdf / 报价单_1.pdf / 报价单 - 副本.pdf
            string normAnchor = NormalizeDuplicateStem(anchorStem);
            string normDisk = NormalizeDuplicateStem(diskStem);
            if (!string.IsNullOrEmpty(normAnchor) && string.Equals(normAnchor, normDisk, StringComparison.OrdinalIgnoreCase))
                return true;

            // 3. Ellipsis truncation match: e.g. 项目报价...最终版.pdf <-> 项目报价详细清单最终版.pdf
            if (MatchesEllipsisPattern(normAnchor, normDisk) || MatchesEllipsisPattern(anchorStem, diskStem))
                return true;

            // 4. Fallback for UIA list items that include leading sender name before filename
            if (normDisk.Length >= 4 &&
                (normAnchor.EndsWith(" " + normDisk, StringComparison.OrdinalIgnoreCase) ||
                 normAnchor.EndsWith(":" + normDisk, StringComparison.OrdinalIgnoreCase) ||
                 normAnchor.EndsWith("：" + normDisk, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        private static string NormalizeDuplicateStem(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return string.Empty;
            string s = stem.Trim();
            for (int i = 0; i < 3; i++)
            {
                string next = TrailingDupSuffixRegex.Replace(s, string.Empty).Trim();
                if (next == s || string.IsNullOrEmpty(next)) break;
                s = next;
            }
            return s;
        }

        private static bool MatchesEllipsisPattern(string anchorStem, string diskStem)
        {
            if (string.IsNullOrEmpty(anchorStem) || string.IsNullOrEmpty(diskStem)) return false;
            string token = null;
            int idx = anchorStem.IndexOf("...", StringComparison.Ordinal);
            if (idx >= 0) token = "...";
            else
            {
                idx = anchorStem.IndexOf("…", StringComparison.Ordinal);
                if (idx >= 0) token = "…";
                else
                {
                    idx = anchorStem.IndexOf("..", StringComparison.Ordinal);
                    if (idx >= 0) token = "..";
                }
            }
            if (token == null) return false;

            string prefix = anchorStem.Substring(0, idx).Trim();
            string suffix = anchorStem.Substring(idx + token.Length).Trim();
            if (prefix.Length + suffix.Length < 4) return false;
            if (diskStem.Length < prefix.Length + suffix.Length) return false;

            bool okPrefix = string.IsNullOrEmpty(prefix) || diskStem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            bool okSuffix = string.IsNullOrEmpty(suffix) || diskStem.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
            return okPrefix && okSuffix;
        }

        private static void PruneExpiredAnchors(ConcurrentDictionary<string, DateTime> map, DateTime nowUtc)
        {
            DateTime cutoff = nowUtc.AddHours(-AnchorRetentionHours);
            List<string> expired = null;
            foreach (KeyValuePair<string, DateTime> kv in map)
            {
                if (kv.Value < cutoff)
                {
                    if (expired == null) expired = new List<string>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    DateTime removed;
                    map.TryRemove(expired[i], out removed);
                }
            }
        }

        private static string ComputeVisibleSignature(List<string> lines)
        {
            if (lines == null || lines.Count == 0) return string.Empty;
            int start = Math.Max(0, lines.Count - 12);
            StringBuilder sb = new StringBuilder();
            sb.Append(lines.Count).Append('|');
            for (int i = start; i < lines.Count; i++)
            {
                sb.Append(lines[i]).Append('\n');
            }
            return ComputeTextHash(sb.ToString());
        }

        private static bool ContainsImageCue(IList<string> lines, int startIndex)
        {
            if (lines == null || lines.Count == 0) return false;
            int start = Math.Max(0, startIndex);
            for (int i = start; i < lines.Count; i++)
            {
                if (!string.IsNullOrEmpty(lines[i]) && ImageBubbleRegex.IsMatch(lines[i]))
                    return true;
            }
            return false;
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
                ScanSingleTrack(snapshot[i], false);
            }
        }

        private class ScanDiagnostics
        {
            public bool RootOk;
            public string WindowClass = string.Empty;
            public string ActualTitle = string.Empty;
            public bool IsVisible;
            public bool IsHung;
            public bool ScreenReaderFlag;
            public int ListCount;
            public int ListItemCount;
            public int TextCount;
            public int CustomCount;
            public int PaneCount;
            public int DocumentCount;
            public int VisitedNodes;
            public string WalkerName = "ControlView";
            public bool A11yWakeTried;
            public string TopChildrenSummary = string.Empty;
            public bool UsedOcr;
            public string OcrNote = string.Empty;
        }

        private static bool GetScreenReaderFlag()
        {
            bool sr = false;
            try { NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETSCREENREADER, 0, ref sr, 0); } catch { }
            return sr;
        }

        private void EnsureScreenReaderFlagEnabled(IntPtr hwnd, ScanDiagnostics diag)
        {
            lock (_a11yLock)
            {
                bool cur = GetScreenReaderFlag();
                if (!cur)
                {
                    try
                    {
                        bool ok = NativeMethods.SystemParametersInfo(NativeMethods.SPI_SETSCREENREADER, 1, IntPtr.Zero, NativeMethods.SPIF_SENDCHANGE);
                        if (ok)
                        {
                            _enabledScreenReaderFlag = true;
                            diag.ScreenReaderFlag = true;
                            Logger.Info("ChatTextCollector: enabled SPI_SETSCREENREADER to wake Qt/WeChat 4.x UIA tree.");
                        }
                    }
                    catch { }
                }
                else
                {
                    diag.ScreenReaderFlag = true;
                }
            }

            try
            {
                IntPtr res;
                NativeMethods.SendMessageTimeout(hwnd, NativeMethods.WM_GETOBJECT, IntPtr.Zero, new IntPtr(-4), NativeMethods.SMTO_ABORTIFHUNG, 600, out res);
                NativeMethods.SendMessageTimeout(hwnd, NativeMethods.WM_GETOBJECT, IntPtr.Zero, new IntPtr(-25), NativeMethods.SMTO_ABORTIFHUNG, 600, out res);
                NativeMethods.EnumChildWindows(hwnd, delegate(IntPtr ch, IntPtr lParam)
                {
                    IntPtr r2;
                    NativeMethods.SendMessageTimeout(ch, NativeMethods.WM_GETOBJECT, IntPtr.Zero, new IntPtr(-4), NativeMethods.SMTO_ABORTIFHUNG, 250, out r2);
                    NativeMethods.SendMessageTimeout(ch, NativeMethods.WM_GETOBJECT, IntPtr.Zero, new IntPtr(-25), NativeMethods.SMTO_ABORTIFHUNG, 250, out r2);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        private static bool IsQtOrWeChat4Class(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return cls.StartsWith("Qt5", StringComparison.OrdinalIgnoreCase) ||
                   cls.StartsWith("Qt6", StringComparison.OrdinalIgnoreCase) ||
                   cls.IndexOf("mmui", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   cls.IndexOf("MMUI", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ScanSingleTrack(WindowTrackState st, bool forceManualLog)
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
                bool isValid = hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd);
                bool isHung = isValid && NativeMethods.IsHungAppWindow(hwnd);
                bool isMinimized = isValid && NativeMethods.IsIconic(hwnd);
                if (!isValid || isHung || isMinimized)
                {
                    if (forceManualLog || !st.UnsupportedLogged)
                    {
                        st.UnsupportedLogged = true;
                        Logger.Info(string.Format("ChatTextCollector: skip {0} hwnd={1} isWindow={2} isHung={3} isMinimized={4}", st.WindowName, hwnd, isValid, isHung, isMinimized));
                    }
                    return;
                }

                if (st.LastHwnd != hwnd)
                {
                    st.LastHwnd = hwnd;
                    st.BaselineSeeded = false;
                    st.UnsupportedLogged = false;
                    st.A11yWakeAttempted = false;
                }

                string boundTitle = st.WindowName;
                if (_getWindowName != null)
                {
                    string nm = _getWindowName(st.AppId);
                    if (!string.IsNullOrEmpty(nm)) { st.WindowName = nm; boundTitle = nm; }
                }

                ScanDiagnostics diag = new ScanDiagnostics();
                diag.WindowClass = NativeMethods.GetWindowClassText(hwnd);
                diag.ActualTitle = NativeMethods.GetWindowTitleText(hwnd);
                diag.IsVisible = NativeMethods.IsWindowVisible(hwnd);
                diag.IsHung = isHung;
                diag.ScreenReaderFlag = GetScreenReaderFlag();

                List<string> lines = ExtractVisibleTextLines(hwnd, TreeWalker.ControlViewWalker, diag);
                if (lines.Count == 0 && !st.A11yWakeAttempted && IsQtOrWeChat4Class(diag.WindowClass))
                {
                    st.A11yWakeAttempted = true;
                    diag.A11yWakeTried = true;
                    EnsureScreenReaderFlagEnabled(hwnd, diag);
                    Thread.Sleep(150);
                    lines = ExtractVisibleTextLines(hwnd, TreeWalker.ControlViewWalker, diag);
                }
                if (lines.Count == 0)
                {
                    diag.WalkerName = "RawView";
                    lines = ExtractVisibleTextLines(hwnd, TreeWalker.RawViewWalker, diag);
                }

                // Fallback: Windows built-in WinRT OCR when WeChat 4.x / Qt exposes 0 UIA text nodes
                if (lines.Count == 0)
                {
                    DateTime nowUtcCheck = DateTime.UtcNow;
                    if (forceManualLog || (nowUtcCheck - st.LastOcrUtc).TotalSeconds >= OcrFallbackIntervalSec)
                    {
                        st.LastOcrUtc = nowUtcCheck;
                        string expectedProc = _getProcessName != null ? _getProcessName(st.AppId) : null;
                        string ocrNote;
                        List<string> ocrLines = WinOcrHelper.TryRecognizeWindowText(hwnd, expectedProc, out ocrNote);
                        diag.UsedOcr = true;
                        diag.OcrNote = ocrNote;
                        if (ocrLines.Count > 0)
                        {
                            lines = ocrLines;
                        }
                        else if (!string.IsNullOrEmpty(ocrNote) && ocrNote.StartsWith("skip:", StringComparison.Ordinal))
                        {
                            Logger.Info(string.Format("ChatTextCollector[DEBUG]: OCR skipped app={0} hwnd={1} reason={2}", st.WindowName, hwnd, ocrNote));
                        }
                    }
                }

                string titleMatch = string.Equals(boundTitle, diag.ActualTitle, StringComparison.OrdinalIgnoreCase) ? "match" : "diff";
                string diagSummary = string.Format(
                    "app={0} hwnd={1} vis={2} cls={3} title={4}(bound='{5}' actual='{6}') sr={7} uiaRoot={8} walker={9} wake={10} visited={11} nodes[List={12},Item={13},Text={14},Custom={15},Pane={16},Doc={17}] ocr={18}({19}) lines={20}",
                    st.WindowName, hwnd, diag.IsVisible, diag.WindowClass, titleMatch, boundTitle, diag.ActualTitle,
                    diag.ScreenReaderFlag, diag.RootOk, diag.WalkerName, diag.A11yWakeTried, diag.VisitedNodes,
                    diag.ListCount, diag.ListItemCount, diag.TextCount, diag.CustomCount, diag.PaneCount, diag.DocumentCount,
                    diag.UsedOcr, diag.OcrNote, lines.Count);

                if (lines.Count == 0)
                {
                    if (!string.IsNullOrEmpty(diag.TopChildrenSummary))
                        diagSummary += " topChildren=[" + diag.TopChildrenSummary + "]";
                    if (forceManualLog || st.LastDiagSignature != diagSummary)
                    {
                        st.LastDiagSignature = diagSummary;
                        st.UnsupportedLogged = true;
                        Logger.Info("ChatTextCollector[DEBUG]: " + diagSummary);
                    }
                    st.LastScanLocal = DateTime.Now;
                    st.ConsecutiveErrorCount = 0;
                    Action<string> okEmpty = ScanSucceeded;
                    if (okEmpty != null) okEmpty(st.AppId);
                    return;
                }

                st.UnsupportedLogged = false;
                if (forceManualLog || st.LastDiagSignature != ("OK|" + diag.UsedOcr + "|" + diag.WalkerName))
                {
                    st.LastDiagSignature = "OK|" + diag.UsedOcr + "|" + diag.WalkerName;
                    Logger.Info("ChatTextCollector[DEBUG]: " + diagSummary);
                }

                bool isBaselinePass = !st.BaselineSeeded;

                // Always refresh currently visible filename anchors
                RecordFileAnchors(st.AppId, lines);

                List<string> newlyAdded = new List<string>();
                List<StagedChatMessage> records = new List<StagedChatMessage>();
                DateTime nowLocal = DateTime.Now;
                DateTime nowUtc = DateTime.UtcNow;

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

                string visSig = ComputeVisibleSignature(lines);
                bool visualChanged = records.Count > 0 ||
                                     !string.Equals(visSig, st.LastVisibleSignature, StringComparison.Ordinal) ||
                                     lines.Count != st.LastVisibleCount;
                if (!isBaselinePass && visualChanged)
                {
                    _lastVisualActivityUtc[st.AppId] = nowUtc;
                    bool hasImageCue = ContainsImageCue(newlyAdded, 0) ||
                                       ContainsImageCue(lines, Math.Max(0, lines.Count - 3)) ||
                                       (lines.Count > st.LastVisibleCount && records.Count == 0);
                    if (hasImageCue)
                    {
                        _lastImageSignalUtc[st.AppId] = nowUtc;
                    }
                }
                st.LastVisibleSignature = visSig;
                st.LastVisibleCount = lines.Count;
                st.BaselineSeeded = true;

                // Persist unseen baseline lines to messages.log as well so immediate manual pack never reports empty
                if (records.Count > 0)
                {
                    AppendMessages(st, records);
                    if (!isBaselinePass)
                    {
                        Action<string, List<string>> handler = NewMessagesDetected;
                        if (handler != null) handler(st.AppId, newlyAdded);
                    }
                }

                st.LastScanLocal = DateTime.Now;
                st.ConsecutiveErrorCount = 0;
                Action<string> okHandler = ScanSucceeded;
                if (okHandler != null) okHandler(st.AppId);
            }
            catch (Exception ex)
            {
                st.ConsecutiveErrorCount++;
                if (forceManualLog || !st.UnsupportedLogged)
                {
                    st.UnsupportedLogged = true;
                    Logger.Info("ChatTextCollector: scan error for " + st.WindowName + ": " + ex.GetType().Name + " - " + ex.Message);
                }
                if (st.ConsecutiveErrorCount >= 2)
                {
                    Action<string, string> errHandler = ScanErrorOccurred;
                    if (errHandler != null) errHandler(st.AppId, "文字扫描异常: " + ex.Message);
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

        private List<string> ExtractVisibleTextLines(IntPtr hwnd, TreeWalker walker, ScanDiagnostics diag)
        {
            List<string> result = new List<string>();
            HashSet<string> batchDedup = new HashSet<string>(StringComparer.Ordinal);
            AutomationElement root = null;
            try { root = AutomationElement.FromHandle(hwnd); } catch { }
            diag.RootOk = (root != null);
            if (root == null) return result;

            StringBuilder topKidsSb = new StringBuilder();
            int topKidsCount = 0;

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
                    ControlType ct = null;
                    try { ct = el.Current.ControlType; } catch { }

                    if (ct == ControlType.List) diag.ListCount++;
                    else if (ct == ControlType.ListItem) diag.ListItemCount++;
                    else if (ct == ControlType.Text) diag.TextCount++;
                    else if (ct == ControlType.Custom) diag.CustomCount++;
                    else if (ct == ControlType.Pane) diag.PaneCount++;
                    else if (ct == ControlType.Document) diag.DocumentCount++;

                    if (depth == 1 && topKidsCount < 15)
                    {
                        string ctName = ct != null ? ct.ProgrammaticName : "null";
                        string elCls = string.Empty;
                        string elName = string.Empty;
                        try { elCls = el.Current.ClassName ?? string.Empty; } catch { }
                        try { elName = el.Current.Name ?? string.Empty; } catch { }
                        if (elName.Length > 28) elName = elName.Substring(0, 28) + "…";
                        if (topKidsSb.Length > 0) topKidsSb.Append("; ");
                        topKidsSb.Append(ctName).Append("(").Append(elCls).Append(")='").Append(elName).Append("'");
                        topKidsCount++;
                    }

                    // Skip editable chat composer input box to avoid recording unsent drafts
                    if (ct == ControlType.Edit) continue;

                    // Only skip offscreen nodes when the top-level window is currently visible
                    if (depth > 0 && diag.IsVisible)
                    {
                        bool offscreen = false;
                        try { offscreen = el.Current.IsOffscreen; } catch { }
                        if (offscreen) continue;
                    }

                    bool isTextBearing = (ct == ControlType.Text ||
                                          ct == ControlType.ListItem ||
                                          ct == ControlType.Document ||
                                          ct == ControlType.DataItem ||
                                          ct == ControlType.Hyperlink ||
                                          ct == ControlType.Custom ||
                                          ct == ControlType.Group);

                    if (depth > 0 && isTextBearing)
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

                        // Extra fallback for article share cards / rich text blocks
                        if (ct == ControlType.Document || ct == ControlType.Custom || ct == ControlType.ListItem)
                        {
                            object patObj;
                            try
                            {
                                if (el.TryGetCurrentPattern(ValuePattern.Pattern, out patObj))
                                {
                                    ValuePattern vp = patObj as ValuePattern;
                                    if (vp != null)
                                    {
                                        string val = vp.Current.Value;
                                        if (!string.IsNullOrEmpty(val))
                                        {
                                            string normVal = NormalizeLine(val);
                                            if (IsMeaningfulMessageLine(normVal) && batchDedup.Add(normVal))
                                                result.Add(normVal);
                                        }
                                    }
                                }
                            }
                            catch { }
                            try
                            {
                                if (el.TryGetCurrentPattern(TextPattern.Pattern, out patObj))
                                {
                                    TextPattern tp = patObj as TextPattern;
                                    if (tp != null && tp.DocumentRange != null)
                                    {
                                        string docText = tp.DocumentRange.GetText(400);
                                        if (!string.IsNullOrEmpty(docText))
                                        {
                                            string normDoc = NormalizeLine(docText);
                                            if (IsMeaningfulMessageLine(normDoc) && batchDedup.Add(normDoc))
                                                result.Add(normDoc);
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }

                    if (depth < MaxDepth)
                    {
                        AutomationElement child = null;
                        try { child = walker.GetFirstChild(el); } catch { }
                        List<AutomationElement> children = new List<AutomationElement>();
                        while (child != null && children.Count < 140)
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

            diag.VisitedNodes = visited;
            if (topKidsSb.Length > 0) diag.TopChildrenSummary = topKidsSb.ToString();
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
            if (UiNoiseLabels.Contains(s)) return false;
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
            File.WriteAllText(outputMdPath, sb.ToString(), new UTF8Encoding(true));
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
            lock (_a11yLock)
            {
                if (_enabledScreenReaderFlag)
                {
                    try
                    {
                        NativeMethods.SystemParametersInfo(NativeMethods.SPI_SETSCREENREADER, 0, IntPtr.Zero, NativeMethods.SPIF_SENDCHANGE);
                    }
                    catch { }
                    _enabledScreenReaderFlag = false;
                }
            }
            lock (_tracksLock)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
                _tracks.Clear();
                _fileAnchorsByApp.Clear();
                _lastVisualActivityUtc.Clear();
                _lastImageSignalUtc.Clear();
            }
        }
    }
}
