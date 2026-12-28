// GravityCore v1.2.1 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WindowDockHub
{
    public enum WeChatAutoBindState
    {
        NotApplicable = 0,
        WaitingForPhoto = 1,
        Bound = 2,
        RootNotFound = 3
    }

    public class WeChatAutoBindStatus
    {
        public WeChatAutoBindState State { get; set; }
        public string BoundImageDir { get; set; }
        public string BoundFileDir { get; set; }
    }

    public class WeChatAutoBindCompletedEventArgs
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public string BoundImageDir { get; set; }
        public string BoundFileDir { get; set; }
        public string TriggerFilePath { get; set; }
    }

    public class WeChatAutoBinder : IDisposable
    {
        private const int SignalWindowSeconds = 12;
        private const int DebounceMs = 600;

        private static readonly HashSet<string> ExcludedAccountDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "All Users", "all_users", "Applet", "WMPF", "Backup", "BackupFiles", "temp", "config"
        };

        private static readonly HashSet<string> ReservedAttachChildNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Thumb", "Image", "Img", "Cache", "Temp", "Rec", "Video"
        };

        private class PendingGroupCandidate
        {
            public string GroupRootDir;
            public string SiblingFileDir;
            public string TriggerFilePath;
            public DateTime DueUtc;
        }

        private readonly Dispatcher _dispatcher;
        private readonly Func<DockConfig> _getConfig;
        private readonly Func<AppItemConfig, WindowRole> _resolveWindowRole;
        private readonly ChatTextCollector _textCollector;
        private readonly Action _saveAndSyncConfig;

        private readonly object _lock = new object();
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private readonly List<string> _watchedRoots = new List<string>();
        private readonly List<string> _pendingAppIds = new List<string>();
        private readonly HashSet<string> _alreadyBoundGroupRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PendingGroupCandidate> _candidates = new Dictionary<string, PendingGroupCandidate>(StringComparer.OrdinalIgnoreCase);
        private Timer _debounceTimer;
        private bool _disposed;

        public event Action<WeChatAutoBindCompletedEventArgs> BindingCompleted;

        public WeChatAutoBinder(
            Dispatcher dispatcher,
            Func<DockConfig> getConfig,
            Func<AppItemConfig, WindowRole> resolveWindowRole,
            ChatTextCollector textCollector,
            Action saveAndSyncConfig)
        {
            _dispatcher = dispatcher;
            _getConfig = getConfig;
            _resolveWindowRole = resolveWindowRole;
            _textCollector = textCollector;
            _saveAndSyncConfig = saveAndSyncConfig;
        }

        public static bool IsWeChatProcess(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            string p = processName.Trim();
            if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                p = p.Substring(0, p.Length - 4);
            return string.Equals(p, "WeChat", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(p, "Weixin", StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryExtractWeChatGroupRoot(string path, out string groupRootDir, out string siblingFileDir)
        {
            groupRootDir = string.Empty;
            siblingFileDir = string.Empty;
            if (string.IsNullOrEmpty(path)) return false;

            string norm = path.Trim().Replace('/', '\\');
            while (norm.Length > 3 && norm.EndsWith("\\", StringComparison.Ordinal))
                norm = norm.Substring(0, norm.Length - 1);

            // WeChat 3.x: ...\FileStorage\MsgAttach\<GroupHash>(\Thumb\YYYY-MM\...)
            if (TryExtractAfterMarker(norm, @"\FileStorage\MsgAttach\", @"\FileStorage\File", out groupRootDir, out siblingFileDir))
                return true;

            // WeChat 4.x: ...\msg\attach\<GroupHash>(\YYYY-MM\Img\...)
            if (TryExtractAfterMarker(norm, @"\msg\attach\", @"\msg\file", out groupRootDir, out siblingFileDir))
                return true;

            return false;
        }

        private static bool TryExtractAfterMarker(
            string normalizedPath,
            string attachMarker,
            string siblingMarker,
            out string groupRootDir,
            out string siblingFileDir)
        {
            groupRootDir = string.Empty;
            siblingFileDir = string.Empty;

            int idx = normalizedPath.IndexOf(attachMarker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;

            string accountRoot = normalizedPath.Substring(0, idx);
            string after = normalizedPath.Substring(idx + attachMarker.Length);
            if (string.IsNullOrEmpty(after)) return false;

            int nextSlash = after.IndexOf('\\');
            string hashSegment = nextSlash >= 0 ? after.Substring(0, nextSlash) : after;
            hashSegment = hashSegment.Trim();
            if (!IsValidGroupHashSegment(hashSegment)) return false;

            string exactAttachBase = normalizedPath.Substring(0, idx + attachMarker.Length);
            groupRootDir = exactAttachBase + hashSegment;

            if (!string.IsNullOrEmpty(accountRoot))
            {
                string candidateSibling = accountRoot + siblingMarker;
                if (Directory.Exists(candidateSibling))
                {
                    siblingFileDir = candidateSibling;
                }
            }
            return true;
        }

        private static bool IsValidGroupHashSegment(string seg)
        {
            if (string.IsNullOrEmpty(seg) || seg.Length < 16) return false;
            if (ReservedAttachChildNames.Contains(seg)) return false;
            for (int i = 0; i < seg.Length; i++)
            {
                if (char.IsWhiteSpace(seg[i])) return false;
            }
            return true;
        }

        public static string FindBoundWeChatGroupDir(List<string> watchDirs)
        {
            if (watchDirs == null || watchDirs.Count == 0) return string.Empty;
            for (int i = 0; i < watchDirs.Count; i++)
            {
                string groupRoot;
                string siblingFile;
                if (TryExtractWeChatGroupRoot(watchDirs[i], out groupRoot, out siblingFile))
                {
                    return groupRoot;
                }
            }
            return string.Empty;
        }

        public static List<string> DiscoverWeChatAttachRoots()
        {
            List<string> roots = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> baseDirs = new List<string>();
            HashSet<string> seenBase = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string docs = string.Empty;
            try { docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); } catch { }
            string appData = string.Empty;
            try { appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } catch { }

            Action<string> addBase = delegate(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                string cleaned = p.Trim().Trim('"');
                if (string.IsNullOrEmpty(cleaned)) return;
                if (string.Equals(cleaned, "MyDocument:", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(docs))
                    {
                        string d1 = Path.Combine(docs, "WeChat Files");
                        if (seenBase.Add(d1)) baseDirs.Add(d1);
                        string d2 = Path.Combine(docs, "xwechat_files");
                        if (seenBase.Add(d2)) baseDirs.Add(d2);
                    }
                    return;
                }
                if (seenBase.Add(cleaned)) baseDirs.Add(cleaned);
                string wcSub = Path.Combine(cleaned, "WeChat Files");
                if (seenBase.Add(wcSub)) baseDirs.Add(wcSub);
                string xwSub = Path.Combine(cleaned, "xwechat_files");
                if (seenBase.Add(xwSub)) baseDirs.Add(xwSub);
                try
                {
                    DirectoryInfo parent = Directory.GetParent(cleaned);
                    if (parent != null && parent.Exists)
                    {
                        string sibWc = Path.Combine(parent.FullName, "WeChat Files");
                        if (Directory.Exists(sibWc) && seenBase.Add(sibWc)) baseDirs.Add(sibWc);
                        string sibXw = Path.Combine(parent.FullName, "xwechat_files");
                        if (Directory.Exists(sibXw) && seenBase.Add(sibXw)) baseDirs.Add(sibXw);
                    }
                }
                catch { }
            };

            // 1. Registry HKCU\Software\Tencent\WeChat\FileSavePath
            TryReadRegString(Registry.CurrentUser, @"Software\Tencent\WeChat", "FileSavePath", addBase);

            // 2. Registry HKCU\Software\Tencent\Weixin
            TryReadRegString(Registry.CurrentUser, @"Software\Tencent\Weixin", "FileSavePath", addBase);
            TryReadRegString(Registry.CurrentUser, @"Software\Tencent\Weixin", "DataPath", addBase);

            // 3. WeChat 3.x & 4.x (xwechat) .ini config files
            if (!string.IsNullOrEmpty(appData))
            {
                try
                {
                    string iniPath = Path.Combine(appData, @"Tencent\WeChat\All Users\config\3ebffe94.ini");
                    if (File.Exists(iniPath))
                    {
                        string iniVal = File.ReadAllText(iniPath).Trim();
                        addBase(iniVal);
                    }
                }
                catch { }

                string[] xwechatIniDirs = new string[]
                {
                    Path.Combine(appData, @"Tencent\xwechat\config"),
                    Path.Combine(appData, @"Tencent\xwechat\All Users\config")
                };
                for (int d = 0; d < xwechatIniDirs.Length; d++)
                {
                    try
                    {
                        if (!Directory.Exists(xwechatIniDirs[d])) continue;
                        string[] iniFiles = Directory.GetFiles(xwechatIniDirs[d], "*.ini");
                        for (int k = 0; k < iniFiles.Length; k++)
                        {
                            try
                            {
                                string content = File.ReadAllText(iniFiles[k]);
                                if (string.IsNullOrEmpty(content)) continue;
                                string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                for (int l = 0; l < lines.Length; l++)
                                {
                                    string line = lines[l].Trim().Trim('"');
                                    if (string.IsNullOrEmpty(line)) continue;
                                    if (string.Equals(line, "MyDocument:", StringComparison.OrdinalIgnoreCase) ||
                                        line.IndexOf(":\\", StringComparison.Ordinal) == 1 ||
                                        line.IndexOf(":/", StringComparison.Ordinal) == 1 ||
                                        line.StartsWith("\\\\", StringComparison.Ordinal))
                                    {
                                        addBase(line.Replace('/', '\\'));
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }

            // 4. Default MyDocuments paths
            if (!string.IsNullOrEmpty(docs))
            {
                addBase(Path.Combine(docs, "WeChat Files"));
                addBase(Path.Combine(docs, "xwechat_files"));
            }

            // 5. All local fixed drives (e.g. C:\, D:\, E:\, F:\, G:\ ...)
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    try
                    {
                        DriveInfo di = drives[i];
                        if (di == null || di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                        string driveRoot = di.RootDirectory.FullName;
                        if (string.IsNullOrEmpty(driveRoot)) continue;

                        string xwRoot = Path.Combine(driveRoot, "xwechat_files");
                        if (Directory.Exists(xwRoot) && seenBase.Add(xwRoot)) baseDirs.Add(xwRoot);

                        string wcRoot = Path.Combine(driveRoot, "WeChat Files");
                        if (Directory.Exists(wcRoot) && seenBase.Add(wcRoot)) baseDirs.Add(wcRoot);
                    }
                    catch { }
                }
            }
            catch { }

            for (int i = 0; i < baseDirs.Count; i++)
            {
                string b = baseDirs[i];
                if (!Directory.Exists(b)) continue;
                try
                {
                    string[] accts = Directory.GetDirectories(b);
                    for (int j = 0; j < accts.Length; j++)
                    {
                        string acctDir = accts[j];
                        string acctName = Path.GetFileName(acctDir);
                        if (string.IsNullOrEmpty(acctName) || ExcludedAccountDirs.Contains(acctName)) continue;

                        string attach3 = Path.Combine(acctDir, @"FileStorage\MsgAttach");
                        if (Directory.Exists(attach3) && seen.Add(attach3))
                        {
                            roots.Add(attach3);
                        }

                        string attach4 = Path.Combine(acctDir, @"msg\attach");
                        if (Directory.Exists(attach4) && seen.Add(attach4))
                        {
                            roots.Add(attach4);
                        }
                    }
                }
                catch { }
            }

            return roots;
        }

        private static void TryReadRegString(RegistryKey hive, string subKey, string valueName, Action<string> onFound)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(subKey, false))
                {
                    if (key == null) return;
                    object val = key.GetValue(valueName);
                    string s = val as string;
                    if (!string.IsNullOrEmpty(s)) onFound(s);
                }
            }
            catch { }
        }

        public WeChatAutoBindStatus GetStatusForApp(AppItemConfig app, bool effectiveEnabled, List<string> currentWatchDirs)
        {
            WeChatAutoBindStatus status = new WeChatAutoBindStatus();
            status.State = WeChatAutoBindState.NotApplicable;
            status.BoundImageDir = string.Empty;
            status.BoundFileDir = string.Empty;

            if (app == null || app.IsWebView || !IsWeChatProcess(app.ProcessName))
                return status;

            if (_resolveWindowRole != null && _resolveWindowRole(app) != WindowRole.Chat)
                return status;

            string boundImg = FindBoundWeChatGroupDir(currentWatchDirs);
            if (!string.IsNullOrEmpty(boundImg))
            {
                string groupRoot;
                string siblingFile;
                TryExtractWeChatGroupRoot(boundImg, out groupRoot, out siblingFile);
                status.State = WeChatAutoBindState.Bound;
                status.BoundImageDir = boundImg;
                status.BoundFileDir = siblingFile;
                return status;
            }

            List<string> roots = DiscoverWeChatAttachRoots();
            if (roots.Count == 0)
            {
                status.State = WeChatAutoBindState.RootNotFound;
                return status;
            }

            status.State = WeChatAutoBindState.WaitingForPhoto;
            return status;
        }

        public void SyncApps(List<AppItemConfig> allApps)
        {
            if (_disposed) return;

            HashSet<string> boundRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> pendingIds = new List<string>();

            if (allApps != null)
            {
                for (int i = 0; i < allApps.Count; i++)
                {
                    AppItemConfig a = allApps[i];
                    if (a == null || a.IsWebView) continue;

                    List<string> dirs = (a.ChatCollector != null) ? a.ChatCollector.WatchDirectories : null;
                    string boundDir = FindBoundWeChatGroupDir(dirs);
                    if (!string.IsNullOrEmpty(boundDir))
                    {
                        boundRoots.Add(NormalizeDirKey(boundDir));
                        continue;
                    }

                    bool collectorOn = a.ChatCollector != null && a.ChatCollector.Enabled;
                    if (!collectorOn) continue;
                    if (!IsWeChatProcess(a.ProcessName)) continue;
                    if (_resolveWindowRole != null && _resolveWindowRole(a) != WindowRole.Chat) continue;

                    pendingIds.Add(a.Id);
                }
            }

            lock (_lock)
            {
                _alreadyBoundGroupRoots.Clear();
                foreach (string br in boundRoots) _alreadyBoundGroupRoots.Add(br);

                _pendingAppIds.Clear();
                _pendingAppIds.AddRange(pendingIds);

                if (_pendingAppIds.Count == 0)
                {
                    StopWatchersLocked();
                    return;
                }

                List<string> attachRoots = DiscoverWeChatAttachRoots();
                if (attachRoots.Count == 0)
                {
                    StopWatchersLocked();
                    return;
                }

                bool sameRoots = attachRoots.Count == _watchedRoots.Count;
                if (sameRoots)
                {
                    for (int i = 0; i < attachRoots.Count; i++)
                    {
                        if (!string.Equals(attachRoots[i], _watchedRoots[i], StringComparison.OrdinalIgnoreCase))
                        {
                            sameRoots = false;
                            break;
                        }
                    }
                }

                if (!sameRoots || _watchers.Count == 0)
                {
                    StopWatchersLocked();
                    for (int i = 0; i < attachRoots.Count; i++)
                    {
                        string root = attachRoots[i];
                        try
                        {
                            FileSystemWatcher fsw = new FileSystemWatcher(root);
                            fsw.IncludeSubdirectories = true;
                            fsw.InternalBufferSize = 65536;
                            fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime;
                            fsw.Created += OnAttachFileEvent;
                            fsw.Changed += OnAttachFileEvent;
                            fsw.Renamed += OnAttachFileRenamed;
                            fsw.EnableRaisingEvents = true;
                            _watchers.Add(fsw);
                            _watchedRoots.Add(root);
                            Logger.Info("WeChatAutoBinder watching attach root: " + root);
                        }
                        catch (Exception ex)
                        {
                            Logger.Error("WeChatAutoBinder failed to watch " + root, ex);
                        }
                    }
                }

                if (_watchers.Count > 0 && _debounceTimer == null && !_disposed)
                {
                    _debounceTimer = new Timer(OnDebounceTick, null, 500, 450);
                }
            }
        }

        private void OnAttachFileEvent(object sender, FileSystemEventArgs e)
        {
            HandleCandidatePath(e != null ? e.FullPath : null);
        }

        private void OnAttachFileRenamed(object sender, RenamedEventArgs e)
        {
            HandleCandidatePath(e != null ? e.FullPath : null);
        }

        private void HandleCandidatePath(string fullPath)
        {
            if (_disposed || string.IsNullOrEmpty(fullPath)) return;

            string ext = Path.GetExtension(fullPath);
            if (!string.Equals(ext, ".dat", StringComparison.OrdinalIgnoreCase) &&
                !ChatImageDecoder.IsStandardImageExtension(ext))
            {
                return;
            }

            string groupRoot;
            string siblingFile;
            if (!TryExtractWeChatGroupRoot(fullPath, out groupRoot, out siblingFile))
                return;

            string rootKey = NormalizeDirKey(groupRoot);
            lock (_lock)
            {
                if (_pendingAppIds.Count == 0) return;
                if (_alreadyBoundGroupRoots.Contains(rootKey)) return;

                PendingGroupCandidate cand;
                if (!_candidates.TryGetValue(rootKey, out cand))
                {
                    cand = new PendingGroupCandidate();
                    cand.GroupRootDir = groupRoot;
                    cand.SiblingFileDir = siblingFile;
                    _candidates[rootKey] = cand;
                }
                cand.TriggerFilePath = fullPath;
                cand.DueUtc = DateTime.UtcNow.AddMilliseconds(DebounceMs);
            }
        }

        private void OnDebounceTick(object state)
        {
            if (_disposed) return;

            List<PendingGroupCandidate> ready = new List<PendingGroupCandidate>();
            DateTime nowUtc = DateTime.UtcNow;

            lock (_lock)
            {
                if (_pendingAppIds.Count == 0)
                {
                    _candidates.Clear();
                    return;
                }

                List<string> rmKeys = new List<string>();
                foreach (KeyValuePair<string, PendingGroupCandidate> kv in _candidates)
                {
                    if (kv.Value.DueUtc <= nowUtc)
                    {
                        ready.Add(kv.Value);
                        rmKeys.Add(kv.Key);
                    }
                }
                for (int i = 0; i < rmKeys.Count; i++) _candidates.Remove(rmKeys[i]);
            }

            for (int i = 0; i < ready.Count; i++)
            {
                if (_disposed) return;
                EvaluateCandidate(ready[i]);
            }
        }

        private void EvaluateCandidate(PendingGroupCandidate cand)
        {
            if (cand == null || string.IsNullOrEmpty(cand.GroupRootDir)) return;

            string rootKey = NormalizeDirKey(cand.GroupRootDir);
            List<string> pendingSnapshot;
            lock (_lock)
            {
                if (_pendingAppIds.Count == 0 || _alreadyBoundGroupRoots.Contains(rootKey))
                    return;
                pendingSnapshot = new List<string>(_pendingAppIds);
            }

            string targetAppId = null;

            if (pendingSnapshot.Count == 1)
            {
                targetAppId = pendingSnapshot[0];
            }
            else if (pendingSnapshot.Count >= 2 && _textCollector != null)
            {
                // Trigger an immediate UIA scan across waiting WeChat chat windows before cross-checking
                for (int i = 0; i < pendingSnapshot.Count; i++)
                {
                    try { _textCollector.ScanWindowNow(pendingSnapshot[i]); } catch { }
                }

                DateTime cutoffUtc = DateTime.UtcNow.AddSeconds(-SignalWindowSeconds);

                // Priority 1: unique window with recent image message cue
                List<string> imgMatches = new List<string>();
                for (int i = 0; i < pendingSnapshot.Count; i++)
                {
                    if (_textCollector.GetLastImageSignalUtc(pendingSnapshot[i]) >= cutoffUtc)
                        imgMatches.Add(pendingSnapshot[i]);
                }

                if (imgMatches.Count == 1)
                {
                    targetAppId = imgMatches[0];
                }
                else if (imgMatches.Count == 0)
                {
                    // Priority 2: unique window with recent UIA / title visual refresh
                    List<string> actMatches = new List<string>();
                    for (int i = 0; i < pendingSnapshot.Count; i++)
                    {
                        if (_textCollector.GetLastVisualActivityUtc(pendingSnapshot[i]) >= cutoffUtc)
                            actMatches.Add(pendingSnapshot[i]);
                    }
                    if (actMatches.Count == 1)
                    {
                        targetAppId = actMatches[0];
                    }
                }
                // On tie or no signal: deliberately skip and wait for next photo (strict no-false-bind)
            }

            if (string.IsNullOrEmpty(targetAppId)) return;

            lock (_lock)
            {
                if (!_alreadyBoundGroupRoots.Add(rootKey))
                    return;
                _pendingAppIds.Remove(targetAppId);
            }

            string capAppId = targetAppId;
            string capImgDir = cand.GroupRootDir;
            string capFileDir = cand.SiblingFileDir;
            string capTrigger = cand.TriggerFilePath;

            if (_dispatcher != null)
            {
                _dispatcher.BeginInvoke(new Action(delegate()
                {
                    CommitBindingOnUiThread(capAppId, capImgDir, capFileDir, capTrigger);
                }));
            }
            else
            {
                CommitBindingOnUiThread(capAppId, capImgDir, capFileDir, capTrigger);
            }
        }

        private void CommitBindingOnUiThread(string appId, string boundImgDir, string boundFileDir, string triggerPath)
        {
            if (_disposed) return;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null || cfg.Apps == null) return;

            AppItemConfig target = null;
            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                if (cfg.Apps[i] != null && string.Equals(cfg.Apps[i].Id, appId, StringComparison.OrdinalIgnoreCase))
                {
                    target = cfg.Apps[i];
                    break;
                }
            }

            if (target == null || target.ChatCollector == null || !target.ChatCollector.Enabled)
            {
                SyncApps(cfg.Apps);
                return;
            }

            if (target.ChatCollector.WatchDirectories == null)
                target.ChatCollector.WatchDirectories = new List<string>();

            if (!string.IsNullOrEmpty(FindBoundWeChatGroupDir(target.ChatCollector.WatchDirectories)))
            {
                SyncApps(cfg.Apps);
                return;
            }

            string addedFileDir = string.Empty;
            if (!ContainsDirIgnoreCase(target.ChatCollector.WatchDirectories, boundImgDir))
            {
                target.ChatCollector.WatchDirectories.Add(boundImgDir);
            }

            if (!string.IsNullOrEmpty(boundFileDir) &&
                Directory.Exists(boundFileDir) &&
                !ContainsDirIgnoreCase(target.ChatCollector.WatchDirectories, boundFileDir))
            {
                target.ChatCollector.WatchDirectories.Add(boundFileDir);
                addedFileDir = boundFileDir;
            }

            string winName = string.IsNullOrEmpty(target.Name) ? target.ProcessName : target.Name;
            Logger.Info("WeChatAutoBinder bound '" + winName + "' -> img=" + boundImgDir + (string.IsNullOrEmpty(addedFileDir) ? string.Empty : (", file=" + addedFileDir)));

            // Save config.json, sync ChatFileWatcher, and release WeChatAutoBinder watchers when no longer needed
            if (_saveAndSyncConfig != null)
            {
                _saveAndSyncConfig();
            }
            else
            {
                SyncApps(cfg.Apps);
            }

            WeChatAutoBindCompletedEventArgs args = new WeChatAutoBindCompletedEventArgs();
            args.AppId = appId;
            args.WindowName = winName;
            args.BoundImageDir = boundImgDir;
            args.BoundFileDir = addedFileDir;
            args.TriggerFilePath = triggerPath;

            Action<WeChatAutoBindCompletedEventArgs> h = BindingCompleted;
            if (h != null) h(args);
        }

        private static bool ContainsDirIgnoreCase(List<string> dirs, string targetDir)
        {
            if (dirs == null || string.IsNullOrEmpty(targetDir)) return false;
            string t = NormalizeDirKey(targetDir);
            for (int i = 0; i < dirs.Count; i++)
            {
                if (NormalizeDirKey(dirs[i]) == t) return true;
            }
            return false;
        }

        private static string NormalizeDirKey(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return string.Empty;
            string s = dir.Trim().Replace('/', '\\').ToLowerInvariant();
            while (s.Length > 3 && s.EndsWith("\\", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);
            return s;
        }

        private void StopWatchersLocked()
        {
            if (_debounceTimer != null)
            {
                _debounceTimer.Dispose();
                _debounceTimer = null;
            }
            for (int i = 0; i < _watchers.Count; i++)
            {
                try
                {
                    _watchers[i].EnableRaisingEvents = false;
                    _watchers[i].Dispose();
                }
                catch { }
            }
            _watchers.Clear();
            _watchedRoots.Clear();
            _candidates.Clear();
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_lock)
            {
                StopWatchersLocked();
                _pendingAppIds.Clear();
                _alreadyBoundGroupRoots.Clear();
            }
        }
    }
}
