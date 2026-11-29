import { ChevronDown } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import { useBalances, useExpenses, useGroup, useParticipants, useSettlement } from "../api/queries";
import type { Group, Participant } from "../api/schemas";
import { Amount, balanceTone } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { cardClass, cardTitleClass, chipClass, textLinkClass } from "../components/styles";
import { TransferRow } from "../components/TransferRow";
import { messageFor } from "../lib/errors";
import { formatDay } from "../lib/format";
import { balanceSign } from "../lib/money";
import { strings } from "../strings";

/** Cuántos pagos sugeridos se adelantan en el resumen. */
const PREVIEW = 3;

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
  const participants = useParticipants(groupId);
  const settlement = useSettlement(groupId);
  if (!group.data) return null;
  const g = group.data;
  const base = `/balance/grupos/${groupId}`;

  const failed = balances.error ?? participants.error ?? settlement.error;
  if (failed) return <StateView status="error" title={strings.common.loadFailed} description={messageFor(failed)} />;
  if (!balances.data || !participants.data || !settlement.data) {
    return <StateView status="loading" title={strings.common.loading} />;
  }
  const people = new Map(participants.data.map((p) => [p.id, p]));
  const transfers = settlement.data.transfers;

  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
      <section aria-labelledby="balance-people" className={cardClass}>
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <h2 id="balance-people" className={cardTitleClass}>
              {strings.summary.byPerson}
            </h2>
            <p className="text-sm text-muted">{strings.summary.byPersonHint}</p>
          </div>
          <span className={chipClass}>{strings.expenses.count(g.expenseCount)}</span>
        </div>
        <ul className="mt-2 divide-y divide-line">
          {balances.data.rows.map((row) => (
            <li key={row.participantId}>
              <PersonRow group={g} row={row} person={people.get(row.participantId)} />
            </li>
          ))}
        </ul>
        <div className="flex flex-wrap gap-x-5">
          <Link to={`${base}/gastos`} className={textLinkClass}>
            {strings.summary.allExpenses}
          </Link>
          <Link to={`${base}/saldos`} className={textLinkClass}>
            {strings.summary.allBalances}
          </Link>
        </div>
      </section>

      <section aria-labelledby="balance-transfers" className={cardClass}>
        <div className="flex flex-wrap items-start justify-between gap-2">
          <h2 id="balance-transfers" className={cardTitleClass}>
            {g.isClosed ? strings.settle.closedTitle : strings.settle.title}
          </h2>
          <span className={chipClass}>{strings.summary.transfers(transfers.length)}</span>
        </div>
        <p className="mb-2 text-sm text-muted">{strings.summary.transfersHint}</p>
        {transfers.length === 0 ? (
          <p className="text-sm text-muted">{g.expenseCount === 0 ? strings.summary.noExpenses : strings.summary.settled}</p>
        ) : (
          <ul className="flex flex-col gap-1">
            {transfers.slice(0, PREVIEW).map((t) => (
              <TransferRow key={`${t.fromId}-${t.toId}`} transfer={t} me={g.myParticipantId} code={g.currencyCode} />
            ))}
          </ul>
        )}
        {transfers.length > PREVIEW ? <p className="mt-1 text-sm text-muted">{strings.summary.more(transfers.length - PREVIEW)}</p> : null}
        <Link to={`${base}/liquidar`} className={textLinkClass}>
          {strings.summary.seeSettlement}
        </Link>
      </section>
    </div>
  );
}

type Row = { participantId: string; displayName: string; paid: string; share: string; balance: string };

/** Una persona plegada: lo que pagó, su parte y su saldo; al abrirla se cargan sus gastos. */
function PersonRow({ group: g, row, person }: { group: Group; row: Row; person: Participant | undefined }) {
  const [open, setOpen] = useState(false);
  const kind = balanceSign(row.balance);
  const label = kind === "credit" ? strings.summary.receives : kind === "debit" ? strings.summary.owes : strings.summary.even;
  const detail = person
    ? [
        strings.expenses.count(person.expenseCount),
        person.role === "admin" ? strings.summary.adminRole : strings.summary.memberRole,
        `#${person.joinOrder}`,
      ].join(" · ")
    : "";

  return (
    <details onToggle={(event) => setOpen(event.currentTarget.open)} className="group">
      <summary className="grid cursor-pointer grid-cols-3 items-center gap-x-3 gap-y-1 py-3 focus-visible:outline-2 focus-visible:outline-accent-strong sm:grid-cols-[minmax(0,1.6fr)_repeat(3,minmax(0,1fr))]">
        <span className="col-span-3 flex items-center gap-3 sm:col-span-1">
          <Avatar name={row.displayName} />
          <span className="min-w-0">
            <span className="block truncate font-bold text-fg">
              {row.displayName} {row.participantId === g.myParticipantId ? strings.people.you : ""}
            </span>
            <span className="block text-xs text-muted">{detail}</span>
          </span>
          <ChevronDown aria-hidden="true" className="ml-auto size-4 shrink-0 text-muted group-open:rotate-180 sm:ml-0" />
        </span>
        <Figure label={strings.summary.paid}>
          <Amount value={row.paid} code={g.currencyCode} />
        </Figure>
        <Figure label={strings.summary.share}>
          <Amount value={row.share} code={g.currencyCode} />
        </Figure>
        <Figure label={strings.summary.balance}>
          <span className={balanceTone(row.balance)}>
            <Amount value={row.balance} code={g.currencyCode} sign />
            <span className="block text-xs font-semibold">{label}</span>
          </span>
        </Figure>
      </summary>
      {open ? <PersonExpenses group={g} row={row} /> : null}
    </details>
  );
}

function Figure({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <span className="block text-sm">
      <span className="block text-xs text-muted">{label}</span>
      <span className="font-bold text-fg">{children}</span>
    </span>
  );
}

function PersonExpenses({ group: g, row }: { group: Group; row: Row }) {
  const expenses = useExpenses(g.id, { page: 1, q: "", payerId: row.participantId, from: "", to: "", order: "date_desc" });
  return (
    <div className="mb-3 rounded-lg bg-surface-sunken px-3 py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-fg">{strings.summary.paidBy(row.displayName)}</h3>
        <Link to={`/balance/grupos/${g.id}/gastos?pago=${row.participantId}`} className={textLinkClass}>
          {strings.summary.openExpenses}
        </Link>
      </div>
      {expenses.isPending ? (
        <p className="text-sm text-muted">{strings.common.loading}</p>
      ) : expenses.isError ? (
        <p className="text-sm text-danger">{messageFor(expenses.error)}</p>
      ) : expenses.data.items.length === 0 ? (
        <p className="text-sm text-muted">{strings.summary.nothingPaid(row.displayName)}</p>
      ) : (
        <ul className="divide-y divide-line">
          {expenses.data.items.map((e) => (
            <li key={e.id} className="flex items-center justify-between gap-3 py-2 text-sm">
              <span className="min-w-0">
                <span className="block break-words text-fg">{e.description}</span>
                <span className="block text-xs text-muted">{formatDay(e.date)}</span>
              </span>
              <span className="font-bold text-fg">
                <Amount value={e.amount} code={g.currencyCode} />
              </span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
