import { describe, expect, it } from "vitest";
import type { ChatEvent } from "../../src/modules/asistente/api/events";
import type { ToolPart } from "../../src/modules/asistente/api/schemas";
import {
  chatReducer,
  initialChatState,
} from "../../src/modules/asistente/state/chatReducer";
import {
  isWaitingForModel,
  lastAssistantText,
} from "../../src/modules/asistente/state/chatMessages";
import type {
  ChatAction,
  ChatState,
} from "../../src/modules/asistente/state/chatTypes";

/** Congela el estado: si el reductor mutara algo, la prueba fallaría con un error de modo estricto. */
function freeze<T>(value: T): T {
  if (typeof value === "object" && value !== null && !Object.isFrozen(value)) {
    Object.freeze(value);
    Object.values(value).forEach(freeze);
  }
  return value;
}

function run(actions: ChatAction[], from = initialChatState()): ChatState {
  return actions.reduce(
    (state, action) => chatReducer(freeze(state), action),
    from,
  );
}

const ev = (event: ChatEvent): ChatAction => ({ type: "event", event });
const tools = (state: ChatState): ToolPart[] =>
  state.messages.flatMap((m) => m.parts.filter((p) => p.type === "tool"));

const call = {
  toolCallId: "t1",
  name: "brisa_create_task",
  label: "Crear tarea",
  module: "brisa",
  scope: "write",
  arguments: { title: "Llamar al banco" },
} as const;

