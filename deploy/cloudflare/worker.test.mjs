// Pruebas del borde sin dependencias: `node --test deploy/cloudflare/worker.test.mjs`.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import worker, { buildOriginRequest, isApiRoute, PROFILE_PAGE_HEADERS, previewCard } from "./worker.mjs";

const env = { API_ORIGIN: "https://pastel-api.example.com", EDGE_SECRET: "s".repeat(40), ASSETS: { fetch: async () => new Response("estático") } };

test("reenvía a la API con el secreto y la IP real, y descarta lo que la persona pudo suplantar", () => {
  const request = new Request("https://pastel.example/api/auth/login?x=1", {
    method: "POST",
    body: "{}",
    headers: {
      "CF-Connecting-IP": "203.0.113.9",
      "X-Forwarded-For": "1.2.3.4",
      "X-Real-IP": "1.2.3.4",
      "X-Pastel-Client-Ip": "9.9.9.9",
      "X-Pastel-Edge-Secret": "adivinado",
      Cookie: "__Host-pastel_csrf=abc",
    },
  });
  const forwarded = buildOriginRequest(request, env);
  assert.equal(forwarded.url, "https://pastel-api.example.com/api/auth/login?x=1");
  assert.equal(forwarded.method, "POST");
  assert.equal(forwarded.headers.get("X-Pastel-Edge-Secret"), env.EDGE_SECRET);
  assert.equal(forwarded.headers.get("X-Pastel-Client-Ip"), "203.0.113.9");
  assert.equal(forwarded.headers.get("X-Forwarded-For"), null);
  assert.equal(forwarded.headers.get("X-Real-IP"), null);
  assert.equal(forwarded.headers.get("Cookie"), "__Host-pastel_csrf=abc");
  assert.equal(forwarded.redirect, "manual");
});

test("sin IP del borde no inventa una", () => {
  const forwarded = buildOriginRequest(new Request("https://pastel.example/api/x", { headers: { "X-Pastel-Client-Ip": "9.9.9.9" } }), env);
  assert.equal(forwarded.headers.get("X-Pastel-Client-Ip"), null);
});

test("lo que no es /api va a los archivos estáticos", async () => {
  const response = await worker.fetch(new Request("https://pastel.example/agora"), env);
  assert.equal(await response.text(), "estático");
});

test("sin secreto o sin origen configurados responde 500 y no llama a la API", async () => {
  const response = await worker.fetch(new Request("https://pastel.example/api/x"), { ...env, EDGE_SECRET: "" });
  assert.equal(response.status, 500);
});

test("rechaza cuerpos de más de 1 MB", async () => {
  const request = new Request("https://pastel.example/api/x", { method: "POST", body: "x", headers: { "content-length": String(2 * 1024 * 1024) } });
  assert.equal((await worker.fetch(request, env)).status, 413);
});

test("si la API no responde devuelve 502", async () => {
  const original = globalThis.fetch;
  globalThis.fetch = async () => {
    throw new Error("sin red");
  };
  try {
    assert.equal((await worker.fetch(new Request("https://pastel.example/api/x"), env)).status, 502);
  } finally {
    globalThis.fetch = original;
  }
});

test("el cron consulta /health/live", async () => {
  const seen = [];
  const original = globalThis.fetch;
  globalThis.fetch = async (url) => {
    seen.push(String(url));
    return new Response("ok");
  };
  try {
    let pending;
    await worker.scheduled({}, env, { waitUntil: (promise) => (pending = promise) });
    await pending;
    assert.deepEqual(seen, ["https://pastel-api.example.com/health/live"]);
  } finally {
    globalThis.fetch = original;
  }
});

// --- Vista previa del perfil público de Huella (/huella/p/<clave>) ---

const TOKEN = "Grz4BoNhP1EF6QOk7JfHwPM9o00YhJI7ykDU8yW4CkU";
const pageEnv = {
  ...env,
  ASSETS: { fetch: async () => new Response("<html></html>", { headers: { "content-type": "text/html", "content-length": "13" } }) },
};
const profileRequest = (userAgent) =>
  new Request(`https://pastel.example/huella/p/${TOKEN}`, { headers: { "User-Agent": userAgent, "CF-Connecting-IP": "203.0.113.5" } });

/** Sustituye `fetch` y `HTMLRewriter` (el de Cloudflare no existe en Node) y devuelve lo que se pidió y lo que se reescribió. */
async function withEdge(apiResponse, run) {
  const originalFetch = globalThis.fetch;
  const originalRewriter = globalThis.HTMLRewriter;
  const sent = [];
  const rewritten = [];
  globalThis.fetch = async (request) => {
    sent.push(request);
    if (apiResponse instanceof Error) throw apiResponse;
    return apiResponse.clone();
  };
  globalThis.HTMLRewriter = class {
    rules = [];
    on(selector, handlers) {
      this.rules.push([selector, handlers]);
      return this;
    }
    transform(response) {
      rewritten.push(this.rules);
      return response;
    }
  };
  try {
    return await run({ sent, rewritten });
  } finally {
    globalThis.fetch = originalFetch;
    globalThis.HTMLRewriter = originalRewriter;
  }
}

