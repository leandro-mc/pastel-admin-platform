import { strings } from "../strings";

const time = new Intl.DateTimeFormat("es-CR", {
  hour: "2-digit",
  minute: "2-digit",
});
const day = new Intl.DateTimeFormat("es-CR", {
  day: "numeric",
  month: "short",
});

const startOfDay = (date: Date) =>
  new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();

/** Cuándo fue la última actividad: la hora si es de hoy, «Ayer» o el día y el mes. */
export function formatWhen(iso: string, now = new Date()): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return "";
  const days = Math.round((startOfDay(now) - startOfDay(date)) / 86_400_000);
  if (days <= 0) return time.format(date);
  if (days === 1) return strings.list.yesterday;
  return day.format(date);
}
