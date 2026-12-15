# Brisa — backend

Código `brisa` · esquema `brisa` · API `/api/brisa` · proyecto `Pastel.Modules.Brisa`. Producto y reglas: `docs/modules/BRISA.md`. Frontend: `web/src/modules/brisa/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | Una carpeta por caso: `ListTasks`, `CreateTask`, `UpdateTask`, `SetCompleted`, `DeleteTask`, `UndoChange`, `Import`, `Settings` |
| `Domain/` | Puro: `TaskRules` (fechas y validación, ficha §3), `ImportParser` (§5), `TaskPalette`, entidades |
| `Common/` | `PersonContext` («hoy» según la zona de «Mi cuenta»), DTO |
| `Persistence/` | `BrisaDbContext`, fábrica de diseño y migraciones |
| `Agents/` | Servidor MCP para agentes de IA (`BrisaAgent`, `BrisaTools`), ver más abajo |

## Permisos y aislamiento
`brisa.access` (entrar y leer) y `brisa.items.manage` (toda escritura). El rol `Brisa — Usuario` es de activación propia (`SelfService`) o se asigna en los «Accesos»; `Administrator` no recibe permisos de la app (`docs/SECURITY.md`). Toda consulta filtra por dueño: un id ajeno es **404**.

## Endpoints (`/api/brisa`)
| Ruta | Permiso · nota |
|---|---|
| `GET /tasks` (`page`, `pageSize` ≤ 100, `updatedSince`) | `access` · por `UpdatedAt`; con `updatedSince` incluye eliminadas (`deletedAt`) |
| `POST /tasks` | escritura · 201 |
| `PUT /tasks/{id}` | escritura · reemplazo completo, `version` obligatoria |
| `PUT /tasks/{id}/completed` (`completed`) | escritura · estado pedido, no alternancia → `{ task, undoId }` |
| `POST /tasks/{id}/delete` | escritura · borrado lógico → `{ taskId, undoId }`; es `POST` porque responde con cuerpo |
| `POST /undo/{undoId}` | escritura · un solo uso |
| `GET /settings` | `access` · `{ timeZoneId, today }`: la zona vigente (solo lectura; se cambia en «Mi cuenta») |
| `POST /import` (`content`, `dryRun`) · `GET /import` | escritura · `access` (10 lotes recientes) |
| `POST /import/{batchId}/revert` | escritura → `{ reverted, kept }` |

Cada tarea sale con `effectiveDate`, `isOverdue`, `version`, `updatedAt` y `deletedAt`. No hay búsqueda en el servidor: el cliente busca sobre lo que ya cargó.

## Reglas que no se rompen
- `TaskRules` recibe «hoy» y la zona: nunca usa el reloj ni la zona del servidor. Su espejo es `web/src/modules/brisa/domain/dates.ts`; cambie ambos.
- **Zona:** `PersonContext.ResolveZone` la resuelve sin fallar: `ICurrentUser.TimeZoneId` («Mi cuenta») si es válida; si no, la que la persona guardó antes en `settings`; si no, `America/Costa_Rica`; en último caso UTC. Brisa no la escribe (no hay `PUT` ni herramienta). En `/mcp` la zona es la de la persona que autorizó al agente (claim `agent_timezone`, validada por Identity y leída en cada llamada): el «hoy» del agente es el de la web.
- Nada reescribe `ScheduledDate` por el paso de los días.
- `CompletedAt`, `CreatedAt` y `UpdatedAt` los pone el servidor (importar conserva `createdAt`).
- **Deshacer:** `task_undos` guarda hecha, `CompletedAt` y `DeletedAt` previos y el `UpdatedAt` posterior; la restauración es serializable, solo toca esos campos y rechaza si `UpdatedAt` cambió. Las de más de un día se podan.
- **Importación:** el lote marca sus tareas (`ImportBatchId`); revertir borra de forma lógica solo las que conservan el `UpdatedAt` del lote.

## Datos
`tasks` (clave `(OwnerId, Id)`; `ScheduledDate`/`DueDate` `date`; instantes `timestamptz`; `Version` = `xmin`), `settings` (legado: la zona que se eligió en Brisa; solo se lee como respaldo y se retira en un despliegue posterior), `task_undos`, `import_batches`. Sin claves foráneas.

## Códigos de error (`Errors.cs`; mensajes en tuteo)
| Estado | Códigos |
|---|---|
| 400 | `brisa.task.{title_required,title_too_long,notes_too_long,date_invalid,due_invalid,color_invalid,priority_invalid,day_after_deadline,version_required}` |
| 404 | `brisa.{resource,task,undo,import}.not_found` |
| 409 | `brisa.task.changed`, `brisa.undo.{used,stale}`, `brisa.import.already_reverted` |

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

No se omite ningún endpoint: los 10 de `/api/brisa` tienen herramienta (`POST /import` da dos, para anunciar la vista previa como solo lectura; se queda en «crear y editar» porque la web la exige a quien gestiona). Brisa no tiene secretos, endpoints anónimos, cuentas, ediciones libres ni cargas de archivo (el archivo llega como texto, como en la web). Tema y tamaño de texto son del cliente y no existen en el servidor. El texto de tareas y archivos es dato de la persona: las instrucciones del agente lo advierten. Una herramienta nueva lleva `[McpServerTool]` y `[BrisaTool]`; sin la segunda la API no arranca.

## Pruebas
`Pastel.Modules.Brisa.Tests` (`TaskRulesTests`, `ImportParserTests`, `PersonContextTests`: cadena de respaldo de la zona, `BrisaAgentDefinitionTests`: coherencia de niveles, permisos y nombres) y, en `tests/Pastel.IntegrationTests/QA` (PostgreSQL aislado), `BrisaApiTests.cs` y `BrisaAgentsTests.cs` (MCP: niveles, permisos vivos, aislamiento, mismos códigos que la web, revocación).
