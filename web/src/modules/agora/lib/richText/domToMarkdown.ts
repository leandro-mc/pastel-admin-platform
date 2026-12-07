import { isSafeHref } from "../markdown";

/**
 * Convierte un árbol DOM en el Markdown de Ágora (el subconjunto que lee `lib/markdown.ts`): títulos, párrafos, citas, listas,
 * código, regla, **negrita**, *cursiva*, `código` y enlaces. Sirve para dos cosas con el mismo código: guardar lo que se escribe
 * en el editor y limpiar lo que se pega desde Word, Google Docs o una página web (HTML que nunca se inserta tal cual).
 *
 * Todo lo que no cabe en ese subconjunto se descarta o se aplana: imágenes, estilos, colores, tablas (cada fila pasa a un
 * párrafo) y listas anidadas (sus elementos pasan al mismo nivel).
 */

const SKIP = new Set([
  "SCRIPT",
  "STYLE",
  "META",
  "LINK",
  "TITLE",
  "HEAD",
  "IMG",
  "PICTURE",
  "SVG",
  "IFRAME",
  "OBJECT",
  "EMBED",
  "VIDEO",
  "AUDIO",
  "CANVAS",
  "NOSCRIPT",
  "TEMPLATE",
  "FORM",
  "INPUT",
  "BUTTON",
  "SELECT",
  "TEXTAREA",
]);

const BLOCK = new Set([
  "P",
  "DIV",
  "H1",
  "H2",
  "H3",
  "H4",
  "H5",
  "H6",
  "UL",
  "OL",
  "LI",
  "BLOCKQUOTE",
  "PRE",
  "HR",
  "TABLE",
  "THEAD",
  "TBODY",
  "TFOOT",
  "TR",
  "SECTION",
  "ARTICLE",
  "HEADER",
  "FOOTER",
  "MAIN",
  "ASIDE",
  "NAV",
  "FIGURE",
  "FIGCAPTION",
  "ADDRESS",
  "DL",
  "DT",
  "DD",
  "DETAILS",
  "SUMMARY",
]);

const BLOCK_SELECTOR = [...BLOCK].map((tag) => tag.toLowerCase()).join(",");

type Emphasis = { bold: boolean; italic: boolean };

export type ToMarkdownOptions = {
  /** Nivel de título HTML que pasa a ser el «Título» de Ágora (`#`). En el editor es 2; al pegar se toma el menor que haya. */
  headingBase?: number;
};

/* ----- Texto ----- */

