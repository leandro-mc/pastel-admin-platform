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
import {
  activeNavItem,
  buildTrail,
  visibleNavItems,
} from "../../src/app/shell/navigation";
import { AuthContext, type AuthContextValue } from "../../src/core/auth";
import { Component as AccountsPage } from "../../src/modules/identity/settings/AccountsPage";
import { Component as AgentsSecurityPage } from "../../src/modules/identity/settings/AgentsSecurityPage";
import { Component as AuditPage } from "../../src/modules/identity/settings/AuditPage";
import { Component as OverviewPage } from "../../src/modules/identity/settings/OverviewPage";
import { Component as PosturePage } from "../../src/modules/identity/settings/PosturePage";
import { Component as SessionsPage } from "../../src/modules/identity/settings/SessionsPage";
import { postureLink } from "../../src/modules/identity/settings/postureLinks";
import identity from "../../src/modules/identity/manifest";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  post: vi.fn(),
  send: vi.fn(),
  blob: vi.fn(),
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
      send: state.send,
      blob: state.blob,
    },
  };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));

const P = {
  overview: "settings.overview.read",
  users: "settings.users.read",
  usersLock: "settings.users.lock",
  usersUpdate: "settings.users.update",
  securityRead: "settings.security.read",
  securityManage: "settings.security.manage",
  audit: "settings.audit.read",
  workspace: "platform.workspace.access",
};
const ALL = Object.values(P);

function fakeAuth(permissions: string[], userId = "me"): AuthContextValue {
  const set = new Set(permissions);
  return {
    status: "authenticated",
    user: {
      id: userId,
      email: "yo@example.test",
      displayName: "Yo Misma",
      isActive: true,
      mustChangePassword: false,
      accessFailedCount: 0,
      lockoutEnd: null,
      createdAt: "2026-01-01T00:00:00Z",
      roles: ["Administrator"],
    },
    permissions: set,
    error: null,
    sessionExpired: false,
    hasPermission: (code) => set.has(code),
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    reload: vi.fn(),
    clearSessionExpired: vi.fn(),
  };
}

function renderPage(
  ui: ReactNode,
  {
    permissions = ALL,
    path = "/",
  }: { permissions?: string[]; path?: string } = {},
) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <AuthContext.Provider value={fakeAuth(permissions)}>
          {ui}
        </AuthContext.Provider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

/** Responde cada GET según el prefijo de la ruta (el primero que coincida gana). */
function serve(routes: Record<string, unknown>) {
  state.get.mockImplementation((path: string) => {
    const hit = Object.keys(routes).find((prefix) => path.startsWith(prefix));
    return hit
      ? Promise.resolve(routes[hit])
      : Promise.reject(new Error(`sin respuesta para ${path}`));
  });
}

const page = <T,>(items: T[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
});

function overview(extra: Record<string, unknown> = {}) {
  return {
    generatedAt: "2026-12-15T12:00:00Z",
    people: {
      total: 12,
      active: 10,
      blocked: 2,
      lockedNow: 1,
      mustChangePassword: 3,
      withoutRoles: 4,
      withGoogle: 5,
      newLast7Days: 2,
      newLast30Days: 6,
      owners: 1,
      administrators: 2,
      otherPrivileged: 1,
    },
    security: {
      activeSessions: 7,
      peopleWithSessions: 5,
      failedLogins24h: 3,
      failedLogins7d: 9,
      failedLoginsByDay: Array.from({ length: 7 }, (_, i) => ({
        from: `2026-12-${String(9 + i).padStart(2, "0")}T00:00:00Z`,
        count: i,
      })),
      lockedAccounts: 1,
      refreshReuse7d: 0,
      privilegeDenied7d: 2,
    },
    agents: {
      activeGrants: 3,
      activeClients: 2,
      lastUsedAt: null,
      calls7d: 40,
      failed7d: 1,
    },
    posture: { critical: 0, high: 1, medium: 2, low: 0, ok: 15, info: 1 },
    events: [],
    health: {
      status: "ok",
      version: "1.2.3",
      revision: null,
      environment: "Production",
      startedAt: "2026-12-14T08:00:00Z",
      runtime: ".NET 10",
      modules: [
        {
          code: "identity",
          name: "Identidad",
          enabled: true,
          appliedMigrations: 12,
          pendingMigrations: 0,
          lastMigration: "20261215030847_AddSecurityIndexes",
          status: "ok",
        },
      ],
    },
    ...extra,
  };
}

