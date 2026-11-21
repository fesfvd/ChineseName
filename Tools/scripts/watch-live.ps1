<#
.SYNOPSIS
  实机巡检：性能增量 + 账本机制体检（单次、只读、幂等）。

.DESCRIPTION
  供会话里的定时任务每 5 分钟调用一次。分两段：
    性能：Player.log 增量里的 [CN_Lineage] SLOW / HANG、Exception、missing text，
          以及账本快照是否停止增长（主线程停摆判据）。
    机制：读 diag 账本与宗子任期快照，检查王位空悬、宗祧空位、近亲婚、族规模越线、
          记录裁剪触顶，报告异常并给出年份与对象名。
  只读，不写游戏文件；只把 lastOffset/polls 写回状态文件。
  退出码：0 = 无异常；1 = 有异常（性能或机制）。

.EXAMPLE
  pwsh -NoProfile -File Tools/scripts/watch-live.ps1
#>
[CmdletBinding()]
param(
  [string]$StatePath,
  [int]$VacancyLimitYears = 10,
  [int]$StallSeconds = 60,
  [int]$MaxClanEvents = 4000,
  [int]$MaxKingdomRecords = 800,
  [string]$LogPath = '',
  [string]$LogDir = '',
  [string]$DiagPath = '',
  [string]$ChiefPath = '',
  [string]$StatusPath = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSCommandPath))
if (-not $StatePath) { $StatePath = Join-Path $root '_tmp/live-poll/state.json' }

$world = Join-Path $env:USERPROFILE 'AppData\LocalLow\mkarpenko\WorldBox'
$paths = @{
  Log     = Join-Path $world 'Player.log'
  LogDir  = Join-Path $world 'logs'
  Diag    = Join-Path $world 'ChineseName\diag-ledger\cn_lineage_ledger.diag.json'
  Chief   = Join-Path $world 'ChineseName\diag-ledger\cn_lineage_chief_terms.diag.json'
  Status  = Join-Path $world 'ChineseName\diag-ledger\cn_lineage_ledger.status.json'
}
if ($LogPath) { $paths.Log = $LogPath }
if ($LogDir) { $paths.LogDir = $LogDir }
if ($DiagPath) { $paths.Diag = $DiagPath }
if ($ChiefPath) { $paths.Chief = $ChiefPath }
if ($StatusPath) { $paths.Status = $StatusPath }

function Read-From($pPath, [long]$pOffset) {
  $res = @{ Text = ''; Length = 0; Reset = $false; Exists = $false }
  if (-not (Test-Path $pPath)) { return $res }
  $res.Exists = $true
  $item = Get-Item $pPath
  $res.Length = $item.Length
  if ($item.Length -lt $pOffset) {
    $res.Reset = $true
    $res.Text = (Get-Content -Encoding UTF8 $pPath -Tail 400) -join ([char]10)
    return $res
  }
  if ($item.Length -eq $pOffset) { return $res }
  $fs = [System.IO.File]::Open($pPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
  try {
    $fs.Position = $pOffset
    $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8)
    $res.Text = $sr.ReadToEnd()
  } finally { $fs.Dispose() }
  return $res
}

function Load-Json($pPath) {
  if (-not (Test-Path $pPath)) { return $null }
  for ($i = 0; $i -lt 3; $i++) {
    try { return (Get-Content -Encoding UTF8 -Raw $pPath | ConvertFrom-Json) } catch { Start-Sleep -Milliseconds 350 }
  }
  return $null
}

function Get-ParentsOf($pNode) {
  $out = @()
  foreach ($f in @('father', 'mother', 'parent1', 'parent2')) {
    $v = $pNode.$f
    if ($null -ne $v -and [int]$v -ge 0) { $out += [int]$v }
  }
  return $out
}

