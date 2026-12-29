# 引力核 (GravityCore) v1.3.0 更新说明

## 主要变更

### 1. 接入开源微信客户端 `agent-wechat`（重构 `ChatWindowCollector`）
- **新增核心模块 `src/AgentWeChatClient.cs`**（严格 C# 5.0 / `.NET 4.x`，零第三方 NuGet 依赖）：
  - 对齐 `agent-wechat` v4.18.0 真实协议：默认 HTTP API 地址 `http://127.0.0.1:6174`、Bearer Token 鉴权（留空时自动探测读取本机 `%LOCALAPPDATA%\agent-wechat\data\api-token`）与 **HTTP SSE** 实时事件流（`/v1/accounts/{account}/events/stream?newest=true`，断线自动按 `5s → 15s → 30s` 退避重连，游标过期自动回退）。
  - 单条共享连接按目标群 ID / 群名称精准分发，严格过滤防串群；支持消息 ID / SHA256 去重与跨重启指纹恢复。
  - **收录策略**：收录群内全部消息（含自己发出的 `outgoing` 消息），自动下载**原图 → `images/`**、**普通文件 → `files/`**、**视频 → `files/`**；语音/动画表情跳过二进制下载并在日志中记录可读占位（如 `[语音]` / `[动画表情]`）。
  - 无缝保留 `SchedulePackager.cs` 与 `GroupMailSender.cs` 下游流水线（`chat_log_YYYY-MM-DD_HHmm-HHmm.md`、`>20MB` 分包、默认 `15 天` 自动清理、SMTP 发信、定时心跳与 IMAP 远程指令）。
- **清理旧本地抓取逻辑**：
  - 移除 `ChatTextCollector.cs`、`ChatFileWatcher.cs`、`ChatImageDecoder.cs`、`ChatImagePreloader.cs`、`WeChatAutoBinder.cs` 与 `WinOcrHelper.cs`，并从 `build.ps1` / `GravityCore.csproj` 中移除 `UIAutomationClient`、`UIAutomationTypes` 与 WinRT `.winmd` 引用，补充 `System.Net.Http` 与 `System.Web.Extensions`。
  - 旧版 `config.json` 中残留的 `WatchDirectories`、`EnableScrollPreload`、`WeChatV2AesKey` 字段反序列化时静默忽略，升级无报错。
- **精简「资料收集与打包设置」弹窗**：
  - 移除本地监听目录列表、自动绑定状态提示与微信 V2 AES 密钥设置项。
  - 新增 `HTTP API 地址`、`事件流地址（可选覆盖）`、`API Token（可选，留空自动读取本机）`、`目标群 ID / 名称` 与「测试连接 / 拉取群列表」下拉点选功能。

### 2. 侧边栏浏览器图标左下角「下载完成蓝色标点提醒」
- 将 Chrome / Chromium 类外部嵌入浏览器图标左下角下载指示升级为三态状态机（`Idle` / `Downloading` / `Completed`）：
  - **下载中**：保持青蓝色环形进度条 + 向下箭头。
  - **下载已完成、待查看**（仅在后台未查看时点亮）：切换为 `#3B82F6` 蓝色圆点，配备与侧栏背景同色的不透明实心圆形底座，`Panel.ZIndex` 隔离选中外框且不被 `ClipToBounds` 裁切。
  - **无任务 / 已查看**：底座与圆点/进度环一并隐藏。
- 点击侧栏切换到该浏览器或将其放入分屏时自动清除蓝点；若在蓝点显示期间发起新下载任务，立即切回进度环。
- 悬停显示左下角分屏按钮时平滑淡出避让，移开后自动恢复。
- 同时兼容浏览器扩展桥接与原生 `*.crdownload` 零配置监听。

### 3. 状态监控优化（随本次一并发布）
- 优化 `scripts/gravitycore_status_hook.js` 与 `src/AppStatusMonitor.cs`，自动清理超时/已删除的 Antigravity 会话状态，避免陈旧 `working` / `waiting` 状态常驻。

## 升级说明

下载 `GravityCore_Setup_v1.3.0.exe` 直接运行，安装程序会自动安全退出旧版实例、覆盖升级程序文件，并完整保留您原有的应用列表、分屏预设与 `config.json` 配置。
