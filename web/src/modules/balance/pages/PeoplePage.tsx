import { Check, Copy, LogOut, RefreshCw } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { Alert, Button, ConfirmDialog, StateView } from "@/core/ui";
import {
  useLeaveGroup,
  useRegenerateInvitation,
  useRemoveParticipant,
  useSetRole,
} from "../api/mutations";
import { useGroup, useInvitation, useParticipants } from "../api/queries";
import type { Participant } from "../api/schemas";
import { Avatar } from "../components/Avatar";
import { Card } from "../components/Card";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import {
  iconButtonClass,
  roleChipClass,
  textLinkClass,
} from "../components/styles";
import { useCanWrite } from "../components/useCanWrite";
import { useCopy } from "../components/useCopy";
import { messageFor } from "../lib/errors";
import { strings } from "../strings";

const CANNOT_REMOVE = "balance-cannot-remove";

export function Component() {
  const groupId = useGroupId();
  return (
    <GroupFrame groupId={groupId}>
      <Content groupId={groupId} />
    </GroupFrame>
  );
}

function Content({ groupId }: { groupId: string }) {
  const navigate = useNavigate();
  const group = useGroup(groupId);
  const people = useParticipants(groupId);
  const canWrite = useCanWrite(group.data);
  const isAdmin = group.data?.myRole === "admin";
  const setRole = useSetRole(groupId);
  const remove = useRemoveParticipant(groupId);
  const leave = useLeaveGroup(groupId);
  const [removing, setRemoving] = useState<Participant | null>(null);
  const [leaving, setLeaving] = useState(false);

  if (people.isPending)
    return <StateView status="loading" title={strings.common.loading} />;
  if (people.isError)
    return (
      <StateView
        status="error"
        title={strings.common.loadFailed}
        description={messageFor(people.error)}
      />
    );

  const error = setRole.error ?? remove.error ?? leave.error;
  const admins = people.data.filter((p) => p.role === "admin");
  const someoneLocked =
    isAdmin &&
    canWrite &&
    people.data.some((p) => !p.isMe && p.expenseCount > 0);

  return (
    <div className="flex flex-col gap-3">
      {error ? <Alert variant="error" message={messageFor(error)} /> : null}

      {/* Invitar va primero: es lo que se viene a buscar cuando falta alguien. */}
      {isAdmin ? (
        <Invitation groupId={groupId} canWrite={canWrite} />
      ) : (
        <Card
          title={strings.people.askTitle}
          description={strings.people.askHint(
            admins.map((p) => p.displayName).join(", "),
          )}
        >
          {null}
        </Card>
      )}

      <Card
        title={strings.people.title}
        description={strings.people.count(people.data.length, admins.length)}
      >
        <ul className="divide-y divide-line">
          {people.data.map((p) => (
            <li
              key={p.id}
              className="flex flex-wrap items-center gap-x-3 gap-y-1 py-1.5"
            >
              <Avatar name={p.displayName} />
              <div className="min-w-40 flex-1">
                <p className="flex flex-wrap items-center gap-x-2 font-semibold text-fg">
                  <span>
                    {p.displayName} {p.isMe ? strings.people.you : ""}
                  </span>
                  {p.role === "admin" ? (
                    <span className={roleChipClass}>
                      {strings.summary.adminRole}
                    </span>
                  ) : null}
                </p>
                <p className="text-xs text-muted">
                  {[
                    `#${p.joinOrder}`,
                    p.role === "admin"
                      ? strings.people.admin
                      : strings.people.member,
                  ].join(" · ")}
                </p>
              </div>
              {/* Columnas de ancho fijo: las mismas acciones quedan alineadas fila a fila. */}
              <div className="ml-auto flex flex-wrap items-center justify-end gap-1">
                <Link
                  to={`/balance/grupos/${groupId}/gastos?pago=${p.id}`}
                  className={`${textLinkClass} px-2`}
                >
                  {strings.people.seeExpenses}
                </Link>
                {isAdmin && canWrite ? (
                  <span className="flex justify-end sm:w-48">
                    <Button
                      variant="ghost"
                      loading={
                        setRole.isPending &&
                        setRole.variables?.participantId === p.id
                      }
                      onClick={() =>
                        setRole.mutate({
                          participantId: p.id,
                          role: p.role === "admin" ? "member" : "admin",
                        })
                      }
                    >
                      {p.role !== "admin"
                        ? strings.people.makeAdmin
                        : p.isMe
                          ? strings.people.stopAdmin
                          : strings.people.removeAdmin}
                    </Button>
                  </span>
                ) : null}
                {canWrite && (isAdmin || p.isMe) ? (
                  <span className="flex justify-end whitespace-nowrap sm:w-40">
                    {p.isMe ? (
                      <Button
                        variant="quietDanger"
                        onClick={() => setLeaving(true)}
                      >
                        <LogOut aria-hidden="true" className="size-4" />
                        {strings.people.leave}
                      </Button>
                    ) : (
                      <Button
                        variant="quietDanger"
                        disabled={p.expenseCount > 0}
                        aria-label={strings.people.removeAria(p.displayName)}
                        aria-describedby={
                          p.expenseCount > 0 ? CANNOT_REMOVE : undefined
                        }
                        title={
                          p.expenseCount > 0
                            ? strings.people.cannotRemove
                            : undefined
                        }
                        onClick={() => setRemoving(p)}
                      >
                        {strings.people.remove}
                      </Button>
                    )}
                  </span>
                ) : null}
              </div>
            </li>
          ))}
        </ul>
        <p className="mt-1 border-t border-line pt-2 text-xs text-muted">
          {strings.people.orderNote}
        </p>
        {someoneLocked ? (
          <p id={CANNOT_REMOVE} className="text-xs text-muted">
            {strings.people.cannotRemove}
          </p>
        ) : null}
      </Card>

      {removing ? (
        <ConfirmDialog
          title={strings.people.removeTitle}
          message={strings.people.removeMessage(removing.displayName)}
          confirmLabel={strings.people.remove}
          cancelLabel={strings.common.cancel}
          pending={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            remove.mutate(removing.id, { onSettled: () => setRemoving(null) })
          }
        />
      ) : null}
      {leaving ? (
        <ConfirmDialog
          title={strings.people.leaveTitle}
          message={strings.people.leaveMessage}
          confirmLabel={strings.people.leave}
          cancelLabel={strings.common.cancel}
          pending={leave.isPending}
          onClose={() => setLeaving(false)}
          onConfirm={() =>
            leave.mutate(undefined, {
              onSuccess: () => void navigate("/balance"),
              onSettled: () => setLeaving(false),
            })
          }
        />
      ) : null}
    </div>
  );
}