/** Escapa lo que el intérprete tomaría por formato. Los escapes los lee `parseInline` (`lib/markdown.ts`). */
export function escapeText(text: string): string {
  return text.replace(
    /[\\`*_[\]<&]/g,
    (char, offset: number, whole: string) => {
      switch (char) {
        case "_": {
          const before = whole[offset - 1] ?? "";
          const after = whole[offset + 1] ?? "";
          return /[A-Za-z0-9]/.test(before) && /[A-Za-z0-9]/.test(after)
            ? char
            : "\\_";
        }
        case "<":
          return /[A-Za-z/!?]/.test(whole[offset + 1] ?? "") ? "&lt;" : "<";
        case "&":
          return /^(?:lt|amp);/.test(whole.slice(offset + 1, offset + 5))
            ? "&amp;"
            : "&";
        default:
          return `\\${char}`;
      }
    },
  );
}

/** Un párrafo que empieza como un título, lista, cita, regla o valla se leería como eso: se escapa su primer carácter. */
export function escapeLineStart(paragraph: string): string {
  return paragraph
    .replace(/^(#{1,6})(\s)/, "\\$1$2")
    .replace(/^>/, "\\>")
    .replace(/^([-+])(\s)/, "\\$1$2")
    .replace(/^(\d{1,9})([.)])(\s)/, "$1\\$2$3")
    .replace(/^(-{3,})\s*$/, "\\$1")
    .replace(/^(~~~)/, "\\$1");
}

const collapse = (text: string) => text.replace(/[\s\u00a0\u200b]+/g, " ");

/* ----- Estilos en línea (Word y Google Docs formatean con `style`, no con etiquetas) ----- */

const styleOf = (el: Element) => el.getAttribute("style") ?? "";
const isBoldStyle = (style: string) =>
  /font-weight:\s*(bold|bolder|[6-9]00)\b/i.test(style);
const isNormalWeight = (style: string) =>
  /font-weight:\s*(normal|[1-5]00|lighter)\b/i.test(style);
const isItalicStyle = (style: string) =>
  /font-style:\s*(italic|oblique)/i.test(style);
const isNormalStyle = (style: string) => /font-style:\s*normal/i.test(style);

function emphasisOf(el: Element): Emphasis {
  const style = styleOf(el);
  const tag = el.tagName;
  const bold =
    tag === "B" || tag === "STRONG"
      ? !isNormalWeight(style)
      : isBoldStyle(style);
  const italic =
    tag === "I" || tag === "EM" ? !isNormalStyle(style) : isItalicStyle(style);
  return { bold, italic };
}

/** Envuelve en negrita o cursiva sin dejar espacios pegados al marcador ni producir `***`, que el intérprete no entiende. */
function wrap(inner: string, kind: "strong" | "em"): string {
  const parts = /^(\s*)([\s\S]*?)(\s*)$/.exec(inner);
  const core = parts?.[2] ?? "";
  if (!parts || core === "") return inner;
  const edge = /^[*_]|[*_]$/.test(core);
  const mark = kind === "strong" ? (edge ? "__" : "**") : edge ? "_" : "*";
  return `${parts[1]}${mark}${core}${mark}${parts[3]}`;
}

/** Quita el redireccionamiento que Google Docs pone a los enlaces (`google.com/url?q=…`). */
function cleanHref(raw: string | null): string | null {
  let href = (raw ?? "").trim();
  try {
    const url = new URL(href);
    if (
      /^(www\.)?google\.[a-z.]+$/i.test(url.hostname) &&
      url.pathname === "/url"
    ) {
      href = url.searchParams.get("q") ?? href;
    }
  } catch {
    // Relativo o inválido: lo decide `isSafeHref`.
  }
  if (!isSafeHref(href)) return null;
  return href.replace(/\(/g, "%28").replace(/\)/g, "%29");
}

const isWordBullet = (el: Element) => /mso-list:\s*ignore/i.test(styleOf(el));

function inline(node: Node, state: Emphasis): string {
  if (node.nodeType === 3) return escapeText(collapse(node.nodeValue ?? ""));
  if (node.nodeType !== 1) return "";
  const el = node as Element;
  const tag = el.tagName;
  if (SKIP.has(tag) || isWordBullet(el)) return "";
  if (tag === "BR") return "\n";

  const children = (next: Emphasis = state) =>
    Array.from(el.childNodes)
      .map((child) => inline(child, next))
      .join("");

  // Un bloque dentro de texto corrido: se lee como texto, separado por espacios.
  if (BLOCK.has(tag)) return ` ${children()} `;

  if (tag === "A") {
    const href = cleanHref(el.getAttribute("href"));
    const text = children();
    return href && text.trim() !== "" ? `[${text}](${href})` : text;
  }

  if (tag === "CODE" || tag === "KBD" || tag === "SAMP" || tag === "TT") {
    const raw = (el.textContent ?? "").replace(/\s+/g, " ").trim();
    return raw === "" || raw.includes("`") ? escapeText(raw) : `\`${raw}\``;
  }

  const own = emphasisOf(el);
  const bold = own.bold && !state.bold;
  const italic = own.italic && !state.italic;
  let out = children({
    bold: state.bold || bold,
    italic: state.italic || italic,
  });
  if (italic) out = wrap(out, "em");
  if (bold) out = wrap(out, "strong");
  return out;
}

const inlineOf = (nodes: Node[], state: Emphasis) =>
  nodes.map((node) => inline(node, state)).join("");

const NO_EMPHASIS: Emphasis = { bold: false, italic: false };

/** Texto de una línea: los saltos suaves pasan a espacios y se recorta. */
const oneLine = (text: string) => text.replace(/\s*\n\s*/g, " ").trim();

/** Un párrafo por cada bloque de texto; dos saltos seguidos (`<br><br>`) separan párrafos. */
function pushParagraphs(text: string, out: string[]): void {
  for (const part of text.split(/\n[\s]*\n/)) {
    const line = oneLine(part);
    if (line !== "") out.push(escapeLineStart(line));
  }
}

/* ----- Listas ----- */

/**
 * Ágora solo tiene listas de un nivel: los ítems de una lista anidada pasan a la lista exterior, con su mismo tipo de
 * marcador y su misma numeración, para que no se partan en tres listas distintas.
 */
function listLines(
  list: Element,
  lines: string[],
  outer?: { ordered: boolean; count: { n: number } },
): void {
  const ordered = outer?.ordered ?? list.tagName === "OL";
  const count = outer?.count ?? { n: 1 };
  const context = { ordered, count };
  for (const child of Array.from(list.children)) {
    if (child.tagName === "UL" || child.tagName === "OL") {
      listLines(child, lines, context);
      continue;
    }
    if (child.tagName !== "LI") continue;
    const own = Array.from(child.childNodes).filter(
      (node) =>
        !(
          node.nodeType === 1 &&
          ["UL", "OL"].includes((node as Element).tagName)
        ),
    );
    const text = oneLine(inlineOf(own, NO_EMPHASIS));
    if (text !== "") {
      lines.push(ordered ? `${count.n++}. ${text}` : `- ${text}`);
    }
    for (const nested of Array.from(child.children)) {
      if (nested.tagName === "UL" || nested.tagName === "OL") {
        listLines(nested, lines, context);
      }
    }
  }
}

/** Párrafo de lista del Word antiguo: `class="MsoListParagraph"` o `style="mso-list:l0 level1 lfo1"`. */
function isWordListParagraph(el: Element): boolean {
  if (el.tagName !== "P") return false;
  const cls = el.getAttribute("class") ?? "";
  return (
    /^MsoList/i.test(cls) || /mso-list:\s*(?!ignore|none)/i.test(styleOf(el))
  );
}

function wordListOrdered(el: Element): boolean {
  const bullet = Array.from(el.querySelectorAll("span")).find(isWordBullet);
  return /^\(?[0-9a-z]{1,4}[.)]/i.test((bullet?.textContent ?? "").trim());
}

/* ----- Bloques ----- */

const containsBlock = (el: Element) =>
  el.querySelector(BLOCK_SELECTOR) !== null;

function collectBlocks(parent: Node, out: string[], base: number): void {
  const children = Array.from(parent.childNodes);
  let run: Node[] = [];
  const flush = () => {
    if (run.length > 0) pushParagraphs(inlineOf(run, NO_EMPHASIS), out);
    run = [];
  };

  for (let i = 0; i < children.length; i++) {
    const node = children[i];
    if (!node) continue;
    if (node.nodeType !== 1) {
      if (node.nodeType === 3) run.push(node);
      continue;
    }
    const el = node as Element;
    const tag = el.tagName;
    if (SKIP.has(tag)) continue;

    const isBlock = BLOCK.has(tag) || (tag !== "BR" && containsBlock(el));
    if (!isBlock) {
      run.push(el);
      continue;
    }
    flush();

    if (isWordListParagraph(el)) {
      const ordered = wordListOrdered(el);
      const lines: string[] = [];
      let number = 1;
      let j = i;
      for (; j < children.length; j++) {
        const sibling = children[j];
        if (!sibling) continue;
        if (sibling.nodeType === 3 && (sibling.nodeValue ?? "").trim() === "") {
          continue;
        }
        if (
          sibling.nodeType !== 1 ||
          !isWordListParagraph(sibling as Element)
        ) {
          break;
        }
        const text = oneLine(inlineOf([sibling], NO_EMPHASIS));
        if (text !== "")
          lines.push(ordered ? `${number++}. ${text}` : `- ${text}`);
      }
      i = j - 1;
      if (lines.length > 0) out.push(lines.join("\n"));
      continue;
    }

    const heading = /^H([1-6])$/.exec(tag);
    if (heading) {
      const level = Number(heading[1]);
      const depth = Math.min(Math.max(level - base + 1, 1), 3);
      const text = oneLine(
        inlineOf(Array.from(el.childNodes), { bold: true, italic: false }),
      );
      if (text !== "") out.push(`${"#".repeat(depth)} ${text}`);
      continue;
    }

    switch (tag) {
      case "UL":
      case "OL": {
        const lines: string[] = [];
        listLines(el, lines);
        if (lines.length > 0) out.push(lines.join("\n"));
        break;
      }
      case "LI": {
        const text = oneLine(inlineOf(Array.from(el.childNodes), NO_EMPHASIS));
        if (text !== "") out.push(`- ${text}`);
        break;
      }
      case "BLOCKQUOTE": {
        const inner: string[] = [];
        collectBlocks(el, inner, base);
        if (inner.length > 0) {
          out.push(
            inner
              .join("\n\n")
              .split("\n")
              .map((line) => (line === "" ? ">" : `> ${line}`))
              .join("\n"),
          );
        }
        break;
      }
      case "PRE": {
        const code = (el.textContent ?? "")
          .replace(/\r\n?/g, "\n")
          .replace(/\n+$/, "");
        if (code.trim() !== "") out.push(`\`\`\`\n${code}\n\`\`\``);
        break;
      }
      case "HR":
        out.push("---");
        break;
      case "TABLE": {
        for (const row of Array.from(el.querySelectorAll("tr"))) {
          const cells = Array.from(row.children)
            .map((cell) =>
              oneLine(inlineOf(Array.from(cell.childNodes), NO_EMPHASIS)),
            )
            .filter((cell) => cell !== "");
          if (cells.length > 0) out.push(escapeLineStart(cells.join(" · ")));
        }
        break;
      }
      default:
        collectBlocks(el, out, base);
    }
  }
  flush();
}

/** Nivel de título más alto (el menor número) que hay en el árbol; 2 si no hay títulos. */
export function lowestHeadingLevel(root: ParentNode): number {
  let lowest = 7;
  for (const heading of Array.from(
    root.querySelectorAll("h1,h2,h3,h4,h5,h6"),
  )) {
    if ((heading.textContent ?? "").trim() === "") continue;
    lowest = Math.min(lowest, Number(heading.tagName.slice(1)));
  }
  return lowest === 7 ? 2 : lowest;
}

/** Markdown de un árbol DOM. */
export function domToMarkdown(
  root: Node,
  options: ToMarkdownOptions = {},
): string {
  const out: string[] = [];
  collectBlocks(root, out, options.headingBase ?? 2);
  return out.join("\n\n").trim();
}

/**
 * Markdown de un HTML pegado (Word, Google Docs, una página web). El HTML se interpreta en un documento aparte, sin
 * ejecutar nada ni cargar imágenes, y solo se conserva el subconjunto de Ágora.
 */
export function htmlToMarkdown(html: string): string {
  const doc = new DOMParser().parseFromString(html, "text/html");
  return domToMarkdown(doc.body, { headingBase: lowestHeadingLevel(doc.body) });
}

/** ¿Trae el HTML estructura real (párrafos, títulos, listas, negritas, enlaces) o es solo texto con estilos? */
export function hasStructure(html: string): boolean {
  const doc = new DOMParser().parseFromString(html, "text/html");
  return (
    doc.body.querySelector(
      "p,h1,h2,h3,h4,h5,h6,ul,ol,li,blockquote,table,pre,br,b,strong,i,em,a[href],hr",
    ) !== null
  );
}
