import {
  ArrowRight,
  Plug,
  KeyRound,
  MonitorSmartphone,
  ServerCog,
  ShieldAlert,
  ShieldCheck,
  UsersRound,
  Activity,
  ScrollText,
  type LucideIcon,
} from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { Alert, Badge, Button, PageHeader, type BadgeVariant } from "@/core/ui";
import { focusClass } from "@/core/ui/styles";
import { useOverview } from "../api/securityApi";
import type { Overview } from "../api/securitySchemas";
import { identityPermissions, settingsPaths } from "../paths";
import { PanelQuery, SeverityBadge } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { auditLabel } from "./auditLabels";
import { formatDateTime } from "./format";
import { panel } from "./styles";

const t = securityStrings.overview;
const n = securityStrings.common.count;

function Card({
  id,
  title,
  icon: Icon,
  link,
  className = "",
  children,
}: {
  id: string;
  title: string;
  icon: LucideIcon;
  link?: { to: string; label: string } | null;
  className?: string;
  children: ReactNode;
}) {
  return (
    <section
      aria-labelledby={id}
      className={`${panel} flex min-w-0 flex-col gap-3 p-5 ${className}`.trim()}
    >
      <h2
        id={id}
        className="flex items-center gap-2 text-base font-semibold text-fg"
      >
        <Icon
          aria-hidden="true"
          size={18}
          className="shrink-0 text-accent-strong"
        />
        {title}
      </h2>
      <div className="flex flex-1 flex-col gap-3">{children}</div>
      {link ? (
        <Link
          to={link.to}
          className={`-mx-2 inline-flex min-h-11 w-fit items-center gap-1.5 rounded-lg px-2 text-sm font-medium text-accent-strong underline-offset-4 hover:underline ${focusClass}`}
        >
          {link.label}
          <ArrowRight aria-hidden="true" size={15} />
        </Link>
      ) : null}
    </section>
  );
}

function Big({ value, label }: { value: string; label?: string }) {
  return (
    <p className="flex flex-wrap items-baseline gap-x-2 text-fg">
      <span className="text-3xl font-semibold tracking-tight tabular-nums">
        {value}
      </span>
      {label ? <span className="text-sm text-muted">{label}</span> : null}
    </p>
  );
}

function Rows({ rows }: { rows: { label: string; value: ReactNode }[] }) {
  return (
    <dl className="flex flex-col gap-1.5">
      {rows.map((row) => (
        <div
          key={row.label}
          className="flex items-baseline justify-between gap-3 text-sm"
        >
          <dt className="text-muted">{row.label}</dt>
          <dd className="text-right font-medium text-fg tabular-nums">
            {row.value}
          </dd>
        </div>
      ))}
    </dl>
  );
}

/** Barras de los últimos días. Son decorativas para lectores de pantalla: el mismo dato va en un texto equivalente. */
function DayBars({ days }: { days: { from: string; count: number }[] }) {
  const max = Math.max(1, ...days.map((day) => day.count));
  const weekday = new Intl.DateTimeFormat("es-CR", { weekday: "short" });
  const labelOf = (from: string) =>
    weekday.format(new Date(from)).replace(".", "");
  return (
    <div>
      <div aria-hidden="true" className="flex h-14 items-end gap-1.5">
        {days.map((day) => (
          <div key={day.from} className="flex h-full flex-1 items-end">
            <div
              className="w-full rounded-t-sm bg-warning"
              style={{
                height: `${day.count === 0 ? 3 : Math.max(10, Math.round((day.count / max) * 100))}%`,
              }}
            />
          </div>
        ))}
      </div>
      <div aria-hidden="true" className="mt-1 flex gap-1.5 text-xs text-muted">
        {days.map((day) => (
          <span key={day.from} className="flex-1 text-center">
            {labelOf(day.from)}
          </span>
        ))}
      </div>
      <p className="sr-only">
        {t.failed.chartText(
          days.map((day) => `${labelOf(day.from)} ${day.count}`).join(", "),
        )}
      </p>
    </div>
  );
}

const moduleVariant: Record<
  Overview["health"]["modules"][number]["status"],
  BadgeVariant
> = {
  ok: "success",
  pending: "warning",
  unavailable: "danger",
  unknown: "neutral",
};

