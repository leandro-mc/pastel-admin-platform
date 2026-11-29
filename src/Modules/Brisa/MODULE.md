# Brisa — backend

Código `brisa` · esquema `brisa` · API `/api/brisa` · proyecto `Pastel.Modules.Brisa`. Producto y reglas: `docs/modules/BRISA.md`. Frontend: `web/src/modules/brisa/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | Una carpeta por caso: `ListTasks`, `CreateTask`, `UpdateTask`, `SetCompleted`, `DeleteTask`, `UndoChange`, `Import`, `Settings` |
| `Domain/` | Puro: `TaskRules` (fechas y validación, ficha §3), `ImportParser` (§5), `TaskPalette`, entidades |
| `Common/` | `PersonContext` («hoy» según la zona de la persona), DTO |
| `Persistence/` | `BrisaDbContext`, fábrica de diseño y migraciones |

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
| `GET` / `PUT /settings` | `access` / escritura · `{ timeZoneId, today }`, zona IANA |
| `POST /import` (`content`, `dryRun`) · `GET /import` | escritura · `access` (10 lotes recientes) |
| `POST /import/{batchId}/revert` | escritura → `{ reverted, kept }` |

Cada tarea sale con `effectiveDate`, `isOverdue`, `version`, `updatedAt` y `deletedAt`. No hay búsqueda en el servidor: el cliente busca sobre lo que ya cargó.

## Reglas que no se rompen
- `TaskRules` recibe «hoy» y la zona: nunca usa el reloj ni la zona del servidor. Su espejo es `web/src/modules/brisa/domain/dates.ts`; cambie ambos.
- Nada reescribe `ScheduledDate` por el paso de los días.
- `CompletedAt`, `CreatedAt` y `UpdatedAt` los pone el servidor (importar conserva `createdAt`).
- **Deshacer:** `task_undos` guarda hecha, `CompletedAt` y `DeletedAt` previos y el `UpdatedAt` posterior; la restauración es serializable, solo toca esos campos y rechaza si `UpdatedAt` cambió. Las de más de un día se podan.
- **Importación:** el lote marca sus tareas (`ImportBatchId`); revertir borra de forma lógica solo las que conservan el `UpdatedAt` del lote.

## Datos
`tasks` (clave `(OwnerId, Id)`; `ScheduledDate`/`DueDate` `date`; instantes `timestamptz`; `Version` = `xmin`), `settings` (zona por persona), `task_undos`, `import_batches`. Sin claves foráneas.

## Códigos de error (`Errors.cs`; mensajes en tuteo)
| Estado | Códigos |
|---|---|
| 400 | `brisa.task.{title_required,title_too_long,notes_too_long,date_invalid,due_invalid,color_invalid,priority_invalid,day_after_deadline,version_required}`, `brisa.settings.timezone_invalid` |
| 404 | `brisa.{resource,task,undo,import}.not_found` |
| 409 | `brisa.task.changed`, `brisa.undo.{used,stale}`, `brisa.import.already_reverted` |

## Pruebas
`Pastel.Modules.Brisa.Tests` (`TaskRulesTests`, `ImportParserTests`) y `tests/Pastel.IntegrationTests/QA/BrisaApiTests.cs` (PostgreSQL aislado).