const session = (over: Record<string, unknown> = {}) => ({
  id: "s1",
  userId: "u1",
  displayName: "Ana Mora",
  email: "ana@example.test",
  roles: ["Administrator"],
  lastSeenAt: "2026-12-15T10:00:00Z",
  expiresAt: "2026-12-30T10:00:00Z",
  ip: "203.0.113.5",
  isCurrent: false,
  personSessions: 1,
  ...over,
});

const account = (over: Record<string, unknown> = {}) => ({
  id: "u1",
  displayName: "Ana Mora",
  email: "ana@example.test",
  isActive: true,
  roles: ["Administrator"],
  isOwner: false,
  isAdministrator: true,
  directGrants: 0,
  mustChangePassword: false,
  hasPassword: true,
  lockoutEnd: null,
  lastActivityAt: "2026-12-15T09:00:00Z",
  createdAt: "2026-01-01T00:00:00Z",
  activeSessions: 2,
  inactive: false,
  ...over,
});

beforeEach(() => {
  state.get.mockReset();
  state.post.mockReset();
  state.send.mockReset();
  state.blob.mockReset();
  state.notify.mockReset();
});
afterEach(() => cleanup());

describe("navegación de Workspace", () => {
  const has = (permissions: string[]) => (code: string) =>
    permissions.includes(code);
  const items = (permissions: string[]) =>
    visibleNavItems(identity, has(permissions));

  it("Panel es el primer destino y Seguridad va antes de Auditoría", () => {
    const labels = identity.nav.map((item) => item.label);
    expect(labels[0]).toBe("Panel");
    expect(labels.indexOf("Seguridad")).toBeGreaterThan(
      labels.indexOf("Aplicaciones"),
    );
    expect(labels.indexOf("Seguridad")).toBeLessThan(
      labels.indexOf("Auditoría"),
    );
    expect(identity.nav[0].requiredPermission).toBe(P.overview);
    expect(
      identity.nav.find((item) => item.label === "Seguridad")
        ?.requiredPermission,
    ).toBe(P.securityRead);
  });

  it("la raíz activa Panel con permiso y Usuarios sin él", () => {
    const withPanel = items(ALL);
    expect(activeNavItem(identity, withPanel, "/configuracion")?.label).toBe(
      "Panel",
    );
    const withoutPanel = items([P.users, P.securityRead]);
    expect(withoutPanel.map((item) => item.label)).not.toContain("Panel");
    expect(activeNavItem(identity, withoutPanel, "/configuracion")?.label).toBe(
      "Usuarios",
    );
  });

  it("las subpantallas de seguridad activan Seguridad y los editores siguen en Usuarios", () => {
    const all = items(ALL);
    for (const path of [
      "/configuracion/seguridad",
      "/configuracion/seguridad/sesiones",
      "/configuracion/seguridad/cuentas",
      "/configuracion/seguridad/agentes",
    ]) {
      expect(activeNavItem(identity, all, path)?.label).toBe("Seguridad");
    }
    expect(
      activeNavItem(identity, all, "/configuracion/accesos/usuario/9")?.label,
    ).toBe("Usuarios");
  });

  it("las migas de una subpantalla de seguridad llevan Seguridad como padre", () => {
    const trail = buildTrail({
      pathname: "/configuracion/seguridad/sesiones",
      module: identity,
      items: items(ALL),
      labels: {},
    });
    expect(trail.map((crumb) => crumb.label)).toEqual([
      "Pastel Workspace",
      "Seguridad",
      "Sesiones",
    ]);
  });

  it("cada ruta de seguridad declara su miga", () => {
    const crumbs = Object.fromEntries(
      identity.routes.map((route) => [route.path, route.crumb]),
    );
    expect(crumbs["seguridad"]).toBe("Seguridad");
    expect(crumbs["seguridad/sesiones"]).toBe("Sesiones");
    expect(crumbs["seguridad/cuentas"]).toBe("Cuentas");
    expect(crumbs["seguridad/agentes"]).toBe("Agentes de IA");
  });
});

