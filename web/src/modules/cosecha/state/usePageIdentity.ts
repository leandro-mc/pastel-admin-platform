import { useEffect } from "react";
import { useLocation } from "react-router";
import logo from "../assets/cosecha-logo.svg";
import { strings } from "../strings";

const sections: Record<string, string> = {
  "": strings.today.title,
  envios: strings.shipments.title,
  pedidos: strings.orders.title,
  "mis-pedidos": strings.orders.mine.title,
  compradores: strings.people.buyers.title,
  productores: strings.people.producers.title,
  liquidacion: strings.settlements.title,
  reportes: strings.reports.title,
  configuracion: strings.settings.title,
  mercado: strings.market.title,
};

const m = strings.market.tabs;
const marketSections: Record<string, string> = {
  prospectos: m.leads,
  importar: strings.market.leads.import,
  contacto: m.outreach,
  muestras: m.samples,
  cotizaciones: m.quotes,
  ferias: m.fairs,
  precios: m.prices,
  kit: m.kit,
  ruta: m.route,
};

/**
 * Identidad de Cosecha mientras se está en la aplicación: título de la pestaña (la sección, nunca un nombre de persona),
 * logo, paleta en `body` (alcanza a los diálogos) y el modo campo en la raíz.
 */
export function usePageIdentity(fieldMode: boolean) {
  const { pathname } = useLocation();
  const [, , area = "", sub = ""] = pathname.split("/");
  const section =
    (area === "mercado" ? marketSections[sub] : undefined) ??
    sections[area] ??
    strings.name;

  useEffect(() => {
    const previous = document.title;
    document.title = `${section} · ${strings.name}`;
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.type = "image/svg+xml";
    icon.href = logo;
    document.head.append(icon);
    document.body.dataset.module = "cosecha";
    return () => {
      document.title = previous;
      icon.remove();
      delete document.body.dataset.module;
    };
  }, [section]);

  useEffect(() => {
    document.documentElement.dataset.campo = fieldMode ? "on" : "off";
    return () => {
      delete document.documentElement.dataset.campo;
    };
  }, [fieldMode]);
}
