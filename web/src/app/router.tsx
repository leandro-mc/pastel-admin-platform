import { createBrowserRouter, type RouteObject } from "react-router";
import type {
  ModuleManifest,
  ModuleRoute,
  PlatformRoute,
} from "@/core/modules/types";
import RequireAuth from "./guards/RequireAuth";
import RequirePermission from "./guards/RequirePermission";
import ModuleLayout from "./layouts/ModuleLayout";
import RootLayout from "./layouts/RootLayout";
import { MANAGE_ACCESS_PERMISSION } from "@/core/apps";
import { allModules } from "./modules";
import AppAccessPage from "./pages/AppAccessPage";
import HubPage from "./pages/HubPage";
import LoadingScreen from "./pages/LoadingScreen";
import NotFoundPage from "./pages/NotFoundPage";
import RouteErrorPage from "./pages/RouteErrorPage";
import { routes } from "./routes";
import { appEntryChildren, receivesAppEntry } from "./shell/appEntry";

/** Ruta de módulo del manifiesto → ruta de React Router (su miga la lee el shell del manifiesto, no del router). */
function toRoute(route: ModuleRoute): RouteObject {
  if (route.index) return { index: true, lazy: route.lazy };
  return { path: route.path, lazy: route.lazy };
}

/** Rutas de plataforma (absolutas) que aporta un módulo: públicas o con sesión. */
function toPlatformRoute(route: PlatformRoute): RouteObject {
  return {
    path: route.path,
    handle: route.bare ? { bare: true } : undefined,
    lazy: route.lazy,
  };
}

/**
 * Permisos con los que se puede entrar al módulo. Denegar por defecto: un módulo de acceso `permission` sin ningún
 * permiso declarado no admite a nadie. El servidor autoriza igualmente cada operación.
 */
function permissionsOf(module: ModuleManifest): readonly string[] | null {
  if (module.access !== "permission") return null;
  if (module.requiredAnyPermission) return module.requiredAnyPermission;
  return module.requiredPermission ? [module.requiredPermission] : [];
}

/** «Accesos» de la app: lo aporta la plataforma a cada módulo, con sesión y permiso de administrar cuentas. */
function accessRoute(module: ModuleManifest): RouteObject {
  return {
    element: <RequireAuth />,
    children: [
      {
        element: <RequirePermission anyOf={[MANAGE_ACCESS_PERMISSION]} />,
        children: [
          {
            path: "accesos",
            element: <AppAccessPage code={module.code} />,
          },
        ],
      },
    ],
  };
}

/**
 * Entrada que ofrece un módulo a las demás apps (el Asistente): ruta reservada `<app>/<path>`, con sesión y con el permiso del
 * módulo que la ofrece (si no lo tiene, se le ofrece activarlo como a cualquier app de activación propia).
 */
function appEntryRoute(host: ModuleManifest): RouteObject | null {
  const entry = host.appEntry;
  if (!entry) return null;
  return {
    element: <RequireAuth />,
    children: [
      {
        element: (
          <RequirePermission
            anyOf={permissionsOf(host) ?? []}
            appCode={host.code}
          />
        ),
        children: appEntryChildren(entry),
      },
    ],
  };
}

const entryHost = allModules.find((module) => module.appEntry) ?? null;

/**
 * Árbol de un módulo. De afuera hacia adentro: sesión (si no es público) → permiso (si lo exige) → marco del módulo
 * → `errorElement` propio, para que un fallo del módulo conserve su navegación y la barra del shell.
 * El comodín interno da 404 dentro del marco, pero solo a quien ya pasó las guardas (un anónimo va a `/ingresar`).
 */
function moduleRoute(module: ModuleManifest): RouteObject {
  const frame: RouteObject = {
    path: module.basePath,
    element: <ModuleLayout manifest={module} />,
    children: [
      {
        errorElement: <RouteErrorPage />,
        children: [
          ...module.routes.map(toRoute),
          ...(module.code === "identity" ? [] : [accessRoute(module)]),
          ...entryRoutes(module),
          { path: "*", element: <NotFoundPage /> },
        ],
      },
    ],
  };

  const anyOf = permissionsOf(module);
  const guarded: RouteObject = anyOf
    ? {
        element: <RequirePermission anyOf={anyOf} appCode={module.code} />,
        children: [frame],
      }
    : frame;
  return module.access === "public"
    ? guarded
    : { element: <RequireAuth />, children: [guarded] };
}

/** La entrada del Asistente cuelga de cada app de producto, salvo de la que la ofrece (esa trae sus propias pantallas). */
function entryRoutes(module: ModuleManifest): RouteObject[] {
  if (!entryHost || !receivesAppEntry(entryHost, module)) return [];
  const route = appEntryRoute(entryHost);
  return route ? [route] : [];
}

const platformRoutes = allModules.flatMap((m) => m.platformRoutes ?? []);

/**
 * Router de la aplicación. Se arma solo con lo que declaran los manifiestos del paquete (`virtual:pastel-modules`):
 * quitar un módulo es quitar su carpeta. `/` es el hub; lo demás sin coincidencia es 404.
 */
export const router = createBrowserRouter([
  {
    element: <RootLayout />,
    errorElement: <RouteErrorPage />,
    hydrateFallbackElement: <LoadingScreen />,
    children: [
      {
        // Mantiene la barra del shell cuando falla una ruta (el `errorElement` raíz sustituye al layout completo).
        errorElement: <RouteErrorPage />,
        children: [
          { path: routes.home, element: <HubPage /> },
          ...platformRoutes.filter((r) => !r.session).map(toPlatformRoute),
          {
            element: <RequireAuth />,
            children: platformRoutes
              .filter((r) => r.session)
              .map(toPlatformRoute),
          },
          ...allModules.map(moduleRoute),
          { path: "*", element: <NotFoundPage /> },
        ],
      },
    ],
  },
]);
