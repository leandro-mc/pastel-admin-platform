import { useState } from "react";
import { useLocation, useNavigate, useNavigationType } from "react-router";
import { allModules } from "../modules";
import type { Crumb } from "./navigation";
import {
  advance,
  planBack,
  scopeOf,
  startJourney,
  type Journey,
} from "./journey";

export type BackNavigation = {
  /** Si hay algo a donde volver en esta pantalla (la barra de ubicación y la flecha solo se dibujan entonces). */
  visible: boolean;
  go: () => void;
};

/**
 * «Volver» de todo el shell. Lleva la cuenta del recorrido de la persona (`journey.ts`) para que nunca salga de la app
 * en la que está ni regrese a otra sección. El recorrido vive en el estado del shell: recargar lo reinicia.
 */
export function useBackNavigation(trail: readonly Crumb[]): BackNavigation {
  const location = useLocation();
  const type = useNavigationType();
  const navigate = useNavigate();
  const scope = scopeOf(location.pathname, allModules);

  const [journey, setJourney] = useState<Journey>(() =>
    startJourney(location.key, scope),
  );
  let current = journey;
  if (journey.currentKey !== location.key) {
    // Derivado de la ubicación: se calcula al renderizar para que el cambio no se vea un paso tarde.
    current = advance(journey, {
      key: location.key,
      type,
      scope,
      sectionSwitch:
        (location.state as { sectionSwitch?: boolean } | null)
          ?.sectionSwitch === true,
    });
    setJourney(current);
  }

  const plan = planBack({
    journey: current,
    scope,
    pathname: location.pathname,
    parent: trail.length > 1 ? trail[trail.length - 2].to : undefined,
  });
  return {
    visible: plan !== null,
    go: () => {
      if (!plan) return;
      // Subir por ruta reemplaza la entrada actual: si la empujara, el siguiente «volver» regresaría a la pantalla que se acaba de dejar.
      void (plan.kind === "history"
        ? navigate(-1)
        : navigate(plan.to, { replace: true }));
    },
  };
}
