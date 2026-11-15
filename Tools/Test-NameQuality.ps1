# ============================================================
# 名称质量推演器 (Test-NameQuality.ps1)
#
# 离线复刻 CN_NameTemplate + CN_NameGeneratorAsset 的取词流程：
#   {词库}  可空取词（取不到就留空，不报错）
#   <词库>  必取（取不到则整个模板作废，换下一条模板）
#   {词库:标签}  取词并存入参数，供后面的 $标签$ 使用
#   $参数$  从上下文/全局参数填值，缺失则返回空串
#   #原文#  原样输出（不受任何参数影响）
# 支持 <id>@写实.txt / <id>@幻想.txt 风格层：存在则优先，缺失回退基础词库。
# 默认产品模式：四族独立选择，使用naming-sim直链生产核心导出的模板和绑定。
# 显式 -Profile 或 -Style 是旧资源检查模式，不代表产品的四族有效配置。
#   ... -HumanStyle realistic -ElfStyle sinicized -OrcStyle fantasy -DwarfStyle realistic
#   ... -Profile W_西幻 -Style 写实  按目录抽查资源（非产品配置）
# 按规则文件判定质量，输出 Markdown + JSON，违规时退出码为 1。
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Test-NameQuality.ps1
#   ... -Count 500 -Sample 20 -Profile W_西幻 -Style 写实   按档位/风格层抽查
#   ... -Generator 'human_*,elf_*' -Count 50              只看指定生成器（逗号通配）
#   ... -Strict -Generator 'human_*'                      有 warning 也判失败
#   ... -Rules Tools/name_quality_rules.json -OutDir Tools/audit -Seed 20251106
# 退出码：0 通过；1 有 error（-Strict 时有 warning 也算）；报告与 CSV 落在 -OutDir。
# ============================================================
param(
    [ValidateRange(1, 100000)][int]$Count = 200,
    [ValidateRange(1, 1000)][int]$Sample = 8,
    [ValidateSet('default', 'W_西幻', '中式西幻')][string]$Profile = 'default',
    [ValidateSet('none', '写实', '幻想')][string]$Style = 'none',
    [ValidateSet('realistic', 'fantasy', 'oriental_fantasy')][string]$HumanStyle = 'realistic',
    [ValidateSet('realistic', 'fantasy', 'sinicized')][string]$ElfStyle = 'realistic',
    [ValidateSet('realistic', 'fantasy', 'sinicized')][string]$OrcStyle = 'realistic',
    [ValidateSet('realistic', 'fantasy', 'sinicized')][string]$DwarfStyle = 'realistic',
    [string]$Generator = '',
    [string]$Rules = '',
    [string]$OutDir = 'Tools/audit',
    [int]$Seed = 20251106,
    [switch]$Strict
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$script:productMode = -not ($PSBoundParameters.ContainsKey('Profile') -or $PSBoundParameters.ContainsKey('Style'))
$script:activeProfile = $null
$script:effective = $null
$script:resolutionCounts = @{}
$script:choice = @{ human = $HumanStyle; elf = $ElfStyle; orc = $OrcStyle; dwarf = $DwarfStyle }
if ($script:productMode) {
    $project = Join-Path $root 'Tools/naming-sim/NamingSim.csproj'
    & dotnet build $project --nologo -v q | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'naming core build failed' }
    $oldEncoding = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
        $raw = & dotnet run --project $project --no-build -- --root $root --effective
        if ($LASTEXITCODE -ne 0) { throw 'naming catalog resolution failed' }
    } finally { [Console]::OutputEncoding = $oldEncoding }
    $script:effective = ($raw -join [Environment]::NewLine) | ConvertFrom-Json
}
if (-not $Rules) { $Rules = Join-Path $root 'Tools/name_quality_rules.json' }
if (-not [IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $root $OutDir }
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }
$libRoot = Join-Path $root 'word_libraries/default'
$genRoot = Join-Path $root 'name_generators'

function Read-Utf8([string]$path) {
    $t = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    if ($t.Length -gt 0 -and [int]$t[0] -eq 65279) { $t = $t.Substring(1) }
    return $t
}
function Get-Prop($obj, [string]$name, $default) {
    if ($null -ne $obj -and $null -ne $obj.PSObject.Properties[$name]) { return $obj.$name }
    return $default
}

$ruleObj = Read-Utf8 $Rules | ConvertFrom-Json
$R = @{
    minLength    = [int](Get-Prop $ruleObj 'minLength' 1)
    maxLength    = [int](Get-Prop $ruleObj 'maxLength' 30)
    warnOver     = [int](Get-Prop $ruleObj 'warnLengthOver' 24)
    emptyRate    = [double](Get-Prop $ruleObj 'maxEmptyRate' 0.0)
    dupRate      = [double](Get-Prop $ruleObj 'maxDuplicateRate' 0.6)
    allowSpaces  = [bool](Get-Prop $ruleObj 'allowSpaces' $false)
    forbidden    = @(Get-Prop $ruleObj 'forbiddenChars' @('{', '}', '<', '>', '$', '#', [string][char]65533))
    bans         = @(Get-Prop $ruleObj 'bans' @())
}
$script:rng = New-Object System.Random($Seed)
$script:misses = @{}
$script:usedLibs = @{}
$script:issues = New-Object 'System.Collections.Generic.List[object]'
$script:violations = New-Object 'System.Collections.Generic.List[object]'

function Add-Issue([string]$level, [string]$scope, [string]$message) {
    $script:issues.Add([pscustomobject]@{ Level = $level; Scope = $scope; Message = $message })
}
function Add-Violation($genId, $tpl, $name, $rule, $level, $detail) {
    $script:violations.Add([pscustomobject]@{ Generator = $genId; Template = $tpl; Name = $name; Rule = $rule; Level = $level; Detail = $detail })
}

# ---------------- 词库 ----------------
$script:libBase = @{}
$script:libAll = @{}
$script:libStyle = @{}
$script:libFileCount = @{}
$script:libEmpty = @{}
$libFiles = @(Get-ChildItem $libRoot -Filter '*.txt' -File -Recurse)
$blankLines = 0; $paddedLines = 0; $dupInner = 0; $dupFiles = 0

