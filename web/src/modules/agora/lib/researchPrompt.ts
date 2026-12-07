import type { ImportCatalog, ResearchBrief } from "../api/schemas";
import template from "../assets/prompt-investigacion-costa-rica.md?raw";

/**
 * El prompt general para la IA de investigación (`assets/prompt-investigacion-costa-rica.md`). Es la única copia: lleva dos marcas,
 * `{{DATOS_DE_LA_SESION}}` y `{{TEMAS_Y_SERIES}}`, que `buildResearchPrompt` reemplaza con las instrucciones elegidas y con los
 * temas y series que ya existen en Ágora.
 */
export const researchPromptTemplate: string = template;

export const researchPromptFiles = {
  md: { name: "prompt-investigacion-costa-rica.md", type: "text/markdown" },
  txt: { name: "prompt-investigacion-costa-rica.txt", type: "text/plain" },
} as const;

/** Cantidad que se pide por sesión cuando todavía no se eligieron instrucciones. */
export const DEFAULT_PIECES_PER_SESSION = 5;

/** Para empezar, mientras Ágora no tiene ningún tema creado. */
const starterTopics = [
  {
    name: "Historia de Costa Rica",
    description:
      "Hechos, procesos y personas que formaron al país, desde los pueblos originarios hasta hoy, explicados con fuentes.",
  },
  {
    name: "Política e instituciones",
    description:
      "Cómo se organiza el Estado costarricense, cómo se toman las decisiones públicas y cómo funcionan sus poderes y sus elecciones.",
  },
  {
    name: "Economía y finanzas públicas",
    description:
      "Presupuesto nacional, impuestos, deuda, inflación, empleo y otras cifras que afectan a la población, con datos oficiales.",
  },
  {
    name: "Seguridad y justicia",
    description:
      "Seguridad ciudadana, sistema judicial y derechos, con cifras e instituciones oficiales.",
  },
  {
    name: "Salud y seguridad social",
    description:
      "La Caja Costarricense de Seguro Social, el sistema de salud, las pensiones y los retos de la seguridad social.",
  },
  {
    name: "Educación",
    description:
      "Sistema educativo, universidades, financiamiento y resultados de la educación costarricense.",
  },
  {
    name: "Ambiente y territorio",
    description:
      "Biodiversidad, áreas protegidas, agua, energía, cambio climático y ordenamiento del territorio.",
  },
  {
    name: "Infraestructura y servicios públicos",
    description:
      "Carreteras, transporte, agua, electricidad, telecomunicaciones y otros servicios que sostienen la vida diaria.",
  },
  {
    name: "Sociedad y cultura",
    description:
      "Población, migración, identidad, tradiciones, derechos y vida en comunidad en Costa Rica.",
  },
];

/** Una celda de tabla Markdown: sin saltos de línea ni barras que la rompan. */
const cell = (text: string | null | undefined): string =>
  (text ?? "")
    .replace(/\s*\r?\n\s*/g, " ")
    .replace(/\|/g, "/")
    .trim();

/** Lo que sigue a la primera línea de un elemento de lista se sangra para que siga dentro de él. */
const inBullet = (text: string): string =>
  text.trim().replace(/\r?\n/g, "\n  ");

/** Los datos que completa la persona. Sin instrucciones elegidas quedan los campos por llenar a mano. */
function sessionBlock(brief: ResearchBrief | null): string {
  if (brief === null) {
    return [
      "- **Tema(s) o serie(s) a investigar en esta sesión:** [ESCRIBA AQUÍ]",
      `- **Cantidad de investigaciones a entregar:** ${DEFAULT_PIECES_PER_SESSION}`,
      "- **Rango de fechas de publicación a asignar (opcional, hora de Costa Rica):** [ESCRIBA AQUÍ, por ejemplo «entre 2026-01-05 y 2026-03-30», o «sin fechas»]",
      "- **Titulares ya entregados o publicados, para no repetirlos (opcional):** [ESCRIBA AQUÍ o «ninguno»]",
    ].join("\n");
  }
  return [
    `- **Tema(s) o serie(s) a investigar en esta sesión:** ${inBullet(brief.topics)}`,
    `- **Cantidad de investigaciones a entregar:** ${brief.count}`,
    `- **Rango de fechas de publicación a asignar (hora de Costa Rica):** ${inBullet(brief.dateRange ?? "") || "sin fechas"}`,
    `- **Titulares ya entregados o publicados, para no repetirlos:** ${inBullet(brief.delivered ?? "") || "ninguno"}`,
  ].join("\n");
}

const topicTable = (topics: { name: string; description: string | null }[]) =>
  [
    "| `topic` | `topicDescription` |",
    "|---|---|",
    ...topics.map(
      (topic) =>
        `| ${cell(topic.name)} | ${cell(topic.description) || "(sin descripción)"} |`,
    ),
  ].join("\n");

/** Los temas y las series que ya existen, para que la IA los reutilice con su nombre exacto. */
function catalogBlock(catalog: ImportCatalog | null): string {
  if (catalog === null) {
    return "No se pudo consultar la lista de temas y series que ya existen en Ágora. Usa los nombres que indique la persona en «Datos de esta sesión»; si propones temas o series nuevos, dales un nombre y una descripción claros.";
  }

  const topics =
    catalog.topics.length > 0
      ? topicTable(catalog.topics)
      : `Todavía no hay temas creados. Para empezar, prefiere estos (úsalos con este nombre y esta descripción; el sistema los crea al importar):\n\n${topicTable(starterTopics)}`;

  const series =
    catalog.series.length > 0
      ? [
          "| `series` | Tema (`topic`) | Piezas hoy | Sigue con `seriesOrder` | `seriesDescription` |",
          "|---|---|---|---|---|",
          ...catalog.series.map(
            (item) =>
              `| ${cell(item.name)} | ${cell(item.topic) || "—"} | ${item.pieces} | ${item.nextOrder} | ${cell(item.description) || "(sin descripción)"} |`,
          ),
        ].join("\n")
      : "Todavía no hay series. Propón las que hagan falta, cada una con su descripción.";

  return `### Temas que ya existen\n\n${topics}\n\n### Series que ya existen\n\n${series}`;
}

/**
 * El prompt final tal como se le pasa a la IA: la plantilla con los datos de las instrucciones elegidas (o los campos por llenar,
 * si no hay ninguna) y la lista de temas y series que ya existen. Las dos marcas se reemplazan en una sola pasada y con una función,
 * así que lo que escribe la persona se inserta literal: ni se interpreta como patrón ni se vuelve a revisar en busca de marcas.
 */
export function buildResearchPrompt(
  brief: ResearchBrief | null,
  catalog: ImportCatalog | null,
): string {
  return researchPromptTemplate.replace(
    /\{\{(DATOS_DE_LA_SESION|TEMAS_Y_SERIES)\}\}/g,
    (_mark, name: string) =>
      name === "DATOS_DE_LA_SESION"
        ? sessionBlock(brief)
        : catalogBlock(catalog),
  );
}

/** Descarga un texto como archivo, sin pasar por el servidor. */
export function downloadTextFile(
  content: string,
  file: { name: string; type: string },
): void {
  const url = URL.createObjectURL(
    new Blob([content], { type: `${file.type};charset=utf-8` }),
  );
  const link = document.createElement("a");
  link.href = url;
  link.download = file.name;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}
