import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToolCard } from "../../src/modules/asistente/components/ToolCard";
import type { ToolPart } from "../../src/modules/asistente/api/schemas";

const state = vi.hoisted(() => ({ get: vi.fn() }));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return { ...actual, api: { ...actual.api, get: state.get } };
});

const part: ToolPart = {
  type: "tool",
  toolCallId: "t1",
  name: "brisa_list_tasks",
  label: "Listar tareas",
  module: "brisa",
  scope: "read",
  arguments: { status: "open" },
  status: "ok",
  summary: "7 elementos.",
  undoAvailable: false,
};

const items = Array.from({ length: 7 }, (_, index) => ({
  id: `0197a1b2-3c4d-7e5f-8a9b-0c1d2e3f4a${index}0`,
  title: `Tarea ${index + 1}`,
  dueDate: "2026-12-14",
  done: index === 0,
}));

function result(text: string, truncated = false) {
  state.get.mockImplementation((path: string) =>
    path.endsWith("/scopes")
      ? Promise.resolve({ apps: [{ code: "brisa", name: "Brisa" }] })
      : Promise.resolve({ toolCallId: "t1", result: text, truncated }),
  );
}

function show(overrides: Partial<ToolPart> = {}, conversationId = "c1") {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <ToolCard
        part={{ ...part, ...overrides }}
        conversationId={conversationId}
        onUndo={vi.fn()}
        busy={false}
      />
    </QueryClientProvider>,
  );
}

beforeEach(() => result("{}"));
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("asistente · paso del asistente", () => {
  it("muestra el paso en una línea y nunca un volcado de JSON como resumen", () => {
    const { container } = show({ summary: '{"id":"x","title":"Tarea"}' });
    expect(screen.getByText("Listar tareas")).toBeVisible();
    expect(screen.getByText("Brisa")).toBeVisible();
    expect(container.textContent).not.toContain('{"id"');
    expect(state.get).not.toHaveBeenCalledWith(
      expect.stringContaining("/tool-calls/"),
      expect.anything(),
      expect.anything(),
    );
  });

  it("muestra un resumen legible y el estado solo cuando no es «Listo»", () => {
    show({ status: "error", summary: "No se pudo listar." });
    expect(screen.getByText("No se pudo listar.")).toBeVisible();
    expect(screen.getByText("Con error")).toBeVisible();
  });

  it("sin conversación ni argumentos no ofrece «Ver datos»", () => {
    cleanup();
    const client = new QueryClient();
    render(
      <QueryClientProvider client={client}>
        <ToolCard
          part={{ ...part, arguments: undefined }}
          conversationId={null}
          onUndo={vi.fn()}
          busy={false}
        />
      </QueryClientProvider>,
    );
    expect(screen.queryByRole("button", { name: /Ver datos/ })).toBeNull();
  });

  it("«Ver datos» pide el resultado al abrir y lo muestra ordenado, sin JSON", async () => {
    result(JSON.stringify({ items, totalCount: 7 }));
    const user = userEvent.setup();
    const { container } = show();
    const toggle = screen.getByRole("button", { name: "Ver datos" });
    expect(toggle).toHaveAttribute("aria-expanded", "false");

    await user.click(toggle);

    expect(await screen.findByText("Tarea 1")).toBeVisible();
    expect(state.get).toHaveBeenCalledWith(
      "/api/asistente/conversations/c1/tool-calls/t1",
      expect.anything(),
      expect.anything(),
    );
    expect(screen.getByText("Lo que se pidió")).toBeVisible();
    expect(screen.getByText("Lo que se obtuvo")).toBeVisible();
    expect(screen.getAllByText("Vence").length).toBeGreaterThan(0);
    expect(screen.getAllByText(/14.*dic.*2026/i).length).toBeGreaterThan(0);
    expect(screen.getByText("Sí")).toBeVisible(); // done: true
    expect(container.textContent).not.toMatch(/[{}]|"title"/);
    // Se muestran 5 elementos y el resto se pide aparte.
    expect(screen.queryByText("Tarea 6")).toBeNull();
    await user.click(screen.getByRole("button", { name: "Mostrar más (2)" }));
    expect(screen.getByText("Tarea 7")).toBeVisible();
    expect(toggle).toHaveAttribute("aria-expanded", "true");
  });

  it("si el texto guardado no es JSON válido (recortado) lo muestra como texto y avisa", async () => {
    result('{"items":[{"title":"Tarea 1"', true);
    const user = userEvent.setup();
    show();
    await user.click(screen.getByRole("button", { name: "Ver datos" }));
    expect(await screen.findByText(/Tarea 1/)).toBeVisible();
    expect(
      screen.getByText("El resultado era muy largo y se muestra recortado."),
    ).toBeVisible();
  });

  it("un resultado recortado se recompone hasta lo último completo y avisa", async () => {
    result(
      '{"items":[{"title":"Compra del mes","amount":45000},{"title":"Gaso',
      true,
    );
    const user = userEvent.setup();
    const { container } = show();
    await user.click(screen.getByRole("button", { name: "Ver datos" }));
    expect(await screen.findByText("Compra del mes")).toBeVisible();
    expect(screen.getByText("Monto")).toBeVisible();
    expect(container.textContent).not.toMatch(/[{}]|"title"/);
    expect(
      screen.getByText("El resultado era muy largo y se muestra recortado."),
    ).toBeVisible();
  });

  it("si no hay datos guardados lo dice sin romper la tarjeta", async () => {
    state.get.mockImplementation((path: string) =>
      path.endsWith("/scopes")
        ? Promise.resolve({ apps: [] })
        : Promise.reject(new Error("404")),
    );
    const user = userEvent.setup();
    show();
    await user.click(screen.getByRole("button", { name: "Ver datos" }));
    await waitFor(() =>
      expect(
        screen.getByText("No hay datos guardados de este paso."),
      ).toBeVisible(),
    );
    expect(screen.getByText("Listar tareas")).toBeVisible();
  });
});
