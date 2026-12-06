import type { NavigationType } from "react-router";
import { matchesPath } from "./navigation";
import { routes } from "../routes";

/** Estado de navegación con el que el menú marca un cambio de sección (`routerOptions={{ state: SECTION_SWITCH }}`). */
export const SECTION_SWITCH = { sectionSwitch: true } as const;

/** Ámbito de las pantallas de plataforma (cuenta, inicio, rutas desconocidas): no pertenecen a ninguna app. */
export const GLOBAL_SCOPE = "global";

/** App a la que pertenece una ruta: su código, o `GLOBAL_SCOPE`. */
export function scopeOf(
  pathname: string,
  apps: readonly { code: string; basePath: string }[],
): string {
  return (
    apps.find((app) => matchesPath(pathname, app.basePath))?.code ??
    GLOBAL_SCOPE
  );
}

/**
 * Recorrido de la persona dentro de una app: las ubicaciones que visitó (por su `key`), dónde está y dónde empezó la
 * sección actual. «Volver» solo retrocede mientras haya algo entre el inicio de la sección y la ubicación actual, así
 * nunca regresa a otra sección ni a otra app.
 */
export type Journey = {
  keys: readonly string[];
  position: number;
  /** Posición donde empezó la sección actual. */
  start: number;
  scope: string;
  currentKey: string;
};

export function startJourney(key: string, scope: string): Journey {
  return { keys: [key], position: 0, start: 0, scope, currentKey: key };
}

/**
 * Registra una navegación. Empieza una sección nueva al cambiar de app o cuando el menú lo marca (`sectionSwitch`);
 * los enlaces dentro de una página continúan la sección. Una ubicación que no es del recorrido (historial anterior a
 * esta sesión) empieza uno nuevo.
 */
export function advance(
  journey: Journey,
  next: {
    key: string;
    type: `${NavigationType}`;
    scope: string;
    sectionSwitch: boolean;
  },
): Journey {
  let keys = journey.keys;
  let position = journey.position;
  if (next.type === "PUSH") {
    keys = [...keys.slice(0, position + 1), next.key];
    position = keys.length - 1;
  } else if (next.type === "REPLACE") {
    keys = keys.map((key, index) => (index === position ? next.key : key));
  } else {
    const known = keys.indexOf(next.key);
    if (known >= 0) position = known;
    else {
      keys = [next.key];
      position = 0;
    }
  }
  const unknownEntry = next.type === "POP" && !journey.keys.includes(next.key);
  const freshSection =
    next.scope !== journey.scope || next.sectionSwitch || unknownEntry;
  return {
    keys,
    position,
    start: freshSection ? position : Math.min(journey.start, position),
    scope: next.scope,
    currentKey: next.key,
  };
}

export type BackPlan =
  | { kind: "history" }
  | { kind: "path"; to: string };

/**
 * A dónde lleva «volver», o `null` si no corresponde mostrarlo. Dentro de una app solo se muestra en una pantalla con
 * nivel superior: retrocede por el recorrido de la sección y, sin él, sube un nivel por las migas (siempre de la misma
 * app). En una pantalla de plataforma (cuenta) vuelve a donde se estaba.
 */
export function planBack(input: {
  journey: Journey;
  scope: string;
  pathname: string;
  parent: string | undefined;
}): BackPlan | null {
  const { journey, scope, pathname, parent } = input;
  const canStepBack = journey.position > journey.start;
  if (scope !== GLOBAL_SCOPE) {
    if (!parent) return null;
    return canStepBack ? { kind: "history" } : { kind: "path", to: parent };
  }
  if (pathname === routes.home) return null;
  if (canStepBack) return { kind: "history" };
  if (parent) return { kind: "path", to: parent };
  return journey.position > 0
    ? { kind: "history" }
    : { kind: "path", to: routes.home };
}
