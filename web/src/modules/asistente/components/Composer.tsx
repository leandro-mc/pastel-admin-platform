import { SendHorizontal, Square } from "lucide-react";
import { useLayoutEffect, type KeyboardEvent, type RefObject } from "react";
import { Button } from "@/core/ui";
import { MAX_MESSAGE_CHARS } from "../paths";
import { strings } from "../strings";

const MAX_HEIGHT_PX = 192;
const COUNTER_FROM = 7000;

type Props = {
  draft: string;
  onDraft: (text: string) => void;
  onSend: () => void;
  onStop: () => void;
  streaming: boolean;
  provider: string | null;
  inputRef: RefObject<HTMLTextAreaElement | null>;
  /** Poco espacio visible (teclado abierto): sin la nota de privacidad ni el recordatorio de atajos. */
  compact?: boolean;
};

/**
 * Compositor: Enter envía, Mayús + Enter agrega un salto de línea. Mientras el asistente responde el envío queda
 * deshabilitado y el botón pasa a «Detener» (aborta la petición); el campo sigue editable para ir preparando el siguiente.
 */
export function Composer({
  draft,
  onDraft,
  onSend,
  onStop,
  streaming,
  provider,
  inputRef,
  compact = false,
}: Props) {
  const t = strings.composer;
  const canSend = draft.trim().length > 0 && !streaming;

  useLayoutEffect(() => {
    const area = inputRef.current;
    if (!area) return;
    area.style.height = "auto";
    area.style.height = `${Math.min(area.scrollHeight, MAX_HEIGHT_PX)}px`;
  }, [draft, inputRef]);

  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (
      event.key !== "Enter" ||
      event.shiftKey ||
      event.nativeEvent.isComposing
    )
      return;
    event.preventDefault();
    if (canSend) onSend();
  };

  return (
    <div className="flex flex-col gap-1.5">
      <div className="flex items-end gap-2 rounded-2xl border border-line-strong bg-surface p-2 focus-within:ring-3 focus-within:ring-accent-strong/45">
        <label htmlFor="asistente-composer" className="sr-only">
          {t.label}
        </label>
        <textarea
          id="asistente-composer"
          ref={inputRef}
          value={draft}
          rows={1}
          maxLength={MAX_MESSAGE_CHARS}
          placeholder={t.placeholder}
          onChange={(event) => onDraft(event.target.value)}
          onKeyDown={onKeyDown}
          className="max-h-48 min-h-11 flex-1 resize-none bg-transparent px-2 py-2.5 text-base text-fg outline-none placeholder:text-muted"
        />
        {streaming ? (
          <Button variant="secondary" onClick={onStop}>
            <Square aria-hidden="true" className="size-4 fill-current" />
            <span className="max-sm:sr-only">{t.stop}</span>
          </Button>
        ) : (
          <Button onClick={onSend} disabled={!canSend}>
            <SendHorizontal aria-hidden="true" className="size-4" />
            <span className="max-sm:sr-only">{t.send}</span>
          </Button>
        )}
      </div>
      {compact && draft.length < COUNTER_FROM ? null : (
        <p className="flex flex-wrap justify-between gap-x-3 px-1 text-xs text-muted">
          {compact ? null : <span>{t.privacy(provider)}</span>}
          {draft.length >= COUNTER_FROM ? (
            <span aria-live="polite">
              {t.counter(draft.length, MAX_MESSAGE_CHARS)}
            </span>
          ) : (
            <span className="max-sm:hidden">{t.hint}</span>
          )}
        </p>
      )}
    </div>
  );
}
