# Balance — ficha técnica (frontend)

Estado: **en construcción** (rama `feat/balance-mvp`): flujos completos de grupos, gastos, saldos, liquidación, personas, gestión de gastos y ajustes. Estado vigente: `docs/progress/BALANCE.md`.

- Código `balance` · ruta `/balance` · icono propio (`BalanceIcon`) · identidad del prototipo aprobado (`docs/requirements/balance/prototype`): paleta en `module-themes.css`, estilos comunes en `components/styles.ts`.
- Acceso en el manifiesto: `permission`; permiso `balance.access`. Escribir exige además `balance.groups.manage`; la interfaz solo oculta lo que el servidor rechazaría, que decide siempre.
- Backend: `src/Modules/Balance/MODULE.md`. Producto: `docs/modules/BALANCE.md`.

## Estructura

`manifest.ts` · `strings.ts` (todos los textos) · `api/` (`schemas.ts` zod en el borde, `keys.ts`, `queries.ts`, `mutations.ts`) · `lib/` (`money.ts`, `format.ts`, `errors.ts`, `timeZones.ts`, `usePageIdentity.ts`) · `components/` · `pages/` (una por ruta; exportan `Component`).
Reglas: solo se importa de `@/core/*`; utilidades de Tailwind en el JSX; sin CSS propio; sin almacenamiento en el navegador.

## Rutas

| Ruta | Página |
|---|---|
| `/balance` | `GroupsPage`: tarjetas de mis grupos con búsqueda, filtros por estado y mi situación |
| `/balance/grupos/nuevo` | `NewGroupPage` |
| `/balance/unirse` | `JoinPage`: el token llega en el fragmento `#` (no viaja al abrir la página); se puede pegar el enlace |
| `/balance/grupos/:groupId` | `SummaryPage` (resumen y liquidación abreviada) |
| `…/gastos` · `…/saldos` · `…/liquidar` | `ExpensesPage` (filtros, paginación, alta/edición/baja) · `BalancesPage` · `SettlePage` |
| `…/personas` · `…/gestion` · `…/ajustes` | `PeoplePage` (roles, quitar, salir, enlace y código) · `SheetPage` (borrador y guardado atómico) · `SettingsPage` (datos, moneda, cierre, borrado, historial; solo administración) |
| `/balance/ayuda` | `HelpPage` |

## Decisiones de interfaz

- **Densidad** (propietario, 2026-11-29; prevalece sobre el prototipo): letra de 14 px y controles de 36 px con ratón, 44 px con el dedo (`densityClass` en `components/styles.ts`, también en los diálogos propios). Tarjetas con `Card`; las listas son filas o tablas bajas que en el teléfono dejan lo clave; los iconos solos llevan `aria-label` y `title`.
- **Marco del grupo** (`GroupFrame`): bajo, para que el contenido se vea sin desplazarse: nombre y datos en dos líneas, «su situación» en una, pestañas y «Registrar gasto» (flotante en el teléfono, no en Personas ni Ajustes). La pestaña del navegador lleva la sección, nunca el nombre del grupo.
- **Composición:** en Personas la invitación va antes de la lista; Ajustes usa dos columnas (datos | moneda y estado), con borrar e historial debajo; en el teléfono, Gastos muestra la búsqueda y abre el resto con «Filtros».
- **Deuda en ámbar, no en rojo:** no es un error. Las barras de saldo son SVG (la CSP no admite estilos en línea) y las sumas en pantalla usan `toUnits`/`fromUnits` (`bigint`).
- **Dinero:** siempre cadenas decimales con punto; nunca `number` (sin coma flotante). `lib/money.ts` valida lo que se escribe (acepta coma o punto, rechaza miles, ceros y exceso de decimales) y da formato es-CR. El servidor reparte y liquida.
- **El signo no depende del color:** saldos con texto («Le deben», «Debe», «Está al día») y signo explícito.
- **Hoja de gestión:** el borrador vive en memoria; nada se guarda hasta «Guardar cambios». Si una fila falla no se guarda ninguna; los errores del servidor (`rows.N.campo`) se muestran en su fila. Los borrados viajan como lista explícita de ids. Salir con cambios pide confirmación.
- Accesibilidad: tablas con `caption` y `scope`, etiquetas por fila en la hoja, objetivos de 44 px en pantallas táctiles, estados de carga/vacío/error con `StateView`.

## Pruebas

`web/tests/components/balance-money.test.ts` (validación y formato de montos). Las pruebas de flujo (E2E) y la revisión visual y de accesibilidad son de la Etapa 2.

## Pendiente

- **BL-13:** sin sesión se llega al ingreso conservando el `#` de la invitación (`core/routes`); no hay página pública propia.
- Del prototipo faltan la lista de grupos lateral y las pestañas inferiores (shell, zona compartida) y los atajos y la selección múltiple de la hoja. La hoja en móvil sigue sin revisar.
