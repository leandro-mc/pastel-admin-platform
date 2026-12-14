/**
 * Lector de `text/event-stream` (WHATWG HTML §9.2), hecho a mano porque `EventSource` no permite `POST` ni cabeceras.
 * Tolera fragmentos partidos en cualquier punto (incluso en medio de un carácter UTF-8 o de `\r\n`), comentarios
 * (`: ping`), líneas `data:` múltiples y los tres finales de línea. Una diferencia deliberada con la especificación: un
 * evento completo que quedó sin línea en blanco al cerrarse el flujo se entrega en vez de descartarse.
 */
export type RawSseEvent = { event: string; data: string };

export class SseParser {
  private buffer = "";
  private event = "";
  private data: string[] = [];
  private started = false;

  /** Procesa un fragmento de texto y devuelve los eventos que quedaron completos. */
  push(chunk: string): RawSseEvent[] {
    this.buffer += chunk;
    if (!this.started && this.buffer.length > 0) {
      this.started = true;
      if (this.buffer.startsWith("﻿")) this.buffer = this.buffer.slice(1);
    }
    const out: RawSseEvent[] = [];
    let start = 0;
    for (let i = 0; i < this.buffer.length; i++) {
      const char = this.buffer[i];
      if (char !== "\n" && char !== "\r") continue;
      // Un `\r` al final puede ser la mitad de un `\r\n`: se espera al siguiente fragmento.
      if (char === "\r" && i === this.buffer.length - 1) break;
      this.line(this.buffer.slice(start, i), out);
      if (char === "\r" && this.buffer[i + 1] === "\n") i += 1;
      start = i + 1;
    }
    this.buffer = this.buffer.slice(start);
    return out;
  }

  /** El flujo terminó: procesa lo que quedara sin salto de línea y entrega el evento pendiente si trae datos. */
  flush(): RawSseEvent[] {
    const out: RawSseEvent[] = [];
    if (this.buffer.length > 0) this.line(this.buffer.replace(/\r$/, ""), out);
    this.buffer = "";
    this.dispatch(out);
    return out;
  }

  private line(line: string, out: RawSseEvent[]): void {
    if (line === "") return this.dispatch(out);
    if (line.startsWith(":")) return; // comentario (`: ping`): solo mantiene viva la conexión
    const colon = line.indexOf(":");
    const field = colon === -1 ? line : line.slice(0, colon);
    let value = colon === -1 ? "" : line.slice(colon + 1);
    if (value.startsWith(" ")) value = value.slice(1);
    if (field === "event") this.event = value;
    else if (field === "data") this.data.push(value);
    // `id` y `retry` no se usan: el turno no se reanuda.
  }

  private dispatch(out: RawSseEvent[]): void {
    if (this.data.length > 0) {
      out.push({ event: this.event || "message", data: this.data.join("\n") });
    }
    this.event = "";
    this.data = [];
  }
}

/** Eventos de un cuerpo de respuesta, a medida que llegan. Si quien consume se detiene antes, se cancela la lectura. */
export async function* readSse(
  body: ReadableStream<Uint8Array>,
): AsyncGenerator<RawSseEvent> {
  const reader = body.getReader();
  const decoder = new TextDecoder("utf-8");
  const parser = new SseParser();
  let finished = false;
  try {
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      yield* parser.push(decoder.decode(value, { stream: true }));
    }
    finished = true;
    yield* parser.push(decoder.decode());
    yield* parser.flush();
  } finally {
    if (!finished) await reader.cancel().catch(() => undefined);
    reader.releaseLock();
  }
}
