import {
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ChatSession } from "../../src/modules/asistente/components/ChatSession";
import type {
  ConversationDetail,
  Settings,
} from "../../src/modules/asistente/api/schemas";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  post: vi.fn(),
  stream: vi.fn(),
  notify: vi.fn(),
}));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return {
    ...actual,
    api: {
      ...actual.api,
      get: state.get,
      post: state.post,
      stream: state.stream,
    },
  };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));

const settings: Settings = {
  configured: true,
  provider: "openai",
  model: "gpt-x",
  hasKey: true,
  providers: [{ id: "openai", label: "OpenAI", defaultModel: "gpt-x" }],
};

/** Respuesta `text/event-stream` con los eventos indicados (partida en dos fragmentos para ejercitar el lector). */
function sse(events: [string, object][]): Response {
  const text = events
    .map(([name, data]) => `event: ${name}\ndata: ${JSON.stringify(data)}\n\n`)
    .join("");
  const bytes = new TextEncoder().encode(`: ping\n\n${text}`);
  const cut = Math.floor(bytes.length / 2);
  return new Response(
    new ReadableStream({
      start(controller) {
        controller.enqueue(bytes.slice(0, cut));
        controller.enqueue(bytes.slice(cut));
        controller.close();
      },
    }),
    { headers: { "Content-Type": "text/event-stream" } },
  );
}

const toolPart = {
  type: "tool" as const,
  toolCallId: "t1",
  name: "brisa_delete_task",
  label: "Eliminar tarea",
  module: "brisa",
  scope: "delete",
  arguments: { title: "Llamar al banco", force: true },
  status: "pending_confirmation" as const,
  actionId: "a1",
  expiresAt: new Date(Date.now() + 20 * 60_000).toISOString(),
  undoAvailable: false,
};

const pendingConversation: ConversationDetail = {
  id: "c1",
  scope: "brisa",
  title: "Borrar tarea",
  updatedAt: "2026-12-14T10:00:00Z",
  pendingActions: 1,
  messages: [
    {
      id: "u1",
      role: "user",
      createdAt: null,
      parts: [{ type: "text", text: "Borra la tarea del banco" }],
    },
    {
      id: "m1",
      role: "assistant",
      createdAt: null,
      parts: [{ type: "text", text: "Voy a **eliminar** la tarea." }, toolPart],
    },
  ],
};

