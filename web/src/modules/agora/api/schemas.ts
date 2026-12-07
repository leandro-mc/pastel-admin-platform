import { z } from "zod";

/** Esquemas de las respuestas de `/api/agora` (coinciden con los DTO del servidor; los enums viajan como texto camelCase). */

export const contentTypeSchema = z.enum(["facts", "analysis", "opinion"]);
export type ContentType = z.infer<typeof contentTypeSchema>;

export const sealStateSchema = z.enum([
  "pending",
  "verified",
  "modifiedAfterVerification",
]);
export type SealState = z.infer<typeof sealStateSchema>;

export const sourceKindSchema = z.enum([
  "official",
  "press",
  "academic",
  "document",
  "other",
]);
export type SourceKind = z.infer<typeof sourceKindSchema>;

export const articleStatusSchema = z.enum(["draft", "published", "archived"]);
export type ArticleStatus = z.infer<typeof articleStatusSchema>;

export const reactionKindSchema = z.enum(["helped", "moreSources"]);
export type ReactionKind = z.infer<typeof reactionKindSchema>;

export const videoProviderSchema = z.enum(["youTube", "vimeo", "tikTok"]);
export type VideoProvider = z.infer<typeof videoProviderSchema>;

export function pageSchema<S extends z.ZodType>(item: S) {
  return z.object({
    items: z.array(item),
    page: z.number(),
    pageSize: z.number(),
    totalCount: z.number(),
    totalPages: z.number(),
  });
}
export type Page<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export const sealSchema = z.object({
  state: sealStateSchema,
  activeReviews: z.number(),
  requiredReviews: z.number(),
  verifiers: z.array(z.object({ name: z.string(), verifiedAt: z.string() })),
});
export type Seal = z.infer<typeof sealSchema>;

/** Dato clave de una pieza: un encabezado corto (una fecha, una cifra) y su explicación. */
export const factSchema = z.object({ label: z.string(), text: z.string() });
export type Fact = z.infer<typeof factSchema>;

export const articleCardSchema = z.object({
  id: z.string(),
  slug: z.string(),
  title: z.string(),
  summary: z.string(),
  contentType: contentTypeSchema,
  categorySlug: z.string(),
  categoryName: z.string(),
  seriesSlug: z.string().nullable(),
  seriesName: z.string().nullable(),
  seriesOrder: z.number().nullable(),
  publishedAt: z.string().nullable(),
  authorName: z.string(),
  readingMinutes: z.number(),
  sourceCount: z.number(),
  seal: sealSchema,
  video: z
    .object({
      provider: videoProviderSchema,
      videoId: z.string(),
      title: z.string(),
    })
    .nullable()
    .optional(),
  facts: z.array(factSchema).nullable().optional(),
});
export type ArticleCard = z.infer<typeof articleCardSchema>;

export const categorySchema = z.object({
  slug: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  articleCount: z.number(),
});
export type Category = z.infer<typeof categorySchema>;

export const seriesSchema = categorySchema;
export type Series = Category;

export const tagSchema = z.object({
  slug: z.string(),
  name: z.string(),
  articleCount: z.number(),
});
export type Tag = z.infer<typeof tagSchema>;

export const newsSchema = z.object({
  id: z.string(),
  headline: z.string(),
  outlet: z.string(),
  publishedOn: z.string(),
  url: z.string(),
  contextNote: z.string(),
  topic: z.string().nullable(),
  isFeatured: z.boolean(),
});
export type News = z.infer<typeof newsSchema>;

export const homeSchema = z.object({
  dailyPicks: z.array(articleCardSchema),
  dailyPicksMinutes: z.number(),
  series: z.array(seriesSchema),
  categories: z.array(categorySchema),
  news: z.array(newsSchema),
});
export type Home = z.infer<typeof homeSchema>;

/** Una tanda del flujo (`GET /feed`): `nextCursor` pide la siguiente; `totalCount` solo viene en la primera. */
export const feedPageSchema = z.object({
  items: z.array(articleCardSchema),
  nextCursor: z.string().nullable(),
  totalCount: z.number().nullable(),
});
export type FeedPage = z.infer<typeof feedPageSchema>;

export const taxonomySchema = z.object({
  categories: z.array(categorySchema),
  series: z.array(seriesSchema),
  tags: z.array(tagSchema),
});
export type Taxonomy = z.infer<typeof taxonomySchema>;

