param(
    [string]$ModRoot = (Join-Path $PSScriptRoot "..\..")
)

# Asset validation for the Chinese name mod.
# Deliberately ASCII-only output: PowerShell 5.1 misparses UTF-8 (no BOM) scripts with CJK literals.

$ErrorActionPreference = "Stop"
$ModRoot = [IO.Path]::GetFullPath($ModRoot)

$errors = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Error([string]$pMessage) { $script:errors.Add($pMessage) }
function Add-Warning([string]$pMessage) { $script:warnings.Add($pMessage) }

# ---------- mod.json ----------
$modJsonPath = Join-Path $ModRoot "mod.json"
if (-not (Test-Path $modJsonPath)) {
    Add-Error "missing mod.json"
} else {
    try {
        $mod = Get-Content -Raw -Encoding UTF8 $modJsonPath | ConvertFrom-Json
        foreach ($field in @("name", "author", "version", "GUID")) {
            if ([string]::IsNullOrWhiteSpace([string]$mod.$field)) {
                Add-Error "mod.json: empty field '$field'"
            }
        }
    } catch {
        Add-Error "mod.json: invalid JSON"
    }
}

# ---------- word libraries ----------
$wordRoot = Join-Path $ModRoot "word_libraries\default"
$libraries = @{}
if (-not (Test-Path $wordRoot)) {
    Add-Error "missing word_libraries/default"
} else {
    $wordFiles = @(Get-ChildItem $wordRoot -Filter *.txt -File -Recurse)
    foreach ($file in $wordFiles) {
        $id = [IO.Path]::GetFileNameWithoutExtension($file.Name)
        if ($libraries.ContainsKey($id)) {
            Add-Error "duplicate word library name '$id': $($libraries[$id]) and $($file.FullName)"
            continue
        }
        $libraries[$id] = $file.FullName

        $lines = @(Get-Content -Encoding UTF8 $file.FullName)
        $empty = 0
        foreach ($line in $lines) {
            if ([string]::IsNullOrWhiteSpace($line)) { $empty++ }
        }
        if ($lines.Count -eq 0) { Add-Error "word library '$id' is empty" }
        elseif ($empty -gt 0) { Add-Warning "word library '$id' has $empty blank line(s)" }
    }
}

# ---------- name generators ----------
$generatorRoot = Join-Path $ModRoot "name_generators"
$generatorFiles = @()
if (-not (Test-Path $generatorRoot)) {
    Add-Error "missing name_generators"
} else {
    $generatorFiles = @(Get-ChildItem $generatorRoot -Filter *.json -File -Recurse)
}

$idsByProfile = @{}
$totalGenerators = 0

foreach ($file in $generatorFiles) {
    $profile = Split-Path (Split-Path $file.FullName -Parent) -Leaf
    try {
        $assets = Get-Content -Raw -Encoding UTF8 $file.FullName | ConvertFrom-Json
    } catch {
        Add-Error "$profile/$($file.Name): invalid JSON"
        continue
    }

    if ($assets -isnot [array]) { $assets = @($assets) }

    foreach ($asset in $assets) {
        $totalGenerators++
        $id = [string]$asset.id
        if ([string]::IsNullOrWhiteSpace($id)) {
            Add-Error "$profile/$($file.Name): generator without id"
            continue
        }

        if (-not $idsByProfile.ContainsKey($profile)) { $idsByProfile[$profile] = @{} }
        if ($idsByProfile[$profile].ContainsKey($id)) {
            Add-Error "${profile}: duplicate generator id '$id'"
        } else {
            $idsByProfile[$profile][$id] = $true
        }

        $templates = @()
        if ($null -ne $asset.default_template) { $templates += $asset.default_template }
        if ($null -ne $asset.templates) { $templates += @($asset.templates) }
        if ($templates.Count -eq 0) {
            Add-Error "$profile/$($file.Name):'$id' has no template"
            continue
        }

        foreach ($template in $templates) {
            $format = [string]$template.format
            if ([string]::IsNullOrWhiteSpace($format)) {
                Add-Error "$profile/$($file.Name):'$id' has a template without format"
                continue
            }

            # Errors caught by CN_NameTemplate.Parse at runtime would silently drop the template.
            $opens = ([regex]::Matches($format, '[<{]')).Count
            $closes = ([regex]::Matches($format, '[>}]')).Count
            if ($opens -ne $closes) {
                Add-Error "$profile/$($file.Name):'$id' unbalanced brackets: $format"
            }

            foreach ($match in [regex]::Matches($format, '[<{]([^<>{}\r\n]+)[>}]')) {
                $expr = $match.Groups[1].Value.Trim()
                $ref = ($expr -split ':', 2)[0].Trim()
                if ($ref.Contains('$')) { continue }
                if ([string]::IsNullOrWhiteSpace($ref)) {
                    Add-Error "$profile/$($file.Name):'$id' empty library reference in $format"
                    continue
                }
                if (-not $libraries.ContainsKey($ref)) {
                    Add-Error "$profile/$($file.Name):'$id' references missing word library '$ref'"
                }
            }
        }
    }
}

