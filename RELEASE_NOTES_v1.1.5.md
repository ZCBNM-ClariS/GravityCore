# 引力核 GravityCore v1.1.5 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.1.5** 是一次全面的里程碑版本更新，汇总了自 `v1.0.2` 以来的核心架构升级、交互打磨、代理状态配色优化与全新深色无边框安装程序重绘。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 四角状态角标统一分工规范全面升级
- **FlClash / Clash / Mihomo 代理状态迁移至右上角（持续性状态专位）**：
  - **右上角（持续性模式 / 开关状态，悬停底部分屏按钮时常驻显示，右下角自动清空隐藏）**：
    - **已开启代理（系统代理 / TUN 模式）**：**蓝色圆点（`#3B82F6`）**（Tooltip 区分「系统代理中」/「TUN 模式」）。
    - **未开启代理 / 待机**：新增**红色圆点（`#EF4444`）**（Tooltip「未开启代理」）。
    - **代理异常 / 本机断网**：保留**黄色圆点（`#EAB308`）**。
  - **左上角运行状态**：保留绿点（`#22C55E`）/ 灰点（`#6B7280`）。
  - 扩展支持 `FlClashCore`、`verge-mihomo`、`mihomo`、`clash-meta`、`clash-verge`、`clash-nyanpasu`、`clash-core`、`clash-win64`、`clash-rs`、`clash` 等内核进程与 `Mihomo` 虚拟网卡，并在本地端口可达时避免误报异常。
- **可扩展 AI 状态规则引擎（右下角瞬时状态）**：内置 Antigravity、Gemini、ChatGPT、Claude、DeepSeek、Kimi 等状态探测规则（工作中转圈 Spinner、等待交互黄点、完成蓝点）。
- **嵌入浏览器状态与深色托盘通知卡片**：左下角青蓝色下载进度环 + 箭头、右下角红色未读数字角标，以及右下角轻量深色通知提醒卡片（含网站 Favicon、标题/域名与条数；零配置原生监测，亦附可选 `browser_extension/` 伴侣扩展）。

### 2. 窗口聚合、动效与高分屏体验打磨
- **短行程阻尼滑入动效（`CubicOut`）**：平滑切换无生硬回弹，侧栏选中圈顺滑跟移；新增「轻量切换动效（低开销模式）」，关闭毛玻璃或掉帧时自动降级。
- **全屏/最大化无白边 & IME 精准跟随**：启用 `Per-Monitor V2` DPI 感知，通过 `SyncScreenPos` 实时同步嵌入子窗口屏幕坐标，确保多屏/高分屏下输入法候选框精准跟随。
- **毛玻璃自由开关**：关闭时调用 `DisableBackdrop` 降级纯色背景，降低 GPU 开销。
- **侧栏停靠与分屏预设**：支持左/右停靠切换、滚轮滑动、拖拽排序、对称左右分屏按钮（含悬停防误触延迟）、拖出吸附分屏，以及空屏补位弹窗与托盘预设菜单。

### 3. 效率闭环机制
- **自定义全局快捷键 & 紧凑圆形转盘**：默认 `Alt + Space`、`Alt + ↑/↓ (Q/E)`、`Alt + 1~9`、`Alt + B`、`Alt + ,`、`Alt + U`；新增 **`Alt + 鼠标右键`** 纯图标紧凑圆形转盘（支持全局/仅主窗口开关）。
- **外链投递优先级与双向跳转闭环**：优先在内置嵌入浏览器中打开外链，支持 OAuth 登录、本地回环及自定义协议回调后自动切回来源软件。
- **体验与稳定性增强**：跨应用拖拽悬停切换、应用内重启纯黑转圈加载遮罩、后台休眠与内存保护模式（WebView2 冻结 + EcoQoS / 工作集裁剪）、免打扰/专注模式、单实例保护、开机自启与静默启动到托盘。

### 4. 内置更新、双语界面与全新深色无边框安装程序
- **全新深色圆角一体化安装程序（`GravityCoreSetup.cs`）**：
  - 移除原生纯白标题栏，改为 `#0F1117` 深色圆角无边框窗口 + 可拖动顶部栏（小图标 + 弱化标题 + `EN / 中` 切换 + 深色最小化/关闭按钮）。
  - 蓝紫微光大图标底衬、柔和半透明升级胶囊条（蓝色圆点提示）、圆角深色路径框与 4 项自定义蓝标圆角复选框（移除冗余「覆盖旧版本」选项，默认平滑覆盖升级并保留配置）。
  - `6px` 圆角亮蓝渐变进度条与全程统一的深色圆角自定义弹窗（`DarkDialog`）。
  - 底层 PE 文件属性统一署名 **`ClariS`**。
