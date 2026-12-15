import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { api } from "@/core/api";
import { ALL_SCOPE } from "../paths";
import { asistenteKeys } from "./keys";
import {
  conversationDetailSchema,
  conversationsPageSchema,
  scopesSchema,
  settingsSchema,
  toolResultSchema,
} from "./schemas";

const BASE = "/api/asistente";
const PAGE_SIZE = 40;

export const conversationPath = (id: string) =>
  `${BASE}/conversations/${encodeURIComponent(id)}`;

/** Una conversación con sus mensajes y confirmaciones pendientes (la verdad del servidor). */
export function fetchConversation(id: string, signal?: AbortSignal) {
  return api.get(conversationPath(id), conversationDetailSchema, { signal });
}

export function useSettings() {
  return useQuery({
    queryKey: asistenteKeys.settings,
    queryFn: ({ signal }) =>
      api.get(`${BASE}/settings`, settingsSchema, { signal }),
  });
}

/** Apps a las que la persona puede limitar una conversación ahora (acceso vigente y herramientas registradas). */
export function useScopes() {
  return useQuery({
    queryKey: asistenteKeys.scopes,
    queryFn: ({ signal }) =>
      api.get(`${BASE}/scopes`, scopesSchema, { signal }),
    staleTime: 5 * 60_000,
  });
}

export function useConversation(id: string | null) {
  return useQuery({
    queryKey: asistenteKeys.conversation(id ?? ""),
    queryFn: ({ signal }) => fetchConversation(id!, signal),
    enabled: id !== null,
  });
}

/** Resultado guardado de una llamada a herramienta; solo se pide cuando la persona abre «Ver datos». */
export function useToolResult(
  conversationId: string | null,
  toolCallId: string,
  enabled: boolean,
) {
  return useQuery({
    queryKey: asistenteKeys.toolResult(conversationId ?? "", toolCallId),
    queryFn: ({ signal }) =>
      api.get(
        `${conversationPath(conversationId!)}/tool-calls/${encodeURIComponent(toolCallId)}`,
        toolResultSchema,
        { signal },
      ),
    enabled: enabled && conversationId !== null,
    retry: false,
    staleTime: Infinity,
  });
}

/** Lista paginada, de la más reciente a la más antigua. `scope` `all` trae todas; un código de app, solo las de esa app. */
export function useConversations(scope: string) {
  return useInfiniteQuery({
    queryKey: asistenteKeys.list(scope),
    initialPageParam: 1,
    queryFn: ({ pageParam, signal }) => {
      const query = new URLSearchParams({
        page: String(pageParam),
        pageSize: String(PAGE_SIZE),
      });
      if (scope !== ALL_SCOPE) query.set("scope", scope);
      return api.get(
        `${BASE}/conversations?${query}`,
        conversationsPageSchema,
        { signal },
      );
    },
    getNextPageParam: (last, pages) =>
      pages.reduce((sum, page) => sum + page.items.length, 0) < last.total &&
      last.items.length > 0
        ? pages.length + 1
        : undefined,
  });
}
