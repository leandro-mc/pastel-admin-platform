import { Activity, ShieldOff } from "lucide-react";
import { useState } from "react";
import { Badge, Button, Panel, StateView } from "@/core/ui";
import { useGrantActivity } from "./api";
import { Fact, formatDate, formatDateTime, ScopeBadges } from "./components";
import type { Grant } from "./schemas";
import { agentStrings } from "./strings";

const t = agentStrings.manage;

const statusVariant = {
  active: "success",
  revoked: "neutral",
  expired: "neutral",
} as const;

function ActivityList({ grantId }: { grantId: string }) {
  const activity = useGrantActivity(grantId, true);
  if (activity.isPending) {
    return (
      <StateView status="loading" title="Cargando…" className="min-h-24" />
    );
  }
  if (activity.isError) {
    return (
      <StateView
        status="error"
        title={t.activityError}
        action={
          <Button variant="secondary" onClick={() => void activity.refetch()}>
            {t.retry}
          </Button>
        }
        className="min-h-24"
      />
    );
  }
  if (activity.data.length === 0) {
    return <p className="text-sm text-muted">{t.activityEmpty}</p>;
  }
  return (
    <div className="flex flex-col gap-2">
      <p className="text-sm text-muted">{t.activityHelp}</p>
      <ul className="divide-y divide-line text-sm">
        {activity.data.map((row, index) => (
          <li
            key={`${row.at}-${index}`}
            className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1 py-2"
          >
            <span className="font-mono text-xs break-all text-fg">
              {row.tool}
            </span>
            <Badge
              variant={
                row.outcome === "ok"
                  ? "success"
                  : row.outcome === "denied"
                    ? "warning"
                    : "danger"
              }
            >
              {agentStrings.outcome[row.outcome] ?? row.outcome}
            </Badge>
            <span className="w-full text-xs text-muted">
              {formatDateTime(row.at)} ·{" "}
              {agentStrings.scopeLabel[
                row.scope as keyof typeof agentStrings.scopeLabel
              ] ?? row.scope}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Un agente conectado: quién es, qué puede hacer, cuándo lo usó y sus acciones (cambiar permisos, ver actividad, revocar). */
export function GrantCard({
  grant,
  appName,
  onEdit,
  onRevoke,
}: {
  grant: Grant;
  appName: string;
  onEdit: (grant: Grant) => void;
  onRevoke: (grant: Grant) => void;
}) {
  const [showActivity, setShowActivity] = useState(false);
  const active = grant.status === "active";
  return (
    <Panel
      headingLevel="h3"
      title={
        <span className="flex flex-wrap items-center gap-2">
          <span className="break-words">{grant.clientName}</span>
          <Badge variant={statusVariant[grant.status]} showDot>
            {agentStrings.status[grant.status]}
          </Badge>
        </span>
      }
      description={`${appName} · ${t.via(grant.redirectHost)}`}
    >
      <dl className="grid gap-3 sm:grid-cols-3">
        <Fact label={t.permissions}>
          <ScopeBadges scopes={grant.scopes} />
        </Fact>
        <Fact label={t.lastUsed}>
          {grant.lastUsedAt ? formatDateTime(grant.lastUsedAt) : t.never}
        </Fact>
        <Fact label={active ? t.expires : t.revokedOn}>
          {active
            ? formatDate(grant.expiresAt)
            : `${grant.revokedAt ? formatDate(grant.revokedAt) : formatDate(grant.expiresAt)}${grant.revokedReason ? ` · ${agentStrings.reasons[grant.revokedReason] ?? ""}` : ""}`}
        </Fact>
      </dl>
      <div className="mt-4 flex flex-wrap gap-2">
        <Button
          variant="secondary"
          onClick={() => setShowActivity((v) => !v)}
          aria-expanded={showActivity}
        >
          <Activity aria-hidden="true" size={16} />
          {showActivity ? t.hideActivity : t.activity}
        </Button>
        {active ? (
          <>
            <Button variant="secondary" onClick={() => onEdit(grant)}>
              {t.edit}
            </Button>
            <Button variant="quietDanger" onClick={() => onRevoke(grant)}>
              <ShieldOff aria-hidden="true" size={16} />
              {t.revoke}
            </Button>
          </>
        ) : null}
      </div>
      {showActivity ? (
        <div className="mt-4 border-t border-line pt-4">
          <ActivityList grantId={grant.id} />
        </div>
      ) : null}
    </Panel>
  );
}
