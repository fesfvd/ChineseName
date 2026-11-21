# 年度性能采样报告（临时诊断，配合 Code/Diagnostics/YearlyPerfDump.cs）
#
# 输入：模组目录 _tmp/perf-yearly4.csv（游戏里每游戏年写一行，见 YearlyPerfDump；老档 v1/v2/v3 仍可读）
# 输出：每年巡检各步耗时、特质对账各段占比、随年份的增长趋势，以及一句结论。
# 只读，不改任何文件；CSV 不存在时明确说没数据并以 0 退出（-Strict 改成失败）。
#
# 用法：
#   Tools/scripts/perf-traits-report.ps1
#   Tools/scripts/perf-traits-report.ps1 -Path _tmp/perf-yearly.csv -Last 20

param(
    [string]$Path = "",
    [int]$Last = 10,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'

function Fail-NoData([string]$pWhy) {
    Write-Host "[perf] 没有可用的采样数据：$pWhy"
    if ($Strict) { exit 1 } else { exit 0 }
}

$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if ([string]::IsNullOrWhiteSpace($Path)) {
    # 每轮表结构都会加列，另起文件名（v1 perf-yearly / v2 perf-yearly2 / v3 perf-yearly3）；多代都在时读最新一代。
    $v4 = Join-Path $root '_tmp\perf-yearly4.csv'
    $v3 = Join-Path $root '_tmp\perf-yearly3.csv'
    $v2 = Join-Path $root '_tmp\perf-yearly2.csv'
    $v1 = Join-Path $root '_tmp\perf-yearly.csv'
    if (Test-Path -LiteralPath $v4) { $Path = $v4 }
    elseif (Test-Path -LiteralPath $v3) { $Path = $v3 }
    elseif (Test-Path -LiteralPath $v2) { $Path = $v2 }
    else { $Path = $v1 }
}
elseif (-not [System.IO.Path]::IsPathRooted($Path)) {
    $Path = Join-Path (Get-Location).Path $Path
}

if (-not (Test-Path -LiteralPath $Path)) { Fail-NoData "文件不存在 $Path" }

$lines = Get-Content -LiteralPath $Path -Encoding UTF8
if ($null -eq $lines -or $lines.Count -eq 0) { Fail-NoData "文件是空的 $Path" }

$runs = @($lines | Where-Object { $_ -like '# run=*' }).Count
$header = $null
$headerIndex = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -like 'year,*') { $header = $lines[$i].Split(','); $headerIndex = $i; break }
}
if ($null -eq $header) { Fail-NoData "找不到表头（是不是旧版本的文件）" }

$rows = @()
for ($i = $headerIndex + 1; $i -lt $lines.Count; $i++) {
    $line = $lines[$i]
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    if ($line.StartsWith('#')) { continue }
    $cells = $line.Split(',')
    if ($cells.Count -ne $header.Count) { continue }
    $row = @{}
    for ($c = 0; $c -lt $header.Count; $c++) {
        $v = 0.0
        [void][double]::TryParse($cells[$c], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$v)
        $row[$header[$c]] = $v
    }
    $rows += ,$row
}
if ($rows.Count -eq 0) { Fail-NoData "表头之后没有数据行" }

# 同一年可能写多行（一年被调用多次、或读档重进），按年求和。
$byYear = @{}
$order = New-Object System.Collections.ArrayList
foreach ($r in $rows) {
    $y = [int]$r['year']
    if ($y -lt 0) { continue }
    if (-not $byYear.ContainsKey($y)) {
        $byYear[$y] = @{}
        [void]$order.Add($y)
    }
    $agg = $byYear[$y]
    foreach ($k in $header) {
        if ($k -eq 'year') { continue }
        if ($agg.ContainsKey($k)) { $agg[$k] = $agg[$k] + $r[$k] }
        else { $agg[$k] = $r[$k] }
    }
}
if ($order.Count -eq 0) { Fail-NoData "所有行的 year 都无效（世界还没就绪？）" }

