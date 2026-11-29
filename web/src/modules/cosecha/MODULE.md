# Cosecha — ficha técnica (frontend)

Estado: **MVP de la Etapa 1** en la rama `feat/cosecha-mvp`, revisado en navegador; en ajuste con el propietario.

- Código `cosecha` · ruta `/cosecha` · icono `Sprout` (Lucide) · logo `assets/cosecha-logo.svg` y título «<sección> · Cosecha» (`state/usePageIdentity.ts`) · paleta del prototipo y «modo campo» en `web/src/core/design/module-themes.css` (zona compartida).
- **Diseño (propietario, 2026-11-29):** componentes y tablas de la implementación, compactos; fondo, colores, «modo campo» y ayudas de operación del prototipo, sin su sobrecarga.
- Acceso en el manifiesto: `permission`; permiso `cosecha.access`. Cada entrada del menú pide además el permiso de su pantalla (el servidor autoriza igual).
- Backend: `src/Modules/Cosecha/MODULE.md`. Producto: `docs/modules/COSECHA.md`.

## Estructura

`manifest.ts` (menú agrupado y rutas) · `strings.ts` (agrega `text/*.ts`: todos los textos, trato de usted) · `paths.ts` (permisos y rutas) · `format.ts` (kilos, colones, fechas y teléfonos es-CR; hoy y «próximo jueves» en `America/Costa_Rica`) · `errors.ts` · `styles.ts` · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`, `requests.ts`) · `components/` (estado de consulta, paginador, insignias, diálogo de motivo, contactos) · `pages/` (una por ruta, exportan `Component`; subcarpetas por área).
Reglas: no importar de otro módulo, solo de `@/core/*`; utilidades de Tailwind con tokens del sistema de diseño; sin CSS propio.

## Interfaz
- Cada pantalla usa los componentes del módulo `PageHeader` (identidad y «modo campo»), `Panel`, `DataTable` (en teléfono, tarjetas con el nombre de cada columna; al imprimir, tabla) y `Filters` (plegados en teléfono). Densidad en `styles.ts`; los diálogos reciben `densityClass`.
- **Hoy:** cifras, «siguiente acción» (`pages/today/nextAction.ts`, pura), atención y envíos abiertos. Los enlaces abren la pestaña con `?pestana=`.
- **Envío:** convocatoria de una persona a la vez (`CallQueue`), porqué de cada cantidad del reparto, recepción con cifras grandes, motivos y «Guardar y seguir», y hoja de ruta por WhatsApp.
- **Modo campo:** preferencia de este equipo (`localStorage`); alto contraste y contenido un 12 % mayor, solo dentro de Cosecha.

## Rutas

| Ruta | Página | Permiso del menú |
|---|---|---|
| `/cosecha` | `HomePage` → `TodayPage` (gestor), «Mis pedidos» (comprador) o aviso | `shipments.read` |
| `/envios`, `/envios/nuevo`, `/envios/:id` | `ShipmentsPage`, `NewShipmentPage`, `ShipmentPage` (+ `shipments/*`: pedidos, reparto, recepción, entrega, estado) | `shipments.read` |
| `/pedidos`, `/pedidos/nuevo`, `/pedidos/:id` | `OrdersPage` (filtros en la URL), `NewOrderPage`, `OrderPage` | `orders.read` |
| `/mis-pedidos`, `/mis-pedidos/:id` | `MyOrdersPage`, `MyOrderPage` | `orders.read.own` |
| `/compradores`, `/nuevo`, `/:id` | `BuyersPage`, `BuyerPage` | `buyers.read` |
| `/productores`, `/nuevo`, `/:id` | `ProducersPage`, `ProducerPage` (+ capacidad por temporada) | `producers.read` |
| `/liquidacion`, `/liquidacion/:producerId` | `SettlementPage`, `StatementPage` (pago en dos pasos, anular con motivo) | `settlements.read` |
| `/reportes` | `ReportsPage` (tabla, CSV por enlace GET, impresión) | `reports.read` |
| `/configuracion` | `SettingsPage` (temporadas, productos, parámetros de pago y reclamos) | `catalog.read` |

## Decisiones

- **Datos:** TanStack Query. Toda respuesta se valida con zod en el borde. Toda escritura invalida `["cosecha"]`: las cifras (totales, saldos, estados, montos) se leen del servidor y el cliente no las replica; solo previsualiza lo aceptado y la diferencia al recibir.
- **Formularios:** estado local y errores del servidor por campo (`fieldMessage(error, "phones[0]")`), sin react-hook-form. Cada ficha se reinicia con la versión nueva del registro (`key` con `version`), así se edita siempre lo último del servidor.
- **Comprador:** pantallas y endpoint propios (`/my/orders`); ninguna pantalla del gestor se reutiliza con campos ocultos.
- **Parámetros de pago y reclamos:** se muestran con el aviso «pendientes de validación»; vacío es «sin definir», nunca un valor precargado.
- **PDF:** no hay pantalla ni botón; depende de CCR-2 (ver backend).
- **Campos dentro de tablas:** `TextField` y `CheckboxField` no admiten `className` ni etiqueta oculta; se usan `<input>` nativos con `aria-label` y las clases del kit.

## Pendiente

- Sin ejecutar ESLint, Prettier, Vitest, `check-design` ni pruebas de accesibilidad (AGENTS §4: solo a pedido).
- Valores por defecto inteligentes que la ficha menciona y no se hicieron: precio base y último comprador.
