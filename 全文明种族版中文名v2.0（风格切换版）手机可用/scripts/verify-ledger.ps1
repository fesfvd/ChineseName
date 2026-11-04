[CmdletBinding()]
param(
    [string]$GameManagedDir
)

$ErrorActionPreference = 'Stop'
$modRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $modRoot 'Tools/ledger-sim/LedgerSim.csproj'
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Ledger simulator project not found: $project"
}

$runArgs = @('run', '--project', $project, '--configuration', 'Release', '--no-launch-profile')
if ($GameManagedDir) {
    $managedPath = (Resolve-Path -LiteralPath $GameManagedDir).Path
    if (-not (Test-Path -LiteralPath (Join-Path $managedPath 'Newtonsoft.Json.dll') -PathType Leaf)) {
        throw "Game Managed/Newtonsoft.Json.dll not found: $managedPath"
    }
    $runArgs += "-p:GameManagedDir=$managedPath"
}

& dotnet @runArgs
exit $LASTEXITCODE
