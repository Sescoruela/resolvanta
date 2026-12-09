function Verify-AiEvaluation([string]$Base, [hashtable]$Fixture, [Guid]$NoSourceId) {
    $technician = $Fixture.Technician
    $path = '/api/incidencias/ia/evaluacion'
    Send-Request $Base $path $Fixture.Client 403
    Send-Request $Base $path $Fixture.Admin 403
    Send-Request $Base "$($path)?days=8" $technician 400
    Invoke-TestSql @"
insert into resolvanta."AiProposalAttempts" ("Id", "IncidentId", "Provider", "Model", "StartedAt", "Outcome")
values ('$([Guid]::NewGuid())', '$NoSourceId', 'OpenAI', 'resolvanta-muestra-antigua', now() - interval '10 days', 'NoSources');
"@ | Out-Null
    $weekly = Send-Request $Base "$($path)?days=7" $technician 200
    $monthly = Send-Request $Base "$($path)?days=30" $technician 200
    if (@($weekly.models).Count -ne 2 -or @($monthly.models).Count -ne 3 -or
        ([DateTimeOffset]$weekly.until - [DateTimeOffset]$weekly.since).TotalDays -ne 7 -or
        ([DateTimeOffset]$monthly.until - [DateTimeOffset]$monthly.since).TotalDays -ne 30) {
        throw 'El informe no separó periodos o modelos.'
    }

    $manual = $weekly.models | Where-Object model -CEQ 'resolvanta-modelo-ficticio'
    if ($manual.attempts -ne 8 -or $manual.outcomes.ready -ne 6 -or $manual.outcomes.noSources -ne 1 -or
        $manual.outcomes.failed -ne 1 -or $manual.reviews.manualAccepted -ne 1 -or
        $manual.reviews.manualCorrected -ne 1 -or $manual.reviews.discarded -ne 1 -or $manual.reviews.superseded -ne 1 -or
        $manual.latency.samples -ne 8 -or $null -eq $manual.latency.averageMs -or
        $manual.input.samples -ne 6 -or $manual.input.tokens -ne 480 -or
        $manual.output.samples -ne 6 -or $manual.output.tokens -ne 72) {
        throw "Las métricas de los intentos manuales son incorrectas: $($manual | ConvertTo-Json -Depth 5 -Compress)"
    }

    $automatic = $weekly.models | Where-Object model -CEQ 'resolvanta-otro-modelo'
    if ($automatic.attempts -ne 8 -or $automatic.outcomes.ready -ne 6 -or $automatic.outcomes.noSources -ne 1 -or
        $automatic.outcomes.interrupted -ne 1 -or $automatic.reviews.autoPending -ne 1 -or
        $automatic.reviews.autoAccepted -ne 1 -or $automatic.reviews.autoNeedsCorrection -ne 1 -or
        $automatic.latency.samples -ne 7 -or $automatic.input.samples -ne 7 -or $automatic.input.tokens -ne 560 -or
        $automatic.output.samples -ne 6 -or $automatic.output.tokens -ne 72) {
        throw "Las métricas de los intentos con envío directo son incorrectas: $($automatic | ConvertTo-Json -Depth 5 -Compress)"
    }

    $historical = $monthly.models | Where-Object model -CEQ 'resolvanta-muestra-antigua'
    if ($historical.attempts -ne 1 -or $historical.input.samples -ne 0 -or $historical.output.samples -ne 0 -or
        $null -ne $historical.input.tokens -or $null -ne $historical.output.tokens -or $null -ne $historical.latency.averageMs) {
        throw 'El informe presentó datos ausentes como si fueran mediciones de cero.'
    }

    $json = $monthly | ConvertTo-Json -Depth 8 -Compress
    if ($json -match 'higrómetro|Borrador del proveedor|cliente@example\.test|incidentId|sourceData|reviewedById') {
        throw 'El informe incluyó contenido o identificadores de incidencias y solicitantes.'
    }
    'PASS: métricas por modelo y periodo, revisiones diferenciadas, reintentos y muestras con datos ausentes.'
}
