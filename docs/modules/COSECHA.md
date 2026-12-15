# Cosecha — ficha de producto

De la finca al comprador. Icono propio (`CosechaIcon`) y logo · esquema `cosecha` · ruta `/cosecha` · API `/api/cosecha`. Paleta: `module-themes.css`.

La investigación, el modelo de pago, la política de reclamos y el prototipo están en `archive/modulos`; las reglas vigentes son las de esta ficha.

## 1. Propósito y usuario real
Una asociación de productores (caso inicial: **rambután**) quiere **conseguir compradores** y **cumplirles**: buscar prospectos y convertirlos en clientes (§11), y planear cada envío: cuánto necesitan, cuánto se pide a cada productor, qué se recibió, qué se entregó y qué se debe pagar.

La opera **una persona** (quizá con apoyo), desde el teléfono o el computador. Los productores **no usan la aplicación**; el acceso del comprador es opcional y de solo lectura.

## 2. Roles y permisos
| Rol sugerido | Qué puede |
|---|---|
| `Cosecha — Gestor` | Todo, salvo la vista de comprador (`orders.read.own`) |
| `Cosecha — Comercial` | Mercado completo y lectura de compradores, catálogo y pedidos. **No ve productores ni pagos** |
| `Cosecha — Comprador` | Solo **sus** pedidos y el estado de sus envíos |

Permisos (prefijo `cosecha.`): `access`; `read`/`manage` de `catalog`, `producers`, `buyers`, `orders`, `shipments`, `settlements`, `market`; `reports.read`; `orders.read.own`. Solo Owner/Superuser los asigna. El administrador de Pastel no los recibe.

## 3. Datos y estados
Dinero en colones `numeric(18,2)`, peso en kg `numeric(12,2)`, el día del negocio es el de `America/Costa_Rica` (fechas guardadas y reglas compartidas); el «hoy» de la pantalla Hoy y las horas mostradas usan la zona de «Mi cuenta» de cada persona. Toda entidad editable tiene autoría y control de concurrencia; productores y compradores se **archivan**, no se borran.

- **Pedido:** Borrador → Confirmado → Parcial → Entregado · Cancelado (Parcial y Entregado se derivan de lo entregado).
- **Envío:** Planificado → En recolección → Recolectado → Entregado → Cerrado (retroceder exige nota).
- **Entrega del productor:** Solicitada → Confirmada → Recibida · Sin entrega.
- **Parámetros de pago y reclamos:** configuración versionada, sin valores sembrados.

## 4. Flujos de operación
1. Temporada, producto y precio base; productores (teléfono, finca, capacidad); compradores (contactos, ubicación, condiciones).
2. Pedidos con fecha requerida y precio por kg.
3. Envío: elegir fecha y pedidos → **reparto sugerido** (excluir, topar o editar) → convocatoria de un productor a la vez (Llamar o WhatsApp; nada se envía solo).
4. Recepción: recibido, rechazado, calidad y nota. Entrega por pedido. Cierre con verificación de diferencias.
5. Liquidación: saldos por productor, registrar y anular pagos. Reportes con CSV para Excel e impresión.

## 5. Reglas de cálculo
**Reparto proporcional** (función pura y determinista): objetivo `T` = demanda + margen; peso = capacidad; tope opcional por envío. Si una cuota supera su tope, se fija y el sobrante se redistribuye; redondeo por **mayor resto** para que la suma sea exactamente `T`; si los topes no alcanzan se muestra el faltante. Peso 0 o excluido recibe 0.

**Montos:** aceptado = recibido − rechazado (≥ 0); monto = aceptado × precio, a 2 decimales (mitad hacia arriba); saldo = montos − pagos aplicados. Margen informativo = Σ(entregado × precio del pedido) − Σ montos.

## 6. Pantallas (primero móvil)
| Ruta (bajo `/cosecha`) | Pantalla |
|---|---|
| `/` | **Hoy**: cifras, siguiente acción, atención y envíos abiertos (la persona comercial entra a Mercado; el comprador, a Mis pedidos) |
| `envios`, `pedidos`, `compradores`, `productores` | Listas, altas y fichas |
| `liquidacion`, `reportes`, `configuracion` | Dinero, exportes y catálogo |
| `mis-pedidos` | Comprador |
| `mercado/…` | Tablero, prospectos, importar, contacto, muestras, cotizaciones, ferias, precios, kit y ruta |
| `oferta#token`, `baja#token` | **Públicas**, sin sesión y sin indexar |

Reglas de interfaz (propietario, 2026-11-29): tablas y componentes **compactos**; fondo, temas y ayudas de operación del prototipo sin su sobrecarga; **modo campo** (alto contraste, letra mayor). Teclado numérico para cantidades, estados con icono y texto, confirmación antes de cerrar, cancelar o pagar, listas que en teléfono son tarjetas.

