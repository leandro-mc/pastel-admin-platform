/** Rutas de plataforma. Son palabras reservadas: ningún módulo puede usarlas como `basePath` (`ARCHITECTURE.md` §9.2). */
export const routes = {
  home: "/",
  login: "/ingresar",
  account: "/cuenta",
  /** Ruta obligatoria mientras la contraseña sea temporal. */
  password: "/cuenta/contrasena",
  /** Destino del enlace del correo que confirma un cambio de correo (`/cuenta/correo#<enlace>`). Requiere sesión. */
  accountEmail: "/cuenta/correo",
  settings: "/configuracion",
  /** Agentes de IA (MCP): gestión y pantalla de aprobación que abre el asistente al conectarse. Requieren sesión. */
  agents: "/agentes",
  agentsAuthorize: "/agentes/autorizar",
} as const;

/**
 * Estado de navegación con el que una pantalla avisa que el cambio de dirección ocurre dentro de ella (elegir otra
 * conversación de la lista del chat, pasar de «nueva» a su id): el shell no mueve el foco al `h1`, como sí hace al llegar
 * a una pantalla distinta.
 */
export const KEEP_FOCUS = { keepFocus: true } as const;

export function keepsFocus(state: unknown): boolean {
  return (
    typeof state === "object" &&
    state !== null &&
    (state as { keepFocus?: unknown }).keepFocus === true
  );
}

/** Ruta de inicio de sesión con retorno a la ruta pedida. */
export function loginPath(returnUrl: string): string {
  return returnUrl === routes.home
    ? routes.login
    : `${routes.login}?returnUrl=${encodeURIComponent(returnUrl)}`;
}

const PENDING_FRAGMENT = "pastel.fragmento-pendiente";
const PENDING_FOR_MS = 10 * 60_000;

/**
 * Entrar con Google sale de la página y perdería el fragmento de la dirección (p. ej. una invitación). Se guarda en esta
 * pestaña hasta volver. El fragmento nunca se pone en la consulta: así no llega al servidor ni a sus registros.
 */
export function keepFragment(path: string, hash: string): void {
  try {
    window.sessionStorage.setItem(
      PENDING_FRAGMENT,
      JSON.stringify({ path, hash, at: Date.now() }),
    );
  } catch {
    // Sin almacenamiento, la persona vuelve a abrir su enlace.
  }
}

/** El fragmento guardado para esa ruta, si sigue vigente. */
export function pendingFragment(path: string): string | null {
  try {
    const saved: unknown = JSON.parse(
      window.sessionStorage.getItem(PENDING_FRAGMENT) ?? "null",
    );
    if (typeof saved !== "object" || saved === null) return null;
    const {
      path: wanted,
      hash,
      at,
    } = saved as { path?: unknown; hash?: unknown; at?: unknown };
    return wanted === path &&
      typeof hash === "string" &&
      hash.startsWith("#") &&
      typeof at === "number" &&
      Date.now() - at < PENDING_FOR_MS
      ? hash
      : null;
  } catch {
    return null;
  }
}

export function forgetFragment(): void {
  try {
    window.sessionStorage.removeItem(PENDING_FRAGMENT);
  } catch {
    // Nada que borrar.
  }
}
