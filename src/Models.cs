// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WindowDockHub
{
    public enum WindowRole
    {
        Auto = 0,
        App = 1,
        Chat = 2
    }

    public static class WindowRoleHelper
    {
        public static string Normalize(string raw)
        {
            if (string.Equals(raw, "App", StringComparison.OrdinalIgnoreCase)) return "App";
            if (string.Equals(raw, "Chat", StringComparison.OrdinalIgnoreCase)) return "Chat";
            return "Auto";
        }

        public static WindowRole Parse(string raw)
        {
            if (string.Equals(raw, "App", StringComparison.OrdinalIgnoreCase)) return WindowRole.App;
            if (string.Equals(raw, "Chat", StringComparison.OrdinalIgnoreCase)) return WindowRole.Chat;
            return WindowRole.Auto;
        }

        public static string ToValue(WindowRole role)
        {
            if (role == WindowRole.App) return "App";
            if (role == WindowRole.Chat) return "Chat";
            return "Auto";
        }
    }

    public static class WindowRoleClassifier
    {
        private static readonly string[] ChatProcesses = new string[]
        {
            "WeChat", "Weixin", "QQ", "TIM", "Telegram", "DingTalk",
            "Feishu", "Lark", "Discord", "Slack", "WeCom", "WXWork",
            "Line", "WhatsApp"
        };

        private static readonly string[] MainBrandTitles = new string[]
        {
            "微信", "WeChat", "Weixin", "QQ", "TIM", "Telegram", "Telegram Desktop",
            "钉钉", "DingTalk", "飞书", "Feishu", "Lark", "企业微信", "WeCom",
            "Discord", "Slack", "WhatsApp", "LINE"
        };

        private static readonly string[] MainWorkspaceSuffixes = new string[]
        {
            " - Discord", " - Slack", " - 飞书", " - Feishu", " - Lark",
            " - 钉钉", " - DingTalk", " - 企业微信", " - WeCom", " - Telegram"
        };

        private static readonly string[] KnownMainClasses = new string[]
        {
            "WeChatMainWndForPC", "WeixinMainWndForPC", "mmui::MainWindow",
            "StandardFrame_DingTalk", "DingTalkMainFrame"
        };

        private static readonly string[] KnownChatClasses = new string[]
        {
            "ChatWnd", "WeChatChatWndForPC", "ChatMsgWnd", "mmui::ChatSingleWindow"
        };

        private static readonly Regex PrefixBadgeRegex = new Regex(@"^\s*(\[\d+[^\]]*\]|\(\d+\)|（\d+）)\s*", RegexOptions.Compiled);
        private static readonly Regex SuffixCountRegex = new Regex(@"\s*[\(（]\d+[\)）]\s*$", RegexOptions.Compiled);

        public static bool IsChatProcess(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            string pn = processName.Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                pn = pn.Substring(0, pn.Length - 4);
            for (int i = 0; i < ChatProcesses.Length; i++)
            {
                if (string.Equals(pn, ChatProcesses[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool IsKnownMainWindowClass(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            string cls = className.Trim();
            for (int i = 0; i < KnownMainClasses.Length; i++)
            {
                if (string.Equals(cls, KnownMainClasses[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool IsMainBrandTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            string t = NormalizeChatTitle(title);
            if (string.IsNullOrEmpty(t)) return false;
            for (int i = 0; i < MainBrandTitles.Length; i++)
            {
                if (string.Equals(t, MainBrandTitles[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            for (int i = 0; i < MainWorkspaceSuffixes.Length; i++)
            {
                if (t.EndsWith(MainWorkspaceSuffixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool IsGenericAppName(string name, string processName)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string n = name.Trim();
            if (string.IsNullOrEmpty(n)) return true;
            if (!string.IsNullOrEmpty(processName))
            {
                string pn = processName.Trim();
                if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    pn = pn.Substring(0, pn.Length - 4);
                if (string.Equals(n, pn, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return IsMainBrandTitle(n);
        }

        public static string TrimDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw.Trim();
            if (s.Length > 28) s = s.Substring(0, 28) + "…";
            return s;
        }

        public static bool IsKnownChatWindowClass(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            string cls = className.Trim();
            for (int i = 0; i < KnownChatClasses.Length; i++)
            {
                if (string.Equals(cls, KnownChatClasses[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (cls.IndexOf("ChatWnd", StringComparison.OrdinalIgnoreCase) >= 0 ||
                cls.IndexOf("ChatSingle", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        public static bool IsMainWindow(string processName, string title, string className)
        {
            if (IsKnownMainWindowClass(className)) return true;
            if (IsMainBrandTitle(title)) return true;
            return false;
        }

        public static string NormalizeChatTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return string.Empty;
            string s = title.Trim();
            for (int i = 0; i < 3; i++)
            {
                string next = PrefixBadgeRegex.Replace(s, string.Empty).Trim();
                next = SuffixCountRegex.Replace(next, string.Empty).Trim();
                if (next == s) break;
                s = next;
            }
            return s;
        }

        public static WindowRole ClassifyWindow(string processName, string title, string className, bool collectorEnabled, bool hasSiblingMainWindow)
        {
            if (collectorEnabled) return WindowRole.Chat;
            if (!IsChatProcess(processName)) return WindowRole.App;
            if (IsMainWindow(processName, title, className)) return WindowRole.App;
            if (IsKnownChatWindowClass(className)) return WindowRole.Chat;
            if (!string.IsNullOrEmpty((title ?? string.Empty).Trim())) return WindowRole.Chat;
            return WindowRole.App;
        }

        public static int ScoreChatWindowMatch(AppItemConfig cfg, WindowInfo w)
        {
            if (cfg == null || w == null) return 0;
            if (!string.IsNullOrEmpty(cfg.ProcessName) &&
                !string.Equals(w.ProcessName, cfg.ProcessName, StringComparison.OrdinalIgnoreCase))
                return 0;

            if (IsMainWindow(w.ProcessName, w.Title, w.ClassName)) return 0;

            if (!string.IsNullOrEmpty(cfg.BoundClassName) &&
                IsKnownChatWindowClass(cfg.BoundClassName) &&
                !string.IsNullOrEmpty(w.ClassName) &&
                !string.Equals(w.ClassName, cfg.BoundClassName, StringComparison.OrdinalIgnoreCase) &&
                !IsKnownChatWindowClass(w.ClassName))
                return 0;

            string targetTitle = !string.IsNullOrEmpty(cfg.BoundTitle) ? cfg.BoundTitle : cfg.Name;
            string wTitle = (w.Title ?? string.Empty).Trim();
            string tTitle = (targetTitle ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(tTitle) || string.IsNullOrEmpty(wTitle)) return 0;

            int score = 0;
            if (string.Equals(wTitle, tTitle, StringComparison.OrdinalIgnoreCase))
            {
                score = 100;
            }
            else
            {
                string normW = NormalizeChatTitle(wTitle);
                string normT = NormalizeChatTitle(tTitle);
                if (!string.IsNullOrEmpty(normW) && !string.IsNullOrEmpty(normT))
                {
                    if (string.Equals(normW, normT, StringComparison.OrdinalIgnoreCase))
                    {
                        score = 85;
                    }
                    else if (normT.Length >= 2 &&
                             (wTitle.IndexOf(normT, StringComparison.OrdinalIgnoreCase) >= 0 ||
                              normW.IndexOf(normT, StringComparison.OrdinalIgnoreCase) >= 0 ||
                              (normW.Length >= 2 && normT.IndexOf(normW, StringComparison.OrdinalIgnoreCase) >= 0)))
                    {
                        score = 65;
                    }
                }
            }

            if (score == 0) return 0;

            if (!string.IsNullOrEmpty(cfg.BoundClassName) &&
                string.Equals(w.ClassName, cfg.BoundClassName, StringComparison.OrdinalIgnoreCase))
                score += 15;
            if (w.IsVisible) score += 5;
            return score;
        }
    }

    public enum AppWorkStatus
    {
        Idle,
        Working,
        Waiting,
        Done,
        Proxy,
        Tun,
        ProxyOff,
        Error
    }

    public enum AppStatusKind
    {
        Generic,
        Antigravity,
        Gemini,
        FlClash,
        AiAssistant
    }

    public enum AppBadgeSlot
    {
        None,
        TopRightPersistent,
        BottomRightTransient
    }

    public static class AppStatusHelper
    {
        public static AppStatusKind DetectKind(AppItemConfig cfg)
        {
            return AppStatusRegistry.DetectKind(cfg);
        }

        public static AppBadgeSlot GetBadgeSlot(AppWorkStatus status)
        {
            switch (status)
            {
                case AppWorkStatus.Proxy:
                case AppWorkStatus.Tun:
                case AppWorkStatus.ProxyOff:
                case AppWorkStatus.Error:
                    return AppBadgeSlot.TopRightPersistent;
                case AppWorkStatus.Working:
                case AppWorkStatus.Waiting:
                case AppWorkStatus.Done:
                    return AppBadgeSlot.BottomRightTransient;
                default:
                    return AppBadgeSlot.None;
            }
        }

        public static bool IsPersistentStatus(AppWorkStatus status)
        {
            return GetBadgeSlot(status) == AppBadgeSlot.TopRightPersistent;
        }

        public static bool IsTransientStatus(AppWorkStatus status)
        {
            return GetBadgeSlot(status) == AppBadgeSlot.BottomRightTransient;
        }

        public static string GetLabel(AppWorkStatus status)
        {
            switch (status)
            {
                case AppWorkStatus.Working: return L.T("status.working");
                case AppWorkStatus.Waiting: return L.T("status.waiting");
                case AppWorkStatus.Done: return L.T("status.done");
                case AppWorkStatus.Proxy: return L.T("status.proxy");
                case AppWorkStatus.Tun: return L.T("status.tun");
                case AppWorkStatus.ProxyOff: return L.T("status.proxy_off");
                case AppWorkStatus.Error: return L.T("status.error");
                default: return string.Empty;
            }
        }
    }

    [DataContract]
    public class AiStatusRuleConfig
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Keywords { get; set; }

        [DataMember]
        public string Kind { get; set; }

        [DataMember]
        public string HostFilters { get; set; }

        [DataMember]
        public string StatusJsonPath { get; set; }

        [DataMember]
        public string WorkingSelectors { get; set; }

        [DataMember]
        public string WaitingSelectors { get; set; }

        [DataMember]
        public string DoneSelectors { get; set; }

        [DataMember]
        public bool Enabled { get; set; }

        public AiStatusRuleConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = string.Empty;
            Keywords = string.Empty;
            Kind = "ai";
            HostFilters = string.Empty;
            StatusJsonPath = string.Empty;
            WorkingSelectors = string.Empty;
            WaitingSelectors = string.Empty;
            DoneSelectors = string.Empty;
            Enabled = true;
        }
    }

    [DataContract]
    public class HotkeyBindingConfig
    {
        [DataMember]
        public string ActionId { get; set; }

        [DataMember]
        public string Modifiers { get; set; }

        [DataMember]
        public string KeyName { get; set; }

        public HotkeyBindingConfig()
        {
            ActionId = string.Empty;
            Modifiers = "Alt";
            KeyName = string.Empty;
        }

        public HotkeyBindingConfig(string actionId, string modifiers, string keyName)
        {
            ActionId = actionId;
            Modifiers = modifiers;
            KeyName = keyName;
        }

        public string DisplayText
        {
            get
            {
                if (string.IsNullOrEmpty(KeyName)) return "-";
                if (string.IsNullOrEmpty(Modifiers)) return KeyName;
                return Modifiers + " + " + KeyName;
            }
        }
    }

    [DataContract]
    public class SplitPresetConfig
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string LeftAppId { get; set; }

        [DataMember]
        public string RightAppId { get; set; }

        [DataMember]
        public double SplitRatio { get; set; }

        public SplitPresetConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = string.Empty;
            LeftAppId = string.Empty;
            RightAppId = string.Empty;
            SplitRatio = 0.5;
        }
    }

    [DataContract]
    public class ChatMailAuthConfig
    {
        [DataMember]
        public string PresetProvider { get; set; }

        [DataMember]
        public string SenderEmail { get; set; }

        [DataMember]
        public string EncryptedPasswordBase64 { get; set; }

        [DataMember]
        public string SmtpHost { get; set; }

        [DataMember]
        public int SmtpPort { get; set; }

        [DataMember]
        public bool EnableSsl { get; set; }

        [DataMember]
        public List<string> AddressBook { get; set; }

        public ChatMailAuthConfig()
        {
            PresetProvider = "gmail";
            SenderEmail = string.Empty;
            EncryptedPasswordBase64 = string.Empty;
            SmtpHost = "smtp.gmail.com";
            SmtpPort = 587;
            EnableSsl = true;
            AddressBook = new List<string>();
        }
    }

    [DataContract]
    public class ChatScheduleSlotConfig
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string StartTime { get; set; }

        [DataMember]
        public string EndTime { get; set; }

        [DataMember]
        public bool SilentMode { get; set; }

        [DataMember]
        public bool Enabled { get; set; }

        public ChatScheduleSlotConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            StartTime = "09:00";
            EndTime = "12:00";
            SilentMode = false;
            Enabled = true;
        }
    }

    [DataContract]
    public class WeChatDecryptAccountConfig
    {
        [DataMember]
        public string AccountId { get; set; }

        [DataMember]
        public string DisplayName { get; set; }

        [DataMember]
        public string DbDir { get; set; }

        [DataMember]
        public string WeChatBaseDir { get; set; }

        [DataMember]
        public int Port { get; set; }

        [DataMember]
        public string BaseUrl { get; set; }

        [DataMember]
        public bool AutoStart { get; set; }

        public WeChatDecryptAccountConfig()
        {
            AccountId = string.Empty;
            DisplayName = string.Empty;
            DbDir = string.Empty;
            WeChatBaseDir = string.Empty;
            Port = 5678;
            BaseUrl = "http://127.0.0.1:5678";
            AutoStart = true;
        }
    }

    [DataContract]
    public class ChatCollectorAppConfig
    {
        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string WeChatDecryptAccountId { get; set; }

        [DataMember]
        public string WeChatDecryptBaseUrl { get; set; }

        [DataMember]
        public string WeChatDecryptTargetTalker { get; set; }

        [DataMember]
        public string WeChatDecryptTargetGroupName { get; set; }

        [DataMember]
        public List<ChatScheduleSlotConfig> Schedules { get; set; }

        [DataMember]
        public string RecipientEmail { get; set; }

        [DataMember]
        public string ArchiveDirectory { get; set; }

        [DataMember]
        public int RetentionDays { get; set; }

        [DataMember]
        public bool EnableNewMessageToast { get; set; }

        public ChatCollectorAppConfig()
        {
            Enabled = false;
            WeChatDecryptAccountId = string.Empty;
            WeChatDecryptBaseUrl = string.Empty;
            WeChatDecryptTargetTalker = string.Empty;
            WeChatDecryptTargetGroupName = string.Empty;
            Schedules = new List<ChatScheduleSlotConfig>();
            RecipientEmail = string.Empty;
            ArchiveDirectory = string.Empty;
            RetentionDays = 15;
            EnableNewMessageToast = true;
        }
    }

    [DataContract]
    public class AppItemConfig
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string LaunchPath { get; set; }

        [DataMember]
        public string LaunchArgs { get; set; }

        [DataMember]
        public bool AutoLaunch { get; set; }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string AccentHex { get; set; }

        [DataMember]
        public string Kind { get; set; }

        [DataMember]
        public string WebUrl { get; set; }

        [DataMember]
        public bool EnableWidescreenPatch { get; set; }

        [DataMember]
        public string StatusRuleId { get; set; }

        [DataMember]
        public bool IsMuted { get; set; }

        [DataMember]
        public bool IsDetached { get; set; }

        [DataMember]
        public bool ExcludeFromHibernation { get; set; }

        [DataMember]
        public bool IsHiddenFromSidebar { get; set; }

        [DataMember]
        public bool IsManualWindowBind { get; set; }

        [DataMember]
        public string WindowRole { get; set; }

        [DataMember]
        public string BoundTitle { get; set; }

        [DataMember]
        public string BoundClassName { get; set; }

        [DataMember]
        public ChatCollectorAppConfig ChatCollector { get; set; }

        public bool IsWebView
        {
            get { return string.Equals(Kind, "webview", StringComparison.OrdinalIgnoreCase); }
        }

        [IgnoreDataMember]
        public bool IsEphemeralSplit { get; set; }

        [IgnoreDataMember]
        public bool EphemeralCloseOnExit { get; set; }

        [IgnoreDataMember]
        public IntPtr EphemeralTargetHwnd { get; set; }

        public bool ShouldApplyGeminiWidescreen()
        {
            // v1.1.0: Gemini widescreen patch disabled by design
            return false;
        }

        public AppItemConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = string.Empty;
            ProcessName = string.Empty;
            LaunchPath = string.Empty;
            LaunchArgs = string.Empty;
            AutoLaunch = false;
            Enabled = true;
            AccentHex = "#4C8BF5";
            Kind = "native";
            WebUrl = string.Empty;
            EnableWidescreenPatch = false;
            StatusRuleId = "auto";
            IsMuted = false;
            IsDetached = false;
            ExcludeFromHibernation = false;
            IsHiddenFromSidebar = false;
            IsManualWindowBind = false;
            WindowRole = "Auto";
            BoundTitle = string.Empty;
            BoundClassName = string.Empty;
            ChatCollector = new ChatCollectorAppConfig();
        }
    }

    [DataContract]
    public class DockConfig
    {
        [DataMember]
        public List<AppItemConfig> Apps { get; set; }

        [DataMember]
        public string LastActiveAppId { get; set; }

        [DataMember]
        public int SidebarWidth { get; set; }

        [DataMember]
        public bool IsCollapsed { get; set; }

        [DataMember]
        public bool StartWithWindows { get; set; }

        [DataMember]
        public string QuickToggleKey { get; set; }

        [DataMember]
        public string SplitScreenKey { get; set; }

        [DataMember]
        public string ThemeMode { get; set; }

        [DataMember]
        public bool RailExpanded { get; set; }

        [DataMember]
        public bool AutoAttachOnStartup { get; set; }

        [DataMember]
        public bool AutoAttachDefaultMigratedV119 { get; set; }

        [DataMember]
        public string LastSplitOrientation { get; set; }

        [DataMember]
        public bool ConsolidateTrayIcons { get; set; }

        [DataMember]
        public bool TrayConsolidateInitialized { get; set; }

        [DataMember]
        public bool HasSavedNormalRect { get; set; }

        [DataMember]
        public int HostLeft { get; set; }

        [DataMember]
        public int HostTop { get; set; }

        [DataMember]
        public int HostWidth { get; set; }

        [DataMember]
        public int HostHeight { get; set; }

        [DataMember]
        public bool HostMaximized { get; set; }

        [DataMember]
        public int SavedNormalLeft { get; set; }

        [DataMember]
        public int SavedNormalTop { get; set; }

        [DataMember]
        public int SavedNormalWidth { get; set; }

        [DataMember]
        public int SavedNormalHeight { get; set; }

        [DataMember]
        public bool GeminiWidescreenEnabled { get; set; }

        [DataMember]
        public int GeminiWidescreenWidthPercent { get; set; }

        [DataMember]
        public int GeminiWidescreenMaxWidthPx { get; set; }

        [DataMember]
        public bool GeminiWidescreenInitialized { get; set; }

        // v1.1.0 additions
        [DataMember]
        public string Language { get; set; }

        [DataMember]
        public bool EnableBackdropBlur { get; set; }

        [DataMember]
        public bool BackdropBlurInitialized { get; set; }

        [DataMember]
        public bool LowOverheadMode { get; set; }

        [DataMember]
        public string SidebarDockSide { get; set; }

        [DataMember]
        public bool StartMinimizedToTray { get; set; }

        [DataMember]
        public bool DoNotDisturb { get; set; }

        [DataMember]
        public double SplitRatio { get; set; }

        [DataMember]
        public bool LastSplitEnabled { get; set; }

        [DataMember]
        public string LastSplitLeftAppId { get; set; }

        [DataMember]
        public string LastSplitRightAppId { get; set; }

        [DataMember]
        public List<SplitPresetConfig> SplitPresets { get; set; }

        [DataMember]
        public bool AutoCheckUpdates { get; set; }

        [DataMember]
        public bool AutoCheckUpdatesInitialized { get; set; }

        [DataMember]
        public bool AutoDownloadUpdates { get; set; }

        [DataMember]
        public string UpdateRepo { get; set; }

        [DataMember]
        public string IgnoredUpdateVersion { get; set; }

        [DataMember]
        public List<HotkeyBindingConfig> Hotkeys { get; set; }

        [DataMember]
        public bool RadialMenuEnabled { get; set; }

        [DataMember]
        public bool RadialMenuEnabledInitialized { get; set; }

        [DataMember]
        public bool RadialMenuGlobalTrigger { get; set; }

        [DataMember]
        public bool EnableAppHibernation { get; set; }

        [DataMember]
        public int HibernationTimeoutMinutes { get; set; }

        [DataMember]
        public List<string> HibernationWhitelistAppIds { get; set; }

        [DataMember]
        public List<AiStatusRuleConfig> AiStatusRules { get; set; }

        [DataMember]
        public ChatMailAuthConfig ChatMailAuth { get; set; }

        // v1.4.0: Local read-only wechat_decrypt_go settings (multi-account isolation)
        [DataMember]
        public string WeChatDecryptExePath { get; set; }

        [DataMember]
        public List<WeChatDecryptAccountConfig> WeChatDecryptAccounts { get; set; }

        // v1.2.6: Chat collection master switch, status heartbeat mailer & IMAP remote commands
        [DataMember]
        public bool ChatCollectionFeatureEnabled { get; set; }

        [DataMember]
        public bool ChatCollectionFeatureInitialized { get; set; }

        [DataMember]
        public bool HeartbeatEnabled { get; set; }

        [DataMember]
        public string HeartbeatStartTime { get; set; }

        [DataMember]
        public string HeartbeatEndTime { get; set; }

        [DataMember]
        public int HeartbeatIntervalMinutes { get; set; }

        [DataMember]
        public string HeartbeatRecipientEmail { get; set; }

        [DataMember]
        public bool HeartbeatOnErrorImmediate { get; set; }

        [DataMember]
        public bool HeartbeatOnErrorImmediateInitialized { get; set; }

        [DataMember]
        public bool HeartbeatOnlyOnChangeOrError { get; set; }

        [DataMember]
        public bool MailCommandEnabled { get; set; }

        [DataMember]
        public string ImapServer { get; set; }

        [DataMember]
        public int ImapPort { get; set; }

        // v1.3.3: Optional Gemini CLI auto-summary plugin for scheduled packaging
        [DataMember]
        public bool GeminiCliEnabled { get; set; }

        [DataMember]
        public string GeminiCliPath { get; set; }

        [DataMember]
        public string GeminiCliModel { get; set; }

        [DataMember]
        public string GeminiCliPromptTemplate { get; set; }

        // v1.4.4: Dual-layer IME fallback & floating input bar
        [DataMember]
        public bool EnableFloatingImeFallback { get; set; }

        [DataMember]
        public bool FloatingImeAutoSend { get; set; }

        [DataMember]
        public bool FloatingImeInitialized { get; set; }

        [DataMember]
        public double FloatingImeCustomX { get; set; }

        [DataMember]
        public double FloatingImeCustomY { get; set; }

        public bool IsAppAutoDoNotDisturb(AppItemConfig app)
        {
            return ChatCollectionFeatureEnabled &&
                   app != null &&
                   app.ChatCollector != null &&
                   app.ChatCollector.Enabled;
        }

        public bool IsAppAutoDoNotDisturb(string appId)
        {
            if (!ChatCollectionFeatureEnabled || string.IsNullOrEmpty(appId) || Apps == null)
                return false;
            for (int i = 0; i < Apps.Count; i++)
            {
                AppItemConfig app = Apps[i];
                if (app != null && string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase))
                {
                    return IsAppAutoDoNotDisturb(app);
                }
            }
            return false;
        }

        public DockConfig()
        {
            Apps = new List<AppItemConfig>();
            LastActiveAppId = "gemini";
            SidebarWidth = 56;
            IsCollapsed = false;
            StartWithWindows = false;
            QuickToggleKey = "Q";
            SplitScreenKey = "S";
            ThemeMode = "dark";
            RailExpanded = false;
            AutoAttachOnStartup = false;
            AutoAttachDefaultMigratedV119 = true;
            LastSplitOrientation = "horizontal";
            ConsolidateTrayIcons = true;
            TrayConsolidateInitialized = true;
            HasSavedNormalRect = false;
            HostWidth = 1440;
            HostHeight = 900;
            HostMaximized = false;
            GeminiWidescreenEnabled = false;
            GeminiWidescreenWidthPercent = 92;
            GeminiWidescreenMaxWidthPx = 1200;
            GeminiWidescreenInitialized = true;
            Language = L.LangAuto;
            EnableBackdropBlur = true;
            BackdropBlurInitialized = true;
            LowOverheadMode = false;
            SidebarDockSide = "left";
            StartMinimizedToTray = false;
            DoNotDisturb = false;
            SplitRatio = 0.5;
            LastSplitEnabled = false;
            LastSplitLeftAppId = string.Empty;
            LastSplitRightAppId = string.Empty;
            SplitPresets = new List<SplitPresetConfig>();
            AutoCheckUpdates = true;
            AutoCheckUpdatesInitialized = true;
            AutoDownloadUpdates = false;
            UpdateRepo = "ZCBNM-ClariS/GravityCore";
            IgnoredUpdateVersion = string.Empty;
            Hotkeys = CreateDefaultHotkeys();
            RadialMenuEnabled = true;
            RadialMenuEnabledInitialized = true;
            RadialMenuGlobalTrigger = false;
            EnableAppHibernation = false;
            HibernationTimeoutMinutes = 30;
            HibernationWhitelistAppIds = new List<string>();
            AiStatusRules = AppStatusRegistry.CreateDefaultRules();
            ChatMailAuth = new ChatMailAuthConfig();
            WeChatDecryptExePath = string.Empty;
            WeChatDecryptAccounts = new List<WeChatDecryptAccountConfig>();
            ChatCollectionFeatureEnabled = false;
            ChatCollectionFeatureInitialized = true;
            HeartbeatEnabled = false;
            HeartbeatStartTime = "22:00";
            HeartbeatEndTime = "08:00";
            HeartbeatIntervalMinutes = 60;
            HeartbeatRecipientEmail = string.Empty;
            HeartbeatOnErrorImmediate = true;
            HeartbeatOnErrorImmediateInitialized = true;
            HeartbeatOnlyOnChangeOrError = false;
            MailCommandEnabled = false;
            ImapServer = string.Empty;
            ImapPort = 993;
            GeminiCliEnabled = false;
            GeminiCliPath = string.Empty;
            GeminiCliModel = GeminiCliHelper.DefaultModel;
            GeminiCliPromptTemplate = GeminiCliHelper.DefaultPromptTemplate;
            EnableFloatingImeFallback = true;
            FloatingImeAutoSend = false;
            FloatingImeInitialized = true;
            FloatingImeCustomX = -1;
            FloatingImeCustomY = -1;
        }

        public static List<HotkeyBindingConfig> CreateDefaultHotkeys()
        {
            List<HotkeyBindingConfig> list = new List<HotkeyBindingConfig>();
            list.Add(new HotkeyBindingConfig("ToggleWindow", "Alt", "Space"));
            list.Add(new HotkeyBindingConfig("PrevApp", "Alt", "Up"));
            list.Add(new HotkeyBindingConfig("NextApp", "Alt", "Down"));
            list.Add(new HotkeyBindingConfig("PrevAppAlt", "Alt", "Q"));
            list.Add(new HotkeyBindingConfig("NextAppAlt", "Alt", "E"));
            list.Add(new HotkeyBindingConfig("ToggleSidebar", "Alt", "B"));
            list.Add(new HotkeyBindingConfig("OpenSettings", "Alt", "OemComma"));
            list.Add(new HotkeyBindingConfig("JumpUnread", "Alt", "U"));
            list.Add(new HotkeyBindingConfig("ToggleFloatingIme", "Alt", "I"));
            return list;
        }
    }

    public static class ThemeHelper
    {
        public const string ModeSystem = "system";
        public const string ModeLight = "light";
        public const string ModeDark = "dark";

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, ModeLight, StringComparison.OrdinalIgnoreCase)) return ModeLight;
            if (string.Equals(mode, ModeSystem, StringComparison.OrdinalIgnoreCase)) return ModeSystem;
            return ModeDark;
        }

        public static bool IsSystemDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        public static bool ResolveIsDark(string mode)
        {
            string m = NormalizeMode(mode);
            if (m == ModeLight) return false;
            if (m == ModeDark) return true;
            return IsSystemDark();
        }
    }

    [DataContract]
    public class HiddenWindowEntry
    {
        [DataMember]
        public long HwndValue { get; set; }

        [DataMember]
        public uint Pid { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string Title { get; set; }
    }

    [DataContract]
    public class HiddenTrayEntry
    {
        [DataMember]
        public long TbHwndValue { get; set; }

        [DataMember]
        public int IdCommand { get; set; }

        [DataMember]
        public long OwnerHwndValue { get; set; }

        [DataMember]
        public uint Uid { get; set; }

        [DataMember]
        public uint CallbackMessage { get; set; }

        [DataMember]
        public bool UsedShellApi { get; set; }

        [DataMember]
        public string ProcessName { get; set; }

        [DataMember]
        public string AppId { get; set; }
    }

    [DataContract]
    public class EmbeddedWindowEntry
    {
        [DataMember]
        public long HwndValue { get; set; }

        [DataMember]
        public uint Pid { get; set; }

        [DataMember]
        public long OrigStyle { get; set; }

        [DataMember]
        public long OrigExStyle { get; set; }

        [DataMember]
        public int OrigLeft { get; set; }

        [DataMember]
        public int OrigTop { get; set; }

        [DataMember]
        public int OrigWidth { get; set; }

        [DataMember]
        public int OrigHeight { get; set; }

        [DataMember]
        public string ProcessName { get; set; }
    }

    [DataContract]
    public class HiddenStateData
    {
        [DataMember]
        public List<HiddenWindowEntry> Entries { get; set; }

        [DataMember]
        public List<HiddenTrayEntry> TrayEntries { get; set; }

        [DataMember]
        public List<EmbeddedWindowEntry> EmbeddedEntries { get; set; }

        public HiddenStateData()
        {
            Entries = new List<HiddenWindowEntry>();
            TrayEntries = new List<HiddenTrayEntry>();
            EmbeddedEntries = new List<EmbeddedWindowEntry>();
        }
    }

    public static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WindowDockHub");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string ConfigFile
        {
            get { return Path.Combine(DataDir, "config.json"); }
        }

        public static string HiddenStateFile
        {
            get { return Path.Combine(DataDir, "hidden_state.json"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(DataDir, "app.log"); }
        }

        public static string WebView2UserDataDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "WebView2Data");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string StatusDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "status");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string AntigravityStatusFile
        {
            get { return Path.Combine(StatusDir, "antigravity.json"); }
        }

        public static string FaviconsDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "favicons");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string UpdatesDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "updates");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string DefaultChatArchivesDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "ChatArchives");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string ChatCollectorStagingDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "ChatStaging");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }
    }

    public static class Logger
    {
        private static readonly object _lock = new object();

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (ex != null)
                Write("ERROR", message + " | " + ex.GetType().Name + ": " + ex.Message + "\r\n" + ex.StackTrace);
            else
                Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (_lock)
                {
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] {2}\r\n", DateTime.Now, level, message);
                    File.AppendAllText(AppPaths.LogFile, line, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    public static class ConfigStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "GravityCore";

        public const string AppVersion = "1.4.4";
        public const string DeveloperName = "ClariS";
        public const string DefaultUpdateRepo = "ZCBNM-ClariS/GravityCore";
        public const string DefaultGeminiUrl = "https://gemini.google.com";

        public static int NormalizeMaxWidthPx(int maxWidthPx)
        {
            if (maxWidthPx == 0 || maxWidthPx == 960 || maxWidthPx == 1200 || maxWidthPx == 1440)
                return maxWidthPx;
            return 1200;
        }

        public static int ClampWidthPercent(int widthPercent)
        {
            if (widthPercent < 75) return 75;
            if (widthPercent > 98) return 98;
            return widthPercent;
        }

        public static string FormatWidescreenCssWidth(int widthPercent, int maxWidthPx)
        {
            int pct = ClampWidthPercent(widthPercent);
            int maxPx = NormalizeMaxWidthPx(maxWidthPx);
            if (maxPx > 0)
                return string.Format("min({0}px, {1}%)", maxPx, pct);
            return string.Format("{0}%", pct);
        }

        public static DockConfig CreateDefault()
        {
            DockConfig cfg = new DockConfig();
            cfg.SidebarWidth = 56;
            cfg.LastActiveAppId = "gemini";
            cfg.QuickToggleKey = "Q";
            cfg.SplitScreenKey = "S";
            cfg.GeminiWidescreenEnabled = false;
            cfg.GeminiWidescreenWidthPercent = 92;
            cfg.GeminiWidescreenMaxWidthPx = 1200;
            cfg.GeminiWidescreenInitialized = true;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string agyPath = Path.Combine(localAppData, @"Programs\antigravity\Antigravity.exe");

            AppItemConfig gemini = new AppItemConfig();
            gemini.Id = "gemini";
            gemini.Name = "Gemini";
            gemini.Kind = "webview";
            gemini.WebUrl = DefaultGeminiUrl;
            gemini.EnableWidescreenPatch = false;
            gemini.StatusRuleId = "gemini";
            gemini.ProcessName = string.Empty;
            gemini.LaunchPath = string.Empty;
            gemini.LaunchArgs = string.Empty;
            gemini.AutoLaunch = true;
            gemini.Enabled = true;
            gemini.AccentHex = "#8E75FF";

            AppItemConfig agy = new AppItemConfig();
            agy.Id = "antigravity";
            agy.Name = "反重力";
            agy.Kind = "native";
            agy.ProcessName = "Antigravity";
            agy.LaunchPath = agyPath;
            agy.LaunchArgs = "--remote-debugging-port=0";
            agy.AutoLaunch = File.Exists(agyPath);
            agy.Enabled = true;
            agy.AccentHex = "#4C8BF5";

            cfg.Apps.Add(gemini);
            cfg.Apps.Add(agy);
            return cfg;
        }

        public static DockConfig Load()
        {
            return LoadFromFile(AppPaths.ConfigFile, true);
        }

        public static DockConfig LoadFromFile(string filePath, bool saveIfMissing)
        {
            try
            {
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    byte[] bytes = File.ReadAllBytes(filePath);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DockConfig));
                        DockConfig cfg = ser.ReadObject(ms) as DockConfig;
                        if (cfg != null)
                        {
                            NormalizeAndMigrate(cfg);
                            return cfg;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to load config.json, creating default.", ex);
            }

            DockConfig def = CreateDefault();
            if (saveIfMissing) Save(def);
            return def;
        }

        public static bool NormalizeAndMigrate(DockConfig cfg)
        {
            bool changed = false;
            if (cfg.Apps == null)
            {
                cfg.Apps = new List<AppItemConfig>();
                changed = true;
            }
            if (cfg.SidebarWidth < 46 || cfg.SidebarWidth > 84)
            {
                cfg.SidebarWidth = 56;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.QuickToggleKey)) cfg.QuickToggleKey = "Q";
            if (string.IsNullOrEmpty(cfg.SplitScreenKey)) cfg.SplitScreenKey = "S";
            if (string.IsNullOrEmpty(cfg.ThemeMode))
            {
                cfg.ThemeMode = ThemeHelper.ModeDark;
                changed = true;
            }
            else
            {
                cfg.ThemeMode = ThemeHelper.NormalizeMode(cfg.ThemeMode);
            }
            if (!cfg.AutoAttachDefaultMigratedV119)
            {
                cfg.AutoAttachOnStartup = false;
                cfg.AutoAttachDefaultMigratedV119 = true;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.LastSplitOrientation))
                cfg.LastSplitOrientation = "horizontal";
            if (!cfg.TrayConsolidateInitialized)
            {
                cfg.ConsolidateTrayIcons = true;
                cfg.TrayConsolidateInitialized = true;
                changed = true;
            }

            // Initialize Gemini widescreen defaults for configs upgraded from older versions
            if (!cfg.GeminiWidescreenInitialized)
            {
                cfg.GeminiWidescreenEnabled = true;
                cfg.GeminiWidescreenWidthPercent = 92;
                cfg.GeminiWidescreenMaxWidthPx = 1200;
                cfg.GeminiWidescreenInitialized = true;
                changed = true;
            }
            else
            {
                int pct = ClampWidthPercent(cfg.GeminiWidescreenWidthPercent == 0 ? 92 : cfg.GeminiWidescreenWidthPercent);
                int maxPx = NormalizeMaxWidthPx(cfg.GeminiWidescreenMaxWidthPx);
                if (pct != cfg.GeminiWidescreenWidthPercent)
                {
                    cfg.GeminiWidescreenWidthPercent = pct;
                    changed = true;
                }
                if (maxPx != cfg.GeminiWidescreenMaxWidthPx)
                {
                    cfg.GeminiWidescreenMaxWidthPx = maxPx;
                    changed = true;
                }
            }

            // v1.1.0 migration & defaults
            cfg.GeminiWidescreenEnabled = false;
            cfg.LastSplitOrientation = "horizontal";

            if (string.IsNullOrEmpty(cfg.Language))
            {
                cfg.Language = L.LangAuto;
                changed = true;
            }
            else
            {
                cfg.Language = L.NormalizeMode(cfg.Language);
            }
            if (!cfg.BackdropBlurInitialized)
            {
                cfg.EnableBackdropBlur = true;
                cfg.BackdropBlurInitialized = true;
                changed = true;
            }
            if (!string.Equals(cfg.SidebarDockSide, "right", StringComparison.OrdinalIgnoreCase))
            {
                cfg.SidebarDockSide = "left";
            }
            if (cfg.SplitRatio < 0.25 || cfg.SplitRatio > 0.75)
            {
                cfg.SplitRatio = 0.5;
                changed = true;
            }
            if (cfg.SplitPresets == null)
            {
                cfg.SplitPresets = new List<SplitPresetConfig>();
                changed = true;
            }
            if (!cfg.AutoCheckUpdatesInitialized)
            {
                cfg.AutoCheckUpdates = true;
                cfg.AutoCheckUpdatesInitialized = true;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.UpdateRepo))
            {
                cfg.UpdateRepo = DefaultUpdateRepo;
                changed = true;
            }
            if (cfg.Hotkeys == null || cfg.Hotkeys.Count == 0)
            {
                cfg.Hotkeys = DockConfig.CreateDefaultHotkeys();
                changed = true;
            }
            if (!cfg.FloatingImeInitialized)
            {
                cfg.EnableFloatingImeFallback = true;
                cfg.FloatingImeAutoSend = false;
                cfg.FloatingImeCustomX = -1;
                cfg.FloatingImeCustomY = -1;
                cfg.FloatingImeInitialized = true;
                bool hasImeHk = false;
                for (int i = 0; i < cfg.Hotkeys.Count; i++)
                {
                    if (cfg.Hotkeys[i] != null && string.Equals(cfg.Hotkeys[i].ActionId, "ToggleFloatingIme", StringComparison.OrdinalIgnoreCase))
                    {
                        hasImeHk = true;
                        break;
                    }
                }
                if (!hasImeHk)
                {
                    cfg.Hotkeys.Add(new HotkeyBindingConfig("ToggleFloatingIme", "Alt", "I"));
                }
                changed = true;
            }
            if (!cfg.RadialMenuEnabledInitialized)
            {
                cfg.RadialMenuEnabled = true;
                cfg.RadialMenuEnabledInitialized = true;
                changed = true;
            }
            if (cfg.HibernationTimeoutMinutes < 5 || cfg.HibernationTimeoutMinutes > 240)
            {
                cfg.HibernationTimeoutMinutes = 30;
                changed = true;
            }
            if (cfg.HibernationWhitelistAppIds == null)
            {
                cfg.HibernationWhitelistAppIds = new List<string>();
                changed = true;
            }
            if (cfg.AiStatusRules == null || cfg.AiStatusRules.Count == 0)
            {
                cfg.AiStatusRules = AppStatusRegistry.CreateDefaultRules();
                changed = true;
            }
            if (cfg.ChatMailAuth == null)
            {
                cfg.ChatMailAuth = new ChatMailAuthConfig();
                changed = true;
            }
            if (cfg.ChatMailAuth.AddressBook == null)
            {
                cfg.ChatMailAuth.AddressBook = new List<string>();
                changed = true;
            }
            if (cfg.ChatMailAuth.SmtpPort <= 0 || cfg.ChatMailAuth.SmtpPort > 65535)
            {
                cfg.ChatMailAuth.SmtpPort = 587;
                changed = true;
            }
            if (cfg.WeChatDecryptExePath == null)
            {
                cfg.WeChatDecryptExePath = string.Empty;
                changed = true;
            }
            if (cfg.WeChatDecryptAccounts == null)
            {
                cfg.WeChatDecryptAccounts = new List<WeChatDecryptAccountConfig>();
                changed = true;
            }
            if (!cfg.ChatCollectionFeatureInitialized)
            {
                bool hasLegacyEnabledCollector = false;
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppItemConfig legacyApp = cfg.Apps[i];
                    if (legacyApp != null && legacyApp.ChatCollector != null && legacyApp.ChatCollector.Enabled)
                    {
                        hasLegacyEnabledCollector = true;
                        break;
                    }
                }
                cfg.ChatCollectionFeatureEnabled = hasLegacyEnabledCollector;
                cfg.ChatCollectionFeatureInitialized = true;
                changed = true;
            }
            if (!cfg.HeartbeatOnErrorImmediateInitialized)
            {
                cfg.HeartbeatOnErrorImmediate = true;
                cfg.HeartbeatOnErrorImmediateInitialized = true;
                changed = true;
            }
            TimeSpan parsedHbTime;
            if (string.IsNullOrEmpty(cfg.HeartbeatStartTime) || !SchedulePackager.TryParseTimeOfDay(cfg.HeartbeatStartTime, out parsedHbTime))
            {
                cfg.HeartbeatStartTime = "22:00";
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.HeartbeatEndTime) || !SchedulePackager.TryParseTimeOfDay(cfg.HeartbeatEndTime, out parsedHbTime))
            {
                cfg.HeartbeatEndTime = "08:00";
                changed = true;
            }
            if (cfg.HeartbeatIntervalMinutes <= 0)
            {
                cfg.HeartbeatIntervalMinutes = 60;
                changed = true;
            }
            else if (cfg.HeartbeatIntervalMinutes < 5)
            {
                cfg.HeartbeatIntervalMinutes = 5;
                changed = true;
            }
            if (cfg.HeartbeatRecipientEmail == null)
            {
                cfg.HeartbeatRecipientEmail = string.Empty;
                changed = true;
            }
            if (cfg.ImapServer == null)
            {
                cfg.ImapServer = string.Empty;
                changed = true;
            }
            if (cfg.ImapPort <= 0 || cfg.ImapPort > 65535)
            {
                cfg.ImapPort = 993;
                changed = true;
            }
            if (cfg.GeminiCliPath == null)
            {
                cfg.GeminiCliPath = string.Empty;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.GeminiCliModel))
            {
                cfg.GeminiCliModel = GeminiCliHelper.DefaultModel;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.GeminiCliPromptTemplate))
            {
                cfg.GeminiCliPromptTemplate = GeminiCliHelper.DefaultPromptTemplate;
                changed = true;
            }
            AppStatusRegistry.LoadRules(cfg.AiStatusRules);
            L.ApplyLanguage(cfg.Language, false);

            // Smooth migration: built-in Gemini entry upgrades to built-in WebView2 container
            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppItemConfig item = cfg.Apps[i];
                if (item == null) continue;
                if (item.ChatCollector == null)
                {
                    item.ChatCollector = new ChatCollectorAppConfig();
                    changed = true;
                }
                if (item.ChatCollector.WeChatDecryptAccountId == null)
                {
                    item.ChatCollector.WeChatDecryptAccountId = string.Empty;
                    changed = true;
                }
                if (item.ChatCollector.WeChatDecryptBaseUrl == null)
                {
                    item.ChatCollector.WeChatDecryptBaseUrl = string.Empty;
                    changed = true;
                }
                if (item.ChatCollector.WeChatDecryptTargetTalker == null)
                {
                    item.ChatCollector.WeChatDecryptTargetTalker = string.Empty;
                    changed = true;
                }
                if (item.ChatCollector.WeChatDecryptTargetGroupName == null)
                {
                    item.ChatCollector.WeChatDecryptTargetGroupName = string.Empty;
                    changed = true;
                }
                if (item.ChatCollector.Schedules == null)
                {
                    item.ChatCollector.Schedules = new List<ChatScheduleSlotConfig>();
                    changed = true;
                }
                if (item.ChatCollector.RetentionDays <= 0)
                {
                    item.ChatCollector.RetentionDays = 15;
                    changed = true;
                }
                if (string.Equals(item.Id, "gemini", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(item.Kind))
                {
                    item.Kind = "webview";
                    if (string.IsNullOrEmpty(item.WebUrl)) item.WebUrl = DefaultGeminiUrl;
                    item.EnableWidescreenPatch = false;
                    changed = true;
                }
                else if (string.IsNullOrEmpty(item.Kind))
                {
                    item.Kind = "native";
                }
                if (string.IsNullOrEmpty(item.StatusRuleId))
                {
                    item.StatusRuleId = "auto";
                }
                string normRole = WindowRoleHelper.Normalize(item.WindowRole);
                if (item.WindowRole != normRole)
                {
                    item.WindowRole = normRole;
                    changed = true;
                }
                if (item.BoundTitle == null) item.BoundTitle = string.Empty;
                if (item.BoundClassName == null) item.BoundClassName = string.Empty;
                if (item.ChatCollector != null && item.ChatCollector.Enabled && item.WindowRole == "Auto")
                {
                    item.WindowRole = "Chat";
                    if (string.IsNullOrEmpty(item.BoundTitle)) item.BoundTitle = item.Name ?? string.Empty;
                    changed = true;
                }
                else if (item.WindowRole == "Auto" && WindowRoleClassifier.IsChatProcess(item.ProcessName))
                {
                    string candidateTitle = !string.IsNullOrEmpty(item.BoundTitle) ? item.BoundTitle : item.Name;
                    if (!string.IsNullOrEmpty(candidateTitle) &&
                        !WindowRoleClassifier.IsMainWindow(item.ProcessName, candidateTitle, item.BoundClassName) &&
                        !WindowRoleClassifier.IsGenericAppName(candidateTitle, item.ProcessName))
                    {
                        item.WindowRole = "Chat";
                        if (string.IsNullOrEmpty(item.BoundTitle))
                            item.BoundTitle = candidateTitle;
                        if (WindowRoleClassifier.IsGenericAppName(item.Name, item.ProcessName))
                            item.Name = WindowRoleClassifier.TrimDisplayName(item.BoundTitle);
                        item.IsManualWindowBind = true;
                        item.AutoLaunch = false;
                        changed = true;
                    }
                }
            }

            return changed;
        }

        public static void Save(DockConfig cfg)
        {
            try
            {
                List<AppItemConfig> origApps = cfg.Apps;
                string origSplitL = cfg.LastSplitLeftAppId;
                string origSplitR = cfg.LastSplitRightAppId;
                bool origSplitEn = cfg.LastSplitEnabled;
                bool filtered = false;
                if (origApps != null)
                {
                    HashSet<string> ephIds = null;
                    for (int i = 0; i < origApps.Count; i++)
                    {
                        if (origApps[i] != null && origApps[i].IsEphemeralSplit)
                        {
                            if (ephIds == null) ephIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            ephIds.Add(origApps[i].Id);
                        }
                    }
                    if (ephIds != null && ephIds.Count > 0)
                    {
                        filtered = true;
                        List<AppItemConfig> clean = new List<AppItemConfig>();
                        for (int i = 0; i < origApps.Count; i++)
                        {
                            if (origApps[i] != null && !origApps[i].IsEphemeralSplit)
                                clean.Add(origApps[i]);
                        }
                        cfg.Apps = clean;
                        if (!string.IsNullOrEmpty(cfg.LastSplitLeftAppId) && ephIds.Contains(cfg.LastSplitLeftAppId))
                        {
                            cfg.LastSplitLeftAppId = string.Empty;
                            cfg.LastSplitEnabled = false;
                        }
                        if (!string.IsNullOrEmpty(cfg.LastSplitRightAppId) && ephIds.Contains(cfg.LastSplitRightAppId))
                        {
                            cfg.LastSplitRightAppId = string.Empty;
                            cfg.LastSplitEnabled = false;
                        }
                    }
                }
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DockConfig));
                        ser.WriteObject(ms, cfg);
                        string tmp = AppPaths.ConfigFile + ".tmp";
                        File.WriteAllBytes(tmp, ms.ToArray());
                        if (File.Exists(AppPaths.ConfigFile))
                        {
                            File.Replace(tmp, AppPaths.ConfigFile, null);
                        }
                        else
                        {
                            File.Move(tmp, AppPaths.ConfigFile);
                        }
                    }
                }
                finally
                {
                    if (filtered)
                    {
                        cfg.Apps = origApps;
                        cfg.LastSplitLeftAppId = origSplitL;
                        cfg.LastSplitRightAppId = origSplitR;
                        cfg.LastSplitEnabled = origSplitEn;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to save config.json", ex);
            }
        }

        public static void ApplyAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enable && !string.IsNullOrEmpty(exePath))
                    {
                        key.DeleteValue("WindowDockHub", false);
                        key.SetValue(RunValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue("WindowDockHub", false);
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to update auto-start registry key", ex);
            }
        }

        public static void CreateDesktopShortcut(string exePath)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktop, "引力核.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (sc != null)
            {
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exePath });
                st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exePath) });
                st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "引力核 (GravityCore) - 多应用原生窗口聚合工作台" });
                st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exePath + ",0" });
                st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
            }
        }
    }

    public static class HiddenStateStore
    {
        private static readonly object _lock = new object();

        public static HiddenStateData Load()
        {
            lock (_lock)
            {
                try
                {
                    if (File.Exists(AppPaths.HiddenStateFile))
                    {
                        byte[] bytes = File.ReadAllBytes(AppPaths.HiddenStateFile);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(HiddenStateData));
                            HiddenStateData data = ser.ReadObject(ms) as HiddenStateData;
                            if (data != null && data.Entries != null) return data;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to read hidden_state.json", ex);
                }
                return new HiddenStateData();
            }
        }

        public static void Save(HiddenStateData data)
        {
            lock (_lock)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(HiddenStateData));
                        ser.WriteObject(ms, data);
                        File.WriteAllBytes(AppPaths.HiddenStateFile, ms.ToArray());
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to save hidden_state.json", ex);
                }
            }
        }

        public static void AddHidden(IntPtr hwnd, uint pid, string procName, string title)
        {
            HiddenStateData data = Load();
            long val = hwnd.ToInt64();
            bool exists = false;
            for (int i = 0; i < data.Entries.Count; i++)
            {
                if (data.Entries[i].HwndValue == val)
                {
                    data.Entries[i].Pid = pid;
                    data.Entries[i].ProcessName = procName;
                    data.Entries[i].Title = title;
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                HiddenWindowEntry e = new HiddenWindowEntry();
                e.HwndValue = val;
                e.Pid = pid;
                e.ProcessName = procName;
                e.Title = title;
                data.Entries.Add(e);
            }
            Save(data);
        }

        public static void RemoveHidden(IntPtr hwnd)
        {
            HiddenStateData data = Load();
            long val = hwnd.ToInt64();
            int removed = data.Entries.RemoveAll(delegate(HiddenWindowEntry e) { return e.HwndValue == val; });
            if (removed > 0) Save(data);
        }

        public static void Clear()
        {
            Save(new HiddenStateData());
        }

        public static void AddHiddenTray(IntPtr tbHwnd, int idCmd, IntPtr ownerHwnd, uint uid, uint callbackMsg, bool usedShellApi, string procName, string appId)
        {
            HiddenStateData data = Load();
            if (data.TrayEntries == null) data.TrayEntries = new List<HiddenTrayEntry>();
            long ownerVal = ownerHwnd.ToInt64();
            bool exists = false;
            for (int i = 0; i < data.TrayEntries.Count; i++)
            {
                HiddenTrayEntry e = data.TrayEntries[i];
                if (e.OwnerHwndValue == ownerVal && e.Uid == uid)
                {
                    e.TbHwndValue = tbHwnd.ToInt64();
                    e.IdCommand = idCmd;
                    e.CallbackMessage = callbackMsg;
                    e.UsedShellApi = usedShellApi;
                    e.ProcessName = procName;
                    e.AppId = appId;
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                HiddenTrayEntry e = new HiddenTrayEntry();
                e.TbHwndValue = tbHwnd.ToInt64();
                e.IdCommand = idCmd;
                e.OwnerHwndValue = ownerVal;
                e.Uid = uid;
                e.CallbackMessage = callbackMsg;
                e.UsedShellApi = usedShellApi;
                e.ProcessName = procName;
                e.AppId = appId;
                data.TrayEntries.Add(e);
            }
            Save(data);
        }

        public static List<HiddenTrayEntry> GetHiddenTraysByAppId(string appId)
        {
            List<HiddenTrayEntry> matched = new List<HiddenTrayEntry>();
            if (string.IsNullOrEmpty(appId)) return matched;
            HiddenStateData data = Load();
            if (data.TrayEntries == null || data.TrayEntries.Count == 0) return matched;
            for (int i = 0; i < data.TrayEntries.Count; i++)
            {
                if (string.Equals(data.TrayEntries[i].AppId, appId, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(data.TrayEntries[i]);
                }
            }
            return matched;
        }

        public static List<HiddenTrayEntry> PopHiddenTraysByAppId(string appId)
        {
            List<HiddenTrayEntry> matched = new List<HiddenTrayEntry>();
            HiddenStateData data = Load();
            if (data.TrayEntries == null || data.TrayEntries.Count == 0) return matched;
            for (int i = data.TrayEntries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(data.TrayEntries[i].AppId, appId, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(data.TrayEntries[i]);
                    data.TrayEntries.RemoveAt(i);
                }
            }
            if (matched.Count > 0) Save(data);
            return matched;
        }

        public static List<HiddenTrayEntry> PopAllHiddenTrays()
        {
            HiddenStateData data = Load();
            List<HiddenTrayEntry> all = data.TrayEntries != null ? new List<HiddenTrayEntry>(data.TrayEntries) : new List<HiddenTrayEntry>();
            if (all.Count > 0)
            {
                data.TrayEntries = new List<HiddenTrayEntry>();
                Save(data);
            }
            return all;
        }

        public static void AddEmbedded(EmbeddedWindowEntry entry)
        {
            if (entry == null) return;
            HiddenStateData data = Load();
            if (data.EmbeddedEntries == null) data.EmbeddedEntries = new List<EmbeddedWindowEntry>();
            data.EmbeddedEntries.RemoveAll(delegate(EmbeddedWindowEntry x) { return x.HwndValue == entry.HwndValue; });
            data.EmbeddedEntries.Add(entry);
            Save(data);
        }

        public static void RemoveEmbedded(IntPtr hwnd)
        {
            HiddenStateData data = Load();
            if (data.EmbeddedEntries == null) return;
            long val = hwnd.ToInt64();
            int removed = data.EmbeddedEntries.RemoveAll(delegate(EmbeddedWindowEntry x) { return x.HwndValue == val; });
            if (removed > 0) Save(data);
        }

        public static void RecoverOrphanedHiddenWindows()
        {
            HiddenStateData data = Load();
            if (data.EmbeddedEntries != null)
            {
                for (int i = 0; i < data.EmbeddedEntries.Count; i++)
                {
                    EmbeddedWindowEntry e = data.EmbeddedEntries[i];
                    IntPtr hwnd = new IntPtr(e.HwndValue);
                    if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == e.Pid || e.Pid == 0)
                        {
                            long curStyle = NativeMethods.GetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE);
                            if ((curStyle & NativeMethods.WS_CHILD) != 0)
                            {
                                Logger.Info("Recovering orphaned embedded window: " + e.ProcessName + " hwnd=" + e.HwndValue);
                                NativeMethods.SetParent(hwnd, IntPtr.Zero);
                                int pol = NativeMethods.DWMNCRP_USEWINDOWSTYLE;
                                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_NCRENDERING_POLICY, ref pol, sizeof(int));
                                NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_EXSTYLE, e.OrigExStyle);
                                NativeMethods.SetWindowLongPtrValue(hwnd, NativeMethods.GWL_STYLE, e.OrigStyle | NativeMethods.WS_VISIBLE);
                                int w = e.OrigWidth >= 200 ? e.OrigWidth : 1200;
                                int h = e.OrigHeight >= 150 ? e.OrigHeight : 800;
                                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, Math.Max(0, e.OrigLeft), Math.Max(0, e.OrigTop), w, h,
                                    NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_SHOWWINDOW);
                                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                            }
                            TaskbarHelper.RestoreToTaskbar(hwnd);
                        }
                    }
                }
            }
            if (data.Entries != null)
            {
                for (int i = 0; i < data.Entries.Count; i++)
                {
                    HiddenWindowEntry e = data.Entries[i];
                    IntPtr hwnd = new IntPtr(e.HwndValue);
                    if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == e.Pid || e.Pid == 0)
                        {
                            if (!NativeMethods.IsWindowVisible(hwnd))
                            {
                                Logger.Info("Recovering orphaned hidden window: " + e.ProcessName + " hwnd=" + e.HwndValue);
                                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                            }
                            TaskbarHelper.RestoreToTaskbar(hwnd);
                        }
                    }
                }
            }
            if (data.TrayEntries != null && data.TrayEntries.Count > 0)
            {
                for (int i = 0; i < data.TrayEntries.Count; i++)
                {
                    TrayConsolidator.RestoreEntry(data.TrayEntries[i]);
                }
            }
            Clear();
        }
    }
}
