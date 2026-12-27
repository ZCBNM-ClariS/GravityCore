# 引力核 GravityCore v1.2.2 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.2.2** 针对分屏视图完成两项体验与视觉修复：新增**分屏中间居中「一键切换/对调两边软件」悬浮胶囊按钮（支持右键快捷替换菜单）**，并彻底修复**分屏中间分割缝隙透出底层占位文字及 DPI 缩放像素缝隙问题**。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 分屏中间居中「一键切换/对调两边软件」按钮
- **独立悬浮胶囊小窗（`SplitSwapOverlayWindow.cs`）**：在窄实心分割条正居中位置悬浮一枚 `22×32px` 极简圆角胶囊按钮（`⇄` 线性矢量图标），通过 `Owner` 归属与 `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` 扩展样式稳稳浮于左右 Win32 原生窗口与 WebView2 容器之上，不侵占左右软件宽度，也不压住外部后台程序。
- **双主题质感与悬停光晕**：默认低调半透明，Hover 提亮并呈现科技蓝描边与柔和光晕，悬停提示为「切换/对调两边软件」；按钮不抢占拖拽命中区，分割条其余区域仍完整保留比例拖拽功能。
- **单击对调 + 右键紧凑菜单**：
  - **左键单击**：调用 `WindowDockManager.SwapSplitPanes()` 一键对调当前左右分屏软件（**保持当前分屏比例不变**，单侧为空则移至对面），立即刷新子窗口位置与键盘焦点并持久化记忆。
  - **右键单击**：弹出双主题紧凑菜单，支持「替换左侧应用…」「替换右侧应用…」（复用 `SplitPickerDialog`）、「重置分屏比例 (50:50)」与「退出分屏」。
- **完整生命周期联动**：主窗体移动、缩放、最大化、最小化、收起到托盘及弹出模态设置窗口时同步跟随或隐藏，杜绝浮窗残留。

### 2. 修复分屏分割缝隙透字与 DPI 像素错位
- **统一物理像素几何（`SplitLayoutPx`）**：`WindowDockManager.GetSplitLayoutClientPx` / `GetSplitLayoutScreenPx` 统一计算左右窗格与分割条边界，确保 `LeftRect.Right == DividerRect.Left` 且 `DividerRect.Right == RightRect.Left`，`SidebarWindow.SyncSplitChromeOverlays()` 与 `WebViewPane.Place()` 统一采用 `Math.Floor` / `Math.Ceiling` 对齐物理像素边界，彻底消除多 DPI 缩放下的 `1~2px` 缝隙。
- **不透明实心双主题分割条**：将 `_splitDivider` 由半透明画刷升级为 100% 不透明实心画刷（深色 `#181A20` / 浅色 `#E2E8F0`）并叠加居中 `1px` 细微质感竖线（深色 `#2A2F3D` / 浅色 `#CBD5E1`）。
- **隐藏底层占位文字**：在进入分屏或存在已嵌入窗口时自动隐藏 `_contentGround` 内的默认提示文字（`_vacantPanel`），从根源杜绝分割缝隙透字。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.2.2.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.2.1` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.2.2** enhances split-screen usability and visual polish with a **centered floating swap button (plus right-click replace menu)** and fixes **bleed-through text / sub-pixel seams along the split divider**. Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`**, zero NuGet dependencies. Signed by **`ClariS`**.

### 1. Centered Split-Screen Swap Button
- **Floating Pill Overlay (`SplitSwapOverlayWindow.cs`)**: Renders a compact `22×32px` rounded pill (`⇄` vector icon) centered over the narrow solid divider using `Owner` + `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, floating cleanly above native Win32 and WebView2 panes without consuming pane width or covering external windows.
- **Dual-Theme Styling & Drag Preservation**: Subtle translucent idle state, tech-blue border and glow on hover, localized tooltip; the rest of the divider keeps full drag-to-resize behavior.
- **Click to Swap & Right-Click Menu**:
  - **Left-click**: Calls `SwapSplitPanes()` to swap left/right apps while preserving the current split ratio (or moves a single pane across if the other slot is empty), immediately refreshing placement, focus, and persisted config.
  - **Right-click**: Opens a compact menu for **Replace left pane…**, **Replace right pane…**, **Reset split ratio (50:50)**, and **Exit split view**.
- **Lifecycle Sync**: Follows host move/resize and hides cleanly on minimize, tray hide, and modal dialogs.

### 2. Opaque Divider & DPI Pixel Alignment Fix
- **Single-Source Pixel Geometry (`SplitLayoutPx`)**: `GetSplitLayoutClientPx` / `GetSplitLayoutScreenPx` ensures contiguous integer boundaries (`LeftRect.Right == DividerRect.Left`, `DividerRect.Right == RightRect.Left`), paired with `Math.Floor` / `Math.Ceiling` DIP conversion in `SyncSplitChromeOverlays()` and `WebViewPane.Place()`.
- **Opaque Dual-Theme Divider**: Uses 100% opaque `#181A20` (dark) / `#E2E8F0` (light) with a crisp `1px` center hairline (`#2A2F3D` / `#CBD5E1`).
- **Hidden Vacant Text**: Hides the underlying placeholder text panel whenever split view is active or any pane is embedded, eliminating text bleed-through.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.2.2.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.2.1` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
