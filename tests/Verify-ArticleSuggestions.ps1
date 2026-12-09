function Verify-ArticleSuggestions([hashtable]$Fixture) {
    $base = $Fixture.Base
    $technician = $Fixture.Technician
    $client = $Fixture.Client
    $other = $Fixture.OtherClient
    $suggest = '/api/conocimiento/sugerencias'
    $management = '/api/conocimiento/gestion'
    $printer = @{ title = 'Impresoras'; description = '' }

    Send-Request $base $suggest ([Microsoft.PowerShell.Commands.WebRequestSession]::new()) 401 $printer -WithoutCsrf
    Send-Request $base $suggest $Fixture.Admin 403 $printer
    Send-Request $base $suggest $client 400 $printer -WithoutCsrf
    Send-Request $base $suggest $client 400 @{ title = 'x' * 161; description = '' }
    if (@(Send-Request $base $suggest $client 200 $printer).Count -ne 0) {
        throw 'El borrador sin artículos coincidentes recibió sugerencias.'
    }

    $titleMatch = Publish-TestArticle $base $technician @{
        title = 'Calibración de impresora'; body = 'Guía de mantenimiento'; audience = 'Shared'
    }
    $bodyMatch = Publish-TestArticle $base $technician @{
        title = 'Ajustes de oficina'; body = 'Pasos de calibración de la impresora'; audience = 'Shared'
    }
    $additional = Publish-TestArticle $base $technician @{
        title = 'Conectar impresoras'; body = 'Comprobaciones de red'; audience = 'Shared'
    }
    $firstCompany = Publish-TestArticle $base $technician @{
        title = 'Impresora hipocampo'; body = 'Solo para la primera empresa'
        audience = 'Client'; clientCompanyId = $Fixture.First.clientCompanyId
    }
    $secondCompany = Publish-TestArticle $base $technician @{
        title = 'Impresora dromedario'; body = 'Solo para la segunda empresa'
        audience = 'Client'; clientCompanyId = $Fixture.Second.clientCompanyId
    }
    $internal = Publish-TestArticle $base $technician @{
        title = 'Impresora ajolote'; body = 'Ayuda para personal interno'; audience = 'Internal'
    }

    $privateDraft = Send-Request $base $management $technician 201 @{
        title = 'Impresora capibara'; body = 'Borrador no publicado'; audience = 'Shared'
    }
    $archive = Publish-TestArticle $base $technician @{
        title = 'Impresora coatí'; body = 'Referencia retirada'; audience = 'Shared'
    }
    $archivable = Send-Request $base "$management/$archive" $technician 200
    Send-Request $base "$management/$archive/archivar" $technician 200 @{ version = $archivable.version } | Out-Null
    $draftOnly = Send-Request $base "$management/$bodyMatch" $technician 200
    Send-Request $base "$management/$bodyMatch/borrador" $technician 200 @{
        title = 'Nutria'; body = 'Borrador de cambios'; version = $draftOnly.version
    } | Out-Null

    $ranked = @(Send-Request $base $suggest $client 200 @{ title = ''; description = 'Necesito calibración.' })
    if ($ranked.Count -ne 2 -or $ranked[0].id -cne $titleMatch -or $ranked[1].id -cne $bodyMatch -or
        $ranked[1].number -ne 1 -or $ranked[1].title -cne 'Ajustes de oficina') {
        throw 'La búsqueda no priorizó el título o usó el borrador en vez de la publicación vigente.'
    }
    $bounded = @(Send-Request $base $suggest $client 200 $printer)
    if ($bounded.Count -ne 3 -or $bodyMatch -in $bounded.id -or $privateDraft.id -in $bounded.id -or $archive -in $bounded.id -or
        $secondCompany -in $bounded.id -or $internal -in $bounded.id -or $additional -notin $bounded.id) {
        throw 'Las sugerencias no respetaron relevancia, límite, publicación y ámbito.'
    }

    $cases = @(
        @{ Client = $client; Term = 'hipocampo'; Expected = $firstCompany },
        @{ Client = $other; Term = 'hipocampo'; Expected = $null },
        @{ Client = $client; Term = 'dromedario'; Expected = $null },
        @{ Client = $other; Term = 'dromedario'; Expected = $secondCompany },
        @{ Client = $client; Term = 'ajolote'; Expected = $null },
        @{ Client = $technician; Term = 'dromedario'; Expected = $null },
        @{ Client = $technician; Term = 'ajolote'; Expected = $internal },
        @{ Client = $Fixture.Employee; Term = 'ajolote'; Expected = $internal },
        @{ Client = $client; Term = 'capibara'; Expected = $null },
        @{ Client = $client; Term = 'coatí'; Expected = $null },
        @{ Client = $client; Term = 'nutria'; Expected = $null }
    )
    foreach ($case in $cases) {
        $items = @(Send-Request $base $suggest $case.Client 200 @{
            title = $case.Term; description = ''; clientCompanyId = $Fixture.Second.clientCompanyId
        })
        if ($case.Expected) {
            if ($items.Count -ne 1 -or $items[0].id -cne $case.Expected) {
                throw "No se encontró la sugerencia autorizada para $($case.Term)."
            }
        } elseif ($items.Count -ne 0) {
            throw "Una sugerencia fuera de ámbito o de publicación apareció para $($case.Term)."
        }
    }
    $continued = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Consulta de xxxxxxxxxx'; description = 'Se abre aunque no haya sugerencias.'
    }
    if (!$continued.id) { throw 'El flujo de creación no siguió disponible.' }
    'PASS: sugerencias relevantes, acotadas y filtradas por audiencia y publicación.'
}
