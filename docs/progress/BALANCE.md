# Progreso — Balance

Estado actual (no es un diario). Actualizado: 2026-11-29.

## Estado
- **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 (PR #44). Prototipo y material inicial en `archive/modulos`.
- Datos de demostración: solo en la base de Docker del propietario.

## Última validación
2026-11-29: xUnit del módulo 54/54 y Vitest 103/103 antes de la interfaz compacta; las HTTP de la plataforma 73/73 (Balance no tiene propias). Lo posterior se verificó compilando, con `tsc` y a mano en Chrome y Firefox.

## Por verificar
- Repetir Vitest tras la interfaz compacta; ESLint, Prettier y guardas de diseño y de fronteras sin ejecutar.
- 320 px, texto «Muy grande», teclado y teléfono real.
- Moneda, cierre y borrado de un grupo desde la pantalla; dos personas reales en dispositivos distintos.

## Limitaciones conocidas
- Sin invitación, página pública propia para quien no tiene cuenta (BL-13): llega al ingreso y continúa en la invitación.
- Del prototipo no se hicieron la lista de grupos en la barra lateral ni las pestañas inferiores del grupo (shell), ni atajos y selección múltiple en la hoja.
- El limitador de intentos vive en memoria (un solo nodo).
- La consola muestra avisos de CSP ajenos al módulo, sin diagnosticar.

## Decisiones del propietario pendientes
- ¿Columnas adicionales (categoría, notas) o importar un CSV en la hoja?
- ¿Se muestra «Su parte será ₡…» al registrar un gasto?
- ¿Una marca de «recibido»? (Reabriría D6.)
- Confirmar: al reabrir se borra la fecha de cierre; no se ingresa a un grupo cerrado; el historial lo ve solo la administración.
