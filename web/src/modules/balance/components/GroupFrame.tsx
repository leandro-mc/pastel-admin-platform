import {
  ChartPie,
  Lock,
  LockOpen,
  Plus,
  ReceiptText,
  Settings,
  Table2,
  UserPlus,
  Users,
  type LucideIcon,
} from "lucide-react";
import { useState, type ReactNode } from "react";
import { Link, NavLink, useLocation, useParams } from "react-router";
import { useCrumbLabel } from "@/core/crumbs";
import { StateView } from "@/core/ui";
import { primaryButton, secondaryButton } from "@/core/ui/styles";
import { useGroup, useParticipants } from "../api/queries";
import type { Group } from "../api/schemas";
import { messageFor } from "../lib/errors";
import { formatDay, zoneLabel } from "../lib/format";
import { balanceSign } from "../lib/money";
import { usePageIdentity } from "../lib/usePageIdentity";
import { strings } from "../strings";
import { Amount, BalanceText, useCurrencyInfo } from "./Amount";
import { ExpenseDialog } from "./ExpenseDialog";
import {
  closedChipClass,
  pageClass,
  roleChipClass,
  textLinkClass,
  titleClass,
} from "./styles";
import { useCanWrite } from "./useCanWrite";

export function useGroupId(): string {
  const { groupId } = useParams();
  return groupId ?? "";
}

const tabLink =
  "inline-flex items-center gap-1.5 whitespace-nowrap rounded-lg px-3 py-1.5 text-sm font-semibold text-muted hover:text-fg aria-[current=page]:bg-surface aria-[current=page]:text-accent-strong aria-[current=page]:ring-1 aria-[current=page]:ring-line focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-accent-strong";

type Tab = { to: string; label: string; icon: LucideIcon; end?: boolean };

/**
 * Marco común de un grupo, bajo para que el contenido se vea sin desplazarse: nombre, rol y acciones en una línea, tres
 * cifras (total, cuota y su balance) en una franja y las pestañas. Quien no es miembro recibe 404 y ve «no encontrado».
 */
export function GroupFrame({
  groupId,
  children,
}: {
  groupId: string;
  children: ReactNode;
}) {
  const group = useGroup(groupId);
  const participants = useParticipants(groupId);
  const canWrite = useCanWrite(group.data);
  const [adding, setAdding] = useState(false);
  const { pathname } = useLocation();

  const base = `/balance/grupos/${groupId}`;
  useCrumbLabel(group.data?.name, base);
  const tabs: Tab[] = [
    { to: base, label: strings.tabs.summary, icon: ChartPie, end: true },
    { to: `${base}/gastos`, label: strings.tabs.expenses, icon: ReceiptText },
    { to: `${base}/gestion`, label: strings.tabs.sheet, icon: Table2 },
    { to: `${base}/personas`, label: strings.tabs.people, icon: Users },
    ...(group.data?.myRole === "admin"
      ? [
          {
            to: `${base}/ajustes`,
            label: strings.tabs.settings,
            icon: Settings,
          },
        ]
      : []),
  ];
  usePageIdentity(
    tabs.find((tab) => tab.to === pathname.replace(/\/$/, ""))?.label ??
      strings.group.eyebrow,
  );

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
      <header className="flex flex-wrap items-center justify-between gap-x-3 gap-y-2">
        <GroupHeading group={g} />
        <div className="flex items-center gap-2">
          {g.myRole === "admin" && !g.isClosed ? (
            <Link
              to={`${base}/personas`}
              className={`${secondaryButton} max-sm:hidden`}
            >
              <UserPlus
                aria-hidden="true"
                className="size-4 text-accent-strong"
              />
              {strings.group.invite}
            </Link>
          ) : null}
          {showAdd ? (
            <button
              type="button"
              className={`${primaryButton} max-sm:hidden`}
              onClick={() => setAdding(true)}
            >
              <Plus aria-hidden="true" className="size-4" />
              {strings.expenses.add}
            </button>
          ) : null}
        </div>
      </header>

      {g.isClosed ? (
        <p className="flex flex-wrap items-center gap-2 rounded-lg border border-line bg-surface-sunken px-3 py-2 text-fg">
          <Lock aria-hidden="true" className="size-4 shrink-0 text-muted" />
          <span>{strings.group.closedNotice}</span>
          {g.myRole === "admin" ? (
            <Link
              to={`${base}/ajustes`}
              className="font-bold text-accent-strong underline underline-offset-4"
            >
              {strings.group.reopenInSettings}
            </Link>
          ) : (
            <span>{strings.group.askAdmin}</span>
          )}
        </p>
      ) : null}

      <Figures group={g} />

      {/* Al desplazarse, las pestañas se quedan fijas bajo la barra superior para no perder el acceso a las secciones. */}
      <div className="sticky top-[var(--shell-topbar-height)] z-20 -mx-3 bg-[var(--app-bg)] px-3 py-1.5 sm:-mx-5 sm:px-5">
        <nav
          aria-label={strings.group.navLabel}
          className="overflow-x-auto rounded-xl border border-line bg-surface-sunken p-1"
        >
          <ul className="flex min-w-max gap-0.5">
            {tabs.map((tab) => (
              <li key={tab.to} className="flex">
                <NavLink to={tab.to} replace end={tab.end} className={tabLink}>
                  <tab.icon aria-hidden="true" className="size-4" />
                  {tab.label}
                </NavLink>
              </li>
            ))}
          </ul>
        </nav>
      </div>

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
        <ExpenseDialog
          groupId={groupId}
          group={g}
          participants={participants.data}
          onClose={() => setAdding(false)}
        />
      ) : null}
    </div>
  );
}

