param(
    [ValidateRange(1, 65535)]
    [int]$LocalPort = 18080
)

$ErrorActionPreference = 'Stop'
$machines = podman machine inspect | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $machines) {
    throw 'Die Podman-Maschine ist nicht verfügbar.'
}

$machine = @($machines)[0]
$ssh = $machine.SSHConfig
$remoteUser = if ($machine.Rootful) { 'root' } else { $ssh.RemoteUsername }
$knownHosts = Join-Path ([System.IO.Path]::GetTempPath()) 'propertyexpert-podman-hosts'
$location = "127.0.0.1:${LocalPort}:127.0.0.1:8080"

Write-Output "Swagger im Browser öffnen: http://127.0.0.1:$LocalPort/swagger/index.html"
Write-Output 'Dieses Fenster für die Dauer der Demo offen lassen. Strg+C beendet den Tunnel.'
& ssh.exe -N -T -o BatchMode=yes -o ExitOnForwardFailure=yes -o StrictHostKeyChecking=accept-new `
    -o "UserKnownHostsFile=$knownHosts" -i $ssh.IdentityPath -p $ssh.Port -L $location "$remoteUser@127.0.0.1"