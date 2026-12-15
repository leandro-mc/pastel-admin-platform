# Brisa — backend

Código `brisa` · esquema `brisa` · API `/api/brisa` · proyecto `Pastel.Modules.Brisa`. Producto y reglas: `docs/modules/BRISA.md`. Frontend: `web/src/modules/brisa/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | Una carpeta por caso: `ListTasks`, `GetTask`, `CreateTask`, `UpdateTask`, `SetCompleted`, `DeleteTask`, `UndoChange`, `Import`, `Settings` |
| `Domain/` | Puro: `TaskRules` (fechas y validación, ficha §3), `ClientInstants` (instantes que propone un cliente, acotados), `ImportParser` (§5), `TaskPalette`, entidades |
| `Common/` | `PersonContext` («hoy» según la zona de «Mi cuenta»), DTO, `TaskCursor` (cursor opaco de la lista) |
| `Persistence/` | `BrisaDbContext`, fábrica de diseño y migraciones |
| `Agents/` | Servidor MCP para agentes de IA (`BrisaAgent`, `BrisaTools`), ver más abajo |

## Permisos y aislamiento
`brisa.access` (entrar y leer) y `brisa.items.manage` (toda escritura). El rol `Brisa — Usuario` es de activación propia (`SelfService`) o se asigna en los «Accesos»; `Administrator` no recibe permisos de la app (`docs/SECURITY.md`). Toda consulta filtra por dueño: un id ajeno es **404**.

## Endpoints (`/api/brisa`)
| Ruta | Permiso · nota |
|---|---|
| `GET /tasks` (`page`, `pageSize` ≤ 100, `updatedSince`, `cursor`) | `access` · orden total `(UpdatedAt, Id)`; con `updatedSince` incluye eliminadas (`deletedAt`); `nextCursor` si hay más (no se combina con `page`) |
| `GET /tasks/{id}` | `access` · también eliminadas (con `deletedAt`); ajena o inexistente, 404 |
| `POST /tasks` | escritura · 201; con `id` es idempotente (200 si ya existía, 409 `id_deleted` si fue eliminada); `completedAt`/`createdAt` opcionales |
| `PUT /tasks/{id}` | escritura · reemplazo completo, `version` obligatoria; un `id` en el cuerpo debe ser el de la ruta |
| `PUT /tasks/{id}/completed` (`completed`, `completedAt`) | escritura · estado pedido, no alternancia; repetirlo no cambia nada → `{ task, undoId }` con `undoId` nulo |
| `POST /tasks/{id}/delete` | escritura · borrado lógico → `{ taskId, undoId }`; ya eliminada: éxito con `undoId` nulo; es `POST` porque responde con cuerpo |
| `POST /undo/{undoId}` | escritura · un solo uso |
| `GET /settings` | `access` · `{ timeZoneId, today }`: la zona vigente (solo lectura; se cambia en «Mi cuenta») |
| `POST /import` (`content`, `dryRun`) · `GET /import` | escritura · `access` (10 lotes recientes) |
| `POST /import/{batchId}/revert` | escritura → `{ reverted, kept }` |

Cada tarea sale con `effectiveDate`, `isOverdue`, `version`, `updatedAt` y `deletedAt` (instantes en microsegundos, como los guarda la base). No hay búsqueda en el servidor: el cliente busca sobre lo que ya cargó. Sin `brisa.access`, todo responde 403 `brisa.access.not_activated` (no `platform.forbidden`).

## Sincronización con un cliente móvil
Contrato para la app Android (producto: ficha §7; autenticación por cookies: `docs/SECURITY.md`, «Clientes nativos»). Sus campos nuevos son opcionales; la web no los usa.
- **Id del cliente.** `POST /tasks` acepta `id` (UUID ≠ 0). La clave es `(OwnerId, Id)`: el mismo UUID de otra persona no existe para ti ni choca, así que no se filtra nada. Reintentar con el mismo `id` devuelve la tarea existente sin cambiarla, aunque el cuerpo difiera (editar es `PUT`). Con `id` inválido, 400 `brisa.task.id_invalid`.
- **Id eliminado = lápida.** Un id eliminado no se reutiliza para crear (409 `brisa.task.id_deleted`, nunca se resucita: otro dispositivo la pudo borrar a propósito); la única vía de vuelta es «Deshacer». Las lápidas no se purgan. `POST /import` cuenta esos ids como `existingDeleted` y los omite.
- **Instantes del cliente.** `completedAt` (al crear, en `PUT /completed` solo con `completed = true`, y en el archivo de importación, en ms UTC) y `createdAt` (solo al crear): ISO 8601 con zona, ≥ año 2000 y no futuros (hasta 5 min de reloj adelantado se recortan a «ahora»; más, 400 `brisa.task.completed_at_invalid` / `created_at_invalid`). Sin `createdAt`, una tarea que llega hecha nace en su cierre. `UpdatedAt` y `Version` son siempre del servidor. Una tarea ya hecha ignora un nuevo `completedAt` (gana el primero).
- **Lectura incremental.** El cursor durable es el mayor `updatedAt` recibido: la siguiente lectura pasa `updatedSince` con ese instante menos un solape (≥ 2 min: dos transacciones pueden confirmar fuera de orden) y relee de forma idempotente. Dentro de una pasada, `cursor` (el `nextCursor` previo) continúa tras `(UpdatedAt, Id)`: una tarea que cambia a mitad de lectura pasa al final y no desplaza a las demás, como sí haría `page`.
- **Reintentos.** Marcar una tarea ya en ese estado y eliminar una ya eliminada son éxito sin cambio (`undoId` nulo, `UpdatedAt` intacto); un id ajeno o inexistente es 404 siempre. Editar o marcar una eliminada es 404 `brisa.task.not_found`: `GET /tasks/{id}` distingue «eliminada» (200 con `deletedAt`) de «no existe» (404).
- **Conflictos.** `PUT` con una `version` vieja es 409 `brisa.task.changed`; el cliente relee (`GET /tasks/{id}`), combina campo a campo (lo local gana en un mismo campo) y reintenta con la versión nueva. No hay sincronización por lotes (propuesta en `docs/DECISIONS.md`).

## Reglas que no se rompen
- `TaskRules` recibe «hoy» y la zona: nunca usa el reloj ni la zona del servidor. Su espejo es `web/src/modules/brisa/domain/dates.ts`; cambie ambos.
- **Zona:** `PersonContext.ResolveZone` la resuelve sin fallar: `ICurrentUser.TimeZoneId` («Mi cuenta») si es válida; si no, la que la persona guardó antes en `settings`; si no, `America/Costa_Rica`; en último caso UTC. Brisa no la escribe (no hay `PUT` ni herramienta). En `/mcp` la zona es la de la persona que autorizó al agente (claim `agent_timezone`, validada por Identity y leída en cada llamada): el «hoy» del agente es el de la web.
- Nada reescribe `ScheduledDate` por el paso de los días.
- `UpdatedAt` y `Version` los pone siempre el servidor. `CompletedAt` y `CreatedAt` también, salvo el instante real que propone un cliente sin conexión (acotado por `ClientInstants`; importar conserva `createdAt` y `completedAt`).
- **Deshacer:** `task_undos` guarda hecha, `CompletedAt` y `DeletedAt` previos y el `UpdatedAt` posterior; la restauración es serializable, solo toca esos campos y rechaza si `UpdatedAt` cambió. Las de más de un día se podan.
- **Importación:** el lote marca sus tareas (`ImportBatchId`); revertir borra de forma lógica solo las que conservan el `UpdatedAt` del lote.

## Datos
`tasks` (clave `(OwnerId, Id)`; `ScheduledDate`/`DueDate` `date`; instantes `timestamptz`; `Version` = `xmin`; las eliminadas quedan como lápida), `settings` (legado: la zona que se eligió en Brisa; solo se lee como respaldo y se retira en un despliegue posterior), `task_undos`, `import_batches`. Sin claves foráneas.

## Códigos de error (`Errors.cs`; mensajes en tuteo)
| Estado | Códigos |
|---|---|
| 400 | `brisa.task.{title_required,title_too_long,notes_too_long,date_invalid,due_invalid,color_invalid,priority_invalid,day_after_deadline,version_required,id_invalid,completed_at_invalid,created_at_invalid}`, `brisa.tasks.cursor_invalid` |
| 403 | `brisa.access.not_activated` (falta `brisa.access`); sin otro permiso, el genérico `platform.forbidden` |
| 404 | `brisa.{resource,task,undo,import}.not_found` |
| 409 | `brisa.task.{changed,id_deleted}`, `brisa.undo.{used,stale}`, `brisa.import.already_reverted` |

## Agentes de IA (MCP)
`Agents/BrisaAgent.cs` declara el servidor `/mcp/brisa` y sus niveles; `Agents/BrisaTools.cs` son 11 herramientas `brisa_*` que envuelven los mismos manejadores y validaciones que la web (`TaskRules`, el análisis de la importación). La persona sale de la cuenta que autorizó al agente, nunca de un argumento; un id ajeno es 404. Acceso, tokens y límites: `docs/SECURITY.md`.

| Nivel | Permisos que exige (además de `brisa.access`) | Herramientas |
|---|---|---|
| leer (3) | ninguno | `get_settings`, `list_tasks`, `list_import_batches` |
| crear y editar (6) | `brisa.items.manage` | `create_task`, `update_task`, `set_task_completed`, `undo_change`, `preview_import`, `import_tasks` |
| eliminar (2) | `brisa.items.manage` | `delete_task`, `revert_import` |

Son los mismos permisos que piden los endpoints; como cada nivel tiene uno solo, ninguna herramienta declara `Permission`. `AgentGateway` los revalida en cada llamada: quitarlos a la cuenta niega la acción de inmediato. Ninguna herramienta es «pesada» (nada gasta cuota externa).

- **Tareas:** `list_tasks` (`page`, `pageSize`, `updatedSince`), `create_task`, `update_task` (reemplazo completo; exige `version`), `set_task_completed` (estado pedido) y `delete_task` (lógico, devuelve `undoId`).
- **Deshacer:** `undo_change` (`undoId`, un solo uso; 409 si la tarea cambió). Es de «crear y editar» aunque restaure una eliminación.
- **Ajustes:** `get_settings` (zona vigente y «hoy»; solo lectura: la zona se cambia en «Mi cuenta»).
- **Importación:** `preview_import` (`content`, sin escribir), `import_tasks`, `list_import_batches` y `revert_import` (`batchId`).
- **Asistente integrado** (mismas herramientas; marcas en `BrisaTools`, guía en `BrisaAgent.Definition.AssistantGuide`): `import_tasks` es `HighImpact` (pide confirmación); ninguna se oculta. `UndoTool`: `set_task_completed` y `delete_task` → `undo_change` (argumento `undoId`, que ellas devuelven) e `import_tasks` → `revert_import` (argumento y resultado se llaman `batchId`, no `undoId`).

No se omite ningún endpoint de la web: los 10 de siempre tienen herramienta (`POST /import` da dos, para anunciar la vista previa como solo lectura; se queda en «crear y editar» porque la web la exige a quien gestiona). Lo propio de la sincronización móvil (`GET /tasks/{id}`, `cursor`, `id`, `createdAt` y `completedAt` al crear) no tiene herramienta: un agente lee con `brisa_list_tasks` y crea sin id. Brisa no tiene secretos, endpoints anónimos, cuentas, ediciones libres ni cargas de archivo (el archivo llega como texto, como en la web). Tema y tamaño de texto son del cliente y no existen en el servidor. El texto de tareas y archivos es dato de la persona: las instrucciones del agente lo advierten. Una herramienta nueva lleva `[McpServerTool]` y `[BrisaTool]`; sin la segunda la API no arranca.

## Pruebas
`Pastel.Modules.Brisa.Tests` (`TaskRulesTests`, `ImportParserTests`, `SyncContractTests`, `PersonContextTests` (cadena de respaldo de la zona), `BrisaAgentDefinitionTests`: coherencia de niveles, permisos y nombres) y, en `tests/Pastel.IntegrationTests/QA` (PostgreSQL aislado), `BrisaApiTests.cs` (incluye el contrato de sincronización) y `BrisaAgentsTests.cs` (MCP: niveles, permisos vivos, aislamiento, mismos códigos que la web, revocación).
