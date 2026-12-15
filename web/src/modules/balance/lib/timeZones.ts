export const DEFAULT_ZONE = "America/Costa_Rica";

/**
 * Zona con la que se preselecciona un grupo nuevo: la de «Mi cuenta» si el servidor de Balance la acepta (identificador con «/»
 * o «UTC», hasta 64 caracteres) y, si no, la predeterminada. Es el mismo criterio con que el servidor la elige si no se envía.
 */
export function initialZone(accountZone: string | undefined): string {
  const zone = accountZone?.trim();
  return zone && zone.length <= 64 && (zone === "UTC" || zone.includes("/"))
    ? zone
    : DEFAULT_ZONE;
}

/** Zonas IANA que ofrece el navegador; el servidor valida la elegida. */
export function timeZones(current?: string): string[] {
  const all =
    "supportedValuesOf" in Intl ? Intl.supportedValuesOf("timeZone") : [];
  const zones = all.filter((zone) => zone.includes("/"));
  const wanted = [DEFAULT_ZONE, current].filter((zone): zone is string =>
    Boolean(zone),
  );
  return [...new Set([...wanted, ...zones])];
}

/** Hoy como fecha de calendario `yyyy-MM-dd` en la zona del navegador. */
export function todayLocal(): string {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
}
