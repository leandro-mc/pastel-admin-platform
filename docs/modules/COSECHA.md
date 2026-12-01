# Cosecha — ficha de producto y MVP

Identidad visual: la paleta del prototipo (`module-themes.css`); icono `Sprout` · esquema `cosecha` · ruta `/cosecha` · API `/api/cosecha`.

## 1. Propósito y usuario real

Una asociación de productores (caso inicial: **rambután**; después café pilado, granos y más) vende a varios compradores. Hoy la coordinación es manual (llamadas, WhatsApp, cuadernos). Cosecha permite **planear cada envío**: cuánto necesitan los compradores, cuánto se pide a cada productor, qué se recibió realmente, qué se entregó y qué se debe pagar.

**Quien opera la aplicación es una sola persona** (el gestor planificador, probablemente el propietario, con quizá un apoyo). Los productores son adultos con poca práctica tecnológica y **no usan la aplicación**: la persona gestora registra todo por ellos. Los compradores tampoco la necesitan para operar; su acceso es opcional y de solo lectura. Por eso la interfaz se optimiza para **una persona que registra rápido, desde el teléfono o el computador, con pocos errores**.

## 2. Roles y permisos del MVP

Se reducen los siete roles del catálogo a lo indispensable (el administrador de Pastel ya existe).

| Rol (rol sugerido) | Quién | Qué puede |
|---|---|---|
| **Gestor planificador** (`Cosecha — Gestor`) | Propietario y apoyo | Todo en Cosecha: catálogo, productores, compradores, pedidos, envíos, recepciones, entregas, pagos, reportes |
| **Comprador** (`Cosecha — Comprador`) | Comprador con cuenta (opcional) | Ver únicamente **sus** pedidos y el estado de sus envíos. Solo lectura |
| **Administrador de Pastel** | Ya existe | Gestión de usuarios y roles de plataforma; **no** recibe permisos de Cosecha |

Productores: **sin cuenta** en el MVP. Su ficha admite un `UserId` opcional para un futuro rol productor. Roles futuros (no implementar): coordinador de asociación, planificador logístico, transportista, productor con acceso propio.

Permisos (todos con prefijo `cosecha.`):
`access`, `catalog.read`, `catalog.manage`, `producers.read`, `producers.manage`, `buyers.read`, `buyers.manage`, `orders.read`, `orders.manage`, `orders.read.own` (comprador), `shipments.read`, `shipments.manage`, `settlements.read`, `settlements.manage`, `reports.read`.
- `Cosecha — Gestor`: todos excepto `orders.read.own`. `Cosecha — Comprador`: `access` + `orders.read.own`.
- Solo Owner/Superuser asigna estos roles (`CosechaPermissions` declara `PermissionGrantPolicy.OwnerGrantsOnly`).
- El comprador solo ve datos de los compradores vinculados a su `UserId` (filtro en el servidor).

## 3. Modelo de datos (esquema `cosecha`)

Identificadores `Guid` v7; fechas UTC; dinero `numeric(18,2)` en colones (`CRC`); peso `numeric(12,2)` en kg. Todas las entidades editables: `CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy`, token de concurrencia.

| Entidad | Campos principales |
|---|---|
| `Season` (Temporada; antes `Campaign`, renombrada el 2026-11-15) | nombre ("Rambután 2026"), producto, inicio, fin, estado (Activa/Cerrada), `defaultProducerPricePerKg` |
| `Product` | nombre, unidad (kg), activo |
| `Producer` | nombre, finca o punto de recolección (texto), ubicación opcional (lat/lng + enlace de mapa), notas, archivado, `UserId?`. Sus teléfonos (`ProducerPhone`, 8 dígitos) y su capacidad por temporada (`ProducerSeasonCapacity`: `estimatedCapacityKg`) son tablas propias |
| `Buyer` | nombre/razón social, dirección (texto), cantón/zona, ubicación opcional (lat/lng), condiciones de entrega (horario, acceso), notas, archivado, `UserId?`. Sus contactos (nombre, teléfono, cargo) son `BuyerContact` |
| `Order` (Pedido) | comprador, temporada, fecha requerida, estado, notas; líneas (`OrderLine`): producto, kg, `pricePerKg` |
| `Shipment` (Envío) | temporada, fecha, estado, notas, `bufferPercent` (margen sobre lo pedido, por defecto 0) |
| `ShipmentOrder` | envío, pedido, `plannedKg`, `deliveredKg?`, nota de entrega |
| `ProducerDelivery` (Entrega del productor) | envío, productor, `requestedKg`, `availableKg?` (tope de ese envío), `receivedKg?`, `rejectedKg` (mal estado, por defecto 0), `acceptedKg` (= recibido − rechazado) y `amountCrc` (= aceptado × precio, 2 decimales), ambos columnas generadas por la base, `pricePerKg`, estado, calidad (Buena / Con observaciones / Mala), notas, `expectedPaymentDate?` |
| `ProducerPayment` | productor, fecha, monto, método (Efectivo / SINPE / Transferencia), referencia, nota; no se edita: se anula con motivo |
| `ProducerPaymentAllocation` | pago, entrega, monto |
| `ChangeLogEntry` | entidad, id, campo, valor anterior, valor nuevo, motivo/nota, usuario, fecha (para ediciones de cantidades y precios); solo se agrega |
| `PaymentPolicyVersion`, `ClaimsPolicyVersion` | Parámetros del modelo de pago y de la política de reclamos como **configuración versionada**: vigencia, valores (todos opcionales, sin valores sembrados), si fueron ratificados en asamblea y nota. Siguen pendientes de validación (`docs/requirements/DECISIONES-Y-HALLAZGOS.md` §7) |

