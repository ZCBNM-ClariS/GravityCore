# 引力核（GravityCore）跨电脑开发迁移指南

本工程包包含完整的源码、标准 IDE 工程文件、离线 `WebView2` 依赖以及完整的 `.git` 历史记录，解压到其他 Windows 10 / 11 电脑后即可直接继续开发、编译和发版。

## 1. 解压建议

建议将压缩包解压到不含特殊权限限制的目录，例如：

- `E:\GravityCore`
- `D:\Projects\GravityCore`

## 2. 免 Visual Studio 直接构建（推荐）

本项目使用 Windows 自带的 `.NET Framework 4.x` `csc.exe` 编译，且工程包已内置离线 `vendor\webview2\` 依赖（无需联网拉取 NuGet）：

```powershell
cd GravityCore

# 编译主程序（输出 dist\GravityCore.exe）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 打包单文件安装包（输出 dist\GravityCore_Setup_v1.1.7.exe）
powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
```

## 3. 使用 IDE 打开工程文件

可直接用 **Visual Studio**、**JetBrains Rider** 或 **VS Code** 打开根目录的：

- 解决方案：`GravityCore.sln`
- 主程序工程：`GravityCore.csproj`
- 安装器源码工程：`installer\GravityCoreSetup.csproj`（仅用于代码编辑与导航；最终带嵌入式资源的单文件 `.exe` 请运行 `build_installer.ps1` 构建）

> **注意**：工程已锁定 `<LangVersion>5</LangVersion>` 以保持与 `build.ps1` 的 `.NET 4.x csc.exe` 完全一致，请勿使用 C# 6+ 语法（如 `?.`、`$"..."`、`nameof`、`out var`、表达式体 `=>` 等）。

## 4. 在新电脑启用 Antigravity 双角标状态监听

如果要让新电脑上的侧边栏实时显示 Antigravity 的「工作中 / 等待交互 / 任务完成」状态，请在新电脑执行一次（需已安装 Node.js）：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install_antigravity_hook.ps1
```

该脚本会自动将 `scripts\gravitycore_status_hook.js` 复制到 `%USERPROFILE%\.gemini\config\scripts\`，并安全合并写入 `%USERPROFILE%\.gemini\config\hooks.json`（保留你原有的其他 Hook 配置）。

## 5. Git 仓库说明

工程包内已完整包含 `.git\` 目录（含 `main` 分支、全部提交历史、`v1.0.0` / `v1.0.1` / `v1.0.2` / `v1.1.5` / `v1.1.6` 标签及 `origin` 远程地址 `https://github.com/ZCBNM-ClariS/GravityCore.git`）。在新电脑解压后可直接执行 `git status`、`git pull`、`git push` 继续协作与发版。
