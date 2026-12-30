// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Globalization;

namespace WindowDockHub
{
    public static class L
    {
        public const string LangAuto = "auto";
        public const string LangZhCn = "zh-CN";
        public const string LangEnUs = "en-US";

        private static string _configuredMode = LangAuto;
        private static bool _isEnglish;
        private static readonly Dictionary<string, string> _zh = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> _en = new Dictionary<string, string>(StringComparer.Ordinal);

        public static event Action LanguageChanged;

        public static string ConfiguredMode
        {
            get { return _configuredMode; }
        }

        public static bool IsEnglish
        {
            get { return _isEnglish; }
        }

        static L()
        {
            InitZh();
            InitEn();
            _isEnglish = ResolveIsEnglish(LangAuto);
        }

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, LangZhCn, StringComparison.OrdinalIgnoreCase)) return LangZhCn;
            if (string.Equals(mode, LangEnUs, StringComparison.OrdinalIgnoreCase)) return LangEnUs;
            return LangAuto;
        }

        public static bool ResolveIsEnglish(string mode)
        {
            string m = NormalizeMode(mode);
            if (m == LangEnUs) return true;
            if (m == LangZhCn) return false;
            try
            {
                string uiName = CultureInfo.CurrentUICulture.Name;
                return !uiName.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void ApplyLanguage(string mode, bool raiseEvent)
        {
            string norm = NormalizeMode(mode);
            bool nextEn = ResolveIsEnglish(norm);
            bool changed = (norm != _configuredMode) || (nextEn != _isEnglish);
            _configuredMode = norm;
            _isEnglish = nextEn;
            if (raiseEvent && changed)
            {
                Action h = LanguageChanged;
                if (h != null) h();
            }
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            Dictionary<string, string> dict = _isEnglish ? _en : _zh;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (_zh.TryGetValue(key, out val)) return val;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string fmt = T(key);
            try
            {
                return string.Format(fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        private static void Add(string key, string zh, string en)
        {
            _zh[key] = zh;
            _en[key] = en;
        }

        private static void InitZh()
        {
            // App & common
            Add("app.name", "引力核", "GravityCore");
            Add("app.full_name", "引力核 (GravityCore)", "GravityCore");
            Add("app.tagline", "多应用原生窗口聚合工作台", "Multi-app Native Window Workspace");
            Add("common.ok", "确定", "OK");
            Add("common.cancel", "取消", "Cancel");
            Add("common.save", "保存", "Save");
            Add("common.close", "关闭", "Close");
            Add("common.back", "返回", "Back");
            Add("common.delete", "删除", "Delete");
            Add("common.reset_default", "恢复默认", "Reset Defaults");
            Add("common.retry", "重试", "Retry");
            Add("common.add", "添加", "Add");
            Add("common.error", "错误", "Error");
            Add("common.warning", "提示", "Notice");
            Add("common.on", "已开启", "On");
            Add("common.off", "已关闭", "Off");
            Add("common.left", "左侧", "Left");
            Add("common.right", "右侧", "Right");

            // Status labels
            Add("status.working", "工作中…", "Working…");
            Add("status.waiting", "等待交互", "Waiting for input");
            Add("status.done", "新结果待查看", "New result ready");
            Add("status.proxy", "系统代理中", "System proxy active");
            Add("status.tun", "TUN 模式", "TUN mode active");
            Add("status.proxy_off", "未开启代理", "Proxy off");
            Add("status.error", "代理异常", "Proxy error");
            Add("status.running", "运行中", "Running");
            Add("status.stopped", "未启动", "Stopped");
            Add("status.detached", "已弹出独立窗口", "Detached window");
            Add("status.hibernated", "已休眠保护", "Hibernated");
            Add("status.muted", "已静音", "Muted");
            Add("status.playing_audio", "正在播放音频", "Playing audio");
            Add("status.unread_count", "{0} 条未读", "{0} unread");
            Add("status.downloading", "下载中 {0}%", "Downloading {0}%");
            Add("status.downloading_indet", "正在下载…", "Downloading…");
            Add("status.webview", "内置网页容器", "WebView2 container");
            Add("status.native", "原生嵌入窗口", "Native window");

            // Sidebar & chrome
            Add("sidebar.add_app", "添加应用", "Add App");
            Add("sidebar.settings", "设置", "Settings");
            Add("sidebar.collapse", "折叠侧栏 (Alt+B)", "Collapse sidebar (Alt+B)");
            Add("sidebar.expand", "展开侧栏 (Alt+B)", "Expand sidebar (Alt+B)");
            Add("sidebar.fullscreen", "沉浸全屏", "Immersive fullscreen");
            Add("sidebar.exit_fullscreen", "退出沉浸全屏", "Exit fullscreen");
            Add("sidebar.maximize", "最大化", "Maximize");
            Add("sidebar.restore", "还原窗口", "Restore window");
            Add("sidebar.minimize", "最小化", "Minimize");
            Add("sidebar.hide_to_tray", "最小化到系统托盘", "Minimize to tray");
            Add("sidebar.dnd_off_tip", "开启免打扰", "Enable Do Not Disturb");
            Add("sidebar.dnd_on_tip", "已开启免打扰，点击关闭", "Do Not Disturb is on — click to disable");
            Add("sidebar.dnd_off_short", "免打扰", "Mute Alerts");
            Add("sidebar.dnd_on_short", "已免打扰", "Muted");
            Add("sidebar.drop_left", "释放到左侧分屏", "Drop to left pane");
            Add("sidebar.drop_right", "释放到右侧分屏", "Drop to right pane");
            Add("sidebar.split_left", "分屏到左", "Split Left");
            Add("sidebar.split_right", "分屏到右", "Split Right");
            Add("sidebar.dock_side_tip", "悬停选择左右分屏 · 拖出至主界面吸附分屏", "Hover for Left/Right split · Drag out to snap split");
            Add("sidebar.no_apps", "暂无应用，点击下方 + 添加", "No apps yet. Click + below to add.");

            // Context menu
            Add("menu.restart", "应用内重启", "Restart in pane");
            Add("menu.detach", "弹出为独立窗口", "Detach to standalone");
            Add("menu.redock", "重新嵌入主窗口", "Redock into host");
            Add("menu.mute", "静音", "Mute");
            Add("menu.unmute", "取消静音", "Unmute");
            Add("menu.quit_app", "退出应用", "Quit app");
            Add("menu.remove_sidebar", "从侧栏移除", "Remove from sidebar");
            Add("menu.open_browser", "在浏览器中打开", "Open in browser");
            Add("menu.reload", "刷新页面", "Reload page");
            Add("menu.devtools", "开发者工具", "DevTools");
            Add("menu.new_window", "新开实例", "New instance");
            Add("menu.split_left", "置于左侧分屏", "Place in left pane");
            Add("menu.split_right", "置于右侧分屏", "Place in right pane");
            Add("menu.wake", "立即唤醒", "Wake now");

            // Tray
            Add("tray.show_main", "显示主窗口", "Show GravityCore");
            Add("tray.dnd", "免打扰 / 专注模式", "Do Not Disturb");
            Add("tray.settings", "设置", "Settings");
            Add("tray.check_update", "检查更新", "Check for updates");
            Add("tray.exit_full", "彻底退出", "Exit completely");
            Add("tray.presets", "分屏预设", "Split Presets");
            Add("tray.no_presets", "暂无预设", "No presets yet");
            Add("tray.notif_count", "{0} 有 {1} 条新通知", "{0} has {1} new notification(s)");
            Add("tray.notif_click_hint", "点击立即切换查看", "Click to switch now");

            // Empty split placeholder & picker
            Add("split.empty_title", "空分屏位置", "Empty Split Slot");
            Add("split.empty_btn", "+ 选择其他软件", "+ Choose another app");
            Add("split.exit_split", "退出分屏", "Exit split view");
            Add("split.swap_tooltip", "切换/对调两边软件", "Swap split panes");
            Add("split.replace_left", "替换左侧应用…", "Replace left pane…");
            Add("split.replace_right", "替换右侧应用…", "Replace right pane…");
            Add("split.reset_ratio", "重置分屏比例 (50:50)", "Reset split ratio (50:50)");
            Add("split.picker_title", "选择分屏内容", "Choose Split Pane");
            Add("split.presets_header", "分屏预设", "Split Presets");
            Add("split.save_preset_btn", "+ 保存当前分屏为预设", "+ Save current split as preset");
            Add("split.single_apps_header", "单个应用", "Single Apps");
            Add("split.preset_name_prompt", "输入预设名称：", "Preset name:");
            Add("split.preset_need_both", "请先在左右两侧都放入应用后再保存预设", "Place apps on both sides before saving a preset");
            Add("split.preset_saved", "已保存分屏预设：{0}", "Saved split preset: {0}");
            Add("split.chrome_sec_header", "Chrome 网页标签分屏", "Chrome Tab Split");
            Add("split.chrome_extract_btn", "从 Chrome 提取当前网页分屏", "Extract active tab from Chrome");
            Add("split.chrome_standalone_hint", "已检测到拖出的独立 Chrome 窗口，点击即可吸附：", "Standalone Chrome window(s) detected, click to snap:");
            Add("split.chrome_extract_left", "提取当前标签页到左侧分屏", "Extract active tab to left split");
            Add("split.chrome_extract_right", "提取当前标签页到右侧分屏", "Extract active tab to right split");
            Add("split.close_ephemeral", "关闭提取出的网页分屏", "Close extracted web split");

            // Restart overlay
            Add("restart.title", "正在重启 {0}…", "Restarting {0}…");
            Add("restart.subtitle", "正在重新加载容器，请稍候", "Reloading container, please wait");

            // Dialogs: Settings
            Add("settings.title", "设置", "Settings");
            Add("settings.sec_general", "外观与布局", "Appearance & Layout");
            Add("settings.theme", "主题模式", "Theme Mode");
            Add("settings.theme_system", "跟随系统", "System");
            Add("settings.theme_light", "浅色", "Light");
            Add("settings.theme_dark", "深色", "Dark");
            Add("settings.language", "界面语言 / Language", "Language / 界面语言");
            Add("settings.lang_auto", "跟随系统", "System");
            Add("settings.lang_zh", "简体中文", "简体中文");
            Add("settings.lang_en", "English", "English");
            Add("settings.backdrop_blur", "毛玻璃效果（Backdrop Blur）", "Backdrop Blur");
            Add("settings.backdrop_blur_desc", "关闭后降级为纯色不透明背景，降低 GPU 开销并提升拖动流畅度", "Disable for solid opaque background to reduce GPU overhead");
            Add("settings.low_overhead", "轻量切换动效（低开销模式）", "Lightweight Switch Animation (Low-Overhead)");
            Add("settings.low_overhead_desc", "缩减滑动行程并缩短时长，降低高负载或集显环境开销；关闭毛玻璃或检测到掉帧时也会自动降级", "Shorten slide distance and duration for lower GPU/CPU load; also auto-engages when backdrop blur is off or frame drops occur");
            Add("settings.dock_side", "侧边栏停靠位置", "Sidebar Dock Position");
            Add("settings.dock_left", "左侧", "Left");
            Add("settings.dock_right", "右侧", "Right");

            Add("settings.sec_behavior", "启动、通知与生命周期", "Startup, Notifications & Lifecycle");
            Add("settings.autostart", "开机自动启动", "Launch at Windows startup");
            Add("settings.start_minimized", "静默启动到系统托盘", "Start minimized to tray");
            Add("settings.auto_attach", "启动时自动接管已运行窗口", "Auto-attach running windows on startup");
            Add("settings.consolidate_tray", "收拢已嵌入应用的系统托盘图标", "Consolidate embedded app tray icons");
            Add("settings.dnd", "免打扰 / 专注模式", "Do Not Disturb / Focus Mode");
            Add("settings.dnd_desc", "静默引力核内置的非紧急提示（不影响各软件原生通知与侧栏角标）", "Mute GravityCore's non-urgent built-in hints (native app notifications & sidebar badges stay enabled)");

            Add("settings.sec_performance", "休眠与内存保护", "Hibernation & Memory Protection");
            Add("settings.hibernate_enable", "启用后台休眠保护", "Enable background hibernation");
            Add("settings.hibernate_desc", "WebView2 冻结 / 原生进程 EcoQoS 与工作集裁剪，切回即时唤醒", "Suspend idle WebView2 & apply EcoQoS/memory trim to native apps");
            Add("settings.hibernate_timeout", "后台闲置超时（分钟）", "Idle timeout (minutes)");

            Add("settings.sec_shortcuts", "快捷键与圆形转盘", "Shortcuts & Radial Menu");
            Add("settings.radial_enable", "启用 Alt + 右键 紧凑圆形转盘", "Enable Alt + Right-click Radial Menu");
            Add("settings.radial_global", "允许在主窗口外全局触发圆形转盘", "Allow radial menu trigger globally");
            Add("settings.radial_global_desc", "关闭时仅在主窗口聚焦或光标位于主窗口内触发", "When off, triggers only while host window is focused or hovered");
            Add("settings.manage_shortcuts", "自定义全局快捷键…", "Customize global shortcuts…");
            Add("settings.manage_apps", "管理已接入应用…", "Manage docked apps…");

            Add("settings.sec_update", "软件更新", "Updates");
            Add("settings.auto_check_update", "启动时自动检查 GitHub 更新", "Auto-check GitHub updates on startup");
            Add("settings.auto_download_update", "发现新版本时自动下载安装包", "Auto-download installer when update is found");
            Add("settings.update_repo", "GitHub 仓库（owner/repo）", "GitHub Repository (owner/repo)");
            Add("settings.check_update_now", "立即检查更新", "Check now");

            Add("settings.sec_about", "关于引力核", "About GravityCore");
            Add("settings.about_line", "引力核 (GravityCore) v{0}  ·  开发者：{1}", "GravityCore v{0}  ·  Developer: {1}");
            Add("settings.about_copy", "Copyright (C) 2026 ClariS · MIT License", "Copyright (C) 2026 ClariS · MIT License");
            Add("settings.exit_btn", "彻底退出引力核", "Exit GravityCore");

            // Hotkeys dialog
            Add("hk.title", "全局快捷键设置", "Global Shortcuts");
            Add("hk.hint", "点击快捷键按钮后按下新的组合键（必须含 Alt/Ctrl/Shift/Win），按 Esc 取消。", "Click a shortcut button and press a new key combo (must include a modifier). Press Esc to cancel.");
            Add("hk.press_key", "请按键…", "Press key…");
            Add("hk.conflict", "快捷键冲突：{0} 已被「{1}」占用", "Conflict: {0} is already used by \"{1}\"");
            Add("hk.register_fail", "系统占用无法注册：{0}", "Occupied by system: {0}");
            Add("hk.radial_note", "紧凑圆形转盘：按住 Alt + 鼠标右键（零文字图标环）", "Radial Menu: Hold Alt + Right-Click (compact icon ring)");
            Add("hk.toggle_window", "唤起 / 隐藏主窗口", "Show / Hide main window");
            Add("hk.prev_app", "上一个应用", "Previous app");
            Add("hk.next_app", "下一个应用", "Next app");
            Add("hk.prev_app_alt", "上一个应用（备用）", "Previous app (Alt)");
            Add("hk.next_app_alt", "下一个应用（备用）", "Next app (Alt)");
            Add("hk.toggle_sidebar", "折叠 / 展开侧栏", "Toggle sidebar");
            Add("hk.open_settings", "打开设置面板", "Open settings");
            Add("hk.jump_unread", "跳转到有通知 / 待交互应用", "Jump to alert / unread app");
            Add("hk.toggle_floating_ime", "唤起 / 收起固定位置输入法兜底条", "Toggle floating IME input bar");
            Add("settings.ime_fallback_enable", "输入法无法捕捉聊天框时自动启用固定位置输入条", "Auto-open floating IME bar when chat input loses IME");
            Add("settings.ime_fallback_desc", "当外部聊天软件嵌入后出现候选框丢失或坐标异常时，先尝试 IMM32 固定坐标修正，仍异常则自动弹出原生中转输入条（也可随时按 Alt+I 手动唤起）", "First anchors IMM32 candidate window to chat bottom; if IME still fails, opens a native floating input bar (or press Alt+I anytime)");
            Add("settings.ime_auto_send", "中转输入完成后自动按回车发送（关闭则仅填入输入框）", "Auto-press Enter to send after pasting (off = paste only)");
            Add("settings.ime_auto_send_desc", "开启后在浮动输入条按 Enter 将直接粘贴并发送消息；默认关闭以防误发", "When on, Enter pastes and sends immediately; off by default to prevent accidental sends");
            Add("imebar.placeholder", "输入中文内容，Enter 填入聊天框，Shift+Enter 换行，Esc 收起", "Type here · Enter to paste · Shift+Enter newline · Esc close");
            Add("imebar.placeholder_autosend", "输入中文内容，Enter 填入并发送，Shift+Enter 换行，Esc 收起", "Type here · Enter to paste & send · Shift+Enter newline · Esc close");
            Add("imebar.send_tip", "填入聊天框 (Enter)", "Paste into chat (Enter)");
            Add("imebar.send_tip_auto", "填入并发送 (Enter)", "Paste & Send (Enter)");
            Add("imebar.mode_paste", "仅填入", "Paste");
            Add("imebar.mode_send", "填入并发送", "Auto-Send");
            Add("imebar.drag_tip", "拖动调整位置，双击恢复默认锚定", "Drag to move · Double-click to reset position");
            Add("imebar.menu_open", "唤起固定输入条 (Alt+I)", "Open Floating Input Bar (Alt+I)");
            Add("imebar.bar_btn", "输入条", "IME");
            Add("imebar.bar_btn_tip", "唤起 / 收起固定位置中文输入兜底条 (Alt+I)", "Toggle floating IME input bar (Alt+I)");
            Add("imebar.no_embedded", "当前没有已嵌入的活跃窗口", "No active embedded window");

            // Update dialog
            Add("upd.title", "检查更新", "Software Update");
            Add("upd.current_ver", "当前版本：{0}", "Current version: {0}");
            Add("upd.checking", "正在从 GitHub 检查最新版本…", "Checking GitHub for updates…");
            Add("upd.up_to_date", "当前已是最新版本 ({0})", "You are up to date ({0})");
            Add("upd.new_found", "发现新版本：{0}", "New version available: {0}");
            Add("upd.downloading", "正在下载更新… {0}%", "Downloading update… {0}%");
            Add("upd.download_btn", "立即下载并更新", "Download & Install");
            Add("upd.open_release", "打开 Release 页面", "Open Release Page");
            Add("upd.ignore_btn", "忽略此版本", "Ignore version");
            Add("upd.no_asset", "未在 Release 中找到安装包资产，请前往 Release 页面手动下载。", "No installer asset found in release. Please download manually.");
            Add("upd.err_network", "网络异常或无法访问 GitHub：{0}", "Network error accessing GitHub: {0}");
            Add("upd.err_perm", "写入或启动安装包失败（权限不足）：{0}", "Permission error writing/launching installer: {0}");
            Add("upd.err_verify", "下载的安装包校验失败（文件为空或不是有效 EXE）", "Downloaded installer failed verification");
            Add("upd.launching", "校验完成，正在启动安装程序…", "Verified. Launching installer…");

            // Manage & Add app dialogs
            Add("manage.title", "管理应用", "Manage Apps");
            Add("manage.add_btn", "+ 添加应用", "+ Add App");
            Add("manage.empty", "还没有添加任何应用", "No apps added yet");
            Add("manage.up", "上移", "Up");
            Add("manage.down", "下移", "Down");
            Add("add.title", "添加应用", "Add App");
            Add("add.tab_local", "本地程序", "Local App");
            Add("add.tab_web", "网页 / AI 应用", "Web / AI App");
            Add("add.templates", "AI 快捷模板", "AI Templates");
            Add("add.name", "显示名称", "Display Name");
            Add("add.url", "网页地址 (URL)", "Web URL");
            Add("add.path", "程序路径 (.exe)", "Executable (.exe)");
            Add("add.browse", "浏览…", "Browse…");
            Add("add.pick_window", "从当前运行窗口选取", "Pick from running windows");
            Add("add.autolaunch", "启动引力核时自动运行", "Auto-launch with GravityCore");
            Add("add.status_rule", "AI 状态指示规则", "AI Status Rule");
            Add("add.rule_auto", "自动识别", "Auto detect");
            Add("add.rule_none", "不启用 AI 角标", "None");
            Add("add.err_name", "请输入显示名称", "Please enter a display name");
            Add("add.err_url", "请输入有效的网页地址", "Please enter a valid URL");
            Add("add.err_path", "请选择程序路径或运行中的窗口", "Please choose an executable or running window");

            // Confirm exit
            Add("exit.title", "退出 引力核", "Exit GravityCore");
            Add("exit.msg", "确定要彻底退出引力核吗？已嵌入的应用窗口将被安全还原为独立窗口。", "Exit GravityCore completely? Embedded windows will be safely restored.");
            Add("exit.confirm", "彻底退出", "Exit");

            // WebView fallbacks
            Add("wv.runtime_missing", "未检测到 Microsoft Edge WebView2 运行时", "Microsoft Edge WebView2 Runtime not found");
            Add("wv.runtime_desc", "请安装免费的 Evergreen WebView2 运行时以使用内置网页容器，或改用本地程序嵌入。", "Install the free Evergreen WebView2 Runtime to use embedded web apps.");
            Add("wv.download_rt", "下载 WebView2 运行时", "Download WebView2 Runtime");
            Add("wv.load_failed", "网页容器加载失败", "Web container failed to load");
            Add("wv.retry", "重试加载", "Retry");

            // Misc status emit messages
            Add("msg.no_alert_app", "当前没有未读通知或待交互的应用", "No apps with unread notifications or pending actions");
            Add("msg.opened_ext_browser", "已在内嵌浏览器中打开外链", "Opened link in embedded browser");
            Add("msg.opened_sys_browser", "已在系统默认浏览器中打开外链", "Opened link in system default browser");
            Add("msg.returned_source_app", "已完成验证，已自动切回「{0}」", "Auth completed — returned to \"{0}\"");
            Add("msg.detached", "已将「{0}」弹出为独立窗口", "Detached \"{0}\" to standalone window");
            Add("msg.redocked", "已重新嵌入「{0}」", "Redocked \"{0}\"");
            Add("msg.hibernated", "「{0}」已进入后台休眠保护", "\"{0}\" entered hibernation");
            Add("msg.dnd_on", "免打扰模式已开启", "Do Not Disturb enabled");
            Add("msg.dnd_off", "免打扰模式已关闭", "Do Not Disturb disabled");

            // ChatWindowCollector & Sidebar Drawer
            Add("menu.chat_collector", "资料收集与打包设置...", "Collector & Packaging Settings...");
            Add("menu.pack_now", "立即打包并发送", "Package & Send Now");
            Add("menu.hide_sidebar", "从侧栏隐藏", "Hide from Sidebar");
            Add("menu.restore_sidebar", "恢复到侧栏", "Restore to Sidebar");
            Add("menu.restart_in_app", "软件内重启", "Restart in App");
            Add("menu.native_tray", "打开软件自带托盘菜单", "Open Native Tray Menu");
            Add("menu.new_window_app", "新开一个窗口", "Open New Window");
            Add("menu.win_manage", "窗口管理", "Window Management");
            Add("menu.attach_reconnect", "吸附/重连窗口", "Attach / Reconnect Window");
            Add("menu.mark_as_chat", "标记为独立聊天框", "Mark as Standalone Chat");
            Add("menu.unmark_as_chat", "取消独立聊天框标记", "Unmark as Standalone Chat");
            Add("menu.open_win_mgr", "打开窗口管理面板…", "Open Window Manager…");
            Add("menu.quit_software", "退出软件", "Quit Software");
            Add("status.embedded", "已内嵌", "Embedded");
            Add("status.detached", "已弹出", "Detached");
            Add("status.restarting", "正在重启…", "Restarting…");
            Add("status.unconnected", "未连接", "Disconnected");
            Add("msg.chat_window_not_found", "未检测到「{0}」独立聊天窗口，请先从聊天软件中单独弹出该窗口", "Standalone chat window \"{0}\" not found. Please pop out the chat window first.");
            Add("msg.tray_app_running_hidden", "「{0}」已在后台托盘运行，请先从系统托盘打开主窗口后再点击吸附", "\"{0}\" is running in the system tray. Please open its window from the tray first.");
            Add("msg.marked_as_chat", "已将「{0}」标记为独立聊天框", "Marked \"{0}\" as a standalone chat window");
            Add("msg.marked_as_app", "已将「{0}」设为普通应用窗口", "Set \"{0}\" as a regular app window");

            Add("drawer.tooltip", "已隐藏窗口抽屉", "Hidden Windows Drawer");
            Add("drawer.title", "已隐藏窗口 ({0})", "Hidden Windows ({0})");
            Add("drawer.empty", "当前没有已隐藏的窗口", "No hidden windows");
            Add("drawer.restore", "恢复", "Restore");
            Add("drawer.unread_fmt", "{0} 条新消息", "{0} new");
            Add("drawer.viewing", "查看中", "Viewing");

            Add("mail.sec_title", "自动发件邮箱授权", "Auto-Send Email Authorization");
            Add("mail.preset", "服务商预设", "Provider Preset");
            Add("mail.preset_custom", "自定义", "Custom");
            Add("mail.sender", "发件邮箱账号", "Sender Email");
            Add("mail.auth_code", "授权码 / 应用专用密码", "Auth Code / App Password");
            Add("mail.auth_saved_hint", "已安全加密保存，留空则保持不变", "Encrypted & saved. Leave blank to keep.");
            Add("mail.smtp_host", "SMTP 服务器", "SMTP Server");
            Add("mail.smtp_port", "端口", "Port");
            Add("mail.ssl", "启用 SSL/TLS", "Enable SSL/TLS");
            Add("mail.test_btn", "测试发件授权", "Test Authorization");
            Add("mail.testing", "正在测试连接…", "Testing…");
            Add("mail.test_ok", "授权测试成功，已发送测试邮件至发件箱", "Success! Test email sent to sender inbox.");
            Add("mail.test_fail", "测试失败：{0}", "Test failed: {0}");
            Add("mail.addr_book", "收件邮箱地址簿", "Recipient Address Book");
            Add("mail.add_addr", "添加", "Add");
            Add("mail.remove_addr", "删除", "Remove");
            Add("mail.addr_placeholder", "输入常用收件邮箱", "Enter recipient email");
            Add("mail.save_btn", "保存发件设置", "Save Mail Settings");
            Add("mail.saved", "发件授权设置已保存", "Mail settings saved");
            Add("mail.note_tls", "注：.NET SMTP 支持 STARTTLS（Gmail/QQ/Outlook 推荐 587，163 推荐 25）。", "Note: .NET SMTP uses STARTTLS (587 for Gmail/QQ/Outlook, 25 for 163).");

            Add("collector.title", "资料收集与打包设置 · {0}", "Collector Settings · {0}");
            Add("collector.enable", "启用资料收集", "Enable Data Collection");
            Add("collector.enable_desc", "仅开启后才启动文字扫描、目录监听与定时打包", "Background scanning, watchers and schedules run only when enabled");
            Add("collector.toast_enable", "后台/隐藏时新消息托盘提醒", "New message tray alerts when background/hidden");
            Add("collector.scroll_preload", "打包前轻滚窗口辅助加载图片", "Gently scroll window to preload images before packing");
            Add("collector.watch_dirs", "监听目录列表（图片、文档、PDF、录音）", "Watched Directories (images, docs, PDF, audio)");
            Add("collector.add_dir", "+ 添加目录", "+ Add Folder");
            Add("collector.remove_dir", "移除", "Remove");
            Add("collector.no_dirs", "暂未添加监听目录（仍可单独收集文字）", "No folders added (text collection still works)");
            Add("collector.autobind_waiting", "等待群内出现新照片以自动锁定微信图片目录…", "Waiting for a new photo in chat to auto-lock WeChat image folder…");
            Add("collector.autobind_bound", "已自动绑定：{0}", "Auto-bound: {0}");
            Add("collector.autobind_no_root", "未探测到微信图片缓存根目录，请先登录微信或手动添加目录", "WeChat cache root not detected. Sign in to WeChat or add a folder manually.");
            Add("collector.autobind_pending_enable", "开启「启用资料收集」并保存后，群内出现新照片将自动锁定目录", "Enable data collection and save to auto-lock folder when a new photo arrives.");
            Add("collector.v2_key_title", "微信 4.x V2 图片解密密钥（可选，16 位）", "WeChat 4.x V2 Image AES Key (optional, 16 chars)");
            Add("collector.v2_key_desc", "新版微信 4.x 加密 .dat 图片（V2 格式）需要填写账号对应的 16 位 AES 密钥方可自动解密；留空时仅跳过 V2 图片，不注入微信进程。", "Newer WeChat 4.x V2 encrypted .dat images require your account's 16-char AES key to decode automatically. Leave blank to skip V2 images without process injection.");
            Add("collector.v2_key_placeholder", "输入 16 位 AES 密钥（或 32 位 Hex）", "Enter 16-char AES key (or 32-char hex)");
            Add("collector.v2_key_saved", "微信 V2 解密密钥已保存", "WeChat V2 AES key saved");
            Add("collector.enable_desc_wdg", "仅对该独立弹出并嵌入引力核的微信群窗口，按所属账号 + 目标群 talker 精准采集（防双开串号/串群）", "Captures only this popped-out embedded chat window, isolated by account + talker ID");
            Add("collector.enable_desc_not_chat", "当前窗口不是独立聊天窗口（WindowRole != Chat），禁止无差别监听主微信全部群聊；请先将目标群单独弹出成独立窗口并嵌入引力核", "Only standalone embedded Chat windows (WindowRole == Chat) may enable capture");
            Add("collector.enable_desc_master_off", "当前全局总开关已关闭；开启本开关将同时启用全局资料收集", "Global switch is currently off; turning this on enables it too");
            Add("collector.wdg_sec_title", "wechat_decrypt_go 本地只读解密与目标群绑定", "wechat_decrypt_go Local Read-Only Decryption & Target");
            Add("collector.wdg_test_btn", "刷新群列表 / 测试连接", "Refresh Groups / Test");
            Add("collector.wdg_extract_btn", "提取密钥（管理员）", "Extract Keys (Admin)");
            Add("collector.wdg_start_btn", "启动本地服务", "Start Service");
            Add("collector.wdg_account_lbl", "所属微信账号 / 实例（防双开串号）", "WeChat Account / Instance");
            Add("collector.wdg_http_url", "HTTP / SSE 服务地址（按账号自动分配端口）", "HTTP / SSE Service URL (per-account port)");
            Add("collector.wdg_target_group", "目标群 ID（talker）/ 群名称", "Target Group ID (talker) / Name");
            Add("collector.wdg_group_hint", "点击「刷新群列表 / 测试连接」可直接下拉选择群聊；仅放行匹配「当前账号 + 目标群」的消息", "Click Refresh Groups to pick a group; only matched account + talker messages are saved");
            Add("collector.wdg_status_offline", "未连接，请确认已提取密钥并启动该账号的本地解密服务", "Disconnected — extract keys and start the local decrypt service");
            Add("collector.wdg_status_connecting", "正在连接 wechat_decrypt_go SSE 事件流…", "Connecting to wechat_decrypt_go SSE stream…");
            Add("collector.wdg_status_connected", "已连接 wechat_decrypt_go 实时解密流", "Connected to wechat_decrypt_go SSE stream");
            Add("collector.wdg_testing", "正在探测健康状态并拉取会话列表…", "Checking health and fetching sessions…");
            Add("collector.wdg_test_ok", "已连接 {0} · 获取到 {1} 个会话", "Connected ({0}) · {1} session(s)");
            Add("collector.wdg_role_warning", "安全边界保护：请先在微信中将该目标群「单独弹出为独立窗口」并嵌入引力核（标记为 Chat 独立聊天窗），严禁监听整个主微信客户端。", "Boundary rule: Pop out the target group as a standalone window and dock it as Chat first.");
            Add("cc.wdg_card_title", "wechat_decrypt_go 本地只读解密（仅识别已嵌入引力核的微信）", "wechat_decrypt_go Local Decrypt (Embedded WeChat Only)");
            Add("cc.wdg_refresh_accounts", "刷新已嵌入窗口", "Refresh Embedded");
            Add("settings.cat_appearance", "外观与界面", "Appearance");
            Add("settings.cat_general", "常规与窗口", "General & Window");
            Add("settings.cat_mail_collect", "邮件与收集", "Mail & Collector");
            Add("settings.cat_about", "更新与关于", "Updates & About");
            Add("collector.schedules", "打包时间段（按系统本地时间，初始为空）", "Schedule Slots (local time, empty by default)");
            Add("collector.add_slot", "+ 添加时段", "+ Add Slot");
            Add("collector.edit_slot", "保存修改", "Update");
            Add("collector.del_slot", "删除", "Delete");
            Add("collector.no_slots", "暂未配置定时打包时段，可随时添加或使用右键手动打包", "No schedules configured. Add one below or pack manually.");
            Add("collector.start_time", "开始", "Start");
            Add("collector.end_time", "结束", "End");
            Add("collector.silent", "静默打包（不弹窗直接发送）", "Silent mode (auto-pack without prompt)");
            Add("collector.recipient", "目标收件邮箱（可从地址簿选择或直接输入）", "Recipient Email (pick from book or type custom)");
            Add("collector.recipient_hint", "留空时仅在本地保存归档 zip，不发送邮件", "Leave blank to save local zip archive only");
            Add("collector.archive_dir", "本地归档保存目录", "Local Archive Directory");
            Add("collector.browse", "浏览…", "Browse…");
            Add("collector.retention_days", "自动清理天数", "Retention Days");
            Add("collector.pack_now", "立即打包并发送", "Pack & Send Now");
            Add("collector.save", "保存设置", "Save");
            Add("collector.cancel", "取消", "Cancel");
            Add("collector.invalid_time", "请输入有效的 HH:mm 时间格式（如 09:00、22:30）", "Enter valid HH:mm time (e.g. 09:00, 22:30)");
            Add("collector.slot_silent_tag", "静默", "Silent");
            Add("collector.slot_prompt_tag", "弹窗询问", "Prompt");
            Add("collector.bar_collecting", "正在收集", "Collecting");
            Add("collector.bar_waiting", "等待连接", "Waiting");
            Add("collector.bar_connecting", "连接中…", "Connecting…");
            Add("collector.bar_no_target", "未绑定目标群", "No group bound");
            Add("collector.bar_error", "采集异常", "Capture error");
            Add("collector.bar_stats_fmt", "本时段已捕获：{0} 条消息 | {1} 张图片 | {2} 个文件", "Captured this period: {0} msgs | {1} images | {2} files");
            Add("collector.bar_since_fmt", "自 {0} 起", "Since {0}");
            Add("collector.bar_since_next_fmt", "自 {0} 起 · 下次打包 {1}", "Since {0} · Next pack {1}");
            Add("collector.bar_pack_now", "立即打包", "Pack & Send");
            Add("collector.bar_packing", "打包中…", "Packing…");
            Add("collector.bar_pack_tip", "立即打包并发送本时段已捕获的聊天记录与文件", "Pack and send messages & files captured in this period now");
            Add("collector.split_disabled", "已开启资料收集的聊天窗口不支持分屏显示", "Chat windows with data collection enabled cannot enter split view");

            Add("prompt.title", "即将收集打包 · {0}", "Scheduled Pack · {0}");
            Add("prompt.body", "时段 {0} - {1} 即将结束，超时将自动打包发送。", "Window {0} - {1} is ending soon. Will auto-pack at timeout.");
            Add("prompt.countdown", "倒计时 {0}", "Countdown {0}");
            Add("prompt.pack_btn", "立即点开图片并收集打包", "Preload & Pack Now");
            Add("prompt.skip_btn", "跳过本次", "Skip");

            Add("toast.chat_msg_count", "{0} · {1} 条新消息", "{0} · {1} new message(s)");
            Add("toast.mail_sent", "「{0}」资料已打包并发送（{1} 个分包）", "\"{0}\" packed and sent ({1} zip part(s))");
            Add("toast.mail_failed", "「{0}」邮件发送失败，本地归档已保留", "\"{0}\" email failed; local archive kept");
            Add("toast.retry_send", "重试发送", "Retry Send");
            Add("toast.open_dir", "打开归档目录", "Open Folder");
            Add("toast.no_new_data", "「{0}」本时段无新资料，已跳过打包", "\"{0}\" has no new data; skipped");
            Add("toast.pack_started", "正在为「{0}」收集并打包资料…", "Collecting & packing \"{0}\"…");
            Add("toast.archive_saved_no_mail", "「{0}」已归档至本地（未配置发件/收件邮箱）", "\"{0}\" archived locally (email not configured)");
            Add("toast.collector_enabled_tag", "收集中", "Collecting");
            Add("toast.collector_dnd_tag", "收集中 · 免打扰", "Collecting · DND");
            Add("toast.collector_paused_tag", "已隐藏", "Hidden");
            Add("toast.wechat_autobind_title", "微信图片目录已自动绑定", "WeChat Image Folder Bound");
            Add("toast.wechat_autobind_ok", "已自动识别并绑定「{0}」的图片缓存目录", "Auto-detected and bound image cache folder for \"{0}\"");
            Add("toast.wechat_autobind_ok_with_file", "已自动绑定「{0}」的图片缓存与同账号文件目录", "Auto-bound image cache & account file folder for \"{0}\"");

            // Chat collection master control, heartbeat mailer & IMAP remote commands (v1.2.6)
            Add("cc.sec_title", "聊天软件收集与远程控制", "Chat Collection & Remote Control");
            Add("cc.master_enable", "启用聊天软件资料收集与远程打包功能", "Enable chat data collection & remote packaging");
            Add("cc.master_desc", "关闭后将一并停用定时心跳、打包与邮箱指令识别，零后台开销", "Disables scheduled heartbeats, packaging, and email command polling with zero background overhead");
            Add("cc.hb_title", "离开电脑 · 定时状态心跳", "Away Mode · Scheduled Status Heartbeat");
            Add("cc.hb_enable", "启用定时状态心跳邮件", "Enable scheduled status heartbeat emails");
            Add("cc.hb_start", "开始时间", "Start Time");
            Add("cc.hb_end", "结束时间", "End Time");
            Add("cc.hb_cross_hint", "按系统本地时间判定，支持跨午夜区间（如 22:00 ～ 08:00）", "Uses local system time; cross-midnight ranges supported (e.g. 22:00 - 08:00)");
            Add("cc.hb_interval", "发送间隔（分钟，最小 5）", "Interval (minutes, min 5)");
            Add("cc.hb_recipient", "收件邮箱（留空默认发往发件邮箱自身）", "Recipient Email (blank sends to sender email)");
            Add("cc.hb_on_error", "发生异常时立即报警（15 分钟冷却）", "Send immediate alert on error (15-min cooldown)");
            Add("cc.hb_only_change", "仅在状态变化或异常时发送", "Only send when status changes or on error");
            Add("cc.hb_test_btn", "立即发送一封状态测试信", "Send Test Heartbeat Now");
            Add("cc.hb_testing", "正在发送状态测试信…", "Sending test heartbeat…");
            Add("cc.hb_test_ok", "状态测试信已发送成功", "Test heartbeat email sent");
            Add("cc.hb_test_fail", "状态测试信发送失败：{0}", "Test heartbeat failed: {0}");
            Add("cc.cmd_title", "远程邮件指令遥控（IMAP）", "Remote Email Commands (IMAP)");
            Add("cc.cmd_enable", "允许远程邮件指令查询与立即打包（IMAP）", "Allow remote email query & pack commands (IMAP)");
            Add("cc.cmd_desc", "主题含 [GC:状态] / [GC:打包] / [GC:打包 群名] 可遥控；仅响应白名单，零 AI Token 消耗。", "Subject tags [GC:STATUS] / [GC:PACK] / [GC:PACK group]; whitelist only, zero AI tokens.");
            Add("cc.imap_toggle_show", "展开 IMAP 服务器设置", "Show IMAP Server Settings");
            Add("cc.imap_toggle_hide", "收起 IMAP 服务器设置", "Hide IMAP Server Settings");
            Add("cc.imap_server", "IMAP 服务器", "IMAP Server");
            Add("cc.imap_port", "端口（默认 993）", "Port (default 993)");
            Add("cc.save_btn", "保存收集与远程设置", "Save Control Settings");
            Add("cc.saved", "收集与远程控制设置已保存", "Control settings saved");
            Add("cc.invalid_time", "时间格式需为 HH:mm（已自动修正为默认值）", "Time must be HH:mm (reverted to default)");

            // Optional Gemini CLI auto-summary plugin (v1.3.3)
            Add("gemini_cli.sec_title", "Gemini CLI 打包自动摘要（可选）", "Gemini CLI Auto-Summary (Optional)");
            Add("gemini_cli.enable", "打包前自动生成本时段摘要与表格汇总", "Auto-generate summary & tables before zipping");
            Add("gemini_cli.enable_desc", "仅喂入纯文本聊天记录及 ≤64KB 小体积文本/表格；默认关闭，未安装 CLI 时零开销且绝不阻塞打包。", "Feeds chat text & small (<=64KB) text/CSV files only. Off by default; zero overhead and never blocks packaging.");
            Add("gemini_cli.path_lbl", "CLI 可执行文件路径（留空默认探测 gemini-api / gemini-api-cli）", "CLI Executable Path (blank auto-probes gemini-api / gemini-api-cli)");
            Add("gemini_cli.browse", "浏览…", "Browse…");
            Add("gemini_cli.model_lbl", "模型名称（默认轻量 Flash 省额度）", "Model Name (lightweight Flash default)");
            Add("gemini_cli.prompt_lbl", "摘要提示词模板（通过 UTF-8 标准输入传递）", "Summary Prompt Template (passed via UTF-8 stdin)");
            Add("gemini_cli.save_btn", "保存摘要设置", "Save Summary Settings");
            Add("gemini_cli.check_btn", "检测 CLI", "Check CLI");
            Add("gemini_cli.checking", "正在检测本地 Gemini CLI…", "Checking local Gemini CLI…");
            Add("gemini_cli.reset_btn", "恢复默认提示词", "Reset Default Prompt");
            Add("gemini_cli.saved", "Gemini CLI 摘要设置已保存", "Gemini CLI summary settings saved");
            Add("gemini_cli.reset_done", "已恢复默认提示词模板并保存", "Default prompt template restored and saved");
            Add("gemini_cli.auth_note", "认证方式完全复用本机 gemini-api 环境变量或系统密钥链（GEMINI_API_KEY / gemini-api configure）。", "Authentication reuses your local gemini-api environment variable or OS keychain.");

            // Collector & status notifications (v1.2.5: embedded app tray toast forwarding removed)
        }

        private static void InitEn()
        {
            // Populated via Add() in InitZh()
        }
    }
}