Estados:
- **Pedido:** Borrador → Confirmado → Parcial → Entregado · Cancelado (el estado Parcial/Entregado se **deriva** de lo entregado).
- **Envío:** Planificado → En recolección → Recolectado → Entregado → Cerrado (se permite retroceder con nota; todo queda en el registro de cambios).
- **Entrega del productor:** Solicitada → Confirmada (acordó por teléfono) → Recibida · Sin entrega.

## 4. Flujos principales (en orden de uso real)

1. **Preparar la temporada (una vez):** crear temporada y producto; fijar precio base al productor por kg.
2. **Registrar productores:** nombre, teléfono, finca, capacidad estimada. Edición rápida de la capacidad durante la temporada.
3. **Registrar compradores:** nombre, contacto(s), ubicación (dirección y, si se tiene, enlace de mapa o coordenadas), condiciones de entrega.
4. **Registrar pedidos:** comprador, kg, **fecha requerida**, **precio por kg**. Lista de pedidos con filtros (fecha, comprador, estado).
5. **Planificar un envío:**
   1. Elegir fecha y seleccionar los pedidos que cubre (sugerir los pedidos pendientes con fecha cercana). Cada pedido aporta `plannedKg` (por defecto lo pendiente; editable para entregar parcialmente).
   2. El sistema muestra la **demanda total** (+ margen si se definió).
   3. **Reparto sugerido entre productores** (sección 5). Se puede excluir a un productor ese día, fijarle un tope (`availableKg`) o editar la cantidad a mano. El resumen en vivo muestra "Pedido: 480 kg · Solicitado a productores: 480 kg · Diferencia: 0 kg".
   4. Cada productor tiene botones **Llamar** y **WhatsApp** con mensaje prellenado (ver sección 7).
   5. Marcar cada solicitud como **Confirmada** cuando el productor acepta.
6. **Recepción:** el día de la recolección, por productor se registra lo **recibido** (kg), lo **rechazado por mal estado** (kg, opcional), la calidad y notas ("llegó golpeado", "entregó 20 kg de más, se aceptó"). Si recibe menos o más de lo solicitado se puede editar con una nota; se muestra la diferencia respecto a lo solicitado.
7. **Entrega a compradores:** por pedido del envío, registrar `deliveredKg` y notas; el estado del pedido se actualiza.
8. **Cierre del envío:** resumen de verificación (pedido vs. recibido vs. entregado; diferencias señaladas) y botón "Cerrar envío".
9. **Liquidación a productores:** lista de entregas pendientes de pago por productor con monto (`acceptedKg × pricePerKg`), fecha prevista de pago y saldo; **Registrar pago** (selecciona entregas, monto sugerido = suma, método, referencia). Estado de cada entrega: Pendiente / Parcial / Pagada.
10. **Reportes y exportación:** resumen por envío, por productor (estado de cuenta), por comprador y por temporada; exportar a CSV (compatible con Excel, codificación UTF-8 con BOM, separador acorde a Excel en español) y vista imprimible.

## 5. Reglas de cálculo (se prueban con casos clave; ver sección 10)

**Reparto proporcional a la capacidad** (función pura y determinista en `Domain/`):
- Entrada: cantidad objetivo `T` (demanda + margen), productores incluidos con peso `w_i = estimatedCapacityKg` y tope opcional `u_i = availableKg`.
- Reparto proporcional a `w_i`; si una cuota supera su tope, se fija en el tope y el sobrante se redistribuye entre los restantes proporcionalmente (repetir hasta estabilizar).
- Redondeo a un paso configurable (por defecto 1 kg) con **método del mayor resto** para que la suma coincida exactamente con `T` cuando es factible.
- Si la suma de topes es menor que `T`, devolver el faltante (`shortfallKg`) y mostrarlo de forma destacada.
- Propiedades que debe cumplir: suma exacta cuando es factible; ningún valor negativo; respeta topes; productores con peso 0 o excluidos reciben 0; mismo resultado para la misma entrada (determinismo); estable ante el orden de entrada. En la Etapa 1 basta con los casos clave de la sección 10; las pruebas de propiedades son de la Etapa 2.