## 7. WhatsApp
Enlaces `wa.me` con mensaje prellenado; la persona revisa y envía desde su teléfono. Sin API ni envíos automáticos.

## 8. Validaciones y bordes
- Teléfonos de productores y compradores: 8 dígitos de Costa Rica (acepta `+506` y espacios).
- No se asigna a un envío un pedido cancelado o en borrador; cerrar con recepciones o entregas sin registrar exige motivo.
- Editar cantidades o precios queda en el registro de cambios; cierres, pagos, cancelaciones y esos cambios se auditan.

## 9. Fuera del alcance actual
Ver «Próxima iteración» en `docs/progress/COSECHA.md`. Además: mapas y rutas optimizadas, API de WhatsApp, envío automático de correo, aplicación móvil.

## 10. Criterios de aceptación (Etapa 1)
Un gestor completa sin ayuda temporada → productores → compradores → pedidos → envío con reparto → recepción → entregas → cierre → pago → CSV.

**Pruebas esenciales** (`docs/TESTING.md` §1; resultados calculados desde esta ficha):
1. `T=100`, capacidades 50/30/20 → 50/30/20. 2. `T=101` → 51/30/20. 3. A topado en 20 → 20/48/32. 4. Topes 10/10/10 → faltante 70.
5. Recibido 100, rechazado 10, ₡650 → ₡58 500,00. 6. 3,33 kg × ₡100,55 → ₡334,83. 7. Entregas ₡58 500 y ₡30 000, pago ₡70 000 → Pagada y Parcial; saldo ₡18 500.
8. Anónimo 401; sin permiso 403. 9. Un comprador no ve pedidos ajenos (404). 10. Un comprador no ve productores, pagos ni márgenes.
11. Pedido cancelado no se asigna; cerrar con pendientes exige motivo. 12. Dos ediciones simultáneas → 409.

QA profundo (accesibilidad, propiedades del reparto, todos los permisos, teléfono real): Etapa 2.

## 11. Mercado
**Escalera de mercados:** 0 cercano directo · 1 nacional formal · 2 regional · 3 exportación con socio · 4 exportación directa. Se recomienda el peldaño según las fases completas de la **ruta de arranque** (editable).

**Prospecto:** organización, tipo, país, contactos (hasta 10), fuente, volumen, meses, requisitos, riesgo, etapa y próxima acción. Etapas: Nuevo → Investigado → Contactado → Respondió → Muestra → Cotizado → Negociación → Cliente · Perdido (con motivo) · No contactar (suprime sus correos). «Cliente» solo al convertirlo en comprador.

**Encaje 0–100, explicable** (pesos ajustables): tipo 30, volumen 20, temporada 15, requisitos 15, canal con base legal 10, interés 10.

**Importación:** pegar o subir hasta 500 filas; revisión sin guardar; deduplica por organización, dominio y correo; distingue correo de rol; comprueba MX; respeta la supresión. **Nunca inventa datos.**

**Contacto con freno:** la app prepara; **la persona envía desde su correo** y anota el resultado. Secuencia estándar días 0, 4, 9 y 16 (hábiles), con tope diario 10 → 20 → 30 → 40. Se detiene ante respuesta, rebote, baja o queja. Bloquean el envío: supresión; remitente incompleto; dominio gratuito; falta de SPF, DKIM o DMARC; rebotes > 2 % o quejas > 0,3 %; UE y Reino Unido sin correo de rol y base; Canadá sin consentimiento; correo sin base legal; **WhatsApp en frío**. Son reglas prudentes, no asesoría legal.

**Datos personales:** cada canal guarda su base legal y fuente. «Olvidar a esta persona» borra sus datos y deja solo la huella del correo en la supresión.

**Muestras:** Solicitada → Enviada → Recibida → Con opinión (seguimiento a los 3 días de recibida) · Cancelada.

**Cotizaciones:** Incoterm EXW/FCA/FOB/CIP, CRC o USD, validez (15 días por defecto), condiciones sugeridas según el riesgo, PDF. Aceptarla exige producto por línea, validez vigente y temporada activa: registra al comprador si falta y crea el pedido confirmado.

**Precio mínimo:** base = productor + empaque + flete + frío + otros; con merma = base / (1 − merma); mínimo = con merma / (1 − gestión − fondo − margen). Sin pago al productor, merma y margen **no se calcula**.

**Kit público (ES/EN):** ficha, documentos, preguntas, disponibilidad semanal (capacidad × confiabilidad − pedidos confirmados, redondeada hacia abajo a 10 kg; **nunca nombra productores**), PDF, QR y formulario que crea un prospecto entrante. El enlace se puede cambiar y el anterior deja de servir.

**Ferias** (lista de preparación y captura rápida con permiso), **precios observados** y **fuentes y guiones** editables.
