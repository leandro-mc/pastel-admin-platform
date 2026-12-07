import type { NewsImportCatalog, ResearchBrief } from "../api/schemas";
import template from "../assets/prompt-noticias-costa-rica.md?raw";
import { cell, inBullet, type PromptFile } from "./promptText";

/**
 * El prompt general para la IA que busca noticias de actualidad (`assets/prompt-noticias-costa-rica.md`). Es la única copia: lleva
 * cinco marcas (`{{FECHA_DE_HOY}}`, `{{DATOS_DE_LA_SESION}}`, `{{FUENTES_OFICIALES}}`, `{{FUENTES_DE_PRENSA}}` y
 * `{{TEMAS_EN_SEGUIMIENTO}}`) que `buildNewsPrompt` reemplaza con la fecha de hoy, las instrucciones elegidas, las fuentes
 * oficiales y de prensa que el servidor acepta y los temas de actualidad que ya se siguen (con su última fecha y sus titulares).
 */
export const newsPromptTemplate: string = template;

export const newsPromptFiles: { md: PromptFile; txt: PromptFile } = {
  md: { name: "prompt-noticias-costa-rica.md", type: "text/markdown" },
  txt: { name: "prompt-noticias-costa-rica.txt", type: "text/plain" },
};

/** Cantidad que se pide por sesión cuando todavía no se eligieron instrucciones. */
export const DEFAULT_NEWS_PER_SESSION = 10;

/** Lo más que admite el servidor por importación. */
export const MAX_NEWS_PER_SESSION = 30;

/** Para empezar, mientras Ágora no tiene ninguna noticia registrada. */
const starterTopics = [
  "Economía y finanzas públicas",
  "Salud y seguridad social",
  "Educación",
  "Seguridad y justicia",
  "Ambiente y clima",
  "Infraestructura y transporte",
  "Política pública y Asamblea Legislativa",
];

/** La fecha de hoy en Costa Rica (`AAAA-MM-DD`), por si el servidor no entregó la suya. */
export function todayInCostaRica(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "America/Costa_Rica",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(now);
}

/** Los datos que completa la persona. Sin instrucciones elegidas quedan los campos por llenar a mano. */
function sessionBlock(brief: ResearchBrief | null): string {
  if (brief === null) {
    return [
      "- **Temas a seguir en esta sesión:** [ESCRIBA AQUÍ los temas, o «todos» para seguir todos los de la sección 7]",
      `- **Cantidad máxima de noticias a entregar:** ${DEFAULT_NEWS_PER_SESSION}`,
      "- **Periodo de publicación a buscar (opcional, hora de Costa Rica):** [ESCRIBA AQUÍ, por ejemplo «los últimos 7 días», o «desde la última fecha de cada tema»]",
    ].join("\n");
  }
  const topics =
    inBullet(brief.topics) ||
    "todos los temas en seguimiento de la sección 7, primero los de actividad más reciente";
  return [
    `- **Temas a seguir en esta sesión:** ${topics}`,
    `- **Cantidad máxima de noticias a entregar:** ${brief.count}`,
    `- **Periodo de publicación a buscar (hora de Costa Rica):** ${inBullet(brief.dateRange ?? "") || "desde la última fecha de cada tema hasta hoy"}`,
  ].join("\n");
}

/** Lo que significa cada comodín; los dominios sueltos se muestran tal cual. */
const hostMeaning: Record<string, string> = {
  "*.go.cr":
    "instituciones del Estado: ministerios, Asamblea Legislativa, Poder Judicial, TSE, Contraloría, municipalidades, instituciones autónomas",
  "*.ac.cr": "universidades y centros académicos",
};

function officialBlock(catalog: NewsImportCatalog | null): string {
  if (catalog === null) {
    return "No se pudo consultar la lista exacta que acepta el sistema. Usa solo dominios `.go.cr` (instituciones del Estado) y `.ac.cr` (universidades), y los de `bccr.fi.cr`, `ccss.sa.cr` e `inec.cr`; cualquier otro puede ser rechazado.";
  }
  return catalog.officialHosts
    .map((host) =>
      hostMeaning[host]
        ? `- \`${host}\`: ${hostMeaning[host]}.`
        : `- \`${host}\` (y sus subdominios).`,
    )
    .join("\n");
}

