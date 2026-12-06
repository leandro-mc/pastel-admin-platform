/**
 * Borde público de Pastel (Cloudflare Workers, plan gratuito).
 *  - Los archivos estáticos (`web/dist`) los sirve Cloudflare directamente, sin pasar por este código.
 *  - `/api/*` llega aquí (`run_worker_first` en wrangler.jsonc) y se reenvía a la API en Render desde el mismo dominio,
 *    para que las cookies `__Host-` funcionen. Se añade el secreto del borde y la IP real de la persona.
 *  - Un cron mantiene despierta la API (el plan gratuito de Render la duerme a los 15 min sin tráfico).
 * Contrato con la API: `src/BuildingBlocks/Pastel.Platform/Security/EdgeProxy.cs`.
 */

const MAX_BODY_BYTES = 1024 * 1024; // el mismo tope de 1 MB que tenía nginx
const SECRET_HEADER = "X-Pastel-Edge-Secret";
const CLIENT_IP_HEADER = "X-Pastel-Client-Ip";
// Cabeceras de proxy que una persona podría enviar para suplantar su origen: nunca se reenvían.
const SPOOFABLE = ["x-forwarded-for", "x-forwarded-host", "x-forwarded-proto", "x-real-ip", "forwarded"];

/** La petición que se envía a la API: igual a la original, sin cabeceras suplantables y con el secreto y la IP del borde. */
export function buildOriginRequest(request, env) {
  const url = new URL(request.url);
  const target = new URL(url.pathname + url.search, env.API_ORIGIN);
  const headers = new Headers(request.headers);
  for (const name of [...headers.keys()]) {
    if (name.toLowerCase().startsWith("x-pastel-") || SPOOFABLE.includes(name.toLowerCase())) {
      headers.delete(name);
    }
  }
  headers.set(SECRET_HEADER, env.EDGE_SECRET);
  const clientIp = request.headers.get("CF-Connecting-IP");
  if (clientIp) {
    headers.set(CLIENT_IP_HEADER, clientIp);
  }
  const hasBody = request.method !== "GET" && request.method !== "HEAD";
  return new Request(target, {
    method: request.method,
    headers,
    body: hasBody ? request.body : undefined,
    // Las redirecciones (ingreso con Google) las sigue el navegador, no el Worker.
    redirect: "manual",
    duplex: "half",
  });
}

function problem(status, code) {
  return new Response(JSON.stringify({ status, code }), {
    status,
    headers: { "Content-Type": "application/problem+json", "Cache-Control": "no-store" },
  });
}

export default {
  async fetch(request, env) {
    const { pathname } = new URL(request.url);
    if (!pathname.startsWith("/api/")) {
      return env.ASSETS.fetch(request);
    }
    if (!env.API_ORIGIN || !env.EDGE_SECRET) {
      return problem(500, "platform.edge_misconfigured");
    }
    if (Number(request.headers.get("content-length") ?? 0) > MAX_BODY_BYTES) {
      return problem(413, "platform.payload_too_large");
    }
    try {
      return await fetch(buildOriginRequest(request, env));
    } catch {
      return problem(502, "platform.upstream_unavailable");
    }
  },

  /** Cron: `/health/live` no consulta la base, así que mantiene despierta la API sin despertar a PostgreSQL. */
  async scheduled(_event, env, ctx) {
    if (env.API_ORIGIN) {
      ctx.waitUntil(fetch(new URL("/health/live", env.API_ORIGIN)).catch(() => undefined));
    }
  },
};
