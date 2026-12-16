# Huella — backend

Código `huella` · esquema `huella` · API `/api/huella` · proyecto `Pastel.Modules.Huella`. Producto: `docs/modules/HUELLA.md`. Frontend: `web/src/modules/huella/MODULE.md`.

## Mapa
| Carpeta | Qué hay |
|---|---|
| `Features/` | Un caso por carpeta (`Bank`, `MyProfile`, `Studio`, `Letters`, `Emails`, `AiTasks`, `AiSettings`, `PublicContent`, `Publication`, `PublicProfile`, `StudioBackup`); rutas en `HuellaEndpoints.cs` |
| `Cv/` | CV: `CvModel` (documento, formatos, límites), `CvAiCompose` (prompt y lectura), `CvGuardian` (verdad y texto ATS), `CvComposer` (ajuste a página), `CvFreeEdit`, `CvPairSync`/`TextPairSync` (pareja es/en del CV y de carta/correo), `CvRenderer` (`Templates/*.typ`), `CvDocx`; carta (`Letter*`) y correo (`EmailAi`) |
| `Ai/` | Proveedores, ejecución y cifrado (`AiKeyProtector`) |
| `Domain/`, `Persistence/` | Entidades, reglas de entrada, `HuellaDbContext`, `OwnerProfiles`, migraciones |

Entidades: `Profile`, `ProfileLink`, `PrivateNote`, el banco (`Experience`, `Project`, `Skill`, `Competency`, `Education`, `Certification`, `LanguageSkill`, `Achievement` + `AchievementSkill`), `JobOffer`, `CvVersion`, `CoverLetter`, `ApplicationEmail`, `PublishedSnapshot`, `AiCredential`.

## Permisos y aislamiento
`huella.access` y `huella.profile.manage`, solo para el rol de sistema `Owner/Superuser` (`OwnerAccountOnly`). Todo acceso privado pasa por el perfil de la sesión (`ProfileId`); un id de otro perfil responde **404**, nunca 403.