$years = @($order | Sort-Object)
$groups = @()
foreach ($y in $years) { $groups += ,@($y, $byYear[$y]) }

function Stat-Arr($values) {
    $sorted = @($values | Sort-Object)
    $n = $sorted.Count
    if ($n -eq 0) { return @{ N = 0; Mean = 0; P50 = 0; P95 = 0; Max = 0 } }
    $sum = 0.0
    foreach ($v in $sorted) { $sum += $v }
    $p50 = $sorted[[int][math]::Floor(($n - 1) * 0.5)]
    $p95 = $sorted[[int][math]::Floor(($n - 1) * 0.95)]
    return @{ N = $n; Mean = ($sum / $n); P50 = $p50; P95 = $p95; Max = $sorted[$n - 1] }
}

# 最小二乘斜率（毫秒 / 年），用来判断「随游戏年限是否越跑越慢」。
function Slope($xs, $ys) {
    $n = $xs.Count
    if ($n -lt 3) { return 0.0 }
    $sx = 0.0; $sy = 0.0; $sxx = 0.0; $sxy = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $sx += $xs[$i]; $sy += $ys[$i]
        $sxx += ($xs[$i] * $xs[$i]); $sxy += ($xs[$i] * $ys[$i])
    }
    $den = ($n * $sxx) - ($sx * $sx)
    if ([math]::Abs($den) -lt 0.000001) { return 0.0 }
    return ((($n * $sxy) - ($sx * $sy)) / $den)
}

function F0($v) { return $v.ToString('0', [System.Globalization.CultureInfo]::InvariantCulture) }
function F1($v) { return $v.ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture) }
function F2($v) { return $v.ToString('0.000', [System.Globalization.CultureInfo]::InvariantCulture) }
function F3($v) { return $v.ToString('0.0000', [System.Globalization.CultureInfo]::InvariantCulture) }

$yearList = @(); $traits = @(); $hook = @(); $units = @(); $facts = @()
foreach ($g in $groups) {
    $yearList += $g[0]
    $traits += $g[1]['step.traits']
    $hook += $g[1]['hook_ms']
    $units += $g[1]['units']
    $facts += ($g[1]['reign_facts'] + $g[1]['lordships'])
}

$tStat = Stat-Arr $traits
$hStat = Stat-Arr $hook
$avgUnits = 0.0
foreach ($u in $units) { $avgUnits += $u }
if ($units.Count -gt 0) { $avgUnits = $avgUnits / $units.Count }
$avgFacts = 0.0
foreach ($f in $facts) { $avgFacts += $f }
if ($facts.Count -gt 0) { $avgFacts = $avgFacts / $facts.Count }

$share = 0.0
if ($hStat.Mean -gt 0.000001) { $share = 100.0 * $tStat.Mean / $hStat.Mean }
$perK = 0.0
if ($avgUnits -gt 0.000001) { $perK = 1000.0 * $tStat.Mean / $avgUnits }

$idx = @()
for ($i = 0; $i -lt $yearList.Count; $i++) { $idx += $i }
$slopeTraits = Slope $idx $traits
$slopeHook = Slope $idx $hook

