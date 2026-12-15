# Brisa — ficha de producto

Pendientes del día a día, con calma. Icono propio (`BrisaIcon`) y logo · esquema `brisa` · ruta `/brisa` · API `/api/brisa`. Lleva a la web el comportamiento de una app Android de Brisa; la API ya está preparada para que esa app sincronice (§7), pero la app **aún no está conectada**.

Los códigos `V…`, `AC…`, `C…` y `N…` de las pruebas remiten al inventario archivado; las reglas vigentes son las de esta ficha.

## 1. Roles y permisos
La app pide `brisa.access`; toda escritura, además, `brisa.items.manage` (rol `Brisa — Usuario`, que cada cuenta activa por sí misma). **Cada persona ve y cambia solo sus pendientes**; uno ajeno es **404**. No hay nada compartido.

## 2. Alcance
Semana · Mes · Vencidas · Fechas límite · editor · búsqueda · «Deshacer» · Importar · Configuración (zona horaria vigente, tamaño de texto y tema).

## 3. Fechas (la regla crítica)
Una tarea tiene **día asignado** (desde cuándo aparece) y **fecha límite** opcional. «Hoy» y la medianoche son los de la **zona IANA de «Mi cuenta»** de la persona (`America/Costa_Rica` por defecto; la que se eligió antes en Brisa se respeta mientras «Mi cuenta» no tenga zona; Brisa ya no la edita: se cambia en «Mi cuenta» y solo cambia «hoy»). Fechas sin hora; los instantes (`CompletedAt`, `UpdatedAt`) en UTC. No hay horas del día ni repetición.

**Día efectivo** (derivado; el día asignado **nunca se reescribe**):

```
ref = hoy                                   si está abierta
ref = día local de CompletedAt              si está hecha y existe
hecha sin CompletedAt, o sin fecha límite,
  o día asignado >= ref                     → día asignado
fecha límite >= ref                         → ref
en otro caso                                → max(día asignado, fecha límite)
```

Resultado: abierta con límite vigente avanza cada medianoche hasta su límite y allí queda; sin límite no se mueve; hecha no se mueve; tras días sin abrir la app aparece en hoy; con la pantalla abierta se actualiza sola a medianoche.

**Vencida:** abierta y, con límite, `límite < hoy`; sin límite, `día efectivo < hoy`. Sin límite se resuelve cambiando el día; con límite, **cambiando el límite** (cambiar solo el día no basta).

**Validación bloqueante** al crear, modificar e importar: `día ≤ fecha límite`, comparando el día elegido o el guardado, **no** el efectivo que muestra el editor. Ejemplo (hoy 18, guardada día 15 y límite 25): límite 17 es válido y queda vencida en el 17; día 26 se rechaza. Un día pasado con límite vigente se permite. Mensaje: «El día de la tarea no puede ser después de su fecha límite. Cambia la fecha límite si necesitas más tiempo.»

**Límites y estado:** título obligatorio ≤ 150 y notas ≤ 2000 tras recortar, sin truncar; color `#RRGGBB`. `CompletedAt` lo fija el servidor al marcar hecha y vuelve a nulo al reabrir; solo un cliente sin conexión puede proponer el instante real del cierre (§7).

Casos base (hoy = 18; solo el día del mes):

| Caso | Estado | Día | Límite | `CompletedAt` | Efectivo | Vencida |
|---|---|---|---|---|---|---|
| V1 | abierta | 15 | — | — | 15 | Sí |
| V2 / V3 | abierta | 15 | 20 / 18 | — | 18 | No |
| V4 | abierta | 15 | 17 | — | 17 | Sí |
| V5 | abierta | 20 | 25 | — | 20 | No |
| V6 (dato imposible de crear) | abierta | 20 | 17 | — | 20, sin error | Sí |
| V7 / V8 | hecha | 15 | 20 | 18 / 16 | 18 / 16 | No |
| V9 | hecha | 15 | 20 | nulo | 15 | No |
| V10 | hecha | 15 | — | 18 | 15 | No |

