/**
 * Lee lo que se sube o se pega para importar investigaciones o noticias. Acepta lo que entrega una IA de investigación: el JSON solo,
 * dentro de un bloque de código (```json) o seguido de notas en texto. El contenido puede ser un arreglo, un solo elemento o un
 * objeto con la lista en `items`, `investigaciones`, `articles`, `piezas`, `noticias` o `news`. El servidor valida cada campo.
 */
export const MAX_IMPORT_ITEMS = 30;

export type ImportParseFailure = "empty" | "invalid" | "none" | "tooMany";

export type ImportParse =
  { ok: true; items: unknown[] } | { ok: false; reason: ImportParseFailure };

const LIST_KEYS = [
  "items",
  "investigaciones",
  "articles",
  "piezas",
  "noticias",
  "news",
] as const;

function attempt(text: string): { value: unknown } | null {
  try {
    return { value: JSON.parse(text) as unknown };
  } catch {
    return null;
  }
}

/** Contenido de cada bloque de código con vallas (```), sin las vallas. */
function fencedBlocks(text: string): string[] {
  return [...text.matchAll(/```[a-z]*[ \t]*\r?\n([\s\S]*?)```/gi)].map(
    (match) => match[1] ?? "",
  );
}

/** Desde `start` (un `[` o un `{`), el trozo hasta su cierre, respetando las cadenas y sus escapes. */
function balancedFrom(text: string, start: number): string | null {
  let depth = 0;
  let inString = false;
  let escaped = false;
  for (let index = start; index < text.length; index++) {
    const char = text[index];
    if (inString) {
      if (escaped) escaped = false;
      else if (char === "\\") escaped = true;
      else if (char === '"') inString = false;
      continue;
    }
    if (char === '"') inString = true;
    else if (char === "[" || char === "{") depth++;
    else if (char === "]" || char === "}") {
      depth--;
      if (depth === 0) return text.slice(start, index + 1);
    }
  }
  return null;
}

function candidates(text: string): string[] {
  const found = [text, ...fencedBlocks(text)];
  for (const opener of ["[", "{"]) {
    const start = text.indexOf(opener);
    const slice = start < 0 ? null : balancedFrom(text, start);
    if (slice) found.push(slice);
  }
  return found;
}

function itemsOf(value: unknown): unknown[] {
  if (Array.isArray(value)) return value as unknown[];
  if (value !== null && typeof value === "object") {
    const record = value as Record<string, unknown>;
    for (const key of LIST_KEYS) {
      const inner = record[key];
      if (Array.isArray(inner)) return inner as unknown[];
    }
    return [value];
  }
  return [];
}

export function readImportText(raw: string): ImportParse {
  const text = raw.replace(/^\uFEFF/, "").trim();
  if (text === "") return { ok: false, reason: "empty" };

  let readable = false;
  for (const candidate of candidates(text)) {
    const parsed = attempt(candidate);
    if (!parsed) continue;
    readable = true;
    const items = itemsOf(parsed.value);
    if (items.length === 0) continue;
    return items.length > MAX_IMPORT_ITEMS
      ? { ok: false, reason: "tooMany" }
      : { ok: true, items };
  }
  return { ok: false, reason: readable ? "none" : "invalid" };
}
