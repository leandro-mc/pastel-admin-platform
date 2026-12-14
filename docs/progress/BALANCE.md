# Progreso — Balance

Estado actual (no es un diario). Actualizado: 2026-12-14.

## Estado
- **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 (PR #44). Prototipo y material inicial en `archive/modulos`.
- Datos de demostración: solo en la base de Docker del propietario.

- **Rediseño «papel mineral»** (rama `feat/balance-improvements`): paleta del prototipo del propietario, encabezado y pestañas sutiles, Resumen con la liquidación completa (Saldos y Liquidar pasaron al Resumen), categoría de gasto (tabla sembrada, columna, `GET /categories`, filtro). Sin fusionar a `dev`.
- **Personas sin cuenta y asociación** (2026-12-06, misma rama): la administración agrega personas sin cuenta y luego las asocia con quien ingresó (hereda los gastos). Migración `AllowParticipantsWithoutAccount`. Compila (`dotnet build`, `tsc`); probado a mano por el propietario. Pruebas de la política escritas (sin ejecutar) y 4 de integración (`BalanceApiTests`) ejecutadas con `test-database.ps1`: 96 de 99 aprobadas; las 3 que fallan son de Cosecha y ya fallaban sin ellas.

- **Servidor MCP para agentes de IA** (2026-12-14, rama `feat/balance-agents`): 25 herramientas `balance_*` (10 leer, 8 crear y editar, 7 eliminar) sobre los mismos manejadores y validaciones que la web; sin invitación ni ingreso por enlace (`src/Modules/Balance/MODULE.md`). Probado con PostgreSQL y un cliente MCP simulado; falta usarlo con un cliente real.

## Última validación
2026-11-29: xUnit del módulo 54/54 y Vitest 103/103 antes de la interfaz compacta; las HTTP de la plataforma 73/73 (Balance no tiene propias). Lo posterior se verificó compilando, con `tsc` y a mano en Chrome y Firefox. 2026-12-05: `dotnet build` del módulo y `tsc` sin errores; migración aplicada en una base nueva y categorías, filtro, rechazo de una inexistente y guardado desde la hoja comprobados con la API real; capturas en claro, oscuro y teléfono.

2026-12-14 (MCP): xUnit del módulo 68/68, 8 pruebas de integración `BalanceAgentsTests` y las de `BalanceApiTests` y `AppAccessTests` en verde, arquitectura 9/9, formato limpio.

## Por verificar
- Pruebas del rediseño y de categorías (ninguna escrita ni ejecutada); la migración `AddExpenseCategories` no se probó sobre datos reales (los gastos existentes quedan en «Otros»).
- Repetir Vitest tras la interfaz compacta; ESLint, Prettier y guardas de diseño y de fronteras sin ejecutar.
- 320 px, texto «Muy grande», teclado y teléfono real.
- Moneda, cierre y borrado de un grupo desde la pantalla; dos personas reales en dispositivos distintos.

## Limitaciones conocidas
- Sin invitación, página pública propia para quien no tiene cuenta (BL-13): llega al ingreso y continúa en la invitación.
- Del prototipo no se hicieron la lista de grupos en la barra lateral ni las pestañas inferiores del grupo (shell), ni atajos y selección múltiple en la hoja.
- El limitador de intentos vive en memoria (un solo nodo).
- La consola muestra avisos de CSP ajenos al módulo, sin diagnosticar.

## Decisiones del propietario pendientes
- ¿Notas o importar un CSV en la hoja? (la categoría ya es una columna)
- ¿Se muestra «Su parte será ₡…» al registrar un gasto?
- ¿Una marca de «recibido»? (Reabriría D6.)
- Confirmar: al reabrir se borra la fecha de cierre; no se ingresa a un grupo cerrado; el historial lo ve solo la administración.
