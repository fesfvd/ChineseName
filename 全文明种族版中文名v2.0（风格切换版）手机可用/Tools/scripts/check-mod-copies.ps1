param()

# Guard against a silent trap: NML scans the whole Mods/ tree for mod.json and keeps only ONE
# copy per GUID. A parallel git worktree left inside Mods/ therefore made the game load the
# other copy, so our edits "had no effect" for a whole round.
# This step fails when another mod.json with our GUID exists anywhere under the scanned roots.

$ErrorActionPreference = "Stop"
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$own = [IO.Path]::GetFullPath((Join-Path $root "mod.json"))
$guid = (Get-Content -Raw -Encoding UTF8 -LiteralPath $own | ConvertFrom-Json).GUID
Write-Host ("  guid: " + $guid)

$modsDir = [IO.Path]::GetFullPath((Join-Path $root "..\.."))
$streamDir = [IO.Path]::GetFullPath((Join-Path $root "..\..\..\worldbox_Data\StreamingAssets\mods"))
$roots = @($modsDir, $streamDir)

$bad = New-Object System.Collections.Generic.List[string]
foreach ($base in $roots) {
    if (-not (Test-Path -LiteralPath $base)) { continue }
    Get-ChildItem -LiteralPath $base -Filter "mod.json" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        $path = [IO.Path]::GetFullPath($_.FullName)
        if ($path -eq $own) { return }
        try { $other = (Get-Content -Raw -Encoding UTF8 -LiteralPath $path | ConvertFrom-Json).GUID } catch { return }
        if ($other -eq $guid) { $bad.Add($path) }
    }
}

if ($bad.Count -eq 0) {
    Write-Host "mod copies: OK (single copy)"
    exit 0
}

Write-Host "duplicate mod copies found (NML loads only one of them):" -ForegroundColor Red
foreach ($p in $bad) { Write-Host ("  " + $p) -ForegroundColor Red }
Write-Host "Keep parallel worktrees outside Mods/, or rename their mod.json to mod.json.disabled." -ForegroundColor Yellow
exit 1