import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it } from "vitest";
import { axe } from "vitest-axe";
import { HomeView } from "../../src/modules/agora/components/HomeView";
import { SealBadge } from "../../src/modules/agora/components/SealBadge";
import { VideoFacade } from "../../src/modules/agora/components/VideoFacade";
import type {
  ArticleCard,
  Home,
  Seal,
} from "../../src/modules/agora/api/schemas";
import { MarkdownView } from "../../src/modules/agora/lib/MarkdownView";
import {
  isSafeHref,
  parseMarkdown,
} from "../../src/modules/agora/lib/markdown";
import { strings } from "../../src/modules/agora/strings";
import { AuthContext, type AuthContextValue } from "../../src/core/auth";
import { NotificationsProvider } from "../../src/core/notifications";

afterEach(cleanup);

const seal = (state: Seal["state"], names: string[] = []): Seal => ({
  state,
  activeReviews: names.length,
  requiredReviews: 1,
  verifiers: names.map((name) => ({
    name,
    verifiedAt: "2026-11-02T12:00:00Z",
  })),
});

describe("agora · Markdown seguro", () => {
  const hostile = [
    "Hola <script>alert(1)</script> mundo",
    "<img src=x onerror=alert(1)>",
    "[clic](javascript:alert(1))",
    "[clic](JaVaScRiPt:alert(1))",
    "[clic](data:text/html;base64,PHNjcmlwdD4=)",
    "[clic](&#106;avascript:alert(1))",
    "![pixel](https://evil.example/pixel.png)",
    '<a href="javascript:alert(1)">x</a>',
  ].join("\n\n");

  it("no produce HTML ejecutable: el HTML crudo se ve como texto y los enlaces peligrosos se descartan", () => {
    const { container } = render(<MarkdownView source={hostile} />);

    expect(container.querySelector("script")).toBeNull();
    expect(container.querySelector("img")).toBeNull();
    expect(container.querySelector("iframe")).toBeNull();
    expect(container.querySelector("[onerror]")).toBeNull();
    for (const anchor of container.querySelectorAll("a")) {
      expect(anchor.getAttribute("href")).not.toMatch(/^(javascript|data):/i);
    }
    expect(container.textContent).toContain("<script>alert(1)</script>");
  });

  it("solo acepta enlaces http, https, mailto y ancla", () => {
    expect(isSafeHref("https://example.org/ley?a=1&b=2")).toBe(true);
    expect(isSafeHref("mailto:equipo@example.org")).toBe(true);
    expect(isSafeHref("#fuentes")).toBe(true);
    expect(isSafeHref("javascript:alert(1)")).toBe(false);
    expect(isSafeHref(" javascript:alert(1)")).toBe(false);
    expect(isSafeHref("https://user:pass@example.org")).toBe(false);
    expect(isSafeHref("/ruta-relativa")).toBe(false);
  });

  it("conserva el contenido legítimo", () => {
    const blocks = parseMarkdown(
      "## Título\n\nTexto con **negrita** y [un enlace](https://example.org).\n\n- uno\n- dos\n\n> Cita\n",
    );

    expect(blocks.map((block) => block.type)).toEqual([
      "heading",
      "paragraph",
      "list",
      "quote",
    ]);
    render(
      <MarkdownView source="Un [enlace](https://example.org) con **negrita**." />,
    );
    const link = screen.getByRole("link", { name: "enlace" });
    expect(link).toHaveAttribute("href", "https://example.org");
    expect(link).toHaveAttribute("rel", expect.stringContaining("noopener"));
  });
});

