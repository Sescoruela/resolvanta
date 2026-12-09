# Demo de Resolvanta en Render

El [Blueprint](../render.yaml) define un servicio web Docker y una base PostgreSQL 18 dedicada a la demo. Ambos están en Fráncfort. El servicio usa el plan de 512 MB y el disco privado de 1 GB. La base usa el plan de 256 MB y acepta conexiones por la red privada de Render. Confirma los planes y los importes vigentes antes de aplicar el Blueprint. [Precios de Render](https://render.com/pricing)

El servicio sirve Angular y la API desde el mismo origen. Render termina HTTPS y entrega el tráfico al puerto 8080. Resolvanta usa `RENDER_EXTERNAL_URL` para los enlaces de cuenta. Para un dominio propio, configura `Access__PublicUrl` con el origen HTTPS. Usa el perfil de Render detrás de su proxy y conserva el contenedor fuera del acceso directo de los visitantes.

## Variables externas

| Configuración | Origen |
| --- | --- |
| `RenderDatabase__Host`, `RenderDatabase__Port`, `RenderDatabase__Name`, `RenderDatabase__User`, `RenderDatabase__Password` | El Blueprint las obtiene de la base privada. La aplicación exige TLS. |
| `Smtp__Host`, `Smtp__From`, `Smtp__Username`, `Smtp__Password` | Configura los valores del proveedor en Render. Usa un remitente verificado. |
| `Smtp__Port`, `Smtp__Security` | El Blueprint usa el puerto 587 y STARTTLS. Ajusta ambos si tu proveedor usa otra combinación TLS. |
| `Access__KeysPath`, `IncidentAttachments__Directory` | El Blueprint guarda las claves y los adjuntos en subdirectorios privados del mismo disco persistente. |
| `Ai__Provider`, `Ai__Model`, `Ai__ApiKey` | La IA está deshabilitada por defecto. Si se activa en la demo, configura el modelo y su clave exclusiva en Render. |

## Ensayo local

Con Docker y PowerShell 7.2 o posterior, ejecuta desde la raíz en una revisión preparada para publicación.

```powershell
$revision = git rev-parse --short HEAD
$image = "resolvanta:demo-$revision"
docker build --label "org.opencontainers.image.revision=$revision" --tag $image .
pwsh -File tests/Verify-Container.ps1 -Image $image
pwsh -File tests/Verify-Render.ps1 -Image $image
```

El ensayo de Render crea una base, un buzón Mailpit, un proxy HTTPS y un disco temporales. Aplica la migración dos veces, da de alta un administrador ficticio y comprueba el acceso, la invitación por SMTP con STARTTLS y la persistencia de la sesión, el enlace de activación y un adjunto. También verifica que la pérdida de acceso a PostgreSQL degrada `/healthz` a HTTP 503. Usa certificados y contraseñas de ensayo generados en cada ejecución y retira sus recursos al terminar.

## Demo gratuita temporal

La [configuración gratuita](../render.free.yaml) crea un servicio web Free y una base PostgreSQL Free en Fráncfort. Selecciona `render.free.yaml` como **Blueprint Path** y revisa que ambos recursos figuren como Free. Antes de aplicar el plan, comprueba los cupos y las condiciones de facturación del espacio. [Plan gratuito de Render](https://render.com/docs/free) · [Ruta del Blueprint](https://render.com/docs/infrastructure-as-code#connect-and-deploy-your-blueprint)

La demo inicializa la base al arrancar. Indica el correo del primer administrador en `Deployment__DemoAdminEmail` y consulta la contraseña inicial generada en la configuración privada del servicio. Los posteriores arranques conservan la cuenta existente. Una vez comprobado el acceso, puedes retirar la variable `RESOLVANTA_BOOTSTRAP_PASSWORD` del servicio.

PostgreSQL Free expira a los 30 días. Los archivos que guarda el proceso, incluidos adjuntos y claves de sesión, se pierden al reiniciar, desplegar o entrar en reposo. Se puede volver a iniciar sesión con las cuentas existentes mientras la base siga disponible. La demo usa datos ficticios. [Límites de almacenamiento y caducidad](https://render.com/docs/free#limitations)

La primera prueba permite entrar como administrador y explorar el portal. Para probar invitaciones y recuperación, configura un proveedor SMTP compatible con STARTTLS en el puerto 2525 y un remitente verificado. La IA queda deshabilitada hasta configurar un proveedor. [Restricciones SMTP de Render](https://render.com/docs/free#other-limitations)

Para repetir el ensayo de arranque y reinicio con Docker en local, ejecuta `pwsh -File tests/Verify-Render.ps1 -Image $image -FreeDemo` después de construir la imagen con los comandos anteriores.

## Primer despliegue

1. Una vez autorizada la publicación, valida el Blueprint en el espacio de trabajo elegido con `render blueprints validate render.yaml` y conecta la revisión de `main` que quieras desplegar. El Blueprint configura despliegues manuales. [CLI de Render](https://render.com/docs/cli-reference#blueprints-validate)
2. Completa las variables SMTP en Render con los datos del remitente de la demo. Usa la base exclusiva del Blueprint y datos ficticios.
3. Comprueba en el registro del despliegue que se ejecutó `dotnet /app/Resolvanta.Web.dll migrate` con éxito. Esa operación solo usa PostgreSQL y el comando es seguro de repetir. La migración se ejecuta en una instancia previa al arranque, sin acceso al disco. [Migraciones previas al despliegue](https://render.com/docs/deploys#pre-deploy-command)
4. Verifica que `/healthz` responde HTTP 200 y que la ruta `/acceder` carga desde el dominio HTTPS de la demo. Inicializa el primer administrador desde la consola del servicio usando una contraseña temporal.

```bash
read -rs -p 'Contraseña inicial: ' resolvanta_initial_password
printf '\n'
RESOLVANTA_BOOTSTRAP_PASSWORD="$resolvanta_initial_password" dotnet /app/Resolvanta.Web.dll bootstrap-admin admin@example.test
unset resolvanta_initial_password
```

Sustituye `admin@example.test` por el buzón que usarás para administrar la demo. Comprueba una invitación real y que su enlace usa el dominio esperado. Tras un redespliegue, comprueba que la cuenta sigue activa y que el equipo puede recuperar un adjunto ficticio.

## Copias y recuperación

Registra el commit desplegado y conserva un punto de recuperación de PostgreSQL junto con una copia coordinada del disco que contiene adjuntos y claves. Programa una ventana sin escrituras para capturar ambos estados. Restringe el acceso a las copias del disco porque incluyen las claves de sesión. El disco de Render está cifrado y tiene instantáneas automáticas. Render Postgres de pago ofrece recuperación a un punto en el tiempo. [Copias de PostgreSQL](https://render.com/docs/postgresql-backups) · [Instantáneas de disco](https://render.com/docs/disks#disk-snapshots)

La restauración completa en una instalación aislada y el recorrido publicado de la V1 se verifican en las fases posteriores del roadmap.
