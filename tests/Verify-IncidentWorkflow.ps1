function Invoke-TestSql([string]$Sql) {
    Invoke-Compose @('exec', '-T', 'postgres', 'psql', '-XAt', '-v', 'ON_ERROR_STOP=1',
        '-U', $env:POSTGRES_USER, '-d', $env:POSTGRES_DB, '-c', $Sql)
}

function Send-ConcurrentPosts([string]$Base, [string]$Path, [hashtable[]]$Actions) {
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.UseCookies = $false
    $handler.UseProxy = $false
    $http = [Net.Http.HttpClient]::new($handler)
    $http.Timeout = [TimeSpan]::FromSeconds(15)
    $messages = [Collections.Generic.List[Net.Http.HttpRequestMessage]]::new()
    try {
        foreach ($action in $Actions) {
            $requestPath = if ($action.Path) { $action.Path } else { $Path }
            $uri = [Uri]"$Base$requestPath"
            $null = Send-Request $Base '/api/auth/csrf' $action.Client 204
            $message = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post, $uri)
            $messages.Add($message)
            $null = $message.Headers.TryAddWithoutValidation('Cookie', $action.Client.Cookies.GetCookieHeader($uri))
            $message.Headers.Add('X-XSRF-TOKEN', $action.Client.Cookies.GetCookies([Uri]$Base)['XSRF-TOKEN'].Value)
            if ($action.AttachmentName) {
                $message.Headers.Add('X-Attachment-Name', [Uri]::EscapeDataString($action.AttachmentName))
                $message.Content = [Net.Http.ByteArrayContent]::new($action.Bytes)
                $message.Content.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::new('application/octet-stream')
            } else {
                $content = $action.Body | ConvertTo-Json -Compress
                $message.Content = [Net.Http.StringContent]::new($content, [Text.Encoding]::UTF8, 'application/json')
            }
        }
        $pending = foreach ($message in $messages) { $http.SendAsync($message) }
        foreach ($task in $pending) {
            $response = $task.GetAwaiter().GetResult()
            try {
                $json = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                $decoded = if ($json) { $json | ConvertFrom-Json }
                [PSCustomObject]@{ Status = [int]$response.StatusCode; Body = $decoded }
            } finally { $response.Dispose() }
        }
    } finally {
        foreach ($message in $messages) { $message.Dispose() }
        $http.Dispose()
    }
}

