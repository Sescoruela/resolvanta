# Permisos y ciclo de vida de incidencias

## Alcance de acceso

Cada empresa que contrata Resolvanta opera en una instalación con su propia base de datos. En el portal, «empresa cliente» es la organización atendida dentro de esa instalación. El servidor obtiene la identidad, los roles y la pertenencia a la empresa desde la cuenta activa. Aplica el mismo alcance a listados, detalle, búsqueda, historial, adjuntos y contexto enviado a la IA.

| Acción | Usuario cliente | Empleado interno | Técnico | Administrador |
| --- | --- | --- | --- | --- |
| Abrir una incidencia | Para sí mismo y su empresa | Para sí mismo como incidencia interna | Para sí mismo o en nombre de un solicitante interno o cliente | Requiere el rol técnico o de empleado |
| Consultar incidencias y enviar comentarios públicos | Toda incidencia de su empresa, dentro de los estados indicados abajo | Incidencias internas de las que es solicitante, dentro de los estados indicados abajo | Incidencias de la instalación | Vista de asignación con código, estado, empresa y responsable. Para consultar la conversación necesita además el rol técnico |
| Consultar notas internas y sus adjuntos | Denegado | Denegado | Permitido en las incidencias de la instalación | Requiere el rol técnico |
| Clasificar, ajustar la prioridad y responder como soporte | Denegado | Denegado | Permitido según el estado | Requiere el rol técnico |
| Asignar responsable | Denegado | Denegado | Puede tomar una incidencia sin responsable | Puede asignar o reasignar a un técnico activo |
| Confirmar formalmente, cerrar, cancelar o reabrir | Puede comunicar si la solución funciona | Puede comunicar si la solución funciona | Permitido con las condiciones del ciclo de vida | Requiere el rol técnico |
| Administrar clientes, cuentas, roles y categorías | Denegado | Denegado | Requiere el rol administrador | Permitido dentro de la instalación |

Una cuenta interna puede reunir varios roles. Las cuentas cliente conservan el alcance de su empresa. Creador y solicitante se registran por separado. Cuando soporte crea en nombre de un cliente, el cliente de la incidencia se obtiene de la cuenta del solicitante. Las cuentas desactivadas pierden el acceso y conservan la autoría de sus acciones anteriores.

## Ciclo de vida

Cada incidencia se crea en **Nueva**. Los cambios de estado son acciones de soporte autorizadas en el servidor. Un comentario o un aviso de que la solución falla deja registro y permite a soporte decidir la siguiente acción.

| Desde | Hacia | Condición |
| --- | --- | --- |
| Nueva | En curso | Un técnico inicia la atención |
| En curso | Pendiente del solicitante | El técnico registra qué información necesita en un comentario público |
| Pendiente del solicitante | En curso | Un técnico retoma el trabajo, por ejemplo tras recibir la información |
| En curso | Resuelta | El técnico registra una solución |
| Resuelta | Cerrada | El técnico registra la confirmación y su evidencia, por ejemplo la respuesta del solicitante o el resultado de una comprobación |
| Resuelta o Cerrada | En curso | El técnico registra el motivo de reapertura. Se retiene la solución anterior en el historial y la nueva revisión requiere su propia confirmación |
| Nueva, En curso o Pendiente del solicitante | Cancelada | El técnico registra el motivo, por ejemplo un duplicado o una solicitud retirada |

Las transiciones disponibles son las de la tabla. El cierre y la cancelación dejan la incidencia en modo de consulta. Si un problema reaparece tras una cancelación, el usuario abre otra incidencia y soporte puede vincularlas cuando esté disponible la gestión de relaciones.

## Edición, retirada e historial