export const sourceSchema = z.object({
  title: z.string(),
  author: z.string().nullable(),
  publishedOn: z.string().nullable(),
  url: z.string(),
  kind: sourceKindSchema,
  contextNote: z.string().nullable(),
});
export type Source = z.infer<typeof sourceSchema>;

export const videoSchema = z.object({
  provider: videoProviderSchema,
  videoId: z.string(),
  title: z.string(),
  note: z.string().nullable(),
});
export type Video = z.infer<typeof videoSchema>;

export const correctionSchema = z.object({
  id: z.string(),
  correctedAt: z.string(),
  text: z.string(),
});
export type Correction = z.infer<typeof correctionSchema>;

export const verificationSchema = z.object({
  id: z.string(),
  reviewerName: z.string(),
  verifiedAt: z.string(),
  scope: z.string(),
  note: z.string().nullable(),
  isCurrent: z.boolean(),
});
export type Verification = z.infer<typeof verificationSchema>;

export const articleDetailSchema = z.object({
  card: articleCardSchema,
  knownText: z.string().nullable(),
  unknownText: z.string().nullable(),
  whyItMatters: z.string().nullable(),
  body: z.string(),
  periodLabel: z.string().nullable(),
  updatedAt: z.string(),
  tags: z.array(z.string()),
  sources: z.array(sourceSchema),
  video: videoSchema.nullable(),
  corrections: z.array(correctionSchema),
  verifications: z.array(verificationSchema),
});
export type ArticleDetail = z.infer<typeof articleDetailSchema>;

export const viewerSchema = z.object({
  saved: z.boolean(),
  reactions: z.array(reactionKindSchema),
  followingCategory: z.boolean(),
});
export type Viewer = z.infer<typeof viewerSchema>;

export const savedSlugsSchema = z.object({ slugs: z.array(z.string()) });

export const followedSchema = z.object({ categorySlugs: z.array(z.string()) });

export const createdSchema = z.object({ id: z.string() });

/* ----- Panel editorial ----- */

export const editorialListItemSchema = z.object({
  card: articleCardSchema,
  status: articleStatusSchema,
  updatedAt: z.string(),
  dailyPickOrder: z.number().nullable(),
  openErrorReports: z.number(),
});
export type EditorialListItem = z.infer<typeof editorialListItemSchema>;

export const editorialArticleSchema = z.object({
  detail: articleDetailSchema,
  status: articleStatusSchema,
  version: z.number(),
  categoryId: z.string(),
  seriesId: z.string().nullable(),
  dailyPickOrder: z.number().nullable(),
  substantiveVersion: z.number(),
});
export type EditorialArticle = z.infer<typeof editorialArticleSchema>;

export const taxonomyItemSchema = z.object({
  id: z.string(),
  slug: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  sortOrder: z.number(),
  /** Piezas de cualquier estado: si es 0, se puede eliminar. */
  articleCount: z.number(),
  /** Solo las publicadas: si es 0, no se muestra en Inicio ni en Explorar. */
  publishedCount: z.number(),
});
export type TaxonomyItem = z.infer<typeof taxonomyItemSchema>;

export const editorialTaxonomySchema = z.object({
  categories: z.array(taxonomyItemSchema),
  series: z.array(taxonomyItemSchema),
});

export const importStatusSchema = z.enum([
  "created",
  "ready",
  "duplicate",
  "invalid",
]);
export type ImportStatus = z.infer<typeof importStatusSchema>;

export const importItemSchema = z.object({
  index: z.number(),
  title: z.string(),
  status: importStatusSchema,
  articleId: z.string().nullable(),
  slug: z.string().nullable(),
  topic: z.string().nullable(),
  topicCreated: z.boolean(),
  series: z.string().nullable(),
  seriesCreated: z.boolean(),
  seriesOrder: z.number().nullable(),
  publishedAt: z.string().nullable(),
  /** Salió publicada (o, en la revisión, saldría publicada). */
  published: z.boolean(),
  dateNote: z.string().nullable(),
  errors: z.record(z.string(), z.array(z.string())).nullable(),
  warnings: z.array(z.string()),
});
export type ImportItem = z.infer<typeof importItemSchema>;

