# Roadmap de Resolvanta

Resolvanta gestiona incidencias de clientes y empleados. La primera versión cubre el recorrido desde la apertura hasta el cierre, con historial, base de conocimiento y asistencia de IA revisada por el equipo de soporte.

## Punto de partida

- **Verificado en Codex:** la base Angular compila y pasan sus dos pruebas iniciales.
- **Pendiente en el ordenador de desarrollo:** arrancar ASP.NET Core, construir y ejecutar la imagen Docker, y validar la integración con Factoría. El entorno de Codex no tenía el SDK de .NET ni Docker.
- **Arquitectura acordada:** una app Angular y un monolito modular ASP.NET Core, empaquetados en la misma imagen. PostgreSQL con EF Core, almacenamiento privado y configuración por instalación. Demo con datos ficticios en Render.
- **Separación de datos:** cada empresa compradora tiene una instalación y una base exclusivas. Dentro de su instalación, los usuarios de una empresa cliente pueden ver y comentar todas las incidencias de esa empresa. Los datos de otros clientes y las notas internas se protegen también en búsquedas, adjuntos, historial y resultados de IA.

Cada fila representa una tarea para Factoría. Las dependencias indican qué debe estar listo antes de empezar. **P0** identifica el camino hasta una primera demo utilizable de gestión de incidencias. **P1** completa la V1 acordada. El tamaño S/M/L es relativo y sirve para dividir tareas grandes antes de implementarlas.

## 0. Entorno local y Factoría

| ID | Prioridad / tamaño | Tarea | Depende de | Hecha cuando |
|---|---|---|---|---|
| RES-01 | P0 / S | Aplicar la base en una rama local y revisar el diff | — | La rama contiene la base Angular, .NET y Docker, con dependencias restauradas. |
| RES-02 | P0 / M | Verificar el arranque en el ordenador de desarrollo | RES-01 | Angular y sus pruebas pasan, .NET compila, y el contenedor sirve la portada y responde correctamente en `/healthz`. |
| RES-03 | P0 / S | Añadir Resolvanta a Factoría | RES-01 | Factoría detecta la raíz como un solo proyecto y `factoria --read-only project check` indica que la integración está lista. |
| RES-04 | P0 / S | Probar un flujo de Factoría con un cambio pequeño | RES-02, RES-03 | El flujo recorre los pasos configurados, deja un diff revisable y el usuario puede comprobar la memoria y su visor. Los archivos generados que sean locales quedan fuera de Git. |

**Primera tarea para Factoría (RES-04):** incorporar este roadmap a `docs/ROADMAP.md` y añadir desde el README un enlace relativo. Comprobar el enlace, el diff y la ruta del flujo ejecutado. Si el roadmap ya está incorporado, usar como tarea únicamente el enlace del README y la revisión de instrucciones locales.

## 1. Datos, acceso y permisos

| ID | Prioridad / tamaño | Tarea | Depende de | Hecha cuando |
|---|---|---|---|---|
| RES-05 | P0 / M | Organizar módulos y añadir PostgreSQL al entorno local | RES-04 | Docker Compose levanta la base y una instalación vacía se prepara con migraciones de EF Core. La configuración admite una base exclusiva por instalación. |
| RES-06 | P0 / M | Cerrar la [matriz de permisos y las transiciones](INCIDENCIAS-V1.md) | RES-04 | Se documenta quién puede crear, asignar, editar, resolver, confirmar, cerrar, cancelar y reabrir, con condiciones y ejemplos verificables. |
| RES-07 | P0 / L | Identidad, clientes y activación de cuentas | RES-05, RES-06 | Un administrador crea la cuenta y asigna cliente y rol, el usuario activa el acceso y puede recuperar su contraseña. El estado de activación vive en Usuario. El alta, la baja y la caducidad de sesión tienen pruebas. |
| RES-08 | P0 / M | Comprobar el aislamiento con datos de prueba | RES-07 | Hay usuarios internos y dos clientes ficticios. El backend decide el alcance de cada usuario y las pruebas verifican accesos permitidos y denegados. |
| RES-09 | P1 / M | Administración de clientes, usuarios y categorías | RES-07 | El administrador puede gestionar altas, roles, activaciones y bajas desde la interfaz, conservando el historial de los registros desactivados. |

## 2. Gestión de incidencias

