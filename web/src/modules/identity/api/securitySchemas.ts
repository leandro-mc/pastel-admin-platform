import { z } from "zod";
import { pageSchema } from "./schemas";

/** Contratos de `/api/admin/overview` y `/api/admin/security/*`. Solo agregados y datos mostrables: sin tokens ni claves. */

const severity = z.enum(["critical", "high", "medium", "low"]);

const people = z.object({
  total: z.number(),
  active: z.number(),
  blocked: z.number(),
  lockedNow: z.number(),
  mustChangePassword: z.number(),
  withoutRoles: z.number(),
  withGoogle: z.number(),
  newLast7Days: z.number(),
  newLast30Days: z.number(),
  owners: z.number(),
  administrators: z.number(),
  otherPrivileged: z.number(),
});

const security = z.object({
  activeSessions: z.number(),
  peopleWithSessions: z.number(),
  failedLogins24h: z.number(),
  failedLogins7d: z.number(),
  failedLoginsByDay: z.array(z.object({ from: z.string(), count: z.number() })),
  lockedAccounts: z.number(),
  refreshReuse7d: z.number(),
  privilegeDenied7d: z.number(),
});

const agents = z.object({
  activeGrants: z.number(),
  activeClients: z.number(),
  lastUsedAt: z.string().nullable(),
  calls7d: z.number(),
  failed7d: z.number(),
});

export const postureSummarySchema = z.object({
  critical: z.number(),
  high: z.number(),
  medium: z.number(),
  low: z.number(),
  ok: z.number(),
  info: z.number(),
});

const overviewEvent = z.object({
  id: z.number(),
  action: z.string(),
  severity,
  actorEmail: z.string().nullable(),
  target: z.string().nullable(),
  at: z.string(),
});

const moduleHealth = z.object({
  code: z.string(),
  name: z.string(),
  enabled: z.boolean(),
  appliedMigrations: z.number().nullable(),
  pendingMigrations: z.number().nullable(),
  lastMigration: z.string().nullable(),
  status: z.enum(["ok", "pending", "unavailable", "unknown"]),
});

const health = z.object({
  status: z.enum(["ok", "degraded"]),
  version: z.string(),
  revision: z.string().nullable(),
  environment: z.string(),
  startedAt: z.string(),
  runtime: z.string(),
  modules: z.array(moduleHealth),
});

/** Cada sección es `null` cuando quien consulta no tiene el permiso de su fuente; la salud siempre llega. */
export const overviewSchema = z.object({
  generatedAt: z.string(),
  people: people.nullable(),
  security: security.nullable(),
  agents: agents.nullable(),
  posture: postureSummarySchema.nullable(),
  events: z.array(overviewEvent).nullable(),
  health,
});

export const postureCheckSchema = z.object({
  id: z.string(),
  area: z.string(),
  outcome: z.enum(["ok", "attention", "info"]),
  severity,
  title: z.string(),
  detail: z.string(),
  action: z.string().nullable(),
  link: z.string().nullable(),
});

export const postureSchema = z.object({
  generatedAt: z.string(),
  summary: postureSummarySchema,
  checks: z.array(postureCheckSchema),
});

export const securitySessionSchema = z.object({
  id: z.string(),
  userId: z.string(),
  displayName: z.string(),
  email: z.string(),
  roles: z.array(z.string()),
  lastSeenAt: z.string(),
  expiresAt: z.string(),
  ip: z.string().nullable(),
  isCurrent: z.boolean(),
  personSessions: z.number(),
});

export const securityAgentSchema = z.object({
  id: z.string(),
  clientName: z.string(),
  host: z.string().nullable(),
  module: z.string(),
  scopes: z.array(z.string()),
  userId: z.string(),
  displayName: z.string(),
  email: z.string(),
  createdAt: z.string(),
  lastUsedAt: z.string().nullable(),
  expiresAt: z.string(),
  revokedAt: z.string().nullable(),
  revokedReason: z.string().nullable(),
  status: z.enum(["active", "revoked", "expired"]),
  calls7d: z.number(),
  failed7d: z.number(),
});

export const securityAccountSchema = z.object({
  id: z.string(),
  displayName: z.string(),
  email: z.string(),
  isActive: z.boolean(),
  roles: z.array(z.string()),
  isOwner: z.boolean(),
  isAdministrator: z.boolean(),
  directGrants: z.number(),
  mustChangePassword: z.boolean(),
  hasPassword: z.boolean(),
  lockoutEnd: z.string().nullable(),
  lastActivityAt: z.string().nullable(),
  createdAt: z.string(),
  activeSessions: z.number(),
  inactive: z.boolean(),
});

export const revokeSessionsResultSchema = z.object({
  sessionsClosed: z.number(),
  agentConnectionsRevoked: z.number(),
});

export const auditStatsSchema = z.object({
  retentionDays: z.number(),
  oldestEventAt: z.string().nullable(),
  exportLimit: z.number(),
});

export const sessionsPageSchema = pageSchema(securitySessionSchema);
export const agentsPageSchema = pageSchema(securityAgentSchema);
export const accountsPageSchema = pageSchema(securityAccountSchema);

export type Overview = z.infer<typeof overviewSchema>;
export type Posture = z.infer<typeof postureSchema>;
export type PostureCheck = z.infer<typeof postureCheckSchema>;
export type PostureSummary = z.infer<typeof postureSummarySchema>;
export type SecuritySession = z.infer<typeof securitySessionSchema>;
export type SecurityAgent = z.infer<typeof securityAgentSchema>;
export type SecurityAccount = z.infer<typeof securityAccountSchema>;
export type AuditStats = z.infer<typeof auditStatsSchema>;
export type Severity = z.infer<typeof severity>;
