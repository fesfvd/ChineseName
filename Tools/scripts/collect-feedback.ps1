#requires -Version 5.1
<#
  一键收集内测反馈包（测试者侧）。

  目的：让测试者不用懂日志、存档、路径，双击一次就得到一个可以直接发群的 zip。
  包内固定包含：
    反馈.md                 人看的说明与待填项
    环境/manifest.json      机器读的同一份信息（版本、源码指纹、模组清单、重复 GUID 告警）
    环境/机器与版本.txt     游戏 / Unity / BepInEx / NML / 系统
    环境/模组配置.json      当前设置（不是 default_config.json）
    环境/模组清单.json      所有 mod 的名称、版本、GUID、目录
    日志/日志摘录.txt       只摘错误行 + 上下文；没有错误时附最后 100 行
    日志/                   完整日志（BepInEx、Player、最近的 error_*.log、preloader）
    存档/<存档名>/          账本、地图、统计库、worldlog、预览图（按体积自动取舍）

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File collect-feedback.ps1
    ... -GameRoot "D:\SteamLibrary\steamapps\common\WorldBox"
    ... -SaveName save16 -Tester "阿明" -Note "杀王后没有继承人" -Mode lite
    ... -Interactive                      # 想手选存档/填类型时加这个；默认零提问
    ... -NonInteractive                   # 无人值守（CI/批处理）：不提问、不等待、不打开文件夹

  只读游戏文件；只往桌面写一个反馈包，不改存档。
#>
[CmdletBinding()]
param(
    [string]$GameRoot = "",
    [string]$ModRoot = "",
    [string]$SaveName = "",
    [string]$Tester = "",
    [string]$Category = "",
    [string]$Note = "",
    [ValidateSet("auto", "full", "lite")]
    [string]$Mode = "auto",
    [string]$OutDir = "",
    [switch]$NoSave,
    [switch]$NoZip,
    [switch]$Interactive,
    [switch]$NonInteractive
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$script:Ask = [bool]$Interactive -and -not [bool]$NonInteractive
$script:Warnings = New-Object System.Collections.ArrayList
$Stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$CreatedAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')

function Write-Step([string]$Message) { Write-Host "[*] $Message" -ForegroundColor Cyan }
function Write-Ok([string]$Message)   { Write-Host "[+] $Message" -ForegroundColor Green }
function Write-Warn([string]$Message) {
    Write-Host "[!] $Message" -ForegroundColor Yellow
    [void]$script:Warnings.Add($Message)
}

function Read-Answer([string]$Prompt, [string]$Default) {
    if (-not $script:Ask) { return $Default }
    $value = Read-Host $Prompt
    if ([string]::IsNullOrWhiteSpace($value)) { return $Default }
    return $value.Trim()
}

function Wait-Close {
    if ($NonInteractive) { return }
    if ($script:Ask) { Read-Host '按回车退出' | Out-Null }
    else { Start-Sleep -Seconds 8 }
}

function Read-TextShared([string]$Path, [int]$MaxChars = 3000000) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $stream = $null
    $reader = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::UTF8, $true)
        $text = $reader.ReadToEnd()
        if ($text.Length -gt $MaxChars) { $text = $text.Substring($text.Length - $MaxChars) }
        return $text
    }
    catch { return $null }
    finally {
        if ($reader) { $reader.Dispose() }
        if ($stream) { $stream.Dispose() }
    }
}

function Copy-FileShared([string]$Source, [string]$Destination) {
    if (-not (Test-Path -LiteralPath $Source)) { return $false }
    $input = $null
    $output = $null
    try {
        $parent = Split-Path $Destination -Parent
        if (-not (Test-Path -LiteralPath $parent)) { [void](New-Item -ItemType Directory -Path $parent -Force) }
        $input = [System.IO.File]::Open($Source, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $output = [System.IO.File]::Create($Destination)
        $input.CopyTo($output)
        return $true
    }
    catch { return $false }
    finally {
        if ($output) { $output.Dispose() }
        if ($input) { $input.Dispose() }
    }
}

function Write-TextFile([string]$Path, [string]$Text) {
    $parent = Split-Path $Path -Parent
    if (-not (Test-Path -LiteralPath $parent)) { [void](New-Item -ItemType Directory -Path $parent -Force) }
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($true)))
}

