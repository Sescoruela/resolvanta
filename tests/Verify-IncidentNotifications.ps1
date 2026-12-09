function Verify-IncidentNotificationsAndSummary([hashtable]$Fixture) {
    $base = $Fixture.Base
    $technician = $Fixture.Technician
    $client = $Fixture.Client
    $other = $Fixture.OtherClient
    $admin = $Fixture.Admin
    $notifications = '/api/incidencias/notificaciones'
    $unread = "$notifications/no-leidas"
    $panel = '/api/incidencias/panel'
    $clientBefore = (Send-Request $base $unread $client 200).unread
    $techBefore = (Send-Request $base $unread $technician 200).unread
    $colleagueBefore = (Send-Request $base $unread $Fixture.Colleague 200).unread
    $otherBefore = (Send-Request $base $unread $other 200).unread
    $panelBefore = Send-Request $base $panel $client 200
    $otherPanel = Send-Request $base $panel $other 200
    $internalPanel = Send-Request $base $panel $Fixture.Employee 200
    if (@($panelBefore.states).Count -ne 6 -or $null -eq $panelBefore.times) {
        throw 'El panel inicial no incluye los seis estados y los tiempos del cliente.'
    }

    $ticket = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Incidencia con avisos'; description = 'Datos ficticios para pruebas'
    }
    $path = "/api/incidencias/$($ticket.id)"
    $assigned = Send-Request $base "$path/asignar" $admin 200 @{ version = $ticket.version; assigneeId = $Fixture.TechnicianId }
    Send-Request $base "$path/asignar" $admin 200 @{ version = $assigned.version; assigneeId = $Fixture.TechnicianId } | Out-Null
    $techAssigned = @((Send-Request $base $notifications $technician 200).items | Where-Object incidentId -CEQ $ticket.id)
    if ($techAssigned.Count -ne 1 -or $techAssigned[0].kind -cne 'Assigned' -or
        (Send-Request $base $unread $technician 200).unread -ne ($techBefore + 1)) {
        throw 'La asignación no produjo exactamente un aviso para el técnico.'
    }

    $comment = Send-Request $base "$path/comentarios" $technician 201 @{ body = 'Respuesta pública exclusiva de la conversación' }
    Send-Request $base "$path/comentarios/$($comment.id)/editar" $technician 200 @{
        body = 'Cambio de texto sin aviso'; version = $comment.version
    } | Out-Null
    Send-Request $base "$path/comentarios" $technician 201 @{
        body = 'Nota interna que no debe notificar'; isInternal = $true
    } | Out-Null
    Send-Request $base "$path/comentarios" $Fixture.Colleague 201 @{ body = 'Respuesta para el técnico asignado' } | Out-Null
    $clientItems = @((Send-Request $base $notifications $client 200).items | Where-Object incidentId -CEQ $ticket.id)
    if ($clientItems.Count -ne 1 -or $clientItems[0].kind -cne 'Reply' -or $clientItems[0].code -cne $ticket.code -or
        ($clientItems[0] | ConvertTo-Json -Compress) -match 'Respuesta pública|nota interna|Cambio de texto' -or
        (Send-Request $base $unread $client 200).unread -ne ($clientBefore + 1) -or
        (Send-Request $base $unread $technician 200).unread -ne ($techBefore + 2)) {
        throw 'La conversación pública o interna generó avisos incorrectos.'
    }

    $noticePath = "$notifications/$($clientItems[0].id)/leer"
    Send-Request $base $noticePath $Fixture.Colleague 404 @{}
    Send-Request $base $noticePath $other 404 @{}
    Send-Request $base "$($notifications)?before=$($clientItems[0].id)" $Fixture.Colleague 404
    Send-Request $base $noticePath $client 400 @{} -WithoutCsrf
    Send-Request $base $noticePath $client 204 @{}
    $read = (Send-Request $base $notifications $client 200).items | Where-Object id -CEQ $clientItems[0].id
    Send-Request $base $noticePath $client 204 @{}
    $same = (Send-Request $base $notifications $client 200).items | Where-Object id -CEQ $clientItems[0].id
    if (!$read.readAt -or $same.readAt -ne $read.readAt -or
        (Send-Request $base $unread $client 200).unread -ne $clientBefore) {
        throw 'Marcar un aviso como leído no conservó la fecha y el contador en el reintento.'
    }

    $detail = Send-Request $base $path $technician 200
    $move = @{ version = $detail.version; status = 'InProgress' }
    $race = @(Send-ConcurrentPosts $base "$path/estado" @(
        @{ Client = $technician; Body = $move }, @{ Client = $technician; Body = $move }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '200,409') { throw 'El cambio simultáneo no produjo un único éxito.' }
    $current = ($race | Where-Object Status -EQ 200).Body
    $resolved = Send-Request $base "$path/estado" $technician 200 @{
        version = $current.version; status = 'Resolved'; detail = 'Solución de prueba'
    }
    $closed = Send-Request $base "$path/estado" $technician 200 @{
        version = $resolved.version; status = 'Closed'; detail = 'Evidencia interna del cierre'
    }
    $states = @((Send-Request $base $notifications $client 200).items |
        Where-Object { $_.incidentId -ceq $ticket.id -and $_.kind -ceq 'StatusChanged' })
    if ($states.Count -ne 3 -or ($states.status -join ',') -cne 'Closed,Resolved,InProgress' -or
        ($states | ConvertTo-Json -Compress) -match 'Solución de prueba|Evidencia interna') {
        throw 'Los cambios de estado no produjeron exactamente un aviso público por operación ganadora.'
    }
    if ((Send-Request $base $unread $other 200).unread -ne $otherBefore -or
        (Send-Request $base $unread $Fixture.Colleague 200).unread -ne $colleagueBefore) {
        throw 'Los avisos llegaron a destinatarios distintos de los aprobados.'
    }

    Invoke-TestSql @"
update resolvanta."Incidents" set
    "CreatedAt" = "ClosedAt" - interval '3 hours',
    "ResolvedAt" = "ClosedAt" - interval '1 hour'
where "Id" = '$($ticket.id)';
"@ | Out-Null
    $updated = Send-Request $base $panel $client 200
    $adminPanel = Send-Request $base $panel $admin 200
    if ($null -ne $adminPanel.times -or
        ($updated.states | Where-Object status -CEQ 'Closed').count -ne
            (($panelBefore.states | Where-Object status -CEQ 'Closed').count + 1)) {
        throw 'Los recuentos del cliente o el alcance del administrador son incorrectos.'
    }
    foreach ($metric in @(@{ Name = 'resolution'; Duration = 7200 }, @{ Name = 'closure'; Duration = 10800 })) {
        $baseline = $panelBefore.times.($metric.Name)
        $result = $updated.times.($metric.Name)
        $average = (([double]$baseline.averageSeconds * $baseline.sample) + $metric.Duration) / ($baseline.sample + 1)
        if ($result.sample -ne ($baseline.sample + 1) -or [Math]::Abs($result.averageSeconds - $average) -gt 0.01) {
            throw 'El promedio o su muestra no respetaron las fechas de la empresa.'
        }
    }
    if ((Send-Request $base $panel $other 200 | ConvertTo-Json -Depth 6 -Compress) -cne
        ($otherPanel | ConvertTo-Json -Depth 6 -Compress) -or
        (Send-Request $base $panel $Fixture.Employee 200 | ConvertTo-Json -Depth 6 -Compress) -cne
        ($internalPanel | ConvertTo-Json -Depth 6 -Compress)) {
        throw 'Los recuentos o los tiempos afectaron a una empresa o a un empleado ajeno.'
    }

    $fresh = Send-Request $base $path $technician 200
    Send-Request $base "$path/estado" $technician 200 @{
        version = $fresh.version; status = 'InProgress'; detail = 'Reapertura de prueba'
    } | Out-Null
    $reopened = Send-Request $base $panel $client 200
    if ($reopened.times.resolution.sample -ne $panelBefore.times.resolution.sample -or
        $reopened.times.closure.sample -ne $panelBefore.times.closure.sample) {
        throw 'La reapertura conservó fechas que ya no forman parte de la métrica.'
    }

    $beforeSelf = (Send-Request $base $unread $technician 200).unread
    $self = Send-Request $base '/api/incidencias' $technician 201 @{
        title = 'Autoasignación de prueba'; description = 'Datos ficticios'
    }
    Send-Request $base "/api/incidencias/$($self.id)/asignar" $technician 200 @{
        version = $self.version; assigneeId = $Fixture.TechnicianId
    } | Out-Null
    if ((Send-Request $base $unread $technician 200).unread -ne $beforeSelf) {
        throw 'Una autoasignación produjo un aviso.'
    }

    foreach ($index in 1..21) {
        Send-Request $base "$path/comentarios" $client 201 @{ body = "Confirmación de prueba $index" } | Out-Null
    }
    $first = Send-Request $base $notifications $technician 200
    if (@($first.items).Count -ne 20 -or !$first.nextBefore -or
        @($first.items | Where-Object incidentId -CNE $ticket.id).Count -ne 0) {
        throw 'No se respetó la primera página de avisos.'
    }
    $second = Send-Request $base "$($notifications)?before=$($first.nextBefore)" $technician 200
    if (!$second.items.Count -or @($second.items | Where-Object id -In $first.items.id).Count -ne 0) {
        throw 'La paginación de avisos repitió registros o perdió la página siguiente.'
    }

    'PASS: destinatarios, notas internas, contador, lectura, paginación y panel por ámbito.'
}
