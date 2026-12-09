function Verify-Administration([hashtable]$Fixture) {
    $base = Start-Api 'admin-verification' '1.00:00:00' '01:00:00' '08:00:00'
    $admin = $Fixture.Admin
    $technician = $Fixture.Technician
    $other = $Fixture.OtherClient
    $directory = '/api/admin'
    $companies = "$directory/clientes"
    $users = "$directory/usuarios"
    $categories = "$directory/categorias"
    Send-Request $base $companies $technician 403
    Send-Request $base $users $other 403
    Send-Request $base $categories $technician 403
    Send-Request $base $companies $admin 400 @{ name = 'Sin CSRF' } -WithoutCsrf

    $session = Send-Request $base '/api/auth/session' $admin 200
    Send-Request $base "$users/$($session.id)/roles" $admin 409 @{ roles = @('Employee') }
    Send-Request $base "$users/$($session.id)/desactivar" $admin 409 @{}
    Send-Request $base "$users/4a0426fc-f19c-4c94-8a2c-f7a6eb55e0c3/reactivar" $admin 404 @{}
    $service = Send-Request $base "$($users)?q=system.invalid" $admin 200
    if (@($service.items).Count) { throw 'El listado expuso la identidad de servicio.' }

    $company = Send-Request $base $companies $admin 201 @{ name = 'Empresa de administración %' }
    $companyPath = "$companies/$($company.id)/estado"
    $found = Send-Request $base "$($companies)?q=%25&active=true" $admin 200
    if (@($found.items).Count -ne 1 -or $found.items[0].id -cne $company.id) {
        throw 'El filtro de empresas activas no respetó la búsqueda literal.'
    }

    $email = 'administrado@example.test'
    $password = 'T!' + [Guid]::NewGuid().ToString('N')
    $customer = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $parked = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $invite = Send-Request $base $users $admin 201 @{
        name = 'Cliente administrado'; email = $email; clientCompanyId = $company.id; roles = @('Client')
    }
    if (!$invite.invitationSent) { throw 'No se envió la invitación inicial.' }
    $activation = Read-MailToken $Fixture.Mailbox $email '/activar'
    $oldToken = $activation.token
    $activation.password = $password
    Send-Request $base '/api/auth/activar' $customer 204 $activation
    Send-Request $base '/api/auth/login' $customer 204 @{ email = $email; password = $password }
    Send-Request $base '/api/auth/login' $parked 204 @{ email = $email; password = $password }
    $rows = (Send-Request $base "$($users)?q=administrado%40example.test" $admin 200).items
    if (@($rows).Count -ne 1 -or $rows[0].id -cne $invite.id -or $rows[0].status -cne 'Active' -or
        $rows[0].roles[0] -cne 'Client' -or $rows[0].companyName -cne $company.name) {
        throw 'La información administrativa no reflejó la cuenta y su empresa.'
    }
    Send-Request $base "$users/$($invite.id)/roles" $admin 400 @{ roles = @('Client','Technician') }
    Send-Request $base "$users/$($invite.id)/roles" $admin 400 @{ roles = @('Employee') }

    $category = Send-Request $base $categories $admin 201 @{ name = 'Soporte de facturación' }
    Send-Request $base $categories $admin 409 @{ name = 'SOPORTE DE FACTURACIÓN' }
    $incident = Send-Request $base '/api/incidencias' $customer 201 @{
        title = 'Incidencia administrativa ficticia'; description = 'Consulta de la empresa de pruebas'; categoryId = $category.id
    }
    $articleId = Publish-TestArticle $base $technician @{
        title = 'Guía de la empresa administrada'; body = 'Guía ficticia'
        audience = 'Client'; clientCompanyId = $company.id
    }
    $path = "/api/incidencias/$($incident.id)"
    if ($incident.categoryId -cne $category.id -or $incident.categoryName -cne $category.name) {
        throw 'La incidencia no conservó la categoría elegida al abrirla.'
    }
    Send-Request $base "$path/categoria" $customer 403 @{ categoryId = $null; version = $incident.version }
    Send-Request $base "$categories/$($category.id)" $admin 204 @{ name = 'Facturación'; active = $false; version = $category.version }
    Send-Request $base "$categories/$($category.id)" $admin 409 @{ name = 'Nombre obsoleto'; active = $true; version = $category.version }
    $catalog = @(Send-Request $base '/api/incidencias/categorias' $customer 200)
    if ($category.id -in $catalog.id -or (Send-Request $base $path $customer 200).categoryName -cne 'Facturación') {
        throw 'La baja de categoría alteró la referencia previa o mantuvo una opción inactiva.'
    }
    Send-Request $base '/api/incidencias' $customer 400 @{ title = 'Otra'; description = 'Prueba'; categoryId = $category.id }
    $new = Send-Request $base $categories $admin 201 @{ name = 'Gestión de cuenta' }
    Send-Request $base "$path/categoria" $technician 200 @{ categoryId = $new.id; version = $incident.version } | Out-Null
    Send-Request $base "$path/categoria" $technician 409 @{ categoryId = $new.id; version = $incident.version }
    if ((Send-Request $base $path $customer 200).categoryId -cne $new.id) { throw 'No se conservó la reclasificación de soporte.' }

    Send-Request $base $companyPath $admin 204 @{ active = $false }
    Send-Request $base '/api/auth/session' $customer 401
    Send-Request $base '/api/auth/login' $customer 401 @{ email = $email; password = $password }
    $disabledCompanies = (Send-Request $base "$($companies)?q=%25&active=false" $admin 200).items
    if (@($disabledCompanies).Count -ne 1 -or $disabledCompanies[0].id -cne $company.id) {
        throw 'La empresa inactiva desapareció del catálogo administrativo.'
    }
    Send-Request $base "/api/conocimiento/$articleId" $technician 200 | Out-Null
    Send-Request $base $path $technician 200 | Out-Null
    Send-Request $base $companyPath $admin 204 @{ active = $true }
    Send-Request $base '/api/auth/session' $parked 401
    Send-Request $base '/api/auth/login' $customer 204 @{ email = $email; password = $password }
    Send-Request $base "/api/conocimiento/$articleId" $customer 200 | Out-Null
    Send-Request $base $path $customer 200 | Out-Null

    $account = "$users/$($invite.id)"
    Send-Request $base "$account/desactivar" $admin 204 @{}
    Send-Request $base '/api/auth/session' $customer 401
    $reactivated = Send-Request $base "$account/reactivar" $admin 200 @{}
    if (!$reactivated.invitationSent) { throw 'No se envió la nueva activación.' }
    Send-Request $base '/api/auth/login' $customer 401 @{ email = $email; password = $password }
    Send-Request $base '/api/auth/activar' $customer 400 $activation | Out-Null
    $fresh = Read-MailToken $Fixture.Mailbox $email '/activar' $oldToken
    $freshPassword = 'T!' + [Guid]::NewGuid().ToString('N')
    $fresh.password = $freshPassword
    Send-Request $base '/api/auth/activar' $customer 204 $fresh
    Send-Request $base '/api/auth/login' $customer 204 @{ email = $email; password = $freshPassword }
    if ((Send-Request $base $path $customer 200).createdById -cne $invite.id) {
        throw 'La reactivación cambió la identidad de la cuenta.'
    }

    $staffEmail = 'roles-administrados@example.test'
    $staff = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $staffInvite = Send-Request $base $users $admin 201 @{ name = 'Cuenta de roles'; email = $staffEmail; roles = @('Employee') }
    $staffActivation = Read-MailToken $Fixture.Mailbox $staffEmail '/activar'
    $staffActivation.password = 'T!' + [Guid]::NewGuid().ToString('N')
    Send-Request $base "$users/$($staffInvite.id)/reenviar" $admin 204 @{}
    Send-Request $base '/api/auth/activar' $staff 204 $staffActivation
    $staffLogin = @{ email = $staffEmail; password = $staffActivation.password }
    Send-Request $base '/api/auth/login' $staff 204 $staffLogin
    Send-Request $base "$users/$($staffInvite.id)/roles" $admin 204 @{ roles = @('Technician') }
    Send-Request $base '/api/auth/session' $staff 401
    Send-Request $base '/api/auth/login' $staff 204 $staffLogin
    $roles = (Send-Request $base '/api/auth/session' $staff 200).roles
    if (($roles -join ',') -cne 'Technician') { throw 'La sesión nueva no reflejó el cambio de roles.' }
    'PASS: administración con roles, reactivación, revocación de sesiones y categorías históricas.'
}
