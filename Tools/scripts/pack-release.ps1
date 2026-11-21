#requires -Version 5.1
<#
  打包分发版：把开发目录里的「可分发内容」按白名单收进干净目录，压 zip 并生成 sha256 清单。

  命名：包内目录 <短名><版本>；版本默认取模组根 mod.json 的 version，短名默认「宗法制」。
  交付 zip：<游戏版本>+<短名><模组版本>.zip，如 0.51+宗法制2.2.1.zip。不带英文名、不加括号——
  本模组只面向中文用户，英文名仅用于开发目录（Mods\ChineseName）。
  输出：E:\Game\输出mod\<短名><版本>-workshop-<时间戳>\
      ├─ <短名><版本>\                     ← 可直接解压进 Mods\ 的模组目录
      ├─ 0.51+<短名><版本>.zip              ← 交付包
      ├─ files.sha256.json                 ← 每个文件的字节数与 sha256，验收用
      └─ 发布说明.txt                      ← 仅当 -NotesFile 提供时

  硬性约束：
    * 输出绝不能放进 Mods\：NML 递归扫描每个 mod.json，同 GUID 只留一份，
      会静默加载另一份源码（AGENTS 陷阱 D46）。默认输出 E:\Game\输出mod 在 Mods\ 之外；
      -OutDir 显式覆盖同样受拒（拷贝前解析绝对路径并断言）。
    * 白名单收内容，不靠黑名单排除：Tools\、docs\、scripts\、_probe\、_tmp\、
      .git\、AGENTS.md 一律不进包；bin\obj 即使漏进白名单目录也会被拒收。
    * 唯一例外：反馈收集器\Feedback.cmd 与 collect-feedback.ps1 随包分发，
      供测试者一键生成反馈包；它们不是 .cs，不参与 NML 编译。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools\scripts\pack-release.ps1
    powershell ... -NotesFile "更新说明.txt"         # 附发布说明（可绝对路径）
    powershell ... -WithChecks                       # 打包前先跑 run-checks（全绿才继续）

  打包前先跑 Tools\scripts\run-checks.ps1 是惯例；-WithChecks 让脚本替你跑。
