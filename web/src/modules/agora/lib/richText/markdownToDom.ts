import {
  parseMarkdown,
  type Block,
  type Inline,
} from "../markdown";

/**
 * Markdown de Ágora → elementos del editor. Se construye con la API del DOM (nunca con `innerHTML` sobre texto de la
 * persona), así que ni el texto ni los enlaces pueden introducir etiquetas: `parseMarkdown` ya descartó los enlaces inseguros.
 */

function inlineNodes(nodes: Inline[], doc: Document): Node[] {
  return nodes.map((node): Node => {
    switch (node.type) {
      case "text":
        return doc.createTextNode(node.text);
      case "strong":
      case "em": {
        const el = doc.createElement(node.type === "strong" ? "strong" : "em");
        el.append(...inlineNodes(node.children, doc));
        return el;
      }
      case "code": {
        const el = doc.createElement("code");
        el.textContent = node.text;
        return el;
      }
      case "link": {
        const el = doc.createElement("a");
        el.setAttribute("href", node.href);
        el.append(...inlineNodes(node.children, doc));
        return el;
      }
    }
  });
}

function blockNode(block: Block, doc: Document): Node {
  switch (block.type) {
    case "heading": {
      const el = doc.createElement(`h${block.level}`);
      el.append(...inlineNodes(block.children, doc));
      return el;
    }
    case "paragraph": {
      const el = doc.createElement("p");
      el.append(...inlineNodes(block.children, doc));
      return el;
    }
    case "quote": {
      const el = doc.createElement("blockquote");
      el.append(...block.blocks.map((inner) => blockNode(inner, doc)));
      return el;
    }
    case "list": {
      const el = doc.createElement(block.ordered ? "ol" : "ul");
      for (const item of block.items) {
        const li = doc.createElement("li");
        li.append(...inlineNodes(item, doc));
        el.append(li);
      }
      return el;
    }
    case "code": {
      const el = doc.createElement("pre");
      el.textContent = block.text;
      return el;
    }
    case "rule":
      return doc.createElement("hr");
  }
}

/** Fragmento con los bloques del Markdown. Si está vacío trae un párrafo en blanco, para que haya dónde escribir. */
export function markdownToFragment(
  markdown: string,
  doc: Document = document,
): DocumentFragment {
  const fragment = doc.createDocumentFragment();
  const blocks = parseMarkdown(markdown);
  if (blocks.length === 0) {
    const empty = doc.createElement("p");
    empty.append(doc.createElement("br"));
    fragment.append(empty);
    return fragment;
  }
  fragment.append(...blocks.map((block) => blockNode(block, doc)));
  return fragment;
}
