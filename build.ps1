param(
    [switch]$UpdateShortcut
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$vendorWv2Dir = Join-Path $root 'vendor\webview2'
$fetchScript = Join-Path $root 'scripts\fetch_webview2.ps1'
$vendorFontDir = Join-Path $root 'vendor\fonts'
$fetchFontScript = Join-Path $root 'scripts\fetch_lxgw_font.ps1'

New-Item -ItemType Directory -Force -Path $distDir, $assetsDir | Out-Null

# 0. Ensure official Microsoft.Web.WebView2 binaries are available
if (-not (Test-Path $fetchScript)) {
    throw "未找到 WebView2 获取脚本: $fetchScript"
}
& powershell -ExecutionPolicy Bypass -File $fetchScript -TargetDir $vendorWv2Dir
if ($LASTEXITCODE -ne 0) {
    throw "获取 Microsoft.Web.WebView2 依赖失败，退出码: $LASTEXITCODE"
}

$wv2Core = Join-Path $vendorWv2Dir 'Microsoft.Web.WebView2.Core.dll'
$wv2Wpf = Join-Path $vendorWv2Dir 'Microsoft.Web.WebView2.Wpf.dll'
$wv2Loader = Join-Path $vendorWv2Dir 'WebView2Loader.dll'
foreach ($f in @($wv2Core, $wv2Wpf, $wv2Loader)) {
    if (-not (Test-Path $f)) { throw "缺少 WebView2 依赖文件: $f" }
}

# 0b. Ensure LXGW WenKai Lite (Regular + Medium) TTF fonts are available
if (-not (Test-Path $fetchFontScript)) {
    throw "未找到霞鹜文楷字体获取脚本: $fetchFontScript"
}
& powershell -ExecutionPolicy Bypass -File $fetchFontScript -TargetDir $vendorFontDir
if ($LASTEXITCODE -ne 0) {
    throw "获取 LXGW WenKai Lite 字体失败，退出码: $LASTEXITCODE"
}
$vendorFontRegular = Join-Path $vendorFontDir 'LXGWWenKaiLite-Regular.ttf'
$vendorFontMedium = Join-Path $vendorFontDir 'LXGWWenKaiLite-Medium.ttf'
foreach ($vf in @($vendorFontRegular, $vendorFontMedium)) {
    if (-not (Test-Path $vf)) { throw "缺少字体文件: $vf" }
}

$masterPngPath = Join-Path $assetsDir 'gravitycore_icon.png'
$iconPath = Join-Path $assetsDir 'app.ico'
$exePath = Join-Path $distDir 'GravityCore.exe'
$manifestPath = Join-Path $root 'app.manifest'

# 1. Stop only instances launched from THIS repository's dist\ folder
#    (Never disturb a separately installed GravityCore instance on the host machine.)
$distExeFull = [System.IO.Path]::GetFullPath($exePath)
$localProcs = @(Get-Process -Name 'GravityCore' -ErrorAction SilentlyContinue | Where-Object {
    try {
        $_.Path -and ([System.IO.Path]::GetFullPath($_.Path) -eq $distExeFull)
    } catch { $false }
})
if ($localProcs.Count -gt 0) {
    $localProcs | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

# 2. Generate multi-size Windows .ico (16..256) from assets\gravitycore_icon.png
if (-not (Test-Path $masterPngPath)) {
    throw "未找到引力核源图标文件: $masterPngPath"
}

Add-Type -AssemblyName System.Drawing
$master = [System.Drawing.Bitmap]::FromFile($masterPngPath)
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngDatas = New-Object System.Collections.Generic.List[byte[]]
foreach ($sz in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($master, 0, 0, $sz, $sz)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngDatas.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}
$master.Dispose()

$fs = [System.IO.File]::Create($iconPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $pngDatas[$i]
    $wByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($wByte); $bw.Write($wByte); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($data in $pngDatas) { $bw.Write($data) }
$bw.Close(); $fs.Close()

# 3. Compile GravityCore.exe with .NET Framework 4.x csc.exe (C# 5.0)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$fwDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'

$sources = @(
    (Join-Path $root 'src\AssemblyInfo.cs'),
    (Join-Path $root 'src\Localization.cs'),
    (Join-Path $root 'src\NativeMethods.cs'),
    (Join-Path $root 'src\Models.cs'),
    (Join-Path $root 'src\AiStatusProviders.cs'),
    (Join-Path $root 'src\AudioMuteHelper.cs'),
    (Join-Path $root 'src\Theme.cs'),
    (Join-Path $root 'src\AppAvatarBadge.cs'),
    (Join-Path $root 'src\AppStatusMonitor.cs'),
    (Join-Path $root 'src\BrowserMonitorService.cs'),
    (Join-Path $root 'src\LinkRedirectRouter.cs'),
    (Join-Path $root 'src\TrayToastWindow.cs'),
    (Join-Path $root 'src\WeChatDecryptClient.cs'),
    (Join-Path $root 'src\GeminiCliHelper.cs'),
    (Join-Path $root 'src\GroupMailSender.cs'),
    (Join-Path $root 'src\SchedulePackager.cs'),
    (Join-Path $root 'src\StatusHeartbeatMailer.cs'),
    (Join-Path $root 'src\MailCommandListener.cs'),
    (Join-Path $root 'src\ChatWindowCollector.cs'),
    (Join-Path $root 'src\ChatCollectorUi.cs'),
    (Join-Path $root 'src\HibernationManager.cs'),
    (Join-Path $root 'src\UpdateService.cs'),
    (Join-Path $root 'src\HotkeyManager.cs'),
    (Join-Path $root 'src\RadialMenuWindow.cs'),
    (Join-Path $root 'src\SlideTransitionOverlay.cs'),
    (Join-Path $root 'src\RestartOverlayWindow.cs'),
    (Join-Path $root 'src\EmptySplitPlaceholder.cs'),
    (Join-Path $root 'src\SplitSwapOverlayWindow.cs'),
    (Join-Path $root 'src\EmbeddedPane.cs'),
    (Join-Path $root 'src\WebViewPane.cs'),
    (Join-Path $root 'src\WindowDockManager.cs'),
    (Join-Path $root 'src\Dialogs.cs'),
    (Join-Path $root 'src\HotkeySettingsDialog.cs'),
    (Join-Path $root 'src\UpdateDialog.cs'),
    (Join-Path $root 'src\SplitPickerDialog.cs'),
    (Join-Path $root 'src\FloatingImeBar.cs'),
    (Join-Path $root 'src\SidebarWindow.cs'),
    (Join-Path $root 'src\Program.cs')
)

$cscArgs = @(
    '/nologo',
    '/codepage:65001',
    '/target:winexe',
    '/optimize+',
    '/platform:x64',
    "/out:$exePath",
    "/win32manifest:$manifestPath",
    "/win32icon:$iconPath",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$wpfDir\UIAutomationClient.dll",
    "/r:$wpfDir\UIAutomationTypes.dll",
    "/r:$fwDir\System.Xaml.dll",
    "/r:$fwDir\System.Windows.Forms.dll",
    "/r:$fwDir\System.Drawing.dll",
    "/r:$fwDir\System.Runtime.Serialization.dll",
    "/r:$fwDir\System.Security.dll",
    "/r:$fwDir\System.IO.Compression.dll",
    "/r:$fwDir\System.IO.Compression.FileSystem.dll",
    "/r:$fwDir\System.Net.Http.dll",
    "/r:$fwDir\System.Web.Extensions.dll",
    "/r:$fwDir\System.Xml.dll",
    "/r:$wv2Core",
    "/r:$wv2Wpf"
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe 编译失败，退出码: $LASTEXITCODE"
}

# 4. Copy WebView2 managed and native loader DLLs + bundled dual-weight fonts beside GravityCore.exe
Copy-Item -Force $wv2Core (Join-Path $distDir 'Microsoft.Web.WebView2.Core.dll')
Copy-Item -Force $wv2Wpf (Join-Path $distDir 'Microsoft.Web.WebView2.Wpf.dll')
Copy-Item -Force $wv2Loader (Join-Path $distDir 'WebView2Loader.dll')
$distFontsDir = Join-Path $distDir 'Fonts'
New-Item -ItemType Directory -Force -Path $distFontsDir | Out-Null
$legacyScreenFont = Join-Path $distFontsDir 'LXGWWenKaiScreen.ttf'
if (Test-Path $legacyScreenFont) { Remove-Item -Force $legacyScreenFont -ErrorAction SilentlyContinue }
Copy-Item -Force $vendorFontRegular (Join-Path $distFontsDir 'LXGWWenKaiLite-Regular.ttf')
Copy-Item -Force $vendorFontMedium (Join-Path $distFontsDir 'LXGWWenKaiLite-Medium.ttf')

# 5. Optionally update desktop shortcut only when explicitly requested
if ($UpdateShortcut) {
    $desktop = [Environment]::GetFolderPath('Desktop')
    $lnkPath = Join-Path $desktop '引力核.lnk'
    $sh = New-Object -ComObject WScript.Shell
    $sc = $sh.CreateShortcut($lnkPath)
    $sc.TargetPath = $exePath
    $sc.WorkingDirectory = $distDir
    $sc.Description = '引力核 (GravityCore) v1.4.2 - 多应用原生窗口聚合工作台'
    $sc.IconLocation = "$exePath,0"
    $sc.Save()
    Write-Output "SHORTCUT=$lnkPath"
}

Write-Output "BUILD_OK"
Write-Output "EXE=$exePath"
Write-Output "ICON=$iconPath"
