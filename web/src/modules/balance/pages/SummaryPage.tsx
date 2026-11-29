import { ChevronRight } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import { useBalances, useExpenses, useGroup, useParticipants, useSettlement } from "../api/queries";
import type { Group, Participant } from "../api/schemas";
import { Amount, balanceTone } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { Card } from "../components/Card";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { chipClass, tdClass, textLinkClass, thClass } from "../components/styles";
import { TransferRow } from "../components/TransferRow";
import { messageFor } from "../lib/errors";
import { formatDay } from "../lib/format";
import { balanceSign } from "../lib/money";
import { strings } from "../strings";

/** Cuántos pagos sugeridos se adelantan en el resumen. */
const PREVIEW = 4;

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
    <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1.9fr)_minmax(0,1fr)]">
      <Card title={strings.summary.byPerson} actions={<span className={chipClass}>{strings.expenses.count(g.expenseCount)}</span>}>
        <table className="w-full">
          <caption className="sr-only">{strings.summary.byPersonHint}</caption>
          <thead>
            <tr className="border-b border-line-strong">
              <th scope="col" className={thClass}>{strings.summary.person}</th>
              <th scope="col" className={`${thClass} text-right max-sm:hidden`}>{strings.summary.paid}</th>
              <th scope="col" className={`${thClass} text-right max-sm:hidden`}>{strings.summary.share}</th>
              <th scope="col" className={`${thClass} text-right`}>{strings.summary.balance}</th>
            </tr>
          </thead>
          <tbody>
            {balances.data.rows.map((row) => (
              <PersonRows key={row.participantId} group={g} row={row} person={people.get(row.participantId)} />
            ))}
          </tbody>
        </table>
        <div className="flex flex-wrap gap-x-4">
          <Link to={`${base}/gastos`} className={textLinkClass}>
            {strings.summary.allExpenses}
          </Link>
          <Link to={`${base}/saldos`} className={textLinkClass}>
            {strings.summary.allBalances}
          </Link>
        </div>
      </Card>

      <Card
        title={g.isClosed ? strings.settle.closedTitle : strings.settle.title}
        actions={<span className={chipClass}>{strings.summary.transfers(transfers.length)}</span>}
      >
        {transfers.length === 0 ? (
          <p className="text-muted">{g.expenseCount === 0 ? strings.summary.noExpenses : strings.summary.settled}</p>
        ) : (
          <ul className="flex flex-col gap-0.5">
            {transfers.slice(0, PREVIEW).map((t) => (
              <TransferRow key={`${t.fromId}-${t.toId}`} transfer={t} me={g.myParticipantId} code={g.currencyCode} />
            ))}
          </ul>
        )}
        {transfers.length > PREVIEW ? <p className="px-2 text-xs text-muted">{strings.summary.more(transfers.length - PREVIEW)}</p> : null}
        <Link to={`${base}/liquidar`} className={textLinkClass}>
          {strings.summary.seeSettlement}
        </Link>
      </Card>
    </div>
  );
}

type Row = { participantId: string; displayName: string; paid: string; share: string; balance: string };

/** Una persona en una fila: lo que pagó, su parte y su saldo; al abrirla se cargan sus gastos. */
function PersonRows({ group: g, row, person }: { group: Group; row: Row; person: Participant | undefined }) {
  const [open, setOpen] = useState(false);
  const kind = balanceSign(row.balance);
  const label = kind === "credit" ? strings.summary.receives : kind === "debit" ? strings.summary.owes : strings.summary.even;
  const detail = person
    ? [strings.expenses.count(person.expenseCount), person.role === "admin" ? strings.summary.adminRole : strings.summary.memberRole].join(" · ")
    : "";

  return (
    <>
      <tr className="border-b border-line">
        <th scope="row" className={`${tdClass} text-left font-normal`}>
          <button
            type="button"
            aria-expanded={open}
            onClick={() => setOpen((value) => !value)}
            className="flex w-full items-center gap-2 text-left focus-visible:outline-2 focus-visible:outline-accent-strong"
          >
            <ChevronRight aria-hidden="true" className={`size-4 shrink-0 text-muted ${open ? "rotate-90" : ""}`} />
            <Avatar name={row.displayName} />
            <span className="min-w-0">
              <span className="block font-semibold break-words text-fg">
                {row.displayName} {row.participantId === g.myParticipantId ? strings.people.you : ""}
              </span>
              <span className="block text-xs text-muted">{detail}</span>
            </span>
          </button>
        </th>
        <td className={`${tdClass} text-right text-fg max-sm:hidden`}>
          <Amount value={row.paid} code={g.currencyCode} />
        </td>
        <td className={`${tdClass} text-right text-fg max-sm:hidden`}>
          <Amount value={row.share} code={g.currencyCode} />
        </td>
        <td className={`${tdClass} text-right ${balanceTone(row.balance)}`}>
          <span className="block font-bold">
            <Amount value={row.balance} code={g.currencyCode} sign />
          </span>
          <span className="block text-xs">{label}</span>
        </td>
      </tr>
      {open ? (
        <tr className="border-b border-line">
          <td colSpan={4} className="bg-surface-sunken px-3 py-2">
            <PersonExpenses group={g} row={row} />
          </td>
        </tr>
      ) : null}
    </>
  );
}

function PersonExpenses({ group: g, row }: { group: Group; row: Row }) {
  const expenses = useExpenses(g.id, { page: 1, q: "", payerId: row.participantId, from: "", to: "", order: "date_desc" });
  return (
    <>
      <p className="text-xs text-muted sm:hidden">
        {strings.summary.paid}: <Amount value={row.paid} code={g.currencyCode} /> · {strings.summary.share}:{" "}
        <Amount value={row.share} code={g.currencyCode} />
      </p>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-xs font-bold text-fg">{strings.summary.paidBy(row.displayName)}</h3>
        <Link to={`/balance/grupos/${g.id}/gastos?pago=${row.participantId}`} className={textLinkClass}>
          {strings.summary.openExpenses}
        </Link>
      </div>
      {expenses.isPending ? (
        <p className="text-muted">{strings.common.loading}</p>
      ) : expenses.isError ? (
        <p className="text-danger">{messageFor(expenses.error)}</p>
      ) : expenses.data.items.length === 0 ? (
        <p className="text-muted">{strings.summary.nothingPaid(row.displayName)}</p>
      ) : (
        <ul className="divide-y divide-line">
          {expenses.data.items.map((e) => (
            <li key={e.id} className="flex items-center justify-between gap-3 py-1">
              <span className="min-w-0 break-words text-fg">
                <span className="mr-2 text-xs text-muted">{formatDay(e.date)}</span>
                {e.description}
              </span>
              <span className="font-semibold text-fg">
                <Amount value={e.amount} code={g.currencyCode} />
              </span>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
