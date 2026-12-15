# Cosecha — backend

Código `cosecha` · esquema `cosecha` · API `/api/cosecha` · proyecto `Pastel.Modules.Cosecha`. Producto: `docs/modules/COSECHA.md`. Frontend: `web/src/modules/cosecha/MODULE.md`.

## Mapa
`CosechaModule.cs` · `CosechaPermissions.cs` (permisos y roles sugeridos) · `Domain/Entities`, `Domain/Rules` (puro: reparto, montos, pagos, envíos, y en Mercado encaje, costos, guardas, calendario, correo y QR) · `Persistence/` · `Features/<área>/` (`CosechaEndpoints.cs` las monta) · `Features/Market/` (`MarketEndpoints.cs`; plantillas Typst en `Templates/`) · `Errors.cs`, `Features/Market/MarketErrors.cs`. `Agents/` (servidor MCP). Pruebas: `Pastel.Modules.Cosecha.Tests`, `tests/Pastel.IntegrationTests/QA/CosechaApiTests.cs` y `CosechaAgentsTests.cs`.

## Operación
Los cambios reciben `version` (`xmin`); si otra edición ganó, 409 `platform.concurrency_conflict`.

| Rutas | Permiso | Regla |
|---|---|---|
| `products`, `seasons`, `policy` | `catalog.*` | Cierres auditados; políticas versionadas, sin valores sembrados |
| `producers`, `buyers` | `producers.*`, `buyers.*` | Archivar, no borrar; `userId` vincula la cuenta del comprador sin consultar a Identity |
| `orders` | `orders.*` | Parcial/Entregado se derivan; editar cantidades o precios queda en el registro de cambios |
| `my/orders` | `orders.read.own` | Solo compradores vinculados; uno ajeno es 404; sin notas internas ni productores |
| `shipments` (pedidos, reparto, recepción, entrega, estado, cierre) | `shipments.*` | Sugerir el reparto no guarda; las entregas recibidas no se pisan |
| `settlements` | `settlements.*` | Pago a las entregas más antiguas; no se edita, se anula |
| `reports/{kind}[/csv]` | `reports.read` | CSV con BOM, `;`, coma decimal y sin fórmulas inyectables |
| `today` | `shipments.read` | Los pagos próximos solo con `settlements.read`; «hoy» es el de la persona (ver «Fechas y zonas») |

## Fechas y zonas
Dos días distintos, y cada fecha pertenece a uno solo:
- **Día del negocio** (`Domain/Rules/CostaRicaTime`; Costa Rica, UTC−6 fijo, no depende de tzdata): toda fecha que se guarda o decide algo compartido, para que no cambie según quién la mire (dos personas en zonas distintas aceptarían o verían cosas diferentes en el mismo instante). Vigencia de políticas y pago previsto de las entregas; pagos y precios «no futuros»; fechas por defecto y vigencia de muestras, pedidos y cotizaciones; secuencias (inicio, vencimiento, tope diario y calentamiento del único remitente); tablero y kit de Mercado; orden por cercanía de los pedidos pendientes sin `date`; la fecha del PDF de cotización. Quien está en otra zona rellena y valida estas fechas con el día de Costa Rica (la web igual: `todayIso`).
- **Día de la persona** (`Common/PersonTime`, servicio por petición; reglas puras en `Domain/Rules/ZonedTime`, que reciben la zona): la de `ICurrentUser.TimeZoneId` («Mi cuenta»). Nula, inválida (forma y longitud) o desconocida en el sistema, o sin sesión de persona (agentes MCP, rutas anónimas): Costa Rica fija; nunca falla. Solo para lo que cambia lo que ella ve y no guarda nada: `GET today` (qué envíos son de hoy o atrasados y la ventana de 7 días de pagos) y, en el CSV de reportes, el día del nombre del archivo y los instantes (las fechas `DateOnly` no se convierten).
- Horario de verano: `TimeZoneInfo` aplica el desfase de cada fecha; sin la base de zonas del sistema (imagen sin tzdata) la zona cae a Costa Rica fija en vez de fallar.

