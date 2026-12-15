import { CircleCheck, CircleX } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Badge,
  Button,
  PageHeader,
  Panel,
  SelectField,
} from "@/core/ui";
import {
  useBackupHistory,
  useBackupStatus,
  useRequestBackup,
  useUpdateBackupSettings,
  type BackupRun,
  type BackupStatus,
} from "../api/operations";
import { describeError, type ShownError } from "../errors";
import { identityPermissions } from "../paths";
import { Pager } from "./Pager";
import { QueryState } from "./QueryState";
import {
  ageLabel,
  formatBytes,
  formatCostaRica,
  formatDuration,
  hourLabel,
  nextScheduledCycle,
} from "./operationsFormat";
import { operationsStrings } from "./operationsStrings";
import { useUrlFilters } from "./urlFilters";

const t = operationsStrings.backups;
const common = operationsStrings.common;
const noFilters = {};

/** `/configuracion/respaldos`: estado, frecuencia, pedido inmediato e historial de los respaldos cifrados de la base. */
export function Component() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission(identityPermissions.backupsManage);
  const status = useBackupStatus();
  const { page } = useUrlFilters(noFilters);
  const history = useBackupHistory(page);

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title={t.title} description={t.subtitle} />
      <QueryState
        isPending={status.isPending}
        error={status.error}
        onRetry={() => void status.refetch()}
      >
        {status.data ? (
          <>
            <StatusPanel status={status.data} />
            <SettingsPanel
              key={status.data.settings.updatedAt ?? "default"}
              status={status.data}
              canManage={canManage}
            />
            <RequestPanel status={status.data} canManage={canManage} />
          </>
        ) : null}
      </QueryState>

      <Panel title={t.history.title}>
        <QueryState
          isPending={history.isPending}
          error={history.error}
          onRetry={() => void history.refetch()}
        >
          {history.data && history.data.items.length === 0 ? (
            <p role="status" className="text-sm text-muted">
              {t.history.empty}
            </p>
          ) : history.data ? (
            <>
              <ul aria-label={t.history.listLabel} className="flex flex-col">
                {history.data.items.map((run) => (
                  <HistoryRow key={run.id} run={run} />
                ))}
              </ul>
              <Pager
                page={history.data.page}
                pageSize={history.data.pageSize}
                totalCount={history.data.totalCount}
              />
            </>
          ) : null}
        </QueryState>
      </Panel>
    </div>
  );
}

// ---------------------------------------------------------------- estado

function healthAlert(status: BackupStatus) {
  const now = new Date(status.now);
  const age = status.lastSuccess
    ? ageLabel(status.lastSuccess.finishedAt, now)
    : "";
  const h = t.health;
  switch (status.health) {
    case "ok":
      return { variant: "success" as const, label: h.ok, text: h.okText(age) };
    case "stale":
      return {
        variant: "warning" as const,
        label: h.stale,
        text: h.staleText(age, status.staleAfterHours ?? 48),
      };
    case "failing":
      return {
        variant: "error" as const,
        label: h.failing,
        text: h.failingText(age || common.none),
      };
    case "disabled":
      return {
        variant: "info" as const,
        label: h.disabled,
        text: h.disabledText,
      };
    default:
      return { variant: "warning" as const, label: h.never, text: h.neverText };
  }
}

function StatusPanel({ status }: { status: BackupStatus }) {
  const alert = healthAlert(status);
  const now = new Date(status.now);
  const frequency =
    t.form.frequencies[status.settings.frequency] ?? status.settings.frequency;
  const next = status.requestPendingSince
    ? t.status.nextRequested
    : status.nextRunAt
      ? t.status.nextEstimate(formatCostaRica(status.nextRunAt))
      : t.status.nextNone;

  return (
    <Panel title={t.status.title}>
      <div className="flex flex-col gap-4">
        <Alert
          variant={alert.variant}
          message={
            <>
              <strong>{alert.label}.</strong> {alert.text}
            </>
          }
        />
        <dl className="grid gap-4 sm:grid-cols-2">
          <Item label={t.status.lastSuccess}>
            {status.lastSuccess ? (
              <>
                <span className="block">
                  {formatCostaRica(status.lastSuccess.finishedAt)}
                </span>
                <span className="block text-sm text-muted">
                  {t.status.lastSuccessDetail(
                    ageLabel(status.lastSuccess.finishedAt, now),
                    status.lastSuccess.sizeBytes === null
                      ? common.notAvailable
                      : formatBytes(status.lastSuccess.sizeBytes),
                    formatDuration(status.lastSuccess.durationMs),
                  )}
                </span>
              </>
            ) : (
              <span className="text-sm text-muted">{t.status.noSuccess}</span>
            )}
          </Item>
          <Item label={t.status.next}>
            <span className="block">{next}</span>
            {status.nextRunAt || status.requestPendingSince ? (
              <span className="block text-sm text-muted">
                {t.status.nextNote}
              </span>
            ) : null}
          </Item>
          <Item label={t.status.frequency}>{frequency}</Item>
          <Item label={t.status.retention}>
            {t.status.retentionValue(status.settings.retentionDays)}
          </Item>
          {status.lastRun && status.lastRun.status !== "success" ? (
            <Item label={t.status.lastRun}>
              <span className="block">
                {formatCostaRica(status.lastRun.finishedAt)}
              </span>
              <span className="block text-sm text-muted">
                {t.history.stages[status.lastRun.errorCode ?? "unknown"] ??
                  t.history.stages.unknown}
              </span>
            </Item>
          ) : null}
        </dl>
      </div>
    </Panel>
  );
}

function Item({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs font-semibold tracking-wide text-muted uppercase">
        {label}
      </dt>
      <dd className="mt-1 text-fg">{children}</dd>
    </div>
  );
}

