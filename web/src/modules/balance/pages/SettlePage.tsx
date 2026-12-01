import { Check, Copy, TriangleAlert } from "lucide-react";
import { StateView } from "@/core/ui";
import { useBalances, useGroup, useSettlement } from "../api/queries";
import { Amount, balanceTone, useCurrencyInfo } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { Card } from "../components/Card";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { iconButtonClass, openChipClass } from "../components/styles";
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
    <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)]">
      <div className="flex flex-col gap-2">
        <Card
          title={g.isClosed ? strings.settle.closedTitle : strings.settle.title}
          actions={<strong className="text-fg">{strings.settle.count(transfers.length)}</strong>}
        >
          <ol className="flex flex-col gap-0.5 border-y-2 border-dashed border-line py-1">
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
                      <button
                        type="button"
                        className={iconButtonClass}
                        aria-label={strings.settle.copyAria(t.toName)}
                        title={strings.settle.copy}
                        onClick={() => void copy(key, t.amount.replace(".", ","))}
                      >
                        {copied === key ? <Check aria-hidden="true" className="size-4" /> : <Copy aria-hidden="true" className="size-4" />}
                      </button>
                    ) : undefined
                  }
                />
              );
            })}
          </ol>
          <p className="flex flex-wrap justify-between gap-2 px-2 pt-2 font-bold text-fg">
            <span>{strings.settle.moved}</span>
            <Amount value={moved} code={g.currencyCode} withCode />
          </p>
          <p aria-live="polite" className="sr-only">
            {copied ? strings.common.copied : ""}
          </p>
        </Card>
        <p className="text-xs text-muted">{strings.settle.notice}</p>
        <p className="flex gap-2 rounded-lg border border-line bg-surface-sunken px-3 py-2 text-xs text-fg">
          <TriangleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          <span>
            <strong>{strings.settle.verifyTitle}</strong> {strings.settle.verify}
          </span>
        </p>
      </div>

      <Card title={strings.settle.whyTitle} description={strings.settle.whyHint}>
        <ul className="divide-y divide-line">
          {balances.data.rows.map((row) => {
            const kind = balanceSign(row.balance);
            const covered = settledFor(row.participantId) === units(row.balance);
            return (
              <li key={row.participantId} className="flex items-center gap-2 py-1.5">
                <Avatar name={row.displayName} small />
                <p className="min-w-0 flex-1">
                  <span className="font-semibold text-fg">
                    {row.displayName} {row.participantId === g.myParticipantId ? strings.people.you : ""}
                  </span>
                  <span className="block text-xs text-muted">
                    {kind === "credit" ? strings.settle.toReceive : kind === "debit" ? strings.settle.toGive : strings.settle.even}
                  </span>
                </p>
                <span className={`font-bold ${balanceTone(row.balance)}`}>
                  <Amount value={row.balance.replace("-", "")} code={g.currencyCode} />
                </span>
                <span className={openChipClass}>
                  {covered ? <Check aria-hidden="true" className="size-3.5" /> : null}
                  {covered ? strings.settle.covered : strings.settle.pending}
                </span>
              </li>
            );
          })}
        </ul>
      </Card>
    </div>
  );
}
