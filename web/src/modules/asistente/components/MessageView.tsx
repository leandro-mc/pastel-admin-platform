import { memo } from "react";
import { Markdown } from "../markdown/Markdown";
import type { ChatMessage } from "../state/chatTypes";
import { strings } from "../strings";
import { ConfirmCard } from "./ConfirmCard";
import { ToolCard } from "./ToolCard";

type Props = {
  message: ChatMessage;
  /** Un flujo está en curso: bloquea decidir y deshacer hasta que termine. */
  locked: boolean;
  /** Confirmaciones que ya estaban al abrir la conversación (no reciben el foco). */
  known: ReadonlySet<string>;
  onDecide: (actionId: string, decision: "approve" | "reject") => void;
  onUndo: (toolCallId: string) => void;
};

/** Un mensaje: la persona en una burbuja de texto plano; el asistente con texto enriquecido y tarjetas de herramienta. */
export const MessageView = memo(function MessageView({
  message,
  locked,
  known,
  onDecide,
  onUndo,
}: Props) {
  const t = strings.thread;
  if (message.role === "user") {
    const text = message.parts
      .map((p) => (p.type === "text" ? p.text : ""))
      .join("");
    return (
      <li className="flex justify-end">
        <p className="max-w-[88%] rounded-2xl rounded-br-md bg-accent-soft px-4 py-2.5 break-words whitespace-pre-wrap text-fg">
          <span className="sr-only">{t.you}: </span>
          {text}
        </p>
      </li>
    );
  }
  return (
    <li className="flex max-w-3xl flex-col gap-3">
      <span className="sr-only">{t.assistant}:</span>
      {message.parts.map((part, index) => {
        if (part.type === "text")
          return part.text.trim() ? (
            <Markdown key={index} text={part.text} />
          ) : null;
        return part.status === "pending_confirmation" ? (
          <ConfirmCard
            key={part.toolCallId}
            part={part}
            locked={locked}
            focusOnMount={!known.has(part.actionId ?? "")}
            onDecide={onDecide}
          />
        ) : (
          <ToolCard
            key={part.toolCallId}
            part={part}
            busy={locked}
            onUndo={onUndo}
          />
        );
      })}
    </li>
  );
});
