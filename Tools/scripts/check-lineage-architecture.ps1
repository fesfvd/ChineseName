#requires -Version 5.1
<#
  Architecture guard for the patriarchal-constitution consolidation (Task 10).

  The rules the runtime must keep:
    * patches are thin adapters: they forward to the facade, they never re-implement
      succession order, clan founding, collection or branch splitting;
    * the retired engines (LineageRuleCore ordering, LineageRanker.Pick, ExtinctionFinder
      BFS) are not reachable from Code/Patches;
    * pure rule files do not touch Unity/game types, so they can be linked into Tools/sim;
    * the ledger has exactly one lifecycle owner (GenealogyArchive);
    * every DataS key used in code is declared in Code/Constants/DataS.cs.

  Fails by throwing, so Tools/scripts/run-checks.ps1 stops on the first violation.
#>
[CmdletBinding()]
param(
    [string]$ModRoot
)

$ErrorActionPreference = 'Stop'

if (-not $ModRoot -or $ModRoot.Trim().Length -eq 0) {
    $ModRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
}
$ModRoot = (Resolve-Path -LiteralPath $ModRoot).Path

$violations = New-Object System.Collections.ArrayList

function Add-Violation([string]$pMessage) {
    [void]$violations.Add($pMessage)
}

# Yields only lines that are not comment-only, so documentation of a retired API
# does not trip the guard. Line numbers stay the real ones.
function Get-CodeLines([string]$pPath) {
    $lines = @(Get-Content -LiteralPath $pPath)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $trimmed = $lines[$i].TrimStart()
        if ($trimmed.StartsWith('//') -or $trimmed.StartsWith('/*') -or $trimmed.StartsWith('*')) { continue }
        [PSCustomObject]@{ Number = $i + 1; Text = $lines[$i] }
    }
}

function Test-Tokens([string]$pPath, [string[]]$pTokens, [string]$pLabel) {
    $name = Split-Path -Path $pPath -Leaf
    foreach ($line in Get-CodeLines $pPath) {
        foreach ($token in $pTokens) {
            if ($line.Text -match $token) {
                Add-Violation ("{0}:{1} [{2}] {3}" -f $name, $line.Number, $pLabel, $line.Text.Trim())
            }
        }
    }
}

# ---------------------------------------------------------------------------
# 1 + 2  Patches: no retired engines, no removed entry points.
# ---------------------------------------------------------------------------
$patchDir = Join-Path $ModRoot 'Code\Patches'
$patches = @(Get-ChildItem -LiteralPath $patchDir -Filter '*.cs' -File)
if ($patches.Count -eq 0) { Add-Violation ('no patch files under ' + $patchDir) }

$retiredEngine = @('LineageRuleCore', 'LineageRules\.', 'ExtinctionFinder', 'LineageRanker')
# The call shape matters: a Harmony target spelled nameof(...getKingFromLeaders) is an
# interception, not a call, and stays legal.
$removedEntry = @('FindStandIn\s*\(', 'getKingFromLeaders\s*\(', 'MALE_ONLY_FOUNDING', 'ADULT_FIRST')

foreach ($file in $patches) {
    Test-Tokens $file.FullName $retiredEngine 'retired engine'
    Test-Tokens $file.FullName $removedEntry 'removed entry point'
}

# ---------------------------------------------------------------------------
# 3  Branch splitting may not fall back to generation arithmetic or raw BFS.
# ---------------------------------------------------------------------------
$branchSplit = Join-Path $patchDir 'ClanBranchSplitPatch.cs'
if (-not (Test-Path -LiteralPath $branchSplit)) {
    Add-Violation 'Code/Patches/ClanBranchSplitPatch.cs is missing'
} else {
    Test-Tokens $branchSplit @('IsDescendantOf', 'depth\s*<\s*4', 'created_time') 'branch split shortcut'
}

# ---------------------------------------------------------------------------
# 4  Pure rule files stay free of Unity and game objects.
# ---------------------------------------------------------------------------
$pureFiles = @(
    'Code\Lineage\PatriarchalTypes.cs',
    'Code\Lineage\PatriarchalConfig.cs',
    'Code\Lineage\PatriarchalConstitution.cs',
    'Code\Lineage\KinIndex.cs',
    'Code\Lineage\SuccessionKernelTypes.cs',
    'Code\Lineage\SuccessionKernel.cs',
    'Code\Lineage\SuccessionBoundary.cs',
    'Code\Lineage\GenealogyRepository.cs',
    'Code\Lineage\GenealogyPathFacts.cs',
    'Code\Utils\DeathClassification.cs',
    'Code\Lineage\LineageCulturePolicy.cs',
    'Code\Lineage\LineageExtinctionSearch.cs',
    'Code\Lineage\ClanBranchPlanner.cs',
    'Code\Utils\MagistrateCore.cs',
    'Code\Utils\BirthSexCore.cs',
    'Code\Utils\AdoptionCore.cs',
    'Code\Utils\ClanSweepCore.cs'
)
$pureForbidden = @('UnityEngine', '\bActor\b', '\bKingdom\b', '\bClan\b', 'DataS\.')
foreach ($relative in $pureFiles) {
    $path = Join-Path $ModRoot $relative
    if (-not (Test-Path -LiteralPath $path)) {
        Add-Violation ('pure rule file is missing: ' + $relative)
        continue
    }
    Test-Tokens $path $pureForbidden 'game type in pure rule'
}

