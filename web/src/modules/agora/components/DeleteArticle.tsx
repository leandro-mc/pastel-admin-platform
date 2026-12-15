import { Trash2 } from "lucide-react";
import { useState } from "react";
import { isApiError } from "@/core/api";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { Alert, Button, Dialog } from "@/core/ui";
import { useDeleteArticle } from "../api/mutations";
import type { EditorialArticle } from "../api/schemas";
import { describeError } from "../lib/format";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";
import { Note } from "./Note";
import { Section } from "./Section";
import { compactButton } from "./styles";

const d = strings.editorial.editor.delete;

/**
 * Eliminar una pieza para siempre, aparte de «Archivar» (que retira de Ágora y se revierte). Solo para quien tiene
 * `agora.content.delete` (el servidor lo vuelve a exigir) y solo con borradores y archivadas: una publicada se despublica o
 * archiva antes. La confirmación dice qué se borra; `onDeleted` lleva a otra pantalla, porque la pieza ya no existe.
 */
export function DeleteArticle({
  article,
  onDeleted,
}: {
  article: EditorialArticle;
  onDeleted: () => void;
}) {
  const auth = useAuth();
  const notify = useNotify();
  const remove = useDeleteArticle();
  const [open, setOpen] = useState(false);
  const { detail } = article;

  if (!auth.hasPermission(agoraPermissions.contentDelete)) return null;

  const close = () => {
    if (remove.isPending) return;
    remove.reset();
    setOpen(false);
  };
  const finish = (message: string) => {
    notify(message);
    setOpen(false);
    onDeleted();
  };
  const confirm = () =>
    remove.mutate(detail.card.id, {
      onSuccess: () => finish(d.deleted),
      // Otra persona ya la eliminó: el resultado es el que se buscaba.
      onError: (error) => {
        if (isApiError(error) && error.isNotFound) finish(d.alreadyGone);
      },
    });

  const hasReviews =
    detail.corrections.length > 0 || detail.verifications.length > 0;

  return (
    <Section title={d.title} description={d.hint}>
      {article.status === "published" ? (
        <Note>{d.publishedNote}</Note>
      ) : (
        <div>
          <Button
            variant="danger"
            className={compactButton}
            onClick={() => setOpen(true)}
          >
            <Trash2 aria-hidden="true" size={16} />
            {d.action}
          </Button>
        </div>
      )}

      {open ? (
        <Dialog
          title={d.dialogTitle}
          description={d.dialogMessage(detail.card.title)}
          onClose={close}
        >
          <div className="flex flex-col gap-3 text-sm text-fg-secondary">
            <div>
              <p className="font-semibold text-fg">{d.willDelete}</p>
              <ul className="mt-1 list-disc space-y-0.5 pl-5">
                <li>{d.content(detail.sources.length)}</li>
                {hasReviews ? (
                  <li>
                    {d.reviews(
                      detail.corrections.length,
                      detail.verifications.length,
                    )}
                  </li>
                ) : null}
                <li>{d.people}</li>
              </ul>
            </div>
            <p>{d.kept}</p>
            <p>{d.archiveInstead}</p>
            {remove.isError ? (
              <Alert variant="error" message={describeError(remove.error)} />
            ) : null}
          </div>
          <div className="flex flex-wrap justify-end gap-3">
            <Button
              variant="secondary"
              onClick={close}
              disabled={remove.isPending}
            >
              {strings.editorial.common.cancel}
            </Button>
            <Button
              variant="danger"
              onClick={confirm}
              loading={remove.isPending}
              loadingLabel={d.deleting}
            >
              {d.confirm}
            </Button>
          </div>
        </Dialog>
      ) : null}
    </Section>
  );
}
