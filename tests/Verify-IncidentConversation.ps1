function Verify-IncidentConversation([hashtable]$Fixture) {
    $base = $Fixture.Base
    $client = $Fixture.Client
    $colleague = $Fixture.Colleague
    $technical = $Fixture.Technician
    $otherClient = $Fixture.OtherClient
    $admin = $Fixture.Admin

    $former = Send-Request $base "/api/incidencias/$($Fixture.First.id)/historial?limit=100" $client 200
    if ('Resolved' -cnotin @($former.items | ForEach-Object { $_.newValues.status }) -or
        ($former | ConvertTo-Json -Depth 8 -Compress).Contains('Confirmado por soporte')) {
        throw 'El historial público perdió un estado anterior o expuso evidencia interna de cierre.'
    }

    $ticket = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Incidencia de conversación'; description = 'Datos ficticios para pruebas'
    }
    $path = "/api/incidencias/$($ticket.id)"
    $comments = "$path/comentarios"
    $history = "$path/historial"
    $original = 'Texto inicial visible y posteriormente editado'
    $internal = 'Nota exclusiva de soporte'
    $reply = 'Información adicional del compañero de empresa'

    Send-Request $base $comments $admin 404
    Send-Request $base $history $admin 404
    Send-Request $base $comments $otherClient 404
    Send-Request $base $history $otherClient 404
    Send-Request $base $comments $otherClient 404 @{ body = 'Intento fuera del ámbito' }
    Send-Request $base $comments $client 400 @{ body = 'Sin CSRF' } -WithoutCsrf
    Send-Request $base $comments $client 400 @{ body = ' ' }
    Send-Request $base $comments $client 403 @{ body = 'Intento de nota interna'; isInternal = $true }

    $public = Send-Request $base $comments $client 201 @{ body = $original }
    $private = Send-Request $base $comments $technical 201 @{ body = $internal; isInternal = $true }
    $peer = Send-Request $base $comments $colleague 201 @{ body = $reply }
    if (-not $public.version -or $public.body -cne $original -or -not $public.authorId -or
        -not $public.authorName -or $public.isInternal -or -not $private.isInternal) {
        throw 'La publicación no conservó la atribución, la versión y la visibilidad.'
    }
    $publicPath = "$comments/$($public.id)"
    $editPath = "$publicPath/editar"
    $privatePath = "$comments/$($private.id)"
    Send-Request $base $publicPath $colleague 200 | Out-Null
    Send-Request $base $privatePath $technical 200 | Out-Null
    Send-Request $base $privatePath $client 404
    Send-Request $base $privatePath $otherClient 404
    Send-Request $base "$privatePath/editar" $client 404 @{ body = 'Oculta'; version = $private.version }
    Send-Request $base $editPath $colleague 403 @{ body = 'El compañero no es autor'; version = $public.version }
    Send-Request $base $editPath $technical 403 @{ body = 'Soporte no es autor'; version = $public.version }

    $page1 = Send-Request $base ($comments + '?limit=1') $client 200
    $page2 = Send-Request $base ($comments + '?limit=1&offset=' + $page1.nextOffset) $client 200
    if (@($page1.items).Count -ne 1 -or $page1.items[0].id -cne $public.id -or $page1.nextOffset -ne 1 -or
        @($page2.items).Count -ne 1 -or $page2.items[0].id -cne $peer.id -or $null -ne $page2.nextOffset) {
        throw 'La paginación de conversación no excluyó la nota antes del límite.'
    }
    $techComments = Send-Request $base $comments $technical 200
    if (@($techComments.items).Count -ne 3 -or $private.id -cnotin @($techComments.items.id)) { throw 'Soporte no recibió la nota interna.' }

    $editedText = 'Texto actualizado por su autor'
    $edited = Send-Request $base $editPath $client 200 @{ body = $editedText; version = $public.version; isInternal = $true }
    if (-not $edited.editedAt -or $edited.body -cne $editedText -or $edited.version -eq $public.version -or $edited.isInternal) {
        throw 'La edición no conservó la visibilidad o la fecha y versión.'
    }
    Send-Request $base $editPath $client 409 @{ body = 'Versión obsoleta'; version = $public.version }

    $race = @(Send-ConcurrentPosts $base $editPath @(
        @{ Client = $client; Body = @{ body = 'Edición concurrente uno'; version = $edited.version } },
        @{ Client = $client; Body = @{ body = 'Edición concurrente dos'; version = $edited.version } }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '200,409') { throw 'La edición simultánea debe producir un éxito y un conflicto.' }
    $winner = ($race | Where-Object Status -eq 200).Body
    $persisted = Send-Request $base $publicPath $colleague 200
    if ($persisted.body -cne $winner.body -or $persisted.version -ne $winner.version) { throw 'No se conservó el cambio ganador.' }

    $publicHistory = Send-Request $base ($history + '?limit=100') $client 200
    $technicalHistory = Send-Request $base ($history + '?limit=100') $technical 200
    $publicJson = $publicHistory | ConvertTo-Json -Depth 8 -Compress
    $technicalEvents = @($technicalHistory.items | Where-Object { $_.commentId -ceq $public.id -and $_.kind -ceq 'CommentEdited' })
    if ($publicHistory.items[0].kind -cne 'Created' -or $publicHistory.items[0].newValues.status -cne 'New' -or
        $publicJson.Contains($internal) -or $publicJson.Contains($private.id) -or $publicJson.Contains($original) -or $publicJson.Contains($editedText) -or
        $technicalEvents.Count -ne 2 -or $technicalEvents[0].previousValues.body -cne $original -or
        $technicalEvents[1].previousValues.body -cne $editedText -or
        $technicalEvents[1].newValues.body -cne $winner.body -or
        $private.id -cnotin @($technicalHistory.items.commentId)) {
        throw 'El historial filtrado expuso un dato privado o no conservó las versiones y eventos correctos.'
    }
    $publicHistoryPage = Send-Request $base ($history + '?limit=3') $client 200
    if (@($publicHistoryPage.items).Count -ne 3 -or $publicHistoryPage.items[2].commentId -cne $peer.id -or $publicHistoryPage.nextOffset -ne 3) {
        throw 'El historial público cuenta eventos privados en la paginación.'
    }

    $current = Send-Request $base $path $technical 200
    $current = Send-Request $base "$path/estado" $technical 200 @{ version = $current.version; status = 'InProgress' }
    $current = Send-Request $base "$path/estado" $technical 200 @{ version = $current.version; status = 'Resolved'; detail = 'Solución de prueba' }
    Send-Request $base $comments $colleague 201 @{ body = 'La solución funciona' } | Out-Null
    $resolved = Send-Request $base $path $technical 200
    $closeRace = @(Send-ConcurrentPosts $base $comments @(
        @{ Client = $client; Body = @{ body = 'Respuesta simultánea al cierre' } },
        @{ Client = $technical; Path = "$path/estado"; Body = @{ version = $resolved.version; status = 'Closed'; detail = 'Comprobado por soporte' } }
    ))
    if ((($closeRace.Status | Sort-Object) -join ',') -notin @('200,409','201,409')) { throw 'Comentar y cerrar simultáneamente debe producir un conflicto.' }
    $afterRace = Send-Request $base $path $technical 200
    $racingComments = Send-Request $base $comments $technical 200
    if ($afterRace.status -eq 'Closed') {
        if ('Respuesta simultánea al cierre' -in @($racingComments.items.body)) { throw 'Un comentario se guardó junto con el cierre ganador.' }
    } else {
        if ($afterRace.status -cne 'Resolved' -or 'Respuesta simultánea al cierre' -notin @($racingComments.items.body)) {
            throw 'El estado o comentario no coincide con la escritura ganadora.'
        }
        Send-Request $base "$path/estado" $technical 200 @{ version = $afterRace.version; status = 'Closed'; detail = 'Comprobado por soporte' } | Out-Null
    }
    Send-Request $base $comments $client 200 | Out-Null
    Send-Request $base $history $client 200 | Out-Null
    Send-Request $base $comments $client 409 @{ body = 'Bloqueada tras cerrar' }
    Send-Request $base $editPath $client 409 @{ body = 'Edición cerrada'; version = $winner.version }

    $cancelled = "/api/incidencias/$($Fixture.Second.id)"
    Send-Request $base "$cancelled/comentarios" $technical 409 @{ body = 'Bloqueada tras cancelar'; isInternal = $true }
    'PASS: conversación, revisiones, visibilidad, historial y escrituras concurrentes.'
}
