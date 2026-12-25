# 引力核（GravityCore）

**GravityCore（引力核）** 是一款专为 Windows 10 / Windows 11 (x64) 打造的轻量级多应用聚合工作台。它采用「**内置 WebView2 容器 + Win32 原生窗口嵌入**」双模式架构，将 AI 网页对话与桌面生产力软件优雅收纳到同一个亚克力毛玻璃侧栏工作台中，并原生内置 **Gemini 响应式宽屏聊天补丁**。

---

## 核心特性

### 1. Gemini 响应式宽屏聊天模式（内置 WebView2）
针对 Gemini 网页版在大屏或宽窗环境下对话区与输入框宽度受限的问题，引力核在页面创建阶段通过 `AddScriptToExecuteOnDocumentCreated` 自动注入响应式样式补丁：
- **自适应放宽对话区与输入框**：默认规则为 `min(1200px, 92%)`，兼顾宽屏信息密度与舒适阅读行宽。
- **保留原生深色主题与滚动条**：仅放宽居中布局容器的 `max-width` / `width`，不改写背景色、前景色、`overflow` 与滚动条样式。
- **零混淆类名硬编码**：结合语义化/自定义元素选择器（`main conversation-container`、`user-query`、`model-response`、`input-container` 等）与节流 DOM 结构扫描（`MutationObserver` + `ResizeObserver` + 路由变化监听），大幅提升对 Gemini 前端更新的韧性。
- **左下角「设置」实时调节**：
  - 开关 **「宽屏聊天模式」**（默认开启），关闭即刻恢复 Gemini 原生宽度。
  - **宽度占比滑块**：`75% – 98%`（默认 `92%`）。
  - **最大宽度上限**：`960px` / `1200px` / `1440px` / `无上限`（默认 `1200px`）。
  - 所有改动实时生效并持久化保存，刷新或新建对话后继续保持。

### 2. 双模式承载架构
- **内置 WebView2 网页容器**：默认承载 `https://gemini.google.com`，持久化登录态与深色偏好；Google OAuth 登录弹窗正常放行，外部普通链接交由系统默认浏览器打开。若本机缺失 Evergreen WebView2 运行时，将友好提示下载链接而不会崩溃。
- **Win32 原生窗口嵌入**：支持将任意桌面软件（如编辑器、浏览器、工具软件）无缝内嵌至工作台。若您仍偏好使用本地客户端 `Gemini.exe`，可通过侧栏 **「+ → 选择本地程序」** 手动接入，实现双模式并存。
- **添加网页应用**：通过侧栏 **「+ → 添加网页应用」** 可接入其他常用 Web 工具，并按需勾选是否启用 Gemini 宽屏样式补丁。

### 3. 双角标实时状态指示系统（v1.0.2 新增）
- **运行状态与工作状态分离**：将侧栏应用头像重构为独立 WPF 控件 `AppAvatarBadge`，统一覆盖主侧栏（折叠/展开）、全屏悬浮侧栏与系统托盘悬停卡片，带不透明细描边确保深浅背景下清晰可辨。
  - **左上角（运行状态）**：运行中绿点 `#22C55E` / 未运行灰点 `#6B7280`，外圈蓝环继续标示当前激活页面。
  - **右下角（工作/模式状态）**：未运行或静默时自动缩放淡出隐藏；AI 应用支持**转圈加载动画（工作中）**、**黄点 `#EAB308`（等待交互）**、**蓝点 `#3B82F6`（新结果待查看）**；FlClash 支持**蓝点 `#3B82F6`（系统代理）**、**红点 `#EF4444`（TUN 虚拟网卡）**、**黄点 `#EAB308`（代理异常）**。
- **实时监听引擎**：
  - **Antigravity**：通过官方全局生命周期 Hooks（`scripts/gravitycore_status_hook.js`）实时上报多会话状态，按「等待交互 > 工作中 > 已完成」聚合。
  - **Gemini**：双路兼容原生桌面版日志增量尾读与内置 WebView2 DOM `MutationObserver` 状态上报。
  - **FlClash**：纯本地零外网流量探测（TUN 网卡 + 系统代理注册表 + `FlClashCore` 存活与本地端口健康检测），按「异常 > TUN > 系统代理」展示。
- **AI 蓝点已读与平滑动画**：后台/失焦完成常亮蓝点，切回该应用或窗口即自动清除；前台注视下完成短闪 3 秒自动淡出。状态切换采用原地增量刷新与平滑过渡动画，零视觉树重建闪烁。

### 4. 边栏自由排序、软件内重启退出与托盘控制（v1.0.1 新增）
- **边栏自由拖拽排序**：折叠/展开侧栏及沉浸全屏悬停栏均支持按住拖动排序（带实时插入指示线，松手即持久化），并同步更新 `Alt + 1 ~ 9` 快捷键顺序与系统托盘卡片顺序；「窗口管理」弹窗也提供 `↑` / `↓` 排序按钮。
- **右键软件内重启与退出**：
  - 原生桌面软件支持在引力核内优雅重启（超时 2.5 秒自动兜底清理残留进程后重新拉起并内嵌）与退出软件（保留侧栏图标，与「从侧栏移除」区分）。
  - 内置 WebView2 网页容器支持刷新网页、重启容器（重建内核释放内存）、在系统浏览器打开、打开 DevTools 开发者工具及退出容器释放内存。
