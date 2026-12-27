# 引力核 GravityCore v1.1.7 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.1.7** 正式新增内置模块 **`ChatWindowCollector`**（通用嵌入聊天窗口资料收集、侧栏抽屉隐藏与新消息托盘提醒），全面兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 内置 `ChatWindowCollector` 通用聊天窗口资料收集
- **通用适配（不锁死单一软件）**：支持所有通过 `EmbeddedPane` / `SetParent` 嵌入引力核的独立弹出聊天窗口（微信、QQ/TIM、Telegram、钉钉、飞书、Discord 等）。
- **按需启用**：仅在用户主动开启「启用资料收集」的窗口上运行后台扫描与监听，未开启的窗口零后台开销。
- **6 个核心模块（+ 2 个薄胶水/UI 文件）**：
  - `ChatImageDecoder.cs`：标准明文图片（`.jpg`/`.png`/`.webp`/`.gif`）校验归档，以及非标准/加密缓存文件（如 `.dat`）单字节 XOR 自动识别解密还原。
  - `ChatTextCollector.cs`：基于 `System.Windows.Automation` 纯只读扫描（每 5 秒、含深度/节点/超时保护、跳过输入草稿框），指纹去重后导出 `chat_log_YYYY-MM-DD_HHmm-HHmm.md`。
  - `ChatFileWatcher.cs`：监听用户自由添加的一个或多个本地目录，支持图片与常见文档/表格/PDF/录音格式，含写入防抖重试、SHA-256 去重与原图优先覆盖缩略图。
  - `ChatImagePreloader.cs`：平时绝不抢焦点；仅在弹窗确认或静默到点时短暂激活目标窗，通过 UIA `ScrollPattern` 轻滚底部区域触发懒加载后恢复原视图与前台焦点。
  - `SchedulePackager.cs`：初始时段为空，按系统本地时间（`DateTime.Now`）支持跨午夜时段切片；非静默时段结束前 5 分钟弹出倒计时卡片，超时/静默自动打包为 `<窗口名>_YYYY-MM-DD_HHmm-HHmm.zip`（含 `chat_log_*.md`、`images/`、`files/`、`manifest.txt`），超 `20 MB` 自动分包为 `Part X/Y`，默认保留 15 天自动清理本地过期归档。
  - `GroupMailSender.cs`：原生 `SmtpClient`（STARTTLS），授权码使用 Windows DPAPI 安全加密保存，预设 Gmail / QQ / 163 / Outlook（支持手动修改），发送失败自动退避重试 2 次并保留本地 `.zip`。
  - `ChatWindowCollector.cs` & `ChatCollectorUi.cs`：统一调度生命周期、全局发件授权与收件邮箱地址簿卡片、单窗收集设置弹窗、底部抽屉浮层、倒计时与消息/发送结果托盘卡片。

### 2. 同进程多窗口独立嵌入
- 允许从「添加应用」列表同时接入同一个聊天软件的多个独立弹出窗口（按 HWND 判定已添加）。
- 重复进程窗口自动标记 `IsManualWindowBind`，重启后不自动按标题抢绑，由用户手动重新绑定对应弹出窗口。

### 3. 从侧栏隐藏与底部「抽屉」收纳
- 在 `Models.cs` 新增 `IsHiddenFromSidebar`（默认 `false`），隐藏后从侧栏、快捷键切换与 `Alt + 右键` 转盘自动跳过，后台窗口与收集任务照常运行。
- 侧栏底部新增**「抽屉 / 收纳盒」**矢量图标按钮（含隐藏数量/未读角标），点击弹出深色浮层支持**临时切换查看**与一键**「恢复」**放回侧栏。

### 4. 后台/隐藏窗口新消息托盘提醒
- 收集开启窗口启用 UIA 文本摘要 + 标题变化检测；未开启收集但已隐藏至抽屉的窗口仅启用极轻量 Win32 标题变化检测（零 UIA 开销）；其余普通侧栏窗口零开销。
- 内置 6 秒防刷屏合并节流，自动遵循引力核全局「免打扰 / 专注模式」。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.1.7.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.1.6` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.1.7** introduces the built-in **`ChatWindowCollector`** module (generic embedded chat window data collection, sidebar Drawer hiding, and background/hidden new-message tray alerts), strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`** and zero third-party NuGet dependencies. Signed by **`ClariS`**.

### 1. Built-in `ChatWindowCollector`
- **App-agnostic design**: Works with any popped-out chat window embedded via `EmbeddedPane` / `SetParent` (WeChat, QQ/TIM, Telegram, DingTalk, Feishu/Lark, Discord, etc.).
- **Opt-in per window**: Background scanning, watchers, and schedules run only when explicitly enabled for that window.
- **Modular architecture**:
  - `ChatImageDecoder.cs`: Plain image validation (`.jpg`/`.png`/`.webp`/`.gif`) and generic single-byte XOR decryption for obfuscated cache files (e.g. `.dat`).
  - `ChatTextCollector.cs`: Read-only `System.Windows.Automation` polling every 5s with depth/node/time guards and hash deduplication, exporting `chat_log_YYYY-MM-DD_HHmm-HHmm.md`.
  - `ChatFileWatcher.cs`: Watches user-selected local folders for images, docs, PDFs, and audio with write-stabilization debounce, SHA-256 deduplication, and original-over-thumbnail replacement.
  - `ChatImagePreloader.cs`: Temporarily activates the target pane only on prompt confirmation or silent schedule trigger, gently scrolls via UIA `ScrollPattern`, then restores the prior view and focus.
  - `SchedulePackager.cs`: Empty schedule list by default, strictly local time (`DateTime.Now`) with cross-midnight support; 5-minute countdown prompt card for non-silent windows, auto-zip packaging (`<= 20 MB` multi-part splitting as `Part X/Y`), and default 15-day retention cleanup.
  - `GroupMailSender.cs`: Native `SmtpClient` (STARTTLS) with Windows DPAPI-encrypted auth code storage, Gmail/QQ/163/Outlook presets, and 2x backoff retries keeping local zips safe on failure.
  - `ChatWindowCollector.cs` & `ChatCollectorUi.cs`: Lifecycle coordinator, global SMTP authorization & recipient address book card, per-window settings dialog, bottom Drawer popup, countdown prompt, and tray toast notifications.

### 2. Multi-Window Same-Process Embedding
- Allows embedding multiple popped-out windows from the same process (deduplicated by `HWND`).
- Duplicate-process entries set `IsManualWindowBind = true` so restarts do not auto-hijack another window.

### 3. Sidebar Hiding & Bottom Drawer
- Adds `IsHiddenFromSidebar` (`false` by default). Hidden apps are skipped by the sidebar, hotkeys, and the `Alt + Right-Click` radial menu while keeping their `HWND` and collector running.
- Adds a bottom **Drawer / Inbox** vector icon button with count/unread badge opening a dark popup for temporary viewing or one-click restore.

### 4. New-Message Tray Alerts
- Full UIA + title detection for collector-enabled windows, ultra-lightweight Win32 title-only check for collector-disabled hidden windows, zero overhead for normal visible apps.
- Includes 6-second burst throttling and honors global Do Not Disturb mode.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.1.7.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.1.6` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
