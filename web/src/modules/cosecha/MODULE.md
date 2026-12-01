# Cosecha — frontend

Código `cosecha` · ruta `/cosecha` · acceso `cosecha.access`. Backend: `src/Modules/Cosecha/MODULE.md`. Producto: `docs/modules/COSECHA.md`.

## Mapa
`manifest.ts` · `strings.ts` (agrega `text/*.ts`: todos los textos) · `paths.ts` (permisos y rutas) · `format.ts` (es-CR; hoy en `America/Costa_Rica`) · `errors.ts` · `styles.ts` (densidad y tablas) · `api/` (`schemas.ts`, `queries.ts`, `mutations.ts` de la operación; `market.ts` de Mercado y las rutas públicas) · `components/` · `state/` (modo campo e identidad) · `pages/` (una por ruta, exportan `Component`).

## Rutas
Cada entrada del menú pide el permiso de su pantalla; el servidor autoriza igual.

| Ruta | Página |
|---|---|
| `/cosecha` | `HomePage`: Hoy, Mercado o Mis pedidos según permisos |
| `envios`, `pedidos`, `mis-pedidos`, `compradores`, `productores` (lista, alta, ficha) | `pages/*Page` y `shipments/`, `producers/` |
| `liquidacion`, `reportes`, `configuracion` | `settlements/`, `settings/` |
| `mercado`, `mercado/{prospectos,importar,contacto,muestras,cotizaciones,ferias,precios,kit,ruta}` | `pages/market/*Page` y `lead/`, `outreach/`, `route/`, `quote/` |
| `/cosecha/oferta#token`, `/cosecha/baja#token` (`platformRoutes`, sin sesión) | `pages/public/` |

## Reglas
- Solo se importa de `@/core/*`; Tailwind en el JSX, sin CSS propio.
- **Datos:** cada respuesta se valida con zod; toda escritura invalida `["cosecha"]`; totales, saldos y estados se leen del servidor.
- **Formularios:** estado local y errores por campo (`fieldMessage`); las fichas se reinician con `key` de `version`.
- **Interfaz:** `PageHeader` (identidad y modo campo), `Panel`, `DataTable` (en teléfono, tarjetas), `Filters`, `TextArea`. Mercado usa `MarketShell`, `RecordShell` y `FormDialog` (`pages/market/shared.tsx`); pestañas y vistas se guardan en la URL.
- **Densidad:** 36 px con ratón, 44 px táctiles; los diálogos reciben `densityClass`. Para anular una clase base de la tabla se usa `!`.
- **Comprador:** pantallas y endpoint propios; nunca una pantalla del gestor con campos ocultos.
- **Públicas:** `PublicShell` (sin indexar, sin referente); la baja pide confirmación para que un lector de enlaces no la dispare.
- **Identidad:** `usePageIdentity` («<sección> · Cosecha», nunca un nombre de persona), logo y paleta en `body` (`module-themes.css`, zona compartida).
- **Navegador:** solo se guarda el modo campo (`localStorage`).
