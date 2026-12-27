# 引力核 GravityCore v1.2.0 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.2.0** 完成了**侧边栏 5 处功能图标线性矢量重绘**、**双主题圆角悬停提示（ToolTip）与外侧延伸定位优化**，并彻底修复 **QQNT / Electron / 新版微信等共用 `Chrome_WidgetWin_1` 类名的独立聊天窗口识别 Bug**。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 侧边栏 5 处功能图标质感升级（极简 `24×24` 线性矢量风格）
全部重绘为标准 `24×24` `Path` 矢量路径，统一 `StrokeThickness="1.65~1.75"` 与圆角端点/连接（`Round`）：
- **顶部「折叠/收起侧栏」图标**：极简侧栏矩形框 + 精细左/右箭头，**随侧栏停靠左/右侧自动水平镜像方向**。
- **图标底部「左分屏 / 右分屏」悬停按钮**：精致双栏圆角小图标（左侧/右侧实心填充），按钮升级为 `20×20` 半透明深色圆形底 + 细微描边，Hover 切换科技蓝细描边。
- **底部「全屏显示」图标**：去除厚重内核方块，改为利落的四角向外/向内细线方框（`AnimatedFullscreenIcon` Hover 平滑呼吸位移）。
- **底部「已隐藏窗口抽屉」图标**：现代收纳盒/抽屉矢量图标（带圆润凹槽弧线），与文字垂直居中对齐。
- **底部「设置」齿轮图标**：几何对称圆角六齿连续 `Path` 齿轮 + 居中内圆（`AnimatedGearIcon` Hover 平滑旋转 60°）。

### 2. 侧栏悬停提示（ToolTip）双主题化与外侧延伸定位
- 彻底替换原生刺眼的纯白矩形 ToolTip，在主侧栏与全屏悬停侧栏同步注入圆角卡片样式（`CornerRadius="6"`、`1px` 细描边、柔和投影）：
  - **深色模式**：`#23252C` 底色 + `#3E424E` 描边 + `#E5E7EB` 文字。
  - **浅色模式**：`#FFFFFF` 底色 + `#CBD5E1` 描边 + `#1C2B4E` 文字。
- **按侧栏停靠方向自动向外侧延伸**：停靠左侧时 `Placement="Right" / +10px`，停靠右侧时 `Placement="Left" / -10px`，绝不遮挡图标与文字。
- **文案精简清晰**：移除末尾冗长提示，统一显示 `应用名 (快捷键) · 状态`（独立聊天框优先显示群名/联系人标题）。

### 3. 修复 QQNT / Electron / 新版微信独立聊天窗口识别 Bug
- 升级 `WindowRoleClassifier.ClassifyWindow`：对于聊天软件进程（`QQ`、`TIM`、`WeChat`、`Weixin`、`Telegram`、`DingTalk`、`Feishu`、`Discord`、`Slack` 等），只要窗口标题**不等于品牌主名**且**不带标准主工作区后缀**（如 `" - Discord"` / `" - 飞书"`），即便与主程序共用 `Chrome_WidgetWin_1` 类名（如 QQNT 独立聊天窗 `Dreaming of you`），也默认直接判定为 **`WindowRole = Chat`**。
- **实时持久化与通用名自动纠正**：`EnsureRoleResolvedAndPersisted` 在接入、嵌入、标记或右键打开菜单时自动持久化 `WindowRole = Chat`、`BoundTitle`、`BoundClassName`，并将通用侧栏名称（如 `QQ`）同步更新为具体聊天标题，右键菜单实时切换为独立聊天框菜单。
- **防主程序抢绑**：点击 `QQ` 等主程序图标重连时，自动跳过被识别为独立聊天窗的同进程窗口。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.2.0.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.1.9` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.2.0** refreshes **5 sidebar icons with crisp `24×24` linear vector paths**, introduces **dual-theme rounded ToolTips that extend outward from the sidebar**, and fixes **standalone chat window detection for QQNT / Electron / modern chat clients**. Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`** and zero third-party NuGet dependencies. Signed by **`ClariS`**.

### 1. Crisp Linear Vector Sidebar Icons
All 5 sidebar icons are redrawn on a clean `24×24` grid with rounded caps/joins (`StrokeThickness="1.65~1.75"`):
- **Top Collapse/Expand Toggle**: Minimal sidebar frame + directional chevron, auto-mirrored when docked on the right side.
- **Hover Split Left/Right Buttons**: Refined dual-pane filled glyphs inside `20×20` translucent circular dark glass chips with tech-blue hover border.
- **Bottom Fullscreen Toggle**: Clean four-corner bracket frame without the heavy center block, with smooth hover breathing motion.
- **Bottom Hidden-Window Drawer**: Modern inbox/tray vector path with rounded cutout aligned vertically with its label.
- **Bottom Settings Gear**: Symmetrical rounded 6-tooth continuous `Path` gear with smooth 60° hover rotation.

### 2. Dual-Theme Rounded ToolTips & Outward Placement
- Replaces native white rectangular ToolTips on both the main sidebar and fullscreen hover rail (`CornerRadius="6"`, `1px` border, soft shadow; `#23252C` dark / `#FFFFFF` light).
- **Outward placement**: `Placement="Right" / +10px` when docked left, `Placement="Left" / -10px` when docked right.
- **Concise text**: `AppName (Alt+N) · Status` (prefers chat window title for `Chat` items).

### 3. QQNT / Electron Standalone Chat Window Detection Fix
- Updated `WindowRoleClassifier.ClassifyWindow`: for chat processes (`QQ`, `TIM`, `WeChat`, `Weixin`, `Telegram`, `DingTalk`, `Feishu`, `Discord`, `Slack`, etc.), any non-empty title that is neither a brand name nor a standard main-workspace suffix (e.g. `" - Discord"`, `" - Feishu"`) is classified as **`WindowRole = Chat`** even when sharing `Chrome_WidgetWin_1` (e.g. QQNT `Dreaming of you`).
- Automatically persists `WindowRole = Chat`, `BoundTitle`, and `BoundClassName`, updates generic sidebar labels to the real chat title, live-switches to the standalone chat context menu, and prevents main-app reconnects from hijacking chat windows.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.2.0.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.1.9` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
