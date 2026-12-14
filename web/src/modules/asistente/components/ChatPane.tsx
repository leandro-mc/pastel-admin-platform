import { useEffect, useState } from "react";
import { isApiError } from "@/core/api";
import { Button, StateView } from "@/core/ui";
import { useConversation } from "../api/queries";
import type { Settings } from "../api/schemas";
import { strings } from "../strings";
import { ChatSession } from "./ChatSession";

type Props = {
  /** Id de la conversación abierta; `null` es una conversación por empezar. */
  selected: string | null;
  /** Cambia cada vez que la persona pide «Nueva conversación»: reinicia la que estaba por empezar. */
  freshToken: number;
  scope: string;
  settings: Settings | undefined;
  onCreated: (id: string) => void;
  onDeleted: () => void;
  onOpenList: () => void;
  onStartNew: () => void;
};

/**
 * Abre la conversación elegida: trae sus mensajes del servidor y monta la sesión (con `key`, así cambiar de conversación la
 * reinicia). Una conversación recién creada con el primer mensaje conserva su sesión —y el flujo en curso— aunque la
 * dirección pase de «nueva» a su id.
 */
export function ChatPane({
  selected,
  freshToken,
  scope,
  settings,
  onCreated,
  onDeleted,
  onOpenList,
  onStartNew,
}: Props) {
  const [adopted, setAdopted] = useState<{ id: string; key: string } | null>(
    null,
  );
  const query = useConversation(adopted?.id === selected ? null : selected);

  // La sesión «adoptada» vale solo mientras se sigue en esa conversación: al pedir una nueva o abrir otra, se suelta.
  useEffect(() => {
    setAdopted(null);
  }, [freshToken]);
  useEffect(() => {
    if (adopted && selected !== null && selected !== adopted.id)
      setAdopted(null);
  }, [adopted, selected]);
  const common = { scope, settings, onDeleted, onOpenList };

  if (selected === null || adopted?.id === selected) {
    const key = adopted?.id === selected ? adopted.key : `new-${freshToken}`;
    return (
      <ChatSession
        key={key}
        {...common}
        conversationId={selected}
        onCreated={(id) => {
          // Primero se recuerda la sesión y luego cambia la dirección: así no se vuelve a montar a mitad del flujo.
          setAdopted({ id, key });
          onCreated(id);
        }}
      />
    );
  }

  if (query.isPending)
    return <StateView status="loading" title={strings.loading} />;
  if (query.isError || !query.data) {
    const missing = isApiError(query.error) && query.error.isNotFound;
    return (
      <StateView
        status="error"
        title={
          missing
            ? strings.conversation.notFound
            : strings.conversation.loadFailed
        }
        action={
          missing ? (
            <Button onClick={onStartNew}>{strings.list.new}</Button>
          ) : (
            <Button onClick={() => void query.refetch()}>
              {strings.retry}
            </Button>
          )
        }
      />
    );
  }
  return (
    <ChatSession
      key={selected}
      {...common}
      conversationId={selected}
      initial={query.data}
      onCreated={onCreated}
    />
  );
}
