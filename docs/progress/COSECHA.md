# Progreso — Cosecha

Estado actual (no es un diario). Última actualización: 2026-11-30.

## Estado
- **Estable** (MVP de Etapa 1), aprobada por el propietario e integrada en `dev`: operación (pedidos, envíos, recepción, liquidación, reportes) y **Mercado** (prospectos, contacto, muestras, cotizaciones, ferias, precios, kit público y ruta).
- Material inicial (investigación, requisitos, modelo de pago, política de reclamos, manuales y prototipo) en `archive/modulos`.

## Verificado (2026-11-30)
- Compilan el módulo, sus pruebas y las de integración; las migraciones se aplicaron en local sin tocar los datos; `tsc --noEmit`.
- A mano en Chrome (escritorio y teléfono emulado): las vistas de Mercado sin errores ni desbordes; alta, actividad, muestra, secuencia, cotización aceptada como pedido, PDF, importación, feria, precios, costos, kit público con solicitud entrante y baja. La operación se revisó el 2026-11-29 (también claro, oscuro y modo campo).

## Por verificar
- **Pruebas escritas y no ejecutadas** (unitarias e integración de Cosecha), ESLint, Prettier, Vitest, `check-design` y CI.
- Verificación DNS de un dominio real (consulta un resolutor externo) y un envío real desde el correo del remitente.
- Vista del comprador con cuenta propia, impresión, CSV en Excel, Firefox, teléfono real y lector de pantalla.

## Próxima iteración (archivado; no se trabaja sin decisión del propietario)
La especificación está en `archive/modulos` (`docs/requirements/cosecha/`).
- **Reclamos** y su fondo (los parámetros ya se guardan; ningún flujo los usa).
- **Dinero:** caja proyectada, anticipos, liquidación por *pool*, cuentas por cobrar, factura electrónica y comprobante al productor en PDF.
- **Operación:** reparto con equidad, lotes y frescura, recepción sin conexión con foto, frío y empaque, prueba de entrega.
- **Equipo:** roles de acopio, transporte, contabilidad y enlace de zona; «Ver como…» e invitaciones temporales.
- **Mercado:** envío automático y bandeja de respuestas, asistencia de IA, WhatsApp API, fotos y video en el kit, gráfica de precios.
- Menores: valores por defecto de precio base y último comprador; listar cuentas para vincular compradores (exige un contrato de Identity).

## Decisiones abiertas y validación externa (no se asumió ningún valor)
- Parámetros de pago y de reclamos (productores, compradores, técnico poscosecha, abogado; asamblea).
- Personería jurídica y registros (SFE), socio exportador, cuarto frío, dominio de correo propio.
- Admisibilidad por destino, factura electrónica, datos personales (Ley 8968) y reglas de contacto por país.
- Capital para el tope de caja o financiamiento puente; SINPE como medio único.

## Operación
En una base donde el rol `Cosecha — Gestor` ya existía, **no gana solo los permisos de Mercado** (los roles nunca se sobrescriben): agréguelos en Accesos o asigne `Cosecha — Comercial`.
