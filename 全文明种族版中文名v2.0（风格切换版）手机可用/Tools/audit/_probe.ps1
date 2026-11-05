function New-Atom {
    return New-Object psobject -Property @{
        AllParametersRequired = $false
        Format                = ''
        ParametersKey         = [string[]]@()
        Tag                   = ''
        Type                  = 'WordLibrary'
    }
}

function ConvertTo-Atoms([string]$fmt) {
    $atoms = New-Object 'System.Collections.Generic.List[object]'
    $br = @('{', '}', '<', '>')
    $req = $false; $keyIdx = 0
    $readingParams = $false; $readingTag = $false; $readingRaw = $false
    $paramIdx = 0
    $para = New-Object Text.StringBuilder
    $tag = New-Object Text.StringBuilder
    $form = New-Object Text.StringBuilder
    $cur = New-Atom

    $i = 0
    while ($i -lt $fmt.Length) {
        $ch = $fmt[$i]
        if ($req) {
            for ($k = 0; $k -lt 4; $k++) {
                if ($k -ne $keyIdx -and $ch -eq $br[$k]) {
                    throw ("Invalid character '" + $ch + "' at " + $i + " in format '" + $fmt + "'")
                }
            }
            if ($ch -eq '}' -or $ch -eq '>') {
                $cur.Tag = $tag.ToString()
                $paraStr = $para.ToString()
                $parts = @()
                if ($paraStr -ne '') {
                    $trimmed = $paraStr.TrimEnd([char]59)
                    if ($trimmed -ne '') { $parts = @($trimmed.Split([char]59)) }
                }
                if ($parts -contains '') { throw ("Invalid parameters in format '" + $fmt + "'") }
                $cur.ParametersKey = [string[]]$parts
                $cur.Format = $form.ToString()
                [void]$atoms.Add($cur)
                $tag.Clear(); $para.Clear(); $form.Clear()
                $req = $false; $readingParams = $false; $readingTag = $false
                $paramIdx = 0
                $cur = New-Atom
                $i++
                continue
            }
        }
        switch ([string]$ch) {
            '{' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '{' at " + $i + " in format '" + $fmt + "'") }
                $cur.AllParametersRequired = $false; $req = $true; $keyIdx = 1
            }
            '<' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '<' at " + $i + " in format '" + $fmt + "'") }
                $cur.AllParametersRequired = $true; $req = $true; $keyIdx = 3
            }
            '$' {
                if ($readingTag -or $readingRaw) { throw ("Invalid character '$' at " + $i + " in format '" + $fmt + "'") }
                if ($readingParams) {
                    if (-not $req) {
                        $cur.Format = $form.ToString()
                        $cur.Tag = $tag.ToString()
                        $cur.AllParametersRequired = $true
                        $cur.ParametersKey = [string[]]@($para.ToString())
                        $cur.Type = 'Parameter'
                        [void]$atoms.Add($cur)
                        $tag.Clear(); $para.Clear(); $form.Clear()
                        $readingParams = $false; $paramIdx = 0
                        $cur = New-Atom
                        $i++
                        continue
                    }
                    [void]$para.Append(';')
                } else {
                    [void]$form.Append('{' + $paramIdx + '}')
                    $paramIdx++
                }
                $readingParams = -not $readingParams
            }
            '#' {
                if ($readingTag -or $readingParams) { throw ("Invalid character '#' at " + $i + " in format '" + $fmt + "'") }
                if ($readingRaw) {
                    $cur.Format = $form.ToString()
                    $cur.Tag = $tag.ToString()
                    $cur.AllParametersRequired = $false
                    $cur.ParametersKey = [string[]]@()
                    $cur.Type = 'RawText'
                    [void]$atoms.Add($cur)
                    $tag.Clear(); $para.Clear(); $form.Clear()
                    $readingRaw = $false
                    $cur = New-Atom
                } else {
                    $readingRaw = $true
                }
            }
            ':' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character ':' at " + $i + " in format '" + $fmt + "'") }
                $readingTag = $true
            }
            '}' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '}' at " + $i + " in format '" + $fmt + "'") }
                throw ("Missing Left Bracket at " + $i + " in format '" + $fmt + "'")
            }
            '>' {
                if ($readingTag -or $readingRaw -or $readingParams) { throw ("Invalid character '>' at " + $i + " in format '" + $fmt + "'") }
                throw ("Missing Left Bracket at " + $i + " in format '" + $fmt + "'")
            }
            default {
                if ($readingParams) { [void]$para.Append($ch) }
                elseif ($readingTag) { [void]$tag.Append($ch) }
                else { [void]$form.Append($ch) }
            }
        }
        $i++
    }
    if ($req) { throw ("Missing right bracket in format '" + $fmt + "'") }

    $trailing = $form.ToString() + $tag.ToString() + $para.ToString()
    $tagged = @($atoms | Where-Object { $_.Tag -ne '' })
    $nodes = @{}
    foreach ($a in $tagged) {
        if ($nodes.ContainsKey($a.Tag)) { throw ("Duplicate tag '" + $a.Tag + "' in format '" + $fmt + "'") }
        $nodes[$a.Tag] = [pscustomobject]@{
            Atom = $a
            Deps = New-Object 'System.Collections.Generic.HashSet[object]'
            By   = New-Object 'System.Collections.Generic.HashSet[object]'
        }
    }
    foreach ($a in $tagged) {
        foreach ($pk in $a.ParametersKey) {
            if ($nodes.ContainsKey($pk)) {
                [void]$nodes[$pk].By.Add($nodes[$a.Tag])
                [void]$nodes[$a.Tag].Deps.Add($nodes[$pk])
            }
        }
    }
    $queue = New-Object 'System.Collections.Generic.Queue[object]'
    foreach ($n in $nodes.Values) { if ($n.Deps.Count -eq 0) { $queue.Enqueue($n) } }
    $before = New-Object 'System.Collections.Generic.List[object]'
    while ($queue.Count -gt 0) {
        $n = $queue.Dequeue()
        [void]$before.Add($n.Atom)
        foreach ($b in $n.By) {
            [void]$b.Deps.Remove($n)
            if ($b.Deps.Count -eq 0) { $queue.Enqueue($b) }
        }
    }
    if ($before.Count -ne $tagged.Count) { throw ("Circular parameter dependency in format '" + $fmt + "'") }

    $needed = @{}
    foreach ($a in $atoms) { foreach ($pk in $a.ParametersKey) { $needed[$pk] = 1 } }
    foreach ($a in $tagged) { $needed.Remove($a.Tag) }

    return [pscustomobject]@{
        Atoms    = $atoms
        Before   = $before
        Needed   = $needed
        Trailing = $trailing
    }
}

$list = @('$k1_capital${联盟名后缀}','$k1_short$$k2_short${联盟名后缀}','<$material$防具前缀><$type$后缀>','$founder_home$$founder_family_name$#氏#')
foreach ($f in $list) {
  try {
    $r = ConvertTo-Atoms $f
    Write-Output ("OK  " + $f + " -> atoms=" + $r.Atoms.Count + " needed=" + (($r.Needed.Keys) -join '|') + " trailing='" + $r.Trailing + "'")
    foreach ($a in $r.Atoms) { Write-Output ("     type=" + $a.Type + " fmt='" + $a.Format + "' keys=" + ($a.ParametersKey -join ',') + " tag='" + $a.Tag + "' req=" + $a.AllParametersRequired) }
  } catch { Write-Output ("ERR " + $f + " -> " + $_.Exception.Message) }
}
