# Fails when a normative doc outgrows its budget in docs/DOC_BUDGET.md, or when a document
# falls into one of the three bloat patterns (one giant line, an inline status appendix,
# revision sections pushed back into the constitution body).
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

function Count-Lines([string]$pText) {
    if ($pText.Length -eq 0) { return 0 }
    $n = ($pText.Split($script:nl)).Length
    if ($pText.EndsWith($script:nl)) { $n = $n - 1 }
    return $n
}

# ---- budgets -------------------------------------------------------------
$budgetPath = Join-Path $root "docs\DOC_BUDGET.md"
if (-not (Test-Path $budgetPath)) {
    Write-Host ("missing budget file: " + $budgetPath)
    exit 1
}
$budgetText = Read-Text $budgetPath
$block = [regex]::Match($budgetText, "<!-- budget:begin -->([\s\S]*?)<!-- budget:end -->")
if (-not $block.Success) {
    Write-Host "docs/DOC_BUDGET.md has no budget:begin / budget:end block"
    exit 1
}

$rows = @()
foreach ($raw in $block.Groups[1].Value.Split($nl)) {
    $line = $raw.Trim()
    if ($line.Length -eq 0) { continue }
    $parts = $line.Split("|")
    if ($parts.Length -lt 3) {
        $errors.Add("bad budget row (want path|chars|lines): " + $line)
        continue
    }
    $rows += [pscustomobject]@{
        Path     = $parts[0].Trim()
        MaxChars = [int]$parts[1].Trim()
        MaxLines = [int]$parts[2].Trim()
    }
}
if ($rows.Count -eq 0) {
    $errors.Add("budget block is empty")
}

Write-Host ("{0,-42} {1,9} {2,9}   {3,7} {4,7}" -f "file", "chars", "budget", "lines", "budget")
foreach ($r in $rows) {
    $full = Join-Path $root ($r.Path.Replace("/", "\"))
    if (-not (Test-Path $full)) {
        $errors.Add("budgeted file is missing: " + $r.Path)
        continue
    }
    $text = Read-Text $full
    $chars = $text.Length
    $lines = Count-Lines $text
    $flag = ""
    if ($chars -gt $r.MaxChars) {
        $flag = "  OVER"
        $errors.Add(("{0}: {1} chars > {2} (over by {3})" -f $r.Path, $chars, $r.MaxChars, ($chars - $r.MaxChars)))
    }
    if ($lines -gt $r.MaxLines) {
        $flag = "  OVER"
        $errors.Add(("{0}: {1} lines > {2} (over by {3})" -f $r.Path, $lines, $r.MaxLines, ($lines - $r.MaxLines)))
    }
    Write-Host ("{0,-42} {1,9} {2,9}   {3,7} {4,7}{5}" -f $r.Path, $chars, $r.MaxChars, $lines, $r.MaxLines, $flag)
}

# ---- bloat patterns ------------------------------------------------------
# Scan the files a reader is expected to open, not the archives.
$scan = @()
$scan += Get-ChildItem -Path (Join-Path $root "docs") -Filter "*.md" -File | ForEach-Object { $_.FullName }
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
$const = Join-Path $root "docs\PATRIARCHAL_CONSTITUTION.md"
if (Test-Path $const) {
    $lines = (Read-Text $const).Split($nl)
    $cut = -1
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i] -match "^##\s*11\.6\s") { $cut = $i; break }
    }
    if ($cut -lt 0) {
        $errors.Add("docs/PATRIARCHAL_CONSTITUTION.md: cannot find '## 11.6' changelog heading")
    } else {
        for ($i = 0; $i -lt $cut; $i++) {
            if ($lines[$i] -match "^#{1,4}\s*11\.\d+\s*版本\s*1\.") {
                $errors.Add(("docs/PATRIARCHAL_CONSTITUTION.md:{0} re-inlines a 'version 1.x revision' section before the changelog" -f ($i + 1)))
            }
        }
    }
}

Write-Host ""
if ($errors.Count -eq 0) {
    Write-Host "doc-budget: OK"
    exit 0
}
foreach ($e in $errors) { Write-Host ("  " + $e) }
Write-Host ("doc-budget: " + $errors.Count + " problem(s)")
exit 1
