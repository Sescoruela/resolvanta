#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$root = (Get-Location).Path
$id = [Guid]::NewGuid().ToString('N')
$project = "resolvanta-res07-$($id.Substring(0, 8))"
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = [IO.Path]::Combine($tempRoot, "resolvanta-identity-$id")
$null = [IO.Directory]::CreateDirectory($scratch)
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$composeStarted = $false
$environment = @{
    POSTGRES_USER = 'resolvanta'
    POSTGRES_DB = 'resolvanta_identity'
    POSTGRES_PASSWORD = [Guid]::NewGuid().ToString('N')
    POSTGRES_PORT = '0'
    MAILPIT_SMTP_PORT = '0'
    MAILPIT_WEB_PORT = '0'
    ASPNETCORE_ENVIRONMENT = 'Development'
    DOTNET_ENVIRONMENT = 'Development'
    Ai__Provider = 'Disabled'
    Ai__ApiKey = $null
    Ai__AutoReplyEnabled = 'false'
    Ai__DevelopmentEndpoint = $null
    'Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command' = 'None'
    Access__KeysPath = (Join-Path $scratch 'keys')
    IncidentAttachments__Directory = (Join-Path $scratch 'attachments')
    IncidentAttachments__MaxBytes = '128'
    IncidentAttachments__MaxFiles = '3'
    Smtp__Host = '127.0.0.1'
    Smtp__From = 'soporte@example.test'
    Smtp__Security = 'None'
    Smtp__Username = $null
    Smtp__Password = $null
}
$previous = @{}

function Set-TestEnvironment([string]$Name, [AllowNull()][string]$Value) {
    if (-not $previous.ContainsKey($Name)) {
        $previous[$Name] = [Environment]::GetEnvironmentVariable($Name)
    }
    [Environment]::SetEnvironmentVariable($Name, $Value)
}

function Invoke-Compose([string[]]$Arguments) {
    docker compose --file (Join-Path $root 'compose.yaml') --project-name $project --profile mail @Arguments
    if ($LASTEXITCODE -ne 0) { throw 'Falló Docker Compose para el entorno de prueba.' }
}

function Get-Binding([string]$Service, [string]$Port) {
    $binding = Invoke-Compose @('port', $Service, $Port)
    if ($binding -notmatch '^127\.0\.0\.1:(\d+)$') { throw "Falta el puerto local de $Service." }
    return $Matches[1]
}

function Start-Api([string]$Name, [string]$Activation, [string]$Reset, [string]$Session) {
    $socket = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $socket.Start()
    $port = $socket.LocalEndpoint.Port
    $socket.Stop()
    $base = "http://127.0.0.1:$port"
    Set-TestEnvironment 'Access__PublicUrl' $base
    Set-TestEnvironment 'Access__ActivationLifetime' $Activation
    Set-TestEnvironment 'Access__ResetLifetime' $Reset
    Set-TestEnvironment 'Access__SessionLifetime' $Session
    $processArgs = @{
        FilePath = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
        ArgumentList = @('src/Resolvanta.Web/bin/Release/net10.0/Resolvanta.Web.dll', '--urls', $base)
        WorkingDirectory = $root
        RedirectStandardOutput = (Join-Path $scratch "$Name.stdout")
        RedirectStandardError = (Join-Path $scratch "$Name.stderr")
        PassThru = $true
    }
    if ($IsWindows) { $processArgs.WindowStyle = 'Hidden' }
    $process = Start-Process @processArgs
    $processes.Add($process)
    for ($i = 0; $i -lt 40 -and -not $process.HasExited; $i++) {
        try {
            if ((Invoke-WebRequest "$base/healthz" -TimeoutSec 2).StatusCode -eq 200) { return $base }
        } catch { Start-Sleep -Milliseconds 250 }
    }
    if ($process.HasExited) { Get-Content -LiteralPath $processArgs.RedirectStandardError | Write-Host }
    throw "La API de prueba $Name no arrancó."
}

