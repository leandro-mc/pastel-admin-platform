import { memo } from "react";
import { Markdown } from "../markdown/Markdown";
import type { ToolPart } from "../api/schemas";
import type { ChatMessage } from "../state/chatTypes";
import { strings } from "../strings";
import { ConfirmCard } from "./ConfirmCard";
import { ToolCard } from "./ToolCard";

type Props = {
  message: ChatMessage;
  /** Conversación abierta (con ella se piden los datos de un paso); `null` si todavía no existe. */
  conversationId: string | null;
  /** Un flujo está en curso: bloquea decidir y deshacer hasta que termine. */
  locked: boolean;
  /** Confirmaciones que ya estaban al abrir la conversación (no reciben el foco). */
  known: ReadonlySet<string>;
  onDecide: (actionId: string, decision: "approve" | "reject") => void;
  onUndo: (toolCallId: string) => void;
};

type Group =
  | { type: "text"; key: string; part: { text: string } }
  | { type: "confirm"; key: string; part: ToolPart }
  | { type: "steps"; key: string; parts: ToolPart[] };

/** Los pasos que van seguidos se agrupan (menos separación entre ellos); una confirmación pendiente siempre va aparte. */
function groupParts(parts: ChatMessage["parts"]): Group[] {
  const groups: Group[] = [];
  parts.forEach((part, index) => {
    if (part.type === "text") {
      groups.push({ type: "text", key: `text-${index}`, part });
      return;
    }
    if (part.status === "pending_confirmation") {
      groups.push({ type: "confirm", key: part.toolCallId, part });
      return;
    }
    const last = groups[groups.length - 1];
    if (last?.type === "steps") last.parts.push(part);
    else
      groups.push({
        type: "steps",
        key: `steps-${part.toolCallId}`,
        parts: [part],
      });
  });
  return groups;
}

/** Un mensaje: la persona en una burbuja de texto plano; el asistente con texto enriquecido y tarjetas de herramienta. */
export const MessageView = memo(function MessageView({
  message,
  conversationId,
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
      {groupParts(message.parts).map((group) => {
        if (group.type === "text")
          return group.part.text.trim() ? (
            <Markdown key={group.key} text={group.part.text} />
          ) : null;
        if (group.type === "confirm")
          return (
            <ConfirmCard
              key={group.key}
              part={group.part}
              locked={locked}
              focusOnMount={!known.has(group.part.actionId ?? "")}
              onDecide={onDecide}
            />
          );
        return (
          <div key={group.key} className="flex flex-col gap-1.5">
            {group.parts.map((part) => (
              <ToolCard
                key={part.toolCallId}
                part={part}
                conversationId={conversationId}
                busy={locked}
                onUndo={onUndo}
              />
            ))}
          </div>
        );
      })}
    </li>
  );
});
