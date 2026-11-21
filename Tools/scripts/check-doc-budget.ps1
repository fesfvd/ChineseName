# Fails only on structural bloat patterns in the docs a reader is expected to open.
# Character/line budgets were removed: adding one rule no longer requires deleting another.
# Keep this file ASCII-only: PowerShell 5.1 reads no-BOM scripts as ANSI.
param(
    [string]$ModRoot = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $ModRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
}
$root = [IO.Path]::GetFullPath($ModRoot)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$nl = [string][char]10
$crlf = [string][char]13 + $nl
$errors = New-Object System.Collections.Generic.List[string]

function Read-Text([string]$pPath) {
    return [IO.File]::ReadAllText($pPath, $utf8).Replace($script:crlf, $script:nl)
}

# ---- bloat patterns ------------------------------------------------------
# Scan the files a reader is expected to open, not the archives.
$scan = @()
$scan += Get-ChildItem -Path (Join-Path $root "docs") -Filter "*.md" -File | ForEach-Object { $_.FullName }
$scan += Get-ChildItem -Path (Join-Path $root "docs\constitution") -Filter "*.md" -File | ForEach-Object { $_.FullName }
$scan += @((Join-Path $root "AGENTS.md"), (Join-Path $root "CLAUDE.md")) | Where-Object { Test-Path $_ }

foreach ($p in $scan) {
    $text = Read-Text $p
    $rel = $p.Substring($root.Length).TrimStart("\").Replace("\", "/")
    $lines = $text.Split($nl)
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i].Length -gt 800) {
            $errors.Add(("{0}:{1} is {2} chars on one line (max 800) - keep one sentence here, move history to the archive" -f $rel, ($i + 1), $lines[$i].Length))
        }
        if ($lines[$i] -match "^#+\s*附\s*[:：]\s*文档状态") {
            $errors.Add(("{0}:{1} has an inline status appendix - status belongs to docs/HANDOVER.md" -f $rel, ($i + 1)))
        }
    }
}

# The constitution keeps revision narrative in docs/archive/CONSTITUTION_REVISIONS.md and
# leaves a one-line pointer per section. A 'version 1.x revision' heading before the
# changelog table means someone pasted the narrative back into the body.
$const = Join-Path $root "docs\constitution\11-tests-revisions.md"
if (Test-Path $const) {
    $lines = (Read-Text $const).Split($nl)
    $cut = -1
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i] -match "^##\s*11\.6\s") { $cut = $i; break }
    }
    if ($cut -lt 0) {
        $errors.Add("docs/constitution/11-tests-revisions.md: cannot find '## 11.6' changelog heading")
    } else {
        for ($i = 0; $i -lt $cut; $i++) {
            if ($lines[$i] -match "^#{1,4}\s*11\.\d+\s*版本\s*1\.") {
                $errors.Add(("docs/constitution/11-tests-revisions.md:{0} re-inlines a 'version 1.x revision' section before the changelog" -f ($i + 1)))
            }
        }
    }
}

Write-Host ""
if ($errors.Count -eq 0) {
    Write-Host "doc-hygiene: OK"
    exit 0
}
foreach ($e in $errors) { Write-Host ("  " + $e) }
Write-Host ("doc-hygiene: " + $errors.Count + " problem(s)")
exit 1
