import { strings } from "../strings";

export type ParsedResult =
  { kind: "json"; value: unknown } | { kind: "text"; text: string };

export type Entry = { key: string; label: string; value: unknown };

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const ISO_DATE =
  /^(\d{4})-(\d{2})-(\d{2})(?:[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:\d{2})?)?$/;
const TITLE_KEYS = ["title", "name", "label", "subject", "description"];
const MAX_TEXT = 400;
const MAX_COMPACT = 240;

/**
 * Cierra un JSON que el servidor recortó por largo: se queda con lo último completo (hasta el último valor entero) y cierra lo
 * que quedó abierto. Devuelve `null` si no hay nada aprovechable.
 */
export function repairTruncatedJson(text: string): unknown {
  const stack: string[] = [];
  let inString = false;
  let escaped = false;
  let safe: { end: number; closers: string } | null = null;
  const closers = () =>
    [...stack]
      .reverse()
      .map((open) => (open === "{" ? "}" : "]"))
      .join("");
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (inString) {
      if (escaped) escaped = false;
      else if (char === "\\") escaped = true;
      else if (char === '"') inString = false;
      continue;
    }
    if (char === '"') inString = true;
    else if (char === "{" || char === "[") stack.push(char);
    else if (char === "}" || char === "]") {
      stack.pop();
      safe = { end: i + 1, closers: closers() };
    } else if (char === ",") safe = { end: i, closers: closers() };
  }
  if (!safe) return null;
  try {
    return JSON.parse(text.slice(0, safe.end) + safe.closers) as unknown;
  } catch {
    return null;
  }
}

/**
 * Interpreta lo que guardó el servidor: JSON válido, o texto (libre, o JSON recortado por largo que no se pudo recomponer).
 * Con `truncated`, un JSON cortado se recompone hasta su último valor completo.
 */
export function parseResult(text: string, truncated = false): ParsedResult {
  const trimmed = text.trim();
  if (trimmed.startsWith("{") || trimmed.startsWith("[")) {
    try {
      return { kind: "json", value: JSON.parse(trimmed) as unknown };
    } catch {
      const repaired = truncated ? repairTruncatedJson(trimmed) : null;
      if (repaired !== null) return { kind: "json", value: repaired };
    }
  }
  return { kind: "text", text: trimmed };
}

/** Un resumen que es un volcado de JSON (conversaciones guardadas antes de que el servidor dejara de volcarlo). */
export function looksLikeJson(text: string): boolean {
  const trimmed = text.trimStart();
  return trimmed.startsWith("{") || trimmed.startsWith("[");
}

export function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

export function isScalar(value: unknown): boolean {
  return typeof value !== "object" || value === null;
}

/** Lista sin objetos ni listas dentro: se muestra en una línea. */
export function isScalarList(value: unknown[]): boolean {
  return value.every(isScalar);
}

/** «dueDate» → «Vence»; lo que no está en el glosario, «Created at» a partir de camelCase o snake_case. */
export function humanizeKey(key: string): string {
  const known = strings.tool.fields[key];
  if (known) return known;
  const words = key
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/[_\-.]+/g, " ")
    .trim()
    .toLowerCase();
  return words ? words[0].toUpperCase() + words.slice(1) : key;
}

const isIdKey = (key: string) => key === "id" || /Id$|_id$/.test(key);

/** Los campos de un objeto en su orden, con los identificadores al final (son lo menos útil de leer). */
export function entriesOf(record: Record<string, unknown>): Entry[] {
  const entries = Object.entries(record).map(([key, value]) => ({
    key,
    label: humanizeKey(key),
    value,
  }));
  return [
    ...entries.filter((e) => !isIdKey(e.key)),
    ...entries.filter((e) => isIdKey(e.key)),
  ];
}

/** Título de un elemento de una lista: el primer texto entre los campos habituales. */
export function titleKeyOf(record: Record<string, unknown>): string | null {
  for (const key of TITLE_KEYS) {
    const value = record[key];
    if (typeof value === "string" && value.trim() && !GUID.test(value))
      return key;
  }
  return null;
}

export type ScalarView = { text: string; muted: boolean };

function formatDate(text: string): string | null {
  const match = ISO_DATE.exec(text);
  if (!match) return null;
  const dateOnly = text.length === 10;
  const date = dateOnly
    ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]))
    : new Date(text);
  if (Number.isNaN(date.getTime())) return null;
  return dateOnly
    ? date.toLocaleDateString("es-CR", {
        day: "numeric",
        month: "short",
        year: "numeric",
      })
    : date.toLocaleString("es-CR", {
        day: "numeric",
        month: "short",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
      });
}

/** Un valor simple para leer: Sí/No, fechas locales, números con separador, identificadores atenuados y textos largos recortados. */
export function formatScalar(value: unknown): ScalarView {
  if (value === null || value === undefined || value === "")
    return { text: "—", muted: true };
  if (typeof value === "boolean")
    return { text: value ? strings.tool.yes : strings.tool.no, muted: false };
  if (typeof value === "number") {
    const plain = Number.isInteger(value) && Math.abs(value) < 100_000;
    return {
      text: plain
        ? String(value)
        : value.toLocaleString("es-CR", { maximumFractionDigits: 6 }),
      muted: false,
    };
  }
  const text = typeof value === "string" ? value : String(value);
  if (GUID.test(text)) return { text, muted: true };
  const date = formatDate(text);
  if (date) return { text: date, muted: false };
  return {
    text: text.length > MAX_TEXT ? `${text.slice(0, MAX_TEXT)}…` : text,
    muted: false,
  };
}

/** Texto corrido de algo anidado muy hondo: «Nombre: valor; …», sin llaves ni comillas. */
export function compactText(value: unknown): string {
  const out = compact(value);
  return out.length > MAX_COMPACT ? `${out.slice(0, MAX_COMPACT)}…` : out;
}

function compact(value: unknown): string {
  if (Array.isArray(value)) return value.map(compact).join(", ") || "—";
  if (isRecord(value))
    return (
      entriesOf(value)
        .map((e) => `${e.label}: ${compact(e.value)}`)
        .join("; ") || "—"
    );
  return formatScalar(value).text;
}

/** Texto libre acotado (no se recorta el valor entero: es solo para no llenar la pantalla). */
export function clipText(text: string, max = 1200): string {
  return text.length > max ? `${text.slice(0, max)}…` : text;
}
