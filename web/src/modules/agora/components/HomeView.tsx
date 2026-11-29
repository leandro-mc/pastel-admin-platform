import {
  ArrowRight,
  BookOpenText,
  Coins,
  Landmark,
  Layers,
  Leaf,
  Search,
  ShieldCheck,
} from "lucide-react";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { StateView } from "@/core/ui";
import { secondaryButton } from "@/core/ui/styles";
import type { Home } from "../api/schemas";
import { agoraPaths, exploreUrl } from "../paths";
import { strings } from "../strings";
import { ArticleCard } from "./ArticleCard";
import { ContentTypeBadge } from "./ContentTypeBadge";
import { sealLabel } from "./SealBadge";
import { cardClass, serifClass } from "./styles";

const seriesIcons = [Layers, ShieldCheck, Coins, Landmark, Leaf, BookOpenText];
const sectionTitle = "text-lg font-bold text-fg";

function SearchBox() {
  const navigate = useNavigate();
  const [query, setQuery] = useState("");
  return (
    <form
      role="search"
      className="relative"
      onSubmit={(event) => {
        event.preventDefault();
        void navigate(exploreUrl({ q: query.trim() }));
      }}
    >
      <Search aria-hidden="true" size={18} className="absolute top-1/2 left-4 -translate-y-1/2 text-muted" />
      <input
        type="search"
        aria-label={strings.rail.search}
        placeholder={strings.rail.search}
        value={query}
        onChange={(event) => setQuery(event.target.value)}
        className="min-h-11 w-full rounded-full border border-line bg-surface pr-4 pl-11 text-fg placeholder:text-muted focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
      />
    </form>
  );
}

/**
 * Inicio finito (AG-INI-01) con la forma del prototipo: buscador, series en círculos, «Hoy en 5 minutos», el flujo con tope
 * fijo y un cierre explícito. No hay desplazamiento infinito ni ranking oculto.
 */
export function HomeView({ data, followed }: { data: Home; followed: readonly string[] }) {
  const forYou = data.recent.filter((a) => followed.includes(a.categorySlug));
  const others = data.recent.filter((a) => !followed.includes(a.categorySlug));
  const hasContent = data.dailyPicks.length > 0 || data.recent.length > 0;

  return (
    <>
      <h1 className="sr-only">{strings.home.title}</h1>
      <SearchBox />

      {data.series.length > 0 ? (
        <nav aria-label={strings.rail.series}>
          <ul className="flex gap-3 overflow-x-auto pb-1">
            {data.series.map((series, index) => {
              const Icon = seriesIcons[index % seriesIcons.length] ?? Layers;
              return (
                <li key={series.slug} className="w-22 shrink-0">
                  <Link
                    to={exploreUrl({ serie: series.slug })}
                    className="group flex flex-col items-center gap-1.5 rounded-xl p-1 text-center text-xs font-bold text-fg focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
                  >
                    <span className="grid size-16 place-items-center rounded-full border-3 border-accent bg-accent-soft text-accent-strong group-hover:bg-accent group-hover:text-on-accent">
                      <Icon aria-hidden="true" size={26} />
                    </span>
                    {series.name}
                  </Link>
                </li>
              );
            })}
          </ul>
        </nav>
      ) : null}

      {!hasContent ? (
        <StateView
          status="empty"
          title={strings.home.emptyTitle}
          description={strings.home.emptyDescription}
        />
      ) : null}

      {data.dailyPicks.length > 0 ? (
        <section aria-labelledby="agora-picks" className={`${cardClass} border-l-5 border-l-accent`}>
          <h2 id="agora-picks" className={sectionTitle}>
            {strings.home.eyebrow}
          </h2>
          <p className="mb-1 text-sm text-muted">{strings.home.totalTime(data.dailyPicksMinutes)}</p>
          <ol>
            {data.dailyPicks.map((article) => (
              <li key={article.id} className="flex flex-col gap-1 border-t border-line py-2.5">
                <Link
                  to={agoraPaths.article(article.slug)}
                  className="font-bold text-fg underline-offset-4 hover:underline"
                >
                  {article.title}
                </Link>
                <p className="flex flex-wrap items-center gap-1.5 text-sm text-muted">
                  {strings.card.minutes(article.readingMinutes)}
                  <ContentTypeBadge type={article.contentType} />
                  {sealLabel(article.seal)}
                </p>
              </li>
            ))}
          </ol>
        </section>
      ) : null}

      {forYou.length > 0 ? (
        <section aria-labelledby="agora-for-you" className="flex flex-col gap-3">
          <h2 id="agora-for-you" className={sectionTitle}>
            {strings.home.forYouTitle}
          </h2>
          {forYou.map((article) => (
            <ArticleCard key={article.id} article={article} />
          ))}
        </section>
      ) : null}

      {others.length > 0 ? (
        <section aria-labelledby="agora-recent" className="flex flex-col gap-3">
          <h2 id="agora-recent" className="sr-only">
            {strings.home.recentTitle}
          </h2>
          {others.map((article) => (
            <ArticleCard key={article.id} article={article} />
          ))}
        </section>
      ) : null}

      <section aria-labelledby="agora-end" className="flex flex-col items-center gap-2 py-6 text-center">
        <h2 id="agora-end" className={`${serifClass} text-xl text-fg`}>
          {strings.home.endTitle}
        </h2>
        <p className="text-muted">{strings.rail.endShort}</p>
        <Link to={agoraPaths.explore} className={secondaryButton}>
          {strings.home.exploreCta}
          <ArrowRight aria-hidden="true" size={16} />
        </Link>
      </section>
    </>
  );
}