const profileJson = (profile) => new Response(JSON.stringify({ profile }), { headers: { "content-type": "application/json" } });

test("el rastreador de WhatsApp recibe el título del perfil; la clave va en la cabecera y no en la ruta", async () => {
  await withEdge(profileJson({ name: "Ada Lovelace", en: { headline: "Mathematician" } }), async ({ sent, rewritten }) => {
    await worker.fetch(profileRequest("WhatsApp/2.23.20"), pageEnv);
    assert.equal(sent.length, 1);
    assert.equal(sent[0].url, "https://pastel-api.example.com/api/huella/public/profile");
    assert.equal(sent[0].headers.get("X-Huella-Token"), TOKEN);
    assert.equal(sent[0].headers.get("X-Pastel-Edge-Secret"), env.EDGE_SECRET);
    assert.equal(sent[0].headers.get("X-Pastel-Client-Ip"), "203.0.113.5");

    const values = [];
    const element = { setInnerContent: (value) => values.push(value), setAttribute: (_name, value) => values.push(value), remove: () => values.push("quitado") };
    for (const [, handlers] of rewritten[0]) handlers.element(element);
    assert.ok(values.includes("Ada Lovelace"));
    assert.ok(values.includes("Mathematician"));
    assert.ok(rewritten[0].some(([selector]) => selector === 'meta[property="og:image"]'));
  });
});

test("una persona que abre el enlace recibe la página sin consultar la API, con las cabeceras del perfil", async () => {
  await withEdge(profileJson({ name: "Ada Lovelace" }), async ({ sent, rewritten }) => {
    const response = await worker.fetch(profileRequest("Mozilla/5.0 (Windows NT 10.0) Chrome/130.0"), pageEnv);
    assert.equal(sent.length, 0);
    assert.equal(rewritten.length, 0);
    assert.equal(response.headers.get("Referrer-Policy"), "no-referrer");
    assert.equal(response.headers.get("Cache-Control"), "no-store");
    assert.match(response.headers.get("Content-Security-Policy"), /^default-src 'self'/);
    assert.equal(await response.text(), "<html></html>");
  });
});

test("si la API dice 404, falla o no contesta, el rastreador recibe la página genérica sin distinguir el motivo", async () => {
  for (const api of [new Response("{}", { status: 404 }), new Response("no es json", { status: 200 }), new Error("sin red")]) {
    await withEdge(api, async ({ rewritten }) => {
      const response = await worker.fetch(profileRequest("facebookexternalhit/1.1"), pageEnv);
      assert.equal(response.status, 200);
      assert.equal(rewritten.length, 0);
      assert.equal(response.headers.get("X-Robots-Tag"), "noindex, nofollow, noarchive");
    });
  }
});

test("solo se consulta la API con una clave bien formada y por GET", async () => {
  await withEdge(profileJson({ name: "Ada" }), async ({ sent }) => {
    await worker.fetch(new Request("https://pastel.example/huella/p/corta", { headers: { "User-Agent": "WhatsApp" } }), pageEnv);
    await worker.fetch(new Request(`https://pastel.example/huella/p/${TOKEN}`, { method: "HEAD", headers: { "User-Agent": "WhatsApp" } }), pageEnv);
    assert.equal(sent.length, 0);
  });
});

test("el texto de la vista previa queda en una línea, sin controles y acotado; sin nombre no hay tarjeta", () => {
  assert.deepEqual(previewCard({ profile: { name: "  Ada\u0000\n Lovelace ", es: { headline: "Matemática" } } }), {
    title: "Ada Lovelace",
    description: "Matemática",
  });
  assert.equal(previewCard({ profile: { name: "Ada" } }).description, "Professional profile");
  assert.equal(previewCard({ profile: { name: "   " } }), null);
  assert.equal(previewCard(null), null);
  const long = previewCard({ profile: { name: "x".repeat(300), en: { headline: "y".repeat(900) } } });
  assert.ok(Array.from(long.title).length <= 90 && Array.from(long.description).length <= 200);
});

test("las cabeceras del perfil coinciden con las de _headers", () => {
  const file = readFileSync(new URL("./_headers", import.meta.url), "utf8");
  for (const [name, value] of Object.entries(PROFILE_PAGE_HEADERS)) {
    if (name === "Cache-Control" || name === "X-Robots-Tag") continue; // solo existen en el Worker
    assert.ok(file.includes(`${name}: ${value}`), `${name} se desvió de _headers`);
  }
});

