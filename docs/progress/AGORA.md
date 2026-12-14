# Progreso — Ágora

Estado actual (no es un diario). Actualizado: 2026-12-14.

## Estado
- **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 (PR #47). Prototipo y material inicial en `archive/modulos`.
- Datos de demostración: solo en la base de Docker del propietario.
- **Temas y series** (2026-12-06, `feat/agora-improvements`): se eliminan si no tienen piezas y lo público solo muestra los que tienen una publicada. Compila y sus pruebas HTTP pasaron (2026-12-07).

- **Tarjetas más compactas** (2026-12-06, `feat/improvements`): etiqueta de tipo mínima junto al tema, sin etiqueta de video, franja inferior baja (37 px en escritorio) y 8 px entre publicaciones. Compila (`tsc`) y se vio en Chromium (escritorio y teléfono de 390 px); sin Vitest ni otros navegadores.
- **Archivadas reasignables** (2026-12-06, `feat/improvements`): una pieza archivada puede cambiar de tema y serie desde su ficha (`PUT …/placement`), así se liberan los que ya no se usan. Pruebas HTTP con PostgreSQL de Ágora 13/13 y `tsc`; sin ver la pantalla en el navegador.
- **Rediseño visual y editor** (2026-12-06, `feat/agora-improvements`): Inter autoalojada, tarjetas y pieza compactas, sello y etiquetas de contorno, datos clave (hasta 4, migración `AddArticleFacts`), «En 20 segundos» plegado con video, panel editorial compacto y editor de texto enriquecido propio (pega Word, Google Docs y Markdown). Compila (API, pruebas y `tsc`); los conversores del editor se probaron a mano en jsdom. Sus pruebas (`agora-rich-text.test.tsx`, `AgoraApiTests`) pasaron el 2026-12-07.
- **Importar investigaciones** (2026-12-07, `feat/agora-improvements`): pestaña «Importar» del panel, solo con `agora.content.import` (Owner/Superuser; rol sugerido `Ágora — Administración`). Carga desde JSON hasta 30 investigaciones completas, como borrador (o publicadas, con la casilla «Publicar de una vez»), creando antes el tema y la serie que falten y con fecha y hora de publicación opcional (si falta o no cumple el formato, la pieza toma la hora al publicarse). Incluye el prompt para la IA de investigación (copiar, `.md`, `.txt`), que lista los temas y series que ya existen para reutilizarlos y toma los datos de la sesión de unas **instrucciones guardadas** (tabla `research_briefs`, migración `AddResearchBriefs`; elegir con buscador, crear, editar, copiar y eliminar). Compila (API, pruebas y `tsc`), la migración se aplicó en la base local, la regla de fecha se probó a mano y la pantalla se vio en Chromium con la API simulada; sus pruebas (`AgoraApiTests`, `ImportPublishDateTests`, `agora-import.test.ts`) pasaron el 2026-12-07.
- **Flujo por tandas** (2026-12-07, `feat/agora-improvements`): Inicio y Explorar cargan de a 10 con cursor (`GET /feed`, sin `OFFSET` ni conteo repetido), conservan lo cargado y el lugar al volver de una pieza; Guardados de a 10 con la página en la dirección; los videos de YouTube y Vimeo retoman el segundo. Compila (API, pruebas y `tsc`); `/feed` probado a mano contra PostgreSQL (sin repetidas ni saltos, serie en orden, cursor inválido 400) y la pantalla en Chromium contra la API local (tandas, lugar al volver, Guardados, video retomado). Pruebas pasadas el 2026-12-07: unitarias de Ágora (84), HTTP con PostgreSQL (21, entre ellas el flujo) y Vitest de Ágora (33), más ESLint, Prettier y `check-design` sobre lo cambiado.
- **Inicio mezclado** (2026-12-07, `feat/agora-improvements`): lo nuevo (72 h) primero y en otro orden en cada carga, variedad de tema y serie, temas seguidos con más peso y lo ya leído (12 s abierta, guardado o marcado) al final; tabla `article_views` (migración `AddArticleViews`). Compila (API, pruebas y `tsc`); unitarias de Ágora 91/91 (`FeedRankingTests` 25 veces seguidas), a mano contra la API local (3 semillas, 87 piezas sin repetir) y 10 comprobaciones en Chromium (recargar, volver, Explorar por fecha, marca de lectura). Por verificar: la prueba HTTP nueva de `AgoraApiTests` (escrita, sin ejecutar).
- **Importar noticias de actualidad** (2026-12-07, `feat/agora-improvements`): pestaña «Importar noticias» (`agora.content.import` + `agora.content.manage`). Fuentes oficiales de Costa Rica (`.go.cr`, `.ac.cr` y una lista) **y prensa costarricense confiable** (lista cerrada), comprobadas por el servidor (`NewsSources`; `Agora__News__ExtraOfficialHosts` y `Agora__News__ExtraPressHosts` suman dominios), con duplicados omitidos, fechas acotadas y «Revisar sin importar». El prompt trae los temas en seguimiento con su última fecha para buscar lo posterior y dice qué hacer si la IA no logra abrir los sitios; instrucciones guardadas aparte (`kind`, migración `AddBriefKind`). Compila (API, pruebas y `tsc`); `NewsSourcesTests` 63/63 y los Vitest de importación pasaron. Por verificar: la prueba HTTP nueva de `AgoraApiTests` (escrita, sin ejecutar), ESLint y Prettier.
- **Agentes de IA (MCP)** (2026-12-14, `feat/agora-agents`): `/mcp/agora` con 46 herramientas (14 `read`, 28 `write`, 4 `delete`; `Heavy` solo las dos importaciones), envolturas de los mismos manejadores de la web y con el permiso exacto de cada ruta; sin endpoints anónimos ni `seen` (detalle en `MODULE.md`). Compila toda la solución (0 advertencias); unitarias de Ágora 163/163 (9 nuevas), arquitectura 9/9, `dotnet format` limpio y `AgoraAgentsTests` 15/15 con PostgreSQL, junto con `AgoraApiTests` y `AgentsMcpTests`. Por verificar: con un cliente MCP real; `AgentsMcpTests.Discovery_documents…` (de Huella) afirma que `mcp/agora` no existe y falla ahora que existe (una línea, fuera de este módulo).

## Última validación completa
2026-11-28, antes del rediseño: pruebas unitarias, HTTP con PostgreSQL, arquitectura, Vitest, `tsc`, `check-design` y fronteras en verde. Lo posterior se verificó compilando y con pruebas a mano en Chrome y Firefox.

## Por verificar
- Las pruebas del módulo (unitarias, HTTP y Vitest) pasaron el 2026-11-29. El 2026-12-06 pasaron las HTTP con PostgreSQL de Ágora (13/13: temas y series, datos clave, reasignar archivadas) y los Vitest del editor enriquecido y del aviso de cambios sin guardar (14/14); sin ESLint, Prettier ni guardas.
- Panel editorial y flujo completo en el navegador (escribir, guardar un video, publicar, verificar con otra persona); guardar y quitar con sesión.
- Editor de texto enriquecido en Chrome, Firefox y Safari: pegar desde Word y Google Docs, deshacer y rehacer, enlace (Ctrl+K), teléfono. Sin ver aún el rediseño visual en el navegador.
- TikTok en teléfono, un iPhone real, claro/oscuro, 320 px, texto «Muy grande» y teclado.
- Al 2026-11-28: ESLint con 1 error (`tabIndex` en `lib/MarkdownView.tsx`) y 27 archivos sin Prettier.

## Limitaciones conocidas
- Seguir un tema se guarda, pero desde el rediseño no cambia ninguna pantalla.
- En Firefox simulando un iPhone, Vimeo no carga; en escritorio y con identidad de Android sí.
- Se comparte `/api/agora/share/{slug}`; sin tarjeta PNG, metadatos en `/agora/p` ni caché pública.

## Decisiones del propietario pendientes
- Texto de la política de correcciones (condición de lanzamiento).
- Número de revisores (¿por tema?, ¿editable en administración?), si se paga la revisión, edad mínima y apelación.
- ¿Los editores ven contadores de reacciones? ¿Cómo se envía el resumen semanal (F2)?
- Agentes de IA: ¿se expone la lectura pública de piezas (hoy un agente solo de revisión no ve el cuerpo) y `agora_verify_article`, que sella a nombre de la persona?
