#Requires -Version 7.2
param(
    [Parameter(Mandatory)]
    [string]$Image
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

    $email = 'employee@example.test'
    $user = Send-ProbeRequest '/api/admin/usuarios' $admin 201 @{ name = 'Cuenta de ensayo'; email = $email; roles = @('Employee') }
    if (!$user.invitationSent) { throw 'No se envió la invitación mediante SMTP con STARTTLS.' }
    $message = $null
    for ($attempt = 0; $attempt -lt 20 -and !$message; $attempt++) {
        $messages = Invoke-RestMethod "$mailbox/api/v1/messages" -TimeoutSec 5
        $message = $messages.messages | Where-Object { ($_.To | ForEach-Object { $_.Address }) -contains $email } | Select-Object -First 1
        if (!$message) { Start-Sleep -Milliseconds 250 }
    }
    if (!$message) { throw 'El buzón no recibió la invitación de demo.' }
    $mail = Invoke-RestMethod "$mailbox/api/v1/message/$($message.ID)" -TimeoutSec 5
    if ($mail.Text -notmatch ([regex]::Escape($origin) + '/activar#id=([0-9a-f-]+)&token=([^\s]+)')) {
        throw 'El enlace de activación no usa el origen HTTPS de la demo.'
    }
    $employeePassword = "Aa9!$([guid]::NewGuid().ToString('N'))"
    $activation = @{ id = $Matches[1]; token = [uri]::UnescapeDataString($Matches[2]); password = $employeePassword }

    Invoke-ProbeCompose up -d --force-recreate --no-deps app
    Wait-ProbeHealth 200
    $null = Send-ProbeRequest '/api/auth/session' $admin 200
    $employee = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $null = Send-ProbeRequest '/api/auth/activar' $employee 204 $activation
    $null = Send-ProbeRequest '/api/auth/login' $employee 204 @{ email = $email; password = $employeePassword }

    $ticket = Send-ProbeRequest '/api/incidencias' $employee 201 @{ title = 'Incidencia ficticia'; description = 'Prueba de persistencia del adjunto' }
    $uploads = "/api/incidencias/$($ticket.id)/adjuntos"
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf5kAAAAASUVORK5CYII=')
    $attachment = Send-ProbeRequest $uploads $employee 201 -File $png

    Invoke-ProbeCompose up -d --force-recreate --no-deps app
    Wait-ProbeHealth 200
    $download = Send-ProbeRequest "$uploads/$($attachment.id)" $employee 200
    if ([Convert]::ToBase64String($download.Content) -cne [Convert]::ToBase64String($png)) {
        throw 'El adjunto cambió al recrear el contenedor.'
    }
    $null = Send-ProbeRequest "$uploads/$($attachment.id)" ([Microsoft.PowerShell.Commands.WebRequestSession]::new()) 401
    Invoke-ProbeCompose stop postgres
    Wait-ProbeHealth 503
    Write-Host 'PASS: PostgreSQL exclusivo con TLS, migraciones, HTTPS, SMTP STARTTLS, sesión y adjuntos persistentes, y detección de caída de la base.'
} catch {
    Invoke-ProbeCompose logs --tail 20 app postgres mailpit proxy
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
