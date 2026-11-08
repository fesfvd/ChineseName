<#
.SYNOPSIS
  统计 Claude Code 会话的 prompt cache 命中率。

.DESCRIPTION
  读取 ~/.claude/projects/<项目目录>/*.jsonl 中 assistant 消息的 message.usage，
  按 message.id 去重后计算：
      cache_read / (input + cache_creation + cache_read)
  也输出单请求命中率的分位数、零缓存请求数与最近若干条请求。

  口径说明：
  - 这是本地会话日志口径，不是服务端账单；cache_creation_input_tokens
    未回报时按 0 计。
  - 默认只统计主线程（isSidechain=false）；加 -IncludeSidechain 可包含子代理。
  - 默认取当前项目最新的 .jsonl；会话被 /compact 后仍是同一个文件。

.PARAMETER SessionFile
  指定 .jsonl 文件，或包含 .jsonl 的目录（取目录内最新一份）。
  默认按当前工作目录推导 ~/.claude/projects/<encoded>。

.PARAMETER Last
  只统计最后 N 条 API 请求（按时间排序），0 表示全部。默认 0。

.PARAMETER IncludeSidechain
  包含 isSidechain=true 的子代理请求。默认排除。

.PARAMETER Json
  输出 JSON，便于脚本消费；默认输出人读表格。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/cache-hit-rate.ps1

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/cache-hit-rate.ps1 -Last 50

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/cache-hit-rate.ps1 -SessionFile "C:\Users\lz\.claude\projects\E--Game-WorldBox-God-Simulator-Mods-ChineseName"

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/cache-hit-rate.ps1 -Json
#>

[CmdletBinding()]
param(
    [string]$SessionFile = '',
    [int]$Last = 0,
    [switch]$IncludeSidechain,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

function Resolve-SessionFile {
    param([string]$Path)

    if (-not [string]::IsNullOrWhiteSpace($Path)) {
        if (Test-Path -LiteralPath $Path -PathType Container) {
            $file = Get-ChildItem -LiteralPath $Path -Filter '*.jsonl' -File |
                Sort-Object LastWriteTime -Descending |
                Select-Object -First 1
            if ($null -eq $file) { throw "目录里没有 .jsonl：$Path" }
            return $file.FullName
        }
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            return (Resolve-Path -LiteralPath $Path).Path
        }
        throw "找不到会话文件：$Path"
    }

    $projectRoot = (Get-Location).Path
    if (-not [string]::IsNullOrWhiteSpace($PSScriptRoot)) {
        $candidate = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
        if (Test-Path -LiteralPath (Join-Path $candidate 'mod.json') -PathType Leaf) {
            $projectRoot = $candidate
        }
    }
    $encoded = $projectRoot -replace '[.:\\/]', '-'
    $dir = Join-Path $env:USERPROFILE ".claude\projects\$encoded"
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
        throw "默认会话目录不存在：$dir`n请用 -SessionFile 指定 .jsonl 或目录。"
    }

    $file = Get-ChildItem -LiteralPath $dir -Filter '*.jsonl' -File |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if ($null -eq $file) { throw "会话目录里没有 .jsonl：$dir" }
    return $file.FullName
}

function Get-Percentile {
    param(
        [double[]]$Values,
        [double]$Percentile
    )

    if ($null -eq $Values -or $Values.Count -eq 0) { return 0.0 }
    $sorted = @($Values | Sort-Object)
    $rank = ($sorted.Count - 1) * $Percentile
    $lo = [int][Math]::Floor($rank)
    $hi = [int][Math]::Ceiling($rank)
    if ($lo -eq $hi) { return [double]$sorted[$lo] }
    return [double]$sorted[$lo] + ([double]$sorted[$hi] - [double]$sorted[$lo]) * ($rank - $lo)
}

function Get-Int64 {
    param($Value)
    if ($null -eq $Value) { return [int64]0 }
    return [int64]$Value
}

$sessionPath = Resolve-SessionFile -Path $SessionFile
$records = @{}
$lineNo = 0

foreach ($line in [System.IO.File]::ReadLines($sessionPath, [System.Text.Encoding]::UTF8)) {
    $lineNo++
    if ([string]::IsNullOrWhiteSpace($line)) { continue }

    try {
        $obj = $line | ConvertFrom-Json
    }
    catch {
        continue
    }

    if ($obj.type -ne 'assistant') { continue }
    if (-not $IncludeSidechain -and $obj.isSidechain) { continue }

    $message = $obj.message
    if ($null -eq $message -or $null -eq $message.usage) { continue }

    $id = [string]$message.id
    if ([string]::IsNullOrWhiteSpace($id)) { $id = [string]$obj.requestRef }
    if ([string]::IsNullOrWhiteSpace($id)) { $id = [string]$obj.uuid }
    if ([string]::IsNullOrWhiteSpace($id)) { $id = "line:$lineNo" }
    if ($records.ContainsKey($id)) { continue }

    $usage = $message.usage
    $cacheCreation = Get-Int64 $usage.cache_creation_input_tokens
    if ($cacheCreation -eq 0 -and $null -ne $usage.cache_creation) {
        $cacheCreation = (Get-Int64 $usage.cache_creation.ephemeral_5m_input_tokens) +
                         (Get-Int64 $usage.cache_creation.ephemeral_1h_input_tokens)
    }

    $records[$id] = [pscustomobject]@{
        Id            = $id
        Timestamp     = [string]$obj.timestamp
        Input         = Get-Int64 $usage.input_tokens
        CacheCreation = $cacheCreation
        CacheRead     = Get-Int64 $usage.cache_read_input_tokens
        Output        = Get-Int64 $usage.output_tokens
        Sidechain     = [bool]$obj.isSidechain
    }
}

if ($records.Count -eq 0) {
    throw "没有找到带 usage 的 assistant 消息：$sessionPath"
}

$list = @($records.Values | Sort-Object Timestamp)
if ($Last -gt 0 -and $list.Count -gt $Last) {
    $list = @($list | Select-Object -Last $Last)
}

$sumInput = [int64]0
$sumCacheCreation = [int64]0
$sumCacheRead = [int64]0
$sumOutput = [int64]0
$rates = New-Object System.Collections.Generic.List[double]
$zeroCache = 0

foreach ($item in $list) {
    $sumInput += $item.Input
    $sumCacheCreation += $item.CacheCreation
    $sumCacheRead += $item.CacheRead
    $sumOutput += $item.Output

    $denom = $item.Input + $item.CacheCreation + $item.CacheRead
    if ($denom -gt 0) {
        $rate = 100.0 * $item.CacheRead / $denom
        $rates.Add($rate)
        if ($item.CacheRead -eq 0) { $zeroCache++ }
    }
}

$totalDenom = $sumInput + $sumCacheCreation + $sumCacheRead
$overallRate = if ($totalDenom -gt 0) { 100.0 * $sumCacheRead / $totalDenom } else { 0.0 }
$cacheableDenom = $sumCacheCreation + $sumCacheRead
$cacheableRate = if ($cacheableDenom -gt 0) { 100.0 * $sumCacheRead / $cacheableDenom } else { 0.0 }

$rateArray = [double[]]$rates.ToArray()
$minRate = 0.0
$maxRate = 0.0
if ($rateArray.Count -gt 0) {
    $minRate = [Math]::Round(($rateArray | Measure-Object -Minimum).Minimum, 2)
    $maxRate = [Math]::Round(($rateArray | Measure-Object -Maximum).Maximum, 2)
}
$stats = [pscustomobject]@{
    Min       = $minRate
    P25       = [Math]::Round((Get-Percentile $rateArray 0.25), 2)
    Median    = [Math]::Round((Get-Percentile $rateArray 0.50), 2)
    P75       = [Math]::Round((Get-Percentile $rateArray 0.75), 2)
    P90       = [Math]::Round((Get-Percentile $rateArray 0.90), 2)
    Max       = $maxRate
    ZeroCache = $zeroCache
}

$lastRequests = @($list | Select-Object -Last 10 | ForEach-Object {
    $denom = $_.Input + $_.CacheCreation + $_.CacheRead
    $hit = 0.0
    if ($denom -gt 0) { $hit = [Math]::Round(100.0 * $_.CacheRead / $denom, 2) }
    [pscustomobject]@{
        timestamp      = $_.Timestamp
        input_tokens   = $_.Input
        cache_creation = $_.CacheCreation
        cache_read     = $_.CacheRead
        output_tokens  = $_.Output
        hit_rate       = $hit
    }
})

$firstTimestamp = ''
$lastTimestamp = ''
if ($list.Count -gt 0) {
    $firstTimestamp = [string]$list[0].Timestamp
    $lastTimestamp = [string]$list[$list.Count - 1].Timestamp
}

$result = [pscustomobject]@{
    session_file                  = $sessionPath
    first_timestamp               = $firstTimestamp
    last_timestamp                = $lastTimestamp
    requests                      = $list.Count
    include_sidechain             = [bool]$IncludeSidechain
    input_tokens                  = $sumInput
    cache_creation_input_tokens   = $sumCacheCreation
    cache_read_input_tokens       = $sumCacheRead
    output_tokens                 = $sumOutput
    hit_rate                      = [Math]::Round($overallRate, 2)
    hit_rate_cacheable            = [Math]::Round($cacheableRate, 2)
    per_request                   = $stats
    last_requests                 = $lastRequests
}

if ($Json) {
    $result | ConvertTo-Json -Depth 6
    return
}

Write-Output ''
Write-Output 'Claude Code prompt cache 统计'
Write-Output ('会话文件 : ' + $sessionPath)
Write-Output ('时间范围 : ' + $result.first_timestamp + '  ->  ' + $result.last_timestamp)
Write-Output ('请求数   : ' + ('{0:N0}' -f $result.requests) + $(if ($IncludeSidechain) { '（含子代理）' } else { '（仅主线程）' }))
Write-Output ''
Write-Output ('未缓存 input      : ' + ('{0:N0}' -f $sumInput))
Write-Output ('cache_creation    : ' + ('{0:N0}' -f $sumCacheCreation))
Write-Output ('cache_read        : ' + ('{0:N0}' -f $sumCacheRead))
Write-Output ('output            : ' + ('{0:N0}' -f $sumOutput))
Write-Output ''
Write-Output ('整体命中率        : ' + ('{0:N2}%' -f $result.hit_rate) + '  (cache_read / 全部 input)')
Write-Output ('缓存口径命中率    : ' + ('{0:N2}%' -f $result.hit_rate_cacheable) + '  (cache_read / (cache_read + cache_creation))')
Write-Output ('单请求命中率      : min ' + ('{0:N1}%' -f $stats.Min) +
            ' | p25 ' + ('{0:N1}%' -f $stats.P25) +
            ' | median ' + ('{0:N1}%' -f $stats.Median) +
            ' | p75 ' + ('{0:N1}%' -f $stats.P75) +
            ' | p90 ' + ('{0:N1}%' -f $stats.P90) +
            ' | max ' + ('{0:N1}%' -f $stats.Max))
Write-Output ('零缓存请求        : ' + $stats.ZeroCache + ' / ' + $list.Count)
Write-Output ''
Write-Output ('最近 ' + $lastRequests.Count + ' 条：')
foreach ($item in $lastRequests) {
    $ts = [string]$item.timestamp
    if ($ts.Length -gt 19) { $ts = $ts.Substring(0, 19) }
    Write-Output ('  ' + $ts.PadRight(19) +
        '  in=' + ('{0,7:N0}' -f $item.input_tokens) +
        '  cc=' + ('{0,7:N0}' -f $item.cache_creation) +
        '  cr=' + ('{0,10:N0}' -f $item.cache_read) +
        '  out=' + ('{0,6:N0}' -f $item.output_tokens) +
        '  hit=' + ('{0,6:N1}%' -f $item.hit_rate))
}
Write-Output ''
