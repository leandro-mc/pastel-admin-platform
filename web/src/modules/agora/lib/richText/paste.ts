import {
  escapeLineStart,
  escapeText,
  hasStructure,
  htmlToMarkdown,
} from "./domToMarkdown";

/** Topes para no congelar la página con un pegado enorme. */
const MAX_HTML = 1_500_000;
const MAX_TEXT = 400_000;

export type PastedContent = {
  markdown: string;
  /** De dónde salió: HTML con estructura (Word, Google Docs, una página), texto con Markdown o texto simple. */
  source: "html" | "markdown" | "text";
};

/** ¿El texto simple parece Markdown (títulos, listas, citas, vallas, negritas o enlaces)? */
export function looksLikeMarkdown(text: string): boolean {
  const block = text
    .split(/\r?\n/)
    .some((line) =>
      /^\s{0,3}(?:#{1,6}\s+\S|>\s?\S|[-*+]\s+\S|\d{1,9}[.)]\s+\S|```|~~~|(?:\*{3,}|-{3,}|_{3,})\s*$)/.test(
        line,
      ),
    );
  const inline =
    /\*\*[^*\n]+\*\*|__[^_\n]+__|\[[^\]\n]+\]\(https?:\/\/[^)\s]+\)|`[^`\n]+`/.test(
      text,
    );
  return block || inline;
}

/** Texto simple sin formato: un párrafo por línea no vacía. */
export function plainTextToMarkdown(text: string): string {
  return text
    .replace(/\r\n?/g, "\n")
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line !== "")
    .map((line) => escapeLineStart(escapeText(line)))
    .join("\n\n");
}

/**
 * Lo pegado como Markdown de Ágora, venga de donde venga: HTML de Word o Google Docs (se limpia), Markdown en texto
 * (se interpreta) o texto simple. Devuelve `null` si no hay nada utilizable.
 */
export function pastedContent(
  data: Pick<DataTransfer, "getData" | "types">,
): PastedContent | null {
  const html = data.getData("text/html");
  const text = data.getData("text/plain");
  // VS Code y otros editores de código copian el texto con colores en HTML: lo que vale es el texto.
  const fromCodeEditor = Array.from(data.types).includes("vscode-editor-data");

  if (
    html &&
    html.length <= MAX_HTML &&
    !fromCodeEditor &&
    hasStructure(html)
  ) {
    const markdown = htmlToMarkdown(html);
    if (markdown !== "") return { markdown, source: "html" };
  }
  if (!text || text.length > MAX_TEXT) return null;
  return looksLikeMarkdown(text)
    ? { markdown: text, source: "markdown" }
    : { markdown: plainTextToMarkdown(text), source: "text" };
}
