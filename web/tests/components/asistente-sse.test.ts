import { describe, expect, it } from "vitest";
import { parseChatEvent } from "../../src/modules/asistente/api/events";
import {
  SseParser,
  readSse,
  type RawSseEvent,
} from "../../src/modules/asistente/api/sse";

const STREAM = [
  "event: turn_start",
  'data: {"conversationId":"c1","messageId":"m1"}',
  "",
  ": ping",
  "",
  "event: text_delta",
  'data: {"messageId":"m1","text":"Hola, ¿qué tal? 👋"}',
  "",
  "event: done",
  'data: {"stopReason":"end","pendingActions":0}',
  "",
  "",
].join("\n");

function parseAll(chunks: string[]): RawSseEvent[] {
  const parser = new SseParser();
  const events = chunks.flatMap((chunk) => parser.push(chunk));
  return [...events, ...parser.flush()];
}

/** Cuerpo de respuesta que entrega los bytes en los fragmentos indicados. */
function bodyOf(chunks: Uint8Array[]): ReadableStream<Uint8Array> {
  return new ReadableStream({
    start(controller) {
      for (const chunk of chunks) controller.enqueue(chunk);
      controller.close();
    },
  });
}

async function collect(body: ReadableStream<Uint8Array>) {
  const events: RawSseEvent[] = [];
  for await (const event of readSse(body)) events.push(event);
  return events;
}

describe("asistente · analizador SSE", () => {
  it("entrega los eventos del contrato y descarta los comentarios `: ping`", () => {
    const events = parseAll([STREAM]);
    expect(events.map((e) => e.event)).toEqual([
      "turn_start",
      "text_delta",
      "done",
    ]);
    expect(JSON.parse(events[1]!.data)).toEqual({
      messageId: "m1",
      text: "Hola, ¿qué tal? 👋",
    });
  });

  it("da el mismo resultado sin importar dónde se parta el texto, incluso de a un carácter", () => {
    const whole = parseAll([STREAM]);
    expect(parseAll([...STREAM])).toEqual(whole);
    for (let cut = 1; cut < STREAM.length; cut += 7) {
      expect(parseAll([STREAM.slice(0, cut), STREAM.slice(cut)])).toEqual(
        whole,
      );
    }
  });

  it("entiende \\r\\n y \\r, incluso con el \\r\\n partido entre dos fragmentos", () => {
    const crlf = STREAM.replaceAll("\n", "\r\n");
    expect(parseAll([crlf])).toEqual(parseAll([STREAM]));
    expect(parseAll([crlf.slice(0, 30), crlf.slice(30)])).toEqual(
      parseAll([STREAM]),
    );
    const cr = "event: a\rdata: 1\r\r";
    expect(parseAll([cr])).toEqual([{ event: "a", data: "1" }]);
    // El \r al final de un fragmento espera al siguiente: podría ser la mitad de un \r\n.
    expect(parseAll(["event: a\r\ndata: 1\r", "\n\r\n"])).toEqual([
      { event: "a", data: "1" },
    ]);
  });

  it("une varias líneas `data:` y quita solo el primer espacio", () => {
    expect(parseAll(["event: t\ndata:  uno\ndata: dos\n\n"])).toEqual([
      { event: "t", data: " uno\ndos" },
    ]);
  });

  it("ignora el BOM inicial, campos desconocidos y bloques sin datos", () => {
    expect(
      parseAll(["﻿id: 7\nretry: 100\nevent: x\n\nevent: y\ndata: 1\n\n"]),
    ).toEqual([{ event: "y", data: "1" }]);
  });

  it("entrega un evento completo aunque el flujo se cierre sin la línea en blanco final", () => {
    expect(parseAll(["event: done\ndata: {}"])).toEqual([
      { event: "done", data: "{}" },
    ]);
  });

  it("reconstruye caracteres UTF-8 partidos entre fragmentos de bytes", async () => {
    const bytes = new TextEncoder().encode(STREAM);
    const emoji = bytes.indexOf(0xf0); // inicio de 👋 (4 bytes)
    const events = await collect(
      bodyOf([
        bytes.slice(0, emoji + 2),
        bytes.slice(emoji + 2, emoji + 3),
        bytes.slice(emoji + 3),
      ]),
    );
    expect(JSON.parse(events[1]!.data).text).toBe("Hola, ¿qué tal? 👋");
  });

  it("propaga el aborto de la lectura (así termina `fetch` al llamar a `abort()`)", async () => {
    const controller = new AbortController();
    const stream = new ReadableStream<Uint8Array>({
      start(stream) {
        controller.signal.addEventListener("abort", () =>
          stream.error(new DOMException("Aborted", "AbortError")),
        );
      },
    });
    const reading = collect(stream);
    controller.abort();
    await expect(reading).rejects.toMatchObject({ name: "AbortError" });
  });
});

describe("asistente · eventos del chat", () => {
  const raw = (event: string, data: unknown): RawSseEvent => ({
    event,
    data: typeof data === "string" ? data : JSON.stringify(data),
  });

  it("tipa los eventos del contrato", () => {
    expect(
      parseChatEvent(
        raw("tool_result", {
          toolCallId: "t1",
          outcome: "ok",
          summary: "Listo",
          undoAvailable: true,
        }),
      ),
    ).toEqual({
      type: "tool_result",
      toolCallId: "t1",
      outcome: "ok",
      summary: "Listo",
      undoAvailable: true,
    });
    expect(
      parseChatEvent(raw("done", { stopReason: "end", pendingActions: 2 })),
    ).toMatchObject({ type: "done", pendingActions: 2 });
    expect(
      parseChatEvent(
        raw("done", {
          stopReason: "pending_confirmation",
          pendingActions: [{}, {}, {}],
        }),
      ),
    ).toMatchObject({ pendingActions: 3 });
  });

  it("ignora tipos desconocidos, JSON roto y datos que no cumplen el contrato", () => {
    expect(parseChatEvent(raw("evento_futuro", {}))).toBeNull();
    expect(parseChatEvent(raw("text_delta", "{no es json"))).toBeNull();
    expect(parseChatEvent(raw("text_delta", { messageId: 1 }))).toBeNull();
  });
});
