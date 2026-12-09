# Validación de la demo V1

La demo muestra a un equipo de soporte gestionando incidencias de dos empresas ficticias. El recorrido parte de una sugerencia de conocimiento y termina con el cierre confirmado por soporte. Hazlo en una instalación dedicada a la demo. Usa la [guía de Render](DEPLOY-RENDER.md) para el arranque, la base y el correo.

## Preparación

| Cuenta | Datos de ejemplo | Tarea |
| --- | --- | --- |
| Administrador interno | Administración de demo | Crear las empresas, invitar cuentas y asignar sus roles. |
| Técnico interno | Soporte de demo | Publicar artículos, tomar incidencias y cerrar tras verificar la solución. |
| Cliente | Lumen Taller | Abrir la incidencia principal, aportar un adjunto y confirmar el resultado. |
| Cliente | Brisa Estudio | Comprobar que la incidencia, el adjunto y la documentación exclusiva de Lumen quedan fuera de su ámbito. |

En local, el ensayo usa correos `example.test` que recibe Mailpit. En Render, usa buzones de prueba que controles. Abre una sesión de navegador independiente para cada cuenta y guarda los resultados usando el código de incidencia, sin copiar credenciales, cookies ni enlaces de activación.

Publica en **Conocimiento** estos dos artículos exclusivos de Lumen. Mantén versiones distintas si modificas el contenido durante el ensayo.

| Artículo | Contenido ficticio | Texto preaprobado |
| --- | --- | --- |
| Calibración de etiquetadora | Enciende la etiquetadora, carga el rollo y selecciona **Calibrar**. | «Calibra la etiquetadora con el rollo nuevo y repite la impresión». |
| Atasco de etiquetadora | Comprueba si hay papel atascado y anota dónde se detiene el rollo. | Vacío, para ejercitar la revisión previa. |

## Recorrido del portal

1. Desde **Administración**, crea Lumen Taller y Brisa Estudio. Invita al técnico y a una cuenta cliente por empresa. Comprueba que cada invitación lleva al origen HTTPS de la demo y que la cuenta entra tras activarse.
2. Como cliente de Lumen, abre **Nueva incidencia** y escribe «Calibración de etiquetadora». Abre la sugerencia y vuelve al formulario. Envía la incidencia con la descripción «La primera etiqueta sale desplazada» y añade un PNG ficticio.
3. Como cliente de Brisa, busca el código de la incidencia y el artículo exclusivo. Abre también los enlaces directos de la incidencia, el historial y el adjunto. La bandeja y las sugerencias mantienen el ámbito de Brisa y la API deniega el acceso directo.
4. Como técnico, toma la incidencia y pásala a **En curso**. Envía una respuesta pública y escribe una nota interna. Comprueba desde Lumen que aparece la respuesta pública y que la nota solo está disponible para soporte.
5. Registra la solución y marca la incidencia como **Resuelta**. Como cliente de Lumen, responde que la impresión ya funciona. Como técnico, registra esa confirmación y cierra. Comprueba que la cuenta cliente ve el estado **Cerrada**.
6. Repite el acceso tras reiniciar la demo y verifica que la sesión y la descarga del adjunto siguen disponibles. En el ensayo local, detén PostgreSQL y comprueba que `/healthz` pasa a HTTP 503. Vuelve a iniciarlo y comprueba HTTP 200 y la consulta de la incidencia cerrada.

## Asistencia de IA

Para la prueba en Render, habilita un modelo compatible con salidas estructuradas mediante la configuración del backend. Usa datos ficticios. El perfil de despliegue deja la IA deshabilitada hasta que se configura el proveedor. En local, la suite integra un proveedor simulado.

| Caso | Resultado esperado |
| --- | --- |
| Consulta sencilla sobre calibración y envío directo habilitado | Si el caso sigue nuevo, tiene impacto y urgencia bajos y la única fuente vigente contiene texto preaprobado, se publica ese texto con su fuente versionada. Soporte revisa el envío en **Asistencia de IA** y conserva el control del cierre. |
| Atasco que requiere evaluar la situación | **Generar propuesta** deja un borrador para soporte. La conversación pública recibe el texto después de que soporte lo revise y pulse **Enviar respuesta revisada**. |
| Incidencia sin respaldo o con coincidencias solo en otra empresa | Se indica que faltan fuentes autorizadas. La cuenta solicitante conserva el acceso a la conversación. |
| Fallo del proveedor | El técnico ve el fallo, puede continuar la conversación y puede generar una propuesta nueva al recuperar el proveedor. La suite local provoca el fallo con el simulador. |

Para probar el envío directo, habilita `Ai__AutoReplyEnabled=true` y abre una incidencia separada con «Calibración» en el título y la descripción. Comprueba que la única coincidencia es el artículo de calibración. Comprueba el artículo y la versión de cada cita, además del resultado en **Evaluación de IA**.

## Evidencia para la V1

Los comandos y resultados del ensayo local se pueden reproducir así.

```powershell
$revision = git rev-parse --short HEAD
$image = "resolvanta:v1-candidate-$revision"
docker build --label "org.opencontainers.image.revision=$revision" --tag $image .
pwsh -File tests/Verify-Container.ps1 -Image $image
pwsh -File tests/Verify-Render.ps1 -Image $image
pwsh -File tests/Verify-Identity.ps1
npm --prefix src/resolvanta-ui test '--' '--watch=false'
```

Al repetir el guion en Render, registra la revisión desplegada, la fecha, los códigos de incidencias ficticias y qué pasos pasaron. La ejecución en Render queda pendiente de desplegar la candidata y configurar el correo y el proveedor de la demo. El envío directo depende de las reglas de soporte y del contenido preaprobado. Los respaldos y la restauración integral se prueban en RES-25.
