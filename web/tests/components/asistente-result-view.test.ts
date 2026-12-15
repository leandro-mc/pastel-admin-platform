import { describe, expect, it } from "vitest";
import {
  repairTruncatedJson,
  compactText,
  entriesOf,
  formatScalar,
  humanizeKey,
  looksLikeJson,
  parseResult,
  titleKeyOf,
} from "../../src/modules/asistente/state/resultView";

describe("asistente · resultado de una herramienta", () => {
  it("interpreta JSON válido y trata como texto lo recortado o libre", () => {
    expect(parseResult('{"a":1}')).toEqual({ kind: "json", value: { a: 1 } });
    expect(parseResult("[1,2]")).toEqual({ kind: "json", value: [1, 2] });
    expect(parseResult('{"items":[{"title":"A"')).toEqual({
      kind: "text",
      text: '{"items":[{"title":"A"',
    });
    expect(parseResult("  Hecho.  ")).toEqual({ kind: "text", text: "Hecho." });
  });

  it("recompone un JSON recortado hasta su último valor completo", () => {
    expect(
      repairTruncatedJson('{"items":[{"title":"A"},{"title":"B","amount":5,"t'),
    ).toEqual({ items: [{ title: "A" }, { title: "B", amount: 5 }] });
    expect(repairTruncatedJson('[1,2,"tre')).toEqual([1, 2]);
    expect(repairTruncatedJson('{"a":"con \\" comilla","b":[1,')).toEqual({
      a: 'con " comilla',
      b: [1],
    });
    // Sin ningún valor completo no hay nada que aprovechar.
    expect(repairTruncatedJson('{"items":[{"title":"A"')).toBeNull();
    expect(parseResult('{"items":[{"title":"A"},{"ti', true)).toEqual({
      kind: "json",
      value: { items: [{ title: "A" }] },
    });
    // Sin el aviso de recorte, no se adivina.
    expect(parseResult('{"items":[{"title":"A"},{"ti').kind).toBe("text");
  });

  it("reconoce un resumen que es un volcado de JSON", () => {
    expect(looksLikeJson('{"id":"x"}')).toBe(true);
    expect(looksLikeJson('  [{"id":"x"}]')).toBe(true);
    expect(looksLikeJson("3 elementos.")).toBe(false);
  });

  it("pone etiquetas en español a los campos conocidos y legibles a los demás", () => {
    expect(humanizeKey("dueDate")).toBe("Vence");
    expect(humanizeKey("totalCount")).toBe("Total");
    expect(humanizeKey("unitPrice")).toBe("Unit price");
    expect(humanizeKey("last_seen_at")).toBe("Last seen at");
  });

  it("deja los identificadores al final y conserva el orden del resto", () => {
    const keys = entriesOf({
      id: "1",
      title: "T",
      projectId: "p",
      status: "open",
    }).map((e) => e.key);
    expect(keys).toEqual(["title", "status", "id", "projectId"]);
  });

  it("elige como título el primer texto entre los campos habituales", () => {
    expect(titleKeyOf({ id: "x", name: "Casa", description: "d" })).toBe(
      "name",
    );
    expect(titleKeyOf({ title: "  ", description: "Algo" })).toBe(
      "description",
    );
    expect(titleKeyOf({ amount: 5 })).toBeNull();
  });

  it("formatea valores simples para leer", () => {
    expect(formatScalar(true).text).toBe("Sí");
    expect(formatScalar(false).text).toBe("No");
    expect(formatScalar(null)).toEqual({ text: "—", muted: true });
    expect(formatScalar("")).toEqual({ text: "—", muted: true });
    expect(formatScalar(2026).text).toBe("2026");
    expect(formatScalar(1234567.5).text).toMatch(/1\D?234\D?567/);
    expect(formatScalar("2026-12-14").text).toMatch(/14.*dic.*2026/i);
    const guid = "0197a1b2-3c4d-7e5f-8a9b-0c1d2e3f4a5b";
    expect(formatScalar(guid)).toEqual({ text: guid, muted: true });
    expect(formatScalar("x".repeat(500)).text).toHaveLength(401);
  });

  it("resume lo muy anidado en una línea sin llaves ni comillas", () => {
    const text = compactText({ nombre: "Ana", tags: ["a", "b"], done: false });
    expect(text).toBe("Nombre: Ana; Etiquetas: a, b; Hecho: No");
    expect(text).not.toMatch(/[{}"]/);
  });
});