describe("enlaces de la postura", () => {
  const all = (code: string) => ALL.includes(code);
  const none = () => false;

  it.each([
    ["account.password", "/cuenta/contrasena"],
    ["users", "/configuracion/usuarios"],
    ["security.accounts", "/configuracion/seguridad/cuentas"],
    ["security.agents", "/configuracion/seguridad/agentes"],
    ["audit.session", "/configuracion/auditoria?category=session"],
    [
      "audit.failed-logins",
      "/configuracion/auditoria?action=auth.login.failed",
    ],
    ["audit.privilege", "/configuracion/auditoria?category=privilege"],
  ])("traduce %s a una ruta de la aplicación", (key, to) => {
    expect(postureLink(key, all)?.to).toBe(to);
  });

  it("omite el enlace sin permiso, sin clave o con una clave desconocida", () => {
    expect(postureLink("users", none)).toBeNull();
    expect(postureLink("audit.session", none)).toBeNull();
    expect(postureLink(null, all)).toBeNull();
    expect(postureLink("https://malicioso.example", all)).toBeNull();
  });

  it("la contraseña propia no depende de ningún permiso", () => {
    expect(postureLink("account.password", none)?.to).toBe(
      "/cuenta/contrasena",
    );
  });
});

describe("Panel de Workspace", () => {
  it("muestra las tarjetas con los datos reales y la salud del sistema", async () => {
    serve({ "/api/admin/overview": overview() });
    renderPage(<OverviewPage />);

    expect(
      await screen.findByRole("heading", { name: "Salud del sistema" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Panel de Workspace" }),
    ).toBeInTheDocument();
    for (const name of [
      "Personas",
      "Cuentas con privilegios",
      "Sesiones activas",
      "Intentos de ingreso fallidos",
      "Agentes de IA conectados",
      "Postura de seguridad",
      "Eventos recientes",
      "Salud del sistema",
    ]) {
      expect(screen.getByRole("heading", { name })).toBeInTheDocument();
    }
    expect(screen.getByText("Operativo")).toBeInTheDocument();
    expect(screen.getByText("1.2.3")).toBeInTheDocument();
    expect(
      screen.getByText("No informada por el despliegue"),
    ).toBeInTheDocument();
    expect(
      screen.getByText("No hay eventos de gravedad media o mayor registrados."),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Ver sesiones/ })).toHaveAttribute(
      "href",
      "/configuracion/seguridad/sesiones",
    );
    expect(
      screen.getByRole("link", { name: /Ver intentos en la auditoría/ }),
    ).toHaveAttribute(
      "href",
      "/configuracion/auditoria?action=auth.login.failed",
    );
  });

  it("omite las tarjetas cuyas secciones el servidor no envió", async () => {
    serve({
      "/api/admin/overview": overview({
        people: null,
        security: null,
        agents: null,
        posture: null,
        events: null,
      }),
    });
    renderPage(<OverviewPage />, { permissions: [P.overview, P.workspace] });

    expect(await screen.findByText("Salud del sistema")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Personas" })).toBeNull();
    expect(
      screen.queryByRole("heading", { name: "Eventos recientes" }),
    ).toBeNull();
    expect(
      screen.getByText(/solo ve el estado del sistema/),
    ).toBeInTheDocument();
  });

  it("muestra la gravedad de los eventos recientes", async () => {
    serve({
      "/api/admin/overview": overview({
        events: [
          {
            id: 1,
            action: "admin.user.blocked",
            severity: "high",
            actorEmail: "ana@example.test",
            target: "user:abc",
            at: "2026-12-15T11:00:00Z",
          },
        ],
      }),
    });
    renderPage(<OverviewPage />);

    const label = await screen.findByText("Usuario bloqueado");
    const row = label.closest("li");
    expect(row).not.toBeNull();
    expect(within(row as HTMLElement).getByText("Alta")).toBeInTheDocument();
  });

  it("avisa de las migraciones pendientes y del estado degradado", async () => {
    const base = overview();
    serve({
      "/api/admin/overview": overview({
        health: {
          ...base.health,
          status: "degraded",
          modules: [
            {
              ...base.health.modules[0],
              pendingMigrations: 2,
              status: "pending",
            },
          ],
        },
      }),
    });
    renderPage(<OverviewPage />);

    expect(await screen.findByText("Requiere atención")).toBeInTheDocument();
    expect(screen.getByText("Pendiente")).toBeInTheDocument();
    expect(screen.getByText(/2 pendientes/)).toBeInTheDocument();
  });

  it("muestra el error y permite reintentar", async () => {
    state.get.mockRejectedValueOnce(new Error("boom"));
    state.get.mockResolvedValueOnce(overview());
    renderPage(<OverviewPage />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Reintentar" }),
    );
    expect(
      await screen.findByRole("heading", { name: "Salud del sistema" }),
    ).toBeInTheDocument();
    expect(state.get).toHaveBeenCalledTimes(2);
  });

  it("sin el permiso del panel conserva la bienvenida y no consulta el panel", async () => {
    serve({});
    renderPage(<OverviewPage />, { permissions: [P.users, P.workspace] });

    expect(
      await screen.findByRole("heading", { name: /Qué gusto tenerle/ }),
    ).toBeInTheDocument();
    expect(state.get).not.toHaveBeenCalled();
  });
});

describe("Postura de seguridad", () => {
  const posture = {
    generatedAt: "2026-12-15T12:00:00Z",
    summary: { critical: 0, high: 1, medium: 1, low: 0, ok: 1, info: 1 },
    checks: [
      {
        id: "a",
        area: "Cuentas",
        outcome: "attention",
        severity: "medium",
        title: "Cuentas sin actividad",
        detail: "Hay cuentas con privilegios sin actividad.",
        action: "Revise esas cuentas.",
        link: "security.accounts",
      },
      {
        id: "b",
        area: "Cuentas",
        outcome: "attention",
        severity: "high",
        title: "Contraseña de arranque",
        detail: "Sigue la temporal.",
        action: "Cámbiela.",
        link: "account.password",
      },
      {
        id: "c",
        area: "Sesiones",
        outcome: "ok",
        severity: "low",
        title: "Sesiones con vencimiento",
        detail: "Todas vencen.",
        action: null,
        link: null,
      },
      {
        id: "d",
        area: "Agentes",
        outcome: "info",
        severity: "low",
        title: "Sin verificación de dos pasos",
        detail: "No disponible.",
        action: null,
        link: null,
      },
    ],
  };

  it("ordena por gravedad, agrupa y enlaza solo lo permitido", async () => {
    serve({ "/api/admin/security/posture": posture });
    renderPage(<PosturePage />, {
      permissions: [P.securityRead, P.workspace],
    });

    await screen.findByRole("heading", { name: "Piden atención" });
    const titles = screen
      .getAllByRole("heading", { level: 3 })
      .map((heading) => heading.textContent);
    expect(titles.slice(0, 2)).toEqual([
      "Contraseña de arranque",
      "Cuentas sin actividad",
    ]);
    expect(screen.getByText("Alta")).toBeInTheDocument();
    expect(screen.getByText("Media")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Para su información" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Cumple 1 verificación")).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Cambiar la contraseña" }),
    ).toHaveAttribute("href", "/cuenta/contrasena");
    expect(screen.getByRole("link", { name: "Ver cuentas" })).toHaveAttribute(
      "href",
      "/configuracion/seguridad/cuentas",
    );
  });

  it("sin atención pendiente lo dice con claridad", async () => {
    serve({
      "/api/admin/security/posture": {
        ...posture,
        checks: posture.checks.filter((check) => check.outcome !== "attention"),
      },
    });
    renderPage(<PosturePage />, {
      permissions: [P.securityRead, P.workspace],
    });

    expect(
      await screen.findByText("Ninguna verificación pide atención ahora."),
    ).toBeInTheDocument();
  });

  it("muestra el error de carga con reintento", async () => {
    state.get.mockRejectedValue(new Error("boom"));
    renderPage(<PosturePage />, {
      permissions: [P.securityRead, P.workspace],
    });

    expect(
      await screen.findByRole("button", { name: "Reintentar" }),
    ).toBeInTheDocument();
  });
});

