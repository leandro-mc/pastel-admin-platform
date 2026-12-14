import { Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { useNotify } from "@/core/notifications";
import { Badge, Button, ConfirmDialog, StateView } from "@/core/ui";
import { useDeleteConversation } from "../api/mutations";
import type { useConversations } from "../api/queries";
import type { ConversationSummary } from "../api/schemas";
import { ALL_SCOPE, SELECTED_PARAM } from "../paths";
import { toChatError } from "../state/errors";
import { formatWhen } from "../state/format";
import { useAppName } from "../state/useAppName";
import { strings } from "../strings";

type Props = {
  query: ReturnType<typeof useConversations>;
  /** Alcance de la pantalla: en la global, cada conversación muestra a qué app está limitada. */
  scope: string;
  selected: string | null;
  onNew: () => void;
  onDeleted: (id: string) => void;
};

function Row({
  item,
  selected,
  showScope,
  onAskDelete,
}: {
  item: ConversationSummary;
  selected: boolean;
  showScope: boolean;
  onAskDelete: (item: ConversationSummary) => void;
}) {
  const appName = useAppName();
  const title = item.title || strings.list.untitled;
  return (
    <li className="flex items-stretch gap-1">
      <Link
        to={{ search: `?${SELECTED_PARAM}=${encodeURIComponent(item.id)}` }}
        aria-current={selected ? "page" : undefined}
        className={`flex min-h-11 min-w-0 flex-1 flex-col justify-center rounded-xl px-3 py-2 text-left hover:bg-accent-soft focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none ${selected ? "bg-accent-soft font-medium" : ""}`}
      >
        <span className="truncate text-sm text-fg">{title}</span>
        <span className="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted">
          <span>{formatWhen(item.updatedAt)}</span>
          {showScope && item.scope !== ALL_SCOPE ? (
            <span>{strings.scope.only(appName(item.scope))}</span>
          ) : null}
          {item.pendingActions > 0 ? (
            <Badge variant="warning">{strings.list.pending}</Badge>
          ) : null}
        </span>
      </Link>
      <button
        type="button"
        aria-label={strings.list.delete(title)}
        onClick={() => onAskDelete(item)}
        className="inline-grid size-11 shrink-0 place-items-center self-center rounded-xl text-muted hover:bg-danger-soft hover:text-danger focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
      >
        <Trash2 aria-hidden="true" className="size-4" />
      </button>
    </li>
  );
}

/** Conversaciones de la persona (más recientes primero) con «Nueva conversación» y eliminar con confirmación. */
export function ConversationList({
  query,
  scope,
  selected,
  onNew,
  onDeleted,
}: Props) {
  const [asking, setAsking] = useState<ConversationSummary | null>(null);
  const remove = useDeleteConversation();
  const notify = useNotify();
  const items = query.data?.pages.flatMap((page) => page.items) ?? [];
  const t = strings.list;

  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-sm font-semibold text-fg">{t.title}</h2>
        <Button variant="tonal" className="grow" onClick={onNew}>
          <Plus aria-hidden="true" className="size-4" />
          {t.new}
        </Button>
      </div>
      {query.isPending ? (
        <p role="status" className="px-1 text-sm text-muted">
          {strings.loading}
        </p>
      ) : query.isError ? (
        <StateView
          status="error"
          title={t.loadFailed}
          action={
            <Button onClick={() => void query.refetch()}>
              {strings.retry}
            </Button>
          }
        />
      ) : items.length === 0 ? (
        <p className="px-1 text-sm text-muted">{t.empty}</p>
      ) : (
        <ul className="flex flex-col gap-0.5">
          {items.map((item) => (
            <Row
              key={item.id}
              item={item}
              selected={item.id === selected}
              showScope={scope === ALL_SCOPE}
              onAskDelete={setAsking}
            />
          ))}
        </ul>
      )}
      {query.hasNextPage ? (
        <Button
          variant="secondary"
          loading={query.isFetchingNextPage}
          onClick={() => void query.fetchNextPage()}
        >
          {t.more}
        </Button>
      ) : null}
      {asking ? (
        <ConfirmDialog
          title={strings.conversation.deleteTitle}
          message={strings.conversation.deleteMessage}
          confirmLabel={strings.conversation.deleteConfirm}
          cancelLabel={strings.conversation.cancel}
          pendingLabel={strings.conversation.deleting}
          pending={remove.isPending}
          onClose={() => setAsking(null)}
          onConfirm={() =>
            remove.mutate(asking.id, {
              onSuccess: () => {
                onDeleted(asking.id);
                setAsking(null);
                notify(strings.conversation.deleted);
              },
              onError: (error) => {
                setAsking(null);
                notify(toChatError(error).message, "error");
              },
            })
          }
        />
      ) : null}
    </div>
  );
}
