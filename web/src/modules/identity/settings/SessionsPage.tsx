import { useState } from "react";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { Badge, Button, ConfirmDialog } from "@/core/ui";
import {
  useRevokeSession,
  useRevokeUserSessions,
  useSecuritySessions,
} from "../api/securityApi";
import type { SecuritySession } from "../api/securitySchemas";
import { describeError } from "../errors";
import { identityPermissions } from "../paths";
import { inputClass } from "../styles";
import { Pager } from "./Pager";
import { PanelQuery, SecurityShell, useDebouncedField } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { formatDateTime } from "./format";
import { panel } from "./styles";
import { DEFAULT_PAGE_SIZE, useUrlFilters } from "./urlFilters";

const t = securityStrings.security.sessions;
const common = securityStrings.common;
const defaults: Record<"q", string> = { q: "" };

type Pending =
  | { kind: "one"; session: SecuritySession }
  | { kind: "all"; session: SecuritySession };

function SessionRow({
  session,
  canManage,
  onClose,
  onCloseAll,
}: {
  session: SecuritySession;
  canManage: boolean;
  onClose: () => void;
  onCloseAll: () => void;
}) {
  const hintId = `session-hint-${session.id}`;
  return (
    <li className="flex flex-col gap-3 p-4 sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-2 font-semibold text-fg">
            <span className="break-words">{session.displayName}</span>
            {session.isCurrent ? (
              <Badge variant="accent">{t.current}</Badge>
            ) : null}
          </p>
          <p className="text-sm break-all text-muted">{session.email}</p>
        </div>
        <p className="text-sm text-muted">
          {session.roles.length > 0 ? session.roles.join(", ") : t.rolesNone}
        </p>
      </div>
      <div className="grid gap-x-6 gap-y-1 text-sm text-fg-secondary sm:grid-cols-3">
        <p>{t.lastSeen(formatDateTime(session.lastSeenAt))}</p>
        <p>{t.expires(formatDateTime(session.expiresAt))}</p>
        {session.ip ? <p>{t.ip(session.ip)}</p> : null}
      </div>
      {canManage ? (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            variant="quietDanger"
            onClick={onClose}
            disabled={session.isCurrent}
            aria-label={t.closeOneFor(session.displayName)}
            aria-describedby={session.isCurrent ? hintId : undefined}
          >
            {t.closeOne}
          </Button>
          {session.personSessions > 1 ? (
            <Button
              variant="quietDanger"
              onClick={onCloseAll}
              aria-label={t.closeAllFor(session.displayName)}
            >
              {t.closeAll(session.personSessions)}
            </Button>
          ) : null}
          {session.isCurrent ? (
            <p id={hintId} className="text-sm text-muted">
              {t.currentHint}
            </p>
          ) : null}
        </div>
      ) : null}
    </li>
  );
}

/** `/configuracion/seguridad/sesiones`: sesiones activas con cierre por sesión o de todas las de una persona. */
export function Component() {
  const { hasPermission, user } = useAuth();
  const notify = useNotify();
  const canManage = hasPermission(identityPermissions.securityManage);
  const { values, page, update } = useUrlFilters(defaults);
  const [text, setText] = useDebouncedField(values.q, (q) => update({ q }));
  const [pending, setPending] = useState<Pending | null>(null);
  const sessions = useSecuritySessions({
    page,
    pageSize: DEFAULT_PAGE_SIZE,
    search: values.q,
  });
  const revokeOne = useRevokeSession();
  const revokeAll = useRevokeUserSessions();
  const busy = revokeOne.isPending || revokeAll.isPending;

  const confirm = async () => {
    if (!pending) return;
    try {
      if (pending.kind === "one") {
        await revokeOne.mutateAsync(pending.session.id);
        notify(t.closedOne, "success");
      } else {
        const result = await revokeAll.mutateAsync(pending.session.userId);
        notify(
          t.closedAll(result.sessionsClosed, result.agentConnectionsRevoked),
          "success",
        );
      }
    } catch (error) {
      notify(describeError(error, common.actionError).message, "error");
    } finally {
      setPending(null);
    }
  };

  const target = pending?.session;
  const isSelf = target?.userId === user?.id;

  return (
    <SecurityShell title={t.title} description={t.description}>
      <form
        role="search"
        onSubmit={(event) => event.preventDefault()}
        className="max-w-xl"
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
      </form>

      <PanelQuery
        isPending={sessions.isPending}
        error={sessions.error}
        onRetry={() => void sessions.refetch()}
      >
        {sessions.data ? (
          <section className={`${panel} overflow-hidden`} aria-label={t.title}>
            {sessions.data.items.length === 0 ? (
              <p role="status" className="p-6 text-sm text-muted">
                {t.empty}
              </p>
            ) : (
              <>
                <ul className="divide-y divide-line">
                  {sessions.data.items.map((session) => (
                    <SessionRow
                      key={session.id}
                      session={session}
                      canManage={canManage}
                      onClose={() => setPending({ kind: "one", session })}
                      onCloseAll={() => setPending({ kind: "all", session })}
                    />
                  ))}
                </ul>
                <Pager
                  page={sessions.data.page}
                  pageSize={sessions.data.pageSize}
                  totalCount={sessions.data.totalCount}
                />
              </>
            )}
          </section>
        ) : null}
      </PanelQuery>

      {pending && target ? (
        <ConfirmDialog
          title={pending.kind === "one" ? t.confirmOneTitle : t.confirmAllTitle}
          message={
            pending.kind === "one"
              ? t.confirmOne(target.displayName)
              : `${t.confirmAll(target.displayName, target.personSessions)}${isSelf ? ` ${t.confirmAllSelf}` : ""}`
          }
          confirmLabel={
            pending.kind === "one" ? t.confirmOneButton : t.confirmAllButton
          }
          cancelLabel={common.cancel}
          pendingLabel={common.working}
          pending={busy}
          onConfirm={() => void confirm()}
          onClose={() => setPending(null)}
        />
      ) : null}
    </SecurityShell>
  );
}
