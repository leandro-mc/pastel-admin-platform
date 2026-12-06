import { plural } from "./plural";

export const today = {
  title: "Hoy",
  description: (date: string) => `${date} · lo que requiere su atención ahora.`,
  planShipment: "Planificar envío",
  newOrder: "Nuevo pedido",
  kpis: {
    next: "Próximo envío",
    none: "Sin envíos por delante",
    unconfirmed: "Por confirmar",
    unconfirmedHint: (count: number) =>
      count === 1 ? "productor" : "productores",
    pending: "Por registrar",
    pendingHint: (receptions: number, deliveries: number) =>
      `${plural(receptions, "recepción", "recepciones")} · ${plural(deliveries, "entrega", "entregas")}`,
    owed: "Por pagar",
    owedHint: (count: number) =>
      count === 0
        ? "Nadie con saldo"
        : `a ${plural(count, "productor", "productores")}`,
  },
  next: {
    title: "Siguiente acción",
    idle: "Todo al día",
    idleHint: "No hay nada atrasado. Puede planificar el siguiente envío.",
    receive: (date: string, count: number) => ({
      title: `Registrar ${plural(count, "recepción", "recepciones")} del envío del ${date}`,
      why: "Sin lo recibido no se sabe qué se debe pagar.",
      button: "Ir a Recepción",
    }),
    deliver: (date: string, count: number) => ({
      title: `Registrar ${plural(count, "entrega", "entregas")} del envío del ${date}`,
      why: "Así se actualizan los pedidos y el margen.",
      button: "Ir a Entrega",
    }),
    close: (date: string) => ({
      title: `Cerrar el envío del ${date}`,
      why: "Todo está registrado y su fecha ya pasó.",
      button: "Abrir envío",
    }),
    allocate: (date: string, kg: string) => ({
      title: `Repartir ${kg} para el envío del ${date}`,
      why: "Todavía no se ha pedido fruta a ningún productor.",
      button: "Ir al reparto",
    }),
    complete: (date: string, kg: string) => ({
      title: `Faltan ${kg} por pedir para el envío del ${date}`,
      why: "Lo solicitado no alcanza el objetivo.",
      button: "Revisar el reparto",
    }),
    call: (date: string, count: number) => ({
      title: `Confirmar ${plural(count, "productor", "productores")} para el envío del ${date}`,
      why: "Llámelos o escríbales y anote su respuesta.",
      button: "Convocar",
    }),
  },
  attention: {
    title: "Atención",
    none: "Nada pendiente de atención.",
    overdue: (date: string) =>
      `El envío del ${date} sigue abierto y su fecha ya pasó.`,
    shortfall: (date: string, kg: string) =>
      `Envío del ${date}: faltan ${kg} por pedir.`,
    payment: (name: string, amount: string, date: string) =>
      `Pago a ${name}: ${amount}${date ? `, previsto el ${date}` : ""}.`,
  },
  shipmentsTitle: "Envíos abiertos",
  shipmentsEmpty: "No hay envíos abiertos. Planifique el siguiente.",
  columns: {
    date: "Envío",
    status: "Estado",
    target: "Objetivo",
    difference: "Diferencia",
    pending: "Pendiente",
  },
  pendingSummary: (
    unconfirmed: number,
    receptions: number,
    deliveries: number,
  ) =>
    [
      unconfirmed ? `${unconfirmed} sin confirmar` : "",
      receptions ? plural(receptions, "recepción", "recepciones") : "",
      deliveries ? plural(deliveries, "entrega", "entregas") : "",
    ]
      .filter(Boolean)
      .join(" · ") || "Al día",
  noAccess:
    "Su cuenta todavía no tiene pantallas disponibles en Cosecha. Pida acceso a quien administra las cuentas.",
} as const;
