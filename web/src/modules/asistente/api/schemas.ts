import { z } from "zod";

/** Contrato HTTP del Asistente (`src/Modules/Asistente/MODULE.md`). Todo se valida en el borde; lo desconocido se ignora. */

const providerSchema = z.object({
  id: z.string(),
  label: z.string(),
  defaultModel: z.string(),
});

export const settingsSchema = z.object({
  configured: z.boolean(),
  provider: z.string().nullish(),
  model: z.string().nullish(),
  /** Solo dice si hay una clave guardada: la clave nunca viaja al cliente. */
  hasKey: z.boolean(),
  providers: z.array(providerSchema),
});
export type Settings = z.infer<typeof settingsSchema>;
export type ProviderInfo = z.infer<typeof providerSchema>;

export const modelsSchema = z.object({
  models: z.array(z.object({ id: z.string(), label: z.string() })),
});
export type ModelOption = z.infer<typeof modelsSchema>["models"][number];

export const scopesSchema = z.object({
  apps: z.array(z.object({ code: z.string(), name: z.string() })),
});

/** Cuántas acciones esperan confirmación: un número, o la lista (se cuenta). */
const countSchema = z
  .union([z.number(), z.array(z.unknown())])
  .transform((value) => (typeof value === "number" ? value : value.length));

export const conversationSummarySchema = z.object({
  id: z.string(),
  scope: z.string(),
  title: z.string().nullish(),
  updatedAt: z.string(),
  pendingActions: countSchema.default(0),
});
export type ConversationSummary = z.infer<typeof conversationSummarySchema>;

export const conversationsPageSchema = z.object({
  items: z.array(conversationSummarySchema),
  total: z.number(),
});

export const TOOL_STATUSES = [
  "running",
  "ok",
  "error",
  "denied",
  "pending_confirmation",
  "rejected",
  "expired",
  "interrupted",
] as const;
export type ToolStatus = (typeof TOOL_STATUSES)[number];

const textPartSchema = z.object({ type: z.literal("text"), text: z.string() });
const toolPartSchema = z.object({
  type: z.literal("tool"),
  toolCallId: z.string(),
  name: z.string(),
  label: z.string(),
  module: z.string(),
  /** Nivel de la herramienta: `read`, `write` o `delete`. */
  scope: z.string(),
  arguments: z.unknown().optional(),
  status: z.enum(TOOL_STATUSES).catch("interrupted"),
  summary: z.string().nullish(),
  actionId: z.string().nullish(),
  /** Solo con `pending_confirmation`: cuándo vence la confirmación. */
  expiresAt: z.string().nullish(),
  undoAvailable: z.boolean().default(false),
});

export type TextPart = { type: "text"; text: string };
export type ToolPart = {
  type: "tool";
  toolCallId: string;
  name: string;
  label: string;
  module: string;
  scope: string;
  arguments: unknown;
  status: ToolStatus;
  summary?: string;
  actionId?: string;
  expiresAt?: string;
  undoAvailable: boolean;
  /** Estado local de «Deshacer» y de la decisión en curso (no viene del servidor). */
  undo?: { state: "working" | "done" | "failed"; text?: string };
  deciding?: "approve" | "reject";
};
export type MessagePart = TextPart | ToolPart;

/** Lee las partes que conoce y descarta las de un tipo futuro: una parte nueva no rompe la pantalla. */
const partsSchema = z.array(z.unknown()).transform((items): MessagePart[] =>
  items.flatMap((item): MessagePart[] => {
    const text = textPartSchema.safeParse(item);
    if (text.success) return [text.data];
    const tool = toolPartSchema.safeParse(item);
    if (!tool.success) return [];
    const { summary, actionId, expiresAt, ...rest } = tool.data;
    return [
      {
        ...rest,
        arguments: rest.arguments,
        ...(summary ? { summary } : {}),
        ...(actionId ? { actionId } : {}),
        ...(expiresAt ? { expiresAt } : {}),
      },
    ];
  }),
);

/** Resultado completo de una llamada a herramienta, tal como lo guardó el servidor (texto; casi siempre JSON). */
export const toolResultSchema = z.object({
  toolCallId: z.string(),
  result: z.string(),
  /** El servidor recortó el resultado antes de guardarlo: puede no ser JSON válido. */
  truncated: z.boolean().default(false),
});
export type ToolResult = z.infer<typeof toolResultSchema>;

export const serverMessageSchema = z.object({
  id: z.string(),
  role: z.enum(["user", "assistant"]),
  createdAt: z.string().nullish(),
  parts: partsSchema,
});

export const conversationDetailSchema = conversationSummarySchema.extend({
  messages: z.array(serverMessageSchema),
});
export type ConversationDetail = z.infer<typeof conversationDetailSchema>;

export const undoResultSchema = z.object({
  outcome: z.string(),
  text: z.string().nullish(),
});
