# 引力核 (GravityCore) v1.2.5 更新说明

> 开发者：**ClariS** · 仅支持 Windows 10 / Windows 11 (x64) · C# 5.0 / `.NET Framework 4.x csc.exe` · 零第三方 NuGet 依赖

## 本次更新内容

### 1. 移除“嵌入软件消息 → 引力核系统托盘弹窗”转发（直用软件自身通知）
- **停用并移除主动托盘弹窗转发**：移除由引力核弹出的 AI 完成/等待回答通知、浏览器网页/下载完成通知、聊天窗口「新消息」提醒卡片，以及 `AppErrorMonitor` 通用报错弹窗。
- **不再拦截嵌入软件原生通知**：保留各软件自带的系统/桌面通知正常显示，清理多余的节流定时器、报错轮询线程与 Favicon 异步下载开销。
- **保留原有核心交互与提醒**：
  - 完整保留侧边栏图标上的双/四角标状态指示（运行绿/灰点、AI 工作中转圈/黄点/蓝点、FlClash 状态点、浏览器左下角下载进度环与右下角未读数字角标）。
  - 完整保留点击 `×` 最小化到系统托盘（不杀内部窗口）、左上角最小化按钮，以及全屏按钮上方的「免打扰」开关（开启后静默引力核内置非紧急提示，不影响软件原生通知与侧栏角标）。
  - 完整保留 `ChatWindowCollector` 资料收集与定时打包确认、打包/邮件结果（失败带重试按钮）及微信自动绑定提示。
- **精简界面与配置**：从聊天收集设置对话框移除已下线的「后台/隐藏时新消息托盘提醒」开关（底层保留 `EnableNewMessageToast` 与 `DoNotDisturb` 字段以兼容旧版 `config.json`）；`TrayToastWindow.cs` 精简为纯窗口垂直堆叠定位器 `TrayToastManager`。

### 2. 修复 `ChatTextCollector` / `WinOcrHelper` OCR 兜底误抓其他窗口
- **根因定位**：切换内嵌微信窗口时 `PaneHwnd` 被隐藏但后台 OCR 仍继续执行；且 Windows DWM 对 `SetParent` 后的 `WS_CHILD` 子窗调用 `PrintWindow(PW_RENDERFULLCONTENT)` 会抓到宿主窗口从 `(0,0)` 开始的合成画面（含侧栏与当前激活应用）。
- **严格窗口有效性、可见性与进程归属双重校验**：每次 OCR 前强制校验 `IsWindow`、`!IsHungAppWindow`、`!IsIconic`、目标与宿主可见性，并通过 `GetWindowThreadProcessId` 确认进程仍为目标聊天进程（`Weixin` / `WeChat` 互通）。
- **内嵌子窗多点 `WindowFromPoint` 防遮挡校验**：在裁切后的中间消息显示区域内采样 5 个点（中心 + 4 内缩角），只要中心点未命中目标子树、有效命中 `< 4/5` 或任意采样点命中其他进程窗口，直接跳过本轮 OCR。
- **分流 `PrintWindow(PW_RENDERFULLCONTENT)` 抓图与精准裁切（零 `CopyFromScreen`）**：
  - 独立顶层窗直接 `PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT)`，再按 DPI 自适应边距裁切出中间消息显示区（排除标题栏、侧栏 chrome 与底部输入框）。
  - 内嵌 `WS_CHILD` 窗在通过上述未遮挡校验后，对顶层宿主 `PrintWindow(rootHwnd, hdc, PW_RENDERFULLCONTENT)` 并按微信子窗消息区的物理坐标精确裁切，彻底避开引力核侧边栏与分屏另一侧窗口。
  - 新增全黑帧 / 纯色空白帧检测；任何失败、遮挡或无效帧直接跳过本轮 OCR，**绝不回退屏幕矩形截图**。
- **调试日志**：`ChatTextCollector[DEBUG]` 记录每轮 OCR 抓图模式（`pw-direct` / `pw-host-crop`）、进程名、裁切尺寸、识别行数或 `skip:<reason>` 跳过原因。

## 升级方式
下载 `GravityCore_Setup_v1.2.5.exe` 直接运行，安装程序会自动安全退出旧版实例（保护已内嵌窗口）、覆盖升级程序文件，并完整保留您原有的应用列表、分屏预设与 `config.json` 配置。
