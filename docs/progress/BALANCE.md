# Progreso — Balance

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-29.

## Estado
- **En revisión** en `feat/balance-mvp` (PR #44 hacia `dev`, sin integrar): dominio, esquema `balance`, API e interfaz completos, con el diseño del prototipo aprobado.
- **Especificación:** ficha `docs/modules/BALANCE.md`; requisitos, roles, inventario (D1–D9) y prototipo en `docs/requirements/balance/`.
- **Datos de demostración** en la base de Docker del propietario: tres grupos (uno cerrado y uno en yenes).

## Verificado (2026-11-29)
- Módulo y pruebas unitarias compilan sin advertencias; `tsc --noEmit` limpio; `has-pending-model-changes` sin diferencias; las migraciones se aplican al arrancar.
- En Chrome, con la cuenta de prueba: crear grupos y gastos, editar y borrar, hoja de gestión (guardar y aviso al salir), grupo cerrado (409), ingreso por enlace y código (correcto e incorrecto), restricciones del rol miembro (403) y de quien no es miembro (404); escritorio y 390 px en claro.
- Interfaz compacta (2026-11-29), con `tsc` y a mano: a 1522×770 Resumen, Saldos y Liquidar caben sin desplazarse; acciones en un grupo desechable (Chrome); claro en Chrome, oscuro en Firefox y 390 px táctil.
- Pruebas: xUnit del módulo 54/54 (incluye G01–G41) y Vitest 103/103.
- Menú lateral corregido. Una segunda cuenta de prueba activó Balance, ingresó a un grupo con enlace y código y salió.

## Por verificar
- Sin ejecutar: ESLint, Prettier y guardas de diseño y de fronteras. Balance no tiene pruebas HTTP (Etapa 2).
- 320 px, texto «Muy grande», teclado y teléfono real.
- Vitest no se repitió tras la interfaz compacta.
- Ajustes (moneda, cierre, borrado), salida y retiro de personas desde la pantalla; ingreso desde dos dispositivos de personas reales.

## Pendiente
- BL-13: quien no tiene sesión llega al ingreso, puede registrarse (Balance marcada) y sigue en la invitación; no hay una página explicativa pública.
- Del prototipo: lista de grupos en la barra lateral y pestañas inferiores del grupo (shell); atajos de teclado y selección múltiple de la hoja.
- Registrar en `docs/DECISIONS.md` el modelo de participantes, roles de grupo y el ingreso por enlace y código.
- La consola muestra un aviso de CSP por estilos en línea fuera del código de Balance; sin diagnosticar.

## Decisiones del propietario pendientes
- ¿Columnas adicionales (categoría, notas) o importar un CSV en la hoja?
- ¿Se muestra «Su parte será ₡…» al registrar un gasto?
- ¿Una marca de «recibido»? (Reabriría D6: Balance no registra pagos.)
- Al reabrir se borra la fecha de cierre; unirse a un grupo cerrado se rechaza; el historial lo ve solo la administración. ¿Se confirman?
