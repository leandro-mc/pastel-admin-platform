import { Lock, LockOpen, Plus } from "lucide-react";
import { useState, type ReactNode } from "react";
import { Link, NavLink, useLocation, useParams } from "react-router";
import { StateView } from "@/core/ui";
import { primaryButton } from "@/core/ui/styles";
import { useGroup, useParticipants } from "../api/queries";
import type { Group } from "../api/schemas";
import { messageFor } from "../lib/errors";
import { formatDay, zoneLabel } from "../lib/format";
import { balanceSign } from "../lib/money";
import { usePageIdentity } from "../lib/usePageIdentity";
import { strings } from "../strings";
import { Amount, BalanceText, useCurrencyInfo } from "./Amount";
import { ExpenseDialog } from "./ExpenseDialog";
import { cardClass, chipClass, closedChipClass, openChipClass, pageClass, textLinkClass, titleClass } from "./styles";
import { useCanWrite } from "./useCanWrite";

export function useGroupId(): string {
  const { groupId } = useParams();
  return groupId ?? "";
}

const tabLink =
  "inline-flex min-h-11 items-center whitespace-nowrap border-b-3 border-transparent px-3 text-sm font-semibold text-muted hover:text-fg aria-[current=page]:border-accent aria-[current=page]:text-accent-strong focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-accent-strong";

/**
 * Marco común de un grupo: cabecera con sus datos, «su situación», pestañas y «Registrar gasto».
 * Quien no es miembro recibe 404 y ve «no encontrado».
 */
export function GroupFrame({ groupId, children }: { groupId: string; children: ReactNode }) {
  const group = useGroup(groupId);
  const participants = useParticipants(groupId);
  const canWrite = useCanWrite(group.data);
  const [adding, setAdding] = useState(false);
  const { pathname } = useLocation();

  const base = `/balance/grupos/${groupId}`;
  const tabs = [
    { to: base, label: strings.tabs.summary, end: true },
    { to: `${base}/gastos`, label: strings.tabs.expenses },
    { to: `${base}/saldos`, label: strings.tabs.balances },
    { to: `${base}/liquidar`, label: strings.tabs.settle },
    { to: `${base}/personas`, label: strings.tabs.people },
    { to: `${base}/gestion`, label: strings.tabs.sheet },
    ...(group.data?.myRole === "admin" ? [{ to: `${base}/ajustes`, label: strings.tabs.settings }] : []),
  ];
  usePageIdentity(tabs.find((tab) => tab.to === pathname.replace(/\/$/, ""))?.label ?? strings.group.eyebrow);

  if (group.isPending) {
    return <StateView status="loading" title={strings.common.loading} />;
  }
  if (group.isError) {
    return (
      <StateView
        status="error"
        title={strings.group.loadFailed}
        description={messageFor(group.error)}
        action={
          <Link to="/balance" className={textLinkClass}>
            {strings.group.backToGroups}
          </Link>
        }
      />
    );
  }

  const g = group.data;
  // La hoja de gestión ya tiene su propio «Agregar fila».
  const showAdd = canWrite && !pathname.endsWith("/gestion");

  return (
    <div className={pageClass}>
      <header className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className={`${titleClass} break-words`}>{g.name}</h1>
          <GroupChips group={g} />
          {g.description ? <p className="mt-2 text-sm text-muted">{g.description}</p> : null}
        </div>
        {showAdd ? (
          <button type="button" className={`${primaryButton} max-sm:hidden`} onClick={() => setAdding(true)}>
            <Plus aria-hidden="true" className="size-4" />
            {strings.expenses.add}
          </button>
        ) : null}
      </header>

      {g.isClosed ? (
        <div className="flex flex-wrap items-center gap-2 rounded-xl bg-warning-soft px-4 py-3 text-sm text-warning">
          <Lock aria-hidden="true" className="size-4 shrink-0" />
          <span>{strings.group.closedNotice}</span>
          {g.myRole === "admin" ? (
            <Link to={`${base}/ajustes`} className="font-bold underline underline-offset-4">
              {strings.group.reopenInSettings}
            </Link>
          ) : (
            <span>{strings.group.askAdmin}</span>
          )}
        </div>
      ) : null}

      <Situation group={g} />

      <nav aria-label={strings.group.navLabel} className="overflow-x-auto border-b border-line">
        <ul className="flex min-w-max gap-1">
          {tabs.map((tab) => (
            <li key={tab.to}>
              <NavLink to={tab.to} end={tab.end} className={tabLink}>
                {tab.label}
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>

      {children}

      {showAdd ? (
        <button
          type="button"
          className={`${primaryButton} fixed right-4 bottom-24 z-10 shadow-lg sm:hidden`}
          onClick={() => setAdding(true)}
        >
          <Plus aria-hidden="true" className="size-4" />
          {strings.expenses.add}
        </button>
      ) : null}
      {adding && participants.data ? (
        <ExpenseDialog groupId={groupId} group={g} participants={participants.data} onClose={() => setAdding(false)} />
      ) : null}
    </div>
  );
}

function GroupChips({ group: g }: { group: Group }) {
  const currency = useCurrencyInfo(g.currencyCode);
  const State = g.isClosed ? Lock : LockOpen;
  const chips = [
    `${g.currencyCode} · ${currency.symbol}`,
    zoneLabel(g.timeZone),
    strings.group.starts(formatDay(g.startDate)),
    ...(g.isClosed && g.closedDate ? [strings.group.ends(formatDay(g.closedDate))] : []),
    strings.groups.people(g.participantCount),
    g.myRole === "admin" ? strings.group.youAdmin : strings.group.youMember,
  ];
  return (
    <ul className="mt-2 flex flex-wrap gap-1.5">
      <li className={g.isClosed ? closedChipClass : openChipClass}>
        <State aria-hidden="true" className="size-3.5" />
        {g.isClosed ? strings.group.closedBadge : strings.group.openBadge}
      </li>
      {chips.map((chip) => (
        <li key={chip} className={chipClass}>
          {chip}
        </li>
      ))}
    </ul>
  );
}

/** Lo primero que importa: cuánto le deben o cuánto debe, y de dónde sale. */
function Situation({ group: g }: { group: Group }) {
  const kind = balanceSign(g.myBalance);
  const edge = kind === "credit" ? "border-l-accent" : kind === "debit" ? "border-l-warning" : "border-l-line-strong";
  const figures = [
    { label: strings.group.total, value: g.total },
    { label: strings.group.share, value: g.myShare },
    { label: strings.group.paid, value: g.myPaid },
  ];
  return (
    <section aria-label={strings.group.situation} className={`${cardClass} flex flex-wrap items-center justify-between gap-x-8 gap-y-3 border-l-6 ${edge}`}>
      <div>
        <p className="text-sm text-muted">{strings.group.situation}</p>
        <p className="text-3xl leading-tight font-bold tracking-tight">
          <BalanceText value={g.myBalance} code={g.currencyCode} self />
        </p>
      </div>
      <dl className="flex flex-wrap gap-x-7 gap-y-2">
        {figures.map((figure) => (
          <div key={figure.label} className="min-w-24">
            <dt className="text-sm text-muted">{figure.label}</dt>
            <dd className="font-bold text-fg">
              <Amount value={figure.value} code={g.currencyCode} />
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
