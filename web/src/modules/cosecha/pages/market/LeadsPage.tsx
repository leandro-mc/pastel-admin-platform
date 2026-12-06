import { Mail, Phone, Plus, Upload } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router";
import {
  Badge,
  Button,
  CheckboxField,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import { useBoard, useLeads, type LeadItem } from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { Filters } from "../../components/Filters";
import { Pager } from "../../components/Pager";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { formatDate, todayIso } from "../../format";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import { primaryButton, secondaryButton, td, th } from "../../styles";
import {
  card,
  link,
  MarketShell,
  Score,
  StageBadge,
  toOptions,
  useCanManageMarket,
  useUrlChoice,
} from "./shared";

const t = strings.market;

function NextAction({ lead }: { lead: LeadItem }) {
  if (!lead.nextAction && !lead.nextActionOn) return <>{strings.common.none}</>;
  const overdue = lead.nextActionOn !== null && lead.nextActionOn < todayIso();
  return (
    <span>
      {lead.nextAction}
      {lead.nextActionOn ? (
        <span
          className={`block text-xs ${overdue ? "font-semibold text-danger" : "text-muted"}`}
        >
          {formatDate(lead.nextActionOn)}
        </span>
      ) : null}
    </span>
  );
}

function Channels({ lead }: { lead: LeadItem }) {
  if (!lead.contactName)
    return <span className="text-muted">{t.leads.noContact}</span>;
  return (
    <span className="inline-flex items-center gap-1.5">
      {lead.contactName}
      {lead.hasEmail ? (
        <Mail
          aria-label={t.lead.contact.email}
          className="size-3.5 text-muted"
        />
      ) : null}
      {lead.hasPhone ? (
        <Phone
          aria-label={t.lead.contact.phone}
          className="size-3.5 text-muted"
        />
      ) : null}
    </span>
  );
}

function List() {
  const [params, setParams] = useSearchParams();
  const get = (key: string) => params.get(key) ?? "";
  const update = (changes: Record<string, string>) =>
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(changes)) {
          if (value === "") next.delete(key);
          else next.set(key, value);
        }
        if (!("page" in changes)) next.delete("page");
        return next;
      },
      { replace: true },
    );
  const [text, setText] = useState(get("search"));
  const closed = get("cerrados") === "si";
  const filtered = Boolean(
    get("search") || get("etapa") || get("tipo") || get("pais") || closed,
  );
  const leads = useLeads({
    page: Number(get("page")) || 1,
    pageSize: 20,
    search: get("search"),
    stage: get("etapa"),
    type: get("tipo"),
    country: get("pais"),
    sort: get("orden"),
    includeClosed: closed || null,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    update({ search: text.trim() });
  };

  return (
    <Panel>
      <Filters>
        <form
          onSubmit={submit}
          className="grid items-end gap-2 sm:grid-cols-2 lg:grid-cols-[minmax(14rem,2fr)_repeat(4,minmax(0,1fr))_auto]"
        >
          <TextField
            label={t.leads.search}
            type="search"
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
          <SelectField
            label={t.leads.stage}
            value={get("etapa")}
            placeholder={strings.common.all}
            options={toOptions(t.stages)}
            onChange={(event) => update({ etapa: event.target.value })}
          />
          <SelectField
            label={t.leads.type}
            value={get("tipo")}
            placeholder={strings.common.all}
            options={toOptions(t.types)}
            onChange={(event) => update({ tipo: event.target.value })}
          />
          <TextField
            label={t.leads.country}
            value={get("pais")}
            maxLength={2}
            onChange={(event) =>
              update({ pais: event.target.value.toUpperCase() })
            }
          />
          <SelectField
            label={t.leads.sort}
            value={get("orden") || "score"}
            options={toOptions(t.leads.sorts)}
            onChange={(event) => update({ orden: event.target.value })}
          />
          <Button type="submit" variant="secondary">
            {strings.common.search}
          </Button>
        </form>
        <CheckboxField
          label={t.leads.includeClosed}
          checked={closed}
          onChange={(event) =>
            update({ cerrados: event.target.checked ? "si" : "" })
          }
        />
      </Filters>
      <QueryState query={leads}>
        {(data) =>
          data.items.length === 0 ? (
            <StateView
              status="empty"
              title={filtered ? t.leads.emptyFilter : t.leads.empty}
            />
          ) : (
            <>
              <DataTable className="md:min-w-[52rem]">
                <thead>
                  <tr>
                    <th className={th}>{t.leads.columns.organization}</th>
                    <th className={th}>{t.leads.columns.stage}</th>
                    <th className={th}>{t.leads.columns.score}</th>
                    <th className={th}>{t.leads.columns.next}</th>
                    <th className={th}>{t.leads.columns.contact}</th>
                    <th className={th}>{t.leads.columns.source}</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((lead) => (
                    <tr key={lead.id}>
                      <td className={td}>
                        <span className="flex flex-wrap items-center gap-1.5">
                          <Link
                            to={cosechaPaths.lead(lead.id)}
                            className={link}
                          >
                            {lead.organization}
                          </Link>
                          {lead.isInbound ? (
                            <Badge variant="info">{t.leads.inbound}</Badge>
                          ) : null}
                        </span>
                        <span className="block text-xs font-normal text-muted">
                          {[
                            t.types[lead.type] ?? lead.type,
                            lead.city,
                            lead.country,
                          ]
                            .filter(Boolean)
                            .join(" · ")}
                        </span>
                      </td>
                      <td className={td}>
                        <StageBadge stage={lead.stage} />
                      </td>
                      <td className={td}>
                        <Score value={lead.score} />
                      </td>
                      <td className={td}>
                        <NextAction lead={lead} />
                      </td>
                      <td className={td}>
                        <Channels lead={lead} />
                      </td>
                      <td className={td}>
                        {lead.source ?? strings.common.none}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </DataTable>
              <p className="text-xs text-muted">
                {strings.common.resultCount(data.totalCount)}
              </p>
              <Pager
                page={data.page}
                totalPages={data.totalPages}
                onPage={(next) => update({ page: String(next) })}
              />
            </>
          )
        }
      </QueryState>
    </Panel>
  );
}

function Board() {
  const board = useBoard();
  return (
    <QueryState query={board}>
      {(columns) =>
        columns.every((column) => column.count === 0) ? (
          <StateView status="empty" title={t.leads.empty} />
        ) : (
          <div className="flex flex-col gap-3 md:flex-row md:items-start md:overflow-x-auto md:pb-2">
            {columns.map((column) => (
              <section
                key={column.stage}
                aria-label={t.stages[column.stage] ?? column.stage}
                className={`flex flex-col gap-2 md:w-56 md:shrink-0 ${column.count === 0 ? "max-md:hidden" : ""}`}
              >
                <h2 className="flex items-center justify-between gap-2 border-b-2 border-accent pb-1 text-sm font-bold text-fg">
                  {t.stages[column.stage] ?? column.stage}
                  <span className="text-muted tabular-nums">
                    {column.count}
                  </span>
                </h2>
                {column.leads.map((lead) => (
                  <Link
                    key={lead.id}
                    to={cosechaPaths.lead(lead.id)}
                    className={`${card} flex-col items-start! gap-1! hover:bg-accent-soft`}
                  >
                    <span className="font-semibold text-fg">
                      {lead.organization}
                    </span>
                    <span className="text-xs text-muted">
                      {[t.types[lead.type] ?? lead.type, lead.country].join(
                        " · ",
                      )}
                    </span>
                    <Score value={lead.score} />
                    {lead.nextAction || lead.nextActionOn ? (
                      <span className="text-xs text-fg-secondary">
                        <NextAction lead={lead} />
                      </span>
                    ) : null}
                  </Link>
                ))}
                {column.count > column.leads.length ? (
                  <p className="text-xs text-muted">
                    {t.leads.more(column.count - column.leads.length)}
                  </p>
                ) : null}
              </section>
            ))}
          </div>
        )
      }
    </QueryState>
  );
}

/** Prospectos en lista (con filtros en la dirección) o en tablero por etapa. */
export function Component() {
  const canManage = useCanManageMarket();
  const [view, setView] = useUrlChoice(
    "vista",
    ["lista", "tablero"] as const,
    "lista",
  );
  return (
    <MarketShell
      title={t.tabs.leads}
      description={t.leads.description}
      actions={
        canManage ? (
          <>
            <Link to={cosechaPaths.newLead} className={primaryButton}>
              <Plus aria-hidden="true" className="size-4" />
              {t.leads.new}
            </Link>
            <Link to={cosechaPaths.importLeads} className={secondaryButton}>
              <Upload aria-hidden="true" className="size-4" />
              <span className="max-sm:sr-only">{t.leads.import}</span>
            </Link>
          </>
        ) : undefined
      }
    >
      <div
        role="group"
        aria-label={t.leads.viewLabel}
        className="inline-flex self-start overflow-hidden rounded-lg border border-line-strong print:hidden"
      >
        {(["lista", "tablero"] as const).map((option) => (
          <button
            key={option}
            type="button"
            aria-pressed={view === option}
            onClick={() => setView(option)}
            className={`rounded-none! px-3 text-sm font-medium ${view === option ? "bg-accent text-on-accent" : "bg-surface text-fg-secondary hover:bg-accent-soft"}`}
          >
            {option === "lista" ? t.leads.view.list : t.leads.view.board}
          </button>
        ))}
      </div>
      {view === "lista" ? <List /> : <Board />}
    </MarketShell>
  );
}
