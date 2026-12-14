import { ChevronLeft, Pencil, Trash2 } from "lucide-react";
import { useState } from "react";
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
  onOpenList: () => void;
  onRenamed: (title: string) => void;
  onDeleted: () => void;
};

/** Título de la conversación con renombrar y eliminar (con confirmación). En teléfono, vuelve a la lista. */
export function ChatHeader({
  title,
  conversationId,
  onOpenList,
  onRenamed,
  onDeleted,
}: Props) {
  const t = strings.conversation;
  const [dialog, setDialog] = useState<"rename" | "delete" | null>(null);
  const rename = useRenameConversation();
  const remove = useDeleteConversation();
  const notify = useNotify();

  return (
    <div className="flex flex-wrap items-center gap-1 border-b border-line pb-2 md:flex-nowrap">
      <button
        type="button"
        onClick={onOpenList}
        className="inline-flex min-h-11 items-center gap-1 rounded-xl pr-2 text-sm font-medium text-accent-strong hover:bg-accent-soft focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none max-md:mr-auto md:hidden"
      >
        <ChevronLeft aria-hidden="true" className="size-5" />
        {strings.list.title}
      </button>
      <h2 className="px-1 font-semibold text-fg max-md:order-last max-md:line-clamp-2 max-md:basis-full md:min-w-0 md:flex-1 md:truncate">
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
