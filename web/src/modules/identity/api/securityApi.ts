import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { api } from "@/core/api";
import { identityKeys, toQuery } from "./keys";
import {
  accountsPageSchema,
  agentsPageSchema,
  auditStatsSchema,
  overviewSchema,
  postureSchema,
  revokeSessionsResultSchema,
  sessionsPageSchema,
} from "./securitySchemas";

/** Panel y Seguridad de Workspace: claves, consultas y acciones. Todo cuelga de `identityKeys.all` para invalidar junto. */
export type AccountKind = "privileged" | "locked" | "temporary";
export type AgentStatusFilter = "active" | "all";

type Gate = { enabled?: boolean };

export type SessionFilters = { page: number; pageSize: number; search: string };
export type AgentFilters = {
  page: number;
  pageSize: number;
  status: AgentStatusFilter;
  search: string;
};
export type AccountFilters = {
  page: number;
  pageSize: number;
  kind: AccountKind;
};

export const securityKeys = {
  overview: [...identityKeys.all, "overview"] as const,
  posture: [...identityKeys.all, "security", "posture"] as const,
  sessionsAll: [...identityKeys.all, "security", "sessions"] as const,
  sessions: (filters: SessionFilters) =>
    [...identityKeys.all, "security", "sessions", filters] as const,
  agentsAll: [...identityKeys.all, "security", "agents"] as const,
  agents: (filters: AgentFilters) =>
    [...identityKeys.all, "security", "agents", filters] as const,
  accountsAll: [...identityKeys.all, "security", "accounts"] as const,
  accounts: (filters: AccountFilters) =>
    [...identityKeys.all, "security", "accounts", filters] as const,
  auditStats: [...identityKeys.all, "audit-stats"] as const,
};

export function useOverview({ enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: securityKeys.overview,
    queryFn: ({ signal }) =>
      api.get("/api/admin/overview", overviewSchema, { signal }),
    enabled,
  });
}

export function usePosture({ enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: securityKeys.posture,
    queryFn: ({ signal }) =>
      api.get("/api/admin/security/posture", postureSchema, { signal }),
    enabled,
  });
}

export function useSecuritySessions(filters: SessionFilters) {
  return useQuery({
    queryKey: securityKeys.sessions(filters),
    queryFn: ({ signal }) =>
      api.get(
        `/api/admin/security/sessions${toQuery({
          page: filters.page,
          pageSize: filters.pageSize,
          search: filters.search,
        })}`,
        sessionsPageSchema,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useSecurityAgents(filters: AgentFilters) {
  return useQuery({
    queryKey: securityKeys.agents(filters),
    queryFn: ({ signal }) =>
      api.get(
        `/api/admin/security/agents${toQuery({
          page: filters.page,
          pageSize: filters.pageSize,
          status: filters.status,
          search: filters.search,
        })}`,
        agentsPageSchema,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useSecurityAccounts(filters: AccountFilters) {
  return useQuery({
    queryKey: securityKeys.accounts(filters),
    queryFn: ({ signal }) =>
      api.get(
        `/api/admin/security/accounts${toQuery({
          page: filters.page,
          pageSize: filters.pageSize,
          kind: filters.kind,
        })}`,
        accountsPageSchema,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

/** Retención y tope de exportación de la auditoría (datos de configuración, no del contenido). */
export function useAuditStats({ enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: securityKeys.auditStats,
    queryFn: ({ signal }) =>
      api.get("/api/admin/audit/stats", auditStatsSchema, { signal }),
    staleTime: 5 * 60_000,
    enabled,
  });
}

/** Tras cualquier acción de seguridad cambian sesiones, cuentas, agentes, panel y postura. */
export function useInvalidateSecurity() {
  const client = useQueryClient();
  return () =>
    Promise.all(
      [
        securityKeys.sessionsAll,
        securityKeys.agentsAll,
        securityKeys.accountsAll,
        securityKeys.overview,
        securityKeys.posture,
        identityKeys.usersAll,
        [...identityKeys.all, "audit"],
      ].map((queryKey) => client.invalidateQueries({ queryKey })),
    );
}

export type AuditExportFilters = {
  action: string;
  actor: string;
  from: string;
  to: string;
  category: string;
  severity: string;
  hideRoutine: boolean;
};

/** Entrega un archivo generado en el navegador. */
function saveFile(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Exporta a CSV lo que la pantalla muestra (mismos filtros). El servidor limita la cantidad y lo audita. */
export function useExportAudit() {
  return useMutation({
    mutationFn: async (filters: AuditExportFilters) => {
      const blob = await api.blob(
        `/api/admin/audit/export${toQuery({
          action: filters.action,
          actor: filters.actor,
          from: filters.from,
          to: filters.to,
          category: filters.category,
          severity: filters.severity,
          hideRoutine: filters.hideRoutine ? "true" : undefined,
        })}`,
      );
      const stamp = new Date().toISOString().slice(0, 10);
      saveFile(blob, `auditoria-${stamp}.csv`);
    },
  });
}

export function useRevokeSession() {
  const invalidate = useInvalidateSecurity();
  return useMutation({
    mutationFn: (sessionId: string) =>
      api.send("DELETE", `/api/admin/security/sessions/${sessionId}`),
    onSuccess: invalidate,
  });
}

export function useRevokeUserSessions() {
  const invalidate = useInvalidateSecurity();
  return useMutation({
    mutationFn: (userId: string) =>
      api.post(
        `/api/admin/security/users/${userId}/revoke-sessions`,
        revokeSessionsResultSchema,
      ),
    onSuccess: invalidate,
  });
}

export function useRevokeAgent() {
  const invalidate = useInvalidateSecurity();
  return useMutation({
    mutationFn: (grantId: string) =>
      api.send("DELETE", `/api/admin/security/agents/${grantId}`),
    onSuccess: invalidate,
  });
}

export function useRequirePasswordChange() {
  const invalidate = useInvalidateSecurity();
  return useMutation({
    mutationFn: (userId: string) =>
      api.send(
        "POST",
        `/api/admin/security/users/${userId}/require-password-change`,
      ),
    onSuccess: invalidate,
  });
}
