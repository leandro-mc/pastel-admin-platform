import { Pencil, Plus } from "lucide-react";
import { useState, type FormEvent } from "react";
import {
  Button,
  CheckboxField,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import {
  useSaveSequence,
  useSequences,
  useStandardSequence,
  type Sequence,
  type Step,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { TextArea } from "../../../components/TextArea";
import { fieldMessage } from "../../../errors";
import { strings } from "../../../strings";
import { ghostButton, secondaryButton } from "../../../styles";
import { FormDialog, Tag, toOptions } from "../shared";

const t = strings.market.outreach;
const languages = strings.market.lead.languages;
const emptyStep: Step = { day: 0, channel: "Email", subject: "", body: "" };

function SequenceDialog({
  sequence,
  onClose,
}: {
  sequence?: Sequence;
  onClose: () => void;
}) {
  const save = useSaveSequence();
  const [name, setName] = useState(sequence?.name ?? "");
  const [language, setLanguage] = useState(sequence?.language ?? "es");
  const [active, setActive] = useState(sequence?.isActive ?? true);
  const [steps, setSteps] = useState<Step[]>(sequence?.steps ?? [emptyStep]);
  const setStep = (index: number, patch: Partial<Step>) =>
    setSteps((list) =>
      list.map((step, i) => (i === index ? { ...step, ...patch } : step)),
    );

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate(
      {
        sequenceId: sequence?.id,
        name,
        language,
        steps,
        isActive: active,
        version: sequence?.version ?? 0,
      },
      { onSuccess: onClose },
    );
  };

  return (
    <FormDialog
      title={sequence ? sequence.name : t.newSequence}
      description={t.placeholders}
      onClose={onClose}
      wide
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <div className="grid gap-3 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
          <TextField
            label={t.sequenceName}
            value={name}
            onChange={(event) => setName(event.target.value)}
            error={fieldMessage(save.error, "name")}
            maxLength={100}
          />
          <SelectField
            label={t.language}
            value={language}
            options={toOptions(languages)}
            onChange={(event) => setLanguage(event.target.value)}
          />
        </div>
        <CheckboxField
          label={t.active}
          checked={active}
          onChange={(event) => setActive(event.target.checked)}
        />
        {steps.map((step, index) => (
          <fieldset
            key={index}
            className="flex flex-col gap-2 rounded-lg border border-line p-2"
          >
            <legend className="px-1 text-sm font-semibold text-fg">
              {t.step(index, steps.length)}
            </legend>
            <div className="grid items-end gap-2 sm:grid-cols-[6rem_9rem_minmax(0,1fr)_auto]">
              <TextField
                label={t.day}
                type="number"
                min={0}
                max={90}
                value={step.day}
                onChange={(event) =>
                  setStep(index, { day: Number(event.target.value) })
                }
              />
              <SelectField
                label={t.channel}
                value={step.channel}
                options={toOptions(t.channels)}
                onChange={(event) =>
                  setStep(index, { channel: event.target.value })
                }
              />
              <TextField
                label={t.subject}
                value={step.subject}
                onChange={(event) =>
                  setStep(index, { subject: event.target.value })
                }
                error={fieldMessage(save.error, `steps[${index}].subject`)}
                maxLength={150}
              />
              {steps.length > 1 ? (
                <button
                  type="button"
                  onClick={() =>
                    setSteps((list) => list.filter((_, i) => i !== index))
                  }
                  className={`${ghostButton} px-2!`}
                >
                  {strings.common.remove}
                </button>
              ) : null}
            </div>
            <TextArea
              label={t.body}
              value={step.body}
              rows={5}
              onChange={(event) => setStep(index, { body: event.target.value })}
              error={fieldMessage(save.error, `steps[${index}].body`)}
              maxLength={3000}
            />
          </fieldset>
        ))}
        {steps.length < 6 ? (
          <button
            type="button"
            onClick={() =>
              setSteps((list) => [
                ...list,
                { ...emptyStep, day: (list.at(-1)?.day ?? 0) + 5 },
              ])
            }
            className={`${secondaryButton} self-start`}
          >
            <Plus aria-hidden="true" className="size-4" />
            {t.addStep}
          </button>
        ) : null}
        {fieldMessage(save.error, "steps") ? (
          <p role="alert" className="text-sm text-danger">
            {fieldMessage(save.error, "steps")}
          </p>
        ) : null}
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

export function SequencesPanel({ canManage }: { canManage: boolean }) {
  const sequences = useSequences();
  const standard = useStandardSequence();
  const [editing, setEditing] = useState<Sequence | "new">();
  return (
    <Panel
      title={t.sequences}
      actions={
        canManage ? (
          <div className="flex flex-wrap gap-2">
            {(["es", "en"] as const).map((language) => (
              <Button
                key={language}
                variant="secondary"
                disabled={standard.isPending}
                onClick={() => standard.mutate(language)}
              >
                {t.standard(language.toUpperCase())}
              </Button>
            ))}
            <Button onClick={() => setEditing("new")}>{t.newSequence}</Button>
          </div>
        ) : undefined
      }
    >
      <FormAlert error={standard.error} />
      <QueryState query={sequences}>
        {(list) =>
          list.length === 0 ? (
            <StateView status="empty" title={t.noSequences} />
          ) : (
            <ul className="flex flex-col divide-y divide-line">
              {list.map((sequence) => (
                <li
                  key={sequence.id}
                  className="flex flex-wrap items-center gap-2 py-2"
                >
                  <div className="min-w-0 flex-1">
                    <p className="font-semibold text-fg">{sequence.name}</p>
                    <p className="text-xs text-muted">
                      {languages[sequence.language]} ·{" "}
                      {sequence.steps
                        .map(
                          (step) =>
                            `${t.day} ${step.day} ${t.channels[step.channel]}`,
                        )
                        .join(" → ")}
                    </p>
                    <p className="text-xs text-muted">
                      {t.counts(
                        sequence.active,
                        sequence.completed,
                        sequence.stopped,
                      )}
                    </p>
                  </div>
                  {sequence.isActive ? null : (
                    <Tag variant="neutral">{t.inactive}</Tag>
                  )}
                  {canManage ? (
                    <button
                      type="button"
                      onClick={() => setEditing(sequence)}
                      className={`${ghostButton} px-2!`}
                    >
                      <Pencil aria-hidden="true" className="size-4" />
                      {strings.common.edit}
                    </button>
                  ) : null}
                </li>
              ))}
            </ul>
          )
        }
      </QueryState>
      {editing ? (
        <SequenceDialog
          sequence={editing === "new" ? undefined : editing}
          onClose={() => setEditing(undefined)}
        />
      ) : null}
    </Panel>
  );
}
