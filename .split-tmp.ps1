param([string]$Root)
$u = New-Object Text.UTF8Encoding($false)
$typeRx = '^(public|internal)\s+(?:(?:sealed|abstract|static|readonly|partial|file)\s+)*(?:class|record(?:\s+struct)?|interface|enum|struct)\s+(\w+)'
$list = Get-Content (Join-Path $Root 'tests\Radar.ArchitectureTests\Architecture\FileLayoutKnown.txt') | Where-Object { $_ -and $_ -notmatch '^#' }
foreach ($rel in $list) {
    $path = Join-Path $Root $rel
    $lines = [IO.File]::ReadAllText($path).Replace("`r`n", "`n").Split("`n")
    $ns = ($lines | Select-String '^namespace\s+[\w.]+;' | Select-Object -First 1).LineNumber - 1
    $header = ($lines[0..$ns] -join "`n") + "`n"
    $starts = @()
    for ($i = $ns + 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match $typeRx) {
            $nm = $Matches[2]; $s = $i
            while ($s - 1 -gt $ns -and $lines[$s - 1] -match '^(///|\[|//)') { $s-- }
            $starts += [pscustomobject]@{ Start = $s; Name = $nm }
        }
    }
    $pre = ($lines[($ns + 1)..($starts[0].Start - 1)] -join '').Trim()
    if ($pre) { Write-Warning "$rel has leading content: $pre" }
    $dir = Split-Path $path
    $base = [IO.Path]::GetFileNameWithoutExtension($path)
    for ($k = 0; $k -lt $starts.Count; $k++) {
        $end = if ($k + 1 -lt $starts.Count) { $starts[$k + 1].Start - 1 } else { $lines.Count - 1 }
        $body = ($lines[$starts[$k].Start..$end] -join "`n").Trim()
        [IO.File]::WriteAllText((Join-Path $dir ($starts[$k].Name + '.cs')), $header + "`n" + $body + "`n", $u)
    }
    "$rel -> $($starts.Name -join ', ')"
}