## Mercado (`market/…`)
Lectura con `market.read`, cambios con `market.manage`. Además: convertir pide `buyers.manage`; el estado de una cotización, `orders.manage`; guardar costos, `catalog.manage`.

| Rutas | Nota |
|---|---|
| `dashboard` | Acciones de hoy, embudo y conversión |
| `leads` (`board`, `{id}`, `stage`, `activities`, `contacts`, `forget`, `convert`, `enroll`, `import`) | Importar con `dryRun` no guarda |
| `outreach` (`sequences`, `queue`, `enrollments/{id}/step\|outcome`, `sender`, `sender/check\|resume`, `suppressions`) | Las guardas se vuelven a evaluar al marcar «enviado» |
| `samples`, `quotes[/{id}/pdf\|status]`, `fairs[/{id}/capture]`, `prices` | Aceptar una cotización crea el pedido en la misma operación |
| `settings/{weights\|costs\|roadmap\|sources\|scripts}`, `kit[/link\|pdf]` | JSON por clave en `market_settings` |

**Anónimas** (`public/…`): `GET kit`, `POST kit/requests`, `POST unsubscribe`. Token de capacidad (el del kit viaja en `X-Cosecha-Kit`), 60 lecturas y 5 escrituras por minuto e IP, `noindex`, `no-referrer`, `no-store`; un token ausente, antiguo o sin publicar responde el mismo 404. El formulario tiene trampa para robots y exige consentimiento.

## Agentes de IA (MCP)
`/mcp/cosecha`, registrado con `AddAgentTools<CosechaTools>` en `CosechaModule`. `Agents/CosechaAgent.cs` define el módulo y las instrucciones (leer primero, no inventar precios, kilos ni productores, qué pide «eliminar»); `Agents/CosechaTools*.cs` tiene **110 herramientas, una por endpoint autenticado**, `cosecha_<verbo>_<objeto>`. Son envolturas delgadas: el mismo manejador y las mismas validaciones que la web, la persona sale siempre de la cuenta que autorizó (nunca un argumento) y el error es el `Result` del manejador. `CosechaToolAttribute(nivel, permiso, "VERBO /ruta")` declara el permiso exacto (el de `RequirePermission`) y la ruta que envuelve; `AgentDefinitionTests` exige una herramienta por ruta y viceversa, y que cada permiso pertenezca a su nivel.

| Nivel | Herramientas | Permiso exacto (además de `cosecha.access`) |
|---|---|---|
| `read` (40) | listar y consultar | el `*.read` del área; `orders.read.own` en `cosecha_list_my_orders` y `cosecha_get_my_order` (el manejador ya aísla por cuenta) |
| `write` (59) | crear, editar y transiciones normales de estado | el `*.manage` del área |
| `delete` (11) | irreversibles o difíciles de deshacer | el `*.manage` del área |