describe("Sesiones activas", () => {
  const sessions = page([
    session({
      id: "s-cur",
      userId: "me",
      displayName: "Yo Misma",
      isCurrent: true,
      personSessions: 2,
    }),
    session({ id: "s-ana-1", personSessions: 2 }),
    session({ id: "s-ana-2", personSessions: 2 }),
    session({
      id: "s-luis",
      userId: "u2",
      displayName: "Luis Rojas",
      personSessions: 1,
    }),
  ]);

  it("no permite cerrar la sesión actual y lo explica", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    renderPage(<SessionsPage />);

    await screen.findByText("Luis Rojas");
    expect(screen.getByText("Esta sesión")).toBeInTheDocument();
    const current = screen.getByRole("button", {
      name: "Cerrar esta sesión de Yo Misma",
    });
    expect(current).toBeDisabled();
    expect(current).toHaveAccessibleDescription(
      /Es la sesión desde la que está viendo/,
    );
  });

  it("cierra una sesión tras confirmar y avisa", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    state.send.mockResolvedValue(undefined);
    renderPage(<SessionsPage />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Cerrar esta sesión de Luis Rojas",
      }),
    );
    expect(state.send).not.toHaveBeenCalled();
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cerrar sesión" }),
    );

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "DELETE",
        "/api/admin/security/sessions/s-luis",
      ),
    );
    expect(state.notify).toHaveBeenCalledWith("Sesión cerrada.", "success");
  });

  it("cierra todas las sesiones de una persona y cuenta lo revocado", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    state.post.mockResolvedValue({
      sessionsClosed: 2,
      agentConnectionsRevoked: 1,
    });
    renderPage(<SessionsPage />);

    await screen.findByText("Luis Rojas");
    const [first] = screen.getAllByRole("button", {
      name: "Cerrar todas las sesiones de Ana Mora",
    });
    await userEvent.click(first);
    const dialog = await screen.findByRole("dialog");
    expect(
      within(dialog).getByText(/revocarán sus conexiones de agentes/),
    ).toBeInTheDocument();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cerrar sesiones" }),
    );

    await waitFor(() =>
      expect(state.post).toHaveBeenCalledWith(
        "/api/admin/security/users/u1/revoke-sessions",
        expect.anything(),
      ),
    );
    expect(state.notify).toHaveBeenCalledWith(
      "Se cerraron 2 sesiones y se revocaron 1 conexiones de agentes.",
      "success",
    );
  });

  it("sobre la propia cuenta advierte que la sesión actual se conserva", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    renderPage(<SessionsPage />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Cerrar todas las sesiones de Yo Misma",
      }),
    );
    expect(
      within(await screen.findByRole("dialog")).getByText(
        /esta sesión se conserva/,
      ),
    ).toBeInTheDocument();
  });

  it("muestra el error del servidor sin cerrar el flujo en silencio", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    state.send.mockRejectedValue(new Error("boom"));
    renderPage(<SessionsPage />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Cerrar esta sesión de Luis Rojas",
      }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Cerrar sesión",
      }),
    );

    await waitFor(() =>
      expect(state.notify).toHaveBeenCalledWith(
        expect.stringContaining("No se pudo completar la acción"),
        "error",
      ),
    );
  });

  it("solo lectura: sin permiso de gestión no hay acciones", async () => {
    serve({ "/api/admin/security/sessions": sessions });
    renderPage(<SessionsPage />, {
      permissions: [P.securityRead, P.workspace],
    });

    await screen.findByText("Luis Rojas");
    expect(screen.queryByRole("button", { name: /Cerrar/ })).toBeNull();
  });

  it("estado vacío", async () => {
    serve({ "/api/admin/security/sessions": page([]) });
    renderPage(<SessionsPage />);

    expect(
      await screen.findByText(/No hay sesiones activas que coincidan/),
    ).toBeInTheDocument();
  });
});

