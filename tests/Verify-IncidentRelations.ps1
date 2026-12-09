function Verify-IncidentRelations([hashtable]$Fixture) {
    $base = $Fixture.Base
    $technician = $Fixture.Technician
    $client = $Fixture.Client
    $employee = $Fixture.Employee
    $source = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Incidencia que se vinculará'; description = 'Datos ficticios para pruebas'
    }
    $target = Send-Request $base '/api/incidencias' $Fixture.Colleague 201 @{
        title = 'Posible duplicado'; description = 'Datos ficticios para pruebas'
    }
    $path = "/api/incidencias/$($source.id)"
    $links = "$path/relaciones"
    $reverse = "/api/incidencias/$($target.id)/relaciones"
    $post = @{ code = $target.code; kind = 'Duplicate' }

    Send-Request $base $links $client 403
    Send-Request $base $links $Fixture.Admin 403
    Send-Request $base $links $Fixture.OtherClient 403
    Send-Request $base $links $employee 403 $post
    Send-Request $base $links $technician 400 $post -WithoutCsrf
    Send-Request $base "$($links)?before=0" $technician 400
    Send-Request $base $links $technician 400 @{ code = $source.code; kind = 'Related' }
    Send-Request $base $links $technician 400 @{ code = 'texto'; kind = 'Related' }
    Send-Request $base $links $technician 400 @{ code = $target.code; kind = 99 }
    Send-Request $base $links $technician 404 @{ code = $Fixture.Second.code; kind = 'Related' }
    Send-Request $base $links $technician 404 @{ code = 'SUP-9223372036854775807'; kind = 'Related' }
    Send-Request $base $links $technician 404 @{ code = $Fixture.Internal.code; kind = 'Related' }

    $race = @(Send-ConcurrentPosts $base $links @(
        @{ Client = $technician; Body = $post },
        @{ Client = $technician; Path = $reverse; Body = @{ code = $source.code; kind = 'Duplicate' } }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '201,409') { throw 'El vínculo simultáneo en ambos sentidos debe existir solo una vez.' }
    $forwardLinks = (Send-Request $base $links $technician 200).items
    $reverseLinks = (Send-Request $base $reverse $technician 200).items
    if (@($forwardLinks).Count -ne 1 -or @($reverseLinks).Count -ne 1 -or
        $forwardLinks[0].code -cne $target.code -or $reverseLinks[0].code -cne $source.code -or
        $forwardLinks[0].kind -cne 'Duplicate' -or $reverseLinks[0].kind -cne 'Duplicate' -or
        $forwardLinks[0].status -cne 'New' -or $reverseLinks[0].status -cne 'New') {
        throw 'El vínculo no apareció en ambos extremos o modificó el estado.'
    }
    $bounded = Send-Request $base "$($links)?before=1" $technician 200
    if (@($bounded.items).Count -ne 0) { throw 'El cursor de relaciones no se respetó.' }
    $public = Send-Request $base "$path/historial" $client 200
    if ('RelationAdded' -in $public.items.kind -or
        (Send-Request $base $path $client 200).PSObject.Properties.Name -contains 'relations') {
        throw 'La relación apareció en datos del cliente.'
    }
    foreach ($ticket in @($source, $target)) {
        $technical = Send-Request $base "/api/incidencias/$($ticket.id)/historial" $technician 200
        $events = @($technical.items | Where-Object kind -ceq 'RelationAdded')
        if ($events.Count -ne 1 -or $events[0].isPublic -or !$events[0].newValues.code -or
            $events[0].newValues.kind -cne 'Duplicate') {
            throw 'El vínculo no dejó un único evento privado de auditoría en cada extremo.'
        }
    }

    $employeeTicket = Send-Request $base '/api/incidencias' $employee 201 @{
        title = 'Segundo caso interno del empleado'; description = 'Datos ficticios para pruebas'
    }
    $internalPath = "/api/incidencias/$($Fixture.Internal.id)/relaciones"
    Send-Request $base $internalPath $technician 404 @{ code = $Fixture.OtherInternal.code; kind = 'Related' }
    $internalLink = Send-Request $base $internalPath $technician 201 @{ code = $employeeTicket.code; kind = 'Related' }
    if ($internalLink.id -cne $employeeTicket.id -or $internalLink.kind -cne 'Related') {
        throw 'No se conservó el vínculo entre casos del mismo solicitante interno.'
    }

    $boardNew = Send-Request $base '/api/incidencias?status=New&limit=1' $client 200
    if (@($boardNew.items).Count -ne 1 -or $boardNew.items[0].id -cne $target.id -or !$boardNew.nextBefore) {
        throw 'La primera página de la columna Nueva no respetó empresa, estado y cursor.'
    }
    Send-Request $base "$path/estado" $client 403 @{ version = $source.version; status = 'InProgress' }
    $moved = Send-Request $base "$path/estado" $technician 200 @{ version = $source.version; status = 'InProgress' }
    Send-Request $base "$path/estado" $technician 400 @{ version = $moved.version; status = 'Resolved' }
    Send-Request $base "$path/estado" $technician 409 @{ version = $source.version; status = 'Cancelled'; detail = 'Versión obsoleta' }
    $boardMoved = Send-Request $base '/api/incidencias?status=InProgress&limit=1' $client 200
    if ($boardMoved.items[0].id -cne $source.id -or $boardMoved.items[0].status -cne 'InProgress') {
        throw 'La incidencia no apareció en la nueva columna.'
    }
    'PASS: tablero por estado y relaciones bidireccionales, privadas y sin duplicados.'
}
