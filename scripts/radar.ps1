#Requires -Version 5.1
<#
.SYNOPSIS
    Compila y levanta todo Radar en local con un solo comando: infraestructura, API, worker C#, worker Python y portal.

.DESCRIPTION
    Up (por defecto): dev-up.ps1 (SQL Server, Kafka, Azurite) -> dotnet build -> API (espera /health/ready) ->
    worker C# -> worker Python -> portal Angular. Cada proceso corre oculto y escribe en .logs/<nombre>.log;
    los PID quedan en .logs/pids.json.
    Stop: detiene los procesos de Radar. Con -Infra detiene también los contenedores (sin perder datos).
    Status: muestra qué está corriendo.

.PARAMETER Action
    Up, Stop o Status.

.PARAMETER Standalone
    Fuerza el Kafka y el Azurite propios de Radar (se pasa a dev-up.ps1).

.PARAMETER NoWeb
    No levanta el portal.

.PARAMETER NoPython
    No levanta el worker Python.

.PARAMETER Infra
    Con Stop, detiene también los contenedores.

.EXAMPLE
    ./scripts/radar.ps1
    ./scripts/radar.ps1 Status
    ./scripts/radar.ps1 Stop -Infra
#>
[CmdletBinding()]
param(
    [ValidateSet('Up', 'Stop', 'Status')][string]$Action = 'Up',
    [switch]$Standalone,
    [switch]$NoWeb,
    [switch]$NoPython,
    [switch]$Infra
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$logs = Join-Path $root '.logs'
$pidFile = Join-Path $logs 'pids.json'

function Get-Tracked {
    if (Test-Path $pidFile) { return @(Get-Content $pidFile -Raw | ConvertFrom-Json | ForEach-Object { $_ }) }
    return @()
}

function Test-Alive($processId) { [bool](Get-Process -Id $processId -ErrorAction SilentlyContinue) }

function Stop-Tracked {
    foreach ($item in Get-Tracked) {
        if (Test-Alive $item.pid) {
            & taskkill.exe /PID $item.pid /T /F | Out-Null
            Write-Host "  detenido $($item.name) (PID $($item.pid))"
        }
    }
    if (Test-Path $pidFile) { Remove-Item $pidFile -Force }
}

function Start-Radar($name, $file, $arguments, $workDir) {
    $out = Join-Path $logs "$name.log"
    $err = Join-Path $logs "$name.err.log"
    $process = Start-Process -FilePath $file -ArgumentList $arguments -WorkingDirectory $workDir -WindowStyle Hidden `
        -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
    Write-Host "  $name -> PID $($process.Id) (log: .logs\$name.log)"
    return [pscustomobject]@{ name = $name; pid = $process.Id }
}

function Wait-Http($url, $seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        try { if ((Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200) { return $true } } catch { Start-Sleep -Seconds 2 }
    }
    return $false
}

if ($Action -eq 'Status') {
    $tracked = Get-Tracked
    if (-not $tracked) { Write-Host 'No hay procesos de Radar registrados.'; return }
    foreach ($item in $tracked) {
        $state = if (Test-Alive $item.pid) { 'corriendo' } else { 'detenido' }
        Write-Host ('{0,-14} PID {1,-7} {2}' -f $item.name, $item.pid, $state)
    }
    return
}

if ($Action -eq 'Stop') {
    Write-Host 'Deteniendo Radar...'
    Stop-Tracked
    if ($Infra) {
        Push-Location $root
        try { docker compose --profile standalone stop } finally { Pop-Location }
    }
    return
}

New-Item -ItemType Directory -Force $logs | Out-Null
Stop-Tracked

Write-Host '1/6 Infraestructura (SQL Server, Kafka, Azurite)'
$infraArgs = @{ }
if ($Standalone) { $infraArgs.Standalone = $true }
$ErrorActionPreference = 'Continue'
& (Join-Path $PSScriptRoot 'dev-up.ps1') @infraArgs
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { throw 'dev-up.ps1 falló.' }

Write-Host '2/6 Compilando'
Push-Location $root
try {
    dotnet build Radar.slnx --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'La compilación falló.' }
} finally { Pop-Location }

$tracked = @()
Write-Host '3/6 API'
$tracked += Start-Radar 'api' 'dotnet' 'run --project src/Radar.Api --no-build' $root
ConvertTo-Json -InputObject @($tracked) | Set-Content $pidFile
if (-not (Wait-Http 'http://localhost:5160/health/ready' 120)) {
    throw 'La API no quedó lista en 120 s; revisa .logs\api.err.log y .logs\api.log.'
}

Write-Host '4/6 Worker C#'
$tracked += Start-Radar 'worker' 'dotnet' 'run --project src/Radar.Worker --no-build' $root

Write-Host '5/6 Worker Python'
if ($NoPython) {
    Write-Host '  omitido (-NoPython)'
} elseif (-not (Get-Command python -ErrorAction SilentlyContinue)) {
    Write-Warning 'No hay python en el PATH: se omiten las fuentes del perfil Python (INTERPOL).'
} else {
    $pyDir = Join-Path $root 'workers\python'
    & python -c 'import radar_worker' 2>$null
    if ($LASTEXITCODE -ne 0) { & python -m pip install -q -e $pyDir }
    $env:RADAR_PYTHON_ALLOW_DEV_STORAGE = 'true'
    $tracked += Start-Radar 'worker-python' 'python' '-m radar_worker' $pyDir
}

Write-Host '6/6 Portal'
if ($NoWeb) {
    Write-Host '  omitido (-NoWeb)'
} else {
    $webDir = Join-Path $root 'web'
    Push-Location $webDir
    try { pnpm install --frozen-lockfile } finally { Pop-Location }
    $tracked += Start-Radar 'web' 'cmd.exe' '/c pnpm start' $webDir
}

ConvertTo-Json -InputObject @($tracked) | Set-Content $pidFile

Write-Host ''
Write-Host 'Radar levantado:'
Write-Host '  Swagger : http://localhost:5160/swagger'
if (-not $NoWeb) { Write-Host '  Portal  : http://localhost:4300 (tarda unos segundos en compilar)' }
Write-Host '  Estado  : ./scripts/radar.ps1 Status'
Write-Host '  Detener : ./scripts/radar.ps1 Stop   (agrega -Infra para parar también los contenedores)'



