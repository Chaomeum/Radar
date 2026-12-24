#Requires -Version 5.1
<#
.SYNOPSIS
    Levanta la infraestructura local de Radar.

.DESCRIPTION
    1. Crea .env a partir de .env.example, con una clave aleatoria de SQL Server, si todavía no existe.
    2. Si no encuentra el Kafka (localhost:9094) y el Azurite (localhost:10000) compartidos de forensic-hub,
       levanta los propios de Radar (perfil standalone).
    3. Levanta la base de datos radar (contenedor radar-db) y espera a que esté sana.
    La API crea el esquema y carga el catálogo al arrancar.

.PARAMETER Standalone
    Fuerza el Kafka y el Azurite propios de Radar aunque estén los compartidos.

.EXAMPLE
    ./scripts/dev-up.ps1
#>
[CmdletBinding()]
param(
    [switch] $Standalone
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $root '.env'
$example = Join-Path $root '.env.example'

function Test-Port([string] $HostName, [int] $Port) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $connect = $client.BeginConnect($HostName, $Port, $null, $null)
        return $connect.AsyncWaitHandle.WaitOne(1500) -and $client.Connected
    }
    catch {
        return $false
    }
    finally {
        $client.Close()
    }
}

function New-DevPassword {
    $alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'.ToCharArray()
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $chars = foreach ($b in $bytes) { $alphabet[$b % $alphabet.Length] }
    # Upper case, lower case, digit and symbol: the password policy of SQL Server.
    return 'Rd-' + (-join $chars) + 'a9'
}

if (-not (Test-Path $envFile)) {
    $content = [System.IO.File]::ReadAllText($example)
    $content = $content.Replace('RADAR_DB_PASSWORD=Cambia-esta-clave-1', 'RADAR_DB_PASSWORD=' + (New-DevPassword))
    [System.IO.File]::WriteAllText($envFile, $content, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host 'Creé .env con una clave aleatoria para SQL Server.' -ForegroundColor Green
}

$arguments = @('compose', '--project-directory', $root, '-f', (Join-Path $root 'compose.yaml'))
$sharedKafka = Test-Port 'localhost' 9094
$sharedAzurite = Test-Port 'localhost' 10000
if ($Standalone -or -not ($sharedKafka -and $sharedAzurite)) {
    if (-not $Standalone -and ($sharedKafka -or $sharedAzurite)) {
        throw 'Solo uno de Kafka (9094) y Azurite (10000) responde: levanta la infraestructura de forensic-hub completa o detenla y usa -Standalone.'
    }

    Write-Host 'Uso el Kafka y el Azurite propios de Radar (perfil standalone).' -ForegroundColor Yellow
    $arguments += @('--profile', 'standalone')
}
else {
    Write-Host 'Uso el Kafka (localhost:9094) y el Azurite (localhost:10000) compartidos de forensic-hub.' -ForegroundColor Green
}

$arguments += @('up', '-d', '--wait')
& docker @arguments
if ($LASTEXITCODE -ne 0) {
    throw "docker compose terminó con el código $LASTEXITCODE."
}

Write-Host ''
Write-Host 'Infraestructura lista. Siguientes pasos (cada uno en su terminal):' -ForegroundColor Green
Write-Host '  dotnet run --project src/Radar.Api      # http://localhost:5160/swagger'
Write-Host '  dotnet run --project src/Radar.Worker   # OFAC, ONU, SUNAT y medios adversos'
