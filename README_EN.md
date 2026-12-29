<div align="center">

# GravityCore

**A lightweight Windows multi-app aggregation workspace built with WPF, Win32, and WebView2**

[简体中文](README.md) | English

[![Version](https://img.shields.io/badge/version-v1.3.3-3B82F6.svg)](https://github.com/ZCBNM-ClariS/GravityCore/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(x64)-0078D6.svg)](#system-requirements)
[![Framework](https://img.shields.io/badge/.NET-Framework%204.x%20(C%23%205.0)-512BD4.svg)](#build-from-source)
[![License](https://img.shields.io/badge/license-MIT-22C55E.svg)](LICENSE)

</div>

---

## Overview

**GravityCore** (developed by **ClariS**) is a lightweight Windows 10 / Windows 11 (x64) desktop workspace that unifies native Windows applications and web apps inside a single minimal dark sidebar window. Powered by **WPF + Win32 (`SetParent` / `SetWindowPos`) + Microsoft Edge WebView2**, it delivers low-latency switching, live status badges, split-screen presets, smart link routing, and global hotkey efficiency.

- **License**: [MIT License](LICENSE) (Copyright © 2026 ClariS)
- **Zero-IDE Build**: Compiles directly with Windows built-in `.NET Framework 4.x csc.exe` (C# 5.0) — no Visual Studio required

---

## Key Features

### 1. Four-Corner Smart Status Badge System

App avatars are implemented as a decoupled WPF control (`AppAvatarBadge`) with clear corner roles shared across the **main sidebar (collapsed & expanded)**, **fullscreen hover rail**, **tray hover cards**, and **split picker**, each framed with an opaque surface-matched cutout disc for crisp separation from selection rings:

| Category | Corner | Indicator | Meaning |
| :--- | :--- | :--- | :--- |
| **All Apps** | Top-left | Green `#22C55E` / Gray `#6B7280` | Running / Stopped (selection ring marks active app) |
| **Persistent Mode / Switch**<br/>(FlClash / Clash / Mihomo, etc.) | **Top-right** | Blue `#3B82F6` | Proxy active (System Proxy or TUN mode; differentiated in tooltip) |
| **Persistent Mode / Switch** | **Top-right** | Red `#EF4444` | Proxy off / standby |
| **Persistent Mode / Switch** | **Top-right** | Yellow `#EAB308` | Proxy error / offline (stays visible when bottom split buttons hover) |
| **AI Tools**<br/>(Antigravity, Gemini & extensible rules) | Bottom-right | Blue rotating arc | Working (generating / thinking / calling tools) |
| **AI Tools** | Bottom-right | Yellow `#EAB308` | Waiting for input / permission / login |
| **AI Tools** | Bottom-right | Blue `#3B82F6` | Done / new result ready (persists in background until viewed; fades after 3s in foreground) |
| **Embedded Browsers**<br/>(Chrome / Chromium) | Bottom-right | Red pill counter | Unread notifications (capped at `99+`) |
| **Embedded Browsers** | Bottom-left | Cyan progress ring / Blue dot `#3B82F6` | Progress ring while downloading; blue dot after background completion until viewed |

- **Extensible AI Status Rules (`AiStatusProviders.cs`)**: Built-in rules cover Antigravity (via `scripts/gravitycore_status_hook.js`), Google Gemini (log tailing + WebView2 DOM probe), ChatGPT / OpenAI, Claude, DeepSeek, Kimi / Moonshot, and proxy clients.
- **Broad Proxy Core Compatibility (`AppStatusMonitor.cs`)**: Zero-traffic local probing supporting `FlClashCore`, `verge-mihomo`, `verge-mihomo-alpha`, `mihomo`, `mihomo-alpha`, `clash-meta`, `clash-verge`, `clash-nyanpasu`, `clash-core`, `clash-win64`, `clash-rs`, and `clash`, plus `Wintun` / `Meta Tunnel` / `Mihomo` interfaces. Avoids false error badges when the configured local proxy port is reachable.
- **Zero-Config Browser Badge Monitoring (`BrowserMonitorService.cs`)**: Works out of the box with no extension required to sync sidebar download rings and unread counters without intercepting native app notifications. An optional companion extension is included in `browser_extension/`.

### 2. Smooth Window Hosting & Interactions

- **Short-Travel Damped Slide Transitions (`SlideTransitionOverlay.cs`)**: Uses smooth `CubicOut` easing without harsh bounce alongside a gliding sidebar selection ring. Includes a **Lightweight Switch Animation (Low-Overhead)** mode that also auto-engages when backdrop blur is disabled or frame drops occur.
- **Borderless Fullscreen/Maximize & High-DPI IME Tracking**: Configured for `Per-Monitor V2` DPI awareness, eliminates white borders on maximized/fullscreen views, and calls `SyncScreenPos` to keep embedded child coordinates synchronized so IME/TSF candidate windows track accurately across multi-monitor and high-DPI setups.
- **Optional Backdrop Blur**: Toggle blur freely; disabling invokes `DisableBackdrop` to fall back to a solid opaque background, lowering GPU overhead.
- **Flexible Sidebar & Context Menu**:
  - Switch sidebar docking between **Left** and **Right**.
  - Collapse/expand, scroll smoothly inside the rail, and **drag to reorder** (with live insertion indicator, synced with `Alt + 1~9` and tray hover cards).
  - Rich context menu: **Restart in pane**, **Detach to standalone / Redock**, **Mute / Unmute**, **Quit app**, **Remove from sidebar**, plus reload/DevTools/open-in-browser for WebView2 panes.
- **Split View & Workspace Presets (`EmptySplitPlaceholder.cs` / `SplitPickerDialog.cs`)**:
  - Symmetric left/right corner split buttons on app icons with hover debounce.
  - Drag apps onto the left or right half of the workspace to snap split.
  - Empty-slot picker and tray menu include saved **Split Presets** for one-click workspace switching.

### 3. Productivity & Workflow Loops

- **Customizable Global Hotkeys & Compact Radial Menu (`HotkeyManager.cs` / `RadialMenuWindow.cs`)**:
  - Record and validate global shortcuts with conflict detection in Settings.
  - Hold **`Alt + Right-Click`** to open a compact icon-only radial menu centered at the cursor (supports host-only or global trigger toggle).
- **Smart Link Routing & OAuth Round-Trip (`LinkRedirectRouter.cs`)**:
  - Prioritizes opening external links inside your embedded browser (falling back to the system default browser if none is configured).
  - Detects OAuth sign-ins, loopback callbacks, and custom protocol redirects (e.g., `tg://`, `weixin://`) and automatically returns focus to the originating app.
- **Drag-Hover Cross-App Switching**: Drag files or text over a sidebar icon and pause briefly to switch directly into the target app.
- **In-Pane Restart Overlay (`RestartOverlayWindow.cs`)**: Displays a clean dark spinner overlay during native or WebView2 restarts to eliminate visual flicker.
- **Background Hibernation & Memory Protection (`HibernationManager.cs`)**: Freezes idle WebView2 panes and applies EcoQoS + working-set trimming to idle native processes, waking instantly on switch. Active apps, proxies, downloads, and whitelisted apps are automatically excluded.
- **Do Not Disturb / Focus Mode**: Mutes GravityCore's non-urgent built-in hints without suppressing native app notifications or sidebar badges.
- **System Integration & Lifecycle**: Close-to-tray, single-instance guard, startup launch and silent start-minimized-to-tray, persistent active app & split ratio, and tray hover control cards with native tray menu passthrough.

### 4. Built-in Updater, Bilingual UI & Modern Dark Installer

- **GitHub Auto-Updater (`UpdateService.cs` / `UpdateDialog.cs`)**: TLS 1.2 release checking, download progress, EXE verification, and one-click installer launch with configurable repository slug and auto-check/download toggles.
- **Instant Bilingual Switching (`Localization.cs`)**: Switch seamlessly between System, Simplified Chinese, and English across the app, menus, dialogs, and installer.
- **Gemini Widescreen Patch Disabled**: Since v1.1.x, the legacy widescreen CSS/JS injection patch is disabled to eliminate unnecessary DOM scanning overhead and preserve Gemini's native layout width inside WebView2.
- **Redesigned Frameless Dark Installer (`installer/GravityCoreSetup.cs`)**:
  - Replaces the white native title bar with a rounded `#0F1117` frameless card and draggable header (small icon, subtle title, `EN / 中文` switcher, dark minimize & close buttons).
  - Soft blue-indigo glowing icon backdrop, subtle translucent upgrade capsule banner with blue dot indicator, rounded dark path input, and 4 custom blue-accent checkboxes (desktop shortcut, Start Menu shortcut, launch at startup, launch after install).
  - Slim `6px` rounded gradient progress bar (`#3B82F6` → `#60A5FA`) and matching custom rounded dark dialogs (`DarkDialog`) replacing every native `MessageBox`.
  - Smooth in-place upgrades safely close running instances while preserving all user apps, presets, and config. All PE assembly metadata is consistently signed **`ClariS`**.

---

## Default Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Alt + Space` | Show / hide main window |
| `Alt + Up` / `Alt + Q` | Switch to previous app |
| `Alt + Down` / `Alt + E` | Switch to next app |
| `Alt + 1 ~ 9` | Jump to app by sidebar order |
| `Alt + B` | Collapse / expand sidebar |
| `Alt + ,` | Open Settings |
| `Alt + U` | Jump to app with unread / pending action |
| `Alt + Right-Click` | Open compact icon-only radial menu at cursor |

> Global shortcuts can be customized in **Settings → Customize global shortcuts…** and are persisted automatically.

---

## System Requirements

- **OS**: Windows 10 / Windows 11 (x64)
- **Runtime**: `.NET Framework 4.x` (preinstalled on Windows 10 / 11)
- **WebView**: Microsoft Edge **WebView2 Runtime** (preinstalled on Windows 11; guided prompt shown if missing)

---

## Quick Start

### Option 1: Install from Releases (Recommended)

1. Download **`GravityCore_Setup_v1.2.3.exe`** from [GitHub Releases](https://github.com/ZCBNM-ClariS/GravityCore/releases).
2. Double-click to run:
   - Fresh install: click **Install Now** (supports any writable directory).
   - Upgrade: existing installations are detected automatically and show **Upgrade Now**, closing the old instance gracefully while keeping all apps, presets, and config intact.
3. *(Optional)* To enable Antigravity live status badges (requires Node.js):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\install_antigravity_hook.ps1
   ```
4. *(Optional)* Load `browser_extension/` into Chromium browsers for exact real-time download progress and tab notification forwarding.

### Option 2: Build from Source

No Visual Studio required — builds directly with Windows `.NET Framework 4.x csc.exe` (C# 5.0):

```powershell
# 1. Clone the repository
git clone https://github.com/ZCBNM-ClariS/GravityCore.git
cd GravityCore

# 2. Build the main executable (auto-fetches official Microsoft.Web.WebView2 packages on first run)
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 3. Package the single-file installer (outputs dist\GravityCore_Setup_v1.2.3.exe)
powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
```

> Tip: Pass `-UpdateShortcut` to `build.ps1` to refresh your desktop shortcut. `GravityCore.sln` / `GravityCore.csproj` (locked to `<LangVersion>5</LangVersion>`) are also included for IDE navigation.

---

## Repository Structure

```text
GravityCore/
├── assets/                          # App icons (gravitycore_icon.png / app.ico)
├── browser_extension/               # Optional Chromium companion bridge extension
├── installer/
│   ├── GravityCoreSetup.cs          # Frameless dark installer, upgrader & uninstaller
│   └── GravityCoreSetup.csproj      # Installer editing project
├── scripts/
│   ├── fetch_webview2.ps1           # Official Microsoft.Web.WebView2 fetcher
│   ├── gravitycore_status_hook.js   # Antigravity lifecycle status hook
│   └── install_antigravity_hook.ps1 # One-command Antigravity hook installer
├── src/                             # Main app source (WPF + Win32 + WebView2, C# 5.0)
├── app.manifest                     # Per-Monitor V2 DPI awareness manifest
├── build.ps1                        # Main app build script
├── build_installer.ps1              # Single-file installer build script
├── DEV_MIGRATION_GUIDE.md           # Cross-PC development migration guide
├── GravityCore.csproj               # Main project file (LangVersion=5)
├── GravityCore.sln                  # Solution file
├── LICENSE                          # MIT License
├── README.md                        # Chinese documentation
├── README_EN.md                     # English documentation (this file)
└── RELEASE_NOTES_v*.md              # Release notes (including v1.2.3)
```

---

## Data & Configuration Paths

- User config: `%APPDATA%\WindowDockHub\config.json`
- Runtime log: `%APPDATA%\WindowDockHub\app.log`
- Status snapshot: `%APPDATA%\WindowDockHub\status\antigravity.json`
- WebView2 profile & sessions: `%APPDATA%\WindowDockHub\WebView2Data\`
- Downloaded updates: `%APPDATA%\WindowDockHub\updates\`

> Upgrades and uninstalls preserve your user configuration and sign-in data by default.

---

## License

Released under the [MIT License](LICENSE) · Copyright © 2026 **ClariS**.
