# Balance — backend

Código `balance` · esquema `balance` · API `/api/balance` · proyecto `Pastel.Modules.Balance`. Producto y reglas D1–D9: `docs/modules/BALANCE.md`. Frontend: `web/src/modules/balance/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | `Groups`, `Participants`, `Join`, `Expenses` (incluye la hoja), `Balances`, `Reference` (monedas y categorías, `ReferenceHandler`) |
| `Agents/` | `BalanceAgent` (niveles, permisos, instrucciones) y `BalanceTools` (herramientas MCP) |
| `Domain/` | Puro: `Money`, `Currency` (catálogo), `ShareCalculator` (D1), `SettlementCalculator` (D2), `GroupPolicy` (D3, D7), `Invitation`, `GroupTimeZone` (D9), entidades |
| `Common/` | `GroupAccess` (pertenencia y rol), `LedgerReader`, `GroupJournal` (historial), DTO y validación |
| `Security/` | `JoinAttemptLimiter`: 5 fallos por cuenta y enlace, o 20 por cuenta, bloquean 15 min (en memoria, un nodo) |
| `Persistence/` | `BalanceDbContext` y migraciones |

## Permisos y aislamiento
`balance.access` (leer y entrar) y `balance.groups.manage` (toda escritura). El rol `Balance — Usuario` es de activación propia (`SelfService`) o se asigna en los «Accesos»; `Administrator` no recibe permisos de la app (`docs/SECURITY.md`). Dentro del grupo decide `GroupPolicy`, siempre en el servidor: no miembro **404**, sin derecho **403** con motivo y a quién pedirlo, grupo cerrado **409** al escribir.

## Endpoints (`/api/balance`)
| Ruta | Quién · nota |
|---|---|
| `GET /currencies` · `GET /categories` | `access` · catálogos (la categoría se lee de `balance.expense_categories`) |
| `GET/POST /groups` | Mis grupos paginados (con datos de tarjeta) · quien crea administra |
| `GET /groups/{id}` · `/participants` · `/balances` · `/settlement` | Miembro · la liquidación no registra pagos |
| `PATCH /groups/{id}` · `PUT …/currency` | Administra · `version`; moneda sin conversión |
| `POST …/close` · `/reopen` · `DELETE /groups/{id}` · `GET …/history` | Administra · borrar solo sin gastos |
| `PUT …/participants/{pid}/role` · `DELETE …/participants/{pid}` | Administra · no quita a quien pagó ni a la última administración |
| `POST …/participants` (`displayName`) · `POST …/participants/{pid}/link` (`intoParticipantId`) | Administra · crea a una persona **sin cuenta** (`account_id` nulo, siempre miembro; nombre único sin distinguir mayúsculas) · asocia a una persona sin cuenta con otra que sí la tiene: pasa sus gastos y la borra, en una transacción |
| `POST …/leave` | Miembro sin gastos pagados |
| `GET …/invitation` · `POST …/invitation/regenerate` | Administra |
| `POST /join` (`token`, `code`) | `access`, con límite de intentos · quien ya es miembro entra |
| `GET …/expenses` (`page`, `pageSize` ≤ 100, `q`, `payerId`, `category`, `from`, `to`, `order`) | Miembro |
| `POST …/expenses` · `PUT/DELETE …/expenses/{eid}` (`version`) | Administra, o quien pagó |
| `GET/PUT …/expenses/sheet` | Administra todo; miembro lo suyo · atómico, borrados como lista de ids |

## Reglas que no se rompen
- Dinero en **unidades mínimas enteras** (`Int128`); en la API, cadena decimal con punto; en la base, `numeric(18,2)`. PostgreSQL redondea en silencio: los decimales se validan antes (D4).
- `ShareCalculator` lanza `BalanceInvariantException` si partes o saldos no cuadran.
- El **orden de alta** sale de `groups.participant_seq`, que nunca retrocede. Quien sale se elimina y su rastro queda en `group_events`.
- La base garantiza: pagador del mismo grupo (FK compuesta), sin borrar grupos con gastos ni a quien pagó (`RESTRICT`) y **al menos una persona administradora** (disparador diferido `trg_participants_keep_admin`).
- **Personas sin cuenta:** `participants.account_id` admite nulo, con `CHECK` de que no administran. Cuentan en el reparto y pueden pagar gastos que registra la administración. Al asociarlas, quien hereda conserva su propio número de alta; el reparto pasa a una persona menos y las unidades sobrantes se reasignan. No se asocian dos personas con cuenta.
- Escrituras en transacción serializable con reintento (`TransactionRunner`); `xmin` como `version` → 409.
- El token (192 bits) viaja en el cuerpo y en el `#` del enlace, nunca en la ruta ni en registros; `join_credentials` va aparte de `groups`. Un fallo de ingreso responde siempre igual.
- **Zona (D9):** es del grupo (`groups.time_zone`) y se edita con `PATCH`. Al crear sin zona, `GroupTimeZone.DefaultFor(ICurrentUser.TimeZoneId)` usa la de «Mi cuenta» de quien lo crea si Balance la acepta y, si no, `America/Costa_Rica`; una explícita inválida sigue dando `balance.group.time_zone_invalid`. `balance_create_group` usa igual la zona de la persona que autorizó al agente (claim `agent_timezone`).
- Cuentas solo como `account_id`: sin claves foráneas a otros esquemas. El nombre visible es una copia tomada al ingresar.
- Cambiar el catálogo de monedas exige editar `CurrencyCatalog` y una migración de `balance.currencies`.

