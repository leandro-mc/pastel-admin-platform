import type { ConversationDetail, MessagePart } from "../api/schemas";
import type { ChatEvent } from "../api/events";

/** Mensaje del chat. `key` es estable (React) aunque el servidor le ponga su id definitivo al sincronizar. */
export type ChatMessage = {
  key: string;
  id: string;
  role: "user" | "assistant";
  parts: MessagePart[];
  createdAt?: string;
};

export type ChatError = { code: string; message: string };

export type ChatState = {
  messages: ChatMessage[];
  /** `streaming` cubre tanto el turno de un mensaje como el que sigue a una decisión sobre una confirmación. */
  phase: "idle" | "streaming";
  error: ChatError | null;
  title: string | null;
  usage: { inputTokens: number; outputTokens: number } | null;
  stopReason: string | null;
  pendingActions: number;
  /** Mensaje del asistente que recibe lo que llega del flujo en curso. */
  liveId: string | null;
  counter: number;
};

export type ChatAction =
  | {
      type: "hydrate";
      /** Lectura de `GET /conversations/{id}`: la verdad del servidor, que reemplaza lo local. */
      messages: ServerMessages;
      title?: string | null;
      pendingActions: number;
    }
  | { type: "send"; text: string }
  | { type: "decide"; actionId: string; decision: "approve" | "reject" }
  | { type: "event"; event: ChatEvent }
  | {
      type: "fail";
      error: ChatError;
      /** El mensaje no llegó a guardarse: se quita de la lista para que la persona pueda reenviarlo. */
      dropUnsent?: boolean;
      /** La acción ya había vencido en el servidor. */
      expiredAction?: string;
    }
  | { type: "stop" }
  | {
      type: "undo";
      toolCallId: string;
      state: "working" | "done" | "failed";
      text?: string;
    };

export type ServerMessages = ConversationDetail["messages"];
