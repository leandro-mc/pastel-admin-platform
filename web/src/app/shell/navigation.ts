import { matchPath } from "react-router";
import type {
  ModuleAppEntry,
  ModuleManifest,
  ModuleNavItem,
  ModuleRoute,
} from "@/core/modules/types";
import { routes } from "../routes";
import { shellStrings } from "../strings";

/** Nombre con el que se identifica una app en el shell (Identity se presenta como «Pastel Workspace»). */
export function appName(module: ModuleManifest): string {
  return module.code === "identity" ? shellStrings.workspaceName : module.name;
}

export function matchesPath(pathname: string, basePath: string): boolean {
  return pathname === basePath || pathname.startsWith(`${basePath}/`);
}

/** Ítems que declara la app; si no declara ninguno, un único «Inicio» (un módulo sin navegación sigue siendo alcanzable). */
export function navItemsOf(module: ModuleManifest): readonly ModuleNavItem[] {
  return module.nav.length > 0
    ? module.nav
    : [{ label: shellStrings.home, to: "", icon: module.icon }];
}

/** Ítems que la persona puede ver. El servidor autoriza igualmente cada operación. */
export function visibleNavItems(
  module: ModuleManifest,
  hasPermission: (code: string) => boolean,
): readonly ModuleNavItem[] {
  return navItemsOf(module).filter(
    (item) =>
      !item.requiredPermission || hasPermission(item.requiredPermission),
  );
}

export function itemHref(module: ModuleManifest, item: ModuleNavItem): string {
  return item.to ? `${module.basePath}/${item.to}` : module.basePath;
}

/**
 * Ítem activo: el que tenga la coincidencia más específica. La raíz del módulo (`to: ""`) solo coincide exacta, para que
 * «Inicio» no quede activo en todas las subpáginas. `alsoActiveOn` aporta rutas de detalle declaradas por el módulo.
 */
export function activeNavItem(
  module: ModuleManifest,
  items: readonly ModuleNavItem[],
  pathname: string,
): ModuleNavItem | undefined {
  let best: ModuleNavItem | undefined;
  let bestLength = -1;
  for (const item of items) {
    const candidates: [string, boolean][] = [
      [item.to, item.to === ""],
      ...(item.alsoActiveOn ?? []).map((rel): [string, boolean] => [
        rel,
        rel === "",
      ]),
    ];
    for (const [rel, exact] of candidates) {
      const target = rel ? `${module.basePath}/${rel}` : module.basePath;
      const hit = exact ? pathname === target : matchesPath(pathname, target);
      if (hit && target.length > bestLength) {
        best = item;
        bestLength = target.length;
      }
    }
  }
  return best;
}

export type Crumb = { label: string; to?: string };

/** Segmentos de `pathname` bajo `basePath` (`/brisa/mes` → `["mes"]`). */
function segmentsUnder(pathname: string, basePath: string): string[] {
  return pathname.slice(basePath.length).split("/").filter(Boolean);
}

/** Rutas con nombre de una app: las de su manifiesto y las hijas de la entrada que le ofrece otro módulo (el Asistente). */
function routeCrumbs(
  module: ModuleManifest,
  entry: ModuleAppEntry | null | undefined,
): { pattern: string; crumb?: string }[] {
  const named = (base: string, list: readonly ModuleRoute[] = []) =>
    list.flatMap((route) =>
      route.path
        ? [{ pattern: `${base}/${route.path}`, crumb: route.crumb }]
        : [],
    );
  return [
    ...named(module.basePath, module.routes),
    ...(entry ? named(`${module.basePath}/${entry.path}`, entry.routes) : []),
  ];
}

/**
 * Nombre de la pantalla en `path` (ruta absoluta): el que aportó la página (`useCrumbLabel`), el `crumb` de la ruta del
 * manifiesto que la sirve o, si es un destino de la navegación, su etiqueta. Sin ninguno, esa ruta no aporta miga.
 */
function labelAt(
  module: ModuleManifest,
  entry: ModuleAppEntry | null | undefined,
  items: readonly ModuleNavItem[],
  path: string,
  labels: Readonly<Record<string, string>>,
): string | undefined {
  if (labels[path]) return labels[path];
  const serving = routeCrumbs(module, entry).filter((route) =>
    matchPath({ path: route.pattern, end: true }, path),
  );
  // Como el router: la ruta fija (`grupos/nuevo`) gana a la dinámica (`grupos/:groupId`).
  const route = serving.find((r) => !r.pattern.includes(":")) ?? serving[0];
  if (route?.crumb) return route.crumb;
  if (path === `${module.basePath}/accesos`) return shellStrings.appAccess.nav;
  return items.find((item) => item.to && itemHref(module, item) === path)
    ?.label;
}

/**
 * Migas de la ubicación: la app y, por cada tramo de la URL que es una pantalla con nombre, esa pantalla (cada una
 * enlaza a su ruta; la última es la página actual y no es enlace). La jerarquía sale de la URL, así que un módulo solo
 * declara el `crumb` de sus rutas. Si la pantalla cuelga de un destino de la navegación que la URL no contiene
 * (`alsoActiveOn`), ese destino va como padre. `entry` es la entrada que otro módulo ofrece a esta app (sus pantallas hijas
 * también aportan migas).
 */
export function buildTrail(input: {
  pathname: string;
  module: ModuleManifest | null;
  items: readonly ModuleNavItem[];
  labels: Readonly<Record<string, string>>;
  entry?: ModuleAppEntry | null;
}): Crumb[] {
  const { pathname, module, items, labels, entry } = input;
  const account = shellStrings.account;
  if (pathname === routes.account) return [{ label: account.mine }];
  if (pathname === routes.password)
    return [
      { label: account.mine, to: routes.account },
      { label: account.security },
    ];
  if (pathname === routes.accountEmail)
    return [
      { label: account.mine, to: routes.account },
      { label: account.confirmEmail },
    ];
  if (pathname === routes.agents) return [{ label: account.agents }];
  if (pathname === routes.agentsAuthorize)
    return [
      { label: account.agents, to: routes.agents },
      { label: account.authorizeAgent },
    ];
  if (!module) return [];

  const trail: Crumb[] = [{ label: appName(module), to: module.basePath }];
  let path = module.basePath;
  for (const segment of segmentsUnder(pathname, module.basePath)) {
    path += `/${segment}`;
    const label = labelAt(module, entry, items, path, labels);
    if (label) trail.push({ label, to: path });
  }

  // En la raíz de la app la página es la portada, aunque un destino de la navegación la marque activa.
  const active =
    pathname === module.basePath
      ? undefined
      : activeNavItem(module, items, pathname);
  const activeHref = active ? itemHref(module, active) : undefined;
  if (active && activeHref && !trail.some((crumb) => crumb.to === activeHref))
    trail.splice(1, 0, { label: active.label, to: activeHref });

  // La última miga es la página actual: no es un enlace.
  return trail.map((crumb, index) =>
    index === trail.length - 1 ? { label: crumb.label } : crumb,
  );
}

/** Cuántos destinos caben visibles en la barra inferior; con más, el resto va en «Más» (navegación mixta). */
export const BOTTOM_NAV_MAX = 5;
