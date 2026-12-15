import {
  useStorageReport,
  type StorageReport,
  type StorageSchema,
} from "../api/operations";
import { Alert, Badge, Button, PageHeader, Panel } from "@/core/ui";
import { QueryState } from "./QueryState";
import {
  formatBytes,
  formatCostaRica,
  formatCount,
  formatDay,
  formatPercent,
  formatSignedBytes,
} from "./operationsFormat";
import { operationsStrings } from "./operationsStrings";
import { GrowthChart, PartsBar, ShareBar, UsageMeter } from "./StorageVisuals";

const t = operationsStrings.storage;

const levelBadge = {
  normal: "success",
  warning: "warning",
  critical: "danger",
  unknown: "neutral",
} as const;

/** `/configuracion/almacenamiento`: tamaño real de la base de datos, por aplicación, con crecimiento y proyección. Solo lectura. */
export function Component() {
  const storage = useStorageReport();

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t.title}
        description={t.subtitle}
        actions={
          <Button
            variant="secondary"
            loading={storage.isFetching}
            loadingLabel={operationsStrings.common.loading}
            onClick={() => void storage.refetch()}
          >
            {operationsStrings.common.refresh}
          </Button>
        }
      />
      <QueryState
        isPending={storage.isPending}
        error={storage.error}
        onRetry={() => void storage.refetch()}
      >
        {storage.data ? <Report report={storage.data} /> : null}
      </QueryState>
    </div>
  );
}

function Report({ report }: { report: StorageReport }) {
  return (
    <>
      <UsagePanel report={report} />
      <SchemasPanel report={report} />
      <PartsPanel report={report} />
      <GrowthPanel report={report} />
      <p className="text-xs text-muted">
        {t.footer.estimates}{" "}
        {t.footer.generated(formatCostaRica(report.generatedAt))}
      </p>
    </>
  );
}

function issueText(
  kind: "database" | "schemas",
  issue: string | null,
): string | null {
  if (!issue) return null;
  if (issue === "permission") {
    return kind === "database"
      ? t.issues.permissionDatabase
      : t.issues.permissionSchemas;
  }
  return kind === "database"
    ? t.issues.unavailableDatabase
    : t.issues.unavailableSchemas;
}

// ---------------------------------------------------------------- uso

function UsagePanel({ report }: { report: StorageReport }) {
  const databaseIssue = issueText("database", report.databaseIssue);
  const used = report.databaseBytes;
  const percent = report.usagePercent;
  const levelLabel = t.usage.levels[report.level] ?? t.usage.levels.unknown;
  const describe = t.usage.levelText[report.level];
  const valueText =
    used === null || percent === null
      ? t.usage.unknown
      : `${t.usage.of(formatBytes(used), formatBytes(report.limit.bytes))} (${formatPercent(percent)})`;

  return (
    <Panel title={t.usage.title}>
      <div className="flex flex-col gap-4">
        {used === null || percent === null ? (
          <Alert variant="warning" message={databaseIssue ?? t.usage.unknown} />
        ) : (
          <>
            <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
              <p className="text-3xl font-semibold tracking-tight text-fg">
                {formatBytes(used)}
              </p>
              <p className="text-sm text-muted">
                {t.usage.of(formatBytes(used), formatBytes(report.limit.bytes))}{" "}
                ({formatPercent(percent)})
              </p>
              <Badge
                variant={
                  levelBadge[report.level as keyof typeof levelBadge] ??
                  "neutral"
                }
                showDot
              >
                {levelLabel}
              </Badge>
            </div>
            <UsageMeter
              percent={percent}
              level={report.level}
              warningPercent={report.warningPercent}
              criticalPercent={report.criticalPercent}
              label={t.usage.meterLabel}
              valueText={valueText}
            />
            {report.level === "warning" || report.level === "critical" ? (
              <Alert
                variant={report.level === "critical" ? "error" : "warning"}
                message={describe?.(formatPercent(percent)) ?? ""}
              />
            ) : (
              <p className="text-sm text-muted">
                {describe?.(formatPercent(percent))}
              </p>
            )}
          </>
        )}
        <p className="text-sm text-muted">
          {report.limit.isDefault ? t.usage.limitDefault : t.usage.limitCustom}{" "}
          {t.usage.limitHow}
        </p>
      </div>
    </Panel>
  );
}

// ---------------------------------------------------------------- por aplicación

