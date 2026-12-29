// GravityCore v1.3.3 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public class GeminiSummaryResult
    {
        public bool Success { get; set; }
        public bool Skipped { get; set; }
        public string SummaryMarkdown { get; set; }
        public string ModelUsed { get; set; }
        public string ExecutableUsed { get; set; }
        public int InputCharCount { get; set; }
        public int ExitCode { get; set; }
        public bool TimedOut { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class GeminiCliCheckResult
    {
        public bool Found { get; set; }
        public string ExecutablePath { get; set; }
        public string VersionText { get; set; }
        public string AuthText { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class GeminiCliHelper
    {
        public const string DefaultModel = "gemini-2.5-flash";
        public const int DefaultTimeoutMs = 60000;
        public const int CheckTimeoutMs = 8000;
        public const int MaxSmallTextFileBytes = 64 * 1024;
        public const int MaxSmallTextFiles = 5;
        public const int MaxTotalInputChars = 60000;
        public const int MaxMailBodySummaryChars = 8000;

        public const string DefaultPromptTemplate =
            "请根据下方本时段聊天记录及文本/表格附件节选，生成一份简洁、准确、可直接用于手机端快速阅读的 Markdown 摘要与表格汇总。\r\n" +
            "要求：\r\n" +
            "1. 提取本时段重点待办事项（含负责人/截止时间，缺失项标 [待确认]）。\r\n" +
            "2. 提取关键决策与已确认结论（无则写“无”）。\r\n" +
            "3. 若出现报价单、金额、日期、合同状态、数量等业务字段，请整理为标准 Markdown 表格，缺失字段一律标 [待确认]。\r\n" +
            "4. 仅依据提供内容总结，严禁编造未出现的数字或结论。\r\n" +
            "5. 严格直接输出纯 Markdown 摘要 + 标准表格，不要任何开场白、寒暄或多余解释。";

        private static readonly string[] SmallTextExtensions = new string[]
        {
            ".txt", ".csv", ".tsv", ".md", ".json"
        };

        private static readonly string[] CandidateExeNames = new string[]
        {
            "gemini-api",
            "gemini-api-cli"
        };

        private static readonly string[] ProbeExtensions = new string[]
        {
            ".exe", ".cmd", ".bat", ""
        };

        public static string ResolveExecutable(string configuredPath)
        {
            string raw = (configuredPath ?? string.Empty).Trim().Trim('"');
            if (!string.IsNullOrEmpty(raw))
            {
                if (raw.IndexOf(Path.DirectorySeparatorChar) >= 0 || raw.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
                {
                    try
                    {
                        if (File.Exists(raw)) return Path.GetFullPath(raw);
                    }
                    catch { }
                    return string.Empty;
                }

                string fromPath = FindInPath(raw);
                if (!string.IsNullOrEmpty(fromPath)) return fromPath;
                if (File.Exists(raw))
                {
                    try { return Path.GetFullPath(raw); } catch { return raw; }
                }
                return string.Empty;
            }

            // Auto-probe: gemini-api first, then gemini-api-cli
            for (int i = 0; i < CandidateExeNames.Length; i++)
            {
                string hit = FindInPath(CandidateExeNames[i]);
                if (!string.IsNullOrEmpty(hit)) return hit;
            }

            List<string> commonDirs = GetCommonInstallDirs();
            for (int d = 0; d < commonDirs.Count; d++)
            {
                string dir = commonDirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                for (int i = 0; i < CandidateExeNames.Length; i++)
                {
                    for (int e = 0; e < ProbeExtensions.Length; e++)
                    {
                        string candidate = Path.Combine(dir, CandidateExeNames[i] + ProbeExtensions[e]);
                        try
                        {
                            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                        }
                        catch { }
                    }
                }
            }

            return string.Empty;
        }

        private static string FindInPath(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            if (string.IsNullOrEmpty(pathEnv)) return string.Empty;

            bool hasExt = !string.IsNullOrEmpty(Path.GetExtension(name));
            string[] dirs = pathEnv.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i].Trim().Trim('"');
                if (string.IsNullOrEmpty(dir)) continue;

                if (hasExt)
                {
                    string p = SafeCombine(dir, name);
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
                else
                {
                    for (int e = 0; e < ProbeExtensions.Length; e++)
                    {
                        string p = SafeCombine(dir, name + ProbeExtensions[e]);
                        if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                    }
                }
            }
            return string.Empty;
        }

        private static List<string> GetCommonInstallDirs()
        {
            List<string> dirs = new List<string>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            if (!string.IsNullOrEmpty(userProfile))
            {
                dirs.Add(Path.Combine(userProfile, @".local\bin"));
                dirs.Add(Path.Combine(userProfile, @".cargo\bin"));
                dirs.Add(Path.Combine(userProfile, @"go\bin"));
            }
            if (!string.IsNullOrEmpty(localAppData))
            {
                dirs.Add(Path.Combine(localAppData, @"Programs\gemini-api"));
                dirs.Add(Path.Combine(localAppData, @"Programs\gemini-api-cli"));
            }
            if (!string.IsNullOrEmpty(appData))
            {
                dirs.Add(Path.Combine(appData, "npm"));
            }
            return dirs;
        }

        private static string SafeCombine(string dir, string file)
        {
            try { return Path.Combine(dir, file); }
            catch { return string.Empty; }
        }

        public static string BuildInputPayload(
            string windowName,
            DateTime rangeStartLocal,
            DateTime rangeEndLocal,
            string chatLogMdPath,
            List<KeyValuePair<string, string>> payloadEntries)
        {
            if (string.IsNullOrEmpty(chatLogMdPath) || !File.Exists(chatLogMdPath))
                return null;

            string chatText = ReadUtf8FileSafe(chatLogMdPath, MaxTotalInputChars);
            if (string.IsNullOrWhiteSpace(chatText))
                return null;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("窗口：{0}\r\n", string.IsNullOrEmpty(windowName) ? "未命名窗口" : windowName);
            sb.AppendFormat("时段：{0:yyyy-MM-dd HH:mm} - {1:HH:mm}（本地时间）\r\n\r\n", rangeStartLocal, rangeEndLocal);

            sb.AppendLine("### 聊天记录原文");
            sb.AppendLine(chatText.Trim());
            sb.AppendLine();

            List<string> otherAttachmentLines = new List<string>();
            int attachedTextCount = 0;

            if (payloadEntries != null && payloadEntries.Count > 0)
            {
                StringBuilder textFilesSb = new StringBuilder();
                for (int i = 0; i < payloadEntries.Count; i++)
                {
                    string entryName = (payloadEntries[i].Key ?? string.Empty).Replace('\\', '/');
                    string absPath = payloadEntries[i].Value;
                    if (string.IsNullOrEmpty(absPath) || !File.Exists(absPath)) continue;

                    long fileLen = 0;
                    try { fileLen = new FileInfo(absPath).Length; } catch { continue; }

                    bool isUnderFiles = entryName.StartsWith("files/", StringComparison.OrdinalIgnoreCase);
                    bool isTextExt = HasSmallTextExtension(entryName);

                    if (isUnderFiles && isTextExt && fileLen > 0 && fileLen <= MaxSmallTextFileBytes && attachedTextCount < MaxSmallTextFiles)
                    {
                        string content = ReadUtf8FileSafe(absPath, MaxSmallTextFileBytes);
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            attachedTextCount++;
                            textFilesSb.AppendFormat("#### {0} ({1})\r\n", entryName, FormatBytes(fileLen));
                            textFilesSb.AppendLine(content.Trim());
                            textFilesSb.AppendLine();
                            continue;
                        }
                    }

                    otherAttachmentLines.Add(string.Format("- {0} ({1})", entryName, FormatBytes(fileLen)));
                }

                if (attachedTextCount > 0)
                {
                    sb.AppendLine("### 文本/表格附件节选");
                    sb.Append(textFilesSb.ToString());
                }
            }

            if (otherAttachmentLines.Count > 0)
            {
                sb.AppendLine("### 本时段其他附件清单（仅文件名，未传入内容）");
                int maxList = Math.Min(otherAttachmentLines.Count, 80);
                for (int i = 0; i < maxList; i++)
                {
                    sb.AppendLine(otherAttachmentLines[i]);
                }
                if (otherAttachmentLines.Count > maxList)
                {
                    sb.AppendFormat("- ... 另有 {0} 个附件未列出\r\n", otherAttachmentLines.Count - maxList);
                }
                sb.AppendLine();
            }

            string result = sb.ToString();
            if (result.Length > MaxTotalInputChars)
            {
                const string truncNotice = "\r\n\r\n[提示：本时段输入内容较长，已截断至 60,000 字符以内，完整内容请查看压缩包内原始文件]";
                int keep = Math.Max(1000, MaxTotalInputChars - truncNotice.Length);
                result = result.Substring(0, keep) + truncNotice;
            }
            return result;
        }

        private static bool HasSmallTextExtension(string entryName)
        {
            string ext = Path.GetExtension(entryName);
            if (string.IsNullOrEmpty(ext)) return false;
            for (int i = 0; i < SmallTextExtensions.Length; i++)
            {
                if (string.Equals(ext, SmallTextExtensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string ReadUtf8FileSafe(string path, int maxBytesToRead)
        {
            try
            {
                byte[] raw;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    int toRead = (int)Math.Min(len, (long)Math.Max(1, maxBytesToRead));
                    raw = new byte[toRead];
                    int offset = 0;
                    while (offset < toRead)
                    {
                        int read = fs.Read(raw, offset, toRead - offset);
                        if (read <= 0) break;
                        offset += read;
                    }
                    if (offset < raw.Length)
                    {
                        Array.Resize(ref raw, offset);
                    }
                }
                // Strip UTF-8 BOM if present
                int start = 0;
                if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
                    start = 3;
                return Encoding.UTF8.GetString(raw, start, raw.Length - start);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024L) return string.Format("{0:0.0} KB", bytes / 1024.0);
            return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
        }

        public static Task<GeminiSummaryResult> GenerateSummaryAsync(
            DockConfig cfg,
            string windowName,
            DateTime rangeStartLocal,
            DateTime rangeEndLocal,
            string chatLogMdPath,
            List<KeyValuePair<string, string>> payloadEntries)
        {
            return GenerateSummaryAsync(cfg, windowName, rangeStartLocal, rangeEndLocal, chatLogMdPath, payloadEntries, DefaultTimeoutMs);
        }

        public static Task<GeminiSummaryResult> GenerateSummaryAsync(
            DockConfig cfg,
            string windowName,
            DateTime rangeStartLocal,
            DateTime rangeEndLocal,
            string chatLogMdPath,
            List<KeyValuePair<string, string>> payloadEntries,
            int timeoutMs)
        {
            return Task.Run(delegate()
            {
                return GenerateSummary(cfg, windowName, rangeStartLocal, rangeEndLocal, chatLogMdPath, payloadEntries, timeoutMs);
            });
        }

        public static GeminiSummaryResult GenerateSummary(
            DockConfig cfg,
            string windowName,
            DateTime rangeStartLocal,
            DateTime rangeEndLocal,
            string chatLogMdPath,
            List<KeyValuePair<string, string>> payloadEntries,
            int timeoutMs)
        {
            GeminiSummaryResult res = new GeminiSummaryResult();
            if (cfg == null || !cfg.GeminiCliEnabled)
            {
                res.Skipped = true;
                return res;
            }

            string exe = ResolveExecutable(cfg.GeminiCliPath);
            if (string.IsNullOrEmpty(exe))
            {
                res.Skipped = true;
                res.ErrorMessage = "未找到 gemini-api CLI 可执行文件";
                Logger.Info("GeminiCliHelper skipped: executable not found (configured='" + (cfg.GeminiCliPath ?? string.Empty) + "')");
                return res;
            }
            res.ExecutableUsed = exe;

            string payload = BuildInputPayload(windowName, rangeStartLocal, rangeEndLocal, chatLogMdPath, payloadEntries);
            if (string.IsNullOrWhiteSpace(payload))
            {
                res.Skipped = true;
                res.ErrorMessage = "本时段无有效纯文本聊天记录";
                return res;
            }

            string model = (cfg.GeminiCliModel ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(model)) model = DefaultModel;
            res.ModelUsed = model;

            string promptTpl = (cfg.GeminiCliPromptTemplate ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(promptTpl)) promptTpl = DefaultPromptTemplate;

            string stdinText =
                "【输出要求】\r\n" +
                promptTpl +
                "\r\n\r\n【本时段资料】\r\n" +
                payload;
            res.InputCharCount = stdinText.Length;

            string cliArgs = string.Format(
                "generate \"请严格按照标准输入中的指令要求和资料内容直接输出最终Markdown摘要与表格。\" -m \"{0}\" --stdin --no-interactive --body \"{{\\\"store\\\":false}}\"",
                EscapeDoubleQuotedArg(model));

            int effectiveTimeout = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;
            ProcessExecOutcome exec = RunProcessSilent(exe, cliArgs, stdinText, effectiveTimeout);
            res.ExitCode = exec.ExitCode;
            res.TimedOut = exec.TimedOut;

            if (exec.TimedOut)
            {
                res.ErrorMessage = string.Format("Gemini CLI 调用超时（{0} 秒）", Math.Max(1, effectiveTimeout / 1000));
                Logger.Info("GeminiCliHelper timeout: app=" + windowName + " exe=" + exe + " timeoutMs=" + effectiveTimeout);
                return res;
            }

            if (exec.StartError != null)
            {
                res.ErrorMessage = exec.StartError.Message;
                Logger.Error("GeminiCliHelper process start failed: " + exe, exec.StartError);
                return res;
            }

            if (exec.ExitCode != 0)
            {
                string errDetail = TrimSingleLine(exec.StdErr, 300);
                if (string.IsNullOrEmpty(errDetail)) errDetail = TrimSingleLine(exec.StdOut, 300);
                res.ErrorMessage = string.Format("CLI 返回退出码 {0}{1}", exec.ExitCode, string.IsNullOrEmpty(errDetail) ? string.Empty : ": " + errDetail);
                Logger.Info("GeminiCliHelper non-zero exit: app=" + windowName + " code=" + exec.ExitCode + " err=" + errDetail);
                return res;
            }

            string output = (exec.StdOut ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(output))
            {
                res.ErrorMessage = "CLI 返回空摘要内容";
                Logger.Info("GeminiCliHelper returned empty stdout: app=" + windowName);
                return res;
            }

            res.Success = true;
            res.SummaryMarkdown = output;
            Logger.Info(string.Format(
                "GeminiCliHelper ok: app={0} model={1} inChars={2} outChars={3}",
                windowName,
                model,
                stdinText.Length,
                output.Length));
            return res;
        }

        public static Task<GeminiCliCheckResult> CheckCliAsync(string configuredPath)
        {
            return Task.Run(delegate()
            {
                GeminiCliCheckResult res = new GeminiCliCheckResult();
                string exe = ResolveExecutable(configuredPath);
                if (string.IsNullOrEmpty(exe))
                {
                    res.Found = false;
                    res.ErrorMessage = string.IsNullOrWhiteSpace(configuredPath)
                        ? "未在系统 PATH 或常见目录中找到 gemini-api / gemini-api-cli"
                        : "指定的 CLI 路径不存在或无法找到可执行文件：" + configuredPath.Trim();
                    return res;
                }

                res.Found = true;
                res.ExecutablePath = exe;

                ProcessExecOutcome verExec = RunProcessSilent(exe, "--version", null, CheckTimeoutMs);
                if (verExec.TimedOut)
                {
                    res.VersionText = "获取版本超时";
                }
                else if (verExec.StartError != null)
                {
                    res.ErrorMessage = verExec.StartError.Message;
                    return res;
                }
                else if (verExec.ExitCode == 0)
                {
                    res.VersionText = TrimSingleLine(string.IsNullOrWhiteSpace(verExec.StdOut) ? verExec.StdErr : verExec.StdOut, 120);
                }
                else
                {
                    res.VersionText = "退出码 " + verExec.ExitCode;
                }

                ProcessExecOutcome authExec = RunProcessSilent(exe, "whoami --no-interactive", null, CheckTimeoutMs);
                if (authExec.TimedOut)
                {
                    res.AuthText = "检测超时";
                }
                else if (authExec.StartError == null && authExec.ExitCode == 0)
                {
                    string who = TrimSingleLine(authExec.StdOut, 160);
                    res.AuthText = string.IsNullOrEmpty(who) ? "已就绪" : who;
                }
                else
                {
                    string err = TrimSingleLine(string.IsNullOrWhiteSpace(authExec.StdErr) ? authExec.StdOut : authExec.StdErr, 160);
                    res.AuthText = string.IsNullOrEmpty(err) ? ("退出码 " + authExec.ExitCode) : err;
                }

                return res;
            });
        }

        public static string FormatSummaryForMailBody(string summaryMarkdown, string summaryFileName)
        {
            string body = (summaryMarkdown ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(body)) return string.Empty;
            if (body.Length <= MaxMailBodySummaryChars) return body;

            string fileNote = string.IsNullOrEmpty(summaryFileName) ? "summary_*.md" : summaryFileName;
            string suffix = string.Format("\r\n\r\n…（摘要较长已截断，完整版请查看压缩包内 {0}）", fileNote);
            int keep = Math.Max(500, MaxMailBodySummaryChars - suffix.Length);
            return body.Substring(0, keep).TrimEnd() + suffix;
        }

        private class ProcessExecOutcome
        {
            public int ExitCode;
            public string StdOut;
            public string StdErr;
            public bool TimedOut;
            public Exception StartError;
        }

        private static ProcessExecOutcome RunProcessSilent(string exePath, string cliArgs, string stdinText, int timeoutMs)
        {
            ProcessExecOutcome outcome = new ProcessExecOutcome();
            outcome.ExitCode = -1;
            outcome.StdOut = string.Empty;
            outcome.StdErr = string.Empty;

            Process proc = null;
            try
            {
                string ext = Path.GetExtension(exePath);
                bool isCmdScript = string.Equals(ext, ".cmd", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(ext, ".bat", StringComparison.OrdinalIgnoreCase);

                ProcessStartInfo psi = new ProcessStartInfo();
                if (isCmdScript)
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/d /c \"\"" + exePath + "\" " + cliArgs + "\"";
                }
                else
                {
                    psi.FileName = exePath;
                    psi.Arguments = cliArgs;
                }

                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                proc = new Process();
                proc.StartInfo = psi;
                proc.Start();

                Task<string> outTask = Task.Run(delegate()
                {
                    try { return proc.StandardOutput.ReadToEnd(); }
                    catch { return string.Empty; }
                });
                Task<string> errTask = Task.Run(delegate()
                {
                    try { return proc.StandardError.ReadToEnd(); }
                    catch { return string.Empty; }
                });

                try
                {
                    using (StreamWriter sw = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)))
                    {
                        if (!string.IsNullOrEmpty(stdinText))
                        {
                            sw.Write(stdinText);
                        }
                        sw.Flush();
                    }
                }
                catch { }

                if (!proc.WaitForExit(timeoutMs))
                {
                    outcome.TimedOut = true;
                    try { proc.Kill(); } catch { }
                    try { proc.WaitForExit(1500); } catch { }
                    return outcome;
                }

                outcome.ExitCode = proc.ExitCode;
                try { Task.WaitAll(new Task[] { outTask, errTask }, 3000); } catch { }
                if (outTask.Status == TaskStatus.RanToCompletion) outcome.StdOut = outTask.Result ?? string.Empty;
                if (errTask.Status == TaskStatus.RanToCompletion) outcome.StdErr = errTask.Result ?? string.Empty;
                return outcome;
            }
            catch (Exception ex)
            {
                outcome.StartError = ex;
                return outcome;
            }
            finally
            {
                if (proc != null)
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }

        private static string EscapeDoubleQuotedArg(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        private static string TrimSingleLine(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string s = text.Replace("\r\n", " | ").Replace("\n", " | ").Replace("\r", " ").Trim();
            if (s.Length > maxLen) s = s.Substring(0, maxLen) + "…";
            return s;
        }
    }
}
