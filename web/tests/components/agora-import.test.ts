import { describe, expect, it } from "vitest";
import {
  MAX_IMPORT_ITEMS,
  readImportText,
} from "../../src/modules/agora/lib/importInput";
import { researchPrompt } from "../../src/modules/agora/lib/researchPrompt";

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
  it("lleva el bloque de la sesión y los límites que valida el servidor", () => {
    expect(researchPrompt).toContain("DATOS DE ESTA SESIÓN");
    expect(researchPrompt).toContain("5 a 90");
    expect(researchPrompt).toContain("hasta 280");
    expect(researchPrompt).toContain("hasta 600");
    expect(researchPrompt).toContain("YouTube");
    expect(researchPrompt).toContain("AAAA-MM-DDThh:mm:ss-06:00");
  });
});
