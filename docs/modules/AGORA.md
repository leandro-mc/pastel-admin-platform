# Ágora — ficha de producto

Divulgación humanística y de actualidad. Icono propio (`AgoraIcon`) · esquema `agora` · ruta `/agora` · API `/api/agora`. Los códigos `AG-…` del código remiten a los requisitos archivados.

## 1. Propósito
Ayudar a comprender hechos, procesos y decisiones públicas, con foco en Costa Rica: **facilitar el criterio propio**, no decir qué pensar. La confianza se muestra con **fuentes, contexto y estado de verificación**.

## 2. Roles y permisos

| Quién | Puede |
|---|---|
| **Visitante** sin cuenta | Leer, explorar, buscar, ver videos y actualidad, compartir; seguir temas y modo calma (en su navegador) |
| **Persona registrada** (`agora.saved.manage`) | Además guardar, seguir temas en su cuenta, reaccionar y señalar errores |
| **`Ágora — Autor`** (`agora.access`, `agora.content.manage`) | Piezas, «Hoy en 5 minutos», temas y series, actualidad y errores señalados |
| **`Ágora — Revisor`** (`agora.access`, `agora.content.review`) | Verificar una pieza o retirar la verificación, con nota |
| **`Ágora — Administración`** (`agora.access`, `agora.content.manage`, `agora.content.import`, `agora.content.delete`) | Además de lo del autor, importar investigaciones completas como borradores y noticias de actualidad (estas últimas exigen además gestionar contenido) y **eliminar piezas** para siempre. Owner/Superuser lo tiene siempre; a un `Administrator` se le da asignándole este rol |

Nadie verifica lo que escribió o editó. Sin moderación, comentarios, foros ni aprobación previa: el autor publica directo y la diferencia de confianza la da el sello.

## 3. Alcance
- **Inicio:** flujo de publicaciones mezclado que llega por tandas al desplazarse (propietario, 2026-12-07), búsqueda, «Hoy en 5 minutos» plegado y cierre «Está al día» al agotarse.
- **Explorar:** temas, series, etiquetas y búsqueda (título y etiquetas), con filtros en el panel lateral.
- **Pieza:** resumen, tipo (Hechos · Análisis · Opinión), datos clave (hasta 4), qué se sabe, qué no y por qué importa, video, cuerpo, fuentes, sello y correcciones.
- **Actualidad enlazada:** titular, medio, fecha, enlace y contexto propio; nunca el texto ajeno.
- **Además:** modo calma, guardados, reacciones privadas (sin contadores públicos) y aviso de error.
- **Panel editorial:** piezas, «Hoy en 5 minutos», revisión, actualidad, errores, temas y series.
- **Importar investigaciones** (solo `agora.content.import`; propietario, 2026-12-07): carga desde JSON investigaciones completas que prepara una IA de investigación, con el prompt de la sesión para copiar o descargar (`.md`, `.txt`) en la misma pestaña. Las instrucciones de cada sesión (qué investigar, cuántas piezas, fechas y titulares ya entregados) se guardan con un nombre, se pueden elegir con buscador, editar y copiar, y se agregan solas al prompt junto con los temas y las series que ya existen, para que la IA los reutilice y solo cree uno nuevo si ninguno calza (propietario, 2026-12-07).
- **Importar noticias de actualidad** (`agora.content.import` y `agora.content.manage`; propietario, 2026-12-07): el mismo esquema, para la sección Actualidad. El prompt lleva la fecha de hoy, las fuentes que el sistema acepta (oficiales primero y prensa costarricense confiable), qué hacer si la IA no puede abrir los sitios (buscar, usar prensa, no inventar ni construir enlaces) y los **temas de actualidad en seguimiento** (cuántas noticias tiene cada uno, la fecha de la última y sus últimos titulares) para que la IA busque solo lo más reciente que aún no está registrado; las instrucciones guardadas piden temas, cantidad (hasta 30) y periodo, y son aparte de las de investigaciones.