- El creador puede corregir el título y la descripción mientras la incidencia está en **Nueva**. La identidad del creador y el ámbito de la incidencia quedan fijados desde su apertura. Soporte puede clasificar y añadir contexto durante la atención.
- En **Nueva**, **En curso** y **Pendiente del solicitante**, los usuarios con acceso pueden conversar. En **Resuelta** pueden dar respuesta sobre el resultado. Una vez en **Cerrada** o **Cancelada**, la conversación se conserva para consulta. Si el problema continúa después de un cierre, el usuario puede avisar a soporte por el canal disponible para que un técnico valore la reapertura.
- Mientras esté permitido comentar, cada autor puede editar su propio comentario. La edición conserva versiones. La conversación pública presenta la versión vigente y la marca de edición. Las versiones anteriores se reservan al personal técnico autorizado.
- Los adjuntos heredan el ámbito de su incidencia y, si pertenecen a un comentario, su visibilidad. El técnico autorizado puede retirar un adjunto con motivo. La retirada impide la descarga y deja constancia con la visibilidad correspondiente. Los adjuntos se incorporan en RES-14.
- Asignación, edición, cambio de estado, resolución, confirmación y cambios de prioridad registran autor, fecha y valores pertinentes. El portal muestra solo los eventos y campos autorizados. Si otra persona cambió la incidencia mientras se editaba, el servidor devuelve un conflicto y conserva la versión ya guardada.

## Prioridad de una incidencia

El impacto representa el alcance del problema. Es bajo para una persona o una función menor, medio para varias personas o una función relevante, y alto cuando afecta a una empresa cliente o impide una función esencial. La urgencia representa cuánto puede esperar. Es baja si hay una alternativa viable, media si el trabajo se degrada y alta si el trabajo está bloqueado o existe un plazo inmediato.

| Impacto / Urgencia | Baja | Media | Alta |
| --- | --- | --- | --- |
| Bajo | Baja | Baja | Media |
| Medio | Baja | Media | Alta |
| Alto | Media | Alta | Crítica |

Soporte establece impacto y urgencia durante la clasificación. Hasta entonces, el portal muestra la prioridad pendiente. El servidor calcula la prioridad y conserva el cálculo. Si un técnico establece una prioridad distinta, debe registrar el motivo. El historial conserva el cálculo, el ajuste y su autor. Al cambiar impacto o urgencia se recalcula la prioridad y soporte puede reafirmar un ajuste con un nuevo motivo.

## Respuestas asistidas por IA

Antes de abrir la incidencia, el portal puede sugerir un artículo publicado y accesible para esa cuenta. Si se abre un caso sencillo que el manual cubre, la IA puede enviar una respuesta para que soporte la revise después. Los casos complejos o sin respaldo suficiente quedan para revisión previa de soporte. La respuesta se apoya en fuentes autorizadas. El cierre lo registra un técnico. Los criterios detallados y la evaluación del envío directo se concretarán en RES-20 y RES-21.

## Escenarios de aceptación

| Escenario | Resultado esperado |
| --- | --- |
| Un usuario cliente consulta y comenta la incidencia de un compañero de su empresa | El servidor permite ambas acciones en un estado abierto y registra la autoría del comentario |
| El mismo usuario intenta consultar una incidencia de otra empresa por URL o búsqueda | El servidor deniega el acceso y la búsqueda excluye esa incidencia |
| Un cliente solicita la descarga de un adjunto de una nota interna que conoce por referencia | El servidor deniega la descarga, incluso si la incidencia pertenece a su empresa |
| Un empleado intenta leer una incidencia interna solicitada por otra persona | El servidor deniega el acceso con el rol de empleado |
| Dos técnicos intentan tomar una incidencia sin responsable al mismo tiempo | Una operación obtiene la asignación y la otra recibe un conflicto |
| Un técnico intenta resolver sin solución, cerrar sin confirmación o cancelar sin motivo | El servidor rechaza la acción y conserva el estado anterior |
| El solicitante indica que el problema continúa en una incidencia resuelta | Queda constancia de la respuesta. Un técnico puede reabrirla con motivo y queda disponible la solución anterior |
| Un técnico cambia manualmente de Alta a Media tras calcular impacto medio y urgencia alta | El cambio exige un motivo y quedan registrados tanto el resultado de la matriz como el ajuste |
| Una propuesta de IA usa un artículo público y una nota interna | El servidor excluye la nota de una respuesta destinada al cliente antes de enviar el contexto al modelo |
