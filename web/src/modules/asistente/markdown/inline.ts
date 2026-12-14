/**
 * Texto enriquecido en línea, sin HTML: negrita, cursiva, código, enlaces y saltos de línea. El resultado es un árbol de
 * datos que `Markdown.tsx` convierte en elementos de React; nunca se interpreta HTML ni se inserta como cadena.
 */
export type Inline =
  | { type: "text"; text: string }
  | { type: "code"; text: string }
  | { type: "strong" | "em"; children: Inline[] }
  | { type: "link"; href: string; children: Inline[] }
  | { type: "br" };

/** Solo `https:` y sin usuario ni clave en la dirección; todo lo demás (`javascript:`, `data:`, `http:`…) no es un enlace. */
export function safeHttpsUrl(raw: string): string | null {
  try {
    const url = new URL(raw.trim());
    if (url.protocol !== "https:" || url.username || url.password) return null;
    return url.href;
  } catch {
    return null;
  }
}

const ESCAPABLE = /[\\`*_{}[\]()#+\-.!|>~]/;
const WORD = /[\p{L}\p{N}]/u;
const TRAILING = /[.,;:!?'")\]]+$/;

/** Posición del cierre que empareja con `open`, o -1. Para `*`/`_` el cierre no puede quedar pegado a un espacio. */
function findClose(src: string, from: number, mark: string): number {
  for (let i = from; i < src.length; i++) {
    if (src[i] === "\\") {
      i += 1;
      continue;
    }
    if (src[i] === "`") {
      const end = src.indexOf("`", i + 1);
      if (end > 0) i = end;
      continue;
    }
    if (!src.startsWith(mark, i) || /\s/.test(src[i - 1] ?? "")) continue;
    // `*` simple no debe cerrarse con la primera mitad de un `**`.
    if (mark.length === 1 && src[i + 1] === mark) {
      i += 1;
      continue;
    }
    if (mark.startsWith("_") && WORD.test(src[i + mark.length] ?? "")) continue;
    if (i > from) return i;
  }
  return -1;
}

/** `[texto](https://…)`: los nodos que produce (el enlace, o solo su texto si la dirección no es segura) y dónde termina. */
function parseLink(
  src: string,
  at: number,
): { nodes: Inline[]; end: number } | null {
  let depth = 0;
  let close = -1;
  for (let i = at; i < src.length; i++) {
    if (src[i] === "\\") i += 1;
    else if (src[i] === "[") depth += 1;
    else if (src[i] === "]" && --depth === 0) {
      close = i;
      break;
    }
  }
  if (close < 0 || src[close + 1] !== "(") return null;
  let end = close + 2;
  let parens = 1;
  while (end < src.length && parens > 0) {
    if (src[end] === "(") parens += 1;
    else if (src[end] === ")") parens -= 1;
    end += 1;
  }
  if (parens !== 0) return null;
  const target =
    src
      .slice(close + 2, end - 1)
      .trim()
      .split(/\s+/)[0] ?? "";
  const href = safeHttpsUrl(target.replace(/^<|>$/g, ""));
  const children = parseInline(src.slice(at + 1, close)).filter(
    (node) => node.type !== "link",
  );
  // Sin dirección segura se conserva solo el texto: nada que pulsar.
  return { nodes: href ? [{ type: "link", href, children }] : children, end };
}

export function parseInline(src: string): Inline[] {
  const out: Inline[] = [];
  let buffer = "";
  const flush = () => {
    if (buffer) out.push({ type: "text", text: buffer });
    buffer = "";
  };

  for (let i = 0; i < src.length;) {
    const char = src[i]!;
    if (char === "\\" && ESCAPABLE.test(src[i + 1] ?? "")) {
      buffer += src[i + 1];
      i += 2;
    } else if (char === "\n") {
      flush();
      out.push({ type: "br" });
      i += 1;
    } else if (char === "`") {
      let ticks = 1;
      while (src[i + ticks] === "`") ticks += 1;
      const end = src.indexOf("`".repeat(ticks), i + ticks);
      if (end < 0) {
        buffer += "`".repeat(ticks);
        i += ticks;
      } else {
        flush();
        out.push({ type: "code", text: src.slice(i + ticks, end).trim() });
        i = end + ticks;
      }
    } else if (char === "*" || char === "_") {
      const mark = src[i + 1] === char ? char + char : char;
      const intraWord = char === "_" && WORD.test(src[i - 1] ?? "");
      const end =
        intraWord || /\s/.test(src[i + mark.length] ?? " ")
          ? -1
          : findClose(src, i + mark.length, mark);
      if (end < 0) {
        buffer += mark;
        i += mark.length;
      } else {
        flush();
        out.push({
          type: mark.length === 2 ? "strong" : "em",
          children: parseInline(src.slice(i + mark.length, end)),
        });
        i = end + mark.length;
      }
    } else if (char === "[") {
      const link = parseLink(src, i);
      if (link) {
        flush();
        out.push(...link.nodes);
        i = link.end;
      } else {
        buffer += char;
        i += 1;
      }
    } else if (
      char === "h" &&
      src.startsWith("https://", i) &&
      !WORD.test(src[i - 1] ?? "")
    ) {
      const match = /^\S+/.exec(src.slice(i))![0];
      const url = match.replace(TRAILING, "");
      const href = safeHttpsUrl(url);
      if (href) {
        flush();
        out.push({
          type: "link",
          href,
          children: [{ type: "text", text: url }],
        });
        i += url.length;
      } else {
        buffer += char;
        i += 1;
      }
    } else {
      buffer += char;
      i += 1;
    }
  }
  flush();
  return out;
}
