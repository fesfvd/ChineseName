param(
    [string]$Configuration = "Debug"
)

# Compile-check every .cs under Code/ against the same assemblies NeoModLoader uses.
# This proves the mod still compiles; it does not run the game.

$ErrorActionPreference = "Stop"
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\build\ModBuildCheck.csproj"))

if (-not (Test-Path $project)) {
    Write-Host "ERROR project not found: $project" -ForegroundColor Red
    exit 1
}

Write-Host "== build check =="
Write-Host "  project: $project"

$output = & dotnet build $project -c $Configuration -t:Rebuild -v q --nologo 2>&1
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