**Montos:** `acceptedKg = receivedKg − rejectedKg` (≥ 0); `amount = acceptedKg × pricePerKg` con redondeo a 2 decimales (hacia el más cercano, mitad hacia arriba); saldo del productor = suma de montos − suma de asignaciones de pago. **Margen informativo** por envío = Σ(`deliveredKg × precio del pedido`) − Σ(montos a productores).

## 6. Pantallas (primero móvil)

| Ruta | Pantalla | Notas de UX |
|---|---|---|
| `/cosecha` | **Hoy** | Próximos envíos, solicitudes sin confirmar, recepciones pendientes, pagos por vencer; accesos grandes a "Nuevo pedido" y "Nuevo envío" |
| `/cosecha/envios` · `/envios/nuevo` · `/envios/:id` | Envíos | Lista por estado y fecha; planificación en dos pasos (fecha, margen y pedidos; luego el reparto entre productores en el detalle); detalle con las cifras arriba y pestañas *Pedidos · Productores · Recepción · Entrega · Cambios* |
| `/cosecha/pedidos` · `/pedidos/nuevo` · `/pedidos/:id` | Pedidos | Formulario corto; lista con filtros guardados en la URL |
| `/cosecha/compradores` · `/nuevo` · `/:id` | Compradores | Ficha con contactos, ubicación (botón "Abrir en el mapa") y acceso a sus pedidos |
| `/cosecha/productores` · `/nuevo` · `/:id` | Productores | Ficha con capacidad por temporada y acceso a su estado de cuenta (entregas y saldo) |
| `/cosecha/liquidacion` · `/:producerId` | Liquidación | Saldos por productor y estado de cuenta; registrar pagos (con confirmación) y anularlos con motivo; fechas previstas |
| `/cosecha/reportes` | Reportes | Selector de período y exportación |
| `/cosecha/configuracion` | Temporadas, productos y parámetros de pago y reclamos | Solo gestor |
| `/cosecha/mis-pedidos` | Comprador | Solo lectura, texto grande, estado claro por pedido |

Ajustes del propietario (2026-11-29): se conservan las tablas y componentes compactos de la web y se toman del prototipo el fondo, los temas y las ayudas de operación, sin su sobrecarga: **Hoy** con cifras, siguiente acción y atención; **convocatoria** de un productor a la vez con su respuesta (nada se envía solo); porqué de cada cantidad del reparto; **recepción** con cifras grandes, motivos a un toque y paso al siguiente; **hoja de ruta** para quien entrega; **modo campo** (alto contraste y letra mayor).

Requisitos de UX específicos:
- Botones y campos grandes, números con teclado numérico (`inputmode="decimal"`), valores por defecto inteligentes (fecha del próximo jueves, precio base, último comprador).
- Cada contacto muestra **Llamar** (`tel:`) y **WhatsApp**.
- Toda edición de cantidades o precios pide una **nota opcional** y queda en el registro de cambios; la pantalla muestra "Editado por … el …".
- Confirmación antes de cerrar un envío, cancelar un pedido o registrar un pago; opción de deshacer cuando sea posible.
- Listas con búsqueda, estados vacíos útiles y esqueletos de carga; tablas que en móvil se convierten en tarjetas.
- Estados siempre con icono y texto (no solo color).
- Funciona bien en una conexión inestable: no perder lo escrito, mensajes claros, reintento.

## 7. Mensajes de WhatsApp (sin API)

Enlaces `https://wa.me/506XXXXXXXX?text=<mensaje codificado>` con el número normalizado (+506, 8 dígitos). Plantillas editables en el código (`strings.ts`):
- Solicitud: "Hola don/doña {nombre}, para el envío del {día fecha} le pedimos {kg} kg de {producto}. ¿Nos confirma por favor?"
- Recordatorio de recolección y agradecimiento tras la recepción.
No se envía nada automáticamente: el gestor revisa y pulsa enviar en su WhatsApp. La integración con la API de WhatsApp queda para una etapa posterior.

## 8. Reglas, validaciones y bordes