function Get-TextSha256([string]$Text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
        return ([System.BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}

function Protect-Text([string]$Text) {
    if ($null -eq $Text) { return '' }
    $value = $Text
    # 只替换用户目录这一段，别把用户名当普通字符串全局替换（会误伤 JSON/guid）。
    $value = $value -replace '(?i)([A-Z]:[\\/]+Users[\\/]+)[^\\/\s"'']+', '$1<用户>'
    if ($env:USERPROFILE) {
        $value = $value -replace [regex]::Escape($env:USERPROFILE), '<用户目录>'
    }
    return $value
}

function Test-GameRoot([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    try {
        $full = [System.IO.Path]::GetFullPath($Path)
        if (Test-Path -LiteralPath (Join-Path $full 'worldbox.exe')) { return $full }
    }
    catch { }
    return $null
}

function Find-GameRoot([string]$Hint) {
    $direct = Test-GameRoot $Hint
    if ($direct) { return $direct }

    if ($env:WORLDBOX_GAME) {
        $fromEnv = Test-GameRoot $env:WORLDBOX_GAME
        if ($fromEnv) { return $fromEnv }
    }

    # 收集器通常就在模组目录里：从脚本位置向上找 worldbox.exe。
    $cursor = $PSScriptRoot
    for ($i = 0; $i -lt 8 -and $cursor; $i++) {
        $candidate = Test-GameRoot $cursor
        if ($candidate) { return $candidate }
        $parent = Split-Path $cursor -Parent
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cursor) { break }
        $cursor = $parent
    }

    # Steam 安装位置：注册表 + libraryfolders.vdf。
    $steamCandidates = New-Object System.Collections.ArrayList
    try {
        $steamPath = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
        if ($steamPath) {
            [void]$steamCandidates.Add($steamPath)
            $vdf = Join-Path $steamPath 'steamapps\libraryfolders.vdf'
            if (Test-Path -LiteralPath $vdf) {
                $raw = Get-Content -LiteralPath $vdf -Raw -ErrorAction SilentlyContinue
                foreach ($match in [regex]::Matches($raw, '"path"\s+"([^"]+)"')) {
                    [void]$steamCandidates.Add(($match.Groups[1].Value -replace '\\\\', '\'))
                }
            }
        }
    }
    catch { }
    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    $programFiles = [Environment]::GetFolderPath('ProgramFiles')
    foreach ($path in @(
        (Join-Path $programFilesX86 'Steam\steamapps\common\WorldBox'),
        (Join-Path $programFiles 'Steam\steamapps\common\WorldBox'),
        'C:\SteamLibrary\steamapps\common\WorldBox',
        'D:\SteamLibrary\steamapps\common\WorldBox',
        'E:\SteamLibrary\steamapps\common\WorldBox'
    )) { [void]$steamCandidates.Add($path) }
    foreach ($library in $steamCandidates) {
        $candidate = Test-GameRoot (Join-Path $library 'steamapps\common\WorldBox')
        if ($candidate) { return $candidate }
    }

    if (-not $script:Ask) { return $null }

    Write-Host ''
    Write-Host '没有自动找到 WorldBox。请把游戏根目录（里面有 worldbox.exe）填在下面。'
    $typed = Read-Host '游戏根目录（直接回车打开选择框）'
    if (-not [string]::IsNullOrWhiteSpace($typed)) {
        return (Test-GameRoot $typed.Trim('"'))
    }

    try {
        Add-Type -AssemblyName System.Windows.Forms
        $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
        $dialog.Description = '选择 WorldBox 游戏根目录（里面有 worldbox.exe）'
        if ($dialog.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
            return (Test-GameRoot $dialog.SelectedPath)
        }
    }
    catch { }
    return $null
}

function Find-ModRootNear([string]$Start) {
    $cursor = $Start
    for ($i = 0; $i -lt 8 -and $cursor; $i++) {
        if ((Test-Path -LiteralPath (Join-Path $cursor 'mod.json')) -and
            (Test-Path -LiteralPath (Join-Path $cursor 'Code'))) { return $cursor }
        $parent = Split-Path $cursor -Parent
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
    return $null
}

function Find-ModRootByGuid([string]$Root) {
    $found = New-Object System.Collections.ArrayList
    $modsDir = Join-Path $Root 'Mods'
    if (-not (Test-Path -LiteralPath $modsDir)) { return $null }
    try {
        $files = Get-ChildItem -LiteralPath $modsDir -Recurse -Depth 4 -Filter 'mod.json' -File -ErrorAction SilentlyContinue
    }
    catch { return $null }
    foreach ($file in $files) {
        if ($file.FullName -match '\\(bin|obj)\\') { continue }
        try {
            $json = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($json.GUID -eq '一米_中文名') {
                $dir = $file.Directory.FullName
                if ((Test-Path -LiteralPath (Join-Path $dir 'Code')) -and
                    (Test-Path -LiteralPath (Join-Path $dir 'mod.json'))) {
                    [void]$found.Add($dir)
                }
            }
        }
        catch { }
    }
    if ($found.Count -eq 0) { return $null }
    if ($found.Count -gt 1) {
        Write-Warn ("发现 {0} 份同 GUID 的模组副本，NML 只会加载其中一份；已在环境/模组清单.json 里列出。当前收集器使用：{1}" -f $found.Count, $found[0])
    }
    return $found[0]
}

function Get-FileVersion([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        try { return (Get-Item -LiteralPath $Path).VersionInfo.FileVersion } catch { }
    }
    return ''
}

function Get-FirstMatch([string]$Text, [string]$Pattern) {
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    $match = [regex]::Match($Text, $Pattern)
    if ($match.Success) { return $match.Groups[1].Value.Trim() }
    return ''
}

function Get-SaveDirectories([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) { return @() }
    return @(Get-ChildItem -LiteralPath $Root -Directory -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
}

function Get-SelectedSaveSize([string]$Folder) {
    $total = 0
    foreach ($name in @('cn_lineage_ledger.json', 'map.wbox', 'map_stats.s3db', 'worldlog.json', 'map.meta', 'preview.png')) {
        $path = Join-Path $Folder $name
        if (Test-Path -LiteralPath $path) { $total += (Get-Item -LiteralPath $path).Length }
    }
    return $total
}

# ── 1. 定位游戏、模组、存档 ──────────────────────────────────────────
Write-Step '定位游戏与模组目录'
$GameRoot = Find-GameRoot $GameRoot
if (-not $GameRoot) {
    Write-Host '找不到 WorldBox 游戏目录。' -ForegroundColor Red
    Wait-Close
    exit 1
}
Write-Ok "游戏目录：$GameRoot"

$modRootHint = $ModRoot
$ModRoot = Find-ModRootNear $PSScriptRoot
if (-not $ModRoot -and $modRootHint) { $ModRoot = Find-ModRootNear $modRootHint }
if (-not $ModRoot) { $ModRoot = Find-ModRootNear $GameRoot }
if (-not $ModRoot) { $ModRoot = Find-ModRootByGuid $GameRoot }
if (-not $ModRoot) {
    Write-Host '找不到「中文名」模组目录（需要包含 mod.json 与 Code/）。' -ForegroundColor Red
    Wait-Close
    exit 1
}
Write-Ok "模组目录：$ModRoot"

$modJsonPath = Join-Path $ModRoot 'mod.json'
try {
    $modJson = Get-Content -LiteralPath $modJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
}
catch {
    Write-Host "mod.json 读不出来：$($_.Exception.Message)" -ForegroundColor Red
    Wait-Close
    exit 1
}
$ModVersion = [string]$modJson.version
if ([string]::IsNullOrWhiteSpace($ModVersion)) { $ModVersion = '未知版本' }

$SaveRoot = Join-Path $env:USERPROFILE 'AppData\LocalLow\mkarpenko\WorldBox'
$SavesDir = Join-Path $SaveRoot 'saves'
$saveDir = $null
$saveLabel = ''
if (-not $NoSave) {
    $saves = Get-SaveDirectories $SavesDir
    if ($saves.Count -eq 0) {
        Write-Warn "没有找到存档目录：$SavesDir（仍会收集日志与配置）"
    }
    else {
        $withLedger = @($saves | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'cn_lineage_ledger.json') })
        $pool = if ($withLedger.Count -gt 0) { $withLedger } else { $saves }
        if ($SaveName) {
            $candidate = $SaveName
            if (-not (Test-Path -LiteralPath $candidate)) { $candidate = Join-Path $SavesDir $SaveName }
            if (Test-Path -LiteralPath $candidate) {
                $saveDir = (Get-Item -LiteralPath $candidate).FullName
                $saveLabel = Split-Path $saveDir -Leaf
            }
            else { Write-Warn "指定的存档不存在：$SaveName，改用最新存档" }
        }
        if (-not $saveDir) {
            $top = @($pool | Select-Object -First 5)
            if ($script:Ask) {
                Write-Step '选择要附带的存档'
                Write-Host '最近存档：'
                for ($i = 0; $i -lt $top.Count; $i++) {
                    $size = Get-SelectedSaveSize $top[$i].FullName
                    Write-Host ("  {0}. {1}  ({2}  {3:N1} MB)" -f ($i + 1), $top[$i].Name, $top[$i].LastWriteTime.ToString('MM-dd HH:mm'), ($size / 1MB))
                }
                $answer = Read-Answer ("选择存档 [1-{0}，默认 1]" -f $top.Count) '1'
                $index = 1
                [void][int]::TryParse($answer, [ref]$index)
                if ($index -lt 1 -or $index -gt $top.Count) { $index = 1 }
                $saveDir = $top[$index - 1].FullName
                $saveLabel = $top[$index - 1].Name
            }
            else {
                $saveDir = $top[0].FullName
                $saveLabel = $top[0].Name
            }
        }
        if ($script:Ask) { Write-Ok "存档：$saveLabel" }
        else { Write-Ok "存档：$saveLabel（自动选最新）" }
    }
}

$saveMeta = $null
$saveMetaSummary = $null
if ($saveDir) {
    $metaPath = Join-Path $saveDir 'map.meta'
    if (Test-Path -LiteralPath $metaPath) {
        try { $saveMeta = Get-Content -LiteralPath $metaPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
    }
    if ($saveMeta) {
        $mapStats = $saveMeta.mapStats
        $worldYear = $null
        if ($mapStats -and $mapStats.history_current_year -ge 0) { $worldYear = $mapStats.history_current_year }
        $population = $saveMeta.population
        if ($null -eq $population -and $mapStats) { $population = $mapStats.population }
        $kingdoms = $saveMeta.kingdoms
        $clans = $saveMeta.clans
        $units = $saveMeta.units
        $saveMetaSummary = [ordered]@{
            saveVersion = $saveMeta.saveVersion
            worldYear = $worldYear
            population = $population
            kingdoms = $kingdoms
            clans = $clans
            units = $units
            modsActive = @($saveMeta.modsActive)
        }
    }
}

# ── 2. 问几个问题 ────────────────────────────────────────────────────
$categories = @(
    '启动失败/崩溃/黑屏',
    '游戏内报错/红字',
    '性能/卡顿/掉帧',
    '继承/王朝/绝嗣/改朝',
    '氏族/族姓/分宗/上限',
    '命名/乱码/空名',
    '性别/兵役/太守/继承性别',
    '界面/操作',
    '其他/建议'
)
if ([string]::IsNullOrWhiteSpace($Category)) {
    if ($script:Ask) {
        Write-Host ''
        Write-Host '问题类型：'
        for ($i = 0; $i -lt $categories.Count; $i++) { Write-Host ('  {0}. {1}' -f ($i + 1), $categories[$i]) }
        $defaultIndex = $categories.Count
        $answer = Read-Answer ('类型 [1-{0}，默认 {1}]' -f $categories.Count, $defaultIndex) "$defaultIndex"
        $index = $defaultIndex
        [void][int]::TryParse($answer, [ref]$index)
        if ($index -lt 1 -or $index -gt $categories.Count) { $index = $defaultIndex }
        $Category = $categories[$index - 1]
    }
    else { $Category = '未分类' }
}
if ([string]::IsNullOrWhiteSpace($Tester)) {
    if ($script:Ask) { $Tester = Read-Answer '你的称呼（可留空）' '匿名' }
    else { $Tester = '匿名' }
}
if ([string]::IsNullOrWhiteSpace($Note)) {
    if ($script:Ask) { $Note = Read-Answer '一句话描述问题（可留空，之后可在 反馈.md 里补）' '' }
    else { $Note = '' }
}

# ── 3. 建包、收集环境 ────────────────────────────────────────────────
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = [Environment]::GetFolderPath('Desktop')
    if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $env:USERPROFILE 'Desktop' }
}
if (-not (Test-Path -LiteralPath $OutDir)) { [void](New-Item -ItemType Directory -Path $OutDir -Force) }

function Get-SafeName([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return '匿名' }
    $safe = $Value -replace '[\\/:*?"<>|\s]+', '_'
    $safe = $safe.Trim('_', '.')
    if ([string]::IsNullOrWhiteSpace($safe)) { return '匿名' }
    return $safe
}

$safeTester = Get-SafeName $Tester
$bundleName = '中文名反馈_' + $ModVersion + '_' + $Stamp + '_' + $safeTester
$bundleDir = Join-Path $OutDir $bundleName
if (Test-Path -LiteralPath $bundleDir) { Remove-Item -LiteralPath $bundleDir -Recurse -Force }
[void](New-Item -ItemType Directory -Path $bundleDir -Force)
$envDir = Join-Path $bundleDir '环境'
$logDir = Join-Path $bundleDir '日志'
$saveOutDir = Join-Path $bundleDir '存档'
[void](New-Item -ItemType Directory -Path $envDir -Force)
[void](New-Item -ItemType Directory -Path $logDir -Force)

Write-Step '收集环境与模组清单'

$codeFiles = @()
$codeDir = Join-Path $ModRoot 'Code'
if (Test-Path -LiteralPath $codeDir) {
    $codeFiles = @(Get-ChildItem -LiteralPath $codeDir -Recurse -File -Filter '*.cs' -ErrorAction SilentlyContinue)
}
$fingerprintBuilder = New-Object System.Text.StringBuilder
foreach ($file in ($codeFiles | Sort-Object FullName)) {
    $relative = $file.FullName.Substring($ModRoot.Length).TrimStart('\') -replace '\\', '/'
    try { $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    catch { $hash = 'unreadable' }
    [void]$fingerprintBuilder.Append($relative).Append(':').Append($hash).Append([Environment]::NewLine)
}
[void]$fingerprintBuilder.Append('mod.json:').Append((Get-TextSha256 (Get-Content -LiteralPath $modJsonPath -Raw -Encoding UTF8))).Append([Environment]::NewLine)
$codeFingerprint = Get-TextSha256 $fingerprintBuilder.ToString()

$playerLog = Join-Path $SaveRoot 'Player.log'
$playerLogText = Read-TextShared $playerLog 200000
$unityVersion = Get-FirstMatch $playerLogText 'Initialize engine version:\s*([^\r\n]+)'
if (-not $unityVersion) {
    $bepLog = Join-Path $GameRoot 'BepInEx\LogOutput.log.1'
    $bepText = Read-TextShared $bepLog 200000
    $unityVersion = Get-FirstMatch $bepText 'Running under Unity v([0-9\.]+)'
}
$bepInExVersion = Get-FileVersion (Join-Path $GameRoot 'BepInEx\core\BepInEx.dll')
$nmlPath = Join-Path $GameRoot 'worldbox_Data\StreamingAssets\mods\NeoModLoader.dll'
if (-not (Test-Path -LiteralPath $nmlPath)) { $nmlPath = Join-Path $GameRoot 'BepInEx\plugins\NeoModLoader\NeoModLoader.dll' }
$nmlVersion = Get-FileVersion $nmlPath
$gameExeVersion = Get-FileVersion (Join-Path $GameRoot 'worldbox.exe')
$appInfoPath = Join-Path $GameRoot 'worldbox_Data\app.info'
$appInfo = ''
if (Test-Path -LiteralPath $appInfoPath) { $appInfo = (Get-Content -LiteralPath $appInfoPath -Raw -Encoding UTF8).Trim() }

$modList = New-Object System.Collections.ArrayList
$modsDir = Join-Path $GameRoot 'Mods'
if (Test-Path -LiteralPath $modsDir) {
    try {
        $modJsonFiles = @(Get-ChildItem -LiteralPath $modsDir -Recurse -Depth 5 -Filter 'mod.json' -File -ErrorAction SilentlyContinue)
    }
    catch { $modJsonFiles = @() }
    foreach ($file in $modJsonFiles) {
        if ($file.FullName -match '\\(bin|obj)\\') { continue }
        $entry = [ordered]@{
            folder = $file.Directory.FullName.Substring($modsDir.Length).TrimStart('\')
            name = ''
            version = ''
            guid = ''
            readError = ''
        }
        try {
            $json = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            $entry.name = [string]$json.name
            $entry.version = [string]$json.version
            $entry.guid = [string]$json.GUID
        }
        catch { $entry.readError = $_.Exception.Message }
        [void]$modList.Add([pscustomobject]$entry)
    }
}
$duplicateGuids = @($modList | Where-Object { $_.guid } | Group-Object guid | Where-Object { $_.Count -gt 1 })
foreach ($group in $duplicateGuids) {
    Write-Warn ("重复 GUID：{0} 出现 {1} 次（{2}）" -f $group.Name, $group.Count, (($group.Group | ForEach-Object { $_.folder }) -join '；'))
}

$configPath = Join-Path $SaveRoot 'mods_config\一米_中文名.config'
$configText = ''
if (Test-Path -LiteralPath $configPath) {
    $configText = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8
    Write-TextFile (Join-Path $envDir '模组配置.json') $configText
}
else {
    $defaultConfig = Join-Path $ModRoot 'default_config.json'
    if (Test-Path -LiteralPath $defaultConfig) {
        $configText = Get-Content -LiteralPath $defaultConfig -Raw -Encoding UTF8
        Write-TextFile (Join-Path $envDir '模组配置.json') $configText
        Write-Warn "没有找到当前设置（mods_config\一米_中文名.config），附的是 default_config.json。"
    }
}

$environment = New-Object System.Text.StringBuilder
[void]$environment.AppendLine('中文名模组 · 内测反馈环境')
[void]$environment.AppendLine('生成时间：' + $CreatedAt)
[void]$environment.AppendLine('')
[void]$environment.AppendLine('== 模组 ==')
[void]$environment.AppendLine('名称：' + $modJson.name)
[void]$environment.AppendLine('版本：' + $ModVersion)
[void]$environment.AppendLine('GUID：' + $modJson.GUID)
[void]$environment.AppendLine('目录：' + (Protect-Text $ModRoot))
[void]$environment.AppendLine('.cs 文件数：' + $codeFiles.Count)
[void]$environment.AppendLine('源码指纹：' + $codeFingerprint)
[void]$environment.AppendLine('')
[void]$environment.AppendLine('== 游戏与加载器 ==')
[void]$environment.AppendLine('游戏目录：' + (Protect-Text $GameRoot))
[void]$environment.AppendLine('exe 文件版本（Unity）：' + $gameExeVersion)
[void]$environment.AppendLine('Unity：' + $unityVersion)
[void]$environment.AppendLine('BepInEx：' + $bepInExVersion)
[void]$environment.AppendLine('NeoModLoader：' + $nmlVersion)
if ($appInfo) { [void]$environment.AppendLine('app.info：' + ($appInfo -replace '\r?\n', ' | ')) }
[void]$environment.AppendLine('')
[void]$environment.AppendLine('== 系统 ==')
[void]$environment.AppendLine('系统：' + [Environment]::OSVersion.VersionString)
[void]$environment.AppendLine('64 位：' + [Environment]::Is64BitOperatingSystem)
[void]$environment.AppendLine('PowerShell：' + $PSVersionTable.PSVersion.ToString())
[void]$environment.AppendLine('用户目录：' + (Protect-Text $env:USERPROFILE))
[void]$environment.AppendLine('')
[void]$environment.AppendLine('== 本次反馈 ==')
[void]$environment.AppendLine('称呼：' + $Tester)
[void]$environment.AppendLine('类型：' + $Category)
[void]$environment.AppendLine('描述：' + $Note)
[void]$environment.AppendLine('附带存档：' + $(if ($saveDir) { $saveLabel } else { '无' }))
if ($saveMetaSummary) {
    $yearText = '未知'
    if ($null -ne $saveMetaSummary.worldYear) { $yearText = [string]$saveMetaSummary.worldYear }
    $countText = @($saveMetaSummary.population, $saveMetaSummary.kingdoms, $saveMetaSummary.clans, $saveMetaSummary.units) | ForEach-Object {
        if ($null -eq $_) { '未知' } else { [string]$_ }
    }
    [void]$environment.AppendLine('存档版本：' + $saveMetaSummary.saveVersion)
    [void]$environment.AppendLine('世界年：' + $yearText)
    [void]$environment.AppendLine('人口 / 王国 / 氏族 / 单位：' + ($countText -join ' / '))
}
[void]$environment.AppendLine('模式：' + $Mode)
Write-TextFile (Join-Path $envDir '机器与版本.txt') $environment.ToString()

Write-TextFile (Join-Path $envDir '模组清单.json') (ConvertTo-Json -InputObject @($modList) -Depth 6)

# ── 4. 日志 ──────────────────────────────────────────────────────────
Write-Step '收集日志'
$logSources = New-Object System.Collections.ArrayList
foreach ($entry in @(
    @{ Path = (Join-Path $GameRoot 'BepInEx\LogOutput.log');   Name = 'BepInEx_LogOutput.log' },
    @{ Path = (Join-Path $GameRoot 'BepInEx\LogOutput.log.1'); Name = 'BepInEx_LogOutput.log.1' },
    @{ Path = $playerLog;                                       Name = 'Player.log' },
    @{ Path = (Join-Path $SaveRoot 'Player-prev.log');          Name = 'Player-prev.log' }
)) {
    if (Test-Path -LiteralPath $entry.Path) {
        [void]$logSources.Add([pscustomobject]$entry)
        $size = (Get-Item -LiteralPath $entry.Path).Length
        if ($size -le 8MB) {
            $text = Read-TextShared $entry.Path 3000000
            if ($text) { Write-TextFile (Join-Path $logDir $entry.Name) (Protect-Text $text) }
            else { [void](Copy-FileShared $entry.Path (Join-Path $logDir $entry.Name)) }
        }
        else {
            $text = Read-TextShared $entry.Path 2000000
            if ($text) {
                $tail = ($text -split '\r?\n')
                $start = [Math]::Max(0, $tail.Length - 20000)
                Write-TextFile (Join-Path $logDir ($entry.Name + '.tail.txt')) (Protect-Text (($tail[$start..($tail.Length - 1)]) -join [Environment]::NewLine))
            }
        }
    }
}
$errorLogs = @()
if (Test-Path -LiteralPath (Join-Path $SaveRoot 'logs')) {
    $errorLogs = @(Get-ChildItem -LiteralPath (Join-Path $SaveRoot 'logs') -Filter 'error_*.log' -File -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -gt (Get-Date).AddDays(-7) } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 3)
}
foreach ($file in $errorLogs) {
    $text = Read-TextShared $file.FullName 3000000
    if ($text) { Write-TextFile (Join-Path $logDir $file.Name) (Protect-Text $text) }
    elseif ((Get-Item -LiteralPath $file.FullName).Length -le 8MB) { [void](Copy-FileShared $file.FullName (Join-Path $logDir $file.Name)) }
}
$preloaderLogs = @(Get-ChildItem -LiteralPath $GameRoot -Filter 'preloader_*.log' -File -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -gt (Get-Date).AddDays(-7) } |
    Sort-Object LastWriteTime -Descending | Select-Object -First 2)
foreach ($file in $preloaderLogs) {
    $text = Read-TextShared $file.FullName 3000000
    if ($text) { Write-TextFile (Join-Path $logDir $file.Name) (Protect-Text $text) }
    elseif ((Get-Item -LiteralPath $file.FullName).Length -le 8MB) { [void](Copy-FileShared $file.FullName (Join-Path $logDir $file.Name)) }
}

$excerptPattern = '(?i)(exception|error|failed|failure|harmony|could not|not found|nullreference|typeinitialization|invalid|ChineseName|CN_|一米|宗法|继承|账本|错误|异常|失败|崩溃)'
$noisePattern = '(?i)(failed count|failed allocations|subsections|alloc_|peak usage|large block size|peak allocated bytes|bucket layout)'
$excerpt = New-Object System.Collections.Generic.List[string]
[void]$excerpt.Add('中文名模组 · 日志摘录（错误行 + 前后各几行）')
[void]$excerpt.Add('生成时间：' + $CreatedAt)
[void]$excerpt.Add('')
$excerptSources = @($logSources | ForEach-Object { $_.Path }) + @($errorLogs | ForEach-Object { $_.FullName }) + @($preloaderLogs | ForEach-Object { $_.FullName })
foreach ($path in $excerptSources) {
    $text = Read-TextShared $path 3000000
    if (-not $text) { continue }
    $lines = $text -split '\r?\n'
    $keep = @($false) * $lines.Length
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i] -match $excerptPattern -and $lines[$i] -notmatch $noisePattern) {
            $from = [Math]::Max(0, $i - 3)
            $to = [Math]::Min($lines.Length - 1, $i + 2)
            for ($j = $from; $j -le $to; $j++) { $keep[$j] = $true }
        }
    }
    [void]$excerpt.Add('===== ' + [System.IO.Path]::GetFileName($path) + ' =====')
    $kept = 0
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($keep[$i]) { [void]$excerpt.Add($lines[$i]); $kept++ }
    }
    if ($kept -eq 0) {
        [void]$excerpt.Add('（没有匹配到错误关键词，附最后 100 行）')
        $from = [Math]::Max(0, $lines.Length - 100)
        for ($i = $from; $i -lt $lines.Length; $i++) { [void]$excerpt.Add($lines[$i]) }
    }
    [void]$excerpt.Add('')
    if ($excerpt.Count -gt 5000) {
        [void]$excerpt.Add('（摘录超过 5000 行，已截断；完整内容见 日志/）')
        break
    }
}
Write-TextFile (Join-Path $logDir '日志摘录.txt') (Protect-Text ($excerpt -join [Environment]::NewLine))

