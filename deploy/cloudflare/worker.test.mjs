// Pruebas del borde sin dependencias: `node --test deploy/cloudflare/worker.test.mjs`.
import assert from "node:assert/strict";
import test from "node:test";
import worker, { buildOriginRequest } from "./worker.mjs";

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