describe("Cuentas de seguridad", () => {
  it("no ofrece sobre la propia cuenta bloquear ni exigir cambio de contraseña", async () => {
    serve({
      "/api/admin/security/accounts": page([
        account({ id: "me", displayName: "Yo Misma" }),
        account({ id: "u1", displayName: "Ana Mora" }),
      ]),
    });
    renderPage(<AccountsPage />);

    await screen.findByText("Ana Mora");
    expect(
      screen.getByRole("button", { name: "Bloquear a Ana Mora" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Bloquear a Yo Misma" }),
    ).toBeNull();
    expect(
      screen.queryByRole("button", {
        name: "Exigir cambio de contraseña a Yo Misma",
      }),
    ).toBeNull();
    expect(
      screen.getByRole("button", {
        name: "Exigir cambio de contraseña a Ana Mora",
      }),
    ).toBeInTheDocument();
  });

  it("no ofrece exigir cambio a cuentas solo de Google ni a las que ya lo tienen pendiente", async () => {
    serve({
      "/api/admin/security/accounts": page([
        account({ id: "g", displayName: "Gabi Google", hasPassword: false }),
        account({
          id: "t",
          displayName: "Tomás Temporal",
          mustChangePassword: true,
        }),
      ]),
    });
    renderPage(<AccountsPage />);

    await screen.findByText("Gabi Google");
    expect(screen.getByText("Solo Google")).toBeInTheDocument();
    expect(screen.getByText("Debe cambiar contraseña")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /Exigir cambio de contraseña/ }),
    ).toBeNull();
  });

  it("exige el cambio de contraseña tras confirmar", async () => {
    serve({ "/api/admin/security/accounts": page([account()]) });
    state.send.mockResolvedValue(undefined);
    renderPage(<AccountsPage />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Exigir cambio de contraseña a Ana Mora",
      }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Exigir cambio",
      }),
    );

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "POST",
        "/api/admin/security/users/u1/require-password-change",
      ),
    );
    expect(state.notify).toHaveBeenCalledWith(
      "Se exigirá el cambio de contraseña.",
      "success",
    );
  });

  it("una cuenta bloqueada ofrece desbloquear y la propietaria queda protegida de quien no lo es", async () => {
    serve({
      "/api/admin/security/accounts": page([
        account({ id: "b", displayName: "Blanca Bloqueada", isActive: false }),
        account({ id: "o", displayName: "Olga Propietaria", isOwner: true }),
      ]),
    });
    renderPage(<AccountsPage />, {
      path: "/?kind=locked",
      permissions: [P.securityRead, P.securityManage, P.usersLock, P.workspace],
    });

    await screen.findByText("Blanca Bloqueada");
    expect(
      screen.getByRole("button", { name: "Desbloquear a Blanca Bloqueada" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /Olga Propietaria/ }),
    ).toBeNull();
  });

  it("el tipo de cuenta viaja al servidor", async () => {
    serve({ "/api/admin/security/accounts": page([]) });
    renderPage(<AccountsPage />, { path: "/?kind=temporary" });

    expect(
      await screen.findByText(
        "Ninguna cuenta tiene contraseña temporal pendiente.",
      ),
    ).toBeInTheDocument();
    expect(state.get.mock.calls[0][0]).toContain("kind=temporary");
  });
});

