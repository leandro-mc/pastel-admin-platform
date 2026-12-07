import { describe, expect, it } from "vitest";
import {
  MAX_IMPORT_ITEMS,
  readImportText,
} from "../../src/modules/agora/lib/importInput";
import type {
  ImportCatalog,
  ResearchBrief,
} from "../../src/modules/agora/api/schemas";
import {
  buildResearchPrompt,
  researchPromptTemplate,
} from "../../src/modules/agora/lib/researchPrompt";

describe("agora · importar investigaciones: lectura del contenido", () => {
  const piece = { title: "Una investigación", topic: "Historia de Costa Rica" };

  it("lee un arreglo, un objeto suelto y una lista dentro de un objeto", () => {
    expect(readImportText(JSON.stringify([piece, piece]))).toEqual({
      ok: true,
      items: [piece, piece],
    });
    expect(readImportText(JSON.stringify(piece))).toEqual({
      ok: true,
      items: [piece],
    });
    expect(readImportText(JSON.stringify({ items: [piece] }))).toEqual({
      ok: true,
      items: [piece],
    });
  });

  it("acepta la respuesta de la IA: bloque de código y notas después", () => {
    const answer = `Aquí están.\n\`\`\`json\n${JSON.stringify([piece])}\n\`\`\`\n\nPara revisión humana: [dudar de la fuente 2].`;

    expect(readImportText(answer)).toEqual({ ok: true, items: [piece] });
  });

  it("encuentra el JSON entre texto sin vallas y respeta los corchetes dentro de cadenas", () => {
    const tricky = { title: "Con ] y } dentro", topic: 'Comillas " escapadas' };
    const answer = `Resultado: ${JSON.stringify([tricky])} Fin [nota].`;

    expect(readImportText(answer)).toEqual({ ok: true, items: [tricky] });
  });

  it("distingue lo vacío, lo ilegible, lo que no trae piezas y el exceso", () => {
    expect(readImportText("   ")).toEqual({ ok: false, reason: "empty" });
    expect(readImportText("{ no es json")).toEqual({
      ok: false,
      reason: "invalid",
    });
    expect(readImportText("[]")).toEqual({ ok: false, reason: "none" });
    expect(
      readImportText(JSON.stringify(Array(MAX_IMPORT_ITEMS + 1).fill(piece))),
    ).toEqual({ ok: false, reason: "tooMany" });
  });
});

describe("agora · prompt para la IA de investigación", () => {
  const brief: ResearchBrief = {
    id: "1",
    kind: "research",
    name: "Hitos de la democracia",
    topics: "Serie «Hitos de la democracia»\nCon énfasis en 1948",
    count: 5,
    dateRange: "entre 2026-01-05 y 2026-03-30",
    delivered: "Cómo y por qué Costa Rica abolió su ejército",
    updatedAt: "2026-12-06T12:00:00Z",
  };
  const catalog: ImportCatalog = {
    topics: [
      { name: "Historia de Costa Rica", description: "Hechos | procesos" },
      { name: "Educación", description: null },
    ],
    series: [
      {
        name: "Hitos de la democracia",
        description: "Los momentos que definieron la democracia.",
        topic: "Historia de Costa Rica",
        pieces: 3,
        nextOrder: 4,
      },
    ],
  };

  it("la plantilla lleva los límites que valida el servidor y las dos marcas por completar", () => {
    expect(researchPromptTemplate).toContain("5 a 90");
    expect(researchPromptTemplate).toContain("hasta 280");
    expect(researchPromptTemplate).toContain("hasta 600");
    expect(researchPromptTemplate).toContain("YouTube");
    expect(researchPromptTemplate).toContain("AAAA-MM-DDThh:mm:ss-06:00");
    expect(researchPromptTemplate).toContain("{{DATOS_DE_LA_SESION}}");
    expect(researchPromptTemplate).toContain("{{TEMAS_Y_SERIES}}");
  });

  it("agrega los datos de las instrucciones elegidas y los temas y series que ya existen", () => {
    const prompt = buildResearchPrompt(brief, catalog);

    expect(prompt).not.toContain("{{");
    expect(prompt).toContain("DATOS DE ESTA SESIÓN");
    // Lo que sigue a la primera línea queda sangrado dentro de su elemento de lista.
    expect(prompt).toContain(
      "Serie «Hitos de la democracia»\n  Con énfasis en 1948",
    );
    expect(prompt).toContain("**Cantidad de investigaciones a entregar:** 5");
    expect(prompt).toContain("entre 2026-01-05 y 2026-03-30");
    expect(prompt).toContain("Cómo y por qué Costa Rica abolió su ejército");
    expect(prompt).toContain("| Educación | (sin descripción) |");
    // La barra vertical de una descripción no rompe la tabla.
    expect(prompt).toContain("| Historia de Costa Rica | Hechos / procesos |");
    // De cada serie: su tema, cuántas piezas tiene y el número que sigue.
    expect(prompt).toContain(
      "| Hitos de la democracia | Historia de Costa Rica | 3 | 4 | Los momentos que definieron la democracia. |",
    );
    expect(prompt).not.toContain("[ESCRIBA AQUÍ]");
  });

  it("sin instrucciones deja los campos por llenar y sin fechas ni titulares dice «sin fechas» y «ninguno»", () => {
    expect(buildResearchPrompt(null, catalog)).toContain("[ESCRIBA AQUÍ]");

    const bare = buildResearchPrompt(
      { ...brief, dateRange: null, delivered: null },
      catalog,
    );
    expect(bare).toContain("(hora de Costa Rica):** sin fechas");
    expect(bare).toContain("para no repetirlos:** ninguno");
  });

  it("sin temas ni series propone los temas para empezar, y sin la lista lo avisa", () => {
    const empty = buildResearchPrompt(brief, { topics: [], series: [] });
    expect(empty).toContain("Todavía no hay temas creados");
    expect(empty).toContain("| Historia de Costa Rica |");
    expect(empty).toContain("Todavía no hay series");

    expect(buildResearchPrompt(brief, null)).toContain(
      "No se pudo consultar la lista de temas y series",
    );
  });

  it("inserta el texto de la persona tal cual: sin patrones de reemplazo ni marcas repetidas", () => {
    const tricky = {
      ...brief,
      topics: "Costos en $& y $1 con {{TEMAS_Y_SERIES}} adentro",
    };
    const prompt = buildResearchPrompt(tricky, catalog);

    expect(prompt).toContain(
      "Costos en $& y $1 con {{TEMAS_Y_SERIES}} adentro",
    );
    // La marca verdadera sí se reemplazó: la lista existe y solo hay la que escribió la persona.
    expect(prompt).toContain("### Temas que ya existen");
    expect(prompt.split("{{TEMAS_Y_SERIES}}")).toHaveLength(2);
  });
});
