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

$fonts = @(
    'LXGWWenKaiLite-Regular.ttf',
    'LXGWWenKaiLite-Medium.ttf'
)
$verFile = Join-Path $TargetDir 'VERSION.txt'
New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

foreach ($name in $fonts) {
    $fontFile = Join-Path $TargetDir $name
    if ((Test-Path $fontFile) -and ((Get-Item $fontFile).Length -gt 8388608)) {
        Write-Output "FONT_READY=$fontFile"
        continue
    }

    $url = "https://github.com/lxgw/LxgwWenKai-Lite/releases/download/$Version/$name"
    $tmpFile = "$fontFile.tmp"
    $maxRetries = 3
    $downloaded = $false
    $lastError = $null

    for ($attempt = 1; $attempt -le $maxRetries; $attempt++) {
        try {
            if (Test-Path $tmpFile) { Remove-Item -Force $tmpFile -ErrorAction SilentlyContinue }
            Write-Output "DOWNLOADING_FONT=$url (attempt $attempt/$maxRetries)"
            Invoke-WebRequest -Uri $url -OutFile $tmpFile -UseBasicParsing -TimeoutSec 120
            if ((Test-Path $tmpFile) -and ((Get-Item $tmpFile).Length -gt 8388608)) {
                $downloaded = $true
                break
            }
            throw "下载的字体文件异常过小: $tmpFile"
        }
        catch {
            $lastError = $_
            Write-Warning "字体 $name 下载第 $attempt 次失败: $($_.Exception.Message)"
            if (Test-Path $tmpFile) { Remove-Item -Force $tmpFile -ErrorAction SilentlyContinue }
            if ($attempt -lt $maxRetries) {
                Start-Sleep -Seconds 2
            }
        }
    }

    if (-not $downloaded) {
        throw "下载霞鹜文楷轻便版字体 $name 失败（已重试 $maxRetries 次）: $($lastError.Exception.Message)"
    }

    if (Test-Path $fontFile) { Remove-Item -Force $fontFile -ErrorAction SilentlyContinue }
    Move-Item -Force $tmpFile $fontFile
    Write-Output "FONT_DOWNLOADED=$name ($Version)"
    Write-Output "FONT_READY=$fontFile"
}

Set-Content -Path $verFile -Value "Lite-$Version" -Encoding UTF8