foreach ($f in $libFiles) {
    $name = $f.BaseName
    $id = $name; $styleKey = $null
    $m = [regex]::Match($name, '^(?<id>.+)@(?<style>写实|幻想)$')
    if ($m.Success) { $id = $m.Groups['id'].Value; $styleKey = $m.Groups['style'].Value }
    $text = Read-Utf8 $f.FullName
    $lines = $text.Replace([string][char]13, '').Split([char]10)
    $script:libAll[$name] = $lines
    $seen = @{}
    $localDup = 0
    $emptyCnt = 0
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $w = $lines[$i]
        if ($w -eq '') { $emptyCnt++ }
        if ($w.Trim() -eq '') { $blankLines++ }
        elseif ($w -ne $w.Trim()) { $paddedLines++ }
        if ($w.Trim() -ne '') {
            if ($seen.ContainsKey($w)) { $localDup++ } else { $seen[$w] = 1 }
        }
    }
    if ($localDup -gt 0) { $dupInner += $localDup; $dupFiles++ }

    if ($styleKey) {
        if (-not $script:libStyle.ContainsKey($styleKey)) { $script:libStyle[$styleKey] = @{} }
        $target = $script:libStyle[$styleKey]
    } else {
        $target = $script:libBase
        if (-not $script:libFileCount.ContainsKey($id)) {
            $script:libFileCount[$id] = 0
        } else {
            Add-Issue 'error' $id ('词库 id 重复：' + $id + ' 有多个同名文件（加载时会被合并）')
        }
        $script:libFileCount[$id]++
    }
    if (-not $target.ContainsKey($id)) { $target[$id] = New-Object 'System.Collections.Generic.List[string]' }
    $target[$id].AddRange([string[]]$lines)
    if ($emptyCnt -gt 0) { $script:libEmpty[$id] = $emptyCnt + [int]$script:libEmpty[$id] }
}

function Get-Word([string]$id) {
    if ([string]::IsNullOrEmpty($id)) {
        $script:misses['(空 id)'] = 1 + [int]$script:misses['(空 id)']
        return ''
    }
    $script:usedLibs[$id] = 1
    if ($script:productMode -and $script:activeProfile) {
        $profileBindings = $script:effective.libraryBindings.PSObject.Properties[$script:activeProfile].Value
        $property = $profileBindings.PSObject.Properties[$id]
        if ($null -eq $property -or -not $property.Value.Success) {
            $script:misses[$script:activeProfile + '/' + $id] = 1 + [int]$script:misses[$script:activeProfile + '/' + $id]
            return ''
        }
        $binding = $property.Value
        $actualId = [string]$binding.ActualId
        $reason = [string]$binding.FallbackReason
        $counter = $script:activeProfile + '/' + $id + ' -> ' + $actualId + ' [' + $reason + ']'
        $script:resolutionCounts[$counter] = 1 + [int]$script:resolutionCounts[$counter]
        if ($reason -match 'fallback|pending|missing|未|待') { $script:fallbackUsed = $true }
        $words = $script:libAll[$actualId]
        if ($null -ne $words -and $words.Count -gt 0) { return $words[$script:rng.Next($words.Count)] }
        $script:misses[$actualId] = 1 + [int]$script:misses[$actualId]
        return ''
    }
    $hitVariant = $false
    if ($Style -ne 'none' -and $script:libStyle.ContainsKey($Style)) {
        $variant = $script:libStyle[$Style]
        if ($variant.ContainsKey($id)) {
            $l = $variant[$id]
            if ($l.Count -gt 0) { $hitVariant = $true; return $l[$script:rng.Next($l.Count)] }
        }
    }
    if (-not $hitVariant -and $Style -ne 'none' -and $script:libBase.ContainsKey($id)) { $script:fallbackUsed = $true }
    if ($script:libBase.ContainsKey($id)) {
        $l = $script:libBase[$id]
        if ($l.Count -gt 0) { return $l[$script:rng.Next($l.Count)] }
    }
    $script:misses[$id] = 1 + [int]$script:misses[$id]
    return ''
}

# ---------------- 模板解析 ----------------
function New-Atom {
    return New-Object psobject -Property @{
        AllParametersRequired = $false
        Format                = ''
        ParametersKey         = [string[]]@()
        Tag                   = ''
        Type                  = 'WordLibrary'
    }
}

