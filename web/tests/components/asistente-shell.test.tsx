import { cleanup, render, screen, within } from "@testing-library/react";
import { Users } from "lucide-react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AuthContext, type AuthContextValue } from "../../src/core/auth";
import type { ModuleManifest } from "../../src/core/modules/types";
import {
  appEntryChildren,
  appEntryHost,
  appEntryNavItem,
  composeMenu,
  receivesAppEntry,
} from "../../src/app/shell/appEntry";
import NavList from "../../src/app/shell/NavList";
import BottomNav from "../../src/app/shell/BottomNav";
import { buildTrail } from "../../src/app/shell/navigation";

// El catálogo real lee el módulo virtual de Vite, que no existe en las pruebas: se reproduce solo `canAccess`.
vi.mock("../../src/app/modules", () => ({
  canAccess: (
    m: { access: string; requiredPermission?: string },
    a: { isAuthenticated: boolean; hasPermission: (code: string) => boolean },
  ) =>
    m.access === "public" ||
    (a.isAuthenticated &&
      (m.access === "authenticated" ||
        (m.requiredPermission
          ? a.hasPermission(m.requiredPermission)
          : false))),
}));

afterEach(cleanup);

const lazy = () => Promise.resolve({ Component: () => null });
const base = { tagline: "x", icon: Users, nav: [], routes: [] };

const assistant = {
  ...base,
  code: "asistente",
  name: "Asistente",
  basePath: "/asistente",
  access: "permission",
  requiredPermission: "asistente.access",
  appEntry: { path: "asistente", label: "Asistente", icon: Users, lazy },
} as unknown as ModuleManifest;
const brisa = {
  ...base,
  code: "brisa",
  name: "Brisa",
  basePath: "/brisa",
  access: "permission",
  requiredPermission: "brisa.access",
} as unknown as ModuleManifest;
const identity = {
  ...brisa,
  code: "identity",
  basePath: "/configuracion",
} as ModuleManifest;

const access = (...permissions: string[]) => ({
  isAuthenticated: true,
  hasPermission: (code: string) => permissions.includes(code),
});

