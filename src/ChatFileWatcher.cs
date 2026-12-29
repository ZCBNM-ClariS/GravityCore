// GravityCore v1.2.1 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace WindowDockHub
{
    public class StagedFileRecord
    {
        public long TimestampTicksLocal { get; set; }
        public string Category { get; set; } // "images" or "files"
        public string Sha256 { get; set; }
        public string LogicalKey { get; set; }
        public string StoredRelativePath { get; set; }
        public string OriginalFileName { get; set; }
        public long SizeBytes { get; set; }
    }

    public class ChatFileWatcher : IDisposable
    {
        private static readonly HashSet<string> DocAndAudioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".txt", ".csv", ".rtf", ".md", ".wps", ".et", ".dps",
            ".zip", ".rar", ".7z", ".tar", ".gz",
            ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".flac", ".amr",
            ".mp4", ".mov", ".mkv", ".avi", ".webm"
        };

        private static readonly string[] ThumbSuffixes = new string[]
        {
            "_thumb", "-thumb", ".thumb", "_small", "-small", "_t"
        };

        private static readonly string[] HdSuffixes = new string[]
        {
            "_h", "_hd", "_raw", "_o"
        };

        private class PendingItem
        {
            public string AppId;
            public string FullPath;
            public DateTime DueUtc;
            public int Attempts;
            public int AnchorMissRetries;
        }

        private class AppWatchContext
        {
            public string AppId;
            public string DirsSignature;
            public List<FileSystemWatcher> Watchers = new List<FileSystemWatcher>();
            public HashSet<string> KnownHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, StagedFileRecord> ImageByLogicalKey = new Dictionary<string, StagedFileRecord>(StringComparer.OrdinalIgnoreCase);
            public readonly object IndexLock = new object();
        }

        private readonly Func<string, string, bool> _hasFileAnchorMatch;
        private readonly Action<string> _requestImmediateTextScan;
        private readonly Func<string> _getWeChatV2AesKey;
        private readonly Dictionary<string, AppWatchContext> _contexts = new Dictionary<string, AppWatchContext>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PendingItem> _pending = new Dictionary<string, PendingItem>(StringComparer.OrdinalIgnoreCase);
        private readonly object _syncLock = new object();
        private DateTime _lastV2KeyHintUtc = DateTime.MinValue;
        private Timer _debounceTimer;
        private bool _disposed;

        public event Action<string, string> WatchErrorOccurred;
        public event Action<string> WatchHealthy;

        public ChatFileWatcher()
            : this(null, null, null)
        {
        }

        public ChatFileWatcher(Func<string, string, bool> hasFileAnchorMatch, Action<string> requestImmediateTextScan)
            : this(hasFileAnchorMatch, requestImmediateTextScan, null)
        {
        }

        public ChatFileWatcher(
            Func<string, string, bool> hasFileAnchorMatch,
            Action<string> requestImmediateTextScan,
            Func<string> getWeChatV2AesKey)
        {
            _hasFileAnchorMatch = hasFileAnchorMatch;
            _requestImmediateTextScan = requestImmediateTextScan;
            _getWeChatV2AesKey = getWeChatV2AesKey;
        }

        public static bool IsIsolatedImageDirectory(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string groupRoot;
            string siblingFile;
            if (WeChatAutoBinder.TryExtractWeChatGroupRoot(path, out groupRoot, out siblingFile))
                return true;

            string norm = path.Replace('/', '\\').ToLowerInvariant();
            if (norm.IndexOf(@"\msgattach\", StringComparison.Ordinal) >= 0) return true;
            if (norm.IndexOf(@"\msg\attach\", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public void EnqueueExternalPath(string appId, string fullPath)
        {
            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(fullPath)) return;
            EnqueuePath(appId, fullPath);
        }

        public void SyncApps(List<AppItemConfig> allApps)
        {
            lock (_syncLock)
            {
                HashSet<string> desired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (allApps != null)
                {
                    for (int i = 0; i < allApps.Count; i++)
                    {
                        AppItemConfig cfg = allApps[i];
                        if (cfg == null || cfg.ChatCollector == null || !cfg.ChatCollector.Enabled) continue;
                        if (cfg.ChatCollector.WatchDirectories == null || cfg.ChatCollector.WatchDirectories.Count == 0) continue;

                        List<string> effectiveDirs = ExpandWeChatWatchDirs(cfg.ChatCollector.WatchDirectories);
                        desired.Add(cfg.Id);
                        string sig = BuildDirsSignature(effectiveDirs);
                        AppWatchContext ctx;
                        if (_contexts.TryGetValue(cfg.Id, out ctx))
                        {
                            if (ctx.DirsSignature == sig) continue;
                            DisposeWatchers(ctx);
                            ctx.DirsSignature = sig;
                            SetupWatchers(ctx, effectiveDirs);
                        }
                        else
                        {
                            ctx = new AppWatchContext();
                            ctx.AppId = cfg.Id;
                            ctx.DirsSignature = sig;
                            LoadIndex(ctx);
                            SetupWatchers(ctx, effectiveDirs);
                            _contexts[cfg.Id] = ctx;
                        }
                    }
                }

                List<string> toRemove = new List<string>();
                foreach (KeyValuePair<string, AppWatchContext> kv in _contexts)
                {
                    if (!desired.Contains(kv.Key)) toRemove.Add(kv.Key);
                }
                for (int i = 0; i < toRemove.Count; i++)
                {
                    AppWatchContext old = _contexts[toRemove[i]];
                    DisposeWatchers(old);
                    _contexts.Remove(toRemove[i]);
                }

                if (_contexts.Count > 0 && _debounceTimer == null && !_disposed)
                {
                    _debounceTimer = new Timer(OnDebounceTick, null, 800, 600);
                }
                else if (_contexts.Count == 0 && _debounceTimer != null)
                {
                    _debounceTimer.Dispose();
                    _debounceTimer = null;
                }
            }
        }

        private static List<string> ExpandWeChatWatchDirs(List<string> configuredDirs)
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (configuredDirs == null) return result;
            for (int i = 0; i < configuredDirs.Count; i++)
            {
                string d = configuredDirs[i];
                if (string.IsNullOrEmpty(d)) continue;
                string trimmed = d.Trim();
                if (seen.Add(trimmed)) result.Add(trimmed);

                string groupRoot;
                string siblingFile;
                if (WeChatAutoBinder.TryExtractWeChatGroupRoot(trimmed, out groupRoot, out siblingFile))
                {
                    if (!string.IsNullOrEmpty(siblingFile) && Directory.Exists(siblingFile) && seen.Add(siblingFile))
                    {
                        result.Add(siblingFile);
                    }
                }
            }
            return result;
        }

        private static string BuildDirsSignature(List<string> dirs)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < dirs.Count; i++)
            {
                if (!string.IsNullOrEmpty(dirs[i]))
                {
                    sb.Append(dirs[i].Trim().ToLowerInvariant());
                    sb.Append('|');
                }
            }
            return sb.ToString();
        }

        private void SetupWatchers(AppWatchContext ctx, List<string> dirs)
        {
            bool anyError = false;
            string firstError = string.Empty;
            for (int i = 0; i < dirs.Count; i++)
            {
                string dir = dirs[i];
                if (string.IsNullOrEmpty(dir)) continue;
                if (!Directory.Exists(dir))
                {
                    anyError = true;
                    string msg = "监听目录不存在: " + dir;
                    if (string.IsNullOrEmpty(firstError)) firstError = msg;
                    Logger.Error("ChatFileWatcher " + msg, null);
                    continue;
                }
                try
                {
                    FileSystemWatcher fsw = new FileSystemWatcher(dir);
                    fsw.IncludeSubdirectories = true;
                    fsw.InternalBufferSize = 65536;
                    fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime;
                    string capAppId = ctx.AppId;
                    string capDir = dir;
                    fsw.Created += delegate(object s, FileSystemEventArgs e) { EnqueuePath(capAppId, e.FullPath); };
                    fsw.Changed += delegate(object s, FileSystemEventArgs e) { EnqueuePath(capAppId, e.FullPath); };
                    fsw.Renamed += delegate(object s, RenamedEventArgs e) { EnqueuePath(capAppId, e.FullPath); };
                    fsw.Error += delegate(object s, ErrorEventArgs e)
                    {
                        Exception fswEx = e != null ? e.GetException() : null;
                        string errDetail = fswEx != null ? fswEx.Message : "Unknown FileSystemWatcher error";
                        Logger.Error("ChatFileWatcher error on " + capDir + ": " + errDetail, fswEx);
                        Action<string, string> eh = WatchErrorOccurred;
                        if (eh != null) eh(capAppId, "目录监听异常: " + errDetail);
                    };
                    fsw.EnableRaisingEvents = true;
                    ctx.Watchers.Add(fsw);
                    Logger.Info("ChatFileWatcher watching dir for " + ctx.AppId + ": " + dir);
                }
                catch (Exception ex)
                {
                    anyError = true;
                    string msg = "目录监听失败: " + ex.Message;
                    if (string.IsNullOrEmpty(firstError)) firstError = msg;
                    Logger.Error("ChatFileWatcher failed to watch " + dir, ex);
                }
            }

            if (anyError)
            {
                Action<string, string> eh = WatchErrorOccurred;
                if (eh != null) eh(ctx.AppId, firstError);
            }
            else if (ctx.Watchers.Count > 0)
            {
                Action<string> hh = WatchHealthy;
                if (hh != null) hh(ctx.AppId);
            }
        }

        private static void DisposeWatchers(AppWatchContext ctx)
        {
            if (ctx == null) return;
            for (int i = 0; i < ctx.Watchers.Count; i++)
            {
                try
                {
                    ctx.Watchers[i].EnableRaisingEvents = false;
                    ctx.Watchers[i].Dispose();
                }
                catch { }
            }
            ctx.Watchers.Clear();
        }

        private void EnqueuePath(string appId, string fullPath)
        {
            if (_disposed || string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(fullPath)) return;
            string ext = Path.GetExtension(fullPath);
            bool isDoc = !string.IsNullOrEmpty(ext) && DocAndAudioExts.Contains(ext);
            bool isImgCandidate = ChatImageDecoder.IsCandidateImageExtension(ext);
            if (!isDoc && !isImgCandidate) return;

            string key = appId + "|" + fullPath.ToLowerInvariant();
            lock (_syncLock)
            {
                PendingItem item;
                if (!_pending.TryGetValue(key, out item))
                {
                    item = new PendingItem();
                    item.AppId = appId;
                    item.FullPath = fullPath;
                    item.Attempts = 0;
                    item.AnchorMissRetries = 0;
                    _pending[key] = item;
                }
                item.DueUtc = DateTime.UtcNow.AddMilliseconds(800);
            }
        }

        private void OnDebounceTick(object state)
        {
            if (_disposed) return;
            List<KeyValuePair<string, PendingItem>> ready = new List<KeyValuePair<string, PendingItem>>();
            DateTime now = DateTime.UtcNow;

            lock (_syncLock)
            {
                foreach (KeyValuePair<string, PendingItem> kv in _pending)
                {
                    if (kv.Value.DueUtc <= now) ready.Add(kv);
                }
                for (int i = 0; i < ready.Count; i++)
                {
                    _pending.Remove(ready[i].Key);
                }
            }

            for (int i = 0; i < ready.Count; i++)
            {
                if (_disposed) return;
                ProcessCandidate(ready[i].Value);
            }
        }

        private void ProcessCandidate(PendingItem item)
        {
            AppWatchContext ctx;
            lock (_syncLock)
            {
                if (!_contexts.TryGetValue(item.AppId, out ctx)) return;
            }

            try
            {
                if (!File.Exists(item.FullPath)) return;

                FileInfo fi1 = new FileInfo(item.FullPath);
                long sz1 = fi1.Length;
                if (sz1 <= 0)
                {
                    RequeueIfRetryable(item);
                    return;
                }

                // Wait for write stabilization
                Thread.Sleep(400);
                if (!File.Exists(item.FullPath)) return;
                FileInfo fi2 = new FileInfo(item.FullPath);
                if (fi2.Length != sz1)
                {
                    RequeueIfRetryable(item);
                    return;
                }

                string ext = Path.GetExtension(item.FullPath);
                bool isIsolatedImgDir = IsIsolatedImageDirectory(item.FullPath);
                bool isDatCache = string.Equals(ext, ".dat", StringComparison.OrdinalIgnoreCase);
                bool isDocOrMedia = !string.IsNullOrEmpty(ext) && DocAndAudioExts.Contains(ext);
                bool isPlainImg = ChatImageDecoder.IsStandardImageExtension(ext) || string.Equals(ext, ".bmp", StringComparison.OrdinalIgnoreCase);

                // Branch A: Group-isolated image directories or encrypted .dat cache bypass filename anchor filter
                if ((isIsolatedImgDir || isDatCache) && ChatImageDecoder.IsCandidateImageExtension(ext))
                {
                    ArchiveImageCandidate(ctx, item.FullPath);
                    return;
                }

                // Branch B: Shared/mixed directories require filename anchor match when anchor delegate is wired
                if (_hasFileAnchorMatch != null)
                {
                    if (!isDocOrMedia && !isPlainImg)
                    {
                        return;
                    }

                    string fileName = Path.GetFileName(item.FullPath);
                    if (!_hasFileAnchorMatch(ctx.AppId, fileName))
                    {
                        if (item.AnchorMissRetries < 2)
                        {
                            item.AnchorMissRetries++;
                            int delayMs = item.AnchorMissRetries == 1 ? 1500 : 2500;
                            if (_requestImmediateTextScan != null)
                            {
                                string capAppId = ctx.AppId;
                                ThreadPool.QueueUserWorkItem(delegate(object unused)
                                {
                                    try { _requestImmediateTextScan(capAppId); } catch { }
                                });
                            }
                            RequeueForAnchorRetry(item, delayMs);
                        }
                        else
                        {
                            Logger.Info("ChatFileWatcher: skipped unmatched shared-dir file after retries: " + fileName + " (appId=" + ctx.AppId + ")");
                        }
                        return;
                    }
                }

                if (isDocOrMedia)
                {
                    ArchiveDocumentOrAudio(ctx, item.FullPath);
                }
                else if (isPlainImg || ChatImageDecoder.IsCandidateImageExtension(ext))
                {
                    ArchiveImageCandidate(ctx, item.FullPath);
                }
            }
            catch (IOException)
            {
                RequeueIfRetryable(item);
            }
            catch (UnauthorizedAccessException)
            {
                RequeueIfRetryable(item);
            }
            catch (Exception ex)
            {
                Logger.Error("ChatFileWatcher error processing " + item.FullPath, ex);
            }
        }

        private void RequeueIfRetryable(PendingItem item)
        {
            item.Attempts++;
            if (item.Attempts > 5) return;
            item.DueUtc = DateTime.UtcNow.AddMilliseconds(900 + item.Attempts * 400);
            string key = item.AppId + "|" + item.FullPath.ToLowerInvariant();
            lock (_syncLock)
            {
                _pending[key] = item;
            }
        }

        private void RequeueForAnchorRetry(PendingItem item, int delayMs)
        {
            item.DueUtc = DateTime.UtcNow.AddMilliseconds(delayMs);
            string key = item.AppId + "|" + item.FullPath.ToLowerInvariant();
            lock (_syncLock)
            {
                _pending[key] = item;
            }
        }

        private void ArchiveDocumentOrAudio(AppWatchContext ctx, string sourcePath)
        {
            byte[] data;
            using (FileStream fs = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                data = new byte[fs.Length];
                int off = 0;
                while (off < data.Length)
                {
                    int n = fs.Read(data, off, data.Length - off);
                    if (n <= 0) break;
                    off += n;
                }
            }

            if (data.Length == 0) return;
            string hash = ChatImageDecoder.ComputeSha256Hex(data);

            lock (ctx.IndexLock)
            {
                if (ctx.KnownHashes.Contains(hash)) return;

                string stageDir = ChatTextCollector.GetAppStagingDir(ctx.AppId);
                string filesDir = Path.Combine(stageDir, "files");
                if (!Directory.Exists(filesDir)) Directory.CreateDirectory(filesDir);

                string origName = Path.GetFileName(sourcePath);
                string safeOrig = ChatTextCollector.SanitizeFolderName(origName);
                string shortHash = hash.Length >= 8 ? hash.Substring(0, 8) : hash;
                string storedName = string.Format("{0:yyyyMMdd_HHmmss}_{1}_{2}", DateTime.Now, shortHash, safeOrig);
                string relPath = "files/" + storedName;
                string destPath = Path.Combine(filesDir, storedName);

                File.WriteAllBytes(destPath, data);

                StagedFileRecord rec = new StagedFileRecord();
                rec.TimestampTicksLocal = DateTime.Now.Ticks;
                rec.Category = "files";
                rec.Sha256 = hash;
                rec.LogicalKey = string.Empty;
                rec.StoredRelativePath = relPath;
                rec.OriginalFileName = origName;
                rec.SizeBytes = data.Length;

                ctx.KnownHashes.Add(hash);
                AppendIndexRecord(ctx.AppId, rec);
            }
        }

        private void ArchiveImageCandidate(AppWatchContext ctx, string sourcePath)
        {
            string v2Key = _getWeChatV2AesKey != null ? _getWeChatV2AesKey() : string.Empty;
            ChatImageDecodeResult decoded = ChatImageDecoder.TryDecodeFile(sourcePath, v2Key);
            if (decoded == null || !decoded.Success || decoded.Data == null || decoded.Data.Length == 0)
            {
                if (decoded != null && decoded.NeedsV2AesKey)
                {
                    DateTime nowUtc = DateTime.UtcNow;
                    bool shouldLog = false;
                    lock (_syncLock)
                    {
                        if ((nowUtc - _lastV2KeyHintUtc).TotalMinutes >= 10)
                        {
                            _lastV2KeyHintUtc = nowUtc;
                            shouldLog = true;
                        }
                    }
                    if (shouldLog)
                    {
                        Logger.Info("WeChat 4.x V2 encrypted .dat detected (" + Path.GetFileName(sourcePath) + "); set the 16-char WeChat V2 AES key in Settings to decrypt automatically.");
                    }
                }
                return;
            }

            string origFileName = Path.GetFileName(sourcePath);
            int newTier = GetImageQualityTier(origFileName);
            string hash = ChatImageDecoder.ComputeSha256Hex(decoded.Data);
            string logicalKey = ComputeImageLogicalKey(sourcePath);

            lock (ctx.IndexLock)
            {
                if (ctx.KnownHashes.Contains(hash)) return;

                string stageDir = ChatTextCollector.GetAppStagingDir(ctx.AppId);
                string imgDir = Path.Combine(stageDir, "images");
                if (!Directory.Exists(imgDir)) Directory.CreateDirectory(imgDir);

                StagedFileRecord existing;
                if (!string.IsNullOrEmpty(logicalKey) && ctx.ImageByLogicalKey.TryGetValue(logicalKey, out existing))
                {
                    int existingTier = GetImageQualityTier(existing.OriginalFileName);
                    bool shouldReplace = (newTier > existingTier) ||
                                         (newTier == existingTier && decoded.Data.Length > existing.SizeBytes);
                    if (shouldReplace)
                    {
                        // Higher quality (*_h.dat > *.dat > *_t.dat) or larger same-tier image overwrites previous
                        string existingAbs = Path.Combine(stageDir, existing.StoredRelativePath.Replace('/', Path.DirectorySeparatorChar));
                        string newBase = Path.GetFileNameWithoutExtension(existingAbs) + decoded.Extension;
                        string newAbs = Path.Combine(imgDir, newBase);
                        string newRel = "images/" + newBase;

                        if (!string.Equals(existingAbs, newAbs, StringComparison.OrdinalIgnoreCase) && File.Exists(existingAbs))
                        {
                            try { File.Delete(existingAbs); } catch { }
                        }
                        File.WriteAllBytes(newAbs, decoded.Data);

                        existing.Sha256 = hash;
                        existing.SizeBytes = decoded.Data.Length;
                        existing.StoredRelativePath = newRel;
                        existing.OriginalFileName = origFileName;
                        existing.TimestampTicksLocal = DateTime.Now.Ticks;

                        ctx.KnownHashes.Add(hash);
                        AppendIndexRecord(ctx.AppId, existing);
                        return;
                    }
                    else
                    {
                        // Lower-quality thumbnail ignored when higher-quality image is already archived
                        return;
                    }
                }

                string shortHash = hash.Length >= 8 ? hash.Substring(0, 8) : hash;
                string storedName = string.Format("{0:yyyyMMdd_HHmmss}_{1}{2}", DateTime.Now, shortHash, decoded.Extension);
                string relPath = "images/" + storedName;
                string destPath = Path.Combine(imgDir, storedName);

                File.WriteAllBytes(destPath, decoded.Data);

                StagedFileRecord rec = new StagedFileRecord();
                rec.TimestampTicksLocal = DateTime.Now.Ticks;
                rec.Category = "images";
                rec.Sha256 = hash;
                rec.LogicalKey = logicalKey;
                rec.StoredRelativePath = relPath;
                rec.OriginalFileName = origFileName;
                rec.SizeBytes = decoded.Data.Length;

                ctx.KnownHashes.Add(hash);
                if (!string.IsNullOrEmpty(logicalKey))
                    ctx.ImageByLogicalKey[logicalKey] = rec;
                AppendIndexRecord(ctx.AppId, rec);
            }
        }

        public static int GetImageQualityTier(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return 2;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            if (string.IsNullOrEmpty(stem)) return 2;
            string s = stem.ToLowerInvariant();
            for (int i = 0; i < HdSuffixes.Length; i++)
            {
                if (s.EndsWith(HdSuffixes[i], StringComparison.Ordinal)) return 3;
            }
            if (s.StartsWith("thumb_", StringComparison.Ordinal)) return 1;
            for (int i = 0; i < ThumbSuffixes.Length; i++)
            {
                if (s.EndsWith(ThumbSuffixes[i], StringComparison.Ordinal)) return 1;
            }
            return 2;
        }

        public static string ComputeImageLogicalKey(string fullPath)
        {
            try
            {
                string dir = (Path.GetDirectoryName(fullPath) ?? string.Empty).Replace('/', '\\').ToLowerInvariant();
                // Normalize WeChat Thumb/Image sibling directories so full image replaces thumbnail cleanly
                dir = dir.Replace(@"\thumb\", @"\__media__\").Replace(@"\image\", @"\__media__\");
                if (dir.EndsWith(@"\thumb", StringComparison.Ordinal))
                    dir = dir.Substring(0, dir.Length - 6) + @"\__media__";
                else if (dir.EndsWith(@"\image", StringComparison.Ordinal))
                    dir = dir.Substring(0, dir.Length - 6) + @"\__media__";

                string stem = Path.GetFileNameWithoutExtension(fullPath) ?? string.Empty;
                string s = stem.ToLowerInvariant();
                if (s.StartsWith("thumb_", StringComparison.Ordinal))
                    s = s.Substring(6);
                bool stripped = false;
                for (int i = 0; i < HdSuffixes.Length; i++)
                {
                    if (s.EndsWith(HdSuffixes[i], StringComparison.Ordinal))
                    {
                        s = s.Substring(0, s.Length - HdSuffixes[i].Length);
                        stripped = true;
                        break;
                    }
                }
                if (!stripped)
                {
                    for (int i = 0; i < ThumbSuffixes.Length; i++)
                    {
                        if (s.EndsWith(ThumbSuffixes[i], StringComparison.Ordinal))
                        {
                            s = s.Substring(0, s.Length - ThumbSuffixes[i].Length);
                            break;
                        }
                    }
                }
                if (string.IsNullOrEmpty(s)) return string.Empty;
                return dir + "|" + s;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string GetIndexPath(string appId)
        {
            return Path.Combine(ChatTextCollector.GetAppStagingDir(appId), "files_index.log");
        }

        private static void AppendIndexRecord(string appId, StagedFileRecord rec)
        {
            try
            {
                string line = string.Format(
                    "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\r\n",
                    rec.TimestampTicksLocal,
                    rec.Category ?? "files",
                    rec.Sha256 ?? string.Empty,
                    (rec.LogicalKey ?? string.Empty).Replace("\t", " "),
                    (rec.StoredRelativePath ?? string.Empty).Replace("\t", " "),
                    (rec.OriginalFileName ?? string.Empty).Replace("\t", " "),
                    rec.SizeBytes);
                File.AppendAllText(GetIndexPath(appId), line, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Error("ChatFileWatcher index append failed for " + appId, ex);
            }
        }

        private void LoadIndex(AppWatchContext ctx)
        {
            try
            {
                string path = GetIndexPath(ctx.AppId);
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    StagedFileRecord rec = ParseIndexLine(lines[i]);
                    if (rec == null) continue;
                    if (!string.IsNullOrEmpty(rec.Sha256)) ctx.KnownHashes.Add(rec.Sha256);
                    if (rec.Category == "images" && !string.IsNullOrEmpty(rec.LogicalKey))
                    {
                        StagedFileRecord prev;
                        if (!ctx.ImageByLogicalKey.TryGetValue(rec.LogicalKey, out prev))
                        {
                            ctx.ImageByLogicalKey[rec.LogicalKey] = rec;
                        }
                        else
                        {
                            int rt = GetImageQualityTier(rec.OriginalFileName);
                            int pt = GetImageQualityTier(prev.OriginalFileName);
                            if (rt > pt || (rt == pt && rec.SizeBytes >= prev.SizeBytes))
                            {
                                ctx.ImageByLogicalKey[rec.LogicalKey] = rec;
                            }
                        }
                    }
                }
            }
            catch { }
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

        public static List<StagedFileRecord> QueryStagedFiles(string appId, DateTime startLocal, DateTime endLocal)
        {
            Dictionary<string, StagedFileRecord> latestByPath = new Dictionary<string, StagedFileRecord>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = GetIndexPath(appId);
                if (!File.Exists(path)) return new List<StagedFileRecord>();
                string stageDir = ChatTextCollector.GetAppStagingDir(appId);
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
                    string dedupKey = !string.IsNullOrEmpty(rec.LogicalKey) ? (rec.Category + "|" + rec.LogicalKey) : rec.StoredRelativePath;
                    StagedFileRecord prev;
                    if (!latestByPath.TryGetValue(dedupKey, out prev))
                    {
                        latestByPath[dedupKey] = rec;
                    }
                    else
                    {
                        int rt = rec.Category == "images" ? GetImageQualityTier(rec.OriginalFileName) : 2;
                        int pt = prev.Category == "images" ? GetImageQualityTier(prev.OriginalFileName) : 2;
                        if (rt > pt || (rt == pt && rec.SizeBytes >= prev.SizeBytes))
                        {
                            latestByPath[dedupKey] = rec;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ChatFileWatcher query failed for " + appId, ex);
            }
            return new List<StagedFileRecord>(latestByPath.Values);
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_syncLock)
            {
                if (_debounceTimer != null)
                {
                    _debounceTimer.Dispose();
                    _debounceTimer = null;
                }
                foreach (KeyValuePair<string, AppWatchContext> kv in _contexts)
                {
                    DisposeWatchers(kv.Value);
                }
                _contexts.Clear();
                _pending.Clear();
            }
        }
    }
}
