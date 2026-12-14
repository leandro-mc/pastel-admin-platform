import { useMutation, useQueryClient } from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";
import { asistenteKeys } from "./keys";
import { conversationPath } from "./queries";
import { modelsSchema, undoResultSchema } from "./schemas";

const BASE = "/api/asistente";

export type SettingsInput = {
  provider: string;
  model: string;
  /** Solo si la persona la escribió: sin ella el servidor conserva la guardada. */
  apiKey?: string;
};

/** Guarda proveedor y modelo (y la clave, si se escribió). El servidor decide si hace falta la clave. */
export function useSaveSettings() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: SettingsInput) =>
      api.send("PUT", `${BASE}/settings`, input),
    onSuccess: () =>
      client.invalidateQueries({ queryKey: asistenteKeys.settings }),
  });
}

/** Borra la clave guardada: la configuración queda incompleta. */
export function useDeleteKey() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => api.send("DELETE", `${BASE}/settings/key`),
    onSuccess: () =>
      client.invalidateQueries({ queryKey: asistenteKeys.settings }),
  });
}

/** Prueba la clave (escrita o guardada) y lista los modelos del proveedor. */
export function useLoadModels() {
  return useMutation({
    mutationFn: (input: { provider: string; apiKey?: string }) =>
      api.post(`${BASE}/settings/models`, modelsSchema, input),
  });
}

export function useRenameConversation() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, title }: { id: string; title: string }) =>
      api.send("PATCH", conversationPath(id), { title }),
    onSuccess: () => client.invalidateQueries({ queryKey: asistenteKeys.all }),
  });
}

export function useDeleteConversation() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => api.send("DELETE", conversationPath(id)),
    onSuccess: (_, id) => {
      client.removeQueries({ queryKey: asistenteKeys.conversation(id) });
      return client.invalidateQueries({ queryKey: asistenteKeys.lists });
    },
  });
}

export const createdSchema = z.object({ id: z.string() });

/** Crea una conversación vacía con el alcance indicado (`all` o el código de una app). */
export function createConversation(scope: string, signal?: AbortSignal) {
  return api.post(
    `${BASE}/conversations`,
    createdSchema,
    { scope },
    { signal },
  );
}

/** Deshace lo que hizo una herramienta (un solo uso); el servidor ejecuta la herramienta de deshacer registrada. */
export function undoToolCall(
  conversationId: string,
  toolCallId: string,
): Promise<z.infer<typeof undoResultSchema>> {
  return api.post(
    `${conversationPath(conversationId)}/tool-calls/${encodeURIComponent(toolCallId)}/undo`,
    undoResultSchema,
  );
}

export const streamPath = {
  message: (id: string) => `${conversationPath(id)}/messages`,
  decision: (id: string, actionId: string) =>
    `${conversationPath(id)}/actions/${encodeURIComponent(actionId)}/decision`,
};
