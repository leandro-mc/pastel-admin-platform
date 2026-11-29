import { useEffect } from "react";
import logo from "../assets/balance-logo.svg";
import { strings } from "../strings";

/** Título de la pestaña (la sección, nunca el nombre del grupo) y logo de Balance mientras se está en la aplicación. */
export function usePageIdentity(section: string) {
  useEffect(() => {
    const previous = document.title;
    document.title = `${section} · ${strings.name}`;
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.type = "image/svg+xml";
    icon.href = logo;
    document.head.append(icon);
    return () => {
      document.title = previous;
      icon.remove();
    };
  }, [section]);
}
