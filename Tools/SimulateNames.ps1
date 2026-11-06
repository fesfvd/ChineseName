# ============================================================
# 名称模拟生成器（常驻审计工具 v4）
# -Count 表示“每个生成器”的总样本预算（默认 500），
# 每个生成器的模板按 JSON weight 分配预算，模板未声明 weight 时均分。
# 例：human_name 有 6 个模板，合计约 500 条，而不是每个模板 500 条。
# 用法：& .\Tools\SimulateNames.ps1 -Domain 人物 -Count 500 -Sample 20
# 过滤：-Generator 'civ_cat_name,human_name' 只跑列出的生成器
#       -TemplateMatch '天干地支'            只跑 format 含该子串的模板
# ============================================================
param(
    [ValidateSet('all','人物','亚种','城市','王国','家族','军队联盟','宗教','战争','格言','文化语言','书籍','装备','剧情','野生王国','飞升')]
    [string]$Domain = 'all',
    [ValidateRange(1, 100000)]
    [int]$Count = 500,
    [ValidateRange(1, 200)]
    [int]$Sample = 20,
    [string]$OutDir = 'Tools\audit',
    [string]$Generator = '',
    [string]$TemplateMatch = '',
    [string]$GenDir = 'default'
)
$ErrorActionPreference = 'Stop'

