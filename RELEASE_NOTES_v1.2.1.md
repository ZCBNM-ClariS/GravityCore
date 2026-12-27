# 引力核 GravityCore v1.2.1 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.2.1** 对 **`ChatWindowCollector`** 资料收集模块完成综合升级：新增**全聊天软件通用「文件名锚点」精准关联防串收**，并内置 **`WeChatAutoBinder`** 实现**微信 3.x / 4.x 独立聊天框发图自动定位群图片缓存与同账号文档目录**。两项能力均随单窗口「启用资料收集」总开关自动开启，**零新增多余开关**。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. 全聊天软件通用「文件名锚点」精准关联（自动防串收）
适用于微信 `FileStorage\File\` / `msg\file\`、QQ/TIM `FileRecv\`、Telegram `Downloads\Telegram Desktop\`、钉钉/飞书及系统默认 `Downloads\` 等多会话混用目录：
- **`ChatTextCollector.cs` 通用文件锚点提取**：不绑定任何私有控件名，扫描文本/列表/超链接节点自动识别常见文件扩展名（办公文档、PDF、WPS、压缩包、音视频与常见图片），清洗前后空格、文件大小（`1.2MB`）及状态提示（`已接收`、`已下载` 等），存入按窗口隔离的内存白名单（保留 `24 小时`）。
- **首轮基线提取 + 即时补扫重试**：开启收集的首轮基线扫描即提取当前屏幕已有文件锚点；文件落盘未命中时自动异步触发 UIA 补扫并短重试（最多约 4 秒），避免自动下载快于轮询间隔导致漏收。
- **重名后缀与省略号截断容错**：兼容 `报价单(1).pdf`、`报价单 (2).pdf`、`报价单_1.pdf`、`报价单 - 副本.pdf` 以及窄窗口截断气泡（如 `项目报价...最终版.xlsx`）。
- **`ChatFileWatcher.cs` 智能目录分流**：保持 `IncludeSubdirectories = true` 防止跨月新建目录失效；仅隔离图片目录（如微信 `MsgAttach\<群Hash>\` / `msg\attach\<Hash>\`）与 `.dat` 加密缓存免锚点直收并交由 `ChatImageDecoder.cs` 解密（同步归一化 `Thumb`/`Image` 路径便于原图覆盖缩略图），混放目录中的所有文档、音视频、压缩包与普通图片均须命中本窗口锚点才归档。

### 2. 内置 `WeChatAutoBinder.cs`（发图自动定位并回填路径）
零 Hook、零封号风险，彻底免去手动翻找乱码 Hash 文件夹：
- **全自动触发**：当 `WeChat.exe` / `Weixin.exe` 的独立聊天窗口（`WindowRole == Chat`）开启「启用资料收集」且尚未绑定有效微信群图片根目录时，自动进入待绑定状态，并在单窗口设置弹窗显示轻量状态提示条。
- **兼容微信 3.x 与 4.x 双目录回填**：自动探测注册表、`3ebffe94.ini` 与默认文档目录下的 `WeChat Files\...\FileStorage\MsgAttach\` 及 `xwechat_files\...\msg\attach\`；检测到新 `.dat` 图片变动时严格截取群根目录（不写死 `YYYY-MM`），并同步回填同账号文档目录（`FileStorage\File\` / `msg\file\`，自动受文件名锚点保护）。
- **多群并发防误绑与自动释放开销**：始终排除已被其他窗口占用的 `<群Hash>`；多窗口并发待绑时结合 `ChatTextCollector` 最近 12 秒内的图片/视图刷新信号交叉校验（平局或无信号继续等待，宁缺毋滥）。锁定后立即持久化 `config.json`、接管 `ChatFileWatcher` 监听与触发图片归档、弹出轻量托盘提示并自动释放全局探测 `FileSystemWatcher`。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.2.1.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.2.0` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.2.1** upgrades **`ChatWindowCollector`** with **universal filename-anchor matching across all chat clients** and a built-in **`WeChatAutoBinder`** for **zero-effort WeChat 3.x / 4.x group image cache & account file folder auto-binding**. Both activate automatically with the existing **Enable Data Collection** toggle (no extra switches). Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`**, zero NuGet dependencies. Signed by **`ClariS`**.

### 1. Universal Filename-Anchor Matching
- **`ChatTextCollector.cs`**: Vendor-agnostic UIA extraction of filenames from text/list/hyperlink nodes (docs, PDF, archives, audio/video, images), stripping noise (`1.2MB`, `已接收`, `Downloaded`, etc.) into a per-window 24-hour in-memory whitelist (`ConcurrentDictionary`).
- **Baseline Capture & Fast Retry**: Seeds visible anchors on the initial scan; if a file lands before the next 5s poll, triggers immediate UIA re-scan with short retry (up to ~4s).
- **Duplicate & Truncation Tolerance**: Matches `quote(1).pdf`, `quote (2).pdf`, `quote_1.pdf`, `quote - Copy.pdf`, and ellipsis-truncated bubbles (`project...final.xlsx`).
- **`ChatFileWatcher.cs` Smart Routing**: Keeps `IncludeSubdirectories = true`; group-isolated image folders (`MsgAttach\<Hash>\`, `msg\attach\<Hash>\`) and `.dat` caches bypass anchor filtering and decode via `ChatImageDecoder.cs` (with `Thumb`/`Image` normalization so full images replace thumbnails). Shared directories strictly require an anchor match for documents, media, archives, and plain images.

### 2. Built-in `WeChatAutoBinder.cs`
- **Zero-Hook Auto-Binding**: Automatically enters waiting state for `WeChat.exe` / `Weixin.exe` standalone chat windows (`WindowRole == Chat`) when data collection is enabled without a bound group cache folder, displaying a lightweight status banner in the collector dialog.
- **WeChat 3.x & 4.x Dual-Folder Support**: Discovers `FileStorage\MsgAttach\` and `msg\attach\` via registry, `3ebffe94.ini`, and default Documents paths; locks the `<GroupHash>` root (never hardcoding `YYYY-MM`) and auto-appends the sibling `FileStorage\File\` or `msg\file\` folder (protected by filename anchors).
- **Collision-Safe & Zero Idle Overhead**: Excludes already-bound hashes; cross-checks recent 12s image/UI activity when multiple WeChat chats are waiting (skips ties rather than mis-binding). Persists `config.json`, queues the trigger image, shows a toast notification, and disposes global watchers once done.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.2.1.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.2.0` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
