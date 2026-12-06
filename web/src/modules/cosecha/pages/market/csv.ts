/** Lectura de listas pegadas desde una hoja de cálculo (tabulaciones) o de un CSV (coma o punto y coma, con comillas). */
export type Sheet = { headers: string[]; rows: string[][] };

export const importFields = [
  "organization",
  "website",
  "email",
  "name",
  "roleTitle",
  "phone",
  "country",
  "city",
  "type",
] as const;
export type ImportField = (typeof importFields)[number];

function delimiterOf(firstLine: string): string {
  const count = (mark: string) => firstLine.split(mark).length - 1;
  if (count("\t") > 0) return "\t";
  return count(";") > count(",") ? ";" : ",";
}

export function parseSheet(text: string): Sheet {
  const source = text.replace(/^\uFEFF/, "").replace(/\r\n?/g, "\n");
  const delimiter = delimiterOf(source.split("\n", 1)[0] ?? "");
  const table: string[][] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < source.length; i++) {
    const char = source[i];
    if (quoted) {
      if (char !== '"') cell += char;
      else if (source[i + 1] === '"') {
        cell += '"';
        i++;
      } else quoted = false;
    } else if (char === '"' && cell === "") quoted = true;
    else if (char === delimiter) {
      row.push(cell);
      cell = "";
    } else if (char === "\n") {
      table.push([...row, cell]);
      row = [];
      cell = "";
    } else cell += char;
  }
  if (cell !== "" || row.length > 0) table.push([...row, cell]);
  const filled = table
    .map((line) => line.map((value) => value.trim()))
    .filter((line) => line.some((value) => value !== ""));
  return { headers: filled[0] ?? [], rows: filled.slice(1) };
}

const guesses: Record<ImportField, RegExp> = {
  organization: /organiza|empresa|negocio|company|nombre comercial/,
  website: /web|sitio|url|pagina/,
  email: /correo|e-?mail/,
  name: /contacto|persona|^nombre$|name/,
  roleTitle: /cargo|puesto|role|title/,
  phone: /tel|phone|celular|whats/,
  country: /pais|country/,
  city: /ciudad|city|canton|zona/,
  type: /tipo|type|categor/,
};

const plain = (text: string) =>
  text
    .toLowerCase()
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "");

/** Columna sugerida para cada dato según su encabezado; cada columna se usa una sola vez. */
export function guessColumns(headers: string[]): Record<ImportField, number> {
  const used = new Set<number>();
  const order: ImportField[] = [
    "email",
    "website",
    "phone",
    "country",
    "city",
    "type",
    "roleTitle",
    "organization",
    "name",
  ];
  const result = {} as Record<ImportField, number>;
  for (const field of order) {
    const index = headers.findIndex(
      (header, i) => !used.has(i) && guesses[field].test(plain(header)),
    );
    result[field] = index;
    if (index >= 0) used.add(index);
  }
  return result;
}

export function toImportRows(
  sheet: Sheet,
  columns: Record<ImportField, number>,
): Partial<Record<ImportField, string>>[] {
  return sheet.rows.map((row) =>
    Object.fromEntries(
      importFields
        .filter((field) => columns[field] >= 0 && row[columns[field]])
        .map((field) => [field, row[columns[field]]]),
    ),
  );
}
