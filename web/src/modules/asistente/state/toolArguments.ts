import { strings } from "../strings";
import { humanizeKey } from "./resultView";

export type ArgumentRow = { label: string; value: string };

const MAX_ROWS = 40;
const MAX_VALUE = 300;

function scalar(value: unknown): string {
  if (value === null || value === undefined || value === "") return "—";
  if (typeof value === "boolean")
    return value ? strings.tool.yes : strings.tool.no;
  const text = typeof value === "string" ? value : String(value);
  return text.length > MAX_VALUE ? `${text.slice(0, MAX_VALUE)}…` : text;
}

function collect(value: unknown, path: string, rows: ArgumentRow[]): void {
  if (rows.length >= MAX_ROWS) return;
  if (Array.isArray(value)) {
    if (value.every((item) => typeof item !== "object" || item === null)) {
      rows.push({ label: path, value: value.map(scalar).join(", ") || "—" });
      return;
    }
    value.forEach((item, index) => collect(item, `${path} ${index + 1}`, rows));
    return;
  }
  if (typeof value === "object" && value !== null) {
    const entries = Object.entries(value);
    if (entries.length === 0 && path) rows.push({ label: path, value: "—" });
    for (const [key, inner] of entries)
      collect(
        inner,
        path ? `${path} › ${humanizeKey(key)}` : humanizeKey(key),
        rows,
      );
    return;
  }
  rows.push({ label: path, value: scalar(value) });
}

/**
 * Argumentos de una herramienta como filas «dato → valor» legibles: los anidados se aplanan con `›`, las listas simples se
 * unen con comas, lo vacío se ve como «—» y lo largo se recorta. Es solo para mostrar; la ejecución usa lo guardado en el servidor.
 */
export function argumentRows(args: unknown): ArgumentRow[] {
  const rows: ArgumentRow[] = [];
  if (args === undefined || args === null) return rows;
  collect(args, "", rows);
  return rows;
}

/** Hora local `HH:mm` de un instante ISO, o `null` si no es válido. */
export function timeOf(iso: string | undefined): string | null {
  if (!iso) return null;
  const date = new Date(iso);
  return Number.isNaN(date.getTime())
    ? null
    : date.toLocaleTimeString("es-CR", { hour: "2-digit", minute: "2-digit" });
}

export function isExpired(iso: string | undefined, now = Date.now()): boolean {
  if (!iso) return false;
  const time = new Date(iso).getTime();
  return !Number.isNaN(time) && time <= now;
}
