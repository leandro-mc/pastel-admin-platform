import { describe, expect, it } from "vitest";
import type { StudioImportResult } from "../../src/modules/huella/api/schemas";
import {
  describeStudioPath,
  hasAnything,
  mergeOutcomes,
  readStudioBackup,
  shiftErrorPaths,
  splitStudioBackup,
} from "../../src/modules/huella/lib/studioBackup";

const file = (extra: Record<string, unknown> = {}) => ({
  format: "pastel-huella-studio",
  version: 1,
  exportedAt: "2026-12-15T12:00:00Z",
  offers: [],
  cvVersions: [],
  letters: [],
  emails: [],
  ...extra,
});
const read = (value: unknown) => {
  const text = JSON.stringify(value);
  return readStudioBackup(text, text.length);
};
const outcome = (created = 0, updated = 0, unchanged = 0, kept = 0) => ({
  created,
  updated,
  unchanged,
  kept,
});
const result = (
  over: Partial<StudioImportResult> = {},
): StudioImportResult => ({
  dryRun: false,
  offers: outcome(),
  cvVersions: outcome(),
  letters: outcome(),
  emails: outcome(),
  publicContentSections: 0,
  skippedPublicContent: [],
  ...over,
});

describe("lectura del respaldo de ofertas y documentos", () => {
  it("reconoce un respaldo y cuenta lo que trae", () => {
    const parsed = read(
      file({ offers: [{}, {}], emails: [{}], publicContent: {} }),
    );
    expect(parsed.ok && parsed.counts).toEqual({
      offers: 2,
      cvVersions: 0,
      letters: 0,
      emails: 1,
      publicContent: true,
    });
  });

  it("rechaza lo que no es un respaldo de este tipo, no es JSON o es de una versión más nueva", () => {
    expect(readStudioBackup("{", 1)).toEqual({ ok: false, reason: "not_json" });
    expect(read({ ...file(), format: "pastel-huella-bank" })).toEqual({
      ok: false,
      reason: "not_backup",
    });
    expect(read(file({ version: 2 }))).toEqual({
      ok: false,
      reason: "too_new",
    });
    expect(readStudioBackup("{}", 61_000_000)).toEqual({
      ok: false,
      reason: "too_big",
    });
  });

  it("avisa cuando el archivo no trae nada para importar", () => {
    const parsed = read(file());
    expect(parsed.ok && hasAnything(parsed.counts)).toBe(false);
  });
});

describe("partes del archivo (nginx acepta 1 MB por petición)", () => {
  it("separa por sección, en el orden de importación, con el sobre en cada parte", () => {
    const batches = splitStudioBackup(
      file({
        offers: [{ id: "a" }],
        letters: [{ id: "l" }],
        publicContent: { es: {} },
      }),
    );
    expect(batches.map((b) => b.section)).toEqual([
      "offers",
      "letters",
      "publicContent",
    ]);
    for (const batch of batches) {
      expect(batch.body.format).toBe("pastel-huella-studio");
      expect(batch.body.version).toBe(1);
    }
  });

  it("parte una sección grande en varios envíos que caben bajo el tope y no pierde ni repite elementos", () => {
    const offers = Array.from({ length: 25 }, (_, i) => ({
      id: String(i),
      text: "x".repeat(900),
    }));
    const batches = splitStudioBackup(file({ offers }), 5_000);
    expect(batches.length).toBeGreaterThan(1);
    for (const batch of batches)
      expect(
        new TextEncoder().encode(JSON.stringify(batch.body)).length,
      ).toBeLessThanOrEqual(5_000);
    const ids = batches.flatMap((b) =>
      (b.body.offers as { id: string }[]).map((o) => o.id),
    );
    expect(ids).toEqual(offers.map((o) => o.id));
    expect(batches.map((b) => b.start)).toEqual(
      batches.map((_, i) =>
        batches
          .slice(0, i)
          .reduce((n, b) => n + (b.body.offers as unknown[]).length, 0),
      ),
    );
  });

  it("un elemento más grande que el tope va solo", () => {
    const batches = splitStudioBackup(
      file({ offers: [{ t: "y".repeat(6_000) }, { t: "z" }] }),
      1_000,
    );
    expect(batches.map((b) => (b.body.offers as unknown[]).length)).toEqual([
      1, 1,
    ]);
  });

  it("un archivo vacío no genera partes", () => {
    expect(splitStudioBackup(file())).toEqual([]);
  });
});

describe("resultado y errores", () => {
  it("suma las partes de una sección y calcula lo que se conserva contra lo que había antes de importar", () => {
    const batches = splitStudioBackup(
      file({
        offers: Array.from({ length: 6 }, (_, i) => ({
          id: i,
          t: "x".repeat(400),
        })),
      }),
      1_500,
    );
    expect(batches.length).toBe(2);
    // El servidor tenía 10 ofertas: la primera parte toca 2 (1 nueva, 1 actualizada) y la segunda 3 iguales.
    const merged = mergeOutcomes(batches, [
      result({ offers: outcome(1, 1, 0, 8), cvVersions: outcome(0, 0, 0, 4) }),
      result({ offers: outcome(0, 0, 3, 8), cvVersions: outcome(0, 0, 0, 4) }),
    ]);
    expect(merged.offers).toEqual(outcome(1, 1, 3, 5));
    expect(merged.cvVersions).toEqual(outcome(0, 0, 0, 4));
  });

  it("lleva la posición de un error de una parte a la del archivo completo", () => {
    expect(
      shiftErrorPaths(
        { "offers[2].rawText": ["corto"], file: ["x"] },
        "offers",
        40,
      ),
    ).toEqual({
      "offers[42].rawText": ["corto"],
      file: ["x"],
    });
    expect(
      shiftErrorPaths({ "offers[2].rawText": ["corto"] }, "offers", 0),
    ).toEqual({
      "offers[2].rawText": ["corto"],
    });
  });

  it("describe el lugar de un error con la posición desde 1", () => {
    expect(describeStudioPath("offers[2].rawText")).toBe(
      "Ofertas · n.º 3 · rawText",
    );
    expect(describeStudioPath("cvVersions[0].content")).toBe(
      "CV · n.º 1 · content",
    );
    expect(describeStudioPath("offers")).toBe("Ofertas");
  });
});
