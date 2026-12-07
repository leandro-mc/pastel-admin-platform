# Ágora — frontend

Código `agora` · ruta `/agora` · acceso `public` (el panel pide `agora.access`). Backend: `src/Modules/Agora/MODULE.md`. Producto: `docs/modules/AGORA.md`.

## Mapa
`manifest.ts` · `paths.ts` · `permissions.ts` · `strings.ts` (todos los textos) · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`) · `pages/` (una por ruta, exportan `Component`) · `components/` · `lib/` · `assets/` (`agora-logo.svg`, `fonts.css` y `fonts/`, y `prompt-investigacion-costa-rica.md`). Pruebas: `web/tests/components/agora-content.test.tsx`, `agora-rich-text.test.tsx`, `agora-leave-guard.test.tsx` y `agora-import.test.ts`.

## Rutas
| Ruta | Pantalla |
|---|---|
| `/agora` | Inicio: flujo finito por fecha, búsqueda y «Hoy en 5 minutos» plegado tras la segunda pieza |
| `/agora/explorar` | Filtros en la dirección (`?categoria=&serie=&etiqueta=&q=&pagina=`) |
| `/agora/p/:slug` · `actualidad` · `estandares` | Pieza · actualidad (oculta en modo calma) · sello y correcciones |
| `/agora/guardados` | Sesión y `agora.saved.manage` |
| `/agora/editorial` | Piezas (quien solo revisa pasa a la cola). Con `agora.content.manage`: `piezas/nueva`, `piezas/:id`, `hoy`, `actualidad`, `errores`, `organizacion`; con `agora.content.review`: `revision`; con `agora.content.import`: `importar` |

## Reglas
- Solo se importa de `@/core/*`. El servidor autoriza; `EditorialShell` y la UI solo ocultan.
- Sin sesión se lee todo; guardar y reaccionar llevan a iniciar sesión y retoman la acción (`?accion=guardar|ayudo|fuentes`).
- `localStorage` solo guarda el modo calma y los temas seguidos de quien no tiene sesión (`lib/preferences.ts`).
- **Markdown propio sin HTML** (`lib/markdown.ts`, `MarkdownView.tsx`); `react-markdown` no está instalado.
- **Editor del cuerpo** (`components/RichTextEditor.tsx`, `lib/richText/`): `contenteditable` propio, sin dependencias; el formato en línea lo hace el navegador (`execCommand`, solo en `exec()`) y los bloques `editing.ts`. Lo guardado sigue siendo Markdown: `domToMarkdown` (también limpia el HTML de Word y Google Docs), `markdownToDom` (solo API del DOM, nunca `innerHTML` con texto ajeno) y `paste.ts` (HTML, Markdown o texto). Lleva su propio historial de deshacer. Una librería (TipTap) exigiría autorizar una dependencia.
- **Video** (`lib/video.ts`, `VideoFacade`): nada del proveedor se carga hasta pulsar; el identificador se valida; YouTube sin cookies; TikTok en vertical. Uno a la vez por `postMessage` (`lib/videoPlayers.ts`). Un proveedor nuevo exige también el servidor (`VideoLink`) y `frame-src` en `deploy/nginx/security-headers.conf`.
- **Diseño:** paleta en `module-themes.css` (zona compartida); estilos comunes en `components/styles.ts`; páginas con `AgoraPage` y la columna `Rail`, con desplazamiento propio. Sin títulos grandes (`h1` solo para lectores de pantalla), el «volver» lo da la barra de ubicación del shell y, en el teléfono, borde a borde (`flushClass`). Tipografía Inter autoalojada (`assets/fonts.css`, familia «Agora Inter»; la CSP pide `font-src 'self'`), solo dentro de `AgoraPage`: el shell y los diálogos conservan la del sistema. Es el único CSS propio.
- **Tarjeta del flujo** (`ArticleCard`): el tipo va como `Chip size="mini"` al final de la línea de fecha y tema (sin etiqueta de video), la franja inferior usa `cardAction` (32 px con puntero fino, 44 px al tacto) y entre publicaciones hay 8 px (`gap-2` en Inicio, Explorar y Guardadas).
- **Sin relleno de color:** sellos, tipos y estados son `Chip` (contorno) y los avisos que solo orientan, `Note`; `Alert` queda para errores y advertencias reales. El panel editorial usa `Section` y los botones y campos compactos de `components/styles.ts` (36–40 px con puntero fino, 44 px al tocar).
- **Escala de texto** (`components/styles.ts`, en rem): lectura 14 px con interlineado 1,45 (`bodyText`), titular de tarjeta 17 px, título de pieza 20 px; lo demás, `text-sm` o `text-xs`. Entre párrafos y bloques, 8 px (`gap-2`). No usar `text-base` ni `leading-relaxed` en el texto de las publicaciones.
- **Posición estable:** al colapsar la barra lateral del shell, `AgoraPage` suma un margen izquierdo igual al ancho que la barra libera (`stayPutRail` y `stayPutWide` en `components/styles.ts`, con las variables `--shell-sidebar-*` y `.shell[data-collapsed]`), así que el feed y el panel derecho no se mueven. Si la pantalla es justa, el margen se reduce y el contenido aprovecha el espacio. No toca `core`.
- **Cambios sin guardar** (panel editorial): `useLeaveGuard(dirty)` (`lib/useLeaveGuard.ts`) bloquea cambiar de pantalla y avisa al cerrar la pestaña; `LeaveGuard` pregunta «Volver» o «Salir y descartar cambios». Lo usan el editor de piezas (con la corrección a medias), «Hoy en 5 minutos» y los diálogos, que además preguntan al cerrarse con datos (`useCloseGuard`, `DiscardDialog`). Una navegación propia tras guardar va por `leaveFreely`.
- **Tarjeta y pieza:** sello (`SealChip`) y «Fuentes» arriba a la derecha; abajo, Guardar, Compartir (copia el enlace) y «ver cómo lo sabemos». `SummaryBlock` va plegado si hay video; sin video, la tarjeta muestra `FactsRow`.
- **Pestaña:** `useDocumentTitle` con el nombre de la sección, nunca el titular; `AgoraPage` pone el logo.
- El inicio es finito: sin «cargar más» ni desplazamiento infinito.
- **Importar investigaciones** (`editorial/importar`, solo con `agora.content.import`): el prompt para la IA de investigación y la carga del JSON. El prompt es una plantilla (`assets/prompt-investigacion-costa-rica.md`, única copia, con `?raw`) con dos marcas que `buildResearchPrompt` (`lib/researchPrompt.ts`) completa: las **instrucciones guardadas** que se eligen (`ResearchBriefPicker`, con buscador, usar, editar, copiar y eliminar; `ResearchBriefForm` para crear o editar; se guardan en el servidor y las comparten quienes pueden importar) y los **temas y series que ya existen** (`useImportCatalog`), que la IA debe reutilizar con su nombre exacto antes de crear otros. Lo que se ve, se copia y se baja (`.md` o `.txt`) es el prompt ya completo; mientras no llegue la lista de temas y series, copiar y descargar quedan deshabilitados. `lib/importInput.ts` lee lo que entrega la IA (arreglo, objeto suelto o lista en `items`; con bloque de código o notas después); «Revisar sin importar» y «Importar como borradores» llaman a `POST …/import` y se muestra por pieza tema, serie, fecha y avisos o errores. Si cambia un límite de `ArticleInput`, se actualiza ese prompt.
- **Pieza archivada** (`piezas/:id`): el formulario queda de solo lectura y `RelocateArchived` permite cambiarle tema y serie (`useReassignArchived`), para liberar los que ya no se usan.
- **Temas y series** (`editorial/organizacion`): «Eliminar» solo aparece si no tienen ninguna pieza (`articleCount` 0); sin piezas publicadas llevan «No visible». Inicio y los filtros de Explorar ya reciben solo los que tienen una publicada: el cliente no filtra.