function Get-AncestorMap([int]$pActorId, [int]$pDepth, $pNodes) {
  $map = @{}
  $key = [string]$pActorId
  if (-not $pNodes.ContainsKey($key)) { return $map }
  $map[$key] = 0
  $queue = New-Object System.Collections.Queue
  $queue.Enqueue($pActorId)
  while ($queue.Count -gt 0) {
    $cur = [int]$queue.Dequeue()
    $d = [int]$map[[string]$cur]
    if ($d -ge $pDepth) { continue }
    $node = $pNodes[[string]$cur]
    if ($null -eq $node) { continue }
    foreach ($p in (Get-ParentsOf $node)) {
      $pk = [string]$p
      if (-not $map.ContainsKey($pk)) { $map[$pk] = $d + 1; $queue.Enqueue($p) }
    }
  }
  return $map
}

function Test-IsAncestor([int]$pAncestorId, [int]$pDescendantId, $pNodes) {
  $seen = @{}
  $queue = New-Object System.Collections.Queue
  $queue.Enqueue($pDescendantId)
  $seen[[string]$pDescendantId] = 1
  $guard = 0
  while ($queue.Count -gt 0 -and $guard -lt 20000) {
    $guard++
    $cur = [int]$queue.Dequeue()
    $node = $pNodes[[string]$cur]
    if ($null -eq $node) { continue }
    foreach ($p in (Get-ParentsOf $node)) {
      if ($p -eq $pAncestorId) { return $true }
      $pk = [string]$p
      if (-not $seen.ContainsKey($pk)) { $seen[$pk] = 1; $queue.Enqueue($p) }
    }
  }
  return $false
}

# ---------- 状态 ----------
$state = $null
if (Test-Path $StatePath) {
  try { $state = Get-Content -Encoding UTF8 -Raw $StatePath | ConvertFrom-Json } catch { $state = $null }
}
$prevLog = 0; $prevErr = 0; $polls = 0; $prevErrPath = ''
if ($null -ne $state) {
  if ($null -ne $state.playerLen) { $prevLog = [long]$state.playerLen }
  if ($null -ne $state.errLen) { $prevErr = [long]$state.errLen }
  if ($null -ne $state.errPath) { $prevErrPath = [string]$state.errPath }
  if ($null -ne $state.polls) { $polls = [int]$state.polls }
}
$polls++

# ---------- 性能 ----------
$flags = @()
$log = Read-From $paths.Log $prevLog
$slow = @([regex]::Matches($log.Text, '\[CN_Lineage\] SLOW [^\r\n]+') | ForEach-Object { $_.Value })
$hang = @([regex]::Matches($log.Text, '\[CN_Lineage\] HANG [^\r\n]+') | ForEach-Object { $_.Value })
$excAll = @([regex]::Matches($log.Text, '(?m)^[^\r\n]*Exception[^\r\n]*$') | ForEach-Object { $_.Value })
$excNoise = @($excAll | Where-Object { $_ -match 'Discord\.|ResultException|Steamworks|achievement' })
$exc = @($excAll | Where-Object { $excNoise -notcontains $_ })
$newLogLines = 0
if ($log.Text.Length -gt 0) { $newLogLines = ($log.Text.Split([char]10)).Count - 1 }
if ($log.Reset) { $newLogLines = -1 }

$errFile = $null
if (Test-Path $paths.LogDir) {
  $errFile = Get-ChildItem $paths.LogDir -Filter 'error_*.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
}
$miss = 0; $errLen = 0
if ($null -ne $errFile) {
  $errLen = $errFile.Length
  $off = 0
  if ($errFile.FullName -eq $prevErrPath -and $prevErr -le $errFile.Length) { $off = $prevErr }
  $errRead = Read-From $errFile.FullName $off
  $miss = ([regex]::Matches($errRead.Text, 'missing text:')).Count
}

$diagAge = 999999
$diagLen = 0
if (Test-Path $paths.Diag) {
  $di = Get-Item $paths.Diag
  $diagLen = $di.Length
  $diagAge = [int]((Get-Date) - $di.LastWriteTime).TotalSeconds
}
# 心跳：status.json 由 RequestChronicleFlush 在每个账本事件上重写（文件 mtime 即最新心跳）。
# diag 大快照 D185 起默认关（AutoDiagnosticSnapshot=false），文件年龄不再是停摆判据；
# 心跳超时 + 日志零增量两者同时成立才报「停摆或暂停」（日志有增量说明主线程还在打日志）。
$statusAge = 999999
if (Test-Path $paths.Status) {
  $si = Get-Item $paths.Status
  $statusAge = [int]((Get-Date) - $si.LastWriteTime).TotalSeconds
}
$proc = Get-Process -Name 'worldbox' -ErrorAction SilentlyContinue
$alive = $null -ne $proc