- **Eliminar:** `cancel_order`, `delete_shipment`, `void_payment`, `publish_payment_policy`, `publish_claims_policy` (versiones que no se editan), `forget_lead_contact`, `remove_suppression`, `resume_sending` (reinicia el conteo de rebotes), `delete_fair`, `delete_market_price`, `regenerate_kit_link` (invalida lo ya compartido).
- **`Heavy`** (10 por minuto): `import_leads` (hasta 60 consultas MX), `check_sender_domain` (DNS), `get_quote_pdf`, `get_kit_pdf` (Typst). PDF y CSV salen como recurso incrustado (`AgentResults.File`).
- **Dos permisos en la web:** `convert_lead` (+ `buyers.manage`) y `set_quote_status` (+ `orders.manage`) declaran `market.manage` y comprueban el segundo en vivo (`LackingAsync`). `save_cost_model` exige `catalog.manage`. `get_allocation_candidates` y `suggest_allocation` no guardan nada, pero la web los protege con `shipments.manage`: van en `write`.
- **Asistente integrado** (`AgentToolAttribute`): `HighImpact` (piden confirmación sin ser «eliminar») `set_season_status`, `close_shipment`, `register_payment`, `import_leads`, `set_quote_status` y `save_kit` (único que publica el kit); `AssistantHidden` (siguen en MCP) `export_report_csv`, `get_quote_pdf`, `get_kit_pdf` y `get_leads_board`; sin `UndoTool` (Cosecha no devuelve `undoId`). `AssistantGuide` en `CosechaAgent.cs` (≤ 1 500 caracteres). Prueba: `CosechaAssistantDefinitionTests`.
- **Excepciones:** el guardián solo conoce un fallo genérico; `Guard` traduce, igual que la web, la versión desfasada (`platform.concurrency_conflict`) y el índice único (`CosechaUniqueViolations.Entries`).
- **No se exponen:** las tres rutas anónimas (`public/…`) y vincular una cuenta de usuario a un comprador o productor (`BuyerInput` y `ProducerInput` no tienen `userId`; editar conserva el vínculo). Cosecha no guarda claves ni secretos, ni administra cuentas o sesiones (Identity).

| Área | Herramientas |
|---|---|
| Catálogo (10) | productos, temporadas y su estado, política (leer y publicar) |
| Productores y compradores (11) | listar, ficha, crear, editar, archivar, capacidad por temporada |
| Pedidos (8) | listar, ficha, crear, editar, confirmar, cancelar; `my_orders` |
| Envíos (16) | `today`, listar, pendientes, ficha, crear, editar, eliminar, pedidos, estado, cerrar, reparto (candidatos, sugerir, aplicar), recepción, entrega a comprador |
| Pagos y reportes (6) | saldos, estado de cuenta, pagar, anular; reporte y CSV |
| Mercado (59) | panel, prospectos y contactos (14); secuencias, cola, remitente y supresión (14); muestras, cotizaciones, ferias y precios (17); ajustes, kit y PDF (14) |

Los datos de contacto de prospectos (cola, prospectos) llegan al cliente de IA que la persona conectó; las instrucciones piden no declarar bases de contacto ni consentimientos que ella no confirmó.

## Datos
31 tablas en `snake_case`; sin navegaciones EF ni claves foráneas hacia Identity.
- **Integridad en la base:** `CHECK` (`ck_*`), índices únicos y parciales, `RESTRICT` salvo hijos puros; `accepted_kg` y `amount_crc` son columnas generadas; disparadores impiden pagar más de lo adeudado y editar el registro de cambios o las políticas.
- **Supresión:** correo, `@dominio` o huella SHA-256 (personas olvidadas).
- Los enums de Mercado viajan como texto (atributo en cada enum).

## Servicios y configuración
`Pastel.Documents` (Typst) genera los PDF de cotización y kit. La verificación de dominio consulta DNS sobre HTTPS (`Cosecha:DnsResolverUrl`; solo envía el nombre del dominio). Los enlaces salientes usan `App:PublicBaseUrl`.

## Errores
| Códigos | Estado |
|---|---|
| `cosecha.resource.not_found`, `cosecha.kit.not_found`, `cosecha.unsubscribe.not_found` | 404 (no revelan si existe) |
| `cosecha.<recurso>.invalid`, `cosecha.market.*_invalid`, `cosecha.reason.required`, `cosecha.change.note_required` | 400 por campo |
| `cosecha.{product,season}.name_taken`, `cosecha.season.closed`, `cosecha.record.archived`, `cosecha.order.*`, `cosecha.shipment.*`, `cosecha.delivery.*`, `cosecha.payment.*` | 409 por regla de estado |
| `cosecha.lead.*`, `cosecha.outreach.{blocked,not_due,already_enrolled,sequence_in_use}`, `cosecha.sample.invalid_transition`, `cosecha.quote.*` | 409 / 400 |
| `cosecha.outreach.dns_unavailable` | 503 |
