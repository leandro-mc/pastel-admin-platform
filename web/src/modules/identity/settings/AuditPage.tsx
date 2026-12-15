import { useEffect, useMemo, useState } from "react";
import { useNotify } from "@/core/notifications";
import { Button } from "@/core/ui";
import { useAudit } from "../api/queries";
import { useAuditStats, useExportAudit } from "../api/securityApi";
import { describeError } from "../errors";
import { inputClass, secondaryButton } from "../styles";
import { Pager } from "./Pager";
import { QueryState } from "./QueryState";
import { auditLabel } from "./auditLabels";
import { formatDateTime } from "./format";
import { SeverityBadge } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { settingsStrings } from "./strings";
import {
  mutedCell,
  panel,
  selectClass,
  table,
  tableScroll,
  td,
  th,
} from "./styles";
import { DEFAULT_PAGE_SIZE, useUrlFilters } from "./urlFilters";

const t = settingsStrings.audit;
const a = securityStrings.audit;
const defaults: Record<
  "action" | "actor" | "from" | "to" | "category" | "severity" | "routine",
  string
> = {
  action: "",
  actor: "",
  from: "",
  to: "",
  category: "",
  severity: "",
  routine: "",
};
const categoryKeys = [
  "access",
  "session",
  "admin",
  "privilege",
  "agents",
] as const;
const severityKeys = ["medium", "high", "critical"] as const;

/** Convierte el día elegido (hora local) al instante que espera la API; vacío si no hay día. */
function toInstant(day: string, endOfDay: boolean): string {
  if (!day) return "";
  const date = new Date(`${day}T${endOfDay ? "23:59:59.999" : "00:00:00"}`);
  return Number.isNaN(date.getTime()) ? "" : date.toISOString();
}

