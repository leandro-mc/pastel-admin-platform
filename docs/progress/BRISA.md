# Progreso — Brisa

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-29.

## Estado
- **Código:** MVP completo en la rama `feat/brisa-mvp` (PR a `dev` abierto, sin integrar), al día con `dev`. Interfaz rehecha según el prototipo aprobado, en versión compacta, con logo y títulos de pestaña; en teléfono, la Semana sigue el aspecto de la app Android.
- **Comprobado en local (2026-11-29):** compilan el módulo, sus pruebas y las de integración; la migración se aplica y coincide con el modelo; `tsc --noEmit`; y a mano en Chrome (claro, oscuro y móvil): alta con «Enter», marcar y «Deshacer», validación `día ≤ fecha límite`, eliminar y deshacer, descartar, carrusel (flechas y arrastre), búsqueda, Mes → Semana y rechazo de un archivo inválido; en teléfono táctil emulado (360, 390 y 412 px), la Semana, tocar y marcar tarjetas.
- **Especificación:** ficha `docs/modules/BRISA.md`; requisitos, investigación, inventario de la app Android (su §13 prevalece) y prototipo en `docs/requirements/brisa/`.

## Por verificar
- **Pruebas escritas y no ejecutadas** (`AGENTS.md` §4): `TaskRulesTests`, `ImportParserTests`, `BrisaApiTests.cs` (necesita PostgreSQL aislado) y `brisa-dates.test.ts`.
- `lint`, formato y `check-design`.
- Lector de pantalla y texto «Muy grande». En Firefox se comprobaron Semana, el editor y la importación completa (vista previa, confirmar y revertir).

## Pendiente
- Tema «Del sistema» (BR-12): la plataforma solo tiene Claro/Oscuro; exige cambiar `web/src/core/preferences` (zona compartida).
- Contador de Vencidas en el menú lateral: el manifiesto no admite contadores.
- En tema oscuro el fondo tras los diálogos se aclara (`core/ui/Dialog.tsx`, zona compartida; afecta a toda la plataforma).
- Sincronización con Android (`updatedSince`, borrado lógico y `Version` ya están preparados; falta el mecanismo de ids de cliente).
