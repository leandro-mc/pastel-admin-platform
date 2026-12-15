import { useQuery } from "@tanstack/react-query";
import { useCallback } from "react";
import { z } from "zod";
import { api } from "@/core/api";
import { formatDateTime } from "../format";

/** Solo la zona de `GET /api/auth/account` («Mi cuenta»); el resto de la cuenta no se lee aquí. */
const accountZoneSchema = z.object({
  /** `null`: la persona no eligió y usa la de la plataforma (`defaultTimeZoneId`). */
  timeZoneId: z.string().nullable(),
  defaultTimeZoneId: z.string(),
});

/**
 * La zona horaria IANA de la persona, o `null` mientras carga o si no se pudo leer (quien la usa cae a Costa Rica). La clave queda
 * fuera de `["cosecha"]`: guardar datos de Cosecha no debe volver a pedir la cuenta.
 */
export function usePersonZone(): string | null {
  const account = useQuery({
    queryKey: ["cosecha-person-zone"],
    queryFn: ({ signal }) =>
      api.get("/api/auth/account", accountZoneSchema, { signal }),
  });
  return account.data?.timeZoneId ?? account.data?.defaultTimeZoneId ?? null;
}

/** `formatDateTime` en la zona de la persona. Solo para instantes (cuándo pasó algo), no para fechas de calendario. */
export function useFormatDateTime(): (
  iso: string | null | undefined,
) => string {
  const zone = usePersonZone();
  return useCallback((iso) => formatDateTime(iso, zone), [zone]);
}