describe("Agentes de IA", () => {
  const agent = (over: Record<string, unknown> = {}) => ({
    id: "g1",
    clientName: "Claude",
    host: "claude.ai",
    module: "huella",
    scopes: ["read", "delete"],
    userId: "u1",
    displayName: "Ana Mora",
    email: "ana@example.test",
    createdAt: "2026-12-01T00:00:00Z",
    lastUsedAt: null,
    expiresAt: "2027-03-01T00:00:00Z",
    revokedAt: null,
    revokedReason: null,
    status: "active",
    calls7d: 4,
    failed7d: 0,
    ...over,
  });

  it("destaca el alcance de eliminación y revoca tras confirmar", async () => {
    serve({ "/api/admin/security/agents": page([agent()]) });
    state.send.mockResolvedValue(undefined);
    renderPage(<AgentsSecurityPage />);

    expect(await screen.findByText("Eliminación")).toBeInTheDocument();
    expect(screen.getByText("Sin uso registrado")).toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", {
        name: "Revocar la conexión de Claude de Ana Mora",
      }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Revocar",
      }),
    );

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "DELETE",
        "/api/admin/security/agents/g1",
      ),
    );
    expect(state.notify).toHaveBeenCalledWith("Conexión revocada.", "success");
  });

  it("las conexiones revocadas no ofrecen revocar", async () => {
    serve({
      "/api/admin/security/agents": page([agent({ status: "revoked" })]),
    });
    renderPage(<AgentsSecurityPage />, { path: "/?status=all" });

    await screen.findByText("Revocada");
    expect(screen.queryByRole("button", { name: /Revocar/ })).toBeNull();
    expect(state.get.mock.calls[0][0]).toContain("status=all");
  });
});

