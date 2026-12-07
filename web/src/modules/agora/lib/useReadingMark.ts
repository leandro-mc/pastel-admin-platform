import { useEffect } from "react";
import { useMarkSeen } from "../api/mutations";

/** Tiempo con la pieza en pantalla para darla por leída (abrirla y volver enseguida no cuenta). */
export const SEEN_AFTER_SECONDS = 12;

/**
 * Avisa al servidor, una vez, que la persona leyó la pieza: la tuvo abierta y visible `SEEN_AFTER_SECONDS` (no cuenta si la pestaña
 * queda de fondo). Solo con sesión (`active`); sin sesión no se guarda nada. Sirve únicamente para no repetirle en su inicio lo ya leído.
 */
export function useReadingMark(slug: string, active: boolean) {
  const { mutate } = useMarkSeen();

  useEffect(() => {
    if (!active || slug === "") return;
    let visibleSeconds = 0;
    const timer = window.setInterval(() => {
      if (document.visibilityState !== "visible") return;
      visibleSeconds += 1;
      if (visibleSeconds >= SEEN_AFTER_SECONDS) {
        window.clearInterval(timer);
        mutate(slug);
      }
    }, 1000);
    return () => window.clearInterval(timer);
  }, [slug, active, mutate]);
}
