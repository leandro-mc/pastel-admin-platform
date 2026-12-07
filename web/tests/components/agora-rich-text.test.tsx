import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { FactsRow } from "../../src/modules/agora/components/FactsRow";
import { normalizeLink } from "../../src/modules/agora/components/RichTextEditor";
import {
  domToMarkdown,
  htmlToMarkdown,
} from "../../src/modules/agora/lib/richText/domToMarkdown";
import { markdownToFragment } from "../../src/modules/agora/lib/richText/markdownToDom";
import {
  looksLikeMarkdown,
  pastedContent,
} from "../../src/modules/agora/lib/richText/paste";
import { parseMarkdown } from "../../src/modules/agora/lib/markdown";

afterEach(cleanup);

const clipboard = (
  data: Record<string, string>,
  extraTypes: string[] = [],
) => ({
  getData: (type: string) => data[type] ?? "",
  types: [...Object.keys(data), ...extraTypes],
});

const roundTrip = (markdown: string) => {
  const root = document.createElement("div");
  root.append(markdownToFragment(markdown, document));
  return domToMarkdown(root);
};

describe("agora · editor de texto enriquecido: pegado", () => {
  it("limpia lo que llega de Google Docs (envoltorio, estilos, redirección de enlaces)", () => {
    const html =
      '<meta charset="utf-8"><b style="font-weight:normal;" id="docs-internal-guid-1">' +
      '<h1 dir="ltr"><span style="font-size:20pt;font-weight:700">Título grande</span></h1>' +
      '<p dir="ltr"><span>Texto con </span><span style="font-weight:700">negrita</span><span> y </span><span style="font-style:italic">cursiva</span><span>.</span></p>' +
      '<ul><li dir="ltr"><p dir="ltr"><span>Uno</span></p></li><li dir="ltr"><p dir="ltr"><span>Dos</span></p></li></ul>' +
      '<p><a href="https://www.google.com/url?q=https://example.org/ley&amp;sa=D"><span>la ley</span></a></p></b>';

    expect(htmlToMarkdown(html)).toBe(
      "# Título grande\n\nTexto con **negrita** y *cursiva*.\n\n- Uno\n- Dos\n\n[la ley](https://example.org/ley)",
    );
  });

  it("limpia lo que llega de Word (viñetas propias, etiquetas de Office)", () => {
    const html =
      "<html><body><p class=MsoNormal><b>Dato</b> importante<o:p></o:p></p>" +
      "<p class=MsoListParagraph style='mso-list:l0 level1 lfo1'><span style='mso-list:Ignore'>·<span>&nbsp;&nbsp;</span></span>Primero</p>" +
      "<p class=MsoListParagraph style='mso-list:l0 level1 lfo1'><span style='mso-list:Ignore'>·<span>&nbsp;&nbsp;</span></span>Segundo</p></body></html>";

    expect(htmlToMarkdown(html)).toBe(
      "**Dato** importante\n\n- Primero\n- Segundo",
    );
  });

  it("aplana las listas anidadas en una sola, con el mismo marcador", () => {
    expect(
      htmlToMarkdown("<ol><li>a<ul><li>sub</li></ul></li><li>b</li></ol>"),
    ).toBe("1. a\n2. sub\n3. b");
  });

  it("no deja pasar scripts, imágenes ni enlaces peligrosos", () => {
    const markdown = htmlToMarkdown(
      '<p>Hola <script>alert(1)</script><a href="javascript:alert(1)">clic</a> <img src=x onerror=alert(1)> fin</p>',
    );

    expect(markdown).not.toMatch(/script|javascript:|onerror|<img/i);
    expect(markdown).toContain("clic");
  });

  it("interpreta el Markdown pegado como texto y trata el resto como párrafos", () => {
    const markdown = pastedContent(
      clipboard({ "text/plain": "## Título\n\n- uno\n- dos" }),
    );
    const plain = pastedContent(
      clipboard({ "text/plain": "Línea uno\nLínea dos" }),
    );

    expect(markdown?.source).toBe("markdown");
    expect(plain).toEqual({
      markdown: "Línea uno\n\nLínea dos",
      source: "text",
    });
    expect(looksLikeMarkdown("Una frase sin formato.")).toBe(false);
  });

  it("de un editor de código toma el texto y no el HTML con colores", () => {
    const pasted = pastedContent(
      clipboard(
        {
          "text/html": "<div style='color:red'><p>x</p></div>",
          "text/plain": "const x = 1;",
        },
        ["vscode-editor-data"],
      ),
    );

    expect(pasted).toEqual({ markdown: "const x = 1;", source: "text" });
  });
});

describe("agora · editor de texto enriquecido: Markdown", () => {
  it("el contenido sobrevive a la ida y vuelta entre Markdown y el editor", () => {
    const sample =
      "# Título\n\nTexto con **negrita**, *cursiva* y [un enlace](https://example.org).\n\n- uno\n- dos\n\n1. a\n2. b\n\n> Una cita";

    expect(roundTrip(sample)).toBe(sample);
    expect(roundTrip("")).toBe("");
  });

  it("los caracteres con significado en Markdown se escriben como texto, no como formato", () => {
    const text = "Precio 2 \\* 3 y \\_no cursiva\\_";

    expect(roundTrip(text)).toBe(text);
    expect(JSON.stringify(parseMarkdown("a \\*b\\* c"))).not.toContain('"em"');
  });

  it("el HTML escrito a mano queda como texto y no crea elementos", () => {
    const root = document.createElement("div");
    root.append(
      markdownToFragment("Hola <b>x</b> <script>alert(1)</script>", document),
    );

    expect(root.querySelector("script, b")).toBeNull();
    expect(root.textContent).toContain("<script>");
  });

  it("solo acepta direcciones seguras para los enlaces y completa las que faltan", () => {
    expect(normalizeLink("example.org/ley")).toBe("https://example.org/ley");
    expect(normalizeLink("equipo@example.org")).toBe(
      "mailto:equipo@example.org",
    );
    expect(normalizeLink("javascript:alert(1)")).toBeNull();
    expect(normalizeLink("   ")).toBeNull();
  });
});

describe("agora · datos clave de la tarjeta", () => {
  it("muestra cada dato con su rótulo y no dibuja nada si no hay", () => {
    const { container, rerender } = render(
      <FactsRow
        facts={[
          { label: "Inicio", text: "1 dic 1948" },
          { label: "Cierre", text: "7 nov 1949" },
        ]}
      />,
    );

    expect(screen.getByText("Inicio")).toBeInTheDocument();
    expect(screen.getByText("7 nov 1949")).toBeInTheDocument();

    rerender(<FactsRow facts={[]} />);
    expect(container).toBeEmptyDOMElement();
  });
});
