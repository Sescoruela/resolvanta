#Requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [string]$Image
)

$ErrorActionPreference = 'Stop'
$container = "resolvanta-smoke-$([guid]::NewGuid().ToString('N'))"
docker create --name $container --publish '127.0.0.1::8080' --env 'Ai__Provider=Disabled' $Image | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el contenedor de prueba.' }

try {
    docker start $container | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo arrancar el contenedor de prueba.' }
    $binding = docker port $container 8080/tcp
    if ($LASTEXITCODE -ne 0 -or $binding -notmatch '^127\.0\.0\.1:(\d+)$') {
        throw 'Docker no publicó el puerto local de prueba.'
    }

    $base = "http://$binding"
    $ready = $false
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while ($deadline.Elapsed.TotalSeconds -lt 30) {
        try {
            $health = Invoke-WebRequest "$base/healthz" -SkipHttpErrorCheck -TimeoutSec 2
            if ($health.StatusCode -eq 200) {
                $ready = $true
                break
            }
        } catch [System.Net.Http.HttpRequestException] {
            # La aplicación aún puede estar arrancando.
        } catch [System.Threading.Tasks.TaskCanceledException] {
            # El siguiente intento vuelve a comprobar la disponibilidad.
        }
        Start-Sleep -Milliseconds 500
    }
    if (-not $ready) { throw '/healthz no devolvió HTTP 200 en 30 segundos.' }

    foreach ($path in @('/', '/acceder')) {
        $page = Invoke-WebRequest "$base$path" -SkipHttpErrorCheck -TimeoutSec 5
        if ($page.StatusCode -ne 200 -or $page.Content -notmatch '<app-root[\s>]') {
            throw "$path no devolvió la aplicación Angular."
        }
    }

    Write-Host 'PASS: /healthz, portada y ruta Angular de acceso.'
} catch {
    docker logs --tail 40 $container
    throw
} finally {
    docker rm --force $container | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Warning "No se pudo retirar el contenedor de prueba $container." }
}
