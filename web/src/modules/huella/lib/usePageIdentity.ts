import { useEffect } from "react";
import { useLocation } from "react-router";
import logo from "../assets/huella-logo.svg";
import { strings } from "../strings";

/** Segmento de la ruta (`/huella/<segmento>`) → nombre de la sección en la pestaña. */
const sections: Record<string, string> = {
  banco: strings.nav.bank,
  cv: strings.nav.studio,
  perfil: strings.nav.profile,
  historial: strings.nav.history,
  ia: strings.nav.ai,
  apariencia: strings.nav.appearance,
  respaldo: strings.nav.backup,
  pronto: strings.nav.interview,
};

/** Pone el logo de Huella como icono de la pestaña y lo quita al salir, para que no lo herede la aplicación siguiente. */
export function useHuellaIcon() {
  useEffect(() => {
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.type = "image/svg+xml";
    icon.href = logo;
    document.head.append(icon);
    return () => icon.remove();
  }, []);
}

/**
 * Identidad de Huella mientras se está en el panel: título de la pestaña («<sección> · Huella», nunca el nombre de una
 * oferta ni de una persona) e icono propio. Al salir se restituye el título anterior.
 */
export function usePageIdentity() {
  const { pathname } = useLocation();
  const section = sections[pathname.split("/")[2] ?? ""] ?? strings.name;
  useHuellaIcon();
  useEffect(() => {
    const previous = document.title;
    document.title = `${section} · ${strings.name}`;
    return () => {
      document.title = previous;
    };
  }, [section]);
}