#>
[CmdletBinding()]
param(
    # 默认取模组根 mod.json 的 version；也可显式覆盖
    [string]$Version = "",
    # 短名：交付名与包内目录共用，与 mod.json 的 name 一致。包内目录 <短名><版本>，交付名 <游戏版本>+<短名><版本>。
    [string]$ShortName = "宗法制",
    # 交付名的外部约定：游戏版本号。模组版本号与中文名都取 mod.json。
    # 英文名只用于开发目录（Mods\ChineseName），不进交付包名。
    [string]$GameVersion = "0.51",
    [string]$NotesFile = "",
    # 输出根目录。绝不能放进 Mods\：NML 递归扫描每个 mod.json，同 GUID 只留一份，
    # 会静默加载另一份源码（AGENTS 陷阱 D46）。默认在游戏目录之外，安全。
    [string]$OutDir = "E:\Game\输出mod",
    [switch]$WithChecks,
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'

$ModRoot  = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$GameRoot = (Resolve-Path (Join-Path $ModRoot '..\..')).Path

# 本文件含中文：PS 5.1 无 BOM 会按 ANSI 解析（本机 ACP=936），必须保持 UTF-8 带 BOM。
# -OutDir 可覆盖，但不能把同 GUID 的第二份源码放进 Mods\（D46）。
$outFull  = [IO.Path]::GetFullPath($OutDir)
$modsFull = [IO.Path]::GetFullPath((Join-Path $GameRoot 'Mods')).TrimEnd([char[]]@('\', '/'))
if ($outFull -eq $modsFull -or
    $outFull.StartsWith($modsFull + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "输出目录不能落在 Mods\ 内（D46）：$outFull"
}
$ReleaseRoot = $outFull

# 开头已拒绝「输出目录已存在」，走到这里时 ReleaseDir 必是本次新建，失败时可安全删除。
function Remove-ReleaseDirOnFailure {
    if (Test-Path -LiteralPath $ReleaseDir) {
        Remove-Item -LiteralPath $ReleaseDir -Recurse -Force
    }
}

# mod.json 是无 BOM 的 UTF-8：PS5.1 默认按 ANSI 读会碎掉中文，必须显式 -Encoding UTF8
$modMeta = Get-Content -LiteralPath (Join-Path $ModRoot 'mod.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $Version) { $Version = $modMeta.version }
if (-not $Version) { throw 'mod.json 里没有 version 字段，也未传 -Version' }

$PackageName  = "$ShortName$Version"
# 交付名：<游戏版本>+<短名><模组版本>，如 0.51+宗法制2.2.1。版本取 mod.json。
$DeliveryName = "${GameVersion}+${ShortName}${Version}"
$Stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$ReleaseDir = Join-Path $ReleaseRoot "$PackageName-workshop-$Stamp"
$StageDir   = Join-Path $ReleaseDir $PackageName

Write-Host "== 打包分发版：$PackageName =="
Write-Host "  模组根：$ModRoot"
Write-Host "  输出　：$ReleaseDir"

if ($WithChecks) {
    Write-Host ''
    Write-Host '-- 前置校验 run-checks --'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'run-checks.ps1')
    if ($LASTEXITCODE -ne 0) { throw "run-checks 未通过（exit $LASTEXITCODE），不打包" }
}

# ── 白名单 ────────────────────────────────────────────────────────────
# 文件：必须存在的在 $requiredFiles 里校验；可选的存在才收。
# 目录：整个拷入，但拷完后全树扫 bin/obj 与可疑文件，见尾部验收。
$copyFiles = @('mod.json', 'icon.png', 'default_config.json', 'LICENSE', '模组简介.txt')
# GameResources：NML 只按这个目录名找资源（NeoModLoader constants/Paths.cs ModResourceFolderName），
# 漏了它特质图标在玩家机上全部 Resources.Load 失败，而本地只报一条 warning。
$copyDirs  = @('Code', 'Locales', 'name_generators', 'word_libraries', 'naming', 'AssetBundles', 'GameResources', '介绍')
$requiredFiles = @('mod.json', 'icon.png', 'naming/style_catalog.json', '模组简介.txt')
$requiredDirs  = @('Code', 'Locales', 'name_generators', 'word_libraries', 'GameResources', '介绍')

if (Test-Path -LiteralPath $ReleaseDir) {
    throw "输出目录已存在（换时间戳或手动清理）：$ReleaseDir"
}
[void](New-Item -ItemType Directory -Path $StageDir -Force)

foreach ($name in $copyFiles) {
    $src = Join-Path $ModRoot $name
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $StageDir }
}
foreach ($name in $copyDirs) {
    $src = Join-Path $ModRoot $name
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $StageDir -Recurse }
}

# 反馈收集器：随包分发的唯一脚本，测试者双击即可生成反馈包。
$feedbackDir = Join-Path $StageDir '反馈收集器'
[void](New-Item -ItemType Directory -Path $feedbackDir -Force)
foreach ($name in @('Feedback.cmd', 'collect-feedback.ps1')) {
    $src = Join-Path $PSScriptRoot $name
    if (-not (Test-Path -LiteralPath $src)) {
        Remove-ReleaseDirOnFailure
        throw "缺少反馈收集器文件：$name"
    }
    Copy-Item -LiteralPath $src -Destination $feedbackDir
}

$feedbackReadme = @(
    '反馈收集器',
    '',
    '1. 双击 Feedback.cmd',
    '2. 等几秒，桌面会出现一个 zip，并自动打开文件夹',
    '3. 把 zip 直接拖进内测群，不用填表、不用截图、不用选存档',
    '',
    '游戏打不开/崩溃也能用：这个工具不需要游戏运行。'
) -join [Environment]::NewLine
[IO.File]::WriteAllText((Join-Path $feedbackDir '使用说明.txt'), $feedbackReadme, (New-Object Text.UTF8Encoding($true)))

# mod.json 版本号与包名对齐（只改暂存副本，不动仓库）
$stagedModJson = Join-Path $StageDir 'mod.json'
$mod = Get-Content -LiteralPath $stagedModJson -Raw -Encoding UTF8 | ConvertFrom-Json
$oldVersion = $mod.version
if ($oldVersion -ne $Version) {
    $mod.version = $Version
    # 无 BOM 写回，保持 mod.json 原有编码形态（NML/Newtonsoft 两种都认，无 BOM 更稳）
    [IO.File]::WriteAllText($stagedModJson, ($mod | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
    Write-Host ("  mod.json 版本：{0} → {1}（仅暂存副本）" -f $oldVersion, $Version)
    Write-Host "  警告：显式 -Version 只改暂存副本，仓库 mod.json 仍为 $oldVersion；发版前同步版本号" -ForegroundColor Yellow
}

# 发布说明（可选）
if ($NotesFile) {
    $notesPath = $NotesFile
    if (-not [IO.Path]::IsPathRooted($notesPath)) { $notesPath = Join-Path $ModRoot $notesPath }
    $notes = Resolve-Path -LiteralPath $notesPath -ErrorAction SilentlyContinue
    if (-not $notes) {
        Remove-ReleaseDirOnFailure
        throw "找不到发布说明：$NotesFile"
    }
    Copy-Item -LiteralPath $notes.Path -Destination (Join-Path $ReleaseDir '发布说明.txt')
}

# ── 验收：进包内容必须干净 ────────────────────────────────────────────
Write-Host ''
Write-Host '-- 验收 --'
$failures = New-Object System.Collections.ArrayList

foreach ($name in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $StageDir $name))) {
        [void]$failures.Add("缺少必需文件：$name")
    }
}
foreach ($name in $requiredDirs) {
    if (-not (Test-Path -LiteralPath (Join-Path $StageDir $name))) {
        [void]$failures.Add("缺少必需目录：$name")
    }
}
foreach ($name in @('Feedback.cmd', 'collect-feedback.ps1', '使用说明.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $feedbackDir $name))) {
        [void]$failures.Add("缺少反馈收集器：$name")
    }
}

$allFiles = @(Get-ChildItem -LiteralPath $StageDir -Recurse -File)
foreach ($file in $allFiles) {
    $rel = $file.FullName.Substring($StageDir.Length).TrimStart('\')
    $segments = $rel -split '\\'
    if ($segments -contains 'bin' -or $segments -contains 'obj') {
        [void]$failures.Add("构建产物进了包：$rel")
    }
    if ($file.Extension -in @('.pdb', '.user', '.suo', '.swp', '.bak')) {
        [void]$failures.Add("临时产物进了包：$rel")
    }
}

$csCount = @($allFiles | Where-Object { $_.Extension -eq '.cs' }).Count
if ($csCount -eq 0) { [void]$failures.Add('包里没有任何 .cs（Code 目录可能没拷进来）') }

# 特质图标以 check-trait-icons.ps1 为唯一判定源；默认打包不跑全量 run-checks，这里单独守一次。
# 用独立进程调用，避免被调用脚本里的 exit 影响打包宿主。
$iconGate = Join-Path $PSScriptRoot 'check-trait-icons.ps1'
if (Test-Path -LiteralPath $iconGate) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $iconGate
    if ($LASTEXITCODE -ne 0) { [void]$failures.Add('特质图标门未通过（check-trait-icons.ps1）') }
}

# 字体 bundle 可选（缺了代码会回退系统字体/游戏字体），但一旦带上就必须带 OFL 许可全文。
$fontBundle = Join-Path $StageDir 'AssetBundles\fonts'
if (Test-Path -LiteralPath $fontBundle) {
    if ((Get-Item -LiteralPath $fontBundle).PSIsContainer) {
        [void]$failures.Add('AssetBundles\fonts 是目录，bundle 应拷成单个文件')
    }
    foreach ($lic in @('SourceHanSerif-OFL.txt', 'LXGWWenKai-OFL.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $StageDir ('AssetBundles\LICENSES\' + $lic)))) {
            [void]$failures.Add("字体 bundle 随包但缺少许可：AssetBundles\LICENSES\$lic")
        }
    }
}

# 包内只允许一个 mod.json（NML 按 GUID 识别模组，多份会串）
$modJsonCount = @($allFiles | Where-Object { $_.Name -eq 'mod.json' }).Count
if ($modJsonCount -ne 1) { [void]$failures.Add("mod.json 出现 $modJsonCount 次（应为 1）") }

if ($failures.Count -gt 0) {
    Write-Host '  验收未通过：'
    foreach ($f in $failures) { Write-Host ('    ' + $f) }
    Remove-ReleaseDirOnFailure
    throw ("打包验收失败，{0} 项（已清理本次输出目录）" -f $failures.Count)
}

# ── sha256 清单 ───────────────────────────────────────────────────────
$manifest = foreach ($file in ($allFiles | Sort-Object { $_.FullName })) {
    $rel = $file.FullName.Substring($StageDir.Length).TrimStart('\') -replace '\\', '/'
    [ordered]@{
        path   = $rel
        bytes  = $file.Length
        sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLower()
    }
}
$manifestPath = Join-Path $ReleaseDir 'files.sha256.json'
# PS 5.1 的 Set-Content -Encoding UTF8 会写 BOM，PS 7 不会；固定无 BOM，保证清单可被严格 UTF-8 解析器读取。
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))

# ── zip ───────────────────────────────────────────────────────────────
$totalBytes = ($allFiles | Measure-Object Length -Sum).Sum
Write-Host ("  文件 {0} 个，共 {1:N1} MB，.cs {2} 个" -f $allFiles.Count, ($totalBytes / 1MB), $csCount)
Write-Host ("  验收 OK，sha256 清单：files.sha256.json（{0} 条）" -f $manifest.Count)

if (-not $NoZip) {
    $zipPath = Join-Path $ReleaseDir "$DeliveryName.zip"
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Compress-Archive -Path $StageDir -DestinationPath $zipPath
    $zipSize = (Get-Item -LiteralPath $zipPath).Length
    Write-Host ("  zip：{0}（{1:N1} MB）" -f $zipPath, ($zipSize / 1MB))
}

Write-Host ''
Write-Host "== 完成：$ReleaseDir =="
Write-Host "  交付包：$DeliveryName.zip"
Write-Host '提示：解压 zip 到 Mods\ 即安装；目录名任意，模组按 mod.json 的 GUID 识别。'
