import type { VideoProvider } from "../api/schemas";

/*
 * Un solo video a la vez. Cada reproductor se controla con mensajes entre ventanas, sin cargar scripts externos: cuando uno
 * empieza a sonar se pausan los demás, y solo se atienden mensajes del marco y del origen que corresponden.
 */
type Signal = "ready" | "playing" | "idle";

type Protocol = {
  origin: string;
  pause: unknown;
  /** Mensajes para que el reproductor avise sus cambios de estado. */
  listen: unknown[];
  read: (message: Record<string, unknown>) => Signal | null;
};

const youTubeCommand = (func: string, args: unknown[] = []) =>
  JSON.stringify({ event: "command", func, args });
const stateSignal = (state: unknown): Signal | null =>
  typeof state === "number" ? (state === 1 ? "playing" : "idle") : null;

const protocols: Record<VideoProvider, Protocol> = {
  youTube: {
    origin: "https://www.youtube-nocookie.com",
    pause: youTubeCommand("pauseVideo"),
    listen: [
      JSON.stringify({ event: "listening", channel: "widget" }),
      youTubeCommand("addEventListener", ["onStateChange"]),
    ],
    read: (m) => {
      if (m.event === "onStateChange") return stateSignal(m.info);
      if (m.event === "infoDelivery")
        return stateSignal(
          (m.info as { playerState?: unknown } | null)?.playerState,
        );
      return null;
    },
  },
  vimeo: {
    origin: "https://player.vimeo.com",
    pause: { method: "pause" },
    listen: ["play", "pause", "ended"].map((value) => ({
      method: "addEventListener",
      value,
    })),
    read: (m) => {
      if (m.event === "ready") return "ready";
      if (m.event === "play") return "playing";
      return m.event === "pause" || m.event === "ended" ? "idle" : null;
    },
  },
  tikTok: {
    origin: "https://www.tiktok.com",
    pause: { type: "pause", "x-tiktok-player": true },
    listen: [],
    read: (m) =>
      m["x-tiktok-player"] === true && m.type === "onStateChange"
        ? stateSignal(m.value)
        : null,
  },
};

/** Reproductores abiertos: proveedor y si estaba sonando. */
const players = new Map<
  HTMLIFrameElement,
  { provider: VideoProvider; playing: boolean }
>();

const post = (
  frame: HTMLIFrameElement,
  provider: VideoProvider,
  message: unknown,
) => frame.contentWindow?.postMessage(message, protocols[provider].origin);

export function pauseOtherPlayers(active?: HTMLIFrameElement) {
  for (const [frame, player] of players) {
    if (frame !== active)
      post(frame, player.provider, protocols[player.provider].pause);
  }
}

/** Lo que dice un mensaje de un proveedor (llega como texto JSON o como objeto), o `null` si no habla de la reproducción. */
export function playerSignalOf(
  provider: VideoProvider,
  data: unknown,
): Signal | null {
  try {
    const message: unknown = typeof data === "string" ? JSON.parse(data) : data;
    return typeof message === "object" && message !== null
      ? protocols[provider].read(message as Record<string, unknown>)
      : null;
  } catch {
    return null;
  }
}

function onMessage(event: MessageEvent) {
  for (const [frame, player] of players) {
    if (
      frame.contentWindow !== event.source ||
      event.origin !== protocols[player.provider].origin
    )
      continue;
    const signal = playerSignalOf(player.provider, event.data);
    if (signal === "ready") listenToPlayer(frame);
    if (signal === "playing" || signal === "idle") {
      // Solo el paso a «reproduciendo» pausa a los demás: así un aviso repetido no pausa al que acaba de empezar.
      const started = signal === "playing" && !player.playing;
      player.playing = signal === "playing";
      if (started) pauseOtherPlayers(frame);
    }
    return;
  }
}

/** Registra un reproductor mientras está en pantalla. Devuelve cómo quitarlo. */
export function registerPlayer(
  frame: HTMLIFrameElement,
  provider: VideoProvider,
) {
  if (players.size === 0) window.addEventListener("message", onMessage);
  players.set(frame, { provider, playing: false });
  return () => {
    players.delete(frame);
    if (players.size === 0) window.removeEventListener("message", onMessage);
  };
}

/** Pide al reproductor que avise sus cambios de estado (al cargar el marco o cuando dice que está listo). */
export function listenToPlayer(frame: HTMLIFrameElement) {
  const player = players.get(frame);
  if (player)
    for (const message of protocols[player.provider].listen)
      post(frame, player.provider, message);
}