Write-Host "== 年度性能采样 =="
Write-Host ("文件      : {0}" -f $Path)
Write-Host ("启动次数  : {0}（# run= 标记）" -f $runs)
Write-Host ("年份      : {0} 个采样年，{1} ~ {2}" -f $yearList.Count, $yearList[0], $yearList[$yearList.Count - 1])
Write-Host ("平均规模  : 人口 {0}，账本事实 {1} 条（人王+太守）" -f (F0 $avgUnits), (F0 $avgFacts))
Write-Host ""
Write-Host "── 特质年度对账（step.traits）──"
Write-Host ("平均 {0} ms  中位 {1} ms  P95 {2} ms  最大 {3} ms" -f (F2 $tStat.Mean), (F2 $tStat.P50), (F2 $tStat.P95), (F2 $tStat.Max))
Write-Host ("占年度巡检总耗时 {0}%（巡检平均 {1} ms，P95 {2} ms，最大 {3} ms）" -f (F1 $share), (F2 $hStat.Mean), (F2 $hStat.P95), (F2 $hStat.Max))
Write-Host ("折合每千人 {0} ms；相当于 60fps 一帧（16.7ms）的 {1}%" -f (F3 $perK), (F1 (100.0 * $tStat.Mean / 16.7)))
Write-Host ("趋势      : 特质 {0} ms/年，巡检整体 {1} ms/年（正=越跑越慢）" -f (F3 $slopeTraits), (F3 $slopeHook))
Write-Host ""

$show = $Last
if ($show -gt $groups.Count) { $show = $groups.Count }
$head = "{0,6} {1,7} {2,7} {3,9} {4,8} {5,8} {6,8} {7,8} {8,8}"
Write-Host ("── 最近 {0} 个采样年（毫秒）──" -f $show)
Write-Host ($head -f 'year','units','facts','hook','traits','setup','collect','revoke','grant')
for ($i = $groups.Count - $show; $i -lt $groups.Count; $i++) {
    $y = $groups[$i][0]; $a = $groups[$i][1]
    $cells = @($y, (F0 $a['units']), (F0 ($a['reign_facts'] + $a['lordships'])), (F2 $a['hook_ms']), (F2 $a['step.traits']), (F2 $a['seg.setup']), (F2 $a['seg.ident_collect']), (F2 $a['seg.ident_revoke']), (F2 $a['seg.ident_grant']))
    Write-Host ($head -f $cells)
}
Write-Host ($head -f 'year','units','facts','hook','pedigree','facts','scan','apply','preview')
for ($i = $groups.Count - $show; $i -lt $groups.Count; $i++) {
    $y = $groups[$i][0]; $a = $groups[$i][1]
    $cells = @($y, (F0 $a['units']), (F0 ($a['reign_facts'] + $a['lordships'])), (F2 $a['hook_ms']), (F2 $a['seg.pedigree']), (F2 $a['seg.pedigree_facts']), (F2 $a['seg.pedigree_scan']), (F2 $a['seg.pedigree_apply']), (F2 $a['seg.heir_preview']))
    Write-Host ($head -f $cells)
}
Write-Host ""

# 第二轮才有的内核分段：只有 perf-yearly2.csv 里存在这些列时才输出。
$hasKernel = $false
foreach ($h in $header) { if ($h -eq 'seg.kernel_split') { $hasKernel = $true } }
function Avg($xs) {
    if ($xs.Count -eq 0) { return 0.0 }
    $s = 0.0
    foreach ($v in $xs) { $s += $v }
    return $s / $xs.Count
}

