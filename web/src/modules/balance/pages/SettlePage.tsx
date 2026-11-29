import { Check, Copy, TriangleAlert } from "lucide-react";
import { Button, StateView } from "@/core/ui";
import { useBalances, useGroup, useSettlement } from "../api/queries";
import { Amount, balanceTone, useCurrencyInfo } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { cardClass, cardTitleClass, openChipClass } from "../components/styles";
import { TransferRow } from "../components/TransferRow";
import { useCopy } from "../components/useCopy";
import { messageFor } from "../lib/errors";
import { balanceSign, fromUnits, toUnits } from "../lib/money";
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
  const settlement = useSettlement(groupId);
  const balances = useBalances(groupId);
  const currency = useCurrencyInfo(group.data?.currencyCode ?? "");
  const { copied, copy } = useCopy();
  const failed = settlement.error ?? balances.error;
  if (failed) return <StateView status="error" title={strings.common.loadFailed} description={messageFor(failed)} />;
  if (!group.data || !settlement.data || !balances.data) return <StateView status="loading" title={strings.common.loading} />;
  const g = group.data;
  const transfers = settlement.data.transfers;

  if (g.expenseCount === 0) return <StateView status="empty" title={strings.settle.emptyTitle} description={strings.settle.emptyHint} />;
  if (transfers.length === 0) return <StateView status="success" title={strings.settle.settledTitle} description={strings.settle.settledHint} />;

  const units = (value: string) => toUnits(value, currency.decimals);
  const moved = fromUnits(transfers.reduce((a, t) => a + units(t.amount), 0n), currency.decimals);
  /** Lo que los pagos sugeridos mueven a favor (positivo) o en contra (negativo) de una persona. */
  const settledFor = (id: string) =>
    transfers.reduce((a, t) => a + (t.toId === id ? units(t.amount) : 0n) - (t.fromId === id ? units(t.amount) : 0n), 0n);

  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
      <div className="flex flex-col gap-3">
        <section aria-labelledby="balance-settle" className={cardClass}>
          <div className="flex flex-wrap items-baseline justify-between gap-2 border-b-2 border-dashed border-line pb-2">
            <h2 id="balance-settle" className={cardTitleClass}>
              {g.isClosed ? strings.settle.closedTitle : strings.settle.title}
            </h2>
            <strong className="text-fg">{strings.settle.count(transfers.length)}</strong>
          </div>
          <ol className="flex flex-col gap-1 py-2">
            {transfers.map((t) => {
              const key = `${t.fromId}-${t.toId}`;
              return (
                <TransferRow
                  key={key}
                  transfer={t}
                  me={g.myParticipantId}
                  code={g.currencyCode}
                  action={
                    t.fromId === g.myParticipantId ? (
                      <Button variant="secondary" aria-label={strings.settle.copyAria(t.toName)} onClick={() => void copy(key, t.amount.replace(".", ","))}>
                        {copied === key ? <Check aria-hidden="true" className="size-4" /> : <Copy aria-hidden="true" className="size-4" />}
                        {copied === key ? strings.common.copied : strings.settle.copy}
                      </Button>
                    ) : undefined
                  }
                />
              );
            })}
          </ol>
          <p className="flex flex-wrap justify-between gap-2 border-t-2 border-dashed border-line pt-2 font-bold text-fg">
            <span>{strings.settle.moved}</span>
            <Amount value={moved} code={g.currencyCode} withCode />
          </p>
        </section>
        <p className="text-sm text-muted">{strings.settle.notice}</p>
        <p className="flex gap-2 rounded-xl border border-line bg-surface-sunken p-3 text-sm text-fg">
          <TriangleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          <span>
            <strong>{strings.settle.verifyTitle}</strong> {strings.settle.verify}
          </span>
        </p>
      </div>

      <section aria-labelledby="balance-why" className={cardClass}>
        <h2 id="balance-why" className={cardTitleClass}>
          {strings.settle.whyTitle}
        </h2>
        <p className="text-sm text-muted">{strings.settle.whyHint}</p>
        <ul className="mt-1 divide-y divide-line">
          {balances.data.rows.map((row) => {
            const kind = balanceSign(row.balance);
            const covered = settledFor(row.participantId) === units(row.balance);
            return (
              <li key={row.participantId} className="flex items-center gap-3 py-2.5">
                <Avatar name={row.displayName} />
                <div className="min-w-0 flex-1">
                  <p className="truncate font-bold text-fg">
                    {row.displayName} {row.participantId === g.myParticipantId ? strings.people.you : ""}
                  </p>
                  <p className="text-sm text-muted">
                    {kind === "credit" ? strings.settle.toReceive : kind === "debit" ? strings.settle.toGive : strings.settle.even}
                  </p>
                </div>
                <div className="flex flex-col items-end gap-1">
                  <span className={`font-bold ${balanceTone(row.balance)}`}>
                    <Amount value={row.balance.replace("-", "")} code={g.currencyCode} />
                  </span>
                  <span className={openChipClass}>
                    {covered ? <Check aria-hidden="true" className="size-3.5" /> : null}
                    {covered ? strings.settle.covered : strings.settle.pending}
                  </span>
                </div>
              </li>
            );
          })}
        </ul>
      </section>
    </div>
  );
}
