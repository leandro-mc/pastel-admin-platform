import {
  ArrowRight,
  CircleAlert,
  CircleCheck,
  Plus,
  Upload,
} from "lucide-react";
import { Link } from "react-router";
import { Alert, StateView } from "@/core/ui";
import {
  useDashboard,
  type Dashboard,
  type MarketAction,
} from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { Stat } from "../../components/Stat";
import { formatCrc, formatDate, formatNumber } from "../../format";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import {
  primaryButton,
  secondaryButton,
  td,
  tdNumber,
  th,
  thNumber,
} from "../../styles";
import { link, MarketShell, useCanManageMarket } from "./shared";

const t = strings.market;

function actionPath(action: MarketAction): string {
  if (action.kind === "outreach") return cosechaPaths.outreach;
  if (action.kind === "sample") return cosechaPaths.samples;
  if (action.kind === "quote" && action.itemId)
    return cosechaPaths.quote(action.itemId);
  if (action.leadId) return cosechaPaths.lead(action.leadId);
  return cosechaPaths.route;
}

function Actions({ actions }: { actions: MarketAction[] }) {
  if (actions.length === 0)
    return <StateView status="empty" title={t.board.noActions} />;
  return (
    <ul className="flex flex-col divide-y divide-line">
      {actions.map((action, index) => (
        <li key={`${action.kind}-${action.itemId ?? action.leadId ?? index}`}>
          <Link
            to={actionPath(action)}
            className="flex items-center gap-2 px-1 py-1.5 hover:bg-accent-soft"
          >
            {action.overdue ? (
              <CircleAlert
                aria-label={t.board.overdue}
                className="size-4 shrink-0 text-danger"
              />
            ) : (
              <CircleCheck
                aria-hidden="true"
                className="size-4 shrink-0 text-muted"
              />
            )}
            <span className="min-w-0 flex-1">
              <span className="block font-medium text-fg">{action.title}</span>
              <span className="block text-xs text-muted">
                {[action.detail, action.dueOn ? formatDate(action.dueOn) : null]
                  .filter(Boolean)
                  .join(" · ")}
              </span>
            </span>
            <ArrowRight
              aria-hidden="true"
              className="size-4 shrink-0 text-muted"
            />
          </Link>
        </li>
      ))}
    </ul>
  );
}

function Funnel({ stages }: { stages: Dashboard["funnel"] }) {
  const top = Math.max(1, ...stages.map((stage) => stage.count));
  return (
    <ul className="flex flex-col gap-1">
      {stages.map((stage) => (
        <li
          key={stage.stage}
          className="grid grid-cols-[6.5rem_minmax(0,1fr)_2.5rem] items-center gap-2 text-xs"
        >
          <span className="text-fg-secondary">
            {t.stages[stage.stage] ?? stage.stage}
          </span>
          <span
            aria-hidden="true"
            className="h-2.5 overflow-hidden rounded-full bg-accent-soft"
          >
            <span
              className="block h-full rounded-full bg-accent-strong"
              style={{ width: `${(stage.count / top) * 100}%` }}
            />
          </span>
          <span className="text-right font-semibold tabular-nums">
            {stage.count}
          </span>
        </li>
      ))}
    </ul>
  );
}

function ConversionTable({
  rows,
  header,
  label,
}: {
  rows: Dashboard["bySource"];
  header: string;
  label: (key: string) => string;
}) {
  const h = t.board.convHeaders;
  return (
    <DataTable className="md:min-w-0!">
      <thead>
        <tr>
          <th className={th}>{header}</th>
          <th className={thNumber}>{h.leads}</th>
          <th className={thNumber}>{h.replied}</th>
          <th className={thNumber}>{h.clients}</th>
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr key={row.key}>
            <td className={td}>{label(row.key)}</td>
            <td className={tdNumber}>{row.leads}</td>
            <td className={tdNumber}>{row.replied}</td>
            <td className={tdNumber}>{row.clients}</td>
          </tr>
        ))}
      </tbody>
    </DataTable>
  );
}

function Content({ data }: { data: Dashboard }) {
  return (
    <>
      <div className="grid grid-cols-3 gap-2 xl:grid-cols-6">
        <Stat label={t.board.active} value={data.active} />
        <Stat label={t.board.inbound} value={data.inbound30} />
        <Stat
          label={t.board.replyRate}
          value={`${formatNumber(data.replyRate)} %`}
        />
        <Stat label={t.board.clients} value={data.clients} />
        <Stat
          label={t.board.samples}
          value={data.samplesOut}
          hint={t.board.samplesHint(data.samplesFollowUp)}
          tone={data.samplesFollowUp > 0 ? "danger" : "default"}
        />
        <Stat
          label={t.board.quotes}
          value={data.quotesOpen}
          hint={formatCrc(data.quotesOpenCrc)}
        />
      </div>
      {data.kitPublished ? null : (
        <div className="flex flex-wrap items-center justify-between gap-2">
          <Alert variant="info" message={t.board.kitOff} />
          <Link to={cosechaPaths.kit} className={link}>
            {t.board.open}
          </Link>
        </div>
      )}
      <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
        <div className="flex min-w-0 flex-col gap-3">
          <Panel title={t.board.actions}>
            <Actions actions={data.actions} />
          </Panel>
          {data.bySource.length > 0 ? (
            <Panel title={t.board.bySource}>
              <ConversionTable
                rows={data.bySource}
                header={t.board.convHeaders.key}
                label={(key) => key}
              />
            </Panel>
          ) : null}
        </div>
        <div className="flex min-w-0 flex-col gap-3">
          <Panel
            title={t.board.funnel}
            description={t.board.funnelHint}
            actions={
              <Link to={`${cosechaPaths.leads}?vista=tablero`} className={link}>
                {t.board.open}
              </Link>
            }
          >
            <Funnel stages={data.funnel} />
          </Panel>
          <Panel
            title={t.board.route(data.roadmapDone, data.roadmapTotal)}
            description={t.board.rung(data.targetRung + 1)}
            actions={
              <Link to={cosechaPaths.route} className={link}>
                {t.board.open}
              </Link>
            }
          >
            <div
              aria-hidden="true"
              className="h-2.5 overflow-hidden rounded-full bg-accent-soft"
            >
              <span
                className="block h-full rounded-full bg-accent-strong"
                style={{
                  width: `${(data.roadmapDone / Math.max(1, data.roadmapTotal)) * 100}%`,
                }}
              />
            </div>
          </Panel>
          {data.byType.length > 0 ? (
            <Panel title={t.board.byType}>
              <ConversionTable
                rows={data.byType}
                header={t.leads.type}
                label={(key) => t.types[key] ?? key}
              />
            </Panel>
          ) : null}
        </div>
      </div>
    </>
  );
}

/** Tablero de Mercado: qué hacer hoy, cómo va el embudo y de dónde salen los clientes. */
export function Component() {
  const canManage = useCanManageMarket();
  const dashboard = useDashboard();
  return (
    <MarketShell
      title={t.title}
      description={t.description}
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
      <QueryState query={dashboard}>
        {(data) => <Content data={data} />}
      </QueryState>
    </MarketShell>
  );
}
