import { describe, expect, it } from "vitest";
import {
  taskChangeSchema,
  taskDeletedSchema,
} from "@/modules/brisa/api/schemas";

describe("contrato de Brisa para reintentos", () => {
  it("acepta una eliminación repetida: sin nada que deshacer, undoId es nulo", () => {
    const repeated = {
      taskId: "7d1f3a52-9c40-4e6b-8a17-2b5c0e9d4f01",
      undoId: null,
    };
    expect(taskDeletedSchema.parse(repeated).undoId).toBeNull();
  });

  it("sigue aceptando la eliminación normal con su undoId", () => {
    const first = {
      taskId: "7d1f3a52-9c40-4e6b-8a17-2b5c0e9d4f01",
      undoId: "a3c8e2b9-51d7-4f06-9b3e-6e1a7c2d8f02",
    };
    expect(taskDeletedSchema.parse(first).undoId).toBe(first.undoId);
  });

  it("marcar una tarea que ya estaba en ese estado devuelve undoId nulo", () => {
    expect(taskChangeSchema.shape.undoId.parse(null)).toBeNull();
  });
});