if ($hasKernel) {
    $kMark = @(); $kDirty = @(); $kChief = @(); $kSplit = @()
    $kFacts = @(); $kFind = @(); $kBuild = @(); $kDirtyN = @(); $kRebuild = @(); $kNodes = @()
    foreach ($g in $groups) {
        $a = $g[1]
        $kMark += $a['seg.kernel_mark']; $kDirty += $a['seg.kernel_dirty']
        $kChief += $a['seg.kernel_chief']; $kSplit += $a['seg.kernel_split']
        $kFacts += $a['seg.kernel_facts']; $kFind += $a['seg.kernel_find']
        $kBuild += $a['seg.kernel_build']
        $kDirtyN += $a['dirty_n']; $kRebuild += $a['kin_rebuilds']; $kNodes += $a['graph_nodes']
    }
    $avgMark = Avg $kMark; $avgDirty = Avg $kDirty; $avgChief = Avg $kChief; $avgSplit = Avg $kSplit
    $avgKFact = Avg $kFacts; $avgFind = Avg $kFind; $avgBuild = Avg $kBuild
    $avgDirtyN = Avg $kDirtyN; $avgRebuild = Avg $kRebuild; $avgNodes = Avg $kNodes

    Write-Host "── 年度内核 OnGameYear 分段（step.kernel 拆解）──"
    Write-Host ("标记脏族 {0} ms + 处理脏族 {1} ms（内核平均 {2} ms）" -f (F2 $avgMark), (F2 $avgDirty), (F2 ($avgMark + $avgDirty)))
    Write-Host ("  先记宗子 {0} ms，分宗判定 {1} ms" -f (F2 $avgChief), (F2 $avgSplit))
    Write-Host ("  分宗里：收集君统 {0} ms，找候选人 {1} ms，建请求 {2} ms" -f (F2 $avgKFact), (F2 $avgFind), (F2 $avgBuild))
    Write-Host ("每年处理脏族 {0} 个（上限 24）" -f (F1 $avgDirtyN))
    Write-Host ("谱系图节点 {0} 个（含死者），本年索引重建 {1} 次" -f (F0 $avgNodes), (F1 $avgRebuild))
    $hasCounters = $false
    foreach ($h in $header) { if ($h -eq 'facts_calls') { $hasCounters = $true } }
    if ($hasCounters) {
        $cc = @()
        foreach ($g in $groups) { $cc += $g[1]['facts_calls'] }
        $avgCalls = Avg $cc
        if ($avgCalls -gt 0.01) {
            Write-Host ("  君统快照按实际收集次数摊：每次 {0} ms（每年 {1} 次）" -f (F2 ($avgKFact / $avgCalls)), (F1 $avgCalls))
        } else {
            Write-Host "  君统快照本年未收集（没有脏族走到分宗判定）"
        }
    } else {
        $perClan = 0.0
        if ($avgDirtyN -gt 0.01) { $perClan = $avgKFact / $avgDirtyN }
        Write-Host ("  旧表没有 facts_calls，按脏族摊：每族约 {0} ms（会高估）" -f (F2 $perClan))
    }
    if ($hasCounters) {
        $cCalls = @(); $cHit = @(); $cMiss = @()
        foreach ($g in $groups) {
            $a = $g[1]
            $cCalls += $a['facts_calls']; $cHit += $a['preview_hit']; $cMiss += $a['preview_miss']
        }
        Write-Host ("君统快照本年收集 {0} 次；王储预览命中缓存 {1} 次、现算 {2} 次" -f (F1 (Avg $cCalls)), (F1 (Avg $cHit)), (F1 (Avg $cMiss)))
    }
    Write-Host ""

    $show2 = $Last
    if ($show2 -gt $groups.Count) { $show2 = $groups.Count }
    $hk = "{0,6} {1,7} {2,7} {3,8} {4,8} {5,8} {6,8} {7,8} {8,8}"
    Write-Host ("── 最近 {0} 个采样年（内核分段，毫秒）──" -f $show2)
    Write-Host ($hk -f 'year','nodes','dirty','mark','dirty_ms','chief','split','facts','find')
    for ($i = $groups.Count - $show2; $i -lt $groups.Count; $i++) {
        $y = $groups[$i][0]; $a = $groups[$i][1]
        $cells = @($y, (F0 $a['graph_nodes']), (F0 $a['dirty_n']), (F2 $a['seg.kernel_mark']), (F2 $a['seg.kernel_dirty']), (F2 $a['seg.kernel_chief']), (F2 $a['seg.kernel_split']), (F2 $a['seg.kernel_facts']), (F2 $a['seg.kernel_find']))
        Write-Host ($hk -f $cells)
    }
    Write-Host ""
}

