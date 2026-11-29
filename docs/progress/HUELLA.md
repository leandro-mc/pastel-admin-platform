# Progreso — Huella

Estado actual (no es un diario). Actualizado: 2026-11-28.

## Estado
- **Estable** (MVP de Etapa 1), integrada en `dev` el 2026-11-28 (PR #43) con autorización del propietario; los cambios nuevos salen de `dev` en su rama.
- Datos del banco: el repositorio privado `perfil-profesional` (`integraciones/huella/`) los carga en la base de Docker del propietario.

## Última validación completa
2026-11-15: `test-backend`, `test-database` (58/58), `test-frontend` y recorrido por nginx. Lo posterior se verificó con `dotnet build`, `tsc` y pruebas manuales (IA falsa, PostgreSQL, Typst, Word).

## Por verificar
- `web/tests/components/huella*` sin ejecutar. Las unitarias y las HTTP (`HUELLA-E1-*`) pasaron el 2026-11-29.
- El prompt para la IA escribe las tildes del banco como códigos `\uXXXX`: funciona, pero se lee mal y gasta más.
- Respuestas reales de Gemini, OpenAI y Anthropic con claves válidas (CV, sección, carta, correo, pareja ES/EN y perfil).
- Recorrido en navegador de lo posterior al 2026-11-15 (Crear CV, edición libre, correo, cartas, historial, respaldo, apariencia, PDF), claro/oscuro, 320 px e impresión.
- Reconstruir las imágenes `api` y `web` (varias migraciones se aplicaron a mano en la base de Docker; la CSP cambió).
- Publicar de nuevo el perfil (las publicaciones anteriores al bilingüe responden 404).
- Word en Google Docs; respaldo cercano a 1 MB (límite de nginx).

## Limitaciones conocidas
- «Volver a redactar» una versión no actualiza su pareja español/inglés.
- Los títulos de sección del PDF son fijos por idioma.
- Las paletas se guardan en el navegador.
- El respaldo no incluye ofertas, CV, cartas, correos ni claves de IA.

## Decisiones del propietario pendientes
- Metadatos `og:*` del enlace público (requiere tocar nginx).
- Fuentes autoalojadas de la interfaz (CCR-2, punto 4).
- ¿Idiomas del CV solo español e inglés? ¿Varios «enfoques» visibles en el perfil público?
- ¿Sincronizar las paletas en el servidor?
