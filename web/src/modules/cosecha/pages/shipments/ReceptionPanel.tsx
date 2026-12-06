import { MessageCircle } from "lucide-react";
import { useId, useRef, useState, type FormEvent } from "react";
import { useNotify } from "@/core/notifications";
import { Button, Dialog, StateView, TextField } from "@/core/ui";
import { useRecordReception } from "../../api/mutations";
import type { Delivery, ShipmentDetail } from "../../api/schemas";
import { FormAlert } from "../../components/FormAlert";
import { StatusBadge } from "../../components/StatusBadge";
import { fieldMessage } from "../../errors";
import {
  formatCrc,
  formatDate,
  formatKg,
  parseDecimal,
  toFieldText,
  whatsAppLink,
} from "../../format";
import { strings } from "../../strings";
import {
  linkButton,
  td,
  tdNumber,
  th,
  thNumber,
  densityClass,
  inputClass,
  labelClass,
} from "../../styles";
import { Panel } from "../../components/Panel";
import { DataTable } from "../../components/DataTable";

const t = strings.shipments.reception;

function ReceptionDialog({
  shipmentId,
  delivery,
  closed,
  next,
  onClose,
  onNext,
}: {
  shipmentId: string;
  delivery: Delivery;
  closed: boolean;
  next: Delivery | undefined;
  onClose: () => void;
  onNext: (delivery: Delivery) => void;
}) {
  const goOn = useRef(false);
  const notify = useNotify();
  const record = useRecordReception();
  const registered = delivery.receivedKg !== null;
  const [received, setReceived] = useState(
    toFieldText(delivery.receivedKg ?? delivery.requestedKg),
  );
  const [rejected, setRejected] = useState(toFieldText(delivery.rejectedKg));
  const [quality, setQuality] = useState(delivery.quality ?? "Good");
  const [price, setPrice] = useState(toFieldText(delivery.pricePerKg));
  const [notes, setNotes] = useState(delivery.notes ?? "");
  const [note, setNote] = useState("");
  const [invalid, setInvalid] = useState<Record<string, string>>({});

  const receivedValue = parseDecimal(received);
  const rejectedValue = parseDecimal(rejected) ?? 0;
  const accepted =
    receivedValue === null ? null : receivedValue - rejectedValue;
  const gap =
    receivedValue === null ? null : receivedValue - delivery.requestedKg;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const problems: Record<string, string> = {};
    const priceValue = parseDecimal(price);
    if (receivedValue === null)
      problems.receivedKg = strings.common.invalidNumber;
    if (rejected.trim() !== "" && parseDecimal(rejected) === null)
      problems.rejectedKg = strings.common.invalidNumber;
    if (priceValue === null) problems.pricePerKg = strings.common.invalidNumber;
    setInvalid(problems);
    if (
      Object.keys(problems).length > 0 ||
      receivedValue === null ||
      priceValue === null
    )
      return;
    record.mutate(
      {
        shipmentId,
        deliveryId: delivery.id,
        body: {
          receivedKg: receivedValue,
          rejectedKg: rejectedValue,
          quality,
          notes: notes.trim() || undefined,
          pricePerKg: priceValue,
          note: note.trim() || undefined,
          version: delivery.version,
        },
      },
      {
        onSuccess: () => {
          notify(t.saved);
          if (goOn.current && next) onNext(next);
          else onClose();
        },
      },
    );
  };

  return (
    <Dialog
      className={densityClass}
      title={t.dialogTitle(delivery.producerName)}
      onClose={onClose}
      maxWidthClassName="max-w-2xl"
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <div className="grid grid-cols-2 gap-3">
          <BigNumber
            label={t.receivedKg}
            value={received}
            onChange={setReceived}
            error={
              invalid.receivedKg ?? fieldMessage(record.error, "receivedKg")
            }
          />
          <BigNumber
            label={t.rejectedKg}
            value={rejected}
            onChange={setRejected}
            error={
              invalid.rejectedKg ?? fieldMessage(record.error, "rejectedKg")
            }
          />
        </div>
        <div
          className="rounded-xl bg-accent-soft px-3 py-2 text-fg"
          aria-live="polite"
        >
          <p className="font-bold">
            {t.preview(formatKg(accepted), formatKg(gap))}
          </p>
          <p className="text-xs">
            {t.amountPreview(
              formatCrc(
                accepted === null
                  ? null
                  : Math.round(accepted * (parseDecimal(price) ?? 0) * 100) /
                      100,
              ),
            )}
          </p>
        </div>
        <fieldset>
          <legend className={`mb-1 ${labelClass}`}>{t.reasonsLabel}</legend>
          <div className="flex flex-wrap gap-1.5">
            {t.reasons.map((reason) => (
              <button
                key={reason}
                type="button"
                aria-pressed={hasReason(notes, reason)}
                onClick={() => setNotes((value) => toggleReason(value, reason))}
                className={choiceClass(hasReason(notes, reason))}
              >
                {reason}
              </button>
            ))}
          </div>
        </fieldset>
        <fieldset>
          <legend className={`mb-1 ${labelClass}`}>{t.qualityLabel}</legend>
          <div className="flex flex-wrap gap-1.5">
            {Object.entries(strings.status.quality).map(([value, label]) => (
              <button
                key={value}
                type="button"
                aria-pressed={quality === value}
                onClick={() => setQuality(value)}
                className={choiceClass(quality === value)}
              >
                {label}
              </button>
            ))}
          </div>
        </fieldset>
        <div className="grid gap-4 sm:grid-cols-2">
          <TextField
            label={t.priceLabel}
            hint={t.priceHint}
            inputMode="decimal"
            value={price}
            onChange={(event) => setPrice(event.target.value)}
            error={
              invalid.pricePerKg ?? fieldMessage(record.error, "pricePerKg")
            }
          />
        </div>
        <TextField
          label={t.notes}
          value={notes}
          onChange={(event) => setNotes(event.target.value)}
          error={fieldMessage(record.error, "notes")}
          maxLength={1000}
        />
        {registered || closed ? (
          <TextField
            label={t.changeNote}
            hint={
              closed ? strings.shipments.detail.closedHint : t.changeNoteHint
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
            variant={next ? "secondary" : "primary"}
            onClick={() => (goOn.current = false)}
            loading={record.isPending && !goOn.current}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
          {next ? (
            <Button
              type="submit"
              onClick={() => (goOn.current = true)}
              loading={record.isPending && goOn.current}
              loadingLabel={strings.common.saving}
            >
              {t.saveNext}
            </Button>
          ) : null}
        </div>
      </form>
    </Dialog>
  );
}

const hasReason = (notes: string, reason: string) =>
  notes.split(", ").includes(reason);
const toggleReason = (notes: string, reason: string) =>
  hasReason(notes, reason)
    ? notes
        .split(", ")
        .filter((part) => part !== reason)
        .join(", ")
    : [notes.trim(), reason].filter(Boolean).join(", ");

const choiceClass = (selected: boolean) =>
  `border px-3 text-sm font-semibold ${
    selected
      ? "border-accent-strong bg-accent-soft text-accent-strong"
      : "border-line-strong bg-surface text-fg-secondary hover:bg-accent-soft"
  }`;

function BigNumber({
  label,
  value,
  onChange,
  error,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  error: string | undefined;
}) {
  const id = useId();
  return (
    <div className="flex flex-col gap-1">
      <label htmlFor={id} className={labelClass}>
        {label}
      </label>
      <input
        id={id}
        inputMode="decimal"
        value={value}
        onChange={(event) => onChange(event.target.value)}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? `${id}-error` : undefined}
        className={`${inputClass} h-14! text-center text-2xl! font-bold tabular-nums`}
      />
      {error ? (
        <p id={`${id}-error`} role="alert" className="text-xs text-danger">
          {error}
        </p>
      ) : null}
    </div>
  );
}

/** Recepción en el punto de acopio: lo recibido y rechazado de cada productor, con su monto y fecha prevista de pago. */
export function ReceptionPanel({
  detail,
  canManage,
}: {
  detail: ShipmentDetail;
  canManage: boolean;
}) {
  const [editing, setEditing] = useState<Delivery | null>(null);
  const closed = detail.summary.status === "Closed";
  const deliveries = detail.deliveries.filter(
    (delivery) => delivery.status !== "NoDelivery",
  );
  const pending = deliveries.filter((delivery) => delivery.receivedKg === null);

  return (
    <Panel
      title={t.title}
      description={t.description}
      actions={
        canManage && !closed && pending[0] ? (
          <Button onClick={() => setEditing(pending[0] ?? null)}>
            {t.registerNext}
          </Button>
        ) : undefined
      }
    >
      {deliveries.length === 0 ? (
        <StateView status="empty" title={t.empty} />
      ) : (
        <DataTable className="md:min-w-[56rem]">
          <thead>
            <tr>
              <th className={th}>{t.producer}</th>
              <th className={thNumber}>{t.requested}</th>
              <th className={thNumber}>{t.received}</th>
              <th className={thNumber}>{t.rejected}</th>
              <th className={thNumber}>{t.accepted}</th>
              <th className={thNumber}>{t.price}</th>
              <th className={thNumber}>{t.amount}</th>
              <th className={th}>{t.status}</th>
              <th className={th}>{t.expectedPayment}</th>
              {canManage ? <th className={th}>{t.actions}</th> : null}
            </tr>
          </thead>
          <tbody>
            {deliveries.map((delivery) => (
              <tr key={delivery.id}>
                <td className={td}>{delivery.producerName}</td>
                <td className={tdNumber}>{formatKg(delivery.requestedKg)}</td>
                <td className={tdNumber}>{formatKg(delivery.receivedKg)}</td>
                <td className={tdNumber}>
                  {formatKg(
                    delivery.receivedKg === null ? null : delivery.rejectedKg,
                  )}
                </td>
                <td className={tdNumber}>{formatKg(delivery.acceptedKg)}</td>
                <td className={tdNumber}>{formatCrc(delivery.pricePerKg)}</td>
                <td className={tdNumber}>{formatCrc(delivery.amountCrc)}</td>
                <td className={td}>
                  <StatusBadge kind="delivery" value={delivery.status} />
                </td>
                <td className={td}>
                  {formatDate(delivery.expectedPaymentDate)}
                </td>
                {canManage ? (
                  <td className={td}>
                    <div className="flex flex-wrap items-center gap-2">
                      <Button
                        variant="link"
                        onClick={() => setEditing(delivery)}
                      >
                        {delivery.receivedKg === null ? t.register : t.correct}
                      </Button>
                      {delivery.status === "Received" &&
                      delivery.primaryPhone ? (
                        <a
                          className={`${linkButton} gap-1`}
                          href={whatsAppLink(
                            delivery.primaryPhone,
                            strings.shipments.deliveries.thanks(
                              delivery.producerName,
                              formatDate(detail.summary.shipmentDate),
                              formatKg(delivery.acceptedKg),
                            ),
                          )}
                          target="_blank"
                          rel="noopener noreferrer"
                          aria-label={strings.shipments.deliveries.thankLabel(
                            delivery.producerName,
                          )}
                        >
                          <MessageCircle
                            aria-hidden="true"
                            className="size-4"
                          />
                          {strings.shipments.deliveries.thank}
                        </a>
                      ) : null}
                    </div>
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </DataTable>
      )}
      {editing ? (
        <ReceptionDialog
          key={`${editing.id}-${editing.version}`}
          shipmentId={detail.summary.id}
          delivery={editing}
          closed={closed}
          next={pending.find((delivery) => delivery.id !== editing.id)}
          onNext={setEditing}
          onClose={() => setEditing(null)}
        />
      ) : null}
    </Panel>
  );
}
