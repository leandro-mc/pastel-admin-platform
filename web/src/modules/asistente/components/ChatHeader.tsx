import { Pencil, Trash2 } from "lucide-react";
import { useState } from "react";
import { useCrumbLabel } from "@/core/crumbs";
import { useNotify } from "@/core/notifications";
import { Button, ConfirmDialog } from "@/core/ui";
import { useDeleteConversation, useRenameConversation } from "../api/mutations";
import { toChatError } from "../state/errors";
import { strings } from "../strings";
import { RenameDialog } from "./RenameDialog";

type Props = {
  title: string;
  /** Sin id la conversación aún no existe: no hay qué renombrar ni eliminar. */
  conversationId: string | null;
  onRenamed: (title: string) => void;
  onDeleted: () => void;
};

/**
 * Título de la conversación con renombrar y eliminar (con confirmación). El título también es la última miga del shell; volver
 * a la lista es el «volver» del shell, no un botón propio.
 */
export function ChatHeader({
  title,
  conversationId,
  onRenamed,
  onDeleted,
}: Props) {
  const t = strings.conversation;
  const [dialog, setDialog] = useState<"rename" | "delete" | null>(null);
  const rename = useRenameConversation();
  const remove = useDeleteConversation();
  const notify = useNotify();
  // Una conversación sin crear aún conserva la miga fija «Nueva conversación».
  useCrumbLabel(conversationId ? title : undefined);

  return (
    <div className="flex items-center gap-1 border-b border-line pb-2">
      <h2 className="line-clamp-2 min-w-0 flex-1 px-1 font-semibold break-words text-fg md:truncate">
        {title}
      </h2>
      {conversationId ? (
        <>
          <Button variant="ghost" onClick={() => setDialog("rename")}>
            <Pencil aria-hidden="true" className="size-4" />
            <span className="max-sm:sr-only">{t.rename}</span>
          </Button>
          <Button variant="quietDanger" onClick={() => setDialog("delete")}>
            <Trash2 aria-hidden="true" className="size-4" />
            <span className="max-sm:sr-only">{t.delete}</span>
          </Button>
        </>
      ) : null}
      {dialog === "rename" && conversationId ? (
        <RenameDialog
          title={title}
          pending={rename.isPending}
          error={rename.isError ? toChatError(rename.error).message : undefined}
          onClose={() => setDialog(null)}
          onSave={(next) =>
            rename.mutate(
              { id: conversationId, title: next },
              {
                onSuccess: () => {
                  onRenamed(next);
                  setDialog(null);
                  notify(t.renamed);
                },
              },
            )
          }
        />
      ) : null}
      {dialog === "delete" && conversationId ? (
        <ConfirmDialog
          title={t.deleteTitle}
          message={t.deleteMessage}
          confirmLabel={t.deleteConfirm}
          cancelLabel={t.cancel}
          pendingLabel={t.deleting}
          pending={remove.isPending}
          onClose={() => setDialog(null)}
          onConfirm={() =>
            remove.mutate(conversationId, {
              onSuccess: () => {
                setDialog(null);
                notify(t.deleted);
                onDeleted();
              },
              onError: (error) => {
                setDialog(null);
                notify(toChatError(error).message, "error");
              },
            })
          }
        />
      ) : null}
    </div>
  );
}
