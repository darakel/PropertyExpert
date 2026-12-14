$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$podmanSocket = ((podman info --format '{{.Host.RemoteSocket.Path}}') -replace '^unix://', '').Trim()
if ($LASTEXITCODE -ne 0 -or -not $podmanSocket.StartsWith('/')) {
    throw 'Could not resolve the Podman VM socket. Start the Podman machine and check podman info.'
}
podman run --pull=never --rm --network host --security-opt label=disable `
    --volume "${root}:/workspace" --volume 'propertyexpert-nuget:/root/.nuget/packages' `
    --volume "${podmanSocket}:/var/run/docker.sock" --workdir /workspace `
    -e "TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE=$podmanSocket" -e DOTNET_NOLOGO=1 `
    -e DOTNET_CLI_TELEMETRY_OPTOUT=1 mcr.microsoft.com/dotnet/sdk:11.0 `
    sh -ec 'mkdir -p /tmp/build; tar --exclude=.git --exclude=bin --exclude=obj --exclude=TestResults -cf - . | tar -xf - -C /tmp/build; cd /tmp/build; dotnet test --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory /workspace/TestResults --verbosity quiet'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
