# Progreso — Ágora

Estado actual (no es un diario). Actualizado: 2026-12-06.

## Estado
- **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 (PR #47). Prototipo y material inicial en `archive/modulos`.
- Datos de demostración: solo en la base de Docker del propietario.
- **Temas y series** (2026-12-06, `feat/agora-improvements`): se eliminan si no tienen piezas y lo público solo muestra los que tienen una publicada. Compila (API, pruebas de integración y `tsc`); las pruebas nuevas (`AgoraApiTests`) están escritas y sin ejecutar.

## Última validación completa
2026-11-28, antes del rediseño: pruebas unitarias, HTTP con PostgreSQL, arquitectura, Vitest, `tsc`, `check-design` y fronteras en verde. Lo posterior se verificó compilando y con pruebas a mano en Chrome y Firefox.

## Por verificar
- Las pruebas del módulo (unitarias, HTTP y Vitest) pasaron el 2026-11-29; sin ESLint, Prettier ni guardas.
- Panel editorial y flujo completo en el navegador (escribir, guardar un video, publicar, verificar con otra persona); guardar y quitar con sesión.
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
