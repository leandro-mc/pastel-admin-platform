import { useEffect } from "react";
import logo from "../assets/agora-logo.svg";
import { strings } from "../strings";

/** Título de la pestaña para la pantalla actual (la sección, nunca el titular completo); restaura el anterior al salir. */
export function useDocumentTitle(title: string | undefined) {
  useEffect(() => {
    if (!title) return;
    const previous = document.title;
    document.title = `${title} · ${strings.name}`;
    return () => {
      document.title = previous;
    };
  }, [title]);
}

/** Pone el logo de Ágora en la pestaña del navegador mientras se está en la aplicación. */
export function useAgoraFavicon() {
  useEffect(() => {
    const link = document.createElement("link");
    link.rel = "icon";
    link.type = "image/svg+xml";
    link.href = logo;
    document.head.append(link);
    return () => link.remove();
  }, []);
}
