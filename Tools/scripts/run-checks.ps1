param(
    [string]$Configuration = "Release",
    [switch]$Verbose
)

# One entry point for all checks. Exit code 0 means: compiles, rules pass, assets consistent.

$ErrorActionPreference = "Continue"
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$failed = New-Object System.Collections.Generic.List[string]

function Run-Step([string]$pName, [scriptblock]$pAction) {
    Write-Host ""
    Write-Host ("---- " + $pName + " ----")
    $global:LASTEXITCODE = 0
    try {
        & $pAction
    } catch {
        Write-Host $_ -ForegroundColor Red
        $global:LASTEXITCODE = 1
    }
    Write-Host ""
    if ($LASTEXITCODE -ne 0) {
        $script:failed.Add($pName)
        Write-Host ("STEP FAILED: " + $pName) -ForegroundColor Red
    }
}

# First, before anything else: NML silently keeps one copy per GUID, so a stray second copy
# would make every later check pass while the game runs stale code.
Run-Step "mod-copies" {
    & (Join-Path $PSScriptRoot "check-mod-copies.ps1")
}

Run-Step "build" {
    & (Join-Path $PSScriptRoot "verify-build.ps1") -Configuration "Debug"
}

Run-Step "succession-sim" {
    $simArgs = @("run", "--project", (Join-Path $root "Tools\sim\SuccessionSim.csproj"), "-c", $Configuration, "--nologo", "-v", "q", "--")
    if ($Verbose) { $simArgs += "--verbose" }
    & dotnet @simArgs
}

Run-Step "ledger-sim" {
    & (Join-Path $root "scripts\verify-ledger.ps1")
}

Run-Step "assets" {
    & (Join-Path $PSScriptRoot "validate-assets.ps1")
}

# The authoritative naming gate: simulate the real template/word-library path.
# 50 samples per generator keeps run-checks fast; full/strict runs stay manual.
Run-Step "name-quality" {
    $nameOut = Join-Path $root "_tmp\name_quality"
    & (Join-Path $root "Tools\Test-NameQuality.ps1") -Count 50 -Sample 2 -OutDir $nameOut
}

# Architecture guard goes last: earlier steps prove it compiles, this proves it is still the same patriarchal engine.
# Keep this file ASCII-only: PowerShell 5.1 reads no-BOM scripts as ANSI, and an odd Chinese byte can swallow the newline.
Run-Step "architecture" {
    & (Join-Path $PSScriptRoot "check-lineage-architecture.ps1") -ModRoot $root
}

Write-Host ""
Write-Host "== summary =="
if ($failed.Count -eq 0) {
    Write-Host "all checks passed" -ForegroundColor Green
    exit 0
}

foreach ($name in $failed) { Write-Host ("  failed: " + $name) -ForegroundColor Red }
exit 1
