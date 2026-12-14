import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { Markdown } from "../../src/modules/asistente/markdown/Markdown";
import { parseBlocks } from "../../src/modules/asistente/markdown/blocks";
import { safeHttpsUrl } from "../../src/modules/asistente/markdown/inline";

afterEach(cleanup);

function show(text: string) {
  return render(<Markdown text={text} />).container;
}

describe("asistente · texto enriquecido seguro", () => {
  it("no interpreta HTML: un <script> o un onerror se ven como texto y no se ejecutan", () => {
    const alerts = vi.fn();
    vi.stubGlobal("alert", alerts);
    const root = show(
      'Mira <script>alert("x")</script> y <img src=x onerror="alert(1)"> <a href="https://a.com">a</a>',
    );
    expect(root.querySelector("script")).toBeNull();
    expect(root.querySelector("img")).toBeNull();
    expect(root.querySelectorAll("a")).toHaveLength(0);
    expect(root.textContent).toContain('<script>alert("x")</script>');
    expect(root.textContent).toContain('<img src=x onerror="alert(1)">');
    expect(alerts).not.toHaveBeenCalled();
    vi.unstubAllGlobals();
  });

  it("no crea enlaces para esquemas peligrosos y deja solo el texto", () => {
    const root = show(
      [
        "[clic](javascript:alert(1))",
        "[otro](JaVaScRiPt:alert(1))",
        "[datos](data:text/html;base64,PHNjcmlwdD4=)",
        "[inseguro](http://ejemplo.com)",
        "[ftp](ftp://ejemplo.com/a)",
        "[relativo](/cuenta)",
        "[con clave](https://usuario:secreto@ejemplo.com)",
      ].join("\n"),
    );
    expect(root.querySelectorAll("a")).toHaveLength(0);
    expect(root.textContent).toContain("clic");
    expect(root.textContent).toContain("inseguro");
    expect(root.textContent).not.toContain("javascript:");
  });

  it("enlaza solo https, en pestaña nueva y con rel=noopener noreferrer", () => {
    const root = show(
      "Mira [la guía](https://ejemplo.com/guia?a=1) y también https://pastel.example/ruta.",
    );
    const links = root.querySelectorAll("a");
    expect(links).toHaveLength(2);
    for (const link of links) {
      expect(link.getAttribute("href")).toMatch(/^https:\/\//);
      expect(link.getAttribute("target")).toBe("_blank");
      expect(link.getAttribute("rel")).toBe("noopener noreferrer");
    }
    // El punto final no forma parte de la dirección.
    expect(links[1]!.getAttribute("href")).toBe("https://pastel.example/ruta");
    // Un texto que no es la dirección muestra además el dominio real.
    expect(root.textContent).toContain("(ejemplo.com)");
  });

  it("valida la dirección con la URL real del navegador", () => {
    expect(safeHttpsUrl("https://ejemplo.com")).toBe("https://ejemplo.com/");
    expect(safeHttpsUrl("  https://ejemplo.com/a b ")).toBe(
      "https://ejemplo.com/a%20b",
    );
    expect(safeHttpsUrl("javascript:alert(1)")).toBeNull();
    expect(safeHttpsUrl("//ejemplo.com")).toBeNull();
    expect(safeHttpsUrl("https://u:p@ejemplo.com")).toBeNull();
  });

  it("da formato: negrita, cursiva, código, listas, citas, tablas y bloques de código", () => {
    const root = show(
      [
        "Hola **mucho** *gusto* y `código`.",
        "",
        "- uno",
        "- dos",
        "  - dos.uno",
        "",
        "1. primero",
        "2. segundo",
        "",
        "> una cita",
        "",
        "| Tarea | Estado |",
        "| --- | --- |",
        "| Banco | Hecha |",
        "",
        "```ts",
        "const a = <b>1</b>;",
        "```",
      ].join("\n"),
    );
    expect(root.querySelector("strong")?.textContent).toBe("mucho");
    expect(root.querySelector("em")?.textContent).toBe("gusto");
    expect(root.querySelector("p code")?.textContent).toBe("código");
    expect(root.querySelectorAll("ul > li")).toHaveLength(3); // dos incluye una sublista
    expect(root.querySelectorAll("ul ul > li")).toHaveLength(1);
    expect(root.querySelectorAll("ol > li")).toHaveLength(2);
    expect(root.querySelector("blockquote")?.textContent).toBe("una cita");
    expect(screen.getByRole("columnheader", { name: "Tarea" })).toBeVisible();
    expect(screen.getByRole("cell", { name: "Hecha" })).toBeVisible();
    // El código no se interpreta: las etiquetas se ven tal cual.
    expect(root.querySelector("pre code")?.textContent).toBe(
      "const a = <b>1</b>;",
    );
    expect(root.querySelector("pre b")).toBeNull();
  });

  it("tolera texto a medias mientras llega el flujo (énfasis o código sin cerrar)", () => {
    expect(show("Un **texto sin cerrar").textContent).toBe(
      "Un **texto sin cerrar",
    );
    expect(show("```\ncódigo sin cerrar").querySelector("pre")).not.toBeNull();
    expect(show("snake_case_nombre y 2 * 3 * 4").textContent).toBe(
      "snake_case_nombre y 2 * 3 * 4",
    );
  });

  it("separa bloques sin perder las líneas de un párrafo", () => {
    expect(parseBlocks("a\nb\n\nc")).toEqual([
      { type: "paragraph", text: "a\nb" },
      { type: "paragraph", text: "c" },
    ]);
    expect(parseBlocks("# Título\ntexto")).toMatchObject([
      { type: "heading", level: 1, text: "Título" },
      { type: "paragraph", text: "texto" },
    ]);
  });
});
