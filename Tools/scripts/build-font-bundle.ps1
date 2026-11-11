<#
.SYNOPSIS
  打字体 AssetBundle：思源宋体（正文）+ 霞鹜文楷（标题）→ <模组>/AssetBundles/fonts。

.DESCRIPTION
  一次性流程：建临时 Unity 工程 → 拷字体与构建脚本 → batchmode 打 bundle → 拷回模组。
  前提：本机已安装 Unity 2022.3.60f1（必须与游戏引擎版本一致）并完成过一次授权登录。

  为什么字体要打 bundle：2026-11-09 实测，Unity 2022.3.60f1 只认机器级安装的字体，
  运行期 AddFontResourceEx 注册的 TTF 会被静默回退；NML 又没有注册字体 API，唯一通道是
  模组 AssetBundles/ 目录。详见 Code/UI/Kit/UiFont.cs 的注释。

.PARAMETER UnityPath
  Unity.exe 路径，默认 E:\Unity\2022.3.60f1\Editor\Unity.exe

.PARAMETER BodyFont
  正文字体 TTF（思源宋体 Regular）

.PARAMETER TitleFont
  标题字体 TTF（霞鹜文楷 Medium）

.PARAMETER ProjectDir
  临时 Unity 工程目录，默认 E:\Game\_fontbundle\FontBundleProject（必须在 Mods\ 之外）
#>
param(
    [string]$UnityPath = 'E:\Unity\2022.3.60f1\Editor\Unity.exe',
    [string]$BodyFont = 'C:\Users\lz\AppData\Local\Microsoft\Windows\Fonts\SourceHanSerifSC-Regular.ttf',
    [string]$TitleFont = 'D:\IDMsz\zip\lxgw-wenkai-v1.530\lxgw-wenkai-v1.530\LXGWWenKai-Medium.ttf',
    [string]$ProjectDir = 'E:\Game\_fontbundle\FontBundleProject'
)

$ErrorActionPreference = 'Stop'
$modRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$template = Join-Path $modRoot 'Tools\font-bundle\BuildFontBundles.cs.txt'
$assetDir = Join-Path $modRoot 'AssetBundles'
$assetFile = Join-Path $assetDir 'fonts'
$logDir = Join-Path $ProjectDir 'Logs'

function Step([string]$Message) { Write-Host "[fontbundle] $Message" }

if (-not (Test-Path $UnityPath)) { throw "找不到 Unity.exe：$UnityPath" }
if (-not (Test-Path $BodyFont)) { throw "找不到正文字体：$BodyFont" }
if (-not (Test-Path $TitleFont)) { throw "找不到标题字体：$TitleFont" }
if (-not (Test-Path $template)) { throw "找不到构建脚本模板：$template" }

$ProjectDir = [IO.Path]::GetFullPath($ProjectDir)
$modsDir = [IO.Path]::GetFullPath((Split-Path -Parent $modRoot)).TrimEnd('\', '/')
if ($ProjectDir.Equals($modsDir, [StringComparison]::OrdinalIgnoreCase) -or $ProjectDir.StartsWith($modsDir + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Unity 工程不能放在游戏 Mods\ 下或模组目录里：NML 会把里面所有 .cs 当模组源码编译（$ProjectDir）"
}

if (-not (Test-Path (Join-Path $ProjectDir 'ProjectSettings'))) {
    Step "创建 Unity 工程：$ProjectDir"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ProjectDir) | Out-Null
    $createLog = Join-Path $ProjectDir 'create-project.log'
    $createArgs = @('-batchmode', '-quit', '-createProject', ('"' + $ProjectDir + '"'), '-logFile', ('"' + $createLog + '"'))
    $editor = Start-Process -FilePath $UnityPath -ArgumentList $createArgs -Wait -PassThru
    if ($editor.ExitCode -ne 0) { throw "Unity 建工程失败，退出码 $($editor.ExitCode)，日志：$createLog" }
}

$fontDir = Join-Path $ProjectDir 'Assets\Fonts'
$editorDir = Join-Path $ProjectDir 'Assets\Editor'
New-Item -ItemType Directory -Force -Path $fontDir, $editorDir, $logDir | Out-Null

Step '拷贝字体与构建脚本'
Copy-Item $BodyFont (Join-Path $fontDir 'SourceHanSerifSC-Regular.ttf') -Force
Copy-Item $TitleFont (Join-Path $fontDir 'LXGWWenKai-Medium.ttf') -Force
Copy-Item $template (Join-Path $editorDir 'BuildFontBundles.cs') -Force

$buildLog = Join-Path $logDir 'build-font-bundle.log'
Step 'batchmode 打 bundle'
$buildArgs = @('-batchmode', '-quit', '-projectPath', ('"' + $ProjectDir + '"'), '-executeMethod', 'BuildFontBundles.Build', '-logFile', ('"' + $buildLog + '"'))
$editor = Start-Process -FilePath $UnityPath -ArgumentList $buildArgs -Wait -PassThru
if ($editor.ExitCode -ne 0) { throw "打 bundle 失败，退出码 $($editor.ExitCode)，日志：$buildLog" }

$built = Join-Path $ProjectDir 'Output\chinese_name_fonts'
if (-not (Test-Path $built)) { throw "没有产出 $built，看日志：$buildLog" }

New-Item -ItemType Directory -Force -Path $assetDir | Out-Null
Copy-Item $built $assetFile -Force

# 字体许可随包分发（OFL 要求随字体附带许可全文）
$licenseDir = Join-Path $assetDir 'LICENSES'
New-Item -ItemType Directory -Force -Path $licenseDir | Out-Null
Copy-Item (Join-Path $modRoot 'Tools\font-bundle\LICENSES\*.txt') $licenseDir -Force

$size = [math]::Round((Get-Item $assetFile).Length / 1MB, 1)
Step "完成：$assetFile（$size MB）"
Step "下一步：进游戏看 Player.log 里有没有 [ChineseName] UiFont 的告警；标题应为楷体、正文为宋体。"
