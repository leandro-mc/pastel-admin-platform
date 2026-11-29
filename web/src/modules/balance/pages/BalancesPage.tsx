import { Check, Scale } from "lucide-react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import { useBalances, useGroup } from "../api/queries";
import { Amount, BalanceText, balanceTone, useCurrencyInfo } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { cardClass, openChipClass, textLinkClass } from "../components/styles";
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
    { label: strings.balances.total, value: b.total, tone: "text-fg" },
    { label: strings.balances.toReceive, value: text(toReceive), tone: "text-accent-strong" },
    { label: strings.balances.toPay, value: text(toPay), tone: "text-warning" },
  ];

  return (
    <div className="flex flex-col gap-4">
      <dl className="grid gap-3 sm:grid-cols-3">
        {figures.map((figure) => (
          <div key={figure.label} className={cardClass}>
            <dt className="text-sm text-muted">{figure.label}</dt>
            <dd className={`text-xl font-bold ${figure.tone}`}>
              <Amount value={figure.value} code={b.currencyCode} />
            </dd>
          </div>
        ))}
      </dl>

      <section aria-label={strings.balances.list} className={cardClass}>
        <ul className="divide-y divide-line">
          {b.rows.map((row, index) => (
            <li key={row.participantId} className="grid grid-cols-[2.5rem_minmax(0,1fr)] items-center gap-x-3 gap-y-2 py-3 sm:grid-cols-[2.5rem_minmax(0,1fr)_minmax(0,1.1fr)]">
              <Avatar name={row.displayName} />
              <div className="min-w-0">
                <p className="font-bold text-fg">
                  {row.displayName} {row.participantId === group.data.myParticipantId ? strings.people.you : ""}
                </p>
                <p className="text-sm text-muted">
                  {strings.balances.detail(index + 1, formatAmount(row.paid, currency), formatAmount(row.share, currency))}
                </p>
                <Link to={`/balance/grupos/${groupId}/gastos?pago=${row.participantId}`} className={textLinkClass}>
                  {strings.balances.seeExpenses}
                </Link>
              </div>
              <div className="col-start-2 sm:col-start-3">
                <BalanceText value={row.balance} code={b.currencyCode} self={row.participantId === group.data.myParticipantId} />
                <BalanceBar value={units(row.balance)} largest={largest} tone={balanceTone(row.balance)} />
              </div>
            </li>
          ))}
        </ul>
        <div className="flex flex-wrap items-center gap-x-5 gap-y-1 border-t border-line-strong pt-3 text-sm text-fg">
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
        <p className="mt-2 text-sm text-muted">{strings.balances.explain}</p>
      </section>

      {extra > 0 ? (
        <p className="flex gap-2 rounded-xl border border-line bg-surface-sunken p-3 text-sm text-fg">
          <Scale aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          {strings.balances.extraNote(extra)}
        </p>
      ) : null}
    </div>
  );
}

/** Barra desde el centro: a la izquierda lo que debe, a la derecha lo que le deben. Es un SVG porque la CSP no admite estilos en línea. */
function BalanceBar({ value, largest, tone }: { value: bigint; largest: bigint; tone: string }) {
  const width = largest === 0n ? 0 : Number(((value < 0n ? -value : value) * 100n) / largest);
  return (
    <svg aria-hidden="true" viewBox="0 0 200 8" preserveAspectRatio="none" className={`mt-1.5 h-2.5 w-full ${tone}`}>
      <rect width="200" height="8" rx="2" className="fill-surface-sunken" />
      <rect x={value < 0n ? 100 - width : 100} width={width} height="8" fill="currentColor" />
      <rect x="99.5" width="1" height="8" className="fill-line-strong" />
    </svg>
  );
}