function ConvertTo-Atoms([string]$fmt) {
    $atoms = New-Object 'System.Collections.Generic.List[object]'
    $br = @('{', '}', '<', '>')
    $req = $false; $keyIdx = 0
    $readingParams = $false; $readingTag = $false; $readingRaw = $false
    $paramIdx = 0
    $para = New-Object Text.StringBuilder
    $tag = New-Object Text.StringBuilder
    $form = New-Object Text.StringBuilder
    $cur = New-Atom

    $i = 0
    while ($i -lt $fmt.Length) {
        $ch = $fmt[$i]
        if ($req) {
            for ($k = 0; $k -lt 4; $k++) {
                if ($k -ne $keyIdx -and $ch -eq $br[$k]) {
                    throw ("Invalid character '" + $ch + "' at " + $i + " in format '" + $fmt + "'")
                }
            }
            if ($ch -eq '}' -or $ch -eq '>') {
                $cur.Tag = $tag.ToString()
                $paraStr = $para.ToString()
                $parts = @()
                if ($paraStr -ne '') {
                    $trimmed = $paraStr.TrimEnd([char]59)
                    if ($trimmed -ne '') { $parts = @($trimmed.Split([char]59)) }
                }
                if ($parts -contains '') { throw ("Invalid parameters in format '" + $fmt + "'") }
                $cur.ParametersKey = [string[]]$parts
                $cur.Format = $form.ToString()
                [void]$atoms.Add($cur)
                $tag.Clear(); $para.Clear(); $form.Clear()
                $req = $false; $readingParams = $false; $readingTag = $false
                $paramIdx = 0
                $cur = New-Atom
                $i++
                continue
            }
        }
        switch ([string]$ch) {
            '{' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '{' at " + $i + " in format '" + $fmt + "'") }
                $cur.AllParametersRequired = $false; $req = $true; $keyIdx = 1
            }
            '<' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '<' at " + $i + " in format '" + $fmt + "'") }
                $cur.AllParametersRequired = $true; $req = $true; $keyIdx = 3
            }
            '$' {
                if ($readingTag -or $readingRaw) { throw ("Invalid character '$' at " + $i + " in format '" + $fmt + "'") }
                if ($readingParams) {
                    if (-not $req) {
                        $cur.Format = $form.ToString()
                        $cur.Tag = $tag.ToString()
                        $cur.AllParametersRequired = $true
                        $cur.ParametersKey = [string[]]@($para.ToString())
                        $cur.Type = 'Parameter'
                        [void]$atoms.Add($cur)
                        $tag.Clear(); $para.Clear(); $form.Clear()
                        $readingParams = $false; $paramIdx = 0
                        $cur = New-Atom
                        continue
                    }
                    [void]$para.Append(';')
                } else {
                    [void]$form.Append('{' + $paramIdx + '}')
                    $paramIdx++
                }
                $readingParams = -not $readingParams
            }
            '#' {
                if ($readingTag -or $readingParams) { throw ("Invalid character '#' at " + $i + " in format '" + $fmt + "'") }
                if ($readingRaw) {
                    $cur.Format = $form.ToString()
                    $cur.Tag = $tag.ToString()
                    $cur.AllParametersRequired = $false
                    $cur.ParametersKey = [string[]]@()
                    $cur.Type = 'RawText'
                    [void]$atoms.Add($cur)
                    $tag.Clear(); $para.Clear(); $form.Clear()
                    $readingRaw = $false
                    $cur = New-Atom
                } else {
                    $readingRaw = $true
                }
            }
            ':' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character ':' at " + $i + " in format '" + $fmt + "'") }
                $readingTag = $true
            }
            '}' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '}' at " + $i + " in format '" + $fmt + "'") }
                throw ("Missing Left Bracket at " + $i + " in format '" + $fmt + "'")
            }
            '>' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '>' at " + $i + " in format '" + $fmt + "'") }
                throw ("Missing Left Bracket at " + $i + " in format '" + $fmt + "'")
            }
            default {
                if ($readingParams) { [void]$para.Append($ch) }
                elseif ($readingTag) { [void]$tag.Append($ch) }
                else { [void]$form.Append($ch) }
            }
        }
        $i++
    }
    if ($req) { throw ("Missing right bracket in format '" + $fmt + "'") }

    $trailing = $form.ToString() + $tag.ToString() + $para.ToString()
    $tagged = @($atoms | Where-Object { $_.Tag -ne '' })
    $nodes = @{}
    foreach ($a in $tagged) {
        if ($nodes.ContainsKey($a.Tag)) { throw ("Duplicate tag '" + $a.Tag + "' in format '" + $fmt + "'") }
        $nodes[$a.Tag] = [pscustomobject]@{
            Atom = $a
            Deps = New-Object 'System.Collections.Generic.HashSet[object]'
            By   = New-Object 'System.Collections.Generic.HashSet[object]'
        }
    }
    foreach ($a in $tagged) {
        foreach ($pk in $a.ParametersKey) {
            if ($nodes.ContainsKey($pk)) {
                [void]$nodes[$pk].By.Add($nodes[$a.Tag])
                [void]$nodes[$a.Tag].Deps.Add($nodes[$pk])
            }
        }
    }
    $queue = New-Object 'System.Collections.Generic.Queue[object]'
    foreach ($n in $nodes.Values) { if ($n.Deps.Count -eq 0) { $queue.Enqueue($n) } }
    $before = New-Object 'System.Collections.Generic.List[object]'
    while ($queue.Count -gt 0) {
        $n = $queue.Dequeue()
        [void]$before.Add($n.Atom)
        foreach ($b in $n.By) {
            [void]$b.Deps.Remove($n)
            if ($b.Deps.Count -eq 0) { $queue.Enqueue($b) }
        }
    }
    if ($before.Count -ne $tagged.Count) { throw ("Circular parameter dependency in format '" + $fmt + "'") }

    $needed = @{}
    foreach ($a in $atoms) { foreach ($pk in $a.ParametersKey) { $needed[$pk] = 1 } }
    foreach ($a in $tagged) { $needed.Remove($a.Tag) }

    return [pscustomobject]@{
        Atoms    = $atoms
        Before   = $before
        Needed   = $needed
        Trailing = $trailing
    }
}

# ---------------- 上下文模拟 ----------------
$script:globals = @{}
if ($script:libBase.ContainsKey('天干地支')) { $script:globals['天干地支纪年'] = Get-Word '天干地支' }

$speciesLocale = @{
    'cat' = '猫人'; 'dog' = '狗人'; 'chicken' = '鸡人'; 'rabbit' = '兔人'; 'monkey' = '猴人';
    'fox' = '狐人'; 'sheep' = '羊人'; 'cow' = '牛人'; 'wolf' = '狼人'; 'bear' = '熊人';
    'crocodile' = '鳄人'; 'snake' = '蛇人'; 'alien' = '外星人'; 'bee' = '蜜蜂人'; 'beetle' = '甲虫人';
    'armadillo' = '犰狳人'; 'rhino' = '犀牛人'; 'buffalo' = '水牛人'; 'hyena' = '鬣狗人'; 'rat' = '鼠人';
    'alpaca' = '羊驼人'; 'capybara' = '水豚人'; 'goat' = '山羊人'; 'scorpion' = '蝎人'; 'crab' = '蟹人';
    'penguin' = '企鹅人'; 'turtle' = '龟人'; 'frog' = '蛙人'; 'piranha' = '食人鱼人'
}

function Get-Race([string]$id) {
    if ($id -match 'elf') { return 'elf' }
    if ($id -match 'orc') { return 'orc' }
    if ($id -match 'dwarf') { return 'dwarf' }
    return 'human'
}
function Get-Locale([string]$id) {
    $race = Get-Race $id
    if ($race -eq 'elf') { return (Get-Word '精灵亚种') }
    if ($race -eq 'orc') { return (Get-Word '兽人亚种') }
    if ($race -eq 'dwarf') { return (Get-Word '矮人亚种') }
    if ($id -match 'civ_') {
        $found = ''
        foreach ($k in $speciesLocale.Keys) { if ($id -match $k) { $found = $speciesLocale[$k]; break } }
        if ($found) { return $found }
    }
    return (Get-Word '人类亚种')
}

