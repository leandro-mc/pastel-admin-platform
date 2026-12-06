import type { Today } from "../../api/schemas";

export type OpenShipment = Today["shipments"][number];
export type Step =
  "receive" | "deliver" | "close" | "allocate" | "complete" | "call";
export type NextAction = {
  step: Step;
  shipment: OpenShipment;
  tab: "orders" | "producers" | "reception" | "delivery";
};

/**
 * Lo siguiente que conviene hacer, en el orden en que se atrasa el trabajo: primero cerrar lo que ya pasó (recibir,
 * entregar, cerrar) y luego preparar lo que viene (repartir, completar el reparto, confirmar productores, recibir hoy).
 */
export function nextAction(
  shipments: OpenShipment[],
  today: string,
): NextAction | null {
  const byDate = [...shipments].sort((a, b) =>
    a.shipmentDate.localeCompare(b.shipmentDate),
  );
  const past = byDate.filter((shipment) => shipment.shipmentDate < today);
  const ahead = byDate.filter((shipment) => shipment.shipmentDate >= today);
  const first = (
    list: OpenShipment[],
    test: (shipment: OpenShipment) => boolean,
    step: Step,
    tab: NextAction["tab"],
  ) => {
    const shipment = list.find(test);
    return shipment ? { step, shipment, tab } : null;
  };
  return (
    first(past, (s) => s.pendingReceptions > 0, "receive", "reception") ??
    first(past, (s) => s.pendingDeliveries > 0, "deliver", "delivery") ??
    first(past, () => true, "close", "orders") ??
    first(
      ahead,
      (s) => s.requestedKg === 0 && s.targetKg > 0,
      "allocate",
      "producers",
    ) ??
    first(ahead, (s) => s.differenceKg < 0, "complete", "producers") ??
    first(ahead, (s) => s.unconfirmedProducers > 0, "call", "producers") ??
    first(
      ahead,
      (s) => s.shipmentDate === today && s.pendingReceptions > 0,
      "receive",
      "reception",
    )
  );
}