# ---------------------------------------------------------------------------
# 5  Every patch still has to go through the facade: these calls must exist.
# ---------------------------------------------------------------------------
function Count-FilesWith([string]$pPattern) {
    $count = 0
    foreach ($file in $patches) {
        foreach ($line in Get-CodeLines $file.FullName) {
            if ($line.Text -match $pPattern) { $count++; break }
        }
    }
    return $count
}

$facadeUsers = Count-FilesWith 'PatriarchalSystem\.'
$archiveUsers = Count-FilesWith 'GenealogyArchive\.'
$contextUsers = Count-FilesWith 'PatriarchalContextResolver\.'

if ($facadeUsers -lt 3) { Add-Violation ("only {0} patch file(s) call PatriarchalSystem.; expected at least 3" -f $facadeUsers) }
if ($archiveUsers -lt 1) { Add-Violation 'no patch file calls GenealogyArchive.' }
if ($contextUsers -lt 1) { Add-Violation 'no patch file calls PatriarchalContextResolver.' }

# ---------------------------------------------------------------------------
# 6a The ledger lifecycle has one owner. Reading the graph from UI is fine.
# ---------------------------------------------------------------------------
$ledgerOwner = @('LineageLedger.cs', 'GenealogyArchive.cs')
$lifecycle = @('LineageLedger\.(Reset|Load|Save|Flush|BeginWorldChange|FinishWorldChange)\s*\(')
$codeFiles = @(Get-ChildItem -LiteralPath (Join-Path $ModRoot 'Code') -Filter '*.cs' -File -Recurse)
foreach ($file in $codeFiles) {
    if ($ledgerOwner -contains $file.Name) { continue }
    Test-Tokens $file.FullName $lifecycle 'ledger lifecycle outside GenealogyArchive'
}

# ---------------------------------------------------------------------------
# 6b Country history is written by collection hooks only. UI and debug/report
#    layers are read-only consumers; a write from them would fork the facts.
# ---------------------------------------------------------------------------
$countryWrite = @('LineageLedger\.(ObserveCountry|RecordCountry)')
$uiDir = Join-Path $ModRoot 'Code\UI'
if (Test-Path -LiteralPath $uiDir) {
    foreach ($file in @(Get-ChildItem -LiteralPath $uiDir -Filter '*.cs' -File -Recurse)) {
        Test-Tokens $file.FullName $countryWrite 'country history write from UI'
    }
}
$debugDir = Join-Path $ModRoot 'Code\Debug'
if (Test-Path -LiteralPath $debugDir) {
    foreach ($file in @(Get-ChildItem -LiteralPath $debugDir -Filter '*.cs' -File -Recurse)) {
        if ($file.Name -eq 'LineageLedger.cs') { continue }
        Test-Tokens $file.FullName $countryWrite 'country history write from debug layer'
    }
}

# Report builders must not acquire a writable ledger or trigger migration.
$reportFiles = @('DynastyEpochs.cs', 'CountryHistoryReport.cs', 'LineageReport.cs', 'ChronicleExport.cs', 'ExportTables.cs')
$reportWrites = @('LineageLedger\.(Get|EnsureDynasties|RecordBirthEvidence|EndReign|FreezeDeath|FreezeHistoricalDeath|RecordWarStart|RecordWarEnd|RecordWarOutcome|RecordWarDeparture|RecordWarParticipation|RecordWarClosed)\s*\(')
foreach ($name in $reportFiles) {
    $path = Join-Path $debugDir $name
    if (Test-Path -LiteralPath $path) { Test-Tokens $path $reportWrites 'ledger write from report' }
}
foreach ($file in @(Get-ChildItem -LiteralPath $uiDir -Filter '*.cs' -File -Recurse)) {
    Test-Tokens $file.FullName $reportWrites 'history write from UI'
}

# ---------------------------------------------------------------------------
# 6c Every DataS key used in code is declared in DataS.cs.
# ---------------------------------------------------------------------------
$dataSPath = Join-Path $ModRoot 'Code\Constants\DataS.cs'
if (-not (Test-Path -LiteralPath $dataSPath)) {
    Add-Violation 'Code/Constants/DataS.cs is missing'
} else {
    $declared = @{}
    foreach ($match in [regex]::Matches((Get-Content -LiteralPath $dataSPath -Raw), 'const\s+string\s+([A-Za-z0-9_]+)')) {
        $declared[$match.Groups[1].Value] = $true
    }
    foreach ($file in $codeFiles) {
        foreach ($line in Get-CodeLines $file.FullName) {
            foreach ($match in [regex]::Matches($line.Text, 'DataS\.([A-Za-z0-9_]+)')) {
                $key = $match.Groups[1].Value
                if (-not $declared.ContainsKey($key)) {
                    Add-Violation ("{0}:{1} [undeclared DataS key] {2}" -f $file.Name, $line.Number, $key)
                }
            }
        }
    }
}

# ---------------------------------------------------------------------------
# Report
# ---------------------------------------------------------------------------
if ($violations.Count -gt 0) {
    Write-Host ('architecture check: {0} violation(s)' -f $violations.Count)
    foreach ($violation in $violations) { Write-Host ('  ' + $violation) }
    throw ('lineage architecture check failed with {0} violation(s)' -f $violations.Count)
}

Write-Host 'architecture check: OK (0 violations)'
