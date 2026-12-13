import {
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Component as AgentsPage } from "../../src/modules/identity/agents/AgentsPage";
import { Component as AuthorizePage } from "../../src/modules/identity/agents/AuthorizePage";
import {
  external,
  safeRedirect,
} from "../../src/modules/identity/agents/safeRedirect";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  post: vi.fn(),
  put: vi.fn(),
  send: vi.fn(),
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
      put: state.put,
      send: state.send,
    },
  };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));

const AUTHORIZE_URL =
  "/agentes/autorizar?client_id=pastel_abc&redirect_uri=https%3A%2F%2Fclaude.ai%2Fapi%2Fmcp%2Fauth_callback&response_type=code&code_challenge=c&code_challenge_method=S256&state=xyz&scope=huella%3Aread%20huella%3Awrite&resource=https%3A%2F%2Fpastel.example%2Fmcp%2Fhuella&extra=ignorado";

const preview = {
  client: {
    name: "Claude",
    redirectHost: "claude.ai",
    redirectUri: "https://claude.ai/api/mcp/auth_callback",
  },
  module: { code: "huella", name: "Huella" },
  scopes: [
    {
      scope: "read",
      description: "Consultar su perfil.",
      allowed: true,
      selected: true,
      requested: true,
    },
    {
      scope: "write",
      description: "Crear y editar.",
      allowed: true,
      selected: true,
      requested: true,
    },
    {
      scope: "delete",
      description: "Eliminar.",
      allowed: true,
      selected: false,
      requested: false,
    },
  ],
};

function renderPage(path: string, page: ReactNode) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>{page}</MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  for (const mock of Object.values(state)) mock.mockReset();
  vi.spyOn(external, "go").mockImplementation(() => undefined);
});
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe("safeRedirect", () => {
  it("acepta https, http en el equipo local y el esquema propio de una aplicación", () => {
    expect(safeRedirect("https://claude.ai/cb?code=1")).toBe(
      "https://claude.ai/cb?code=1",
    );
    expect(safeRedirect("http://127.0.0.1:5000/cb?code=1")).toContain(
      "127.0.0.1:5000",
    );
    expect(safeRedirect("cursor://anysphere.cursor/mcp?code=1")).not.toBeNull();
  });

  it("rechaza lo que ejecuta contenido o no es seguro", () => {
    for (const bad of [
      "javascript:alert(1)",
      "data:text/html,x",
      "file:///etc/passwd",
      "http://evil.example/cb",
      "https://user:pw@claude.ai/cb",
      "https://claude.ai/cb#x",
      "/relativa",
      "",
    ]) {
      expect(safeRedirect(bad), bad).toBeNull();
    }
  });
});