function SchemasPanel({ report }: { report: StorageReport }) {
  const issue = issueText("schemas", report.schemasIssue);
  return (
    <Panel title={t.schemas.title} description={t.schemas.subtitle}>
      <div className="flex flex-col gap-4">
        {issue ? <Alert variant="warning" message={issue} /> : null}
        {report.schemas.length === 0 ? (
          !issue ? (
            <p role="status" className="text-sm text-muted">
              {t.schemas.empty}
            </p>
          ) : null
        ) : (
          <ul aria-label={t.schemas.listLabel} className="flex flex-col gap-1">
            {report.schemas.map((schema) => (
              <SchemaRow key={schema.schema} schema={schema} />
            ))}
          </ul>
        )}
        {report.otherBytes !== null && report.otherBytes > 0 ? (
          <p className="text-sm text-muted">
            {t.schemas.other(formatBytes(report.otherBytes))}
          </p>
        ) : null}
      </div>
    </Panel>
  );
}

function SchemaRow({ schema }: { schema: StorageSchema }) {
  const share = schema.sharePercent;
  return (
    <li className="flex flex-col gap-2 border-t border-line py-3 first:border-t-0">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
        <p className="font-medium text-fg">
          {schema.name}{" "}
          <span className="font-normal text-muted">
            ({schema.schema}) ·{" "}
            {t.schemas.kinds[schema.kind] ?? t.schemas.kinds.other}
          </span>
        </p>
        <p className="font-semibold text-fg">
          {formatBytes(schema.totalBytes)}
          {share !== null ? (
            <span className="ml-2 text-sm font-normal text-muted">
              {t.schemas.share(formatPercent(share))}
            </span>
          ) : null}
        </p>
      </div>
      <ShareBar
        percent={share ?? 0}
        label={`${schema.name}: ${formatBytes(schema.totalBytes)}`}
      />
      <p className="text-sm text-muted">
        {t.schemas.breakdown(
          formatBytes(schema.tableBytes),
          formatBytes(schema.indexBytes),
          formatBytes(schema.toastBytes),
        )}
      </p>
      <p className="text-sm text-muted">
        {t.schemas.rows(formatCount(schema.estimatedRows), schema.tableCount)}
        {schema.growthBytes !== null
          ? ` · ${t.schemas.growth(formatSignedBytes(schema.growthBytes), 30)}`
          : ""}
      </p>
      {schema.topTables.length > 0 ? (
        <details className="text-sm">
          <summary className="inline-flex min-h-11 cursor-pointer items-center font-medium text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none">
            {t.schemas.topTables} ({schema.topTables.length})
          </summary>
          <ul className="mt-1 flex flex-col">
            {schema.topTables.map((table) => (
              <li
                key={table.name}
                className="flex flex-wrap justify-between gap-x-4 border-t border-line py-1.5"
              >
                <span className="min-w-0 break-all text-fg">{table.name}</span>
                <span className="text-muted">
                  {formatBytes(table.totalBytes)} ·{" "}
                  {t.schemas.topTablesRows(formatCount(table.estimatedRows))}
                </span>
              </li>
            ))}
          </ul>
        </details>
      ) : null}
    </li>
  );
}

// ---------------------------------------------------------------- composición

function PartsPanel({ report }: { report: StorageReport }) {
  if (report.schemas.length === 0) return null;
  const sum = (key: "tableBytes" | "indexBytes" | "toastBytes") =>
    report.schemas.reduce((total, schema) => total + schema[key], 0);
  return (
    <Panel title={t.parts.title} description={t.parts.hint}>
      <PartsBar
        table={sum("tableBytes")}
        index={sum("indexBytes")}
        toast={sum("toastBytes")}
      />
    </Panel>
  );
}

// ---------------------------------------------------------------- crecimiento

function GrowthPanel({ report }: { report: StorageReport }) {
  const { growth } = report;
  const points = report.history
    .filter((row): row is { date: string; bytes: number } => row.bytes !== null)
    .slice(-60);
  const perDay =
    growth.bytesPerDay === null
      ? ""
      : formatBytes(Math.abs(growth.bytesPerDay));

  let summary: string;
  switch (growth.trend) {
    case "growing":
      summary = t.growth.growing(perDay);
      break;
    case "shrinking":
      summary = t.growth.shrinking(perDay);
      break;
    case "stable":
      summary = t.growth.stable;
      break;
    default:
      summary = t.growth.insufficient;
  }

  return (
    <Panel title={t.growth.title}>
      <div className="flex flex-col gap-4">
        <p className="text-fg">{summary}</p>
        {growth.trend === "growing" ? (
          growth.projectedFullOn !== null && growth.daysToLimit !== null ? (
            <Alert
              variant={growth.daysToLimit <= 90 ? "warning" : "info"}
              message={t.growth.projection(
                formatDay(growth.projectedFullOn),
                growth.daysToLimit,
              )}
            />
          ) : (
            <p className="text-sm text-muted">{t.growth.noRisk}</p>
          )
        ) : null}
        {points.length >= 2 ? <GrowthChart points={points} /> : null}
        {growth.trend !== "insufficient" ? (
          <p className="text-xs text-muted">
            {t.growth.basis(growth.windowDays)}
          </p>
        ) : null}
      </div>
    </Panel>
  );
}