- **内置 GitHub 自动更新检查**、**中/英双语即时切换**。
- **禁用 Gemini 宽屏补丁**：保留内置 WebView2 容器与 Gemini 原生布局宽度，消除 DOM 扫描开销与样式冲突。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.1.5.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：旧版本用户直接双击运行即可安全退出旧实例并覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 即可免 Visual Studio 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.1.5** is a milestone release consolidating major architecture upgrades, fluid window-hosting polish, refined proxy status colors, and a completely redesigned frameless dark installer. All binaries and metadata are consistently signed **`ClariS`**.

### 1. Four-Corner Smart Status Badge System
- **Proxy Badge Moved to Top-Right (Persistent Mode Slot) & Broad Core Support**:
  - **Top-right (persistent mode / switch status — stays visible when bottom split buttons hover; bottom-right cleared to avoid duplication)**:
    - **Proxy Active (System Proxy / TUN)**: **Blue dot (`#3B82F6`)** (tooltip distinguishes System Proxy vs. TUN mode).
    - **Proxy Off / Standby**: **Red dot (`#EF4444`)** (tooltip "Proxy off").
    - **Proxy Error / Offline**: **Yellow dot (`#EAB308`)** preserved.
  - **Top-left Running/Stopped dots** (`#22C55E` / `#6B7280`) unchanged.
  - Supports `FlClashCore`, `verge-mihomo`, `mihomo`, `clash-meta`, `clash-verge`, `clash-nyanpasu`, `clash-core`, `clash-win64`, `clash-rs`, `clash`, and `Mihomo` virtual adapters, avoiding false errors when the local proxy port is reachable.
- **Extensible AI Status Rules (Bottom-right Transient Slot)**: Built-in rules for Antigravity, Gemini, ChatGPT, Claude, DeepSeek, and Kimi (working spinner, waiting yellow dot, done blue dot).
- **Embedded Browser Badges & Dark Tray Toasts**: Cyan bottom-left download ring, red bottom-right unread badge, and compact dark toast cards (zero-config native monitoring + optional `browser_extension/`).

### 2. Fluid Window Hosting & High-DPI Polish
- **Short-travel `CubicOut` damped slide transitions** with gliding sidebar selection ring and a Low-Overhead mode (auto-engages when blur is off or frame drops occur).
- **Borderless fullscreen/maximize** fix, **`Per-Monitor V2` DPI awareness**, and **`SyncScreenPos`** updates for accurate IME/TSF candidate tracking across multi-monitor/high-DPI setups.
- **Optional Backdrop Blur** (`DisableBackdrop` fallback for lower GPU usage), **Left/Right sidebar docking**, scroll & drag-to-reorder, symmetric hover split buttons, drag-to-snap split, and **Split Presets**.

### 3. Productivity & Workflow Loops
- **Customizable global hotkeys** (`Alt + Space`, `Alt + ↑/↓ (Q/E)`, `Alt + 1~9`, `Alt + B`, `Alt + ,`, `Alt + U`) and **`Alt + Right-Click` compact icon-only radial menu**.
- **Smart Link Routing & OAuth round-trip** (prioritizes embedded browser and returns to the source app after OAuth / loopback / custom scheme callbacks).
- **Drag-hover cross-app switching**, **in-pane dark restart spinner overlay**, **background hibernation & EcoQoS memory protection**, **Do Not Disturb mode**, close-to-tray, single-instance guard, startup launch, and silent start-to-tray.

### 4. Auto-Updater, Bilingual UI & Frameless Dark Installer
- **Redesigned Frameless Dark Installer (`GravityCoreSetup.cs`)**: Rounded `#0F1117` window with draggable header (`EN / 中文`, minimize, close), soft blue-indigo icon glow, subtle upgrade capsule banner, rounded dark path input, 4 custom blue-accent checkboxes (redundant overwrite checkbox removed — upgrades always safely replace binaries and preserve config), slim `6px` gradient progress bar, and unified custom dark dialogs (`DarkDialog`).
- **Built-in GitHub auto-updater** and **instant Chinese/English switching**.
- **Gemini widescreen patch disabled** to preserve native WebView2 width without DOM scanning overhead.

---

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.1.5.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over any previous installation — existing apps, split presets, hotkeys, and WebView2 sessions are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
