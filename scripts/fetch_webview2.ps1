param(
    [string]$Version = '1.0.2903.40',
    [string]$TargetDir = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($TargetDir)) {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $root = Split-Path -Parent $scriptDir
    $TargetDir = Join-Path $root 'vendor\webview2'
}

$coreDll = Join-Path $TargetDir 'Microsoft.Web.WebView2.Core.dll'
$wpfDll = Join-Path $TargetDir 'Microsoft.Web.WebView2.Wpf.dll'
$loaderDll = Join-Path $TargetDir 'WebView2Loader.dll'

if ((Test-Path $coreDll) -and (Test-Path $wpfDll) -and (Test-Path $loaderDll)) {
    Write-Output "WEBVIEW2_READY=$TargetDir"
    exit 0
}

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("gc_wv2_" + [Guid]::NewGuid().ToString('N'))
$nupkgPath = Join-Path $tempRoot "microsoft.web.webview2.$Version.nupkg"
$extractDir = Join-Path $tempRoot 'extracted'

try {
    New-Item -ItemType Directory -Force -Path $tempRoot, $extractDir | Out-Null
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$Version/microsoft.web.webview2.$Version.nupkg"
    Write-Output "DOWNLOADING_WEBVIEW2=$url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $url -OutFile $nupkgPath -UseBasicParsing -TimeoutSec 60

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkgPath, $extractDir)

    $srcCore = Join-Path $extractDir 'lib\net462\Microsoft.Web.WebView2.Core.dll'
    $srcWpf = Join-Path $extractDir 'lib\net462\Microsoft.Web.WebView2.Wpf.dll'
    $srcLoader = Join-Path $extractDir 'runtimes\win-x64\native\WebView2Loader.dll'

    if (-not (Test-Path $srcCore)) {
        $srcCore = Join-Path $extractDir 'lib\net45\Microsoft.Web.WebView2.Core.dll'
    }
    if (-not (Test-Path $srcWpf)) {
        $srcWpf = Join-Path $extractDir 'lib\net45\Microsoft.Web.WebView2.Wpf.dll'
    }

    foreach ($p in @($srcCore, $srcWpf, $srcLoader)) {
        if (-not (Test-Path $p)) {
            throw "WebView2 NuGet 包内缺少预期文件: $p"
        }
    }

    Copy-Item -Force $srcCore $coreDll
    Copy-Item -Force $srcWpf $wpfDll
    Copy-Item -Force $srcLoader $loaderDll

    $verFile = Join-Path $TargetDir 'VERSION.txt'
    Set-Content -Path $verFile -Value $Version -Encoding UTF8

    Write-Output "WEBVIEW2_DOWNLOADED=$Version"
    Write-Output "WEBVIEW2_READY=$TargetDir"
}
finally {
    if (Test-Path $tempRoot) {
        Remove-Item -Recurse -Force $tempRoot -ErrorAction SilentlyContinue
    }
}
