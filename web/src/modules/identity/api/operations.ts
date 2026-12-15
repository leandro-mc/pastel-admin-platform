import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";
import { pageSchema } from "./schemas";

/**
 * Respaldos y Almacenamiento de Workspace (`/api/admin/backups` y `/api/admin/storage`). Solo la persona propietaria.
 * Las claves cuelgan de `["identity", …]`: invalidar `identityKeys.all` también las refresca.
 */
export const operationsKeys = {
  backups: ["identity", "operations", "backups"] as const,
  history: (page: number) =>
    ["identity", "operations", "backups-history", page] as const,
  historyAll: ["identity", "operations", "backups-history"] as const,
  storage: ["identity", "operations", "storage"] as const,
};

// ---------------------------------------------------------------- respaldos

export const backupRunSchema = z.object({
  id: z.string(),
  startedAt: z.string(),
  finishedAt: z.string(),
  status: z.string(),
  label: z.string(),
  sizeBytes: z.number().nullable(),
  durationMs: z.number(),
  errorCode: z.string().nullable(),
});

export const backupStatusSchema = z.object({
  now: z.string(),
  settings: z.object({
    frequency: z.string(),
    preferredHourUtc: z.number(),
    retentionDays: z.number(),
    updatedAt: z.string().nullable(),
  }),
  settingsSaved: z.boolean(),
  requestPendingSince: z.string().nullable(),
  lastSuccess: backupRunSchema.nullable(),
  lastRun: backupRunSchema.nullable(),
  nextRunAt: z.string().nullable(),
  health: z.string(),
  staleAfterHours: z.number().nullable(),
  options: z.object({
    frequencies: z.array(
      z.object({ value: z.string(), periodHours: z.number().nullable() }),
    ),
    retentionDays: z.array(z.number()),
    gateMinuteUtc: z.number(),
    gateHoursUtc: z.array(z.number()),
    failureBackoffHours: z.number(),
  }),
});

export type BackupRun = z.infer<typeof backupRunSchema>;
export type BackupStatus = z.infer<typeof backupStatusSchema>;
export type BackupSettingsInput = {
  frequency: string;
  preferredHourUtc: number;
  retentionDays: number;
};

const backupHistorySchema = pageSchema(backupRunSchema);

export const BACKUP_HISTORY_PAGE_SIZE = 10;

export function useBackupStatus() {
  return useQuery({
    queryKey: operationsKeys.backups,
    queryFn: ({ signal }) =>
      api.get("/api/admin/backups", backupStatusSchema, { signal }),
  });
}

export function useBackupHistory(page: number) {
  return useQuery({
    queryKey: operationsKeys.history(page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/admin/backups/history?page=${page}&pageSize=${BACKUP_HISTORY_PAGE_SIZE}`,
        backupHistorySchema,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useUpdateBackupSettings() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (settings: BackupSettingsInput) =>
      api.put("/api/admin/backups/settings", backupStatusSchema, settings),
    onSuccess: (status) => {
      client.setQueryData(operationsKeys.backups, status);
    },
  });
}

export function useRequestBackup() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () =>
      api.post("/api/admin/backups/request", backupStatusSchema),
    onSuccess: (status) => {
      client.setQueryData(operationsKeys.backups, status);
    },
  });
}

// ------------------------------------------------------------- almacenamiento

const storageTableSchema = z.object({
  name: z.string(),
  totalBytes: z.number(),
  estimatedRows: z.number(),
});

export const storageSchemaSchema = z.object({
  schema: z.string(),
  name: z.string(),
  kind: z.string(),
  totalBytes: z.number(),
  tableBytes: z.number(),
  indexBytes: z.number(),
  toastBytes: z.number(),
  estimatedRows: z.number(),
  tableCount: z.number(),
  sharePercent: z.number().nullable(),
  growthBytes: z.number().nullable(),
  topTables: z.array(storageTableSchema),
});

export const storageSchema = z.object({
  generatedAt: z.string(),
  limit: z.object({ bytes: z.number(), isDefault: z.boolean() }),
  databaseBytes: z.number().nullable(),
  usagePercent: z.number().nullable(),
  level: z.string(),
  warningPercent: z.number(),
  criticalPercent: z.number(),
  databaseIssue: z.string().nullable(),
  schemasIssue: z.string().nullable(),
  otherBytes: z.number().nullable(),
  schemas: z.array(storageSchemaSchema),
  growth: z.object({
    trend: z.string(),
    windowDays: z.number(),
    bytesPerDay: z.number().nullable(),
    daysToLimit: z.number().nullable(),
    projectedFullOn: z.string().nullable(),
  }),
  history: z.array(
    z.object({ date: z.string(), bytes: z.number().nullable() }),
  ),
});

export type StorageReport = z.infer<typeof storageSchema>;
export type StorageSchema = z.infer<typeof storageSchemaSchema>;

export function useStorageReport() {
  return useQuery({
    queryKey: operationsKeys.storage,
    queryFn: ({ signal }) =>
      api.get("/api/admin/storage", storageSchema, { signal }),
  });
}
