param(
    [string]$Configuration = "Debug",
    [string]$GameRoot = ""
)

# Compile-check every .cs in the mod tree against the same assemblies NeoModLoader uses.
# This proves the mod still compiles; it does not run the game.

$ErrorActionPreference = "Stop"
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\build\ModBuildCheck.csproj"))

if (-not (Test-Path $project)) {
    Write-Host "ERROR project not found: $project" -ForegroundColor Red
    exit 1
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR dotnet not found. Install the .NET 6 SDK." -ForegroundColor Red
    exit 1
}

# ModBuildCheck derives the game root from its own location (four levels up from
# Tools/build). Pass -GameRoot when the mod tree does not sit under <game root>/Mods/.
$gameRootArg = $null
$gameRootLabel = "(project default)"
if ($GameRoot -ne "") {
    $root = [IO.Path]::GetFullPath($GameRoot)
    if (-not (Test-Path (Join-Path $root "worldbox_Data"))) {
        Write-Host "ERROR worldbox_Data not found under game root: $root" -ForegroundColor Red
        exit 1
    }
    # Forward slashes plus a trailing separator: the csproj joins GameRoot with
    # worldbox_Data, and PS 5.1 mangles a native arg that ends in a backslash.
    $root = $root.Replace("\", "/").TrimEnd("/") + "/"
    $gameRootArg = "-p:GameRoot=$root"
    $gameRootLabel = $root
}

Write-Host "== build check =="
Write-Host "  project: $project"
Write-Host "  game root: $gameRootLabel"

if ($null -eq $gameRootArg) {
    $output = & dotnet build $project -c $Configuration -t:Rebuild -v q --nologo 2>&1
} else {
    $output = & dotnet build $project -c $Configuration -t:Rebuild -v q --nologo $gameRootArg 2>&1
}
$code = $LASTEXITCODE

if ($code -ne 0) {
    foreach ($line in $output) { Write-Host $line }
    Write-Host "FAILED (exit $code)" -ForegroundColor Red
    exit 1
}

$warnings = @($output | Where-Object { $_ -match "warning CS" })
Write-Host ("  warnings: {0}" -f $warnings.Count)
foreach ($warning in $warnings) { Write-Host ("  WARN " + $warning) -ForegroundColor Yellow }
if ($warnings.Count -gt 0) {
    Write-Host "FAILED (compiler warnings)" -ForegroundColor Red
    exit 1
}
Write-Host "OK" -ForegroundColor Green
exit 0