# ── 4b. 性能摘要（SLOW / HANG 标记，内核接管与主线程卡顿的自动量化）──
Write-Step '性能摘要（SLOW / HANG）'
$perf = New-Object System.Collections.Generic.List[string]
[void]$perf.Add('中文名模组 · 性能摘要（SLOW / HANG 标记）')
[void]$perf.Add('生成时间：' + $CreatedAt)
[void]$perf.Add('')
$perfSlowTotal = 0
$perfHangTotal = 0
$perfMaxMs = 0
$perfSample = New-Object System.Collections.Generic.List[string]
foreach ($path in $excerptSources) {
    $text = Read-TextShared $path 3000000
    if (-not $text) { continue }
    $lines = $text -split '\r?\n'
    $fileSlow = 0
    $fileHang = 0
    foreach ($line in $lines) {
        if ($line -notmatch '\[CN_Lineage\] (SLOW |HANG gap)') { continue }
        if ($line -match 'SLOW (\S+) (\d+)ms') {
            $fileSlow++
            if ([int]$Matches[2] -gt $perfMaxMs) { $perfMaxMs = [int]$Matches[2] }
        }
        elseif ($line -match 'HANG gap=(\d+)ms') {
            $fileHang++
            if ([int]$Matches[1] -gt $perfMaxMs) { $perfMaxMs = [int]$Matches[1] }
        }
        else { continue }
        if ($perfSample.Count -lt 300) { [void]$perfSample.Add($line) }
    }
    if ($fileSlow -gt 0 -or $fileHang -gt 0) {
        [void]$perf.Add(('{0}：SLOW {1} 次 · HANG {2} 次' -f [System.IO.Path]::GetFileName($path), $fileSlow, $fileHang))
    }
    $perfSlowTotal += $fileSlow
    $perfHangTotal += $fileHang
}
[void]$perf.Add('')
[void]$perf.Add(('合计：SLOW {0} 次 · HANG {1} 次 · 最长卡顿 {2} ms' -f $perfSlowTotal, $perfHangTotal, $perfMaxMs))
if ($perfSlowTotal -eq 0 -and $perfHangTotal -eq 0) {
    [void]$perf.Add('日志里没有 SLOW / HANG 标记：本轮没有量到的内核卡顿。玩家报「卡」时优先查帧率设置与机器负载。')
}
else {
    [void]$perf.Add('说明：SLOW = 单步结算超预算；HANG = 主线程单帧明显停顿。多发生在王位更替/改朝瞬间（KernelTakeover）。')
    [void]$perf.Add('')
    [void]$perf.Add('明细（最多 300 行）：')
    foreach ($line in $perfSample) { [void]$perf.Add($line) }
}
Write-TextFile (Join-Path $logDir '性能摘要.txt') (Protect-Text ($perf -join [Environment]::NewLine))

