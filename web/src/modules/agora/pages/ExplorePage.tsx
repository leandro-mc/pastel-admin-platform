import { SlidersHorizontal, X } from "lucide-react";
import { useState } from "react";
import { Link, useSearchParams } from "react-router";
import { StateView } from "@/core/ui";
import { useArticles, useTaxonomy } from "../api/queries";
import { ArticleCard } from "../components/ArticleCard";
import { ExploreFilters as FilterPanel } from "../components/ExploreFilters";
import {
  AgoraPage,
  LoadError,
  LoadingState,
  Pager,
} from "../components/Feedback";
import { SearchBox } from "../components/SearchBox";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { exploreUrl, type ExploreFilters } from "../paths";
import { strings } from "../strings";

const pill =
  "inline-flex min-h-9 items-center gap-1.5 rounded-full border px-3 text-sm font-semibold focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

/** Explorar: búsqueda y resultados; los filtros van en la columna lateral (en pantallas angostas, plegados). Viven en la dirección. */
export function Component() {
  useDocumentTitle(strings.explore.title);
  const [params, setParams] = useSearchParams();
  const [open, setOpen] = useState(false);
  const filters: ExploreFilters = {
    categoria: params.get("categoria") ?? undefined,
    serie: params.get("serie") ?? undefined,
    etiqueta: params.get("etiqueta") ?? undefined,
    q: params.get("q") ?? undefined,
    pagina: Number.parseInt(params.get("pagina") ?? "1", 10) || 1,
  };
  const taxonomy = useTaxonomy();
  const articles = useArticles({
    category: filters.categoria ?? "",
    series: filters.serie ?? "",
    tag: filters.etiqueta ?? "",
    q: filters.q ?? "",
    page: filters.pagina ?? 1,
  });
  const go = (patch: ExploreFilters) =>
    setParams(
      new URL(
        exploreUrl({ ...filters, pagina: 1, ...patch }),
        window.location.origin,
      ).searchParams,
    );

  const data = taxonomy.data;
  const named = (
    list: readonly { slug: string; name: string }[] | undefined,
    slug: string,
  ) => list?.find((x) => x.slug === slug)?.name ?? slug;
  const applied: { label: string; remove: ExploreFilters }[] = [
    ...(filters.categoria
      ? [
          {
            label: named(data?.categories, filters.categoria),
            remove: { categoria: undefined },
          },
        ]
      : []),
    ...(filters.serie
      ? [
          {
            label: named(data?.series, filters.serie),
            remove: { serie: undefined },
          },
        ]
      : []),
    ...(filters.etiqueta
      ? [
          {
            label: named(data?.tags, filters.etiqueta),
            remove: { etiqueta: undefined },
          },
        ]
      : []),
    ...(filters.q
      ? [{ label: `«${filters.q}»`, remove: { q: undefined } }]
      : []),
  ];

  return (
    <AgoraPage
      rail={
        <aside aria-label={strings.explore.filters} className="hidden xl:block">
          {data ? <FilterPanel taxonomy={data} filters={filters} /> : null}
        </aside>
      }
    >
      <h1 className="sr-only">{strings.explore.title}</h1>
      <SearchBox
        key={filters.q ?? ""}
        initial={filters.q ?? ""}
        onSearch={(q) => go({ q: q || undefined })}
      />

      <div className="flex flex-wrap items-center gap-2">
        <button
          type="button"
          aria-expanded={open}
          onClick={() => setOpen((v) => !v)}
          className={`${pill} border-line bg-surface text-fg hover:bg-accent-soft xl:hidden`}
        >
          <SlidersHorizontal aria-hidden="true" size={16} />
          {strings.explore.filters}
        </button>
        {applied.map((item) => (
          <button
            key={item.label}
            type="button"
            onClick={() => go(item.remove)}
            aria-label={strings.explore.removeFilter(item.label)}
            className={`${pill} border-accent-strong bg-accent-soft text-accent-strong`}
          >
            {item.label}
            <X aria-hidden="true" size={14} />
          </button>
        ))}
        {applied.length > 0 ? (
          <Link
            to={exploreUrl()}
            className="text-sm font-medium text-accent-strong underline underline-offset-4 hover:no-underline"
          >
            {strings.explore.clear}
          </Link>
        ) : null}
      </div>

      {open && data ? (
        <div className="xl:hidden">
          <FilterPanel taxonomy={data} filters={filters} />
        </div>
      ) : null}

      <section aria-live="polite" className="flex flex-col gap-3">
        {articles.isPending ? <LoadingState /> : null}
        {articles.isError ? (
          <LoadError
            error={articles.error}
            onRetry={() => void articles.refetch()}
          />
        ) : null}
        {articles.data ? (
          <>
            <p className="text-sm text-muted">
              {strings.explore.resultsFor(articles.data.totalCount)}
            </p>
            {articles.data.items.length === 0 ? (
              <StateView
                status="empty"
                title={strings.explore.empty}
                description={strings.explore.emptyHint}
              />
            ) : (
              <ul className="flex flex-col gap-3">
                {articles.data.items.map((article) => (
                  <li key={article.id}>
                    <ArticleCard article={article} />
                  </li>
                ))}
              </ul>
            )}
            <PagerLinks
              page={articles.data.page}
              totalPages={articles.data.totalPages}
              filters={filters}
            />
          </>
        ) : null}
      </section>
    </AgoraPage>
  );
}

function PagerLinks({
  page,
  totalPages,
  filters,
}: {
  page: number;
  totalPages: number;
  filters: ExploreFilters;
}) {
  const [, setParams] = useSearchParams();
  return (
    <Pager
      page={page}
      totalPages={totalPages}
      onPage={(next) =>
        setParams(
          new URL(
            exploreUrl({ ...filters, pagina: next }),
            window.location.origin,
          ).searchParams,
        )
      }
    />
  );
}