# 第四轮才有的分宗/建族分段（perf-yearly4.csv）。一年最多发生一两次，按年摊会摊薄，
# 所以除了均值还单列「真的发生了的那几年」，看单次到底多贵。
$hasSplit = $false
foreach ($h in $header) { if ($h -eq 'seg.split_clan') { $hasSplit = $true } }
if ($hasSplit) {
    $sClan = @(); $sLine = @(); $sRename = @(); $sRecruit = @()
    $sCapture = @(); $sPlan = @(); $sApply = @(); $sLedger = @()
    foreach ($g in $groups) {
        $a = $g[1]
        $sClan += $a['seg.split_clan']; $sLine += $a['seg.split_line']
        $sRename += $a['seg.split_rename']; $sRecruit += $a['seg.split_recruit']
        $sCapture += $a['seg.split_capture']; $sPlan += $a['seg.split_plan']
        $sApply += $a['seg.split_apply']; $sLedger += $a['seg.split_ledger']
    }
    Write-Host "── 分宗/建族全链分段（建族与分宗共用 newClan，都记在 split_* 里）──"
    Write-Host ("建族整段 {0} ms（每年累计）；其中找直系 {1}、补改姓 {2}、收族 {3}、全图快照 {4}" -f (F2 (Avg $sClan)), (F2 (Avg $sLine)), (F2 (Avg $sRename)), (F2 (Avg $sRecruit)), (F2 (Avg $sCapture)))
    Write-Host ("迁移（新族收人）：找后代+规划 {0} ms，逐个改族 {1} ms" -f (F2 (Avg $sPlan)), (F2 (Avg $sApply)))
    Write-Host ("分宗收尾：改名 + 入账 + 编年 {0} ms" -f (F2 (Avg $sLedger)))
    $spRows = @()
    foreach ($g in $groups) {
        if ($g[1]['seg.split_clan'] -gt 0.5) {
            $spRows += [pscustomobject]@{ Year = $g[0]; Cost = $g[1]['seg.split_clan']; Row = $g[1] }
        }
    }
    if ($spRows.Count -eq 0) {
        Write-Host "分宗/建族：本期一次也没发生"
    } else {
        Write-Host ("── 发生过建族/分宗的年份（共 {0} 年，按 newClan 整段降序取前 6，毫秒）──" -f $spRows.Count)
        $hs = "{0,6} {1,9} {2,8} {3,8} {4,8} {5,8} {6,8} {7,8}"
        Write-Host ($hs -f 'year','newClan','line','rename','recruit','capture','plan','apply')
        $sorted = $spRows | Sort-Object Cost -Descending
        $show = 6
        if ($sorted.Count -lt $show) { $show = $sorted.Count }
        for ($i = 0; $i -lt $show; $i++) {
            $y = $sorted[$i].Year; $a = $sorted[$i].Row
            $cells = @($y, (F2 $a['seg.split_clan']), (F2 $a['seg.split_line']), (F2 $a['seg.split_rename']), (F2 $a['seg.split_recruit']), (F2 $a['seg.split_capture']), (F2 $a['seg.split_plan']), (F2 $a['seg.split_apply']))
            Write-Host ($hs -f $cells)
        }
    }
    Write-Host ""
}

