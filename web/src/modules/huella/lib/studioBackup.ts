import {
  STUDIO_BACKUP_VERSION,
  studioBackupSchema,
  type SectionOutcome,
  type StudioImportResult,
} from "../api/schemas";

/** Tope para leer el archivo en memoria (un respaldo real pesa unos pocos MB). */
export const MAX_STUDIO_FILE_BYTES = 60_000_000;
/**
 * nginx limita el cuerpo de una petición a 1 MB: el archivo se envía en partes que caben bajo ese límite (con margen para
 * el sobre de cada parte).
 */
export const MAX_BATCH_BYTES = 900_000;

/** Las secciones con filas, en el orden en que se importan: las ofertas primero, porque los documentos las citan por id. */
export const LIST_SECTIONS = [
  "offers",
  "cvVersions",
  "letters",
  "emails",
] as const;
export type ListSection = (typeof LIST_SECTIONS)[number];
export type Section = ListSection | "publicContent";

export type StudioCounts = Record<ListSection, number> & {
  publicContent: boolean;
};

export type ReadStudioBackup =
  | {
      ok: true;
      raw: Record<string, unknown>;
      exportedAt: string | null;
      counts: StudioCounts;
    }
  | { ok: false; reason: "too_big" | "not_json" | "not_backup" | "too_new" };

/** Una parte del archivo: una sola sección (o un tramo de ella) y dónde empieza dentro de la lista original. */
export type StudioBatch = {
  section: Section;
  start: number;
  body: Record<string, unknown>;
};

const encoder = new TextEncoder();
const byteLength = (value: unknown) =>
  encoder.encode(JSON.stringify(value)).length;

/**
 * Lee un respaldo de ofertas y documentos: comprueba tamaño, JSON y formato y cuenta qué trae. No valida el contenido (lo
 * hace el servidor al importar); conserva el documento original para enviarlo sin cambios.
 */
export function readStudioBackup(
  text: string,
  bytes: number,
): ReadStudioBackup {
  if (bytes > MAX_STUDIO_FILE_BYTES) return { ok: false, reason: "too_big" };
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch {
    return { ok: false, reason: "not_json" };
  }
  const parsed = studioBackupSchema.safeParse(raw);
  if (!parsed.success) return { ok: false, reason: "not_backup" };
  if (parsed.data.version > STUDIO_BACKUP_VERSION)
    return { ok: false, reason: "too_new" };
  const publicContent = parsed.data.publicContent;
  return {
    ok: true,
    raw: raw as Record<string, unknown>,
    exportedAt: parsed.data.exportedAt ?? null,
    counts: {
      offers: parsed.data.offers.length,
      cvVersions: parsed.data.cvVersions.length,
      letters: parsed.data.letters.length,
      emails: parsed.data.emails.length,
      publicContent: publicContent != null,
    },
  };
}

/**
 * Parte el archivo en envíos que caben bajo `maxBytes`, una sección por envío y en el orden de importación. Cada parte es un
 * respaldo válido por sí sola (mismo formato y versión). Un elemento más grande que el tope va solo.
 */
export function splitStudioBackup(
  raw: Record<string, unknown>,
  maxBytes: number = MAX_BATCH_BYTES,
): StudioBatch[] {
  const header = {
    format: raw.format,
    version: raw.version,
    exportedAt: raw.exportedAt,
  };
  const overhead = byteLength(header) + 64;
  const batches: StudioBatch[] = [];

  for (const section of LIST_SECTIONS) {
    const items = Array.isArray(raw[section])
      ? (raw[section] as unknown[])
      : [];
    let start = 0;
    let current: unknown[] = [];
    let size = overhead;
    items.forEach((item, index) => {
      const itemSize = byteLength(item) + 1;
      if (current.length > 0 && size + itemSize > maxBytes) {
        batches.push({
          section,
          start,
          body: { ...header, [section]: current },
        });
        start = index;
        current = [];
        size = overhead;
      }
      current.push(item);
      size += itemSize;
    });
    if (current.length > 0)
      batches.push({ section, start, body: { ...header, [section]: current } });
  }

  if (raw.publicContent != null)
    batches.push({
      section: "publicContent",
      start: 0,
      body: { ...header, publicContent: raw.publicContent },
    });
  return batches;
}