# ---------- explicit naming style catalog ----------
$catalogPath = Join-Path $ModRoot 'naming/style_catalog.json'
if (-not (Test-Path $catalogPath)) {
    Add-Error 'missing naming/style_catalog.json'
} else {
    try {
        $catalog = Get-Content -Raw -Encoding UTF8 $catalogPath | ConvertFrom-Json
        if ($catalog.version -ne 1 -or @($catalog.profiles.PSObject.Properties).Count -ne 12) { Add-Error 'naming catalog requires schema 1 and twelve profiles' }
        foreach ($profile in $catalog.profiles.PSObject.Properties) {
            $race = ($profile.Name -split '/')[0]
            foreach ($binding in $profile.Value.libraries.PSObject.Properties) {
                $resource = [string]$binding.Value.resourceId
                $owner = [string]$catalog.resourceOwners.PSObject.Properties[$resource].Value
                if ($owner -ne $race -and -not ($owner -eq 'shared' -and $binding.Value.shared -and $catalog.sharedResources -contains $resource)) {
                    Add-Error ("catalog ownership mismatch: " + $profile.Name + '/' + $binding.Name)
                }
                if (-not $libraries.ContainsKey($resource) -and -not $binding.Value.fallback -and -not $profile.Value.fallbackStyle) {
                    Add-Error ("catalog unresolved resource: " + $profile.Name + '/' + $resource)
                }
            }
        }
    } catch { Add-Error ('invalid naming catalog: ' + $_.Exception.Message) }
}
foreach ($id in @($libraries.Keys)) {
    if ($id -match '^(.+)@[^@]+$' -and -not $libraries.ContainsKey($Matches[1])) { Add-Error ("variant without base library: " + $id) }
}

# ---------- required generator ids used directly by code ----------
$required = @("family_name", "clan_mottos", "human_name", "default_name")
$defaultIds = $idsByProfile["default"]
foreach ($id in $required) {
    if (-not $defaultIds -or -not $defaultIds.ContainsKey($id)) {
        Add-Error "default profile is missing generator '$id' (referenced by code)"
    }
}

# ---------- locales ----------
$localeRoot = Join-Path $ModRoot "Locales"
$localeKeys = @{}
foreach ($locale in @("ch", "cz")) {
    $path = Join-Path $localeRoot "$locale.json"
    if (-not (Test-Path $path)) {
        Add-Error "missing Locales/$locale.json"
        continue
    }
    try {
        $data = Get-Content -Raw -Encoding UTF8 $path | ConvertFrom-Json
    } catch {
        Add-Error "Locales/$locale.json: invalid JSON"
        continue
    }
    $keys = @($data.PSObject.Properties.Name)
    $localeKeys[$locale] = $keys
}

if ($localeKeys.ContainsKey("ch") -and $localeKeys.ContainsKey("cz")) {
    $onlyCh = @($localeKeys["ch"] | Where-Object { $localeKeys["cz"] -notcontains $_ })
    $onlyCz = @($localeKeys["cz"] | Where-Object { $localeKeys["ch"] -notcontains $_ })
    foreach ($key in $onlyCh) { Add-Error "locale key '$key' exists in ch.json but not cz.json" }
    foreach ($key in $onlyCz) { Add-Error "locale key '$key' exists in cz.json but not ch.json" }
}

# ClanSizePatch points these keys at runtime; missing keys would surface as raw ids in UI.
$requiredLocale = @(
    "cn_lineage_best_five", "cn_lineage_best_five_info", "cn_lineage_best_five_info_2",
    "cn_lineage_divine_dozen", "cn_lineage_divine_dozen_info", "cn_lineage_divine_dozen_info_2",
    "cn_lineage_we_are_legion", "cn_lineage_we_are_legion_info", "cn_lineage_we_are_legion_info_2"
)
foreach ($locale in $localeKeys.Keys) {
    foreach ($key in $requiredLocale) {
        if ($localeKeys[$locale] -notcontains $key) {
            Add-Error "Locales/$locale.json is missing '$key' (used by ClanSizePatch)"
        }
    }
}

# UI localization calls must resolve in both languages, not merely match key sets.
$uiRoot = Join-Path $ModRoot "Code\UI"
foreach ($file in @(Get-ChildItem $uiRoot -Filter *.cs -File -Recurse)) {
    $source = Get-Content -Raw -Encoding UTF8 $file.FullName
    foreach ($match in [regex]::Matches($source, '\bL\("(cn_[^"]+)"')) {
        $key = $match.Groups[1].Value
        foreach ($locale in $localeKeys.Keys) {
            if ($localeKeys[$locale] -notcontains $key) {
                Add-Error "Locales/$locale.json is missing '$key' (used by $($file.Name))"
            }
        }
    }
}

# ---------- default_config.json ----------
$configPath = Join-Path $ModRoot "default_config.json"
if (Test-Path $configPath) {
    try {
        $null = Get-Content -Raw -Encoding UTF8 $configPath | ConvertFrom-Json
    } catch {
        Add-Error "default_config.json: invalid JSON"
    }
}

# ---------- report ----------
Write-Host ""
Write-Host "== asset validation =="
Write-Host ("  word libraries : {0}" -f $libraries.Count)
Write-Host ("  generator files: {0}" -f $generatorFiles.Count)
Write-Host ("  generators     : {0}" -f $totalGenerators)
Write-Host ("  locales        : {0}" -f (($localeKeys.Keys | Sort-Object) -join ", "))

foreach ($warning in $warnings) { Write-Host ("  WARN  " + $warning) -ForegroundColor Yellow }
foreach ($errorItem in $errors) { Write-Host ("  ERROR " + $errorItem) -ForegroundColor Red }

if ($errors.Count -gt 0) {
    Write-Host ("FAILED: {0} error(s)" -f $errors.Count) -ForegroundColor Red
    exit 1
}

Write-Host "OK" -ForegroundColor Green
exit 0
