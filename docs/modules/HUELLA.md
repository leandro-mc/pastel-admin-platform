# Huella — ficha de producto

Perfil profesional y postulaciones del propietario. Icono propio (`HuellaIcon`) y logo · esquema `huella` · ruta `/huella` · API `/api/huella`.

## 1. Propósito
Un **banco privado** con todo lo que el Owner/Superuser ha hecho, del que la IA redacta CV, cartas y correos a la medida de cada oferta, y un **perfil web** publicable con un único enlace secreto para reclutadores. No hay perfiles por usuario ni forma de descubrirlo (catálogo, búsqueda o directorio).

## 2. Roles y permisos

| Rol | Puede |
|---|---|
| **Owner/Superuser** (único) | Todo: banco, documentos, publicar, despublicar y regenerar el enlace |
| **Administrator** | Nada del contenido de Huella |
| **Visitante** con el enlace vigente, sin cuenta | Ver la última versión publicada, abrir sus enlaces e imprimirla |

`huella.access` (panel) y `huella.profile.manage` (editar y publicar) solo se conceden al Owner/Superuser; no hay roles ni excepciones `huella.*`.

## 3. Alcance
- **Banco:** material en bruto (notas privadas, experiencia, proyectos, habilidades, competencias, formación, certificaciones, idiomas y logros), con autoguardado. Nada se copia tal cual.
- **Ofertas y CV:** análisis de la oferta contra el banco; CV propio (filtros ATS), de **competencias** (agencias de empleo y recursos humanos) o de **competencias y habilidades** (un apartado «Habilidades» con una categoría de personales, renombrable); en español, inglés o ambos; PDF, Word y texto ATS. Sin IA queda un borrador desde los logros.
- **Edición libre:** todo el documento editable, sin topes; cada sección se puede quitar, agregar o regenerar con IA. Las versiones de idioma generadas juntas (CV de cualquier formato, carta y correo) se mantienen al día: al guardar o volver a redactar una, la IA actualiza en la otra solo lo que cambió.
- **Carta de presentación** (formal, una página, PDF o Word) y **correo de postulación** (corto: búsqueda de empleo, la oferta, CV adjunto, evidencia y disposición).
- **Historial:** estado, fechas, seguimiento y notas por oferta, con lo enviado.
- **Perfil público:** por secciones, redactado por IA, editable en español (el inglés se reescribe), con selector de idioma y tema; se publica como versión congelada.
- **Respaldo** (exportar e importar el banco) y **Apariencia** (paletas del panel).
- Pendiente (fuera del alcance actual): preparación de entrevistas.

## 4. Reglas de producto
- **Verdad:** la IA no inventa cifras, empresas, fechas, habilidades ni experiencia; lo no respaldado se descarta. En edición libre decide la persona.
- **IA:** cada acción tiene las tres vías con el mismo prompt (proveedor con la clave del propietario, IA externa e importar su respuesta). Al proveedor nunca van nombre, correo, teléfono ni enlaces.
- **CV con fuerza:** el cargo vigente siempre aparece; nunca «junior», remuneración, horas, formalidad del cargo ni conteos de commits; la IA de desarrollo solo se destaca si la oferta la menciona.
- **Privacidad pública:** correo y teléfono ocultos salvo elección; solo `https`; sin notas privadas, ofertas ni versiones no públicas; `noindex` en HTML y cabeceras.
- **Enlace:** token aleatorio de al menos 32 bytes en `/huella/p/:token`; en la base solo su hash y una copia cifrada para volver a copiarlo; nunca en logs; regenerarlo invalida el anterior. Se audita publicar, despublicar y regenerar.
- **Borrador y publicado:** la página pública lee la última publicación; lo editado después no aparece hasta publicar de nuevo.
- **Metadatos al compartir** (`og:*`): pendientes; se entregan desde el servidor, sin añadir Node (decisión del propietario).

## 5. Identidad visual (propietario, 2026-11-17)
Papel gris frío y tinta con **grafito** como acento (sin verde, azul ni turquesa), claro y oscuro con contraste AA; una acción principal por vista; estados siempre con icono o texto.

## 6. Fuera del MVP
Varios perfiles o plantillas, fotografía, analítica de visitas, dominio propio.

## 7. Criterios de aceptación

### Etapa 1 — app funcional
Crear el perfil, previsualizar, publicar y obtener un enlace que funciona sin sesión; despublicar lo deja sin contenido; el módulo compila, respeta las fronteras y mantiene sus `MODULE.md`.

### Pruebas esenciales — Etapa 1 (política: `docs/TESTING.md` §1; no se amplían sin decisión del propietario)
1. Anónimo con token vigente → 200 con la última publicación, sin sesión ni cookie. Solo hash y copia cifrada.
2. Editar tras publicar no cambia la página pública.
3. Despublicar → 404 controlado sin contenido.
4. Token ausente, mal formado o revocado → 404 sin filtrar nada.
5. Correo y teléfono ocultos nunca llegan en el HTML ni el JSON público.
6. Otro propietario → 403/404; sin permiso → 403; anónimo en el panel → 401.
7. `<script>`, `<img onerror>`, `javascript:` y enlaces `http` o con credenciales se neutralizan o rechazan.
8. Regenerar invalida el token anterior; solo el Owner/Superuser; el token no aparece en claro en base, logs ni telemetría.

### Diferido a QA — Etapa 2
Límite de tasa y caché del endpoint público; impresión; metadatos `og:*`; accesibilidad (un `h1`, teclado, 320 px, texto muy grande, claro/oscuro); módulo aislado (`PASTEL_MODULES=huella`).
