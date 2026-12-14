# Progreso — Cosecha

Estado actual (no es un diario). Última actualización: 2026-12-14.

## Estado
- **Estable** (MVP de Etapa 1), aprobada por el propietario e integrada en `dev`: operación (pedidos, envíos, recepción, liquidación, reportes) y **Mercado** (prospectos, contacto, muestras, cotizaciones, ferias, precios, kit público y ruta).
- **Agentes de IA (MCP)** en `/mcp/cosecha`: 110 herramientas, una por endpoint autenticado (40 `read`, 59 `write`, 11 `delete`), con el permiso exacto de cada ruta. Detalle y lo que no se expone: `src/Modules/Cosecha/MODULE.md`.
- Material inicial (investigación, requisitos, modelo de pago, política de reclamos, manuales y prototipo) en `archive/modulos`.

## Verificado
- **2026-12-14 (agentes):** `AgentDefinitionTests` (8) y `CosechaAgentsTests` (7: niveles, permiso exacto y en vivo, aislamiento del comprador, una llamada por área con los mismos códigos que la web, segundo permiso y revocación) en verde con PostgreSQL 16.
- **2026-12-14:** pruebas unitarias de Cosecha (19) y de integración de `CosechaApiTests` (7) en verde con PostgreSQL 16 y una base **UTF-8** (en una `SQL_ASCII` fallan las columnas `jsonb` con tildes); ESLint y Prettier sobre `web/src/modules/cosecha` (103 archivos), `tsc --noEmit`, `check-design`, `check-module-boundaries` y `dotnet format --verify-no-changes`. Cosecha no tiene pruebas Vitest.
- **2026-11-30:** las migraciones se aplicaron en local sin tocar los datos. A mano en Chrome (escritorio y teléfono emulado): las vistas de Mercado sin errores ni desbordes; alta, actividad, muestra, secuencia, cotización aceptada como pedido, PDF, importación, feria, precios, costos, kit público con solicitud entrante y baja. La operación se revisó el 2026-11-29 (también claro, oscuro y modo campo).

## Por verificar
- CI del repositorio (el propietario lo dispara).
- Verificación DNS de un dominio real (consulta un resolutor externo) y un envío real desde el correo del remitente.
- Vista del comprador con cuenta propia, impresión, CSV en Excel, Firefox, teléfono real y lector de pantalla.
- Generación real de los PDF de cotización y de kit (Typst no está instalado en el entorno de pruebas), también desde las herramientas `get_quote_pdf` y `get_kit_pdf`.
- Agentes con un cliente real (Claude u otro): flujo OAuth, lectura del PDF incrustado y cuota de la verificación DNS; la prueba de integración llama a las herramientas por MCP, no usa un cliente de IA.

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
