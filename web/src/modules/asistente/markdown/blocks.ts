/** Bloques de un texto en markdown (subconjunto): párrafos, títulos, listas, citas, código, tablas y línea. Sin HTML. */
export type ListItem = { text: string; children: ListBlock | null };
export type ListBlock = { type: "list"; ordered: boolean; items: ListItem[] };
export type Block =
  | { type: "paragraph"; text: string }
  | { type: "heading"; level: 1 | 2 | 3; text: string }
  | ListBlock
  | { type: "code"; text: string; lang: string }
  | { type: "quote"; blocks: Block[] }
  | { type: "table"; header: string[]; rows: string[][] }
  | { type: "rule" };

const FENCE = /^ {0,3}(`{3,}|~{3,})\s*([\w+#.-]*)/;
const HEADING = /^ {0,3}(#{1,6})\s+(.*?)\s*#*\s*$/;
const RULE = /^ {0,3}([-*_])(?:\s*\1){2,}\s*$/;
const ITEM = /^(\s*)([-*+]|\d{1,9}[.)])\s+(.*)$/;
const QUOTE = /^ {0,3}>\s?/;
const TABLE_SEPARATOR = /^\s*\|?\s*:?-{1,}:?\s*(\|\s*:?-{1,}:?\s*)*\|?\s*$/;

/** Sangría de la línea en columnas (un tabulador cuenta como cuatro). */
const indentOf = (line: string) =>
  /^[ \t]*/.exec(line)![0].replace(/\t/g, "    ").length;

const cells = (line: string): string[] =>
  line
    .trim()
    .replace(/^\||\|$/g, "")
    .split(/(?<!\\)\|/)
    .map((cell) => cell.trim().replace(/\\\|/g, "|"));

const startsBlock = (line: string, next: string | undefined) =>
  FENCE.test(line) ||
  HEADING.test(line) ||
  RULE.test(line) ||
  QUOTE.test(line) ||
  ITEM.test(line) ||
  (line.includes("|") && next !== undefined && TABLE_SEPARATOR.test(next));

const isOrdered = (match: RegExpExecArray) => /\d/.test(match[2]!);

/** Lista (con un nivel de sublista por sangría) desde `start`; devuelve el bloque y la línea siguiente. */
function parseList(lines: string[], start: number): [ListBlock, number] {
  const first = ITEM.exec(lines[start]!)!;
  const base = indentOf(lines[start]!);
  const list: ListBlock = {
    type: "list",
    ordered: isOrdered(first),
    items: [],
  };
  let i = start;
  while (i < lines.length) {
    const line = lines[i]!;
    const match = ITEM.exec(line);
    if (line.trim() === "") {
      // Una línea en blanco no corta la lista si sigue otro elemento de ella (del mismo tipo o más adentro).
      const next = lines.slice(i + 1).find((l) => l.trim() !== "");
      const following = next ? ITEM.exec(next) : null;
      if (
        next &&
        following &&
        (indentOf(next) > base + 1 ||
          (indentOf(next) === base && isOrdered(following) === list.ordered))
      ) {
        i += 1;
        continue;
      }
      break;
    }
    if (match && indentOf(line) < base) break;
    if (match && indentOf(line) <= base + 1) {
      if (isOrdered(match) !== list.ordered) break;
      list.items.push({ text: match[3]!, children: null });
      i += 1;
    } else if (match && list.items.length > 0) {
      const [child, next] = parseList(lines, i);
      list.items[list.items.length - 1]!.children = child;
      i = next;
    } else if (list.items.length > 0 && !startsBlock(line, lines[i + 1])) {
      list.items[list.items.length - 1]!.text += `\n${line.trim()}`;
      i += 1;
    } else break;
  }
  return [list, i];
}

export function parseBlocks(source: string): Block[] {
  const lines = source.replace(/\r\n?/g, "\n").split("\n");
  const blocks: Block[] = [];
  for (let i = 0; i < lines.length;) {
    const line = lines[i]!;
    const fence = FENCE.exec(line);
    if (fence) {
      const mark = fence[1]!;
      const body: string[] = [];
      i += 1;
      while (i < lines.length && !lines[i]!.trim().startsWith(mark)) {
        body.push(lines[i]!);
        i += 1;
      }
      i += 1; // cierre (si falta, el resto es código: típico mientras llega el flujo)
      blocks.push({ type: "code", text: body.join("\n"), lang: fence[2]! });
    } else if (line.trim() === "") {
      i += 1;
    } else if (HEADING.test(line)) {
      const match = HEADING.exec(line)!;
      blocks.push({
        type: "heading",
        level: Math.min(match[1]!.length, 3) as 1 | 2 | 3,
        text: match[2]!,
      });
      i += 1;
    } else if (RULE.test(line)) {
      blocks.push({ type: "rule" });
      i += 1;
    } else if (QUOTE.test(line)) {
      const body: string[] = [];
      while (i < lines.length && QUOTE.test(lines[i]!)) {
        body.push(lines[i]!.replace(QUOTE, ""));
        i += 1;
      }
      blocks.push({ type: "quote", blocks: parseBlocks(body.join("\n")) });
    } else if (
      line.includes("|") &&
      TABLE_SEPARATOR.test(lines[i + 1] ?? "x")
    ) {
      const header = cells(line);
      const rows: string[][] = [];
      i += 2;
      while (i < lines.length && lines[i]!.includes("|") && lines[i]!.trim()) {
        rows.push(cells(lines[i]!));
        i += 1;
      }
      blocks.push({ type: "table", header, rows });
    } else if (ITEM.test(line)) {
      const [list, next] = parseList(lines, i);
      blocks.push(list);
      i = next;
    } else {
      const body = [line];
      i += 1;
      while (
        i < lines.length &&
        lines[i]!.trim() !== "" &&
        !startsBlock(lines[i]!, lines[i + 1])
      ) {
        body.push(lines[i]!);
        i += 1;
      }
      blocks.push({ type: "paragraph", text: body.join("\n") });
    }
  }
  return blocks;
}
