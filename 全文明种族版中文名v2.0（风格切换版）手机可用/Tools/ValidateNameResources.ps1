param(
    [string]$ModRoot = (Join-Path $PSScriptRoot "..")
)
$ErrorActionPreference = "Stop"
$generatorRoot = Join-Path $ModRoot "name_generators\default"
$wordRoot = Join-Path $ModRoot "word_libraries\default"
$generatorFiles = @(Get-ChildItem $generatorRoot -Filter *.json -File)
$wordFiles = @(Get-ChildItem $wordRoot -Filter *.txt -File -Recurse)
$libraryIds = @{}
foreach ($file in $wordFiles) {
    $id = [IO.Path]::GetFileNameWithoutExtension($file.Name)
    if (-not $libraryIds.ContainsKey($id)) { $libraryIds[$id] = @() }
    $libraryIds[$id] += $file.FullName
}
$ids = @()
$badJson = @()
$missing = @()
$dynamic = @()
$emptyWords = @()
foreach ($file in $generatorFiles) {
    try { $assets = Get-Content -Raw -Encoding UTF8 $file.FullName | ConvertFrom-Json; if ($assets -isnot [array]) { $assets = @($assets) } }
    catch { $badJson += $file.FullName; continue }
    foreach ($asset in $assets) {
        $ids += [string]$asset.id
        # templates 与 default_template 都是实际运行路径，均需校验。
        $allTemplates = @($asset.default_template) + @($asset.templates)
        foreach ($template in $allTemplates) {
            if ($null -eq $template) { continue }
            $format = [string]$template.format
            if ([string]::IsNullOrWhiteSpace($format)) { continue }
            foreach ($match in [regex]::Matches($format, '[<{]([^<>{}\r\n]+)[>}]')) {
                $expr = $match.Groups[1].Value.Trim()
                # {词库:tag} / <词库:tag>：tag 不属于词库 ID。
                $ref = ($expr -split ':', 2)[0].Trim()
                if ($ref.Contains('$')) {
                    $dynamic += "$($file.Name):$($asset.id):$ref"
                    continue
                }
                if (-not $libraryIds.ContainsKey($ref)) {
                    $missing += "$($file.Name):$($asset.id):$ref"
                }
            }
        }
    }
}
foreach ($file in $wordFiles) {
    $line = 0
    foreach ($text in Get-Content -Encoding UTF8 $file.FullName) {
        $line++
        if ([string]::IsNullOrWhiteSpace($text)) { $emptyWords += "$($file.FullName):$line" }
    }
}
$duplicates = @($libraryIds.GetEnumerator() | Where-Object { $_.Value.Count -gt 1 })
[pscustomobject]@{
    GeneratorFiles = $generatorFiles.Count
    GeneratorIds = $ids.Count
    UniqueGeneratorIds = @($ids | Sort-Object -Unique).Count
    WordFiles = $wordFiles.Count
    DuplicateBasenames = $duplicates.Count
    BadJson = $badJson.Count
    MissingDirectLibraries = $missing.Count
    DynamicLibraryRefs = @($dynamic | Sort-Object -Unique).Count
    EmptyWordLines = $emptyWords.Count
    BadJsonPaths = $badJson
    MissingDirectLibraryRefs = @($missing | Sort-Object -Unique)
    DynamicLibraryReferences = @($dynamic | Sort-Object -Unique)
    DuplicateBasenameIds = @($duplicates | ForEach-Object { $_.Key })
} | ConvertTo-Json -Depth 5
