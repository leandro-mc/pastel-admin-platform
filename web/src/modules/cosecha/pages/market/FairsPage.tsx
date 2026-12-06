import { Pencil, Plus, UserPlus } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { useNotify } from "@/core/notifications";
import {
  Button,
  CheckboxField,
  ConfirmDialog,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import {
  useCapture,
  useDeleteFair,
  useFairs,
  useSaveFair,
  type Fair,
} from "../../api/market";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import { formatDate, todayIso } from "../../format";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import { ghostButton, primaryButton, secondaryButton } from "../../styles";
import {
  FormDialog,
  link,
  MarketShell,
  orUndefined,
  toOptions,
  useCanManageMarket,
} from "./shared";

const t = strings.market.fairs;

const bodyOf = (fair: Fair, checklist = fair.checklist) => ({
  name: fair.name,
  city: fair.city ?? undefined,
  country: fair.country,
  startsOn: fair.startsOn,
  endsOn: fair.endsOn,
  url: fair.url ?? undefined,
  notes: fair.notes ?? undefined,
  checklist,
  version: fair.version,
});

function FairDialog({ fair, onClose }: { fair?: Fair; onClose: () => void }) {
  const save = useSaveFair();
  const remove = useDeleteFair();
  const [deleting, setDeleting] = useState(false);
  const [data, setData] = useState({
    name: fair?.name ?? "",
    city: fair?.city ?? "",
    country: fair?.country ?? "CR",
    startsOn: fair?.startsOn ?? "",
    endsOn: fair?.endsOn ?? "",
    url: fair?.url ?? "",
    notes: fair?.notes ?? "",
  });
  const set =
    (key: keyof typeof data) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const error = (field: string) => fieldMessage(save.error, field);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate(
      {
        fairId: fair?.id,
        body: {
          name: data.name,
          city: orUndefined(data.city),
          country: data.country,
          startsOn: data.startsOn || null,
          endsOn: data.endsOn || data.startsOn || null,
          url: orUndefined(data.url),
          notes: orUndefined(data.notes),
          checklist: fair?.checklist,
          version: fair?.version ?? 0,
        },
      },
      { onSuccess: onClose },
    );
  };

  return (
    <FormDialog title={fair ? fair.name : t.new} onClose={onClose} wide>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <div className="grid gap-3 sm:grid-cols-2">
          <TextField
            label={t.name}
            value={data.name}
            onChange={set("name")}
            error={error("name")}
            maxLength={120}
          />
          <TextField
            label={t.url}
            type="url"
            value={data.url}
            onChange={set("url")}
            error={error("url")}
            maxLength={300}
          />
          <TextField
            label={t.city}
            value={data.city}
            onChange={set("city")}
            maxLength={100}
          />
          <TextField
            label={t.country}
            value={data.country}
            maxLength={2}
            onChange={(event) =>
              setData((current) => ({
                ...current,
                country: event.target.value.toUpperCase(),
              }))
            }
            error={error("country")}
          />
          <TextField
            label={t.starts}
            type="date"
            value={data.startsOn}
            onChange={set("startsOn")}
            error={error("startsOn")}
          />
          <TextField
            label={t.ends}
            type="date"
            value={data.endsOn}
            onChange={set("endsOn")}
            error={error("endsOn")}
          />
        </div>
        <TextArea
          label={t.notes}
          value={data.notes}
          onChange={set("notes")}
          maxLength={1000}
        />
        <FormAlert error={save.error} />
        <div className="flex flex-wrap justify-between gap-2">
          {fair ? (
            <button
              type="button"
              onClick={() => setDeleting(true)}
              className={`${ghostButton} text-danger!`}
            >
              {t.delete}
            </button>
          ) : (
            <span />
          )}
          <Button
            type="submit"
            loading={save.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
        </div>
      </form>
      {deleting && fair ? (
        <ConfirmDialog
          title={t.deleteTitle}
          message={t.deleteBody}
          confirmLabel={t.delete}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={remove.isPending}
          onConfirm={() => remove.mutate(fair.id, { onSuccess: onClose })}
          onClose={() => setDeleting(false)}
        >
          <FormAlert error={remove.error} />
        </ConfirmDialog>
      ) : null}
    </FormDialog>
  );
}

const emptyCapture = {
  organization: "",
  name: "",
  email: "",
  phone: "",
  type: "Importer",
  notes: "",
  consent: false,
};

/** Captura en el stand desde el teléfono: lo esencial y el permiso. El diálogo sigue abierto para el siguiente. */
function CaptureDialog({ fair, onClose }: { fair: Fair; onClose: () => void }) {
  const capture = useCapture();
  const notify = useNotify();
  const [data, setData] = useState({ ...emptyCapture, country: fair.country });
  const set =
    (
      key:
        | "organization"
        | "name"
        | "email"
        | "phone"
        | "type"
        | "notes"
        | "country",
    ) =>
    (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const error = (field: string) =>
    fieldMessage(capture.error, field) ??
    fieldMessage(capture.error, `contacts[0].${field}`);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    capture.mutate(
      {
        fairId: fair.id,
        body: {
          organization: data.organization,
          name: orUndefined(data.name),
          email: orUndefined(data.email),
          phone: orUndefined(data.phone),
          country: data.country,
          type: data.type,
          notes: orUndefined(data.notes),
          consent: data.consent,
        },
      },
      {
        onSuccess: () => {
          notify(t.saved);
          setData({ ...emptyCapture, country: fair.country });
        },
      },
    );
  };

  return (
    <FormDialog title={t.capture} description={t.captureHint} onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <TextField
          label={strings.market.lead.organization}
          value={data.organization}
          onChange={set("organization")}
          error={error("organization")}
          maxLength={150}
        />
        <TextField
          label={strings.market.lead.contact.name}
          value={data.name}
          onChange={set("name")}
          error={error("name")}
          maxLength={120}
        />
        <TextField
          label={strings.market.lead.contact.email}
          type="email"
          value={data.email}
          onChange={set("email")}
          error={error("email")}
          maxLength={200}
        />
        <TextField
          label={strings.market.lead.contact.phone}
          type="tel"
          value={data.phone}
          onChange={set("phone")}
          error={error("phone")}
          maxLength={30}
        />
        <div className="grid grid-cols-[minmax(0,1fr)_6rem] gap-3">
          <SelectField
            label={strings.market.leads.type}
            value={data.type}
            options={toOptions(strings.market.types)}
            onChange={set("type")}
          />
          <TextField
            label={strings.market.leads.country}
            value={data.country}
            maxLength={2}
            onChange={(event) =>
              setData((current) => ({
                ...current,
                country: event.target.value.toUpperCase(),
              }))
            }
            error={error("country")}
          />
        </div>
        <TextArea
          label={t.notes}
          value={data.notes}
          onChange={set("notes")}
          maxLength={1000}
          rows={2}
        />
        <CheckboxField
          label={t.captureConsent}
          checked={data.consent}
          onChange={(event) =>
            setData((current) => ({
              ...current,
              consent: event.target.checked,
            }))
          }
        />
        <FormAlert error={capture.error} />
        <Button
          type="submit"
          loading={capture.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.save}
        </Button>
      </form>
    </FormDialog>
  );
}

function FairCard({
  fair,
  canManage,
  onEdit,
  onCapture,
}: {
  fair: Fair;
  canManage: boolean;
  onEdit: () => void;
  onCapture: () => void;
}) {
  const save = useSaveFair();
  const [item, setItem] = useState("");
  const update = (checklist: Fair["checklist"], after?: () => void) =>
    save.mutate(
      { fairId: fair.id, body: bodyOf(fair, checklist) },
      { onSuccess: after },
    );
  const add = (event: FormEvent) => {
    event.preventDefault();
    if (item.trim() !== "")
      update([...fair.checklist, { text: item.trim(), done: false }], () =>
        setItem(""),
      );
  };
  const done = fair.checklist.filter((entry) => entry.done).length;

  return (
    <Panel
      title={fair.name}
      description={`${[fair.city, fair.country].filter(Boolean).join(", ")} · ${formatDate(fair.startsOn)}${fair.endsOn !== fair.startsOn ? ` – ${formatDate(fair.endsOn)}` : ""}`}
      actions={
        canManage ? (
          <button
            type="button"
            onClick={onEdit}
            aria-label={`${strings.common.edit}: ${fair.name}`}
            className={`${ghostButton} px-2!`}
          >
            <Pencil aria-hidden="true" className="size-4" />
          </button>
        ) : undefined
      }
    >
      <div className="flex flex-wrap items-center gap-3 text-sm">
        {canManage ? (
          <button type="button" onClick={onCapture} className={primaryButton}>
            <UserPlus aria-hidden="true" className="size-4" />
            {t.capture}
          </button>
        ) : null}
        <Link to={`${cosechaPaths.leads}?orden=recent`} className={link}>
          {t.captured(fair.leadsCaptured)}
        </Link>
        {fair.url && /^https?:\/\//i.test(fair.url) ? (
          <a
            href={fair.url}
            target="_blank"
            rel="noopener noreferrer"
            className={link}
          >
            {t.url}
          </a>
        ) : null}
      </div>
      {fair.notes ? (
        <p className="text-sm whitespace-pre-line text-fg-secondary">
          {fair.notes}
        </p>
      ) : null}
      <details open={done < fair.checklist.length}>
        <summary className="cursor-pointer text-sm font-semibold text-fg">
          {t.checklist} ({done}/{fair.checklist.length})
        </summary>
        <div className="flex flex-col">
          {fair.checklist.map((entry, index) => (
            <CheckboxField
              key={`${entry.text}-${index}`}
              label={entry.text}
              checked={entry.done}
              disabled={!canManage || save.isPending}
              onChange={(event) =>
                update(
                  fair.checklist.map((other, i) =>
                    i === index
                      ? { ...other, done: event.target.checked }
                      : other,
                  ),
                )
              }
            />
          ))}
        </div>
        {canManage ? (
          <form
            onSubmit={add}
            className="grid grid-cols-[minmax(0,1fr)_auto] items-end gap-2"
          >
            <TextField
              label={t.addItem}
              value={item}
              onChange={(event) => setItem(event.target.value)}
              maxLength={200}
            />
            <button
              type="submit"
              className={secondaryButton}
              disabled={save.isPending}
            >
              <Plus aria-hidden="true" className="size-4" />
              {strings.common.add}
            </button>
          </form>
        ) : null}
      </details>
      <FormAlert error={save.error} />
    </Panel>
  );
}