test("el servidor MCP y OAuth para agentes se reenvía a la API; la pantalla de aprobación y el resto, no", () => {
  for (const path of [
    "/api/auth/me",
    "/mcp/huella",
    "/oauth/register",
    "/oauth/token",
    "/oauth/revoke",
    "/.well-known/oauth-authorization-server",
    "/.well-known/oauth-protected-resource/mcp/huella",
  ]) {
    assert.equal(isApiRoute(path), true, path);
  }
  for (const path of ["/", "/agentes", "/agentes/autorizar", "/mcp", "/oauthx", "/.well-known/security.txt", "/.well-known/oauth-other", "/huella/p/abc"]) {
    assert.equal(isApiRoute(path), false, path);
  }
});

test("/mcp y /oauth llegan a la API con el secreto, la IP real y el token del agente intactos", async () => {
  const seen = [];
  const original = globalThis.fetch;
  globalThis.fetch = async (request) => {
    seen.push(request);
    return new Response("event: message\ndata: {}\n\n", { headers: { "Content-Type": "text/event-stream" } });
  };
  try {
    const request = new Request("https://pastel.example/mcp/huella", {
      method: "POST",
      body: "{}",
      headers: { Authorization: "Bearer pst_a_x", Origin: "https://claude.ai", "CF-Connecting-IP": "203.0.113.9", "X-Forwarded-For": "1.2.3.4" },
    });
    const response = await worker.fetch(request, env);
    assert.equal(response.headers.get("Content-Type"), "text/event-stream");
    const forwarded = seen.at(-1);
    assert.equal(forwarded.url, "https://pastel-api.example.com/mcp/huella");
    assert.equal(forwarded.headers.get("Authorization"), "Bearer pst_a_x");
    assert.equal(forwarded.headers.get("Origin"), "https://claude.ai");
    assert.equal(forwarded.headers.get("X-Pastel-Edge-Secret"), env.EDGE_SECRET);
    assert.equal(forwarded.headers.get("X-Pastel-Client-Ip"), "203.0.113.9");
    assert.equal(forwarded.headers.get("X-Forwarded-For"), null);

    await worker.fetch(new Request("https://pastel.example/.well-known/oauth-protected-resource/mcp/huella"), env);
    assert.equal(seen.at(-1).url, "https://pastel-api.example.com/.well-known/oauth-protected-resource/mcp/huella");
    await worker.fetch(new Request("https://pastel.example/oauth/token", { method: "POST", body: "grant_type=refresh_token" }), env);
    assert.equal(seen.at(-1).url, "https://pastel-api.example.com/oauth/token");
  } finally {
    globalThis.fetch = original;
  }
});

test("wrangler.jsonc ejecuta el Worker primero exactamente en las rutas que este reenvía", () => {
  const config = readFileSync(new URL("./wrangler.jsonc", import.meta.url), "utf8")
    .split("\n")
    .filter((line) => !line.trim().startsWith("//"))
    .join("\n");
  const routes = JSON.parse(config).assets.run_worker_first;
  for (const path of ["/api/x", "/mcp/huella", "/oauth/token", "/.well-known/oauth-authorization-server", "/.well-known/oauth-protected-resource/mcp/huella"]) {
    assert.ok(
      routes.some((pattern) => (pattern.endsWith("/*") ? path.startsWith(pattern.slice(0, -1)) : path === pattern)),
      `${path} no está en run_worker_first`,
    );
  }
});

// --- Asistente: flujo SSE (POST /api/asistente/conversations/{id}/messages y /actions/{id}/decision) ---

const SSE_HEADERS = { "Content-Type": "text/event-stream; charset=utf-8", "Cache-Control": "no-store", "X-Accel-Buffering": "no" };
const CONVERSATION = "019b0000-0000-7000-8000-000000000001";
const encoder = new TextEncoder();
const decoder = new TextDecoder();

/** Un flujo SSE que la prueba controla a mano: así se ve si el Worker lo deja pasar trozo a trozo o lo espera entero. */
function controlledSse(headers = SSE_HEADERS) {
  let controller;
  let cancelled = false;
  const body = new ReadableStream({
    start: (c) => (controller = c),
    cancel: () => {
      cancelled = true;
    },
  });
  return {
    response: new Response(body, { headers }),
    send: (text) => controller.enqueue(encoder.encode(text)),
    close: () => controller.close(),
    wasCancelled: () => cancelled,
  };
}

