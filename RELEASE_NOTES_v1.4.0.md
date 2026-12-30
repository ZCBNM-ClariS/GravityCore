# GravityCore v1.4.0

> 开发者：**ClariS** · 技术栈：C# 5.0 / `.NET Framework 4.x` / WPF / Win32（零第三方 NuGet 依赖）

## ⚠️ 重要变更：彻底移除 `agent-wechat` 插件
- **因 `agent-wechat` 属于非官方协议客户端，容易触发微信风控踢下线，本版本已彻底移除 `agent-wechat` 插件**，包括 `AgentWeChatClient.cs`、`AgentWeChatPane.cs`、「添加应用」微信扫码登录页及对应配置项（`AgentWeChatBaseUrl` / `AgentWeChatWsUrl` / `AgentWeChatApiToken` / `AgentWeChatTargetGroupId` 等）。
- 旧版 `config.json` 若仍保留上述字段，反序列化时静默忽略，不会报错或丢失其他应用配置。
- 完整保留下游流水线：`SchedulePackager.cs`（定时打包 `.zip`、>20MB 分卷、自动清理）、`GroupMailSender.cs`（SMTP 邮件投递）、心跳查询与收集期自动免打扰。

## ✨ 新功能与改进

### 1. 接入 `wechat_decrypt_go` 本地只读解密工作流（强绑定独立聊天窗 + 双开隔离）
- 新增 `WeChatDecryptClient.cs`（原生 `HttpClient` + `JavaScriptSerializer`，零第三方依赖），对接本地只读解密工具 `sbgayhub/wechat_decrypt_go`（已增强支持 `--config` / `--port` / `--pid` / `--no-open`、`/api/health`、`/api/sessions` 及图片/文档本地路径解析）。
- **核心边界规则（防多微信串号/串群）**：严禁监听主微信窗口全量消息；**仅**当目标群聊被**单独弹出为独立窗口并嵌入引力核（`WindowRole == Chat`）**且开启「启用资料收集」时，才允许订阅对应账号端口的 SSE 流并按「所属账号 + 目标群 `talker`」精准落盘（`chat_log_YYYY-MM-DD_HHmm-HHmm.md`、`images/`、`files/`）。
- 内置 **多账号自动扫描**、**一键 UAC 管理员提权提取密钥**（数据库密钥 + 图片 XOR/V2 AES 密钥）与后台多端口静默服务托管。

### 2. 修复 Chrome 嵌入引力核后无法在地址栏（Omnibox）输入文字
- 在 `EmbeddedPane.cs` 增加 `WM_SETFOCUS` / `WM_MOUSEACTIVATE` 焦点接管，主动点击时强制刷新屏幕坐标（`SyncScreenPos(true)`）并保留短时 `AttachThreadInput`（`try ... finally` 立即解绑），确保不破坏 Chromium TSF 中文输入法。
- 在 `WindowDockManager.cs` 修复 `OnPaneParentNotifyNeedsFocus` 在 Omnibox 下拉联想框出现时误中止聚焦的问题，确保敲击字母、数字、退格与回车均正常响应。

### 3. 新增 Chrome「提取单个网页标签出来左右分屏」（共享登录态）
- **方案 A**：在 Chrome 右键菜单或分屏选择器中点击 **「从 Chrome 提取当前网页分屏」**，优先通过浏览器扩展 Bridge（或 UIA 地址栏兜底）读取当前标签页 URL，以独立 `--app=<url>` 窗口载入（100% 共享 Chrome 登录态）并自动吸附到另一侧分屏。
- **方案 B**：支持将手动从 Chrome 拖出的独立 `Chrome_WidgetWin_1` 窗口一键吸附至左/右侧分屏。
- 提取出的网页槽位不污染侧栏常驻列表，退出或关闭该分屏槽位时自动恢复单窗口铺满，不影响主 Chrome 其余标签页。

## 安装包说明
- 本次发布仅包含 **Windows 10 / Windows 11** 单文件安装程序：`GravityCore_Setup_v1.4.0.exe`。
