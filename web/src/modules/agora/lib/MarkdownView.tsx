import type { ReactNode } from "react";
import { bodyText } from "../components/styles";
import { parseMarkdown, type Block, type Inline } from "./markdown";

function renderInline(nodes: Inline[]): ReactNode[] {
  return nodes.map((node, index) => {
    switch (node.type) {
      case "text":
        return node.text;
      case "strong":
        return <strong key={index}>{renderInline(node.children)}</strong>;
      case "em":
        return <em key={index}>{renderInline(node.children)}</em>;
      case "code":
        return (
          <code
            key={index}
            className="rounded bg-surface-raised px-1.5 py-0.5 font-mono text-[0.9em]"
          >
            {node.text}
          </code>
        );
      case "link": {
        const external = /^https?:/i.test(node.href);
        return (
          <a
            key={index}
            href={node.href}
            className="font-medium text-accent-strong underline underline-offset-4 hover:no-underline"
            {...(external
              ? { target: "_blank", rel: "noopener noreferrer nofollow" }
              : {})}
          >
            {renderInline(node.children)}
          </a>
        );
      }
    }
  });
}

function renderBlock(block: Block, key: number): ReactNode {
  switch (block.type) {
    case "heading": {
      const className =
        block.level === 2
          ? "mt-3 text-lg font-bold tracking-tight text-fg"
          : "mt-2 text-base font-semibold text-fg";
      const Tag = `h${block.level}` as "h2" | "h3" | "h4";
      return (
        <Tag key={key} className={className}>
          {renderInline(block.children)}
        </Tag>
      );
    }
    case "paragraph":
      return (
        <p key={key} className="text-fg">
          {renderInline(block.children)}
        </p>
      );
    case "quote":
      return (
        <blockquote
          key={key}
          className="flex flex-col gap-2 border-l-4 border-accent pl-3 text-fg-secondary"
        >
          {block.blocks.map(renderBlock)}
        </blockquote>
      );
    case "list": {
      const Tag = block.ordered ? "ol" : "ul";
      return (
        <Tag
          key={key}
          className={`${block.ordered ? "list-decimal" : "list-disc"} flex flex-col gap-1 pl-5 text-fg`}
        >
          {block.items.map((item, index) => (
            <li key={index}>
              {renderInline(item)}
            </li>
          ))}
        </Tag>
      );
    }
    case "code":
      return (
        <pre
          key={key}
          // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- región desplazable: debe poder enfocarse con el teclado (WCAG 2.1.1)
          tabIndex={0}
          className="overflow-x-auto rounded-xl border border-line bg-surface-raised p-4 text-sm"
        >
          <code>{block.text}</code>
        </pre>
      );
    case "rule":
      return <hr key={key} className="border-line" />;
  }
}

/** Cuerpo de una pieza. Nunca inserta HTML: todo se construye como elementos de React. */
export function MarkdownView({ source }: { source: string }) {
  return (
    <div className={`flex max-w-prose flex-col gap-2 ${bodyText}`}>
      {parseMarkdown(source).map(renderBlock)}
    </div>
  );
}
