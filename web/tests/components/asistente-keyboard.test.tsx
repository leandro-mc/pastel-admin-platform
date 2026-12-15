import { act, cleanup, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ChatSession } from "../../src/modules/asistente/components/ChatSession";
import type { Settings } from "../../src/modules/asistente/api/schemas";
import { readKeyboardInset } from "../../src/modules/asistente/state/useKeyboardInset";

const state = vi.hoisted(() => ({ get: vi.fn() }));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return { ...actual, api: { ...actual.api, get: state.get } };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => vi.fn() }));

const settings: Settings = {
  configured: true,
  provider: "gemini",
  model: "m",
  hasKey: true,
  providers: [{ id: "gemini", label: "Google Gemini", defaultModel: "m" }],
};

class FakeViewport extends EventTarget {
  height = 800;
  offsetTop = 0;
  scale = 1;
  set(height: number, offsetTop = 0, scale = 1) {
    this.height = height;
    this.offsetTop = offsetTop;
    this.scale = scale;
    this.dispatchEvent(new Event("resize"));
  }
}

describe("asistente · teclado del celular (cálculo)", () => {
  it("sin viewport visual o sin teclado no tapa nada", () => {
    expect(readKeyboardInset(null, 800)).toEqual({
      gap: 0,
      covered: false,
      short: false,
    });
    expect(
      readKeyboardInset({ height: 800, offsetTop: 0, scale: 1 }, 800).covered,
    ).toBe(false);
  });

  it("con teclado, lo que tapa es lo que falta entre el diseño y lo visible", () => {
    expect(
      readKeyboardInset({ height: 450, offsetTop: 0, scale: 1 }, 800),
    ).toEqual({ gap: 350, covered: true, short: true });
    // El navegador desplazó el viewport visual para mostrar el campo.
    expect(
      readKeyboardInset({ height: 450, offsetTop: 100, scale: 1 }, 800),
    ).toMatchObject({ gap: 250, covered: true });
  });

  it("las barras del navegador y el zoom de pellizco no cuentan como teclado", () => {
    expect(
      readKeyboardInset({ height: 740, offsetTop: 0, scale: 1 }, 800).covered,
    ).toBe(false);
    expect(
      readKeyboardInset({ height: 400, offsetTop: 0, scale: 2 }, 800),
    ).toEqual({ gap: 0, covered: false, short: false });
  });
});

describe("asistente · teclado del celular (chat)", () => {
  let viewport: FakeViewport;

  beforeEach(() => {
    viewport = new FakeViewport();
    Object.defineProperty(window, "visualViewport", {
      configurable: true,
      value: viewport,
    });
    Object.defineProperty(window, "innerHeight", {
      configurable: true,
      value: 800,
    });
    vi.stubGlobal("requestAnimationFrame", (callback: FrameRequestCallback) => {
      callback(0);
      return 1;
    });
    vi.stubGlobal("cancelAnimationFrame", () => {});
    window.scrollTo = vi.fn();
    state.get.mockImplementation((path: string) =>
      path.endsWith("/scopes")
        ? Promise.resolve({ apps: [] })
        : Promise.reject(new Error("sin red")),
    );
  });
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    Reflect.deleteProperty(window, "visualViewport");
  });

  function open() {
    return render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter>
          <ChatSession
            scope="all"
            conversationId={null}
            settings={settings}
            onCreated={vi.fn()}
            onDeleted={vi.fn()}
            onOpenList={vi.fn()}
          />
        </MemoryRouter>
      </QueryClientProvider>,
    );
  }

  it("al abrir el teclado el compositor sube sobre él y se compacta; al cerrarlo vuelve", () => {
    open();
    const field = screen.getByRole("textbox", {
      name: "Mensaje para el asistente",
    });
    const bar = field.closest(".sticky") as HTMLElement;
    expect(bar.style.bottom).toBe("");
    expect(screen.getByText(/viaja a tu proveedor/)).toBeVisible();

    act(() => viewport.set(450));
    expect(bar.style.bottom).toBe("350px");
    expect(screen.queryByText(/viaja a tu proveedor/)).toBeNull();
    // Mantiene el final de la conversación a la vista.
    expect(window.scrollTo).toHaveBeenCalled();

    act(() => viewport.set(800));
    expect(bar.style.bottom).toBe("");
    expect(screen.getByText(/viaja a tu proveedor/)).toBeVisible();
  });

  it("no mueve nada si el navegador no tiene viewport visual", () => {
    Reflect.deleteProperty(window, "visualViewport");
    open();
    const field = screen.getByRole("textbox", {
      name: "Mensaje para el asistente",
    });
    expect((field.closest(".sticky") as HTMLElement).style.bottom).toBe("");
  });
});
