/**
 * Borde público de Pastel (Cloudflare Workers, plan gratuito).
 *  - Los archivos estáticos (`web/dist`) los sirve Cloudflare directamente, sin pasar por este código.
 *  - `/api/*` llega aquí (`run_worker_first` en wrangler.jsonc) y se reenvía a la API en Render desde el mismo dominio,
 *    para que las cookies `__Host-` funcionen. Se añade el secreto del borde y la IP real de la persona. La respuesta de la
 *    API se devuelve tal cual (sin leer el cuerpo ni tocar cabeceras): así el chat del Asistente (`/api/asistente`, SSE) llega
 *    trozo a trozo y cerrar la conexión cancela el turno en la API; lo vigila worker.test.mjs.
 *  - Lo mismo ocurre con la superficie para agentes de IA (MCP + OAuth): `/mcp/*`, `/oauth/*` y los dos documentos de
 *    descubrimiento `/.well-known/oauth-*`. Es la misma API y el mismo dominio; las respuestas en streaming (SSE) pasan sin
 *    almacenarse. La pantalla de aprobación (`/agentes/autorizar`) es una ruta de la web y no pasa por aquí.
 *  - `/huella/p/<clave>` (perfil público de Huella) también pasa por aquí, solo para personalizar la vista previa que los
 *    rastreadores de WhatsApp, redes y mensajería leen del HTML: título y descripción propios del perfil en lugar de los
 *    genéricos de Pastel. Cualquier fallo devuelve la página genérica; a las personas se les sirve la página sin cambios.
 *  - Un cron mantiene despierta la API (el plan gratuito de Render la duerme a los 15 min sin tráfico).
 * Contrato con la API: `src/BuildingBlocks/Pastel.Platform/Security/EdgeProxy.cs`.
 */

const MAX_BODY_BYTES = 1024 * 1024; // el mismo tope de 1 MB que tenía nginx
const SECRET_HEADER = "X-Pastel-Edge-Secret";
const CLIENT_IP_HEADER = "X-Pastel-Client-Ip";
// Cabeceras de proxy que una persona podría enviar para suplantar su origen: nunca se reenvían.
// Rutas que se reenvían a la API (deben coincidir con `run_worker_first` en wrangler.jsonc; lo vigila worker.test.mjs).
const API_ROUTES = [
  /^\/api\//,
  /^\/mcp\//,
  /^\/oauth\//,
  /^\/\.well-known\/oauth-authorization-server\/?$/,
  /^\/\.well-known\/oauth-protected-resource\//,
];
const SPOOFABLE = ["x-forwarded-for", "x-forwarded-host", "x-forwarded-proto", "x-real-ip", "forwarded"];

/** ¿Esta ruta pertenece a la API (y no a los archivos estáticos)? */
export function isApiRoute(pathname) {
  return API_ROUTES.some((route) => route.test(pathname));
}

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

// Perfil público de Huella: `/huella/p/<clave>`. La clave viaja a la API en la cabecera, nunca en la ruta (como hace la web).
const PROFILE_ROUTE = /^\/huella\/p\/([A-Za-z0-9_-]{16,128})\/?$/;
// Quién lee las etiquetas de vista previa. Quien no esté aquí recibe la página genérica de Pastel.
const PREVIEW_BOTS = /whatsapp|facebookexternalhit|facebot|twitterbot|slackbot|telegrambot|linkedinbot|discordbot|skypeuripreview|redditbot|pinterest|embedly|mastodon|bluesky/i;
const PREVIEW_TIMEOUT_MS = 2500; // los rastreadores esperan poco; pasado esto se sirve la página genérica
const FALLBACK_DESCRIPTION = "Professional profile";

/**
 * Cabeceras de la página del perfil. Cloudflare no documenta si `_headers` alcanza a lo que devuelve `env.ASSETS.fetch()`
 * cuando el Worker corre primero, así que se ponen aquí. Son las mismas de `/*` y `/huella/p/*` en `_headers`
 * (la prueba `worker.test.mjs` vigila que no se desvíen).
 */
