import type { ReactNode } from "react";
import { strings } from "../strings";
import { Amount } from "./Amount";

type Transfer = { fromId: string; fromName: string; toId: string; toName: string; amount: string };

/** Un pago sugerido en una línea; se resalta el que involucra a la persona que mira. */
export function TransferRow({ transfer: t, me, code, action }: { transfer: Transfer; me: string; code: string; action?: ReactNode }) {
  const mine = t.fromId === me || t.toId === me;
  const who =
    t.fromId === me ? strings.transfer.youPay : t.toId === me ? strings.transfer.paysYou(t.fromName) : strings.transfer.pays(t.fromName);
  return (
    <li className={`flex flex-wrap items-center justify-between gap-x-3 gap-y-1 rounded-md px-2 py-1.5 ${mine ? "bg-accent-soft" : ""}`}>
      <span className="text-fg">
        {who} <strong>{t.toId === me ? strings.transfer.you : t.toName}</strong>
      </span>
      <span className="flex items-center gap-2">
        <span className="font-bold text-fg">
          <Amount value={t.amount} code={code} />
        </span>
        {action}
      </span>
    </li>
  );
}
