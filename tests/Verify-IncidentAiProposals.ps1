function Wait-TestAiProposal([string]$Base, [string]$Path, [Microsoft.PowerShell.Commands.WebRequestSession]$Client,
    [string]$Expected) {
    for ($i = 0; $i -lt 50; $i++) {
        $proposal = Send-Request $Base $Path $Client 200
        if ($proposal.status -eq $Expected) { return $proposal }
        if ($proposal.status -notin @('Idle', 'Queued', 'Running')) {
            throw "Se esperaba $Expected y la propuesta quedó en $($proposal.status)."
        }
        Start-Sleep -Milliseconds 150
    }
    throw "La propuesta no alcanzó $Expected."
}

function Verify-IncidentAiProposals([hashtable]$Fixture) {
    $base = $Fixture.Base
    $technician = $Fixture.Technician
    $client = $Fixture.Client
    $library = '/api/conocimiento/gestion'
    $ready = Join-Path $scratch 'proposal-stub.port'
    $captured = Join-Path $scratch 'proposal-stub.jsonl'
    $approved = 'Sigue el procedimiento de calibración del higrómetro.'
    $sourceId = Publish-TestArticle $base $technician @{
        title = 'Manual de higrómetro'; body = 'La calibración del higrómetro se realiza en el menú de ajustes.'
        autoReply = $approved; audience = 'Client'; clientCompanyId = $Fixture.First.clientCompanyId
    }
    $foreign = Publish-TestArticle $base $technician @{
        title = 'Higrómetro externo'; body = 'Contenido exclusivo de la segunda empresa'
        autoReply = 'Respuesta que no debe salir'; audience = 'Client'; clientCompanyId = $Fixture.Second.clientCompanyId
    }
    $internal = Publish-TestArticle $base $technician @{
        title = 'Higrómetro interno'; body = 'Contenido reservado solo para personal'; audience = 'Internal'
    }
    $emptyReport = Send-Request $base '/api/incidencias/ia/evaluacion' $technician 200
    if (@($emptyReport.models).Count -ne 0) { throw 'El informe insinuó datos de evaluación anteriores a la primera propuesta.' }
    $acceptedCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro'; description = 'higrómetro' }
    $manualCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro complejo'; description = 'higrómetro' }
    $discardCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro'; description = 'higrómetro' }
    $noSource = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Pseudolepturus'; description = 'glossolalia' }
    $failedCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro prueba-error'; description = 'higrómetro' }
    $staleCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro'; description = 'higrómetro' }
    $recoverCase = Send-Request $base '/api/incidencias' $client 201 @{ title = 'Higrómetro'; description = 'higrómetro' }

    $endpoint = Start-TestAiProvider $ready $captured
    try {
        Set-TestEnvironment 'Ai__Provider' 'OpenAI'
        Set-TestEnvironment 'Ai__Model' 'resolvanta-modelo-ficticio'
        Set-TestEnvironment 'Ai__ApiKey' ([Guid]::NewGuid().ToString('N'))
        Set-TestEnvironment 'Ai__DevelopmentEndpoint' $endpoint
        Set-TestEnvironment 'Ai__RequestsPerMinute' '60'
        Set-TestEnvironment 'Ai__MaxOutputTokens' '500'
        Set-TestEnvironment 'Ai__TimeoutSeconds' '5'
        Set-TestEnvironment 'Ai__AutoReplyEnabled' 'false'
        $enabled = Start-Api 'proposal-manual' '1.00:00:00' '01:00:00' '08:00:00'
        $manualProcess = $processes[$processes.Count - 1]
        $manual = "/api/incidencias/$($manualCase.id)/ia/propuesta"
        Send-Request $enabled $manual $client 403
        Send-Request $enabled $manual $Fixture.Admin 403
        Send-Request $enabled "$manual/generar" $technician 400 @{} -WithoutCsrf
        Send-Request $enabled "$manual/generar" $technician 202 @{} | Out-Null
        $proposal = Wait-TestAiProposal $enabled $manual $technician 'Ready'
        if ($proposal.impact -ne 'Low' -or $proposal.urgency -ne 'Low' -or
            $proposal.summary -cne 'Resumen de prueba.' -or $proposal.draft -cne 'Borrador del proveedor.' -or
            $proposal.sources.Count -ne 1 -or $proposal.sources[0].id -cne $sourceId -or
            $proposal.sources[0].number -ne 1 -or $proposal.inputTokens -ne 80) {
            throw 'La propuesta de soporte no incluyó los datos esperados.'
        }
        $comments = "/api/incidencias/$($manualCase.id)/comentarios"
        if (@((Send-Request $enabled $comments $client 200).items).Count) { throw 'El borrador se publicó antes de revisarlo.' }
        $published = Send-ConcurrentPosts $enabled "$manual/enviar" @(
            @{ Client = $technician; Body = @{ version = $proposal.version; body = 'Texto revisado por soporte.' } },
            @{ Client = $technician; Body = @{ version = $proposal.version; body = 'Texto revisado por soporte.' } }
        )
        if ((($published.Status | Sort-Object) -join ',') -cne '204,409') { throw 'Los envíos simultáneos publicaron más de una respuesta.' }
        $reply = @((Send-Request $enabled $comments $client 200).items)
        if ($reply.Count -ne 1 -or $reply[0].body -cne 'Texto revisado por soporte.' -or $reply[0].isAutomated -or
            $reply[0].sources[0].number -ne 1 -or $reply[0].sources[0].id -cne $sourceId) {
            throw 'La respuesta revisada perdió el texto o la cita.'
        }
        Wait-TestAiProposal $enabled $manual $technician 'Sent' | Out-Null
        $accepted = "/api/incidencias/$($acceptedCase.id)/ia/propuesta"
        Send-Request $enabled "$accepted/generar" $technician 202 @{} | Out-Null
        $unchanged = Wait-TestAiProposal $enabled $accepted $technician 'Ready'
        Send-Request $enabled "$accepted/enviar" $technician 204 @{ version = $unchanged.version; body = $unchanged.draft }

        $discard = "/api/incidencias/$($discardCase.id)/ia/propuesta"
        Send-Request $enabled "$discard/generar" $technician 202 @{} | Out-Null
        $discarded = Wait-TestAiProposal $enabled $discard $technician 'Ready'
        Send-Request $enabled "$discard/generar" $technician 202 @{ version = $discarded.version } | Out-Null
        $discarded = Wait-TestAiProposal $enabled $discard $technician 'Ready'
        Send-Request $enabled "$discard/descartar" $technician 204 @{ version = $discarded.version }
        Wait-TestAiProposal $enabled $discard $technician 'Discarded' | Out-Null
        $empty = "/api/incidencias/$($noSource.id)/ia/propuesta"
        Send-Request $enabled "$empty/generar" $technician 202 @{} | Out-Null
        Wait-TestAiProposal $enabled $empty $technician 'NoSources' | Out-Null

        $retry = "/api/incidencias/$($failedCase.id)/ia/propuesta"
        Send-Request $enabled "$retry/generar" $technician 202 @{} | Out-Null
        $failed = Wait-TestAiProposal $enabled $retry $technician 'Failed'
        Send-Request $enabled "/api/incidencias/$($failedCase.id)/editar" $client 200 @{
            version = $failedCase.version; title = 'Higrómetro'; description = 'higrómetro'
        } | Out-Null
        Send-Request $enabled "$retry/generar" $technician 202 @{ version = $failed.version } | Out-Null
        Wait-TestAiProposal $enabled $retry $technician 'Ready' | Out-Null

        $stale = "/api/incidencias/$($staleCase.id)/ia/propuesta"
        Send-Request $enabled "$stale/generar" $technician 202 @{} | Out-Null
        $outdated = Wait-TestAiProposal $enabled $stale $technician 'Ready'
        Send-Request $enabled "/api/incidencias/$($staleCase.id)/comentarios" $client 201 @{ body = 'Añadí contexto.' } | Out-Null
        Send-Request $enabled "$stale/enviar" $technician 409 @{ version = $outdated.version; body = 'Borrador antiguo.' }

        Stop-Process -Id $manualProcess.Id
        $manualProcess.WaitForExit()
        $claim = [Guid]::NewGuid()
        Invoke-TestSql @"
insert into resolvanta."AiProposalAttempts" ("Id", "IncidentId", "Provider", "Model", "StartedAt", "Outcome")
values ('$claim', '$($recoverCase.id)', 'OpenAI', 'resolvanta-otro-modelo', now() - interval '3 minutes', 'Running');
insert into resolvanta."IncidentAiProposals" ("IncidentId", "Status", "Automatic", "UpdatedAt", "ClaimId", "CurrentAttemptId")
values ('$($recoverCase.id)', 'Running', false, now() - interval '3 minutes', '$claim', '$claim');
"@ | Out-Null
        Set-TestEnvironment 'Ai__Model' 'resolvanta-otro-modelo'
        Set-TestEnvironment 'Ai__AutoReplyEnabled' 'true'
        $enabled = Start-Api 'proposal-auto' '1.00:00:00' '01:00:00' '08:00:00'
        Wait-TestAiProposal $enabled "/api/incidencias/$($recoverCase.id)/ia/propuesta" $technician 'Ready' | Out-Null

        $automatic = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro sencillo'; description = 'higrómetro' }
        $automaticPath = "/api/incidencias/$($automatic.id)"
        $autoEndpoint = "$automaticPath/ia/propuesta"
        $sent = Wait-TestAiProposal $enabled $autoEndpoint $technician 'AutoSent'
        $autoReply = @((Send-Request $enabled "$automaticPath/comentarios" $client 200).items)
        if ($autoReply.Count -ne 1 -or $autoReply[0].body -cne $approved -or !$autoReply[0].isAutomated -or
            $autoReply[0].sources[0].id -cne $sourceId -or $autoReply[0].id -cne $sent.replyCommentId -or
            (Send-Request $enabled $automaticPath $client 200).status -cne 'New') {
            throw 'El envío automático no conservó la respuesta preaprobada, la fuente o el estado original.'
        }
        Send-Request $enabled "$autoEndpoint/revisar" $technician 204 @{ version = $sent.version }
        Send-Request $enabled "$autoEndpoint/revisar" $technician 409 @{ version = $sent.version }
        $reviewed = Wait-TestAiProposal $enabled $autoEndpoint $technician 'Reviewed'
        if (!$reviewed.reviewedAt) { throw 'La revisión posterior no quedó registrada.' }

        $complex = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro complejo'; description = 'higrómetro' }
        Wait-TestAiProposal $enabled "/api/incidencias/$($complex.id)/ia/propuesta" $technician 'Ready' | Out-Null
        $insufficient = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro insuficiente'; description = 'higrómetro' }
        Wait-TestAiProposal $enabled "/api/incidencias/$($insufficient.id)/ia/propuesta" $technician 'NoSources' | Out-Null
        foreach ($case in @($complex, $insufficient)) {
            if (@((Send-Request $enabled "/api/incidencias/$($case.id)/comentarios" $client 200).items).Count) {
                throw 'El flujo directo publicó un caso complejo o insuficiente.'
            }
        }

        $corrected = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro sencillo'; description = 'higrómetro' }
        $correctedPath = "/api/incidencias/$($corrected.id)/ia/propuesta"
        $toCorrect = Wait-TestAiProposal $enabled $correctedPath $technician 'AutoSent'
        Send-Request $enabled "$correctedPath/revisar" $technician 204 @{ version = $toCorrect.version; needsCorrection = $true }
        $decision = Wait-TestAiProposal $enabled $correctedPath $technician 'Reviewed'
        if (!$decision.reviewNeedsCorrection) { throw 'La revisión automática perdió la necesidad de corrección.' }

        $pending = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro sencillo'; description = 'higrómetro' }
        Wait-TestAiProposal $enabled "/api/incidencias/$($pending.id)/ia/propuesta" $technician 'AutoSent' | Out-Null

        $partial = Send-Request $enabled '/api/incidencias' $client 201 @{ title = 'Higrómetro complejo sinconsumo'; description = 'higrómetro' }
        Wait-TestAiProposal $enabled "/api/incidencias/$($partial.id)/ia/propuesta" $technician 'Ready' | Out-Null

        Verify-AiEvaluation $enabled $Fixture $noSource.id

        $payloads = @(Get-Content -LiteralPath $captured | ForEach-Object { $_ | ConvertFrom-Json })
        foreach ($payload in $payloads) {
            $input = $payload.input | ConvertFrom-Json
            if ($payload.text.format.name -cne 'incident_proposal' -or
                @($input.sources).Count -ne 1 -or $input.sources[0].title -cne 'Manual de higrómetro' -or
                ($input | ConvertTo-Json -Depth 6 -Compress) -match 'Higrómetro externo|Higrómetro interno|Respuesta que no debe salir') {
                throw 'La llamada estructurada incluyó fuentes ajenas al solicitante.'
            }
        }
        $recoverPath = "/api/incidencias/$($recoverCase.id)"
        $recovered = Send-Request $enabled "$recoverPath/ia/propuesta" $technician 200
        $source = Send-Request $enabled "$library/$sourceId" $technician 200
        Send-Request $enabled "$library/$sourceId/archivar" $technician 200 @{ version = $source.version } | Out-Null
        Send-Request $enabled "$recoverPath/ia/propuesta/enviar" $technician 409 @{
            version = $recovered.version; body = 'La fuente ya no está disponible.'
        }
        if (@((Send-Request $enabled "$recoverPath/comentarios" $client 200).items).Count) {
            throw 'Se publicó una respuesta cuya fuente había sido archivada.'
        }

        if ($foreign -in $proposal.sources.id -or $internal -in $proposal.sources.id) {
            throw 'Una fuente privada apareció en una propuesta para el cliente.'
        }
        $autoProcess = $processes[$processes.Count - 1]
        Stop-Process -Id $autoProcess.Id
        $autoProcess.WaitForExit()
        dotnet ef database update AddKnowledgeArticles --project src/Resolvanta.Web --configuration Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'La migración de vuelta no conservó la autoría de la respuesta automática.' }
        dotnet ef database update --project src/Resolvanta.Web --configuration Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo reaplicar la migración después de una respuesta automática.' }
        $preserved = @((Send-Request $base "$automaticPath/comentarios" $client 200).items)
        if ($preserved.Count -ne 1 -or $preserved[0].body -cne $approved -or !$preserved[0].isAutomated -or
            $preserved[0].authorName -cne 'Asistente de Resolvanta') {
            throw 'La reversión y la reaplicación no conservaron el mensaje o su autoría.'
        }
    } finally {
        Set-TestEnvironment 'Ai__Provider' 'Disabled'
        foreach ($key in @('Model', 'ApiKey', 'DevelopmentEndpoint', 'RequestsPerMinute', 'MaxOutputTokens', 'TimeoutSeconds', 'AutoReplyEnabled')) {
            Set-TestEnvironment "Ai__$key" $null
        }
    }
    'PASS: propuesta revisable, envío directo auditado, descarte, reintento, aislamiento y recuperación de cola.'
}
