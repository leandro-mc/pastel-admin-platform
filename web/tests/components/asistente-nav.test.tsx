import {
  act,
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { RouterProvider as AriaRouterProvider } from "react-aria-components";
import {
  Outlet,
  RouterProvider,
  createMemoryRouter,
  useLocation,
  useNavigate,
  type RouteObject,
} from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { AuthContext, type AuthContextValue } from "../../src/core/auth";
import { CrumbLabelsProvider, useCrumbLabels } from "../../src/core/crumbs";
import type { ModuleManifest } from "../../src/core/modules/types";
import {
  appEntryChildren,
  appEntryNavItem,
  composeMenu,
} from "../../src/app/shell/appEntry";
import LocationBar from "../../src/app/shell/LocationBar";
import { buildTrail } from "../../src/app/shell/navigation";
import { useBackNavigation } from "../../src/app/shell/useBackNavigation";
import { useFocusHeadingOnNavigation } from "../../src/app/shell/useFocusHeadingOnNavigation";
import assistant from "../../src/modules/asistente/manifest";
import {
  conversationPath,
  parseChatPath,
} from "../../src/modules/asistente/paths";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  post: vi.fn(),
  stream: vi.fn(),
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
vi.mock("@/core/notifications", () => ({ useNotify: () => vi.fn() }));
// El catálogo real lee el módulo virtual de Vite, que no existe en las pruebas.
vi.mock("../../src/app/modules", () => ({
  allModules: [
    { code: "asistente", name: "Asistente", basePath: "/asistente" },
    { code: "brisa", name: "Brisa", basePath: "/brisa" },
  ],
  canAccess: () => true,
}));

const brisa = {
  code: "brisa",
  name: "Brisa",
  tagline: "x",
  icon: assistant.icon,
  basePath: "/brisa",
  access: "permission",
  nav: [],
  routes: [],
} as unknown as ModuleManifest;

const auth = {
  status: "authenticated",
  user: null,
  permissions: new Set<string>(),
  hasPermission: () => true,
} as unknown as AuthContextValue;

const settings = {
  configured: true,
  provider: "openai",
  model: "gpt-x",
  hasKey: true,
  providers: [{ id: "openai", label: "OpenAI", defaultModel: "gpt-x" }],
};
const summary = (id: string, title: string) => ({
  id,
  scope: "all",
  title,
  updatedAt: "2026-12-14T10:00:00Z",
  pendingActions: 0,
});
const list = [
  summary("c1", "Plan de la semana"),
  summary("c2", "Gastos del viaje"),
];
const detail = (id: string, title: string) => ({
  ...summary(id, title),
  messages: [
    {
      id: `${id}-u`,
      role: "user",
      createdAt: null,
      parts: [{ type: "text", text: `Hola desde ${id}` }],
    },
  ],
});

/** Marco de pruebas: lo que el shell hace con la ubicación (migas, «volver», foco) y el contenido de la ruta. */
function Frame({
  module,
  entry,
}: {
  module: ModuleManifest;
  entry?: ModuleManifest["appEntry"];
}) {
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const menu = entry
    ? composeMenu(
        [],
        appEntryNavItem(module, [module, assistant], {
          isAuthenticated: true,
          hasPermission: () => true,
        }),
        null,
      )
    : module.nav;
  const trail = buildTrail({
    pathname,
    module,
    items: menu,
    labels: useCrumbLabels(),
    entry,
  });
  const back = useBackNavigation(trail);
  useFocusHeadingOnNavigation();
  return (
    <AriaRouterProvider navigate={(to, options) => void navigate(to, options)}>
      <LocationBar trail={trail} back={back} />
      <p data-testid="where">{pathname}</p>
      <main id="contenido">
        <Outlet />
      </main>
    </AriaRouterProvider>
  );
}

const globalRoutes: RouteObject[] = [
  {
    path: "/asistente",
    element: <Frame module={assistant as unknown as ModuleManifest} />,
    children: assistant.routes.map((route) =>
      "index" in route && route.index
        ? { index: true, lazy: route.lazy }
        : { path: route.path, lazy: route.lazy },
    ),
  },
];
const appRoutes: RouteObject[] = [
  {
    path: "/brisa",
    element: <Frame module={brisa} entry={assistant.appEntry} />,
    children: [
      { index: true, element: <h1>Inicio de Brisa</h1> },
      ...appEntryChildren(assistant.appEntry),
    ],
  },
];

async function renderAt(path: string) {
  const router = createMemoryRouter([...globalRoutes, ...appRoutes], {
    initialEntries: [path],
  });
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  render(
    <QueryClientProvider client={client}>
      <AuthContext.Provider value={auth}>
        <CrumbLabelsProvider>
          <RouterProvider router={router} />
        </CrumbLabelsProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
  // Las rutas son `lazy`: hasta que carga la pantalla el router no pinta nada.
  await screen.findByTestId("where");
  return router;
}

const where = () => screen.getByTestId("where").textContent;
const crumbs = () => within(screen.getByRole("navigation"));
const back = () => screen.getByRole("button", { name: "Volver" });
/** Las navegaciones del router de datos terminan en un microciclo: se espera la dirección, no se lee al instante. */
const expectWhere = (path: string) => waitFor(() => expect(where()).toBe(path));

beforeEach(() => {
  window.scrollTo = vi.fn();
  state.get.mockImplementation((path: string) => {
    if (path.endsWith("/settings")) return Promise.resolve(settings);
    if (path.endsWith("/scopes"))
      return Promise.resolve({ apps: [{ code: "brisa", name: "Brisa" }] });
    if (path.includes("/conversations?"))
      return Promise.resolve({ items: list, total: list.length });
    const open = /\/conversations\/([^/?]+)$/.exec(path)?.[1];
    const found = list.find((item) => item.id === open);
    return found
      ? Promise.resolve(detail(found.id, found.title))
      : Promise.reject(new Error("sin red"));
  });
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("asistente · direcciones del chat", () => {
  it("la conversación abierta es la pantalla hija `<chat>/c/<id>` en ambas entradas", () => {
    expect(conversationPath("/asistente", "c1")).toBe("/asistente/c/c1");
    expect(conversationPath("/brisa/asistente", "nueva")).toBe(
      "/brisa/asistente/c/nueva",
    );
    expect(conversationPath("/asistente", "a b/c")).toBe(
      "/asistente/c/a%20b%2Fc",
    );
    expect(parseChatPath("/asistente")).toEqual({
      base: "/asistente",
      open: null,
    });
    expect(parseChatPath("/asistente/")).toEqual({
      base: "/asistente",
      open: null,
    });
    expect(parseChatPath("/asistente/c/c1")).toEqual({
      base: "/asistente",
      open: "c1",
    });
    expect(parseChatPath("/brisa/asistente/c/nueva/")).toEqual({
      base: "/brisa/asistente",
      open: "nueva",
    });
    expect(parseChatPath("/asistente/c/a%20b%2Fc").open).toBe("a b/c");
    // Una dirección mal codificada no rompe la pantalla: el id queda tal cual y el servidor dirá que no existe.
    expect(parseChatPath("/asistente/c/%E0%A4%A").open).toBe("%E0%A4%A");
  });
});

describe("asistente · migas y «volver» en el panel global", () => {
  it("una conversación abierta cuelga del Asistente: «Asistente › título», con el nombre fijo mientras carga", async () => {
    let release: (value: unknown) => void = () => {};
    const slow = new Promise((resolve) => (release = resolve));
    const get = state.get.getMockImplementation()!;
    state.get.mockImplementation((path: string) =>
      path.endsWith("/conversations/c1")
        ? slow.then(() => detail("c1", "Plan de la semana"))
        : get(path),
    );
    await renderAt("/asistente/c/c1");

    const items = crumbs().getAllByRole("listitem");
    expect(items.map((item) => item.textContent)).toEqual([
      "Asistente",
      "Conversación",
    ]);
    expect(crumbs().getByRole("link", { name: "Asistente" })).toHaveAttribute(
      "href",
      "/asistente",
    );
    await act(async () => release(null));
    await waitFor(() =>
      expect(
        crumbs().getByText("Plan de la semana", { selector: "[aria-current]" }),
      ).toBeInTheDocument(),
    );
    expect(crumbs().queryByText("Conversación")).toBeNull();
  });

  it("la conversación por empezar se llama «Nueva conversación»", async () => {
    await renderAt("/asistente/c/nueva");
    expect(
      await crumbs().findByText("Nueva conversación", {
        selector: "[aria-current]",
      }),
    ).toBeInTheDocument();
  });

  it("si se llegó directo, «volver» sube a la lista; en la lista no hay a dónde volver", async () => {
    await renderAt("/asistente/c/c1");
    await userEvent.click(back());
    await expectWhere("/asistente");
    expect(screen.queryByRole("button", { name: "Volver" })).toBeNull();
  });

  it("tras abrirla desde la lista, «volver» retrocede a ella", async () => {
    await renderAt("/asistente");
    await userEvent.click(
      await screen.findByRole("link", { name: /Plan de la semana/ }),
    );
    await expectWhere("/asistente/c/c1");
    await userEvent.click(back());
    await expectWhere("/asistente");
  });

  it("elegir otra conversación reemplaza la entrada: «volver» regresa a la lista, no a la anterior", async () => {
    await renderAt("/asistente");
    await userEvent.click(
      await screen.findByRole("link", { name: /Plan de la semana/ }),
    );
    await userEvent.click(
      screen.getByRole("link", { name: /Gastos del viaje/ }),
    );
    await expectWhere("/asistente/c/c2");
    expect(
      screen.getByRole("link", { name: /Gastos del viaje/ }),
    ).toHaveAttribute("aria-current", "page");
    await userEvent.click(back());
    await expectWhere("/asistente");
  });

  it("el encabezado del chat ya no trae su propio botón para abrir la lista", async () => {
    await renderAt("/asistente/c/c1");
    await screen.findByRole("heading", { name: "Plan de la semana" });
    expect(screen.queryByRole("button", { name: /Conversaciones/ })).toBeNull();
    expect(screen.getAllByRole("button", { name: "Volver" })).toHaveLength(1);
  });
});

describe("asistente · migas y «volver» en la entrada de cada app", () => {
  it("«<App> › Asistente › título» y «volver» sube al chat de la app, y de ahí a la app", async () => {
    await renderAt("/brisa/asistente/c/c1");
    await waitFor(() =>
      expect(
        crumbs().getByText("Plan de la semana", { selector: "[aria-current]" }),
      ).toBeInTheDocument(),
    );
    expect(
      crumbs()
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual(["Brisa", "Asistente", "Plan de la semana"]);
    expect(crumbs().getByRole("link", { name: "Asistente" })).toHaveAttribute(
      "href",
      "/brisa/asistente",
    );

    await userEvent.click(back());
    await expectWhere("/brisa/asistente");
    expect(
      crumbs()
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual(["Brisa", "Asistente"]);
    await userEvent.click(back());
    await expectWhere("/brisa");
  });

  it("la miga «Asistente» lleva a la lista de esa app", async () => {
    await renderAt("/brisa/asistente/c/nueva");
    await userEvent.click(
      await crumbs().findByRole("link", { name: "Asistente" }),
    );
    await expectWhere("/brisa/asistente");
  });

  it("la conversación nueva de una app se llama «Nueva conversación»", async () => {
    await renderAt("/brisa/asistente/c/nueva");
    expect(
      await crumbs().findByText("Nueva conversación", {
        selector: "[aria-current]",
      }),
    ).toBeInTheDocument();
  });
});

describe("asistente · direcciones antiguas `?c=`", () => {
  it.each([
    ["/asistente?c=c1", "/asistente/c/c1"],
    ["/asistente?c=nueva", "/asistente/c/nueva"],
    ["/brisa/asistente?c=c2", "/brisa/asistente/c/c2"],
    ["/brisa/asistente?c=nueva", "/brisa/asistente/c/nueva"],
  ])("%s redirige a %s", async (from, to) => {
    const router = await renderAt(from);
    await expectWhere(to);
    expect(router.state.location.search).toBe("");
    // Reemplaza la entrada: «atrás» no regresa a la dirección antigua.
    expect(router.state.historyAction).toBe("REPLACE");
  });
});

describe("asistente · crear una conversación no desmonta la sesión", () => {
  it.each([
    ["/asistente/c/nueva", "/asistente"],
    ["/asistente", "/asistente"],
    ["/brisa/asistente/c/nueva", "/brisa/asistente"],
  ])(
    "al enviar el primer mensaje desde %s la dirección pasa a la conversación y el flujo sigue vivo",
    async (start, base) => {
      state.post.mockResolvedValue({ id: "c9" });
      let push: (text: string) => void = () => {};
      let finish: () => void = () => {};
      let signal: AbortSignal | undefined;
      state.stream.mockImplementation(
        (_path: string, _body: unknown, options: { signal: AbortSignal }) => {
          signal = options.signal;
          const encoder = new TextEncoder();
          return Promise.resolve(
            new Response(
              new ReadableStream({
                start(controller) {
                  push = (text) =>
                    controller.enqueue(
                      encoder.encode(
                        `event: text_delta\ndata: ${JSON.stringify({ messageId: "m1", text })}\n\n`,
                      ),
                    );
                  finish = () => {
                    controller.enqueue(
                      encoder.encode(
                        `event: done\ndata: ${JSON.stringify({ stopReason: "end", pendingActions: 0 })}\n\n`,
                      ),
                    );
                    controller.close();
                  };
                },
              }),
              { headers: { "Content-Type": "text/event-stream" } },
            ),
          );
        },
      );
      await renderAt(start);

      const box = await screen.findByLabelText("Mensaje para el asistente");
      await userEvent.type(box, "Hola{Enter}");

      await expectWhere(`${base}/c/c9`);
      // El foco se queda en el compositor: la navegación interna no lo lleva al encabezado.
      await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
      expect(document.activeElement).not.toBe(
        document.querySelector("#contenido h1"),
      );

      await waitFor(() => expect(signal).toBeDefined());
      act(() => push("Respuesta en curso"));
      expect(await screen.findByText("Respuesta en curso")).toBeVisible();
      expect(signal!.aborted).toBe(false);
      act(() => finish());
      await waitFor(() =>
        expect(screen.queryByRole("button", { name: "Detener" })).toBeNull(),
      );
    },
  );
});

describe("asistente · foco al cambiar de pantalla", () => {
  it("elegir una conversación en la lista no mueve el foco; subir con «volver» sí lo lleva al encabezado", async () => {
    await renderAt("/asistente");
    const row = await screen.findByRole("link", { name: /Plan de la semana/ });
    row.focus();
    await userEvent.click(row);
    await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
    await expectWhere("/asistente/c/c1");
    expect(document.activeElement).not.toBe(
      document.querySelector("#contenido h1"),
    );

    await userEvent.click(back());
    await waitFor(() =>
      expect(document.activeElement).toBe(
        document.querySelector("#contenido h1"),
      ),
    );
  });
});
