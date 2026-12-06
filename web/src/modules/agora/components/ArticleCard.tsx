import { MessageCircle } from "lucide-react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import type { ArticleCard as ArticleCardData } from "../api/schemas";
import { formatDate } from "../lib/format";
import { agoraPaths } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";
import { ContentTypeBadge, VideoChip } from "./ContentTypeBadge";
import { SaveButton } from "./SaveButton";
import { SealBar } from "./SealBadge";
import { VideoFacade } from "./VideoFacade";
import { cardClass, flushClass, linkClass, serifClass } from "./styles";

const t = strings.card;
const action =
  "inline-flex min-h-11 items-center gap-1.5 rounded-lg px-3 text-sm font-semibold text-muted hover:bg-accent-soft hover:text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

/** Tarjeta de una pieza en el flujo: autoría, tipo, titular, «En 20 segundos», video, sello, fuentes y acciones. */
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
  return (
    <article className={`${cardClass} ${flushClass} flex flex-col gap-2.5`}>
      <div className="flex items-center gap-2.5">
        <span
          aria-hidden="true"
          className="grid size-10 shrink-0 place-items-center rounded-full bg-accent-soft font-bold text-accent-strong"
        >
          {article.authorName.slice(0, 1).toUpperCase()}
        </span>
        <div className="min-w-0">
          <p className="truncate text-sm font-bold text-fg">
            {article.authorName}
          </p>
          <p className="text-sm text-muted">
            {[
              article.publishedAt ? formatDate(article.publishedAt) : null,
              strings.common.readingMinutes(article.readingMinutes),
              article.categoryName,
            ]
              .filter(Boolean)
              .join(" · ")}
          </p>
        </div>
      </div>
      <div className="flex flex-wrap items-center gap-1.5">
        <ContentTypeBadge type={article.contentType} />
        {article.video ? <VideoChip /> : null}
      </div>
      <Heading className={`${serifClass} text-xl text-fg`}>
        <Link
          to={href}
          className="rounded-md hover:underline focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
        >
          {article.title}
        </Link>
      </Heading>
      <div className="rounded-lg bg-surface-sunken px-3.5 py-2.5">
        <p className="text-xs font-bold text-muted">{t.inTwenty}</p>
        <p className="leading-relaxed text-fg">{article.summary}</p>
      </div>
      {article.video ? (
        <VideoFacade video={{ ...article.video, note: null }} compact />
      ) : null}
      <SealBar seal={article.seal} />
      <p className="text-sm text-muted">
        {t.sources(article.sourceCount)} ·{" "}
        <Link to={href} className={linkClass}>
          {t.howWeKnow}
        </Link>
      </p>
      <div className="flex flex-wrap items-center gap-1 border-t border-line pt-2">
        {auth.status === "anonymous" ? (
          <>
            <span className="text-sm text-muted">{t.toInteract}</span>
            <Link to={`${href}?accion=guardar`} className={action}>
              {t.createAccount}
            </Link>
          </>
        ) : null}
        {canSave ? (
          <SaveButton
            slug={article.slug}
            title={article.title}
            className={action}
          />
        ) : null}
        <Link to={href} className={action}>
          <MessageCircle aria-hidden="true" size={18} />
          {t.share}
        </Link>
      </div>
    </article>
  );
}
