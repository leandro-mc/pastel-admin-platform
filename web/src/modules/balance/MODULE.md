# Balance — frontend

Código `balance` · ruta `/balance` · acceso `balance.access` (escribir pide además `balance.groups.manage`). Backend: `src/Modules/Balance/MODULE.md`. Producto: `docs/modules/BALANCE.md`.

## Mapa
`manifest.ts` · `strings.ts` (todos los textos) · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`) · `lib/` (`money.ts`, `format.ts`, `errors.ts`, `timeZones.ts`, `usePageIdentity.ts`) · `components/` · `pages/` (una por ruta, exportan `Component`). Pruebas: `web/tests/components/balance-money.test.ts`.

## Rutas
| Ruta | Pantalla |
|---|---|
| `/balance` | Mis grupos: tarjetas, filtros y búsqueda |
| `/balance/grupos/nuevo` · `unirse` · `ayuda` | Crear · ingresar (el token llega en el `#` o se pega el enlace) · ayuda |
| `/balance/grupos/:groupId` | Resumen por persona y liquidación abreviada |
| `…/gastos` · `saldos` · `liquidar` | Gastos (`?pago=` filtra por persona) · saldos · pagos sugeridos |
| `…/personas` · `gestion` · `ajustes` | Invitación y personas · hoja · ajustes e historial (solo administración) |

## Reglas
- Solo se importa de `@/core/*`. El servidor autoriza; la interfaz solo oculta (`useCanWrite`). Nada se guarda en el navegador.
- **Dinero:** cadenas decimales, nunca `number`; sumas en pantalla con `toUnits`/`fromUnits` (`bigint`). El servidor reparte y liquida.
- **Hoja:** borrador en memoria, guardado todo o nada, errores en su fila y confirmación al salir con cambios.
- **Densidad** (`components/styles.ts`): 14 px y controles de 36 px con ratón, 44 px táctiles; `pageClass` la aplica a los controles de `@/core/ui`, y los diálogos propios reciben `densityClass`. Tarjetas con `Card`; listas en filas o tablas bajas; iconos solos con `aria-label` y `title`.
- **Grupo** (`GroupFrame`): encabezado bajo, «su situación» en una línea, pestañas y «Registrar gasto» (en el teléfono flota, salvo en Personas, Ajustes y la hoja).
- **Composición:** invitación antes de las personas; Ajustes en dos columnas (datos | moneda y estado), con borrar e historial debajo; en el teléfono, Gastos pliega los filtros.
- **Color:** paleta en `module-themes.css` (zona compartida); deuda en ámbar; el saldo siempre con palabras. Barras en SVG (la CSP no admite estilos en línea). Sin CSS propio.
- **Menú:** rutas relativas a `/balance`. La pestaña del navegador lleva la sección, nunca el nombre del grupo.
