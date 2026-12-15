import { useState } from "react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { Badge, Button, ConfirmDialog } from "@/core/ui";
import { linkButton } from "@/core/ui/styles";
import { useBlockUser, useUnblockUser } from "../api/mutations";
import {
  useInvalidateSecurity,
  useRequirePasswordChange,
  useRevokeUserSessions,
  useSecurityAccounts,
  type AccountKind,
} from "../api/securityApi";
import type { SecurityAccount } from "../api/securitySchemas";
import { describeError } from "../errors";
import { identityPermissions, settingsPaths } from "../paths";
import { Pager } from "./Pager";
import { PanelQuery, SecurityShell } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { formatDateTime } from "./format";
import { panel } from "./styles";
import { DEFAULT_PAGE_SIZE, useUrlFilters } from "./urlFilters";

const t = securityStrings.security.accounts;
const common = securityStrings.common;
const defaults: Record<"kind", string> = { kind: "privileged" };
const kinds: AccountKind[] = ["privileged", "locked", "temporary"];

type Action = "sessions" | "password" | "block" | "unblock";
type Pending = { action: Action; account: SecurityAccount };

/** Un bloqueo por intentos fallidos sigue vigente hasta `lockoutEnd`; ambos casos se resuelven con «Desbloquear». */
function isLocked(account: SecurityAccount, now: number): boolean {
  return (
    !account.isActive ||
    (account.lockoutEnd !== null &&
      new Date(account.lockoutEnd).getTime() > now)
  );
}

function AccountRow({
  account,
  now,
  isSelf,
  canManage,
  canLock,
  canEdit,
  onAction,
}: {
  account: SecurityAccount;
  now: number;
  isSelf: boolean;
  canManage: boolean;
  canLock: boolean;
  canEdit: boolean;
  onAction: (action: Action) => void;
}) {
  const locked = isLocked(account, now);
  const name = account.displayName;
  return (
    <li className="flex flex-col gap-3 p-4 sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="font-semibold break-words text-fg">{name}</p>
          <p className="text-sm break-all text-muted">{account.email}</p>
        </div>
        <ul className="flex flex-wrap gap-2" aria-label={t.kindsLabel}>
          {account.isOwner ? (
            <li>
              <Badge variant="accent">{t.owner}</Badge>
            </li>
          ) : account.isAdministrator ? (
            <li>
              <Badge variant="accent">{t.administrator}</Badge>
            </li>
          ) : null}
          {!account.isActive ? (
            <li>
              <Badge variant="danger">{t.blocked}</Badge>
            </li>
          ) : null}
          {account.isActive && account.lockoutEnd && locked ? (
            <li>
              <Badge variant="warning">
                {t.lockedUntil(formatDateTime(account.lockoutEnd))}
              </Badge>
            </li>
          ) : null}
          {account.mustChangePassword ? (
            <li>
              <Badge variant="warning">{t.mustChange}</Badge>
            </li>
          ) : null}
          {account.inactive ? (
            <li>
              <Badge variant="neutral">{t.inactive}</Badge>
            </li>
          ) : null}
          {!account.hasPassword ? (
            <li>
              <Badge variant="neutral">{t.noPassword}</Badge>
            </li>
          ) : null}
        </ul>
      </div>
      <div className="grid gap-x-6 gap-y-1 text-sm text-fg-secondary sm:grid-cols-2 lg:grid-cols-4">
        <p>
          {account.roles.length > 0 ? account.roles.join(", ") : common.none}
        </p>
        <p>{t.sessions(account.activeSessions)}</p>
        <p>{t.directGrants(account.directGrants)}</p>
        <p>
          {account.lastActivityAt
            ? t.lastActivity(formatDateTime(account.lastActivityAt))
            : t.noActivity}
        </p>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        {canEdit ? (
          <Link
            to={settingsPaths.userAccess(account.id)}
            className={linkButton}
            aria-label={t.editFor(name)}
          >
            {t.edit}
          </Link>
        ) : null}
        {canManage && account.activeSessions > 0 ? (
          <Button
            variant="quietDanger"
            onClick={() => onAction("sessions")}
            aria-label={t.closeSessionsFor(name)}
          >
            {t.closeSessions}
          </Button>
        ) : null}
        {canManage &&
        !isSelf &&
        account.isActive &&
        account.hasPassword &&
        !account.mustChangePassword ? (
          <Button
            variant="quietDanger"
            onClick={() => onAction("password")}
            aria-label={t.requireChangeFor(name)}
          >
            {t.requireChange}
          </Button>
        ) : null}
        {canLock && !isSelf && !locked ? (
          <Button
            variant="quietDanger"
            onClick={() => onAction("block")}
            aria-label={t.blockFor(name)}
          >
            {t.block}
          </Button>
        ) : null}
        {canLock && !isSelf && locked ? (
          <Button
            variant="quietDanger"
            onClick={() => onAction("unblock")}
            aria-label={t.unblockFor(name)}
          >
            {t.unblock}
          </Button>
        ) : null}
      </div>
    </li>
  );
}

