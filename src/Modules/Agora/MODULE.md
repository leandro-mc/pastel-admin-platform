# Ágora — backend

Código `agora` · esquema `agora` · API `/api/agora` · proyecto `Pastel.Modules.Agora`. Producto: `docs/modules/AGORA.md`. Frontend: `web/src/modules/agora/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | `Public`, `Share`, `Interaction`, `Editorial`, `Review`; rutas en `AgoraEndpoints.cs`, límites en `AgoraRateLimits.cs` |
| `Domain/` | Entidades y reglas: `Seal` (`SealCalculator`, `VerificationPolicy`), `ArticleRules` (huella del contenido, tiempo de lectura, slugs), `MarkdownSanitizer`, `VideoLink` (+ `YouTubeVideoId`) |
| `Common/` | DTO, proyección de piezas, opciones, enums como texto camelCase (`Wire`), escape de búsquedas (`LikePattern`) |
| `Persistence/` | `AgoraDbContext` y migraciones |

Tablas: `articles` (con `article_tags`, `article_contributors`, `article_facts`, `sources`, `video_embeds`, `corrections`, `verifications`), `categories`, `series`, `tags`, `news_links`, `research_briefs` (instrucciones guardadas para la IA de investigación, compartidas) y, por persona, `saved_articles`, `followed_categories`, `reactions`, `error_reports`.

## Permisos y aislamiento
`agora.access` (panel), `agora.content.manage` (autor), `agora.content.review` (revisor), `agora.content.import` (importar investigaciones y noticias, administración), `agora.content.delete` (eliminar piezas para siempre, administración; **no** viene con gestionar) y `agora.saved.manage` (persona registrada). Roles sugeridos: `Ágora — Autor`, `Ágora — Revisor` y `Ágora — Administración` (gestionar, importar y eliminar piezas); se crean si no existen y no se sobrescriben, así que un rol ya creado recibe `agora.content.delete` en «Accesos». Owner/Superuser tiene todos; `Administrator` no recibe permisos de apps por serlo, así que importar o eliminar se le da asignándole ese rol en «Accesos». Toda cuenta tiene `agora.saved.manage` (`EveryAccountPermissions`); los otros se asignan en «Accesos» (`docs/SECURITY.md`). Lo personal siempre es de la persona de la sesión.

## Endpoints (`/api/agora`)
**Públicos** (anónimos con `AllowAnonymousExplicit`, solo publicadas, 120 por minuto e IP):

| Ruta | Para qué |
|---|---|
| `GET /home` | Lo fijo del inicio: hasta 5 elegidas, series, categorías y 5 noticias (el flujo va por `/feed`) |
| `GET /feed` | Flujo por tandas (mismos filtros que `/articles`, `limit` 10, máx. 30) con **cursor** opaco (`nextCursor`): por fecha e id (o número de serie), keyset sin `OFFSET`; `totalCount` solo en la primera tanda. Con `order=mixed`, `seed` y sin filtros, el inicio mezclado (`FeedRanking`; `topics`: temas seguidos sin sesión): ordena en memoria solo los datos de orden de las 2000 más recientes y el cursor guarda semilla, instante y posición. Cursor inválido: 400 `agora.feed.invalid` |
| `GET /taxonomy` · `GET /news` | Temas, series y etiquetas · actualidad (destacadas primero, `topic`). Temas y series (también en `/home`) solo si tienen al menos una pieza publicada |
| `GET /articles` · `/articles/{slug}` | Listado (`category`, `series`, `tag`, `q`; paginado) · pieza con fuentes, video, correcciones y sello (borrador o archivada: 404) |
| `GET /share/{slug}` · `/share/{slug}/card.png` | HTML con `og:*` que lleva a la pieza · tarjeta aún no disponible (404) |

**Persona registrada** (`agora.saved.manage`, 60 por minuto e IP, idempotentes):

| Ruta | Para qué |
|---|---|
| `GET /me/saved` · `/me/saved/slugs` · `/me/followed` | Guardadas, sus slugs (marcan las tarjetas) y temas seguidos |
| `PUT/DELETE /articles/{slug}/saved` · `/categories/{slug}/follow` | Guardar y seguir |
| `PUT /articles/{slug}/seen` | Pieza leída por la persona (`article_views`): solo ordena su inicio; idempotente; borra sus lecturas de más de 90 días |
| `GET /articles/{slug}/viewer` | Estado de la persona ante la pieza |
| `PUT/DELETE /articles/{slug}/reactions/{kind}` | `helped` o `moreSources` |
| `POST /articles/{slug}/error-reports` | Aviso de 10 a 500 caracteres; máximo 3 pendientes por pieza |

**Panel** (`/editorial`, `agora.content.manage`):

| Ruta | Para qué |
|---|---|
| `GET/POST /articles` · `GET/PUT /articles/{id}` | Piezas; editar exige `version` (concurrencia `xmin`) |
| `PUT /articles/{id}/placement` | Tema y serie de una pieza **archivada** (lo único que de ella se cambia; exige `version`; otro estado: 409 `invalid_state`). No sube la versión sustantiva |
| `POST /articles/{id}/publish\|unpublish\|archive\|corrections` | Estado y correcciones visibles |
| `DELETE /articles/{id}` (**`agora.content.delete`**, no gestionar) | Elimina para siempre una pieza que **no está publicada** (borrador o archivada): 204. Publicada: 409 `agora.article.delete_published` (se despublica o archiva antes); inexistente o ya eliminada: 404. Ver «Eliminar piezas» |
| `POST /import` (`agora.content.import`) | Importa hasta 30 investigaciones completas (`items`, cada una leída por separado; `dryRun` revisa y deshace; `publish` las publica). Ver «Importación» |
| `GET/POST /research-briefs` · `PUT/DELETE /research-briefs/{id}` (`agora.content.import`) | Instrucciones guardadas para el prompt de la IA, de investigaciones o de noticias (`kind` `research` por defecto o `news`; `?kind=` filtra; el tipo no cambia al editar; nombre único por tipo sin distinguir mayúsculas, hasta 200 por tipo; en noticias el tema es opcional, la cantidad llega a 30 y no hay `delivered`). `DELETE` audita `agora.research_brief.deleted` |
| `POST /news/import` (`agora.content.import` + `agora.content.manage`) · `GET /news/import/catalog` (`agora.content.import`) | Importa hasta 30 noticias de actualidad solo de fuentes oficiales o prensa autorizada (`dryRun` revisa sin guardar) y entrega fecha de hoy en Costa Rica, fuentes aceptadas (`officialHosts`, `pressHosts`) y temas en seguimiento para el prompt. Ver «Importación de noticias» |
| `GET /import/catalog` (`agora.content.import`) | Temas y series que ya existen (nombre, descripción, tema principal, piezas y número que sigue) para agregarlos al prompt |
| `GET/PUT /daily-picks` | «Hoy en 5 minutos»: reemplaza el conjunto ordenado |
| `GET /taxonomy` · `POST/PUT/DELETE /categories`, `/series` | Lista todos, con `articleCount` (piezas de cualquier estado) y `publishedCount`. El `slug` sale del nombre al crear y no cambia. `DELETE` (204) solo si no tiene ninguna pieza, de cualquier estado; si no, 409 |
| `POST /news` · `PUT/DELETE /news/{id}` | Actualidad enlazada |
| `GET /error-reports` · `POST /error-reports/{id}/resolve` | Bandeja de errores señalados |

**Revisión** (`/editorial`, `agora.content.review`): `GET /review` (cola sin lo propio ni lo ya verificado), `GET /review/verifications`, `POST /articles/{id}/verify` (alcance obligatorio), `POST /verifications/{id}/withdraw` (nota obligatoria).

## Reglas que no se rompen
- **Sello:** verificaciones vigentes de `Agora:Verification:RequiredReviewers` personas distintas (variable `Agora__Verification__RequiredReviewers`; 1 por defecto, entre 1 y 10) para la `SubstantiveVersion` actual.
- **Contenido sustantivo** (sube la versión): titular, resumen, tipo, «se sabe / no se sabe / por qué importa», cuerpo, fuentes y datos clave. No cuentan etiquetas, categoría, serie ni video. Los datos clave solo entran en la huella si existen, así que las piezas anteriores conservan su sello.
- **Datos clave** (`article_facts`, `Facts` en la entrada y en la tarjeta): hasta 4 pares rótulo (1–40) y texto (1–140); las filas en blanco se ignoran y los errores salen como `facts`, `facts[i].label` y `facts[i].text`.
- **Importación** (`ArticleImportEndpoint`): por defecto todo entra como **borrador**; con `publish` (exige además `agora.content.manage`: 403 `agora.import.publish_forbidden` si falta) salen **publicadas** solo las que cumplen lo mismo que publicar (2 fuentes y cuerpo) y las demás quedan en borrador con un aviso; todo en una transacción; `ParseContent` valida igual que crear una pieza. El tema (`topic`) y la serie (`series`) se buscan por nombre (el `slug`, sin tildes ni mayúsculas) y, si no existen, se crean antes (con `topicDescription` y `seriesDescription` opcionales); sin `seriesOrder` toma el siguiente de la serie. `publishedAt` (`AAAA-MM-DDThh:mm:ss` con `Z` o `±hh:mm`; sin desfase, hora de Costa Rica) se guarda en `PublishedAt` del borrador y **publicar la conserva** (`??=`); si falta, es inválida, futura o anterior al año 2000 se descarta con una nota y la pieza toma la hora al publicarla (`ImportPublishDate`). Un elemento inválido o con titular ya existente (`duplicate`) se informa y se omite sin frenar al resto. Quien importa queda como autor y colaborador (no verifica). Acepta «hechos», «oficial»… como alias de los códigos.
- **Importación de noticias** (`NewsImportEndpoint`): `NewsSources` (regla del servidor) clasifica el enlace como **oficial** o **prensa** y rechaza el resto. Ambos: solo `https` sin usuario, puerto ni IP. Oficial: el dominio **termina** en `.go.cr`, `.ac.cr`, o es uno de `OfficialHosts` o de `Agora:News:ExtraOfficialHosts` (variable `Agora__News__ExtraOfficialHosts__0`), o un subdominio suyo. Prensa: uno de `PressHosts` (lista cerrada) o de `Agora:News:ExtraPressHosts` (`Agora__News__ExtraPressHosts__0`), o un subdominio. Lo oficial tiene prioridad. Comparar el final con el punto evita `bccr.fi.cr.otro.com` y un `elpais.com` homónimo. El resultado de cada noticia trae `sourceKind` (`official` o `press`) y `host`. Las noticias no tienen borrador, así que exige además `agora.content.manage` (403 `agora.news_import.manage_required`). Cada elemento pasa los campos de una noticia manual (`NewsEditorialEndpoints.ParseFields`), el tema es obligatorio, la fecha `AAAA-MM-DD` no puede ser futura (hora de Costa Rica) ni de más de 365 días (más de 30 solo avisa), y el enlace se limpia (`utm_*`, `fbclid`, fragmento). Se omite (`duplicate`) la noticia con el titular o el enlace (sin `www.` ni barra final) de una ya registrada o de otra del mismo lote; el tema se reutiliza por `slug` con su ortografía. Un elemento inválido no frena al resto; con `dryRun` no guarda.
- **Separación de funciones:** quien está en `article_contributors` no verifica esa pieza; solo se verifican publicadas y una vez por versión.
- Publicar exige dos fuentes, cuerpo, tipo y resumen. Despublicar o archivar saca la pieza de «Hoy en 5 minutos».
- **Eliminar piezas** (`ArticleEditorialEndpoints.DeleteAsync`): archivar retira de lo público y se revierte; eliminar es definitivo. Solo borrador o archivada: la condición de estado va dentro del mismo `DELETE` (`ExecuteDelete`), así que una publicación concurrente no la pierde (409). Todo lo que cuelga de la pieza cae por cascada de la base (`ON DELETE CASCADE`, dentro del esquema `agora`, sin migración): fuentes, datos clave, etiquetas enlazadas, video, correcciones, verificaciones, colaboradores, guardados, lecturas, reacciones y avisos de error; no deja huérfanos ni toca otras piezas. Se conservan temas, series y etiquetas (eliminar una pieza libera su tema o serie). El permiso es solo `agora.content.delete` y no hay «autoría propia»: el panel es de equipo (quien gestiona ya ve y archiva todas), así que quien puede eliminar elimina cualquiera que no esté publicada. Auditoría `agora.article.deleted` con título, estado y cuántas fuentes, correcciones, verificaciones, guardados, reacciones y avisos tenía (nunca el cuerpo).
- **Temas y series:** lo público (`ArticleProjection.CategoriesAsync/SeriesAsync`) solo los muestra con al menos una pieza publicada; vacíos o con solo borradores o archivadas se ocultan. Solo se eliminan sin piezas de ningún estado: una archivada mantiene en uso su tema y su serie hasta que se reasigne con `placement`, se elimine la pieza (`DELETE /articles/{id}`) o vuelva a borrador y se edite. Al eliminar un tema, quien lo seguía deja de seguirlo (cascada).
- El cuerpo se **guarda sanitizado** (sin HTML, scripts ni imágenes remotas; enlaces `http`, `https`, `mailto` o ancla).
- Del video solo se guardan proveedor (YouTube, Vimeo, TikTok) e identificador validado.
- **Inicio mezclado** (`FeedRanking`, puro y determinista por semilla e instante): grupos nuevo (72 h) · anterior · ya leído, guardado o marcado (30 días); dentro, sorteo ponderado por antigüedad (vida media 14 días) y temas seguidos (×2); luego variedad de tema y serie. Nada de lo que hacen otras personas. `article_views` es privada: no se expone ni se cuenta.
- Sin claves foráneas hacia otros esquemas. Auditoría: `agora.article.{published,unpublished,archived,corrected,imported,deleted}` (importar con `publish` registra también `published`), `agora.news.imported`, `agora.daily_picks.updated`, `agora.verification.{verified,withdrawn}`, `agora.{category,series,research_brief}.deleted`.

## Códigos de error (`Errors.cs` y validación)
| Estado | Códigos |
|---|---|
| 400 | `agora.{article,news,taxonomy,correction,verification,error_report,reaction,import,news_import,research_brief,feed}.invalid`, `agora.article.not_ready` |
| 401 / 403 | `agora.session.required` / `agora.verification.self`, `agora.import.publish_forbidden`, `agora.news_import.manage_required` |
| 404 | `agora.{resource,article,category,series,news,error_report,verification,research_brief}.not_found`, `agora.share_card.unavailable` |
| 409 | `agora.article.{invalid_state,concurrency,delete_published}`, `agora.{category,series}.in_use`, `agora.verification.{not_published,duplicate,already_withdrawn}`, `agora.daily_pick.{limit,not_published}`, `agora.taxonomy.name_taken`, `agora.research_brief.{name_taken,limit}`, `agora.error_report.{limit,already_closed}` |

## Agentes de IA (MCP, `/mcp/agora`)
Servidor MCP por aplicación (`Pastel.Agents`; flujo OAuth y reglas comunes en `docs/ARCHITECTURE.md`). `Agents/AgoraAgent.cs` define el módulo (`AgoraAgent.Definition`: acceso `agora.access`, texto `Instructions` con las reglas de la app) y `Agents/AgoraTools.cs` las **47 herramientas**, envolturas delgadas: llaman a **los mismos manejadores** de los endpoints (`internal static` en `Features/`), así que validan y responden igual que la web; `AgoraAgentResults` traduce su `IResult` a la respuesta del agente (mismo `code`, `message` y `fields`, sin ejecutarlo). La persona sale de la cuenta que autorizó (`sub`); ninguna herramienta recibe un `userId`. Cada herramienta pide **exactamente** el permiso de su endpoint, y el nivel que la persona concedió solo se acota con lo que su cuenta tiene hoy (se revalida en cada llamada).

| Nivel | Permisos que lo habilitan | Herramientas |
|---|---|---|
| `read` | `saved.manage`, `content.manage`, `content.review`, `content.import` | 14 (4 · 5 · 2 · 3) |
| `write` | los mismos cuatro y `content.delete` (quien elimina también puede conceder «escribir», que no le sirve de nada sin otro permiso) | 28 (7 · 15 · 2 · 4) |
| `delete` | `content.manage`, `content.import`, `content.delete` | 5 (3 · 1 · 1); nunca viene marcado de antemano |

Las herramientas de lo personal y de revisión no entran en `delete`: guardar, seguir, reaccionar y retirar se deshacen.
- **Persona** (`saved.manage`): `agora_list_saved`, `_list_saved_slugs`, `_list_followed`, `_get_article_viewer` · `agora_save_article`, `_unsave_article`, `_follow_category`, `_unfollow_category`, `_react_article`, `_remove_reaction`, `_report_article_error`. Siempre las de la cuenta de la sesión.
- **Panel** (`content.manage`): `agora_list_articles`, `_get_article`, `_get_daily_picks`, `_get_taxonomy`, `_list_error_reports` · `_create_article`, `_update_article` (exige `version`), `_place_archived_article`, `_publish_article`, `_unpublish_article`, `_archive_article`, `_add_correction` (pública y permanente), `_set_daily_picks`, `_create_category`, `_update_category`, `_create_series`, `_update_series`, `_create_news`, `_update_news`, `_resolve_error_report` · `delete`: `_delete_category`, `_delete_series`, `_delete_news`.
- **Eliminar piezas** (`content.delete`, aparte de gestionar): `agora_delete_article` (`delete`; mismo manejador y reglas que el `DELETE` web: solo borrador o archivada). Quien solo gestiona recibe `agents.permission.missing` aunque la persona haya concedido «eliminar».
- **Revisión** (`content.review`): `agora_get_review_queue`, `_list_verifications` · `_verify_article` (sella a nombre de la persona: solo si lo pidió; la regla de separación de funciones sigue en el servidor), `_withdraw_verification`.
- **Importar** (`content.import`): `agora_get_import_catalog`, `_get_news_import_catalog`, `_list_research_briefs` · `_create_research_brief`, `_update_research_brief`, `_import_articles` y `_import_news` (**`Heavy`**: 10 por minuto; `dryRun` primero; las noticias exigen además `content.manage`) · `delete`: `_delete_research_brief`.
- **Asistente integrado** (marcas en `AgoraTools`, guía en `AgoraAgent.Definition.AssistantGuide`): `HighImpact` (pide confirmación; en las importaciones también con `dryRun`) en `publish_article`, `add_correction`, `set_daily_picks`, `create_news`, `verify_article`, `import_articles` e `import_news`; oculta `list_saved_slugs` (sin paginar; la cubre `list_saved`); sin `UndoTool` (no hay `undoId`). `agora_delete_article` es de nivel `delete`: el asistente siempre pide confirmación y no ofrece «deshacer» (no se puede recuperar); su guía dice cuándo archivar (retirar, reversible) y cuándo eliminar (solo si la persona lo pidió).

**No se exponen** (y por qué): los 8 endpoints anónimos (`/home`, `/taxonomy`, `/articles`, `/articles/{slug}`, `/feed`, `/news`, `/share/{slug}` y su tarjeta) porque no hay cuenta a la que atribuirlos; como consecuencia, un agente solo con revisión o solo con lo personal no lee el cuerpo publicado ni descubre slugs fuera de lo que ya tiene. `PUT /articles/{slug}/seen` porque es la señal de lectura de la persona y un agente deformaría su inicio. No hay cuentas, sesiones ni accesos en Ágora, ni secretos, ni subida de archivos. Las importaciones **no descargan ningún enlace**: el servidor solo comprueba el dominio de la lista (`NewsSources`), así que no abren SSRF. Una herramienta nueva necesita `[McpServerTool]` + `[AgoraTool(nivel, Permission = …)]` (el arranque falla si falta) y su prueba en `AgoraAgentsTests`.

## Pendiente (requiere zona compartida o trabajo aparte)
Tarjeta PNG (`IShareCardRenderer`, hoy `UnavailableShareCardRenderer`; `Pastel.Documents` ya existe) · metadatos en `/agora/p/{slug}` vía nginx (hoy se comparte `/api/agora/share/{slug}`) · caché pública (la plataforma fuerza `no-store`).
