/** Formato y cálculos puros de las pantallas Respaldos y Almacenamiento (español de Costa Rica, UTC−6 sin horario de verano). */

const CR_OFFSET_HOURS = 6;
const UNITS = ["B", "KiB", "MiB", "GiB", "TiB"] as const;

const number = (value: number, digits: number) =>
  value.toLocaleString("es-CR", {
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
  });

/** Tamaño en unidades binarias (KiB, MiB, GiB), con un decimal desde KiB. */
export function formatBytes(bytes: number): string {
  const sign = bytes < 0 ? "−" : "";
  let value = Math.abs(bytes);
  let unit = 0;
  while (value >= 1024 && unit < UNITS.length - 1) {
    value /= 1024;
    unit += 1;
  }
  return `${sign}${unit === 0 ? number(value, 0) : number(value, 1)} ${UNITS[unit]}`;
}

/** Cambio de tamaño con signo explícito (crecimiento o reducción). */
export function formatSignedBytes(bytes: number): string {
  if (bytes === 0) return "0 B";
  return `${bytes > 0 ? "+" : ""}${formatBytes(bytes)}`;
}

export function formatPercent(percent: number): string {
  return `${number(percent, 1)} %`;
}

export function formatCount(value: number): string {
  return value.toLocaleString("es-CR");
}

export function formatDuration(ms: number): string {
  if (ms < 1000) return "menos de 1 s";
  const seconds = Math.round(ms / 1000);
  if (seconds < 60) return `${seconds} s`;
  const minutes = Math.floor(seconds / 60);
  const rest = seconds % 60;
  return rest === 0 ? `${minutes} min` : `${minutes} min ${rest} s`;
}

/** Fecha y hora en la hora de Costa Rica (la de quien administra), sin depender de la zona del navegador. */
export function formatCostaRica(iso: string): string {
  return new Intl.DateTimeFormat("es-CR", {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone: "America/Costa_Rica",
  }).format(new Date(iso));
}

/** Un día `YYYY-MM-DD` (fecha sin hora) en formato largo. No se desplaza por la zona horaria. */
export function formatDay(day: string): string {
  return new Intl.DateTimeFormat("es-CR", {
    dateStyle: "long",
    timeZone: "UTC",
  }).format(new Date(`${day}T12:00:00Z`));
}

/** `07:00 UTC (01:00 hora de Costa Rica)`. */
export function hourLabel(hourUtc: number): string {
  const pad = (value: number) => String(value).padStart(2, "0");
  const local = (hourUtc - CR_OFFSET_HOURS + 24) % 24;
  return `${pad(hourUtc)}:00 UTC (${pad(local)}:00 hora de Costa Rica)`;
}

/** Antigüedad legible: «hace 3 h», «hace 2 días». */
export function ageLabel(iso: string, now: Date): string {
  const minutes = Math.max(
    0,
    Math.floor((now.getTime() - new Date(iso).getTime()) / 60_000),
  );
  if (minutes < 60) return "hace menos de una hora";
  const hours = Math.floor(minutes / 60);
  if (hours < 48) return hours === 1 ? "hace 1 hora" : `hace ${hours} horas`;
  const days = Math.floor(hours / 24);
  return `hace ${days} días`;
}

const PERIOD_SECONDS: Record<string, number> = {
  every_6h: 6 * 3600,
  every_12h: 12 * 3600,
  daily: 24 * 3600,
  weekly: 7 * 24 * 3600,
};
/** Domingo 1970-01-04 00:00 UTC: ancla común de todos los ciclos (la misma que usa el servidor y la compuerta). */
const SUNDAY_ANCHOR_SECONDS = 259_200;

/**
 * Primer ciclo del flujo (`gateHours` UTC al minuto `gateMinute`) que atiende el próximo ciclo de la frecuencia elegida,
 * contando desde `now`. Es la vista previa del formulario; no sabe si el ciclo en curso ya está cubierto por un respaldo
 * (eso lo dice el servidor en «Próximo respaldo»). Nulo si los respaldos programados están desactivados.
 */
export function nextScheduledCycle(
  now: Date,
  frequency: string,
  hourUtc: number,
  gateMinute: number,
  gateHours: readonly number[],
): Date | null {
  const period = PERIOD_SECONDS[frequency];
  if (period === undefined) return null;
  const anchor = SUNDAY_ANCHOR_SECONDS + hourUtc * 3600;
  const nowSeconds = Math.floor(now.getTime() / 1000);
  const slot =
    anchor + (Math.floor((nowSeconds - anchor) / period) + 1) * period;
  return nextGateTick(new Date(slot * 1000), gateMinute, gateHours);
}

/** Primer ciclo del flujo en o después de `from` (las mismas horas y minuto que el cron de `backup.yml`). */
export function nextGateTick(
  from: Date,
  gateMinute: number,
  gateHours: readonly number[],
): Date {
  const hours = [...gateHours].sort((a, b) => a - b);
  const day = new Date(from.getTime());
  day.setUTCHours(0, gateMinute, 0, 0);
  for (let offset = 0; offset <= 1; offset += 1) {
    for (const hour of hours) {
      const tick = new Date(day.getTime());
      tick.setUTCDate(tick.getUTCDate() + offset);
      tick.setUTCHours(hour, gateMinute, 0, 0);
      if (tick.getTime() >= from.getTime()) return tick;
    }
  }
  return from;
}
