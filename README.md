# Resolvanta

Tu soporte, bajo control.
Incidencias, conocimiento y asistencia de IA en tu propia infraestructura.

[Roadmap de Resolvanta](docs/ROADMAP.md)

## Desarrollo local

Se requiere Node.js 22.12 o posterior dentro de la serie 22 y el SDK de .NET 10.

En una terminal, instala las dependencias de la interfaz, compila y ejecuta sus pruebas.

```sh
npm --prefix src/resolvanta-ui ci
npm --prefix src/resolvanta-ui run build
npm --prefix src/resolvanta-ui test -- --watch=false
```

Ejecuta la interfaz con `npm --prefix src/resolvanta-ui start` y abre `http://localhost:4200`.
En otra terminal, inicia la API con `dotnet run --project src/Resolvanta.Web --urls http://localhost:5080`.
El punto de salud está en `http://localhost:5080/healthz`.

## Verificación automática

El [workflow de verificación](.github/workflows/verify.yml.disabled) está deshabilitado. Se activará al renombrar el archivo a `.github/workflows/verify.yml` y publicar el cambio. Una vez activo, se ejecutará al abrir o actualizar un pull request hacia `main` y al publicar cambios en esa rama. Compila y prueba Angular y .NET, comprueba el historial de migraciones con PostgreSQL y Mailpit temporales, y verifica que la imagen final responde en `/healthz` y sirve la aplicación Angular.

Para repetir la verificación desde la raíz, usa Node 22, .NET 10, Docker con Compose y PowerShell 7.

```powershell
npm --prefix src/resolvanta-ui ci
npm --prefix src/resolvanta-ui run build
npm --prefix src/resolvanta-ui test '--' '--watch=false'
pwsh -File tests/Verify-Identity.ps1
docker build --tag resolvanta:ci .
pwsh -File tests/Verify-Container.ps1 -Image resolvanta:ci
```

## PostgreSQL local

Copia `.env.example` a `.env` y asigna una contraseña local en `POSTGRES_PASSWORD`.
`docker compose up -d --wait postgres` inicia PostgreSQL con un volumen persistente.
El puerto se publica solo en localhost. Puedes cambiarlo con `POSTGRES_PORT`.

Configura `ConnectionStrings__Resolvanta` en la terminal con los datos de esa instancia. En PowerShell, usa este formato y sustituye los valores locales que hayas cambiado.

```powershell
$env:ConnectionStrings__Resolvanta = 'Host=localhost;Port=5432;Database=resolvanta;Username=resolvanta;Password=<contraseña local>'
dotnet tool restore
dotnet ef database update --project src/Resolvanta.Web
```

Cada instalación configura su propia base mediante esa variable. Ejecuta las migraciones explícitamente al preparar o actualizar la base. La portada y `/healthz` siguen disponibles sin conexión configurada.

EF Core conserva su historial de migraciones en el esquema public por defecto. Si una instalación existente ya guarda ese historial en otro esquema, configura `Persistence__MigrationsHistorySchema` con su nombre antes de actualizar.

## Identidad y correo de desarrollo

