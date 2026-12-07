/**
 * Operaciones de edición del editor de texto enriquecido que no se delegan en el navegador: posición de la selección como
 * desplazamientos de texto (sobreviven a que se reemplacen los nodos), normalización de los bloques de primer nivel y cambio
 * de bloque (párrafo, título, subtítulo, cita, lista). El formato en línea (negrita, cursiva, enlace) usa `execCommand`.
 */

export type SelectionOffsets = { start: number; end: number };

export type BlockKind = "p" | "h2" | "h3" | "quote" | "ul" | "ol";

/** Bloque donde está el cursor, para marcar el botón activo. */
export type ActiveBlock = BlockKind | "h4" | "pre" | null;

/* ----- Selección ----- */

export function getOffsets(root: HTMLElement): SelectionOffsets | null {
  const selection = root.ownerDocument.getSelection();
  if (!selection || selection.rangeCount === 0) return null;
  const range = selection.getRangeAt(0);
  if (
    !root.contains(range.startContainer) ||
    !root.contains(range.endContainer)
  ) {
    return null;
  }
  const before = range.cloneRange();
  before.selectNodeContents(root);
  before.setEnd(range.startContainer, range.startOffset);
  const start = before.toString().length;
  return { start, end: start + range.toString().length };
}

export function setOffsets(root: HTMLElement, offsets: SelectionOffsets): void {
  const doc = root.ownerDocument;
  const walker = doc.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  let position = 0;
  let from: [Node, number] | null = null;
  let to: [Node, number] | null = null;
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const length = (node.nodeValue ?? "").length;
    if (from === null && offsets.start <= position + length) {
      from = [node, offsets.start - position];
    }
    if (offsets.end <= position + length) {
      to = [node, offsets.end - position];
      break;
    }
    position += length;
  }
  const range = doc.createRange();
  if (from && to) {
    range.setStart(from[0], from[1]);
    range.setEnd(to[0], to[1]);
  } else {
    range.selectNodeContents(root.lastElementChild ?? root);
    range.collapse(false);
  }
  const selection = doc.getSelection();
  selection?.removeAllRanges();
  selection?.addRange(range);
}

/* ----- Estructura ----- */

const TOP_BLOCKS = new Set([
  "P",
  "H1",
  "H2",
  "H3",
  "H4",
  "H5",
  "H6",
  "UL",
  "OL",
  "BLOCKQUOTE",
  "PRE",
  "HR",
]);
const LISTS = new Set(["UL", "OL"]);

function emptyParagraph(doc: Document): HTMLElement {
  const p = doc.createElement("p");
  p.append(doc.createElement("br"));
  return p;
}

/** Cambia la etiqueta de un elemento conservando su contenido; devuelve el nuevo. */
function retag(el: Element, tag: string): HTMLElement {
  if (el.tagName.toLowerCase() === tag.toLowerCase()) return el as HTMLElement;
  const next = el.ownerDocument.createElement(tag);
  next.append(...Array.from(el.childNodes));
  el.replaceWith(next);
  return next;
}

/**
 * Deja el editor con solo bloques de primer nivel: el texto suelto se envuelve en párrafos, los `div` pasan a `p` y no queda
 * vacío. Lo hace el navegador al editar, pero no siempre, y las operaciones de bloque lo necesitan.
 */
export function normalizeRoot(root: HTMLElement): void {
  const doc = root.ownerDocument;
  let run: Node[] = [];
  const flush = () => {
    const first = run[0];
    if (first) {
      const blank = run.every(
        (node) => node.nodeType === 3 && (node.nodeValue ?? "").trim() === "",
      );
      if (blank) {
        run.forEach((node) => node.parentNode?.removeChild(node));
      } else {
        const p = doc.createElement("p");
        root.insertBefore(p, first);
        p.append(...run);
      }
    }
    run = [];
  };
  for (const node of Array.from(root.childNodes)) {
    if (node.nodeType !== 1) {
      if (node.nodeType === 3) run.push(node);
      else node.parentNode?.removeChild(node);
      continue;
    }
    const tag = (node as Element).tagName;
    if (tag === "DIV") {
      flush();
      retag(node as Element, "p");
    } else if (TOP_BLOCKS.has(tag)) {
      flush();
    } else {
      run.push(node);
    }
  }
  flush();
  if (!root.firstChild) root.append(emptyParagraph(doc));
}

