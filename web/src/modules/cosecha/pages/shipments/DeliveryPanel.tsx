import { Share2 } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { Button, Dialog, StateView, TextField } from "@/core/ui";
import { useRecordOrderDelivery } from "../../api/mutations";
import { useBuyerDetails } from "../../api/queries";
import type {
  BuyerDetail,
  ShipmentDetail,
  ShipmentOrder,
} from "../../api/schemas";
import { ContactLinks } from "../../components/ContactLinks";
import { FormAlert } from "../../components/FormAlert";
import { fieldMessage } from "../../errors";
import {
  formatDate,
  formatKg,
  formatPhone,
  parseDecimal,
  toFieldText,
} from "../../format";
import { cosechaPermissions } from "../../paths";
import { strings } from "../../strings";
import {
  td,
  tdNumber,
  th,
  thNumber,
  densityClass,
  secondaryButton,
} from "../../styles";
import { Panel } from "../../components/Panel";
import { DataTable } from "../../components/DataTable";

const t = strings.shipments.delivery;

function DeliveryDialog({
  shipmentId,
  order,
  closed,
  onClose,
}: {
  shipmentId: string;
  order: ShipmentOrder;
  closed: boolean;
  onClose: () => void;
}) {
  const notify = useNotify();
  const record = useRecordOrderDelivery();
  const registered = order.deliveredKg !== null;
  const [delivered, setDelivered] = useState(
    toFieldText(order.deliveredKg ?? order.plannedKg),
  );
  const [deliveryNote, setDeliveryNote] = useState(order.deliveryNote ?? "");
  const [note, setNote] = useState("");
  const [invalid, setInvalid] = useState<string>();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const value = parseDecimal(delivered);
    if (value === null) {
      setInvalid(strings.common.invalidNumber);
      return;
    }
    setInvalid(undefined);
    record.mutate(
      {
        shipmentId,
        shipmentOrderId: order.id,
        deliveredKg: value,
        deliveryNote: deliveryNote.trim() || undefined,
        note: note.trim() || undefined,
        version: order.version,
      },
      {
        onSuccess: () => {
          notify(t.saved);
          onClose();
        },
      },
    );
  };

  return (
    <Dialog
      className={densityClass}
      title={t.dialogTitle(order.buyerName)}
      onClose={onClose}
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <TextField
          label={t.deliveredKg}
          inputMode="decimal"
          value={delivered}
          onChange={(event) => setDelivered(event.target.value)}
          error={invalid ?? fieldMessage(record.error, "deliveredKg")}
          required
        />
        <TextField
          label={t.deliveryNote}
          value={deliveryNote}
          onChange={(event) => setDeliveryNote(event.target.value)}
          error={fieldMessage(record.error, "deliveryNote")}
          maxLength={500}
        />
        {registered || closed ? (
          <TextField
            label={t.changeNote}
            hint={
              closed
                ? strings.shipments.detail.closedHint
                : strings.common.noteHint
            }
            value={note}
            onChange={(event) => setNote(event.target.value)}
            error={fieldMessage(record.error, "note")}
            maxLength={500}
          />
        ) : null}
        <FormAlert error={record.error} />
        <div className="flex justify-end gap-2">
          <Button variant="secondary" type="button" onClick={onClose}>
            {strings.common.cancel}
          </Button>
          <Button
            type="submit"
            loading={record.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function Stop({ buyer }: { buyer: BuyerDetail | undefined }) {
  if (!buyer) return <>{strings.common.none}</>;
  const contact =
    buyer.contacts.find((item) => item.isPrimary) ?? buyer.contacts[0];
  return (
    <div className="flex flex-col text-left">
      <span>
        {[buyer.address, buyer.zone].filter(Boolean).join(" · ") ||
          strings.common.none}
      </span>
      {buyer.deliveryConditions ? (
        <span className="text-xs text-muted">{buyer.deliveryConditions}</span>
      ) : null}
      {contact?.phone ? (
        <span className="flex flex-wrap items-center gap-x-2 text-xs">
          {contact.name}
          <ContactLinks name={contact.name} phone={contact.phone} />
        </span>
      ) : null}
    </div>
  );
}

/** Texto para quien entrega: cada parada con kilos, dirección, condiciones y a quién llamar. */
function routeSheet(
  detail: ShipmentDetail,
  buyers: Map<string, BuyerDetail>,
): string {
  const stops = detail.orders.map((order, index) => {
    const buyer = buyers.get(order.buyerId);
    const contact =
      buyer?.contacts.find((item) => item.isPrimary) ?? buyer?.contacts[0];
    return [
      `${index + 1}. ${order.buyerName}`,
      t.sheetKg(formatKg(order.plannedKg)),
      [buyer?.address, buyer?.zone].filter(Boolean).join(", "),
      buyer?.deliveryConditions ?? "",
      contact?.phone ? `${contact.name}: ${formatPhone(contact.phone)}` : "",
    ]
      .filter(Boolean)
      .join("\n");
  });
  return [t.sheetTitle(formatDate(detail.summary.shipmentDate)), ...stops].join(
    "\n\n",
  );
}

/** Entrega a compradores: los kilos que realmente recibió cada uno. */
export function DeliveryPanel({
  detail,
  canManage,
}: {
  detail: ShipmentDetail;
  canManage: boolean;
}) {
  const [editing, setEditing] = useState<ShipmentOrder | null>(null);
  const closed = detail.summary.status === "Closed";
  const { hasPermission } = useAuth();
  const seesBuyers = hasPermission(cosechaPermissions.buyersRead);
  const queries = useBuyerDetails(
    detail.orders.map((order) => order.buyerId),
    { enabled: seesBuyers },
  );
  const buyers = new Map(
    queries.flatMap((query) =>
      query.data ? [[query.data.id, query.data] as const] : [],
    ),
  );

  return (
    <Panel
      title={t.title}
      description={t.description}
      actions={
        seesBuyers && detail.orders.length > 0 && buyers.size > 0 ? (
          <a
            className={secondaryButton}
            href={`https://wa.me/?text=${encodeURIComponent(routeSheet(detail, buyers))}`}
            target="_blank"
            rel="noopener noreferrer"
          >
            <Share2 aria-hidden="true" className="size-4" />
            {t.share}
          </a>
        ) : undefined
      }
    >
      {detail.orders.length === 0 ? (
        <StateView status="empty" title={t.empty} />
      ) : (
        <DataTable>
          <thead>
            <tr>
              <th className={th}>{t.buyer}</th>
              {seesBuyers ? <th className={th}>{t.where}</th> : null}
              <th className={th}>{strings.shipments.orders.required}</th>
              <th className={thNumber}>{t.planned}</th>
              <th className={thNumber}>{t.delivered}</th>
              <th className={th}>{t.note}</th>
              {canManage ? <th className={th}>{t.actions}</th> : null}
            </tr>
          </thead>
          <tbody>
            {detail.orders.map((order) => (
              <tr key={order.id}>
                <td className={td}>{order.buyerName}</td>
                {seesBuyers ? (
                  <td className={td}>
                    <Stop buyer={buyers.get(order.buyerId)} />
                  </td>
                ) : null}
                <td className={td}>{formatDate(order.requiredOn)}</td>
                <td className={tdNumber}>{formatKg(order.plannedKg)}</td>
                <td className={tdNumber}>{formatKg(order.deliveredKg)}</td>
                <td className={td}>
                  {order.deliveryNote ?? strings.common.none}
                </td>
                {canManage ? (
                  <td className={td}>
                    <Button variant="link" onClick={() => setEditing(order)}>
                      {order.deliveredKg === null ? t.register : t.correct}
                    </Button>
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </DataTable>
      )}
      {editing ? (
        <DeliveryDialog
          key={`${editing.id}-${editing.version}`}
          shipmentId={detail.summary.id}
          order={editing}
          closed={closed}
          onClose={() => setEditing(null)}
        />
      ) : null}
    </Panel>
  );
}
