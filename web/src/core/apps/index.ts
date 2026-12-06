import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";
import { useAuth } from "@/core/auth";

/** Accesos por aplicación (`/api/auth/apps` y `/api/admin/apps`). El servidor decide; aquí solo se pide y se muestra. */

/** Permiso de plataforma con el que se ofrecen los «Accesos» de una aplicación. */
export const MANAGE_ACCESS_PERMISSION = "settings.users.update";

const myAppSchema = z.object({
  code: z.string(),
  name: z.string(),
  active: z.boolean(),
});
export type MyApp = z.infer<typeof myAppSchema>;

const managedAppSchema = z.object({ code: z.string(), name: z.string() });

const appAccessSchema = z.object({
  app: managedAppSchema,
  roles: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      description: z.string().nullable(),
      grantable: z.boolean(),
    }),
  ),
  users: z.array(
    z.object({
      id: z.string(),
      displayName: z.string(),
      email: z.string(),
      isActive: z.boolean(),
      roleIds: z.array(z.string()),
    }),
  ),
  page: z.number(),
  pageSize: z.number(),
  totalCount: z.number(),
});
export type AppAccess = z.infer<typeof appAccessSchema>;

/** Aplicaciones que la persona puede activar por su cuenta, con su estado. */
export function useMyApps() {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: ["apps", "mine", user?.id],
    queryFn: ({ signal }) =>
      api.get("/api/auth/apps", z.array(myAppSchema), { signal }),
    enabled: status === "authenticated",
  });
}

/** Activa o quita una aplicación propia y vuelve a leer la sesión para que los permisos se vean de inmediato. */
export function useSetMyApp() {
  const client = useQueryClient();
  const { reload } = useAuth();
  return useMutation({
    mutationFn: ({ code, active }: { code: string; active: boolean }) =>
      api.send(active ? "PUT" : "DELETE", `/api/auth/apps/${code}`),
    onSuccess: async () => {
      await reload();
      await client.invalidateQueries({ queryKey: ["apps", "mine"] });
    },
  });
}

/** Aplicaciones cuyos accesos se administran (solo se consulta con el permiso). */
export function useManagedApps() {
  const { hasPermission } = useAuth();
  return useQuery({
    queryKey: ["apps", "managed"],
    queryFn: ({ signal }) =>
      api.get("/api/admin/apps", z.array(managedAppSchema), { signal }),
    enabled: hasPermission(MANAGE_ACCESS_PERMISSION),
    staleTime: 5 * 60_000,
  });
}

export function useAppAccess(code: string, search: string, page: number) {
  return useQuery({
    queryKey: ["apps", "access", code, search, page],
    queryFn: ({ signal }) =>
      api.get(
        `/api/admin/apps/${code}/access?${new URLSearchParams({ search, page: String(page) })}`,
        appAccessSchema,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useSetAppAccess(code: string) {
  const client = useQueryClient();
  const { reload, user } = useAuth();
  return useMutation({
    mutationFn: ({ userId, roleIds }: { userId: string; roleIds: string[] }) =>
      api.put(
        `/api/admin/apps/${code}/access/${userId}`,
        z.object({ roleIds: z.array(z.string()) }),
        { roleIds },
      ),
    onSuccess: async (_, { userId }) => {
      // Si cambió la propia cuenta, sus permisos se vuelven a leer.
      if (userId === user?.id) await reload();
    },
    onSettled: () =>
      client.invalidateQueries({ queryKey: ["apps", "access", code] }),
  });
}
