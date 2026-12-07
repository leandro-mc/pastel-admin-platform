import { Check, Copy, LogOut, RefreshCw } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router";
import {
  Alert,
  Button,
  ConfirmDialog,
  Dialog,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import {
  useAddParticipant,
  useLeaveGroup,
  useLinkParticipant,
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
  chipClass,
  densityClass,
  iconButtonClass,
  roleChipClass,
  textLinkClass,
} from "../components/styles";
import { useCanWrite } from "../components/useCanWrite";
import { useCopy } from "../components/useCopy";
import { fieldError, messageFor } from "../lib/errors";
import { participantLabel } from "../lib/people";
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
  const link = useLinkParticipant(groupId);
  const [linking, setLinking] = useState<Participant | null>(null);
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
  const withoutAccount = people.data.filter((p) => !p.hasAccount).length;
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

      {isAdmin && canWrite ? <AddPerson groupId={groupId} /> : null}

      <Card
        title={strings.people.title}
        description={strings.people.count(
          people.data.length,
          admins.length,
          withoutAccount,
        )}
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
                  {p.hasAccount ? null : (
                    <span className={chipClass}>
                      {strings.people.noAccount}
                    </span>
                  )}
                </p>
                <p className="text-xs text-muted">
                  {[
                    `#${p.joinOrder}`,
                    p.role === "admin"
                      ? strings.people.admin
                      : p.hasAccount
                        ? strings.people.member
                        : strings.people.noAccountRole,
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
                    {p.hasAccount ? (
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
                    ) : (
                      <Button
                        variant="ghost"
                        aria-label={strings.people.linkAria(p.displayName)}
                        onClick={() => {
                          link.reset();
                          setLinking(p);
                        }}
                      >
                        {strings.people.link}
                      </Button>
                    )}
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
                            ? p.hasAccount
                              ? strings.people.cannotRemove
                              : strings.people.cannotRemoveNoAccount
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
          message={
            removing.hasAccount
              ? strings.people.removeMessage(removing.displayName)
              : strings.people.removeMessageNoAccount(removing.displayName)
          }
          confirmLabel={strings.people.remove}
          cancelLabel={strings.common.cancel}
          pending={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            remove.mutate(removing.id, { onSettled: () => setRemoving(null) })
          }
        />
      ) : null}
      {linking ? (
        <LinkDialog
          person={linking}
          candidates={people.data.filter((p) => p.hasAccount)}
          pending={link.isPending}
          error={link.error}
          onClose={() => setLinking(null)}
          onLink={(intoParticipantId) =>
            link.mutate(
              { participantId: linking.id, intoParticipantId },
              { onSuccess: () => setLinking(null) },
            )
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

/** Alta de una persona sin cuenta: solo la administración. Cuenta en el reparto y puede figurar como pagadora. */
function AddPerson({ groupId }: { groupId: string }) {
  const add = useAddParticipant(groupId);
  const [name, setName] = useState("");
  const [local, setLocal] = useState<string>();

  function submit(event: FormEvent) {
    event.preventDefault();
    const text = name.trim();
    if (!text) {
      setLocal(strings.people.addRequired);
      return;
    }
    setLocal(undefined);
    add.mutate(text, { onSuccess: () => setName("") });
  }

  const general =
    add.error && !fieldError(add.error, "displayName")
      ? messageFor(add.error)
      : undefined;

  return (
    <Card title={strings.people.addTitle} description={strings.people.addHint}>
      {general ? <Alert variant="error" message={general} /> : null}
      <form
        onSubmit={submit}
        noValidate
        className="flex flex-wrap items-end gap-2"
      >
        <div className="min-w-48 flex-1">
          <TextField
            label={strings.people.addLabel}
            value={name}
            maxLength={100}
            autoComplete="off"
            onChange={(event) => setName(event.target.value)}
            error={local ?? fieldError(add.error, "displayName")}
          />
        </div>
        <Button
          type="submit"
          loading={add.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.people.addButton}
        </Button>
      </form>
    </Card>
  );
}

/** Elige a la persona con cuenta que hereda los gastos de una persona sin cuenta. */
function LinkDialog({
  person,
  candidates,
  pending,
  error,
  onClose,
  onLink,
}: {
  person: Participant;
  candidates: Participant[];
  pending: boolean;
  error: unknown;
  onClose: () => void;
  onLink: (intoParticipantId: string) => void;
}) {
  const [target, setTarget] = useState(candidates[0]?.id ?? "");
  return (
    <Dialog
      title={strings.people.linkTitle(person.displayName)}
      description={strings.people.linkMessage(person.displayName)}
      onClose={onClose}
      className={densityClass}
    >
      {error ? <Alert variant="error" message={messageFor(error)} /> : null}
      {candidates.length === 0 ? (
        <p className="text-muted">{strings.people.linkEmpty}</p>
      ) : (
        <>
          <SelectField
            label={strings.people.linkSelect}
            value={target}
            onChange={(event) => setTarget(event.target.value)}
            options={candidates.map((p) => ({
              value: p.id,
              label: participantLabel(p),
            }))}
          />
          <p className="text-xs text-muted">{strings.people.linkWarning}</p>
        </>
      )}
      <div className="flex flex-wrap justify-end gap-3">
        <Button variant="secondary" onClick={onClose}>
          {strings.common.cancel}
        </Button>
        {candidates.length > 0 ? (
          <Button
            disabled={!target || pending}
            loading={pending}
            loadingLabel={strings.common.saving}
            onClick={() => onLink(target)}
          >
            {strings.people.linkConfirm}
          </Button>
        ) : null}
      </div>
    </Dialog>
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