describe("pantalla de aprobación /agentes/autorizar", () => {
  it("muestra quién pide acceso, avisa que el nombre no está verificado y no marca «Eliminar»", async () => {
    state.get.mockResolvedValue(preview);
    renderPage(AUTHORIZE_URL, <AuthorizePage />);

    expect(
      await screen.findByRole("heading", { level: 1, name: /Huella/ }),
    ).toBeVisible();
    expect(screen.getByText(/«Claude»/)).toBeVisible();
    expect(screen.getByText(/Volverá a claude\.ai/)).toBeVisible();
    expect(screen.getByText(/no lo verifica|no verifica/i)).toBeVisible();

    expect(screen.getByRole("checkbox", { name: /Leer/ })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: /Leer/ })).toBeDisabled();
    expect(
      screen.getByRole("checkbox", { name: /Crear y editar/ }),
    ).toBeChecked();
    expect(
      screen.getByRole("checkbox", { name: /Eliminar/ }),
    ).not.toBeChecked();

    // Solo se reenvían al servidor los parámetros OAuth conocidos.
    const path = state.get.mock.calls[0]?.[0] as string;
    expect(path).toContain("client_id=pastel_abc");
    expect(path).not.toContain("extra");
  });

  it("autoriza con los permisos elegidos y vuelve a la aplicación del agente", async () => {
    state.get.mockResolvedValue(preview);
    state.post.mockResolvedValue({
      redirectUrl:
        "https://claude.ai/api/mcp/auth_callback?code=pst_c_x&state=xyz",
    });
    renderPage(AUTHORIZE_URL, <AuthorizePage />);
    const user = userEvent.setup();

    await user.click(
      await screen.findByRole("checkbox", { name: /Crear y editar/ }),
    );
    await user.click(screen.getByRole("button", { name: "Autorizar" }));

    await waitFor(() => expect(state.post).toHaveBeenCalledTimes(1));
    const [path, , body] = state.post.mock.calls[0] as [
      string,
      unknown,
      { approve: boolean; scopes: string[]; request: Record<string, string> },
    ];
    expect(path).toBe("/api/agents/authorize");
    expect(body.approve).toBe(true);
    expect(body.scopes).toEqual(["read"]);
    expect(body.request.client_id).toBe("pastel_abc");
    expect(body.request.state).toBe("xyz");
    await waitFor(() =>
      expect(external.go).toHaveBeenCalledWith(
        "https://claude.ai/api/mcp/auth_callback?code=pst_c_x&state=xyz",
      ),
    );
  });

  it("«Eliminar» solo se concede si la persona lo marca", async () => {
    state.get.mockResolvedValue(preview);
    state.post.mockResolvedValue({
      redirectUrl: "https://claude.ai/cb?code=1",
    });
    renderPage(AUTHORIZE_URL, <AuthorizePage />);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("checkbox", { name: /Eliminar/ }));
    await user.click(screen.getByRole("button", { name: "Autorizar" }));
    await waitFor(() => expect(state.post).toHaveBeenCalled());
    expect(
      (state.post.mock.calls[0]?.[2] as { scopes: string[] }).scopes,
    ).toEqual(["read", "write", "delete"]);
  });

  it("cancelar envía el rechazo y no concede nada", async () => {
    state.get.mockResolvedValue(preview);
    state.post.mockResolvedValue({
      redirectUrl: "https://claude.ai/cb?error=access_denied&state=xyz",
    });
    renderPage(AUTHORIZE_URL, <AuthorizePage />);

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Cancelar" }));
    await waitFor(() => expect(state.post).toHaveBeenCalled());
    expect(
      (state.post.mock.calls[0]?.[2] as { approve: boolean }).approve,
    ).toBe(false);
  });

  it("no sale de Pastel si el servidor devuelve una dirección insegura", async () => {
    state.get.mockResolvedValue(preview);
    state.post.mockResolvedValue({ redirectUrl: "javascript:alert(1)" });
    renderPage(AUTHORIZE_URL, <AuthorizePage />);

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Autorizar" }));
    await waitFor(() => expect(state.notify).toHaveBeenCalled());
    expect(external.go).not.toHaveBeenCalled();
  });

  it("una solicitud inválida muestra el motivo y no ofrece autorizar", async () => {
    const { ApiError } = await import("../../src/core/api/errors");
    state.get.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "agents.authorize.invalid",
        detail: "La dirección de retorno no coincide con la registrada.",
      }),
    );
    renderPage(AUTHORIZE_URL, <AuthorizePage />);

    expect(
      await screen.findByText(/no coincide con la registrada/),
    ).toBeVisible();
    expect(
      screen.queryByRole("button", { name: "Autorizar" }),
    ).not.toBeInTheDocument();
  });
});

