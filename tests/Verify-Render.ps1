#Requires -Version 7.2
param(
    [Parameter(Mandatory)]
    [string]$Image,
    [switch]$FreeDemo
)

$ErrorActionPreference = 'Stop'
$project = "resolvanta-render-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture = [IO.Path]::Combine($temp, $project)
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$env:RES23_IMAGE = $Image
$env:RES23_FIXTURE = $fixture
$env:RES23_DB_PASSWORD = [guid]::NewGuid().ToString('N')
$compose = @('compose', '--project-name', $project, '--file', (Join-Path $PSScriptRoot 'render-probe.compose.yaml'))

function Invoke-ProbeCompose {
    docker @compose @args
    if ($LASTEXITCODE -ne 0) { throw "Falló Docker Compose para el ensayo $project." }
}

function New-ProbeCertificates {
    $rootKey = [Security.Cryptography.RSA]::Create(2048)
    $serverKey = [Security.Cryptography.RSA]::Create(2048)
    $hash = [Security.Cryptography.HashAlgorithmName]::SHA256
    $padding = [Security.Cryptography.RSASignaturePadding]::Pkcs1
    $now = [DateTimeOffset]::UtcNow
    try {
        $caRequest = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=Resolvanta Test CA', $rootKey, $hash, $padding)
        $caRequest.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($true, $false, 0, $true))
        $caUsage = [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyCertSign -bor
            [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::CrlSign
        $caRequest.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new($caUsage, $true))
        $caRequest.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509SubjectKeyIdentifierExtension]::new($caRequest.PublicKey, $false))
        $ca = $caRequest.CreateSelfSigned($now.AddMinutes(-5), $now.AddDays(1))
        $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=mailpit', $serverKey, $hash, $padding)
        $names = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
        $names.AddDnsName('mailpit')
        $names.AddDnsName('postgres')
        $names.AddIpAddress([Net.IPAddress]::Loopback)
        $request.CertificateExtensions.Add($names.Build())
        $crlBuilder = [Security.Cryptography.X509Certificates.CertificateRevocationListBuilder]::new()
        $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.CertificateRevocationListBuilder]::BuildCrlDistributionPointExtension(
            [string[]]@('http://proxy/probe-ca.crl'), $false))
        $server = $request.Create($ca, $now.AddMinutes(-4), $now.AddHours(1), [guid]::NewGuid().ToByteArray())
        try {
            $crl = $crlBuilder.Build($ca, [Numerics.BigInteger]::One, $now.AddHours(1), $hash, $padding, $now.AddMinutes(-4))
            [IO.File]::WriteAllBytes((Join-Path $fixture 'probe-ca.crl'), $crl)
            [IO.File]::WriteAllText((Join-Path $fixture 'ca.crt'), $ca.ExportCertificatePem())
            [IO.File]::WriteAllText((Join-Path $fixture 'server.crt'), $server.ExportCertificatePem())
            [IO.File]::WriteAllText((Join-Path $fixture 'server.key'), $serverKey.ExportPkcs8PrivateKeyPem())
        } finally {
            $server.Dispose()
            $ca.Dispose()
        }
    } finally {
        $serverKey.Dispose()
        $rootKey.Dispose()
    }
}

function Wait-ProbeHealth([int]$Expected) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 30) {
        try {
            $response = Invoke-WebRequest "$origin/healthz" -SkipCertificateCheck -SkipHttpErrorCheck -TimeoutSec 3
            if ($response.StatusCode -eq $Expected) { return }
        } catch [System.Net.Http.HttpRequestException] {
            # El proxy o la aplicación todavía están arrancando.
        } catch [System.Threading.Tasks.TaskCanceledException] {
            # Se vuelve a intentar hasta el límite del ensayo.
        }
        Start-Sleep -Milliseconds 500
    }
    throw "La comprobación de salud no devolvió HTTP $Expected."
}