- Teléfono: 8 dígitos de Costa Rica (acepta con o sin espacios y con +506); se normaliza al guardar.
- No se puede asignar a un envío un pedido cancelado; no se cierra un envío con recepciones o entregas sin registrar (permite cerrar con motivo).
- Editar un registro cerrado exige una nota y deja registro de cambio.
- Borrado lógico (archivar) de productores y compradores con historial; nunca borrado físico.
- Todas las lecturas y escrituras verifican el permiso y, para compradores, la propiedad del dato.
- Auditoría: se registran en `IAuditTrail` los cierres, pagos, cancelaciones y cambios de precio o cantidad.
- Zona horaria `America/Costa_Rica`; moneda colones; kg con hasta 2 decimales.

## 9. Fuera del MVP (no implementar)

Mapas incrustados y rutas optimizadas, vistas para transportistas, comprobante de entrega firmado, cobro y facturación a compradores, portal de productores, API de WhatsApp o correo, lotes y trazabilidad, varios productos por pedido en la interfaz (el modelo ya admite líneas; la interfaz usa una), importación masiva, aplicación móvil.

## 10. Criterios de aceptación

### Etapa 1 — app funcional (obligatorio ahora)
- Un gestor completa sin ayuda: crear temporada → 5 productores → 3 compradores → 4 pedidos → planificar un envío con reparto automático → registrar recepción con diferencias y notas → registrar entregas → cerrar → pagar a un productor → exportar CSV.
- Las **pruebas esenciales** de abajo en verde; `MODULE.md` (backend y frontend) actualizados; el módulo compila y respeta las fronteras entre módulos (pruebas de arquitectura).

### Pruebas esenciales — Etapa 1 (las únicas obligatorias ahora)

Política: `docs/TESTING.md` §1; **no se amplía sin decisión del propietario**. Los resultados esperados se calculan desde esta ficha, no desde el código.


**Reparto proporcional (sección 5)**
1. `T=100`, capacidades A=50, B=30, C=20 → 50 / 30 / 20.
2. `T=101`, mismas capacidades → 51 / 30 / 20 (el resto va al mayor residuo; suma 101).
3. `T=100`, A con tope 20 → A=20 y los 80 restantes en proporción 30:20 → B=48, C=32.
4. `T=100`, topes A=10, B=10, C=10 → asignados 30, faltante 70 mostrado de forma destacada.

**Montos y pagos**
5. Recibido 100 kg, rechazado 10 kg, precio ₡650 → aceptado 90 kg, monto ₡58 500,00.
6. Redondeo: 3,33 kg × ₡100,55 = 334,8315 → ₡334,83.
7. Entregas por ₡58 500 y ₡30 000; pago de ₡70 000 → la primera queda Pagada, la segunda Parcial (₡11 500 abonados); saldo ₡18 500.

**Permisos y datos**
8. Anónimo → 401; usuario sin `cosecha.access` → 403; Gestor → acceso completo.
9. Comprador A pide el pedido de comprador B → 404 (sin revelar existencia); su lista solo muestra lo suyo.
10. Comprador no puede crear, editar ni ver precios de productores, pagos ni márgenes.

**Reglas y errores**
11. Pedido cancelado no se puede asignar a un envío; cerrar un envío con recepciones sin registrar exige motivo.
12. Dos ediciones simultáneas de la misma entrega de productor → la segunda recibe 409 de concurrencia con mensaje claro.

### Diferido a QA — Etapa 2 (no bloquea la entrega de la primera versión)

Se planifican cuando las cinco aplicaciones estén funcionales (`docs/TESTING.md`, `docs/PROGRESS.md` §5):

- Productor excluido o con capacidad 0 → recibe 0; el resultado no depende del orden de entrada.
- Margen informativo: entregado a comprador 90 kg × ₡900 = ₡81 000; costo ₡58 500 → margen ₡22 500.
- Toda edición de cantidad o precio queda en el registro de cambios con antes/después, nota y usuario; los pagos y cierres quedan en la auditoría.
- Teléfono: `8888 1234`, `+506 8888-1234` y `88881234` se normalizan igual; WhatsApp genera `https://wa.me/50688881234?text=…` con el mensaje codificado.
- CSV: abre en Excel con tildes correctas (UTF-8 con BOM), decimales y separadores coherentes; los totales coinciden con la pantalla.
- Flujo completo del criterio de aceptación (sección 10) en un teléfono de 360 px, claro y oscuro, texto "Muy grande".
- Pruebas de integración de **todos** los endpoints con permisos concedidos y denegados.
- Propiedades del reparto (sección 5) como pruebas generativas: suma exacta, sin negativos, respeta topes, determinismo y estabilidad ante el orden de entrada.
- Accesibilidad y recorrido a 320 px, claro/oscuro y texto «Muy grande» de los flujos principales.
- Compilación y pruebas del módulo **aislado** (`PASTEL_MODULES=<módulo>`), con `ci:completo` o antes de desplegar.