function Send-Request([string]$Base, [string]$Path, [Microsoft.PowerShell.Commands.WebRequestSession]$Client,
    [int]$Expected, [hashtable]$Body, [switch]$WithoutCsrf) {
    $headers = @{}
    $arguments = @{ Uri = "$Base$Path"; WebSession = $Client; SkipHttpErrorCheck = $true; TimeoutSec = 20 }
    if ($null -ne $Body) {
        if ($WithoutCsrf) {
            $null = $Client.Headers.Remove('X-XSRF-TOKEN')
        } else {
            $null = Send-Request $Base '/api/auth/csrf' $Client 204
            $headers['X-XSRF-TOKEN'] = $Client.Cookies.GetCookies([Uri]$Base)['XSRF-TOKEN'].Value
        }
        $arguments.Method = 'Post'
        $arguments.ContentType = 'application/json'
        $arguments.Body = $Body | ConvertTo-Json -Compress
        $arguments.Headers = $headers
    }
    $response = Invoke-WebRequest @arguments
    if ($response.StatusCode -ne $Expected) {
        if ($response.StatusCode -ge 500) {
            Get-ChildItem -LiteralPath $scratch -Filter *.stdout |
                Select-String -Pattern 'System\.InvalidOperationException|System\.NotSupportedException' |
                ForEach-Object { ($_.Line -split ': ', 2)[0].Trim() } | Sort-Object -Unique | Write-Host
        }
        throw "${Path}: se esperaba $Expected y se recibió $($response.StatusCode)."
    }
    if ($response.Content -and $response.Headers['Content-Type'] -match 'json') {
        return $response.Content | ConvertFrom-Json
    }
}

function Read-MailToken([string]$Mailbox, [string]$Address, [string]$Route, [string]$Ignore) {
    $diagnostic = 'sin mensajes'
    for ($i = 0; $i -lt 40; $i++) {
        $list = Invoke-RestMethod "$Mailbox/api/v1/messages"
        $message = $list.messages | Where-Object { ($_.To | ForEach-Object { $_.Address }) -contains $Address } | Select-Object -First 1
        $diagnostic = "mensajes=$($list.total); destinatario=$($null -ne $message)"
        if ($message) {
            $detail = Invoke-RestMethod "$Mailbox/api/v1/message/$($message.ID)"
            $diagnostic += "; campos=$($detail.PSObject.Properties.Name -join ','); texto=$(([string]$detail.Text).Length); ruta=$(([string]$detail.Text).Contains($Route))"
            if ($detail.Text -match ([regex]::Escape($Route) + '#id=([0-9a-f-]+)&token=([^\s]+)')) {
                $token = [Uri]::UnescapeDataString($Matches[2])
                if ($token -cne $Ignore) { return @{ id = $Matches[1]; token = $token } }
            }
        }
        Start-Sleep -Milliseconds 200
    }
    throw "No llegó el correo esperado de $Route ($diagnostic)."
}

. (Join-Path $PSScriptRoot 'Verify-IncidentWorkflow.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentConversation.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentAttachments.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentRelations.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentNotifications.ps1')
. (Join-Path $PSScriptRoot 'Verify-KnowledgeArticles.ps1')
. (Join-Path $PSScriptRoot 'Verify-ArticleSuggestions.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentAi.ps1')
. (Join-Path $PSScriptRoot 'Verify-IncidentAiProposals.ps1')
. (Join-Path $PSScriptRoot 'Verify-AiEvaluation.ps1')
. (Join-Path $PSScriptRoot 'Verify-Administration.ps1')

function New-ConcurrentIncidents([string]$Base, [Microsoft.PowerShell.Commands.WebRequestSession]$Client) {
    $actions = foreach ($number in 1..4) {
        @{ Client = $Client; Body = @{ title = "Alta simultánea $number"; description = 'Prueba ficticia de concurrencia' } }
    }
    foreach ($result in (Send-ConcurrentPosts $Base '/api/incidencias' $actions)) {
        if ($result.Status -ne 201) { throw 'El alta simultánea no devolvió 201.' }
        $result.Body
    }
}

function New-ActiveTestClient([string]$Base, [string]$Mailbox, [Microsoft.PowerShell.Commands.WebRequestSession]$Admin,
    [string]$Email, [string]$Role, [string]$CompanyId) {
    $body = @{ name = 'Cuenta ficticia'; email = $Email; roles = @($Role) }
    if ($CompanyId) { $body.clientCompanyId = $CompanyId }
    $invite = Send-Request $Base '/api/admin/usuarios' $Admin 201 $body
    if (-not $invite.invitationSent) { throw 'No llegó el correo para una cuenta ficticia.' }
    $client = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $password = 'T!' + [Guid]::NewGuid().ToString('N')
    $activation = Read-MailToken $Mailbox $Email '/activar'
    $activation.password = $password
    Send-Request $Base '/api/auth/activar' $client 204 $activation | Out-Null
    Send-Request $Base '/api/auth/login' $client 204 @{ email = $Email; password = $password } | Out-Null
    return $client
}

