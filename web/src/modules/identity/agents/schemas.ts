import { z } from "zod";

/** Contratos de `/api/agents/*` (acceso de agentes de IA; docs/SECURITY.md, «Agentes de IA»). */

export const agentScopeSchema = z.enum(["read", "write", "delete"]);
export type AgentScope = z.infer<typeof agentScopeSchema>;

export const grantSchema = z.object({
  id: z.string(),
  clientName: z.string(),
  redirectHost: z.string(),
  module: z.string(),
  scopes: z.array(z.string()),
  createdAt: z.string(),
  lastUsedAt: z.string().nullable(),
  expiresAt: z.string(),
  status: z.enum(["active", "revoked", "expired"]),
  revokedAt: z.string().nullable(),
  revokedReason: z.string().nullable(),
});
export type Grant = z.infer<typeof grantSchema>;

const scopeInfoSchema = z.object({
  scope: agentScopeSchema,
  description: z.string(),
  allowed: z.boolean(),
});

export const overviewSchema = z.object({
  servers: z.array(
    z.object({
      code: z.string(),
      name: z.string(),
      url: z.string().nullable(),
      canConnect: z.boolean(),
      scopes: z.array(scopeInfoSchema),
    }),
  ),
  grants: z.array(grantSchema),
});
export type Overview = z.infer<typeof overviewSchema>;

export const previewSchema = z.object({
  client: z.object({
    name: z.string(),
    redirectHost: z.string(),
    redirectUri: z.string(),
  }),
  module: z.object({ code: z.string(), name: z.string() }),
  scopes: z.array(
    scopeInfoSchema.extend({ selected: z.boolean(), requested: z.boolean() }),
  ),
});
export type AuthorizePreview = z.infer<typeof previewSchema>;

export const decisionSchema = z.object({ redirectUrl: z.string() });

export const activitySchema = z.array(
  z.object({
    at: z.string(),
    tool: z.string(),
    scope: z.string(),
    outcome: z.string(),
    errorCode: z.string().nullable(),
    durationMs: z.number(),
  }),
);
export type ActivityEntry = z.infer<typeof activitySchema>[number];

/** Parámetros OAuth que viajan en la dirección de la pantalla de aprobación (y solo ellos se reenvían al servidor). */
export const AUTHORIZE_PARAMS = [
  "client_id",
  "redirect_uri",
  "response_type",
  "code_challenge",
  "code_challenge_method",
  "state",
  "scope",
  "resource",
] as const;
export type AuthorizeParams = Partial<
  Record<(typeof AUTHORIZE_PARAMS)[number], string>
>;