/** Nombre, rol y estado en una línea; los demás datos, en una segunda línea discreta. */
function GroupHeading({ group: g }: { group: Group }) {
  const currency = useCurrencyInfo(g.currencyCode);
  const State = g.isClosed ? Lock : LockOpen;
  const facts = [
    strings.groups.people(g.participantCount),
    `${g.currencyCode} · ${currency.symbol}`,
    zoneLabel(g.timeZone),
    strings.group.starts(formatDay(g.startDate)),
    ...(g.isClosed && g.closedDate
      ? [strings.group.ends(formatDay(g.closedDate))]
      : []),
    ...(g.description ? [g.description] : []),
  ].join(" · ");
  return (
    <div className="min-w-0 flex-1">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <h1 className={`${titleClass} break-words`}>{g.name}</h1>
        <span className={roleChipClass}>
          {g.myRole === "admin"
            ? strings.group.roleAdmin
            : strings.group.roleMember}
        </span>
        {g.isClosed ? (
          <span className={closedChipClass}>
            <State aria-hidden="true" className="size-3.5" />
            {strings.group.closedBadge}
          </span>
        ) : null}
      </div>
      <p
        className="line-clamp-2 text-xs text-muted sm:line-clamp-1"
        title={facts}
      >
        {facts}
      </p>
    </div>
  );
}

/** Lo primero que importa, en una franja baja: cuánto se gastó, la cuota y cuánto le deben o debe a la persona. */
function Figures({ group: g }: { group: Group }) {
  const kind = balanceSign(g.myBalance);
  const tone =
    kind === "credit"
      ? "text-success"
      : kind === "debit"
        ? "text-warning"
        : "text-fg";
  const cells = [
    {
      label: strings.group.kpiTotal,
      value: <Amount value={g.total} code={g.currencyCode} />,
      sub: strings.group.kpiTotalSub(g.expenseCount),
      tone: "text-fg",
    },
    {
      label: strings.group.kpiQuota,
      short: strings.group.kpiQuotaShort,
      value: <Amount value={g.myShare} code={g.currencyCode} />,
      sub: strings.group.kpiQuotaSub(g.participantCount),
      tone: "text-fg",
    },
    {
      label: strings.group.kpiBalance,
      value: <Amount value={g.myBalance} code={g.currencyCode} sign />,
      sub: (
        <>
          <BalanceText value={g.myBalance} code={g.currencyCode} self />
          {" · "}
          {strings.group.kpiPaid}{" "}
          <Amount value={g.myPaid} code={g.currencyCode} />
        </>
      ),
      tone,
    },
  ];
  return (
    <section
      aria-label={strings.group.situation}
      className="grid grid-cols-3 divide-x divide-line rounded-xl border border-line bg-surface"
    >
      {cells.map((cell) => (
        <div key={cell.label} className="min-w-0 px-3 py-2 sm:px-4">
          <p className="truncate text-[0.68rem] font-bold tracking-wider text-muted uppercase">
            <span className={cell.short ? "max-sm:hidden" : undefined}>
              {cell.label}
            </span>
            {cell.short ? (
              <span className="sm:hidden">{cell.short}</span>
            ) : null}
          </p>
          <p
            className={`truncate text-base font-extrabold tracking-tight sm:text-lg ${cell.tone}`}
          >
            {cell.value}
          </p>
          <p className="truncate text-xs text-muted max-sm:hidden">
            {cell.sub}
          </p>
        </div>
      ))}
    </section>
  );
}
