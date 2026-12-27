# 引力核 GravityCore v1.1.8 发布说明

> **简体中文** | [English](#english-release-notes)

**v1.1.8** 对**设置主面板及所有子设置弹窗**进行了全局视觉升级，统一为更具层次感的**深色毛玻璃 + 科技蓝微光**设计语言，并完整适配**浅色模式**与**关闭毛玻璃 / 低开销模式轻量降级**。严格兼容 **C# 5.0 / `.NET 4.x csc.exe`**，零第三方 NuGet 依赖。开发者署名统一为 **`ClariS`**。

---

## ✨ 中文更新日志

### 1. `ChatSwitch` 开关按钮立体微光重绘
- 升级为 `42×24` 现代胶囊尺寸，搭配 `18×18` 径向高光立体圆球（`RadialGradientBrush`）。
- **关闭态**：深灰暗槽渐变（`#23252C` → `#2A2D36`）+ `1px` 细描边（`#3E424E`），银白微立体圆球与柔和向下投影（浅色模式配套 `#CBD5E1` → `#DCE3F0`）。
- **开启态**：科技蓝渐变轨道（`#3B82F6` → `#6B9BF8`）+ 柔和蓝色外发光（`DropShadowEffect`）+ 高对比度珍珠白圆球。
- **平滑过渡**：滑块位移、轨道渐变与描边颜色均启用 `165ms` `CubicEase` 缓动动画，悬停时边框微提亮反馈。

### 2. 新增全局复用样式系统 `DialogStyles`
- 抽离为统一的 WPF `ResourceDictionary` 隐式样式并注入 `ChatDialogBase` 与 `HiddenDrawerPopup`，覆盖设置主面板、「资料收集与打包设置」、「窗口管理」、「添加应用」、「快捷键设置」、「分屏选择」、「更新弹窗」与「底部抽屉」：
  - **极简胶囊 `ScrollBar`**：彻底隐藏上下/左右箭头按钮与刺眼原生白条，垂直/水平默认 `6px` 胶囊滑块（悬停/拖动扩至 `8px` 并提亮），轨道平时透明、悬停微显。
  - **深色圆角 `ComboBox` & `ComboBoxItem`**：支持可编辑输入态（无双重边框）、极简透明矢量下拉箭头（展开旋转 180°）、深色卡片 `Popup` 与柔和阴影，下拉项 Hover / Selected 科技蓝高亮。
  - **圆角 `CheckBox`**：`16×16` 圆角方框（`CornerRadius="4"`），勾选态科技蓝渐变填充 + 居中圆润白色对勾 `Path`。
  - **相邻控件一并统一**：全局 `TextBox`、`PasswordBox`（`CornerRadius="6"` + 聚焦科技蓝描边）与休眠超时 `Slider`（科技蓝渐变已填充轨道 + 珍珠白圆润滑块）。

### 3. 主题卡片、胶囊单选与主按钮微光强化
- **「主题模式」选中卡片**：通透科技蓝描边（`#5B8AF7`）、柔和深蓝底色渐变（`#1E2B48` → `#273960`）与蓝光外发光，图标与文字高亮清晰。
- **胶囊单选 / SMTP 预设按钮 / 主操作按钮（确定、保存设置）**：采用科技蓝微渐变（`#4F7EF7` → `#6B96FF`）配合轻微蓝色光晕，Hover 提亮、Pressed 具备 `0.97` 轻微按压缩放反馈。

### 4. 双主题实时适配与轻量降级兼容
- 深色/浅色/跟随系统三态切换时，所有弹窗样式与控件配色实时重绘，并保留滚动位置不跳回顶部。
- 当用户关闭「毛玻璃效果」或开启「低开销轻量模式」时，自动移除控件 `DropShadowEffect` 蓝光阴影以降低渲染开销，同时保留清晰渐变底色、高对比描边与 `165ms` 开关过渡动画。

---

## 📦 下载与升级

- **单文件安装包**：`GravityCore_Setup_v1.1.8.exe`（Windows 10 / Windows 11 x64）
- **平滑覆盖升级**：已安装 `v1.1.7` 或更早版本的用户可直接双击运行覆盖升级，原有应用列表、分屏预设、快捷键与登录态完整保留。
- **源码构建**：使用 `.NET Framework 4.x csc.exe`（C# 5.0）运行 `build.ps1` 与 `build_installer.ps1` 一键编译。

---

<a id="english-release-notes"></a>

## ✨ English Release Notes

**GravityCore v1.1.8** delivers a global visual polish across the **Settings panel and all child configuration dialogs**, uniting them under a refined **dark frosted-glass + tech-blue glow** aesthetic with full **light-mode parity** and **lightweight fallback when backdrop blur is disabled**. Strictly compatible with **C# 5.0 / `.NET 4.x csc.exe`** and zero third-party NuGet dependencies. Signed by **`ClariS`**.

### 1. Redesigned `ChatSwitch` with Specular Thumb & Glow
- Upgraded to `42×24` pill geometry with an `18×18` radial-gradient thumb (`RadialGradientBrush`).
- **Off state**: Dark recessed gradient (`#23252C` → `#2A2D36`), `1px` border (`#3E424E`), silver-white specular knob with subtle drop shadow (matched light palette: `#CBD5E1` → `#DCE3F0`).
- **On state**: Tech-blue gradient track (`#3B82F6` → `#6B9BF8`) with soft blue glow (`DropShadowEffect`) and crisp pearl-white knob.
- **Smooth transitions**: `165ms` `CubicEase` animation for thumb travel, track gradient stops, and border color, plus subtle hover border brightening.

### 2. Shared Global `DialogStyles` Resource System
- Centralized reusable WPF implicit styles injected into `ChatDialogBase` and `HiddenDrawerPopup` so Settings, Chat Collector Settings, Window Manager, Add App, Hotkey Settings, Split Picker, Update Dialog, and the Drawer share one cohesive design:
  - **Minimal pill `ScrollBar`**: Removes native white bars and arrow buttons; `6px` rounded capsule thumb (expands to `8px` on hover/drag) on a transparent track.
  - **Dark rounded `ComboBox` & `ComboBoxItem`**: Clean editable text box (no double border), minimal rotating chevron, dark elevated `Popup` with soft shadow, and tech-blue hover/selected highlights.
  - **Rounded `CheckBox`**: `16×16` rounded box (`CornerRadius="4"`), tech-blue gradient fill when checked, and centered crisp white checkmark `Path`.
  - **Adjacent controls aligned**: Unified `TextBox`, `PasswordBox` (`CornerRadius="6"` + blue focus border), and hibernation `Slider` (blue gradient fill + pearl-white thumb).

### 3. Theme Cards, Pill Radios & Primary Action Buttons
- **Selected theme card**: Translucent tech-blue border (`#5B8AF7`), subtle deep-blue gradient fill (`#1E2B48` → `#273960`), and soft blue outer glow.
- **Pill radios, SMTP presets & primary buttons**: Micro-gradient tech-blue (`#4F7EF7` → `#6B96FF`) with subtle blue glow, hover brightening, and `0.97` pressed-scale feedback.

### 4. Dual-Theme Support & Lightweight Fallback
- Switching between Dark, Light, and System themes live-refreshes every control and preserves Settings scroll position.
- Disabling Backdrop Blur or enabling Low-Overhead Mode removes `DropShadowEffect` glow shadows while keeping clean gradients, crisp borders, and `165ms` switch animations.

### Download & Upgrade
- **Installer**: `GravityCore_Setup_v1.1.8.exe` (Windows 10 / 11 x64)
- **Upgrade**: Run directly over `v1.1.7` or earlier — existing apps, split presets, hotkeys, and user configs are preserved.
- **License**: [MIT License](LICENSE) · Copyright © 2026 **ClariS** · https://github.com/ZCBNM-ClariS/GravityCore