export const PROFILE_PAGE_HEADERS = {
  "X-Content-Type-Options": "nosniff",
  "X-Frame-Options": "DENY",
  "Permissions-Policy": "camera=(), microphone=(), geolocation=()",
  "Cross-Origin-Opener-Policy": "same-origin",
  "Strict-Transport-Security": "max-age=31536000",
  "Content-Security-Policy":
    "default-src 'self'; base-uri 'self'; object-src 'none'; frame-src 'self' blob: https://www.youtube-nocookie.com https://player.vimeo.com https://www.tiktok.com; frame-ancestors 'none'; form-action 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self' data:; connect-src 'self'",
  "Referrer-Policy": "no-referrer",
  // La clave es una capacidad: la página no se guarda en cachés compartidas ni se indexa.
  "Cache-Control": "no-store",
  "X-Robots-Tag": "noindex, nofollow, noarchive",
};

/** Texto de una línea, sin controles y de a lo más `max` caracteres. */
function plain(value, max) {
  const clean = String(value ?? "")
    .replace(/\p{Cc}+/gu, " ")
    .replace(/\s+/g, " ")
    .trim();
  const chars = Array.from(clean);
  return chars.length > max ? `${chars.slice(0, max - 1).join("").trimEnd()}…` : clean;
}

/** Lo que dice la vista previa de un perfil publicado (nombre y titular en inglés, el idioma por defecto de la página), o `null`. */
export function previewCard(view) {
  const profile = view?.profile;
  const title = plain(profile?.name, 90);
  if (!title) return null;
  return { title, description: plain(profile?.en?.headline || profile?.es?.headline, 200) || FALLBACK_DESCRIPTION };
}

async function loadCard(request, env, token) {
  try {
    const headers = { "X-Huella-Token": token, Accept: "application/json" };
    const ip = request.headers.get("CF-Connecting-IP");
    if (ip) headers["CF-Connecting-IP"] = ip;
    const probe = new Request(new URL("/api/huella/public/profile", request.url), { headers });
    const response = await fetch(buildOriginRequest(probe, env), { signal: AbortSignal.timeout(PREVIEW_TIMEOUT_MS) });
    return response.ok ? previewCard(await response.json()) : null;
  } catch {
    return null;
  }
}

/** Cambia solo la vista previa de la página (título y descripción) y quita la imagen genérica de Pastel. */
function personalize(response, card) {
  const content = (value) => ({ element: (element) => element.setAttribute("content", value) });
  const remove = { element: (element) => element.remove() };
  return new HTMLRewriter()
    .on("title", { element: (element) => element.setInnerContent(card.title) })
    .on('meta[property="og:title"]', content(card.title))
    .on('meta[property="og:description"]', content(card.description))
    .on('meta[name="description"]', content(card.description))
    .on('meta[property="og:image"]', remove)
    .on('meta[property="og:image:width"]', remove)
    .on('meta[property="og:image:height"]', remove)
    .on('meta[property="og:image:alt"]', remove)
    .on('meta[name="twitter:card"]', content("summary"))
    .transform(response);
}

/** La aplicación de Huella, con cabeceras propias y, para los rastreadores de vistas previas, con el título del perfil. */
async function profilePage(request, env, token) {
  const page = await env.ASSETS.fetch(request);
  const headers = new Headers(page.headers);
  for (const [name, value] of Object.entries(PROFILE_PAGE_HEADERS)) headers.set(name, value);
  const wantsCard = page.ok && PREVIEW_BOTS.test(request.headers.get("User-Agent") ?? "") && env.API_ORIGIN && env.EDGE_SECRET;
  const card = wantsCard ? await loadCard(request, env, token) : null;
  if (card) headers.delete("Content-Length");
  const secured = new Response(page.body, { status: page.status, statusText: page.statusText, headers });
  return card ? personalize(secured, card) : secured;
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
    if (!isApiRoute(pathname)) {
      const profile = request.method === "GET" ? PROFILE_ROUTE.exec(pathname) : null;
      return profile ? profilePage(request, env, profile[1]) : env.ASSETS.fetch(request);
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
