$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcHook = Join-Path $scriptDir 'gravitycore_status_hook.js'
if (-not (Test-Path $srcHook)) {
    throw "未找到状态 Hook 脚本: $srcHook"
}

$configRoot = Join-Path $env:USERPROFILE '.gemini\config'
$dstScriptsDir = Join-Path $configRoot 'scripts'
$dstHook = Join-Path $dstScriptsDir 'gravitycore_status_hook.js'
$hooksJsonPath = Join-Path $configRoot 'hooks.json'

New-Item -ItemType Directory -Force -Path $dstScriptsDir | Out-Null
Copy-Item -Force $srcHook $dstHook

$cmdStr = "node `"$dstHook`""
$hookEntry = [ordered]@{
    SessionStart = @(
        [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
    )
    PreInvocation = @(
        [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
    )
    PostInvocation = @(
        [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
    )
    PreToolUse = @(
        [ordered]@{
            matcher = '*'
            hooks = @(
                [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
            )
        }
    )
    PostToolUse = @(
        [ordered]@{
            matcher = '*'
            hooks = @(
                [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
            )
        }
    )
    Stop = @(
        [ordered]@{ type = 'command'; command = $cmdStr; timeout = 5 }
    )
}

$rootObj = New-Object System.Collections.Hashtable
if (Test-Path $hooksJsonPath) {
    $raw = Get-Content -Path $hooksJsonPath -Raw -Encoding UTF8
    if (-not [string]::IsNullOrWhiteSpace($raw)) {
        $parsed = $raw | ConvertFrom-Json
        if ($parsed -ne $null) {
            foreach ($prop in $parsed.PSObject.Properties) {
                $rootObj[$prop.Name] = $prop.Value
            }
        }
    }
}

$rootObj['gravitycore-status'] = $hookEntry
$jsonOut = $rootObj | ConvertTo-Json -Depth 12
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($hooksJsonPath, $jsonOut, $utf8NoBom)

# Verify JSON validity
$null = Get-Content -Path $hooksJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json

Write-Output "HOOK_SCRIPT_INSTALLED=$dstHook"
Write-Output "HOOKS_JSON_UPDATED=$hooksJsonPath"
Write-Output "INSTALL_HOOK_OK"
