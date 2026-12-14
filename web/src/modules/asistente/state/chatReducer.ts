import type { ChatEvent } from "../api/events";
import type { TextPart, ToolPart } from "../api/schemas";
import {
  ensureLive,
  fromServer,
  isTool,
  settleRunning,
  settled,
  updateTools,
  withParts,
} from "./chatMessages";
import type {
  ChatAction,
  ChatMessage,
  ChatState,
  ServerMessages,
} from "./chatTypes";

export function initialChatState(init?: {
  messages?: ServerMessages;
  title?: string | null;
  pendingActions?: number;
}): ChatState {
  return {
    messages: init?.messages ? fromServer(init.messages) : [],
    phase: "idle",
    error: null,
    title: init?.title ?? null,
    usage: null,
    stopReason: null,
    pendingActions: init?.pendingActions ?? 0,
    liveId: null,
    counter: 0,
  };
}

function appendText(
  parts: ChatMessage["parts"],
  text: string,
): ChatMessage["parts"] {
  const last = parts[parts.length - 1];
  if (last?.type === "text")
    return [...parts.slice(0, -1), { ...last, text: last.text + text }];
  return [...parts, { type: "text", text } satisfies TextPart];
}

type ToolInfo = Pick<
  ToolPart,
  "toolCallId" | "name" | "label" | "module" | "scope"
> & { arguments?: unknown };

/** Agrega la herramienta al mensaje en curso o, si ya estaba (p. ej. tras `tool_call`), actualiza sus campos. */
function upsertTool(
  state: ChatState,
  info: ToolInfo,
  change: Partial<ToolPart>,
): ChatState {
  const exists = state.messages.some((message) =>
    message.parts.some(
      (part) => isTool(part) && part.toolCallId === info.toolCallId,
    ),
  );
  if (exists) {
    return {
      ...state,
      messages: updateTools(
        state.messages,
        (part) => part.toolCallId === info.toolCallId,
        (part) => ({ ...part, ...change }),
      ),
    };
  }
  const { state: live, index } = ensureLive(state, null);
  const part: ToolPart = {
    type: "tool",
    toolCallId: info.toolCallId,
    name: info.name,
    label: info.label,
    module: info.module,
    scope: info.scope,
    arguments: info.arguments,
    status: "running",
    undoAvailable: false,
    ...change,
  };
  return withParts(live, index, [...live.messages[index]!.parts, part]);
}

function onEvent(state: ChatState, event: ChatEvent): ChatState {
  switch (event.type) {
    case "turn_start":
      return ensureLive(state, event.messageId).state;
    case "text_delta": {
      const { state: live, index } = ensureLive(state, event.messageId);
      return withParts(
        live,
        index,
        appendText(live.messages[index]!.parts, event.text),
      );
    }
    case "tool_call":
      return upsertTool(state, event, {});
    case "confirmation_required":
      return upsertTool(state, event, {
        status: "pending_confirmation",
        actionId: event.actionId,
        expiresAt: event.expiresAt ?? undefined,
      });
    case "tool_result":
      return {
        ...state,
        messages: updateTools(
          state.messages,
          (part) => part.toolCallId === event.toolCallId,
          (part) => ({
            ...settled(part),
            status: event.outcome,
            summary: event.summary ?? undefined,
            undoAvailable: event.outcome === "ok" && event.undoAvailable,
          }),
        ),
      };
    case "action_resolved": {
      const status =
        event.decision === "reject"
          ? "rejected"
          : event.decision === "expired"
            ? "expired"
            : (event.outcome ?? "running");
      return {
        ...state,
        messages: updateTools(
          state.messages,
          (part) => part.actionId === event.actionId,
          (part) => ({ ...settled(part), status }),
        ),
      };
    }
    case "title":
      return { ...state, title: event.title };
    case "usage":
      return {
        ...state,
        usage: {
          inputTokens: event.inputTokens,
          outputTokens: event.outputTokens,
        },
      };
    case "error":
      return { ...state, error: { code: event.code, message: event.message } };
    case "done":
      return {
        ...state,
        phase: "idle",
        liveId: null,
        stopReason: event.stopReason,
        pendingActions: event.pendingActions,
        messages: settleRunning(state.messages),
      };
  }
}

/** Reductor puro del chat: toda la pantalla se dibuja desde este estado inmutable. */
export function chatReducer(state: ChatState, action: ChatAction): ChatState {
  switch (action.type) {
    case "hydrate":
      // Un flujo en curso es la verdad más reciente: no se pisa con una lectura anterior.
      if (state.phase === "streaming") return state;
      return {
        ...state,
        messages: fromServer(action.messages, state.messages),
        pendingActions: action.pendingActions,
        title: action.title ? action.title : state.title,
        liveId: null,
      };
    case "send": {
      const counter = state.counter + 1;
      const message: ChatMessage = {
        key: `local-${counter}`,
        id: `local-${counter}`,
        role: "user",
        parts: [{ type: "text", text: action.text }],
      };
      return {
        ...state,
        counter,
        phase: "streaming",
        error: null,
        stopReason: null,
        liveId: null,
        messages: [...state.messages, message],
      };
    }
    case "decide":
      return {
        ...state,
        phase: "streaming",
        error: null,
        stopReason: null,
        liveId: null,
        messages: updateTools(
          state.messages,
          (part) => part.actionId === action.actionId,
          (part) => ({ ...part, deciding: action.decision }),
        ),
      };
    case "event":
      return onEvent(state, action.event);
    case "fail": {
      let messages = settleRunning(state.messages);
      const last = messages[messages.length - 1];
      if (
        action.dropUnsent &&
        last?.role === "user" &&
        last.id.startsWith("local-")
      )
        messages = messages.slice(0, -1);
      if (action.expiredAction)
        messages = updateTools(
          messages,
          (part) => part.actionId === action.expiredAction,
          (part) => ({ ...part, status: "expired" }),
        );
      return {
        ...state,
        phase: "idle",
        liveId: null,
        error: action.error,
        messages,
      };
    }
    case "stop":
      return {
        ...state,
        phase: "idle",
        liveId: null,
        stopReason: "cancelled",
        messages: settleRunning(state.messages),
      };
    case "undo":
      return {
        ...state,
        messages: updateTools(
          state.messages,
          (part) => part.toolCallId === action.toolCallId,
          (part) => ({
            ...part,
            undoAvailable:
              action.state === "failed" ? part.undoAvailable : false,
            undo: { state: action.state, text: action.text },
          }),
        ),
      };
  }
}