if ($slow.Count -gt 0) { $flags += ('SLOW ' + $slow.Count + ' 条：' + (($slow | Select-Object -Last 3) -join ' | ')) }
if ($hang.Count -gt 0) { $flags += ('HANG ' + $hang.Count + ' 条：' + (($hang | Select-Object -Last 3) -join ' | ')) }
if ($exc.Count -gt 0) { $flags += ('Exception ' + $exc.Count + ' 条，首行：' + $exc[0]) }
if ($alive -and $statusAge -ge $StallSeconds -and $log.Text.Length -eq 0) { $flags += ('心跳 ' + $statusAge + ' 秒未更新且日志零增量（主线程停摆或已暂停）') }

# ---------- 机制 ----------
$status = Load-Json $paths.Status
# 机制源优先读最新自动存档槽账本：存档槽由存档动作写，约每 2.5–4 分钟落一份；
# diag 大快照 D185 起默认关，常年停更，只作回退（无自动存档目录的旧会话兼容）。
$ledger = $null
$chiefs = $null
$ledgerSource = 'diag'
$autosaveRoot = Join-Path $world 'autosaves'
if (Test-Path $autosaveRoot) {
  $newestSave = Get-ChildItem $autosaveRoot -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if ($null -ne $newestSave) {
    $ledger = Load-Json (Join-Path $newestSave.FullName 'cn_lineage_ledger.json')
    $chiefs = Load-Json (Join-Path $newestSave.FullName 'cn_lineage_chief_terms.json')
    if ($null -ne $ledger) { $ledgerSource = $newestSave.Name }
  }
}
if ($null -eq $ledger) { $ledger = Load-Json $paths.Diag }
if ($null -eq $chiefs) { $chiefs = Load-Json $paths.Chief }
$year = 0
if ($null -ne $status -and $null -ne $status.year) { $year = [int]$status.year }

$kingTotal = 0; $kingVacant = 0; $kingOver = 0; $kingWorst = $null; $kingEnded = 0
$clanTotal = 0; $chiefVacant = 0; $chiefNoTerms = 0; $chiefWorst = $null
$tieTotal = 0; $nearKin = 0; $nearKinNew = 0; $nearKinSample = $null; $lastMarriageYear = -1
$bigClan = 0; $hugeClan = 0
$maxRecords = 0; $clanEvents = 0

