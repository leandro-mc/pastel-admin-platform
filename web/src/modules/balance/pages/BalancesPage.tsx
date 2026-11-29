import { Check, Scale } from "lucide-react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import { useBalances, useGroup } from "../api/queries";
import { Amount, BalanceText, balanceTone, useCurrencyInfo } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { Card } from "../components/Card";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { openChipClass } from "../components/styles";
import { messageFor } from "../lib/errors";
import { formatAmount, fromUnits, toUnits } from "../lib/money";
import { strings } from "../strings";

export function Component() {
  const groupId = useGroupId();
  return (
    <GroupFrame groupId={groupId}>
      <Content groupId={groupId} />
    </GroupFrame>
  );
}

function Content({ groupId }: { groupId: string }) {
  const group = useGroup(groupId);
  const balances = useBalances(groupId);
  const currency = useCurrencyInfo(group.data?.currencyCode ?? "");
  if (balances.isPending || !group.data) return <StateView status="loading" title={strings.common.loading} />;
  if (balances.isError) {
    return <StateView status="error" title={strings.common.loadFailed} description={messageFor(balances.error)} />;
  }
  const b = balances.data;
  const units = (value: string) => toUnits(value, currency.decimals);
  const text = (value: bigint) => fromUnits(value, currency.decimals);
  const amounts = b.rows.map((row) => units(row.balance));
  const toReceive = amounts.filter((v) => v > 0n).reduce((a, v) => a + v, 0n);
  const toPay = amounts.filter((v) => v < 0n).reduce((a, v) => a - v, 0n);
  const shares = b.rows.reduce((a, row) => a + units(row.share), 0n);
  const net = amounts.reduce((a, v) => a + v, 0n);
  const largest = amounts.reduce((a, v) => (v > a ? v : -v > a ? -v : a), 0n);
  const squared = net === 0n && shares === units(b.total);
  const extra = Number(b.extraUnits);
  const figures = [
    { label: strings.balances.toReceive, value: text(toReceive), tone: "text-accent-strong" },
    { label: strings.balances.toPay, value: text(toPay), tone: "text-warning" },
  ];

  return (
    <Card
      title={strings.balances.list}
      actions={
        <dl className="flex flex-wrap gap-x-5">
          {figures.map((figure) => (
            <div key={figure.label} className="flex items-baseline gap-1.5">
              <dt className="text-xs text-muted">{figure.label}</dt>
              <dd className={`font-bold ${figure.tone}`}>
                <Amount value={figure.value} code={b.currencyCode} />
              </dd>
            </div>
          ))}
        </dl>
      }
    >
      <ul className="divide-y divide-line">
        {b.rows.map((row, index) => (
          <li
            key={row.participantId}
            className="grid grid-cols-[2rem_minmax(0,1fr)_auto] items-center gap-x-3 gap-y-1 py-1.5 sm:grid-cols-[2rem_minmax(0,1.9fr)_minmax(0,1fr)_11rem]"
          >
            <Avatar name={row.displayName} />
            <div className="min-w-0">
              <p className="font-semibold text-fg">
                {row.displayName} {row.participantId === group.data.myParticipantId ? strings.people.you : ""}
              </p>
              <p className="text-xs text-muted">
                {strings.balances.detail(index + 1, formatAmount(row.paid, currency), formatAmount(row.share, currency))} ·{" "}
                <Link
                  to={`/balance/grupos/${groupId}/gastos?pago=${row.participantId}`}
                  className="font-semibold text-accent-strong underline underline-offset-2"
                >
                  {strings.balances.seeExpenses}
                </Link>
              </p>
            </div>
            <div className="max-sm:order-last max-sm:col-span-2 max-sm:col-start-2">
              <BalanceBar value={units(row.balance)} largest={largest} tone={balanceTone(row.balance)} />
            </div>
            <p className="text-right">
              <BalanceText value={row.balance} code={b.currencyCode} self={row.participantId === group.data.myParticipantId} />
            </p>
          </li>
        ))}
      </ul>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 border-t border-line-strong pt-2 text-fg">
        <strong>{strings.balances.totals}</strong>
        <span>
          {strings.balances.paid}{" "}
          <strong>
            <Amount value={b.total} code={b.currencyCode} />
          </strong>
        </span>
        <span>
          {strings.balances.share}{" "}
          <strong>
            <Amount value={text(shares)} code={b.currencyCode} />
          </strong>
        </span>
        <span>
          {strings.balances.net}{" "}
          <strong>
            <Amount value={text(net)} code={b.currencyCode} />
          </strong>
        </span>
        <span className={openChipClass}>
          {squared ? <Check aria-hidden="true" className="size-3.5" /> : null}
          {squared ? strings.balances.squared : strings.balances.check}
        </span>
      </div>
      <p className="mt-1 text-xs text-muted">{strings.balances.explain}</p>
      {extra > 0 ? (
        <p className="mt-1 flex gap-1.5 text-xs text-muted">
          <Scale aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
          {strings.balances.extraNote(extra)}
        </p>
      ) : null}
    </Card>
  );
}

/** Barra desde el centro: a la izquierda lo que debe, a la derecha lo que le deben. Es un SVG porque la CSP no admite estilos en línea. */
function BalanceBar({ value, largest, tone }: { value: bigint; largest: bigint; tone: string }) {
  const width = largest === 0n ? 0 : Number(((value < 0n ? -value : value) * 100n) / largest);
  return (
    <svg aria-hidden="true" viewBox="0 0 200 8" preserveAspectRatio="none" className={`h-2 w-full ${tone}`}>
      <rect width="200" height="8" rx="2" className="fill-surface-sunken" />
      <rect x={value < 0n ? 100 - width : 100} width={width} height="8" fill="currentColor" />
      <rect x="99.5" width="1" height="8" className="fill-line-strong" />
    </svg>
  );
}
