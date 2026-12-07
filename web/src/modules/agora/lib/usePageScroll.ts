import { useEffect, useLayoutEffect, useRef } from "react";
import { useLocation, useNavigationType } from "react-router";

/** Posición vertical de cada entrada del historial (por `location.key`), mientras dure la pestaña. */
const positions = new Map<string, number>();
const MAX_REMEMBERED = 50;
/** Tiempo en que se vigila que el shell, al enfocar el `h1` de la página, no la devuelva arriba. */
const GUARD_MS = 1000;

function remember(key: string, top: number) {
  positions.delete(key);
  positions.set(key, top);
  if (positions.size > MAX_REMEMBERED)
    positions.delete(positions.keys().next().value as string);
}

/**
 * Desplazamiento de las pantallas de lectura, como en una red social: al volver con «atrás» (o con el gesto del teléfono) la
 * pantalla queda donde se dejó; al llegar por un enlace empieza arriba. `ready` indica que el contenido ya está pintado (por
 * ejemplo, las tandas del flujo que estaban en memoria), porque antes no hay altura a la cual volver.
 */
export function usePageScroll(ready: boolean) {
  const { key } = useLocation();
  const navigation = useNavigationType();
  const settledFor = useRef<string | null>(null);

  // El navegador no debe adelantarse a restaurar por su cuenta (lo haría antes de que exista el contenido).
  useEffect(() => {
    if (!("scrollRestoration" in window.history)) return;
    const previous = window.history.scrollRestoration;
    window.history.scrollRestoration = "manual";
    return () => {
      window.history.scrollRestoration = previous;
    };
  }, []);

  const lastTop = useRef(0);

  // Se recuerda la última posición a la que llegó la persona. Al salir se guarda esa (no la que se lee en ese momento: el shell
  // ya cambió su barra y el navegador ajusta el desplazamiento) y se deja de escuchar antes del `scroll` que provoca el cambio.
  useLayoutEffect(() => {
    let frame = 0;
    const onScroll = () => {
      lastTop.current = window.scrollY;
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => remember(key, lastTop.current));
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("scroll", onScroll);
      if (settledFor.current === key) remember(key, lastTop.current);
    };
  }, [key]);

  useLayoutEffect(() => {
    if (!ready || settledFor.current === key) return;
    settledFor.current = key;
    const saved = navigation === "POP" ? positions.get(key) : undefined;
    window.scrollTo({ top: saved ?? 0, left: 0, behavior: "instant" });
    lastTop.current = window.scrollY;
    if (!saved) return;

    // Al navegar, el shell enfoca el `h1` de la página (accesibilidad) y eso la sube. Si pasa, se vuelve al lugar antes de pintar.
    const back = () =>
      queueMicrotask(() =>
        window.scrollTo({ top: saved, left: 0, behavior: "instant" }),
      );
    const onFocus = (event: FocusEvent) => {
      if (event.target instanceof HTMLHeadingElement) {
        back();
        stop();
      }
    };
    const timer = window.setTimeout(() => stop(), GUARD_MS);
    const stop = () => {
      window.clearTimeout(timer);
      window.removeEventListener("focusin", onFocus, true);
    };
    window.addEventListener("focusin", onFocus, true);
    return stop;
  }, [ready, key, navigation]);
}