## Endpoints (`/api/huella`)
| Ruta | Para qué |
|---|---|
| `GET/PUT /profile` | Datos y enlaces (máx. 8, solo `https`, icono de `LinkIcons.Keys`); contacto y ubicación ocultos por defecto |
| `GET /profile/content` · `PUT …/{section}` | Contenido público (`es` editable, `en` sincronizado; estado `empty`/`ready`/`stale`) |
| `GET /bank` · `PUT /bank/{sección}` · `PUT /bank/{experiences\|projects}/{id}/achievements` | Banco; cada `PUT` reemplaza la sección completa |
| `POST /bank/{kind}/{id}/derive` · `ai-package` · `ai-run` · `ai-result` | Logros por reglas o por IA |
| `GET /bank/export` · `POST /bank/import` | Respaldo JSON del banco: importar reemplaza todo en una transacción (todo o nada), con las mismas validaciones; no toca ids de otro perfil; sin claves, enlace, ofertas ni documentos; ≤ 1 MB |
| `GET /studio/backup/export` · `POST /studio/backup/import[?dryRun=true]` | Respaldo JSON **aparte** de ofertas (con estado y seguimiento), CV, cartas, correos y contenido del perfil público (es/en). Importar **fusiona**: agrega lo nuevo, actualiza lo que está en ambos (mismo id; gana el archivo) y conserva lo que el archivo no trae; todo o nada en una transacción; `dryRun` simula y deshace |
| `/studio/offers` · `PUT …/{id}/tracking` | Ofertas (máx. 5000; el texto es dato no confiable), evidencia, filtros duros y seguimiento |
| `/studio/versions` (máx. 5000; se guarda el contenido en JSON y el PDF o DOCX se genera al pedirlo) · `PUT …/{id}/name` · `line` · `public` · `sent` · `GET …/pdf` · `docx` | Versiones de CV |
| `PUT …/{id}/document` | Edición libre: reemplaza el documento, sin guardián ni topes de página (solo limpieza y topes técnicos) |
| `POST …/{id}/section/ai-package` · `ai-run` · `ai-result` | Redactar una sección contra la oferta o enfoque; **no guarda** |
| `GET …/{id}/review?fields=headline,summary,bullets,skills` · `PATCH …/{id}` · `POST …/{id}/regenerate/ai-run` | Para agentes: vista compacta con lint; edición parcial (titular, perfil, viñeta por id `experience.0.1` o quitarla, habilidades) con guardián, todo o nada; regenerar solo `headline`, `summary` o `bullet` (con `instructions`), o `language` (traduce lo que quedó en otro idioma), y guardar. Las tres responden la vista compacta |
| `GET /studio/offers/{id}/versions` | Versiones de una oferta con su cantidad de avisos de lint |
| `POST …/{id}/sync/ai-run` (en `/studio/versions`, `/studio/letters` y `/studio/emails`) | Poner al día el documento emparejado (español/inglés) |
| `/studio/letters` · `/studio/emails` (`content`, `name`, `sent`, borrar; cartas además `pdf`, `docx`) | Cartas y correos (máx. 5000 cada uno); también `review`, `PATCH` (párrafos `p0`…, asunto, saludo, despedida; destinatario en cartas y `to` en correos) y `regenerate/ai-run` de un párrafo, por el mismo guardado validado |
| `POST /tasks/{cv\|letter\|email\|profile\|profile-translate}/ai-package` · `ai-run` · `ai-result` | `AiTaskHandler`: prompt externo, proveedor configurado o importar respuesta. `instructions` (cv, carta, correo; ≤ 500) va al final del prompt como preferencia de estilo; `recipientName`/`recipientRole` (carta) cambian destinatario y saludo. El resultado de un CV trae `lint` por versión |
| `/ai/settings…` | Proveedor, modelo y clave (solo escritura) |
| `/publication…` | Estado, vista previa, publicar, retirar, regenerar enlace |
| `GET /public/profile` · `/public/cv` | **Anónimas**; token en la cabecera `X-Huella-Token` |

Toda ruta que llama al proveedor termina en `ai-run` (nginx le da 150 s). Enviar un CV, carta o correo pasa su oferta «sin postular» a «postulada» con seguimiento a 7 días (`OfferTracking`).

## Reglas que no se rompen
**Enlace público**
- Token de 32 bytes (Base64URL). En BD solo SHA-256 y el valor cifrado con AES-GCM; nunca en claro en BD, rutas, logs ni auditoría. Regenerar invalida el anterior.
- 404 uniforme (`huella.public.not_found`) con `noindex` y `Referrer-Policy: no-referrer`; límite de 30/min por IP.
- La publicación es una instantánea congelada (se conservan 5), armada por lista blanca (`PublicProfileBuilder`) desde `ProfileContent`, en ambos idiomas.

**Respaldo de ofertas y documentos** (`StudioBackupHandler`, reglas puras en `StudioBackupRules`)
- Fusiona por id: un id propio se actualiza, uno libre se crea con ese id, uno de otro perfil o repetido recibe un id nuevo (nunca se pisa una fila ajena). Lo que el archivo no trae permanece.
- Cada documento (CV, carta, correo, reporte, pareja pendiente) se limpia como texto plano y con topes técnicos (`TryCleanJson`) y se lee con su modelo (`CvDocument`, `LetterDoc`, `EmailDoc`); el análisis de la oferta, las páginas y las líneas se recalculan. El estado, los envíos y las fechas son los del archivo.
- Un documento queda ligado a su oferta por id (la del archivo o una que ya existía); si no está en ninguna parte, queda suelto. Un CV solo se publica desde el archivo si no hay otro público. Los topes (5000 por tipo) cuentan lo que quedaría tras fusionar.
- El contenido público (es/en) se valida sección por sección como si se editara; la que no pasa se omite y se informa. No lleva banco, claves, enlace ni publicaciones.

