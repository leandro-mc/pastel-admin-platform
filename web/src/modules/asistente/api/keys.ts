/** Claves de TanStack Query del Asistente. Invalidar `asistenteKeys.all` refresca todo el módulo. */
export const asistenteKeys = {
  all: ["asistente"] as const,
  settings: ["asistente", "settings"] as const,
  scopes: ["asistente", "scopes"] as const,
  /** Todas las listas de conversaciones (cualquier alcance). */
  lists: ["asistente", "list"] as const,
  list: (scope: string) => ["asistente", "list", scope] as const,
  conversation: (id: string) => ["asistente", "detail", id] as const,
  toolResult: (conversationId: string, toolCallId: string) =>
    ["asistente", "tool-result", conversationId, toolCallId] as const,
};