if ($null -ne $ledger) {
  $nodes = @{}
  if ($null -ne $ledger.nodes) {
    foreach ($p in $ledger.nodes.PSObject.Properties) { $nodes[[string]$p.Name] = $p.Value }
  }
  $clanList = @($ledger.clans)
  $clanTotal = $clanList.Count
  $clanEvents = @($ledger.clanEvents).Count

  # 终结国集合：countries[].dynasties 末轮 endKind=='Removed' 表示国祚告终。
  # 这些国在账本里永远停在末任收束，不是空悬候选，不参与王位空悬统计（2026-11-21 定谱修正）。
  $endedKingdoms = @{}
  if ($null -ne $ledger.countries) {
    foreach ($c in @($ledger.countries)) {
      $dyn = @($c.dynasties)
      if ($dyn.Count -gt 0 -and [string]$dyn[$dyn.Count - 1].endKind -eq 'Removed') {
        $endedKingdoms[[string]$c.kingdomId] = $true
      }
    }
  }

  foreach ($k in @($ledger.kingdoms)) {
    if ($endedKingdoms.ContainsKey([string]$k.kingdomId)) { $kingEnded++; continue }
    $kingTotal++
    $recs = @($k.records)
    if ($recs.Count -gt $maxRecords) { $maxRecords = $recs.Count }
    $open = @($recs | Where-Object { $null -ne $_.reignEndYear -and [int]$_.reignEndYear -lt 0 })
    if ($open.Count -eq 0 -and $recs.Count -gt 0) {
      $kingVacant++
      $lastEnd = 0
      foreach ($r in $recs) { if ($null -ne $r.reignEndYear -and [int]$r.reignEndYear -gt $lastEnd) { $lastEnd = [int]$r.reignEndYear } }
      $gap = $year - $lastEnd
      if ($null -eq $kingWorst -or $gap -gt $kingWorst.Gap) { $kingWorst = @{ Gap = $gap; Name = [string]$k.name } }
      if ($gap -ge $VacancyLimitYears) { $kingOver++ }
    }
  }

  $chiefByClan = @{}
  if ($null -ne $chiefs -and $null -ne $chiefs.terms) {
    foreach ($t in @($chiefs.terms)) {
      $ck = [string]$t.clanId
      if (-not $chiefByClan.ContainsKey($ck)) { $chiefByClan[$ck] = @{ MaxEnd = -1; Open = $false; Count = 0 } }
      $e = $chiefByClan[$ck]
      $e.Count++
      if ($t.Open) { $e.Open = $true }
      if ($null -ne $t.endYear -and [int]$t.endYear -gt $e.MaxEnd) { $e.MaxEnd = [int]$t.endYear }
    }
  }
  foreach ($c in $clanList) {
    if ($c.ended) { continue }
    if ([int]$c.lastSize -le 0) { continue }
    $sz = [int]$c.lastSize
    if ($sz -gt 288) { $hugeClan++ } elseif ($sz -gt 144) { $bigClan++ }
    $ck = [string]$c.clanId
    if (-not $chiefByClan.ContainsKey($ck)) { $chiefNoTerms++; continue }
    $e = $chiefByClan[$ck]
    if (-not $e.Open) {
      $chiefVacant++
      $gap = 0
      if ($e.MaxEnd -ge 0) { $gap = $year - $e.MaxEnd }
      if ($null -eq $chiefWorst -or $gap -gt $chiefWorst.Gap) {
        $nm = [string]$c.clanId
        if ($null -ne $c.nameHistory -and @($c.nameHistory).Count -gt 0) { $nm = [string]@($c.nameHistory)[-1] }
        $chiefWorst = @{ Gap = $gap; Name = $nm }
      }
    }
  }

  foreach ($t in @($ledger.clanTies)) {
    if ([string]$t.kind -ne 'Marriage') { continue }
    $tieTotal++
    if ([int]$t.year -gt $lastMarriageYear) { $lastMarriageYear = [int]$t.year }
    $a = [int]$t.personAId; $b = [int]$t.personBId
    $forbidden = $false
    if ($a -eq $b) { $forbidden = $true }
    else {
      $ma = Get-AncestorMap $a 3 $nodes
      $mb = Get-AncestorMap $b 3 $nodes
      foreach ($k in $ma.Keys) {
        if ($mb.ContainsKey($k)) {
          $v = [Math]::Max([int]$ma[$k], [int]$mb[$k])
          if ($v -le 2) { $forbidden = $true; break }
        }
      }
      if (-not $forbidden) {
        if ((Test-IsAncestor $a $b $nodes) -or (Test-IsAncestor $b $a $nodes)) { $forbidden = $true }
      }
    }
    if ($forbidden) {
      $nearKin++
      if (($year - [int]$t.year) -le 1) { $nearKinNew++ }
      if ($null -eq $nearKinSample) {
        $an = ''; $bn = ''
        if ($nodes.ContainsKey([string]$a)) { $an = [string]$nodes[[string]$a].name }
        if ($nodes.ContainsKey([string]$b)) { $bn = [string]$nodes[[string]$b].name }
        $nearKinSample = ($an + '(' + $a + ') × ' + $bn + '(' + $b + ') ' + [int]$t.year + '年')
      }
    }
  }

  if ($clanEvents -ge $MaxClanEvents) { $flags += ('宗族事件已达上限 ' + $clanEvents + '/' + $MaxClanEvents + '，最旧记录正在被丢') }
  if ($maxRecords -ge $MaxKingdomRecords) { $flags += ('单国君主记录已达上限 ' + $maxRecords + '/' + $MaxKingdomRecords) }
  if ($kingOver -gt 0) { $flags += ('王位空悬超 ' + $VacancyLimitYears + ' 年未裂国 ' + $kingOver + ' 国') }
  if ($nearKinNew -gt 0) { $flags += ('本年度新增近亲婚 ' + $nearKinNew + ' 对：' + $nearKinSample) }
  if ($hugeClan -gt 0) { $flags += ('氏族人数超硬线 288 的 ' + $hugeClan + ' 族') }
  if ($null -ne $chiefWorst -and $chiefWorst.Gap -ge 5) { $flags += ('宗祧空位已 ' + $chiefWorst.Gap + ' 年未解：' + $chiefWorst.Name) }
  if ($tieTotal -eq 0 -and $year -ge 30) { $flags += ('已到 ' + $year + ' 年仍无婚姻边，婚姻钩子可能未触发') }
}

