import { useEffect } from "react";

/** Título de la pestaña mientras la pantalla está abierta (nunca el contenido de una conversación). */
export function usePageTitle(section: string): void {
  useEffect(() => {
    const previous = document.title;
    document.title = `${section} · Pastel`;
    return () => {
      document.title = previous;
    };
  }, [section]);
}
