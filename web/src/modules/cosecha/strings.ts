import { common } from "./text/common";
import { market } from "./text/market";
import { orders } from "./text/orders";
import { people } from "./text/people";
import { settings } from "./text/settings";
import { reports } from "./text/reports";
import { settlements } from "./text/settlements";
import { shipments } from "./text/shipments";
import { status } from "./text/status";
import { today } from "./text/today";

export const strings = {
  name: "Cosecha",
  tagline: "De la finca al comprador",
  /** Nombre de cada pantalla de detalle en las migas, mientras la página no aporta el nombre real (`useCrumbLabel`). */
  crumb: {
    shipment: "Envío",
    order: "Pedido",
    buyer: "Comprador",
    producer: "Productor",
    statement: "Estado de cuenta",
    lead: "Prospecto",
    quote: "Cotización",
  },
  nav: {
    operation: "Operación",
    people: "Personas",
    money: "Dinero",
    admin: "Administración",
  },
  common,
  status,
  settings,
  people,
  orders,
  shipments,
  settlements,
  reports,
  today,
  market,
} as const;
