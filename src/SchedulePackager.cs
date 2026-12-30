// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    [DataContract]
    public class PackagerRuntimeState
    {
        [DataMember]
        public long LastPackTicksLocal { get; set; }

        [DataMember]
        public List<string> ProcessedSlotKeys { get; set; }

        public PackagerRuntimeState()
        {
            ProcessedSlotKeys = new List<string>();
        }
    }

    public class SchedulePromptEventArgs
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public string SlotId { get; set; }
        public string OccurrenceKey { get; set; }
        public DateTime WindowStartLocal { get; set; }
        public DateTime WindowEndLocal { get; set; }
        public string StartText { get; set; }
        public string EndText { get; set; }
    }

    public class MailToastEventArgs
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public string Message { get; set; }
        public bool IsError { get; set; }
        public string ArchiveDirectory { get; set; }
        public MailRetryContext RetryContext { get; set; }
    }

    public class PackRunSummary
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public bool SkippedNoNewData { get; set; }
        public bool ArchiveSaved { get; set; }
        public bool MailSent { get; set; }
        public bool AlreadyRunning { get; set; }
        public int MessageCount { get; set; }
        public int ImageCount { get; set; }
        public int DocCount { get; set; }
        public int TotalFileCount { get; set; }
        public int ZipPartCount { get; set; }
        public string RecipientUsed { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class SchedulePackager : IDisposable
    {
        public const long MaxSingleZipBytes = 20L * 1024L * 1024L;
        private const int CheckIntervalMs = 5000;

        private readonly Func<DockConfig> _getConfig;
        private readonly Func<string, ManagedAppState> _getState;

        private readonly HashSet<string> _activePromptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _runningApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();
        private Timer _timer;
        private bool _disposed;

        public event Action<SchedulePromptEventArgs> SchedulePromptRequested;
        public event Action<MailToastEventArgs> MailResultToastRequested;
        public event Action<string, string> PackOrMailErrorOccurred;
        public event Action<string> PackOrMailSucceeded;
        public event Action<string> PackingStateChanged;
        public event Action<string> WatermarkUpdated;

        public bool IsPackingApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            lock (_lock)
            {
                return _runningApps.Contains(appId);
            }
        }

        public static DateTime ResolveCurrentPeriodStartLocal(AppItemConfig app, DateTime nowLocal, out ChatScheduleSlotConfig activeSlot)
        {
            activeSlot = null;
            if (app == null) return nowLocal.Date;

            PackagerRuntimeState rt = LoadState(app.Id);
            DateTime lastPack = (rt != null && rt.LastPackTicksLocal > 0)
                ? new DateTime(rt.LastPackTicksLocal)
                : DateTime.MinValue;

            DateTime bestSlotStart = DateTime.MinValue;
            if (app.ChatCollector != null && app.ChatCollector.Schedules != null)
            {
                for (int i = 0; i < app.ChatCollector.Schedules.Count; i++)
                {
                    ChatScheduleSlotConfig slot = app.ChatCollector.Schedules[i];
                    if (slot == null || !slot.Enabled) continue;

                    TimeSpan startTs;
                    TimeSpan endTs;
                    if (!TryParseTimeOfDay(slot.StartTime, out startTs) || !TryParseTimeOfDay(slot.EndTime, out endTs))
                        continue;

                    DateTime winStart;
                    DateTime winEnd;
                    ResolveOccurrenceWindow(nowLocal, startTs, endTs, out winStart, out winEnd);
                    if (nowLocal >= winStart && nowLocal <= winEnd)
                    {
                        if (activeSlot == null || winStart > bestSlotStart)
                        {
                            activeSlot = slot;
                            bestSlotStart = winStart;
                        }
                    }
                }
            }

            if (activeSlot != null)
            {
                if (lastPack > DateTime.MinValue && lastPack > bestSlotStart && lastPack <= nowLocal)
                    return lastPack;
                return bestSlotStart;
            }

            if (lastPack > DateTime.MinValue && lastPack <= nowLocal)
                return lastPack;

            return nowLocal.Date;
        }

        public static PackagerRuntimeState LoadRuntimeState(string appId)
        {
            return LoadState(appId);
        }

        public static DateTime? GetNextScheduleTimeLocal(AppItemConfig app, DateTime nowLocal)
        {
            if (app == null || app.ChatCollector == null || app.ChatCollector.Schedules == null)
                return null;

            DateTime? earliest = null;
            for (int i = 0; i < app.ChatCollector.Schedules.Count; i++)
            {
                ChatScheduleSlotConfig slot = app.ChatCollector.Schedules[i];
                if (slot == null || !slot.Enabled) continue;

                TimeSpan startTs;
                TimeSpan endTs;
                if (!TryParseTimeOfDay(slot.StartTime, out startTs) || !TryParseTimeOfDay(slot.EndTime, out endTs))
                    continue;

                DateTime winStart;
                DateTime winEnd;
                ResolveOccurrenceWindow(nowLocal, startTs, endTs, out winStart, out winEnd);
                if (winEnd <= nowLocal)
                {
                    winEnd = winEnd.AddDays(1);
                }
                if (!earliest.HasValue || winEnd < earliest.Value)
                {
                    earliest = winEnd;
                }
            }
            return earliest;
        }

        public SchedulePackager(
            Func<DockConfig> getConfig,
            Func<string, ManagedAppState> getState)
        {
            _getConfig = getConfig;
            _getState = getState;
        }

        public void SyncTimer(bool anyEnabledWithSchedules)
        {
            lock (_lock)
            {
                if (anyEnabledWithSchedules && _timer == null && !_disposed)
                {
                    _timer = new Timer(OnTimerTick, null, 2000, CheckIntervalMs);
                }
                else if (!anyEnabledWithSchedules && _timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
            }
        }

        public static bool TryParseTimeOfDay(string text, out TimeSpan result)
        {
            result = TimeSpan.Zero;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            string[] parts = s.Split(':');
            if (parts.Length != 2) return false;
            int h;
            int m;
            if (!int.TryParse(parts[0], out h) || !int.TryParse(parts[1], out m)) return false;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            result = new TimeSpan(h, m, 0);
            return true;
        }

        public static void ResolveOccurrenceWindow(DateTime nowLocal, TimeSpan start, TimeSpan end, out DateTime winStart, out DateTime winEnd)
        {
            bool crossMidnight = start > end;
            DateTime endToday = nowLocal.Date.Add(end);

            if (crossMidnight)
            {
                DateTime startYest = nowLocal.Date.AddDays(-1).Add(start);
                if (nowLocal <= endToday.AddMinutes(3))
                {
                    winStart = startYest;
                    winEnd = endToday;
                }
                else
                {
                    winStart = nowLocal.Date.Add(start);
                    winEnd = nowLocal.Date.AddDays(1).Add(end);
                }
            }
            else
            {
                if (nowLocal <= endToday.AddMinutes(3))
                {
                    winStart = nowLocal.Date.Add(start);
                    winEnd = endToday;
                }
                else
                {
                    winStart = nowLocal.Date.AddDays(1).Add(start);
                    winEnd = nowLocal.Date.AddDays(1).Add(end);
                }
            }
        }

        private void OnTimerTick(object state)
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || cfg.Apps == null) return;

            DateTime now = DateTime.Now;
            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppItemConfig app = cfg.Apps[i];
                if (app == null || app.ChatCollector == null || !app.ChatCollector.Enabled) continue;
                if (app.ChatCollector.Schedules == null || app.ChatCollector.Schedules.Count == 0) continue;

                PackagerRuntimeState rt = LoadState(app.Id);
                for (int j = 0; j < app.ChatCollector.Schedules.Count; j++)
                {
                    ChatScheduleSlotConfig slot = app.ChatCollector.Schedules[j];
                    if (slot == null || !slot.Enabled) continue;

                    TimeSpan startTs;
                    TimeSpan endTs;
                    if (!TryParseTimeOfDay(slot.StartTime, out startTs) || !TryParseTimeOfDay(slot.EndTime, out endTs))
                        continue;

                    DateTime winStart;
                    DateTime winEnd;
                    ResolveOccurrenceWindow(now, startTs, endTs, out winStart, out winEnd);
                    string occKey = slot.Id + "|" + winEnd.ToString("yyyy-MM-dd_HHmm");

                    if (rt.ProcessedSlotKeys.Contains(occKey)) continue;

                    if (slot.SilentMode)
                    {
                        if (now >= winEnd && now <= winEnd.AddMinutes(3))
                        {
                            MarkProcessed(app.Id, rt, occKey);
                            Task unused = ExecutePackageAndSendAsync(app.Id, winStart, winEnd, false);
                        }
                    }
                    else
                    {
                        DateTime promptAt = winEnd.AddMinutes(-5);
                        if (now >= promptAt && now < winEnd)
                        {
                            bool shouldRaise = false;
                            lock (_lock)
                            {
                                if (_activePromptKeys.Add(occKey)) shouldRaise = true;
                            }
                            if (shouldRaise)
                            {
                                SchedulePromptEventArgs args = new SchedulePromptEventArgs();
                                args.AppId = app.Id;
                                args.WindowName = app.Name;
                                args.SlotId = slot.Id;
                                args.OccurrenceKey = occKey;
                                args.WindowStartLocal = winStart;
                                args.WindowEndLocal = winEnd;
                                args.StartText = slot.StartTime;
                                args.EndText = slot.EndTime;
                                Action<SchedulePromptEventArgs> h = SchedulePromptRequested;
                                if (h != null) h(args);
                            }
                        }
                        else if (now >= winEnd && now <= winEnd.AddMinutes(3))
                        {
                            bool alreadyPrompted;
                            lock (_lock)
                            {
                                alreadyPrompted = _activePromptKeys.Contains(occKey);
                            }
                            if (!alreadyPrompted)
                            {
                                MarkProcessed(app.Id, rt, occKey);
                                Task unused = ExecutePackageAndSendAsync(app.Id, winStart, winEnd, false);
                            }
                        }
                    }
                }
            }
        }

        public void ConfirmPromptSkip(string appId, string occKey)
        {
            lock (_lock) { _activePromptKeys.Remove(occKey); }
            PackagerRuntimeState rt = LoadState(appId);
            MarkProcessed(appId, rt, occKey);
        }

        public void ConfirmPromptPack(SchedulePromptEventArgs args)
        {
            if (args == null) return;
            lock (_lock) { _activePromptKeys.Remove(args.OccurrenceKey); }
            PackagerRuntimeState rt = LoadState(args.AppId);
            if (!rt.ProcessedSlotKeys.Contains(args.OccurrenceKey))
            {
                MarkProcessed(args.AppId, rt, args.OccurrenceKey);
                Task unused = ExecutePackageAndSendAsync(args.AppId, args.WindowStartLocal, args.WindowEndLocal, false);
            }
        }

        public Task TriggerManualPackAsync(string appId)
        {
            return TriggerManualPackAsync(appId, null, false);
        }

        public Task<PackRunSummary> TriggerManualPackAsync(string appId, string fallbackRecipientEmail, bool suppressToasts)
        {
            DateTime now = DateTime.Now;
            DateTime start;
            ManagedAppState st = _getState != null ? _getState(appId) : null;
            if (st != null && st.Config != null)
            {
                ChatScheduleSlotConfig unusedSlot;
                start = ResolveCurrentPeriodStartLocal(st.Config, now, out unusedSlot);
                if (start >= now) start = now.AddMinutes(-1);
            }
            else
            {
                PackagerRuntimeState rt = LoadState(appId);
                start = rt.LastPackTicksLocal > 0
                    ? new DateTime(rt.LastPackTicksLocal)
                    : now.AddHours(-24);
                if (start >= now) start = now.AddMinutes(-5);
            }
            return ExecutePackageAndSendAsync(appId, start, now, true, fallbackRecipientEmail, suppressToasts);
        }

        public Task<PackRunSummary> ExecutePackageAndSendAsync(string appId, DateTime rangeStartLocal, DateTime rangeEndLocal, bool isManual)
        {
            return ExecutePackageAndSendAsync(appId, rangeStartLocal, rangeEndLocal, isManual, null, false);
        }

        public async Task<PackRunSummary> ExecutePackageAndSendAsync(
            string appId,
            DateTime rangeStartLocal,
            DateTime rangeEndLocal,
            bool isManual,
            string fallbackRecipientEmail,
            bool suppressToasts)
        {
            PackRunSummary summary = new PackRunSummary();
            summary.AppId = appId;
            summary.WindowName = appId;

            lock (_lock)
            {
                if (!_runningApps.Add(appId))
                {
                    summary.AlreadyRunning = true;
                    return summary;
                }
            }
            Action<string> packStartH = PackingStateChanged;
            if (packStartH != null) packStartH(appId);

            string tempWorkDir = null;
            try
            {
                DockConfig cfg = _getConfig != null ? _getConfig() : null;
                ManagedAppState st = _getState != null ? _getState(appId) : null;
                if (cfg == null || st == null || st.Config == null)
                {
                    summary.ErrorMessage = "未找到窗口状态或配置";
                    return summary;
                }

                ChatCollectorAppConfig colCfg = st.Config.ChatCollector ?? new ChatCollectorAppConfig();
                string windowName = string.IsNullOrEmpty(st.Config.Name) ? st.Config.ProcessName : st.Config.Name;
                summary.WindowName = windowName;
                string safeName = WeChatDecryptClient.SanitizeFolderName(windowName);
                string archiveDir = ResolveArchiveDirectory(colCfg);

                if (isManual && !suppressToasts)
                {
                    RaiseMailToast(appId, windowName, L.F("toast.pack_started", windowName), false, archiveDir, null);
                }

                // Wait briefly for any in-flight media downloads to flush
                await Task.Delay(500);

                // Adjust query end time so messages captured right before pack are included
                DateTime queryEndLocal = isManual ? DateTime.Now : rangeEndLocal.AddSeconds(15);
                if (queryEndLocal < rangeEndLocal) queryEndLocal = rangeEndLocal;

                // Query items in [rangeStartLocal, queryEndLocal]
                List<StagedChatMessage> msgs = WeChatDecryptClient.QueryMessagesForRange(appId, rangeStartLocal, queryEndLocal);
                List<StagedFileRecord> files = WeChatDecryptClient.QueryStagedFiles(appId, rangeStartLocal, queryEndLocal);
                summary.MessageCount = msgs.Count;

                Logger.Info(string.Format(
                    "SchedulePackager: query app={0} ({1:yyyy-MM-dd HH:mm:ss} - {2:HH:mm:ss}) msgs={3} files={4} msgLog={5} idxLog={6}",
                    windowName,
                    rangeStartLocal,
                    queryEndLocal,
                    msgs.Count,
                    files.Count,
                    WeChatDecryptClient.GetMessagesLogPath(appId),
                    WeChatDecryptClient.GetFilesIndexPath(appId)));

                if (msgs.Count == 0 && files.Count == 0)
                {
                    summary.SkippedNoNewData = true;
                    Logger.Info("SchedulePackager: no new data for " + windowName + " (" + rangeStartLocal.ToString("yyyy-MM-dd HH:mm") + " - " + queryEndLocal.ToString("HH:mm") + ")");
                    if (isManual && !suppressToasts)
                    {
                        RaiseMailToast(appId, windowName, L.F("toast.no_new_data", windowName), false, archiveDir, null);
                    }
                    return summary;
                }

                tempWorkDir = Path.Combine(Path.GetTempPath(), "GravityCorePack_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempWorkDir);

                string stageDir = WeChatDecryptClient.GetAppStagingDir(appId);
                string rangeTag = string.Format("{0:yyyy-MM-dd_HHmm}-{1:HHmm}", rangeStartLocal, queryEndLocal);
                string mdFileName = string.Format("chat_log_{0}.md", rangeTag);
                string mdAbsPath = Path.Combine(tempWorkDir, mdFileName);
                int mdCount = WeChatDecryptClient.ExportMarkdownForRange(appId, windowName, rangeStartLocal, queryEndLocal, mdAbsPath);
                bool hasMd = mdCount > 0 && File.Exists(mdAbsPath) && new FileInfo(mdAbsPath).Length > 0;
                if (msgs.Count > 0 && !hasMd)
                {
                    Logger.Info("SchedulePackager warning: msgs>0 but markdown export missing/empty: " + mdAbsPath);
                }

                int imgCount = 0;
                int docCount = 0;
                List<KeyValuePair<string, string>> payloadEntries = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < files.Count; i++)
                {
                    StagedFileRecord f = files[i];
                    string abs = Path.Combine(stageDir, f.StoredRelativePath.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(abs)) continue;
                    string entryName = f.StoredRelativePath.Replace('\\', '/');
                    payloadEntries.Add(new KeyValuePair<string, string>(entryName, abs));
                    if (f.Category == "images") imgCount++;
                    else docCount++;
                }

                summary.ImageCount = imgCount;
                summary.DocCount = docCount;

                // Optional Gemini CLI auto-summary (non-blocking, graceful fallback)
                string summaryFileName = null;
                string summaryAbsPath = null;
                string summaryMarkdown = null;
                bool hasSummary = false;
                if (cfg.GeminiCliEnabled && hasMd)
                {
                    try
                    {
                        GeminiSummaryResult aiRes = await GeminiCliHelper.GenerateSummaryAsync(
                            cfg,
                            windowName,
                            rangeStartLocal,
                            queryEndLocal,
                            mdAbsPath,
                            payloadEntries);
                        if (aiRes != null && aiRes.Success && !string.IsNullOrWhiteSpace(aiRes.SummaryMarkdown))
                        {
                            summaryMarkdown = aiRes.SummaryMarkdown.Trim();
                            summaryFileName = string.Format("summary_{0}.md", rangeTag);
                            summaryAbsPath = Path.Combine(tempWorkDir, summaryFileName);
                            string headerLine = string.Format(
                                "> 引力核 (GravityCore) 自动摘要 · 窗口：{0} · 时段：{1:yyyy-MM-dd HH:mm} - {2:HH:mm} · 模型：{3}\r\n\r\n",
                                windowName,
                                rangeStartLocal,
                                queryEndLocal,
                                string.IsNullOrEmpty(aiRes.ModelUsed) ? GeminiCliHelper.DefaultModel : aiRes.ModelUsed);
                            File.WriteAllText(summaryAbsPath, headerLine + summaryMarkdown + "\r\n", new UTF8Encoding(true));
                            hasSummary = File.Exists(summaryAbsPath) && new FileInfo(summaryAbsPath).Length > 0;
                        }
                        else if (aiRes != null && !string.IsNullOrEmpty(aiRes.ErrorMessage))
                        {
                            Logger.Info("SchedulePackager: Gemini CLI summary skipped for " + windowName + " (" + aiRes.ErrorMessage + ")");
                        }
                    }
                    catch (Exception aiEx)
                    {
                        Logger.Error("SchedulePackager: Gemini CLI summary error for " + windowName, aiEx);
                    }
                }

                int totalFileCount = payloadEntries.Count + (hasMd ? 1 : 0) + (hasSummary ? 1 : 0);
                summary.TotalFileCount = totalFileCount;

                string manifestPath = Path.Combine(tempWorkDir, "manifest.txt");
                WriteManifest(manifestPath, windowName, rangeStartLocal, rangeEndLocal, msgs.Count, imgCount, docCount, payloadEntries, hasMd ? mdFileName : null, hasSummary ? summaryFileName : null);

                // Step 4: build zip(s) with 20 MB volume protection
                List<string> savedZips = BuildZipsWithSizeCap(
                    archiveDir,
                    safeName,
                    rangeTag,
                    hasMd ? mdFileName : null,
                    hasMd ? mdAbsPath : null,
                    hasSummary ? summaryFileName : null,
                    hasSummary ? summaryAbsPath : null,
                    manifestPath,
                    payloadEntries,
                    MaxSingleZipBytes);
                summary.ArchiveSaved = true;
                summary.ZipPartCount = savedZips.Count;

                // Step 5: update watermark & cleanup old archives
                PackagerRuntimeState rt = LoadState(appId);
                rt.LastPackTicksLocal = queryEndLocal.Ticks;
                SaveState(appId, rt);
                Action<string> wmH = WatermarkUpdated;
                if (wmH != null) wmH(appId);

                CleanupExpiredArchives(archiveDir, safeName, colCfg.RetentionDays <= 0 ? 15 : colCfg.RetentionDays);

                // Step 6: send email if configured
                string recipient = (colCfg.RecipientEmail ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(recipient) && !string.IsNullOrEmpty(fallbackRecipientEmail))
                {
                    recipient = fallbackRecipientEmail.Trim();
                }
                summary.RecipientUsed = recipient;

                bool hasAuth = cfg.ChatMailAuth != null &&
                               !string.IsNullOrEmpty(cfg.ChatMailAuth.SenderEmail) &&
                               !string.IsNullOrEmpty(cfg.ChatMailAuth.EncryptedPasswordBase64);

                if (string.IsNullOrEmpty(recipient) || !hasAuth)
                {
                    if (!suppressToasts)
                    {
                        RaiseMailToast(appId, windowName, L.F("toast.archive_saved_no_mail", windowName), false, archiveDir, null);
                    }
                    return summary;
                }

                MailRetryContext retryCtx = new MailRetryContext();
                retryCtx.AppId = appId;
                retryCtx.WindowName = windowName;
                retryCtx.RecipientEmail = recipient;
                retryCtx.StartLocal = rangeStartLocal;
                retryCtx.EndLocal = rangeEndLocal;
                retryCtx.TotalFileCount = totalFileCount;
                retryCtx.ZipPaths = savedZips;
                retryCtx.ArchiveDirectory = archiveDir;
                if (hasSummary)
                {
                    retryCtx.SummaryMarkdown = summaryMarkdown;
                    retryCtx.SummaryFileName = summaryFileName;
                }

                MailSendResult mailRes = await GroupMailSender.SendPackageAsync(cfg.ChatMailAuth, retryCtx);
                if (mailRes.Success)
                {
                    summary.MailSent = true;
                    Action<string> okH = PackOrMailSucceeded;
                    if (okH != null) okH(appId);
                    if (!suppressToasts)
                    {
                        RaiseMailToast(appId, windowName, L.F("toast.mail_sent", windowName, savedZips.Count), false, archiveDir, null);
                    }
                }
                else
                {
                    summary.ErrorMessage = mailRes.ErrorMessage;
                    Action<string, string> errH = PackOrMailErrorOccurred;
                    if (errH != null) errH(appId, "邮件发送失败: " + mailRes.ErrorMessage);
                    if (!suppressToasts)
                    {
                        RaiseMailToast(appId, windowName, L.F("toast.mail_failed", windowName) + " (" + mailRes.ErrorMessage + ")", true, archiveDir, retryCtx);
                    }
                }
                return summary;
            }
            catch (Exception ex)
            {
                Logger.Error("SchedulePackager ExecutePackageAndSendAsync failed for " + appId, ex);
                summary.ErrorMessage = ex.Message;
                Action<string, string> errH = PackOrMailErrorOccurred;
                if (errH != null) errH(appId, "打包异常: " + ex.Message);
                return summary;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempWorkDir) && Directory.Exists(tempWorkDir))
                {
                    try { Directory.Delete(tempWorkDir, true); } catch { }
                }
                lock (_lock)
                {
                    _runningApps.Remove(appId);
                }
                Action<string> packEndH = PackingStateChanged;
                if (packEndH != null) packEndH(appId);
            }
        }

        public static List<string> BuildZipsWithSizeCap(
            string archiveDir,
            string safeWindowName,
            string rangeTag,
            string mdEntryName,
            string mdAbsPath,
            string manifestAbsPath,
            List<KeyValuePair<string, string>> payloadEntries,
            long maxZipBytes)
        {
            return BuildZipsWithSizeCap(
                archiveDir,
                safeWindowName,
                rangeTag,
                mdEntryName,
                mdAbsPath,
                null,
                null,
                manifestAbsPath,
                payloadEntries,
                maxZipBytes);
        }

        public static List<string> BuildZipsWithSizeCap(
            string archiveDir,
            string safeWindowName,
            string rangeTag,
            string mdEntryName,
            string mdAbsPath,
            string summaryEntryName,
            string summaryAbsPath,
            string manifestAbsPath,
            List<KeyValuePair<string, string>> payloadEntries,
            long maxZipBytes)
        {
            if (!Directory.Exists(archiveDir)) Directory.CreateDirectory(archiveDir);
            List<string> created = new List<string>();
            string baseFile = string.Format("{0}_{1}", safeWindowName, rangeTag);

            // First try single zip
            string singleTemp = Path.Combine(archiveDir, baseFile + ".tmp.zip");
            if (File.Exists(singleTemp)) File.Delete(singleTemp);
            WriteZip(singleTemp, mdEntryName, mdAbsPath, summaryEntryName, summaryAbsPath, manifestAbsPath, payloadEntries);

            long singleLen = new FileInfo(singleTemp).Length;
            if (singleLen <= maxZipBytes || payloadEntries.Count == 0)
            {
                string finalSingle = Path.Combine(archiveDir, baseFile + ".zip");
                if (File.Exists(finalSingle)) File.Delete(finalSingle);
                File.Move(singleTemp, finalSingle);
                created.Add(finalSingle);
                return created;
            }

            // Exceeds 20MB: delete single temp and split sequentially
            try { File.Delete(singleTemp); } catch { }

            List<List<KeyValuePair<string, string>>> batches = new List<List<KeyValuePair<string, string>>>();
            List<KeyValuePair<string, string>> currentBatch = new List<KeyValuePair<string, string>>();
            long approxRawCap = Math.Max(1024L * 1024L, (long)(maxZipBytes * 0.92));
            long currentBytes = (mdAbsPath != null && File.Exists(mdAbsPath) ? new FileInfo(mdAbsPath).Length : 0) +
                                (summaryAbsPath != null && File.Exists(summaryAbsPath) ? new FileInfo(summaryAbsPath).Length : 0) +
                                (manifestAbsPath != null && File.Exists(manifestAbsPath) ? new FileInfo(manifestAbsPath).Length : 0);

            for (int i = 0; i < payloadEntries.Count; i++)
            {
                long entryBytes = new FileInfo(payloadEntries[i].Value).Length;
                if (currentBatch.Count > 0 && currentBytes + entryBytes > approxRawCap)
                {
                    batches.Add(currentBatch);
                    currentBatch = new List<KeyValuePair<string, string>>();
                    currentBytes = 0;
                }
                currentBatch.Add(payloadEntries[i]);
                currentBytes += entryBytes;
                if (entryBytes > maxZipBytes)
                {
                    Logger.Info("SchedulePackager warning: single file exceeds 20MB limit: " + payloadEntries[i].Key);
                }
            }
            if (currentBatch.Count > 0) batches.Add(currentBatch);

            for (int p = 0; p < batches.Count; p++)
            {
                string partPath = Path.Combine(archiveDir, string.Format("{0}_Part{1}of{2}.zip", baseFile, p + 1, batches.Count));
                if (File.Exists(partPath)) File.Delete(partPath);
                WriteZip(
                    partPath,
                    p == 0 ? mdEntryName : null,
                    p == 0 ? mdAbsPath : null,
                    p == 0 ? summaryEntryName : null,
                    p == 0 ? summaryAbsPath : null,
                    manifestAbsPath,
                    batches[p]);
                created.Add(partPath);
            }
            return created;
        }

        private static void WriteZip(
            string zipPath,
            string mdEntryName,
            string mdAbsPath,
            string summaryEntryName,
            string summaryAbsPath,
            string manifestAbsPath,
            List<KeyValuePair<string, string>> entries)
        {
            using (FileStream fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                if (!string.IsNullOrEmpty(summaryEntryName) && !string.IsNullOrEmpty(summaryAbsPath) && File.Exists(summaryAbsPath))
                {
                    zip.CreateEntryFromFile(summaryAbsPath, summaryEntryName, CompressionLevel.Optimal);
                }
                if (!string.IsNullOrEmpty(mdEntryName) && !string.IsNullOrEmpty(mdAbsPath) && File.Exists(mdAbsPath))
                {
                    zip.CreateEntryFromFile(mdAbsPath, mdEntryName, CompressionLevel.Optimal);
                }
                if (!string.IsNullOrEmpty(manifestAbsPath) && File.Exists(manifestAbsPath))
                {
                    zip.CreateEntryFromFile(manifestAbsPath, "manifest.txt", CompressionLevel.Optimal);
                }
                if (entries != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (File.Exists(entries[i].Value))
                        {
                            zip.CreateEntryFromFile(entries[i].Value, entries[i].Key, CompressionLevel.Optimal);
                        }
                    }
                }
            }
        }

        private static void WriteManifest(
            string manifestPath,
            string windowName,
            DateTime startLocal,
            DateTime endLocal,
            int msgCount,
            int imgCount,
            int docCount,
            List<KeyValuePair<string, string>> entries,
            string mdEntryName,
            string summaryEntryName)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("GravityCore v{0} Archive Manifest\r\n", ConfigStore.AppVersion);
            sb.AppendFormat("Window: {0}\r\n", windowName);
            sb.AppendFormat("Range (Local): {0:yyyy-MM-dd HH:mm} - {1:yyyy-MM-dd HH:mm}\r\n", startLocal, endLocal);
            sb.AppendFormat("Generated (Local): {0:yyyy-MM-dd HH:mm:ss}\r\n", DateTime.Now);
            sb.AppendFormat("Messages: {0}\r\n", msgCount);
            sb.AppendFormat("Images: {0}\r\n", imgCount);
            sb.AppendFormat("Files: {0}\r\n", docCount);
            if (!string.IsNullOrEmpty(summaryEntryName)) sb.AppendFormat("Summary: {0}\r\n", summaryEntryName);
            sb.AppendLine("--- Entries ---");
            if (!string.IsNullOrEmpty(summaryEntryName)) sb.AppendLine(summaryEntryName);
            if (!string.IsNullOrEmpty(mdEntryName)) sb.AppendLine(mdEntryName);
            for (int i = 0; i < entries.Count; i++)
            {
                long sz = File.Exists(entries[i].Value) ? new FileInfo(entries[i].Value).Length : 0;
                sb.AppendFormat("{0} ({1} bytes)\r\n", entries[i].Key, sz);
            }
            File.WriteAllText(manifestPath, sb.ToString(), Encoding.UTF8);
        }

        public static void CleanupExpiredArchives(string archiveDir, string safeWindowName, int retentionDays)
        {
            try
            {
                if (string.IsNullOrEmpty(archiveDir) || !Directory.Exists(archiveDir)) return;
                if (retentionDays < 1) retentionDays = 15;
                DateTime cutoff = DateTime.Now.AddDays(-retentionDays);
                string pattern = safeWindowName + "_*.zip";
                string[] files = Directory.GetFiles(archiveDir, pattern, SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        if (File.GetLastWriteTime(files[i]) < cutoff)
                        {
                            File.Delete(files[i]);
                            Logger.Info("SchedulePackager cleaned expired archive: " + files[i]);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static string ResolveArchiveDirectory(ChatCollectorAppConfig cfg)
        {
            if (cfg != null && !string.IsNullOrEmpty(cfg.ArchiveDirectory))
            {
                try
                {
                    if (!Directory.Exists(cfg.ArchiveDirectory))
                        Directory.CreateDirectory(cfg.ArchiveDirectory);
                    return cfg.ArchiveDirectory;
                }
                catch { }
            }
            return AppPaths.DefaultChatArchivesDir;
        }

        private static string GetStatePath(string appId)
        {
            return Path.Combine(WeChatDecryptClient.GetAppStagingDir(appId), "packager_state.json");
        }

        private static PackagerRuntimeState LoadState(string appId)
        {
            try
            {
                string path = GetStatePath(appId);
                if (File.Exists(path))
                {
                    using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(path)))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PackagerRuntimeState));
                        PackagerRuntimeState st = ser.ReadObject(ms) as PackagerRuntimeState;
                        if (st != null)
                        {
                            if (st.ProcessedSlotKeys == null) st.ProcessedSlotKeys = new List<string>();
                            return st;
                        }
                    }
                }
            }
            catch { }
            return new PackagerRuntimeState();
        }

        private static void SaveState(string appId, PackagerRuntimeState st)
        {
            try
            {
                // Keep only the most recent 200 processed slot keys
                while (st.ProcessedSlotKeys.Count > 200)
                    st.ProcessedSlotKeys.RemoveAt(0);

                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PackagerRuntimeState));
                    ser.WriteObject(ms, st);
                    File.WriteAllBytes(GetStatePath(appId), ms.ToArray());
                }
            }
            catch { }
        }

        private static void MarkProcessed(string appId, PackagerRuntimeState rt, string occKey)
        {
            if (!rt.ProcessedSlotKeys.Contains(occKey))
            {
                rt.ProcessedSlotKeys.Add(occKey);
                SaveState(appId, rt);
            }
        }

        private void RaiseMailToast(string appId, string windowName, string message, bool isError, string archiveDir, MailRetryContext retryCtx)
        {
            MailToastEventArgs args = new MailToastEventArgs();
            args.AppId = appId;
            args.WindowName = windowName;
            args.Message = message;
            args.IsError = isError;
            args.ArchiveDirectory = archiveDir;
            args.RetryContext = retryCtx;
            Action<MailToastEventArgs> h = MailResultToastRequested;
            if (h != null) h(args);
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_lock)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
                _activePromptKeys.Clear();
                _runningApps.Clear();
            }
        }
    }
}
