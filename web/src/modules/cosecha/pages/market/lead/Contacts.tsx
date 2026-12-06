import { Mail, MessageCircle, Pencil, Phone, Plus } from "lucide-react";
import { useState, type FormEvent } from "react";
import {
  Button,
  CheckboxField,
  ConfirmDialog,
  SelectField,
  TextField,
} from "@/core/ui";
import {
  bases,
  useForgetContact,
  useSaveContact,
  type ContactBody,
  type LeadContact,
  type LeadDetail,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { fieldMessage } from "../../../errors";
import { strings } from "../../../strings";
import { ghostButton, secondaryButton } from "../../../styles";
import { FormDialog, orUndefined, Tag } from "../shared";

const t = strings.market;
const f = t.lead.contact;

export const emptyContact: ContactBody = {
  name: "",
  emailBasis: "None",
  phoneBasis: "None",
  whatsAppBasis: "None",
  isPrimary: true,
};

type FieldsProps = {
  value: ContactBody;
  onChange: (next: ContactBody) => void;
  error: (field: string) => string | undefined;
};

/** Datos de una persona de contacto, con la base legal de cada canal. */
export function ContactFields({ value, onChange, error }: FieldsProps) {
  const set = (patch: Partial<ContactBody>) => onChange({ ...value, ...patch });
  const options = bases.map((basis) => ({
    value: basis,
    label: t.bases[basis],
  }));
  return (
    <>
      <div className="grid gap-3 sm:grid-cols-2">
        <TextField
          label={f.name}
          value={value.name}
          onChange={(event) => set({ name: event.target.value })}
          error={error("name")}
          maxLength={120}
        />
        <TextField
          label={f.role}
          value={value.roleTitle ?? ""}
          onChange={(event) => set({ roleTitle: event.target.value })}
          maxLength={100}
        />
        <TextField
          label={f.email}
          type="email"
          value={value.email ?? ""}
          onChange={(event) => set({ email: event.target.value })}
          error={error("email")}
          maxLength={200}
        />
        <TextField
          label={f.phone}
          type="tel"
          value={value.phone ?? ""}
          onChange={(event) => set({ phone: event.target.value })}
          error={error("phone")}
          maxLength={30}
        />
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <SelectField
          label={f.emailBasis}
          value={value.emailBasis}
          options={options}
          onChange={(event) =>
            set({ emailBasis: event.target.value as ContactBody["emailBasis"] })
          }
          error={error("emailBasis")}
        />
        <SelectField
          label={f.phoneBasis}
          value={value.phoneBasis}
          options={options}
          onChange={(event) =>
            set({ phoneBasis: event.target.value as ContactBody["phoneBasis"] })
          }
        />
        <SelectField
          label={f.whatsAppBasis}
          value={value.whatsAppBasis}
          options={options}
          onChange={(event) =>
            set({
              whatsAppBasis: event.target.value as ContactBody["whatsAppBasis"],
            })
          }
        />
      </div>
      <p className="text-xs text-muted">{t.basisHelp}</p>
      <TextField
        label={f.basisSource}
        value={value.basisSource ?? ""}
        onChange={(event) => set({ basisSource: event.target.value })}
        error={error("basisSource")}
        maxLength={200}
      />
    </>
  );
}

function ContactDialog({
  leadId,
  contact,
  onClose,
}: {
  leadId: string;
  contact?: LeadContact;
  onClose: () => void;
}) {
  const save = useSaveContact();
  const [value, setValue] = useState<ContactBody>(
    contact
      ? {
          name: contact.name,
          roleTitle: contact.roleTitle ?? "",
          email: contact.email ?? "",
          phone: contact.phone ?? "",
          emailBasis: contact.emailBasis as ContactBody["emailBasis"],
          phoneBasis: contact.phoneBasis as ContactBody["phoneBasis"],
          whatsAppBasis: contact.whatsAppBasis as ContactBody["whatsAppBasis"],
          basisSource: contact.basisSource ?? "",
          isPrimary: contact.isPrimary,
        }
      : { ...emptyContact, isPrimary: false },
  );

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const body: ContactBody = {
      ...value,
      roleTitle: orUndefined(value.roleTitle ?? ""),
      email: orUndefined(value.email ?? ""),
      phone: orUndefined(value.phone ?? ""),
      basisSource: orUndefined(value.basisSource ?? ""),
    };
    save.mutate(
      { leadId, contactId: contact?.id, body },
      { onSuccess: onClose },
    );
  };

  return (
    <FormDialog
      title={contact ? contact.name : t.lead.addContact}
      onClose={onClose}
      wide
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        {/* El servidor numera los errores de contacto como si fuera una lista de uno. */}
        <ContactFields
          value={value}
          onChange={setValue}
          error={(field) =>
            fieldMessage(save.error, `contacts[0].${field}`) ??
            fieldMessage(save.error, field)
          }
        />
        <CheckboxField
          label={f.primary}
          checked={value.isPrimary}
          onChange={(event) =>
            setValue({ ...value, isPrimary: event.target.checked })
          }
        />
        <FormAlert error={save.error} />
        <Button
          type="submit"
          className="self-end"
          loading={save.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.save}
        </Button>
      </form>
    </FormDialog>
  );
}