describe("agora · sello de verificación", () => {
  it("muestra los tres estados con texto, no solo con color", () => {
    const { rerender } = render(<SealBadge seal={seal("pending")} />);
    expect(screen.getByText(strings.seal.pending)).toBeInTheDocument();

    rerender(<SealBadge seal={seal("modifiedAfterVerification")} />);
    expect(screen.getByText(strings.seal.modified)).toBeInTheDocument();

    rerender(<SealBadge seal={seal("verified", ["Ana Rojas"])} />);
    expect(
      screen.getByText(/^Verificado por Ana Rojas el .+/),
    ).toBeInTheDocument();
  });

  it("no tiene problemas de accesibilidad detectables", async () => {
    const { container } = render(
      <SealBadge seal={seal("verified", ["Ana Rojas"])} />,
    );

    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("agora · video con fachada", () => {
  const video = {
    provider: "youTube" as const,
    videoId: "dQw4w9WgXcQ",
    title: "Entrevista",
    note: null,
  };

  it("no carga YouTube hasta que la persona lo pide y siempre ofrece el enlace directo", async () => {
    const { container } = render(<VideoFacade video={video} />);

    expect(container.querySelector("iframe")).toBeNull();
    expect(
      screen.getByRole("link", { name: /Ver en YouTube/ }),
    ).toHaveAttribute("href", "https://www.youtube.com/watch?v=dQw4w9WgXcQ");

    await userEvent.click(
      screen.getByRole("button", { name: /Reproducir video/ }),
    );

    const frame = container.querySelector("iframe");
    expect(frame?.getAttribute("src")).toMatch(
      /^https:\/\/www\.youtube-nocookie\.com\/embed\/dQw4w9WgXcQ/,
    );
  });

  it("rechaza un identificador manipulado", () => {
    const { container } = render(
      <VideoFacade
        video={{ ...video, videoId: 'x"><script>alert(1)</script>' }}
      />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});

const card = (n: number, category = "historia"): ArticleCard => ({
  id: `id-${n}`,
  slug: `pieza-${n}`,
  title: `Pieza número ${n}`,
  summary: "Resumen breve.",
  contentType: "facts",
  categorySlug: category,
  categoryName: category,
  seriesSlug: null,
  seriesName: null,
  seriesOrder: null,
  publishedAt: "2026-11-01T12:00:00Z",
  authorName: "Autoría",
  readingMinutes: 4,
  sourceCount: 2,
  seal: seal("pending"),
});

const home: Home = {
  dailyPicks: [card(1), card(2), card(3)],
  dailyPicksMinutes: 12,
  series: [],
  categories: [
    { slug: "historia", name: "Historia", description: null, articleCount: 3 },
  ],
  news: [
    {
      id: "n1",
      headline: "Una noticia de actualidad",
      outlet: "Un medio",
      publishedOn: "2026-11-01",
      url: "https://example.org/nota",
      contextNote: "Contexto de Ágora.",
      topic: null,
      isFeatured: false,
    },
  ],
};

describe("agora · inicio por tandas (AG-INI-01)", () => {
  const anonymous = {
    status: "anonymous",
    hasPermission: () => false,
  } as unknown as AuthContextValue;
  const view = (hasNextPage: boolean) =>
    render(
      <AuthContext.Provider value={anonymous}>
        <NotificationsProvider>
          <MemoryRouter>
            <HomeView
              data={home}
              items={[card(4), card(5, "filosofia")]}
              more={{
                hasNextPage,
                isFetchingNextPage: false,
                isFetchNextPageError: false,
                fetchNextPage: () => undefined,
              }}
            />
          </MemoryRouter>
        </NotificationsProvider>
      </AuthContext.Provider>,
    );

  it("con más publicaciones ofrece «Cargar más» y todavía no dice «Está al día»", () => {
    view(true);

    expect(
      screen.getByRole("button", { name: strings.feed.loadMore }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("heading", { name: strings.home.endTitle }),
    ).toBeNull();
  });

  it("al agotar el flujo termina con «Está al día» y sin cargar más", () => {
    view(false);

    expect(
      screen.getByRole("heading", { name: strings.home.endTitle }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: strings.feed.loadMore }),
    ).toBeNull();
    expect(screen.getAllByRole("article")).toHaveLength(2);
  });
});

describe("agora · voz de la interfaz (AG-TXT-01)", () => {
  it("usa el trato de usted: sin voseo ni tuteo en los textos", () => {
    const text = JSON.stringify(strings, (_key, value: unknown) =>
      typeof value === "function"
        ? (value as (...args: never[]) => string).toString()
        : value,
    );
    const voseoOTuteo =
      /\b(vos|tenés|querés|podés|sabés|hacé|mirá|elegí|escribí|iniciá|tú|tienes|quieres|puedes|sabes|haz|mira|elige|escribe tu|tu cuenta|tus )\b/i;

    expect(text).not.toMatch(voseoOTuteo);
  });
});
