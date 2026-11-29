import { useEffect } from "react";
import logo from "../assets/brisa-logo.svg";
import { strings } from "../strings";

/**
 * Identidad de Brisa mientras se está en la aplicación: título de la pestaña (la sección, nunca el texto de una tarea),
 * logo y paleta en `body`, para que alcance también a los diálogos, que se montan fuera de la pantalla.
 */
export function usePageIdentity(section: string) {
  useEffect(() => {
    const previous = document.title;
    document.title = `${section} · ${strings.name}`;
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.type = "image/svg+xml";
    icon.href = logo;
    document.head.append(icon);
    document.body.dataset.module = "brisa";
    return () => {
      document.title = previous;
      icon.remove();
      delete document.body.dataset.module;
    };
  }, [section]);
}
