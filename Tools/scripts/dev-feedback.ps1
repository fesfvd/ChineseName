#requires -Version 5.1
<#
  开发自测：收集反馈包 + 自动分诊，一条龙。
  测试者用的是分发包里的 Feedback.cmd；这个是给你自己开发时用的。

  用法：
    双击仓库根目录 DevFeedback.cmd            # 默认 auto，带审计
    双击仓库根目录 DevFeedbackLite.cmd        # 只带账本+日志，快
    DevFeedback.cmd -Note "issue-123" -Mode lite
    DevFeedback.cmd -SaveName save16 -Interactive
    DevFeedback.cmd -NoTriage -NoOpen          # 只收包，不跑审计/不开窗

  输出目录默认 _feedback\dev（已在 .gitignore）。
#>
[CmdletBinding()]
param(
    [ValidateSet("auto", "full", "lite")]
    [string]$Mode = "auto",
    [string]$Note = "开发自测",
    [string]$SaveName = "",
    [switch]$Interactive,
    [switch]$NoTriage,
    [switch]$NoOpen,
    [string]$OutDir = "_feedback\dev"
)

$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Set-Location $Root

$collectScript = Join-Path $Root "Tools\scripts\collect-feedback.ps1"
$triageScript  = Join-Path $Root "Tools\scripts\triage-feedback.ps1"
if (-not (Test-Path -LiteralPath $collectScript)) { throw "找不到收集器：$collectScript" }
if (-not (Test-Path -LiteralPath $triageScript))  { throw "找不到分诊脚本：$triageScript" }

if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = "_feedback\dev" }
if ([System.IO.Path]::IsPathRooted($OutDir)) {
    $outFull = [System.IO.Path]::GetFullPath($OutDir)
}
else {
    $outFull = [System.IO.Path]::GetFullPath((Join-Path $Root $OutDir))
}
if (-not (Test-Path -LiteralPath $outFull)) { [void](New-Item -ItemType Directory -Path $outFull -Force) }

Write-Host ""
Write-Host "== 开发自测 ==" -ForegroundColor Cyan
Write-Host "  工作区：$Root"
Write-Host "  输出　：$outFull"
Write-Host "  模式　：$Mode"
Write-Host ""

$collectArgs = @(
    "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $collectScript,
    "-Mode", $Mode,
    "-OutDir", $outFull,
    "-Tester", "self",
    "-Category", "开发自测",
    "-Note", $Note
)
if (-not [string]::IsNullOrWhiteSpace($SaveName)) { $collectArgs += @("-SaveName", $SaveName) }
if ($Interactive) { $collectArgs += "-Interactive" } else { $collectArgs += "-NonInteractive" }

& powershell.exe @collectArgs
if ($LASTEXITCODE -ne 0) { throw "收集器失败（exit $LASTEXITCODE）" }

$zip = Get-ChildItem -LiteralPath $outFull -Filter "*.zip" -File -ErrorAction SilentlyContinue |
       Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $zip) { throw "没有找到反馈 zip：$outFull" }
Write-Host ""
Write-Host "[+] 反馈包：$($zip.FullName)" -ForegroundColor Green

$triageFile = $null
if (-not $NoTriage) {
    Write-Host "[*] 分诊（跑 audit-save / audit-anomalies / audit-world）..." -ForegroundColor Cyan
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $triageScript -Bundle $zip.FullName -OutDir $outFull
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[!] 分诊失败（exit $LASTEXITCODE），包还在：$($zip.FullName)" -ForegroundColor Yellow
    }
    else {
        $triageFile = Get-ChildItem -LiteralPath $outFull -Recurse -File -Filter "triage.md" -ErrorAction SilentlyContinue |
                      Sort-Object LastWriteTime -Descending | Select-Object -First 1
    }
}

if (-not $NoOpen) {
    if ($triageFile) {
        try { Start-Process notepad.exe -ArgumentList ('"' + $triageFile.FullName + '"') } catch { }
    }
    try { Start-Process explorer.exe -ArgumentList ('"' + $outFull + '"') } catch { }
}

Write-Host ""
Write-Host "== 完成 ==" -ForegroundColor Green
Write-Host "  zip   ：$($zip.FullName)"
if ($triageFile) { Write-Host "  triage：$($triageFile.FullName)" }
if ($NoOpen) { Write-Host "  （-NoOpen：没有打开 Notepad/资源管理器）" -ForegroundColor Gray }
