# Progreso — Brisa

Estado actual (no es un diario). Última actualización: 2026-12-15.

## Estado
- **Estable** (MVP de Etapa 1), aprobada por el propietario e integrada en `dev`.
- **Agentes de IA (MCP):** `/mcp/brisa` con 11 herramientas (3 leer, 6 crear y editar, 2 eliminar) sobre los mismos manejadores que la web; mapa y permisos en `src/Modules/Brisa/MODULE.md`. Rama `feat/brisa-agents`, pendiente de revisión del propietario.
- **API lista para la app Android** (rama `feat/brisa-sync`, sin PR): creación idempotente con id del cliente, `completedAt`/`createdAt` acotados, política de ids eliminados, lectura incremental con lápidas, orden estable y cursor, `GET /tasks/{id}`, reintentos sin efecto y código estable `brisa.access.not_activated`. Contrato: ficha §7 y `MODULE.md`. La web no cambia (solo tolera `undoId` nulo al eliminar).
- **Plataforma tocada por esa rama:** `refresh` con cuota propia (30/min por IP), nginx responde 429 con `problem+json` y separa login de refresh, y `PermissionDeniedError` permite que un módulo nombre su 403 (`docs/SECURITY.md`, «Clientes nativos»).
- **Zona horaria:** ya no es un ajuste de Brisa; usa la de «Mi cuenta» (respaldo: la guardada antes, luego Costa Rica). Por verificar con un cliente real; la tabla `brisa.settings` se retira en un despliegue posterior.
- Material inicial (investigación, requisitos, inventario de la app Android, prototipo) en `archive/modulos`.

## Verificado (2026-11-29)
- Compilan el módulo, sus pruebas y las de integración; la migración coincide con el modelo y se aplicó en local; `tsc --noEmit`.
- A mano en Chrome (escritorio y teléfono emulado, claro y oscuro): alta, marcar y «Deshacer», validación de fechas, eliminar, descartar, carrusel, búsqueda, Mes, listas e importación inválida. En Firefox: Semana, editor e importación completa con reversión.

## Verificado (2026-12-14, agentes)
- Compilan la solución y `dotnet format --verify-no-changes` queda limpio; `Pastel.ArchitectureTests` (9 de 9).
- `BrisaAgentsTests` (8) y `BrisaApiTests` contra PostgreSQL aislado: niveles, permisos vivos, aislamiento entre cuentas, mismos códigos de error que la web, importación y revocación inmediata.

## Verificado (2026-12-15, sincronización, rama `feat/brisa-sync`)
- `Pastel.Modules.Brisa.Tests`: 78 de 78. `BrisaApiTests`: 10 de 10 (idempotencia, id ajeno, lápidas, `completedAt`, lectura con cursor y lápidas, reintentos, 401/403).
- Regresión de integración (PostgreSQL 5433): `BrisaAgentsTests`, `ErrorContractTests`, `LoggingPipelineTests`, `AppAccessTests`, `DeveloperModeTests`, `PrivilegeHierarchyTests` (40 de 40); `SessionRefreshTests`, `IdentityApiSmokeTests` y `AuthRateLimitTests` (16 de 16).
- Web: `tsc --noEmit`, ESLint y Prettier sobre lo tocado, `check-design`, `check-module-boundaries` y Vitest de `brisa-contract` y `brisa-dates` (40). `dotnet format --verify-no-changes` limpio en los proyectos tocados.
- nginx real con una configuración de prueba: refresh y login limitados, 429 con `problem+json` y `Retry-After`.

## Por verificar
- La app Android real de punta a punta contra un entorno desplegado; Compose y producción con los límites de nginx nuevos.
- Un cliente MCP real (Claude) de punta a punta con Brisa.
- Suite de integración completa, build de la solución y CI de la rama.
- Un teléfono real, lector de pantalla y texto «Muy grande».

## Pendiente
- Tema «Del sistema» (exige `web/src/core/preferences`) y contador de Vencidas en el menú (el manifiesto no admite contadores).
- Decisiones del propietario sobre sesión de la app, sincronización por lotes y activación desde la app (`docs/DECISIONS.md`, «Brisa y la sincronización móvil»).
