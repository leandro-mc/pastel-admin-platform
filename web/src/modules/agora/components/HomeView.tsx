import { ArrowRight, ChevronDown, Clock3 } from "lucide-react";
import { Fragment, useState } from "react";
import { Link, useNavigate } from "react-router";
import { StateView } from "@/core/ui";
import { secondaryButton } from "@/core/ui/styles";
import type { ArticleCard, Home } from "../api/schemas";
import { agoraPaths, exploreUrl } from "../paths";
import { strings } from "../strings";
import { ArticleCard as ArticleCardView } from "./ArticleCard";
import { ContentTypeBadge } from "./ContentTypeBadge";
import { FeedMore, type FeedControl } from "./FeedMore";
import { SealChip } from "./SealBadge";
import { SearchBox } from "./SearchBox";
import { cardClass, flushClass, focusRing, titleClass } from "./styles";

/** Posición del flujo en la que aparece «Hoy en 5 minutos»: no es lo primero que se ve. */
const PICKS_AFTER = 2;

/** «Hoy en 5 minutos» plegado: se abre solo si la persona quiere. */
function DailyPicks({ data }: { data: Home }) {
  const [open, setOpen] = useState(false);
  return (
    <section
      aria-label={strings.home.eyebrow}
      className={`${cardClass} ${flushClass} py-2.5!`}
    >
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setOpen((v) => !v)}
        className={`flex min-h-10 w-full items-center gap-3 rounded-lg text-left pointer-coarse:min-h-11 ${focusRing}`}
      >
        <span
          aria-hidden="true"
          className="grid size-9 shrink-0 place-items-center rounded-lg bg-accent-soft text-accent-strong"
        >
          <Clock3 size={19} />
        </span>
        <span className="min-w-0 flex-1">
          <span className="block text-sm font-bold text-fg">
            {strings.home.eyebrow}
          </span>
          <span className="block text-xs text-muted">
            {strings.common.pieces(data.dailyPicks.length)} ·{" "}
            {strings.home.totalTime(data.dailyPicksMinutes)}
          </span>
        </span>
        <ChevronDown
          aria-hidden="true"
          size={18}
          className={`shrink-0 text-muted transition-transform ${open ? "rotate-180" : ""}`}
        />
      </button>
      {open ? (
        <ol className="mt-2">
          {data.dailyPicks.map((article) => (
            <li
              key={article.id}
              className="flex flex-col gap-1 border-t border-line py-2.5"
            >
              <Link
                to={agoraPaths.article(article.slug)}
                className="text-sm font-bold text-fg underline-offset-4 hover:underline"
              >
                {article.title}
              </Link>
              <p className="flex flex-wrap items-center gap-1.5 text-xs text-muted">
                {strings.card.minutes(article.readingMinutes)}
                <ContentTypeBadge type={article.contentType} />
                <SealChip seal={article.seal} />
              </p>
            </li>
          ))}
        </ol>
      ) : null}
    </section>
  );
}

/**
 * Inicio como un flujo de publicaciones: búsqueda y piezas de la más nueva a la más antigua, con «Hoy en 5 minutos» plegado
 * entre ellas. Las piezas llegan por tandas a medida que la persona baja (`FeedMore`); al terminar lo publicado, un cierre claro.
 */
export function HomeView({
  data,
  items,
  more,
}: {
  data: Home;
  items: ArticleCard[];
  more: FeedControl;
}) {
  const navigate = useNavigate();
  const picksAt = Math.min(PICKS_AFTER, items.length) - 1;

  return (
    <>
      <h1 className="sr-only">{strings.home.title}</h1>
      <SearchBox
        onSearch={(q) => void navigate(exploreUrl({ q: q || undefined }))}
      />

      {items.length === 0 && !more.hasNextPage ? (
        <StateView
          status="empty"
          title={strings.home.emptyTitle}
          description={strings.home.emptyDescription}
        />
      ) : null}

      <div className="flex flex-col gap-2">
        {items.map((article, index) => (
          <Fragment key={article.id}>
            <ArticleCardView article={article} headingLevel="h2" />
            {index === picksAt && data.dailyPicks.length > 0 ? (
              <DailyPicks data={data} />
            ) : null}
          </Fragment>
        ))}
      </div>

      <FeedMore feed={more} loaded={items.length} />

      {!more.hasNextPage && items.length > 0 ? (
        <section
          aria-labelledby="agora-end"
          className="flex flex-col items-center gap-2 py-6 text-center"
        >
          <h2 id="agora-end" className={`${titleClass} text-lg`}>
            {strings.home.endTitle}
          </h2>
          <p className="text-muted">{strings.rail.endShort}</p>
          <p className="max-w-md text-xs text-muted">
            {strings.home.orderNote}
          </p>
          <Link to={agoraPaths.explore} className={secondaryButton}>
            {strings.home.exploreCta}
            <ArrowRight aria-hidden="true" size={16} />
          </Link>
        </section>
      ) : null}
    </>
  );
}