## 4. Reglas de producto
- **Sello:** «Verificado por <nombre> el <fecha>» solo con las verificaciones vigentes requeridas, de personas distintas, para la versión actual. Si cambia el contenido sustantivo, «Modificada tras la verificación»; sin verificación, «Pendiente de verificación». La cantidad de revisores es configurable (propietario, 2026-11-13).
- **Publicar** exige resumen, tipo, cuerpo y al menos dos fuentes.
- **Video:** YouTube, Vimeo y TikTok (Facebook e Instagram no; propietario, 2026-11-28). Se incrusta solo al pulsar, nunca se aloja y suena uno a la vez.
- **Texto:** Markdown sin HTML, scripts ni imágenes remotas; solo enlaces seguros. Quien redacta usa un editor de texto enriquecido (sin saber Markdown) que limpia lo pegado de Word, Google Docs o Markdown y guarda Markdown.
- **Tarjeta y pieza** (propietario, 2026-12-06): compactas; el sello (verificado o pendiente) va arriba a la derecha junto a «Fuentes»; abajo solo Guardar, Compartir (copia el enlace de la pieza) y «ver cómo lo sabemos». «En 20 segundos» llega plegado si hay video; sin video siempre se ve y la tarjeta muestra los datos clave. Sello y etiquetas sin relleno de color.
- **Importación:** por defecto todo entra como borrador, para revisarlo antes de publicar; con la casilla «Publicar de una vez» (quien también puede gestionar contenido) se publican al importar las piezas completas (2 fuentes y cuerpo) y las demás quedan en borrador con aviso. Si el tema o la serie no existen, se crean antes. Puede traer una fecha y hora de publicación (formato fijo); si falta o no cumple el formato, la pieza toma la hora en que se publique. Un titular ya existente se omite. El prompt lista los temas y las series que ya existen (con el número que sigue en cada serie) y pide reutilizarlos con su nombre exacto.
- **Importación de noticias:** solo **fuentes oficiales de Costa Rica o prensa costarricense confiable** (propietario, 2026-12-07), y lo comprueba el servidor, no el prompt. Oficiales: enlaces `https` de instituciones del Estado (`.go.cr`), universidades (`.ac.cr`) y una lista de instituciones autorizadas (banco central, superintendencias, CCSS, INEC, Estado de la Nación, bancos y empresas del Estado). Prensa: una lista cerrada de medios costarricenses con trayectoria (La Nación, CRHoy, Teletica, Repretel, El Mundo CR, Diario Extra, El Observador, La República, El Financiero, Semanario Universidad, El País CR, Delfino.cr y NCR Noticias). Las redes sociales, los agregadores, los acortadores, los blogs, las direcciones IP, los medios de otros países y los engaños de dominio se rechazan. Cada noticia muestra al revisar si su fuente es oficial o prensa. No hay borrador: lo importado queda visible en Actualidad, por eso exige gestionar contenido, y «Revisar sin importar» muestra antes qué entraría. El tema es obligatorio (se reutiliza con su ortografía), la fecha no puede ser futura ni de hace más de un año (más de 30 días solo avisa) y se omite la noticia cuyo titular o enlace ya esté registrado.
- **Temas y series:** solo aparecen en Inicio y en los filtros de Explorar si tienen al menos una pieza publicada (propietario, 2026-12-06). Se pueden eliminar solo si no tienen ninguna pieza, de cualquier estado.
- **Archivar o eliminar una pieza** (por confirmar por el propietario): archivar la retira de lo público y se revierte (vuelve a borrador). Eliminar es definitivo y exige `agora.content.delete`, un permiso aparte de gestionar contenido (no hay «borrar lo propio»: el panel es de todo el equipo). Solo se elimina un borrador o una archivada; una publicada se despublica o archiva antes (409). Borra la pieza con sus fuentes, correcciones, verificaciones, datos clave, etiquetas, video y lo que las personas guardaron, leyeron, marcaron o señalaron; el tema, la serie y las etiquetas se conservan. Pide confirmación en la web y en el Asistente, y queda auditada sin el texto.
- Lo público nunca muestra borradores ni archivadas. Se auditan publicar, despublicar, archivar, eliminar, corregir, verificar, retirar y cambiar «Hoy en 5 minutos».
- **Flujo** (propietario, 2026-12-07): llega de a 10 piezas al acercarse al final (con «Cargar más»). Al volver de una pieza se conserva lo cargado y el lugar. Guardados se pagina de a 10. Un video de YouTube o Vimeo retoma, en la misma pestaña, el segundo en que se dejó.
- **Orden del inicio** (propietario, 2026-12-07): primero lo publicado en los últimos 3 días, luego lo anterior (más probable lo reciente y los temas que la persona sigue), en otro orden cada vez que se carga la página; sin dos piezas seguidas del mismo tema o serie; lo que la persona ya leyó (12 s con la pieza abierta), guardó o marcó en los últimos 30 días, al final. No usa popularidad ni lo que hacen otras personas, y se explica al pie del inicio. Explorar sigue por fecha (y una serie, en su orden). Las lecturas solo se guardan con sesión, son privadas y se olvidan a los 90 días.
- Trato de **usted**.

