/** Zonas que se ofrecen si el navegador no sabe listar las suyas (`Intl.supportedValuesOf`). */
const FALLBACK_ZONES = [
  "America/Costa_Rica",
  "America/Guatemala",
  "America/El_Salvador",
  "America/Tegucigalpa",
  "America/Managua",
  "America/Panama",
  "America/Mexico_City",
  "America/Bogota",
  "America/Lima",
  "America/Caracas",
  "America/Santiago",
  "America/Argentina/Buenos_Aires",
  "America/Sao_Paulo",
  "America/New_York",
  "America/Chicago",
  "America/Denver",
  "America/Los_Angeles",
  "Europe/Madrid",
  "Europe/London",
  "UTC",
];

/** Lista de zonas IANA para el selector, con «UTC» siempre presente y las zonas indicadas incluidas aunque el navegador no las liste. */
export function availableZones(...include: (string | null)[]): string[] {
  let zones: string[] = FALLBACK_ZONES;
  try {
    if (typeof Intl.supportedValuesOf === "function") {
      const listed = Intl.supportedValuesOf("timeZone");
      if (listed.length > 0) zones = listed;
    }
  } catch {
    // El navegador no sabe listar zonas: se usan las de respaldo.
  }
  const all = new Set(zones);
  all.add("UTC");
  for (const zone of include) if (zone) all.add(zone);
  return [...all].sort((a, b) => a.localeCompare(b));
}

/** Nombre legible de una zona: `America/Costa_Rica` → `America/Costa Rica`. */
export function zoneLabel(zone: string): string {
  return zone.replaceAll("_", " ");
}

/** La zona del dispositivo, o `null` si el navegador no la informa. */
export function deviceZone(): string | null {
  try {
    return new Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch {
    return null;
  }
}

/** La hora de ahora en esa zona (p. ej. «3:05 p. m.»), o `null` si el navegador no reconoce la zona. */
export function timeInZone(
  zone: string,
  now: Date = new Date(),
): string | null {
  try {
    return new Intl.DateTimeFormat("es-CR", {
      timeStyle: "short",
      timeZone: zone,
    }).format(now);
  } catch {
    return null;
  }
}