## 4. Pantallas
- **Semana:** siete días, del enfocado −2 al +4; flechas de ±1 día, «Ir a hoy» y «+» por día. Abiertas y, aparte, HECHAS, por prioridad; en empate las abiertas de la más antigua a la más nueva y las hechas al revés. Contadores de la ventana.
- **Mes:** lunes a domingo con conteo (incluye hechas); elegir un día lo abre en Semana.
- **Vencidas:** por (límite o día efectivo) ascendente y prioridad. **Fechas límite:** abiertas antes que hechas, límite ascendente y prioridad; las hechas ya vencidas no aparecen.
- **Editor:** foco en el título y «Enter» guarda; al cerrar confirma **solo si hay texto sin guardar**. «Nueva tarea» abre con **hoy**; el «+», con ese día. Alta rápida: basta el título (prioridad Media, color al azar, sin límite).
- **Siempre:** marcar con un toque; búsqueda en título y notas, sin tildes ni mayúsculas; al recargar se conservan vista y día enfocado (en un día nuevo, hoy).
- **«Deshacer»** (8 s) tras marcar, reabrir o eliminar: restaura el estado exacto tocando solo hecha, `CompletedAt` y eliminación; solo su dueño, una vez, y nunca sobre cambios posteriores (409). Eliminar confirma con «Podrás deshacerlo durante unos segundos.»

## 5. Importación
Acepta la lista JSON de la app o `{"format":"brisa-export","version":1,"tasks":[…]}`, con los campos `id`, `title`, `details`, `scheduledDate`, `dueDate`, `priority`, `colorHex`, `completed`, `createdAt` (ms UTC).

- **Vista previa** con totales, sin escribir. **Todo o nada:** un registro inválido rechaza el lote e informa fila, campo y motivo.
- Tolerancias: prioridad desconocida → Media con aviso; ausente → Media; sin color → `#DDE8D5`; sin `createdAt` → momento de importar, con aviso.
- Se conservan los `id`; **nunca sobrescribe**: igual → «ya existente»; distinto o eliminada → se omite y se informa.
- Los datos entran tal cual: `CompletedAt` queda nulo, salvo que el archivo traiga `completedAt` (ms UTC, solo en tareas hechas, acotado como en §7). Un lote se **revierte** una vez y solo quita lo no editado después.

## 6. Identidad y diseño (prevalece sobre las guías generales)
- **Tuteo**, cálido y sin culpa, sin voseo; los textos originales de la app se conservan (`strings.ts`).
- **Color:** verde (`#48775b` / `#416b52`) sobre **neutros fríos** en ambos temas; ningún fondo cálido (propietario, 2026-11-29). Diez colores de tarjeta; en oscuro se mezclan al **28 %** con la superficie y su texto usa `--text`. Prioridad y estado nunca solo con color.
- **Escritorio compacto:** lo importante visible sin desplazarse y controles proporcionados.
- **Teléfono, como la app Android:** cabecera con rango, contadores, «Ir a hoy» y flechas (más la búsqueda); días en columnas angostas con los vecinos a la vista y una sola columna de tarjetas. Tocar una tarjeta la abre; el círculo con check tenue la marca y, hecha, se rellena.

## 7. Sincronización con la app Android
**Fuera de alcance:** recordatorios y notificaciones, compartir pendientes, repetición y horas, indicador de días acumulados, tour de bienvenida (basta el aviso de primera vez). Tema «Del sistema» y contador de Vencidas en el menú: exigen cambiar la plataforma.

La app Android funciona sin conexión y sincroniza con la misma API y la misma sesión que la web (cookies y CSRF: `docs/SECURITY.md`, «Clientes nativos»). La web no cambia; todo campo nuevo es opcional. Contrato exacto y códigos de error: `src/Modules/Brisa/MODULE.md`, «Sincronización con un cliente móvil».