/** Enlace y código: solo los pide y los muestra quien administra. */
function Invitation({
  groupId,
  canWrite,
}: {
  groupId: string;
  canWrite: boolean;
}) {
  const invitation = useInvitation(groupId);
  const regenerate = useRegenerateInvitation(groupId);
  const { copied, copy } = useCopy();
  const [regenerating, setRegenerating] = useState(false);
  const link = invitation.data
    ? `${window.location.origin}/balance/unirse#${invitation.data.token}`
    : "";
  const code = invitation.data?.code ?? "";
  const copyIcon = (key: string) =>
    copied === key ? (
      <Check aria-hidden="true" className="size-4" />
    ) : (
      <Copy aria-hidden="true" className="size-4" />
    );

  return (
    <Card
      title={strings.people.inviteTitle}
      description={strings.people.inviteHint}
      actions={
        canWrite && invitation.data ? (
          <Button variant="quietDanger" onClick={() => setRegenerating(true)}>
            <RefreshCw aria-hidden="true" className="size-4" />
            {strings.people.regenerate}
          </Button>
        ) : undefined
      }
    >
      {regenerate.error ? (
        <Alert variant="error" message={messageFor(regenerate.error)} />
      ) : null}
      {invitation.isPending ? (
        <p className="text-muted">{strings.common.loading}</p>
      ) : invitation.isError ? (
        <Alert variant="error" message={messageFor(invitation.error)} />
      ) : (
        <div className="flex flex-wrap items-center gap-2">
          <span className="flex min-w-0 flex-1 basis-64 items-center gap-1 rounded-lg border border-line bg-surface-sunken pl-3">
            <code
              className="min-w-0 flex-1 truncate text-xs text-fg"
              title={link}
            >
              {link}
            </code>
            <button
              type="button"
              className={iconButtonClass}
              aria-label={strings.people.copyLink}
              title={strings.people.copyLink}
              onClick={() => void copy("link", link)}
            >
              {copyIcon("link")}
            </button>
          </span>
          <span className="bg-accent-subtle flex items-center gap-1 rounded-lg border border-dashed border-accent/50 pl-3">
            <span
              aria-label={strings.people.code(code.split("").join(" "))}
              className="text-lg font-bold tracking-[0.25em] text-fg tabular-nums"
            >
              {code}
            </span>
            <button
              type="button"
              className={iconButtonClass}
              aria-label={strings.people.copyCode}
              title={strings.people.copyCode}
              onClick={() => void copy("code", code)}
            >
              {copyIcon("code")}
            </button>
          </span>
          <Button
            onClick={() =>
              void copy("both", strings.people.bothText(link, code))
            }
          >
            {copyIcon("both")}
            {copied === "both"
              ? strings.common.copied
              : strings.people.copyBoth}
          </Button>
        </div>
      )}
      {regenerating ? (
        <ConfirmDialog
          title={strings.people.regenerateTitle}
          message={strings.people.regenerateMessage}
          confirmLabel={strings.people.regenerate}
          cancelLabel={strings.common.cancel}
          pending={regenerate.isPending}
          onClose={() => setRegenerating(false)}
          onConfirm={() =>
            regenerate.mutate(undefined, {
              onSettled: () => setRegenerating(false),
            })
          }
        />
      ) : null}
    </Card>
  );
}
