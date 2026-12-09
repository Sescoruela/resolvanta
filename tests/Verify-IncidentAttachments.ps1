function Send-AttachmentUpload([string]$Base, [string]$Path, [Microsoft.PowerShell.Commands.WebRequestSession]$Client,
    [string]$Name, [byte[]]$Bytes, [int]$Expected, [switch]$WithoutCsrf) {
    $headers = @{ 'X-Attachment-Name' = [Uri]::EscapeDataString($Name) }
    if ($WithoutCsrf) {
        $null = $Client.Headers.Remove('X-XSRF-TOKEN')
    } else {
        Send-Request $Base '/api/auth/csrf' $Client 204
        $headers['X-XSRF-TOKEN'] = $Client.Cookies.GetCookies([Uri]$Base)['XSRF-TOKEN'].Value
    }

    $request = @{
        Uri = "$Base$Path"
        WebSession = $Client
        Method = 'Post'
        Headers = $headers
        ContentType = 'application/octet-stream'
        Body = $Bytes
        SkipHttpErrorCheck = $true
        TimeoutSec = 20
    }
    $response = Invoke-WebRequest @request
    if ($response.StatusCode -ne $Expected) {
        throw "$($Name): la subida devolvió $($response.StatusCode), se esperaba $Expected."
    }
    if ($Expected -eq 201) { return $response.Content | ConvertFrom-Json }
}

function Verify-IncidentAttachments([hashtable]$Fixture, [string]$Storage) {
    $base = $Fixture.Base
    $client = $Fixture.Client
    $colleague = $Fixture.Colleague
    $technical = $Fixture.Technician
    $external = $Fixture.OtherClient
    $ticket = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Incidencia con adjuntos'; description = 'Datos ficticios para pruebas'
    }
    $path = "/api/incidencias/$($ticket.id)"
    $uploads = "$path/adjuntos"
    $public = Send-Request $base "$path/comentarios" $client 201 @{ body = 'Comentario público con adjunto' }
    $internal = Send-Request $base "$path/comentarios" $technical 201 @{
        body = 'Nota privada con adjunto'; isInternal = $true
    }
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf5kAAAAASUVORK5CYII=')

    Send-AttachmentUpload $base $uploads $client 'captura.png' $png 400 -WithoutCsrf
    Send-AttachmentUpload $base $uploads $external 'captura.png' $png 404
    Send-AttachmentUpload $base "$($uploads)?commentId=$($internal.id)" $client 'intento.png' $png 404
    Send-AttachmentUpload $base "$($uploads)?commentId=$([Guid]::NewGuid())" $technical 'intento.png' $png 404
    Send-AttachmentUpload $base $uploads $client 'captura.pdf' $png 415
    Send-AttachmentUpload $base $uploads $client 'captura.svg' $png 415
    Send-AttachmentUpload $base $uploads $client '../captura.png' $png 400
    Send-AttachmentUpload $base $uploads $client 'exceso.png' ([byte[]]::new(129)) 413

    $image = Send-AttachmentUpload $base $uploads $client 'captura-área.png' $png 201
    $comment = Send-AttachmentUpload $base "$($uploads)?commentId=$($public.id)" $colleague 'comentario.png' $png 201
    $secret = Send-AttachmentUpload $base "$($uploads)?commentId=$($internal.id)" $technical 'nota.png' $png 201
    Send-AttachmentUpload $base $uploads $client 'cuarta.png' $png 409
    $listed = Send-Request $base $uploads $colleague 200
    if ($listed.maxBytes -ne 128 -or $listed.maxFiles -ne 3 -or @($listed.items).Count -ne 2 -or
        $secret.id -in $listed.items.id -or $comment.commentId -cne $public.id) {
        throw 'El listado no respetó los permisos, los límites o la asociación al comentario.'
    }
    Send-Request $base $uploads $external 404
    Send-Request $base $uploads $Fixture.Admin 404
    $direct = "$uploads/$($image.id)"
    $secretDirect = "$uploads/$($secret.id)"
    Send-Request $base $direct $external 404
    Send-Request $base $secretDirect $client 404
    Send-Request $base $secretDirect $technical 200
    $publicHistory = Send-Request $base "$path/historial" $client 200
    if ($internal.id -in $publicHistory.items.commentId) { throw 'El historial público incluyó la asociación privada.' }
    $download = Invoke-WebRequest "$base$direct" -WebSession $colleague -TimeoutSec 20
    if ($download.Headers['Content-Disposition'] -notmatch '^attachment' -or
        $download.Headers['Cache-Control'] -notmatch 'no-store' -or
        $download.Headers['X-Content-Type-Options'] -cne 'nosniff' -or
        [Convert]::ToBase64String($download.Content) -cne [Convert]::ToBase64String($png)) {
        throw 'La descarga no conservó el contenido o las cabeceras privadas.'
    }

    $fileKey = ([Guid]$image.id).ToString('N')
    $storedFile = Join-Path $Storage $fileKey
    if (!(Test-Path -LiteralPath $storedFile -PathType Leaf)) { throw 'No se encontró el archivo en la ruta privada.' }
    $staticAttempt = Invoke-WebRequest "$base/private/attachments/$fileKey" -WebSession $client -SkipHttpErrorCheck
    if ($staticAttempt.StatusCode -ne 404 -and $staticAttempt.Headers['Content-Type'] -notmatch '^text/html') { throw 'Se encontró una ruta estática para un archivo privado.' }

    $reason = 'Archivo reemplazado por soporte'
    Send-Request $base "$direct/retirar" $client 403 @{ reason = $reason }
    Send-Request $base "$direct/retirar" $technical 400 @{ reason = $reason } -WithoutCsrf
    Send-Request $base "$direct/retirar" $technical 400 @{ reason = ' ' }
    Send-Request $base "$direct/retirar" $technical 204 @{ reason = $reason }
    Send-Request $base "$direct/retirar" $technical 204 @{ reason = 'Reintento de la misma retirada' }
    Send-Request $base $direct $client 404
    Send-Request $base $direct $technical 404
    if (Test-Path -LiteralPath $storedFile) { throw 'La retirada no eliminó el archivo físico.' }
    $events = @((Send-Request $base "$path/historial" $technical 200).items |
        Where-Object kind -ceq 'AttachmentWithdrawn')
    if ($events.Count -ne 1 -or $events[0].internalNote -cne $reason -or !$events[0].actorId -or
        !$events[0].createdAt -or $events[0].previousValues.attachmentId -cne $image.id) {
        throw 'La retirada no dejó un único registro con los datos esperados.'
    }
    $race = @(Send-ConcurrentPosts $base $uploads @(
        @{ Client = $client; AttachmentName = 'uno.png'; Bytes = $png },
        @{ Client = $colleague; AttachmentName = 'dos.png'; Bytes = $png }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '201,409') {
        throw 'Dos subidas simultáneas sobre la última plaza deben producir un éxito y un conflicto.'
    }
    if (@((Send-Request $base $uploads $technical 200).items).Count -ne 3 -or
        @(Get-ChildItem -LiteralPath $Storage -File).Count -ne 3) {
        throw 'El límite concurrente no coincidió con los archivos persistidos.'
    }
    Send-AttachmentUpload $base "/api/incidencias/$($Fixture.Second.id)/adjuntos" $technical 'cerrada.png' $png 409
    'PASS: adjuntos privados, tipos, límites, aislamiento y retirada auditada.'
}
