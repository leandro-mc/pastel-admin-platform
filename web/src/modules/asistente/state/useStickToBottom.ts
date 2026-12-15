import {
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
} from "react";

/** Distancia al final (en px) bajo la cual se considera que la persona sigue «pegada» al final; incluye pie y barra inferior. */
const NEAR_BOTTOM = 180;

const distanceToEnd = () =>
  document.documentElement.scrollHeight - (window.scrollY + window.innerHeight);

/**
 * Desplazamiento automático de un chat que se desplaza con el documento (el shell no usa contenedores internos). Mientras
 * llega la respuesta sigue al final, pero si la persona sube deja de moverla y ofrece «Ir al final». `content` es lo que crece.
 */
export function useStickToBottom(content: unknown) {
  const pinned = useRef(true);
  const root = useRef<HTMLDivElement>(null);
  const [away, setAway] = useState(false);

  const toEnd = useCallback((smooth = false) => {
    const reduce = window.matchMedia(
      "(prefers-reduced-motion: reduce)",
    ).matches;
    window.scrollTo({
      top: document.documentElement.scrollHeight,
      behavior: smooth && !reduce ? "smooth" : "auto",
    });
    pinned.current = true;
    setAway(false);
  }, []);

  useEffect(() => {
    const onScroll = () => {
      const near = distanceToEnd() < NEAR_BOTTOM;
      pinned.current = near;
      setAway(!near);
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  // Cada cambio del contenido: si seguía pegada al final, lo acompaña (antes de pintar, sin parpadeo).
  useLayoutEffect(() => {
    if (pinned.current)
      window.scrollTo({ top: document.documentElement.scrollHeight });
  }, [content]);

  // Lo que crece sin cambiar `content` (bloques de código, tablas, un campo que se agranda) también se acompaña.
  useEffect(() => {
    const element = root.current;
    if (!element || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(() => {
      if (pinned.current)
        window.scrollTo({ top: document.documentElement.scrollHeight });
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  /** Al enviar, la persona quiere ver su mensaje y la respuesta aunque hubiera subido. */
  const follow = useCallback(() => {
    pinned.current = true;
  }, []);

  /** Si seguía pegada al final, la vuelve a dejar ahí (p. ej. cuando el teclado del móvil achica el espacio visible). */
  const keep = useCallback(() => {
    if (pinned.current)
      window.scrollTo({ top: document.documentElement.scrollHeight });
  }, []);

  return { root, away, toEnd, follow, keep };
}
