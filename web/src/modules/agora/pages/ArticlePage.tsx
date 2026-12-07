import { ExternalLink, PencilLine } from "lucide-react";
import { Link, useParams } from "react-router";
import { isApiError } from "@/core/api";
import { useAuth } from "@/core/auth";
import { useCrumbLabel } from "@/core/crumbs";
import { StateView } from "@/core/ui";
import { secondaryButton } from "@/core/ui/styles";
import { useArticle } from "../api/queries";
import type { ArticleDetail } from "../api/schemas";
import { ArticleActions } from "../components/ArticleActions";
import { Chip } from "../components/Chip";
import { ContentTypeBadge, VideoChip } from "../components/ContentTypeBadge";
import { FactsRow } from "../components/FactsRow";
import { AgoraPage, LoadError, LoadingState } from "../components/Feedback";
import { Rail } from "../components/Rail";
import { SealChip, SealExplanation } from "../components/SealBadge";
import { SummaryBlock } from "../components/SummaryBlock";
import { VideoFacade } from "../components/VideoFacade";
import {
  bodyText,
  cardClass,
  chipClass,
  flushClass,
  focusRing,
  linkClass,
  pageTitleText,
  quietLinkClass,
  titleClass,
} from "../components/styles";
import { MarkdownView } from "../lib/MarkdownView";
import { formatDate, formatDateOnly } from "../lib/format";
import { scrollToSection } from "../lib/scrollToSection";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { usePageScroll } from "../lib/usePageScroll";
import { useReadingMark } from "../lib/useReadingMark";
import { agoraPaths, exploreUrl } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";

const h2 = "text-base font-bold text-fg";
const section = "flex scroll-mt-4 flex-col gap-2 focus:outline-none";
const topicLink = `${chipClass} text-accent-strong hover:bg-accent-soft ${focusRing}`;

/** Pieza completa: encabezado como el de la tarjeta, «En 20 segundos», qué se sabe y qué no, fuentes, correcciones y cómo se sabe. */
export function Component() {
  const { slug = "" } = useParams();
  const query = useArticle(slug);
  useDocumentTitle(strings.article.tabTitle);
  useCrumbLabel(query.data?.card.title);
  // Una pieza abre arriba; con «atrás» desde otra pantalla vuelve al párrafo donde se dejó.
  usePageScroll(!query.isPending);
  // Con sesión, tras un rato de lectura la pieza baja al final de su inicio (no se le repite).
  const auth = useAuth();
  useReadingMark(
    slug,
    query.data !== undefined &&
      auth.status === "authenticated" &&
      auth.hasPermission(agoraPermissions.saved),
  );

  return (
    <AgoraPage rail={<Rail />}>
      {query.isPending ? <LoadingState /> : null}
      {query.isError ? (
        isApiError(query.error) && query.error.isNotFound ? (
          <StateView
            status="empty"
            title={strings.article.notFoundTitle}
            description={strings.article.notFoundDescription}
            action={
              <Link to={agoraPaths.explore} className={secondaryButton}>
                {strings.nav.explore}
              </Link>
            }
          />
        ) : (
          <LoadError error={query.error} onRetry={() => void query.refetch()} />
        )
      ) : null}
      {query.data ? <ArticleView article={query.data} /> : null}
    </AgoraPage>
  );
}

