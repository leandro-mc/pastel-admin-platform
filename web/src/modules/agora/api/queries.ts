import {
  keepPreviousData,
  useInfiniteQuery,
  useQuery,
} from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";
import {
  agoraKeys,
  toQuery,
  type FeedFilters,
  type EditorialFilters,
  type FeedMix,
} from "./keys";
import {
  articleCardSchema,
  articleDetailSchema,
  editorialArticleSchema,
  editorialListItemSchema,
  editorialTaxonomySchema,
  errorReportSchema,
  feedPageSchema,
  followedSchema,
  homeSchema,
  importCatalogSchema,
  newsImportCatalogSchema,
  newsSchema,
  pageSchema,
  researchBriefSchema,
  reviewVerificationSchema,
  savedSlugsSchema,
  taxonomySchema,
  viewerSchema,
  type BriefKind,
} from "./schemas";

type Gate = { enabled?: boolean };

const PAGE_SIZE = 12;
/** Piezas por tanda del flujo y por página de Guardadas. */
export const FEED_BATCH = 10;
export const SAVED_PAGE_SIZE = 10;
const articlePage = pageSchema(articleCardSchema);

/* ----- Lectura pública ----- */

export function useHome() {
  return useQuery({
    queryKey: agoraKeys.home,
    queryFn: ({ signal }) => api.get("/api/agora/home", homeSchema, { signal }),
  });
}

export function useTaxonomy() {
  return useQuery({
    queryKey: agoraKeys.taxonomy,
    queryFn: ({ signal }) =>
      api.get("/api/agora/taxonomy", taxonomySchema, { signal }),
  });
}

/**
 * El flujo de Inicio y Explorar, por tandas (`GET /feed` con cursor). Las tandas ya cargadas se conservan un buen rato en memoria:
 * al volver de una pieza se ven al instante y en el mismo lugar, sin volver a pedirlas al servidor.
 */
/**
 * Semilla del inicio mezclado: una por carga de la página. Recargar da otro orden; ir y volver dentro de la app, el mismo (y el
 * mismo lugar).
 */
export const HOME_SEED = crypto.getRandomValues(new Uint32Array(1))[0] ?? 0;

/**
 * Flujo por tandas. Con `mix` (Inicio) el servidor mezcla lo nuevo y deja al final lo ya leído; ese orden no se vuelve a pedir
 * mientras dure la página, para que las tandas y el lugar no cambien bajo la persona. Sin `mix` (Explorar), por fecha.
 */
export function useFeed(
  filters: FeedFilters,
  mix?: FeedMix,
  { enabled = true }: Gate = {},
) {
  return useInfiniteQuery({
    queryKey: agoraKeys.feed(filters, mix),
    enabled,
    queryFn: ({ pageParam, signal }) =>
      api.get(
        `/api/agora/feed${toQuery({
          category: filters.category,
          series: filters.series,
          tag: filters.tag,
          q: filters.q,
          cursor: pageParam,
          limit: FEED_BATCH,
          order: mix ? "mixed" : undefined,
          seed: mix?.seed,
          topics: mix?.topics || undefined,
        })}`,
        feedPageSchema,
        { signal },
      ),
    initialPageParam: "",
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    staleTime: mix ? Infinity : 5 * 60_000,
    gcTime: 30 * 60_000,
    refetchOnWindowFocus: false,
  });
}

