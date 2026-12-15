import { useState } from "react";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import {
  Badge,
  Button,
  ConfirmDialog,
  SelectField,
  type BadgeVariant,
} from "@/core/ui";
import { useRevokeAgent, useSecurityAgents } from "../api/securityApi";
import type { AgentStatusFilter } from "../api/securityApi";
import type { SecurityAgent } from "../api/securitySchemas";
import { describeError } from "../errors";
import { identityPermissions } from "../paths";
import { inputClass } from "../styles";
import { Pager } from "./Pager";
import { PanelQuery, SecurityShell, useDebouncedField } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { formatDateTime } from "./format";
import { panel } from "./styles";
import { DEFAULT_PAGE_SIZE, useUrlFilters } from "./urlFilters";

const t = securityStrings.security.agents;
const common = securityStrings.common;
const defaults: Record<"q" | "status", string> = { q: "", status: "active" };
const statusVariant: Record<SecurityAgent["status"], BadgeVariant> = {
  active: "success",
  revoked: "neutral",
  expired: "neutral",
};

/** El alcance de eliminación se destaca: es el que más daño puede hacer si la conexión se usa mal. */
const DELETE_SCOPE = "delete";

function AgentRow({
  agent,
  canManage,
  onRevoke,
}: {
  agent: SecurityAgent;
  canManage: boolean;
  onRevoke: () => void;
}) {
  return (
    <li className="flex flex-col gap-3 p-4 sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-2 font-semibold text-fg">
            <span className="break-words">{agent.clientName}</span>
            <Badge variant={statusVariant[agent.status]}>
              {t.statusLabel[agent.status]}
            </Badge>
          </p>
          <p className="text-sm break-words text-muted">
            {t.by(agent.displayName, agent.email)}
          </p>
        </div>
        <p className="text-sm text-muted">
          {agent.module}
          {agent.host ? ` · ${agent.host}` : ""}
        </p>
      </div>
      {agent.scopes.length > 0 ? (
        <ul className="flex flex-wrap gap-2" aria-label={t.scopes}>
          {agent.scopes.map((scope) => (
            <li key={scope}>
              <Badge variant={scope === DELETE_SCOPE ? "danger" : "neutral"}>
                {t.scopeLabels[scope] ?? scope}
              </Badge>
            </li>
          ))}
        </ul>
      ) : null}
      <div className="grid gap-x-6 gap-y-1 text-sm text-fg-secondary sm:grid-cols-2 lg:grid-cols-4">
        <p>{t.createdAt(formatDateTime(agent.createdAt))}</p>
        <p>
          {agent.lastUsedAt
            ? t.lastUsed(formatDateTime(agent.lastUsedAt))
            : t.neverUsed}
        </p>
        <p>{t.expires(formatDateTime(agent.expiresAt))}</p>
        <p>{t.calls(agent.calls7d, agent.failed7d)}</p>
      </div>
      {canManage && agent.status === "active" ? (
        <div>
          <Button
            variant="quietDanger"
            onClick={onRevoke}
            aria-label={t.revokeFor(agent.clientName, agent.displayName)}
          >
            {t.revoke}
          </Button>
        </div>
      ) : null}
    </li>
  );
}

/** `/configuracion/seguridad/agentes`: conexiones de agentes de IA (MCP) de todas las personas, con revocación. */
export function Component() {
  const { hasPermission } = useAuth();
  const notify = useNotify();
  const canManage = hasPermission(identityPermissions.securityManage);
  const { values, page, update } = useUrlFilters(defaults);
  const [text, setText] = useDebouncedField(values.q, (q) => update({ q }));
  const [pending, setPending] = useState<SecurityAgent | null>(null);
  const status: AgentStatusFilter = values.status === "all" ? "all" : "active";
  const agents = useSecurityAgents({
    page,
    pageSize: DEFAULT_PAGE_SIZE,
    status,
    search: values.q,
  });
  const revoke = useRevokeAgent();

  const confirm = async () => {
    if (!pending) return;
    try {
      await revoke.mutateAsync(pending.id);
      notify(t.revoked, "success");
    } catch (error) {
      notify(describeError(error, common.actionError).message, "error");
    } finally {
      setPending(null);
    }
  };

  return (
    <SecurityShell title={t.title} description={t.description}>
      <form
        role="search"
        onSubmit={(event) => event.preventDefault()}
        className="grid gap-3 sm:grid-cols-[minmax(0,1fr)_14rem]"
      >
        <label className="flex flex-col gap-1.5 text-sm font-medium text-fg">
          {t.search}
          <input
            type="search"
            className={inputClass}
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
        </label>
        <SelectField
          label={t.status}
          value={status}
          onChange={(event) => update({ status: event.target.value })}
          options={[
            { value: "active", label: t.statusActive },
            { value: "all", label: t.statusAll },
          ]}
        />
      </form>

      <PanelQuery
        isPending={agents.isPending}
        error={agents.error}
        onRetry={() => void agents.refetch()}
      >
        {agents.data ? (
          <section className={`${panel} overflow-hidden`} aria-label={t.title}>
            {agents.data.items.length === 0 ? (
              <p role="status" className="p-6 text-sm text-muted">
                {t.empty}
              </p>
            ) : (
              <>
                <ul className="divide-y divide-line">
                  {agents.data.items.map((agent) => (
                    <AgentRow
                      key={agent.id}
                      agent={agent}
                      canManage={canManage}
                      onRevoke={() => setPending(agent)}
                    />
                  ))}
                </ul>
                <Pager
                  page={agents.data.page}
                  pageSize={agents.data.pageSize}
                  totalCount={agents.data.totalCount}
                />
              </>
            )}
          </section>
        ) : null}
      </PanelQuery>

      {pending ? (
        <ConfirmDialog
          title={t.confirmTitle}
          message={t.confirm(pending.clientName, pending.displayName)}
          confirmLabel={t.confirmButton}
          cancelLabel={common.cancel}
          pendingLabel={common.working}
          pending={revoke.isPending}
          onConfirm={() => void confirm()}
          onClose={() => setPending(null)}
        />
      ) : null}
    </SecurityShell>
  );
}