# ── 5. 存档 ──────────────────────────────────────────────────────────
$saveFiles = New-Object System.Collections.ArrayList
if ($saveDir) {
    Write-Step '复制存档（账本 / 地图 / 统计库）'
    [void](New-Item -ItemType Directory -Path $saveOutDir -Force)
    $targetSaveDir = Join-Path $saveOutDir $saveLabel
    [void](New-Item -ItemType Directory -Path $targetSaveDir -Force)

    $wanted = @('cn_lineage_ledger.json', 'map.meta', 'map.wbox', 'map_stats.s3db', 'worldlog.json', 'preview.png')
    if ($Mode -eq 'lite') {
        $wanted = @('cn_lineage_ledger.json', 'map.meta', 'worldlog.json', 'preview.png')
    }
    $budget = 120MB
    if ($Mode -eq 'lite') { $budget = 40MB }
    if ($Mode -eq 'full') { $budget = 250MB }

    $used = 0
    foreach ($name in $wanted) {
        $source = Join-Path $saveDir $name
        if (-not (Test-Path -LiteralPath $source)) { continue }
        $size = (Get-Item -LiteralPath $source).Length
        if (($used + $size) -gt $budget -and $name -ne 'cn_lineage_ledger.json') {
            Write-Warn ("存档文件 {0} 有 {1:N1} MB，超过本包预算，已跳过；可用 -Mode lite 或手动发送。" -f $name, ($size / 1MB))
            continue
        }
        if (Copy-FileShared $source (Join-Path $targetSaveDir $name)) {
            [void]$saveFiles.Add([pscustomobject]@{ name = $name; bytes = $size })
            $used += $size
        }
        else { Write-Warn "读取存档文件失败：$name（游戏可能正在写盘）" }
    }

    if (-not (Test-Path -LiteralPath (Join-Path $saveDir 'cn_lineage_ledger.json'))) {
        Write-Warn "选中的存档没有 cn_lineage_ledger.json，audit-save / audit-anomalies / audit-world 会跳过；可用 -SaveName 指定带账本的存档。"
    }

    $saveList = New-Object System.Text.StringBuilder
    [void]$saveList.AppendLine('存档根目录：' + (Protect-Text $SaveRoot))
    [void]$saveList.AppendLine('本次附带：' + $saveLabel)
    [void]$saveList.AppendLine('')
    [void]$saveList.AppendLine('本机全部存档（供确认选错时补发）：')
    foreach ($item in (Get-SaveDirectories $SavesDir)) {
        $size = Get-SelectedSaveSize $item.FullName
        $hasLedger = Test-Path -LiteralPath (Join-Path $item.FullName 'cn_lineage_ledger.json')
        [void]$saveList.AppendLine(('  {0}  {1}  {2:N1} MB  {3}' -f $item.Name, $item.LastWriteTime.ToString('yyyy-MM-dd HH:mm'), ($size / 1MB), $(if ($hasLedger) { '有账本' } else { '无账本' })))
    }
    Write-TextFile (Join-Path $saveOutDir '存档清单.txt') $saveList.ToString()
}