/** Bloques de primer nivel que toca la selección (solo el que tiene el cursor si no hay texto seleccionado). */
export function selectedBlocks(root: HTMLElement): HTMLElement[] {
  const doc = root.ownerDocument;
  const selection = doc.getSelection();
  if (!selection || selection.rangeCount === 0) return [];
  const range = selection.getRangeAt(0);

  const topOf = (
    node: Node,
    offset: number,
    isEnd: boolean,
  ): Element | null => {
    if (node === root) {
      const index = Math.min(
        Math.max(isEnd ? offset - 1 : offset, 0),
        root.childNodes.length - 1,
      );
      const child = root.childNodes[index];
      return child?.nodeType === 1 ? (child as Element) : null;
    }
    let current: Node | null = node;
    while (current && current.parentNode !== root) current = current.parentNode;
    return current?.nodeType === 1 ? (current as Element) : null;
  };

  const first = topOf(range.startContainer, range.startOffset, false);
  let last = topOf(range.endContainer, range.endOffset, true);
  if (!first || !last) return [];

  // Una selección que termina justo al comienzo de otro bloque no lo incluye.
  if (!range.collapsed && last !== first) {
    const head = doc.createRange();
    head.setStart(last, 0);
    head.setEnd(range.endContainer, range.endOffset);
    if (head.toString() === "") last = last.previousElementSibling ?? first;
  }

  const blocks: HTMLElement[] = [];
  for (let el: Element | null = first; el; el = el.nextElementSibling) {
    blocks.push(el as HTMLElement);
    if (el === last) break;
  }
  return blocks;
}

/** Bloque del cursor, para el estado de los botones. */
export function activeBlock(root: HTMLElement): ActiveBlock {
  const blocks = selectedBlocks(root);
  const block = blocks[0];
  if (!block) return null;
  switch (block.tagName) {
    case "P":
    case "DIV":
      return "p";
    case "H1":
    case "H2":
      return "h2";
    case "H3":
      return "h3";
    case "H4":
    case "H5":
    case "H6":
      return "h4";
    case "BLOCKQUOTE":
      return "quote";
    case "UL":
      return "ul";
    case "OL":
      return "ol";
    case "PRE":
      return "pre";
    default:
      return null;
  }
}

export function closestLink(root: HTMLElement): HTMLAnchorElement | null {
  const node = root.ownerDocument.getSelection()?.anchorNode ?? null;
  const element =
    node?.nodeType === 1 ? (node as Element) : node?.parentElement;
  const link = element?.closest("a") ?? null;
  return link && root.contains(link) ? (link as HTMLAnchorElement) : null;
}

/* ----- Cambio de bloque ----- */

/** Los bloques de texto que contiene un elemento (cita o ítem de lista), como elementos de la etiqueta pedida. */
function toBlocks(container: Element, tag: string): HTMLElement[] {
  const doc = container.ownerDocument;
  const result: HTMLElement[] = [];
  let run: Node[] = [];
  const flush = () => {
    if (
      run.some((n) => n.nodeType !== 3 || (n.nodeValue ?? "").trim() !== "")
    ) {
      const el = doc.createElement(tag);
      el.append(...run);
      result.push(el);
    }
    run = [];
  };
  for (const node of Array.from(container.childNodes)) {
    const el = node.nodeType === 1 ? (node as Element) : null;
    if (el && (TOP_BLOCKS.has(el.tagName) || el.tagName === "DIV")) {
      flush();
      if (LISTS.has(el.tagName)) {
        for (const li of Array.from(el.children))
          result.push(...toBlocks(li, tag));
      } else {
        const next = doc.createElement(tag);
        next.append(...Array.from(el.childNodes));
        result.push(next);
      }
    } else {
      run.push(node);
    }
  }
  flush();
  if (result.length === 0) result.push(doc.createElement(tag));
  return result.map((el) => {
    if (!el.firstChild) el.append(el.ownerDocument.createElement("br"));
    return el;
  });
}

