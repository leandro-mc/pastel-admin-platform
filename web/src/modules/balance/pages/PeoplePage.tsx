import { Check, Copy, Link2, LogOut, RefreshCw } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { Alert, Button, ConfirmDialog, StateView } from "@/core/ui";
import { secondaryButton } from "@/core/ui/styles";
import { useLeaveGroup, useRegenerateInvitation, useRemoveParticipant, useSetRole } from "../api/mutations";
import { useGroup, useInvitation, useParticipants } from "../api/queries";
import type { Participant } from "../api/schemas";
import { Avatar } from "../components/Avatar";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { cardClass, cardTitleClass } from "../components/styles";
import { useCanWrite } from "../components/useCanWrite";
import { useCopy } from "../components/useCopy";
import { messageFor } from "../lib/errors";
import { strings } from "../strings";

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

  if (people.isPending) return <StateView status="loading" title={strings.common.loading} />;
  if (people.isError) return <StateView status="error" title={strings.common.loadFailed} description={messageFor(people.error)} />;

  const error = setRole.error ?? remove.error ?? leave.error;
  const admins = people.data.filter((p) => p.role === "admin");

  return (
    <div className="flex flex-col gap-4">
      {error ? <Alert variant="error" message={messageFor(error)} /> : null}

      <section aria-labelledby="balance-members" className={cardClass}>
        <h2 id="balance-members" className={cardTitleClass}>
          {strings.people.title}
        </h2>
        <p className="text-sm text-muted">{strings.people.count(people.data.length, admins.length)}</p>
        <ul className="mt-1 divide-y divide-line">
          {people.data.map((p, index) => (
            <li key={p.id} className="flex flex-wrap items-center gap-3 py-3">
              <Avatar name={p.displayName} />
              <div className="min-w-40 flex-1">
                <p className="font-bold text-fg">
                  {p.displayName} {p.isMe ? strings.people.you : ""}
                </p>
                <p className="text-sm text-muted">
                  {[`#${p.joinOrder}`, p.role === "admin" ? strings.people.admin : strings.people.member, index === 0 ? strings.people.first : null]
                    .filter(Boolean)
                    .join(" · ")}
                </p>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <Link to={`/balance/grupos/${groupId}/gastos?pago=${p.id}`} className={secondaryButton}>
                  {strings.people.seeExpenses}
                </Link>
                {p.isMe && canWrite ? (
                  <Button variant="secondary" onClick={() => setLeaving(true)}>
                    <LogOut aria-hidden="true" className="size-4" />
                    {strings.people.leave}
                  </Button>
                ) : null}
                {isAdmin && canWrite && (!p.isMe || p.role === "admin") ? (
                  <Button
                    variant="secondary"
                    loading={setRole.isPending && setRole.variables?.participantId === p.id}
                    onClick={() => setRole.mutate({ participantId: p.id, role: p.role === "admin" ? "member" : "admin" })}
                  >
                    {p.role !== "admin" ? strings.people.makeAdmin : p.isMe ? strings.people.stopAdmin : strings.people.removeAdmin}
                  </Button>
                ) : null}
                {isAdmin && canWrite && !p.isMe ? (
                  <Button
                    variant="danger"
                    disabled={p.expenseCount > 0}
                    aria-label={strings.people.removeAria(p.displayName)}
                    aria-describedby={p.expenseCount > 0 ? `why-${p.id}` : undefined}
                    onClick={() => setRemoving(p)}
                  >
                    {strings.people.remove}
                  </Button>
                ) : null}
              </div>
              {isAdmin && !p.isMe && p.expenseCount > 0 ? (
                <p id={`why-${p.id}`} className="basis-full text-xs text-muted">
                  {strings.people.cannotRemove}
                </p>
              ) : null}
            </li>
          ))}
        </ul>
      </section>

      {isAdmin ? (
        <Invitation groupId={groupId} canWrite={canWrite} />
      ) : (
        <section className={cardClass}>
          <h2 className={cardTitleClass}>{strings.people.askTitle}</h2>
          <p className="text-sm text-muted">{strings.people.askHint(admins.map((p) => p.displayName).join(", "))}</p>
        </section>
      )}

      {removing ? (
        <ConfirmDialog
          title={strings.people.removeTitle}
          message={strings.people.removeMessage(removing.displayName)}
          confirmLabel={strings.people.remove}
          cancelLabel={strings.common.cancel}
          pending={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={() => remove.mutate(removing.id, { onSettled: () => setRemoving(null) })}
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
          onConfirm={() => leave.mutate(undefined, { onSuccess: () => void navigate("/balance"), onSettled: () => setLeaving(false) })}
        />
      ) : null}
    </div>
  );
}

/** Enlace y código: solo los pide y los muestra quien administra. */
function Invitation({ groupId, canWrite }: { groupId: string; canWrite: boolean }) {
  const invitation = useInvitation(groupId);
  const regenerate = useRegenerateInvitation(groupId);
  const { copied, copy } = useCopy();
  const [regenerating, setRegenerating] = useState(false);
  const link = invitation.data ? `${window.location.origin}/balance/unirse#${invitation.data.token}` : "";
  const code = invitation.data?.code ?? "";
  const copyButtons = [
    { key: "both", label: strings.people.copyBoth, text: strings.people.bothText(link, code) },
    { key: "link", label: strings.people.copyLink, text: link },
    { key: "code", label: strings.people.copyCode, text: code },
  ];

  return (
    <section aria-labelledby="balance-invite" className={cardClass}>
      <h2 id="balance-invite" className={`${cardTitleClass} flex items-center gap-2`}>
        <Link2 aria-hidden="true" className="size-5" />
        {strings.people.inviteTitle}
      </h2>
      <p className="text-sm text-muted">{strings.people.inviteHint}</p>
      {regenerate.error ? <Alert variant="error" message={messageFor(regenerate.error)} /> : null}
      {invitation.isPending ? (
        <p className="mt-2 text-sm text-muted">{strings.common.loading}</p>
      ) : invitation.isError ? (
        <Alert variant="error" message={messageFor(invitation.error)} />
      ) : (
        <div className="mt-2 flex flex-col gap-3">
          <code className="rounded-lg border border-line bg-surface-sunken px-3 py-2 text-sm break-all text-fg">{link}</code>
          <div className="flex flex-wrap items-center gap-2">
            <span
              aria-label={strings.people.code(code.split("").join(" "))}
              className="rounded-lg border-2 border-dashed border-line py-0.5 pr-2 pl-4 text-3xl font-bold tracking-[0.3em] text-fg tabular-nums"
            >
              {code}
            </span>
            {copyButtons.map((button, index) => (
              <Button key={button.key} variant={index === 0 ? "primary" : "secondary"} onClick={() => void copy(button.key, button.text)}>
                {copied === button.key ? <Check aria-hidden="true" className="size-4" /> : <Copy aria-hidden="true" className="size-4" />}
                {copied === button.key ? strings.common.copied : button.label}
              </Button>
            ))}
            {canWrite ? (
              <Button variant="danger" onClick={() => setRegenerating(true)}>
                <RefreshCw aria-hidden="true" className="size-4" />
                {strings.people.regenerate}
              </Button>
            ) : null}
          </div>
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
          onConfirm={() => regenerate.mutate(undefined, { onSettled: () => setRegenerating(false) })}
        />
      ) : null}
    </section>
  );
}
