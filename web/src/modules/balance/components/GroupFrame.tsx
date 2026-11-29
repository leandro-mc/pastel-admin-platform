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
import { closedChipClass, openChipClass, pageClass, textLinkClass, titleClass } from "./styles";
import { useCanWrite } from "./useCanWrite";

export function useGroupId(): string {
  const { groupId } = useParams();
  return groupId ?? "";
}

const tabLink =
  "inline-flex items-center whitespace-nowrap border-b-2 border-transparent px-2.5 text-sm font-semibold text-muted hover:text-fg aria-[current=page]:border-accent aria-[current=page]:text-accent-strong focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-accent-strong";

/**
 * Marco común de un grupo, bajo para que el contenido se vea sin desplazarse: nombre y datos, «su situación» en una
 * línea, pestañas y «Registrar gasto». Quien no es miembro recibe 404 y ve «no encontrado».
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
  // En el teléfono el botón flota: en Personas y Ajustes taparía sus propias acciones.
  const floating = showAdd && !/\/(personas|ajustes)$/.test(pathname);

  return (
    <div className={`${pageClass} ${floating ? "max-sm:pb-20" : ""}`}>
      <header className="flex flex-wrap items-center justify-between gap-2">
        <GroupHeading group={g} />
        {showAdd ? (
          <button type="button" className={`${primaryButton} max-sm:hidden`} onClick={() => setAdding(true)}>
            <Plus aria-hidden="true" className="size-4" />
            {strings.expenses.add}
          </button>
        ) : null}
      </header>

      {g.isClosed ? (
        <p className="flex flex-wrap items-center gap-2 rounded-lg bg-warning-soft px-3 py-2 text-warning">
          <Lock aria-hidden="true" className="size-4 shrink-0" />
          <span>{strings.group.closedNotice}</span>
          {g.myRole === "admin" ? (
            <Link to={`${base}/ajustes`} className="font-bold underline underline-offset-4">
              {strings.group.reopenInSettings}
            </Link>
          ) : (
            <span>{strings.group.askAdmin}</span>
          )}
        </p>
      ) : null}

      <Situation group={g} />

      <nav aria-label={strings.group.navLabel} className="overflow-x-auto border-b border-line">
        <ul className="flex min-w-max gap-0.5">
          {tabs.map((tab) => (
            <li key={tab.to} className="flex">
              <NavLink to={tab.to} end={tab.end} className={tabLink}>
                {tab.label}
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>

      {children}

      {floating ? (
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

/** Nombre y estado en una línea; los demás datos, en una segunda línea discreta. */
function GroupHeading({ group: g }: { group: Group }) {
  const currency = useCurrencyInfo(g.currencyCode);
  const State = g.isClosed ? Lock : LockOpen;
  const facts = [
    `${g.currencyCode} · ${currency.symbol}`,
    zoneLabel(g.timeZone),
    strings.group.starts(formatDay(g.startDate)),
    ...(g.isClosed && g.closedDate ? [strings.group.ends(formatDay(g.closedDate))] : []),
    strings.groups.people(g.participantCount),
    g.myRole === "admin" ? strings.group.youAdmin : strings.group.youMember,
    ...(g.description ? [g.description] : []),
  ].join(" · ");
  return (
    <div className="min-w-0 flex-1">
      <div className="flex flex-wrap items-center gap-2">
        <h1 className={`${titleClass} break-words`}>{g.name}</h1>
        <span className={g.isClosed ? closedChipClass : openChipClass}>
          <State aria-hidden="true" className="size-3.5" />
          {g.isClosed ? strings.group.closedBadge : strings.group.openBadge}
        </span>
      </div>
      <p className="line-clamp-2 text-xs text-muted sm:line-clamp-1" title={facts}>
        {facts}
      </p>
    </div>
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
    <section
      aria-label={strings.group.situation}
      className={`flex flex-wrap items-center justify-between gap-x-6 gap-y-1 rounded-lg border border-l-4 border-line bg-surface px-3 py-2 ${edge}`}
    >
      <p className="text-lg font-bold tracking-tight">
        <BalanceText value={g.myBalance} code={g.currencyCode} self />
      </p>
      <dl className="flex flex-wrap gap-x-5 gap-y-1">
        {figures.map((figure) => (
          <div key={figure.label} className="flex items-baseline gap-1.5">
            <dt className="text-xs text-muted">{figure.label}</dt>
            <dd className="font-semibold text-fg">
              <Amount value={figure.value} code={g.currencyCode} />
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