$script:paramProviders = @{
    'race' = { param($id) Get-Race $id }
    'id' = { param($id) '' }
    'locale' = { param($id) Get-Locale $id }
    'type' = { param($id) Get-TypeOf $id }
    'material' = { param($id) 'iron' }
    'city' = { param($id) Get-Word '真实城名' }
    'founder_home' = { param($id) Get-Word '真实城名' }
    'family_home' = { param($id) Get-Word '真实城名' }
    'defender_capital' = { param($id) Get-Word '真实城名' }
    'author_city' = { param($id) Get-Word '真实城名' }
    'k1_capital' = { param($id) Get-Word '真实城名' }
    'k2_capital' = { param($id) Get-Word '真实城名' }
    'kingdom' = { param($id) Get-Word (Get-KingdomLib $id) }
    'author_kingdom' = { param($id) Get-Word (Get-KingdomLib $id) }
    'attacker' = { param($id) Get-Word (Get-KingdomLib $id) }
    'defender' = { param($id) Get-Word '兽人国名' }
    'k1' = { param($id) Get-Word (Get-KingdomLib $id) }
    'k2' = { param($id) Get-Word '兽人国名' }
    'enemy_kingdom' = { param($id) Get-Word '兽人国名' }
    'culture' = { param($id) Get-Word '人类文化' }
    'king' = { param($id) Get-Word '主角名' }
    'founder' = { param($id) Get-Word '主角名' }
    'author' = { param($id) Get-Word '主角名' }
    'enemy_king' = { param($id) Get-Word '主角名' }
    'defender_leader' = { param($id) Get-Word '主角名' }
    'plot' = { param($id) Get-Word '剧情根词' }
    'family_name' = { param($id) Get-Word (Get-ClanLib $id) }
    'founder_family_name' = { param($id) Get-Word (Get-ClanLib $id) }
    'author_clan' = { param($id) Get-Word (Get-ClanLib $id) }
    '天干地支纪年' = { param($id) Get-Word '天干地支' }
}

function Get-TypeOf([string]$id) {
    if ($id -match '^(armor|boots|helmet|ring|amulet)_') { return $Matches[1] }
    return 'sword'
}
function Get-KingdomLib([string]$id) {
    $race = Get-Race $id
    if ($race -eq 'elf') { return '精灵国名' }
    if ($race -eq 'orc') { return '兽人国名' }
    if ($race -eq 'dwarf') { return '矮人国名' }
    return '东方国家'
}
function Get-ClanLib([string]$id) {
    $race = Get-Race $id
    if ($race -eq 'elf') { return '精灵姓氏' }
    if ($race -eq 'orc') { return '兽人姓氏' }
    if ($race -eq 'dwarf') { return '矮人姓氏' }
    return '百家姓'
}

function Get-Context([string]$genId, $needed) {
    $p = @{}
    foreach ($k in $needed.Keys) {
        if ($script:productMode -and $script:activeProfile) {
            $race = ($script:activeProfile -split '/')[0]
            $bindings = $script:effective.libraryBindings.PSObject.Properties[$script:activeProfile].Value
            $homeLibrary = switch ($race) { 'elf' { '精灵城名' } 'orc' { '兽人城名' } 'dwarf' { '矮人城名' } default {
                if ($script:choice.human -eq 'fantasy') { '人类城名' } else { '夏人城名' }
            } }
            if ($k -in @('city', 'founder_home', 'family_home', 'author_city')) { $p[$k] = Get-Word $homeLibrary; continue }
            if ($k -eq 'locale') { $p[$k] = @{ human = '人族'; elf = '精灵'; orc = '兽人'; dwarf = '矮人' }[$race]; continue }
            if ($k -in @('race', 'id')) { $p[$k] = $race; continue }
            if ($k -in @('family_name', 'founder_family_name', 'author_clan')) {
                $surname = switch ($race) { 'elf' { '精灵姓氏' } 'orc' { '兽人姓氏' } 'dwarf' { '矮人姓氏' } default {
                    if ($script:choice.human -eq 'fantasy') { '人类姓氏' } else { '百家姓' }
                } }
                if ($script:choice[$race] -eq 'sinicized' -and $k -eq 'family_name') { continue }
                $p[$k] = Get-Word $surname; continue
            }
            if ($k -in @('author', 'founder', 'king', 'defender_leader', 'enemy_king')) { $p[$k] = '某人'; continue }
            if ($k -eq 'culture') { $p[$k] = '某文化'; continue }
        }
        if ($script:paramProviders.ContainsKey($k)) {
            $p[$k] = & $script:paramProviders[$k] $genId
        } elseif ($k.EndsWith('_short')) {
            $base = $k.Substring(0, $k.Length - 6)
            $full = ''
            if ($script:paramProviders.ContainsKey($base)) { $full = & $script:paramProviders[$base] $genId }
            if ($full.Length -gt 0) { $p[$k] = $full.Substring(0, 1) } else { $p[$k] = '' }
        } else {
            $p[$k] = ''
        }
    }
    return $p
}

# ---------------- 生成 ----------------
function Fill-Atom($atom, [hashtable]$params) {
    $n = $atom.ParametersKey.Length
    $vals = New-Object object[] $n
    for ($i = 0; $i -lt $n; $i++) {
        $k = $atom.ParametersKey[$i]
        $v = $null
        if ($params.ContainsKey($k)) { $v = $params[$k] }
        elseif ($script:globals.ContainsKey($k)) { $v = $script:globals[$k] }
        if ($null -eq $v -or [string]$v -eq '') {
            if ($atom.AllParametersRequired) { return '' }
            $vals[$i] = ''
        } else {
            $vals[$i] = [string]$v
        }
    }
    try { return [string]::Format($atom.Format, $vals) } catch { return '' }
}

