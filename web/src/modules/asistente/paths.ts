/** Rutas y nombres fijos del módulo (el shell conoce solo el manifiesto; el módulo, sus propias direcciones). */
export const asistentePaths = {
  root: "/asistente",
  settings: "/asistente/ajustes",
} as const;

/**
 * La conversación abierta es una pantalla hija del chat: `…/c/<id>` (`…/c/nueva` es una por empezar y sin ella, en
 * teléfono, se ve la lista). `…` es `/asistente` o `/<app>/asistente`; así el shell dibuja sus migas y «volver».
 */
export const CONVERSATION_SEGMENT = "c";
export const NEW_CONVERSATION = "nueva";

/** Parámetro de las direcciones antiguas (`/asistente?c=<id>`): se redirigen a la ruta de la conversación. */
export const LEGACY_PARAM = "c";

/** Dirección de una conversación (o de la por empezar) bajo la pantalla del chat `base`. */
export function conversationPath(base: string, id: string): string {
  return `${base}/${CONVERSATION_SEGMENT}/${encodeURIComponent(id)}`;
}

function safeDecode(segment: string): string {
  try {
    return decodeURIComponent(segment);
  } catch {
    return segment;
  }
}

/**
 * Parte la dirección del chat en la pantalla (`base`: `/asistente` o `/<app>/asistente`) y lo abierto (`open`: el id, o
 * `nueva`; `null` si es la pantalla sin conversación).
 */
export function parseChatPath(pathname: string): {
  base: string;
  open: string | null;
} {
  const match = /^(.+)\/c\/([^/]+)\/?$/.exec(pathname);
  return match
    ? { base: match[1], open: safeDecode(match[2]) }
    : { base: pathname.replace(/\/+$/, ""), open: null };
}

/** Alcance de una conversación que ve todas las apps accesibles. */
export const ALL_SCOPE = "all";

/** Largo máximo de un mensaje y de un título (`MODULE.md` del backend). */
export const MAX_MESSAGE_CHARS = 8000;
export const MAX_TITLE_CHARS = 80;
