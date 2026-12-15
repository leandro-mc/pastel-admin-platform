# Asistente — frontend

Código `asistente` · API `/api/asistente`. Producto: `docs/modules/ASISTENTE.md`. Contrato de la API y del flujo SSE (fuente de verdad): `src/Modules/Asistente/MODULE.md`. Estado: `docs/progress/ASISTENTE.md`.

## Rutas y entrada en las demás apps

| Ruta                                                         | Pantalla                                                                     | Alcance (`scope`)                          |
| ------------------------------------------------------------ | ---------------------------------------------------------------------------- | ------------------------------------------ |
| `/asistente`                                                 | `AssistantPage`: lista de conversaciones + chat                              | `all` (todas las apps)                     |
| `/asistente/c/<id>` · `/asistente/c/nueva`                   | la misma pantalla con esa conversación abierta (hija del chat para el shell) | `all`                                      |
| `/asistente/ajustes`                                         | `SettingsPage`: proveedor, modelo y clave                                    | —                                          |
| `/<app>/asistente` · `/<app>/asistente/c/<id>` · `…/c/nueva` | `AppAssistantPage` (la monta el shell; `appEntry.routes` declara las hijas)  | el código de la app, de `useModuleScope()` |

- `manifest.ts`: `access: "permission"`, `requiredPermission: "asistente.access"`, icono `MessageSquareText`. Su `appEntry` (`ModuleAppEntry`, `@/core/modules/types`) es lo que la plataforma monta en cada app: ruta reservada `asistente` (`app/router.tsx`, `appEntryRoute`) y **primer ítem del menú** (`app/shell/appEntry.ts`: `appEntryNavItem`, `composeMenu`). Solo aparece si el módulo existe en el manifiesto generado **y** la persona tiene `asistente.access`; no se agrega a sí mismo ni a Workspace (`identity`). El shell nunca importa este módulo: al borrar la carpeta todo sigue compilando y el ítem desaparece.
- Dentro de `/<app>/asistente` el chat hereda la paleta de la app (`data-module`); el módulo no define colores propios.
- La conversación abierta es una **ruta hija** (`…/c/<id>` o `…/c/nueva`; `paths.ts`: `conversationPath`, `parseChatPath`): el shell dibuja «Asistente › <título>» (y «<App> › Asistente › <título>»), la flecha «volver» y recargar y «atrás» funcionan. `manifest.ts` declara las rutas hijas con `crumb` fijo («Conversación», «Nueva conversación») y todas montan la **misma** pantalla (mismo componente), para que pasar de «nueva» a su id no desmonte la sesión ni corte el flujo; `ChatHeader` aporta el título real con `useCrumbLabel`. Los enlaces antiguos `?c=<id>`/`?c=nueva` se redirigen (`ChatWorkspace`).
- «Volver» es el del shell: el encabezado del chat no trae botón propio para abrir la lista. Elegir una conversación de la lista **reemplaza** la entrada si ya hay una abierta (la lista es un selector: «volver» regresa a la lista, no a la conversación anterior) y marca la navegación con `KEEP_FOCUS` (`@/core/routes`) para que el shell no lleve el foco al `h1`; sin conversación abierta, la empuja.
- Sin conversación abierta, en teléfono se ve la lista y en `md+` el chat vacío. En `md+` una línea vertical (`border-line`) separa la lista del chat y llega hasta el final del panel. La lista del alcance global muestra todas con su etiqueta de app; la de una app, solo las suyas.

## Mapa

| Carpeta                   | Contenido                                                                                                                                                                                                              |
| ------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `api/`                    | `schemas.ts` (zod en el borde; tolera partes desconocidas), `queries.ts`, `mutations.ts`, `keys.ts`, `sse.ts` (`SseParser`, `readSse`), `events.ts` (`parseChatEvent`)                                                 |
| `state/`                  | `chatReducer.ts` (puro e inmutable), `useChatStream.ts`, `chatMessages.ts`, `errors.ts` (código → mensaje), `useStickToBottom.ts`, `useKeyboardInset.ts`, `toolArguments.ts`, `resultView.ts`                          |
| `markdown/`               | `blocks.ts` + `inline.ts` → elementos React (sin `dangerouslySetInnerHTML`), `Markdown.tsx`                                                                                                                            |
| `components/`             | `ChatWorkspace` (lista + panel), `ChatPane` → `ChatSession` (hilo, avisos, composer), `MessageView`, `ToolCard` + `DataView`, `ConfirmCard`, `Composer`, `EmptyChat`, `ConversationList`, `ChatHeader`, `SettingsForm` |
| `strings.ts` · `paths.ts` | Todos los textos (español, tuteo) · rutas y constantes                                                                                                                                                                 |

## Flujo del chat

