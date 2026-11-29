# Progreso — Brisa

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-29.

## Estado
- **Código:** MVP completo en la rama `feat/brisa-mvp` (PR a `dev` abierto, sin integrar), al día con `dev`. Interfaz rehecha según el prototipo aprobado, en versión compacta, con logo y títulos de pestaña.
- **Comprobado en local (2026-11-29):** compilan el módulo, sus pruebas y las de integración; la migración se aplica y coincide con el modelo; `tsc --noEmit`; y a mano en Chrome (claro, oscuro y móvil): alta con «Enter», marcar y «Deshacer», validación `día ≤ fecha límite`, eliminar y deshacer, descartar, carrusel (flechas y arrastre), búsqueda, Mes → Semana y rechazo de un archivo inválido.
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

## Decisiones del propietario pendientes
- ¿La reversión segura del «Deshacer» pasa a prueba esencial? ¿Bastan 8 s? (Está implementada y sin prueba esencial propia.)
- La prueba esencial 3 de la ficha (idempotencia con `Guid` de cliente) contradice su §3, que deja ese mecanismo para la sincronización: ¿se ajusta la prueba? No se implementó.
- El texto normativo de eliminar dice «No podrás recuperarla…», pero ahora existe «Deshacer» durante 8 s: ¿se mantiene la confirmación tal cual, se matiza o se deja solo «Deshacer»?
- La eliminación es `POST /tasks/{id}/delete` (no `DELETE`) porque devuelve el id para deshacer y el cliente central no lee el cuerpo de un `DELETE`: ¿se acepta o se amplía el cliente?
