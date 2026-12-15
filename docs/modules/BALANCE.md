# Balance — ficha de producto

Gastos compartidos entre personas: quién pagó, cuánto le toca a cada quien y quién paga a quién. Icono propio (`BalanceIcon`) · esquema `balance` · ruta `/balance` · API `/api/balance`. Reemplaza a SaldApp (nombre que no se usa en código ni interfaz) y **empieza desde cero, sin importar datos**.

Los códigos `D1`–`D9` (§4), `G01`–`G41` (casos dorados, reproducidos en `GoldenCaseTests`) y `BL-…` del código remiten a los requisitos e inventario archivados.

## 1. Roles y permisos
La app pide `balance.access`; toda escritura, además, `balance.groups.manage` (rol `Balance — Usuario`, que cada cuenta activa por sí misma). Los roles **dentro de un grupo** son datos de Balance. Quien crea un grupo lo administra; puede haber varias personas administradoras y **siempre al menos una**.

| En el grupo | Administra | Miembro |
|---|---|---|
| Ver grupo, personas, todos los gastos, saldos y liquidación | Sí | Sí |
| Registrar, editar y borrar gastos (también en la hoja) | Todos, con cualquier pagador | Solo los que pagó, a su nombre |
| Salir del grupo (sin gastos pagados) | Sí | Sí |
| Roles, quitar personas sin gastos, ver y regenerar enlace y código | Sí | No |
| Agregar personas sin cuenta y asociarlas con una cuenta | Sí | No |
| Datos, moneda, zona, cerrar, reabrir, historial y borrar (sin gastos) | Sí | No |

Quien no es miembro recibe **404**; un miembro sin derecho, **403** con el motivo. En un grupo cerrado nadie escribe (409) hasta reabrirlo.

## 2. Alcance
Mis grupos · resumen (liquidación sugerida completa con «Copiar monto» y aviso de verificar el pago, desglose por integrante y comprobación de cuentas) · gastos con filtros (incluida la categoría) · hoja de gestión (borrador y guardado atómico) · categoría de cada gasto, de un catálogo en la base · personas e invitación · ajustes e historial · ayuda.

## 3. Invitación
Quien administra puede **agregar a una persona sin cuenta** (no usará la app, no sabe usarla o solo espera que le cobren): cuenta en el reparto, nunca administra y sus gastos los registra la administración. Cuando esa persona ingresa con su cuenta, la administración las **asocia**: la cuenta hereda los gastos y la persona sin cuenta sale del grupo (se asigna, no se pierde nada); el reparto se recalcula con una persona menos. Toda otra persona **tiene cuenta de Pastel** y entra con el **enlace y un código de 4 dígitos** (hacen falta ambos); no vencen salvo que se regeneren. Un enlace o código incorrectos responden igual; 5 fallos bloquean 15 minutos. Quien llega sin sesión ingresa o se registra (Balance marcada) y continúa en la invitación.

## 4. Reglas aprobadas (propietario; prevalecen sobre SaldApp)
- **D1 · Unidades sobrantes:** partes iguales en unidades mínimas; lo que sobra va una a una por **orden de alta**. Las partes suman el total y los saldos suman 0. Nunca coma flotante.
- **D2 · Liquidación determinista:** mayor monto primero; en empate, orden de alta. No busca el mínimo de transferencias.
- **D3 · Acceso:** sesión, pertenencia y roles como en §1 y §3.
- **D4 · Montos:** mayores que cero, con los decimales de la moneda (coma o punto), validados en cliente y servidor.
- **D5 · Desde cero**, sin migración de datos.
- **D6 · Reparto retroactivo** (quien entra después comparte todos los gastos), sin participación parcial. Solo se sugieren transferencias; **no se registran pagos**.
- **D7 · Ciclo de vida:** cerrar y reabrir; borrar solo grupos sin gastos; la fecha de un gasto se edita; el grupo muestra su inicio (fijo) y cierre.
- **D8 · Moneda:** una ISO 4217 por grupo, del catálogo de **40** (no 41). Cambiarla reexpresa **sin convertir** y se rechaza si algún monto tiene más decimales de los admitidos.
- **D9 · Zona horaria** por grupo, no por persona (los días de un grupo son iguales para todos sus miembros): al crearlo sin zona se usa la de «Mi cuenta» de quien lo crea y, si no la tiene, `America/Costa_Rica`; después se edita en los ajustes del grupo. Instantes en UTC; la fecha del gasto es de calendario.

## 5. Identidad visual (prototipo aprobado, archivado)
«Papel mineral» (propietario, 2026-12-05): superficies minerales neutras, caoba como acento, **pizarra = le deben** y **rojo oscuro mate = debe**; en oscuro, grafito con caoba suave. Encabezado y pestañas sutiles (nombre, rol y tres cifras en poco alto); todo saldo con palabras. **Densidad compacta** (propietario, 2026-11-29: lo importante visible sin desplazarse y controles proporcionados). Trato de usted.

## 6. Fuera del MVP
Pagos o banca, conversión de divisas, notificaciones o invitaciones por correo o WhatsApp, resumen compartible, participación parcial, varias monedas por grupo, aplicación móvil.

## 7. Criterios de aceptación

### Etapa 1 — app funcional
Crear un grupo, invitar a otra cuenta, registrar gastos y ver saldos y liquidación exactos; aislamiento y roles según §1; el módulo compila, respeta las fronteras y mantiene sus `MODULE.md`.

### Pruebas esenciales — Etapa 1 (política: `docs/TESTING.md` §1; no se amplían sin decisión del propietario)
Los resultados esperados salen de esta ficha, no del código.
1. Casos dorados al 100 %.
2. ₡100,00 entre 3 → `33,34 / 33,33 / 33,33`; ¥100 → `34 / 33 / 33`.
3. Sin coma flotante; cero, negativos, enormes y exceso de decimales rechazados con mensaje claro.
4. Sin sesión → 401; grupo ajeno → 404; miembro fuera de su alcance → 403 (la hoja rechaza el borrador completo); quitar la última administración → 409.
5. Editar o borrar recalcula; dos ediciones simultáneas → 409.
6. Ingreso: error genérico, bloqueo tras 5 fallos (429 con `Retry-After`), enlace regenerado inútil; ni token ni código en registros.

### Diferido a QA — Etapa 2
Auditoría con antes y después; determinismo al permutar la entrada; ciclo de vida, cambio de moneda y zona horaria completos; segunda implementación de los casos dorados; 360 px, teclado y texto «Muy grande»; módulo aislado (`PASTEL_MODULES=balance`).