try {
    foreach ($item in $environment.GetEnumerator()) { Set-TestEnvironment $item.Key $item.Value }
    $composeStarted = $true
    Invoke-Compose @('up', '--detach', '--wait', 'postgres', 'mailpit')
    $pgPort = Get-Binding 'postgres' '5432'
    $mailbox = 'http://127.0.0.1:' + (Get-Binding 'mailpit' '8025')
    Set-TestEnvironment 'Smtp__Port' (Get-Binding 'mailpit' '1025')
    Set-TestEnvironment 'ConnectionStrings__Resolvanta' "Host=127.0.0.1;Port=$pgPort;Database=$env:POSTGRES_DB;Username=$env:POSTGRES_USER;Password=$env:POSTGRES_PASSWORD"

    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'Falló dotnet tool restore.' }
    dotnet build src/Resolvanta.Web -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }
    dotnet ef database update CreateIncidents --project src/Resolvanta.Web --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Falló la migración de la base temporal.' }

    $adminEmail = 'admin@example.test'
    $adminPassword = 'T!' + [Guid]::NewGuid().ToString('N')
    Set-TestEnvironment 'RESOLVANTA_BOOTSTRAP_PASSWORD' $adminPassword
    dotnet src/Resolvanta.Web/bin/Release/net10.0/Resolvanta.Web.dll bootstrap-admin $adminEmail
    if ($LASTEXITCODE -ne 0) { throw 'Falló el alta del primer administrador.' }
    dotnet src/Resolvanta.Web/bin/Release/net10.0/Resolvanta.Web.dll bootstrap-admin $adminEmail
    if ($LASTEXITCODE -ne 1) { throw 'Se esperaba rechazar el alta inicial repetida.' }
    Set-TestEnvironment 'RESOLVANTA_BOOTSTRAP_PASSWORD' $null

    $legacyId = [Guid]::NewGuid()
    Invoke-TestSql @"
insert into resolvanta."Incidents" ("Id", "Title", "Description", "CreatedById", "RequesterId", "Status", "CreatedAt")
select '$legacyId', 'Incidencia anterior', 'Contenido ficticio anterior a la migración', "Id", "Id", 'New', now()
from resolvanta."AspNetUsers" where "NormalizedEmail" = 'ADMIN@EXAMPLE.TEST';
"@ | Out-Null
    dotnet ef database update AddIncidentLifecycle --project src/Resolvanta.Web --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Falló la migración del ciclo de vida.' }
    Invoke-TestSql @"
insert into resolvanta."IncidentEvents" ("Id", "IncidentId", "ActorId", "Kind", "CreatedAt", "PreviousValues", "NewValues", "IsPublic")
select '$([Guid]::NewGuid())', "Id", "CreatedById", 'DescriptionChanged', now(), jsonb_build_object('title', 'Título previo'),
    jsonb_build_object('title', "Title"), false from resolvanta."Incidents" where "Id" = '$legacyId';
"@ | Out-Null
    dotnet ef database update --project src/Resolvanta.Web --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Falló la migración de incidencias existentes.' }
    dotnet ef database update --project src/Resolvanta.Web --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Volver a aplicar la migración debe ser seguro.' }
    $history = Invoke-TestSql 'select count(*) from public."__EFMigrationsHistory";'
    if ($history -cne '12') { throw 'El historial público no conservó las doce migraciones.' }
    $priorEvent = Invoke-TestSql @"