function Invoke-Template($tpl, [hashtable]$params) {
    $script:lastTpl = $tpl.Format
    foreach ($a in $tpl.Before) {
        if ($a.Tag -eq '') { continue }
        if ($params.ContainsKey($a.Tag) -and [string]$params[$a.Tag] -ne '') { continue }
        $params[$a.Tag] = Get-Word (Fill-Atom $a $params)
    }
    $sb = New-Object Text.StringBuilder
    foreach ($a in $tpl.Atoms) {
        if ($a.Tag -ne '') { [void]$sb.Append([string]$params[$a.Tag]); continue }
        switch ($a.Type) {
            'Parameter' {
                $v = Fill-Atom $a $params
                if ($v -eq '') { return '' }
                [void]$sb.Append($v)
            }
            'RawText' { [void]$sb.Append($a.Format) }
            'WordLibrary' {
                $w = Get-Word (Fill-Atom $a $params)
                if ($w -eq '' -and $a.AllParametersRequired) { return '' }
                [void]$sb.Append($w)
            }
        }
    }
    return $sb.ToString()
}

function Get-ShortWord([string]$logicalId, [int]$length) {
    $binding = $script:effective.libraryBindings.PSObject.Properties[$script:activeProfile].Value.PSObject.Properties[$logicalId].Value
    if (-not $binding.Success) { return '' }
    $words = @($script:libAll[[string]$binding.ActualId] | Where-Object { $_ -match ('^[\p{IsCJKUnifiedIdeographs}\p{IsCJKUnifiedIdeographsExtensionA}]{' + $length + '}$') })
    if ($words.Count -eq 0) { return '' }
    return $words[$script:rng.Next($words.Count)]
}

function Invoke-Generator($asset, [hashtable]$params) {
    if ($script:productMode -and $asset.Kind -eq 'person' -and [bool]$script:effective.shortProfiles.PSObject.Properties[$script:activeProfile].Value) {
        $slots = $asset.Reference.ParameterLibraries
        $surname = [string]$params['family_name']
        if (-not $surname) { $surname = Get-ShortWord $slots.surname 1 }
        $length = if ($surname.Length -eq 1) { $script:rng.Next(1, 3) } else { 1 }
        $logicalId = if ($length -eq 1) { $slots.given1 } else { $slots.given2 }
        $given = Get-ShortWord $logicalId $length
        if (-not $surname -or -not $given) { return '' }
        $params['family_name'] = $surname
        $script:lastTpl = '[short-name slots]'
        return $surname + $given
    }
    $tpls = $asset.Templates
    if ($tpls.Count -eq 0) { return '' }
    $weights = New-Object double[] $tpls.Count
    $total = 0.0
    for ($i = 0; $i -lt $tpls.Count; $i++) { $weights[$i] = $tpls[$i].Weight; $total += $weights[$i] }
    $cur = New-Object double[] $tpls.Count
    [Array]::Copy($weights, $cur, $tpls.Count)
    for ($try = 0; $try -lt 10; $try++) {
        if ($total -le 0) { [Array]::Copy($weights, $cur, $tpls.Count); $total = ($weights | Measure-Object -Sum).Sum }
        $picked = $null
        $r = $script:rng.NextDouble() * $total
        for ($i = 0; $i -lt $tpls.Count; $i++) {
            $r -= $cur[$i]
            if ($r -le 0) { $total -= $cur[$i]; $cur[$i] = 0; $picked = $tpls[$i]; break }
        }
        if ($null -eq $picked) { $picked = $tpls[$tpls.Count - 1] }
        $name = Invoke-Template $picked $params
        if ($name -ne '') { return $name }
    }
    if ($null -ne $asset.Default) { return (Invoke-Template $asset.Default $params) }
    return ''
}

# ---------------- 规则判定 ----------------
function Get-BanLevel($ban) {
    $lvl = 'warn'
    $p = $ban.PSObject.Properties['severity']
    if ($null -ne $p -and $ban.severity) { $lvl = [string]$ban.severity }
    if ($Strict -and $lvl -eq 'warn') { $lvl = 'error' }
    return $lvl
}
function Test-Scope($scope, $genId) {
    if (-not $scope -or $scope -eq '*') { return $true }
    if ($scope.StartsWith('style:')) { return ($Style -ne 'none' -and $scope -eq ('style:' + $Style)) }
    if ($scope.StartsWith('id:')) { return ($genId -like $scope.Substring(3)) }
    return $false
}
function Test-NameRules($genId, $tplFmt, $name, [bool]$fallback) {
    $hits = New-Object 'System.Collections.Generic.List[object]'
    function AddHit($rule, $level, $detail) {
        $hits.Add([pscustomobject]@{ Rule = $rule; Level = $level; Detail = $detail })
    }
    if ($name.Length -lt $R.minLength) { AddHit 'length-min' 'error' '过短' }
    if ($name.Length -gt $R.maxLength) { AddHit 'length-max' 'error' ('长度 ' + $name.Length) }
    elseif ($name.Length -gt $R.warnOver) { AddHit 'length-warn' 'warn' ('长度 ' + $name.Length) }
    foreach ($c in $R.forbidden) {
        if ($c -ne '' -and $name.IndexOf($c) -ge 0) { AddHit 'forbidden-char' 'error' ('含 ' + $c) }
    }
    if (-not $R.allowSpaces -and ($name -match '[ 　]')) { AddHit 'space' 'warn' '含空格' }
    foreach ($ban in $R.bans) {
        if (-not (Test-Scope $ban.scope $genId)) { continue }
        if ([regex]::IsMatch($name, $ban.pattern)) {
            $lvl = Get-BanLevel $ban
            $det = [string]$ban.reason
            if ($fallback -and [string]$ban.scope -like 'style:*' -and $lvl -eq 'error') {
                $lvl = 'info'
                $det = $det + '（该名回退到幻想词库，写实变体尚未建立）'
            }
            AddHit ([string]$ban.id) $lvl $det
        }
    }
    return $hits
}

