// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public class MailRetryContext
    {
        public string AppId { get; set; }
        public string WindowName { get; set; }
        public string RecipientEmail { get; set; }
        public DateTime StartLocal { get; set; }
        public DateTime EndLocal { get; set; }
        public int TotalFileCount { get; set; }
        public List<string> ZipPaths { get; set; }
        public string ArchiveDirectory { get; set; }
        public string SummaryMarkdown { get; set; }
        public string SummaryFileName { get; set; }
    }

    public class MailSendResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int PartCount { get; set; }
        public int FailedPartIndex { get; set; }
        public MailRetryContext RetryContext { get; set; }
    }

    public static class GroupMailSender
    {
        private static readonly byte[] EntropyBytes = Encoding.UTF8.GetBytes("GravityCore.ClariS.ChatMail.v1");

        public static string ProtectSecret(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return string.Empty;
            try
            {
                byte[] raw = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(raw, EntropyBytes, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(enc);
            }
            catch (Exception ex)
            {
                Logger.Error("DPAPI ProtectSecret failed", ex);
                return string.Empty;
            }
        }

        public static string UnprotectSecret(string base64Cipher)
        {
            if (string.IsNullOrEmpty(base64Cipher)) return string.Empty;
            try
            {
                byte[] enc = Convert.FromBase64String(base64Cipher);
                byte[] raw = ProtectedData.Unprotect(enc, EntropyBytes, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch (Exception ex)
            {
                Logger.Error("DPAPI UnprotectSecret failed", ex);
                return string.Empty;
            }
        }

        public static void GetPresetSmtp(string preset, out string host, out int port, out bool ssl)
        {
            string p = (preset ?? string.Empty).ToLowerInvariant();
            if (p == "qq")
            {
                host = "smtp.qq.com";
                port = 587;
                ssl = true;
            }
            else if (p == "163")
            {
                // .NET 4.x SmtpClient supports STARTTLS (port 25/587), not implicit SSL on port 465
                host = "smtp.163.com";
                port = 25;
                ssl = true;
            }
            else if (p == "outlook")
            {
                host = "smtp.office365.com";
                port = 587;
                ssl = true;
            }
            else
            {
                host = "smtp.gmail.com";
                port = 587;
                ssl = true;
            }
        }

        public static void GetPresetImap(string senderEmail, string presetProvider, out string host, out int port)
        {
            host = string.Empty;
            port = 993;
            string email = (senderEmail ?? string.Empty).Trim().ToLowerInvariant();
            if (email.EndsWith("@gmail.com", StringComparison.Ordinal) || email.EndsWith("@googlemail.com", StringComparison.Ordinal))
            {
                host = "imap.gmail.com";
                return;
            }
            if (email.EndsWith("@qq.com", StringComparison.Ordinal) || email.EndsWith("@foxmail.com", StringComparison.Ordinal))
            {
                host = "imap.qq.com";
                return;
            }
            if (email.EndsWith("@163.com", StringComparison.Ordinal))
            {
                host = "imap.163.com";
                return;
            }
            if (email.EndsWith("@outlook.com", StringComparison.Ordinal) ||
                email.EndsWith("@hotmail.com", StringComparison.Ordinal) ||
                email.EndsWith("@live.com", StringComparison.Ordinal) ||
                email.EndsWith("@msn.com", StringComparison.Ordinal))
            {
                host = "outlook.office365.com";
                return;
            }

            string p = (presetProvider ?? string.Empty).ToLowerInvariant();
            if (p == "gmail") host = "imap.gmail.com";
            else if (p == "qq") host = "imap.qq.com";
            else if (p == "163") host = "imap.163.com";
            else if (p == "outlook") host = "outlook.office365.com";
        }

        public static Task<MailSendResult> SendPlainTextAsync(ChatMailAuthConfig auth, string recipientEmail, string subject, string body)
        {
            return Task.Run(delegate()
            {
                MailSendResult res = new MailSendResult();
                res.PartCount = 1;
                string err;
                if (!ValidateAuth(auth, out err))
                {
                    res.Success = false;
                    res.ErrorMessage = err;
                    return res;
                }

                string target = (recipientEmail ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(target))
                    target = auth.SenderEmail.Trim();

                try
                {
                    string password = UnprotectSecret(auth.EncryptedPasswordBase64);
                    using (SmtpClient client = CreateClient(auth, password))
                    using (MailMessage msg = new MailMessage())
                    {
                        msg.From = new MailAddress(auth.SenderEmail.Trim());
                        msg.To.Add(target);
                        msg.Subject = subject ?? string.Empty;
                        msg.Body = body ?? string.Empty;
                        msg.IsBodyHtml = false;
                        msg.BodyEncoding = Encoding.UTF8;
                        msg.SubjectEncoding = Encoding.UTF8;
                        client.Send(msg);
                    }
                    res.Success = true;
                    return res;
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = ex.Message;
                    Logger.Error("GroupMailSender SendPlainTextAsync failed", ex);
                    return res;
                }
            });
        }

        public static string FormatSubject(string windowName, DateTime startLocal, DateTime endLocal, int totalFileCount, int partIndex, int totalParts)
        {
            string baseSubject = string.Format(
                "[GravityCore 资料汇总] {0} {1:yyyy-MM-dd HH:mm}-{2:HH:mm} (共 {3} 个文件)",
                windowName,
                startLocal,
                endLocal,
                totalFileCount);
            if (totalParts > 1)
            {
                baseSubject += string.Format(" Part {0}/{1}", partIndex, totalParts);
            }
            return baseSubject;
        }

        public static Task<MailSendResult> TestAuthAsync(ChatMailAuthConfig auth)
        {
            return Task.Run(delegate()
            {
                MailSendResult res = new MailSendResult();
                res.PartCount = 1;
                string err;
                if (!ValidateAuth(auth, out err))
                {
                    res.Success = false;
                    res.ErrorMessage = err;
                    return res;
                }

                try
                {
                    string password = UnprotectSecret(auth.EncryptedPasswordBase64);
                    using (SmtpClient client = CreateClient(auth, password))
                    using (MailMessage msg = new MailMessage())
                    {
                        msg.From = new MailAddress(auth.SenderEmail.Trim());
                        msg.To.Add(auth.SenderEmail.Trim());
                        msg.Subject = "[GravityCore] SMTP 发件授权测试成功";
                        msg.Body = string.Format(
                            "您好！这是来自引力核 (GravityCore v{0}) 的发件授权测试邮件。\r\n本地时间：{1:yyyy-MM-dd HH:mm:ss}",
                            ConfigStore.AppVersion,
                            DateTime.Now);
                        msg.BodyEncoding = Encoding.UTF8;
                        msg.SubjectEncoding = Encoding.UTF8;
                        client.Send(msg);
                    }
                    res.Success = true;
                    return res;
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = ex.Message;
                    Logger.Error("GroupMailSender test auth failed", ex);
                    return res;
                }
            });
        }

        public static Task<MailSendResult> SendPackageAsync(ChatMailAuthConfig auth, MailRetryContext ctx)
        {
            return Task.Run(delegate()
            {
                MailSendResult res = new MailSendResult();
                res.RetryContext = ctx;
                res.PartCount = (ctx != null && ctx.ZipPaths != null) ? ctx.ZipPaths.Count : 0;

                string err;
                if (!ValidateAuth(auth, out err))
                {
                    res.Success = false;
                    res.ErrorMessage = err;
                    return res;
                }
                if (ctx == null || string.IsNullOrEmpty(ctx.RecipientEmail) || ctx.ZipPaths == null || ctx.ZipPaths.Count == 0)
                {
                    res.Success = false;
                    res.ErrorMessage = "Missing recipient or zip files";
                    return res;
                }

                string password = UnprotectSecret(auth.EncryptedPasswordBase64);
                int[] backoffsMs = new int[] { 0, 3000, 8000 };
                int totalParts = ctx.ZipPaths.Count;

                for (int i = 0; i < totalParts; i++)
                {
                    string zipPath = ctx.ZipPaths[i];
                    int partNo = i + 1;
                    bool partOk = false;
                    string lastErr = string.Empty;

                    for (int attempt = 0; attempt < backoffsMs.Length; attempt++)
                    {
                        if (backoffsMs[attempt] > 0) Thread.Sleep(backoffsMs[attempt]);
                        try
                        {
                            SendSingleZipPart(auth, password, ctx, zipPath, partNo, totalParts);
                            partOk = true;
                            break;
                        }
                        catch (Exception ex)
                        {
                            lastErr = ex.Message;
                            Logger.Error(string.Format("GroupMailSender send failed ({0}, part {1}/{2}, attempt {3})", ctx.WindowName, partNo, totalParts, attempt + 1), ex);
                        }
                    }

                    if (!partOk)
                    {
                        res.Success = false;
                        res.FailedPartIndex = partNo;
                        res.ErrorMessage = lastErr;
                        return res;
                    }
                }

                res.Success = true;
                return res;
            });
        }

        private static void SendSingleZipPart(ChatMailAuthConfig auth, string password, MailRetryContext ctx, string zipPath, int partNo, int totalParts)
        {
            if (!File.Exists(zipPath))
                throw new FileNotFoundException("Archive zip not found", zipPath);

            using (SmtpClient client = CreateClient(auth, password))
            using (MailMessage msg = new MailMessage())
            {
                msg.From = new MailAddress(auth.SenderEmail.Trim());
                msg.To.Add(ctx.RecipientEmail.Trim());
                msg.Subject = FormatSubject(ctx.WindowName, ctx.StartLocal, ctx.EndLocal, ctx.TotalFileCount, partNo, totalParts);
                msg.SubjectEncoding = Encoding.UTF8;
                msg.BodyEncoding = Encoding.UTF8;
                msg.IsBodyHtml = false;
                string metaBody = string.Format(
                    "引力核 (GravityCore) 自动资料汇总\r\n窗口：{0}\r\n时间范围：{1:yyyy-MM-dd HH:mm} - {2:HH:mm}（本地时间）\r\n文件总数：{3}\r\n附件分包：{4}/{5}\r\n附件名称：{6}\r\n",
                    ctx.WindowName,
                    ctx.StartLocal,
                    ctx.EndLocal,
                    ctx.TotalFileCount,
                    partNo,
                    totalParts,
                    Path.GetFileName(zipPath));
                if (partNo == 1 && !string.IsNullOrEmpty(ctx.SummaryMarkdown))
                {
                    string topSummary = GeminiCliHelper.FormatSummaryForMailBody(ctx.SummaryMarkdown, ctx.SummaryFileName);
                    if (!string.IsNullOrEmpty(topSummary))
                    {
                        msg.Body =
                            "【本时段摘要与表格汇总】\r\n\r\n" +
                            topSummary +
                            "\r\n\r\n----------------------------------------\r\n" +
                            metaBody;
                    }
                    else
                    {
                        msg.Body = metaBody;
                    }
                }
                else
                {
                    msg.Body = metaBody;
                }

                using (Attachment att = new Attachment(zipPath, "application/zip"))
                {
                    att.Name = Path.GetFileName(zipPath);
                    msg.Attachments.Add(att);
                    client.Send(msg);
                }
            }
        }

        private static bool ValidateAuth(ChatMailAuthConfig auth, out string err)
        {
            err = string.Empty;
            if (auth == null || string.IsNullOrEmpty(auth.SenderEmail) || string.IsNullOrEmpty(auth.SmtpHost))
            {
                err = "请先配置发件邮箱与 SMTP 服务器";
                return false;
            }
            string pw = UnprotectSecret(auth.EncryptedPasswordBase64);
            if (string.IsNullOrEmpty(pw))
            {
                err = "请先填写授权码 / 应用专用密码";
                return false;
            }
            return true;
        }

        private static SmtpClient CreateClient(ChatMailAuthConfig auth, string password)
        {
            int port = auth.SmtpPort > 0 ? auth.SmtpPort : 587;
            SmtpClient client = new SmtpClient(auth.SmtpHost.Trim(), port);
            client.EnableSsl = auth.EnableSsl;
            client.DeliveryMethod = SmtpDeliveryMethod.Network;
            client.UseDefaultCredentials = false;
            client.Credentials = new NetworkCredential(auth.SenderEmail.Trim(), password);
            client.Timeout = 45000;
            return client;
        }
    }
}
