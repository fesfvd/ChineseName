$j = Get-Content -Raw -Encoding UTF8 'E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用/Tools/audit/name_quality_W_西幻_写实.json' | ConvertFrom-Json
$vs = @($j.violations | Where-Object { $_.Generator -eq 'alliance_name' -and $_.Name -eq '阳绛血盟' -and $_.Name -ne '' })
"vs count=$($vs.Count) type=$($vs.GetType().Name)"
$rules = @($vs | ForEach-Object { $_.Rule } | Where-Object { $_ } | Select-Object -Unique)
"rules count=$($rules.Count) val=[$($rules -join ',')]"
$e = @($null | Where-Object { $_ })
"nullpipe count=$($e.Count)"
