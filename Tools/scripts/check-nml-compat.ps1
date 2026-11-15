param(
    [string]$NmlDll = "",
    [string]$Configuration = "Debug"
)

# Compile the whole mod tree against a specific NeoModLoader.dll so a loader older than the
# installed one stays supported. Loaders add parameters over time (ModConfig.AddConfigItem
# grew pSkipCallback in 1.2.1); one compile error and NeoModLoader refuses the entire mod at
# startup, which players see as "the mod does not load".
#
# Soft by design: with no DLL given (or CN_OLD_NML_DLL unset) this prints SKIP and exits 0,
# so the check never blocks a machine that only has the current loader.

$ErrorActionPreference = "Stop"

if ($NmlDll -eq "") { $NmlDll = $env:CN_OLD_NML_DLL }
if ([string]::IsNullOrWhiteSpace($NmlDll)) {
    Write-Host "SKIP: no old NeoModLoader.dll given (-NmlDll or CN_OLD_NML_DLL)."
    exit 0
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\build\ModBuildCheck.csproj"))
if (-not (Test-Path $project)) {
    Write-Host "ERROR project not found: $project" -ForegroundColor Red
    exit 1
}

$source = [IO.Path]::GetFullPath($NmlDll)
if (-not (Test-Path $source)) {
    Write-Host "ERROR loader dll not found: $source" -ForegroundColor Red
    exit 1
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR dotnet not found. Install the .NET 6 SDK." -ForegroundColor Red
    exit 1
}

# Copy next to the build scratch dir: loader paths are often non-ASCII (Chinese folder names)
# and the compiler host mangles them on the command line; the copy keeps everything ASCII.
$scratch = Join-Path ([IO.Path]::GetTempPath()) "cn-nml-compat"
$hintDir = Join-Path $scratch "loader"
$objDir = Join-Path $scratch "obj"
$binDir = Join-Path $scratch "bin"
foreach ($dir in @($scratch, $hintDir, $objDir, $binDir)) {
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
}
$hint = Join-Path $hintDir "NeoModLoader.dll"
Copy-Item -Path $source -Destination $hint -Force

Write-Host "== nml-compat =="
Write-Host "  project: $project"
Write-Host "  loader:  $source"
Write-Host ("  size:    {0} bytes" -f (Get-Item $hint).Length)

$output = & dotnet build $project -c $Configuration -t:Rebuild -v q --nologo `
    ("-p:NeoModLoaderHint=" + $hint) `
    ("-p:BaseIntermediateOutputPath=" + $objDir + "\") `
    ("-p:OutputPath=" + $binDir + "\") 2>&1
$code = $LASTEXITCODE

if ($code -ne 0) {
    foreach ($line in $output) { Write-Host $line }
    Write-Host "FAILED (exit $code): this mod no longer compiles on this loader." -ForegroundColor Red
    exit 1
}

# Only C# diagnostics speak about this mod. MSB3277 comes from the loader DLL dragging its own
# private System.Collections.Immutable (bundled Roslyn) into reference resolution; it says
# nothing about our code, and the current loader does not trigger it.
$warnings = @($output | Where-Object { $_ -match "warning CS" })
$errors = @($output | Where-Object { $_ -match "error CS" })
$msb = @($output | Where-Object { $_ -match "warning MSB" })
foreach ($line in $errors) { Write-Host ("  ERR " + $line) -ForegroundColor Red }
foreach ($line in $warnings) { Write-Host ("  WARN " + $line) -ForegroundColor Yellow }
if ($msb.Count -gt 0) {
    Write-Host ("  note: {0} MSB warning(s) from loader reference resolution, ignored." -f $msb.Count)
}
if ($warnings.Count -gt 0 -or $errors.Count -gt 0) {
    Write-Host "FAILED (compiler diagnostics)" -ForegroundColor Red
    exit 1
}
Write-Host "OK" -ForegroundColor Green
exit 0