- **Una tarea creada sin conexión conserva su id.** El cliente la genera (UUID) y `POST /tasks` es idempotente por ese id: reenviarla tras un corte devuelve la misma tarea, nunca un duplicado. El mismo UUID de otra persona no choca ni revela nada.
- **Un id eliminado no vuelve a crearse** (409 `brisa.task.id_deleted`): borrar en un dispositivo no se deshace por un reintento tardío de otro. Si la persona quiere la tarea, el cliente la crea con un id nuevo; la única restauración es «Deshacer» (§4).
- **El cierre conserva su hora real.** El cliente puede enviar `completedAt` (y `createdAt` al crear); el servidor lo acepta si es plausible (desde 2000, no futuro) y, si no, responde 400 con su código. `UpdatedAt` y la versión son siempre del servidor.
- **Lectura incremental y estable.** Las eliminaciones llegan como lápidas (`deletedAt`); el orden es `(UpdatedAt, Id)`; una lectura grande se pagina con cursor sin saltarse ni repetir tareas aunque algo cambie a mitad; `GET /tasks/{id}` lee una sola, también eliminada.
- **Reintentar es seguro.** Marcar una tarea ya marcada y eliminar una ya eliminada son éxito sin cambiar nada ni abrir un «Deshacer».
- **Conflictos.** Si dos dispositivos editan la misma tarea, gana quien llegue primero y el otro recibe 409 (`brisa.task.changed`). El cliente relee, combina **campo a campo** (en un mismo campo gana lo local) y reintenta. Una edición sobre una tarea eliminada o inexistente es 404 y el cliente la vuelve a crear con id nuevo.
- **Cuentas.** Solo ingresa con contraseña quien tiene una; las cuentas solo de Google no pueden usar la app Android. Si la cuenta no activó Brisa, la API responde 403 `brisa.access.not_activated` y la app puede ofrecer activarla con el consentimiento de la persona.
- **Sin sincronización por lotes ni credenciales propias de la app** hasta decidirlo el propietario (`docs/DECISIONS.md`, «Brisa y la sincronización móvil»).

## 8. Criterios de aceptación

### Etapa 1 — app funcional
Las reglas de esta ficha funcionan en la web, se importa sin pérdida, el módulo compila, respeta las fronteras y mantiene sus `MODULE.md`.

### Pruebas esenciales — Etapa 1 (política: `docs/TESTING.md` §1; no se amplían sin decisión del propietario)
Los resultados esperados salen de esta ficha, no del código.
1. Fechas de §3: la tabla de casos y sus consecuencias, como función pura.
2. La persona A nunca ve, edita ni borra pendientes de la B (404).
3. «Deshacer» seguro (§4), incluida una eliminación.
4. Borrado lógico, `?updatedSince=` con cambios y lápidas en orden estable, y 409 claro por concurrencia.
5. A las 23:30 locales del 18 (19 en UTC) «hoy» sigue siendo el 18; cambia a las 00:00 locales.
6. Importación: el ejemplo de `ImportParserTests` (5 registros: 4 abiertas, 1 hecha, 3 con fecha límite) entra con totales y campos íntegros; reimportar no duplica; un archivo corrupto no importa nada a medias.
7. Anónimo 401; sin `brisa.access` 403 (`brisa.access.not_activated`).
8. Sincronización (§7): crear con `id` es idempotente y un id ajeno no se filtra; un id eliminado no se reutiliza; `completedAt` acotado; eliminar y marcar repetidos no cambian nada.

### Diferido a QA — Etapa 2
Paridad completa contra la app Android (casos del inventario archivado); alta rápida en 360 px, teclado y texto «Muy grande»; accesibilidad a 320 px en ambos temas; módulo aislado (`PASTEL_MODULES=brisa`); sincronización de punta a punta con la app real.
