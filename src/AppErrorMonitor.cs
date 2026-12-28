// GravityCore v1.2.4 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace WindowDockHub
{
    public class AppErrorToastEventArgs
    {
        public string AppId { get; set; }
        public string AppName { get; set; }
        public string Summary { get; set; }
    }

    public class AppErrorMonitor : IDisposable
    {
        private const int PollIntervalMs = 3000;
        private const int ThrottleSeconds = 8;

        private static readonly HashSet<string> ExcludedTitleScanProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "brave", "opera", "vivaldi", "firefox", "arc",
            "wechat", "weixin", "qq", "tim", "telegram", "dingtalk", "feishu", "lark", "discord", "slack", "wecom", "wxwork", "whatsapp", "line",
            "code", "cursor", "devenv", "antigravity", "idea64", "pycharm64", "webstorm64", "goland64", "clion64", "rider64",
            "notepad++", "sublime_text", "obsidian", "windowsterminal", "cmd", "powershell", "pwsh"
        };

        private static readonly string[] DialogErrorKeywords = new string[]
        {
            "error", "exception", "fatal", "crash", "failed", "unhandled",
            "not responding", "stopped working",
            "错误", "异常", "崩溃", "未响应", "失败", "报错", "已停止工作", "无法启动", "无法连接"
        };

        private static readonly string[] MainTitleErrorKeywords = new string[]
        {
            "未响应", "not responding", "崩溃", "fatal error", "unhandled exception", "已停止工作", "报错"
        };

        private readonly Func<List<ManagedAppState>> _getApps;
        private readonly Func<string, bool> _isAppBeingViewed;
        private readonly Func<DockConfig> _getConfig;
        private readonly object _lock = new object();
        private readonly Dictionary<string, int> _hungStreaks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<IntPtr> _reportedDialogHwnds = new HashSet<IntPtr>();
        private readonly Dictionary<string, DateTime> _lastEmitByAppUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastTitleAlertByApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Timer _timer;
        private int _busy;
        private bool _disposed;

        public event Action<AppErrorToastEventArgs> AppErrorDetected;

        public AppErrorMonitor(
            Func<DockConfig> getConfig,
            Func<List<ManagedAppState>> getApps,
            Func<string, bool> isAppBeingViewed)
        {
            _getConfig = getConfig;
            _getApps = getApps;
            _isAppBeingViewed = isAppBeingViewed;
        }

        public void Start()
        {
            if (_disposed || _timer != null) return;
            _timer = new Timer(PollTick, null, 2500, PollIntervalMs);
        }

        private void PollTick(object state)
        {
            if (_disposed) return;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;

            try
            {
                DockConfig cfg = _getConfig != null ? _getConfig() : null;
                if (cfg != null && cfg.DoNotDisturb)
                {
                    // Still track hung state cleanly, suppress emitting popups
                }

                List<ManagedAppState> apps = _getApps != null ? _getApps() : null;
                if (apps == null || apps.Count == 0) return;

                HashSet<IntPtr> seenAliveDialogs = new HashSet<IntPtr>();

                for (int i = 0; i < apps.Count; i++)
                {
                    if (_disposed) return;
                    ManagedAppState st = apps[i];
                    if (st == null || st.Config == null || st.Config.IsWebView || !st.IsRunning) continue;
                    string appId = st.Config.Id;
                    string appName = !string.IsNullOrEmpty(st.Config.Name) ? st.Config.Name : st.Config.ProcessName;
                    IntPtr mainHwnd = st.Hwnd;

                    if (mainHwnd == IntPtr.Zero || !NativeMethods.IsWindow(mainHwnd)) continue;

                    // 1. Not-responding detection (2 consecutive checks ~6s)
                    bool isHung = false;
                    try { isHung = NativeMethods.IsHungAppWindow(mainHwnd); } catch { }
                    if (isHung)
                    {
                        int streak = 0;
                        lock (_lock)
                        {
                            _hungStreaks.TryGetValue(appId, out streak);
                            streak++;
                            _hungStreaks[appId] = streak;
                        }
                        if (streak == 2)
                        {
                            TryEmit(appId, appName, L.T("toast.app_not_responding"));
                        }
                        continue;
                    }
                    else
                    {
                        lock (_lock) { _hungStreaks[appId] = 0; }
                    }

                    // 2. Same-process popup error dialog detection (#32770 or small owned dialog)
                    int pid = (int)st.Pid;
                    if (pid > 0)
                    {
                        InspectProcessDialogs(appId, appName, pid, mainHwnd, seenAliveDialogs);
                    }

                    // 3. Main window title error keywords (only non-browser/chat/editor/IDE tools)
                    if (!IsExcludedFromTitleScan(st.Config))
                    {
                        string title = NativeMethods.GetWindowTitleText(mainHwnd) ?? string.Empty;
                        string matchedKw = FindKeyword(title, MainTitleErrorKeywords);
                        if (matchedKw != null)
                        {
                            bool isNew = false;
                            lock (_lock)
                            {
                                string prev;
                                if (!_lastTitleAlertByApp.TryGetValue(appId, out prev) || !string.Equals(prev, title, StringComparison.Ordinal))
                                {
                                    _lastTitleAlertByApp[appId] = title;
                                    isNew = true;
                                }
                            }
                            if (isNew && (_isAppBeingViewed == null || !_isAppBeingViewed(appId)))
                            {
                                TryEmit(appId, appName, TrimSummary(title));
                            }
                        }
                        else
                        {
                            lock (_lock) { _lastTitleAlertByApp.Remove(appId); }
                        }
                    }
                }

                // Prune closed dialog handles so future popups with recycled HWNDs can alert again
                lock (_lock)
                {
                    if (_reportedDialogHwnds.Count > 0)
                    {
                        List<IntPtr> toRemove = new List<IntPtr>();
                        foreach (IntPtr h in _reportedDialogHwnds)
                        {
                            if (!seenAliveDialogs.Contains(h) || !NativeMethods.IsWindow(h) || !NativeMethods.IsWindowVisible(h))
                                toRemove.Add(h);
                        }
                        for (int i = 0; i < toRemove.Count; i++) _reportedDialogHwnds.Remove(toRemove[i]);
                    }
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        private void InspectProcessDialogs(string appId, string appName, int targetPid, IntPtr mainHwnd, HashSet<IntPtr> seenAliveDialogs)
        {
            List<IntPtr> candidateDialogs = new List<IntPtr>();
            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    if (hwnd == mainHwnd) return true;
                    if (!NativeMethods.IsWindowVisible(hwnd)) return true;

                    uint wpid;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out wpid);
                    if ((int)wpid != targetPid) return true;

                    string cls = NativeMethods.GetWindowClassText(hwnd);
                    bool isStdDialog = string.Equals(cls, "#32770", StringComparison.OrdinalIgnoreCase);
                    IntPtr owner = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER);
                    bool isOwned = (owner == mainHwnd);
                    if (!isStdDialog && !isOwned) return true;

                    NativeMethods.RECT r;
                    if (NativeMethods.GetWindowRect(hwnd, out r))
                    {
                        int w = r.Right - r.Left;
                        int h = r.Bottom - r.Top;
                        if (w < 120 || h < 70) return true;
                        if (!isStdDialog && (w > 900 || h > 700)) return true;
                    }

                    candidateDialogs.Add(hwnd);
                    return true;
                }, IntPtr.Zero);
            }
            catch { return; }

            for (int i = 0; i < candidateDialogs.Count; i++)
            {
                IntPtr dlg = candidateDialogs[i];
                seenAliveDialogs.Add(dlg);

                bool alreadyReported;
                lock (_lock) { alreadyReported = _reportedDialogHwnds.Contains(dlg); }
                if (alreadyReported) continue;

                string title = NativeMethods.GetWindowTitleText(dlg) ?? string.Empty;
                string body = ReadDialogStaticText(dlg);
                string combined = (title + " " + body).Trim();
                if (string.IsNullOrEmpty(combined)) continue;

                if (FindKeyword(combined, DialogErrorKeywords) != null)
                {
                    lock (_lock) { _reportedDialogHwnds.Add(dlg); }
                    string summary = !string.IsNullOrEmpty(body) ? body : title;
                    TryEmit(appId, appName, TrimSummary(summary));
                }
            }
        }

        private static string ReadDialogStaticText(IntPtr dlgHwnd)
        {
            StringBuilder sb = new StringBuilder();
            int count = 0;
            try
            {
                NativeMethods.EnumChildWindows(dlgHwnd, delegate(IntPtr ch, IntPtr lParam)
                {
                    if (count >= 12) return false;
                    if (!NativeMethods.IsWindowVisible(ch)) return true;
                    string cls = NativeMethods.GetWindowClassText(ch);
                    if (string.Equals(cls, "Static", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cls, "Edit", StringComparison.OrdinalIgnoreCase) ||
                        cls.IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string txt = NativeMethods.GetWindowTitleText(ch);
                        if (!string.IsNullOrEmpty(txt))
                        {
                            txt = txt.Replace("\r", " ").Replace("\n", " ").Trim();
                            if (txt.Length >= 2)
                            {
                                if (sb.Length > 0) sb.Append(" ");
                                sb.Append(txt);
                                count++;
                            }
                        }
                    }
                    return sb.Length < 240;
                }, IntPtr.Zero);
            }
            catch { }
            return sb.ToString();
        }

        private static bool IsExcludedFromTitleScan(AppItemConfig cfg)
        {
            if (cfg == null) return true;
            if (AppStatusRegistry.IsChromiumBrowserApp(cfg)) return true;
            if (WindowRoleClassifier.IsChatProcess(cfg.ProcessName)) return true;
            AppStatusKind kind = AppStatusHelper.DetectKind(cfg);
            if (kind == AppStatusKind.Antigravity || kind == AppStatusKind.Gemini || kind == AppStatusKind.AiAssistant)
                return true;

            string pn = (cfg.ProcessName ?? string.Empty).Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                pn = pn.Substring(0, pn.Length - 4);
            return ExcludedTitleScanProcesses.Contains(pn);
        }

        private static string FindKeyword(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text) || keywords == null) return null;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (text.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return keywords[i];
            }
            return null;
        }

        private static string TrimSummary(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return L.T("toast.app_error_fallback");
            string s = raw.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0)
                s = s.Replace("  ", " ");
            if (s.Length > 96) s = s.Substring(0, 96) + "…";
            return s;
        }

        private void TryEmit(string appId, string appName, string summary)
        {
            DockConfig cfg = _getConfig != null ? _getConfig() : null;
            if (cfg != null && cfg.DoNotDisturb) return;

            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                DateTime last;
                if (_lastEmitByAppUtc.TryGetValue(appId, out last) && (nowUtc - last).TotalSeconds < ThrottleSeconds)
                    return;
                _lastEmitByAppUtc[appId] = nowUtc;
            }

            AppErrorToastEventArgs args = new AppErrorToastEventArgs();
            args.AppId = appId;
            args.AppName = appName;
            args.Summary = string.IsNullOrEmpty(summary) ? L.T("toast.app_error_fallback") : summary;
            Action<AppErrorToastEventArgs> h = AppErrorDetected;
            if (h != null) h(args);
        }

        public void Dispose()
        {
            _disposed = true;
            if (_timer != null)
            {
                try { _timer.Dispose(); } catch { }
                _timer = null;
            }
        }
    }
}
