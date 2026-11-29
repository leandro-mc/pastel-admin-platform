/** Fecha de calendario `yyyy-MM-dd` como «30 oct» (con el año si no es el actual), sin desplazarla por la zona horaria. */
export function formatDay(value: string, today = new Date()): string {
  const date = new Date(`${value}T12:00:00Z`);
  if (Number.isNaN(date.getTime())) return value;
  const sameYear = date.getUTCFullYear() === today.getFullYear();
  return new Intl.DateTimeFormat("es-CR", {
    day: "numeric",
    month: "short",
    year: sameYear ? undefined : "numeric",
    timeZone: "UTC",
  })
    .format(date)
    .replaceAll(".", "");
}

/** Nombre corto de una zona IANA: «America/Costa_Rica» → «Costa Rica». */
export function zoneLabel(zone: string): string {
  return (zone.split("/").pop() ?? zone).replaceAll("_", " ");
}