export function useArticle(slug: string) {
  return useQuery({
    queryKey: agoraKeys.article(slug),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/articles/${encodeURIComponent(slug)}`,
        articleDetailSchema,
        { signal },
      ),
    retry: false,
  });
}

export function useNews(topic: string, page: number) {
  return useQuery({
    queryKey: agoraKeys.news(topic, page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/news${toQuery({ topic, page, pageSize: PAGE_SIZE })}`,
        pageSchema(newsSchema),
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

/* ----- Persona registrada (agora.saved.manage) ----- */

export function useViewer(slug: string, { enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: agoraKeys.viewer(slug),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/articles/${encodeURIComponent(slug)}/viewer`,
        viewerSchema,
        { signal },
      ),
    enabled,
  });
}

export function useSaved(page: number, { enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: agoraKeys.saved(page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/me/saved${toQuery({ page, pageSize: SAVED_PAGE_SIZE })}`,
        articlePage,
        { signal },
      ),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useSavedSlugs({ enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: agoraKeys.savedSlugs,
    queryFn: ({ signal }) =>
      api.get("/api/agora/me/saved/slugs", savedSlugsSchema, { signal }),
    enabled,
  });
}

export function useFollowed({ enabled = true }: Gate = {}) {
  return useQuery({
    queryKey: agoraKeys.followed,
    queryFn: ({ signal }) =>
      api.get("/api/agora/me/followed", followedSchema, { signal }),
    enabled,
  });
}

/* ----- Panel editorial ----- */

export function useEditorialArticles(filters: EditorialFilters) {
  return useQuery({
    queryKey: agoraKeys.editorialArticles(filters),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/editorial/articles${toQuery({
          status: filters.status,
          q: filters.q,
          page: filters.page,
          pageSize: 20,
        })}`,
        pageSchema(editorialListItemSchema),
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useEditorialArticle(id: string | undefined) {
  return useQuery({
    queryKey: agoraKeys.editorialArticle(id ?? ""),
    queryFn: ({ signal }) =>
      api.get(`/api/agora/editorial/articles/${id}`, editorialArticleSchema, {
        signal,
      }),
    enabled: id !== undefined,
    retry: false,
  });
}

export function useEditorialTaxonomy() {
  return useQuery({
    queryKey: agoraKeys.editorialTaxonomy,
    queryFn: ({ signal }) =>
      api.get("/api/agora/editorial/taxonomy", editorialTaxonomySchema, {
        signal,
      }),
  });
}

/** Instrucciones guardadas para la IA, las de investigaciones o las de noticias (solo con `agora.content.import`). */
export function useResearchBriefs(kind: BriefKind = "research") {
  return useQuery({
    queryKey: agoraKeys.researchBriefsOf(kind),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/editorial/research-briefs${toQuery({ kind })}`,
        z.array(researchBriefSchema),
        { signal },
      ),
  });
}

/** Temas y series que ya existen, para el prompt. Se refresca al importar (pueden haberse creado nuevos). */
export function useImportCatalog() {
  return useQuery({
    queryKey: agoraKeys.importCatalog,
    queryFn: ({ signal }) =>
      api.get("/api/agora/editorial/import/catalog", importCatalogSchema, {
        signal,
      }),
    retry: false,
  });
}

/** Fecha de hoy, fuentes oficiales aceptadas y temas de actualidad en seguimiento, para el prompt de noticias. */
export function useNewsImportCatalog() {
  return useQuery({
    queryKey: agoraKeys.newsImportCatalog,
    queryFn: ({ signal }) =>
      api.get(
        "/api/agora/editorial/news/import/catalog",
        newsImportCatalogSchema,
        { signal },
      ),
    retry: false,
  });
}

export function useDailyPicks() {
  return useQuery({
    queryKey: agoraKeys.dailyPicks,
    queryFn: ({ signal }) =>
      api.get("/api/agora/editorial/daily-picks", z.array(articleCardSchema), {
        signal,
      }),
  });
}

export function useReviewQueue(page: number) {
  return useQuery({
    queryKey: agoraKeys.reviewQueue(page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/editorial/review${toQuery({ page, pageSize: 10 })}`,
        articlePage,
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useReviewVerifications(page: number) {
  return useQuery({
    queryKey: agoraKeys.reviewVerifications(page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/editorial/review/verifications${toQuery({ page, pageSize: 10 })}`,
        pageSchema(reviewVerificationSchema),
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}

export function useErrorReports(status: string, page: number) {
  return useQuery({
    queryKey: agoraKeys.errorReports(status, page),
    queryFn: ({ signal }) =>
      api.get(
        `/api/agora/editorial/error-reports${toQuery({ status, page, pageSize: 10 })}`,
        pageSchema(errorReportSchema),
        { signal },
      ),
    placeholderData: keepPreviousData,
  });
}