/** Ferias y eventos: preparación y captura rápida de contactos. */
export function Component() {
  const canManage = useCanManageMarket();
  const fairs = useFairs();
  const [editing, setEditing] = useState<Fair | "new">();
  const [capturing, setCapturing] = useState<Fair>();
  const today = todayIso();
  return (
    <MarketShell
      title={t.title}
      description={t.hint}
      actions={
        canManage ? (
          <Button onClick={() => setEditing("new")}>
            <Plus aria-hidden="true" className="size-4" />
            {t.new}
          </Button>
        ) : undefined
      }
    >
      <QueryState query={fairs}>
        {(list) => {
          if (list.length === 0)
            return <StateView status="empty" title={t.empty} />;
          const groups = [
            {
              title: t.upcoming,
              items: list
                .filter((fair) => fair.endsOn >= today)
                .sort((a, b) => a.startsOn.localeCompare(b.startsOn)),
            },
            {
              title: t.past,
              items: list
                .filter((fair) => fair.endsOn < today)
                .sort((a, b) => b.startsOn.localeCompare(a.startsOn)),
            },
          ];
          return (
            <>
              {groups
                .filter((group) => group.items.length > 0)
                .map((group) => (
                  <section key={group.title} className="flex flex-col gap-2">
                    <h2 className="text-sm font-bold text-fg-secondary">
                      {group.title}
                    </h2>
                    <div className="grid items-start gap-3 lg:grid-cols-2">
                      {group.items.map((fair) => (
                        <FairCard
                          key={fair.id}
                          fair={fair}
                          canManage={canManage}
                          onEdit={() => setEditing(fair)}
                          onCapture={() => setCapturing(fair)}
                        />
                      ))}
                    </div>
                  </section>
                ))}
            </>
          );
        }}
      </QueryState>
      {editing ? (
        <FairDialog
          fair={editing === "new" ? undefined : editing}
          onClose={() => setEditing(undefined)}
        />
      ) : null}
      {capturing ? (
        <CaptureDialog
          fair={capturing}
          onClose={() => setCapturing(undefined)}
        />
      ) : null}
    </MarketShell>
  );
}
