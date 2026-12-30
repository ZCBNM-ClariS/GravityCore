$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$exePath = Join-Path $distDir 'GravityCore.exe'
$fontRegPath = Join-Path $distDir 'Fonts\LXGWWenKaiLite-Regular.ttf'
$fontMedPath = Join-Path $distDir 'Fonts\LXGWWenKaiLite-Medium.ttf'
$fontRegGzPath = Join-Path $distDir 'LXGWWenKaiLite-Regular.ttf.gz'
$fontMedGzPath = Join-Path $distDir 'LXGWWenKaiLite-Medium.ttf.gz'
$wv2Core = Join-Path $distDir 'Microsoft.Web.WebView2.Core.dll'
$wv2Wpf = Join-Path $distDir 'Microsoft.Web.WebView2.Wpf.dll'
$wv2Loader = Join-Path $distDir 'WebView2Loader.dll'
$iconPath = Join-Path $assetsDir 'app.ico'
$pngPath = Join-Path $assetsDir 'gravitycore_icon.png'
$manifestPath = Join-Path $root 'app.manifest'
$setupSrc = Join-Path $root 'installer\GravityCoreSetup.cs'
$setupOut = Join-Path $distDir 'GravityCore_Setup_v1.4.2.exe'

foreach ($f in @($exePath, $fontRegPath, $fontMedPath, $wv2Core, $wv2Wpf, $wv2Loader, $iconPath, $pngPath, $manifestPath, $setupSrc)) {
    if (-not (Test-Path $f)) { throw "缺少构建输入文件: $f" }
}

function Compress-GZipFile([string]$Src, [string]$Dst) {
    if (Test-Path $Dst) { Remove-Item -Force $Dst -ErrorAction SilentlyContinue }
    $srcStream = [System.IO.File]::OpenRead($Src)
    $dstStream = [System.IO.File]::Create($Dst)
    $gzStream = New-Object System.IO.Compression.GZipStream($dstStream, [System.IO.Compression.CompressionLevel]::Optimal)
    try {
        $srcStream.CopyTo($gzStream)
    }
    finally {
        $gzStream.Dispose()
        $dstStream.Dispose()
        $srcStream.Dispose()
    }
}

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$fwDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'

try {
    Compress-GZipFile $fontRegPath $fontRegGzPath
    Compress-GZipFile $fontMedPath $fontMedGzPath

    $args = @(
        '/nologo',
        '/codepage:65001',
        '/target:winexe',
        '/optimize+',
        '/platform:x64',
        "/out:$setupOut",
        "/win32manifest:$manifestPath",
        "/win32icon:$iconPath",
        "/resource:$exePath,GravityCore.exe",
        "/resource:$fontRegGzPath,LXGWWenKaiLite-Regular.ttf.gz",
        "/resource:$fontMedGzPath,LXGWWenKaiLite-Medium.ttf.gz",
        "/resource:$wv2Core,Microsoft.Web.WebView2.Core.dll",
        "/resource:$wv2Wpf,Microsoft.Web.WebView2.Wpf.dll",
        "/resource:$wv2Loader,WebView2Loader.dll",
        "/resource:$iconPath,app.ico",
        "/resource:$pngPath,icon.png",
        "/r:$wpfDir\PresentationFramework.dll",
        "/r:$wpfDir\PresentationCore.dll",
        "/r:$wpfDir\WindowsBase.dll",
        "/r:$fwDir\System.Xaml.dll",
        "/r:$fwDir\System.Windows.Forms.dll",
        "/r:$fwDir\System.Drawing.dll",
        "/r:$fwDir\System.IO.Compression.dll",
        $setupSrc
    )

    & $csc @args
    if ($LASTEXITCODE -ne 0) {
        throw "安装包编译失败，退出码: $LASTEXITCODE"
    }
}
finally {
    foreach ($tmp in @($fontRegGzPath, $fontMedGzPath)) {
        if (Test-Path $tmp) { Remove-Item -Force $tmp -ErrorAction SilentlyContinue }
    }
}

$fi = Get-Item $setupOut
Write-Output "INSTALLER_BUILD_OK"
Write-Output "SETUP=$setupOut"
Write-Output "SIZE_BYTES=$($fi.Length)"