1. `useChatStream` (`send`, `decide`, `stop`, `undo`, `setTitle`) abre `api.stream` (`@/core/api`: POST con cookies + CSRF + refresco de sesión; el tiempo máximo es de 10 min) y lee con `readSse` (fragmentos partidos, `: ping`, `\r\n`, `AbortController`).
2. Cada evento válido (`parseChatEvent`; los desconocidos o inválidos se ignoran) entra al reductor: `turn_start`, `text_delta` (texto en vivo), `tool_call`/`tool_result` (tarjetas), `confirmation_required`, `action_resolved`, `title`, `error`, `done`.
3. Al terminar el turno (`settle`) se invalidan la lista de conversaciones y, si una herramienta `write`/`delete` terminó bien, las consultas `[<app>]` de esa app; luego se pide `GET /conversations/{id}` y se **hidrata** el estado desde el servidor (la verdad). Mientras hay un turno en curso no se hidrata.
4. Cerrar la pantalla o pulsar «Detener» aborta el fetch: según el contrato, cerrar la conexión cancela el turno en el servidor.
5. Una conversación nueva se crea con `POST /conversations` al enviar el primer mensaje; al recibir su id la URL pasa de `…/c/nueva` (o de la lista) a `…/c/<id>` con `replace` y `KEEP_FOCUS`, **sin** perder la sesión ni el turno en curso (`ChatPane` adopta la sesión).

## Piezas con reglas propias

- **Confirmación** (`ConfirmCard`): tarjeta `role="group"` con los datos legibles de lo que se va a ejecutar, Cancelar → Confirmar (Escape = Cancelar), foco al aparecer en vivo (no en las que ya estaban al recargar) y aviso por `aria-live`. Sobrevive a recargar porque sale de `GET /conversations/{id}`. Estados: pendiente, vencida (`expiresAt` o `expired`), rechazada, ejecutada. Aprobar/rechazar llama a `POST …/actions/{actionId}/decision` y lee su flujo SSE.
- **Pasos** (`ToolCard`): una fila por paso (ícono de estado, nombre, app y estado si no es «Listo»); los pasos seguidos se agrupan. Nunca se muestra JSON: el resumen que parezca JSON (conversaciones guardadas antes) se oculta. «Ver datos» abre, colapsado por defecto, lo pedido (`argumentRows`) y lo obtenido, que se pide solo al abrir (`GET …/tool-calls/{id}`, `useToolResult`) y `DataView` ordena: etiquetas en español, listas de objetos en tarjetas de 5 en 5, fechas locales, Sí/No; un JSON recortado se recompone hasta su último valor completo y avisa; el texto libre se muestra como texto.
- **Deshacer** (`ToolCard`): botón cuando `undoAvailable` y el estado es `ok`; `POST …/tool-calls/{id}/undo` (un solo uso).
- **Markdown seguro**: bloques (párrafo, título, listas anidadas, cita, código, tabla, regla) e incisos (negrita, cursiva, código, enlace). Los enlaces solo `https:` sin credenciales, con `rel="noopener noreferrer"` y el host real visible si el texto difiere. Todo lo demás se muestra como texto. Los mensajes de la persona son texto plano.
- **Clave de solo escritura** (`SettingsForm`): campo `password`, `autocomplete="off"`, siempre vacío; solo se muestra «Clave guardada». Vacía al guardar = se conserva la guardada; al cambiar de proveedor se exige una nueva. «Probar clave y cargar modelos» llena la lista (`datalist`) sin impedir escribir otro modelo. Borrar la clave pide confirmación.
- **Errores**: `errors.ts` traduce el código del contrato (`asistente.not_configured` → enlace a Ajustes, `rate_limited`, errores del proveedor) a un mensaje; nunca se muestra el cuerpo del proveedor. El borrador no se pierde al fallar.
- **Desplazamiento**: la página es la que se desplaza (DESIGN §9.4.8, sin contenedores con scroll propio); el composer es `sticky` sobre la barra inferior; con el teclado del móvil abierto (`useKeyboardInset`: el teclado solo achica el viewport visual) sube justo sobre el teclado y se compacta, y se mantiene el final a la vista. «Ir al final» flota sobre el composer sin cambiarle la altura. Autoscroll al final solo si la persona no se alejó del final; «Ir al final» aparece si lo hizo.

## Diseño y accesibilidad

- Solo tokens y componentes de `@/core/ui`; icono `MessageSquareText`; sin morado ni adornos de IA (los verifica `scripts/check-design.mjs`). Sin paleta propia: usa la base de Workspace o la de la app anfitriona.
- Objetivos táctiles ≥ 44 px, foco visible, `prefers-reduced-motion` (sin giros ni transiciones), 320 px sin desbordes, claro y oscuro.
- El hilo es `role="log"` con `aria-live="off"`; un `role="status"` aparte anuncia la respuesta completa o la confirmación pendiente (no cada fragmento).
- Aviso de privacidad bajo el composer y en Ajustes: lo que el chat lee viaja al proveedor de la persona y el costo es suyo.

## Tolerancias del contrato (a confirmar con el backend)

- `pendingActions` puede ser número o lista (se cuenta). Una parte `tool` en `pending_confirmation` puede traer `expiresAt` (opcional). `PUT /settings` y `DELETE /settings/key` se tratan sin leer el cuerpo.
- En `tool_call` y `confirmation_required`, `scope` es el **nivel** (`read|write|delete`) y `module` el código de la app.

## Pruebas (`web/tests/components/asistente-*.test.*`)

Parser SSE, reductor, markdown seguro, chat (envío, detener, confirmación, deshacer, hidratación), ajustes (clave nunca visible), ítem y migas del shell (solo con permiso y módulo) y `asistente-nav` (migas y «volver» en ambas entradas, enlaces `?c=`, la sesión sobrevive a crear la conversación, foco). `api.stream` en `api-client.test.ts`.
