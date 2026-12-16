# Progreso — Huella

Estado actual (no es un diario). Actualizado: 2026-12-13.

## Estado
- **Estable** (MVP de Etapa 1), integrada en `dev` el 2026-11-28 (PR #43) con autorización del propietario; los cambios nuevos salen de `dev` en su rama.
- **Servidor MCP para agentes de IA** (2026-12-13): 66 herramientas `huella_*` sobre los mismos manejadores y validaciones que la web (`src/Modules/Huella/MODULE.md`); alta y revocación en `/agentes`. Probado con IA simulada y PostgreSQL; falta usarlo con Claude real y una IA real.
- Datos del banco: el repositorio privado `perfil-profesional` (`integraciones/huella/`) los carga en la base de Docker del propietario.

## Última validación completa
2026-11-15: `test-backend`, `test-database` (58/58), `test-frontend` y recorrido por nginx. Lo posterior se verificó con `dotnet build`, `tsc` y pruebas manuales (IA falsa, PostgreSQL, Typst, Word).

## Por verificar
- Unitarias, HTTP (`HUELLA-E1-*`) y Vitest de Huella pasaron el 2026-11-29.
- El prompt para la IA escribe las tildes del banco como códigos `\uXXXX`: funciona, pero se lee mal y gasta más.
- Respuestas reales de Gemini, OpenAI y Anthropic con claves válidas (CV, sección, carta, correo, pareja ES/EN y perfil).
- Pareja ES/EN de cartas y correos, y de «Volver a redactar» (migración `AddHuellaTextPair`): pasan las pruebas unitarias (11/11) y la prueba con PostgreSQL 17 e IA simulada (2026-12-04); falta probarlo con una IA real.
- Recorrido en navegador de lo posterior al 2026-11-15 (Crear CV, edición libre, correo, cartas, historial, respaldo, apariencia, PDF), claro/oscuro, 320 px e impresión.
- Perfil público en teléfono (barra fija, tira de secciones, logros, contacto y sección activa al final): sin ver en navegador.
- Reconstruir las imágenes `api` y `web` (varias migraciones se aplicaron a mano en la base de Docker; la CSP cambió).
- Publicar de nuevo el perfil (las publicaciones anteriores al bilingüe responden 404).
- Word en Google Docs; respaldo cercano a 1 MB (límite de nginx).

## Limitaciones conocidas
- Los títulos de sección del PDF son fijos por idioma.
- Las paletas se guardan en el navegador.
- El respaldo del banco no incluye ofertas, CV, cartas, correos ni claves de IA: van en el respaldo de ofertas y documentos (tampoco lleva claves, enlace ni publicaciones).

## Decisiones del propietario pendientes
- Metadatos `og:*` del enlace público (requiere tocar nginx).
- Fuentes autoalojadas de la interfaz (CCR-2, punto 4).
- ¿Idiomas del CV solo español e inglés? ¿Varios «enfoques» visibles en el perfil público?
- ¿Sincronizar las paletas en el servidor?
