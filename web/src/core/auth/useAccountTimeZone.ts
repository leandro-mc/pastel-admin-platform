import { useQuery } from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";

/** Lo que importa de `GET /api/auth/account` para otros módulos: la zona de «Mi cuenta» y la predeterminada de la plataforma. */
const accountZoneSchema = z.object({
  /** `null`: la persona no eligió una y usa `defaultTimeZoneId`. */
  timeZoneId: z.string().nullable(),
  defaultTimeZoneId: z.string(),
});

/**
 * Zona horaria IANA que la persona eligió en «Mi cuenta» o, si no eligió, la predeterminada de la plataforma. Sirve de valor
 * inicial en formularios de otros módulos (p. ej. la zona de un grupo nuevo); `data` es `undefined` mientras carga o si falla,
 * y quien la usa debe tener un respaldo. Se vuelve a pedir al montar porque puede cambiar en «Mi cuenta». Solo lectura: se
 * cambia en `/cuenta` (`routes.account`).
 */
export function useAccountTimeZone() {
  return useQuery({
    queryKey: ["account", "time-zone"] as const,
    queryFn: ({ signal }) =>
      api.get("/api/auth/account", accountZoneSchema, { signal }),
    select: (account) => account.timeZoneId ?? account.defaultTimeZoneId,
    refetchOnMount: "always",
  });
}
