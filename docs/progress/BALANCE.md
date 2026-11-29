# Progreso — Balance

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-29.

## Estado
- **En revisión** en `feat/balance-mvp` (PR #44 hacia `dev`, sin integrar): dominio, esquema `balance`, API e interfaz completos, con el diseño del prototipo aprobado.
- **Especificación:** ficha `docs/modules/BALANCE.md`; requisitos, roles, inventario (D1–D9) y prototipo en `docs/requirements/balance/`.
- **Datos de demostración** en la base de Docker del propietario: tres grupos (uno cerrado y uno en yenes).

## Verificado (2026-11-29)
- Módulo y pruebas unitarias compilan sin advertencias; `tsc --noEmit` limpio; `has-pending-model-changes` sin diferencias; las migraciones se aplican al arrancar.
- En Chrome, con la cuenta de prueba: crear grupos y gastos, editar y borrar, hoja de gestión (guardar y aviso al salir), grupo cerrado (409), ingreso por enlace y código (correcto e incorrecto), restricciones del rol miembro (403) y de quien no es miembro (404); escritorio y 390 px en claro.

## Por verificar
- Pruebas escritas y no ejecutadas: xUnit (G01–G41, política de roles, limitador) y `balance-money.test.ts`.
- Sin ejecutar: ESLint, Prettier, guardas de diseño y de fronteras, pruebas de integración.
- Tema oscuro, 320 px, texto «Muy grande», teclado, Firefox y teléfono real.
- Ajustes (moneda, cierre, borrado), salida y retiro de personas desde la pantalla; ingreso con una **segunda cuenta real**.

## Pendiente
- **Nadie más que Owner/Superuser puede usar Balance:** Workspace rechaza asignar permisos de una app (`identity.privilege.app_scope_required`) y no existe la administración por app. Identity es zona compartida: necesita decisión.
- Página para quien no tiene cuenta (BL-13): `RequireAuth` descarta el fragmento `#` y las rutas de módulo no son públicas (zona compartida).
- Del prototipo: lista de grupos en la barra lateral y pestañas inferiores del grupo (shell); atajos de teclado y selección múltiple de la hoja.
- Registrar en `docs/DECISIONS.md` el modelo de participantes, roles de grupo y el ingreso por enlace y código.
- Preselección de Balance al registrarse (inventario §12.11, P23): depende de Identity.
- La consola muestra un aviso de CSP por estilos en línea fuera del código de Balance; sin diagnosticar.

## Decisiones del propietario pendientes
- ¿Columnas adicionales (categoría, notas) o importar un CSV en la hoja?
- ¿Se muestra «Su parte será ₡…» al registrar un gasto?
- ¿Una marca de «recibido»? (Reabriría D6: Balance no registra pagos.)
- Al reabrir se borra la fecha de cierre; unirse a un grupo cerrado se rechaza; el historial lo ve solo la administración. ¿Se confirman?