describe("shell · entrada «Asistente» en el menú de cada app", () => {
  const modules = [brisa, assistant];

  it("aparece con el módulo presente y el permiso del asistente", () => {
    expect(
      appEntryNavItem(brisa, modules, access("asistente.access")),
    ).toMatchObject({
      label: "Asistente",
      to: "asistente",
    });
  });

  it("no aparece sin el permiso, sin sesión, o si el paquete no incluye el módulo", () => {
    expect(appEntryNavItem(brisa, modules, access("brisa.access"))).toBeNull();
    expect(
      appEntryNavItem(brisa, modules, {
        isAuthenticated: false,
        hasPermission: () => true,
      }),
    ).toBeNull();
    // Quitar la carpeta del módulo deja el resto como estaba (regla 7 de ARCHITECTURE §2).
    expect(
      appEntryNavItem(brisa, [brisa], access("asistente.access")),
    ).toBeNull();
    expect(appEntryHost([brisa])).toBeNull();
  });

  it("no se agrega al propio asistente ni a Workspace, ni sin app activa", () => {
    expect(receivesAppEntry(assistant, assistant)).toBe(false);
    expect(receivesAppEntry(assistant, identity)).toBe(false);
    expect(receivesAppEntry(assistant, brisa)).toBe(true);
    expect(
      appEntryNavItem(assistant, modules, access("asistente.access")),
    ).toBeNull();
    expect(
      appEntryNavItem(
        identity,
        [identity, assistant],
        access("asistente.access"),
      ),
    ).toBeNull();
    expect(
      appEntryNavItem(null, modules, access("asistente.access")),
    ).toBeNull();
  });

  it("es la PRIMERA opción: antes de los destinos propios y de «Accesos»", () => {
    const own = [{ label: "Semana", to: "", icon: Users }];
    const entry = appEntryNavItem(brisa, modules, access("asistente.access"));
    const accesos = { label: "Accesos", to: "accesos", icon: Users };
    expect(composeMenu(own, entry, accesos).map((i) => i.label)).toEqual([
      "Asistente",
      "Semana",
      "Accesos",
    ]);
    expect(composeMenu(own, null, null).map((i) => i.label)).toEqual([
      "Semana",
    ]);
  });

  it("el menú lateral y la barra inferior la muestran primero y la marcan activa en su ruta", () => {
    const own = [{ label: "Semana", to: "", icon: Users }];
    const entry = appEntryNavItem(brisa, modules, access("asistente.access"));
    const items = composeMenu(own, entry, null);
    const auth = {
      status: "authenticated",
      permissions: new Set<string>(),
      hasPermission: () => true,
    } as unknown as AuthContextValue;
    const ui = (
      <MemoryRouter initialEntries={["/brisa/asistente"]}>
        <AuthContext.Provider value={auth}>
          <NavList module={brisa} items={items} collapsed={false} />
          <BottomNav module={brisa} items={items} />
        </AuthContext.Provider>
      </MemoryRouter>
    );
    render(ui);
    for (const nav of screen.getAllByRole("navigation")) {
      const links = within(nav).getAllByRole("link");
      expect(links.map((l) => l.textContent)).toEqual(["Asistente", "Semana"]);
      expect(links[0]).toHaveAttribute("href", "/brisa/asistente");
      expect(links[0]).toHaveAttribute("aria-current", "page");
      expect(links[1]).not.toHaveAttribute("aria-current");
    }
  });

  it("la miga de la pantalla es «<App> › Asistente»", () => {
    const entry = appEntryNavItem(brisa, modules, access("asistente.access"))!;
    expect(
      buildTrail({
        pathname: "/brisa/asistente",
        module: brisa,
        items: [entry],
        labels: {},
      }),
    ).toEqual([{ label: "Brisa", to: "/brisa" }, { label: "Asistente" }]);
  });

  describe("pantallas hijas de la entrada", () => {
    const entryWithChildren = {
      path: "asistente",
      label: "Asistente",
      icon: Users,
      lazy,
      routes: [
        { path: "c/nueva", crumb: "Nueva conversación", lazy },
        { path: "c/:conversationId", crumb: "Conversación", lazy },
      ],
    };
    const menu = () => [
      appEntryNavItem(brisa, modules, access("asistente.access"))!,
    ];
    const trail = (
      pathname: string,
      labels: Record<string, string> = {},
      entry: typeof entryWithChildren | null = entryWithChildren,
    ) => buildTrail({ pathname, module: brisa, items: menu(), labels, entry });

    it("aportan su miga: «<App> › Asistente › Conversación», y el nombre real que dé la página", () => {
      expect(trail("/brisa/asistente/c/7")).toEqual([
        { label: "Brisa", to: "/brisa" },
        { label: "Asistente", to: "/brisa/asistente" },
        { label: "Conversación" },
      ]);
      expect(
        trail("/brisa/asistente/c/7", { "/brisa/asistente/c/7": "Plan" }).at(
          -1,
        ),
      ).toEqual({ label: "Plan" });
    });

    it("la ruta fija «nueva» gana a la dinámica, y sin `entry` no hay migas hijas", () => {
      expect(trail("/brisa/asistente/c/nueva").at(-1)).toEqual({
        label: "Nueva conversación",
      });
      expect(trail("/brisa/asistente/c/7", {}, null)).toEqual([
        { label: "Brisa", to: "/brisa" },
        { label: "Asistente" },
      ]);
    });

    it("el router las monta junto a la entrada, como hermanas", () => {
      expect(appEntryChildren(entryWithChildren).map((r) => r.path)).toEqual([
        "asistente",
        "asistente/c/nueva",
        "asistente/c/:conversationId",
      ]);
      expect(
        appEntryChildren({ path: "asistente", label: "A", icon: Users, lazy }),
      ).toHaveLength(1);
    });
  });
});
