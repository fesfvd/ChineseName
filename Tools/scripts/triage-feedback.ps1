#requires -Version 5.1
<#
  反馈包分诊（维护者侧）。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools\scripts\triage-feedback.ps1 -Bundle "C:\...\中文名反馈_....zip"
    ... -Bundle "...zip" -NoAudit          # 只看自述与环境，不跑 Python 审计
    ... -Bundle "...zip" -OutDir "_feedback"

  做四件事：
    1. 解压到 _feedback\<包名>（zip 原样只读）；
    2. 打印自述、版本、源码指纹、重复 GUID 告警、日志摘录尾部；
    3. 用现有 audit-save.py / audit-anomalies.py / audit-world.py / audit-sexratio.py 跑存档审计；
    4. 写 triage.md，把「先看什么、还缺什么」列出来。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Bundle,
    [string]$OutDir = "",
    [switch]$NoAudit
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$ModRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $ModRoot '_feedback' }
if (-not (Test-Path -LiteralPath $OutDir)) { [void](New-Item -ItemType Directory -Path $OutDir -Force) }

function Write-Step([string]$Message) { Write-Host "[*] $Message" -ForegroundColor Cyan }
function Write-Ok([string]$Message)   { Write-Host "[+] $Message" -ForegroundColor Green }
function Write-Warn([string]$Message) { Write-Host "[!] $Message" -ForegroundColor Yellow }

function Format-Unknown([object]$Value) {
    if ($null -eq $Value) { return '未知' }
    $text = [string]$Value
    if ([string]::IsNullOrWhiteSpace($text)) { return '未知' }
    return $text
}

function Write-TextFile([string]$Path, [string]$Text) {
    $parent = Split-Path $Path -Parent
    if (-not (Test-Path -LiteralPath $parent)) { [void](New-Item -ItemType Directory -Path $parent -Force) }
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($true)))
}

function Read-TextShared([string]$Path, [int]$MaxChars = 2000000) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $stream = $null
    $reader = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::UTF8, $true)
        $text = $reader.ReadToEnd()
        if ($text.Length -gt $MaxChars) { $text = $text.Substring($text.Length - $MaxChars) }
        return $text
    }
    catch { return '' }
    finally {
        if ($reader) { $reader.Dispose() }
        if ($stream) { $stream.Dispose() }
    }
}

$bundlePath = (Resolve-Path -LiteralPath $Bundle).Path
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$baseName = [System.IO.Path]::GetFileName($bundlePath)
if ($baseName -like '*.zip') { $baseName = $baseName.Substring(0, $baseName.Length - 4) }
$workDir = Join-Path $OutDir ($baseName + '_' + $stamp)

Write-Step '展开反馈包'
if ((Get-Item -LiteralPath $bundlePath).PSIsContainer) {
    $workDir = $bundlePath
    Write-Ok "使用目录：$workDir"
}
else {
    [void](New-Item -ItemType Directory -Path $workDir -Force)
    Expand-Archive -LiteralPath $bundlePath -DestinationPath $workDir -Force
    Write-Ok "解压到：$workDir"
}

$manifestPath = Join-Path $workDir '环境\manifest.json'
$reportPath = Join-Path $workDir '反馈.md'
$excerptPath = Join-Path $workDir '日志\日志摘录.txt'
$manifest = $null
if (Test-Path -LiteralPath $manifestPath) {
    try { $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
}
if (-not $manifest) { Write-Warn '没有读到 环境/manifest.json，按普通压缩包处理。' }

$reportText = Read-TextShared $reportPath 20000
$excerptText = Read-TextShared $excerptPath 200000

# ── 找存档 ───────────────────────────────────────────────────────────
$saveRoot = Join-Path $workDir '存档'
$saveDir = $null
if ($manifest -and $manifest.save -and $manifest.save.selected) {
    $candidate = Join-Path $saveRoot $manifest.save.selected
    if (Test-Path -LiteralPath (Join-Path $candidate 'cn_lineage_ledger.json')) { $saveDir = $candidate }
}
if (-not $saveDir -and (Test-Path -LiteralPath $saveRoot)) {
    $candidate = Get-ChildItem -LiteralPath $saveRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'cn_lineage_ledger.json') } |
        Select-Object -First 1
    if ($candidate) { $saveDir = $candidate.FullName }
}