**IA**
- La IA solo devuelve JSON; nunca Typst. El prompt externo es idéntico al del proveedor configurado.
- No recibe nombre, correo, teléfono ni enlaces (los pone el servidor); lo marcado «nunca» o de otro uso va como `doNotUse`.
- Clave cifrada, nunca devuelta ni registrada; el cuerpo de error del proveedor no se reenvía.

**Verdad (CV, carta, correo, sección)**
- Empresa, fechas, ubicación y contacto salen del banco. Cifras solo de la experiencia o proyecto citado (en carta y correo, del banco o la oferta); habilidades visibles del banco; competencias del catálogo por id; sin frases prohibidas (desde inicio de palabra; siglas de hasta 5 letras, palabra completa) ni conteos de commits.
- Trazabilidad (`CvSupport`): temas que una oferta empuja a inventar (redes, servidores, respaldos, seguridad, nube, tickets, SLA, incidencias…; por tema en ambos idiomas) solo si los hechos citados los nombran (todo el banco para titular y perfil); el titular no afirma cargos ni niveles ausentes del banco. Lo que no se apoya se descarta, se rechaza al editar y sale en el lint.
- Idioma (`CvTranslate`): el modelo copia el banco (español) en versiones en inglés; antes de ajustar la página se traduce en una llamada corta lo que quedó en otro idioma (titular, perfil, cargos, proyectos, viñetas, habilidades), y cada línea conserva cifras y pasa guardián y trazabilidad o queda el original. Una experiencia omitida o sin viñetas válidas se arma con los logros del banco.
- Cartas y correos (`TextFacts`): el prompt nombra solo la empresa de la oferta; un párrafo que nombra la empresa de otra oferta guardada (nombre, sin sufijo legal o sigla) o una formación que la educación y las certificaciones del banco no tienen se regenera una vez al generar (o se quita si quedan los párrafos mínimos) y sale en el lint.
- Lint (`CvLint`): oraciones cortadas, vacíos, topes, frases prohibidas (con variantes: «administración de sistemas y redes» cubre «…Sistemas, Redes»), sin respaldo, texto en otro idioma y experiencias del banco omitidas habiendo lugar. El perfil largo se recorta en la última oración completa; las oraciones del perfil que no pasan se quitan y, si no queda ninguna, la versión se rechaza.
- La asistencia de IA y sus herramientas (Claude Code, Copilot) solo se destacan si la oferta o el enfoque mencionan IA (`CvPolish.MentionsAi`).
- La edición libre es la excepción: la persona decide. La edición por línea, la carta y los párrafos del correo sí pasan por el guardián.

**CV**
- El cargo vigente siempre aparece; solo se unen experiencias de la misma organización y continuas (≤ 3 meses).
- `CvLayout.Fit` ajusta a la página sin volver a llamar a la IA; la fuente no se reduce.
- Formatos `standard`, `competencies` (sin proyectos ni habilidades) y `combined` (un apartado «Habilidades»: competencias personales como primera categoría, `CvSkillGroup.Soft`, y luego las técnicas; sin proyectos). Los topes están en `CvLimits.For`; sin proyectos, sus líneas pasan a la experiencia. El prompt adapta titular, perfil y términos ATS al formato.
- Leer documentos guardados con `CvDocument.FromJson` (funde los combinados antiguos). PDF, Word y texto ATS imprimen toda sección con contenido en el mismo orden.
- Pareja es/en (`PairId`, `PairPendingJson`) en CV (los tres formatos), carta y correo: se emparejan los dos idiomas redactados juntos; al guardar o rehacer uno se anotan en el otro las secciones cambiadas. La sincronización solo pide esas secciones, exige la misma estructura y ninguna cifra nueva, y lo rechazado queda pendiente. Carta: además cabe en una página. Fecha y correo del destinatario se copian sin IA.

**Carta y correo**
- La carta cabe siempre en **una página** (`LetterLayout`): lo que no cabe se omite o se rechaza. PDF, Word y texto comparten `LetterFormat`.
- Correo: corto (2 a 4 párrafos), siempre menciona el CV adjunto; el destinatario es una dirección simple, sin caracteres que inyecten campos en un `mailto:`.

