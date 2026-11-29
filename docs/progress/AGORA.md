# Progreso — Ágora

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-19.

## Estado
- **Rama:** `feat/agora-mvp`, con PR a `dev` sin integrar. **F1 implementada** en backend y frontend.
- **Hecho (backend):** modelo y migración; sello por versión sustantiva con revisores requeridos configurables (`Agora:Verification:RequiredReviewers`, por defecto 1); separación de funciones (nadie verifica lo que escribió o editó); sanitizado de Markdown; video por identificador de YouTube; lectura pública (inicio finito, listado, pieza, noticias, vista previa para compartir); guardar, seguir, reaccionar y señalar errores; panel editorial (piezas, «Hoy en 5 minutos», temas y series, noticias, bandeja de errores); revisión y verificación auditadas.
- **Hecho (frontend):** páginas públicas, panel editorial, Markdown propio sin HTML, fachada de video, modo calma, trato de usted.
- **Validado (2026-11-28):** compila tras corregir un `using`; migración sin cambios pendientes y aplicada; 46 unitarias, 7 HTTP + PostgreSQL de Ágora, 6 de arquitectura, 11 de Vitest, `tsc`, `check-design` y fronteras en verde; el stack arranca y las lecturas públicas responden.

- **Rediseño según el prototipo (2026-11-28):** paleta, inicio (buscador, series, «Hoy en 5 minutos», tarjetas con video y sello, columna lateral) y pieza; videos reproducidos en Chrome. Datos de demostración cargados en la base local.

- **Ajustes del propietario (2026-11-28):** sin títulos en el cuerpo, botón Volver, filtros de Explorar en el panel lateral, inicio como flujo con «Hoy en 5 minutos» plegado, guardar/quitar desde la tarjeta y un solo video a la vez (verificado en Chrome).

- **Videos y marca (2026-11-29):** YouTube, Vimeo y TikTok con un solo video a la vez (probado en Chrome; migración `AddAgoraVideoProvider` aplicada en la base local), logo propio y título de pestaña corto. Facebook e Instagram no se admiten.

## Por verificar
- Guardar un video desde el editor; `VideoLinkTests` escritas y no ejecutadas.
- Guardar y quitar con sesión en el navegador; prueba HTTP de guardados escrita y no ejecutada.
- Tras el rediseño no se ejecutaron pruebas ni guardas (solo `tsc`, compilación y revisión a la vista).
- Del prototipo faltan, por no tener backend: Escucha ciudadana, Pregunte al especialista, glosario, «¿Qué entendí?», perspectivas y secciones Videos y Guías.
- Panel editorial y flujo completo (escribir, publicar, verificar con otra persona) en el navegador.
- ESLint: 1 error (`tabIndex` en `lib/MarkdownView.tsx`); Prettier: 27 archivos sin formatear.
- Claro/oscuro, 320 px, texto «Muy grande» y teclado.

## Fuera de esta entrega
- Resumen semanal (F2).
- Tarjetas PNG: detrás de `IShareCardRenderer`; `Pastel.Documents` ya está disponible.
- Deseables de la F1 no construidos: glosario en línea, mini-comprobación, preguntas al especialista, métricas de autor, página de revisores, imágenes dentro de las piezas.

## Necesita zona compartida (propuestas; no se tocó)
- CSP de `nginx`: `img-src` para miniaturas de YouTube (hoy no se usan; la reproducción ya está permitida).
- Metadatos en `/agora/p/:slug` (AG-SEO-01) servidos por `nginx` a rastreadores; hoy el enlace para compartir es `/api/agora/share/{slug}`.
- Caché HTTP pública: `SecurityHeadersMiddleware` fuerza `no-store` en toda la API.
- Identity: el rol `Member` no recibe `agora.saved.manage`, así que guardar, reaccionar y señalar errores funciona solo con un rol o concesión que lo incluya.
- `react-markdown` y `rehype-sanitize` figuran como aprobadas pero no están instaladas (el Markdown es propio).
- Las clases `agora-*` de `web/src/core/design/components/agora.css` quedaron sin uso.

## Decisiones del propietario pendientes
- Política de correcciones (texto de «Estándares editoriales», condición de lanzamiento). ¿Mínimo de revisores por tema? ¿Se paga la revisión? ¿Edad mínima? ¿Apelación?
- Valor de `RequiredReviewers` y si debe editarse desde la administración en vez de una variable de entorno.
- Cómo recibe `Member` el permiso de interacción (ver arriba).
- Envío de correos desde la plataforma (resumen semanal, F2): definición técnica pendiente.
- Revisión visual final de la paleta (dirección aprobada en D-112).
