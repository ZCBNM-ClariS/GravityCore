# 引力核 GravityCore v1.1.9 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.1.9** 围绕托盘常驻型软件兼容性、启动挂载控制、侧栏右键菜单重构以及独立聊天框身份防误绑定完成了 **4 项核心修复与架构升级**。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 修复 FlClash 等托盘常驻型软件“幽灵窗口 / 撞单实例锁”
- **退出 / 重启 / 移除安全解绑**：`EmbeddedPane.RestoreAndCleanup` 彻底清理 `WS_CHILD` 并安全还原顶层父窗口与 `WS_OVERLAPPEDWINDOW` 样式，搭配 `SW_RESTORE` / `SW_SHOW` 确保软件不会变成无父窗口的不可见“幽灵窗口”。
- **二级唤醒防撞锁**：重连时先按进程名检测存活进程，不再仅依赖 `IsWindowVisible`；若无可见主窗，先枚举并唤醒该进程的**隐藏顶层窗口**，若仍未找到则通过 `TrayConsolidator.TriggerNativeTrayActivate` 发送托盘激活请求并轮询等待 2.5s。只要进程存活就**绝不盲目 `Process.Start` 撞单实例锁**，唤醒失败则通过底部轻量浮层引导从托盘打开。

### 2. 默认关闭启动自动抓取，改为完全由用户手动触发挂载
- 修复 `InitializeAndLaunchAsync` 启动时忽略 `AutoAttachOnStartup` 开关强行抓走桌面窗口的问题。
- 将 `AutoAttachOnStartup` 默认值改为 `false`（并对旧配置执行一次性迁移 `AutoAttachDefaultMigratedV119`），同时在设置面板保留开关供日后按需开启。
- 默认情况下启动保留侧栏应用图标并显示为**未连接**灰点，保持桌面窗口完全独立；仅在用户主动点击侧栏图标、右键「窗口管理 ▸ 吸附/重连窗口」或通过 `+` 手动接入时才执行嵌入。

### 3. 两套严格独立的侧栏右键菜单（无分组文字 + 二级子菜单）
- 升级 `FloatingContextMenu`，统一 `18×18` 图标占位与文字左对齐基线，使用 `1px` 深灰细分隔线（`#2F333D`），柔和警示红（`#F87171`），并新增禁用项与 `窗口管理 ▸` **二级浮动子菜单**（含「吸附/重连窗口」、「标记/取消独立聊天框」、多窗口切换及「打开窗口管理面板…」）。
- **普通软件 / 聊天主程序菜单（`WindowRole == App`）**：软件内重启、打开软件自带托盘菜单、新开一个窗口、弹出为独立窗口、静音 | 置于左侧分屏、置于右侧分屏、窗口管理 ▸ | 退出软件、从侧栏移除（**移除**资料收集与从侧栏隐藏）。
- **独立聊天框菜单（`WindowRole == Chat`）**：弹出为独立窗口、静音、置于左侧分屏、置于右侧分屏、窗口管理 ▸ | 资料收集与打包设置...、立即打包并发送（未开启收集时**置灰禁用**）、从侧栏隐藏 | 从侧栏移除（**移除**重启、托盘菜单、新开窗口与退出软件）。

### 4. 独立聊天框指纹持久化与防误绑定
- 在 `Models.cs` 新增持久化字段 `WindowRole`（`Auto` | `App` | `Chat`）、`BoundTitle` 与 `BoundClassName`，并在 `AddAppDialog` 接入与 `EmbedIntoHost` 时自动快照记录。
- 新增 `WindowRoleClassifier` 智能判定与匹配评分：**`WindowRole == Chat`** 重连时严格排除微信/QQ/钉钉/飞书等主界面窗口，优先精确匹配 `BoundTitle` 并容错去除末尾人数/未读后缀；未找到时**严禁回退绑回主程序**，并在主窗口底部通过非抢焦点毛玻璃提示条 `StatusToastWindow` 提示用户先从聊天软件单独弹出该窗口。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.1.9.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.1.8` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留（旧配置会自动将 `AutoAttachOnStartup` 一次性迁移为 `false`）。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.1.9** ships **4 core reliability and UX upgrades**: safe unbinding and tray-app wakeup (fixing FlClash ghost-window / single-instance lock issues), opt-in manual attach on startup, two strictly separated context menus with a nested `Window Management ▸` submenu, and standalone chat window fingerprint binding. Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`** and zero third-party NuGet dependencies. Signed by **`ClariS`**.

### 1. Fix Tray-Resident Apps (e.g. FlClash) Becoming Ghost Windows
- **Safe unbind on exit / restart / remove**: `EmbeddedPane.RestoreAndCleanup` strips `WS_CHILD`, restores top-level parent and `WS_OVERLAPPEDWINDOW` flags, and calls `SW_RESTORE` / `SW_SHOW` so apps never become invisible orphaned windows.
- **Two-stage wake without duplicate launch**: Reconnect checks alive processes first (not just `IsWindowVisible`), wakes hidden top-level windows if found, otherwise sends a native tray activate signal via `TrayConsolidator.TriggerNativeTrayActivate` and waits up to 2.5s. If the process is alive, it **never calls `Process.Start`** to avoid single-instance lock deadlocks.

### 2. Disable Auto-Attach on Startup by Default (Manual Attach)
- Fixed `InitializeAndLaunchAsync` ignoring `AutoAttachOnStartup`.
- Changed default `AutoAttachOnStartup` to `false` with a one-time migration (`AutoAttachDefaultMigratedV119`) for legacy configs while keeping the toggle in Settings.
- On launch, registered icons stay disconnected (gray dot) and desktop windows remain untouched until you click an icon, choose `Attach / Reconnect Window`, or add a window via `+`.

### 3. Strictly Separated Context Menus (No Group Labels + Nested Submenu)
- Upgraded `FloatingContextMenu` with fixed `18×18` icon slots, `1px` subtle dividers (`#2F333D`), soft danger red (`#F87171`), disabled-item support, and a nested **`Window Management ▸`** submenu.
- **`WindowRole == App` menu**: Restart in App, Open Native Tray Menu, Open New Window, Detach to Standalone, Mute | Split Left, Split Right, Window Management ▸ | Quit Software, Remove from Sidebar.
- **`WindowRole == Chat` menu**: Detach to Standalone, Mute, Split Left, Split Right, Window Management ▸ | Collector & Packaging Settings..., Package & Send Now (disabled when collector is off), Hide from Sidebar | Remove from Sidebar.

### 4. Standalone Chat Fingerprint Persistence & Anti-Hijack Matching
- Added persisted `WindowRole` (`Auto` | `App` | `Chat`), `BoundTitle`, and `BoundClassName` in `Models.cs`, auto-snapshotted on bind/embed.
- Added `WindowRoleClassifier`: when reconnecting a `Chat` item, main client windows are strictly excluded; matching prefers exact `BoundTitle` and tolerates trailing count/unread badges. Missing windows never fall back to the main client and display a non-focus-stealing bottom `StatusToastWindow` notice.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.1.9.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.1.8` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