describe("Auditoría: filtros y exportación", () => {
  const entry = {
    id: 1,
    actorUserId: null,
    actorEmail: "ana@example.test",
    targetUserId: null,
    action: "admin.user.blocked",
    module: "identity",
    target: "user:abc",
    detailsJson: null,
    ipAddress: null,
    traceId: null,
    createdAt: "2026-12-15T10:00:00Z",
    severity: "high",
  };
  const stats = {
    retentionDays: 365,
    oldestEventAt: "2026-01-01T00:00:00Z",
    exportLimit: 5000,
  };

  beforeEach(() => {
    serve({
      "/api/admin/audit/stats": stats,
      "/api/admin/audit": page([entry]),
    });
  });

  it("oculta las renovaciones de sesión por defecto y muestra la gravedad y la retención", async () => {
    renderPage(<AuditPage />);

    expect(await screen.findByText("Usuario bloqueado")).toBeInTheDocument();
    expect(screen.getByText("Alta")).toBeInTheDocument();
    expect(
      await screen.findByText("Los eventos se conservan 365 días."),
    ).toBeInTheDocument();
    const listCall = state.get.mock.calls
      .map((call) => call[0] as string)
      .find((path) => path.startsWith("/api/admin/audit?"));
    expect(listCall).toContain("hideRoutine=true");
  });

  it("pasa la categoría y la gravedad al servidor y permite incluir renovaciones", async () => {
    renderPage(<AuditPage />, {
      path: "/?category=privilege&severity=high&routine=1",
    });

    await screen.findByText("Usuario bloqueado");
    const listCall = state.get.mock.calls
      .map((call) => call[0] as string)
      .find((path) => path.startsWith("/api/admin/audit?"));
    expect(listCall).toContain("category=privilege");
    expect(listCall).toContain("severity=high");
    expect(listCall).not.toContain("hideRoutine");
    expect(
      screen.getByRole("checkbox", { name: "Incluir renovaciones de sesión" }),
    ).toBeChecked();
  });

  it("exporta con los mismos filtros y entrega el archivo", async () => {
    const created = vi.fn(() => "blob:csv");
    const revoked = vi.fn();
    Object.assign(URL, { createObjectURL: created, revokeObjectURL: revoked });
    state.blob.mockResolvedValue(new Blob(["x"], { type: "text/csv" }));
    renderPage(<AuditPage />, { path: "/?category=admin&severity=medium" });

    await userEvent.click(
      await screen.findByRole("button", { name: "Exportar CSV" }),
    );

    await waitFor(() => expect(state.blob).toHaveBeenCalledTimes(1));
    const path = state.blob.mock.calls[0][0] as string;
    expect(path).toContain("/api/admin/audit/export?");
    expect(path).toContain("category=admin");
    expect(path).toContain("severity=medium");
    expect(path).toContain("hideRoutine=true");
    expect(path).not.toContain("page=");
    await waitFor(() => expect(created).toHaveBeenCalled());
    expect(state.notify).toHaveBeenCalledWith("Exportación lista.", "success");
  });

  it("avisa si la exportación falla", async () => {
    state.blob.mockRejectedValue(new Error("boom"));
    renderPage(<AuditPage />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Exportar CSV" }),
    );

    await waitFor(() =>
      expect(state.notify).toHaveBeenCalledWith(
        "No se pudo exportar la auditoría.",
        "error",
      ),
    );
  });
});
