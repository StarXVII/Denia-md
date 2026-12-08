<#
.SYNOPSIS
    构建 Denia-md。

.EXAMPLE
    .\build.ps1                      # 构建 Windows 开发版
    .\build.ps1 -Target MacOS        # 构建 macOS
    .\build.ps1 -RunTests            # 只跑 EditMode 测试
    .\build.ps1 -BclProbe            # 重新生成 docs/bcl-matrix.md
#>
param(
    [ValidateSet("Windows", "MacOS", "Linux")]
    [string]$Target = "Windows",

    [string]$UnityPath = "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe",

    [switch]$RunTests,
    [switch]$BclProbe,
    [switch]$ColorLint,
    [switch]$VerifyFonts
)

$ErrorActionPreference = "Stop"

$projectPath = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not (Test-Path $UnityPath)) {
    throw "找不到 Unity: $UnityPath`n请用 -UnityPath 指定，或确认 Unity Hub 已安装 6000.3.28f1。"
}

$logDir = Join-Path $projectPath "Logs"
if (-not (Test-Path $logDir)) { New-Item -ItemType Directory -Path $logDir | Out-Null }

function Invoke-Unity {
    param([string]$Method, [string]$LogName, [string[]]$ExtraArgs = @())

    $log = Join-Path $logDir $LogName
    $args = @(
        "-batchmode", "-quit",
        "-projectPath", $projectPath,
        "-logFile", $log
    ) + $ExtraArgs

    if ($Method) { $args += @("-executeMethod", $Method) }

    Write-Host "→ Unity $($args -join ' ')" -ForegroundColor Cyan
    & $UnityPath @args
    $code = $LASTEXITCODE

    if ($code -ne 0) {
        Write-Host "✗ 失败（退出码 $code），日志: $log" -ForegroundColor Red
        if (Test-Path $log) { Get-Content $log -Tail 40 }
        exit $code
    }

    Write-Host "✓ 完成，日志: $log" -ForegroundColor Green
    return $code
}

if ($RunTests) {
    Invoke-Unity -Method "" -LogName "test-editmode.log" -ExtraArgs @(
        "-runTests", "-testPlatform", "EditMode",
        "-testResults", (Join-Path $projectPath "Logs/test-results.xml")
    )
    exit 0
}

if ($BclProbe)    { Invoke-Unity -Method "DeniaMd.EditorTools.BclProbe.Run"    -LogName "bcl-probe.log";    exit 0 }
if ($ColorLint)   { Invoke-Unity -Method "DeniaMd.EditorTools.ColorLint.Run"   -LogName "color-lint.log";   exit 0 }
if ($VerifyFonts) { Invoke-Unity -Method "DeniaMd.EditorTools.FontPipeline.Verify" -LogName "fonts.log";    exit 0 }

Invoke-Unity -Method "DeniaMd.EditorTools.BuildScript.Build$Target" -LogName "build-$($Target.ToLower()).log"

$output = Join-Path $projectPath "Build/$Target"
if (Test-Path $output) {
    $size = (Get-ChildItem $output -Recurse | Measure-Object -Property Length -Sum).Sum / 1MB
    Write-Host "产物: $output（$([math]::Round($size,1)) MB）" -ForegroundColor Green
}