// ---------------------------------------------------------------- frecuencia

function SettingsPanel({
  status,
  canManage,
}: {
  status: BackupStatus;
  canManage: boolean;
}) {
  const notify = useNotify();
  const update = useUpdateBackupSettings();
  const saved = status.settings;
  const [frequency, setFrequency] = useState(saved.frequency);
  const [hour, setHour] = useState(saved.preferredHourUtc);
  const [retention, setRetention] = useState(saved.retentionDays);
  const [error, setError] = useState<ShownError | null>(null);

  const dirty =
    frequency !== saved.frequency ||
    hour !== saved.preferredHourUtc ||
    retention !== saved.retentionDays;
  const disabledFrequency = frequency === "disabled";
  const cycle = nextScheduledCycle(
    new Date(status.now),
    frequency,
    hour,
    status.options.gateMinuteUtc,
    status.options.gateHoursUtc,
  );

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    try {
      await update.mutateAsync({
        frequency,
        preferredHourUtc: hour,
        retentionDays: retention,
      });
      notify(t.form.saved, "success");
    } catch (failure) {
      setError(describeError(failure, common.saveError));
    }
  };

  return (
    <Panel title={t.form.title}>
      <form
        onSubmit={(event) => void submit(event)}
        className="flex flex-col gap-4"
      >
        {!canManage ? <Alert variant="info" message={t.readOnly} /> : null}
        <div className="grid gap-4 sm:grid-cols-3">
          <SelectField
            label={t.form.frequency}
            hint={t.form.frequencyHint}
            value={frequency}
            disabled={!canManage}
            onChange={(event) => setFrequency(event.target.value)}
            options={status.options.frequencies.map((option) => ({
              value: option.value,
              label: t.form.frequencies[option.value] ?? option.value,
            }))}
          />
          <SelectField
            label={t.form.hour}
            hint={t.form.hourHint}
            value={String(hour)}
            disabled={!canManage || disabledFrequency}
            onChange={(event) => setHour(Number(event.target.value))}
            options={Array.from({ length: 24 }, (_, value) => ({
              value: String(value),
              label: hourLabel(value),
            }))}
          />
          <SelectField
            label={t.form.retention}
            hint={t.form.retentionHint}
            value={String(retention)}
            disabled={!canManage}
            onChange={(event) => setRetention(Number(event.target.value))}
            options={status.options.retentionDays.map((days) => ({
              value: String(days),
              label: t.form.retentions(days),
            }))}
          />
        </div>
        <p role="status" className="text-sm text-fg">
          {cycle
            ? t.form.preview(formatCostaRica(cycle.toISOString()))
            : t.form.previewNone}
        </p>
        <p className="text-sm text-muted">{t.form.effect}</p>
        {error ? (
          <Alert
            variant="error"
            message={error.message}
            supportCode={error.traceId}
          />
        ) : null}
        {canManage ? (
          <div className="flex flex-wrap items-center gap-3">
            <Button
              type="submit"
              disabled={!dirty}
              loading={update.isPending}
              loadingLabel={t.form.saving}
            >
              {t.form.save}
            </Button>
            {!dirty ? (
              <span className="text-sm text-muted">{t.form.unchanged}</span>
            ) : null}
          </div>
        ) : null}
      </form>
    </Panel>
  );
}

// ---------------------------------------------------------------- pedido inmediato

function RequestPanel({
  status,
  canManage,
}: {
  status: BackupStatus;
  canManage: boolean;
}) {
  const notify = useNotify();
  const request = useRequestBackup();
  const [error, setError] = useState<ShownError | null>(null);
  const pending = status.requestPendingSince;

  const ask = async () => {
    setError(null);
    try {
      await request.mutateAsync();
      notify(t.request.done, "success");
    } catch (failure) {
      setError(describeError(failure, common.saveError));
    }
  };

  return (
    <Panel title={t.request.title}>
      <div className="flex flex-col gap-4">
        <p className="text-sm text-muted">{t.request.body}</p>
        {pending ? (
          <Alert
            variant="info"
            message={t.request.pending(formatCostaRica(pending))}
          />
        ) : null}
        {error ? (
          <Alert
            variant="error"
            message={error.message}
            supportCode={error.traceId}
          />
        ) : null}
        {canManage ? (
          <div>
            <Button
              variant="secondary"
              disabled={pending !== null}
              loading={request.isPending}
              loadingLabel={t.request.requesting}
              onClick={() => void ask()}
            >
              {t.request.button}
            </Button>
          </div>
        ) : null}
      </div>
    </Panel>
  );
}

// ---------------------------------------------------------------- historial

function HistoryRow({ run }: { run: BackupRun }) {
  const ok = run.status === "success";
  const label = t.history.labels[run.label] ?? t.history.labels.otro;
  const details = [
    label,
    run.sizeBytes === null
      ? null
      : `${t.history.size}: ${formatBytes(run.sizeBytes)}`,
    `${t.history.duration}: ${formatDuration(run.durationMs)}`,
  ].filter(Boolean);

  return (
    <li className="flex flex-col gap-1 border-t border-line py-3 first:border-t-0">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium text-fg">
          {formatCostaRica(run.finishedAt)}
        </span>
        <Badge variant={ok ? "success" : "danger"}>
          {ok ? (
            <CircleCheck aria-hidden="true" className="size-3.5" />
          ) : (
            <CircleX aria-hidden="true" className="size-3.5" />
          )}
          {ok ? t.history.success : t.history.failed}
        </Badge>
      </div>
      <p className="text-sm text-muted">{details.join(" · ")}</p>
      {!ok ? (
        <p className="text-sm text-fg">
          {t.history.stages[run.errorCode ?? "unknown"] ??
            t.history.stages.unknown}
        </p>
      ) : null}
    </li>
  );
}