/** `/configuracion/auditoria`: eventos paginados; todos los filtros se aplican en el servidor y viven en la URL. */
export function Component() {
  const { values, page, update, reset } = useUrlFilters(defaults);
  const notify = useNotify();
  const [action, setAction] = useState(values.action);
  const [actor, setActor] = useState(values.actor);
  // Las renovaciones de sesión se repiten solas y tapan lo importante: se ocultan salvo que se pidan o se filtren por ellas.
  const hideRoutine = values.routine !== "1" && values.category !== "session";
  const filters = {
    action: values.action,
    actor: values.actor,
    from: toInstant(values.from, false),
    to: toInstant(values.to, true),
    category: values.category,
    severity: values.severity,
    hideRoutine,
  };
  const audit = useAudit({
    page,
    pageSize: DEFAULT_PAGE_SIZE,
    module: "",
    targetUserId: "",
    ...filters,
  });
  const stats = useAuditStats();
  const exporter = useExportAudit();

  const exportCsv = async () => {
    try {
      await exporter.mutateAsync(filters);
      notify(a.exportDone, "success");
    } catch (error) {
      notify(describeError(error, a.exportError).message, "error");
    }
  };

  useEffect(() => setAction(values.action), [values.action]);
  useEffect(() => setActor(values.actor), [values.actor]);
  useEffect(() => {
    if (action === values.action) return;
    const id = window.setTimeout(() => update({ action: action.trim() }), 300);
    return () => window.clearTimeout(id);
  }, [action, values.action, update]);
  useEffect(() => {
    if (actor === values.actor) return;
    const id = window.setTimeout(() => update({ actor: actor.trim() }), 300);
    return () => window.clearTimeout(id);
  }, [actor, values.actor, update]);

  const filtered = useMemo(
    () => Object.values(values).some((value) => value !== ""),
    [values],
  );

  return (
    <section aria-labelledby="audit-title" className={panel}>
      <div className="p-4">
        <h1 id="audit-title" className="text-lg font-semibold text-fg">
          {t.title}
        </h1>
        <p className="text-sm text-muted">{t.subtitle}</p>
        <p className="mt-2 inline-flex items-center rounded-full border border-line bg-surface-raised px-3 py-1 text-xs font-semibold text-muted">
          Ámbito: identidad y administración de plataforma
        </p>
        {stats.data ? (
          <p className="mt-2 text-sm text-muted">
            {a.retention(stats.data.retentionDays)}
          </p>
        ) : null}
      </div>

      <form
        role="search"
        onSubmit={(event) => event.preventDefault()}
        className="flex flex-wrap items-end gap-3 px-4 pb-4"
      >
        <label className="flex min-w-48 flex-1 flex-col gap-1.5 text-sm font-medium text-fg">
          {t.actionSearch}
          <input
            type="search"
            className={inputClass}
            value={action}
            onChange={(event) => setAction(event.target.value)}
          />
        </label>
        <label className="flex min-w-48 flex-1 flex-col gap-1.5 text-sm font-medium text-fg">
          {t.actor}
          <input
            type="search"
            className={inputClass}
            value={actor}
            onChange={(event) => setActor(event.target.value)}
          />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-fg">
          {t.from}
          <input
            type="date"
            className={inputClass}
            value={values.from}
            max={values.to || undefined}
            onChange={(event) => update({ from: event.target.value })}
          />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-fg">
          {t.to}
          <input
            type="date"
            className={inputClass}
            value={values.to}
            min={values.from || undefined}
            onChange={(event) => update({ to: event.target.value })}
          />
        </label>
        <label className="flex min-w-44 flex-col gap-1.5 text-sm font-medium text-fg">
          {a.category}
          <select
            className={selectClass}
            value={values.category}
            onChange={(event) => update({ category: event.target.value })}
          >
            <option value="">{a.allCategories}</option>
            {categoryKeys.map((key) => (
              <option key={key} value={key}>
                {a.categories[key]}
              </option>
            ))}
          </select>
        </label>
        <label className="flex min-w-40 flex-col gap-1.5 text-sm font-medium text-fg">
          {a.severity}
          <select
            className={selectClass}
            value={values.severity}
            onChange={(event) => update({ severity: event.target.value })}
          >
            <option value="">{a.anySeverity}</option>
            {severityKeys.map((key) => (
              <option key={key} value={key}>
                {a.severityAtLeast[key]}
              </option>
            ))}
          </select>
        </label>
        <label
          className="flex min-h-11 items-center gap-2 text-sm font-medium text-fg"
          title={a.showRoutineHint}
        >
          <input
            type="checkbox"
            className="size-5 accent-accent-strong"
            checked={!hideRoutine}
            disabled={values.category === "session"}
            onChange={(event) =>
              update({ routine: event.target.checked ? "1" : "" })
            }
          />
          {a.showRoutine}
        </label>
        {filtered ? (
          <button type="button" className={secondaryButton} onClick={reset}>
            {settingsStrings.common.clear}
          </button>
        ) : null}
        <Button
          variant="secondary"
          onClick={() => void exportCsv()}
          loading={exporter.isPending}
          loadingLabel={a.exporting}
          aria-describedby="audit-export-hint"
        >
          {a.export}
        </Button>
      </form>
      <p id="audit-export-hint" className="px-4 pb-4 text-sm text-muted">
        {a.exportHint(stats.data?.exportLimit ?? 5000)}
      </p>

      <QueryState
        isPending={audit.isPending}
        error={audit.error}
        onRetry={() => void audit.refetch()}
      >
        {audit.data && audit.data.items.length === 0 ? (
          <p role="status" className="p-6 text-sm text-muted">
            {t.empty}
          </p>
        ) : audit.data ? (
          <>
            <div className={tableScroll}>
              <table className={table}>
                <caption className="sr-only">{t.title}</caption>
                <thead>
                  <tr>
                    <th scope="col" className={th}>
                      {t.columns.event}
                    </th>
                    <th scope="col" className={th}>
                      {t.columns.actor}
                    </th>
                    <th scope="col" className={th}>
                      {t.columns.target}
                    </th>
                    <th scope="col" className={th}>
                      {t.columns.ip}
                    </th>
                    <th scope="col" className={th}>
                      {t.columns.date}
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {audit.data.items.map((item) => (
                    <tr key={item.id}>
                      <td className={td}>
                        <p className="flex flex-wrap items-center gap-2 font-medium">
                          {auditLabel(item.action)}
                          {item.severity !== "low" ? (
                            <SeverityBadge severity={item.severity} />
                          ) : null}
                        </p>
                        <p className="text-xs text-muted">{item.action}</p>
                      </td>
                      <td className={td}>
                        {item.actorEmail ?? settingsStrings.common.system}
                      </td>
                      <td className={td}>
                        {item.target ?? settingsStrings.common.none}
                      </td>
                      <td className={mutedCell}>
                        {item.ipAddress ?? settingsStrings.common.none}
                      </td>
                      <td className={mutedCell}>
                        {formatDateTime(item.createdAt)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pager
              page={audit.data.page}
              pageSize={audit.data.pageSize}
              totalCount={audit.data.totalCount}
            />
          </>
        ) : null}
      </QueryState>
    </section>
  );
}