function ArticleView({ article }: { article: ArticleDetail }) {
  const { card } = article;
  const facts = card.facts ?? [];
  const blocks = [
    { id: "known", title: strings.article.known, text: article.knownText },
    {
      id: "unknown",
      title: strings.article.unknown,
      text: article.unknownText,
    },
    { id: "why", title: strings.article.why, text: article.whyItMatters },
  ].filter((block) => block.text);

  return (
    <article
      className={`${cardClass} ${flushClass} flex flex-col gap-3 sm:p-5`}
    >
      <header className="flex flex-col gap-2.5">
        <div className="flex items-start gap-2.5">
          <span
            aria-hidden="true"
            className="grid size-9 shrink-0 place-items-center rounded-full bg-accent-soft text-sm font-bold text-accent-strong"
          >
            {card.authorName.slice(0, 1).toUpperCase()}
          </span>
          <div className="min-w-0 flex-1">
            <p className="truncate text-sm font-bold text-fg">
              {card.authorName}
            </p>
            <p className="text-xs text-muted">
              {[
                card.publishedAt ? formatDate(card.publishedAt) : null,
                strings.common.updated(formatDate(article.updatedAt)),
                strings.card.minutes(card.readingMinutes),
                article.periodLabel,
              ]
                .filter(Boolean)
                .join(" · ")}
            </p>
          </div>
          <div className="flex shrink-0 flex-col items-end gap-1 sm:flex-row sm:items-center sm:gap-2.5">
            <SealChip seal={card.seal} />
            <a
              href="#art-sources"
              onClick={scrollToSection("art-sources")}
              className={`${quietLinkClass} text-xs`}
            >
              {strings.card.sources(card.sourceCount)}
            </a>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          <ContentTypeBadge type={card.contentType} />
          {article.video ? <VideoChip /> : null}
          <Link
            to={exploreUrl({ categoria: card.categorySlug })}
            className={topicLink}
          >
            {card.categoryName}
          </Link>
          {card.seriesName && card.seriesSlug ? (
            <Link
              to={exploreUrl({ serie: card.seriesSlug })}
              className={topicLink}
            >
              {strings.article.seriesPart(card.seriesName, card.seriesOrder)}
            </Link>
          ) : null}
        </div>

        <h1 className={`${titleClass} ${pageTitleText}`}>{card.title}</h1>
      </header>

      <SummaryBlock
        summary={card.summary}
        collapsible={Boolean(article.video)}
      />

      {article.video ? (
        <section aria-label={strings.article.video}>
          <VideoFacade video={article.video} />
        </section>
      ) : null}

      <FactsRow facts={facts} />

      {article.corrections.length > 0 ? (
        <section
          aria-labelledby="art-corrections"
          className="flex flex-col gap-2 rounded-lg border border-line bg-surface-sunken p-3.5"
        >
          <h2
            id="art-corrections"
            className={`${h2} flex items-center gap-1.5`}
          >
            <PencilLine aria-hidden="true" size={16} className="text-muted" />
            {strings.article.corrections}
          </h2>
          <ul className="flex flex-col gap-1.5">
            {article.corrections.map((correction) => (
              <li
                key={correction.id}
                className="text-sm leading-relaxed text-fg"
              >
                <span className="font-semibold">
                  {strings.article.correctedOn(
                    formatDate(correction.correctedAt),
                  )}
                  .
                </span>{" "}
                {correction.text}
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {blocks.length > 0 ? (
        <div className="flex flex-col gap-2">
          {blocks.map((block) => (
            <section
              key={block.id}
              aria-labelledby={`art-${block.id}`}
              className="flex flex-col gap-0.5 border-l-4 border-line pl-3"
            >
              <h2 id={`art-${block.id}`} className={h2}>
                {block.title}
              </h2>
              <p className={`${bodyText} text-fg-secondary`}>{block.text}</p>
            </section>
          ))}
        </div>
      ) : null}

      {article.body.trim() !== "" ? (
        <section aria-labelledby="art-body" className="flex flex-col gap-2">
          <h2 id="art-body" className={h2}>
            {strings.article.body}
          </h2>
          <MarkdownView source={article.body} />
        </section>
      ) : null}

      <section
        id="art-sources"
        tabIndex={-1}
        aria-labelledby="art-sources-title"
        className={section}
      >
        <h2 id="art-sources-title" className={h2}>
          {strings.article.sources}
        </h2>
        {article.sources.length === 0 ? (
          <p className={`${bodyText} text-fg-secondary`}>
            {strings.article.sourcesMissing}
          </p>
        ) : (
          <ol className="flex flex-col">
            {article.sources.map((source) => (
              <li
                key={`${source.url}-${source.title}`}
                className={`border-t border-line py-2 ${bodyText} text-fg`}
              >
                <a
                  href={source.url}
                  target="_blank"
                  rel="noopener noreferrer nofollow"
                  className={`${linkClass} inline-flex items-center gap-1`}
                >
                  {source.title}
                  <ExternalLink aria-hidden="true" size={14} />
                  <span className="sr-only">{strings.article.openSource}</span>
                </a>
                <span className="ml-2 align-middle">
                  <Chip>{strings.article.sourceKinds[source.kind]}</Chip>
                </span>
                <p className="text-sm text-muted">
                  {[source.author, formatDateOnly(source.publishedOn)]
                    .filter(Boolean)
                    .join(" · ")}
                </p>
                {source.contextNote ? (
                  <p className="text-sm text-fg-secondary">
                    {source.contextNote}
                  </p>
                ) : null}
              </li>
            ))}
          </ol>
        )}
      </section>

      <section
        id="art-how"
        tabIndex={-1}
        aria-labelledby="art-how-title"
        className={section}
      >
        <h2 id="art-how-title" className={h2}>
          {strings.article.howWeKnow}
        </h2>
        <SealExplanation seal={card.seal} />
        {article.verifications.length > 0 ? (
          <ul className="flex flex-col gap-2.5">
            {article.verifications.map((verification) => (
              <li
                key={verification.id}
                className="flex flex-col gap-1 border-t border-line pt-2.5"
              >
                <p className="text-sm font-semibold text-fg">
                  {strings.article.verificationBy(
                    verification.reviewerName,
                    formatDate(verification.verifiedAt),
                  )}
                  {verification.isCurrent ? null : (
                    <span className="ml-2 font-normal text-muted">
                      ({strings.article.previousVersion})
                    </span>
                  )}
                </p>
                <p className="text-sm text-fg-secondary">
                  <span className="font-semibold">
                    {strings.article.scope}:
                  </span>{" "}
                  {verification.scope}
                </p>
                {verification.note ? (
                  <p className="text-sm text-fg-secondary">
                    <span className="font-semibold">
                      {strings.article.note}:
                    </span>{" "}
                    {verification.note}
                  </p>
                ) : null}
              </li>
            ))}
          </ul>
        ) : null}
        <p className="text-sm">
          <Link to={agoraPaths.standards} className={linkClass}>
            {strings.article.standardsLink}
          </Link>
        </p>
      </section>

      {article.tags.length > 0 ? (
        <section
          aria-label={strings.article.tagsLabel}
          className="flex flex-wrap items-center gap-1.5"
        >
          <span className="text-xs font-semibold text-muted">
            {strings.article.tagsLabel}:
          </span>
          {article.tags.map((tag) => (
            <Link
              key={tag}
              to={exploreUrl({ q: tag })}
              className={`inline-flex min-h-8 items-center rounded-full border border-line bg-surface-sunken px-2.5 text-xs font-medium text-fg-secondary hover:bg-accent-soft pointer-coarse:min-h-11 ${focusRing}`}
            >
              {tag}
            </Link>
          ))}
        </section>
      ) : null}

      <ArticleActions article={article} />
    </article>
  );
}
