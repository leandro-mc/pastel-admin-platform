import type { RouteObject } from "react-router";
import { canAccess } from "../modules";
import type {
  ModuleAppEntry,
  ModuleManifest,
  ModuleNavItem,
} from "@/core/modules/types";

/** Quién puede entrar al módulo que ofrece la entrada (sesión y permisos de la persona). */
export type EntryAccess = {
  isAuthenticated: boolean;
  hasPermission: (code: string) => boolean;
};

/** Módulo que ofrece una entrada a las demás apps (el Asistente), si el paquete lo incluye. */
export function appEntryHost(
  modules: readonly ModuleManifest[],
): ModuleManifest | null {
  return modules.find((module) => module.appEntry) ?? null;
}

/**
 * Apps que reciben la entrada: las de producto menos la que la ofrece (esa ya la tiene completa). Workspace
 * (`identity`) es configuración de la plataforma, no una app.
 */
export function receivesAppEntry(
  host: ModuleManifest,
  module: ModuleManifest,
): boolean {
  return module.code !== host.code && module.code !== "identity";
}

/**
 * Ítem de menú de la entrada para la app activa, o `null`: sin módulo que la ofrezca en el paquete, sin sesión o sin el
 * permiso del módulo, o en una app que no la recibe. El servidor autoriza igualmente cada operación.
 */
export function appEntryNavItem(
  current: ModuleManifest | null,
  modules: readonly ModuleManifest[],
  access: EntryAccess,
): ModuleNavItem | null {
  const host = appEntryHost(modules);
  if (!host?.appEntry || !current || !receivesAppEntry(host, current))
    return null;
  if (!canAccess(host, access)) return null;
  return {
    label: host.appEntry.label,
    to: host.appEntry.path,
    icon: host.appEntry.icon,
  };
}

/**
 * Menú completo de una app: la entrada del Asistente va PRIMERO, luego los destinos propios y, al final, lo que la
 * plataforma añade para quien administra cuentas («Accesos»).
 */
export function composeMenu(
  own: readonly ModuleNavItem[],
  entry: ModuleNavItem | null,
  access: ModuleNavItem | null,
): ModuleNavItem[] {
  return [...(entry ? [entry] : []), ...own, ...(access ? [access] : [])];
}

/**
 * Rutas que monta la entrada bajo cada app: su pantalla (`<path>`) y sus pantallas hijas (`<path>/<ruta>`). Son hermanas, no
 * anidadas, y las del mismo módulo comparten el componente: pasar de una a otra no lo desmonta (el chat conserva su sesión).
 */
export function appEntryChildren(entry: ModuleAppEntry): RouteObject[] {
  return [
    { path: entry.path, lazy: entry.lazy },
    ...(entry.routes ?? []).flatMap((route) =>
      route.path
        ? [{ path: `${entry.path}/${route.path}`, lazy: route.lazy }]
        : [],
    ),
  ];
}
