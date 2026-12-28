<div align="center">

# 引力核（GravityCore）

**基于 WPF + Win32 + WebView2 构建的 Windows 桌面端多应用聚合工作台**

简体中文 | [English](README_EN.md)

[![Version](https://img.shields.io/badge/version-v1.2.3-3B82F6.svg)](https://github.com/ZCBNM-ClariS/GravityCore/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(x64)-0078D6.svg)](#系统要求)
[![Framework](https://img.shields.io/badge/.NET-Framework%204.x%20(C%23%205.0)-512BD4.svg)](#从源码构建)
[![License](https://img.shields.io/badge/license-MIT-22C55E.svg)](LICENSE)

</div>

---

## 项目简介

**引力核（GravityCore）**（开发者：**ClariS**）是一款面向 Windows 10 / Windows 11 (x64) 的轻量级多应用聚合工作台。它通过 **WPF + Win32（`SetParent` / `SetWindowPos`）+ Microsoft Edge WebView2** 双模式架构，将常用桌面原生软件与网页应用统一纳管在一个极简深色侧栏窗口中，提供低延迟切换、实时状态角标、分屏协作、外链闭环与全局快捷键效率体验。

- **开源协议**：[MIT License](LICENSE)（Copyright © 2026 ClariS）
- **免 Visual Studio 构建**：直接使用 Windows 自带的 `.NET Framework 4.x csc.exe`（C# 5.0）一键编译主程序与单文件安装程序

---

## 核心功能全景

### 1. 四角状态角标智能指示系统

将应用头像解耦为独立的 `AppAvatarBadge` WPF 组件，按状态性质明确划分四个角落，统一覆盖**主侧栏（折叠/展开）**、**沉浸全屏悬浮栏**、**系统托盘悬停卡片**与**分屏选择窗**；各角标均配备与所在表面同色的不透明实心圆形底座（视觉挖空隔离选中环），在深/浅色背景下均清晰可辨：

| 应用类别 | 位置 | 状态与颜色 | 说明 |
| :--- | :--- | :--- | :--- |
| **所有应用** | 左上角 | 绿点 `#22C55E` / 灰点 `#6B7280` | 运行中 / 未启动（外圈高亮环表示当前激活应用） |
| **代理与持续开关类**<br/>（FlClash / Clash / Mihomo 等） | **右上角** | 蓝点 `#3B82F6` | 已开启代理（系统代理 / TUN 虚拟网卡模式，Tooltip 区分显示） |
| **代理与持续开关类** | **右上角** | 红点 `#EF4444` | 未开启代理 / 待机断开 |
| **代理与持续开关类** | **右上角** | 黄点 `#EAB308` | 代理异常 / 本机断网（悬停底部分屏按钮时右上角常驻显示） |
| **AI 工具**<br/>（Antigravity、Gemini 及可扩展规则） | 右下角 | 蓝色旋转圆环 | 工作中（生成 / 思考 / 执行工具） |
| **AI 工具** | 右下角 | 黄点 `#EAB308` | 等待交互（等待确认 / 权限 / 登录） |
| **AI 工具** | 右下角 | 蓝点 `#3B82F6` | 任务完成 / 新结果待查看（后台常亮，切回即清；前台短闪 3 秒淡出） |
| **外部嵌入浏览器**<br/>（Chrome / Chromium 类） | 右下角 | 红色数字胶囊角标 | 未读通知数（`99+` 封顶），受免打扰模式控制 |
| **外部嵌入浏览器** | 左下角 | 青蓝色进度环 + 箭头 | 实时下载进度环（未知总大小时平滑旋转） |

- **可扩展 AI 状态规则（`AiStatusProviders.cs`）**：内置 Antigravity（官方全局 Hook `scripts/gravitycore_status_hook.js`）、Google Gemini（原生日志尾读 + WebView2 DOM 探测）、ChatGPT / OpenAI、Claude、DeepSeek、Kimi / Moonshot 与代理工具规则，支持自定义匹配规则。
- **代理内核广泛兼容（`AppStatusMonitor.cs`）**：纯本地零外网流量探测，兼容 `FlClashCore`、`verge-mihomo`、`verge-mihomo-alpha`、`mihomo`、`mihomo-alpha`、`clash-meta`、`clash-verge`、`clash-nyanpasu`、`clash-core`、`clash-win64`、`clash-rs`、`clash` 等常见内核进程名与 `Wintun` / `Meta Tunnel` / `Mihomo` 网卡；若代理已开启且本地端口 TCP 连通，避免误报异常。
- **浏览器零配置监测 + 托盘深色通知卡片（`BrowserMonitorService.cs` / `TrayToastWindow.cs`）**：默认无需安装扩展即可监测下载与未读通知，右下角弹出深色轻量提醒卡片（含网站 Favicon、标题/域名与通知条数，点击直达对应应用）；同时提供可选伴侣扩展 `browser_extension/` 推送精确进度。

### 2. 流畅窗口聚合与交互体验

- **短行程阻尼滑入切换动效（`SlideTransitionOverlay.cs`）**：采用无生硬回弹的 `CubicOut` 阻尼滑入与侧栏选中圈平滑滑动；提供「轻量切换动效（低开销模式）」，在关闭毛玻璃或检测到掉帧时也会自动降级。
- **全屏/最大化无白边与高分屏 IME 精准跟随**：启用 `Per-Monitor V2` DPI 感知，修复全屏/最大化场景白边；通过 `SyncScreenPos` 实时刷新嵌入子窗口屏幕坐标，确保多屏与高分屏下输入法（IME/TSF）候选框精准跟随光标。
- **毛玻璃效果自由开关**：可随时开关 Backdrop Blur，关闭后调用 `DisableBackdrop` 降级为纯色不透明背景，显著降低 GPU 开销并提升拖动流畅度。
- **侧边栏停靠与自由操控**：
  - 支持侧边栏**左侧 / 右侧**停靠位置自由切换。
  - 支持折叠/展开、内部滚轮上下滑动、**拖拽自由排序**（带实时插入指示线，同步更新快捷键与托盘卡片顺序）。
  - 右键快捷菜单支持：**应用内重启**、**弹出为独立窗口 / 重新嵌入主窗口**、**静音 / 取消静音**、**退出应用**、**从侧栏移除**；网页容器额外支持刷新页面、开发者工具、在浏览器中打开。
- **分屏与工作区预设（`EmptySplitPlaceholder.cs` / `SplitPickerDialog.cs`）**：
  - 图标两侧（左下 / 右下）对称分屏按钮，自带悬停防误触延迟。
  - 支持从侧栏直接拖出至主界面左右半边吸附分屏。
  - 空屏补位弹窗与托盘菜单均内置**分屏预设**，支持保存当前左右组合并一键切换。

### 3. 效率与闭环机制

- **自定义全局快捷键 & 紧凑圆形转盘（`HotkeyManager.cs` / `RadialMenuWindow.cs`）**：
  - 全部快捷键可在设置面板中可视化录制并自动检测冲突。
  - 按住 **`Alt + 鼠标右键`** 在指针位置呼出纯图标紧凑圆形转盘（支持仅主窗口内或全局触发开关）。
- **全局外链打开优先级与双向跳转闭环（`LinkRedirectRouter.cs`）**：
  - 优先将外链投递到内嵌浏览器并自动切换视图；无内嵌浏览器时回退到系统默认浏览器。
  - 支持 OAuth 登录、本地回环回调与自定义协议（如 `tg://`、`weixin://` 等）完成后自动切回来源应用。
- **跨应用拖拽悬停切换**：拖拽文件或文本经过侧栏图标并短暂停留即可自动切换至目标应用完成投递。
- **应用内重启纯黑转圈加载遮罩（`RestartOverlayWindow.cs`）**：重启原生应用或 WebView2 容器时平滑覆盖纯黑加载动画，避免窗口重建过程闪烁。
- **后台休眠与内存保护（`HibernationManager.cs`）**：闲置超时的后台应用自动执行 WebView2 冻结或原生进程 EcoQoS 与工作集裁剪，切回时即时唤醒；存在活跃任务、代理中、下载中或白名单应用自动豁免。
- **免打扰 / 专注模式**：一键屏蔽所有内嵌浏览器未读红点与右下角弹窗提醒。
- **窗口生命周期与系统集成**：关闭最小化到系统托盘、单实例保护、开机自启与静默启动到托盘、记忆上次活跃应用与分屏比例，以及系统托盘悬停控制卡片（含原生托盘右键菜单透传）。

### 4. 内置设置、双语切换与现代安装程序

- **GitHub 自动更新（`UpdateService.cs` / `UpdateDialog.cs`）**：内置 TLS 1.2 更新检查与一键下载校验启动安装包，支持自定义 GitHub 仓库、自动检查与自动下载开关。
- **中 / 英双语即时切换（`Localization.cs`）**：支持「跟随系统 / 简体中文 / English」实时切换，覆盖主界面、菜单、弹窗与安装程序。
- **禁用 Gemini 宽屏补丁**：自 v1.1.x 起默认禁用宽屏 CSS/JS 注入补丁，保留内置 WebView2 容器与 Gemini 原生布局宽度，消除冗余 DOM 扫描开销与样式冲突。
- **全新一体化深色无边框安装程序（`installer/GravityCoreSetup.cs`）**：
  - 移除原生纯白标题栏，采用 `#0F1117` 深色圆角无边框一体化窗口与可拖动顶部栏（小图标 + 弱化标题 + `EN / 中` 切换 + 自定义最小化/关闭按钮）。
  - 蓝紫微光大图标底衬、柔和半透明升级胶囊条（左侧蓝色圆点提示）、圆角深色路径输入框与 4 项自定义蓝标圆角复选框（桌面快捷方式、开始菜单快捷方式、开机自启、安装后立即启动）。
  - `6px` 圆角亮蓝渐变细进度条与全程统一的深色圆角自定义弹窗（`DarkDialog`）。
  - 默认平滑覆盖升级并安全退出旧实例、完整保留全部应用/预设/配置；底层 PE 文件属性统一署名 **`ClariS`**。

---

## 默认快捷键一览

| 快捷键 | 功能 |
| :--- | :--- |
| `Alt + Space` | 唤起 / 隐藏主窗口 |
| `Alt + ↑` / `Alt + Q` | 切换到上一个应用 |
| `Alt + ↓` / `Alt + E` | 切换到下一个应用 |
| `Alt + 1 ~ 9` | 按侧栏顺序直达对应应用 |
| `Alt + B` | 折叠 / 展开侧栏 |
| `Alt + ,` | 打开设置面板 |
| `Alt + U` | 跳转到有未读通知 / 待交互的应用 |
| `Alt + 鼠标右键` | 呼出紧贴鼠标指针的紧凑圆形转盘 |

> 以上全局快捷键均可在「设置 → 自定义全局快捷键…」中修改，并自动保存持久化。

---

## 系统要求

- **操作系统**：Windows 10 / Windows 11（64 位 x64）
- **运行框架**：`.NET Framework 4.x`（Windows 10 / 11 系统自带）
- **网页容器依赖**：Microsoft Edge **WebView2 Runtime**（Windows 11 默认已内置；未安装时程序将内置中文引导提示）

---

## 快速开始

### 方式一：下载安装包（推荐）

1. 前往 [GitHub Releases](https://github.com/ZCBNM-ClariS/GravityCore/releases) 下载单文件安装包 **`GravityCore_Setup_v1.2.3.exe`**。
2. 双击运行安装程序：
   - 首次安装：点击 **「立即安装」** 即可部署到所选目录（支持自由选择安装路径）。
   - 旧版升级：安装程序会自动检测旧版并显示为 **「覆盖升级」**，安全退出旧实例并完整保留原有应用、分屏预设与配置。
3. （可选）如需启用 Antigravity 实时工作状态角标（需已安装 Node.js），可在仓库目录运行：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\install_antigravity_hook.ps1
   ```
4. （可选）浏览器默认采用零配置原生监测；如需更高精度的下载进度与标签页通知同步，可在 Chromium 浏览器中加载 `browser_extension/` 目录。

### 方式二：从源码一键构建

无需安装 Visual Studio，直接使用 Windows 自带的 `.NET Framework 4.x csc.exe`（C# 5.0）编译：

```powershell
# 1. 克隆仓库
git clone https://github.com/ZCBNM-ClariS/GravityCore.git
cd GravityCore

# 2. 编译主程序（首次会自动从 NuGet 拉取官方 Microsoft.Web.WebView2 依赖）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 3. 打包单文件安装程序（输出 dist\GravityCore_Setup_v1.2.3.exe）
powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
```

> 提示：如需同时刷新桌面快捷方式，可在 `build.ps1` 后追加 `-UpdateShortcut` 参数。如需使用 IDE 浏览或调试，可直接打开根目录的 `GravityCore.sln` / `GravityCore.csproj`（已锁定 `<LangVersion>5</LangVersion>`）。

---

## 目录结构

```text
GravityCore/
├── assets/                          # 应用图标（gravitycore_icon.png / app.ico）
├── browser_extension/               # 可选 Chromium 伴侣桥接扩展（下载进度 / 通知同步）
├── installer/
│   ├── GravityCoreSetup.cs          # 深色无边框单文件安装、覆盖升级与卸载程序源码
│   └── GravityCoreSetup.csproj      # 安装器源码编辑工程文件
├── scripts/
│   ├── fetch_webview2.ps1           # 官方 Microsoft.Web.WebView2 依赖拉取脚本
│   ├── gravitycore_status_hook.js   # Antigravity 全局生命周期状态 Hook 脚本
│   └── install_antigravity_hook.ps1 # 一键安装 Antigravity Hook 脚本
├── src/
│   ├── AiStatusProviders.cs         # 可扩展 AI 与代理状态规则引擎
│   ├── AppAvatarBadge.cs            # 解耦的双角标/下载环/未读数头像控件
│   ├── AppStatusMonitor.cs          # Antigravity / Gemini / FlClash(Mihomo) 状态监测
│   ├── AssemblyInfo.cs              # 程序集信息、版本号（1.2.3.0）与 ClariS 署名
│   ├── AudioMuteHelper.cs           # 单应用进程静音控制
│   ├── BrowserMonitorService.cs     # 浏览器下载进度、未读数与 Favicon 监测服务
│   ├── Dialogs.cs                   # 设置、应用管理与添加应用弹窗
│   ├── EmbeddedPane.cs              # Win32 原生窗口嵌入与 SyncScreenPos 坐标同步
│   ├── EmptySplitPlaceholder.cs     # 空分屏占位与快捷补位界面
│   ├── HibernationManager.cs        # 后台休眠、WebView2 冻结与 EcoQoS 内存保护
│   ├── HotkeyManager.cs             # 全局快捷键注册与低级键鼠 Hook
│   ├── HotkeySettingsDialog.cs      # 全局快捷键自定义与冲突检测弹窗
│   ├── LinkRedirectRouter.cs        # 全局外链投递优先级与 OAuth 回调切回路由
│   ├── Localization.cs              # 中/英双语词典与实时切换引擎
│   ├── Models.cs                    # 配置模型、默认值、持久化与平滑迁移
│   ├── NativeMethods.cs             # Win32 API、DPI、DisableBackdrop 与托盘透传
│   ├── Program.cs                   # 程序入口与单实例保护
│   ├── RadialMenuWindow.cs          # Alt+右键 紧凑圆形图标转盘
│   ├── RestartOverlayWindow.cs      # 应用内重启纯黑转圈加载遮罩
│   ├── SidebarWindow.cs             # 主窗体、侧栏停靠、分屏吸附与悬停栏
│   ├── SlideTransitionOverlay.cs    # CubicOut 短行程阻尼滑入切换动效层
│   ├── SplitPickerDialog.cs         # 分屏选择与工作区预设弹窗
│   ├── SplitSwapOverlayWindow.cs    # 分屏居中悬浮一键对调按钮（跨 Win32/WebView2 空域）
│   ├── Theme.cs                     # 深/浅色主题色板与矢量图标
│   ├── TrayToastWindow.cs           # 右下角深色轻量通知提醒卡片
│   ├── UpdateDialog.cs              # 检查更新与下载安装弹窗
│   ├── UpdateService.cs             # GitHub Releases 检查与下载服务
│   ├── WebViewPane.cs               # 内置 WebView2 容器（保留原生宽度的 Gemini 等）
│   ├── WeChatAutoBinder.cs          # 微信 3.x/4.x 发图自动定位群缓存与文件目录回填
│   └── WindowDockManager.cs         # 双模式容器生命周期、分屏与热键调度
├── app.manifest                     # Per-Monitor V2 高 DPI 感知清单
├── build.ps1                        # 主程序一键构建脚本
├── build_installer.ps1              # 单文件安装程序一键打包脚本
├── DEV_MIGRATION_GUIDE.md           # 跨电脑开发迁移指南
├── GravityCore.csproj               # 主程序工程文件（LangVersion=5）
├── GravityCore.sln                  # 解决方案文件
├── LICENSE                          # MIT 开源协议
├── README.md                        # 中文项目说明（本文件）
├── README_EN.md                     # 英文项目说明
└── RELEASE_NOTES_v*.md              # 各版本发布说明（含 v1.2.3）
```

---

## 配置与数据位置

- 用户配置：`%APPDATA%\WindowDockHub\config.json`
- 运行日志：`%APPDATA%\WindowDockHub\app.log`
- 状态文件：`%APPDATA%\WindowDockHub\status\antigravity.json`
- WebView2 数据与登录态：`%APPDATA%\WindowDockHub\WebView2Data\`
- 更新包缓存：`%APPDATA%\WindowDockHub\updates\`

> 覆盖升级与卸载过程默认不会删除您的用户配置与登录态数据。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源 · Copyright © 2026 **ClariS**。
