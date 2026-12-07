import type { VideoProvider } from "../api/schemas";

/*
 * Segundo en que quedó cada video, para retomarlo al volver a la pieza o al flujo en vez de empezar de cero. Vive en
 * `sessionStorage`: dura lo que la pestaña, no sale del navegador y no dice nada de la persona (solo proveedor, identificador y
 * segundo). Se olvida al terminar el video.
 */
const STORAGE_KEY = "agora.video-positions";
const MAX_REMEMBERED = 30;
/** Antes de esto no vale la pena retomar: se empieza de cero. */
export const MIN_RESUME_SECONDS = 5;

type Positions = Record<string, number>;

const keyOf = (provider: VideoProvider, videoId: string) =>
  `${provider}:${videoId}`;

function load(): Positions {
  try {
    const raw = window.sessionStorage.getItem(STORAGE_KEY);
    const parsed: unknown = raw ? JSON.parse(raw) : {};
    if (typeof parsed !== "object" || parsed === null || Array.isArray(parsed))
      return {};
    const clean: Positions = {};
    for (const [key, value] of Object.entries(parsed))
      if (typeof value === "number" && Number.isFinite(value) && value > 0)
        clean[key] = Math.floor(value);
    return clean;
  } catch {
    return {};
  }
}

function save(positions: Positions) {
  try {
    window.sessionStorage.setItem(STORAGE_KEY, JSON.stringify(positions));
  } catch {
    // Sin almacenamiento (modo privado estricto o lleno): el video empezará de cero, nada más.
  }
}

/** Segundo desde el cual retomar, o `null` si no hay o es muy al inicio. */
export function videoResumeAt(
  provider: VideoProvider,
  videoId: string,
): number | null {
  const seconds = load()[keyOf(provider, videoId)];
  return seconds !== undefined && seconds >= MIN_RESUME_SECONDS
    ? seconds
    : null;
}

/** Anota el segundo actual (solo escribe si cambió el segundo entero). */
export function rememberVideoPosition(
  provider: VideoProvider,
  videoId: string,
  seconds: number,
) {
  if (!Number.isFinite(seconds) || seconds < 0) return;
  const key = keyOf(provider, videoId);
  const positions = load();
  const whole = Math.floor(seconds);
  if (positions[key] === whole) return;
  // El más reciente queda al final; se descartan los más viejos.
  delete positions[key];
  positions[key] = whole;
  const keys = Object.keys(positions);
  for (const old of keys.slice(0, Math.max(0, keys.length - MAX_REMEMBERED)))
    delete positions[old];
  save(positions);
}

/** Olvida el video (terminó): la próxima vez empieza de cero. */
export function forgetVideoPosition(provider: VideoProvider, videoId: string) {
  const positions = load();
  const key = keyOf(provider, videoId);
  if (!(key in positions)) return;
  delete positions[key];
  save(positions);
}

/** `m:ss` (o `h:mm:ss`) para el aviso «Continuar desde…». */
export function formatVideoTime(seconds: number): string {
  const total = Math.max(0, Math.floor(seconds));
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = String(total % 60).padStart(2, "0");
  return h > 0 ? `${h}:${String(m).padStart(2, "0")}:${s}` : `${m}:${s}`;
}