const action = `${secondaryButton} px-2!`;

function ContactRow({
  contact,
  canManage,
  onEdit,
  onForget,
}: {
  contact: LeadContact;
  canManage: boolean;
  onEdit: () => void;
  onForget: () => void;
}) {
  const blocked = contact.suppressed;
  return (
    <li className="flex flex-col gap-1 py-2">
      <div className="flex flex-wrap items-center gap-1.5">
        <span className="font-semibold text-fg">{contact.name}</span>
        {contact.roleTitle ? (
          <span className="text-xs text-muted">{contact.roleTitle}</span>
        ) : null}
        {contact.isPrimary ? <Tag variant="accent">{f.primary}</Tag> : null}
        {blocked ? <Tag variant="danger">{f.suppressed}</Tag> : null}
      </div>
      {contact.email ? (
        <p className="text-xs break-all text-fg-secondary">
          {contact.email} ·{" "}
          {contact.emailIsRole ? f.role_email : f.personal_email} ·{" "}
          {t.bases[contact.emailBasis]}
        </p>
      ) : null}
      {contact.phone ? (
        <p className="text-xs text-fg-secondary">
          {contact.phone} · {f.phoneBasis.toLowerCase()}:{" "}
          {t.bases[contact.phoneBasis]}
        </p>
      ) : null}
      <div className="flex flex-wrap gap-1.5">
        {contact.phoneDial && !blocked ? (
          <a href={`tel:${contact.phoneDial}`} className={action}>
            <Phone aria-hidden="true" className="size-4" />
            {f.call}
          </a>
        ) : null}
        {contact.email && !blocked ? (
          <a href={`mailto:${contact.email}`} className={action}>
            <Mail aria-hidden="true" className="size-4" />
            {f.write}
          </a>
        ) : null}
        {contact.phoneDial && !blocked && contact.whatsAppBasis !== "None" ? (
          <a
            href={`https://wa.me/${contact.phoneDial.replace(/\D/g, "")}`}
            target="_blank"
            rel="noopener noreferrer"
            className={action}
          >
            <MessageCircle aria-hidden="true" className="size-4" />
            WhatsApp
          </a>
        ) : null}
        {canManage ? (
          <>
            <button
              type="button"
              onClick={onEdit}
              className={`${ghostButton} ml-auto px-2!`}
            >
              <Pencil aria-hidden="true" className="size-4" />
              {strings.common.edit}
            </button>
            <button
              type="button"
              onClick={onForget}
              className={`${ghostButton} px-2! text-danger!`}
            >
              {f.forget}
            </button>
          </>
        ) : null}
      </div>
    </li>
  );
}

export function ContactsPanel({
  lead,
  canManage,
}: {
  lead: LeadDetail;
  canManage: boolean;
}) {
  const forget = useForgetContact();
  const [editing, setEditing] = useState<LeadContact | "new">();
  const [forgetting, setForgetting] = useState<LeadContact>();
  return (
    <Panel
      title={t.lead.contacts}
      actions={
        canManage && lead.contacts.length < 10 ? (
          <button
            type="button"
            onClick={() => setEditing("new")}
            className={action}
          >
            <Plus aria-hidden="true" className="size-4" />
            {strings.common.add}
          </button>
        ) : undefined
      }
    >
      {lead.contacts.length === 0 ? (
        <p className="text-sm text-muted">{t.leads.noContact}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-line">
          {lead.contacts.map((contact) => (
            <ContactRow
              key={contact.id}
              contact={contact}
              canManage={canManage}
              onEdit={() => setEditing(contact)}
              onForget={() => setForgetting(contact)}
            />
          ))}
        </ul>
      )}
      {editing ? (
        <ContactDialog
          leadId={lead.id}
          contact={editing === "new" ? undefined : editing}
          onClose={() => setEditing(undefined)}
        />
      ) : null}
      {forgetting ? (
        <ConfirmDialog
          title={f.forgetTitle}
          message={f.forgetBody}
          confirmLabel={f.forget}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={forget.isPending}
          onConfirm={() =>
            forget.mutate(
              { leadId: lead.id, contactId: forgetting.id },
              { onSuccess: () => setForgetting(undefined) },
            )
          }
          onClose={() => setForgetting(undefined)}
        >
          <FormAlert error={forget.error} />
        </ConfirmDialog>
      ) : null}
    </Panel>
  );
}
