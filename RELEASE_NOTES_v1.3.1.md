# 引力核 (GravityCore) v1.3.1 更新说明

## 主要变更

### 内置微信扫码登录窗口（无需打开外部脚本）
- **新增原生 WPF 登录弹窗 `AgentWeChatLoginDialog`**：
  - 白底圆角二维码展示区（深色主题下清晰扫码），实时轮询登录状态（待扫码 → 待手机确认 → 登录成功自动关闭），支持一键刷新二维码，关闭窗口时自动取消未完成的登录请求。
  - **两处直观入口**：
    1. 全局 **「设置 → 聊天软件收集与远程控制 → agent-wechat 微信服务与登录」** → **「打开微信登录窗口」**（随时可点，同时展示服务与登录账号实时状态）。
    2. 聊天窗口右键 **「资料收集与打包设置 → agent-wechat 接口与目标群」** → **「微信扫码登录」**（扫码成功后自动拉取群列表填入下拉框）。
- **本地 `agent-wechat` 服务自动拉起**：
  - 当检测到 `http://127.0.0.1:6174` 未启动且 `%LOCALAPPDATA%\agent-wechat\wx.exe` 存在时，打开登录窗口、测试连接或后台采集循环会自动静默启动 `wx.exe daemon start`，无需手动寻找脚本。
- 对齐 `GET /v1/accounts` 真实字段（`authenticated` / `connection` / `ownUsername` / `alias`）判断账号登录状态。

## 升级说明

下载 `GravityCore_Setup_v1.3.1.exe` 直接运行覆盖升级，完整保留原有应用列表与 `config.json` 配置。
