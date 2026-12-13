/** Esquemas que nunca reciben un código de autorización (ejecutan contenido o no identifican una aplicación). */
const FORBIDDEN = new Set([
  "javascript:",
  "data:",
  "file:",
  "blob:",
  "vbscript:",
  "about:",
  "ftp:",
  "ws:",
  "wss:",
]);

const LOOPBACK = new Set(["localhost", "127.0.0.1", "[::1]"]);

/**
 * La dirección de retorno que entrega el servidor, o `null` si no es segura. El servidor ya la comparó con la registrada;
 * esto es una segunda barrera antes de sacar a la persona de Pastel: https, http solo en el equipo local o el esquema
 * propio de una aplicación de escritorio.
 */
export function safeRedirect(value: string): string | null {
  let url: URL;
  try {
    url = new URL(value);
  } catch {
    return null;
  }
  if (url.username || url.password || url.hash) return null;
  if (url.protocol === "https:") return url.host ? url.href : null;
  if (url.protocol === "http:")
    return LOOPBACK.has(url.hostname) ? url.href : null;
  return FORBIDDEN.has(url.protocol) || url.protocol.length < 4
    ? null
    : url.href;
}

/** Salida de Pastel hacia la aplicación del agente. Se aísla para poder sustituirla en las pruebas. */
export const external = {
  go(url: string): void {
    window.location.assign(url);
  },
};
