# Progreso — Cosecha

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-17.

## Estado
- **Código:** MVP de la Etapa 1 en la rama `feat/cosecha-mvp` (PR #46 abierto, sin integrar), al día con `dev`. Interfaz ajustada el 2026-11-29: tema y ayudas de operación del prototipo con los componentes compactos de la web; datos de ejemplo cargados en local.
- **Comprobado en local:** compilan el módulo y sus pruebas; la migración coincide con el modelo; `tsc --noEmit`; por la API, planificar → repartir → recibir → entregar → cerrar → pagar; en Chrome, Hoy, convocatoria, recepción, hoja de ruta, modo campo, filtros y teléfono.
- **Especificación:** ficha `docs/modules/COSECHA.md`; requisitos, modelo de pago, política de reclamos y prototipo en `docs/requirements/cosecha/`.

## Por verificar
- Pruebas unitarias y de integración (escritas, no ejecutadas), ESLint, Prettier, Vitest, `check-design` y CI.
- La vista del comprador con una cuenta propia, la impresión de reportes, el CSV en Excel, Firefox y un teléfono real.

## Pendiente
- Cotizaciones, fichas de producto y recibos en PDF: dependen de CCR-2. Quedan detrás de `Documents/ICosechaDocuments` (hoy «no disponible»); ninguna ruta ni pantalla los expone todavía.
- Faltan los valores por defecto «precio base» y «último comprador».
- Vincular la cuenta de un comprador exige escribir su identificador (`buyers.user_id`): Cosecha no consulta a Identity. Un contrato de Identity que liste cuentas mejoraría esto (zona compartida).
- Fuera del MVP (ficha §9): lotes y trazabilidad, reclamos, mercado y cotizador, equipo y anticipos. Los parámetros de reclamos ya se guardan, pero no hay flujo que los use.

## Validación externa pendiente (no se asumió ningún valor)
Parámetros del modelo de pago y de la política de reclamos (productores, compradores, técnico poscosecha, abogado; asamblea), personería jurídica y registros (SFE), socio exportador, cuarto frío, dominio de correo, admisibilidad, factura electrónica y datos personales (`docs/requirements/DECISIONES-Y-HALLAZGOS.md` §7). El sistema no siembra ninguno: la política vigente es `null` hasta que alguien la registre.

## Decisiones del propietario pendientes
- Funciones del prototipo que piden datos nuevos: mercado y prospectos, reclamos, caja proyectada y costos, anticipos, equidad en el reparto, lotes con frescura, roles de apoyo y modo sin conexión.
- Capital para el tope de caja o financiamiento puente; SINPE como medio único y productores sin cuenta.
- Varios commits de la rama superan las ~800 líneas (cada uno es una rebanada vertical completa); decidir si se deja así o se reorganiza antes de integrar.
