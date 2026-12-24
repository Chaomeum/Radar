<#
.SYNOPSIS
  LOCAL-ONLY load harness for the Radar API (WP-29, PERF-015). Never point it at a shared or remote environment.
.DESCRIPTION
  Creates screenings with fictitious subjects and reads them back with N concurrent workers, then prints p50/p95/max
  latency per operation and compares them with the provisional capacity target (D-4: p95 < 500 ms at 20 concurrent).
  It refuses any base URL whose host is not localhost/127.0.0.1. The QA baseline (B0-B6) needs written authorisation
  from the VM owner and is out of scope for this script: see docs/performance.md.
.EXAMPLE
  .\tests\perf\Run-LocalLoad.ps1 -Concurrency 20 -Requests 200
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://localhost:5160',
    [string]$Tenant = 'demo-a',
    [int]$Concurrency = 20,
    [int]$Requests = 200,
    [double]$P95TargetMs = 500
)

$ErrorActionPreference = 'Stop'
$uri = [Uri]$BaseUrl
if ($uri.Host -notin @('localhost', '127.0.0.1', '::1', '[::1]')) {
    throw "Refusing to run against '$($uri.Host)': this harness is local-only (see docs/performance.md)."
}

$worker = {
    param($BaseUrl, $Tenant, $Count, $Offset)
    $headers = @{ 'X-Radar-Tenant' = $Tenant }
    $samples = New-Object System.Collections.Generic.List[object]
    for ($i = 0; $i -lt $Count; $i++) {
        $body = @{
            externalReference = "perf-$Offset-$i"
            subject = @{ name = "PERF SUBJECT $Offset $i"; type = 'Company'; country = 'PE'; taxId = ('9' + ('{0:D10}' -f (($Offset * 100000) + $i))) }
        } | ConvertTo-Json -Depth 4
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $created = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/v1/screenings" -Headers $headers -ContentType 'application/json' -Body $body
        $samples.Add([pscustomobject]@{ Op = 'create'; Ms = $sw.Elapsed.TotalMilliseconds })
        $sw.Restart()
        $null = Invoke-RestMethod -Method Get -Uri "$BaseUrl/api/v1/screenings/$($created.id)" -Headers $headers
        $samples.Add([pscustomobject]@{ Op = 'read'; Ms = $sw.Elapsed.TotalMilliseconds })
    }
    $samples
}

function Get-Percentile($values, [double]$p) {
    $sorted = @($values | Sort-Object)
    if ($sorted.Count -eq 0) { return 0 }
    $sorted[[Math]::Min($sorted.Count - 1, [int][Math]::Ceiling($p * $sorted.Count) - 1)]
}

$perWorker = [Math]::Max(1, [int][Math]::Ceiling($Requests / $Concurrency))
$jobs = 1..$Concurrency | ForEach-Object { Start-Job -ScriptBlock $worker -ArgumentList $BaseUrl, $Tenant, $perWorker, $_ }
$samples = $jobs | Wait-Job | Receive-Job
$jobs | Remove-Job

$failed = $false
foreach ($op in 'create', 'read') {
    $ms = $samples | Where-Object Op -eq $op | ForEach-Object Ms
    $p95 = Get-Percentile $ms 0.95
    '{0,-7} n={1,-5} p50={2,7:F1} ms  p95={3,7:F1} ms  max={4,7:F1} ms' -f $op, @($ms).Count, (Get-Percentile $ms 0.5), $p95, (($ms | Measure-Object -Maximum).Maximum)
    if ($p95 -ge $P95TargetMs) { $failed = $true }
}

if ($failed) { Write-Warning "p95 is above the provisional target of $P95TargetMs ms."; exit 1 }
Write-Host "Within the provisional target (p95 < $P95TargetMs ms at $Concurrency concurrent)."