const overview = {
  servers: [
    {
      code: "huella",
      name: "Huella",
      url: "https://pastel.example/mcp/huella",
      canConnect: true,
      scopes: [
        { scope: "read", description: "Leer.", allowed: true },
        { scope: "write", description: "Editar.", allowed: true },
        { scope: "delete", description: "Eliminar.", allowed: true },
      ],
    },
  ],
  grants: [
    {
      id: "g1",
      clientName: "Claude",
      redirectHost: "claude.ai",
      module: "huella",
      scopes: ["read", "write"],
      createdAt: "2026-12-10T10:00:00Z",
      lastUsedAt: null,
      expiresAt: "2027-06-08T10:00:00Z",
      status: "active",
      revokedAt: null,
      revokedReason: null,
    },
    {
      id: "g2",
      clientName: "Otro agente",
      redirectHost: "otro.example",
      module: "huella",
      scopes: ["read"],
      createdAt: "2026-11-01T10:00:00Z",
      lastUsedAt: "2026-11-02T10:00:00Z",
      expiresAt: "2027-04-30T10:00:00Z",
      status: "revoked",
      revokedAt: "2026-11-03T10:00:00Z",
      revokedReason: "user",
    },
  ],
};

describe("pantalla /agentes", () => {
  it("muestra la dirección del servidor, los agentes conectados y los anteriores", async () => {
    state.get.mockResolvedValue(overview);
    renderPage("/agentes", <AgentsPage />);

    expect(
      await screen.findByDisplayValue("https://pastel.example/mcp/huella"),
    ).toBeVisible();
    const card = screen
      .getByRole("heading", { level: 3, name: /Claude/ })
      .closest("section")!;
    expect(within(card).getByText("Leer")).toBeVisible();
    expect(within(card).getByText("Crear y editar")).toBeVisible();
    expect(within(card).queryByText("Eliminar")).not.toBeInTheDocument();
    expect(within(card).getByText("Sin uso todavía")).toBeVisible();
    expect(screen.getByText(/Anteriores \(1\)/)).toBeVisible();
  });

  it("revocar pide confirmación y llama al servidor", async () => {
    state.get.mockResolvedValue(overview);
    state.send.mockResolvedValue(undefined);
    renderPage("/agentes", <AgentsPage />);
    const user = userEvent.setup();

    await user.click(
      await screen.findByRole("button", { name: /Revocar acceso/ }),
    );
    expect(
      await screen.findByText(/dejará de funcionar de inmediato/),
    ).toBeVisible();
    expect(state.send).not.toHaveBeenCalled();
    await user.click(screen.getByRole("button", { name: "Revocar" }));

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "DELETE",
        "/api/agents/grants/g1",
      ),
    );
  });

  it("sin acceso a la aplicación no ofrece conectar y lo explica", async () => {
    state.get.mockResolvedValue({
      servers: [{ ...overview.servers[0]!, canConnect: false }],
      grants: [],
    });
    renderPage("/agentes", <AgentsPage />);

    expect(await screen.findByText(/no tiene acceso a Huella/)).toBeVisible();
    expect(
      screen.queryByDisplayValue("https://pastel.example/mcp/huella"),
    ).not.toBeInTheDocument();
    expect(screen.getByText("Aún no hay agentes conectados.")).toBeVisible();
  });

  it("cambiar permisos envía solo los niveles elegidos y «Leer» no se puede quitar", async () => {
    state.get.mockResolvedValue(overview);
    state.put.mockResolvedValue(overview.grants[0]);
    renderPage("/agentes", <AgentsPage />);
    const user = userEvent.setup();

    await user.click(
      await screen.findByRole("button", { name: "Cambiar permisos" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(
      within(dialog).getByRole("checkbox", { name: /Leer/ }),
    ).toBeDisabled();
    expect(
      within(dialog).getByRole("checkbox", { name: /Eliminar/ }),
    ).not.toBeChecked();
    await user.click(
      within(dialog).getByRole("checkbox", { name: /Crear y editar/ }),
    );
    await user.click(within(dialog).getByRole("button", { name: "Guardar" }));

    await waitFor(() =>
      expect(state.put).toHaveBeenCalledWith(
        "/api/agents/grants/g1/scopes",
        expect.anything(),
        { scopes: ["read"] },
      ),
    );
  });
});
