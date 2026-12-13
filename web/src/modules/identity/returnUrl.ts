import { routes } from "@/core/routes";

const knownFirstSegments = new Set([
  "inicio",
  "configuracion",
  "cuenta",
  "agentes",
  "brisa",
  "balance",
  "agora",
  "cosecha",
  "huella",
]);

/**
 * Valida un retorno interno. Rechaza destinos externos, rutas dobles, backslashes,
 * la propia pantalla de login y la de cambio de contraseña (al guardarla se cierra
 * la sesión: volver ahí tras ingresar confunde y deja en un bucle) para evitar bucles de navegación.
 */
export function isSafeReturnUrl(value: string | null): value is string {
  if (!value) return false;

  let decoded: string;
  try {
    decoded = decodeURIComponent(value);
  } catch {
    return false;
  }

  const internal = (text: string) =>
    text.startsWith("/") &&
    !text.startsWith("//") &&
    !text.startsWith("/\\") &&
    !text.includes("\\");

  if (!internal(value) || !internal(decoded)) return false;

  const destination =
    (decoded.split(/[?#]/, 1)[0] || routes.home).replace(/\/+$/, "") || "/";
  const lowered = destination.toLowerCase();
  if (lowered === routes.login.toLowerCase()) return false;
  if (lowered === routes.password.toLowerCase()) return false;
  const firstSegment = destination.split("/").filter(Boolean)[0];
  if (firstSegment && !knownFirstSegments.has(firstSegment)) return false;

  return true;
}

/** Compatibilidad para los puntos que necesitan un destino interno de respaldo. */
export function safeReturnUrl(value: string | null): string {
  return isSafeReturnUrl(value) ? value : routes.home;
}