| ID | Prioridad / tamaño | Tarea | Depende de | Hecha cuando |
|---|---|---|---|---|
| RES-10 | P0 / M | Crear, listar y consultar incidencias | RES-08 | Cliente y empleado pueden abrir incidencias según su rol. Se generan códigos únicos, se registran creador y solicitante y la consulta respeta el ámbito del cliente. |
| RES-11 | P0 / M | Asignación, prioridad y ciclo de vida | RES-06, RES-10 | Funcionan la asignación y las transiciones acordadas. La prioridad parte de impacto y urgencia, y el ajuste manual queda registrado. Resolver exige solución y una reapertura conserva la anterior. Las ediciones simultáneas muestran un conflicto. |
| RES-12 | P0 / M | Conversación e historial | RES-10, RES-11 | Un usuario de la empresa cliente puede comentar. Soporte puede añadir notas internas. Los cambios se guardan junto con su evento de historial, con autor, fecha y valores pertinentes, y el portal muestra solo eventos autorizados. |
| RES-13 | P0 / L | Portal de cliente y bandeja técnica | RES-12 | El flujo de apertura, búsqueda, filtros, asignación, respuesta y resolución funciona desde Angular. El detalle muestra conversación e historial y el portal se puede usar en móvil. |
| RES-14 | P1 / M | Adjuntos privados | RES-12 | Se aplican límites de formato, tamaño y cantidad. Subida, descarga y retirada respetan permisos. Los archivos de notas internas heredan su visibilidad y la retirada deja registro. |
| RES-15 | P1 / M | Tablero y relaciones entre incidencias | RES-11, RES-13 | El tablero refleja los estados y ofrece cambio de estado por botón. Soporte puede vincular casos duplicados o relacionados sin exponer otros clientes. |
| RES-16 | P1 / M | Notificaciones y panel básico | RES-11, RES-12 | Los avisos de asignación, respuesta y cambios definidos llegan a sus destinatarios y se pueden marcar como leídos. El panel muestra los recuentos y tiempos acordados sin mezclar ámbitos. |

## 3. Conocimiento e IA

| ID | Prioridad / tamaño | Tarea | Depende de | Hecha cuando |
|---|---|---|---|---|
| RES-17 | P1 / M | Gestión y publicación de artículos | RES-08, RES-09 | Los artículos tienen borrador, publicación, archivo y versiones. Se respeta el ámbito interno, compartido o exclusivo de un cliente, también en búsqueda y enlaces desde tickets. |
| RES-18 | P1 / M | Buscar y sugerir artículos en el portal | RES-13, RES-17 | Antes de enviar una incidencia se muestran artículos relevantes y publicados que ese cliente puede consultar. Se puede enviar la incidencia aunque no haya sugerencias. |
| RES-19 | P1 / M | Integración de IA en .NET y recuperación de fuentes | RES-17 | El proveedor es configurable. Se valida la compatibilidad con pgvector si se usa y se prueba que el filtrado por permisos ocurre antes de enviar contexto al modelo. |
| RES-20 | P1 / L | Clasificación, resumen y borrador de respuesta | RES-12, RES-19 | Soporte puede revisar, editar o descartar propuestas. En casos sencillos cubiertos por el manual, la IA puede enviar una respuesta con revisión posterior. En los demás casos, soporte revisa antes del envío. El cierre queda a cargo del técnico. Las respuestas basadas en conocimiento citan fuentes versionadas. Si falta respaldo, se indica. El fallo del proveedor permite seguir trabajando y reintentar. |
| RES-21 | P1 / M | Evaluar resultados de IA | RES-20 | Se prueban casos con respuesta, sin fuente y con información restringida. Se registran aceptación, correcciones, latencia y consumo para comparar resultados. |

## 4. Validación, Render y entrega

| ID | Prioridad / tamaño | Tarea | Depende de | Hecha cuando |
|---|---|---|---|---|
| RES-22 | P0/P1 / M | Automatizar comprobaciones por cambio | RES-02 | CI ejecuta compilación y pruebas de ambos componentes. Conforme se añaden módulos se cubren migraciones, permisos, historial, adjuntos y los recorridos completos del cliente y el técnico. |
| RES-23 | P1 / M | Preparar el despliegue de la demo en Render | RES-13, RES-14, RES-22 | Se identifican dependencias y secretos. Se construye una imagen versionada y se verifica base exclusiva, migraciones, salud, correo y almacenamiento con configuración de demo. |
| RES-24 | P1 / M | Validar la demo y preparar la V1 | RES-09, RES-15, RES-16, RES-18, RES-21, RES-23 | Con datos ficticios se prueba el recorrido completo en Render, incluyendo roles, aislamiento, IA y recuperación tras un fallo. La demo y sus límites quedan documentados. |
| RES-25 | P1 / M | Documentar instalación y mantenimiento | RES-23 | Se prueba una instalación limpia, actualización y restauración de base y adjuntos. Se documenta la configuración externa y se distinguen los destinos probados de los previstos. |

## Decisiones que pueden cerrarse en la tarea correspondiente

- **RES-06:** quién confirma, cierra o reabre, cambios permitidos por estado, matriz de prioridad y reglas de edición y retirada.
- **RES-07 y RES-16:** duración de sesión y vigencia de activación, proveedor de correo y eventos que generan avisos.
- **RES-14:** formatos, límites, retención y proveedor de almacenamiento.
- **RES-19:** proveedor, modelos, límites de consumo y uso de búsqueda vectorial.
- **RES-23:** plan y configuración de Render, copias de seguridad y restauración.

Para después de la V1 quedan la visibilidad individual y el responsable de empresa cliente, los SLA y escalados, las integraciones con correo o Teams para gestionar tickets y las acciones autónomas de IA más allá del envío directo acordado para casos sencillos. La certificación práctica de despliegues en AWS, Azure y GCP podrá hacerse conforme se necesiten.