# ── 控制台摘要 ───────────────────────────────────────────────────────
Write-Host ''
Write-Host '================ 反馈摘要 ================' -ForegroundColor White
if ($manifest) {
    Write-Host ('模组版本：{0}    源码指纹：{1}' -f $manifest.mod.version, $manifest.mod.codeFingerprint)
    Write-Host ('游戏：{0}    Unity：{1}    NML：{2}    BepInEx：{3}' -f $manifest.game.exeVersion, $manifest.game.unity, $manifest.game.neoModLoader, $manifest.game.bepinex)
    Write-Host ('测试者：{0}    类型：{1}' -f $manifest.tester, $manifest.category)
    if ($manifest.save -and $manifest.save.meta) {
        Write-Host ('存档：{0}    世界年：{1}    人口/王国/氏族：{2}/{3}/{4}' -f $manifest.save.selected, (Format-Unknown $manifest.save.meta.worldYear), (Format-Unknown $manifest.save.meta.population), (Format-Unknown $manifest.save.meta.kingdoms), (Format-Unknown $manifest.save.meta.clans))
    }
    Write-Host ('模组数：{0}（含中文名）' -f @($manifest.mods).Count)
    $warnings = @($manifest.warnings)
    if ($warnings.Count -gt 0) {
        Write-Host '采集时告警：' -ForegroundColor Yellow
        foreach ($warning in $warnings) { Write-Host ('  - ' + $warning) -ForegroundColor Yellow }
    }
}
if ($reportText) {
    Write-Host ''
    Write-Host '--- 测试者自述 ---' -ForegroundColor Gray
    $lines = $reportText -split '\r?\n' | Select-Object -First 40
    $lines | ForEach-Object { Write-Host $_ }
}
if ($excerptText) {
    Write-Host ''
    Write-Host '--- 日志摘录尾部 ---' -ForegroundColor Gray
    $lines = $excerptText -split '\r?\n'
    $from = [Math]::Max(0, $lines.Length - 60)
    for ($i = $from; $i -lt $lines.Length; $i++) { Write-Host $lines[$i] }
}

# ── 跑现有审计 ───────────────────────────────────────────────────────
$auditDir = Join-Path $workDir '审计'
$auditResults = New-Object System.Collections.ArrayList

function Find-Python {
    $cmd = Get-Command python -ErrorAction SilentlyContinue
    if ($cmd) { return @{ Exe = $cmd.Source; Args = @() } }
    $cmd = Get-Command py -ErrorAction SilentlyContinue
    if ($cmd) { return @{ Exe = $cmd.Source; Args = @('-3') } }
    return $null
}

