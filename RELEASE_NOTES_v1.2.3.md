# 引力核 GravityCore v1.2.3 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.2.3** 完成 **1 项微信 4.x / 全聊天软件文件捕获与解码校准** 及 **2 项严重交互 Bug 修复**：补齐全盘符与微信 4.x `xwechat` 配置自动探测、支持明文 / 3.x XOR / 4.x V1 / 4.x V2（可选密钥）解码与 `*_h.dat > *.dat > *_t.dat` 清晰度优先级；彻底修复**模态弹窗切出切回被遮挡导致假死**以及**软件内切换窗口后按 `Shift` 无法切换中英文输入法**的问题。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 微信 4.x / 全聊天软件文件与图片捕获校准
- **实机全盘符与配置探测（`WeChatAutoBinder.cs`）**：
  - 除注册表（`FileSavePath` / `DataPath`）及 `MyDocuments` 外，新增遍历 **%APPDATA%\Tencent\xwechat\config\*.ini**（微信 4.x 实机配置）及**所有本地固定盘符**（`C:\`、`D:\`、`E:\`、`F:\`、`G:\` 等）下的 `xwechat_files\` 与 `WeChat Files\`，并将 `all_users` 加入账号目录排除列表。
  - 严格锁定群根目录 `...\msg\attach\<群Hash>\`（4.x）或 `...\FileStorage\MsgAttach\<群Hash>\`（3.x），不写死 `\YYYY-MM\Img\` 月份子目录，防止跨月失效；自动关联同账号 `msg\file\` / `FileStorage\File\`。
  - `FileSystemWatcher` 开启 `IncludeSubdirectories = true`，监听 `Created`、`Changed`、`Renamed` 三个事件，`NotifyFilter` 补齐为 `FileName | LastWrite | Size | CreationTime`。
- **微信 4.x V1 / V2 混合加密 `.dat` 解码（`ChatImageDecoder.cs`）**：
  - 完整支持明文（`.jpg`/`.png`/`.gif`/`.webp`/`.bmp`）、3.x 单字节 XOR、4.x V1（`07 08 56 31 08 07`）与 4.x V2（`07 08 56 32 08 07`，AES-128-ECB + 明文中段 + 尾部 XOR 自动推导）。
  - 在「设置」全局邮箱授权卡片底部新增可选的 **「微信 4.x V2 图片解密密钥（16 位 / 32 位 Hex）」** 配置项；未填或密钥不匹配时仅做节流日志提示并安全跳过，**绝不**注入或读取微信进程内存。
- **清晰度优先级与 UIA 文件名锚点关联（`ChatFileWatcher.cs`）**：
  - 同一图片逻辑键统一去除 `_h`/`_hd`/`_raw`/`_o` 与 `_t`/`_thumb`/`_small` 后缀，严格按 **`*_h.dat` > `*.dat` > `*_t.dat`** 保留最高清晰度版本并解密归档。
  - 只要在单窗口设置中开启「启用资料收集」总开关：群隔离目录（`MsgAttach\` / `msg\attach\`）及 `.dat` 加密缓存**免锚点直收**；混放目录（`FileStorage\File\`、`msg\file\`、QQ `FileRecv\`、Telegram/Downloads）**自动启用 UIA 文件名锚点过滤**（基线扫描 + 未命中立即补扫 + 4s 重试 + 兼容 `(1)` / `_1` / `- 副本` 与省略号截断）。

### 2. 修复：模态弹窗切出切回被遮挡导致软件假死
- **统一模态栈与严格 `Owner` 归属（`SidebarWindow.cs` / `Dialogs.cs` / `ChatCollectorUi.cs`）**：
  - 将单一布尔标志升级为 `_activeModals` 模态窗口栈与 `ShowOwnedModal(Window dlg)` 统一入口，全部 8 个模态弹窗及嵌套弹窗、文件/目录选择框均严格绑定当前可见 `Owner` 窗口，避免嵌套弹窗关闭时提前解除 `EmbeddedPane.ModalOpen`。
- **修复激活与托盘唤醒层级（`SidebarWindow.cs` / `WindowDockManager.cs`）**：
  - 当主窗口 `Activated`、`WM_ACTIVATE`、从最小化恢复或从托盘/快捷键唤醒（`RestoreHostToFront()`）时，若存在打开中的模态弹窗，不再强行对主窗口调用 `ForceForeground`，而是立即调用 `BringActiveModalToFront()` 将最上层弹窗恢复并置顶激活。

### 3. 修复：软件内切换窗口后按 `Shift` 无法切换中英文输入法
- **按键钩子显式放行（`HotkeyManager.cs`）**：
  - 低级键盘钩子对 `VK_SHIFT` / `VK_LSHIFT` / `VK_RSHIFT` / `VK_PROCESSKEY` 显式直接透传，确保永不吞掉或干扰输入法切换键。
- **焦点移交修正与 IME/TSF 上下文唤醒（`EmbeddedPane.cs` / `NativeMethods.cs`）**：
  - 修复 `HasCorrectKeyboardFocus()` 在宿主线程仍持有焦点时误判跳过移交的问题，确保 `AttachThreadInput` 始终在 `try ... finally` 中成对释放。
  - Chromium/Electron 保留顶层 `Chrome_WidgetWin_*` 焦点以防止候选框飘到屏幕左上角 `(0, 0)`；非 Chromium 应用（微信 4.x Qt / Win32 等）优先定位可见且启用的核心输入子控件。
  - 每次焦点移交完成后调用 `WakeImeContext()`（`ImmGetContext` / `ImmAssociateContextEx(..., IACE_DEFAULT)` + `WM_IME_SETCONTEXT`）并执行 `SyncScreenPos(true)`，恢复目标子窗口的输入法上下文与 `Shift` 正常切换中英文的能力。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.2.3.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.2.2` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与用户配置完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.2.3** delivers **WeChat 4.x / universal chat file capture & decoding calibration** plus **two critical interaction bug fixes**: full fixed-drive & WeChat 4.x `xwechat` config discovery, plain / 3.x XOR / 4.x V1 / 4.x V2 (optional AES key) `.dat` decoding with `*_h.dat > *.dat > *_t.dat` priority, a fix for **modal dialogs dropping behind the main window and freezing input**, and a fix for **Shift failing to toggle CN/EN IME after switching panes**. Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`**, zero NuGet dependencies. Signed by **`ClariS`**.

### 1. WeChat 4.x / Universal Chat File Capture Calibration
- **Fixed-Drive & `xwechat` Config Discovery (`WeChatAutoBinder.cs`)**: Scans registry (`FileSavePath` / `DataPath`), `MyDocuments`, **%APPDATA%\Tencent\xwechat\config\*.ini**, and **all ready local fixed drives** (`C:\`, `D:\`, `E:\`, `F:\`, `G:\`, ...) for `xwechat_files\` and `WeChat Files\`, excludes `all_users`, locks onto the group root (`msg\attach\<GroupHash>\` / `FileStorage\MsgAttach\<GroupHash>\`), and enables `IncludeSubdirectories = true` with `NotifyFilters.FileName | LastWrite | Size | CreationTime` for `Created`, `Changed`, and `Renamed` events.
- **WeChat 4.x V1 / V2 Hybrid `.dat` Decoder (`ChatImageDecoder.cs`)**: Supports plain images, 3.x single-byte XOR, 4.x V1, and 4.x V2 (AES-128-ECB header + plain middle + auto-derived XOR trailer). Adds an optional **WeChat 4.x V2 AES key (16-char / 32-char hex)** setting without any process injection; logs a throttled notice and skips V2 images when unset.
- **Quality Priority & Auto UIA Filename Anchors (`ChatFileWatcher.cs`)**: Unifies logical keys across `_h`/`_hd`/`_raw`/`_o` and `_t`/`_thumb`/`_small` variants, strictly prioritizing **`*_h.dat` > `*.dat` > `*_t.dat`**. Group-isolated image folders and `.dat` caches bypass anchors; shared folders (`msg\file\`, `FileStorage\File\`, QQ `FileRecv\`, Downloads) automatically enforce UIA filename anchor matching with immediate rescan + ~4s retry.

### 2. Fix: Modal Dialog Occlusion & Apparent Freeze
- **Modal Stack & Strict `Owner` Chain (`SidebarWindow.cs` / `Dialogs.cs` / `ChatCollectorUi.cs`)**: Replaces the single boolean flag with `_activeModals` and `ShowOwnedModal()`, properly owning all 8 WPF modal dialogs and nested file/folder dialogs.
- **Activation & Tray Wake Z-Order (`SidebarWindow.cs` / `WindowDockManager.cs`)**: On `Activated`, `WM_ACTIVATE`, restore from minimize, or `RestoreHostToFront()`, brings the top active modal dialog to the foreground instead of forcing the host window over it.

### 3. Fix: Shift CN/EN IME Toggle Broken After Switching Panes
- **Explicit Key Hook Passthrough (`HotkeyManager.cs`)**: Explicitly passes through `VK_SHIFT`, `VK_LSHIFT`, `VK_RSHIFT`, and `VK_PROCESSKEY` untouched.
- **Focus Handoff & IME Context Wake (`EmbeddedPane.cs` / `NativeMethods.cs`)**: Fixes false-positive `HasCorrectKeyboardFocus()` checks when the host thread still clings to focus, ensures paired `AttachThreadInput` release in `try ... finally`, keeps Chromium focus on `Chrome_WidgetWin_*` (preventing `(0, 0)` candidate boxes), targets visible enabled input child controls on non-Chromium apps (WeChat 4.x Qt / Win32), and runs `WakeImeContext()` (`ImmGetContext` / `ImmAssociateContextEx` + `WM_IME_SETCONTEXT`) plus `SyncScreenPos(true)`.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.2.3.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.2.2` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
