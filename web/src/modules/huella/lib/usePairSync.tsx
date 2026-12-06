import { useQueryClient } from "@tanstack/react-query";
import { useCallback } from "react";
import {
  fetchEmail,
  fetchLetter,
  fetchVersion,
  huellaKeys,
  syncEmailPair,
  syncLetterPair,
  syncPair,
} from "../api/hooks";
import type { Pair } from "../api/schemas";
import { strings } from "../strings";
import { useAiJob } from "./useAiJob";

const t = strings.studio.editor.pair;

/** Nombre del idioma en palabras («inglés»); un código desconocido se muestra tal cual. */
export const languageName = (code: string) => t.languages[code] ?? code;

/** Qué se mantiene al día entre español e inglés: el CV, la carta o el correo. */
export type PairKind = "cv" | "letter" | "email";

const syncers = {
  cv: syncPair,
  letter: syncLetterPair,
  email: syncEmailPair,
} as const;
const listKeys = {
  cv: huellaKeys.versions,
  letter: huellaKeys.letters,
  email: huellaKeys.emails,
} as const;
const openPrefix = { cv: "version", letter: "letter", email: "email" } as const;

/**
 * Mantiene al día las dos versiones (español e inglés) que se generaron juntas. `after(guardada)` se llama tras guardar un
 * cambio: si la pareja quedó con cambios pendientes, la IA la actualiza sola (ventana de progreso, con reintento si falla).
 * `afterRedo(id)` hace lo mismo tras volver a redactar el documento con IA. `run(pareja)` lo hace a pedido (botón
 * «Actualizar con IA» de una versión desactualizada). `dialog` hay que pintarlo.
 */
export function usePairSync(kind: PairKind = "cv") {
  const job = useAiJob();
  const client = useQueryClient();
  const start = job.start;

  const run = useCallback(
    (twin: { id: string; language: string; name: string }) =>
      start(t.title(languageName(twin.language)), [
        { label: t.step(twin.name), run: () => syncers[kind](twin.id) },
      ]).finally(() => {
        // Cada documento abierto se vuelve a pedir: el otro ya cambió y este dejó de estar pendiente.
        void client.invalidateQueries({
          queryKey: ["huella", openPrefix[kind]],
        });
        void client.invalidateQueries({ queryKey: listKeys[kind] });
      }),
    [client, kind, start],
  );

  const after = useCallback(
    (saved: { pair: Pair }) => {
      const pair = saved.pair;
      if (pair?.twinPending)
        void run({
          id: pair.twinId,
          language: pair.twinLanguage,
          name: pair.twinName,
        });
    },
    [run],
  );

  const afterRedo = useCallback(
    async (id: string) => {
      // Rehacer cambia el documento en el servidor: se vuelve a leer para saber si la pareja quedó pendiente.
      const fresh: { pair: Pair } =
        kind === "cv"
          ? await client.fetchQuery({
              queryKey: huellaKeys.version(id),
              queryFn: ({ signal }) => fetchVersion(id, signal),
              staleTime: 0,
            })
          : kind === "letter"
            ? await client.fetchQuery({
                queryKey: huellaKeys.letter(id),
                queryFn: ({ signal }) => fetchLetter(id, signal),
                staleTime: 0,
              })
            : await client.fetchQuery({
                queryKey: huellaKeys.email(id),
                queryFn: ({ signal }) => fetchEmail(id, signal),
                staleTime: 0,
              });
      after(fresh);
    },
    [after, client, kind],
  );

  return { run, after, afterRedo, running: job.running, dialog: job.dialog };
}
