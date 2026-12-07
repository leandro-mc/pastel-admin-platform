import { useState } from "react";
import { isApiError } from "@/core/api";
import { useNotify } from "@/core/notifications";
import { Alert, Button, Dialog, TextField } from "@/core/ui";
import {
  useSaveResearchBrief,
  type ResearchBriefInput,
} from "../api/mutations";
import type { ResearchBrief } from "../api/schemas";
import { describeError } from "../lib/format";
import { DEFAULT_PIECES_PER_SESSION } from "../lib/researchPrompt";
import { useCloseGuard, useLeaveGuard } from "../lib/useLeaveGuard";
import { strings } from "../strings";
import { DiscardDialog, LeaveGuard } from "./LeaveGuard";
import { TextAreaField } from "./TextAreaField";

const t = strings.editorial.import.briefs.form;
const common = strings.editorial.common;

export type BriefFormMode =
  | { kind: "new" }
  | { kind: "edit"; brief: ResearchBrief }
  | { kind: "copy"; brief: ResearchBrief };

function initialInput(mode: BriefFormMode): ResearchBriefInput {
  if (mode.kind === "new")
    return {
      name: "",
      topics: "",
      count: String(DEFAULT_PIECES_PER_SESSION),
      dateRange: "",
      delivered: "",
    };
  const { brief } = mode;
  return {
    name: mode.kind === "copy" ? t.copyName(brief.name) : brief.name,
    topics: brief.topics,
    count: String(brief.count),
    dateRange: brief.dateRange ?? "",
    delivered: brief.delivered ?? "",
  };
}

/** Crea, edita o copia unas instrucciones para la IA de investigación y, al guardarlas, las entrega a quien lo abrió. */
export function ResearchBriefForm({
  mode,
  onSaved,
  onClose,
}: {
  mode: BriefFormMode;
  onSaved: (brief: ResearchBrief) => void;
  onClose: () => void;
}) {
  const notify = useNotify();
  const save = useSaveResearchBrief();
  const [baseline] = useState(() => initialInput(mode));
  const [form, setForm] = useState<ResearchBriefInput>(baseline);
  const errors = isApiError(save.error) ? save.error.errors : {};
  const general = save.isError && Object.keys(errors).length === 0;
  const dirty = (Object.keys(baseline) as (keyof ResearchBriefInput)[]).some(
    (key) => form[key] !== baseline[key],
  );
  const { blocker } = useLeaveGuard(dirty);
  const close = useCloseGuard(dirty, onClose);

  const title =
    mode.kind === "new"
      ? t.createTitle
      : mode.kind === "edit"
        ? t.editTitle
        : t.copyTitle;
  const set = (patch: Partial<ResearchBriefInput>) =>
    setForm({ ...form, ...patch });

  return (
    <Dialog
      title={title}
      description={t.description}
      onClose={close.requestClose}
      maxWidthClassName="max-w-xl"
    >
      <form
        className="flex flex-col gap-4"
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          save.mutate(
            {
              id: mode.kind === "edit" ? mode.brief.id : undefined,
              input: form,
            },
            {
              onSuccess: (saved) => {
                notify(t.saved);
                onSaved(saved);
              },
            },
          );
        }}
      >
        <TextField
          label={t.name}
          hint={t.nameHint}
          value={form.name}
          maxLength={80}
          required
          error={errors.name?.[0]}
          onChange={(event) => set({ name: event.target.value })}
        />
        <TextAreaField
          label={t.topics}
          hint={t.topicsHint}
          value={form.topics}
          maxLength={2000}
          rows={4}
          error={errors.topics?.[0]}
          onChange={(event) => set({ topics: event.target.value })}
        />
        <TextField
          label={t.count}
          hint={t.countHint}
          type="number"
          inputMode="numeric"
          min={1}
          max={10}
          value={form.count}
          error={errors.count?.[0]}
          onChange={(event) => set({ count: event.target.value })}
        />
        <TextField
          label={`${t.dateRange} ${common.optional}`}
          hint={t.dateRangeHint}
          value={form.dateRange}
          maxLength={200}
          error={errors.dateRange?.[0]}
          onChange={(event) => set({ dateRange: event.target.value })}
        />
        <TextAreaField
          label={`${t.delivered} ${common.optional}`}
          hint={t.deliveredHint}
          value={form.delivered}
          maxLength={4000}
          rows={4}
          error={errors.delivered?.[0]}
          onChange={(event) => set({ delivered: event.target.value })}
        />
        {general ? (
          <Alert variant="error" message={describeError(save.error)} />
        ) : null}
        <div className="flex flex-wrap justify-end gap-2">
          <Button variant="ghost" onClick={close.requestClose}>
            {common.cancel}
          </Button>
          <Button
            type="submit"
            loading={save.isPending}
            loadingLabel={common.saving}
          >
            {common.save}
          </Button>
        </div>
      </form>
      {close.asking ? (
        <DiscardDialog onKeep={close.keepEditing} onDiscard={close.discard} />
      ) : null}
      <LeaveGuard blocker={blocker} />
    </Dialog>
  );
}