function dialogFor(pending: Pending, isSelf: boolean) {
  const name = pending.account.displayName;
  switch (pending.action) {
    case "sessions":
      return {
        title: securityStrings.security.sessions.confirmAllTitle,
        message: `${securityStrings.security.sessions.confirmAll(
          name,
          pending.account.activeSessions,
        )}${isSelf ? ` ${securityStrings.security.sessions.confirmAllSelf}` : ""}`,
        label: securityStrings.security.sessions.confirmAllButton,
      };
    case "password":
      return {
        title: t.requireChangeTitle,
        message: t.requireChangeMessage(name),
        label: t.requireChangeButton,
      };
    case "block":
      return {
        title: t.blockTitle,
        message: t.blockMessage(name),
        label: t.blockButton,
      };
    case "unblock":
      return {
        title: t.unblockTitle,
        message: t.unblockMessage(name),
        label: t.unblockButton,
      };
  }
}

/** `/configuracion/seguridad/cuentas`: cuentas que conviene vigilar, con las acciones de seguridad sobre cada una. */
export function Component() {
  const { hasPermission, user } = useAuth();
  const notify = useNotify();
  const { values, page, update } = useUrlFilters(defaults);
  const kind: AccountKind = kinds.includes(values.kind as AccountKind)
    ? (values.kind as AccountKind)
    : "privileged";
  const accounts = useSecurityAccounts({
    page,
    pageSize: DEFAULT_PAGE_SIZE,
    kind,
  });
  const [pending, setPending] = useState<Pending | null>(null);
  const [running, setRunning] = useState(false);
  const revokeSessions = useRevokeUserSessions();
  const requireChange = useRequirePasswordChange();
  const block = useBlockUser();
  const unblock = useUnblockUser();
  const refresh = useInvalidateSecurity();
  const canManage = hasPermission(identityPermissions.securityManage);
  const canLock = hasPermission(identityPermissions.usersLock);
  const canEdit = hasPermission(identityPermissions.usersUpdate);
  const isOwnerViewer = hasPermission(identityPermissions.ownerPrivilege);
  const now = Date.now();

  const confirm = async () => {
    if (!pending) return;
    const { action, account } = pending;
    setRunning(true);
    try {
      switch (action) {
        case "sessions": {
          const result = await revokeSessions.mutateAsync(account.id);
          notify(
            securityStrings.security.sessions.closedAll(
              result.sessionsClosed,
              result.agentConnectionsRevoked,
            ),
            "success",
          );
          break;
        }
        case "password":
          await requireChange.mutateAsync(account.id);
          notify(t.requireChangeDone, "success");
          break;
        case "block":
          await block.mutateAsync(account.id);
          await refresh();
          notify(t.blockDone, "success");
          break;
        case "unblock":
          await unblock.mutateAsync(account.id);
          await refresh();
          notify(t.unblockDone, "success");
          break;
      }
    } catch (error) {
      notify(describeError(error, common.actionError).message, "error");
    } finally {
      setRunning(false);
      setPending(null);
    }
  };

  const dialog = pending
    ? dialogFor(pending, pending.account.id === user?.id)
    : null;

  return (
    <SecurityShell title={t.title} description={t.description}>
      <div
        role="group"
        aria-label={t.kindsLabel}
        className="flex flex-wrap gap-2"
      >
        {kinds.map((item) => (
          <Button
            key={item}
            variant={item === kind ? "tonal" : "secondary"}
            aria-pressed={item === kind}
            onClick={() => update({ kind: item })}
          >
            {t.kinds[item]}
          </Button>
        ))}
      </div>

      <PanelQuery
        isPending={accounts.isPending}
        error={accounts.error}
        onRetry={() => void accounts.refetch()}
      >
        {accounts.data ? (
          <section
            className={`${panel} overflow-hidden`}
            aria-label={t.kinds[kind]}
          >
            {accounts.data.items.length === 0 ? (
              <p role="status" className="p-6 text-sm text-muted">
                {t.empty[kind]}
              </p>
            ) : (
              <>
                <ul className="divide-y divide-line">
                  {accounts.data.items.map((account) => {
                    const protectedOwner = account.isOwner && !isOwnerViewer;
                    return (
                      <AccountRow
                        key={account.id}
                        account={account}
                        now={now}
                        isSelf={account.id === user?.id}
                        canManage={canManage && !protectedOwner}
                        canLock={canLock && !protectedOwner}
                        canEdit={canEdit}
                        onAction={(action) => setPending({ action, account })}
                      />
                    );
                  })}
                </ul>
                <Pager
                  page={accounts.data.page}
                  pageSize={accounts.data.pageSize}
                  totalCount={accounts.data.totalCount}
                />
              </>
            )}
          </section>
        ) : null}
      </PanelQuery>

      {pending && dialog ? (
        <ConfirmDialog
          title={dialog.title}
          message={dialog.message}
          confirmLabel={dialog.label}
          cancelLabel={common.cancel}
          pendingLabel={common.working}
          pending={running}
          onConfirm={() => void confirm()}
          onClose={() => setPending(null)}
        />
      ) : null}
    </SecurityShell>
  );
}