# ---------------- 载入生成器 ----------------
$dirs = @('default')
if ($Profile -ne 'default') { $dirs += $Profile }
$assets = [ordered]@{}
foreach ($dir in $dirs) {
    $path = Join-Path $genRoot $dir
    if (-not (Test-Path $path)) { Add-Issue 'error' $dir '生成器目录不存在'; continue }
    foreach ($f in (Get-ChildItem $path -Filter '*.json' -File)) {
        $data = Read-Utf8 $f.FullName | ConvertFrom-Json
        if ($data -isnot [array]) { $data = @($data) }
        foreach ($a in $data) {
            $id = [string]$a.id
            $tpls = New-Object 'System.Collections.Generic.List[object]'
            $need = @{}
            foreach ($t in @($a.templates)) {
                if ($null -eq $t) { continue }
                $fmt = [string]$t.format
                $w = 1.0
                if ($null -ne $t.PSObject.Properties['weight'] -and $t.weight) { $w = [double]$t.weight }
                try {
                    $parsed = ConvertTo-Atoms $fmt
                    if ($parsed.Trailing -ne '') { Add-Issue 'warn' $id ('模板尾部文字会被丢弃：' + $fmt) }
                    foreach ($k in $parsed.Needed.Keys) {
                        $kb = $k
                        if ($kb.EndsWith('_short')) { $kb = $kb.Substring(0, $kb.Length - 6) }
                        if (-not $script:paramProviders.ContainsKey($k) -and -not $script:paramProviders.ContainsKey($kb) -and -not $script:globals.ContainsKey($k)) {
                            Add-Issue 'error' $id ('未解析参数 $' + $k + '$：' + $fmt)
                        }
                    }
                    foreach ($nk in $parsed.Needed.Keys) { $need[$nk] = 1 }
                    $tpls.Add([pscustomobject]@{ Format = $fmt; Weight = $w; Atoms = $parsed.Atoms; Before = $parsed.Before })
                } catch {
                    Add-Issue 'error' $id ('模板解析失败：' + $fmt + ' -> ' + $_.Exception.Message)
                }
            }
            if ($tpls.Count -eq 0) { Add-Issue 'warn' $id '没有可用模板'; continue }
            $def = $null
            if ($null -ne $a.PSObject.Properties['default_template'] -and $a.default_template) {
                $dfmt = [string]$a.default_template.format
                try {
                    $dp = ConvertTo-Atoms $dfmt
                    $def = [pscustomobject]@{ Format = $dfmt; Weight = 1.0; Atoms = $dp.Atoms; Before = $dp.Before }
                    foreach ($nk in $dp.Needed.Keys) { $need[$nk] = 1 }
                } catch { Add-Issue 'warn' $id ('默认模板解析失败：' + $dfmt) }
            }
            $assets[$id] = [pscustomobject]@{ Id = $id; Source = $dir; Templates = $tpls; Default = $def; Needed = $need }
        }
    }
}

if ($script:productMode) {
    $effectiveAssets = [ordered]@{}
    foreach ($entry in $assets.GetEnumerator()) {
        if ($entry.Key -notmatch '^(human|elf|orc|dwarf)_' -and $entry.Key -ne 'family_name' -and $entry.Key -notlike 'book_name_*') {
            $entry.Value | Add-Member NoteProperty ProfileKey $null -Force
            $effectiveAssets[$entry.Key] = $entry.Value
        }
    }
    foreach ($race in @('human', 'elf', 'orc', 'dwarf')) {
        $profileKey = $race + '/' + $script:choice[$race]
        $objects = $script:effective.profiles.PSObject.Properties[$profileKey].Value
        foreach ($object in $objects.PSObject.Properties) {
            $resolved = $object.Value
            if (-not $resolved.resolution.Success) { Add-Issue 'error' $profileKey ('Unresolved generator ' + $object.Name); continue }
            $id = [string]$resolved.resolution.ActualId
            if ($object.Name -eq 'family') { $id = $race + '_family' }
            if ($object.Name -like 'book:book_name_*') { $id = $race + '_' + $id }
            if ($effectiveAssets.Contains($id)) { continue }
            $tpls = New-Object 'System.Collections.Generic.List[object]'
            $need = @{}
            foreach ($template in $resolved.templates) {
                $parsed = ConvertTo-Atoms ([string]$template.Format)
                foreach ($key in $parsed.Needed.Keys) { $need[$key] = 1 }
                $tpls.Add([pscustomobject]@{ Format = [string]$template.Format; Weight = [double]$template.Weight; Atoms = $parsed.Atoms; Before = $parsed.Before })
            }
            $def = $null
            if ($resolved.defaultTemplate) {
                $parsed = ConvertTo-Atoms ([string]$resolved.defaultTemplate.Format)
                foreach ($key in $parsed.Needed.Keys) { $need[$key] = 1 }
                $def = [pscustomobject]@{ Format = [string]$resolved.defaultTemplate.Format; Weight = 1.0; Atoms = $parsed.Atoms; Before = $parsed.Before }
            }
            $effectiveAssets[$id] = [pscustomobject]@{ Id = $id; Source = $resolved.resolution.ActualProfile; Templates = $tpls; Default = $def; Needed = $need; ProfileKey = $profileKey; Kind = $object.Name; Reference = $resolved.resolution.Generator }
        }
    }
    $assets = $effectiveAssets
}

