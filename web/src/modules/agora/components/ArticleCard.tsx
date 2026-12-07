import { ArrowRight, Bookmark } from "lucide-react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { loginPath } from "@/core/routes";
import type { ArticleCard as ArticleCardData } from "../api/schemas";
import { formatDate } from "../lib/format";
import { agoraPaths } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";
import { ContentTypeBadge } from "./ContentTypeBadge";
import { FactsRow } from "./FactsRow";
import { SaveButton } from "./SaveButton";
import { SealChip } from "./SealBadge";
import { ShareButton } from "./ShareButton";
import { SummaryBlock } from "./SummaryBlock";
import { VideoFacade } from "./VideoFacade";
import {
  cardAction,
  cardClass,
  cardTitleText,
  flushClass,
  focusRing,
  quietLinkClass,
  titleClass,
} from "./styles";

const t = strings.card;

/**
 * Tarjeta de una pieza en el flujo, compacta: autoría con el sello y las fuentes arriba a la derecha, el tipo como
 * etiqueta mínima al final de la línea de fecha y tema, titular, «En 20 segundos» (plegado si hay video), video o datos
 * clave, y abajo una franja baja con guardar, compartir y «ver cómo lo sabemos». El video no lleva etiqueta: se ve.
 */
export function ArticleCard({
  article,
  headingLevel = "h3",
}: {
  article: ArticleCardData;
  headingLevel?: "h2" | "h3";
}) {
  const Heading = headingLevel;
  const auth = useAuth();
  const href = agoraPaths.article(article.slug);
  const canSave =
    auth.status === "authenticated" &&
    auth.hasPermission(agoraPermissions.saved);
  const facts = article.facts ?? [];

  return (
    <article className={`${cardClass} ${flushClass} flex flex-col gap-2.5`}>
      <header className="flex items-start gap-2.5">
        <span
          aria-hidden="true"
          className="grid size-9 shrink-0 place-items-center rounded-full bg-accent-soft text-sm font-bold text-accent-strong"
        >
          {article.authorName.slice(0, 1).toUpperCase()}
        </span>
        <div className="min-w-0 flex-1">
          <p className="truncate text-sm font-bold text-fg">
            {article.authorName}
          </p>
          <p className="text-xs text-muted">
            {[
              article.publishedAt ? formatDate(article.publishedAt) : null,
              t.minutes(article.readingMinutes),
              article.categoryName,
            ]
              .filter(Boolean)
              .join(" · ")}{" "}
            <span className="ml-0.5 align-middle whitespace-nowrap">
              <ContentTypeBadge type={article.contentType} size="mini" />
            </span>
          </p>
        </div>
        <div className="flex shrink-0 flex-col items-end gap-1 sm:flex-row sm:items-center sm:gap-2.5">
          <SealChip seal={article.seal} />
          <Link to={href} className={`${quietLinkClass} text-xs`}>
            {t.sources(article.sourceCount)}
          </Link>
        </div>
      </header>

      <Heading className={`${titleClass} ${cardTitleText}`}>
        <Link to={href} className={`rounded-md hover:underline ${focusRing}`}>
          {article.title}
        </Link>
      </Heading>

      <SummaryBlock
        summary={article.summary}
        collapsible={Boolean(article.video)}
        href={href}
      />

      {article.video ? (
        <VideoFacade video={{ ...article.video, note: null }} compact />
      ) : (
        <FactsRow facts={facts} />
      )}

      <footer className="-mt-1 -mb-2.5 flex flex-wrap items-center gap-0.5 border-t border-line pt-1">
        {canSave ? (
          <SaveButton
            slug={article.slug}
            title={article.title}
            className={cardAction}
          />
        ) : null}
        {auth.status === "anonymous" ? (
          <Link to={loginPath(`${href}?accion=guardar`)} className={cardAction}>
            <Bookmark aria-hidden="true" size={16} />
            {t.save}
          </Link>
        ) : null}
        <ShareButton slug={article.slug} title={article.title} />
        <Link
          to={href}
          className={`${quietLinkClass} ml-auto px-2 text-sm max-sm:px-1`}
        >
          {t.howWeKnow}
          <ArrowRight aria-hidden="true" size={14} className="max-sm:hidden" />
        </Link>
      </footer>
    </article>
  );
}
