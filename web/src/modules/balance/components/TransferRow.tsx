import type { ReactNode } from "react";
import { strings } from "../strings";
import { Amount } from "./Amount";
import { Avatar } from "./Avatar";

type Transfer = {
  fromId: string;
  fromName: string;
  toId: string;
  toName: string;
  amount: string;
};

/** Un pago sugerido en una tarjeta baja; se resalta el que involucra a la persona que mira. */
export function TransferRow({
  transfer: t,
  me,
  code,
  action,
}: {
  transfer: Transfer;
  me: string;
  code: string;
  action?: ReactNode;
}) {
  const mine = t.fromId === me || t.toId === me;
  const who =
    t.fromId === me
      ? strings.transfer.youPay
      : t.toId === me
        ? strings.transfer.paysYou(t.fromName)
        : strings.transfer.pays(t.fromName);
  return (
    <li
      className={`flex flex-wrap items-center justify-between gap-x-3 gap-y-1 rounded-xl border px-3 py-2 ${mine ? "bg-accent-subtle border-accent/30" : "border-line bg-surface"}`}
    >
      <div className="flex min-w-0 items-center gap-2.5">
        <Avatar name={t.fromName} />
        <div className="min-w-0">
          <p className="text-fg">
            {who}{" "}
            <strong>{t.toId === me ? strings.transfer.you : t.toName}</strong>
          </p>
          <p className="text-xs text-muted">{strings.transfer.direct}</p>
        </div>
      </div>
      <div className="flex items-center gap-2">
        <span className="text-lg font-extrabold tracking-tight text-fg">
          <Amount value={t.amount} code={code} />
        </span>
        {action}
      </div>
    </li>
  );
}