$hasThird = $false
foreach ($h in $header) { if ($h -eq 'seg.kin_rebuild') { $hasThird = $true } }
if ($hasThird) {
    $kStat = Stat-Arr @($groups | ForEach-Object { $_[1]['step.kernel'] })
    $pAll = 0.0; $kinMs = 0.0; $diagMs = 0.0; $uiIdx = 0.0; $uiTree = 0.0
    $ties = 0.0; $diagN = 0.0; $uiIdxN = 0.0; $uiTreeN = 0.0; $hit = 0.0; $miss = 0.0; $kinN = 0.0
    foreach ($g in $groups) {
        $a = $g[1]
        $pAll += $a['seg.preview_all']; $kinMs += $a['seg.kin_rebuild']
        $diagMs += $a['seg.ledger_diag']; $uiIdx += $a['seg.ui_clan_index']; $uiTree += $a['seg.ui_clan_tree']
        $ties += $a['clan_ties']; $diagN += $a['diag_writes']
        $uiIdxN += $a['ui_clan_index_n']; $uiTreeN += $a['ui_clan_tree_n']
        $hit += $a['preview_hit']; $miss += $a['preview_miss']
        $kinN += $a['kin_rebuilds']
    }
    $n = $groups.Count
    $diagPer = 0.0
    if ($diagN -gt 0.5) { $diagPer = $diagMs / $diagN }
    Write-Host "── 年度巡检之外的开销（第三轮新增，按年累计/均摊）──"
    Write-Host ("年度内核平均 {0} ms，占巡检 {1}%；特质 {2} ms，占 {3}%" -f (F2 $kStat.Mean), (F1 (100.0 * $kStat.Mean / [math]::Max($hStat.Mean, 0.000001))), (F2 $tStat.Mean), (F1 $share))
    Write-Host ("王储预览现算合计 {0} ms/年（命中 {1} 次、现算 {2} 次，每年 {3} 次）" -f (F2 ($pAll / $n)), (F1 ($hit / $n)), (F1 ($miss / $n)), (F1 (($hit + $miss) / $n)))
    Write-Host ("谱系索引重建合计 {0} ms/年（每年 {1} 次）" -f (F2 ($kinMs / $n)), (F1 ($kinN / $n)))
    Write-Host ("账本诊断写盘 {0} ms/年（每年 {1} 次，每次 {2} ms）" -f (F2 ($diagMs / $n)), (F1 ($diagN / $n)), (F2 $diagPer))
    Write-Host ("往昔氏族窗重绘 {0} ms/年（{1} 次）；宗支图重绘 {2} ms/年（{3} 次）" -f (F2 ($uiIdx / $n)), (F1 ($uiIdxN / $n)), (F2 ($uiTree / $n)), (F1 ($uiTreeN / $n)))
    Write-Host ("族际关系 {0} 条（D177 起不设上限）" -f (F0 ($ties / $n)))
    $heapFirst = $groups[0][1]['heap_kb']
    $heapLast = $groups[$groups.Count - 1][1]['heap_kb']
    $gcFirst = $groups[0][1]['gc0']
    $gcLast = $groups[$groups.Count - 1][1]['gc0']
    $spanYears = [math]::Max(1, ($groups[$groups.Count - 1][0] - $groups[0][0]))
    $heapPerYear = ($heapLast - $heapFirst) / $spanYears
    $gcPerYear = ($gcLast - $gcFirst) / $spanYears
    Write-Host ("托管堆 {0} → {1} KB（{2} 年，平均每年 {3} KB）；第 0 代 GC 每年 {4} 次" -f (F0 $heapFirst), (F0 $heapLast), $spanYears, (F0 $heapPerYear), (F1 $gcPerYear))
    if ($heapPerYear -gt 200) {
        Write-Host ("注意      : 托管堆每年长 {0} KB，像是「只增不裁」的集合（族际关系、账本事实、互斥列表），配合 clan_ties 一起看。" -f (F0 $heapPerYear))
    }
    Write-Host ""
}

if ($tStat.Mean -lt 0.5) { $verdict = '每年不到半毫秒，玩家不可能感觉到，可以判定无影响。' }
elseif ($tStat.Mean -lt 2.0) { $verdict = '每年 1-2 毫秒，只是年度巡检里的零头，无感。' }
elseif ($tStat.Mean -lt 6.0) { $verdict = '每年数毫秒：一年一次的小停顿，通常感觉不到，但长局要盯 P95。' }
else { $verdict = '每年超过 6 毫秒且集中在一次年度结算里，可能被察觉，需要按分段拆分优化。' }
Write-Host ("结论      : {0}" -f $verdict)
if ($slopeHook -gt 0.05) {
    Write-Host ("注意      : 巡检整体以每年 {0} ms 的速度变慢，长局会累积；先看 facts 与 preview 两列。" -f (F3 $slopeHook))
}
exit 0