Auditoría: `huella.profile.published`, `huella.profile.unpublished`, `huella.link.regenerated`, `huella.bank.exported`, `huella.studio.exported`, `huella.studio.imported`.

## Agentes de IA (MCP)
- `Agents/HuellaAgent.cs` declara el servidor `/mcp/huella` y sus niveles (leer = `huella.access`; crear y editar y eliminar = `huella.profile.manage`); `Agents/HuellaTools.cs` son 66 herramientas `huella_*` que envuelven los mismos manejadores y validaciones que la web, incluido el guardián de veracidad de CV, cartas y correos y el aislamiento por perfil (el perfil sale de la cuenta que autorizó, nunca de un argumento; un id ajeno es 404). Reglas de acceso, tokens y límites: `docs/SECURITY.md`.
- Nivel por herramienta (`[HuellaTool(AgentScope.X)]`): **leer** (22) consultas, paquetes y resultados de IA manual, respaldo y descargas; **crear y editar** (38) guardar perfil, banco y ofertas, generar, revisar, retocar y regenerar CV, cartas y correos, publicar y despublicar, y `huella_get_ai_settings` (como en la web, requiere `profile.manage`); **eliminar** (6) `delete_offer`, `delete_cv_version`, `delete_text`, `import_backup` (reemplaza todo), `import_studio_backup` (fusiona y actualiza) y `regenerate_public_link`.
- «Pesadas» (gastan la IA del propietario; 10/min por concesión): `ai_run`, `achievements_ai_run`, `cv_section_ai_run`, `regenerate_cv_part`, `regenerate_text` y las dos `sync_*_pair`.
- **Asistente integrado** (`AgentToolAttribute`): `HighImpact` (piden confirmación sin ser «eliminar») `publish` y las siete «pesadas» (gastan la IA de la persona); `AssistantHidden` (siguen en MCP) `download_cv`, `download_letter`, `export_backup`, `export_studio_backup` y los paquetes de prompt con su importación (`ai_package`, `ai_result`, `cv_section_package`, `cv_section_result`: un paquete de CV mide ≈ 15 000 caracteres con un banco mínimo y el asistente recorta a 24 000); sin `UndoTool`. `AssistantGuide` en `HuellaAgent.cs` (≤ 1 500 caracteres). Prueba: `HuellaAssistantDefinitionTests`.
- No se exponen: guardar o borrar claves de IA, listar modelos y la edición libre del CV (`PUT …/document`). Una herramienta nueva lleva `[McpServerTool]` y `[HuellaTool]`; sin la segunda la API no arranca y la prueba de arquitectura falla.

## Códigos de error (`Errors.cs`)
| Estado | Códigos |
|---|---|
| 400 | `huella.input.invalid` (`errors` por campo) · `huella.publication.empty` · `huella.{cv,letter,email,profile}.empty_bank` · `huella.cv.no_achievements` · `huella.cv.line_rejected` · `huella.cv.section_not_generated` · `huella.cv.pair_nothing_pending` · `huella.bank.backup_not_recognized` / `backup_too_new` / `backup_invalid` · `huella.studio.backup_not_recognized` / `backup_too_new` / `backup_invalid` · `huella.ai.invalid_json` · `huella.ai.provider_invalid_json` · `huella.ai.key_rejected` / `key_or_model_rejected` / `model_not_found` / `request_rejected` |
| 401 | `huella.session.required` |
| 404 | `huella.resource.not_found` (incluye recursos de otro perfil) · `huella.public.not_found` · `huella.cv.not_public` · `huella.cv.pair_missing` |
| 409 | `huella.ai.not_configured` · `huella.ai.key_unreadable` |
| 429 | `huella.ai.quota` |
| 503 | `huella.cv.renderer_unavailable` (sin Typst; quedan Word y texto ATS) · `huella.ai.unreachable` / `timeout` / `bad_response` / `empty_response` |
