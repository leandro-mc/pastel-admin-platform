import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/core/api";
import {
  activitySchema,
  decisionSchema,
  grantSchema,
  overviewSchema,
  previewSchema,
  type AuthorizeParams,
} from "./schemas";

export const agentKeys = {
  overview: ["agents", "overview"] as const,
  preview: (query: string) => ["agents", "preview", query] as const,
  activity: (grantId: string) => ["agents", "activity", grantId] as const,
};

/** Servidores MCP disponibles para la persona y sus agentes conectados. */
export function useAgentOverview() {
  return useQuery({
    queryKey: agentKeys.overview,
    queryFn: ({ signal }) => api.get("/api/agents", overviewSchema, { signal }),
  });
}

function queryOf(params: AuthorizeParams): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value) search.set(key, value);
  }
  return search.toString();
}

/** Qué pide el agente (el servidor valida cliente, retorno, PKCE y recurso). */
export function useAuthorizePreview(params: AuthorizeParams) {
  const query = queryOf(params);
  return useQuery({
    queryKey: agentKeys.preview(query),
    queryFn: ({ signal }) =>
      api.get(`/api/agents/authorize?${query}`, previewSchema, {
        signal,
        retries: 0,
      }),
    // La solicitud no cambia mientras la pantalla está abierta, y reconsultarla no aporta nada.
    staleTime: Infinity,
    gcTime: 0,
    retry: false,
  });
}

/** Aprueba o rechaza; devuelve la dirección a la que hay que volver con el agente (código o `access_denied`). */
export function useDecideAuthorization() {
  return useMutation({
    mutationFn: (input: {
      params: AuthorizeParams;
      approve: boolean;
      scopes: string[];
    }) =>
      api.post("/api/agents/authorize", decisionSchema, {
        request: input.params,
        approve: input.approve,
        scopes: input.scopes,
      }),
  });
}

export function useUpdateGrantScopes() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: { grantId: string; scopes: string[] }) =>
      api.put(`/api/agents/grants/${input.grantId}/scopes`, grantSchema, {
        scopes: input.scopes,
      }),
    onSuccess: () => client.invalidateQueries({ queryKey: agentKeys.overview }),
  });
}

export function useRevokeGrant() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (grantId: string) =>
      api.send("DELETE", `/api/agents/grants/${grantId}`),
    onSuccess: () => client.invalidateQueries({ queryKey: agentKeys.overview }),
  });
}

/** Últimas llamadas del agente (sin contenido): se consulta solo al abrir el detalle. */
export function useGrantActivity(grantId: string, enabled: boolean) {
  return useQuery({
    queryKey: agentKeys.activity(grantId),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agents/grants/${grantId}/activity?limit=30`,
        activitySchema,
        {
          signal,
        },
      ),
    enabled,
  });
}