describe("asistente · reductor del chat", () => {
  it("arma un turno completo: texto en pedazos, herramienta, resultado, texto y fin", () => {
    const state = run([
      { type: "send", text: "Crea una tarea" },
      ev({ type: "turn_start", conversationId: "c1", messageId: "m1" }),
      ev({ type: "text_delta", messageId: "m1", text: "Voy " }),
      ev({ type: "text_delta", messageId: "m1", text: "a crearla." }),
      ev({ type: "tool_call", ...call }),
      ev({
        type: "tool_result",
        toolCallId: "t1",
        outcome: "ok",
        summary: "Tarea creada",
        undoAvailable: true,
      }),
      ev({ type: "text_delta", messageId: "m1", text: "Listo." }),
      ev({ type: "title", title: "Crea una tarea" }),
      ev({ type: "usage", inputTokens: 10, outputTokens: 5 }),
      ev({ type: "done", stopReason: "end", pendingActions: 0 }),
    ]);

    expect(state.phase).toBe("idle");
    expect(state.title).toBe("Crea una tarea");
    expect(state.usage).toEqual({ inputTokens: 10, outputTokens: 5 });
    expect(state.messages.map((m) => m.role)).toEqual(["user", "assistant"]);
    const parts = state.messages[1]!.parts;
    expect(parts.map((p) => p.type)).toEqual(["text", "tool", "text"]);
    expect(parts[0]).toEqual({ type: "text", text: "Voy a crearla." });
    expect(parts[1]).toMatchObject({
      status: "ok",
      summary: "Tarea creada",
      undoAvailable: true,
    });
    expect(lastAssistantText(state.messages)).toBe("Voy a crearla.\nListo.");
  });

  it("no pierde lo ya recibido si un evento llega sin `turn_start` ni mensaje previo", () => {
    const state = run([
      ev({ type: "text_delta", messageId: "m9", text: "Hola" }),
      ev({ type: "tool_call", ...call }),
    ]);
    expect(state.messages).toHaveLength(1);
    expect(state.messages[0]).toMatchObject({ id: "m9", role: "assistant" });
    expect(tools(state)).toHaveLength(1);
  });

  it("deja la herramienta en espera cuando pide confirmación y termina el turno", () => {
    const state = run([
      { type: "send", text: "Borra la tarea" },
      ev({ type: "turn_start", conversationId: "c1", messageId: "m1" }),
      ev({
        type: "confirmation_required",
        ...call,
        name: "brisa_delete_task",
        label: "Eliminar tarea",
        scope: "delete",
        actionId: "a1",
        expiresAt: "2026-12-14T20:00:00Z",
      }),
      ev({
        type: "done",
        stopReason: "pending_confirmation",
        pendingActions: 1,
      }),
    ]);
    expect(state.pendingActions).toBe(1);
    expect(state.phase).toBe("idle");
    expect(tools(state)[0]).toMatchObject({
      status: "pending_confirmation",
      actionId: "a1",
      expiresAt: "2026-12-14T20:00:00Z",
    });
  });

  it("aprobar: marca la decisión en curso y, con el resultado, la herramienta queda ejecutada", () => {
    const pending = run([
      ev({ type: "turn_start", conversationId: "c1", messageId: "m1" }),
      ev({
        type: "confirmation_required",
        ...call,
        actionId: "a1",
        expiresAt: null,
      }),
      ev({
        type: "done",
        stopReason: "pending_confirmation",
        pendingActions: 1,
      }),
    ]);
    const deciding = run(
      [{ type: "decide", actionId: "a1", decision: "approve" }],
      pending,
    );
    expect(deciding.phase).toBe("streaming");
    expect(tools(deciding)[0]).toMatchObject({ deciding: "approve" });

    const done = run(
      [
        ev({ type: "action_resolved", actionId: "a1", decision: "approve" }),
        ev({
          type: "tool_result",
          toolCallId: "t1",
          outcome: "ok",
          summary: "Hecho",
          undoAvailable: false,
        }),
        ev({ type: "turn_start", conversationId: "c1", messageId: "m2" }),
        ev({ type: "text_delta", messageId: "m2", text: "Eliminada." }),
        ev({ type: "done", stopReason: "end", pendingActions: 0 }),
      ],
      deciding,
    );
    expect(tools(done)[0]).toMatchObject({ status: "ok", summary: "Hecho" });
    expect(tools(done)[0]!.deciding).toBeUndefined();
    expect(done.messages.at(-1)).toMatchObject({ id: "m2" });
  });

  it("rechazar y vencer dejan la herramienta cancelada o vencida", () => {
    const base = run([
      ev({
        type: "confirmation_required",
        ...call,
        actionId: "a1",
        expiresAt: null,
      }),
      ev({
        type: "confirmation_required",
        ...call,
        toolCallId: "t2",
        actionId: "a2",
        expiresAt: null,
      }),
    ]);
    const after = run(
      [
        ev({ type: "action_resolved", actionId: "a1", decision: "reject" }),
        ev({ type: "action_resolved", actionId: "a2", decision: "expired" }),
      ],
      base,
    );
    expect(tools(after).map((t) => t.status)).toEqual(["rejected", "expired"]);
  });

  it("un error previo a abrir el flujo quita el mensaje no guardado para poder reenviarlo", () => {
    const state = run([
      { type: "send", text: "Hola" },
      {
        type: "fail",
        error: { code: "asistente.settings.not_configured", message: "x" },
        dropUnsent: true,
      },
    ]);
    expect(state.messages).toEqual([]);
    expect(state.phase).toBe("idle");
    expect(state.error?.code).toBe("asistente.settings.not_configured");
  });

  it("un corte a mitad de turno conserva lo recibido y marca como interrumpido lo que seguía ejecutándose", () => {
    const state = run([
      { type: "send", text: "Hola" },
      ev({ type: "text_delta", messageId: "m1", text: "Pensando" }),
      ev({ type: "tool_call", ...call }),
      {
        type: "fail",
        error: { code: "client.interrupted", message: "x" },
        dropUnsent: false,
      },
    ]);
    expect(state.messages).toHaveLength(2);
    expect(tools(state)[0]!.status).toBe("interrupted");
    expect(lastAssistantText(state.messages)).toBe("Pensando");
  });

  it("Detener deja el texto parcial y no es un error", () => {
    const state = run([
      { type: "send", text: "Hola" },
      ev({ type: "text_delta", messageId: "m1", text: "Parc" }),
      { type: "stop" },
    ]);
    expect(state.phase).toBe("idle");
    expect(state.error).toBeNull();
    expect(state.stopReason).toBe("cancelled");
    expect(lastAssistantText(state.messages)).toBe("Parc");
  });

  it("sincronizar con el servidor reemplaza lo local, conserva las claves de React y no pisa un flujo en curso", () => {
    const local = run([
      { type: "send", text: "Hola" },
      ev({ type: "text_delta", messageId: "m1", text: "Qué tal" }),
      ev({ type: "done", stopReason: "end", pendingActions: 0 }),
    ]);
    const keys = local.messages.map((m) => m.key);
    const server = [
      {
        id: "u-real",
        role: "user" as const,
        createdAt: null,
        parts: [{ type: "text" as const, text: "Hola" }],
      },
      {
        id: "m1",
        role: "assistant" as const,
        createdAt: null,
        parts: [{ type: "text" as const, text: "Qué tal" }],
      },
    ];
    const synced = chatReducer(local, {
      type: "hydrate",
      messages: server,
      title: "Hola",
      pendingActions: 0,
    });
    expect(synced.messages.map((m) => m.id)).toEqual(["u-real", "m1"]);
    expect(synced.messages.map((m) => m.key)).toEqual(keys);
    expect(synced.title).toBe("Hola");

    const streaming = run([{ type: "send", text: "Otra" }], local);
    expect(
      chatReducer(streaming, {
        type: "hydrate",
        messages: [],
        pendingActions: 0,
      }),
    ).toBe(streaming);
  });

  it("«Deshacer» marca el estado local y no vuelve a ofrecerse", () => {
    const state = run([
      ev({ type: "tool_call", ...call }),
      ev({
        type: "tool_result",
        toolCallId: "t1",
        outcome: "ok",
        summary: "",
        undoAvailable: true,
      }),
      { type: "undo", toolCallId: "t1", state: "working" },
      { type: "undo", toolCallId: "t1", state: "done", text: "Se deshizo." },
    ]);
    expect(tools(state)[0]).toMatchObject({
      undoAvailable: false,
      undo: { state: "done", text: "Se deshizo." },
    });
  });

  it("indica que se espera al modelo solo cuando no hay nada moviéndose a la vista", () => {
    const sent = run([{ type: "send", text: "Hola" }]);
    expect(isWaitingForModel(sent)).toBe(true);
    const typing = run(
      [ev({ type: "text_delta", messageId: "m1", text: "Ho" })],
      sent,
    );
    expect(isWaitingForModel(typing)).toBe(false);
    const working = run([ev({ type: "tool_call", ...call })], sent);
    expect(isWaitingForModel(working)).toBe(false);
    const between = run(
      [
        ev({
          type: "tool_result",
          toolCallId: "t1",
          outcome: "ok",
          summary: "",
          undoAvailable: false,
        }),
      ],
      working,
    );
    expect(isWaitingForModel(between)).toBe(true);
    expect(
      isWaitingForModel(
        run(
          [ev({ type: "done", stopReason: "end", pendingActions: 0 })],
          between,
        ),
      ),
    ).toBe(false);
  });
});