export const importResultSchema = z.object({
  dryRun: z.boolean(),
  imported: z.number(),
  invalid: z.number(),
  duplicates: z.number(),
  published: z.number(),
  newTopics: z.array(z.string()),
  newSeries: z.array(z.string()),
  items: z.array(importItemSchema),
});
export type ImportResult = z.infer<typeof importResultSchema>;

/** Para qué importador son unas instrucciones: investigaciones completas o noticias de actualidad. */
export const briefKindSchema = z.enum(["research", "news"]);
export type BriefKind = z.infer<typeof briefKindSchema>;

/** Instrucciones guardadas para la IA (de investigación o de noticias): lo que se completa antes de enviar el prompt. */
export const researchBriefSchema = z.object({
  id: z.string(),
  kind: briefKindSchema,
  name: z.string(),
  topics: z.string(),
  count: z.number(),
  dateRange: z.string().nullable(),
  delivered: z.string().nullable(),
  updatedAt: z.string(),
});
export type ResearchBrief = z.infer<typeof researchBriefSchema>;

/** Temas y series que ya existen: se agregan al prompt para que la IA los reutilice. */
export const importCatalogSchema = z.object({
  topics: z.array(
    z.object({ name: z.string(), description: z.string().nullable() }),
  ),
  series: z.array(
    z.object({
      name: z.string(),
      description: z.string().nullable(),
      topic: z.string().nullable(),
      pieces: z.number(),
      /** Número que sigue dentro de la serie. */
      nextOrder: z.number(),
    }),
  ),
});
export type ImportCatalog = z.infer<typeof importCatalogSchema>;

export const newsImportItemSchema = z.object({
  index: z.number(),
  headline: z.string(),
  status: importStatusSchema,
  newsId: z.string().nullable(),
  outlet: z.string().nullable(),
  /** Dominio del enlace (sin `www.`), para mostrar de dónde viene. */
  host: z.string().nullable(),
  /** Clase de fuente: institución oficial o prensa autorizada. */
  sourceKind: z.enum(["official", "press"]).nullable(),
  url: z.string().nullable(),
  topic: z.string().nullable(),
  topicCreated: z.boolean(),
  publishedOn: z.string().nullable(),
  errors: z.record(z.string(), z.array(z.string())).nullable(),
  warnings: z.array(z.string()),
});
export type NewsImportItem = z.infer<typeof newsImportItemSchema>;

export const newsImportResultSchema = z.object({
  dryRun: z.boolean(),
  imported: z.number(),
  invalid: z.number(),
  duplicates: z.number(),
  newTopics: z.array(z.string()),
  items: z.array(newsImportItemSchema),
});
export type NewsImportResult = z.infer<typeof newsImportResultSchema>;

const newsRecentSchema = z.object({
  headline: z.string(),
  outlet: z.string(),
  publishedOn: z.string(),
});

/** Lo que el prompt de noticias necesita: la fecha de hoy, las fuentes oficiales y de prensa que se aceptan y los temas en seguimiento. */
export const newsImportCatalogSchema = z.object({
  /** Hoy en Costa Rica (`AAAA-MM-DD`). */
  today: z.string(),
  officialHosts: z.array(z.string()),
  pressHosts: z.array(z.string()),
  total: z.number(),
  topics: z.array(
    z.object({
      name: z.string(),
      count: z.number(),
      lastPublishedOn: z.string(),
      recent: z.array(newsRecentSchema),
    }),
  ),
  untopiced: z.array(newsRecentSchema),
});
export type NewsImportCatalog = z.infer<typeof newsImportCatalogSchema>;

export const errorReportSchema = z.object({
  id: z.string(),
  articleSlug: z.string(),
  articleTitle: z.string(),
  text: z.string(),
  status: z.enum(["received", "resolved", "dismissed"]),
  createdAt: z.string(),
  resolvedAt: z.string().nullable(),
  resolutionNote: z.string().nullable(),
});
export type ErrorReport = z.infer<typeof errorReportSchema>;

export const reviewVerificationSchema = z.object({
  id: z.string(),
  articleSlug: z.string(),
  articleTitle: z.string(),
  reviewerName: z.string(),
  verifiedAt: z.string(),
  scope: z.string(),
  note: z.string().nullable(),
  isCurrent: z.boolean(),
});
export type ReviewVerification = z.infer<typeof reviewVerificationSchema>;