- **系统托盘悬停快捷控制卡片**：鼠标移到右下角引力核托盘图标上弹出快捷控制卡片，每行支持点击切换、直接「重启 / 退出」，点击「`···`」可直接唤出该嵌入软件原本被隐藏的原生托盘右键菜单（网页容器则弹出刷新 / 宽屏 / 浏览器打开等功能菜单）；底部提供「显示主窗口」与「设置」入口，并适配多屏与溢出托盘区（`^`）精准定位。

### 5. 高效多任务与桌面体验
- **左右 / 上下并排分屏**：悬停分屏按钮或按 `Alt + S` 即可让原生应用与内置 WebView2 页面并排协作。
- **毛玻璃侧栏与全屏边缘呼出**：支持折叠/展开侧栏、深色/浅色/跟随系统主题，沉浸全屏时将鼠标移至屏幕左缘即可呼出悬浮侧栏。
- **托盘整合与安全退出**：支持将已接入原生软件的托盘图标收拢到单一入口；退出或升级时自动安全释放已内嵌的桌面窗口，保护您的工作状态不丢失。
- **平滑覆盖升级**：旧版本用户直接运行新安装包即可自动检测、安全退出旧实例并覆盖升级，原有应用列表与配置完整保留。

---

## 系统要求

- 操作系统：**Windows 10 / Windows 11（64 位）**
- 网页容器依赖：**Microsoft Edge WebView2 Runtime**（Windows 11 已自带；Windows 10 通常已随 Edge 更新内置）
- 运行框架：**.NET Framework 4.x**（Windows 10 / 11 系统自带）

---

## 安装与升级

1. 前往 [Releases](https://github.com/ZCBNM-ClariS/GravityCore/releases) 下载单文件安装包 **`GravityCore_Setup_v1.0.2.exe`**。
2. 双击运行并点击 **「立即安装」**（若检测到旧版本，会自动显示为 **「覆盖升级」**）。
3. 首次使用 Gemini 时在内置容器中登录您的 Google 账号即可；登录态会自动保存在 `%APPDATA%\WindowDockHub\WebView2Data`。
4. 点击左下角 **「设置」** 齿轮图标，即可随时开关或调整 **「宽屏聊天模式」**。

---

## 快捷键一览

| 快捷键 | 功能 |
| :--- | :--- |
| `Alt + 1 ~ 9` | 按顺序切换侧栏中的应用 |
| `Alt + Q` | 在最近两个应用间快速切换 |
| `Alt + S` | 进入 / 退出并排对照模式 |

---

## 从源码构建

项目使用 Windows 自带的 `.NET Framework 4.x` `csc.exe`（C# 5.0）直接编译，无需安装 Visual Studio：

```powershell
# 1. 克隆仓库
git clone https://github.com/ZCBNM-ClariS/GravityCore.git
cd GravityCore

# 2. 编译主程序（首次会自动从 NuGet 下载官方 Microsoft.Web.WebView2 依赖）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 3. 打包单文件安装程序（输出 dist\GravityCore_Setup_v1.0.2.exe）
powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
```

> 提示：如需同时刷新桌面快捷方式，可在 `build.ps1` 后追加 `-UpdateShortcut` 参数。

---

## 目录结构

```text
GravityCore/
├── assets/                   # 应用图标（gravitycore_icon.png / app.ico）
├── installer/                # 单文件安装与覆盖升级程序源码
├── scripts/                  # 官方 WebView2 依赖拉取与 Antigravity 状态 Hook 脚本
├── src/                      # 主程序源码（WinForms/WPF + Win32 + WebView2）
│   ├── AppAvatarBadge.cs     # 解耦的双角标状态头像组件（含旋转加载动画）
│   ├── AppStatusMonitor.cs   # Antigravity / Gemini / FlClash 实时状态监控引擎
│   ├── AssemblyInfo.cs       # 程序集信息与版本号（1.0.2.0）
│   ├── Dialogs.cs            # 设置（含宽屏聊天控制）、窗口管理与添加应用弹窗
│   ├── EmbeddedPane.cs       # Win32 原生窗口嵌入与边框控制容器
│   ├── Models.cs             # 配置持久化与旧版平滑迁移
│   ├── NativeMethods.cs      # Win32 API 与托盘整合
│   ├── Program.cs            # 入口与单实例保护
│   ├── SidebarWindow.cs      # 主窗体、侧栏与 WebView2 宿主画布
│   ├── Theme.cs              # 深色/浅色主题与矢量图标动画
│   ├── WebViewPane.cs        # 内置 WebView2 容器与 Gemini 宽屏样式补丁
│   └── WindowDockManager.cs  # 双模式容器生命周期、分屏与热键调度
├── app.manifest              # 高 DPI 感知清单
├── build.ps1                 # 主程序构建脚本
├── build_installer.ps1       # 单文件安装包构建脚本
├── LICENSE                   # MIT 开源协议
├── README.md                 # 项目说明文档
├── RELEASE_NOTES_v1.0.0.md   # v1.0.0 发布说明
├── RELEASE_NOTES_v1.0.1.md   # v1.0.1 发布说明
└── RELEASE_NOTES_v1.0.2.md   # v1.0.2 发布说明
```

---

## 配置与数据位置

- 用户配置：`%APPDATA%\WindowDockHub\config.json`
- 运行日志：`%APPDATA%\WindowDockHub\app.log`
- WebView2 用户数据与登录态：`%APPDATA%\WindowDockHub\WebView2Data\`

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
