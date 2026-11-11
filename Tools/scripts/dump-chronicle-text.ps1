[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SaveFolder,
    [int]$Year = 0
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $SaveFolder -PathType Container)) {
    throw "Save folder not found: $SaveFolder"
}

$modRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $modRoot 'Tools/ledger-sim/LedgerSim.csproj'
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Ledger simulator project not found: $project"
}

$runArgs = @('run', '--project', $project, '--configuration', 'Release',
    '--no-launch-profile', '--', '--dump-text', $SaveFolder)
if ($Year -gt 0) { $runArgs += $Year }

& dotnet @runArgs
exit $LASTEXITCODE