/** Falla con un mensaje claro (en lugar de colgar la prueba) si el Worker retiene el trozo hasta que termine el flujo. */
async function nextChunk(reader) {
  const timeout = new Promise((_, reject) => setTimeout(() => reject(new Error("el Worker retuvo el flujo: no llegó el trozo")), 1000).unref());
  const { value, done } = await Promise.race([reader.read(), timeout]);
  return done ? null : decoder.decode(value);
}

async function withFetch(replacement, run) {
  const original = globalThis.fetch;
  globalThis.fetch = replacement;
  try {
    return await run();
  } finally {
    globalThis.fetch = original;
  }
}

test("el flujo SSE del Asistente llega trozo a trozo, antes de que termine, y con sus cabeceras intactas", async () => {
  const upstream = controlledSse();
  await withFetch(async () => upstream.response, async () => {
    const request = new Request(`https://pastel.example/api/asistente/conversations/${CONVERSATION}/messages`, {
      method: "POST",
      body: JSON.stringify({ text: "hola" }),
    });
    const response = await worker.fetch(request, env);
    // Las cabeceras ya están aquí y el flujo sigue abierto: el Worker no esperó el cuerpo.
    assert.equal(response.status, 200);
    assert.equal(response.headers.get("Content-Type"), "text/event-stream; charset=utf-8");
    assert.equal(response.headers.get("Cache-Control"), "no-store");
    assert.equal(response.headers.get("X-Accel-Buffering"), "no");
    assert.equal(response.headers.get("Content-Encoding"), null);
    assert.equal(response.headers.get("Content-Length"), null);

    const reader = response.body.getReader();
    for (const chunk of [": ping\n\n", 'event: text_delta\ndata: {"messageId":"m1","text":"Ho"}\n\n', 'event: text_delta\ndata: {"messageId":"m1","text":"la"}\n\n']) {
      upstream.send(chunk);
      assert.equal(await nextChunk(reader), chunk); // cada trozo llega solo, sin juntarse con los demás ni esperar al cierre
    }
    upstream.close();
    assert.equal(await nextChunk(reader), null);
  });
});

test("si la persona cierra la conexión, la cancelación llega a la API (el turno se cancela)", async () => {
  const upstream = controlledSse();
  await withFetch(async () => upstream.response, async () => {
    const response = await worker.fetch(new Request(`https://pastel.example/api/asistente/conversations/${CONVERSATION}/messages`, { method: "POST", body: "{}" }), env);
    const reader = response.body.getReader();
    upstream.send(": ping\n\n");
    assert.equal(await nextChunk(reader), ": ping\n\n");
    await reader.cancel();
    assert.equal(upstream.wasCancelled(), true);
  });
});

test("los mensajes y las decisiones del Asistente llegan a la API con la sesión, el CSRF y el cuerpo intactos", async () => {
  for (const path of [`/api/asistente/conversations/${CONVERSATION}/messages`, `/api/asistente/conversations/${CONVERSATION}/actions/019b0000-0000-7000-8000-000000000002/decision`]) {
    const seen = [];
    await withFetch(
      async (request) => {
        seen.push({ request, body: await request.clone().text() });
        return new Response("{}", { status: 429, headers: { "Content-Type": "application/problem+json", "Retry-After": "12" } });
      },
      async () => {
        const body = JSON.stringify({ text: "anota que pagué la cena" });
        const request = new Request(`https://pastel.example${path}?x=1`, {
          method: "POST",
          body,
          headers: {
            "Content-Type": "application/json",
            Accept: "text/event-stream",
            Cookie: "__Host-pastel_session=abc",
            "X-CSRF-TOKEN": "csrf-1",
            "CF-Connecting-IP": "203.0.113.9",
            "X-Forwarded-For": "1.2.3.4",
          },
        });
        const response = await worker.fetch(request, env);
        const { request: forwarded, body: forwardedBody } = seen.at(-1);
        assert.equal(forwarded.url, `https://pastel-api.example.com${path}?x=1`);
        assert.equal(forwarded.method, "POST");
        assert.equal(forwardedBody, body);
        assert.equal(forwarded.headers.get("Accept"), "text/event-stream");
        assert.equal(forwarded.headers.get("Cookie"), "__Host-pastel_session=abc");
        assert.equal(forwarded.headers.get("X-CSRF-TOKEN"), "csrf-1");
        assert.equal(forwarded.headers.get("X-Pastel-Edge-Secret"), env.EDGE_SECRET);
        assert.equal(forwarded.headers.get("X-Pastel-Client-Ip"), "203.0.113.9");
        assert.equal(forwarded.headers.get("X-Forwarded-For"), null);
        // Los errores previos al flujo (límite de frecuencia, etc.) pasan sin cambios, y el borde no añade caché propia.
        assert.equal(response.status, 429);
        assert.equal(response.headers.get("Retry-After"), "12");
        assert.equal(response.headers.get("Cache-Control"), null);
      },
    );
  }
});
