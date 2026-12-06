import { CircleHelp, Link2, Lock, LockOpen, Plus } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { Button, StateView } from "@/core/ui";
import { inputClass, primaryButton, secondaryButton } from "@/core/ui/styles";
import { useGroups } from "../api/queries";
import type { GroupSummary } from "../api/schemas";
import { Amount, BalanceText } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import {
  cardClass,
  closedChipClass,
  openChipClass,
  pageClass,
  titleClass,
} from "../components/styles";
import { messageFor } from "../lib/errors";
import { formatDay } from "../lib/format";
import { usePageIdentity } from "../lib/usePageIdentity";
import { strings } from "../strings";

type Status = "all" | "open" | "closed";

const filterChip =
  "inline-flex items-center gap-1.5 border border-line-strong bg-surface px-3 text-sm font-semibold text-fg aria-pressed:border-accent aria-pressed:bg-accent aria-pressed:text-on-accent focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-strong";

/** Búsqueda sin distinguir mayúsculas ni tildes. */
const plain = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .trim();

/** Sus grupos: tarjetas con el total, quiénes están y cuánto le deben o debe en cada uno. */
export function Component() {
  usePageIdentity(strings.nav.groups);
  const groups = useGroups();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<Status>("all");

  const all = groups.data?.items ?? [];
  const open = all.filter((g) => !g.isClosed).length;
  const query = plain(search);
  const items = all.filter(
    (g) =>
      (status === "all" || (status === "closed") === g.isClosed) &&
      (!query || plain(`${g.name} ${g.description ?? ""}`).includes(query)),
  );
  const filters: { value: Status; label: string; count: number }[] = [
    { value: "all", label: strings.groups.statusAll, count: all.length },
    { value: "open", label: strings.groups.statusOpen, count: open },
    {
      value: "closed",
      label: strings.groups.statusClosed,
      count: all.length - open,
    },
  ];
  const create = (
    <Link to="/balance/grupos/nuevo" className={primaryButton}>
      <Plus aria-hidden="true" className="size-4" />
      {strings.groups.create}
    </Link>
  );

  return (
    <div className={pageClass}>
      <header className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h1 className={titleClass}>{strings.groups.title}</h1>
          <p className="text-xs text-muted">{strings.groups.subtitle}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <Link to="/balance/ayuda" className={secondaryButton}>
            <CircleHelp aria-hidden="true" className="size-4" />
            {strings.groups.help}
          </Link>
          <Link to="/balance/unirse" className={secondaryButton}>
            <Link2 aria-hidden="true" className="size-4" />
            {strings.groups.join}
          </Link>
          {create}
        </div>
      </header>

      {groups.isPending ? (
        <StateView status="loading" title={strings.common.loading} />
      ) : groups.isError ? (
        <StateView
          status="error"
          title={strings.groups.loadFailed}
          description={messageFor(groups.error)}
          action={
            <Button onClick={() => void groups.refetch()}>
              {strings.common.retry}
            </Button>
          }
        />
      ) : all.length === 0 ? (
        <StateView
          status="empty"
          title={strings.groups.emptyTitle}
          description={strings.groups.emptyHint}
          action={create}
        />
      ) : (
        <>
          <div className="flex flex-wrap items-center gap-2">
            <div
              role="group"
              aria-label={strings.groups.filter}
              className="flex flex-wrap gap-1.5"
            >
              {filters.map((f) => (
                <button
                  key={f.value}
                  type="button"
                  aria-pressed={status === f.value}
                  className={filterChip}
                  onClick={() => setStatus(f.value)}
                >
                  {f.label} <span className="tabular-nums">{f.count}</span>
                </button>
              ))}
            </div>
            <input
              type="search"
              aria-label={strings.groups.search}
              placeholder={strings.groups.search}
              value={search}
              onChange={(event) => setSearch(event.target.value)}
              className={`${inputClass} sm:ml-auto sm:max-w-56`}
            />
            <p aria-live="polite" className="sr-only">
              {status === "all" && !query
                ? strings.groups.summary(all.length, open)
                : strings.groups.filtered(items.length)}
            </p>
          </div>

          {items.length === 0 ? (
            <StateView
              status="empty"
              title={strings.groups.noMatches}
              action={
                <Button
                  variant="secondary"
                  onClick={() => {
                    setSearch("");
                    setStatus("all");
                  }}
                >
                  {strings.groups.showAll}
                </Button>
              }
            />
          ) : (
            <ul className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
              {items.map((g) => (
                <li key={g.id}>
                  <GroupCard group={g} />
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </div>
  );
}

function GroupCard({ group: g }: { group: GroupSummary }) {
  const State = g.isClosed ? Lock : LockOpen;
  const more = g.participantCount - g.memberNames.length;
  const facts = [
    strings.group.starts(formatDay(g.startDate)),
    ...(g.closedDate ? [strings.group.ends(formatDay(g.closedDate))] : []),
    strings.groups.expenses(g.expenseCount, g.currencyCode),
  ].join(" · ");
  return (
    <Link
      to={`/balance/grupos/${g.id}`}
      className={`${cardClass} flex h-full flex-col gap-1.5 hover:border-accent focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-strong`}
    >
      <div className="flex items-start justify-between gap-2">
        <h2 className="text-base font-bold break-words text-fg">{g.name}</h2>
        <span className={g.isClosed ? closedChipClass : openChipClass}>
          <State aria-hidden="true" className="size-3.5" />
          {g.isClosed ? strings.group.closedBadge : strings.group.openBadge}
        </span>
      </div>
      {g.description ? (
        <p className="line-clamp-1 text-xs text-muted">{g.description}</p>
      ) : null}
      <p className="text-xs text-muted">{facts}</p>
      <div className="mt-auto flex flex-wrap items-end justify-between gap-2 border-t border-line pt-1.5">
        <p>
          <span className="block text-xs text-muted">
            {strings.groups.total}
          </span>
          <span className="text-base font-bold text-fg">
            <Amount value={g.total} code={g.currencyCode} />
          </span>
        </p>
        <BalanceText value={g.myBalance} code={g.currencyCode} self />
      </div>
      <div
        role="img"
        aria-label={strings.groups.members(g.memberNames.join(", "))}
        className="flex gap-1"
      >
        {g.memberNames.map((name, index) => (
          <Avatar key={`${name}-${index}`} name={name} small />
        ))}
        {more > 0 ? (
          <span className="grid size-6 place-items-center rounded-full bg-accent-soft text-[0.7rem] font-bold text-accent-strong">
            +{more}
          </span>
        ) : null}
      </div>
    </Link>
  );
}
