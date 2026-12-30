// GravityCore v1.2.6 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public class StatusHeartbeatMailer : IDisposable
    {
        private class PendingPackWindowInfo
        {
            public int Index;
            public string DisplayLabel;
            public string ShortCommandName;
            public int MsgCount;
            public int ImgCount;
            public int DocCount;
            public DateTime RangeStart;
        }

        private const int CheckIntervalMs = 30000;
        private const int ErrorCooldownMinutes = 15;

        private readonly Func<DockConfig> _getConfig;
        private readonly Func<string, ManagedAppState> _getState;
        private readonly Func<string, DateTime> _getLastScanLocal;
        private readonly Func<bool> _isServiceConnected;
        private readonly DateTime _processStartLocal;

        private readonly object _lock = new object();
        private readonly Dictionary<string, DateTime> _lastErrorAlertMap = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _activeErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private Timer _timer;
        private DateTime _lastHeartbeatSentTime = DateTime.MinValue;
        private string _lastSentSignature = string.Empty;
        private bool _isSending;
        private bool _disposed;

        public StatusHeartbeatMailer(
            Func<DockConfig> getConfig,
            Func<string, ManagedAppState> getState,
            Func<string, DateTime> getLastScanLocal,
            Func<bool> isServiceConnected)
        {
            _getConfig = getConfig;
            _getState = getState;
            _getLastScanLocal = getLastScanLocal;
            _isServiceConnected = isServiceConnected;
            _processStartLocal = DateTime.Now;
        }

        public void SyncWithConfig()
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            bool shouldRun = cfg != null && cfg.ChatCollectionFeatureEnabled && cfg.HeartbeatEnabled;

            lock (_lock)
            {
                if (shouldRun && _timer == null && !_disposed)
                {
                    _timer = new Timer(OnTimerTick, null, 15000, CheckIntervalMs);
                    Logger.Info("StatusHeartbeatMailer timer started.");
                }
                else if (!shouldRun && _timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                    Logger.Info("StatusHeartbeatMailer timer stopped.");
                }
            }
        }

        public static bool IsInTimeRange(TimeSpan now, TimeSpan start, TimeSpan end)
        {
            if (start <= end)
            {
                return now >= start && now <= end;
            }
            return now >= start || now <= end;
        }

        public void NotifyError(string windowName, string errorMessage)
        {
            if (_disposed) return;
            string key = string.IsNullOrEmpty(windowName) ? "未知窗口" : windowName.Trim();
            string errText = string.IsNullOrEmpty(errorMessage) ? "运行异常" : errorMessage.Trim();
            if (errText.Length > 260) errText = errText.Substring(0, 260) + "...";

            bool shouldSendImmediate = false;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;

            lock (_lock)
            {
                _activeErrors[key] = errText;

                if (cfg != null &&
                    cfg.ChatCollectionFeatureEnabled &&
                    cfg.HeartbeatEnabled &&
                    cfg.HeartbeatOnErrorImmediate)
                {
                    DateTime now = DateTime.Now;
                    DateTime lastAlert;
                    if (!_lastErrorAlertMap.TryGetValue(key, out lastAlert) ||
                        (now - lastAlert).TotalMinutes >= ErrorCooldownMinutes)
                    {
                        _lastErrorAlertMap[key] = now;
                        shouldSendImmediate = true;
                    }
                }
            }

            if (shouldSendImmediate)
            {
                Logger.Info("StatusHeartbeatMailer triggering immediate error alert for: " + key);
                Task unused = SendInternalAsync(null, false, false, true);
            }
        }

        public void ClearError(string windowName)
        {
            if (string.IsNullOrEmpty(windowName)) return;
            lock (_lock)
            {
                _activeErrors.Remove(windowName.Trim());
            }
        }

        public Task<MailSendResult> SendHeartbeatNowAsync(string recipientOverride, bool isCommandResponse)
        {
            return SendInternalAsync(recipientOverride, isCommandResponse, false, false);
        }

        private void OnTimerTick(object state)
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || !cfg.HeartbeatEnabled)
                return;

            TimeSpan startTs;
            TimeSpan endTs;
            if (!SchedulePackager.TryParseTimeOfDay(cfg.HeartbeatStartTime, out startTs))
                startTs = new TimeSpan(22, 0, 0);
            if (!SchedulePackager.TryParseTimeOfDay(cfg.HeartbeatEndTime, out endTs))
                endTs = new TimeSpan(8, 0, 0);

            DateTime now = DateTime.Now;
            if (!IsInTimeRange(now.TimeOfDay, startTs, endTs))
                return;

            int intervalMin = cfg.HeartbeatIntervalMinutes < 5 ? 5 : cfg.HeartbeatIntervalMinutes;
            lock (_lock)
            {
                if (_isSending) return;
                if (_lastHeartbeatSentTime != DateTime.MinValue &&
                    (now - _lastHeartbeatSentTime).TotalMinutes < intervalMin)
                {
                    return;
                }
            }

            Task unused = SendInternalAsync(null, false, cfg.HeartbeatOnlyOnChangeOrError, false);
        }

        private async Task<MailSendResult> SendInternalAsync(
            string recipientOverride,
            bool isCommandResponse,
            bool skipIfUnchangedWithoutError,
            bool bypassInFlightWait)
        {
            MailSendResult res = new MailSendResult();
            res.PartCount = 1;

            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg == null || cfg.ChatMailAuth == null)
            {
                res.Success = false;
                res.ErrorMessage = "未配置发件邮箱授权";
                return res;
            }

            string recipient = (recipientOverride ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(recipient))
                recipient = (cfg.HeartbeatRecipientEmail ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(recipient))
                recipient = (cfg.ChatMailAuth.SenderEmail ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(recipient))
            {
                res.Success = false;
                res.ErrorMessage = "未指定收件邮箱";
                return res;
            }

            lock (_lock)
            {
                if (_isSending && !bypassInFlightWait)
                {
                    res.Success = false;
                    res.ErrorMessage = "上一封心跳邮件仍在发送中";
                    return res;
                }
                _isSending = true;
            }

            try
            {
                string subject;
                string body;
                string signature;
                bool hasError;
                BuildReport(cfg, isCommandResponse, out subject, out body, out signature, out hasError);

                if (skipIfUnchangedWithoutError && !hasError && !isCommandResponse)
                {
                    string prevSig;
                    lock (_lock) { prevSig = _lastSentSignature; }
                    if (string.Equals(signature, prevSig, StringComparison.Ordinal))
                    {
                        res.Success = true;
                        res.ErrorMessage = "状态未变化，按设置跳过发送";
                        return res;
                    }
                }

                res = await GroupMailSender.SendPlainTextAsync(cfg.ChatMailAuth, recipient, subject, body);
                if (res.Success)
                {
                    lock (_lock)
                    {
                        _lastHeartbeatSentTime = DateTime.Now;
                        _lastSentSignature = signature;
                    }
                    Logger.Info("StatusHeartbeatMailer sent heartbeat to " + recipient + " | " + subject);
                }
                else
                {
                    Logger.Error("StatusHeartbeatMailer failed to send heartbeat: " + res.ErrorMessage, null);
                }
                return res;
            }
            catch (Exception ex)
            {
                Logger.Error("StatusHeartbeatMailer unexpected error", ex);
                res.Success = false;
                res.ErrorMessage = ex.Message;
                return res;
            }
            finally
            {
                lock (_lock)
                {
                    _isSending = false;
                }
            }
        }

        private void BuildReport(
            DockConfig cfg,
            bool isCommandResponse,
            out string subject,
            out string body,
            out string signature,
            out bool hasError)
        {
            DateTime now = DateTime.Now;
            TimeSpan uptime = now - _processStartLocal;
            if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;

            Dictionary<string, string> errorSnapshot;
            lock (_lock)
            {
                errorSnapshot = new Dictionary<string, string>(_activeErrors, StringComparer.OrdinalIgnoreCase);
            }

            List<AppItemConfig> enabledApps = new List<AppItemConfig>();
            if (cfg.Apps != null)
            {
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppItemConfig a = cfg.Apps[i];
                    if (a != null && a.ChatCollector != null && a.ChatCollector.Enabled)
                    {
                        enabledApps.Add(a);
                    }
                }
            }

            int enabledCount = enabledApps.Count;
            int activeCaptureCount = 0;
            int errorCount = 0;
            List<PendingPackWindowInfo> pendingPackList = new List<PendingPackWindowInfo>();
            StringBuilder detailsSb = new StringBuilder();
            StringBuilder sigSb = new StringBuilder();
            sigSb.Append("master=").Append(cfg.ChatCollectionFeatureEnabled ? "1" : "0").Append(';');

            for (int i = 0; i < enabledApps.Count; i++)
            {
                AppItemConfig app = enabledApps[i];
                string winName = string.IsNullOrEmpty(app.Name) ? app.ProcessName : app.Name;
                if (string.IsNullOrEmpty(winName)) winName = app.Id;

                string groupName = (app.ChatCollector != null && !string.IsNullOrEmpty(app.ChatCollector.WeChatDecryptTargetGroupName))
                    ? app.ChatCollector.WeChatDecryptTargetGroupName.Trim()
                    : string.Empty;
                string displayLabel = (!string.IsNullOrEmpty(groupName) && !string.Equals(groupName, winName, StringComparison.OrdinalIgnoreCase))
                    ? string.Format("{0}（群：{1}）", winName, groupName)
                    : winName;
                string shortCmdName = !string.IsNullOrEmpty(groupName) ? groupName : winName;

                bool hasTargetGroup = app.ChatCollector != null &&
                                      (!string.IsNullOrEmpty(app.ChatCollector.WeChatDecryptTargetTalker) ||
                                       !string.IsNullOrEmpty(app.ChatCollector.WeChatDecryptTargetGroupName));
                bool serviceOnline = _isServiceConnected != null && _isServiceConnected();
                bool isConnected = hasTargetGroup && serviceOnline;

                string errReason = null;
                bool isErr = errorSnapshot.TryGetValue(winName, out errReason) ||
                             errorSnapshot.TryGetValue("wechat_decrypt_go", out errReason);
                if (isErr)
                {
                    errorCount++;
                }
                if (isConnected && !isErr)
                {
                    activeCaptureCount++;
                }

                ChatScheduleSlotConfig activeSlot;
                DateTime rangeStart = SchedulePackager.ResolveCurrentPeriodStartLocal(app, now, out activeSlot);
                if (rangeStart > now) rangeStart = now;

                int msgCount = 0;
                int imgCount = 0;
                int docCount = 0;
                try
                {
                    List<StagedChatMessage> msgs = WeChatDecryptClient.QueryMessagesForRange(app.Id, rangeStart, now);
                    msgCount = msgs != null ? msgs.Count : 0;
                }
                catch { }
                try
                {
                    List<StagedFileRecord> files = WeChatDecryptClient.QueryStagedFiles(app.Id, rangeStart, now);
                    if (files != null)
                    {
                        for (int j = 0; j < files.Count; j++)
                        {
                            if (files[j] != null && string.Equals(files[j].Category, "images", StringComparison.OrdinalIgnoreCase))
                                imgCount++;
                            else
                                docCount++;
                        }
                    }
                }
                catch { }

                if (msgCount + imgCount + docCount > 0)
                {
                    PendingPackWindowInfo pinfo = new PendingPackWindowInfo();
                    pinfo.Index = i + 1;
                    pinfo.DisplayLabel = displayLabel;
                    pinfo.ShortCommandName = shortCmdName;
                    pinfo.MsgCount = msgCount;
                    pinfo.ImgCount = imgCount;
                    pinfo.DocCount = docCount;
                    pinfo.RangeStart = rangeStart;
                    pendingPackList.Add(pinfo);
                }

                DateTime lastScan = _getLastScanLocal != null ? _getLastScanLocal(app.Id) : DateTime.MinValue;
                string lastScanText = lastScan == DateTime.MinValue ? "尚无新消息记录" : lastScan.ToString("MM-dd HH:mm:ss");

                DateTime? nextPack = SchedulePackager.GetNextScheduleTimeLocal(app, now);
                string nextPackText = nextPack.HasValue ? nextPack.Value.ToString("MM-dd HH:mm") : "未设置定时";

                string statusText;
                if (isErr)
                    statusText = "⚠ 异常";
                else if (isConnected)
                    statusText = "已连接 wechat_decrypt_go 监听中";
                else if (!hasTargetGroup)
                    statusText = "未配置目标群";
                else
                    statusText = "等待连接 wechat_decrypt_go";

                detailsSb.AppendFormat("{0}. {1}\r\n", i + 1, displayLabel);
                detailsSb.AppendFormat("   状态：{0}\r\n", statusText);
                detailsSb.AppendFormat("   本时段计数（自 {0:MM-dd HH:mm} 起）：消息 {1} 条 | 图片 {2} 张 | 文件 {3} 个\r\n",
                    rangeStart, msgCount, imgCount, docCount);
                detailsSb.AppendFormat("   上次扫描：{0} | 下次打包：{1}\r\n", lastScanText, nextPackText);
                if (isErr && !string.IsNullOrEmpty(errReason))
                {
                    detailsSb.AppendFormat("   异常原因：{0}\r\n", errReason);
                }

                sigSb.AppendFormat("{0}:{1}:{2}:{3}:{4}:{5}|",
                    app.Id, statusText, msgCount, imgCount, docCount, isErr ? errReason : "");
            }

            hasError = errorCount > 0;
            string timeTag = now.ToString("MM-dd HH:mm");

            if (isCommandResponse)
            {
                subject = string.Format("[GravityCore 心跳] 实时响应 - {0} 个窗口抓取中 ({1})", activeCaptureCount, timeTag);
            }
            else if (errorCount > 0)
            {
                subject = string.Format("[GravityCore 心跳] ⚠ 异常提醒 - {0} 个窗口出错 ({1})", errorCount, timeTag);
            }
            else if (enabledCount == 0)
            {
                subject = string.Format("[GravityCore 心跳] 待机中 - 暂无活跃抓取任务 ({0})", timeTag);
            }
            else
            {
                subject = string.Format("[GravityCore 心跳] 正常运行 - {0} 个窗口抓取中 ({1})", activeCaptureCount, timeTag);
            }

            StringBuilder bodySb = new StringBuilder();
            bodySb.AppendFormat("引力核 (GravityCore v{0}) 状态心跳报告\r\n", ConfigStore.AppVersion);
            bodySb.AppendLine("----------------------------------------");
            bodySb.AppendFormat("报告时间：{0:yyyy-MM-dd HH:mm:ss}（本地时间）\r\n", now);
            bodySb.AppendFormat("运行时长：{0} 天 {1} 小时 {2} 分钟\r\n", uptime.Days, uptime.Hours, uptime.Minutes);
            bodySb.AppendFormat("总控开关：{0}\r\n", cfg.ChatCollectionFeatureEnabled ? "已开启" : "已关闭");
            bodySb.AppendFormat("任务概览：已启用 {0} 个 / 正常抓取中 {1} 个 / 异常 {2} 个\r\n", enabledCount, activeCaptureCount, errorCount);
            bodySb.AppendLine();

            if (enabledCount == 0)
            {
                bodySb.AppendLine("当前没有已启用资料收集的独立聊天窗口。");
                bodySb.AppendLine();
                bodySb.AppendLine("提示：若已开启远程邮件指令，回复正文「状态」（或主题含 [GC:状态]）可实时查询，回复「打包」或主题含 [GC:打包 群名] 可远程触发打包发送。");
            }
            else
            {
                bodySb.AppendLine("各窗口收集明细（不含任何聊天正文或图片）：");
                bodySb.Append(detailsSb.ToString());
                bodySb.AppendLine();
                bodySb.AppendLine("========================================");

                if (pendingPackList.Count > 0)
                {
                    bodySb.AppendLine("【本时段已捕获待打包汇总】");
                    for (int i = 0; i < pendingPackList.Count; i++)
                    {
                        PendingPackWindowInfo p = pendingPackList[i];
                        bodySb.AppendFormat("{0}. {1}：已捕获 {2} 条消息 | {3} 张图片 | {4} 个文件（自 {5:HH:mm} 起）\r\n",
                            p.Index, p.DisplayLabel, p.MsgCount, p.ImgCount, p.DocCount, p.RangeStart);
                    }
                    bodySb.AppendLine();
                    bodySb.AppendLine("是否需要现在马上打包发送？");
                    bodySb.AppendLine("可直接「回复本邮件」，在正文第一行输入以下任意口令即可自动打包发送（也支持作为新邮件主题发送）：");
                    bodySb.AppendLine("- 打包全部有新资料的窗口：打包");
                    for (int i = 0; i < pendingPackList.Count; i++)
                    {
                        PendingPackWindowInfo p = pendingPackList[i];
                        bodySb.AppendFormat("- 仅打包「{0}」：打包 {1}  （或：打包 {0}）\r\n", p.ShortCommandName, p.Index);
                    }
                    bodySb.AppendLine("- 实时复查最新状态：状态  （或：[GC:状态]）");
                }
                else
                {
                    bodySb.AppendLine("【打包状态】本时段暂未捕获到新消息、图片或文件，暂无需打包。");
                    bodySb.AppendLine("如需实时查询状态或手动打包，可直接回复正文「状态」/「打包」（或发送主题含 [GC:状态] / [GC:打包] 的邮件）。");
                }

                if (!cfg.MailCommandEnabled)
                {
                    bodySb.AppendLine();
                    bodySb.AppendLine("（注：当前引力核设置中尚未开启「邮箱远程指令监听」，开启后直接回复本邮件即可自动触发打包发送。）");
                }
            }

            body = bodySb.ToString();
            signature = sigSb.ToString();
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
            }
        }
    }
}