$only = @()
if ($Generator) { $only = @($Generator -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
$targets = New-Object 'System.Collections.Generic.List[object]'
foreach ($a in $assets.Values) {
    if ($only.Count -gt 0) {
        $hit = $false
        foreach ($p in $only) { if ($a.Id -like $p) { $hit = $true; break } }
        if (-not $hit) { continue }
    }
    [void]$targets.Add($a)
}
if ($targets.Count -eq 0) { Write-Output '没有匹配的生成器'; exit 2 }

# ---------------- 生成与判定 ----------------
$stats = New-Object 'System.Collections.Generic.List[object]'
$samples = New-Object 'System.Collections.Generic.List[object]'
$totalNames = 0; $totalEmpty = 0

foreach ($asset in $targets) {
    $script:activeProfile = $asset.ProfileKey
    if ($script:productMode) { $Style = if ($script:activeProfile -like '*/realistic') { '写实' } else { 'none' } }
    $uniq = @{}
    $empty = 0
    $lenSum = 0; $lenMax = 0; $errs = 0; $warns = 0
    $pick = @{}
    $k = [math]::Min($Sample, $Count)
    while ($pick.Count -lt $k) { $pick[$script:rng.Next($Count)] = $true }

    for ($i = 0; $i -lt $Count; $i++) {
        $script:fallbackUsed = $false
        $params = Get-Context $asset.Id $asset.Needed
        $name = Invoke-Generator $asset $params
        $totalNames++
        if ([string]::IsNullOrEmpty($name)) {
            $empty++; $totalEmpty++
            $cause = ''
            $tplObj = $asset.Templates | Where-Object { $_.Format -eq $script:lastTpl } | Select-Object -First 1
            if ($null -ne $tplObj) {
                foreach ($a in $tplObj.Atoms) {
                    if ($a.Type -ne 'WordLibrary') { continue }
                    $lid = Fill-Atom $a $params
                    if ($lid -ne '' -and $script:libEmpty.ContainsKey($lid) -and [int]$script:libEmpty[$lid] -gt 0) { $cause = '空词条:' + $lid; break }
                }
            }
            Add-Violation $asset.Id $script:lastTpl '(空)' 'empty' 'error' ('生成结果为空' + $(if ($cause) { '（' + $cause + '）' } else { '' }))
        } else {
            if (-not $uniq.ContainsKey($name)) { $uniq[$name] = 1 }
            $lenSum += $name.Length
            if ($name.Length -gt $lenMax) { $lenMax = $name.Length }
            foreach ($hit in (Test-NameRules $asset.Id $script:lastTpl $name $script:fallbackUsed)) {
                if ($hit.Level -eq 'error') { $errs++ } elseif ($hit.Level -eq 'warn') { $warns++ }
                Add-Violation $asset.Id $script:lastTpl $name $hit.Rule $hit.Level $hit.Detail
            }
        }
        if ($pick.ContainsKey($i)) {
            $flag = 'ok'
            if ([string]::IsNullOrEmpty($name)) { $flag = 'empty' }
            $samples.Add([pscustomobject]@{ Generator = $asset.Id; Index = $i; Name = $name; Flag = $flag })
        }
    }
    $dupRate = 0.0
    $good = $Count - $empty
    if ($good -gt 0) { $dupRate = [math]::Round(1 - ($uniq.Count / $good), 4) }
    $avg = 0.0
    if ($good -gt 0) { $avg = [math]::Round($lenSum / $good, 2) }
    if ($Count -gt 0 -and ($empty / $Count) -gt $R.emptyRate) {
        Add-Violation $asset.Id '(汇总)' '' 'empty-rate' 'error' ('空名率 ' + [math]::Round(100.0 * $empty / $Count, 1) + '% > ' + ($R.emptyRate * 100) + '%')
    }
    if ($good -gt 0 -and $dupRate -gt $R.dupRate) {
        Add-Violation $asset.Id '(汇总)' '' 'duplicate-rate' 'warn' ('重名率 ' + $dupRate + ' > ' + $R.dupRate)
    }
    $stats.Add([pscustomobject]@{
            Id = $asset.Id; Source = $asset.Source; Tpl = $asset.Templates.Count; Count = $Count; Empty = $empty
            Unique = $uniq.Count; DupRate = $dupRate; AvgLen = $avg; MaxLen = $lenMax
            Errors = $errs; Warns = $warns
        })
}

$errTotal = @($script:violations | Where-Object { $_.Level -eq 'error' }).Count
$warnTotal = @($script:violations | Where-Object { $_.Level -eq 'warn' }).Count
$staticErr = @($script:issues | Where-Object { $_.Level -eq 'error' }).Count
$staticWarn = @($script:issues | Where-Object { $_.Level -eq 'warn' }).Count

# ---------------- 报告 ----------------
$stamp = ('{0:yyyyMMdd-HHmmss}' -f (Get-Date))
$tag = $Profile + '_' + $Style
if ($script:productMode) { $tag = 'product_' + $HumanStyle + '_' + $ElfStyle + '_' + $OrcStyle + '_' + $DwarfStyle }
$mdPath = Join-Path $OutDir ('name_quality_' + $tag + '.md')
$jsonPath = Join-Path $OutDir ('name_quality_' + $tag + '.json')
$csvPath = Join-Path $OutDir ('name_samples_' + $tag + '.csv')

$md = New-Object 'System.Collections.Generic.List[string]'
[void]$md.Add('# 名称质量推演报告')
[void]$md.Add('')
[void]$md.Add(('- 档位：' + $Profile + '；风格层：' + $Style + '；生成器：' + $targets.Count + ' 个'))
[void]$md.Add(('- 每个生成器生成 ' + $Count + ' 条；抽检 ' + $Sample + ' 条；随机种子 ' + $Seed))
[void]$md.Add(('- 词库：' + $script:libBase.Count + ' 个基础词库；规则：' + (Split-Path -Leaf $Rules)))
[void]$md.Add('')
[void]$md.Add('## 汇总')
[void]$md.Add('')
[void]$md.Add('| 项目 | 数值 |')
[void]$md.Add('|---|---|')
[void]$md.Add(('| 生成总数 | ' + $totalNames + ' |'))
[void]$md.Add(('| 空名 | ' + $totalEmpty + '（' + [math]::Round(100.0 * $totalEmpty / [math]::Max(1, $totalNames), 2) + '%） |'))
[void]$md.Add(('| 未命中词库 | ' + $script:misses.Count + ' 种 |'))
[void]$md.Add(('| 规则错误 | ' + $errTotal + ' |'))
[void]$md.Add(('| 规则警告 | ' + $warnTotal + ' |'))
[void]$md.Add(('| 静态错误 / 警告 | ' + $staticErr + ' / ' + $staticWarn + ' |'))
$infoTotal = @($script:violations | Where-Object { $_.Level -eq 'info' }).Count
if ($Style -ne 'none') { [void]$md.Add(('| 回退提示 | ' + $infoTotal + '（命中幻想词库，写实变体未建，不计错误） |')) }
[void]$md.Add('')
[void]$md.Add('## 生成器明细')
[void]$md.Add('')
[void]$md.Add('| 生成器 | 模板 | 空 | 去重 | 重名率 | 均长 | 最长 | 错误 | 警告 |')
[void]$md.Add('|---|---|---|---|---|---|---|---|---|')
foreach ($s in ($stats | Sort-Object @{ Expression = 'Errors'; Descending = $true }, @{ Expression = 'Warns'; Descending = $true }, Id)) {
    [void]$md.Add(('| ' + $s.Id + ' | ' + $s.Tpl + ' | ' + $s.Empty + ' | ' + $s.Unique + '/' + $s.Count + ' | ' + $s.DupRate + ' | ' + $s.AvgLen + ' | ' + $s.MaxLen + ' | ' + $s.Errors + ' | ' + $s.Warns + ' |'))
}
[void]$md.Add('')
[void]$md.Add('## 抽检')
[void]$md.Add('')
foreach ($g in ($stats | Sort-Object Id)) {
    $bad = @($script:violations | Where-Object { $_.Generator -eq $g.Id -and $_.Level -eq 'error' })
    [void]$md.Add('### ' + $g.Id + $(if ($bad.Count -gt 0) { ' （错误 ' + $bad.Count + '）' } else { '' }))
    [void]$md.Add('')
    foreach ($smp in @($samples | Where-Object { $_.Generator -eq $g.Id })) {
        $mark = ''
        $vs = @($script:violations | Where-Object { $_.Generator -eq $g.Id -and $_.Name -eq $smp.Name -and $_.Name -ne '' })
        $acc = @()
        $seen = @{}
        foreach ($v in @($vs)) {
            if ($null -ne $v) {
                $rn = [string]$v.Rule
                if (-not [string]::IsNullOrWhiteSpace($rn) -and -not $seen.ContainsKey($rn)) { $seen[$rn] = 1; $acc += $rn }
            }
        }
        if ($acc.Count -gt 0) { $mark = '　← ' + ($acc -join ',') }
        $shown = $smp.Name
        if ([string]::IsNullOrEmpty($shown)) { $shown = '(空)' }
        [void]$md.Add('- ' + $shown + $mark)
    }
    [void]$md.Add('')
}
[void]$md.Add('## 静态检查')
[void]$md.Add('')
if ($script:issues.Count -eq 0) { [void]$md.Add('- 无') }
foreach ($iss in ($script:issues | Select-Object -First 80)) {
    [void]$md.Add('- [' + $iss.Level + '] ' + $iss.Scope + '：' + $iss.Message)
}
if ($script:issues.Count -gt 80) { [void]$md.Add('- ... 另有 ' + ($script:issues.Count - 80) + ' 条') }
[void]$md.Add('')
[void]$md.Add('## 词库诊断')
[void]$md.Add('')
[void]$md.Add(('- 空白行 ' + $blankLines + '；首尾空格行 ' + $paddedLines + '；文件内重复 ' + $dupInner + '（' + $dupFiles + ' 个文件）'))
$emptyLibs = @($script:libEmpty.Keys | Sort-Object { -[int]$script:libEmpty[$_] })
$emptyTotal = 0
foreach ($k in $script:libEmpty.Keys) { $emptyTotal += [int]$script:libEmpty[$k] }
[void]$md.Add(('- 空词条（空行，会被当作合法词条抽取）：' + $emptyTotal + ' 条，分布在 ' + $emptyLibs.Count + ' 个词库'))
if ($emptyLibs.Count -gt 0) { [void]$md.Add(('- 空词条最多：' + (($emptyLibs | Select-Object -First 12 | ForEach-Object { $_ + '(' + $script:libEmpty[$_] + ')' }) -join '、'))) }
$missingLibs = @($script:misses.Keys)
if ($missingLibs.Count -gt 0) { [void]$md.Add(('- 未命中词库：' + ($missingLibs -join '、'))) }
$unused = @($script:libBase.Keys | Where-Object { -not $script:usedLibs.ContainsKey($_) })
[void]$md.Add(('- 本次未使用词库 ' + $unused.Count + ' 个'))
if ($Style -ne 'none') {
    $variant = @{}
    if ($script:libStyle.ContainsKey($Style)) { $variant = $script:libStyle[$Style] }
    $noVariant = @($script:usedLibs.Keys | Where-Object { -not $variant.ContainsKey($_) })
    [void]$md.Add(('- 风格层：' + $Style + ' 变体 ' + $variant.Count + ' 个；被引用但无变体 ' + $noVariant.Count + ' 个（回退基础词库）'))
    if ($noVariant.Count -gt 0) {
        $gapTop = @($noVariant | Sort-Object)
        $gapShow = @($gapTop | Select-Object -First 30)
        $gapLine = '- 待补变体的词库：' + ($gapShow -join '、')
        if ($gapTop.Count -gt $gapShow.Count) { $gapLine = $gapLine + ' …（共 ' + $gapTop.Count + ' 个）' }
        [void]$md.Add($gapLine)
    }
}
[void]$md.Add('')
[IO.File]::WriteAllText($mdPath, ($md -join [string][char]10), (New-Object Text.UTF8Encoding($true)))

$summary = [pscustomobject]@{
    profile = $Profile; style = $Style; count = $Count; sample = $Sample; seed = $Seed
    productMode = $script:productMode; choices = $script:choice; resolutions = $script:resolutionCounts
    generators = $targets.Count; names = $totalNames; empty = $totalEmpty
    errors = $errTotal; warnings = $warnTotal; static_errors = $staticErr; static_warnings = $staticWarn
    missing_libs = $missingLibs
    stats = $stats
    issues = $script:issues
    violations = @($script:violations | Select-Object -First 2000)
}
[IO.File]::WriteAllText($jsonPath, ($summary | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($true)))

$csv = New-Object 'System.Collections.Generic.List[string]'
[void]$csv.Add('generator,index,name,flag')
foreach ($smp in $samples) {
    $n = $smp.Name.Replace(',', '，')
    [void]$csv.Add(($smp.Generator + ',' + $smp.Index + ',' + $n + ',' + $smp.Flag))
}
[IO.File]::WriteAllText($csvPath, ($csv -join [string][char]10), (New-Object Text.UTF8Encoding($true)))

$verdict = 'PASS'
if ($errTotal -gt 0 -or $staticErr -gt 0 -or $totalEmpty -gt 0) { $verdict = 'FAIL' }
Write-Output ('[name-quality] ' + $verdict + ' profile=' + $Profile + ' style=' + $Style + ' generators=' + $targets.Count + ' names=' + $totalNames + ' empty=' + $totalEmpty + ' errors=' + $errTotal + ' warnings=' + $warnTotal + ' static=' + $staticErr + '/' + $staticWarn)
Write-Output ('[name-quality] report: ' + $mdPath)
Write-Output ('[name-quality] json:   ' + $jsonPath)
if ($verdict -eq 'FAIL') { exit 1 }
exit 0
