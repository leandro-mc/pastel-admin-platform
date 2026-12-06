# Ágora — frontend

Código `agora` · ruta `/agora` · acceso `public` (el panel pide `agora.access`). Backend: `src/Modules/Agora/MODULE.md`. Producto: `docs/modules/AGORA.md`.

## Mapa
`manifest.ts` · `paths.ts` · `permissions.ts` · `strings.ts` (todos los textos) · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`) · `pages/` (una por ruta, exportan `Component`) · `components/` · `lib/` · `assets/agora-logo.svg`. Pruebas: `web/tests/components/agora-content.test.tsx`.

## Rutas
| Ruta | Pantalla |
|---|---|
| `/agora` | Inicio: flujo finito por fecha, búsqueda y «Hoy en 5 minutos» plegado tras la segunda pieza |
| `/agora/explorar` | Filtros en la dirección (`?categoria=&serie=&etiqueta=&q=&pagina=`) |
| `/agora/p/:slug` · `actualidad` · `estandares` | Pieza · actualidad (oculta en modo calma) · sello y correcciones |
| `/agora/guardados` | Sesión y `agora.saved.manage` |
| `/agora/editorial` | Piezas (quien solo revisa pasa a la cola). Con `agora.content.manage`: `piezas/nueva`, `piezas/:id`, `hoy`, `actualidad`, `errores`, `organizacion`; con `agora.content.review`: `revision` |

## Reglas
- Solo se importa de `@/core/*`. El servidor autoriza; `EditorialShell` y la UI solo ocultan.
- Sin sesión se lee todo; guardar y reaccionar llevan a iniciar sesión y retoman la acción (`?accion=guardar|ayudo|fuentes`).
- `localStorage` solo guarda el modo calma y los temas seguidos de quien no tiene sesión (`lib/preferences.ts`).
- **Markdown propio sin HTML** (`lib/markdown.ts`, `MarkdownView.tsx`); `react-markdown` no está instalado.
- **Video** (`lib/video.ts`, `VideoFacade`): nada del proveedor se carga hasta pulsar; el identificador se valida; YouTube sin cookies; TikTok en vertical. Uno a la vez por `postMessage` (`lib/videoPlayers.ts`). Un proveedor nuevo exige también el servidor (`VideoLink`) y `frame-src` en `deploy/nginx/security-headers.conf`.
- **Diseño:** paleta en `module-themes.css` (zona compartida); estilos comunes en `components/styles.ts`; páginas con `AgoraPage` y la columna `Rail`, con desplazamiento propio. Sin títulos grandes (`h1` solo para lectores de pantalla), el «volver» lo da la barra de ubicación del shell y, en el teléfono, borde a borde (`flushClass`). Sin CSS propio.
- **Pestaña:** `useDocumentTitle` con el nombre de la sección, nunca el titular; `AgoraPage` pone el logo.
- El inicio es finito: sin «cargar más» ni desplazamiento infinito.
- **Temas y series** (`editorial/organizacion`): «Eliminar» solo aparece si no tienen ninguna pieza (`articleCount` 0); sin piezas publicadas llevan «No visible». Inicio y los filtros de Explorar ya reciben solo los que tienen una publicada: el cliente no filtra.
