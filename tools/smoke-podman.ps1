param([ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$ProjectName = 'propertyexpert')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location -LiteralPath $root
try {
    $idText = podman run --rm --network "${ProjectName}_default" --volume "${root}/tools:/tools:ro" `
        docker.io/library/python:3.13-slim python /tools/smoke.py http://api:8080
    if ($LASTEXITCODE -ne 0) { throw 'The assessment API smoke test failed.' }
    $id = [guid]$idText.Trim()
    Write-Output "API-Prüfungen bestanden. Auftrag: $id"

    $query = "SELECT count(*) FROM assessment.outbox WHERE request_id = '$id' AND status = 'Delivered'"
    $deadline = [DateTime]::UtcNow.AddSeconds(40)
    do {
        $delivered = podman compose -p $ProjectName exec -T db psql -U propertyexpert_migrator `
            -d propertyexpert -At -c $query 2>$null
        if ($LASTEXITCODE -eq 0 -and $delivered -eq '4') {
            Write-Output 'Webhook-Prüfung bestanden: 4 Events sind Delivered.'
            return
        }
        Start-Sleep -Seconds 1
    } while ([DateTime]::UtcNow -lt $deadline)

    throw "Für $id sind $delivered von 4 Webhooks zugestellt. Prüfe die Logs von worker und receiver."
}
finally {
    Pop-Location
}