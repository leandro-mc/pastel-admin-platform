import type { MessagePart, ToolPart } from "../api/schemas";
import type { ChatMessage, ChatState, ServerMessages } from "./chatTypes";

export const isTool = (part: MessagePart): part is ToolPart =>
  part.type === "tool";

/** Mensajes del servidor como los usa la pantalla; conserva las claves de React por posición si el rol coincide. */
export function fromServer(
  messages: ServerMessages,
  previous: readonly ChatMessage[] = [],
): ChatMessage[] {
  const undo = new Map<string, NonNullable<ToolPart["undo"]>>();
  for (const message of previous)
    for (const part of message.parts)
      if (isTool(part) && part.undo) undo.set(part.toolCallId, part.undo);

  return messages.map((message, index) => {
    const before = previous[index];
    const key = before?.role === message.role ? before.key : message.id;
    return {
      key,
      id: message.id,
      role: message.role,
      createdAt: message.createdAt ?? undefined,
      parts: message.parts.map((part) => {
        const kept = isTool(part) ? undo.get(part.toolCallId) : undefined;
        return kept && isTool(part) ? { ...part, undo: kept } : part;
      }),
    };
  });
}

/** La misma herramienta sin la marca de «decisión en curso». */
export function settled(part: ToolPart): ToolPart {
  const next = { ...part };
  delete next.deciding;
  return next;
}

/** Cambia las herramientas que cumplan `match`; los mensajes que no cambian conservan su identidad. */
export function updateTools(
  messages: readonly ChatMessage[],
  match: (part: ToolPart) => boolean,
  change: (part: ToolPart) => ToolPart,
): ChatMessage[] {
  return messages.map((message) => {
    if (!message.parts.some((part) => isTool(part) && match(part)))
      return message;
    return {
      ...message,
      parts: message.parts.map((part) =>
        isTool(part) && match(part) ? change(part) : part,
      ),
    };
  });
}

/** Las herramientas que seguían «ejecutando» cuando el flujo terminó o se cortó quedan como interrumpidas. */
export function settleRunning(messages: readonly ChatMessage[]): ChatMessage[] {
  const result = updateTools(
    messages,
    (part) => part.status === "running" || part.deciding !== undefined,
    (part) => ({
      ...settled(part),
      status: part.status === "running" ? "interrupted" : part.status,
    }),
  );
  return result.filter(
    (message) => message.role === "user" || message.parts.length > 0,
  );
}

/** Mensaje que recibe el texto o las herramientas nuevas; si no existe, lo crea al final. */
export function ensureLive(
  state: ChatState,
  id: string | null,
): { state: ChatState; index: number } {
  const wanted = id ?? state.liveId;
  const found = state.messages.findIndex(
    (message) => message.role === "assistant" && message.id === wanted,
  );
  if (found >= 0) return { state: { ...state, liveId: wanted }, index: found };
  const last = state.messages.length - 1;
  if (id === null && last >= 0 && state.messages[last]!.role === "assistant")
    return {
      state: { ...state, liveId: state.messages[last]!.id },
      index: last,
    };
  const counter = state.counter + 1;
  const created: ChatMessage = {
    key: `live-${counter}`,
    id: id ?? `live-${counter}`,
    role: "assistant",
    parts: [],
  };
  return {
    state: {
      ...state,
      counter,
      liveId: created.id,
      messages: [...state.messages, created],
    },
    index: state.messages.length,
  };
}

export function withParts(
  state: ChatState,
  index: number,
  parts: MessagePart[],
): ChatState {
  return {
    ...state,
    messages: state.messages.map((message, i) =>
      i === index ? { ...message, parts } : message,
    ),
  };
}

/** Texto del último mensaje del asistente (para anunciarlo a un lector de pantalla). */
export function lastAssistantText(messages: readonly ChatMessage[]): string {
  for (let i = messages.length - 1; i >= 0; i--) {
    const message = messages[i]!;
    if (message.role !== "assistant") return "";
    const text = message.parts
      .filter((part) => part.type === "text")
      .map((part) => part.text)
      .join("\n")
      .trim();
    if (text) return text;
  }
  return "";
}

/** ¿Se espera al modelo sin que haya algo a la vista que se esté moviendo (texto o una herramienta en curso)? */
export function isWaitingForModel(state: ChatState): boolean {
  if (state.phase !== "streaming") return false;
  const last = state.messages[state.messages.length - 1];
  if (!last || last.role === "user") return true;
  const part = last.parts[last.parts.length - 1];
  if (!part) return true;
  if (part.type === "text") return false;
  return part.status !== "running" && part.status !== "pending_confirmation";
}
