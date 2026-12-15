# Balance — frontend

Código `balance` · ruta `/balance` · acceso `balance.access` (escribir pide además `balance.groups.manage`). Backend: `src/Modules/Balance/MODULE.md`. Producto: `docs/modules/BALANCE.md`.

## Mapa
`manifest.ts` · `strings.ts` (todos los textos) · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`) · `lib/` (`money.ts`, `format.ts`, `errors.ts`, `timeZones.ts`, `usePageIdentity.ts`) · `components/` (incluye `CategoryChip`) · `pages/` (una por ruta, exportan `Component`). Pruebas: `web/tests/components/balance-money.test.ts` y `balance-zone.test.tsx`.

## Rutas
| Ruta | Pantalla |
|---|---|
| `/balance` | Mis grupos: tarjetas, filtros y búsqueda |
| `/balance/grupos/nuevo` · `unirse` · `ayuda` | Crear · ingresar (el token llega en el `#` o se pega el enlace) · ayuda |
| `/balance/grupos/:groupId` | Resumen: liquidación completa, desglose por integrante (abre sus gastos) y comprobación de cuentas |
| `…/gastos` | Gastos (`?pago=` filtra por persona; también por categoría) |
| `…/saldos` · `liquidar` | Redirigen al Resumen (`RedirectToSummary`) |
| `…/personas` · `gestion` · `ajustes` | Invitación y personas · hoja · ajustes e historial (solo administración) |

## Reglas
- Solo se importa de `@/core/*`. El servidor autoriza; la interfaz solo oculta (`useCanWrite`). Nada se guarda en el navegador.
- **Dinero:** cadenas decimales, nunca `number`; sumas en pantalla con `toUnits`/`fromUnits` (`bigint`). El servidor reparte y liquida.
- **Zona:** es del grupo (se edita en Ajustes). «Nuevo grupo» la preselecciona con la de Mi cuenta (`useAccountTimeZone` de `@/core/auth`; `initialZone` aplica el mismo criterio que el servidor y cae a Costa Rica) y envía lo que se vea; mientras no se conoce, el envío espera.
- **Hoja:** borrador en memoria, guardado todo o nada, errores en su fila y confirmación al salir con cambios.
- **Densidad** (`components/styles.ts`): 14 px y controles de 36 px con ratón, 44 px táctiles; `pageClass` la aplica a los controles de `@/core/ui`, y los diálogos propios reciben `densityClass`. Tarjetas con `Card`; listas en filas o tablas bajas; iconos solos con `aria-label` y `title`.
- **Personas** (`PeoplePage`): la administración agrega a alguien sin cuenta (`AddPerson`) y, con `LinkDialog`, la asocia con una cuenta que ya ingresó. Quien no tiene cuenta lleva la marca «Sin cuenta» (`participantLabel` en `lib/people.ts` para selectores) y no se nombra administradora.
- **Grupo** (`GroupFrame`): encabezado bajo (nombre, rol, «Invitar» para quien administra y «Registrar gasto», que en el teléfono flota salvo en Personas, Ajustes y la hoja), franja de tres cifras (total, cuota, su balance con palabras) y pestañas en píldora que se fijan bajo la barra superior al desplazarse. En el teléfono Gastos oculta «Cargar o corregir varios» y compacta los filtros; el contenedor de la tabla de la hoja es `relative` para que lo `sr-only` no ensanche la página.
- **Categoría:** el catálogo se lee de `GET /categories` (`useCategories`); `CategoryChip` pone icono de lucide por código. La hoja la admite como columna (y en lo pegado, opcional).
- **Composición:** invitación antes de las personas; Ajustes en dos columnas (datos | moneda y estado), con borrar e historial debajo; en el teléfono, Gastos pliega los filtros.
- **Color:** paleta «papel mineral» en `module-themes.css` (zona compartida): caoba = acento (`--accent-hover` separa el hover del texto de acento), pizarra (`success`) = le deben, rojo oscuro mate (`warning`) = debe; fondos suaves mate, sin tonos anaranjados; un grupo cerrado se avisa en gris neutro; el saldo siempre con palabras. Los diálogos toman la paleta del módulo por `ModuleScopeContext` (`core/ui`), que provee `ModuleLayout`. Barras en SVG (la CSP no admite estilos en línea). Sin CSS propio.
- **Menú:** rutas relativas a `/balance`. La pestaña del navegador lleva la sección, nunca el nombre del grupo.
