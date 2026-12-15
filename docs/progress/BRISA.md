# Progreso — Brisa

Estado actual (no es un diario). Última actualización: 2026-12-14.

## Estado
- **Estable** (MVP de Etapa 1), aprobada por el propietario e integrada en `dev`.
- **Agentes de IA (MCP):** `/mcp/brisa` con 11 herramientas (3 leer, 6 crear y editar, 2 eliminar) sobre los mismos manejadores que la web; mapa y permisos en `src/Modules/Brisa/MODULE.md`. Rama `feat/brisa-agents`, pendiente de revisión del propietario.
- **Zona horaria:** ya no es un ajuste de Brisa; usa la de «Mi cuenta» (respaldo: la guardada antes, luego Costa Rica). Por verificar con un cliente real; la tabla `brisa.settings` se retira en un despliegue posterior.
- Material inicial (investigación, requisitos, inventario de la app Android, prototipo) en `archive/modulos`.

## Verificado (2026-11-29)
- Compilan el módulo, sus pruebas y las de integración; la migración coincide con el modelo y se aplicó en local; `tsc --noEmit`.
- A mano en Chrome (escritorio y teléfono emulado, claro y oscuro): alta, marcar y «Deshacer», validación de fechas, eliminar, descartar, carrusel, búsqueda, Mes, listas e importación inválida. En Firefox: Semana, editor e importación completa con reversión.

## Verificado (2026-12-14, agentes)
- Compilan la solución y `dotnet format --verify-no-changes` queda limpio; `Pastel.ArchitectureTests` (9 de 9).
- `Pastel.Modules.Brisa.Tests`: 60 de 60 (`TaskRulesTests`, `ImportParserTests` y `BrisaAgentDefinitionTests`).
- `BrisaAgentsTests` (8) y `BrisaApiTests` contra PostgreSQL aislado: niveles, permisos vivos, aislamiento entre cuentas, mismos códigos de error que la web, importación y revocación inmediata.

## Por verificar
- Un cliente MCP real (Claude) de punta a punta con Brisa.
- **Prueba escrita y no ejecutada:** `brisa-dates.test.ts`.
- ESLint, Prettier, `check-design` y CI.
- Un teléfono real, lector de pantalla y texto «Muy grande».

## Pendiente
- Tema «Del sistema» (exige `web/src/core/preferences`) y contador de Vencidas en el menú (el manifiesto no admite contadores).
- Sincronización con Android (ficha §7).