select "PreviousValues"->>'title' from resolvanta."IncidentEvents" where "IncidentId" = '$legacyId' and "CommentId" is null;
"@
    if ($priorEvent -cne 'Título previo') { throw 'Se perdió un evento de la versión anterior.' }

    $base = Start-Api 'normal' '1.00:00:00' '01:00:00' '08:00:00'
    $admin = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $client = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $email = 'cliente@example.test'
    $password = 'T!' + [Guid]::NewGuid().ToString('N')
    $newPassword = 'T!' + [Guid]::NewGuid().ToString('N')
    $login = @{ email = $email; password = $password }
    Send-Request $base '/api/auth/login' $admin 400 @{ email = $adminEmail; password = $adminPassword } -WithoutCsrf
    Send-Request $base '/api/admin/clientes' $client 401 @{ name = 'Denegado' }
    Send-Request $base '/api/auth/login' $admin 204 @{ email = $adminEmail; password = $adminPassword }
    $adminUser = Send-Request $base '/api/auth/session' $admin 200

    $legacy = Send-Request $base "/api/incidencias/$legacyId" $admin 200
    if ($legacy.id -ne $legacyId -or $legacy.code -cne 'SUP-1' -or $legacy.status -cne 'New' -or -not $legacy.version -or $legacy.assigneeId) {
        throw 'Una incidencia anterior no mantuvo su identidad y estado al migrar.'
    }
    $preserved = Invoke-TestSql "select ""Title"" from resolvanta.""Incidents"" where ""Id"" = '$legacyId';"
    if ($preserved -cne 'Incidencia anterior') { throw 'No se conservó el contenido de la incidencia existente.' }
    Send-Request $base "/api/admin/usuarios/$($adminUser.id)/desactivar" $admin 409 @{}
    $company = Send-Request $base '/api/admin/clientes' $admin 201 @{ name = 'Cliente ficticio' }
    Send-Request $base '/api/admin/usuarios' $admin 400 @{ name = 'Incorrecto'; email = $email; roles = @('Client') }
    Send-Request $base '/api/admin/usuarios' $admin 400 @{ name = 'Incorrecto'; email = $email; roles = @('Client','Administrator'); clientCompanyId = $company.id }
    $invite = Send-Request $base '/api/admin/usuarios' $admin 201 @{ name = 'Usuario ficticio'; email = $email; roles = @('Client'); clientCompanyId = $company.id }
    if (-not $invite.invitationSent) { throw 'La invitación no se envió al buzón local.' }
    Send-Request $base '/api/auth/login' $client 401 $login
    $activation = Read-MailToken $mailbox $email '/activar'
    $activation.password = $password
    Send-Request $base '/api/auth/activar' $client 204 $activation
    Send-Request $base '/api/auth/activar' $client 400 $activation
    Send-Request $base '/api/auth/login' $client 204 $login
    $user = Send-Request $base '/api/auth/session' $client 200
    if ($user.clientCompanyId -cne $company.id -or @($user.roles).Count -ne 1 -or $user.roles[0] -cne 'Client') {
        throw 'El alcance de la cuenta cliente no coincide con la invitación.'
    }
    Send-Request $base '/api/admin/clientes' $client 403 @{ name = 'Denegado' }

    $secondCompany = Send-Request $base '/api/admin/clientes' $admin 201 @{ name = 'Segundo cliente ficticio' }
    $secondClient = New-ActiveTestClient $base $mailbox $admin 'segundo@example.test' 'Client' $secondCompany.id
    $employee = New-ActiveTestClient $base $mailbox $admin 'empleado@example.test' 'Employee'
    $technician = New-ActiveTestClient $base $mailbox $admin 'tecnico@example.test' 'Technician'
    $anonymous = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $firstPath = "/api/clientes/$($company.id)"
    $secondPath = "/api/clientes/$($secondCompany.id)"
    $firstResult = Send-Request $base $firstPath $client 200
    $secondResult = Send-Request $base $secondPath $secondClient 200
    if ($firstResult.id -cne $company.id -or $firstResult.name -cne $company.name -or
        $secondResult.id -cne $secondCompany.id -or $secondResult.name -cne $secondCompany.name) {
        throw 'Una cuenta cliente no obtuvo los datos de su propia empresa.'
    }
    if (Compare-Object @('id','name') @($firstResult.PSObject.Properties.Name)) {
        throw 'La respuesta expuso datos adicionales de la empresa.'
    }
    Send-Request $base $secondPath $client 404
    Send-Request $base ($secondPath + '?clientCompanyId=' + $company.id) $client 404
    Send-Request $base $firstPath $secondClient 404
    Send-Request $base "/api/clientes/$([Guid]::NewGuid())" $client 404
    Send-Request $base $firstPath $anonymous 401
    Send-Request $base $firstPath $employee 404
    Send-Request $base $secondPath $employee 404
    Send-Request $base $firstPath $technician 200 | Out-Null
    Send-Request $base $secondPath $technician 200 | Out-Null
    Send-Request $base $firstPath $admin 200 | Out-Null
    Send-Request $base $secondPath $admin 200 | Out-Null
    'PASS: aislamiento de empresas y ámbito de los roles internos.'

    $colleague = New-ActiveTestClient $base $mailbox $admin 'companero@example.test' 'Client' $company.id
    $otherEmployee = New-ActiveTestClient $base $mailbox $admin 'empleada2@example.test' 'Employee'
    $employeeUser = Send-Request $base '/api/auth/session' $employee 200
    $technicianUser = Send-Request $base '/api/auth/session' $technician 200
    $secondUser = Send-Request $base '/api/auth/session' $secondClient 200
    $incidentPath = '/api/incidencias'
    $example = @{ title = 'Incidencia del primer cliente'; description = 'Descripción ficticia' }
    Send-Request $base $incidentPath $anonymous 401
    Send-Request $base $incidentPath $client 400 $example -WithoutCsrf
    Send-Request $base $incidentPath $admin 403 $example
    Send-Request $base $incidentPath $client 400 @{ title = ' '; description = 'Descripción ficticia' }
    Send-Request $base $incidentPath $client 403 ($example + @{ requesterId = $secondUser.id })
    Send-Request $base $incidentPath $employee 403 ($example + @{ requesterId = $user.id })
    Send-Request $base $incidentPath $technician 404 ($example + @{ requesterId = [Guid]::NewGuid() })

    $firstIncident = Send-Request $base $incidentPath $client 201 ($example + @{ clientCompanyId = $secondCompany.id; status = 'Closed' })
    $secondIncident = Send-Request $base $incidentPath $secondClient 201 @{ title = 'Incidencia del segundo cliente'; description = 'Contenido ficticio' }
    $internal = Send-Request $base $incidentPath $employee 201 @{ title = 'Incidencia interna'; description = 'Contenido interno ficticio' }
    $otherInternal = Send-Request $base $incidentPath $otherEmployee 201 @{ title = 'Otra incidencia interna'; description = 'Otro contenido ficticio' }
    $onBehalf = Send-Request $base $incidentPath $technician 201 @{ title = 'Abierta por soporte'; description = 'En nombre de una persona cliente'; requesterId = $user.id }

    if ($firstIncident.clientCompanyId -cne $company.id -or $secondIncident.clientCompanyId -cne $secondCompany.id -or
        $firstIncident.status -cne 'New' -or $firstIncident.createdById -cne $user.id -or $firstIncident.requesterId -cne $user.id -or
        $null -ne $internal.clientCompanyId -or $internal.requesterId -cne $employeeUser.id -or
        $onBehalf.clientCompanyId -cne $company.id -or $onBehalf.createdById -cne $technicianUser.id -or $onBehalf.requesterId -cne $user.id) {
        throw 'El estado, la empresa o la autoría de una incidencia difieren de la cuenta autorizada.'
    }

    $visible = Send-Request $base "$incidentPath/$($firstIncident.id)" $colleague 200
    if ($visible.description -cne $example.description) { throw 'El compañero de empresa no obtuvo el detalle esperado.' }
    Send-Request $base "$incidentPath/$($firstIncident.id)" $secondClient 404
    Send-Request $base "$incidentPath/$($secondIncident.id)" $client 404
    Send-Request $base "$incidentPath/$($internal.id)" $client 404
    Send-Request $base "$incidentPath/$($otherInternal.id)" $employee 404
    Send-Request $base "$incidentPath/$($internal.id)" $employee 200 | Out-Null
    Send-Request $base "$incidentPath/$($otherInternal.id)" $technician 200 | Out-Null
    $adminIncident = Send-Request $base "$incidentPath/$($firstIncident.id)" $admin 200
    if (Compare-Object @('id','status','clientCompanyId','clientCompanyName','assigneeId','version','code') @($adminIncident.PSObject.Properties.Name)) {
        throw 'La vista de asignación expuso campos de contenido.'
    }

    $firstPage = Send-Request $base ($incidentPath + '?limit=1') $client 200
    if (@($firstPage.items).Count -ne 1 -or $firstPage.items[0].id -cne $onBehalf.id -or -not $firstPage.nextBefore) {
        throw 'La primera página no se filtró antes de aplicar el límite.'
    }
    $nextPage = Send-Request $base ($incidentPath + '?limit=1&before=' + $firstPage.nextBefore) $client 200
    if (@($nextPage.items).Count -ne 1 -or $nextPage.items[0].id -cne $firstIncident.id -or $null -ne $nextPage.nextBefore -or
        'description' -in $nextPage.items[0].PSObject.Properties.Name) {
        throw 'El cursor de incidencias devolvió datos fuera de la página esperada.'
    }
    $employeeList = Send-Request $base $incidentPath $employee 200
    if (@($employeeList.items).Count -ne 1 -or $employeeList.items[0].id -cne $internal.id) {
        throw 'El listado del empleado contiene incidencias fuera de su ámbito.'
    }
    Send-Request $base ($incidentPath + '?limit=101') $client 400
    Send-Request $base ($incidentPath + '?before=0') $client 400

    $race = @(New-ConcurrentIncidents $base $client)
    $codes = @($firstIncident, $secondIncident, $internal, $otherInternal, $onBehalf) + $race | ForEach-Object { $_.code }
    if ($race.Count -ne 4 -or @($codes | Sort-Object -Unique).Count -ne 9 -or ($codes | Where-Object { $_ -notmatch '^SUP-\d+$' })) {
        throw 'PostgreSQL no generó un código único para cada incidencia.'
    }
    'PASS: alta de incidencias, código único concurrente, paginación y aislamiento.'

    $incidentFixture = @{
        Base = $base; Mailbox = $mailbox; Admin = $admin; Client = $client; Colleague = $colleague
        Technician = $technician; TechnicianId = $technicianUser.id; EmployeeId = $employeeUser.id
        OtherClient = $secondClient; First = $firstIncident; Second = $secondIncident
        Employee = $employee; Internal = $internal; OtherInternal = $otherInternal
    }
    Verify-IncidentWorkflow $incidentFixture
    Verify-IncidentConversation $incidentFixture
    Verify-IncidentAttachments $incidentFixture $environment.IncidentAttachments__Directory
    Verify-IncidentRelations $incidentFixture

    $codeFilter = '/api/incidencias?q=' + [Uri]::EscapeDataString($firstIncident.code)
    $byCode = Send-Request $base $codeFilter $client 200
    $hiddenCode = Send-Request $base $codeFilter $secondClient 200
    $adminCode = Send-Request $base $codeFilter $admin 200
    if (@($byCode.items).Count -ne 1 -or $byCode.items[0].id -cne $firstIncident.id -or
        @($hiddenCode.items).Count -ne 0 -or @($adminCode.items).Count -ne 1 -or $adminCode.items[0].title) {
        throw 'La búsqueda por código no respeta el ámbito.'
    }
    $titleFilter = '/api/incidencias?q=' + [Uri]::EscapeDataString('INCIDENCIA CORREGIDA')
    $title = Send-Request $base $titleFilter $client 200
    $privateTitle = Send-Request $base $titleFilter $admin 200
    $foreignTitle = Send-Request $base $titleFilter $secondClient 200
    $literalWildcard = Send-Request $base '/api/incidencias?q=%25' $client 200
    if (@($title.items).Count -ne 1 -or $title.items[0].id -cne $firstIncident.id -or
        @($privateTitle.items).Count -ne 0 -or @($foreignTitle.items).Count -ne 0 -or @($literalWildcard.items).Count -ne 0) {
        throw 'La búsqueda por título expone datos o interpreta comodines introducidos por el usuario.'
    }
    $filter = '/api/incidencias?status=InProgress&priority=Critical&assignment=assigned'
    $techFiltered = Send-Request $base $filter $technician 200
    $adminFiltered = Send-Request $base $filter $admin 200
    if (@($techFiltered.items).Count -ne 1 -or $techFiltered.items[0].id -cne $firstIncident.id -or
        -not $techFiltered.items[0].assigneeName -or @($adminFiltered.items).Count -ne 0) {
        throw 'Los filtros de estado, prioridad y asignación no respetan la proyección autorizada.'
    }
    Send-Request $base '/api/incidencias?assignment=invalid' $client 400
    Send-Request $base '/api/incidencias/tecnicos' $client 403
    Send-Request $base '/api/incidencias/tecnicos' $anonymous 401
    $roster = @(Send-Request $base '/api/incidencias/tecnicos' $admin 200)
    if ($technicianUser.id -cnotin @($roster.id) -or $employeeUser.id -cin @($roster.id) -or
        (Compare-Object @('id','name') @($roster[0].PSObject.Properties.Name))) {
        throw 'La lista para asignar no se limita a los técnicos activos y sus datos básicos.'
    }
    'PASS: búsqueda, filtros combinados y lista de técnicos sin fugas de información.'
    Verify-IncidentNotificationsAndSummary $incidentFixture
    Verify-KnowledgeArticles $incidentFixture
    Verify-ArticleSuggestions $incidentFixture
    Verify-IncidentAi $incidentFixture
    Verify-IncidentAiProposals $incidentFixture
    Verify-Administration $incidentFixture

    Send-Request $base '/api/auth/recuperar' $client 202 @{ email = 'inexistente@example.test' }
    Send-Request $base '/api/auth/recuperar' $client 202 @{ email = $email }
    $reset = Read-MailToken $mailbox $email '/restablecer'
    $reset.password = $newPassword
    Send-Request $base '/api/auth/restablecer' $client 204 $reset
    Send-Request $base '/api/auth/session' $client 401
    Send-Request $base '/api/auth/restablecer' $client 400 $reset
    Send-Request $base '/api/auth/login' $client 401 $login
    $login.password = $newPassword
    Send-Request $base '/api/auth/login' $client 204 $login
    Send-Request $base '/api/auth/logout' $client 204 @{}
    Send-Request $base '/api/auth/session' $client 401
    Send-Request $base '/api/auth/login' $client 204 $login

    $short = Start-Api 'short' '00:00:03' '00:00:03' '00:00:03'
    $shortAdmin = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $shortClient = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    Send-Request $short '/api/auth/login' $shortAdmin 204 @{ email = $adminEmail; password = $adminPassword }
    $otherEmail = 'caduca@example.test'
    $shortInvite = Send-Request $short '/api/admin/usuarios' $shortAdmin 201 @{ name = 'Invitación corta'; email = $otherEmail; roles = @('Employee') }
    if (-not $shortInvite.invitationSent) { throw 'No se envió la invitación de vida corta.' }
    $expired = Read-MailToken $mailbox $otherEmail '/activar'
    $expired.password = $password
    Send-Request $short '/api/auth/login' $shortClient 204 $login
    Send-Request $short '/api/auth/session' $shortClient 200 | Out-Null
    Send-Request $short '/api/auth/recuperar' $shortClient 202 @{ email = $email }
    $expiredReset = Read-MailToken $mailbox $email '/restablecer' $reset.token
    $expiredReset.password = $password
    if ($expiredReset.token -eq $reset.token) { throw 'Falta el segundo correo de recuperación.' }
    Start-Sleep -Seconds 4
    Send-Request $short '/api/auth/session' $shortClient 401
    Send-Request $short '/api/auth/activar' $shortClient 400 $expired
    Send-Request $short '/api/auth/restablecer' $shortClient 400 $expiredReset
    Send-Request $base "/api/admin/usuarios/$($invite.id)/desactivar" $admin 204 @{}
    Send-Request $base '/api/auth/session' $client 401
    Send-Request $base '/api/auth/login' $client 401 $login
    Send-Request $base $firstPath $client 401
    'PASS: alta por invitación, roles, CSRF, tokens, recuperación, expiración y baja.'
} finally {
    foreach ($process in $processes) {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id }
        $process.WaitForExit()
        $process.Dispose()
    }
    if ($composeStarted) {
        docker compose --file (Join-Path $root 'compose.yaml') --project-name $project --profile mail down --volumes
        if ($LASTEXITCODE -ne 0) { Write-Warning "No se pudo retirar el entorno temporal $project." }
    }
    foreach ($item in $previous.GetEnumerator()) { [Environment]::SetEnvironmentVariable($item.Key, $item.Value) }
    $actual = (Resolve-Path -LiteralPath $scratch).Path
    if ([IO.Path]::GetDirectoryName($actual).TrimEnd([IO.Path]::DirectorySeparatorChar) -ceq $tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        [IO.Path]::GetFileName($actual) -ceq "resolvanta-identity-$id") {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
    Pop-Location
}
