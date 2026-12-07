import type { VideoProvider } from "../api/schemas";
import { forgetVideoPosition, rememberVideoPosition } from "./videoPositions";

/*
 * Un solo video a la vez. Cada reproductor se controla con mensajes entre ventanas, sin cargar scripts externos: cuando uno
 * empieza a sonar se pausan los demás, y solo se atienden mensajes del marco y del origen que corresponden. De YouTube y Vimeo
 * también se anota el segundo en que va (para retomarlo al volver); TikTok no lo informa.
 */
type Signal = "ready" | "playing" | "idle";

type Protocol = {
  origin: string;
  pause: unknown;
  /** Mensajes para que el reproductor avise sus cambios de estado. */
  listen: unknown[];
  read: (message: Record<string, unknown>) => Signal | null;
  /** Avance de la reproducción: segundo actual o fin del video. */
  progress: (message: Record<string, unknown>) => Progress | null;
};

type Progress = { seconds: number } | { ended: true };

const secondsOf = (value: unknown): Progress | null =>
  typeof value === "number" && Number.isFinite(value)
    ? { seconds: value }
    : null;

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
    progress: (m) => {
      if (m.event === "onStateChange")
        return m.info === 0 ? { ended: true } : null;
      if (m.event !== "infoDelivery") return null;
      const info = m.info as {
        currentTime?: unknown;
        playerState?: unknown;
      } | null;
      return info?.playerState === 0
        ? { ended: true }
        : secondsOf(info?.currentTime);
    },
  },
  vimeo: {
    origin: "https://player.vimeo.com",
    pause: { method: "pause" },
    listen: ["play", "pause", "ended", "timeupdate"].map((value) => ({
      method: "addEventListener",
      value,
    })),
    read: (m) => {
      if (m.event === "ready") return "ready";
      if (m.event === "play") return "playing";
      return m.event === "pause" || m.event === "ended" ? "idle" : null;
    },
    progress: (m) => {
      if (m.event === "ended") return { ended: true };
      return m.event === "timeupdate"
        ? secondsOf((m.data as { seconds?: unknown } | null)?.seconds)
        : null;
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
    progress: () => null,
  },
};

/** Reproductores abiertos: proveedor, video y si estaba sonando. */
const players = new Map<
  HTMLIFrameElement,
  { provider: VideoProvider; videoId: string; playing: boolean }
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
  const message = parse(data);
  return message ? protocols[provider].read(message) : null;
}

/** El avance que informa un mensaje (segundo actual o fin), o `null`. */
export function playerProgressOf(
  provider: VideoProvider,
  data: unknown,
): Progress | null {
  const message = parse(data);
  return message ? protocols[provider].progress(message) : null;
}

function parse(data: unknown): Record<string, unknown> | null {
  try {
    const message: unknown = typeof data === "string" ? JSON.parse(data) : data;
    return typeof message === "object" && message !== null
      ? (message as Record<string, unknown>)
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
    const progress = playerProgressOf(player.provider, event.data);
    if (progress && "ended" in progress)
      forgetVideoPosition(player.provider, player.videoId);
    else if (progress)
      rememberVideoPosition(player.provider, player.videoId, progress.seconds);
    return;
  }
}

/** Registra un reproductor mientras está en pantalla. Devuelve cómo quitarlo. */
export function registerPlayer(
  frame: HTMLIFrameElement,
  provider: VideoProvider,
  videoId: string,
) {
  if (players.size === 0) window.addEventListener("message", onMessage);
  players.set(frame, { provider, videoId, playing: false });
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