# 脚本固定在 Mod\Tools 下；不依赖调用时的当前目录。
$root = Split-Path -Parent $PSScriptRoot
$genRoot = Join-Path $root ('name_generators\' + $GenDir)
$libRoot = Join-Path $root 'word_libraries\default'
$outPath = Join-Path $root $OutDir
New-Item -ItemType Directory -Path $outPath -Force | Out-Null

# ---- 词库加载：同 basename 合并，行为与 Mod 的 WordLibraryManager 一致 ----
$libs = @{}
Get-ChildItem $libRoot -Filter '*.txt' -File -Recurse | ForEach-Object {
    $id = [IO.Path]::GetFileNameWithoutExtension($_.Name)
    if (-not $libs.ContainsKey($id)) {
        $libs[$id] = New-Object 'System.Collections.Generic.List[string]'
    }
    Get-Content -Encoding UTF8 $_.FullName | ForEach-Object {
        $word = $_.Trim()
        if (-not [string]::IsNullOrWhiteSpace($word)) { [void]$libs[$id].Add($word) }
    }
}
# ---- 过滤：-Generator 逗号分隔的生成器 id 集合（空=全部） ----
$onlyIds = @()
if ($Generator) { $onlyIds = @($Generator -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }

$script:rng = New-Object System.Random
function Get-Rand($list) {
    if ($null -eq $list -or $list.Count -eq 0) { return '' }
    return $list[$script:rng.Next($list.Count)]
}
function first_char($s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    return $s[0].ToString()
}

# ---- 模板实际引用哪些 $上下文字段$ ----
function Get-TemplateParams([string]$Format) {
    $needed = @{}
    $start = 0
    while ($true) {
        $i = $Format.IndexOf('$', $start)
        if ($i -lt 0) { break }
        $j = $Format.IndexOf('$', $i + 1)
        if ($j -lt 0) { break }
        $needed[$Format.Substring($i + 1, $j - $i - 1)] = $true
        $start = $j + 1
    }
    return $needed
}

# ---- 近似真实游戏上下文；按模板所需字段惰性构造 ----
# Required 为空时生成完整上下文，仅用于报告中的“参数”展示。
function Get-Context($id, [hashtable]$Required = @{}) {
    $all = ($Required.Count -eq 0)
    $p = @{ 'id' = $id }
    $race = 'human'
    if ($id -match 'elf') { $race = 'elf' }
    elseif ($id -match 'orc') { $race = 'orc' }
    elseif ($id -match 'dwarf') { $race = 'dwarf' }

    if ($all -or $Required.ContainsKey('race')) { $p['race'] = $race }
    if ($all -or $Required.ContainsKey('locale')) {
        if ($race -eq 'elf') { $p['locale'] = Get-Rand $libs['精灵亚种'] }
        elseif ($race -eq 'orc') { $p['locale'] = Get-Rand $libs['兽人亚种'] }
        elseif ($race -eq 'dwarf') { $p['locale'] = Get-Rand $libs['矮人亚种'] }
        elseif ($id -match 'civ_') {
            # 非四族智慧生物：species_id 对应物种本地名（猫人/狗人/狼人…），模拟时按 id 关键词映射
            $speciesMap = @{
                'cat'='猫人'; 'dog'='狗人'; 'chicken'='鸡人'; 'rabbit'='兔人'; 'monkey'='猴人';
                'fox'='狐人'; 'sheep'='羊人'; 'cow'='牛人'; 'wolf'='狼人'; 'bear'='熊人';
                'crocodile'='鳄人'; 'snake'='蛇人'; 'alien'='外星人'; 'bee'='蜜蜂人'; 'beetle'='甲虫人';
                'armadillo'='犰狳人'; 'rhino'='犀牛人'; 'buffalo'='水牛人'; 'hyena'='鬣狗人'; 'rat'='鼠人';
                'alpaca'='羊驼人'; 'capybara'='水豚人'; 'goat'='山羊人'; 'scorpion'='蝎人'; 'crab'='蟹人';
                'penguin'='企鹅人'; 'turtle'='龟人'; 'frog'='蛙人'; 'piranha'='食人鱼人';
                'necromancer'='死灵法师'; 'druid'='德鲁伊'; 'evil_mage'='邪恶法师'; 'white_mage'='白法师';
                'demon'='恶魔'; 'crystal_golem'='水晶魔像'; 'bandit'='强盗'; 'cold_one'='寒冰恶魔';
                'angle'='天使'; 'snowman'='雪人'; 'liliar'='莉莉安'; 'greg'='格雷格';
                'garlic_man'='大蒜人'; 'lemon_man'='柠檬人'; 'acid_gentleman'='酸液绅士'; 'candy_man'='糖果人'
            }
            $found=''; foreach($k in $speciesMap.Keys){ if($id -match $k){ $found=$speciesMap[$k]; break } }
            if($found){ $p['locale']=$found } else { $p['locale']=Get-Rand $libs['通用名字'] }
        }
        elseif ($id -match 'nonhuman|default_species') {
            # 非四族智慧生物兜底：species_id 对应物种本地名，直接硬编码列表随机取
            $speciesNames = @('猫人','狗人','兔人','猴人','狐人','羊人','牛人','狼人','熊人','鳄人','蛇人','鸡人','龟人','蛙人','蟹人','鼠人','蝎人','企鹅人','食人鱼人','蜜蜂人','甲虫人','犰狳人','犀牛人','水牛人','鬣狗人','羊驼人','水豚人','山羊人','大蒜人','柠檬人','酸液绅士','糖果人','外星人','天使','雪人','恶魔','寒冰恶魔','水晶魔像','强盗','死灵法师','德鲁伊','邪恶法师','白法师','浣熊','海豹','鸵鸟','南瓜怪','昆虫','活屋','疫医','独角兽')
            $p['locale'] = Get-Rand $speciesNames
        }
        else { $p['locale'] = Get-Rand $libs['人类亚种'] }
    }
    if ($all -or $Required.ContainsKey('type')) {
        $p['type'] = 'sword'
        if ($id -match 'bow') { $p['type'] = 'bow' }
        if ($id -match 'axe') { $p['type'] = 'axe' }
        if ($id -match 'hammer') { $p['type'] = 'hammer' }
        if ($id -match 'spear') { $p['type'] = 'spear' }
        if ($id -match 'staff') { $p['type'] = 'staff' }
        if ($id -match 'armor') { $p['type'] = 'armor' }
        if ($id -match 'boots') { $p['type'] = 'boots' }
        if ($id -match 'helmet') { $p['type'] = 'helmet' }
        if ($id -match 'ring') { $p['type'] = 'ring' }
        if ($id -match 'amulet') { $p['type'] = 'amulet' }
    }
    if ($all -or $Required.ContainsKey('material')) {
        # 材质取英文 key（如 iron），这样 <$material$武器前缀> 才能拼出 iron武器前缀 等真实词库
        $matKeys = @('wood','stone','bone','copper','bronze','iron','steel','silver','mythril','adamantine','leather')
        $p['material'] = Get-Rand $matKeys
    }
    if ($all -or $Required.ContainsKey('city')) { $p['city'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('kingdom')) {
        if ($race -eq 'elf') { $p['kingdom'] = Get-Rand $libs['精灵国名'] }
        elseif ($race -eq 'orc') { $p['kingdom'] = Get-Rand $libs['兽人国名'] }
        elseif ($race -eq 'dwarf') { $p['kingdom'] = Get-Rand $libs['矮人国名'] }
        else { $p['kingdom'] = Get-Rand $libs['东方国家'] }
    }
    if ($all -or $Required.ContainsKey('culture')) { $p['culture'] = Get-Rand $libs['人类文化'] }
    if ($all -or $Required.ContainsKey('king')) { $p['king'] = Get-Rand $libs['主角名'] }
    if ($all -or $Required.ContainsKey('founder')) { $p['founder'] = Get-Rand $libs['主角名'] }
    if ($all -or $Required.ContainsKey('founder_home')) { $p['founder_home'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('author')) {
        if ($race -eq 'elf') { $p['author'] = Get-Rand $libs['精灵名字'] }
        elseif ($race -eq 'orc') { $p['author'] = Get-Rand $libs['兽人名字'] }
        elseif ($race -eq 'dwarf') { $p['author'] = Get-Rand $libs['矮人名字'] }
        else { $p['author'] = Get-Rand $libs['主角名'] }
    }
    if ($all -or $Required.ContainsKey('author_kingdom')) { $p['author_kingdom'] = Get-Rand $libs['东方国家'] }
    if ($all -or $Required.ContainsKey('author_city')) { $p['author_city'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('attacker')) { $p['attacker'] = Get-Rand $libs['东方国家'] }
    if ($all -or $Required.ContainsKey('defender')) { $p['defender'] = Get-Rand $libs['兽人国名'] }
    if ($all -or $Required.ContainsKey('attacker_short')) {
        if (-not $p.ContainsKey('attacker')) { $p['attacker'] = Get-Rand $libs['东方国家'] }
        $p['attacker_short'] = (first_char ([string]$p['attacker']))
    }
    if ($all -or $Required.ContainsKey('defender_short')) {
        if (-not $p.ContainsKey('defender')) { $p['defender'] = Get-Rand $libs['兽人国名'] }
        $p['defender_short'] = (first_char ([string]$p['defender']))
    }
    if ($all -or $Required.ContainsKey('defender_capital')) { $p['defender_capital'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('defender_leader')) { $p['defender_leader'] = Get-Rand $libs['主角名'] }
    if (-not $p.ContainsKey('k1') -and ($all -or $Required.ContainsKey('k1_short') -or $Required.ContainsKey('k1_capital'))) { $p['k1'] = Get-Rand $libs['东方国家'] }
    if (-not $p.ContainsKey('k2') -and ($all -or $Required.ContainsKey('k2_short') -or $Required.ContainsKey('k2_capital'))) { $p['k2'] = Get-Rand $libs['兽人国名'] }
    if ($all -or $Required.ContainsKey('k1_short')) { $p['k1_short'] = (first_char ([string]$p['k1'])) }
    if ($all -or $Required.ContainsKey('k2_short')) { $p['k2_short'] = (first_char ([string]$p['k2'])) }
    if ($all -or $Required.ContainsKey('k1_capital')) { $p['k1_capital'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('k2_capital')) { $p['k2_capital'] = Get-Rand $libs['真实城名'] }
    if ($all -or $Required.ContainsKey('plot')) { $p['plot'] = Get-Rand $libs['剧情根词'] }
    if ($all -or $Required.ContainsKey('enemy_king')) { $p['enemy_king'] = Get-Rand $libs['主角名'] }
    if ($all -or $Required.ContainsKey('enemy_kingdom')) { $p['enemy_kingdom'] = Get-Rand $libs['兽人国名'] }
    if ($all -or $Required.ContainsKey('enemy_king_short')) {
        $ek = ''
        if (-not $p.ContainsKey('enemy_king')) { $p['enemy_king'] = Get-Rand $libs['主角名'] }
        $ek = [string]$p['enemy_king']
        $p['enemy_king_short'] = if ($ek.Length -gt 0) { $ek[0].ToString() } else { '' }
    }
    if ($all -or $Required.ContainsKey('天干地支纪年')) { $p['天干地支纪年'] = Get-Rand $libs['天干地支'] }

    if ($all -or $Required.ContainsKey('founder_family_name') -or $Required.ContainsKey('family_name')) {
        if ($race -eq 'elf') { $family = Get-Rand $libs['精灵姓氏'] }
        elseif ($race -eq 'orc') { $family = Get-Rand $libs['兽人姓氏'] }
        elseif ($race -eq 'dwarf') { $family = Get-Rand $libs['矮人姓氏'] }
        else { $family = Get-Rand $libs['百家姓'] }
        if ($all -or $Required.ContainsKey('founder_family_name')) { $p['founder_family_name'] = $family }
        if ($all -or $Required.ContainsKey('family_name')) { $p['family_name'] = $family }
    }
    if ($all -or $Required.ContainsKey('author_clan')) {
        if ($race -eq 'elf') { $p['author_clan'] = Get-Rand $libs['精灵姓氏'] }
        elseif ($race -eq 'orc') { $p['author_clan'] = Get-Rand $libs['兽人姓氏'] }
        elseif ($race -eq 'dwarf') { $p['author_clan'] = Get-Rand $libs['矮人姓氏'] }
        else { $p['author_clan'] = Get-Rand $libs['人类姓氏'] }
    }
    return $p
}

# ---- 模板解析：支持 #literal#、$param$、{lib}/{lib:tag}/<lib> ----
function Resolve-Template {
    param([string]$Format, [hashtable]$Params)
    $r = $Format
    while ($true) {
        $i = $r.IndexOf('$'); if ($i -lt 0) { break }
        $j = $r.IndexOf('$', $i + 1); if ($j -lt 0) { break }
        $key = $r.Substring($i + 1, $j - $i - 1)
        $value = if ($Params.ContainsKey($key)) { [string]$Params[$key] } else { '' }
        $r = $r.Substring(0, $i) + $value + $r.Substring($j + 1)
    }
    while ($true) {
        $i = $r.IndexOf('#'); if ($i -lt 0) { break }
        $j = $r.IndexOf('#', $i + 1); if ($j -lt 0) { break }
        $r = $r.Substring(0, $i) + $r.Substring($i + 1, $j - $i - 1) + $r.Substring($j + 1)
    }
    while ($true) {
        $lt = $r.IndexOf('<'); $lb = $r.IndexOf('{')
        if ($lt -lt 0 -and $lb -lt 0) { break }
        if ($lt -ge 0 -and ($lb -lt 0 -or $lt -lt $lb)) { $i = $lt; $close = '>' }
        else { $i = $lb; $close = '}' }
        $j = $r.IndexOf($close, $i + 1); if ($j -lt 0) { break }
        $expr = $r.Substring($i + 1, $j - $i - 1)
        $tag = ''; $ci = $expr.IndexOf(':')
        if ($ci -ge 0) { $tag = $expr.Substring($ci + 1); $expr = $expr.Substring(0, $ci) }
        $expr = $expr.Trim(); $word = ''
        if ($libs.ContainsKey($expr)) {
            $word = Get-Rand $libs[$expr]
            if ($tag) { $Params[$tag] = $word }
        }
        $r = $r.Substring(0, $i) + $word + $r.Substring($j + 1)
    }
    return $r.Trim()
}

# ---- 按模板权重分配生成器总预算；最大余数法保证总数恰为 Count ----
function Get-Allocations($Templates, [int]$Total) {
    $weights = New-Object 'System.Collections.Generic.List[double]'
    $sum = 0.0
    foreach ($t in $Templates) {
        $w = 1.0
        if ($null -ne $t.psbase -and $null -ne $t.weight -and [double]$t.weight -gt 0) { $w = [double]$t.weight }
        [void]$weights.Add($w); $sum += $w
    }
    $alloc = New-Object 'int[]' $Templates.Count
    $frac = New-Object 'double[]' $Templates.Count
    $used = 0
    for ($i = 0; $i -lt $Templates.Count; $i++) {
        $exact = $Total * $weights[$i] / $sum
        $alloc[$i] = [math]::Floor($exact)
        $frac[$i] = $exact - $alloc[$i]
        $used += $alloc[$i]
    }
    for ($left = $Total - $used; $left -gt 0; $left--) {
        $best = 0
        for ($i = 1; $i -lt $frac.Length; $i++) { if ($frac[$i] -gt $frac[$best]) { $best = $i } }
        $alloc[$best]++; $frac[$best] = -1
    }
    return ,$alloc
}

# ---- 板块映射 ----
$domainMap = @{
    '人物'     = @('creatures.json','other_creatures.json')
    '亚种'     = @('subspecies.json')
    '城市'     = @('cities.json')
    '王国'     = @('kingdoms.json')
    '家族'     = @('clans.json','families.json')
    '军队联盟' = @('armies.json','alliances.json')
    '宗教'     = @('religions.json')
    '战争'     = @('wars.json')
    '格言'     = @('mottos.json')
    '文化语言' = @('cultures.json','languages.json')
    '书籍'     = @('books.json')
    '装备'     = @('weapons.json','armor_and_accessory.json')
    '剧情'     = @('plots.json')
    '野生王国' = @('wild_kingdoms.json')
    '飞升'     = @('evolution.json')
    'all'      = $null
}
$files = @()
if ($Domain -eq 'all') { $files = @(Get-ChildItem $genRoot -Filter '*.json' -File | ForEach-Object { $_.FullName }) }
else { foreach ($f in $domainMap[$Domain]) { $files += (Join-Path $genRoot $f) } }

# ---- 生成轻量 Markdown；只陈列结果，不对质量自动下结论 ----
$md = New-Object 'System.Collections.Generic.List[string]'
[void]$md.Add('# ' + $Domain + ' 名称审计报告')
[void]$md.Add('')
[void]$md.Add(('> 每个生成器总计生成约 ' + $Count + ' 条；其模板按 JSON weight 分配。抽样显示每个模板前 ' + $Sample + ' 个不同结果。'))
[void]$md.Add('')
foreach ($f in $files) {
    $raw = Get-Content -Raw -Encoding UTF8 $f | ConvertFrom-Json
    if ($raw -isnot [array]) { $raw = @($raw) }
    foreach ($a in $raw) {
        if ($onlyIds.Count -gt 0 -and $onlyIds -notcontains $a.id) { continue }
        $tpls = @($a.templates | Where-Object { $_ -and $_.format })
        if ($TemplateMatch) {
            $tpls = @($tpls | Where-Object { $_.format -like ('*' + $TemplateMatch + '*') })
        }
        if ($tpls.Count -eq 0) { continue }
        $alloc = Get-Allocations $tpls $Count
        [void]$md.Add('## ' + $a.id)
        [void]$md.Add('')
        [void]$md.Add(('> 本生成器总预算：' + $Count + '；模板数：' + $tpls.Count))
        [void]$md.Add('')
        for ($ti = 0; $ti -lt $tpls.Count; $ti++) {
            $t = $tpls[$ti]; $quota = $alloc[$ti]
            $needed = Get-TemplateParams ([string]$t.format)
            $seen = New-Object 'System.Collections.Generic.HashSet[string]'
            $samples = New-Object 'System.Collections.Generic.List[string]'
            $generated = 0; $empty = 0
            for ($i = 0; $i -lt $quota; $i++) {
                $params = Get-Context $a.id $needed
                $name = Resolve-Template ([string]$t.format) $params
                if ($name) {
                    $generated++
                    if ($seen.Add($name) -and $samples.Count -lt $Sample) { [void]$samples.Add($name) }
                } else { $empty++ }
            }
            $show = Get-Context $a.id
            $repeatRate = if ($generated -gt 0) { [math]::Round(1 - ($seen.Count / $generated), 3) } else { 0 }
            $weight = if ($null -ne $t.weight) { $t.weight } else { 1 }
            [void]$md.Add(('### 模板：' + $t.format))
            [void]$md.Add('')
            [void]$md.Add(('> 权重 ' + $weight + ' / 分配 ' + $quota + ' / 生成 ' + $generated + ' / 去重 ' + $seen.Count + ' / 重复率 ' + $repeatRate + ' / 空 ' + $empty))
            [void]$md.Add('')
            $keys = @('race','locale','type','material','kingdom','city','culture','founder','founder_family_name','author','attacker','defender')
            $ctx = New-Object 'System.Collections.Generic.List[string]'
            foreach ($k in $keys) { if ($show.ContainsKey($k) -and $show[$k]) { [void]$ctx.Add(($k + '=' + $show[$k])) } }
            [void]$md.Add(('参数：' + ($ctx -join '，')))
            [void]$md.Add('')
            if ($samples.Count -gt 0) { [void]$md.Add(('- ' + ($samples -join "
- "))) }
            else { [void]$md.Add('- （无有效结果）') }
            [void]$md.Add('')
        }
    }
}
$outFile = Join-Path $outPath ($Domain + '.md')
[IO.File]::WriteAllLines($outFile, [string[]]$md, (New-Object Text.UTF8Encoding($true)))
[pscustomobject]@{ OutFile = $outFile; Lines = $md.Count; Domain = $Domain; PerGeneratorCount = $Count } | ConvertTo-Json
