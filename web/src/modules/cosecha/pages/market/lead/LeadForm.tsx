import { useState, type FormEvent } from "react";
import { Button, CheckboxField, SelectField, TextField } from "@/core/ui";
import {
  leadTypes,
  useSaveLead,
  type ContactBody,
  type LeadDetail,
  type LeadType,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { TextArea } from "../../../components/TextArea";
import { fieldMessage } from "../../../errors";
import { parseDecimal, toFieldText } from "../../../format";
import { strings } from "../../../strings";
import { orUndefined, toOptions } from "../shared";
import { ContactFields, emptyContact } from "./Contacts";

const t = strings.market;
const f = t.lead;

type Props = {
  lead?: LeadDetail;
  canManage: boolean;
  onSaved: (lead: LeadDetail) => void;
};

/** Datos de un prospecto. Al crearlo admite su primer contacto; después los contactos se editan aparte. */
export function LeadForm({ lead, canManage, onSaved }: Props) {
  const save = useSaveLead();
  const [data, setData] = useState({
    organization: lead?.organization ?? "",
    type: (lead?.type ?? "Fruteria") as LeadType,
    country: lead?.country ?? "CR",
    city: lead?.city ?? "",
    website: lead?.website ?? "",
    language: lead?.language ?? "es",
    source: lead?.source ?? "",
    volume: toFieldText(lead?.estimatedKgPerWeek),
    requirementsNote: lead?.requirementsNote ?? "",
    risk: lead?.paymentRisk ?? "",
    nextAction: lead?.nextAction ?? "",
    nextActionOn: lead?.nextActionOn ?? "",
    owner: lead?.owner ?? "",
    notes: lead?.notes ?? "",
  });
  const [months, setMonths] = useState<number[]>(lead?.seasonMonths ?? []);
  const [requirements, setRequirements] = useState<string[]>(
    lead?.requirementCodes ?? [],
  );
  const [contact, setContact] = useState<ContactBody>(emptyContact);
  const [invalidVolume, setInvalidVolume] = useState(false);

  const set =
    (key: keyof typeof data) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const toggle = <T,>(list: T[], value: T) =>
    list.includes(value)
      ? list.filter((item) => item !== value)
      : [...list, value];
  const error = (field: string) => fieldMessage(save.error, field);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const volume = data.volume.trim() === "" ? null : parseDecimal(data.volume);
    const bad = data.volume.trim() !== "" && volume === null;
    setInvalidVolume(bad);
    if (bad) return;
    const hasContact = [contact.name, contact.email, contact.phone].some(
      (value) => (value ?? "").trim() !== "",
    );
    save.mutate(
      {
        leadId: lead?.id,
        body: {
          organization: data.organization,
          type: data.type,
          country: data.country,
          city: orUndefined(data.city),
          website: orUndefined(data.website),
          language: data.language,
          source: orUndefined(data.source),
          estimatedKgPerWeek: volume,
          seasonMonths: months,
          requirementCodes: requirements,
          requirementsNote: orUndefined(data.requirementsNote),
          paymentRisk: data.risk === "" ? null : data.risk,
          nextAction: orUndefined(data.nextAction),
          nextActionOn: data.nextActionOn === "" ? null : data.nextActionOn,
          owner: orUndefined(data.owner),
          notes: orUndefined(data.notes),
          contacts: !lead && hasContact ? [contact] : undefined,
          version: lead?.version ?? 0,
        },
      },
      { onSuccess: onSaved },
    );
  };

  return (
    <form onSubmit={submit} noValidate>
      <fieldset disabled={!canManage} className="flex flex-col gap-3">
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <TextField
            label={f.organization}
            value={data.organization}
            onChange={set("organization")}
            error={error("organization")}
            maxLength={150}
            required
          />
          <SelectField
            label={f.type}
            value={data.type}
            onChange={set("type")}
            options={leadTypes.map((value) => ({
              value,
              label: t.types[value],
            }))}
          />
          <TextField
            label={f.country}
            value={data.country}
            onChange={(event) =>
              setData((current) => ({
                ...current,
                country: event.target.value.toUpperCase(),
              }))
            }
            error={error("country")}
            maxLength={2}
            required
          />
          <TextField
            label={f.city}
            value={data.city}
            onChange={set("city")}
            error={error("city")}
            maxLength={100}
          />
          <TextField
            label={f.website}
            type="url"
            inputMode="url"
            value={data.website}
            onChange={set("website")}
            error={error("website")}
            maxLength={300}
          />
          <SelectField
            label={f.language}
            value={data.language}
            onChange={set("language")}
            options={toOptions(f.languages)}
          />
          <TextField
            label={f.source}
            hint={f.sourceHint}
            value={data.source}
            onChange={set("source")}
            error={error("source")}
            maxLength={100}
          />
          <TextField
            label={f.volume}
            inputMode="decimal"
            value={data.volume}
            onChange={set("volume")}
            error={
              invalidVolume
                ? strings.common.invalidNumber
                : error("estimatedKgPerWeek")
            }
          />
          <SelectField
            label={f.risk}
            value={data.risk}
            placeholder={f.noRisk}
            onChange={set("risk")}
            options={toOptions(t.risks)}
          />
        </div>
        <fieldset className="flex flex-col gap-1">
          <legend className="text-sm font-medium text-fg">{f.months}</legend>
          <div className="flex flex-wrap gap-1">
            {t.months.map((name, index) => {
              const month = index + 1;
              const on = months.includes(month);
              return (
                <button
                  key={name}
                  type="button"
                  aria-pressed={on}
                  onClick={() =>
                    setMonths((list) =>
                      toggle(list, month).sort((a, b) => a - b),
                    )
                  }
                  className={`min-w-12 border px-2 text-xs font-medium ${on ? "border-accent-strong bg-accent-soft text-accent-strong" : "border-line-strong bg-surface text-fg-secondary"}`}
                >
                  {name}
                </button>
              );
            })}
          </div>
        </fieldset>
        <fieldset className="flex flex-col">
          <legend className="text-sm font-medium text-fg">
            {f.requirements}
          </legend>
          <div className="grid gap-x-4 sm:grid-cols-2 lg:grid-cols-3">
            {Object.entries(t.requirements).map(([code, label]) => (
              <CheckboxField
                key={code}
                label={label}
                checked={requirements.includes(code)}
                onChange={() => setRequirements((list) => toggle(list, code))}
              />
            ))}
          </div>
        </fieldset>
        <div className="grid gap-3 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)]">
          <TextField
            label={f.nextAction}
            value={data.nextAction}
            onChange={set("nextAction")}
            error={error("nextAction")}
            maxLength={200}
          />
          <TextField
            label={f.nextActionOn}
            type="date"
            value={data.nextActionOn}
            onChange={set("nextActionOn")}
          />
          <TextField
            label={f.owner}
            value={data.owner}
            onChange={set("owner")}
            error={error("owner")}
            maxLength={100}
          />
        </div>
        <TextField
          label={f.requirementsNote}
          value={data.requirementsNote}
          onChange={set("requirementsNote")}
          error={error("requirementsNote")}
          maxLength={500}
        />
        <TextArea
          label={f.notes}
          value={data.notes}
          onChange={set("notes")}
          error={error("notes")}
          maxLength={2000}
        />
        {lead ? null : (
          <fieldset className="flex flex-col gap-3 border-t border-line pt-3">
            <legend className="pr-2 text-sm font-bold text-fg">
              {f.firstContact}
            </legend>
            <ContactFields
              value={contact}
              onChange={setContact}
              error={(field) => error(`contacts[0].${field}`)}
            />
          </fieldset>
        )}
        <FormAlert error={save.error} />
        {canManage ? (
          <Button
            type="submit"
            className="self-end"
            loading={save.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
        ) : null}
      </fieldset>
    </form>
  );
}
