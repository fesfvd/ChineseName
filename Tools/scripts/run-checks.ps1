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

# Same tree, older loader: players on NeoModLoader 1.2.0.1 get a failed compile (one API that
# only newer loaders declare is enough), and a failed compile means the mod never loads.
# Soft: prints SKIP unless -NmlDll / CN_OLD_NML_DLL points at such a loader.
Run-Step "nml-compat" {
    & (Join-Path $PSScriptRoot "check-nml-compat.ps1")
}

Run-Step "succession-sim" {
    $simArgs = @("run", "--project", (Join-Path $root "Tools\sim\SuccessionSim.csproj"), "-c", $Configuration, "--nologo", "-v", "q", "--")
    if ($Verbose) { $simArgs += "--verbose" }
    & dotnet @simArgs
}

Run-Step "ledger-sim" {
    & (Join-Path $root "scripts\verify-ledger.ps1")
}

Run-Step "naming-sim" {
    & dotnet run --project (Join-Path $root "Tools\naming-sim\NamingSim.csproj") -c $Configuration -- --root $root
}

Run-Step "naming-runtime-sim" {
    & dotnet run --project (Join-Path $root "Tools\naming-runtime-sim\NamingRuntimeSim.csproj") -c $Configuration -- --root $root
}

Run-Step "assets" {
    & (Join-Path $PSScriptRoot "validate-assets.ps1")
}

# NML loads GameResources/ by name; a trait icon that is absent only logs a warning at runtime,
# so without this gate a package can pass every other check and still ship blank trait buttons.
Run-Step "trait-icons" {
    & (Join-Path $PSScriptRoot "check-trait-icons.ps1")
}

# Clan-size thresholds live in LineageRules.cs only; this step proves the player-facing
# text (Locales, intro page, mod blurb, constitution) still quotes the same numbers.
# Soft when python is absent, like the other python steps.
Run-Step "clan-size-text" {
    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        Write-Host "python not found: clan-size-text skipped (soft)."
        return
    }
    & $py.Source (Join-Path $PSScriptRoot "check-clan-size-text.py") $root
}

# Generator-aware realm suffix coverage: every suffix-position word library must be
# classified in RealmName (strip or keep); full-name institution tails are warnings.
# Soft when python is absent, like vanilla-contract.
Run-Step "realm-suffixes" {
    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        Write-Host "python not found: realm-suffixes skipped (soft)."
        return
    }
    & $py.Source (Join-Path $PSScriptRoot "check-realm-suffixes.py")
}

# The authoritative naming gate: simulate the real template/word-library path.
# 50 samples per generator keeps run-checks fast; full/strict runs stay manual.
Run-Step "name-quality" {
    $nameOut = Join-Path $root "_tmp\name_quality"
    & (Join-Path $root "Tools\Test-NameQuality.ps1") -Count 50 -Sample 2 -OutDir $nameOut
}

# The decompiled source is the only truth for vanilla behaviour: every AccessTools target in Code/
# must still exist there with the same parameter count. Soft step: skipped when the source tree is absent.
Run-Step "vanilla-contract" {
    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        Write-Host "python not found: vanilla-contract skipped (soft)."
        return
    }
    & $py.Source (Join-Path $PSScriptRoot "vanilla.py") check --soft
}

# Docs are part of the toolchain: three structural bloat patterns fail the whole run
# (one giant line, inline status appendix, revision sections in the constitution body).
# Character/line budgets were removed; docs grow as needed.
Run-Step "doc-hygiene" {
    & (Join-Path $PSScriptRoot "check-doc-budget.ps1") -ModRoot $root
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
