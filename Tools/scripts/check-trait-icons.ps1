# Trait icon gate: every ICON_* path in Code/Constants/TraitIds.cs must have a PNG under
# GameResources/ (NML loads that folder by name; Resources.Load returns null when it is missing).
# A missing icon is only a Debug.LogWarning at runtime, so without this step a package can pass
# every other check and still ship 19 blank trait buttons.
#
# Keep this file ASCII-only: PowerShell 5.1 reads no-BOM scripts as ANSI.

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$idsPath = Join-Path $root 'Code\Constants\TraitIds.cs'
$resRoot = Join-Path $root 'GameResources'

if (-not (Test-Path -LiteralPath $idsPath)) {
    Write-Host ('trait-icons: source not found: ' + $idsPath) -ForegroundColor Red
    exit 1
}

$text = [IO.File]::ReadAllText($idsPath, [Text.Encoding]::UTF8)
$dirMatch = [regex]::Match($text, 'const string IconDir\s*=\s*"([^"]+)"')
if (-not $dirMatch.Success) {
    Write-Host 'trait-icons: IconDir constant not found in TraitIds.cs' -ForegroundColor Red
    exit 1
}
$dirPrefix = $dirMatch.Groups[1].Value
$matches = [regex]::Matches($text, 'IconDir\s*\+\s*"([^"]+)"')
if ($matches.Count -eq 0) {
    Write-Host 'trait-icons: no IconDir + "..." constants parsed, check the regex' -ForegroundColor Red
    exit 1
}

$missing = New-Object System.Collections.Generic.List[string]
$seen = @{}
foreach ($m in $matches) {
    $rel = $dirPrefix + $m.Groups[1].Value
    if ($seen.ContainsKey($rel)) { continue }
    $seen[$rel] = $true
    $file = Join-Path $resRoot ($rel + '.png')
    if (-not (Test-Path -LiteralPath $file)) { $missing.Add($rel) }
}

$iconDir = Join-Path $resRoot 'ui\Icons\actor_traits'
$onDisk = @()
if (Test-Path -LiteralPath $iconDir) {
    $onDisk = @(Get-ChildItem -LiteralPath $iconDir -Filter '*.png' -File)
}

Write-Host ('trait-icons: ' + $seen.Count + ' referenced, ' + $onDisk.Count + ' png on disk')

if ($missing.Count -gt 0) {
    foreach ($rel in $missing) { Write-Host ('  missing icon: GameResources/' + $rel + '.png') -ForegroundColor Red }
    Write-Host 'trait-icons: FAILED' -ForegroundColor Red
    exit 1
}

if ($onDisk.Count -eq 0) {
    Write-Host 'trait-icons: GameResources/ui/Icons/actor_traits has no png' -ForegroundColor Red
    exit 1
}

Write-Host 'trait-icons: OK' -ForegroundColor Green
exit 0