# ── 6. 人读的反馈说明 ────────────────────────────────────────────────
$report = New-Object System.Text.StringBuilder
[void]$report.AppendLine('# 中文名模组 · 内测反馈包')
[void]$report.AppendLine('')
[void]$report.AppendLine('> 不用填这份表；直接把 zip 发群即可。想补充就再发一句：第几年、哪个国、看到什么。')
[void]$report.AppendLine('')
[void]$report.AppendLine('| 项 | 值 |')
[void]$report.AppendLine('|---|---|')
[void]$report.AppendLine('| 生成时间 | ' + $CreatedAt + ' |')
[void]$report.AppendLine('| 模组版本 | ' + $ModVersion + ' |')
[void]$report.AppendLine('| 源码指纹 | **' + $codeFingerprint + '** |')
[void]$report.AppendLine('| 反馈类型 | ' + $Category + ' |')
[void]$report.AppendLine('| 称呼 | ' + $Tester + ' |')
[void]$report.AppendLine('| 附带存档 | ' + $(if ($saveDir) { $saveLabel } else { '无' }) + ' |')
[void]$report.AppendLine('')
[void]$report.AppendLine('## 说明')
[void]$report.AppendLine('')
if ($Note) { [void]$report.AppendLine('测试者补充：' + $Note); [void]$report.AppendLine('') }
[void]$report.AppendLine('这份表不用填。zip 直接发群即可；想补充就在群里说一句：第几年、哪个国、看到什么。')
[void]$report.AppendLine('')
[void]$report.AppendLine('## 包里有什么')
[void]$report.AppendLine('')
[void]$report.AppendLine('- 环境/manifest.json：机器读的版本、指纹、模组清单、重复 GUID 告警。')
[void]$report.AppendLine('- 日志/日志摘录.txt：只摘错误行和上下文；完整日志在同目录。')
[void]$report.AppendLine('- 存档/：账本（必带）+ 地图/统计库/worldlog/预览图（按 -Mode 取舍）；没有原版 familytree_records.json（通常 40 MB，分析用不上）。')
[void]$report.AppendLine('- 没有收集：浏览器/聊天记录、硬件序列号、Steam 账号、其他个人文件。')
[void]$report.AppendLine('')
[void]$report.AppendLine('> 直接把整个 zip 发到内测群即可；如果只想发文字，复制本文件内容也行，但存档和日志能大幅缩短定位时间。')
Write-TextFile (Join-Path $bundleDir '反馈.md') $report.ToString()