if (-not $NoAudit -and $saveDir) {
    Write-Step '跑存档审计'
    $env:PYTHONIOENCODING = 'utf-8'
    [void](New-Item -ItemType Directory -Path $auditDir -Force)
    $python = Find-Python
    if (-not $python) {
        Write-Warn '没有找到 python / py，跳过自动审计；可在本机补跑 Tools/scripts/audit-*.py。'
    }
    else {
        $audits = @(
            @{ Script = 'audit-save.py';      Name = 'audit-save';      Need = @('cn_lineage_ledger.json') },
            @{ Script = 'audit-anomalies.py'; Name = 'audit-anomalies'; Need = @('cn_lineage_ledger.json', 'map.wbox', 'map_stats.s3db') },
            @{ Script = 'audit-world.py';     Name = 'audit-world';     Need = @('cn_lineage_ledger.json', 'map.wbox') },
            @{ Script = 'audit-sexratio.py';  Name = 'audit-sexratio';  Need = @('cn_lineage_ledger.json', 'map.wbox') }
        )
        foreach ($audit in $audits) {
            $scriptPath = Join-Path $ModRoot ('Tools\scripts\' + $audit.Script)
            if (-not (Test-Path -LiteralPath $scriptPath)) { continue }
            $missing = @($audit.Need | Where-Object { -not (Test-Path -LiteralPath (Join-Path $saveDir $_)) })
            if ($missing.Count -gt 0) {
                [void]$auditResults.Add([pscustomobject]@{ name = $audit.Name; status = 'skipped'; report = ''; log = ''; note = ('缺文件：' + ($missing -join ', ')) })
                continue
            }
            $outReport = Join-Path $auditDir ($audit.Name + '.md')
            $outLog = Join-Path $auditDir ($audit.Name + '.log')
            $arguments = @()
            $arguments += $python.Args
            $arguments += $scriptPath
            $arguments += $saveDir
            $arguments += '--out'
            $arguments += $outReport
            Write-Host ("  -> {0}" -f $audit.Name)
            & $python.Exe @arguments 2>&1 | Out-File -FilePath $outLog -Encoding UTF8
            $code = $LASTEXITCODE
            $status = if ($code -eq 0) { 'ok' } else { ('exit ' + $code) }
            [void]$auditResults.Add([pscustomobject]@{ name = $audit.Name; status = $status; report = $outReport; log = $outLog; note = '' })
        }
    }
}
elseif (-not $saveDir) {
    Write-Warn '包里没有带账本的存档，跳过自动审计。'
}

# ── 写 triage.md ─────────────────────────────────────────────────────
$triage = New-Object System.Text.StringBuilder
[void]$triage.AppendLine('# 反馈分诊：' + $baseName)
[void]$triage.AppendLine('')
[void]$triage.AppendLine('生成时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
[void]$triage.AppendLine('原始包：' + $bundlePath)
[void]$triage.AppendLine('工作目录：' + $workDir)
[void]$triage.AppendLine('')
[void]$triage.AppendLine('## 一、自动摘要')
[void]$triage.AppendLine('')
if ($manifest) {
    [void]$triage.AppendLine('- 模组版本：' + $manifest.mod.version)
    [void]$triage.AppendLine('- 源码指纹：' + $manifest.mod.codeFingerprint)
    [void]$triage.AppendLine('- 游戏 / Unity / NML / BepInEx：' + $manifest.game.exeVersion + ' / ' + $manifest.game.unity + ' / ' + $manifest.game.neoModLoader + ' / ' + $manifest.game.bepinex)
    [void]$triage.AppendLine('- 测试者 / 类型：' + $manifest.tester + ' / ' + $manifest.category)
    if ($manifest.save -and $manifest.save.meta) {
        [void]$triage.AppendLine('- 存档 / 世界年：' + $manifest.save.selected + ' / ' + (Format-Unknown $manifest.save.meta.worldYear))
        [void]$triage.AppendLine('- 人口 / 王国 / 氏族 / 单位：' + (Format-Unknown $manifest.save.meta.population) + ' / ' + (Format-Unknown $manifest.save.meta.kingdoms) + ' / ' + (Format-Unknown $manifest.save.meta.clans) + ' / ' + (Format-Unknown $manifest.save.meta.units))
    }
    [void]$triage.AppendLine('- 模组数：' + @($manifest.mods).Count)
    foreach ($warning in @($manifest.warnings)) { [void]$triage.AppendLine('- 采集告警：' + $warning) }
}
else { [void]$triage.AppendLine('- 没有 manifest.json') }
[void]$triage.AppendLine('')
[void]$triage.AppendLine('## 二、测试者自述')
[void]$triage.AppendLine('')
if ($reportText) { [void]$triage.AppendLine($reportText) } else { [void]$triage.AppendLine('（没有 反馈.md）') }
[void]$triage.AppendLine('')
[void]$triage.AppendLine('## 三、自动审计')
[void]$triage.AppendLine('')
if ($auditResults.Count -eq 0) {
    [void]$triage.AppendLine('（没有跑审计）')
}
else {
    foreach ($result in $auditResults) {
        [void]$triage.AppendLine('### ' + $result.name + ' · ' + $result.status)
        if ($result.note) { [void]$triage.AppendLine($result.note) }
        if ($result.report -and (Test-Path -LiteralPath $result.report)) {
            [void]$triage.AppendLine('')
            [void]$triage.AppendLine('报告：' + $result.report)
            $body = Read-TextShared $result.report 4000
            [void]$triage.AppendLine('')
            [void]$triage.AppendLine($body)
        }
        [void]$triage.AppendLine('')
    }
}
[void]$triage.AppendLine('## 四、建议下一步')
[void]$triage.AppendLine('')
$next = New-Object System.Collections.ArrayList
if ($manifest -and (@($manifest.warnings) | Where-Object { $_ -match '重复 GUID' })) {
    [void]$next.Add('先让测试者删掉重复的模组副本（同 GUID 只保留一份），再复现；这能排除一大半加载异常。')
}
if ($manifest -and ($manifest.category -match '启动|崩溃|黑屏')) {
    [void]$next.Add('先看 日志/日志摘录.txt 与 BepInEx_LogOutput.log：启动期问题通常不需要存档。')
}
if ($saveDir) {
    [void]$next.Add('打开 审计/*.md，先看有没有违宪/超限/断代项；再用存档复现局内表现。')
}
if ($manifest -and [string]::IsNullOrWhiteSpace([string]$manifest.note)) {
    [void]$next.Add('测试者没有写补充；需要时在群里问一句，不要让对方填表。')
}
if ($next.Count -eq 0) { [void]$next.Add('按常规流程：先复现，再对照日志与审计报告归因。') }
foreach ($item in $next) { [void]$triage.AppendLine('- ' + $item) }
[void]$triage.AppendLine('')
[void]$triage.AppendLine('## 五、需要向测试者追问')
[void]$triage.AppendLine('')
[void]$triage.AppendLine('- 发生年份 / 王国名 / 氏族名：')
[void]$triage.AppendLine('- 是读档后出现，还是新开图就有：')
[void]$triage.AppendLine('- 是否重载过 Mod（Reload）：')
[void]$triage.AppendLine('- 有没有截图或录屏：')
Write-TextFile (Join-Path $workDir 'triage.md') $triage.ToString()

Write-Host ''
Write-Ok ('分诊完成：' + (Join-Path $workDir 'triage.md'))
if ($auditResults.Count -gt 0) {
    Write-Host '审计结果：'
    foreach ($result in $auditResults) { Write-Host ('  - {0}: {1} {2}' -f $result.name, $result.status, $result.note) }
}
exit 0