Prepara PostgreSQL y aplica las migraciones. Desde la raíz, ejecuta `docker compose --profile mail up -d --wait` para iniciar también el buzón de desarrollo. [Mailpit local](http://localhost:8025) recibe los mensajes de prueba.

Configura la API en PowerShell antes de iniciarla. Este ejemplo usa Angular en el puerto 4200.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Access__PublicUrl = 'http://localhost:4200'
$env:Access__KeysPath = Join-Path (Get-Location) '.resolvanta-keys'
$env:Smtp__Host = '127.0.0.1'
$env:Smtp__Port = '1025'
$env:Smtp__From = 'soporte@example.test'
$env:Smtp__Security = 'None'
```

Crea el primer administrador con el comando local. La cuenta se prepara una vez por instalación.

```powershell
$initialPassword = Read-Host 'Contraseña inicial del administrador' -AsSecureString
$env:RESOLVANTA_BOOTSTRAP_PASSWORD = [System.Net.NetworkCredential]::new('', $initialPassword).Password
try {
    dotnet run --project src/Resolvanta.Web -- bootstrap-admin admin@example.test
} finally {
    Remove-Item Env:RESOLVANTA_BOOTSTRAP_PASSWORD
}
```

Arranca la API en el puerto 5080 y Angular en el 4200 con los comandos de desarrollo local. La pantalla de acceso está en `/acceder`. Mi cuenta muestra la empresa de la cuenta cliente consultando su ficha básica. El comando inicial y las rutas de administración usan la base que indica `ConnectionStrings__Resolvanta`.

Con una cuenta de administración interna, abre **Administración** en el portal de incidencias. Desde ahí puedes crear y reactivar empresas, gestionar invitaciones y roles, y mantener el catálogo de categorías. Desactivar una empresa invalida las sesiones de sus clientes y conserva sus datos. Reactivar una cuenta desactivada envía un enlace de activación nuevo. El último administrador activo mantiene su acceso.

La categoría es opcional al abrir una incidencia. Soporte puede reclasificar las incidencias en tratamiento. Las categorías desactivadas siguen visibles en sus incidencias y dejan de ofrecerse para nuevas clasificaciones.

En la API, cada solicitud de escritura requiere un token obtenido con `GET /api/auth/csrf` y enviado en la cabecera `X-XSRF-TOKEN` con las cookies de la sesión.

| Operación | Ruta y campos JSON |
| --- | --- |
| Crear empresa cliente | `POST /api/admin/clientes`, campo `name` |
| Invitar a una cuenta | `POST /api/admin/usuarios`, campos `name`, `email`, `roles` y `clientCompanyId` para cuentas cliente |
| Reenviar activación | `POST /api/admin/usuarios/{id}/reenviar` |
| Desactivar una cuenta | `POST /api/admin/usuarios/{id}/desactivar` |

Las cuentas cliente tienen únicamente el rol `Client`. Las cuentas internas pueden reunir `Employee`, `Technician` y `Administrator`. Si el correo de invitación falla, el alta queda pendiente y el administrador puede volver a enviarlo.

Los plazos configurables son `Access__ActivationLifetime` (24 horas), `Access__ResetLifetime` (1 hora) y `Access__SessionLifetime` (8 horas). En un despliegue usa `Access__PublicUrl` con HTTPS, un volumen privado y escribible para `Access__KeysPath` y SMTP con TLS. Suministra las credenciales del servidor SMTP mediante su configuración de secretos.

Para repetir la prueba de integración con Docker y PowerShell 7, ejecuta `pwsh -File tests/Verify-Identity.ps1`. Usa instancias temporales de PostgreSQL y Mailpit con dos empresas cliente ficticias y cuentas internas. Comprueba el acceso a la empresa propia, el rechazo a consultas cruzadas y los permisos de cada rol.


## API de incidencias

La API requiere una sesión activa. En el alta se aplica el mismo procedimiento CSRF que en las rutas de administración.

| Operación | Ruta y parámetros |
| --- | --- |
| Crear | `POST /api/incidencias` con `title`, `description` y, para técnicos que crean en nombre de otra persona, `requesterId` |
| Listar | `GET /api/incidencias` con `limit` opcional (20 por defecto, máximo 100) y `before` para continuar una página |
| Consultar | `GET /api/incidencias/{id}` |

La respuesta del alta devuelve `201`, los datos de la incidencia y su ruta en `Location`. El código `SUP-…` es único dentro de la instalación. `New` corresponde al estado Nueva. El listado devuelve `items` y `nextBefore`. Usa `nextBefore` como valor de `before` para continuar; un valor nulo indica el final.

La empresa se determina con la cuenta del solicitante. El listado y el detalle se restringen a los permisos de la sesión. La vista del administrador sin permisos de contenido muestra la referencia, el estado y la empresa. La creación, paginación y separación entre empresas se comprueban con la prueba de integración documentada arriba.

Desde Angular, abre `/incidencias` para consultar la bandeja, crear solicitudes y abrir el detalle. El técnico puede asignarse un caso, clasificarlo y cambiar su estado. El administrador dispone de la bandeja de asignación. El detalle muestra la conversación y el historial de acuerdo con el rol.

El listado admite `q` (título o código), `status`, `priority` y `assignment` (`mine`, `assigned` o `unassigned`). El servidor aplica los permisos a los resultados y a los campos que se pueden buscar. La lista de técnicos activos para asignar se consulta en `GET /api/incidencias/tecnicos` con el rol administrador.

### Cambios de una incidencia

Cada solicitud usa `POST`, requiere el token CSRF e incluye la `version` devuelta por la última lectura o escritura. Una escritura correcta devuelve la versión nueva. Si otra persona cambió la incidencia mientras la editabas, la respuesta es `409`. Vuelve a consultar la incidencia antes de decidir si aplicas el cambio.

| Operación | Ruta y campos además de `version` |
| --- | --- |
| Asignar | `/api/incidencias/{id}/asignar` con `assigneeId` |
| Editar una incidencia nueva | `/api/incidencias/{id}/editar` con `title` y `description` |
| Clasificar | `/api/incidencias/{id}/prioridad` con `impact`, `urgency` y, para ajustar, `priority` y `reason` |
| Cambiar de estado | `/api/incidencias/{id}/estado` con `status` y `detail` cuando la transición lo exige |

Los valores de impacto y urgencia son `Low`, `Medium` y `High`. La prioridad efectiva admite también `Critical`. Los estados son `New`, `InProgress`, `WaitingForRequester`, `Resolved`, `Closed` y `Cancelled`. La [especificación de incidencias](docs/INCIDENCIAS-V1.md) detalla quién puede ejecutar cada acción y qué información exige.

El detalle autorizado muestra la solución vigente o la solicitud de información pendiente. Los cambios y sus eventos se guardan juntos. El motivo interno y las resoluciones anteriores se conservan para el historial sin incluirse en las respuestas del portal de esta fase.

### Conversación e historial

Estas rutas requieren una sesión con permiso sobre el contenido de la incidencia. Las escrituras requieren el token CSRF.

| Operación | Ruta y parámetros |
| --- | --- |
| Listar comentarios | `GET /api/incidencias/{id}/comentarios` |
| Consultar comentario | `GET /api/incidencias/{id}/comentarios/{commentId}` |
| Publicar | `POST /api/incidencias/{id}/comentarios` con `body` y `isInternal` para notas de soporte |
| Editar | `POST /api/incidencias/{id}/comentarios/{commentId}/editar` con `body` y la `version` del comentario |
| Consultar historial | `GET /api/incidencias/{id}/historial` |

Los dos listados están ordenados por fecha. Aceptan `limit` y `offset`, y devuelven un `nextOffset` para la siguiente página cuando hay más resultados. Cada autor puede editar su comentario durante los estados que admiten conversación. Una incidencia cerrada o cancelada admite consultas y devuelve `409` para nuevas escrituras. Tras un conflicto, vuelve a leer antes de repetir la operación.

Los clientes y empleados autorizados reciben comentarios vigentes, estados y eventos públicos. Los técnicos pueden ver las notas internas, motivos y versiones anteriores. El servidor aplica este alcance antes de paginar.

## Contenedor

Desde la raíz, construye una imagen que incluye la interfaz y la API.

```sh
docker build -t resolvanta:local .
docker run --rm -p 127.0.0.1:8080:8080 resolvanta:local
```

La portada queda en `http://localhost:8080` y el punto de salud en `http://localhost:8080/healthz`.

La [guía de la demo en Render](docs/DEPLOY-RENDER.md) describe la configuración, el ensayo local y la preparación del primer despliegue. El [guion de validación de la V1](docs/DEMO-V1.md) recoge los casos y resultados que se deben comprobar con datos ficticios.

### Adjuntos de incidencias

Con PostgreSQL configurado, el portal admite PDF, PNG y JPEG en incidencias y comentarios existentes.
El límite inicial es de 10 MiB por archivo y cinco adjuntos activos por incidencia. Las notas internas
mantienen sus permisos al listar y descargar archivos. Soporte puede retirar un adjunto con un motivo,
que se guarda junto con el actor y la fecha en el historial técnico.

Configura el directorio privado con `IncidentAttachments__Directory`. Por defecto, la API local usa
`private/attachments` dentro del directorio de contenido de la API. En Docker, monta un volumen persistente en
`/var/lib/resolvanta/attachments`. Usa un directorio dedicado y mantenlo fuera de la raíz pública.
Los límites `IncidentAttachments__MaxBytes` y `IncidentAttachments__MaxFiles` admiten hasta 25 MiB y
100 adjuntos activos respectivamente. Los bytes se eliminan al retirar el adjunto y la base de datos
conserva los metadatos de auditoría. Incluye la base y el directorio privado al respaldar la instalación.

La API comprueba la extensión y la firma del contenido. Si falla el borrado físico, la retirada
sigue bloqueando la descarga y soporte puede reintentar el borrado desde el formulario. Una parada
brusca durante la escritura puede dejar archivos huérfanos en el directorio privado, sin acceso
desde el portal.

### Tablero y relaciones

En el portal, **Tablero** agrupa incidencias por estado con los mismos permisos que la lista.
Soporte puede cambiar el estado desde una tarjeta. Cuando la transición requiere un motivo,
una solución o una confirmación, el formulario solicita ese detalle antes de guardar.

En el detalle, soporte puede vincular dos casos por su código `SUP` como duplicados o relacionados.
El vínculo se muestra en ambos casos y conserva sus estados. Solo soporte accede a las relaciones
y al registro de auditoría. Los vínculos requieren la misma empresa o, para casos internos, el
mismo solicitante.

### Avisos y panel

En **Avisos**, cada cuenta ve sus notificaciones y puede marcarlas como leídas. El portal
actualiza periódicamente el contador. Una asignación avisa al nuevo técnico si la hizo
otra persona. Una respuesta pública de soporte o un cambio de estado avisa al solicitante.
Una respuesta pública del lado cliente avisa al técnico asignado. Los avisos se generan
desde que se aplica la migración. El correo se usa para la gestión de cuentas.

En **Panel**, los recuentos respetan el ámbito de la cuenta. Los tiempos medios miden
desde la apertura hasta la resolución y el cierre. La muestra incluye los casos que conservan
la fecha correspondiente y se actualiza al reabrir una incidencia. El administrador sin rol
técnico ve los recuentos de la bandeja de asignación.

### Base de conocimiento

En **Conocimiento**, las cuentas del portal buscan y consultan los artículos publicados
de su ámbito. Soporte y administración pueden crear borradores, publicar versiones y
archivar. El ámbito se elige al crear el artículo. Los artículos internos son para cuentas
internas autorizadas, los compartidos se publican en el portal y los exclusivos se limitan a
su empresa cliente y al equipo técnico o administrador de la instalación.

Editar un borrador conserva la versión pública anterior hasta que se publica la siguiente.
El historial de gestión permite consultar las versiones publicadas con su autor y fecha.
Soporte puede vincular artículos publicados desde el detalle de una incidencia. El portal
muestra esos enlaces según los permisos de quien los consulta y retira los de artículos
archivados. Los artículos exclusivos solo se pueden vincular a casos de su empresa.

Al redactar una incidencia, el portal sugiere hasta tres artículos publicados de su ámbito,
priorizando las coincidencias en el título. Los enlaces se abren en otra pestaña para
conservar el formulario. La incidencia se puede enviar mientras se buscan sugerencias o
cuando la consulta no devuelve resultados.

### Integración de IA

Resolvanta trae la IA desactivada. Para usar OpenAI Responses, configura estas variables
en el proceso de la API. El modelo se elige entre los habilitados en el proyecto de OpenAI.
Define la clave como secreto del entorno del backend. [Referencia de Responses](https://developers.openai.com/api/reference/resources/responses/methods/create)

| Variable | Configuración |
| --- | --- |
| `Ai__Provider` | `Disabled` por defecto. Usa `OpenAI` para activarla. |
| `Ai__Model` | Identificador del modelo habilitado. |
| `Ai__ApiKey` | Clave del proyecto, configurada en el servidor. |
| `Ai__MaxOutputTokens` | 500 por defecto. Rango de 128 a 2.000. |
| `Ai__TimeoutSeconds` | 15 por defecto. Rango de 1 a 60. |
| `Ai__RequestsPerMinute` | 6 por defecto. Rango de 1 a 60 por proceso de API. |

La comprobación técnica se inicia mediante `POST /api/incidencias/{id}/ia/comprobar-fuentes`
con sesión de técnico y token CSRF. El servicio toma el título, hasta 1.600 caracteres de
la descripción y hasta tres fragmentos publicados de 1.200 caracteres. Selecciona fuentes
según el ámbito vigente del solicitante. Cuando hay fuentes, el proveedor devuelve una
comprobación breve y el servidor adjunta las referencias versionadas. Si no hay fuentes
autorizadas, devuelve `noSources` sin llamar al proveedor. La comprobación no guarda ni
envía mensajes en la incidencia. [Referencia de Responses](https://developers.openai.com/api/reference/resources/responses/methods/create)

La prueba de integración `tests/Verify-Identity.ps1` usa Node.js para simular el proveedor
en la interfaz local y emplea datos ficticios. La configuración de prueba
`Ai__DevelopmentEndpoint` solo se admite en modo Development y para direcciones de bucle local.

### Respuestas asistidas

En el detalle de una incidencia, los técnicos pueden generar un resumen, una propuesta
de impacto y urgencia y un borrador de respuesta. Pueden revisar, editar, enviar o
descartar la propuesta. Cada respuesta asistida muestra el artículo y la versión usados.
Si faltan fuentes o falla el proveedor, la conversación sigue disponible y se puede
generar otra propuesta. La configuración requiere un modelo que admita salidas
estructuradas. [Salidas estructuradas de OpenAI](https://developers.openai.com/api/docs/guides/structured-outputs)

`Ai__AutoReplyEnabled=true` habilita el envío directo, desactivado por defecto.
En ese modo la API encola el análisis al abrir la incidencia. Para publicar directamente,
el caso debe seguir nuevo y sin cambios, y la propuesta debe identificar impacto y
urgencia bajos y una única fuente vigente con texto preaprobado. Soporte define ese
texto al publicar la versión del artículo. La conversación identifica el envío
automático y el equipo puede marcarlo como revisado. El envío conserva el estado de
la incidencia.

### Evaluación de IA

En **Evaluación de IA**, soporte compara los intentos de los últimos 7 o 30 días por
proveedor y modelo. Cada generación conserva su resultado aunque se vuelva a generar
la propuesta. El panel diferencia respuestas aceptadas tal cual, corregidas y enviadas,
descartadas y regeneradas. En los envíos automáticos registra si están pendientes, si
soporte los considera conformes o si requieren corrección.

La latencia mide desde que se toma la tarea hasta que se obtiene el resultado de la
preparación y del proveedor. El tiempo en cola queda fuera. Los tokens suman únicamente
los valores que informa el proveedor. Cada métrica muestra su número de muestras y
los totales se presentan sin contenido de incidencias ni datos de los solicitantes.
La batería con proveedor simulado verifica casos con respuesta, sin fuente y con alcance
restringido. El panel empieza a registrar iteraciones desde esta versión.