## 5. Identidad visual (prototipo aprobado, archivado; propietario, 2026-11-28)
Azul sobre neutros, Inter en todo el módulo (titulares en negrita; propietario, 2026-12-06), claro y oscuro; logo «Á» en arco. Inicio como flujo de red social, sin títulos grandes en el cuerpo, botón Volver; en el teléfono las publicaciones y los videos van de borde a borde.

## 6. Fuera del MVP
Foros, comentarios y moderación; aprobación previa; escucha ciudadana, preguntas al especialista, glosario, mini-comprobación, perspectivas y secciones Videos y Guías (estaban en el prototipo; no tienen backend); líneas de tiempo, historial completo, analítica y búsqueda avanzada; resumen semanal por correo (F2, opcional y con consentimiento).

## 7. Criterios de aceptación

### Etapa 1 — app funcional
Un autor publica una pieza con fuentes y video y un visitante la lee sin sesión; un revisor la verifica y aparece el sello, que cambia al editar el contenido sustantivo; una persona registrada la guarda; el módulo compila, respeta las fronteras y mantiene sus `MODULE.md`.

### Pruebas esenciales — Etapa 1 (política: `docs/TESTING.md` §1; no se amplían sin decisión del propietario)
1. Sin el permiso, publicar, verificar y administrar → 401/403; verificar la pieza propia → 403 `agora.verification.self`.
2. Borradores y archivadas no aparecen en listados, búsqueda, pieza ni vista para compartir.
3. Sello: pendiente → verificado con nombre y fecha → «Modificada tras la verificación» al editar lo sustantivo.
4. Markdown malicioso (`<script>`, `<img onerror>`, `javascript:`, HTML crudo, iframes) se neutraliza sin perder el contenido legítimo.
5. Video: solo un identificador válido de YouTube, Vimeo o TikTok; otra dirección o un identificador manipulado se rechaza.
6. Anónimo que intenta guardar → 401 (la interfaz lo lleva a iniciar sesión y retoma la acción).
7. Eliminar una pieza: anónimo → 401, sin `agora.content.delete` → 403 (aunque pueda gestionar), publicada → 409; al eliminar no queda nada relacionado y se audita.

### Condición previa al lanzamiento
Política de correcciones publicada en «Estándares editoriales»; la redacta y aprueba el propietario.

### Diferido a QA — Etapa 2
Matriz completa por rol; fuentes y noticias con URL inválida; límite de tasa, caché y metadatos de lo público; accesibilidad (encabezados, contraste, teclado, 320 px, texto muy grande, claro/oscuro); módulo aislado (`PASTEL_MODULES=agora`).
