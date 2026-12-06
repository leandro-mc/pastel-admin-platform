import { Check, MessageCircle, Phone, PhoneMissed, X } from "lucide-react";
import { useState } from "react";
import { useNotify } from "@/core/notifications";
import { Button } from "@/core/ui";
import { useSetDeliveryStatus } from "../../api/mutations";
import type { ShipmentDetail } from "../../api/schemas";
import { FormAlert } from "../../components/FormAlert";
import { formatDate, formatKg, formatPhone, whatsAppLink } from "../../format";
import { strings } from "../../strings";
import { primaryButton, secondaryButton } from "../../styles";

const t = strings.shipments.queue;

/**
 * Convocatoria de una persona a la vez: a quién toca, cómo escribirle o llamarle y qué respondió. Nada se envía solo.
 * «No contestó» la deja para el final sin cambiar su estado.
 */
export function CallQueue({
  detail,
  product,
}: {
  detail: ShipmentDetail;
  product: string;
}) {
  const notify = useNotify();
  const setStatus = useSetDeliveryStatus();
  const [postponed, setPostponed] = useState<string[]>([]);
  const pending = detail.deliveries.filter(
    (delivery) => delivery.status === "Requested",
  );
  const current =
    pending.find((delivery) => !postponed.includes(delivery.id)) ??
    pending.find((d) => d.id === postponed[0]);
  if (!current) return null;

  const asked = detail.deliveries.filter(
    (delivery) => delivery.status !== "NoDelivery",
  );
  const confirmed = asked.length - pending.length;
  const phone = current.primaryPhone;
  const answer = (status: "Confirmed" | "NoDelivery") =>
    setStatus.mutate(
      {
        shipmentId: detail.summary.id,
        deliveryId: current.id,
        status,
        version: current.version,
      },
      {
        onSuccess: () =>
          notify(
            status === "Confirmed"
              ? t.confirmed
              : t.declined(formatKg(current.requestedKg)),
          ),
      },
    );

  return (
    <section
      aria-label={t.title}
      className="flex flex-col gap-2 rounded-2xl border border-l-4 border-line border-l-accent-strong bg-surface px-4 py-3"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-[0.68rem] font-bold tracking-widest text-accent-strong uppercase">
          {t.title}
        </p>
        <p className="text-xs text-muted">
          {t.progress(confirmed, asked.length)}
        </p>
      </div>
      <progress
        value={confirmed}
        max={asked.length}
        aria-label={t.progress(confirmed, asked.length)}
        className="h-1.5 w-full accent-accent-strong"
      />
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p aria-live="polite" className="text-base text-fg">
          <strong>{current.producerName}</strong> ·{" "}
          {formatKg(current.requestedKg)}
          {phone ? (
            <span className="text-muted"> · {formatPhone(phone)}</span>
          ) : null}
        </p>
        {phone ? (
          <div className="flex flex-wrap gap-2">
            <a
              className={primaryButton}
              href={whatsAppLink(
                phone,
                strings.shipments.deliveries.request(
                  current.producerName,
                  formatDate(detail.summary.shipmentDate),
                  formatKg(current.requestedKg),
                  product,
                ),
              )}
              target="_blank"
              rel="noopener noreferrer"
            >
              <MessageCircle aria-hidden="true" className="size-4" />
              {strings.shipments.deliveries.whatsapp}
            </a>
            <a className={secondaryButton} href={`tel:+506${phone}`}>
              <Phone aria-hidden="true" className="size-4" />
              {strings.shipments.deliveries.call}
            </a>
          </div>
        ) : null}
      </div>
      <div className="flex flex-wrap items-center gap-2 border-t border-line pt-2">
        <span className="text-xs text-muted">{t.answer}</span>
        <Button
          variant="secondary"
          disabled={setStatus.isPending}
          onClick={() => answer("Confirmed")}
        >
          <Check aria-hidden="true" className="size-4" />
          {t.yes}
        </Button>
        <Button
          variant="secondary"
          disabled={setStatus.isPending}
          onClick={() => answer("NoDelivery")}
        >
          <X aria-hidden="true" className="size-4" />
          {t.no}
        </Button>
        {pending.length > 1 ? (
          <Button
            variant="ghost"
            onClick={() =>
              setPostponed((list) => [
                ...list.filter((id) => id !== current.id),
                current.id,
              ])
            }
          >
            <PhoneMissed aria-hidden="true" className="size-4" />
            {t.later}
          </Button>
        ) : null}
      </div>
      <FormAlert error={setStatus.error} />
    </section>
  );
}