function Send-ProbeRequest([string]$Path, [Microsoft.PowerShell.Commands.WebRequestSession]$Client,
    [int]$Expected, [hashtable]$Body, [byte[]]$File) {
    $parameters = @{
        Uri = "$origin$Path"
        WebSession = $Client
        SkipCertificateCheck = $true
        SkipHttpErrorCheck = $true
        TimeoutSec = 10
    }
    if ($null -ne $Body -or $null -ne $File) {
        $null = Send-ProbeRequest '/api/auth/csrf' $Client 204
        $parameters.Method = 'Post'
        $parameters.Headers = @{ 'X-XSRF-TOKEN' = $Client.Cookies.GetCookies([uri]$origin)['XSRF-TOKEN'].Value }
        if ($null -ne $File) {
            $parameters.ContentType = 'application/octet-stream'
            $parameters.Headers['X-Attachment-Name'] = 'demo.png'
            $parameters.Body = $File
        } else {
            $parameters.ContentType = 'application/json'
            $parameters.Body = $Body | ConvertTo-Json -Compress
        }
    }
    $response = Invoke-WebRequest @parameters
    if ($response.StatusCode -ne $Expected) {
        throw "${Path}: se esperaba HTTP $Expected, se recibió $($response.StatusCode)."
    }
    if ($response.Content -and $response.Headers['Content-Type'] -match 'json') {
        return $response.Content | ConvertFrom-Json
    }
    if ($response.Content) { return $response }
}

function New-ProbeInvitation([Microsoft.PowerShell.Commands.WebRequestSession]$Admin, [hashtable]$Account) {
    $user = Send-ProbeRequest '/api/admin/usuarios' $Admin 201 $Account
    if (!$user.invitationSent) { throw 'No se envió la invitación mediante SMTP con STARTTLS.' }
    $message = $null
    for ($attempt = 0; $attempt -lt 20 -and !$message; $attempt++) {
        $messages = Invoke-RestMethod "$mailbox/api/v1/messages" -TimeoutSec 5
        $message = $messages.messages | Where-Object { ($_.To | ForEach-Object { $_.Address }) -contains $Account.email } | Select-Object -First 1
        if (!$message) { Start-Sleep -Milliseconds 250 }
    }
    if (!$message) { throw 'El buzón no recibió la invitación de demo.' }
    $mail = Invoke-RestMethod "$mailbox/api/v1/message/$($message.ID)" -TimeoutSec 5
    if ($mail.Text -notmatch ([regex]::Escape($origin) + '/activar#id=([0-9a-f-]+)&token=([^\s]+)') -or
        $Matches[1] -cne $user.id) {
        throw 'El enlace de activación no usa el origen HTTPS o la cuenta esperada.'
    }
    $initialPassword = "Aa9!$([guid]::NewGuid().ToString('N'))"
    return @{ id = $user.id; token = [uri]::UnescapeDataString($Matches[2]); password = $initialPassword }
}

function Open-ProbeAccount([string]$Email, [hashtable]$Invitation) {
    $client = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $null = Send-ProbeRequest '/api/auth/activar' $client 204 $Invitation
    $null = Send-ProbeRequest '/api/auth/login' $client 204 @{ email = $Email; password = $Invitation.password }
    return $client
}

function Verify-FreeDemo {
    $email = 'admin@example.test'
    $initialPassword = "Aa9!$([guid]::NewGuid().ToString('N'))"
    $env:RES23_FREE_PROBE_PASSWORD = $initialPassword
    try {
        Invoke-ProbeCompose up -d --no-deps app-free
        Wait-ProbeHealth 200
        $admin = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
        $null = Send-ProbeRequest '/api/auth/login' $admin 204 @{ email = $email; password = $initialPassword }
        $company = Send-ProbeRequest '/api/admin/clientes' $admin 201 @{ name = 'Lumen Taller' }
    } finally {
        Remove-Item Env:RES23_FREE_PROBE_PASSWORD -ErrorAction SilentlyContinue
    }

    Invoke-ProbeCompose up -d --force-recreate --no-deps app-free
    Wait-ProbeHealth 200
    $null = Send-ProbeRequest '/api/auth/session' $admin 401
    $admin = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $null = Send-ProbeRequest '/api/auth/login' $admin 204 @{ email = $email; password = $initialPassword }
    $companies = Send-ProbeRequest '/api/admin/clientes' $admin 200
    if ($company.id -notin $companies.items.id) { throw 'El arranque gratuito perdió los datos de PostgreSQL.' }
    $accounts = Send-ProbeRequest '/api/admin/usuarios' $admin 200
    if ($accounts.items.Count -ne 1 -or $accounts.items[0].email -cne $email) {
        throw 'El segundo arranque modificó el administrador inicial.'
    }

    Write-Host 'PASS: arranque gratuito con migraciones y alta inicial, sesión efímera y datos conservados en PostgreSQL.'
}

