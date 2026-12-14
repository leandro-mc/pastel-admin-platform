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
import { afterEach, describe, expect, it, vi } from "vitest";
import { SettingsForm } from "../../src/modules/asistente/components/SettingsForm";
import type { Settings } from "../../src/modules/asistente/api/schemas";

const state = vi.hoisted(() => ({
  post: vi.fn(),
  send: vi.fn(),
  notify: vi.fn(),
}));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return {
    ...actual,
    api: { ...actual.api, post: state.post, send: state.send },
  };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));

const providers = [
  { id: "gemini", label: "Gemini", defaultModel: "gemini-flash" },
  { id: "openai", label: "OpenAI", defaultModel: "gpt-x" },
  { id: "anthropic", label: "Anthropic", defaultModel: "claude-x" },
];

const configured: Settings = {
  configured: true,
  provider: "openai",
  model: "gpt-x",
  hasKey: true,
  providers,
};
const empty: Settings = {
  configured: false,
  provider: null,
  model: null,
  hasKey: false,
  providers,
};

function open(settings: Settings) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <SettingsForm settings={settings} />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const keyField = () => screen.getByLabelText("Clave del proveedor");

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("asistente · ajustes: la clave es de solo escritura", () => {
  it("nunca precarga ni muestra la clave: el campo está vacío, es de contraseña y sin autocompletar", () => {
    open(configured);
    const field = keyField() as HTMLInputElement;
    expect(field.value).toBe("");
    expect(field.type).toBe("password");
    expect(field.getAttribute("autocomplete")).toBe("off");
    // Solo se informa que hay una guardada.
    expect(screen.getByText("Clave guardada")).toBeVisible();
    expect(
      screen.getByText(/Déjalo vacío para conservar la clave guardada/),
    ).toBeVisible();
  });

  it("guarda sin enviar la clave cuando no se escribió una (el servidor conserva la guardada)", async () => {
    state.send.mockResolvedValue(undefined);
    open(configured);
    await userEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(state.send).toHaveBeenCalledTimes(1));
    expect(state.send).toHaveBeenCalledWith("PUT", "/api/asistente/settings", {
      provider: "openai",
      model: "gpt-x",
      apiKey: undefined,
    });
  });

  it("envía la clave escrita al guardar y vacía el campo después", async () => {
    state.send.mockResolvedValue(undefined);
    open(configured);
    await userEvent.type(keyField(), "sk-prueba-123");
    await userEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(state.send).toHaveBeenCalled());
    expect(state.send.mock.calls[0]![2]).toMatchObject({
      apiKey: "sk-prueba-123",
    });
    await waitFor(() =>
      expect((keyField() as HTMLInputElement).value).toBe(""),
    );
    expect(screen.queryByDisplayValue("sk-prueba-123")).toBeNull();
  });

  it("al cambiar de proveedor pide la clave de ese proveedor y no guarda sin ella", async () => {
    open(configured);
    await userEvent.selectOptions(screen.getByLabelText("Proveedor"), "gemini");
    expect(screen.getByLabelText("Modelo")).toHaveValue("gemini-flash");
    expect(screen.getByText(/Cambiaste de proveedor/)).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(
      await screen.findByText("Pega la clave de este proveedor."),
    ).toBeVisible();
    expect(state.send).not.toHaveBeenCalled();
  });

  it("sin configurar exige proveedor, modelo y clave antes de guardar", async () => {
    open(empty);
    expect(screen.getByText("Sin clave")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Elige un proveedor.")).toBeVisible();
    expect(screen.getByText("Indica un modelo.")).toBeVisible();
    expect(state.send).not.toHaveBeenCalled();
  });

  it("«Probar clave y cargar modelos» usa la clave escrita y ofrece los modelos, sin impedir escribir otro", async () => {
    state.post.mockResolvedValue({
      models: [
        { id: "gpt-a", label: "GPT A" },
        { id: "gpt-b", label: "GPT B" },
      ],
    });
    const { container } = open(configured);
    await userEvent.type(keyField(), "sk-otra");
    await userEvent.click(
      screen.getByRole("button", { name: "Probar clave y cargar modelos" }),
    );

    await waitFor(() => expect(state.post).toHaveBeenCalledTimes(1));
    expect(state.post.mock.calls[0]![0]).toBe("/api/asistente/settings/models");
    expect(state.post.mock.calls[0]![2]).toEqual({
      provider: "openai",
      apiKey: "sk-otra",
    });
    expect(await screen.findByText("2 modelos disponibles.")).toBeVisible();
    const options = Array.from(
      container.querySelectorAll("datalist option"),
    ).map((o) => o.getAttribute("value"));
    expect(options).toEqual(["gpt-a", "gpt-b"]);
    // Se puede escribir un modelo que no está en la lista.
    const model = screen.getByLabelText("Modelo");
    await userEvent.clear(model);
    await userEvent.type(model, "modelo-personalizado");
    expect(model).toHaveValue("modelo-personalizado");
  });

  it("probar con la clave guardada no envía ninguna; sin guardada ni escrita lo pide", async () => {
    state.post.mockResolvedValue({ models: [] });
    open(configured);
    await userEvent.click(
      screen.getByRole("button", { name: "Probar clave y cargar modelos" }),
    );
    await waitFor(() => expect(state.post).toHaveBeenCalled());
    expect(state.post.mock.calls[0]![2]).toEqual({
      provider: "openai",
      apiKey: undefined,
    });
    cleanup();

    open(empty);
    await userEvent.selectOptions(screen.getByLabelText("Proveedor"), "openai");
    await userEvent.click(
      screen.getByRole("button", { name: "Probar clave y cargar modelos" }),
    );
    expect(
      await screen.findByText("Pega una clave para probarla."),
    ).toBeVisible();
  });

  it("un error del proveedor al probar se explica sin mostrar nada de la respuesta del proveedor", async () => {
    const { ApiError } = await import("../../src/core/api");
    state.post.mockRejectedValue(
      new ApiError({
        status: 502,
        code: "asistente.provider.unauthorized",
        detail: "cuerpo ajeno",
      }),
    );
    open(configured);
    await userEvent.type(keyField(), "mala");
    await userEvent.click(
      screen.getByRole("button", { name: "Probar clave y cargar modelos" }),
    );
    expect(
      await screen.findByText(/Tu proveedor no aceptó la clave/),
    ).toBeVisible();
    expect(screen.queryByText(/cuerpo ajeno/)).toBeNull();
  });

  it("borrar la clave pide confirmación y llama al endpoint de borrado", async () => {
    state.send.mockResolvedValue(undefined);
    open(configured);
    await userEvent.click(screen.getByRole("button", { name: "Borrar clave" }));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText("¿Borrar tu clave?")).toBeVisible();
    expect(state.send).not.toHaveBeenCalled();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Borrar clave" }),
    );
    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "DELETE",
        "/api/asistente/settings/key",
      ),
    );
  });
});
