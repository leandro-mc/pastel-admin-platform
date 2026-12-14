import { z } from "zod";
import type { RawSseEvent } from "./sse";

/** Eventos del flujo del chat (tabla «Flujo SSE» de `src/Modules/Asistente/MODULE.md`). */

const outcome = z.enum(["ok", "error", "denied"]);
const count = z
  .union([z.number(), z.array(z.unknown())])
  .transform((value) => (typeof value === "number" ? value : value.length));

const tag =
  <T extends string>(type: T) =>
  <S extends z.ZodRawShape>(shape: S) =>
    z.object(shape).transform((data) => ({ type, ...data }));

const toolCall = {
  toolCallId: z.string(),
  name: z.string(),
  label: z.string(),
  module: z.string(),
  scope: z.string(),
  arguments: z.unknown().optional(),
};

const schemas = {
  turn_start: tag("turn_start")({
    conversationId: z.string(),
    messageId: z.string(),
  }),
  text_delta: tag("text_delta")({ messageId: z.string(), text: z.string() }),
  tool_call: tag("tool_call")(toolCall),
  tool_result: tag("tool_result")({
    toolCallId: z.string(),
    outcome,
    summary: z.string().nullish(),
    undoAvailable: z.boolean().default(false),
  }),
  confirmation_required: tag("confirmation_required")({
    ...toolCall,
    actionId: z.string(),
    expiresAt: z.string().nullish(),
  }),
  action_resolved: tag("action_resolved")({
    actionId: z.string(),
    decision: z.enum(["approve", "reject", "expired"]),
    outcome: outcome.nullish(),
  }),
  title: tag("title")({ title: z.string() }),
  usage: tag("usage")({
    inputTokens: z.number().default(0),
    outputTokens: z.number().default(0),
  }),
  error: tag("error")({ code: z.string(), message: z.string().default("") }),
  done: tag("done")({
    stopReason: z.string().default("end"),
    pendingActions: count.default(0),
  }),
};

export type ChatEvent = z.output<(typeof schemas)[keyof typeof schemas]>;
export type ChatEventOf<T extends ChatEvent["type"]> = Extract<
  ChatEvent,
  { type: T }
>;

/** Evento tipado, o `null` si es de un tipo que no conocemos o su contenido no cumple el contrato (se ignora, no rompe). */
export function parseChatEvent(raw: RawSseEvent): ChatEvent | null {
  const schema = (schemas as Record<string, z.ZodType<ChatEvent>>)[raw.event];
  if (!schema) return null;
  let json: unknown;
  try {
    json = JSON.parse(raw.data);
  } catch {
    return null;
  }
  const parsed = schema.safeParse(json);
  return parsed.success ? parsed.data : null;
}