# ---------- 输出 ----------
$procText = 'gone'
if ($alive) { $procText = 'alive' }
'== 性能 =='
$logText = '日志 +' + $newLogLines + ' 行'
if ($log.Reset) { $logText = '日志（新进程，读末尾 400 行）' }
'第 ' + $polls + ' 次 · 进程 ' + $procText + ' · ' + $logText + ' · SLOW ' + $slow.Count + ' · HANG ' + $hang.Count + ' · Exception ' + $exc.Count + '（已知噪音 ' + $excNoise.Count + '） · missing text +' + $miss + ' · 账本 ' + $diagAge + 's · 心跳 ' + $statusAge + 's'
if ($null -ne $status) {
  '数值：year=' + $year + ' · 国 ' + $status.kingdoms + ' · 族 ' + $status.clans + ' · 节点 ' + $status.nodes + ' · 上下文 ' + $status.contexts + ' · 诊断 ' + $status.diagCostMs + 'ms/' + $status.diagIntervalMs + 'ms'
}
'== 机制 ==（源：' + $ledgerSource + '）'
if ($null -eq $ledger) {
  '（账本读不到：自动存档与 diag 快照都不可用，跳过机制检查）'
} else {
  $kingLine = '王位 ' + $kingTotal + ' 国：在位 ' + ($kingTotal - $kingVacant) + ' · 空悬 ' + $kingVacant
  if ($kingEnded -gt 0) { $kingLine += ' · 终结国 ' + $kingEnded + '（国祚告终，不计入空悬）' }
  if ($null -ne $kingWorst) { $kingLine += '（最长 ' + $kingWorst.Gap + ' 年：' + $kingWorst.Name + '）' }
  $kingLine += ' · 超期未裂 ' + $kingOver
  $kingLine
  $chiefLine = '宗祧 ' + $clanTotal + ' 族：无宗子 ' + $chiefVacant
  if ($null -ne $chiefWorst) { $chiefLine += '（最长 ' + $chiefWorst.Gap + ' 年：' + $chiefWorst.Name + '）' }
  $chiefLine += ' · 无任期记录 ' + $chiefNoTerms
  $chiefLine
  '禁婚 婚姻边 ' + $tieTotal + '：近亲 ' + $nearKin + ' · 本年新增 ' + $nearKinNew + ' · 最近婚姻年 ' + $lastMarriageYear
  '规模 >288 人 ' + $hugeClan + ' 族 · 145–288 人 ' + $bigClan + ' 族'
  '记录 clanEvents ' + $clanEvents + '/' + $MaxClanEvents + ' · 单国君主记录最多 ' + $maxRecords + '/' + $MaxKingdomRecords
}
'== 结论 =='
if ($flags.Count -eq 0) { '无异常' } else { foreach ($f in $flags) { '异常：' + $f } }

# ---------- 状态写回 ----------
$outDir = Split-Path -Parent $StatePath
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
$newState = [ordered]@{
  playerPath = $paths.Log
  playerLen  = $log.Length
  errPath    = ''
  errLen     = 0
  polls      = $polls
  diagLen    = $diagLen
  updatedAt  = (Get-Date).ToString('s')
}
if ($null -ne $errFile) { $newState.errPath = $errFile.FullName; $newState.errLen = $errLen }
($newState | ConvertTo-Json -Depth 4) | Set-Content -Encoding UTF8 -Path $StatePath

if ($flags.Count -gt 0) { exit 1 }
exit 0
