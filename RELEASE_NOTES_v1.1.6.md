# 引力核 GravityCore v1.1.6 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.1.6** 正式推出**四角状态角标统一分工规范**，将持续性模式/开关状态（FlClash 等代理软件）迁移至右上角专位，进一步提升侧边栏图标状态辨识度与未来扩展性。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 四角状态角标统一分工规范（核心更新）
- **左上角（运行状态）**：保持不变 — 运行中绿点（`#22C55E`）/ 未运行灰点（`#6B7280`）。
- **右上角（持续性模式 / 开关状态 — 新增迁移）**：
  - 适用于 **FlClash / Clash / Mihomo** 及后续所有“持续保持某种开关或模式”的应用：
    - **已开启代理 / TUN 激活**：蓝色圆点（`#3B82F6`）
    - **未开启代理 / 待机**：红色圆点（`#EF4444`）
    - **网络故障 / 异常**：黄色圆点（`#EAB308`）
  - 配备与所在表面同色的**不透明实心圆形隔离底座**，视觉“挖空”隔离选中态外框；`Panel.ZIndex = 20`，高于主图标与选中环且无 `ClipToBounds` 裁切。
  - **悬停底部分屏按钮时右上角常驻显示**（与左上角运行状态对称），零遮挡、零重叠。
  - 统一覆盖四处宿主：**主侧栏（折叠/展开）**、**全屏悬浮栏**、**系统托盘悬停卡片**、**分屏选择窗**。
- **右下角（瞬时任务 / 提醒状态）**：
  - 仅保留 AI 工具的蓝色转圈 Spinner / 等待交互黄点 / 任务完成蓝点，以及嵌入浏览器的红色未读数字角标。
  - FlClash 等纯持续状态应用自动清空并隐藏右下角角标，杜绝重复显示。
- **左下角（下载任务）**：保持不变 — 嵌入浏览器青蓝色下载进度环 + 箭头。

### 2. 扩展性架构重构
- 在 `Models.cs` 中新增 **`AppBadgeSlot`** 分类枚举（`None` / `TopRightPersistent` / `BottomRightTransient`）及判定辅助方法（`GetBadgeSlot` / `IsPersistentStatus` / `IsTransientStatus`）。
- 在 `AppAvatarBadge.cs` 中实现右上角持续状态层与右下角瞬时状态层的完全解耦，保留自动分流重载的同时预留双通道重载接口（`UpdateState(isActive, persistentStatus, transientStatus, ...)`），便于后续新增同时展示开关状态与任务进度的应用直接复用。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.1.6.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.1.5` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留（亦支持主程序内「检查更新」一键升级）。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.1.6** introduces the unified **four-corner status badge layout**, moving persistent mode/switch indicators (such as FlClash proxy status) to the dedicated top-right corner for clearer visual hierarchy and future extensibility. Signed by **`ClariS`**.

### 1. Unified Four-Corner Status Badge Layout
- **Top-left (Running state)**: Unchanged — green dot (`#22C55E`) when running / gray dot (`#6B7280`) when stopped.
- **Top-right (Persistent mode / switch — newly migrated)**:
  - Dedicated slot for **FlClash / Clash / Mihomo** and future toggle/mode apps:
    - **Proxy active / TUN enabled**: Blue dot (`#3B82F6`)
    - **Proxy off / standby**: Red dot (`#EF4444`)
    - **Network error / offline**: Yellow dot (`#EAB308`)
  - Framed with an **opaque surface-matched circular cutout disc** to cleanly separate from the selection ring, placed at `Panel.ZIndex = 20` with no `ClipToBounds` clipping.
  - **Remains visible when hovering bottom split buttons**, symmetric with the top-left running dot and completely free of overlap.
  - Unified across all four surfaces: **main sidebar (collapsed & expanded)**, **fullscreen hover rail**, **tray hover cards**, and **split picker**.
- **Bottom-right (Transient task / alert state)**:
  - Reserved for AI working spinner / waiting yellow dot / done blue dot and embedded browser unread counter badges.
  - Automatically cleared/hidden for persistent-only apps like FlClash to avoid duplication.
- **Bottom-left (Download task)**: Unchanged — embedded browser cyan download progress ring + arrow.

### 2. Extensible Architecture
- Added `AppBadgeSlot` (`None` / `TopRightPersistent` / `BottomRightTransient`) and helper methods (`GetBadgeSlot` / `IsPersistentStatus` / `IsTransientStatus`) in `Models.cs`.
- Decoupled top-right persistent and bottom-right transient layers in `AppAvatarBadge.cs`, keeping automatic routing on the existing 6-arg overload while adding a 7-arg dual-channel overload (`UpdateState(isActive, persistentStatus, transientStatus, ...)`) for future apps that show both simultaneously.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.1.6.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.1.5` or earlier — existing apps, split presets, hotkeys, and WebView2 sessions are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
