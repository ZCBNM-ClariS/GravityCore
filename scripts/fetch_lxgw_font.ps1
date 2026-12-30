param(
    [string]$Version = 'v1.530',
    [string]$TargetDir = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($TargetDir)) {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $root = Split-Path -Parent $scriptDir
    $TargetDir = Join-Path $root 'vendor\fonts'
}

$fontFile = Join-Path $TargetDir 'LXGWWenKaiScreen.ttf'
$verFile = Join-Path $TargetDir 'VERSION.txt'

if ((Test-Path $fontFile) -and ((Get-Item $fontFile).Length -gt 10485760)) {
    Write-Output "FONT_READY=$fontFile"
    exit 0
}

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

$url = "https://github.com/lxgw/LxgwWenKai-Screen/releases/download/$Version/LXGWWenKaiScreen.ttf"
$tmpFile = "$fontFile.tmp"
$maxRetries = 3
$downloaded = $false
$lastError = $null

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

for ($attempt = 1; $attempt -le $maxRetries; $attempt++) {
    try {
        if (Test-Path $tmpFile) { Remove-Item -Force $tmpFile -ErrorAction SilentlyContinue }
        Write-Output "DOWNLOADING_FONT=$url (attempt $attempt/$maxRetries)"
        Invoke-WebRequest -Uri $url -OutFile $tmpFile -UseBasicParsing -TimeoutSec 120
        if ((Test-Path $tmpFile) -and ((Get-Item $tmpFile).Length -gt 10485760)) {
            $downloaded = $true
            break
        }
        throw "下载的字体文件异常过小: $tmpFile"
    }
    catch {
        $lastError = $_
        Write-Warning "字体下载第 $attempt 次失败: $($_.Exception.Message)"
        if (Test-Path $tmpFile) { Remove-Item -Force $tmpFile -ErrorAction SilentlyContinue }
        if ($attempt -lt $maxRetries) {
            Start-Sleep -Seconds 2
        }
    }
}

if (-not $downloaded) {
    throw "下载霞鹜文楷字体失败（已重试 $maxRetries 次）: $($lastError.Exception.Message)"
}

if (Test-Path $fontFile) { Remove-Item -Force $fontFile -ErrorAction SilentlyContinue }
Move-Item -Force $tmpFile $fontFile
Set-Content -Path $verFile -Value $Version -Encoding UTF8

Write-Output "FONT_DOWNLOADED=$Version"
Write-Output "FONT_READY=$fontFile"
