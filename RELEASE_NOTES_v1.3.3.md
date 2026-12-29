# 引力核 (GravityCore) v1.3.3 更新说明

## 主要变更

### 1. 可选插件：接入 `gemini-api` CLI 打包自动摘要
- **全局设置新增「Gemini CLI 打包自动摘要（可选）」卡片**（位于「设置 → 邮件与收集」最下方）：
  - 沿用深色毛玻璃卡片与科技蓝 `ToggleSwitch` 样式，默认关闭，**兼容旧版 `config.json`**（缺失字段按默认关闭安全加载）。
  - 提供 4 项配置：`GeminiCliEnabled`、`GeminiCliPath`（留空自动探测 `gemini-api` / `gemini-api-cli`）、`GeminiCliModel`（默认 `gemini-2.5-flash`）、`GeminiCliPromptTemplate`（默认提取重点待办、决策及报价/金额/日期/合同状态表格，缺失项标 `[待确认]`）。
  - 附带 **「浏览…」「检测 CLI」「恢复默认提示词」「保存摘要设置」** 按钮，API 认证复用本机 `gemini-api` 环境变量/密钥链。
- **新增零依赖独立封装 `GeminiCliHelper.cs`**：
  - 使用 `.NET 4.x` 原生 `System.Diagnostics.Process` 静默调用，通过 UTF-8 标准输入传递指令与内容，兼容 `.exe` 与 `.cmd`/`.bat` 包装脚本。
  - **省 Token 策略**：仅读取本时段 `chat_log_*.md` 与 `files/` 下 ≤64 KB 的小体积文本/表格文件（最多 5 个），图片与其他大文件仅附文件名清单，总输入上限 60,000 字符。
  - **超时与优雅降级**：60 秒超时保护；CLI 未安装、超时、限流（429）或异常时仅写日志并跳过摘要，**绝不阻塞 `.zip` 打包与邮件发送**。

### 2. 打包与邮件正文联动
- 在 `SchedulePackager.cs` 生成 `.zip` 前自动生成 **`summary_YYYY-MM-DD_HHmm-HHmm.md`**，与原始 `chat_log_*.md`、`images/`、`files/` 一并打包（全部原始文件完整保留）。
- 在 `GroupMailSender.cs` 发送打包邮件时，自动将纯文本 Markdown 摘要附加在**第 1 包**邮件正文顶部（超 8,000 字符自动截断并提示查看压缩包内完整文件），方便手机端一眼掌握重点。

## 升级说明

下载 `GravityCore_Setup_v1.3.3.exe` 直接运行覆盖升级，完整保留原有应用列表与 `config.json` 配置。
