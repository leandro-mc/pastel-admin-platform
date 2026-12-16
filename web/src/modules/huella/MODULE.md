# Huella — frontend

Código `huella` · ruta `/huella` · acceso `huella.access` (solo Owner/Superuser). Backend: `src/Modules/Huella/MODULE.md`. Producto: `docs/modules/HUELLA.md`.

## Mapa
`manifest.ts` · `strings.ts` (todos los textos; perfil público en `lib/publicText.ts`, en/es) · `api/schemas.ts` (zod) · `api/hooks.ts` (TanStack Query, `huellaKeys`) · `pages/` · `components/` · `lib/` (lógica pura). Pruebas: `web/tests/components/huella*`.

## Rutas
| Ruta | Pantalla |
|---|---|
| `/huella/banco` (entrada) | Banco de información |
| `/huella/cv` | Ofertas · Generar · Documentos; el lugar vive en `?oferta=&vista=&doc=&tipo=cv\|carta\|correo` (`lib/studioState.ts`) |
| `/huella/historial` | Estado y seguimiento por oferta |
| `/huella/perfil` | Contenido público, datos, publicar y enlace |
| `/huella/ia` · `respaldo` · `apariencia` | Proveedor de IA · exportar/importar · paletas |
| `/huella/pronto/:item` | En preparación (entrevistas) |
| `/huella/p/:token` | **Perfil público** (`platformRoutes`, sin sesión, `bare`) |
| `/huella/vista-previa` · `/huella/pdf/:tipo/:id` | Vista previa del borrador y PDF a pantalla completa (con sesión, `bare`) |

## Reglas
- Solo se importa de `@/core/*`. Los datos viven en el servidor; `localStorage` solo guarda idioma del perfil público y paletas.
- Las guardas son del servidor; la UI solo oculta.
- **Banco con autoguardado** (`useAutosaveRows`, `useAutosaveValue`): ~0,8 s, borrar al instante, un guardado a la vez; una fila nueva se envía cuando está completa (`isReady`). `SectionEditor`: buscador, elementos colapsados; **todo quitar pasa por `ConfirmDialog`**.
- **Listas** (ofertas, documentos, historial): buscador, filtros, orden y páginas de 5, en local.
- **IA, siempre tres vías** (proveedor, prompt externo, importar): `AiTaskPanel` (tareas de `AiTaskHandler`) y `SectionAiDialog` (una sección), ambos sobre `AiWorkbench`; progreso con `useAiJob` (pasos en orden, reintento). `ai-run` usa 150 s. La clave de IA nunca se guarda en el navegador.
- **Generar** (`GenerateWorkspace`): CV (`standard`, `competencies`, `combined`), carta o correo. Nivel inicial Junior; idioma por generación.
- **Edición libre** (`CvFreeEditor`, `lib/cvDraft.ts`, `useCvDraft`): documento completo en filas con llave estable; sección en `null` = quitada; sin topes; nada se guarda hasta «Guardar cambios» (también lo generado por IA); avisa al salir con cambios. La categoría `soft` del CV combinado conserva su marca al renombrarla.
- **Pareja es/en** (`usePairSync(kind)` para CV, carta y correo; `PairBanner`/`PairNote`): tras guardar o volver a redactar, sincroniza la otra; si falla queda «desactualizada» con botón.
- **Correo** (`EmailEditor`, `lib/email.ts`): `mailto:`, Gmail o copiar; el destinatario solo entra en un enlace si es una dirección simple; el CV lo adjunta la persona.
- **Identidad de la pestaña:** `usePageIdentity` (título «<sección> · Huella», nunca el nombre de una oferta o persona) e icono `assets/huella-logo.svg`; `PdfPage` y `PreviewPage` usan solo el icono. La paleta sigue en `data-module` de cada pantalla, no en `body`.
- **Documento abierto** (`StudioPage`): `DocumentBar` siempre a la vista, con «Volver a los documentos» a la izquierda y «Abrir PDF en pestaña nueva» a la derecha (CV y carta con PDF disponible; abre `/huella/pdf/:tipo/:id`, el mismo visor que «Abrir PDF» de la lista). La vista previa no tiene botón propio.
- **Guardado de editores:** `SaveBar` (estado, «Descartar cambios» y «Guardar cambios», pegada al pie) la usan la edición libre del CV, la carta y el correo.
- **Ofertas:** «Ver oferta original» solo si la oferta tiene un enlace `http(s)` (`safeHref`).
- **Archivos** (PDF, Word, respaldo): con `api.blob` (misma sesión), nunca enlace directo. La vista previa usa URL `blob:` (permitida por la CSP). Sin Typst (`pdfAvailable` falso) se ofrece el texto ATS.
- **Respaldo** (`lib/backup.ts`): valida tamaño (≤ 1 MB), formato y versión, compara y confirma antes de importar; luego invalida `huellaKeys.all`.
- **Respaldo de ofertas y documentos** (`StudioBackupPanels`, `lib/studioBackup.ts`, `useImportStudioBackup`), debajo del del banco en `/huella/respaldo`: exporta ofertas, CV, cartas, correos y perfil público; importar **fusiona** (agrega, actualiza lo común, conserva el resto). nginx limita cada petición a 1 MB, así que el archivo (hasta 60 MB) se envía en partes de ≤ 900 KB, una sección por parte y las ofertas primero: se **simulan todas** (`?dryRun=true`) y solo si todas pasan se aplican; los errores se muestran con su posición en el archivo completo. Hay «Ver qué cambiaría» y copia previa; invalida `huellaKeys.all`.
- **CSP `style-src 'self'`:** las paletas (`lib/appearance/`) se aplican por CSSOM, nunca con `<style>` con texto ni atributo `style`. Cuatro colores; el resto se deriva con contraste AA, saturación limitada y sin morado. `boot.ts` aplica la guardada antes de pintar; la base está en `module-themes.css` (zona compartida).
- **CSS propio:** solo `components/public-profile.css`, limitado a `.hp`.
- **Perfil público en teléfono (≤ 820 px):** las secciones son una tira de botones con el activo en amarillo y centrado; la barra fija recorta nombre y correo (no pasan bajo las herramientas) y el idioma pasa a «EN/ES» (≤ 560 px); en los logros la cifra va sobre el texto. La sección activa se calcula por posición (`lib/scrollSpy.ts`): al final de la página queda activa la última. El correo se rotula con su proveedor (`lib/emailLabel.ts`).
- **Perfil público:** `noindex` y `no-referrer`; enlaces externos solo `http(s)` con `rel="noopener noreferrer"`; el token viaja en `X-Huella-Token`, nunca en la ruta de la API.