function open(
  initial?: ConversationDetail,
  props: {
    conversationId?: string | null;
    onCreated?: (id: string) => void;
  } = {},
) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <ChatSession
          scope="brisa"
          conversationId={props.conversationId ?? initial?.id ?? null}
          initial={initial}
          settings={settings}
          onCreated={props.onCreated ?? vi.fn()}
          onDeleted={vi.fn()}
          onOpenList={vi.fn()}
        />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  window.scrollTo = vi.fn();
  // Por defecto no hay sincronización con el servidor al terminar un turno: se ve lo que llegó por el flujo.
  state.get.mockImplementation((path: string) =>
    path.endsWith("/scopes")
      ? Promise.resolve({ apps: [{ code: "brisa", name: "Brisa" }] })
      : Promise.reject(new Error("sin red")),
  );
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("asistente · tarjeta de confirmación", () => {
  it("al recargar muestra la acción pendiente con qué se afectará, sin ejecutarla", () => {
    open(pendingConversation);
    const card = screen.getByRole("group", { name: "Confirma esta acción" });
    expect(within(card).getByText(/Eliminar tarea/)).toBeVisible();
    expect(within(card).getByText("Llamar al banco")).toBeVisible();
    expect(within(card).getByText("Sí")).toBeVisible(); // force: true, legible
    expect(within(card).getByText(/Vence a las/)).toBeVisible();
    expect(screen.getByText("eliminar").tagName).toBe("STRONG");
    expect(state.stream).not.toHaveBeenCalled();
  });

  it("Confirmar envía «approve» a la acción y la conversación correctas y muestra el resultado", async () => {
    state.stream.mockResolvedValue(
      sse([
        ["action_resolved", { actionId: "a1", decision: "approve" }],
        [
          "tool_result",
          {
            toolCallId: "t1",
            outcome: "ok",
            summary: "Tarea eliminada",
            undoAvailable: true,
          },
        ],
        ["turn_start", { conversationId: "c1", messageId: "m2" }],
        ["text_delta", { messageId: "m2", text: "Listo, la eliminé." }],
        ["done", { stopReason: "end", pendingActions: 0 }],
      ]),
    );
    open(pendingConversation);

    await userEvent.click(screen.getByRole("button", { name: "Confirmar" }));

    expect(state.stream).toHaveBeenCalledTimes(1);
    const [path, body] = state.stream.mock.calls[0]!;
    expect(path).toBe("/api/asistente/conversations/c1/actions/a1/decision");
    expect(body).toEqual({ decision: "approve" });
    expect(await screen.findByText("Listo, la eliminé.")).toBeVisible();
    expect(screen.getByText("Tarea eliminada")).toBeVisible();
    expect(screen.getByRole("button", { name: "Deshacer" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Confirmar" })).toBeNull();
  });

  it("Cancelar envía «reject» y deja la acción cancelada sin tocar nada", async () => {
    state.stream.mockResolvedValue(
      sse([
        ["action_resolved", { actionId: "a1", decision: "reject" }],
        ["turn_start", { conversationId: "c1", messageId: "m2" }],
        ["text_delta", { messageId: "m2", text: "Entendido, no la borro." }],
        ["done", { stopReason: "end", pendingActions: 0 }],
      ]),
    );
    open(pendingConversation);

    await userEvent.click(screen.getByRole("button", { name: "Cancelar" }));

    const [path, body] = state.stream.mock.calls[0]!;
    expect(path).toBe("/api/asistente/conversations/c1/actions/a1/decision");
    expect(body).toEqual({ decision: "reject" });
    expect(await screen.findByText("Entendido, no la borro.")).toBeVisible();
    expect(screen.getByText("Cancelada")).toBeVisible();
    expect(screen.getByText(/No se hizo ningún cambio/)).toBeVisible();
  });

  it("Escape dentro de la tarjeta cancela (la salida segura)", async () => {
    state.stream.mockResolvedValue(
      sse([
        ["action_resolved", { actionId: "a1", decision: "reject" }],
        ["done", { stopReason: "end", pendingActions: 0 }],
      ]),
    );
    open(pendingConversation);
    screen.getByRole("button", { name: "Cancelar" }).focus();
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(state.stream).toHaveBeenCalledTimes(1));
    expect(state.stream.mock.calls[0]![1]).toEqual({ decision: "reject" });
  });

  it("una confirmación vencida no ofrece botones y lo dice", () => {
    const expired = structuredClone(pendingConversation);
    (expired.messages[1]!.parts[1] as { expiresAt: string }).expiresAt =
      new Date(Date.now() - 1000).toISOString();
    open(expired);
    expect(screen.getByText(/Esta confirmación venció/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Confirmar" })).toBeNull();
  });

  it("si el servidor responde que ya venció, la tarjeta pasa a vencida con un mensaje claro", async () => {
    const { ApiError } = await import("../../src/core/api");
    state.stream.mockRejectedValue(
      new ApiError({
        status: 409,
        code: "asistente.action.expired",
        detail: "x",
      }),
    );
    open(pendingConversation);
    await userEvent.click(screen.getByRole("button", { name: "Confirmar" }));
    expect(await screen.findByText(/La confirmación venció/)).toBeVisible();
    expect(screen.getByText("Venció")).toBeVisible();
  });
});

describe("asistente · enviar mensajes", () => {
  it("crea la conversación con el alcance de la app, transmite la respuesta y muestra la herramienta", async () => {
    const onCreated = vi.fn();
    state.post.mockResolvedValue({ id: "nueva" });
    state.stream.mockResolvedValue(
      sse([
        ["turn_start", { conversationId: "nueva", messageId: "m1" }],
        ["text_delta", { messageId: "m1", text: "Reviso tus tareas." }],
        [
          "tool_call",
          {
            toolCallId: "t9",
            name: "brisa_list_tasks",
            label: "Listar tareas",
            module: "brisa",
            scope: "read",
            arguments: { week: "actual" },
          },
        ],
        [
          "tool_result",
          {
            toolCallId: "t9",
            outcome: "ok",
            summary: "3 tareas",
            undoAvailable: false,
          },
        ],
        ["text_delta", { messageId: "m1", text: " Tienes **3** pendientes." }],
        ["title", { title: "Pendientes" }],
        ["done", { stopReason: "end", pendingActions: 0 }],
      ]),
    );
    open(undefined, { onCreated });

    const box = screen.getByRole("textbox", {
      name: "Mensaje para el asistente",
    });
    await userEvent.type(box, "¿Qué tengo pendiente?{Enter}");

    expect(state.post).toHaveBeenCalledWith(
      "/api/asistente/conversations",
      expect.anything(),
      { scope: "brisa" },
      expect.anything(),
    );
    expect(onCreated).toHaveBeenCalledWith("nueva");
    expect(state.stream.mock.calls[0]![0]).toBe(
      "/api/asistente/conversations/nueva/messages",
    );
    expect(state.stream.mock.calls[0]![1]).toEqual({
      text: "¿Qué tengo pendiente?",
    });
    expect(await screen.findByText("Listar tareas")).toBeVisible();
    expect(screen.getByText("3 tareas")).toBeVisible();
    expect(await screen.findByText("3", { selector: "strong" })).toBeVisible();
    expect(box).toHaveValue("");
  });

  it("al terminar el turno se sincroniza con el servidor, que es la verdad", async () => {
    state.post.mockResolvedValue({ id: "nueva" });
    state.stream.mockResolvedValue(
      sse([
        ["text_delta", { messageId: "m1", text: "Texto del flujo" }],
        ["done", { stopReason: "end", pendingActions: 0 }],
      ]),
    );
    state.get.mockImplementation((path: string) =>
      Promise.resolve(
        path.endsWith("/scopes")
          ? { apps: [] }
          : {
              ...pendingConversation,
              id: "nueva",
              title: "Título del servidor",
              pendingActions: 0,
              messages: [
                {
                  id: "u9",
                  role: "user",
                  createdAt: null,
                  parts: [{ type: "text", text: "Hola" }],
                },
                {
                  id: "m1",
                  role: "assistant",
                  createdAt: null,
                  parts: [{ type: "text", text: "Texto guardado" }],
                },
              ],
            },
      ),
    );
    open(undefined);
    await userEvent.type(screen.getByRole("textbox"), "Hola{Enter}");
    expect(await screen.findByText("Texto guardado")).toBeVisible();
    expect(
      screen.getByRole("heading", { name: "Título del servidor" }),
    ).toBeVisible();
    expect(screen.queryByText("Texto del flujo")).toBeNull();
  });

  it("Mayús + Enter agrega un salto de línea y no envía", async () => {
    open(undefined);
    const box = screen.getByRole("textbox", {
      name: "Mensaje para el asistente",
    });
    await userEvent.type(box, "línea 1{Shift>}{Enter}{/Shift}línea 2");
    expect(box).toHaveValue("línea 1\nlínea 2");
    expect(state.post).not.toHaveBeenCalled();
  });

  it("mientras responde no se puede enviar y «Detener» aborta la petición", async () => {
    let aborted = false;
    state.post.mockResolvedValue({ id: "nueva" });
    state.stream.mockImplementation(
      (_path: string, _body: unknown, options: { signal: AbortSignal }) =>
        Promise.resolve(
          new Response(
            new ReadableStream({
              start(controller) {
                options.signal.addEventListener("abort", () => {
                  aborted = true;
                  controller.error(new DOMException("Aborted", "AbortError"));
                });
              },
            }),
          ),
        ),
    );
    open(undefined);
    await userEvent.type(screen.getByRole("textbox"), "Hola{Enter}");

    const stop = await screen.findByRole("button", { name: "Detener" });
    expect(screen.queryByRole("button", { name: "Enviar" })).toBeNull();
    await userEvent.click(stop);

    await waitFor(() => expect(aborted).toBe(true));
    expect(await screen.findByRole("button", { name: "Enviar" })).toBeVisible();
    expect(screen.getByText("Detuviste la respuesta.")).toBeVisible();
  });

  it("si el servidor no acepta el mensaje (sin configurar) muestra el error con salida a Ajustes y conserva el texto", async () => {
    const { ApiError } = await import("../../src/core/api");
    state.post.mockRejectedValue(
      new ApiError({
        status: 409,
        code: "asistente.settings.not_configured",
        detail: "x",
      }),
    );
    open(undefined);
    const box = screen.getByRole("textbox");
    await userEvent.type(box, "Hola{Enter}");

    expect(
      await screen.findByText(/Aún no conectaste tu proveedor/),
    ).toBeVisible();
    expect(screen.getByRole("link", { name: "Ir a Ajustes" })).toHaveAttribute(
      "href",
      "/asistente/ajustes",
    );
    expect(box).toHaveValue("Hola");
  });

  it("ofrece ejemplos del alcance que se llenan en el compositor sin enviarse", async () => {
    open(undefined);
    await userEvent.click(
      screen.getByRole("button", {
        name: "Crea una tarea para mañana: llamar al banco",
      }),
    );
    expect(screen.getByRole("textbox")).toHaveValue(
      "Crea una tarea para mañana: llamar al banco",
    );
    expect(state.stream).not.toHaveBeenCalled();
  });

  it("«Deshacer» llama al endpoint de la herramienta y muestra el resultado", async () => {
    const done = structuredClone(pendingConversation);
    done.pendingActions = 0;
    done.messages[1]!.parts[1] = {
      ...toolPart,
      status: "ok",
      summary: "Tarea creada",
      undoAvailable: true,
      actionId: undefined,
      expiresAt: undefined,
    } as never;
    state.post.mockResolvedValue({ outcome: "ok", text: "Tarea restaurada." });
    open(done);

    await userEvent.click(screen.getByRole("button", { name: "Deshacer" }));

    expect(state.post).toHaveBeenCalledWith(
      "/api/asistente/conversations/c1/tool-calls/t1/undo",
      expect.anything(),
    );
    expect(await screen.findByText("Tarea restaurada.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Deshacer" })).toBeNull();
  });
});