try {
    New-ProbeCertificates
    @(
        'server {'
        '    listen 80;'
        '    location = /probe-ca.crl { alias /fixture/probe-ca.crl; }'
        '}'
        'server {'
        '    listen 443 ssl;'
        '    ssl_certificate /fixture/server.crt;'
        '    ssl_certificate_key /fixture/server.key;'
        '    resolver 127.0.0.11 valid=1s;'
        '    location / {'
        '        set $backend http://app:8080;'
        '        proxy_pass $backend;'
        '        proxy_set_header Host $http_host;'
        '        proxy_set_header X-Forwarded-Proto https;'
        '    }'
        '}'
    ) | Set-Content -Encoding utf8 (Join-Path $fixture 'proxy.conf')

    Invoke-ProbeCompose up -d --wait postgres mailpit proxy
    $origin = "https://$(Invoke-ProbeCompose port proxy 443)"
    $mailbox = "http://$(Invoke-ProbeCompose port mailpit 8025)"
    $env:RES23_ORIGIN = $origin
    if ($FreeDemo) {
        Verify-FreeDemo
        return
    }
    Invoke-ProbeCompose run --rm --no-deps prepare migrate
    Invoke-ProbeCompose run --rm --no-deps prepare migrate

    $adminEmail = 'admin@example.test'
    $adminPassword = "Aa9!$([guid]::NewGuid().ToString('N'))"
    $env:RESOLVANTA_BOOTSTRAP_PASSWORD = $adminPassword
    try {
        Invoke-ProbeCompose run --rm --no-deps -e RESOLVANTA_BOOTSTRAP_PASSWORD prepare bootstrap-admin $adminEmail
    } finally {
        Remove-Item Env:RESOLVANTA_BOOTSTRAP_PASSWORD
    }

    Invoke-ProbeCompose up -d --no-deps app
    Wait-ProbeHealth 200
    $admin = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $null = Send-ProbeRequest '/api/auth/login' $admin 204 @{ email = $adminEmail; password = $adminPassword }
    $cookie = $admin.Cookies.GetCookies([uri]"$origin/api")['Resolvanta.Session']
    if (!$cookie -or !$cookie.Secure) { throw 'El acceso detrás del proxy no emitió una cookie segura.' }

    $company = Send-ProbeRequest '/api/admin/clientes' $admin 201 @{ name = 'Lumen Taller' }
    $otherCompany = Send-ProbeRequest '/api/admin/clientes' $admin 201 @{ name = 'Brisa Estudio' }
    $customerEmail = 'lumen@example.test'
    $otherEmail = 'brisa@example.test'
    $technicianEmail = 'soporte@example.test'
    $invitation = New-ProbeInvitation $admin @{ name = 'Cliente Lumen'; email = $customerEmail; roles = @('Client'); clientCompanyId = $company.id }
    $otherInvitation = New-ProbeInvitation $admin @{ name = 'Cliente Brisa'; email = $otherEmail; roles = @('Client'); clientCompanyId = $otherCompany.id }
    $technicianInvitation = New-ProbeInvitation $admin @{ name = 'Técnico de demo'; email = $technicianEmail; roles = @('Technician') }

    Invoke-ProbeCompose up -d --force-recreate --no-deps app
    Wait-ProbeHealth 200
    $null = Send-ProbeRequest '/api/auth/session' $admin 200
    $customer = Open-ProbeAccount $customerEmail $invitation
    $other = Open-ProbeAccount $otherEmail $otherInvitation
    $technician = Open-ProbeAccount $technicianEmail $technicianInvitation

    $knowledge = '/api/conocimiento'
    $article = Send-ProbeRequest "$knowledge/gestion" $technician 201 @{
        title = 'Calibración de etiquetadora'
        body = 'Enciende la etiquetadora, carga el rollo y selecciona Calibrar.'
        audience = 'Client'
        clientCompanyId = $company.id
    }
    $null = Send-ProbeRequest "$knowledge/gestion/$($article.id)/publicar" $technician 200 @{ version = $article.version }
    $draft = @{ title = 'Calibración de etiquetadora'; description = 'La primera etiqueta sale desplazada.' }
    $suggestions = @(Send-ProbeRequest "$knowledge/sugerencias" $customer 200 $draft)
    $restricted = @(Send-ProbeRequest "$knowledge/sugerencias" $other 200 $draft)
    if ($suggestions.Count -ne 1 -or $suggestions[0].id -cne $article.id -or $suggestions[0].number -ne 1 -or $restricted.Count) {
        throw 'Las sugerencias no respetaron la publicación y el ámbito de la empresa.'
    }
    $null = Send-ProbeRequest "$knowledge/$($article.id)" $customer 200
    $null = Send-ProbeRequest "$knowledge/$($article.id)" $other 404
    $null = Send-ProbeRequest '/api/admin/usuarios' $customer 403

    $ticket = Send-ProbeRequest '/api/incidencias' $customer 201 $draft
    $incident = "/api/incidencias/$($ticket.id)"
    $uploads = "$incident/adjuntos"
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf5kAAAAASUVORK5CYII=')
    $attachment = Send-ProbeRequest $uploads $customer 201 -File $png
    $downloadPath = "$uploads/$($attachment.id)"

    Invoke-ProbeCompose up -d --force-recreate --no-deps app
    Wait-ProbeHealth 200
    $download = Send-ProbeRequest $downloadPath $customer 200
    if ([Convert]::ToBase64String($download.Content) -cne [Convert]::ToBase64String($png)) {
        throw 'El adjunto cambió al recrear el contenedor.'
    }
    $null = Send-ProbeRequest $downloadPath ([Microsoft.PowerShell.Commands.WebRequestSession]::new()) 401
    $null = Send-ProbeRequest $incident $other 404
    $null = Send-ProbeRequest "$incident/historial" $other 404
    $null = Send-ProbeRequest $downloadPath $other 404
    $search = Send-ProbeRequest "/api/incidencias?q=$([uri]::EscapeDataString($ticket.code))" $other 200
    if ($search.items.Count) { throw 'La bandeja mostró el ticket a otra empresa.' }

    $current = Send-ProbeRequest $incident $technician 200
    $current = Send-ProbeRequest "$incident/asignar" $technician 200 @{
        version = $current.version; assigneeId = $technicianInvitation.id
    }
    $current = Send-ProbeRequest "$incident/estado" $technician 200 @{ version = $current.version; status = 'InProgress' }
    $reply = 'Calibra la etiquetadora con el rollo nuevo y repite la impresión.'
    $null = Send-ProbeRequest "$incident/comentarios" $technician 201 @{ body = $reply }
    $privateNote = 'Verificación interna con el rollo de la oficina.'
    $null = Send-ProbeRequest "$incident/comentarios" $technician 201 @{ body = $privateNote; isInternal = $true }
    $comments = Send-ProbeRequest "$incident/comentarios" $customer 200
    if ($reply -notin $comments.items.body -or $privateNote -in $comments.items.body) {
        throw 'La conversación pública omitió la respuesta o incluyó una nota interna.'
    }

    $current = Send-ProbeRequest $incident $technician 200
    $current = Send-ProbeRequest "$incident/estado" $technician 200 @{
        version = $current.version; status = 'Resolved'; detail = 'Impresión alineada tras calibrar.'
    }
    $null = Send-ProbeRequest "$incident/comentarios" $customer 201 @{ body = 'He repetido la impresión y funciona.' }
    $current = Send-ProbeRequest $incident $technician 200
    $close = @{ version = $current.version; status = 'Closed'; detail = 'Confirmado por la persona solicitante.' }
    $null = Send-ProbeRequest "$incident/estado" $customer 403 $close
    $null = Send-ProbeRequest "$incident/estado" $technician 200 $close
    if ((Send-ProbeRequest $incident $customer 200).status -cne 'Closed') {
        throw 'El solicitante no pudo verificar que soporte había cerrado la incidencia.'
    }

    Invoke-ProbeCompose stop postgres
    Wait-ProbeHealth 503
    Invoke-ProbeCompose up -d --wait postgres
    Wait-ProbeHealth 200
    if ((Send-ProbeRequest $incident $customer 200).status -cne 'Closed') {
        throw 'No se pudo consultar la incidencia cerrada al recuperar PostgreSQL.'
    }
    Write-Host 'PASS: demo HTTPS con dos empresas aisladas, sugerencias, adjuntos, conversación, cierre técnico y recuperación de PostgreSQL.'
} catch {
    Invoke-ProbeCompose logs --tail 20 app app-free postgres mailpit proxy
    throw
} finally {
    try {
        Invoke-ProbeCompose down --volumes --remove-orphans
    } finally {
        $resolved = (Resolve-Path -LiteralPath $fixture).Path
        if ([IO.Path]::GetDirectoryName($resolved) -eq $temp.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
            [IO.Path]::GetFileName($resolved) -eq $project) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