# ── 7. manifest + 文件清单 ───────────────────────────────────────────
$manifest = [ordered]@{
    schema = 1
    createdAt = $CreatedAt
    tester = $Tester
    category = $Category
    note = $Note
    mode = $Mode
    mod = [ordered]@{
        name = [string]$modJson.name
        version = $ModVersion
        guid = [string]$modJson.GUID
        root = (Protect-Text $ModRoot)
        codeFiles = $codeFiles.Count
        codeFingerprint = $codeFingerprint
    }
    game = [ordered]@{
        root = (Protect-Text $GameRoot)
        exeVersion = $gameExeVersion
        unity = $unityVersion
        bepinex = $bepInExVersion
        neoModLoader = $nmlVersion
        appInfo = $appInfo
    }
    save = [ordered]@{
        root = (Protect-Text $SaveRoot)
        selected = $(if ($saveDir) { $saveLabel } else { '' })
        meta = $saveMetaSummary
        files = @($saveFiles)
    }
    mods = @($modList)
    warnings = @($script:Warnings)
    files = @()
}

$allFiles = @(Get-ChildItem -LiteralPath $bundleDir -Recurse -File | Sort-Object FullName)
$fileEntries = @()
foreach ($file in $allFiles) {
    $relative = $file.FullName.Substring($bundleDir.Length).TrimStart('\') -replace '\\', '/'
    $fileEntries += [ordered]@{ path = $relative; bytes = $file.Length }
}
$manifest.files = $fileEntries
Write-TextFile (Join-Path $envDir 'manifest.json') (ConvertTo-Json -InputObject $manifest -Depth 8)

# ── 8. 压缩 ──────────────────────────────────────────────────────────
$zipPath = $bundleDir + '.zip'
if (-not $NoZip) {
    Write-Step '压缩反馈包'
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    try {
        Compress-Archive -Path (Join-Path $bundleDir '*') -DestinationPath $zipPath -CompressionLevel Optimal -ErrorAction Stop
        $zipSize = (Get-Item -LiteralPath $zipPath).Length
        Write-Ok ("zip：{0}（{1:N1} MB）" -f $zipPath, ($zipSize / 1MB))
    }
    catch {
        Write-Warn ("压缩失败：{0}。可以直接把文件夹发出来：{1}" -f $_.Exception.Message, $bundleDir)
        $zipPath = ''
    }
}

# ── 9. 收尾 ──────────────────────────────────────────────────────────
if ($NoZip) { $zipPath = '' }
Write-Host ''
Write-Host '=================================================='
Write-Ok '反馈包已生成'
if ($zipPath) {
    Write-Host "  $zipPath" -ForegroundColor White
    Write-Host ''
    Write-Host '把桌面上这个 zip 直接拖进群就行：不用填表、不用截图、不用选存档。' -ForegroundColor Green
    Write-Host '想补充就再发一句：第几年、哪个国、看到什么。' -ForegroundColor Gray
    if (-not $NonInteractive) {
        try { Set-Clipboard -Value $zipPath } catch { }
    }
}
else {
    Write-Host "  $bundleDir" -ForegroundColor White
}
if ($script:Warnings.Count -gt 0) {
    Write-Host ''
    Write-Host '本次有这些提醒（已一并写进 manifest.json）：' -ForegroundColor Yellow
    foreach ($warning in $script:Warnings) { Write-Host ('  - ' + $warning) -ForegroundColor Yellow }
}
Write-Host '=================================================='

if (-not $NonInteractive -and $zipPath) {
    try { Start-Process explorer.exe -ArgumentList ('/select,"' + $zipPath + '"') } catch { }
}
if ($script:Ask) { Read-Host '按回车关闭' | Out-Null }
elseif (-not $NonInteractive) { Start-Sleep -Seconds 8 }
exit 0