Categoría de un gasto: `category_code` (clave foránea a `expense_categories`, por omisión `otros`); si el pedido no la trae queda `otros` (al editar se conserva), y una que no existe da `rows.N.category` / `category`. Agregar una categoría es una migración con su `INSERT`.

Tablas: `currencies`, `expense_categories`, `groups`, `join_credentials`, `participants`, `expenses`, `group_events`.

## Agentes de IA (MCP)
Servidor `/mcp/balance`: `Agents/BalanceAgent.cs` declara niveles, permisos e instrucciones y `Agents/BalanceTools.cs` las 25 herramientas `balance_*`. Cada una envuelve el mismo manejador que su endpoint web (mismas validaciones de montos, fechas y monedas; misma política de grupo `GroupPolicy`; mismo 404 en un grupo ajeno): la cuenta sale del token del agente, nunca de un argumento. Acceso, tokens y límites: `docs/SECURITY.md`.

| Nivel | Permiso que exige (además de `balance.access`) | Herramientas |
|---|---|---|
| Leer (10) | `balance.access` | `list_currencies`, `list_categories`, `list_groups`, `get_group`, `get_group_history`, `list_participants`, `list_expenses`, `get_expense_sheet`, `get_balances`, `get_settlement` |
| Crear y editar (8) | `balance.groups.manage` | `create_group`, `update_group`, `change_group_currency`, `close_group`, `reopen_group`, `add_participant` (sin cuenta), `add_expense`, `update_expense` |
| Eliminar (7) | `balance.groups.manage` | `delete_group`, `delete_expense`, `remove_participant`, `leave_group`, `link_participant` (mueve gastos), `set_participant_role` (da o quita la administración), `save_expense_sheet` (en bloque; puede borrar) |

- Cada nivel tiene un solo permiso, así que ninguna herramienta lo repite; `BalanceToolAttribute` lo fija de todos modos (leer = `access`, el resto = `groups.manage`).
- Va en «Crear y editar» lo reversible y registrado en el historial (moneda sin conversión, cerrar y reabrir). Va en «Eliminar» lo que no se deshace, lo masivo y lo que cede o quita el control de un grupo: un texto ajeno (descripción de un gasto) podría inducir a un agente a nombrar administradora a su autora.
- **No se exponen:** `GET …/invitation` y `POST …/invitation/regenerate` (el enlace y el código son secretos de acceso y no deben pasar por un modelo) y `POST /join` (unirse es administración de acceso: un enlace ajeno haría a la persona miembro de un grupo con deudas inventadas, y el límite por IP de la web no rige en `/mcp`). Sin herramientas «pesadas» ni de archivos: Balance no usa IA ni genera documentos.
- **Asistente integrado** (marcas en `BalanceTools`, guía en `BalanceAgent.Definition.AssistantGuide`): `HighImpact` (confirmación) en `change_group_currency` y `close_group`; ocultas `get_expense_sheet` (sin paginar) y `save_expense_sheet` (en bloque; el chat edita gasto a gasto); sin `UndoTool` (Balance no devuelve `undoId`).
- Pruebas: `AgentDefinitionTests` (coherencia de la definición), `GroupTimeZoneTests` (zona por omisión) y, en `tests/Pastel.IntegrationTests/QA`, `BalanceAgentsTests.cs` (niveles, permisos vivos, aislamiento entre cuentas y miembros, cada área contra la web, revocación) y `BalanceGroupZoneTests.cs` (zona del grupo nuevo y compartida por sus miembros).

## Códigos de error (`Errors.cs` y validación)
| Estado | Códigos |
|---|---|
| 400 | `balance.validation_failed` (hoja: `rows.N.campo`), `balance.join.invalid`, `balance.currency.unknown`, `balance.group.time_zone_invalid`, `balance.amount.{required,invalid,not_positive,too_large,too_many_decimals}` |
| 403 | `balance.forbidden` |
| 404 | `balance.{resource,group,participant,expense}.not_found` (`group`: también si no es miembro) |
| 409 | `balance.group.{closed,already_closed,not_closed,last_admin,has_expenses,currency_decimals_incompatible}`, `balance.participant.{has_expenses,no_account,has_account,link_target_needs_account}`, `platform.concurrency_conflict` |
| 429 | `balance.join.rate_limited` (`Retry-After`) |
