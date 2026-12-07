import { useState } from "react";
import { isApiError } from "@/core/api";
import { useNotify } from "@/core/notifications";
import { Alert, Button, SelectField, TextField } from "@/core/ui";
import { useReassignArchived } from "../api/mutations";
import type { EditorialArticle, TaxonomyItem } from "../api/schemas";
import { describeError } from "../lib/format";
import { useLeaveGuard } from "../lib/useLeaveGuard";
import { strings } from "../strings";
import { LeaveGuard } from "./LeaveGuard";
import { Section } from "./Section";
import { compactButton } from "./styles";

const e = strings.editorial.editor;

/**
 * Una pieza archivada no se edita, pero sí puede cambiar de tema y de serie: así se libera un tema o una serie que ya no se
 * usa (solo se eliminan vacíos). No cambia el contenido, así que el sello y las verificaciones siguen igual.
 */
export function RelocateArchived({
  article,
  categories,
  series,
}: {
  article: EditorialArticle;
  categories: TaxonomyItem[];
  series: TaxonomyItem[];
}) {
  const notify = useNotify();
  const save = useReassignArchived();
  const current = {
    categoryId: article.categoryId,
    seriesId: article.seriesId ?? "",
    seriesOrder: article.detail.card.seriesOrder?.toString() ?? "",
  };
  const [form, setForm] = useState(current);
  const dirty =
    form.categoryId !== current.categoryId ||
    form.seriesId !== current.seriesId ||
    (form.seriesId !== "" && form.seriesOrder !== current.seriesOrder);
  const { blocker } = useLeaveGuard(dirty);

  const errors = isApiError(save.error) ? save.error.errors : {};
  const general = save.isError && Object.keys(errors).length === 0;

  return (
    <Section title={e.relocateTitle} description={e.relocateHint}>
      <form
        className="flex flex-col gap-3"
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          save.mutate(
            { id: article.detail.card.id, version: article.version, ...form },
            { onSuccess: () => notify(e.relocated) },
          );
        }}
      >
        <SelectField
          label={e.category}
          placeholder={e.categoryPlaceholder}
          value={form.categoryId}
          required
          error={errors.categoryId?.[0]}
          options={categories.map((category) => ({
            value: category.id,
            label: category.name,
          }))}
          onChange={(event) =>
            setForm({ ...form, categoryId: event.target.value })
          }
        />
        <SelectField
          label={`${e.series} ${strings.editorial.common.optional}`}
          value={form.seriesId}
          error={errors.seriesId?.[0]}
          options={[
            { value: "", label: strings.editorial.common.none },
            ...series.map((item) => ({ value: item.id, label: item.name })),
          ]}
          onChange={(event) =>
            setForm({ ...form, seriesId: event.target.value })
          }
        />
        <TextField
          label={e.seriesOrder}
          type="number"
          min={1}
          value={form.seriesOrder}
          disabled={form.seriesId === ""}
          error={errors.seriesOrder?.[0]}
          onChange={(event) =>
            setForm({ ...form, seriesOrder: event.target.value })
          }
        />
        {general ? (
          <Alert variant="error" message={describeError(save.error)} />
        ) : null}
        <div>
          <Button
            type="submit"
            className={compactButton}
            disabled={!dirty}
            loading={save.isPending}
            loadingLabel={strings.editorial.common.saving}
          >
            {e.relocateSave}
          </Button>
        </div>
      </form>
      <LeaveGuard blocker={blocker} />
    </Section>
  );
}
