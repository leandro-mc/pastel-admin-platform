import { useEffect, useRef } from "react";
import { useLocation } from "react-router";
import { keepsFocus } from "@/core/routes";

/**
 * Al navegar, el foco pasa al `h1` de la página nueva (la primera carga no lo mueve). Una navegación que la propia
 * pantalla marca con `KEEP_FOCUS` (cambiar de conversación en el chat) conserva el foco donde estaba.
 */
export function useFocusHeadingOnNavigation(): void {
  const { pathname, state } = useLocation();
  const keep = keepsFocus(state);
  const first = useRef(true);
  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    if (keep) return;
    const id = window.requestAnimationFrame(() => {
      const heading = document.querySelector<HTMLElement>("#contenido h1");
      heading?.setAttribute("tabindex", "-1");
      heading?.focus({ preventScroll: false });
    });
    return () => window.cancelAnimationFrame(id);
    // Solo cuando cambia la página: `keep` se lee de la misma ubicación que `pathname`.
  }, [pathname]);
}
