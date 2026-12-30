// GravityCore v1.2.6 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public enum MailCommandKind
    {
        None = 0,
        Status = 1,
        Pack = 2
    }

    public class MailCommandItem
    {
        public MailCommandKind Kind { get; set; }
        public string SenderEmail { get; set; }
        public string TargetGroup { get; set; }
        public string RawSubject { get; set; }
    }

    public class MailCommandListener : IDisposable
    {
        private const int PollIntervalMs = 60000;
        private const int NetworkTimeoutMs = 15000;
        private const int MaxUnseenPerPoll = 50;

        private static readonly Regex StatusCmdRegex = new Regex(@"\[GC:(?:状态|STATUS)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex PackCmdRegex = new Regex(@"\[GC:(?:打包|PACK)(?:\s+([^\]]+))?\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EncodedWordRegex = new Regex(@"=\?([^?]+)\?([bBqQ])\?([^?]*)\?=", RegexOptions.Compiled);
        private static readonly Regex AdjacentWordsSpaceRegex = new Regex(@"\?=\s+=\?", RegexOptions.Compiled);
        private static readonly Regex AngleEmailRegex = new Regex(@"<([^>]+)>", RegexOptions.Compiled);

        private readonly Func<DockConfig> _getConfig;
        private readonly StatusHeartbeatMailer _heartbeatMailer;
        private readonly Func<string, string, bool, Task<PackRunSummary>> _triggerPackAsync;

        private readonly object _lock = new object();
        private Timer _timer;
        private bool _isPolling;
        private bool _disposed;

        public MailCommandListener(
            Func<DockConfig> getConfig,
            StatusHeartbeatMailer heartbeatMailer,
            Func<string, string, bool, Task<PackRunSummary>> triggerPackAsync)
        {
            _getConfig = getConfig;
            _heartbeatMailer = heartbeatMailer;
            _triggerPackAsync = triggerPackAsync;
        }

        public void SyncWithConfig()
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            bool shouldRun = CanStartPolling(cfg);

            lock (_lock)
            {
                if (shouldRun && _timer == null && !_disposed)
                {
                    _timer = new Timer(OnTimerTick, null, 10000, PollIntervalMs);
                    Logger.Info("MailCommandListener IMAP polling started.");
                }
                else if (!shouldRun && _timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                    Logger.Info("MailCommandListener IMAP polling stopped.");
                }
            }
        }

        private static bool CanStartPolling(DockConfig cfg)
        {
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || !cfg.MailCommandEnabled)
                return false;
            if (cfg.ChatMailAuth == null ||
                string.IsNullOrEmpty(cfg.ChatMailAuth.SenderEmail) ||
                string.IsNullOrEmpty(cfg.ChatMailAuth.EncryptedPasswordBase64))
                return false;
            string host = ResolveImapHost(cfg);
            return !string.IsNullOrEmpty(host);
        }

        public static string ResolveImapHost(DockConfig cfg)
        {
            if (cfg == null) return string.Empty;
            string host = (cfg.ImapServer ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(host)) return host;
            if (cfg.ChatMailAuth == null) return string.Empty;
            int unusedPort;
            GroupMailSender.GetPresetImap(cfg.ChatMailAuth.SenderEmail, cfg.ChatMailAuth.PresetProvider, out host, out unusedPort);
            return host ?? string.Empty;
        }

        private void OnTimerTick(object state)
        {
            if (_disposed) return;
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (!CanStartPolling(cfg)) return;

            lock (_lock)
            {
                if (_isPolling) return;
                _isPolling = true;
            }

            Task.Run(async delegate()
            {
                try
                {
                    List<MailCommandItem> commands = PollMailboxForCommands(cfg);
                    if (commands != null && commands.Count > 0)
                    {
                        for (int i = 0; i < commands.Count; i++)
                        {
                            if (_disposed) break;
                            await ExecuteCommandAsync(cfg, commands[i]);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("MailCommandListener poll loop error", ex);
                }
                finally
                {
                    lock (_lock)
                    {
                        _isPolling = false;
                    }
                }
            });
        }

        private List<MailCommandItem> PollMailboxForCommands(DockConfig cfg)
        {
            List<MailCommandItem> results = new List<MailCommandItem>();
            HashSet<string> dedupKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string user = cfg.ChatMailAuth.SenderEmail.Trim();
            string pass = GroupMailSender.UnprotectSecret(cfg.ChatMailAuth.EncryptedPasswordBase64);
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
                return results;

            string host = ResolveImapHost(cfg);
            int port = cfg.ImapPort > 0 && cfg.ImapPort <= 65535 ? cfg.ImapPort : 993;
            if (string.IsNullOrEmpty(host))
                return results;

            HashSet<string> whitelist = BuildWhitelist(cfg);
            int tagCounter = 0;

            using (TcpClient tcp = new TcpClient())
            {
                tcp.ReceiveTimeout = NetworkTimeoutMs;
                tcp.SendTimeout = NetworkTimeoutMs;

                IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(NetworkTimeoutMs, false))
                {
                    throw new TimeoutException("IMAP connect timeout: " + host + ":" + port);
                }
                tcp.EndConnect(ar);

                using (SslStream ssl = new SslStream(tcp.GetStream(), false))
                {
                    ssl.ReadTimeout = NetworkTimeoutMs;
                    ssl.WriteTimeout = NetworkTimeoutMs;
                    ssl.AuthenticateAsClient(host);

                    using (StreamReader reader = new StreamReader(ssl, Encoding.UTF8, false, 4096, true))
                    using (StreamWriter writer = new StreamWriter(ssl, new UTF8Encoding(false), 4096, true))
                    {
                        writer.NewLine = "\r\n";
                        writer.AutoFlush = true;

                        // Read greeting
                        string greeting = reader.ReadLine();
                        if (greeting == null) return results;

                        // LOGIN
                        string loginTag = NextTag(ref tagCounter);
                        string loginCmd = string.Format("LOGIN \"{0}\" \"{1}\"", EscapeImapString(user), EscapeImapString(pass));
                        List<string> loginResp = SendCommand(writer, reader, loginTag, loginCmd);
                        if (!IsTaggedOk(loginResp, loginTag))
                        {
                            Logger.Error("MailCommandListener IMAP LOGIN failed for " + host, null);
                            return results;
                        }

                        // RFC 2971 ID for 163/126 compatibility (ignore errors if unsupported)
                        string idTag = NextTag(ref tagCounter);
                        SendCommand(writer, reader, idTag,
                            string.Format("ID (\"name\" \"GravityCore\" \"version\" \"{0}\" \"vendor\" \"ClariS\")", ConfigStore.AppVersion));

                        // SELECT INBOX
                        string selectTag = NextTag(ref tagCounter);
                        List<string> selectResp = SendCommand(writer, reader, selectTag, "SELECT INBOX");
                        if (!IsTaggedOk(selectResp, selectTag))
                        {
                            Logger.Error("MailCommandListener IMAP SELECT INBOX failed", null);
                            SafeLogout(writer, reader, ref tagCounter);
                            return results;
                        }

                        // SEARCH UNSEEN
                        string searchTag = NextTag(ref tagCounter);
                        List<string> searchResp = SendCommand(writer, reader, searchTag, "SEARCH UNSEEN");
                        if (!IsTaggedOk(searchResp, searchTag))
                        {
                            SafeLogout(writer, reader, ref tagCounter);
                            return results;
                        }

                        List<int> seqNums = ParseSearchSeqNumbers(searchResp);
                        if (seqNums.Count > MaxUnseenPerPoll)
                        {
                            seqNums = seqNums.GetRange(seqNums.Count - MaxUnseenPerPoll, MaxUnseenPerPoll);
                        }

                        for (int i = 0; i < seqNums.Count; i++)
                        {
                            int seq = seqNums[i];
                            string fetchTag = NextTag(ref tagCounter);
                            string fetchCmd = string.Format("FETCH {0} (BODY.PEEK[HEADER.FIELDS (FROM SUBJECT)])", seq);
                            List<string> fetchResp = SendCommand(writer, reader, fetchTag, fetchCmd);
                            if (!IsTaggedOk(fetchResp, fetchTag)) continue;

                            string rawFrom;
                            string rawSubject;
                            ExtractFromAndSubject(fetchResp, out rawFrom, out rawSubject);

                            string senderEmail = ExtractPureEmail(rawFrom);
                            if (string.IsNullOrEmpty(senderEmail) || !whitelist.Contains(senderEmail))
                            {
                                // Non-whitelisted email: do NOT execute and do NOT mark read
                                continue;
                            }

                            string decodedSubject = DecodeMimeHeader(rawSubject);
                            MailCommandKind kind;
                            string targetGroup;
                            if (!TryParseCommand(decodedSubject, out kind, out targetGroup))
                                continue;

                            // Mark matched command email as read immediately
                            string storeTag = NextTag(ref tagCounter);
                            SendCommand(writer, reader, storeTag, string.Format("STORE {0} +FLAGS (\\Seen)", seq));

                            string normTarget = (targetGroup ?? string.Empty).Trim().ToLowerInvariant();
                            string dedupKey = ((int)kind).ToString() + "|" + senderEmail.ToLowerInvariant() + "|" + normTarget;
                            if (dedupKeys.Add(dedupKey))
                            {
                                MailCommandItem item = new MailCommandItem();
                                item.Kind = kind;
                                item.SenderEmail = senderEmail;
                                item.TargetGroup = (targetGroup ?? string.Empty).Trim();
                                item.RawSubject = decodedSubject;
                                results.Add(item);
                            }
                        }

                        SafeLogout(writer, reader, ref tagCounter);
                    }
                }
            }

            return results;
        }

        private async Task ExecuteCommandAsync(DockConfig cfg, MailCommandItem cmd)
        {
            if (cmd == null || _disposed) return;
            if (cfg == null || !cfg.ChatCollectionFeatureEnabled || !cfg.MailCommandEnabled) return;

            if (cmd.Kind == MailCommandKind.Status)
            {
                Logger.Info("MailCommandListener executing [GC:STATUS] for " + cmd.SenderEmail);
                if (_heartbeatMailer != null)
                {
                    await _heartbeatMailer.SendHeartbeatNowAsync(cmd.SenderEmail, true);
                }
                return;
            }

            if (cmd.Kind == MailCommandKind.Pack)
            {
                Logger.Info("MailCommandListener executing [GC:PACK] target='" + cmd.TargetGroup + "' for " + cmd.SenderEmail);
                List<AppItemConfig> enabledApps = new List<AppItemConfig>();
                if (cfg.Apps != null)
                {
                    for (int i = 0; i < cfg.Apps.Count; i++)
                    {
                        AppItemConfig a = cfg.Apps[i];
                        if (a != null && a.ChatCollector != null && a.ChatCollector.Enabled)
                            enabledApps.Add(a);
                    }
                }

                List<AppItemConfig> matchedApps = new List<AppItemConfig>();
                string target = (cmd.TargetGroup ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(target))
                {
                    matchedApps.AddRange(enabledApps);
                }
                else
                {
                    for (int i = 0; i < enabledApps.Count; i++)
                    {
                        AppItemConfig a = enabledApps[i];
                        string nm = a.Name ?? string.Empty;
                        string bt = a.BoundTitle ?? string.Empty;
                        string gname = a.ChatCollector != null ? (a.ChatCollector.WeChatDecryptTargetGroupName ?? string.Empty) : string.Empty;
                        string gid = a.ChatCollector != null ? (a.ChatCollector.WeChatDecryptTargetTalker ?? string.Empty) : string.Empty;
                        if (nm.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            bt.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            gname.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            gid.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matchedApps.Add(a);
                        }
                    }
                }

                DateTime now = DateTime.Now;
                StringBuilder receipt = new StringBuilder();
                receipt.AppendFormat("引力核 (GravityCore v{0}) 远程打包指令回执\r\n", ConfigStore.AppVersion);
                receipt.AppendLine("----------------------------------------");
                receipt.AppendFormat("执行时间：{0:yyyy-MM-dd HH:mm:ss}（本地时间）\r\n", now);
                receipt.AppendFormat("触发指令：{0}\r\n", string.IsNullOrEmpty(target) ? "[GC:打包]（全部已启用窗口）" : ("[GC:打包 " + target + "]"));
                receipt.AppendLine();

                if (matchedApps.Count == 0)
                {
                    if (enabledApps.Count == 0)
                    {
                        receipt.AppendLine("未找到任何已开启资料收集的聊天窗口。");
                    }
                    else
                    {
                        receipt.AppendFormat("未匹配到包含「{0}」的已启用收集窗口。\r\n", target);
                        receipt.AppendLine("当前可用窗口列表：");
                        for (int i = 0; i < enabledApps.Count; i++)
                        {
                            string nm = string.IsNullOrEmpty(enabledApps[i].Name) ? enabledApps[i].ProcessName : enabledApps[i].Name;
                            receipt.AppendFormat("  - {0}\r\n", nm);
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < matchedApps.Count; i++)
                    {
                        AppItemConfig app = matchedApps[i];
                        string winName = string.IsNullOrEmpty(app.Name) ? app.ProcessName : app.Name;
                        if (_triggerPackAsync == null)
                        {
                            receipt.AppendFormat("{0}. {1}：内部打包服务不可用\r\n", i + 1, winName);
                            continue;
                        }

                        PackRunSummary sum = await _triggerPackAsync(app.Id, cmd.SenderEmail, true);
                        if (sum == null)
                        {
                            receipt.AppendFormat("{0}. {1}：执行异常（未返回结果）\r\n", i + 1, winName);
                        }
                        else if (sum.AlreadyRunning)
                        {
                            receipt.AppendFormat("{0}. {1}：该窗口正在打包中，已跳过重复执行\r\n", i + 1, winName);
                        }
                        else if (sum.SkippedNoNewData)
                        {
                            receipt.AppendFormat("{0}. {1}：本时段无新资料，已跳过打包\r\n", i + 1, winName);
                        }
                        else if (sum.MailSent)
                        {
                            receipt.AppendFormat("{0}. {1}：已发送成功（共 {2} 个文件 / {3} 个分包 -> {4}）\r\n",
                                i + 1, winName, sum.TotalFileCount, sum.ZipPartCount, sum.RecipientUsed);
                        }
                        else if (!string.IsNullOrEmpty(sum.ErrorMessage))
                        {
                            receipt.AppendFormat("{0}. {1}：{2}（异常：{3}）\r\n",
                                i + 1, winName, sum.ArchiveSaved ? "已本地归档但发信失败" : "打包失败", sum.ErrorMessage);
                        }
                        else if (sum.ArchiveSaved)
                        {
                            receipt.AppendFormat("{0}. {1}：已归档至本地（共 {2} 个文件）\r\n", i + 1, winName, sum.TotalFileCount);
                        }
                    }
                }

                string subject = string.Format("[GravityCore 指令回执] 已完成打包发送 ({0:MM-dd HH:mm})", now);
                await GroupMailSender.SendPlainTextAsync(cfg.ChatMailAuth, cmd.SenderEmail, subject, receipt.ToString());
            }
        }

        private static HashSet<string> BuildWhitelist(DockConfig cfg)
        {
            HashSet<string> list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cfg == null) return list;

            if (cfg.ChatMailAuth != null)
            {
                AddEmailIfValid(list, cfg.ChatMailAuth.SenderEmail);
                if (cfg.ChatMailAuth.AddressBook != null)
                {
                    for (int i = 0; i < cfg.ChatMailAuth.AddressBook.Count; i++)
                    {
                        AddEmailIfValid(list, cfg.ChatMailAuth.AddressBook[i]);
                    }
                }
            }

            AddEmailIfValid(list, cfg.HeartbeatRecipientEmail);

            if (cfg.Apps != null)
            {
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppItemConfig a = cfg.Apps[i];
                    if (a != null && a.ChatCollector != null && a.ChatCollector.Enabled)
                    {
                        AddEmailIfValid(list, a.ChatCollector.RecipientEmail);
                    }
                }
            }

            return list;
        }

        private static void AddEmailIfValid(HashSet<string> set, string email)
        {
            string clean = ExtractPureEmail(email);
            if (!string.IsNullOrEmpty(clean) && clean.IndexOf('@') > 0)
            {
                set.Add(clean);
            }
        }

        public static string ExtractPureEmail(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw.Trim();
            Match m = AngleEmailRegex.Match(s);
            if (m.Success)
            {
                s = m.Groups[1].Value.Trim();
            }
            s = s.Trim('"', '\'', '<', '>', ' ', '\t', '\r', '\n');
            int at = s.IndexOf('@');
            if (at <= 0 || at >= s.Length - 1) return string.Empty;
            return s.ToLowerInvariant();
        }

        public static bool TryParseCommand(string decodedSubject, out MailCommandKind kind, out string targetGroup)
        {
            kind = MailCommandKind.None;
            targetGroup = string.Empty;
            if (string.IsNullOrEmpty(decodedSubject)) return false;

            string s = decodedSubject.Trim();
            if (StatusCmdRegex.IsMatch(s))
            {
                kind = MailCommandKind.Status;
                return true;
            }

            Match pm = PackCmdRegex.Match(s);
            if (pm.Success)
            {
                kind = MailCommandKind.Pack;
                if (pm.Groups.Count > 1 && pm.Groups[1].Success)
                {
                    targetGroup = pm.Groups[1].Value.Trim();
                }
                return true;
            }

            return false;
        }

        public static string DecodeMimeHeader(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string normalized = AdjacentWordsSpaceRegex.Replace(raw, "?==?");
            return EncodedWordRegex.Replace(normalized, delegate(Match m)
            {
                try
                {
                    string charsetName = m.Groups[1].Value.Trim();
                    string encType = m.Groups[2].Value.ToUpperInvariant();
                    string payload = m.Groups[3].Value;
                    Encoding enc = ResolveEncoding(charsetName);

                    if (encType == "B")
                    {
                        byte[] bytes = Convert.FromBase64String(payload);
                        return enc.GetString(bytes);
                    }
                    if (encType == "Q")
                    {
                        byte[] bytes = DecodeQuotedPrintableBytes(payload);
                        return enc.GetString(bytes);
                    }
                }
                catch { }
                return m.Value;
            });
        }

        private static Encoding ResolveEncoding(string charsetName)
        {
            if (string.IsNullOrEmpty(charsetName)) return Encoding.UTF8;
            string c = charsetName.ToLowerInvariant();
            if (c == "utf-8" || c == "utf8") return Encoding.UTF8;
            if (c == "gb2312" || c == "gbk" || c == "gb18030")
            {
                try { return Encoding.GetEncoding("gb18030"); }
                catch { return Encoding.GetEncoding(936); }
            }
            if (c == "iso-8859-1" || c == "latin1") return Encoding.GetEncoding("iso-8859-1");
            try { return Encoding.GetEncoding(charsetName); }
            catch { return Encoding.UTF8; }
        }

        private static byte[] DecodeQuotedPrintableBytes(string input)
        {
            MemoryStream ms = new MemoryStream();
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (ch == '_')
                {
                    ms.WriteByte((byte)' ');
                }
                else if (ch == '=' && i + 2 < input.Length)
                {
                    string hex = input.Substring(i + 1, 2);
                    int bVal;
                    if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out bVal))
                    {
                        ms.WriteByte((byte)bVal);
                        i += 2;
                    }
                    else
                    {
                        ms.WriteByte((byte)ch);
                    }
                }
                else
                {
                    ms.WriteByte((byte)(ch & 0xFF));
                }
            }
            return ms.ToArray();
        }

        private static string NextTag(ref int counter)
        {
            counter++;
            return "A" + counter.ToString("D4");
        }

        private static string EscapeImapString(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static List<string> SendCommand(StreamWriter writer, StreamReader reader, string tag, string command)
        {
            List<string> lines = new List<string>();
            writer.WriteLine(tag + " " + command);
            writer.Flush();

            for (int i = 0; i < 400; i++)
            {
                string line = reader.ReadLine();
                if (line == null) break;
                lines.Add(line);
                if (line.StartsWith(tag + " ", StringComparison.OrdinalIgnoreCase))
                    break;
            }
            return lines;
        }

        private static bool IsTaggedOk(List<string> lines, string tag)
        {
            if (lines == null || lines.Count == 0) return false;
            string prefix = tag + " OK";
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (lines[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (lines[i].StartsWith(tag + " ", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return false;
        }

        private static List<int> ParseSearchSeqNumbers(List<string> lines)
        {
            List<int> nums = new List<int>();
            if (lines == null) return nums;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.StartsWith("* SEARCH", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = line.Length > 8 ? line.Substring(8).Trim() : string.Empty;
                    if (!string.IsNullOrEmpty(rest))
                    {
                        string[] parts = rest.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int j = 0; j < parts.Length; j++)
                        {
                            int n;
                            if (int.TryParse(parts[j], out n) && n > 0)
                                nums.Add(n);
                        }
                    }
                }
            }
            return nums;
        }

        private static void ExtractFromAndSubject(List<string> fetchLines, out string fromVal, out string subjectVal)
        {
            fromVal = string.Empty;
            subjectVal = string.Empty;
            if (fetchLines == null) return;

            List<string> unfolded = new List<string>();
            bool insideBody = false;

            for (int i = 0; i < fetchLines.Count; i++)
            {
                string line = fetchLines[i];
                if (line.StartsWith("* ", StringComparison.Ordinal) && line.IndexOf("FETCH", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    insideBody = true;
                    continue;
                }
                if (!insideBody) continue;
                if (line == ")" || line.StartsWith("A", StringComparison.Ordinal))
                {
                    if (line == ")" || Regex.IsMatch(line, @"^A\d{4}\s+"))
                        break;
                }
                if (line.Length == 0) continue;

                if ((line[0] == ' ' || line[0] == '\t') && unfolded.Count > 0)
                {
                    unfolded[unfolded.Count - 1] = unfolded[unfolded.Count - 1] + " " + line.Trim();
                }
                else
                {
                    unfolded.Add(line);
                }
            }

            for (int i = 0; i < unfolded.Count; i++)
            {
                string h = unfolded[i];
                if (h.StartsWith("From:", StringComparison.OrdinalIgnoreCase))
                {
                    fromVal = h.Substring(5).Trim();
                }
                else if (h.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
                {
                    subjectVal = h.Substring(8).Trim();
                }
            }
        }

        private static void SafeLogout(StreamWriter writer, StreamReader reader, ref int tagCounter)
        {
            try
            {
                string tag = NextTag(ref tagCounter);
                SendCommand(writer, reader, tag, "LOGOUT");
            }
            catch { }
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
