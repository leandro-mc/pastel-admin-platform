import { ArrowDown } from "lucide-react";
import { useCallback, useEffect, useRef, useState } from "react";
import { Button } from "@/core/ui";
import type { ConversationDetail, Settings } from "../api/schemas";
import { ALL_SCOPE } from "../paths";
import { lastAssistantText } from "../state/chatMessages";
import { useChatStream } from "../state/useChatStream";
import { useKeyboardInset } from "../state/useKeyboardInset";
import { useStickToBottom } from "../state/useStickToBottom";
import { strings } from "../strings";
import { ChatHeader } from "./ChatHeader";
import { Composer } from "./Composer";
import { EmptyChat } from "./EmptyChat";
import { MessageView } from "./MessageView";
import { NotConfigured } from "./NotConfigured";
import { ThreadNotices } from "./ThreadNotices";

type Props = {
  /** Alcance con el que se crea la conversación (y con el que se muestran los ejemplos). */
  scope: string;
  conversationId: string | null;
  initial?: ConversationDetail;
  settings: Settings | undefined;
  onCreated: (id: string) => void;
  onDeleted: () => void;
  onOpenList: () => void;
};

function providerLabel(settings: Settings | undefined): string | null {
  if (!settings?.configured) return null;
  return (
    settings.providers.find((p) => p.id === settings.provider)?.label ?? null
  );
}

/**
 * Una conversación: encabezado, mensajes, avisos y compositor. Se monta con `key` propia, así que cambiar de conversación
 * reinicia el estado. Se desplaza con la página (como todo el shell) y el compositor queda pegado abajo.
 */
export function ChatSession({
  scope,
  conversationId,
  initial,
  settings,
  onCreated,
  onDeleted,
  onOpenList,
}: Props) {
  const chat = useChatStream({ conversationId, scope, initial, onCreated });
  const { state } = chat;
  const [draft, setDraft] = useState("");
  const input = useRef<HTMLTextAreaElement>(null);
  const draftRef = useRef(draft);
  const [announcement, setAnnouncement] = useState("");
  const known = useRef<ReadonlySet<string>>(
    new Set(
      initial?.messages.flatMap((m) =>
        m.parts.flatMap((p) =>
          p.type === "tool" && p.actionId ? [p.actionId] : [],
        ),
      ),
    ),
  );
  const scroll = useStickToBottom(state.messages);
  // Al abrir o cerrar el teclado cambia el espacio visible: si estaba al final, sigue al final.
  const { keep } = scroll;
  const onKeyboard = useCallback(() => requestAnimationFrame(keep), [keep]);
  const keyboard = useKeyboardInset(onKeyboard);
  const streaming = state.phase === "streaming";
  const configured = settings?.configured !== false;

  useEffect(() => {
    draftRef.current = draft;
  }, [draft]);

  // Al abrir una conversación existente se muestra desde el final.
  useEffect(() => {
    if (initial) scroll.toEnd();
    // Solo al montar.
  }, []);

  // Avisos para lector de pantalla: la respuesta completa al terminar y la confirmación cuando aparece.
  const wasStreaming = useRef(false);
  useEffect(() => {
    if (wasStreaming.current && !streaming) {
      const pending = state.messages
        .flatMap((m) => m.parts)
        .find((p) => p.type === "tool" && p.status === "pending_confirmation");
      const text = lastAssistantText(state.messages);
      setAnnouncement(
        pending && pending.type === "tool"
          ? strings.thread.needsConfirmation(pending.label)
          : text
            ? strings.thread.reply(text.slice(0, 600))
            : strings.thread.done,
      );
    } else if (streaming) setAnnouncement(strings.thread.typing);
    wasStreaming.current = streaming;
  }, [streaming, state.messages]);

  const send = useCallback(async () => {
    const text = draftRef.current.trim();
    if (!text) return;
    setDraft("");
    scroll.follow();
    const opened = await chat.send(text);
    // Si el servidor no aceptó el mensaje (sin configurar, límite, red…), la persona no pierde lo que escribió.
    if (!opened && !draftRef.current) setDraft(text);
    input.current?.focus();
  }, [chat, scroll]);

  const pick = useCallback((text: string) => {
    setDraft(text);
    input.current?.focus();
  }, []);

  const title = state.title || strings.list.untitled;
  const empty = state.messages.length === 0;

  return (
    <div className="flex min-h-0 w-full flex-1 flex-col gap-3">
      <ChatHeader
        title={title}
        conversationId={conversationId}
        onOpenList={onOpenList}
        onRenamed={chat.setTitle}
        onDeleted={onDeleted}
      />
      <div ref={scroll.root} className="flex flex-1 flex-col gap-4">
        {empty && !streaming ? (
          configured ? (
            <EmptyChat scope={scope || ALL_SCOPE} onPick={pick} />
          ) : (
            <NotConfigured />
          )
        ) : (
          <ul
            role="log"
            aria-label={strings.thread.label}
            aria-live="off"
            className="flex flex-col gap-4"
          >
            {state.messages.map((message) => (
              <MessageView
                key={message.key}
                message={message}
                conversationId={conversationId}
                locked={streaming}
                known={known.current}
                onDecide={chat.decide}
                onUndo={chat.undo}
              />
            ))}
          </ul>
        )}
        <ThreadNotices state={state} />
      </div>
      <p role="status" aria-live="polite" className="sr-only">
        {announcement}
      </p>
      {/* Pegado abajo: sobre la barra inferior del shell o, con el teclado del móvil abierto, justo sobre el teclado (que tapa esa barra). */}
      <div
        className="sticky bottom-[calc(var(--shell-bottomnav-height)+env(safe-area-inset-bottom))] z-20 -mx-1 bg-app px-1 pt-2 pb-2 lg:bottom-0"
        style={keyboard.covered ? { bottom: keyboard.gap } : undefined}
      >
        {scroll.away ? (
          <div className="pointer-events-none absolute inset-x-0 bottom-full flex justify-center pb-2">
            <Button
              variant="secondary"
              className="pointer-events-auto shadow-sm"
              onClick={() => scroll.toEnd(true)}
            >
              <ArrowDown aria-hidden="true" className="size-4" />
              {strings.thread.toEnd}
            </Button>
          </div>
        ) : null}
        {configured ? (
          <Composer
            draft={draft}
            onDraft={setDraft}
            onSend={() => void send()}
            onStop={chat.stop}
            streaming={streaming}
            provider={providerLabel(settings)}
            inputRef={input}
            compact={keyboard.covered || keyboard.short}
          />
        ) : null}
      </div>
    </div>
  );
}
