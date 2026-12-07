import { describe, expect, it } from "vitest";
import type {
  NewsImportCatalog,
  ResearchBrief,
} from "../../src/modules/agora/api/schemas";
import { readImportText } from "../../src/modules/agora/lib/importInput";
import {
  buildNewsPrompt,
  newsPromptTemplate,
  todayInCostaRica,
} from "../../src/modules/agora/lib/newsPrompt";

describe("agora · importar noticias: lectura del contenido", () => {
  const news = {
    headline: "El Banco Central mantiene la tasa",
    topic: "Política monetaria",
  };

  it("lee la lista aunque venga en «noticias» o en «news»", () => {
    expect(readImportText(JSON.stringify({ noticias: [news] }))).toEqual({
      ok: true,
      items: [news],
    });
    expect(readImportText(JSON.stringify({ news: [news, news] }))).toEqual({
      ok: true,
      items: [news, news],
    });
  });
});

describe("agora · prompt para la IA de noticias", () => {
  const brief: ResearchBrief = {
    id: "1",
    kind: "news",
    name: "Economía y salud, semana 7",
    topics: "Política monetaria\nSalud y seguridad social",
    count: 12,
    dateRange: "los últimos 7 días",
    delivered: null,
    updatedAt: "2026-12-07T12:00:00Z",
  };
  const catalog: NewsImportCatalog = {
    today: "2026-12-07",
    officialHosts: ["*.go.cr", "*.ac.cr", "bccr.fi.cr", "ccss.sa.cr"],
    pressHosts: ["nacion.com", "crhoy.com"],
    total: 14,
    topics: [
      {
        name: "Política monetaria",
        count: 9,
        lastPublishedOn: "2026-12-03",
        recent: [
          {
            headline: "El Banco Central | mantiene la tasa",
            outlet: "Banco Central de Costa Rica",
            publishedOn: "2026-12-03",
          },
        ],
      },
      {
        name: "Educación",
        count: 5,
        lastPublishedOn: "2026-11-20",
        recent: [],
      },
    ],
    untopiced: [
      {
        headline: "Aviso sin tema",
        outlet: "Ministerio de Salud",
        publishedOn: "2026-11-02",
      },
    ],
  };

  it("la plantilla lleva los límites que valida el servidor y las cinco marcas", () => {
    expect(newsPromptTemplate).toContain("5 a 200");
    expect(newsPromptTemplate).toContain("2 a 100");
    expect(newsPromptTemplate).toContain("10 a 500");
    expect(newsPromptTemplate).toContain("2 a 80");
    expect(newsPromptTemplate).toContain("AAAA-MM-DD");
    expect(newsPromptTemplate).toContain("https://");
    for (const mark of [
      "FECHA_DE_HOY",
      "DATOS_DE_LA_SESION",
      "FUENTES_OFICIALES",
      "FUENTES_DE_PRENSA",
      "TEMAS_EN_SEGUIMIENTO",
    ]) {
      expect(newsPromptTemplate).toContain(`{{${mark}}}`);
    }
  });

  it("prefiere lo oficial, acepta la prensa costarricense confiable y excluye redes, agregadores y acortadores", () => {
    expect(newsPromptTemplate).toContain(
      "oficiales primero, prensa confiable también",
    );
    expect(newsPromptTemplate).toContain("Prensa costarricense confiable");
    expect(newsPromptTemplate).toContain("no opinión, editoriales, columnas");
    expect(newsPromptTemplate).toContain("redes sociales");
    expect(newsPromptTemplate).toContain("agregadores");
    expect(newsPromptTemplate).toContain("acortadores");
    expect(newsPromptTemplate).toContain("medios de otros países");
  });

  it("no deja a la IA sin salida cuando no puede abrir los sitios: busca, usa prensa, no inventa y avisa", () => {
    expect(newsPromptTemplate).toContain("Si tu entorno limita el acceso");
    expect(newsPromptTemplate).toContain("**búsqueda web**");
    expect(newsPromptTemplate).toContain(
      "busca el mismo hecho en la prensa de la lista B",
    );
    expect(newsPromptTemplate).toContain(
      "Nunca lo construyas, lo completes ni lo adivines",
    );
    expect(newsPromptTemplate).toContain("no entregues ningún JSON");
    expect(newsPromptTemplate).toContain("Para revisión humana");
  });

  it("agrega la fecha de hoy, las instrucciones, las fuentes y los temas con su última fecha", () => {
    const prompt = buildNewsPrompt(brief, catalog);

    expect(prompt).not.toContain("{{");
    expect(prompt).not.toContain("[ESCRIBA AQUÍ]");
    expect(prompt).toContain("Hoy es **2026-12-07**");
    expect(prompt).toContain("**Cantidad máxima de noticias a entregar:** 12");
    expect(prompt).toContain("los últimos 7 días");
    // Lo que sigue a la primera línea queda sangrado dentro de su elemento de lista.
    expect(prompt).toContain("Política monetaria\n  Salud y seguridad social");
    // Fuentes: los comodines se explican y los dominios sueltos se listan.
    expect(prompt).toContain("- `*.go.cr`: instituciones del Estado");
    expect(prompt).toContain("- `*.ac.cr`: universidades");
    expect(prompt).toContain("- `bccr.fi.cr` (y sus subdominios).");
    // Prensa: los medios autorizados, en una línea.
    expect(prompt).toContain("`nacion.com`, `crhoy.com`.");
    // Temas: nombre, cantidad, última fecha y titulares recientes; la barra de un titular no rompe la tabla.
    expect(prompt).toContain("Noticias registradas en total: 14.");
    expect(prompt).toContain(
      "| Política monetaria | 9 | 2026-12-03 | «El Banco Central / mantiene la tasa» (Banco Central de Costa Rica, 2026-12-03) |",
    );
    expect(prompt).toContain("| Educación | 5 | 2026-11-20 | — |");
    expect(prompt).toContain(
      "«Aviso sin tema» (Ministerio de Salud, 2026-11-02)",
    );
  });

  it("sin instrucciones deja los campos por llenar, y sin temas ni periodo dice qué se hace", () => {
    expect(buildNewsPrompt(null, catalog)).toContain("[ESCRIBA AQUÍ");

    const bare = buildNewsPrompt(
      { ...brief, topics: " ", dateRange: null },
      catalog,
    );
    expect(bare).toContain("todos los temas en seguimiento de la sección 7");
    expect(bare).toContain("desde la última fecha de cada tema hasta hoy");
  });

  it("sin noticias registradas propone temas para empezar, y sin el catálogo lo avisa y usa la fecha local", () => {
    const empty = buildNewsPrompt(brief, {
      ...catalog,
      total: 0,
      topics: [],
      untopiced: [],
    });
    expect(empty).toContain("Todavía no hay noticias registradas");
    expect(empty).toContain("- Economía y finanzas públicas");

    // Las 03:00 UTC del 8 de diciembre son las 21:00 del 7 en Costa Rica.
    const offline = buildNewsPrompt(
      brief,
      null,
      new Date("2026-12-08T03:00:00Z"),
    );
    expect(offline).toContain(
      "No se pudo consultar la lista exacta que acepta el sistema",
    );
    expect(offline).toContain("No se pudo consultar la lista exacta de medios");
    expect(offline).toContain(
      "No se pudo consultar la lista de temas en seguimiento",
    );
    expect(offline).toContain("Hoy es **2026-12-07**");
    expect(todayInCostaRica(new Date("2026-12-08T07:00:00Z"))).toBe(
      "2026-12-08",
    );
  });

  it("inserta el texto de la persona tal cual: sin patrones de reemplazo ni marcas repetidas", () => {
    const tricky = {
      ...brief,
      topics: "Costos en $& y $1 con {{TEMAS_EN_SEGUIMIENTO}} adentro",
    };
    const prompt = buildNewsPrompt(tricky, catalog);

    expect(prompt).toContain(
      "Costos en $& y $1 con {{TEMAS_EN_SEGUIMIENTO}} adentro",
    );
    expect(prompt).toContain("Noticias registradas en total: 14.");
    expect(prompt.split("{{TEMAS_EN_SEGUIMIENTO}}")).toHaveLength(2);
  });
});
