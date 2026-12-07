import type { MouseEvent } from "react";

/**
 * Lleva a una sección de la misma página (por ejemplo «Fuentes»). Se resuelve aquí y no con `#ancla` porque la pantalla
 * tiene su propio desplazamiento; respeta «reducir movimiento» y deja el foco en la sección para quien usa teclado.
 */
export function scrollToSection(id: string) {
  return (event: MouseEvent) => {
    const target = document.getElementById(id);
    if (!target) return;
    event.preventDefault();
    const reduce = window.matchMedia(
      "(prefers-reduced-motion: reduce)",
    ).matches;
    target.scrollIntoView({
      behavior: reduce ? "auto" : "smooth",
      block: "start",
    });
    target.focus({ preventScroll: true });
  };
}