function setTag(blocks: HTMLElement[], kind: "p" | "h2" | "h3"): void {
  const wanted = kind.toUpperCase();
  // Pulsar «Título» sobre un título lo devuelve a párrafo.
  const tag =
    kind !== "p" && blocks.every((b) => b.tagName === wanted) ? "p" : kind;
  for (const block of blocks) {
    if (LISTS.has(block.tagName) || block.tagName === "BLOCKQUOTE") {
      block.replaceWith(...toBlocks(block, tag));
    } else {
      retag(block, tag);
    }
  }
}

function toggleList(
  root: HTMLElement,
  blocks: HTMLElement[],
  kind: "ul" | "ol",
): void {
  const doc = root.ownerDocument;
  const wanted = kind.toUpperCase();
  if (blocks.every((b) => b.tagName === wanted)) {
    for (const block of blocks) block.replaceWith(...toBlocks(block, "p"));
    return;
  }
  let list: HTMLElement | null = null;
  for (const block of blocks) {
    if (LISTS.has(block.tagName)) {
      list = retag(block, kind);
      continue;
    }
    if (!list) {
      list = doc.createElement(kind);
      block.before(list);
    }
    const items =
      block.tagName === "BLOCKQUOTE"
        ? toBlocks(block, "li")
        : [retagInto(block, "li")];
    list.append(...items);
    block.remove();
  }
  // Dos listas del mismo tipo juntas son una sola.
  for (const el of Array.from(root.children)) {
    const previous = el.previousElementSibling;
    if (LISTS.has(el.tagName) && previous?.tagName === el.tagName) {
      previous.append(...Array.from(el.childNodes));
      el.remove();
    }
  }
}

/** Copia el contenido de un bloque en un elemento nuevo (el original se quita después). */
function retagInto(block: Element, tag: string): HTMLElement {
  const el = block.ownerDocument.createElement(tag);
  el.append(...Array.from(block.childNodes));
  return el;
}

function toggleQuote(root: HTMLElement, blocks: HTMLElement[]): void {
  const doc = root.ownerDocument;
  if (blocks.every((b) => b.tagName === "BLOCKQUOTE")) {
    for (const block of blocks) block.replaceWith(...toBlocks(block, "p"));
    return;
  }
  const quote = doc.createElement("blockquote");
  blocks[0]?.before(quote);
  for (const block of blocks) {
    if (block.tagName === "BLOCKQUOTE") {
      quote.append(...Array.from(block.childNodes));
    } else if (LISTS.has(block.tagName)) {
      quote.append(...toBlocks(block, "p"));
    } else {
      quote.append(retagInto(block, "p"));
    }
    block.remove();
  }
}

/** Aplica un cambio de bloque a lo seleccionado. No hace nada si el cursor está fuera del editor. */
export function applyBlock(root: HTMLElement, kind: BlockKind): void {
  const saved = getOffsets(root);
  if (!saved) return;
  normalizeRoot(root);
  setOffsets(root, saved);
  const blocks = selectedBlocks(root).filter(
    (block) => block.tagName !== "PRE" && block.tagName !== "HR",
  );
  if (blocks.length === 0) return;

  if (kind === "quote") toggleQuote(root, blocks);
  else if (kind === "ul" || kind === "ol") toggleList(root, blocks, kind);
  else setTag(blocks, kind);

  normalizeRoot(root);
  setOffsets(root, saved);
}
