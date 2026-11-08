#requires -Version 5.1
<#
  watch-log.ps1 — 实时盯 WorldBox 日志，只显示与模组相关的行。

  默认日志：
    %USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\Player.log

  用法：
    Tools/scripts/watch-log.ps1                     # 跟随 Player.log，先显示最近 80 行里的关键行
    Tools/scripts/watch-log.ps1 -Once -Tail 300     # 只看最近 300 行里的关键行，然后退出
    Tools/scripts/watch-log.ps1 -All                # 不过滤，全部显示
    Tools/scripts/watch-log.ps1 -Path "C:\...\logs" # 给目录：自动取最新的 *.log
    Tools/scripts/watch-log.ps1 -Filter '正则'       # 自定义过滤
    Tools/scripts/watch-log.ps1 -NoColor            # 便于重定向
    Tools/scripts/watch-log.ps1 -OutFile _tmp\watch.log

  颜色：红=异常/编译失败，黄=警告/宗法异常，青=[CN_Lineage]，绿=[CN_Chronicle]，紫=[CN_PERF]。
  Ctrl+C 退出。
#>
[CmdletBinding()]
param(
    [string]$Path = "",
    [int]$Tail = 80,
    [switch]$Once,
    [switch]$All,
    [string]$Filter = '\[CN_|^[A-Za-z0-9_.]+Exception:|^\[Error|^\[Warning|error CS|Failed to compile|NullReferenceException|MethodAccessException|MissingMethodException|MissingFieldException|InvalidOperationException|ArgumentException',
    [switch]$NoColor,
    [string]$OutFile = ""
)

$ErrorActionPreference = "Stop"

# 让管道/重定向也按 UTF-8 输出中文。
try { [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false) } catch { }

try { [void][regex]::new($Filter) }
catch { throw "过滤正则无效：$Filter" }

if (-not [string]::IsNullOrWhiteSpace($OutFile)) {
    if ([IO.Path]::IsPathRooted($OutFile)) {
        $OutFile = [IO.Path]::GetFullPath($OutFile)
    }
    else {
        $OutFile = [IO.Path]::GetFullPath((Join-Path (Get-Location) $OutFile))
    }
    $outDir = Split-Path -Parent $OutFile
    if ($outDir -and -not (Test-Path -LiteralPath $outDir)) {
        [void](New-Item -ItemType Directory -Path $outDir -Force)
    }
}

function Resolve-LogPath([string]$pPath) {
    if ([string]::IsNullOrWhiteSpace($pPath)) {
        $pPath = Join-Path $env:USERPROFILE 'AppData\LocalLow\mkarpenko\WorldBox\Player.log'
    }
    if (Test-Path -LiteralPath $pPath -PathType Container) {
        $latest = Get-ChildItem -LiteralPath $pPath -Filter *.log -File |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($null -eq $latest) { throw "目录里没有 .log：$pPath" }
        return $latest.FullName
    }
    return [IO.Path]::GetFullPath($pPath)
}

function Test-Line([string]$pLine) {
    if ($All) { return $true }
    if ([string]::IsNullOrWhiteSpace($pLine)) { return $false }
    return [regex]::IsMatch($pLine, $Filter)
}

function Write-LogLine([string]$pLine) {
    if (-not [string]::IsNullOrWhiteSpace($OutFile)) {
        Add-Content -LiteralPath $OutFile -Value $pLine -Encoding UTF8
    }
    if ($NoColor) {
        Write-Host $pLine
        return
    }
    $color = 'Gray'
    if ($pLine -match 'Exception:|error CS|Failed to compile|^\[Error') {
        $color = 'Red'
    }
    elseif ($pLine -match '^\[Warning|WARN|警告|未分宗|无合法|失败') {
        $color = 'Yellow'
    }
    elseif ($pLine -match '\[CN_Lineage\]') {
        $color = 'Cyan'
    }
    elseif ($pLine -match '\[CN_Chronicle\]') {
        $color = 'Green'
    }
    elseif ($pLine -match '\[CN_PERF\]') {
        $color = 'Magenta'
    }
    Write-Host $pLine -ForegroundColor $color
}

$Path = Resolve-LogPath $Path
if (-not (Test-Path -LiteralPath $Path)) {
    if ($Once) {
        Write-Error "日志不存在：$Path"
        exit 1
    }
    while (-not (Test-Path -LiteralPath $Path)) {
        Write-Host "等待日志：$Path" -ForegroundColor DarkYellow
        Start-Sleep -Seconds 2
    }
}

$filterText = if ($All) { '(全部)' } else { $Filter }
Write-Host ""
Write-Host "== watch-log ==" -ForegroundColor DarkGray
Write-Host "  $Path" -ForegroundColor DarkGray
Write-Host "  过滤：$filterText" -ForegroundColor DarkGray
Write-Host "  Ctrl+C 退出" -ForegroundColor DarkGray
Write-Host ""

foreach ($line in (Get-Content -LiteralPath $Path -Tail $Tail -Encoding UTF8 -ErrorAction SilentlyContinue)) {
    if (Test-Line $line) { Write-LogLine $line }
}

if ($Once) { exit 0 }

$share = [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete
$fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, $share)
$reader = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
[void]$fs.Seek(0, [IO.SeekOrigin]::End)
$pos = $fs.Position

try {
    while ($true) {
        Start-Sleep -Milliseconds 300
        if (-not (Test-Path -LiteralPath $Path)) { continue }

        try { $len = (Get-Item -LiteralPath $Path).Length }
        catch { continue }

        if ($len -lt $pos) {
            $reader.Dispose()
            $fs.Dispose()
            Write-Host "---- 日志已重新开始（游戏重启或轮转）----" -ForegroundColor DarkYellow
            $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, $share)
            $reader = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
            $pos = 0
            continue
        }

        if ($len -eq $pos) { continue }

        $fs.Position = $pos
        $chunk = $reader.ReadToEnd()
        $pos = $fs.Position
        foreach ($line in ($chunk -split "`r?`n")) {
            if (Test-Line $line) { Write-LogLine $line }
        }
    }
}
finally {
    if ($null -ne $reader) { $reader.Dispose() }
    if ($null -ne $fs) { $fs.Dispose() }
}
