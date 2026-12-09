function Publish-TestArticle([string]$Base, [Microsoft.PowerShell.Commands.WebRequestSession]$Actor, [hashtable]$Body) {
    $management = '/api/conocimiento/gestion'
    $created = Send-Request $Base $management $Actor 201 $Body
    Send-Request $Base "$management/$($created.id)/publicar" $Actor 200 @{ version = $created.version } | Out-Null
    return $created.id
}

function Verify-KnowledgeArticles([hashtable]$Fixture) {
    $base = $Fixture.Base
    $technician = $Fixture.Technician
    $admin = $Fixture.Admin
    $client = $Fixture.Client
    $other = $Fixture.OtherClient
    $employee = $Fixture.Employee
    $library = '/api/conocimiento'
    $management = "$library/gestion"
    $article = @{ title = 'Manual compartido'; body = 'Guía inicial con % de prueba'; audience = 'Shared' }

    Send-Request $base $library ([Microsoft.PowerShell.Commands.WebRequestSession]::new()) 401
    Send-Request $base $management $client 403
    Send-Request $base $management $employee 403
    Send-Request $base $management $client 403 $article
    Send-Request $base $management $technician 400 $article -WithoutCsrf
    Send-Request $base $management $technician 400 @{ title = 'Sin empresa'; body = 'No válido'; audience = 'Client' }
    Send-Request $base $management $technician 400 @{ title = ' '; body = 'No válido'; audience = 'Shared' }
    Send-Request $base $management $technician 404 @{
        title = 'Empresa inexistente'; body = 'No válido'; audience = 'Client'; clientCompanyId = [Guid]::NewGuid()
    }

    $created = Send-Request $base $management $technician 201 $article
    $draft = "$management/$($created.id)"
    $published = "$library/$($created.id)"
    Send-Request $base $published $client 404
    Send-Request $base $published $technician 404
    Send-Request $base "$draft/versiones/1" $technician 404
    $first = Send-Request $base "$draft/publicar" $technician 200 @{ version = $created.version }
    Send-Request $base "$draft/publicar" $technician 409 @{ version = $first.version }
    $publicV1 = Send-Request $base $published $other 200
    if ($publicV1.title -cne $article.title -or $publicV1.body -cne $article.body -or $publicV1.number -ne 1) {
        throw 'La versión publicada no coincide con el borrador original.'
    }
    $literal = Send-Request $base "$($library)?q=%25" $client 200
    if (@($literal.items).Count -ne 1 -or $literal.items[0].id -cne $created.id) {
        throw 'La búsqueda no trató el comodín como un carácter literal.'
    }
    $secondDraft = Send-Request $base "$draft/borrador" $admin 200 @{
        version = $first.version; title = 'Manual revisado'; body = 'Contenido nuevo de la versión dos'
    }
    $before = Send-Request $base $published $client 200
    $searchDraft = Send-Request $base "$($library)?q=revisado" $client 200
    if ($before.number -ne 1 -or $before.body -cne $article.body -or @($searchDraft.items).Count) {
        throw 'El borrador nuevo apareció antes de publicarse.'
    }
    Send-Request $base "$draft/publicar" $admin 409 @{ version = $first.version }

    $race = @(Send-ConcurrentPosts $base "$draft/publicar" @(
        @{ Client = $technician; Body = @{ version = $secondDraft.version } },
        @{ Client = $admin; Body = @{ version = $secondDraft.version } }
    ))
    if ((($race.Status | Sort-Object) -join ',') -cne '200,409') { throw 'Dos publicaciones simultáneas deben dar un único éxito.' }
    $winner = ($race | Where-Object Status -EQ 200).Body
    $publicV2 = Send-Request $base $published $client 200
    $old = Send-Request $base "$draft/versiones/1" $admin 200
    Send-Request $base "$draft/versiones/2" $client 403
    Send-Request $base "$draft/versiones/3" $admin 404
    if ($publicV2.number -ne 2 -or $publicV2.title -cne 'Manual revisado' -or
        $old.body -cne $article.body -or !$old.authorId -or !$old.publishedAt) {
        throw 'La publicación concurrente alteró el historial o no activó la nueva versión.'
    }

    $privateId = Publish-TestArticle $base $admin @{
        title = 'Manual interno restringido'; body = 'Contenido del personal'; audience = 'Internal'
    }
    $clientId = Publish-TestArticle $base $technician @{
        title = 'Manual exclusivo restringido'; body = 'Contenido de la primera empresa'
        audience = 'Client'; clientCompanyId = $Fixture.First.clientCompanyId
    }
    foreach ($operation in @(
        @{ Path = "$library/$privateId"; Client = $client; Status = 404 },
        @{ Path = "$library/$privateId"; Client = $employee; Status = 200 },
        @{ Path = "$library/$clientId"; Client = $client; Status = 200 },
        @{ Path = "$library/$clientId"; Client = $other; Status = 404 },
        @{ Path = "$library/$clientId"; Client = $employee; Status = 404 }
    )) {
        Send-Request $base $operation.Path $operation.Client $operation.Status | Out-Null
    }
    $restricted = "$($library)?q=restringido"
    $firstSearch = (Send-Request $base $restricted $client 200).items
    $otherSearch = (Send-Request $base $restricted $other 200).items
    $employeeSearch = (Send-Request $base $restricted $employee 200).items
    if (@($firstSearch).Count -ne 1 -or $firstSearch[0].id -cne $clientId -or @($otherSearch).Count -ne 0 -or
        @($employeeSearch).Count -ne 1 -or $employeeSearch[0].id -cne $privateId) {
        throw 'Las búsquedas del portal cruzaron el ámbito de artículos internos o exclusivos.'
    }

    $links = "/api/incidencias/$($Fixture.First.id)/articulos"
    $external = "/api/incidencias/$($Fixture.Second.id)/articulos"
    $internal = "/api/incidencias/$($Fixture.Internal.id)/articulos"
    Send-Request $base "$links/disponibles" $client 403
    Send-Request $base $external $client 404
    Send-Request $base $links $other 404
    Send-Request $base $links $client 403 @{ articleId = $created.id }
    Send-Request $base $links $admin 403 @{ articleId = $created.id }
    Send-Request $base $external $technician 404 @{ articleId = $clientId }
    Send-Request $base $internal $technician 404 @{ articleId = $clientId }
    $candidates = (Send-Request $base "$external/disponibles?q=restringido" $technician 200).items
    if (@($candidates).Count -ne 1 -or $candidates[0].id -cne $privateId) {
        throw 'El selector mostró un artículo exclusivo de una empresa distinta.'
    }

    Send-Request $base $links $technician 204 @{ articleId = $privateId }
    Send-Request $base $links $technician 204 @{ articleId = $clientId }
    Send-Request $base $links $technician 204 @{ articleId = $created.id }
    Send-Request $base $links $technician 409 @{ articleId = $created.id }
    $clientLinks = (Send-Request $base $links $client 200).items
    $techLinks = (Send-Request $base $links $technician 200).items
    if (@($clientLinks).Count -ne 2 -or $privateId -in $clientLinks.id -or
        $clientId -notin $clientLinks.id -or @($techLinks).Count -ne 3 -or
        ($clientLinks | Where-Object id -CEQ $created.id).number -ne 2) {
        throw 'Los enlaces no respetaron la audiencia o la versión publicada vigente.'
    }

    Send-Request $base "$draft/archivar" $admin 200 @{ version = $winner.version } | Out-Null
    Send-Request $base $published $client 404
    Send-Request $base $published $technician 404
    Send-Request $base $external $technician 404 @{ articleId = $created.id }
    $archived = Send-Request $base $draft $admin 200
    Send-Request $base "$draft/versiones/2" $admin 200 | Out-Null
    $libraryAfter = (Send-Request $base "$($library)?q=revisado" $client 200).items
    $linksAfter = (Send-Request $base $links $client 200).items
    if (!$archived.archivedAt -or @($libraryAfter).Count -ne 0 -or
        @($linksAfter).Count -ne 1 -or $linksAfter[0].id -cne $clientId) {
        throw 'Archivar no retiró el artículo de la biblioteca y los enlaces.'
    }

    'PASS: borradores, publicaciones concurrentes, versiones, búsqueda y enlaces por ámbito.'
}