function Verify-IncidentWorkflow([hashtable]$Fixture) {
    $base = $Fixture.Base
    $first = $Fixture.First
    $path = "/api/incidencias/$($first.id)"
    $client = $Fixture.Client
    $colleague = $Fixture.Colleague
    $admin = $Fixture.Admin
    $technician = $Fixture.Technician
    $techId = $Fixture.TechnicianId
    $employeeId = $Fixture.EmployeeId
    $otherClient = $Fixture.OtherClient
    $otherTech = New-ActiveTestClient $base $Fixture.Mailbox $admin 'tecnico2@example.test' 'Technician'
    $otherTechId = (Send-Request $base '/api/auth/session' $otherTech 200).id

    if (-not $first.version) { throw 'El alta no devolvió la versión vigente.' }
    $draft = @{ version = $first.version; title = 'Incidencia corregida'; description = 'Descripción revisada' }
    Send-Request $base "$path/editar" $colleague 403 $draft
    Send-Request $base "$path/editar" $otherClient 404 $draft
    Send-Request $base "$path/editar" $client 400 @{ title = 'Sin versión'; description = 'Rechazada' }
    $edit = Send-Request $base "$path/editar" $client 200 $draft
    if ($edit.version -eq $first.version) { throw 'La versión no cambió con la edición.' }
    Send-Request $base "$path/editar" $client 409 $draft
    $afterEdit = Send-Request $base $path $client 200
    if ($afterEdit.title -cne $draft.title -or $afterEdit.description -cne $draft.description) { throw 'Se perdió la edición guardada.' }

    Send-Request $base "$path/asignar" $technician 403 @{ version = $edit.version; assigneeId = $otherTechId }
    Send-Request $base "$path/asignar" $admin 400 @{ version = $edit.version; assigneeId = $employeeId }
    $race = @(Send-ConcurrentPosts $base "$path/asignar" @(
        @{ Client = $technician; Body = @{ version = $edit.version; assigneeId = $techId } },
        @{ Client = $admin; Body = @{ version = $edit.version; assigneeId = $otherTechId } }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '200,409') { throw 'Las asignaciones simultáneas deben dar un éxito y un conflicto.' }
    $assignment = Send-Request $base $path $admin 200
    if ($assignment.assigneeId -notin @($techId, $otherTechId) -or $assignment.version -eq $edit.version) {
        throw 'El estado de asignación no coincide con la escritura ganadora.'
    }
    $assignmentCount = Invoke-TestSql @"
select count(*) from resolvanta."IncidentEvents"
where "IncidentId" = '$($first.id)' and "Kind" = 'AssignmentChanged';
"@
    if ($assignmentCount -cne '1') { throw 'El conflicto dejó un evento parcial.' }
    Send-Request $base "$path/asignar" $technician 409 @{ version = $assignment.version; assigneeId = $techId }
    $newAssignee = if ($assignment.assigneeId -eq $techId) { $otherTechId } else { $techId }
    $current = Send-Request $base "$path/asignar" $admin 200 @{ version = $assignment.version; assigneeId = $newAssignee }
    if ((Send-Request $base $path $admin 200).assigneeId -cne $newAssignee) { throw 'No se guardó la reasignación.' }

    Send-Request $base "$path/estado" $client 403 @{ version = $current.version; status = 'InProgress' }
    Send-Request $base "$path/estado" $technician 409 @{ version = $current.version; status = 'Closed'; detail = 'Salto inválido' }
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'InProgress' }
    Send-Request $base "$path/editar" $client 409 @{ version = $current.version; title = $draft.title; description = $draft.description }

    Send-Request $base "$path/prioridad" $admin 403 @{ version = $current.version; impact = 'Low'; urgency = 'Low' }
    $matrix = @{
        Low = @{ Low = 'Low'; Medium = 'Low'; High = 'Medium' }
        Medium = @{ Low = 'Low'; Medium = 'Medium'; High = 'High' }
        High = @{ Low = 'Medium'; Medium = 'High'; High = 'Critical' }
    }
    foreach ($impact in @('Low', 'Medium', 'High')) {
        foreach ($urgency in @('Low', 'Medium', 'High')) {
            $current = Send-Request $base "$path/prioridad" $technician 200 @{ version = $current.version; impact = $impact; urgency = $urgency }
            $values = Send-Request $base $path $client 200
            if ($values.calculatedPriority -cne $matrix[$impact][$urgency] -or $values.priority -cne $matrix[$impact][$urgency]) {
                throw "Prioridad incorrecta para $impact y $urgency."
            }
        }
    }
    $adjustment = @{ version = $current.version; impact = 'Medium'; urgency = 'High'; priority = 'Medium' }
    Send-Request $base "$path/prioridad" $technician 400 $adjustment
    $reason = 'Hay una alternativa durante la interrupción'
    $current = Send-Request $base "$path/prioridad" $technician 200 ($adjustment + @{ reason = $reason })
    $values = Send-Request $base $path $client 200
    if ($values.calculatedPriority -cne 'High' -or $values.priority -cne 'Medium') { throw 'No se guardó el ajuste de prioridad.' }
    $current = Send-Request $base "$path/prioridad" $technician 200 @{ version = $current.version; impact = 'High'; urgency = 'High' }
    if ((Send-Request $base $path $client 200).priority -cne 'Critical') { throw 'La reclasificación no recalculó la prioridad.' }

    Send-Request $base "$path/estado" $technician 400 @{ version = $current.version; status = 'WaitingForRequester' }
    $requested = '¿Puedes enviar la hora del último fallo?'
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'WaitingForRequester'; detail = $requested }
    if ((Send-Request $base $path $colleague 200).pendingInformation -cne $requested) { throw 'Falta la solicitud pública.' }
    Send-Request $base $path $otherClient 404
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'InProgress' }
    if ((Send-Request $base $path $client 200).pendingInformation) { throw 'La solicitud anterior sigue activa.' }
    Send-Request $base "$path/estado" $technician 400 @{ version = $current.version; status = 'Resolved' }
    $solution = 'Se aplicó la primera solución'
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'Resolved'; detail = $solution }
    if ((Send-Request $base $path $client 200).solution -cne $solution) { throw 'Falta la solución vigente.' }
    Send-Request $base "$path/estado" $technician 400 @{ version = $current.version; status = 'Closed' }
    $confirmation = 'Confirmado por soporte al repetir la comprobación'
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'Closed'; detail = $confirmation }
    Send-Request $base "$path/prioridad" $technician 409 @{ version = $current.version; impact = 'Low'; urgency = 'Low' }
    Send-Request $base "$path/estado" $technician 400 @{ version = $current.version; status = 'InProgress' }
    $reopened = 'El fallo ha reaparecido'
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'InProgress'; detail = $reopened }
    $visible = Send-Request $base $path $client 200
    if ($visible.status -cne 'InProgress' -or $visible.solution -or
        ($visible | ConvertTo-Json -Compress).Contains($confirmation)) { throw 'Se expuso información interna o la solución anterior sigue vigente.' }
    Send-Request $base "$path/estado" $technician 409 @{ version = $current.version; status = 'Closed'; detail = 'Confirmación anterior' }
    $current = Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'Resolved'; detail = 'Nueva solución' }
    Send-Request $base "$path/estado" $technician 200 @{ version = $current.version; status = 'InProgress'; detail = 'Reapertura de una resuelta' } | Out-Null

    $other = $Fixture.Second
    $cancelPath = "/api/incidencias/$($other.id)/estado"
    Send-Request $base $cancelPath $technician 400 @{ version = $other.version; status = 'Cancelled' }
    $cancelled = Send-Request $base $cancelPath $technician 200 @{ version = $other.version; status = 'Cancelled'; detail = 'Incidencia retirada' }
    Send-Request $base $cancelPath $technician 409 @{ version = $cancelled.version; status = 'InProgress'; detail = 'Intento inválido' }

    $audit = Invoke-TestSql @"
select concat_ws(':',
  count(*) filter (where "Kind" = 'ClassificationChanged' and "InternalNote" = '$reason' and "NewValues"->>'calculatedPriority' = 'High' and "NewValues"->>'priority' = 'Medium'),
  count(*) filter (where "Kind" = 'StateChanged' and "IsPublic" and "PublicNote" = '$requested' and "ActorId" = '$techId'),
  count(*) filter (where "Kind" = 'StateChanged' and "InternalNote" = '$confirmation' and "PublicNote" is null),
  count(*) filter (where "Kind" = 'StateChanged' and "InternalNote" = '$reopened' and "PreviousValues"->>'solution' = '$solution' and "NewValues"->>'solution' is null))
from resolvanta."IncidentEvents" where "IncidentId" = '$($first.id)';
"@
    if ($audit -cne '1:1:1:1') { throw 'El historial no conserva prioridad, solicitud, confirmación y solución anterior.' }
    'PASS: asignación, matriz, ciclo de vida, historial y concurrencia sin eventos parciales.'
}
