import { Pencil, Trash2 } from "lucide-react";
import { useState } from "react";
import { isApiError } from "@/core/api";
import { useNotify } from "@/core/notifications";
import { Alert, Button, ConfirmDialog, Dialog, TextField } from "@/core/ui";
import {
  useDeleteTaxonomy,
  useSaveTaxonomy,
  type TaxonomyInput,
} from "../../api/mutations";
import { useEditorialTaxonomy } from "../../api/queries";
import type { TaxonomyItem } from "../../api/schemas";
import { Chip } from "../../components/Chip";
import { EditorialShell } from "../../components/EditorialShell";
import { LoadError, LoadingState } from "../../components/Feedback";
import { DiscardDialog, LeaveGuard } from "../../components/LeaveGuard";
import { Section } from "../../components/Section";
import { compactButton } from "../../components/styles";
import { TextAreaField } from "../../components/TextAreaField";
import { describeError } from "../../lib/format";
import { useDocumentTitle } from "../../lib/useDocumentTitle";
import { useCloseGuard, useLeaveGuard } from "../../lib/useLeaveGuard";
import { agoraPermissions } from "../../permissions";
import { strings } from "../../strings";

const o = strings.editorial.organization;

type Editing = { kind: "categories" | "series"; item?: TaxonomyItem };
type Removing = { kind: "categories" | "series"; item: TaxonomyItem };

/** Temas (categorías) y series. El enlace de cada uno no cambia al renombrarlo. */
export function Component() {
  useDocumentTitle(strings.editorial.nav.organization);
  return (
    <EditorialShell
      permission={agoraPermissions.manage}
      title={strings.editorial.nav.organization}
      description={o.description}
    >
      <Body />
    </EditorialShell>
  );
}

function Body() {
  const notify = useNotify();
  const taxonomy = useEditorialTaxonomy();
  const remove = useDeleteTaxonomy();
  const [editing, setEditing] = useState<Editing | null>(null);
  const [removing, setRemoving] = useState<Removing | null>(null);

  if (taxonomy.isPending) return <LoadingState />;
  if (taxonomy.isError)
    return (
      <LoadError
        error={taxonomy.error}
        onRetry={() => void taxonomy.refetch()}
      />
    );

  const group = (
    kind: Editing["kind"],
    title: string,
    addLabel: string,
    items: TaxonomyItem[],
  ) => (
    <Section
      title={title}
      actions={
        <Button
          variant="secondary"
          className={compactButton}
          onClick={() => setEditing({ kind })}
        >
          {addLabel}
        </Button>
      }
    >
      {items.length === 0 ? (
        <p className="text-sm text-fg-secondary">{o.empty}</p>
      ) : null}
      <ul className="flex flex-col gap-2">
        {items.map((item) => (
          <li
            key={item.id}
            className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line px-3 py-2"
          >
            <span className="flex min-w-0 flex-col">
              <span className="flex flex-wrap items-center gap-2">
                <span className="font-semibold text-fg">{item.name}</span>
                {item.publishedCount === 0 ? <Chip>{o.hidden}</Chip> : null}
              </span>
              <span className="text-xs text-muted">
                {o.pieces(item.articleCount, item.publishedCount)} · /
                {item.slug}
              </span>
              {item.description ? (
                <span className="text-sm text-fg-secondary">
                  {item.description}
                </span>
              ) : null}
            </span>
            <span className="flex flex-wrap items-center gap-1">
              <Button
                variant="ghost"
                className={compactButton}
                onClick={() => setEditing({ kind, item })}
              >
                <Pencil aria-hidden="true" size={16} />
                {o.edit}
              </Button>
              {item.articleCount === 0 ? (
                <Button
                  variant="quietDanger"
                  className={compactButton}
                  onClick={() => setRemoving({ kind, item })}
                >
                  <Trash2 aria-hidden="true" size={16} />
                  {strings.editorial.common.delete}
                </Button>
              ) : null}
            </span>
          </li>
        ))}
      </ul>
    </Section>
  );

  return (
    <>
      {group(
        "categories",
        o.categories,
        o.newCategory,
        taxonomy.data.categories,
      )}
      {group("series", o.series, o.newSeries, taxonomy.data.series)}
      {editing ? (
        <TaxonomyDialog editing={editing} onClose={() => setEditing(null)} />
      ) : null}
      {removing ? (
        <ConfirmDialog
          title={
            removing.kind === "categories"
              ? o.deleteCategoryTitle
              : o.deleteSeriesTitle
          }
          message={`${removing.item.name}. ${o.deleteMessage}`}
          confirmLabel={strings.editorial.common.delete}
          cancelLabel={strings.editorial.common.cancel}
          pending={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            remove.mutate(
              { kind: removing.kind, id: removing.item.id },
              {
                onSuccess: () => {
                  notify(o.deleted);
                  setRemoving(null);
                },
                // Por ejemplo, alguien le asignó una pieza mientras tanto: el servidor lo rechaza y se explica.
                onError: (error) => {
                  notify(describeError(error), "error");
                  setRemoving(null);
                },
              },
            )
          }
        />
      ) : null}
    </>
  );
}

function TaxonomyDialog({
  editing,
  onClose,
}: {
  editing: Editing;
  onClose: () => void;
}) {
  const notify = useNotify();
  const save = useSaveTaxonomy();
  const { item, kind } = editing;
  const [form, setForm] = useState<TaxonomyInput>({
    name: item?.name ?? "",
    description: item?.description ?? "",
    sortOrder: item?.sortOrder.toString() ?? "0",
  });
  const errors = isApiError(save.error) ? save.error.errors : {};
  const general = save.isError && Object.keys(errors).length === 0;
  const dirty =
    form.name !== (item?.name ?? "") ||
    form.description !== (item?.description ?? "") ||
    form.sortOrder !== (item?.sortOrder.toString() ?? "0");
  const { blocker } = useLeaveGuard(dirty);
  const close = useCloseGuard(dirty, onClose);

  const title = item
    ? kind === "categories"
      ? o.editCategory
      : o.editSeries
    : kind === "categories"
      ? o.newCategory
      : o.newSeries;

  return (
    <Dialog title={title} onClose={close.requestClose}>
      <form
        className="flex flex-col gap-4"
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          save.mutate(
            { kind, id: item?.id, input: form },
            {
              onSuccess: () => {
                notify(o.saved);
                onClose();
              },
            },
          );
        }}
      >
        <TextField
          label={o.name}
          value={form.name}
          maxLength={kind === "categories" ? 80 : 100}
          required
          error={errors.name?.[0]}
          onChange={(event) => setForm({ ...form, name: event.target.value })}
        />
        <TextAreaField
          label={`${o.descriptionField} ${strings.editorial.common.optional}`}
          value={form.description}
          maxLength={300}
          rows={3}
          error={errors.description?.[0]}
          onChange={(event) =>
            setForm({ ...form, description: event.target.value })
          }
        />
        <TextField
          label={o.order}
          hint={o.orderHint}
          type="number"
          value={form.sortOrder}
          onChange={(event) =>
            setForm({ ...form, sortOrder: event.target.value })
          }
        />
        {general ? (
          <Alert variant="error" message={describeError(save.error)} />
        ) : null}
        <div className="flex flex-wrap justify-end gap-2">
          <Button variant="ghost" onClick={close.requestClose}>
            {strings.editorial.common.cancel}
          </Button>
          <Button
            type="submit"
            loading={save.isPending}
            loadingLabel={strings.editorial.common.saving}
          >
            {strings.editorial.common.save}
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