const empty: SectionOutcome = { created: 0, updated: 0, unchanged: 0, kept: 0 };

/**
 * Junta los resultados de todas las partes en uno solo. Cada parte informa cuántas filas del servidor «se conservan» respecto
 * del servidor de ese momento; el total real se toma de la primera parte de la sección (lo que había antes de importar) y se
 * le restan las filas que el archivo tocó.
 */
export function mergeOutcomes(
  batches: readonly StudioBatch[],
  results: readonly StudioImportResult[],
): StudioImportResult {
  const outcomeOf = (section: ListSection): SectionOutcome => {
    const mine = results.filter((_, i) => batches[i]?.section === section);
    const first = mine[0]?.[section];
    if (!first) {
      // Sin partes de esta sección: todo lo que hay se conserva (cualquier respuesta lo informa igual).
      return results[0]?.[section] ?? empty;
    }
    const sum = (key: "created" | "updated" | "unchanged") =>
      mine.reduce((n, r) => n + r[section][key], 0);
    const matched = sum("updated") + sum("unchanged");
    return {
      created: sum("created"),
      updated: sum("updated"),
      unchanged: sum("unchanged"),
      kept: first.kept + first.updated + first.unchanged - matched,
    };
  };
  const content = results.filter(
    (_, i) => batches[i]?.section === "publicContent",
  );
  return {
    dryRun: results.every((r) => r.dryRun),
    offers: outcomeOf("offers"),
    cvVersions: outcomeOf("cvVersions"),
    letters: outcomeOf("letters"),
    emails: outcomeOf("emails"),
    publicContentSections: content.reduce(
      (n, r) => n + r.publicContentSections,
      0,
    ),
    skippedPublicContent: [
      ...new Set(content.flatMap((r) => r.skippedPublicContent)),
    ],
  };
}

/**
 * Las posiciones de un error del servidor son las de su parte; esto las lleva a las del archivo completo
 * (`offers[2].rawText` de la parte que empezaba en 40 → `offers[42].rawText`).
 */
export function shiftErrorPaths(
  errors: Record<string, string[]>,
  section: Section,
  start: number,
): Record<string, string[]> {
  if (start === 0) return errors;
  const pattern = new RegExp(`^${section}\\[(\\d+)\\]`);
  return Object.fromEntries(
    Object.entries(errors).map(([path, messages]) => [
      path.replace(
        pattern,
        (_, n: string) => `${section}[${Number(n) + start}]`,
      ),
      messages,
    ]),
  );
}

const SECTIONS: Record<string, string> = {
  offers: "Ofertas",
  cvVersions: "CV",
  letters: "Cartas",
  emails: "Correos",
  publicContent: "Perfil público",
  file: "Archivo",
};

/**
 * Lugar legible de un error del servidor: `offers[2].rawText` → «Ofertas · n.º 3 · rawText». Cada `[n]` es la posición
 * (desde 0) en la lista del archivo, y la pantalla la cuenta desde 1 como la persona.
 */
export function describeStudioPath(path: string): string {
  const [head = "", ...rest] = path.split(".");
  const match = /^(\w+)\[(\d+)\]$/.exec(head);
  const section = match?.[1] ?? head;
  const parts = [SECTIONS[section] ?? section];
  if (match) parts.push(`n.º ${Number(match[2]) + 1}`);
  parts.push(...rest);
  return parts.join(" · ");
}

/** ¿Hay algo que importar? (un archivo con todas las secciones vacías no cambiaría nada.) */
export const hasAnything = (counts: StudioCounts) =>
  counts.offers + counts.cvVersions + counts.letters + counts.emails > 0 ||
  counts.publicContent;