/** Los medios de prensa autorizados, en una línea. */
function pressBlock(catalog: NewsImportCatalog | null): string {
  if (catalog === null) {
    return "No se pudo consultar la lista exacta de medios que acepta el sistema. Usa solo medios costarricenses con trayectoria (por ejemplo La Nación, CRHoy, Teletica, Repretel, Diario Extra, El Observador, La República, El Financiero y Semanario Universidad); otro medio puede ser rechazado.";
  }
  if (catalog.pressHosts.length === 0) {
    return "Por ahora no hay medios de prensa autorizados: usa solo las fuentes oficiales de la lista A.";
  }
  return `${catalog.pressHosts.map((host) => `\`${host}\``).join(", ")}.`;
}

const recentLine = (item: {
  headline: string;
  outlet: string;
  publishedOn: string;
}) => `«${cell(item.headline)}» (${cell(item.outlet)}, ${item.publishedOn})`;

/** Los temas en seguimiento con su última fecha y sus titulares recientes, para buscar solo lo posterior y no repetir. */
function topicsBlock(catalog: NewsImportCatalog | null): string {
  if (catalog === null) {
    return "No se pudo consultar la lista de temas en seguimiento. Usa los temas que indique la persona en «Datos de esta sesión»; si propones temas nuevos, dales un nombre corto y claro. El sistema omite al importar las noticias cuyo titular o enlace ya estén registrados.";
  }

  if (catalog.topics.length === 0 && catalog.untopiced.length === 0) {
    return `Todavía no hay noticias registradas, así que no hay temas en seguimiento. Para empezar, prefiere estos nombres (el sistema crea el tema al importar):\n\n${starterTopics.map((name) => `- ${name}`).join("\n")}`;
  }

  const parts: string[] = [`Noticias registradas en total: ${catalog.total}.`];
  if (catalog.topics.length > 0) {
    parts.push(
      [
        "| `topic` | Noticias | Última publicación (`publishedOn`) | Más recientes ya registradas |",
        "|---|---|---|---|",
        ...catalog.topics.map(
          (topic) =>
            `| ${cell(topic.name)} | ${topic.count} | ${topic.lastPublishedOn} | ${topic.recent.map(recentLine).join("; ") || "—"} |`,
        ),
      ].join("\n"),
    );
  }
  if (catalog.untopiced.length > 0) {
    parts.push(
      `Registradas sin tema (tampoco las repitas): ${catalog.untopiced.map(recentLine).join("; ")}.`,
    );
  }
  return parts.join("\n\n");
}

/**
 * El prompt final tal como se le pasa a la IA. Las cinco marcas se reemplazan en una sola pasada y con una función, así que lo que
 * escribe la persona se inserta literal: ni se interpreta como patrón ni se vuelve a revisar en busca de marcas.
 */
export function buildNewsPrompt(
  brief: ResearchBrief | null,
  catalog: NewsImportCatalog | null,
  now: Date = new Date(),
): string {
  return newsPromptTemplate.replace(
    /\{\{(FECHA_DE_HOY|DATOS_DE_LA_SESION|FUENTES_OFICIALES|FUENTES_DE_PRENSA|TEMAS_EN_SEGUIMIENTO)\}\}/g,
    (_mark, name: string) => {
      switch (name) {
        case "FECHA_DE_HOY":
          return catalog?.today ?? todayInCostaRica(now);
        case "DATOS_DE_LA_SESION":
          return sessionBlock(brief);
        case "FUENTES_OFICIALES":
          return officialBlock(catalog);
        case "FUENTES_DE_PRENSA":
          return pressBlock(catalog);
        default:
          return topicsBlock(catalog);
      }
    },
  );
}
