function Start-TestAiProvider([string]$Ready, [string]$Captured) {
    $fixture = Join-Path $PSScriptRoot 'AiProviderStub.mjs'
    $start = @{
        FilePath = (Get-Command node -CommandType Application | Select-Object -First 1).Source
        ArgumentList = @('"' + $fixture + '"', '"' + $Ready + '"', '"' + $Captured + '"')
        WorkingDirectory = $root
        PassThru = $true
    }
    if ($IsWindows) { $start.WindowStyle = 'Hidden' }
    $process = Start-Process @start
    $processes.Add($process)
    for ($i = 0; $i -lt 40 -and !$process.HasExited; $i++) {
        if (Test-Path -LiteralPath $Ready) {
            $port = Get-Content -Raw -LiteralPath $Ready
            if ($port -match '^\d+$') { return "http://127.0.0.1:$port/v1/responses" }
        }
        Start-Sleep -Milliseconds 100
    }
    throw 'El proveedor de pruebas no arrancó.'
}

function Verify-IncidentAi([hashtable]$Fixture) {
    $base = $Fixture.Base
    $client = $Fixture.Client
    $other = $Fixture.OtherClient
    $technician = $Fixture.Technician
    $checkFirst = "/api/incidencias/$($Fixture.First.id)/ia/comprobar-fuentes"
    Send-Request $base $checkFirst $technician 503 @{} | Out-Null
    Send-Request $base $checkFirst $client 403 @{}
    Send-Request $base $checkFirst $Fixture.Admin 403 @{}

    $shared = Publish-TestArticle $base $technician @{
        title = 'Termostato compartido'; body = 'Encender el termostato de la guía'; audience = 'Shared'
    }
    $first = Publish-TestArticle $base $technician @{
        title = 'Termostato hipocampo'; body = ('x' * 1700) + ' ajustar termostato hipocampo ' + ('x' * 2000)
        audience = 'Client'; clientCompanyId = $Fixture.First.clientCompanyId
    }
    $second = Publish-TestArticle $base $technician @{
        title = 'Termostato dromedario'; body = 'Procedimiento exclusivo dromedario'
        audience = 'Client'; clientCompanyId = $Fixture.Second.clientCompanyId
    }
    $internal = Publish-TestArticle $base $technician @{
        title = 'Termostato ajolote'; body = 'Procedimiento interno ajolote'; audience = 'Internal'
    }
    $draftOnly = Send-Request $base '/api/conocimiento/gestion' $technician 201 @{
        title = 'Termostato capibara'; body = 'Borrador confidencial'; audience = 'Shared'
    }
    $archived = Publish-TestArticle $base $technician @{
        title = 'Termostato coatí'; body = 'Contenido retirado'; audience = 'Shared'
    }
    $management = Send-Request $base "/api/conocimiento/gestion/$archived" $technician 200
    Send-Request $base "/api/conocimiento/gestion/$archived/archivar" $technician 200 @{ version = $management.version } | Out-Null

    $firstCase = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Termostato'; description = ('x' * 1700) + ' marcador fuera del límite'
    }
    Send-Request $base "/api/incidencias/$($firstCase.id)/comentarios" $technician 201 @{
        body = 'Nota interna que nunca debe salir'; isInternal = $true
    } | Out-Null
    $otherCase = Send-Request $base '/api/incidencias' $other 201 @{ title = 'Termostato'; description = 'desajustetermico' }
    $internalCase = Send-Request $base '/api/incidencias' $Fixture.Employee 201 @{
        title = 'Termostato'; description = 'desajustetermico'
    }
    $noSource = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Zymogaster'; description = 'xylliquidum'
    }
    $privateOnly = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Ajolote'; description = 'dromedario'
    }
    $fault = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Termostato prueba-error'; description = 'desajustetermico'
    }
    $slow = Send-Request $base '/api/incidencias' $client 201 @{
        title = 'Termostato prueba-timeout'; description = 'desajustetermico'
    }

    $ready = Join-Path $scratch 'ai-stub.port'
    $captured = Join-Path $scratch 'ai-stub.jsonl'
    $firstHelper = $processes.Count
    $endpoint = Start-TestAiProvider $ready $captured
    try {
        Set-TestEnvironment 'Ai__Provider' 'OpenAI'
        Set-TestEnvironment 'Ai__Model' 'resolvanta-modelo-ficticio'
        Set-TestEnvironment 'Ai__ApiKey' ([Guid]::NewGuid().ToString('N'))
        Set-TestEnvironment 'Ai__DevelopmentEndpoint' $endpoint
        Set-TestEnvironment 'Ai__MaxOutputTokens' 'inválido'
        Set-TestEnvironment 'Ai__TimeoutSeconds' '1'
        Set-TestEnvironment 'Ai__RequestsPerMinute' '5'
        $invalid = Start-Api 'ai-config-invalid' '1.00:00:00' '01:00:00' '08:00:00'
        Send-Request $invalid "/api/incidencias/$($firstCase.id)/ia/comprobar-fuentes" $technician 503 @{} | Out-Null
        Send-Request $invalid "/api/incidencias/$($firstCase.id)" $technician 200 | Out-Null
        Set-TestEnvironment 'Ai__MaxOutputTokens' '250'
        $enabled = Start-Api 'ai-enabled' '1.00:00:00' '01:00:00' '08:00:00'

        $firstPath = "/api/incidencias/$($firstCase.id)/ia/comprobar-fuentes"
        Send-Request $enabled $firstPath $client 403 @{}
        Send-Request $enabled $firstPath $technician 400 @{} -WithoutCsrf
        Send-Request $enabled "/api/incidencias/$([Guid]::NewGuid())/ia/comprobar-fuentes" $technician 404 @{}
        foreach ($case in @($noSource, $privateOnly)) {
            $without = Send-Request $enabled "/api/incidencias/$($case.id)/ia/comprobar-fuentes" $technician 200 @{}
            if ($without.status -cne 'noSources' -or @($without.sources).Count -ne 0) {
                throw 'Un caso sin fuentes autorizadas no devolvió el resultado previsto.'
            }
        }
        if (Test-Path -LiteralPath $captured) { throw 'El proveedor recibió una petición antes de validar permisos o fuentes.' }

        foreach ($entry in @(
            @{ Ticket = $firstCase; Expected = $first },
            @{ Ticket = $otherCase; Expected = $second },
            @{ Ticket = $internalCase; Expected = $internal }
        )) {
            $result = Send-Request $enabled "/api/incidencias/$($entry.Ticket.id)/ia/comprobar-fuentes" $technician 200 @{}
            if ($result.status -cne 'completed' -or $result.text -cne 'Resultado simulado con evidencia.' -or
                $result.usage.inputTokens -ne 80 -or $result.usage.outputTokens -ne 12 -or
                @($result.sources).Count -ne 2 -or $shared -notin $result.sources.id -or
                $entry.Expected -notin $result.sources.id -or @($result.sources | Where-Object number -NE 1).Count) {
                throw 'La comprobación no conservó la respuesta, el consumo y las fuentes de su ámbito.'
            }
        }
        $payloads = @(Get-Content -LiteralPath $captured | ForEach-Object { $_ | ConvertFrom-Json })
        foreach ($payload in $payloads) {
            if ($payload.model -cne 'resolvanta-modelo-ficticio' -or $payload.store -ne $false -or
                $payload.max_output_tokens -ne 250 -or $payload.PSObject.Properties.Name -contains 'tools') {
                throw 'La petición al proveedor no respetó la configuración de modelo y límites.'
            }
        }
        $sentFirst = $payloads[0].input | ConvertFrom-Json
        $sentSecond = $payloads[1].input | ConvertFrom-Json
        $sentInternal = $payloads[2].input | ConvertFrom-Json
        if (@($sentFirst.sources).Count -ne 2 -or $sentFirst.description.Length -gt 1600 -or
            ($sentFirst | ConvertTo-Json -Depth 10 -Compress) -match 'dromedario|ajolote|capibara|coatí|Nota interna|fuera del límite' -or
            (@($sentFirst.sources | Where-Object title -Like '*hipocampo')[0].text -notmatch 'ajustar termostato hipocampo') -or
            @($sentFirst.sources | Where-Object { $_.text.Length -gt 1200 -or $_.version -ne 1 }).Count -or
            ($sentSecond | ConvertTo-Json -Depth 10 -Compress) -match 'hipocampo|ajolote' -or
            ($sentInternal | ConvertTo-Json -Depth 10 -Compress) -match 'hipocampo|dromedario') {
            throw 'El cuerpo saliente cruzó permisos, incluyó texto no permitido o excedió los límites.'
        }

        $errorResult = Send-Request $enabled "/api/incidencias/$($fault.id)/ia/comprobar-fuentes" $technician 503 @{}
        $timeoutResult = Send-Request $enabled "/api/incidencias/$($slow.id)/ia/comprobar-fuentes" $technician 504 @{}
        $limitedResult = Send-Request $enabled $firstPath $technician 429 @{}
        if ($errorResult.status -cne 'providerUnavailable' -or $timeoutResult.status -cne 'providerTimeout' -or
            $limitedResult.status -cne 'rateLimited' -or @(Get-Content -LiteralPath $captured).Count -ne 5) {
            throw 'El agotamiento de tiempo, el fallo o el límite provocaron peticiones extra o una respuesta incorrecta.'
        }
        Send-Request $enabled "/api/incidencias/$($firstCase.id)" $technician 200 | Out-Null
        if ((Send-Request $enabled "/api/incidencias/$($firstCase.id)" $client 200).status -cne 'New') {
            throw 'La comprobación cambió el estado de la incidencia.'
        }
        if ($draftOnly.id -in $result.sources.id) { throw 'Un borrador apareció como fuente.' }
    } finally {
        for ($index = $firstHelper; $index -lt $processes.Count; $index++) {
            $helper = $processes[$index]
            if (!$helper.HasExited) { Stop-Process -Id $helper.Id }
            $helper.WaitForExit()
        }
        Set-TestEnvironment 'Ai__Provider' 'Disabled'
        foreach ($key in @('Model', 'ApiKey', 'DevelopmentEndpoint', 'MaxOutputTokens', 'TimeoutSeconds', 'RequestsPerMinute')) {
            Set-TestEnvironment "Ai__$key" $null
        }
    }

    'PASS: proveedor simulado, fuentes versionadas, ámbito del solicitante, sin contexto interno y límites.'
}
