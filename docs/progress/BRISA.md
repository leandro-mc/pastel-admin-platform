# Progreso — Brisa

Estado actual (no es un diario). Última actualización: 2026-11-29.

## Estado
- **Estable** (MVP de Etapa 1), aprobada por el propietario e integrada en `dev`.
- Material inicial (investigación, requisitos, inventario de la app Android, prototipo) en `archive/modulos`.

## Verificado (2026-11-29)
- Compilan el módulo, sus pruebas y las de integración; la migración coincide con el modelo y se aplicó en local; `tsc --noEmit`.
- A mano en Chrome (escritorio y teléfono emulado, claro y oscuro): alta, marcar y «Deshacer», validación de fechas, eliminar, descartar, carrusel, búsqueda, Mes, listas e importación inválida. En Firefox: Semana, editor e importación completa con reversión.

## Por verificar
- **Pruebas escritas y no ejecutadas:** `TaskRulesTests`, `ImportParserTests`, `BrisaApiTests.cs` y `brisa-dates.test.ts`.
- ESLint, Prettier, `check-design` y CI.
- Un teléfono real, lector de pantalla y texto «Muy grande».

## Pendiente
- Tema «Del sistema» (exige `web/src/core/preferences`) y contador de Vencidas en el menú (el manifiesto no admite contadores).
- Sincronización con Android (ficha §7).
