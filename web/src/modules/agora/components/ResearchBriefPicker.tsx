import { Copy, Pencil, Trash2 } from "lucide-react";
import { useId, useState } from "react";
import { useNotify } from "@/core/notifications";
import { Button, ConfirmDialog, Dialog } from "@/core/ui";
import { inputClass, labelClass } from "@/core/ui/styles";
import { useDeleteResearchBrief } from "../api/mutations";
import { useResearchBriefs } from "../api/queries";
import type { BriefKind, ResearchBrief } from "../api/schemas";
import { briefKinds } from "../lib/briefKinds";
import { describeError, formatDate } from "../lib/format";
import { strings } from "../strings";
import { Chip } from "./Chip";
import { LoadError, LoadingState } from "./Feedback";
import { compactButton } from "./styles";

/** Sin tildes ni mayúsculas, para que «investigacion» encuentre «Investigación». */
const fold = (text: string): string =>
  text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

/** Lista de instrucciones guardadas con buscador: elegir una, editarla, copiarla o eliminarla. */
export function ResearchBriefPicker({
  kind = "research",
  selectedId,
  onUse,
  onEdit,
  onCopy,
  onClose,
}: {
  kind?: BriefKind;
  selectedId: string | null;
  onUse: (brief: ResearchBrief) => void;
  onEdit: (brief: ResearchBrief) => void;
  onCopy: (brief: ResearchBrief) => void;
  onClose: () => void;
}) {
  const t = briefKinds[kind].texts.picker;
  const notify = useNotify();
  const briefs = useResearchBriefs(kind);
  const remove = useDeleteResearchBrief();
  const searchId = useId();
  const [query, setQuery] = useState("");
  const [removing, setRemoving] = useState<ResearchBrief | null>(null);

  const wanted = fold(query.trim());
  const matches =
    briefs.data?.filter(
      (brief) =>
        wanted === "" || fold(`${brief.name} ${brief.topics}`).includes(wanted),
    ) ?? [];

  return (
    <Dialog
      title={t.title}
      description={t.description}
      onClose={onClose}
      maxWidthClassName="max-w-2xl"
    >
      <div className="flex flex-col gap-1.5">
        <label htmlFor={searchId} className={labelClass}>
          {t.searchLabel}
        </label>
        <input
          id={searchId}
          type="search"
          value={query}
          placeholder={t.searchPlaceholder}
          onChange={(event) => setQuery(event.target.value)}
          className={inputClass}
        />
      </div>

      {briefs.isPending ? <LoadingState /> : null}
      {briefs.isError ? (
        <LoadError error={briefs.error} onRetry={() => void briefs.refetch()} />
      ) : null}
      {briefs.data && briefs.data.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t.empty}</p>
      ) : null}
      {briefs.data && briefs.data.length > 0 && matches.length === 0 ? (
        <p className="text-sm text-fg-secondary">{t.noMatches}</p>
      ) : null}

      <ul className="flex flex-col gap-2">
        {matches.map((brief) => (
          <li
            key={brief.id}
            className="flex flex-col gap-1.5 rounded-lg border border-line px-3 py-2"
          >
            <div className="flex flex-wrap items-center gap-2">
              <span className="min-w-0 font-semibold text-fg">
                {brief.name}
              </span>
              {brief.id === selectedId ? (
                <Chip tone="accent">{t.inUse}</Chip>
              ) : null}
            </div>
            <p className="line-clamp-2 text-sm whitespace-pre-line text-fg-secondary">
              {brief.topics}
            </p>
            <p className="text-xs text-muted">
              {t.meta(brief.count, formatDate(brief.updatedAt))}
            </p>
            <div className="flex flex-wrap items-center gap-1">
              <Button
                variant="primary"
                className={compactButton}
                onClick={() => onUse(brief)}
              >
                {t.use}
              </Button>
              <Button
                variant="ghost"
                className={compactButton}
                onClick={() => onEdit(brief)}
              >
                <Pencil aria-hidden="true" size={16} />
                {t.edit}
              </Button>
              <Button
                variant="ghost"
                className={compactButton}
                onClick={() => onCopy(brief)}
              >
                <Copy aria-hidden="true" size={16} />
                {t.copy}
              </Button>
              <Button
                variant="quietDanger"
                className={compactButton}
                onClick={() => setRemoving(brief)}
              >
                <Trash2 aria-hidden="true" size={16} />
                {t.delete}
              </Button>
            </div>
          </li>
        ))}
      </ul>

      {removing ? (
        <ConfirmDialog
          title={t.deleteTitle}
          message={t.deleteMessage(removing.name)}
          confirmLabel={t.delete}
          cancelLabel={strings.editorial.common.cancel}
          pending={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            remove.mutate(removing.id, {
              onSuccess: () => {
                notify(t.deleted);
                setRemoving(null);
              },
              onError: (error) => {
                notify(describeError(error), "error");
                setRemoving(null);
              },
            })
          }
        />
      ) : null}
    </Dialog>
  );
}
