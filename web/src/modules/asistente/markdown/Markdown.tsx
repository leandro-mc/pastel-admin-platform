import { Fragment, useMemo, type ReactNode } from "react";
import { parseBlocks, type Block, type ListBlock } from "./blocks";
import { parseInline, type Inline } from "./inline";

/** Dominio visible de un enlace: ayuda a notar un enlace que dice una cosa y lleva a otra. */
function hostOf(href: string): string {
  return new URL(href).host;
}

function renderInline(nodes: Inline[]): ReactNode {
  return nodes.map((node, index) => {
    switch (node.type) {
      case "text":
        return <Fragment key={index}>{node.text}</Fragment>;
      case "br":
        return <br key={index} />;
      case "code":
        return (
          <code
            key={index}
            className="rounded-md bg-surface-sunken px-1.5 py-0.5 font-mono text-[0.9em] break-words"
          >
            {node.text}
          </code>
        );
      case "strong":
        return <strong key={index}>{renderInline(node.children)}</strong>;
      case "em":
        return <em key={index}>{renderInline(node.children)}</em>;
      case "link": {
        const label = node.children
          .map((child) => (child.type === "text" ? child.text : ""))
          .join("");
        const host = hostOf(node.href);
        return (
          <Fragment key={index}>
            <a
              href={node.href}
              target="_blank"
              rel="noopener noreferrer"
              className="font-medium break-words text-accent-strong underline underline-offset-2"
            >
              {renderInline(node.children)}
            </a>
            {label && !label.toLowerCase().includes(host.toLowerCase()) ? (
              <span className="text-xs text-muted"> ({host})</span>
            ) : null}
          </Fragment>
        );
      }
    }
  });
}

const inline = (text: string) => renderInline(parseInline(text));

function renderList(list: ListBlock): ReactNode {
  const Tag = list.ordered ? "ol" : "ul";
  return (
    <Tag
      className={`${list.ordered ? "list-decimal" : "list-disc"} space-y-1 pl-5 marker:text-muted`}
    >
      {list.items.map((item, index) => (
        <li key={index}>
          {inline(item.text)}
          {item.children ? renderList(item.children) : null}
        </li>
      ))}
    </Tag>
  );
}

const headingClass = {
  1: "text-lg font-semibold",
  2: "text-base font-semibold",
  3: "text-base font-medium",
} as const;

function renderBlock(block: Block, index: number): ReactNode {
  switch (block.type) {
    case "paragraph":
      return <p key={index}>{inline(block.text)}</p>;
    case "heading": {
      const Tag = (["h3", "h4", "h5"] as const)[block.level - 1]!;
      return (
        <Tag
          key={index}
          className={`${headingClass[block.level]} mt-1 text-fg`}
        >
          {inline(block.text)}
        </Tag>
      );
    }
    case "list":
      return <Fragment key={index}>{renderList(block)}</Fragment>;
    case "code":
      return (
        // Una región que se desplaza debe poder enfocarse para recorrerla con el teclado (axe: scrollable-region-focusable).
        <pre
          key={index}
          // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
          tabIndex={0}
          className="overflow-x-auto rounded-xl border border-line bg-surface-sunken p-3 font-mono text-sm leading-relaxed"
        >
          <code>{block.text}</code>
        </pre>
      );
    case "quote":
      return (
        <blockquote
          key={index}
          className="space-y-2 border-l-4 border-line-strong pl-3 text-fg-secondary"
        >
          {block.blocks.map(renderBlock)}
        </blockquote>
      );
    case "table":
      return (
        // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
        <div key={index} className="overflow-x-auto" tabIndex={0}>
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr>
                {block.header.map((cell, i) => (
                  <th
                    key={i}
                    scope="col"
                    className="border-b border-line-strong px-3 py-2 text-left font-semibold"
                  >
                    {inline(cell)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {block.rows.map((row, r) => (
                <tr key={r} className="border-b border-line">
                  {row.map((cell, c) => (
                    <td key={c} className="px-3 py-2 align-top">
                      {inline(cell)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      );
    case "rule":
      return <hr key={index} className="border-line" />;
  }
}

/**
 * Texto enriquecido del asistente. NO usa HTML crudo: el texto se convierte en datos y de ahí en elementos de React, así que
 * un `<script>` o un `onerror` se ve como texto y un `javascript:` no genera enlace (solo `https:` con `rel="noopener noreferrer"`).
 */
export function Markdown({ text }: { text: string }) {
  const blocks = useMemo(() => parseBlocks(text), [text]);
  return (
    <div className="space-y-3 leading-relaxed break-words text-fg [&_hr]:my-1">
      {blocks.map(renderBlock)}
    </div>
  );
}
