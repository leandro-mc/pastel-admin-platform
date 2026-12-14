/** Rutas y nombres fijos del módulo (el shell conoce solo el manifiesto; el módulo, sus propias direcciones). */
export const asistentePaths = {
  root: "/asistente",
  settings: "/asistente/ajustes",
} as const;

/** Conversación abierta: `?c=<id>`; `?c=nueva` es una conversación por empezar y sin el parámetro, en teléfono, la lista. */
export const SELECTED_PARAM = "c";
export const NEW_CONVERSATION = "nueva";

/** Alcance de una conversación que ve todas las apps accesibles. */
export const ALL_SCOPE = "all";

/** Largo máximo de un mensaje y de un título (`MODULE.md` del backend). */
export const MAX_MESSAGE_CHARS = 8000;
export const MAX_TITLE_CHARS = 80;
