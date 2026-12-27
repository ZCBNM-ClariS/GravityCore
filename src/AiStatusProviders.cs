// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Text;

namespace WindowDockHub
{
    public interface IAppStatusProvider
    {
        string ProviderId { get; }
        AppStatusKind Kind { get; }
        bool Matches(AppItemConfig cfg, AiStatusRuleConfig rule);
        string BuildWebViewProbeScript(AiStatusRuleConfig rule);
    }

    public sealed class RuleBasedAiStatusProvider : IAppStatusProvider
    {
        private readonly string _providerId;
        private readonly AppStatusKind _kind;

        public RuleBasedAiStatusProvider(string providerId, AppStatusKind kind)
        {
            _providerId = providerId ?? "generic";
            _kind = kind;
        }

        public string ProviderId
        {
            get { return _providerId; }
        }

        public AppStatusKind Kind
        {
            get { return _kind; }
        }

        public bool Matches(AppItemConfig cfg, AiStatusRuleConfig rule)
        {
            if (cfg == null) return false;
            if (rule != null && !rule.Enabled) return false;

            if (rule != null && !string.IsNullOrEmpty(cfg.StatusRuleId) &&
                string.Equals(cfg.StatusRuleId, rule.Id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (rule == null || string.IsNullOrEmpty(rule.Keywords)) return false;

            string hay = ((cfg.Id ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty) + " " +
                          (cfg.ProcessName ?? string.Empty) + " " +
                          (cfg.LaunchPath ?? string.Empty) + " " +
                          (cfg.WebUrl ?? string.Empty)).ToLowerInvariant();

            string[] parts = rule.Keywords.Split(new char[] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string kw = parts[i].Trim().ToLowerInvariant();
                if (kw.Length > 0 && hay.IndexOf(kw, StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        public string BuildWebViewProbeScript(AiStatusRuleConfig rule)
        {
            if (rule == null) return string.Empty;
            if (string.Equals(rule.Kind, "gemini", StringComparison.OrdinalIgnoreCase))
            {
                return AppStatusRegistry.BuildGenericWebViewAiScript(
                    "gemini.google.com,accounts.google.com",
                    rule.WorkingSelectors,
                    rule.WaitingSelectors);
            }
            return AppStatusRegistry.BuildGenericWebViewAiScript(
                rule.HostFilters ?? string.Empty,
                rule.WorkingSelectors,
                rule.WaitingSelectors);
        }
    }

    public static class AppStatusRegistry
    {
        private static readonly object _lock = new object();
        private static List<AiStatusRuleConfig> _rules = new List<AiStatusRuleConfig>();
        private static readonly List<IAppStatusProvider> _providers = new List<IAppStatusProvider>();

        static AppStatusRegistry()
        {
            _providers.Add(new RuleBasedAiStatusProvider("antigravity", AppStatusKind.Antigravity));
            _providers.Add(new RuleBasedAiStatusProvider("gemini", AppStatusKind.Gemini));
            _providers.Add(new RuleBasedAiStatusProvider("flclash", AppStatusKind.FlClash));
            _providers.Add(new RuleBasedAiStatusProvider("ai-assistant", AppStatusKind.AiAssistant));
            _rules = CreateDefaultRules();
        }

        public static List<AiStatusRuleConfig> CreateDefaultRules()
        {
            List<AiStatusRuleConfig> list = new List<AiStatusRuleConfig>();

            AiStatusRuleConfig agy = new AiStatusRuleConfig();
            agy.Id = "antigravity";
            agy.Name = "Antigravity (反重力)";
            agy.Kind = "antigravity";
            agy.Keywords = "antigravity,反重力";
            agy.HostFilters = "";
            agy.StatusJsonPath = ""; // Empty uses default AppPaths.AntigravityStatusFile
            agy.Enabled = true;
            list.Add(agy);

            AiStatusRuleConfig gemini = new AiStatusRuleConfig();
            gemini.Id = "gemini";
            gemini.Name = "Google Gemini";
            gemini.Kind = "gemini";
            gemini.Keywords = "gemini,gemini.google.com";
            gemini.HostFilters = "gemini.google.com,accounts.google.com";
            gemini.WorkingSelectors = "button[aria-label*=\"Stop\"],button[aria-label*=\"停止\"],.stop-icon,[data-test-id*=\"stop\"],model-response[aria-busy=\"true\"],mat-progress-spinner";
            gemini.WaitingSelectors = "[role=\"dialog\"],[aria-modal=\"true\"],mat-dialog-container";
            gemini.Enabled = true;
            list.Add(gemini);

            AiStatusRuleConfig chatgpt = new AiStatusRuleConfig();
            chatgpt.Id = "chatgpt";
            chatgpt.Name = "ChatGPT / OpenAI";
            chatgpt.Kind = "ai";
            chatgpt.Keywords = "chatgpt,openai,chatgpt.com,chat.openai.com";
            chatgpt.HostFilters = "chatgpt.com,chat.openai.com,auth.openai.com";
            chatgpt.WorkingSelectors = "button[data-testid=\"stop-button\"],button[aria-label*=\"Stop generating\"],button[aria-label*=\"Stop streaming\"],button[aria-label*=\"停止\"],.result-streaming";
            chatgpt.WaitingSelectors = "[role=\"dialog\"],[aria-modal=\"true\"]";
            chatgpt.Enabled = true;
            list.Add(chatgpt);

            AiStatusRuleConfig claude = new AiStatusRuleConfig();
            claude.Id = "claude";
            claude.Name = "Claude";
            claude.Kind = "ai";
            claude.Keywords = "claude,claude.ai,anthropic";
            claude.HostFilters = "claude.ai,console.anthropic.com";
            claude.WorkingSelectors = "button[aria-label*=\"Stop Response\"],button[aria-label*=\"Stop\"],button[aria-label*=\"停止\"],[data-is-streaming=\"true\"]";
            claude.WaitingSelectors = "[role=\"dialog\"],[aria-modal=\"true\"]";
            claude.Enabled = true;
            list.Add(claude);

            AiStatusRuleConfig deepseek = new AiStatusRuleConfig();
            deepseek.Id = "deepseek";
            deepseek.Name = "DeepSeek";
            deepseek.Kind = "ai";
            deepseek.Keywords = "deepseek,chat.deepseek.com";
            deepseek.HostFilters = "chat.deepseek.com,deepseek.com";
            deepseek.WorkingSelectors = "[aria-label*=\"Stop\"],[aria-label*=\"停止\"],.ds-loading,.ds-icon-button--disabled";
            deepseek.WaitingSelectors = "[role=\"dialog\"],[aria-modal=\"true\"]";
            deepseek.Enabled = true;
            list.Add(deepseek);

            AiStatusRuleConfig kimi = new AiStatusRuleConfig();
            kimi.Id = "kimi";
            kimi.Name = "Kimi / Moonshot";
            kimi.Kind = "ai";
            kimi.Keywords = "kimi,moonshot,kimi.moonshot.cn";
            kimi.HostFilters = "kimi.moonshot.cn,kimi.com";
            kimi.WorkingSelectors = "[aria-label*=\"停止\"],[aria-label*=\"Stop\"],.stop-generating";
            kimi.WaitingSelectors = "[role=\"dialog\"],[aria-modal=\"true\"]";
            kimi.Enabled = true;
            list.Add(kimi);

            AiStatusRuleConfig flclash = new AiStatusRuleConfig();
            flclash.Id = "flclash";
            flclash.Name = "FlClash / Clash / Mihomo";
            flclash.Kind = "flclash";
            flclash.Keywords = "flclash,clash,mihomo";
            flclash.Enabled = true;
            list.Add(flclash);

            return list;
        }

        public static void LoadRules(List<AiStatusRuleConfig> rules)
        {
            lock (_lock)
            {
                if (rules == null || rules.Count == 0)
                {
                    _rules = CreateDefaultRules();
                }
                else
                {
                    _rules = new List<AiStatusRuleConfig>(rules);
                }
            }
        }

        public static List<AiStatusRuleConfig> GetRulesSnapshot()
        {
            lock (_lock)
            {
                return new List<AiStatusRuleConfig>(_rules);
            }
        }

        public static void RegisterProvider(IAppStatusProvider provider)
        {
            if (provider == null) return;
            lock (_lock)
            {
                _providers.Insert(0, provider);
            }
        }

        public static AiStatusRuleConfig MatchRule(AppItemConfig cfg)
        {
            if (cfg == null) return null;
            if (string.Equals(cfg.StatusRuleId, "none", StringComparison.OrdinalIgnoreCase))
                return null;

            List<AiStatusRuleConfig> snap = GetRulesSnapshot();

            // 1. Explicit rule ID binding takes priority
            if (!string.IsNullOrEmpty(cfg.StatusRuleId) && !string.Equals(cfg.StatusRuleId, "auto", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < snap.Count; i++)
                {
                    if (snap[i] != null && snap[i].Enabled &&
                        string.Equals(snap[i].Id, cfg.StatusRuleId, StringComparison.OrdinalIgnoreCase))
                        return snap[i];
                }
            }

            // 2. Keyword match
            string hay = ((cfg.Id ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty) + " " +
                          (cfg.ProcessName ?? string.Empty) + " " +
                          (cfg.LaunchPath ?? string.Empty) + " " +
                          (cfg.WebUrl ?? string.Empty)).ToLowerInvariant();

            for (int i = 0; i < snap.Count; i++)
            {
                AiStatusRuleConfig r = snap[i];
                if (r == null || !r.Enabled || string.IsNullOrEmpty(r.Keywords)) continue;
                string[] parts = r.Keywords.Split(new char[] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int j = 0; j < parts.Length; j++)
                {
                    string kw = parts[j].Trim().ToLowerInvariant();
                    if (kw.Length > 0 && hay.IndexOf(kw, StringComparison.Ordinal) >= 0)
                        return r;
                }
            }
            return null;
        }

        public static AppStatusKind DetectKind(AppItemConfig cfg)
        {
            if (cfg == null) return AppStatusKind.Generic;
            AiStatusRuleConfig rule = MatchRule(cfg);
            if (rule == null) return AppStatusKind.Generic;
            string k = (rule.Kind ?? string.Empty).ToLowerInvariant();
            if (k == "antigravity") return AppStatusKind.Antigravity;
            if (k == "gemini") return AppStatusKind.Gemini;
            if (k == "flclash") return AppStatusKind.FlClash;
            if (k == "ai") return AppStatusKind.AiAssistant;
            return AppStatusKind.Generic;
        }

        public static bool IsAiKind(AppStatusKind kind)
        {
            return kind == AppStatusKind.Antigravity ||
                   kind == AppStatusKind.Gemini ||
                   kind == AppStatusKind.AiAssistant;
        }

        public static string BuildWebViewScriptForApp(AppItemConfig cfg)
        {
            AiStatusRuleConfig rule = MatchRule(cfg);
            if (rule == null) return string.Empty;
            if (string.Equals(rule.Kind, "flclash", StringComparison.OrdinalIgnoreCase)) return string.Empty;
            return BuildGenericWebViewAiScript(
                rule.HostFilters ?? string.Empty,
                rule.WorkingSelectors ?? string.Empty,
                rule.WaitingSelectors ?? string.Empty);
        }

        public static bool IsChromiumBrowserApp(AppItemConfig cfg)
        {
            if (cfg == null || cfg.IsWebView) return false;
            string hay = ((cfg.ProcessName ?? string.Empty) + " " +
                          (cfg.LaunchPath ?? string.Empty) + " " +
                          (cfg.Name ?? string.Empty)).ToLowerInvariant();
            return hay.IndexOf("chrome") >= 0 ||
                   hay.IndexOf("msedge") >= 0 ||
                   hay.IndexOf("brave") >= 0 ||
                   hay.IndexOf("chromium") >= 0 ||
                   hay.IndexOf("vivaldi") >= 0 ||
                   hay.IndexOf("arc") >= 0 ||
                   hay.IndexOf("opera") >= 0;
        }

        private static string JsEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "").Replace("\n", " ");
        }

        public static string BuildGenericWebViewAiScript(string hostFilters, string workingSelectors, string waitingSelectors)
        {
            string workSel = string.IsNullOrEmpty(workingSelectors)
                ? "button[aria-label*=\"Stop\"],button[aria-label*=\"停止\"],[data-testid=\"stop-button\"],[data-is-streaming=\"true\"],model-response[aria-busy=\"true\"]"
                : workingSelectors;
            string waitSel = string.IsNullOrEmpty(waitingSelectors)
                ? "[role=\"dialog\"],[aria-modal=\"true\"],mat-dialog-container"
                : waitingSelectors;

            StringBuilder sb = new StringBuilder();
            sb.Append("(function() {\n");
            sb.Append("  'use strict';\n");
            sb.Append("  if (window.__gcStatusMonitorInstalled) return;\n");
            sb.Append("  window.__gcStatusMonitorInstalled = true;\n");
            sb.Append("  var HOST_FILTER = '").Append(JsEscape(hostFilters ?? string.Empty)).Append("';\n");
            sb.Append("  var WORK_SEL = '").Append(JsEscape(workSel)).Append("';\n");
            sb.Append("  var WAIT_SEL = '").Append(JsEscape(waitSel)).Append("';\n");
            sb.Append("  var lastState = 'idle';\n");
            sb.Append("  var checkTimer = null;\n");
            sb.Append("  function hostMatches() {\n");
            sb.Append("    if (!HOST_FILTER) return true;\n");
            sb.Append("    var h = (location && location.hostname ? location.hostname : '').toLowerCase();\n");
            sb.Append("    var arr = HOST_FILTER.split(',');\n");
            sb.Append("    for (var i = 0; i < arr.length; i++) {\n");
            sb.Append("      var f = arr[i].trim().toLowerCase();\n");
            sb.Append("      if (f && (h === f || h.indexOf('.' + f) === h.length - f.length - 1)) return true;\n");
            sb.Append("    }\n");
            sb.Append("    return false;\n");
            sb.Append("  }\n");
            sb.Append("  function isVisible(el) {\n");
            sb.Append("    if (!el || el.nodeType !== 1) return false;\n");
            sb.Append("    var r = el.getBoundingClientRect ? el.getBoundingClientRect() : null;\n");
            sb.Append("    if (!r || r.width < 2 || r.height < 2) return false;\n");
            sb.Append("    try { var cs = window.getComputedStyle(el); if (cs && (cs.display === 'none' || cs.visibility === 'hidden' || parseFloat(cs.opacity) === 0)) return false; } catch (e) {}\n");
            sb.Append("    return true;\n");
            sb.Append("  }\n");
            sb.Append("  function postStatus(st) {\n");
            sb.Append("    try { if (window.chrome && window.chrome.webview && window.chrome.webview.postMessage) window.chrome.webview.postMessage(JSON.stringify({ type: 'gc_status', status: st })); } catch (e) {}\n");
            sb.Append("  }\n");
            sb.Append("  function detectWaiting() {\n");
            sb.Append("    try {\n");
            sb.Append("      var h = (location && location.hostname ? location.hostname : '').toLowerCase();\n");
            sb.Append("      if (h.indexOf('accounts.google.') >= 0 || h.indexOf('auth.openai.') >= 0 || h.indexOf('login.') >= 0) return true;\n");
            sb.Append("      var ds = document.querySelectorAll(WAIT_SEL);\n");
            sb.Append("      for (var i = 0; i < ds.length; i++) {\n");
            sb.Append("        if (!isVisible(ds[i])) continue;\n");
            sb.Append("        var txt = (ds[i].innerText || ds[i].textContent || '').toLowerCase();\n");
            sb.Append("        if (txt.indexOf('confirm') >= 0 || txt.indexOf('allow') >= 0 || txt.indexOf('sign in') >= 0 || txt.indexOf('login') >= 0 || txt.indexOf('确认') >= 0 || txt.indexOf('允许') >= 0 || txt.indexOf('登录') >= 0 || txt.indexOf('权限') >= 0) return true;\n");
            sb.Append("      }\n");
            sb.Append("    } catch (e) {}\n");
            sb.Append("    return false;\n");
            sb.Append("  }\n");
            sb.Append("  function detectWorking() {\n");
            sb.Append("    try {\n");
            sb.Append("      var ws = document.querySelectorAll(WORK_SEL);\n");
            sb.Append("      for (var i = 0; i < ws.length; i++) { if (isVisible(ws[i])) return true; }\n");
            sb.Append("    } catch (e) {}\n");
            sb.Append("    return false;\n");
            sb.Append("  }\n");
            sb.Append("  function evaluate() {\n");
            sb.Append("    if (!hostMatches()) return;\n");
            sb.Append("    var next = 'idle';\n");
            sb.Append("    if (detectWaiting()) next = 'waiting';\n");
            sb.Append("    else if (detectWorking()) next = 'working';\n");
            sb.Append("    if (next !== lastState) {\n");
            sb.Append("      if (lastState === 'working' && next === 'idle') { lastState = 'idle'; postStatus('done'); }\n");
            sb.Append("      else { lastState = next; postStatus(next); }\n");
            sb.Append("    }\n");
            sb.Append("  }\n");
            sb.Append("  function schedule() { if (checkTimer) return; checkTimer = setTimeout(function() { checkTimer = null; evaluate(); }, 220); }\n");
            sb.Append("  function boot() {\n");
            sb.Append("    evaluate();\n");
            sb.Append("    try { var mo = new MutationObserver(schedule); mo.observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['aria-busy', 'aria-label', 'data-is-streaming'] }); } catch (e) {}\n");
            sb.Append("    setInterval(evaluate, 1100);\n");
            sb.Append("  }\n");
            sb.Append("  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot, { once: true }); else boot();\n");
            sb.Append("})();");
            return sb.ToString();
        }
    }
}
