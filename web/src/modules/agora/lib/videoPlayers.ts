/*
 * Un solo video a la vez. Los reproductores de YouTube se controlan con mensajes entre ventanas (`enablejsapi=1`), sin
 * cargar ningún script externo: cuando uno empieza a sonar se pausan los demás, y solo se atienden mensajes de su origen.
 */
const ORIGIN = "https://www.youtube-nocookie.com";
const PLAYING = 1;

/** Reproductores abiertos y su último estado conocido. */
const players = new Map<HTMLIFrameElement, number>();

const send = (frame: HTMLIFrameElement, message: object) =>
  frame.contentWindow?.postMessage(JSON.stringify(message), ORIGIN);

const command = (frame: HTMLIFrameElement, func: string, args: unknown[] = []) =>
  send(frame, { event: "command", func, args });

export function pauseOtherPlayers(active?: HTMLIFrameElement) {
  for (const frame of players.keys()) {
    if (frame !== active) command(frame, "pauseVideo");
  }
}

/** Estado del reproductor que trae un mensaje de YouTube, o `null` si no habla de estados. */
export function playerStateOf(data: unknown): number | null {
  if (typeof data !== "string") return null;
  try {
    const message = JSON.parse(data) as { event?: string; info?: unknown };
    if (message.event === "onStateChange" && typeof message.info === "number") return message.info;
    if (message.event === "infoDelivery") {
      const state = (message.info as { playerState?: unknown } | null | undefined)?.playerState;
      return typeof state === "number" ? state : null;
    }
    return null;
  } catch {
    return null;
  }
}

function onMessage(event: MessageEvent) {
  if (event.origin !== ORIGIN) return;
  const state = playerStateOf(event.data);
  if (state === null) return;
  for (const [frame, previous] of players) {
    if (frame.contentWindow !== event.source) continue;
    players.set(frame, state);
    // Solo el paso a «reproduciendo» pausa a los demás: así un aviso repetido no pausa al que acaba de empezar.
    if (state === PLAYING && previous !== PLAYING) pauseOtherPlayers(frame);
    return;
  }
}

/** Registra un reproductor mientras está en pantalla. Devuelve cómo quitarlo. */
export function registerPlayer(frame: HTMLIFrameElement) {
  if (players.size === 0) window.addEventListener("message", onMessage);
  players.set(frame, -1);
  return () => {
    players.delete(frame);
    if (players.size === 0) window.removeEventListener("message", onMessage);
  };
}

/** Pide al reproductor que avise sus cambios de estado (al cargar el marco). */
export function listenToPlayer(frame: HTMLIFrameElement) {
  send(frame, { event: "listening", channel: "widget" });
  command(frame, "addEventListener", ["onStateChange"]);
}