function Cards({ data }: { data: Overview }) {
  const { hasPermission } = useAuth();
  const auditRead = hasPermission(identityPermissions.auditRead);
  const { people, security, agents, posture, events, health } = data;
  const limited = !people && !security && !agents && !posture && !events;
  const attention = posture
    ? posture.critical + posture.high + posture.medium + posture.low
    : 0;

  return (
    <>
      {limited ? <Alert variant="info" message={t.limited} /> : null}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {people ? (
          <Card
            id="ov-people"
            title={t.people.title}
            icon={UsersRound}
            link={{ to: settingsPaths.users, label: t.people.link }}
          >
            <Big
              value={n(people.total)}
              label={t.people.detail(people.active, people.blocked)}
            />
            <Rows
              rows={[
                {
                  label: t.people.withoutRoles,
                  value:
                    people.withoutRoles > 0 ? (
                      <Badge variant="warning">{n(people.withoutRoles)}</Badge>
                    ) : (
                      n(people.withoutRoles)
                    ),
                },
                { label: t.people.lockedNow, value: n(people.lockedNow) },
                {
                  label: t.people.mustChange,
                  value: n(people.mustChangePassword),
                },
                { label: t.people.withGoogle, value: n(people.withGoogle) },
              ]}
            />
            <p className="text-sm text-muted">
              {t.people.created(people.newLast7Days, people.newLast30Days)}
            </p>
          </Card>
        ) : null}

        {people ? (
          <Card
            id="ov-privileged"
            title={t.privileged.title}
            icon={KeyRound}
            link={
              hasPermission(identityPermissions.securityRead)
                ? {
                    to: settingsPaths.securityAccounts,
                    label: t.privileged.link,
                  }
                : null
            }
          >
            <Big
              value={n(
                people.owners + people.administrators + people.otherPrivileged,
              )}
            />
            <Rows
              rows={[
                { label: t.privileged.owners, value: n(people.owners) },
                {
                  label: t.privileged.administrators,
                  value: n(people.administrators),
                },
                {
                  label: t.privileged.others,
                  value: n(people.otherPrivileged),
                },
              ]}
            />
            <p className="text-sm text-muted">{t.privileged.hint}</p>
          </Card>
        ) : null}

        {security ? (
          <Card
            id="ov-sessions"
            title={t.sessions.title}
            icon={MonitorSmartphone}
            link={{
              to: settingsPaths.securitySessions,
              label: t.sessions.link,
            }}
          >
            <Big
              value={n(security.activeSessions)}
              label={t.sessions.people(security.peopleWithSessions)}
            />
            <p className="text-sm text-muted">{t.sessions.hint}</p>
          </Card>
        ) : null}

        {security ? (
          <Card
            id="ov-failed"
            title={t.failed.title}
            icon={ShieldAlert}
            link={
              auditRead
                ? {
                    to: `${settingsPaths.audit}?action=auth.login.failed`,
                    label: t.failed.link,
                  }
                : null
            }
          >
            <Rows
              rows={[
                { label: t.failed.last24h, value: n(security.failedLogins24h) },
                { label: t.failed.last7d, value: n(security.failedLogins7d) },
              ]}
            />
            <DayBars days={security.failedLoginsByDay} />
            <Rows
              rows={[
                { label: t.failed.locked, value: n(security.lockedAccounts) },
                { label: t.failed.reuse, value: n(security.refreshReuse7d) },
                {
                  label: t.failed.denied,
                  value: n(security.privilegeDenied7d),
                },
              ]}
            />
          </Card>
        ) : null}

        {agents ? (
          <Card
            id="ov-agents"
            title={t.agents.title}
            icon={Plug}
            link={{ to: settingsPaths.securityAgents, label: t.agents.link }}
          >
            <Big
              value={n(agents.activeClients)}
              label={t.agents.clients(agents.activeClients)}
            />
            <Rows
              rows={[
                {
                  label: securityStrings.security.agents.statusActive,
                  value: t.agents.grants(agents.activeGrants),
                },
                {
                  label: t.agents.lastUse,
                  value: agents.lastUsedAt
                    ? formatDateTime(agents.lastUsedAt)
                    : securityStrings.common.never,
                },
              ]}
            />
            <p className="text-sm text-muted">
              {t.agents.calls(agents.calls7d, agents.failed7d)}
            </p>
          </Card>
        ) : null}

        {posture ? (
          <Card
            id="ov-posture"
            title={t.posture.title}
            icon={ShieldCheck}
            link={{ to: settingsPaths.security, label: t.posture.link }}
          >
            {attention === 0 ? (
              <Big value="0" label={t.posture.clean} />
            ) : (
              <>
                <Big
                  value={n(attention)}
                  label={t.posture.attention(attention)}
                />
                <ul className="flex flex-wrap gap-2">
                  {(
                    [
                      ["critical", posture.critical],
                      ["high", posture.high],
                      ["medium", posture.medium],
                      ["low", posture.low],
                    ] as const
                  )
                    .filter(([, count]) => count > 0)
                    .map(([severity, count]) => (
                      <li key={severity} className="flex items-center gap-1.5">
                        <SeverityBadge severity={severity} />
                        <span className="text-sm font-medium text-fg tabular-nums">
                          {n(count)}
                        </span>
                      </li>
                    ))}
                </ul>
              </>
            )}
            <p className="text-sm text-muted">{t.posture.passed(posture.ok)}</p>
          </Card>
        ) : null}

        {events ? (
          <Card
            id="ov-events"
            title={t.events.title}
            icon={ScrollText}
            className="sm:col-span-2"
            link={
              auditRead
                ? { to: settingsPaths.audit, label: t.events.link }
                : null
            }
          >
            {events.length === 0 ? (
              <p role="status" className="text-sm text-muted">
                {t.events.empty}
              </p>
            ) : (
              <ul className="divide-y divide-line">
                {events.map((event) => (
                  <li
                    key={event.id}
                    className="flex flex-wrap items-center gap-x-3 gap-y-1 py-2.5 first:pt-0 last:pb-0"
                  >
                    <SeverityBadge severity={event.severity} />
                    <span className="min-w-0 flex-1 text-sm font-medium break-words text-fg">
                      {auditLabel(event.action)}
                      <span className="block text-xs font-normal break-all text-muted">
                        {event.actorEmail ?? t.events.system}
                        {event.target ? ` · ${event.target}` : ""}
                      </span>
                    </span>
                    <time
                      dateTime={event.at}
                      className="text-xs text-muted tabular-nums"
                    >
                      {formatDateTime(event.at)}
                    </time>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        ) : null}

        <Card
          id="ov-health"
          title={t.health.title}
          icon={ServerCog}
          className="sm:col-span-2 xl:col-span-1"
        >
          <p>
            <Badge
              variant={health.status === "ok" ? "success" : "warning"}
              showDot
            >
              {health.status === "ok" ? t.health.ok : t.health.degraded}
            </Badge>
          </p>
          <Rows
            rows={[
              { label: t.health.version, value: health.version },
              {
                label: t.health.revision,
                value: health.revision ?? (
                  <span className="font-normal text-muted">
                    {t.health.revisionUnknown}
                  </span>
                ),
              },
              { label: t.health.environment, value: health.environment },
              {
                label: t.health.startedAt,
                value: formatDateTime(health.startedAt),
              },
              { label: t.health.runtime, value: health.runtime },
            ]}
          />
          <div>
            <h3 className="mb-1.5 flex items-center gap-2 text-sm font-semibold text-fg">
              <Activity aria-hidden="true" size={15} className="text-muted" />
              {t.health.modules}
            </h3>
            <ul className="divide-y divide-line">
              {health.modules.map((module) => (
                <li
                  key={module.code}
                  className="flex flex-wrap items-center justify-between gap-2 py-2"
                >
                  <span className="min-w-0 text-sm text-fg">
                    {module.name}
                    <span className="block text-xs text-muted">
                      {!module.enabled
                        ? t.health.disabled
                        : module.appliedMigrations === null
                          ? securityStrings.common.none
                          : `${t.health.applied(module.appliedMigrations)}${
                              module.pendingMigrations
                                ? ` · ${t.health.pending(module.pendingMigrations)}`
                                : ""
                            }`}
                    </span>
                  </span>
                  <Badge variant={moduleVariant[module.status]}>
                    {t.health.status[module.status]}
                  </Badge>
                </li>
              ))}
            </ul>
          </div>
        </Card>
      </div>
    </>
  );
}

/** Panel de Workspace: estado real de personas, seguridad, agentes y sistema; cada tarjeta enlaza a donde se actúa. */
export function OverviewPanel() {
  const overview = useOverview();
  return (
    <div
      data-module="identity"
      className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-4 py-6 sm:px-6 sm:py-8"
    >
      <PageHeader
        title={t.title}
        description={t.description}
        actions={
          <>
            {overview.data ? (
              <p role="status" className="text-sm text-muted">
                {securityStrings.common.updatedAt(
                  formatDateTime(overview.data.generatedAt),
                )}
              </p>
            ) : null}
            <Button
              variant="secondary"
              onClick={() => void overview.refetch()}
              loading={overview.isFetching}
              loadingLabel={securityStrings.common.refresh}
            >
              {securityStrings.common.refresh}
            </Button>
          </>
        }
      />
      <PanelQuery
        isPending={overview.isPending}
        error={overview.error}
        onRetry={() => void overview.refetch()}
      >
        {overview.data ? <Cards data={overview.data} /> : null}
      </PanelQuery>
    </div>
  );
}
