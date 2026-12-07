import { ExternalLink } from "lucide-react";
import { useState } from "react";
import { StateView, TextField } from "@/core/ui";
import { useNews } from "../api/queries";
import { Chip } from "../components/Chip";
import {
  AgoraPage,
  CalmToggle,
  LoadError,
  LoadingState,
  Pager,
} from "../components/Feedback";
import { Rail } from "../components/Rail";
import { cardClass, quietLinkClass, titleClass } from "../components/styles";
import { formatDateOnly } from "../lib/format";
import { useCalmMode } from "../lib/preferences";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { strings } from "../strings";

/** Actualidad: enlaces a noticias de otros medios con contexto propio. Con el modo calma activo no se muestran. */
export function Component() {
  useDocumentTitle(strings.news.title);
  const [calm] = useCalmMode();
  const [topic, setTopic] = useState("");
  const [page, setPage] = useState(1);
  const news = useNews(calm ? "" : topic, page);

  return (
    <AgoraPage rail={<Rail />}>
      <h1 className="sr-only">{strings.news.title}</h1>

      {calm ? (
        <>
          <StateView
            status="empty"
            title={strings.news.calmTitle}
            description={strings.news.calmDescription}
          />
          <div className="max-w-md">
            <CalmToggle />
          </div>
        </>
      ) : (
        <>
          <div className="max-w-sm">
            <TextField
              label={strings.news.topicLabel}
              value={topic}
              maxLength={80}
              onChange={(event) => {
                setTopic(event.target.value);
                setPage(1);
              }}
            />
          </div>
          {news.isPending ? <LoadingState /> : null}
          {news.isError ? (
            <LoadError error={news.error} onRetry={() => void news.refetch()} />
          ) : null}
          {news.data && news.data.items.length === 0 ? (
            <StateView status="empty" title={strings.news.empty} />
          ) : null}
          {news.data && news.data.items.length > 0 ? (
            <ul className="flex flex-col gap-3">
              {news.data.items.map((item) => (
                <li
                  key={item.id}
                  className={`${cardClass} flex flex-col gap-1.5`}
                >
                  {item.isFeatured || item.topic ? (
                    <div className="flex flex-wrap items-center gap-1.5">
                      {item.isFeatured ? (
                        <Chip tone="accent">{strings.news.featured}</Chip>
                      ) : null}
                      {item.topic ? <Chip>{item.topic}</Chip> : null}
                    </div>
                  ) : null}
                  <h2 className={`${titleClass} text-base`}>{item.headline}</h2>
                  <p className="text-sm leading-relaxed text-fg-secondary">
                    {item.contextNote}
                  </p>
                  <p className="text-xs text-muted">
                    {item.outlet} · {formatDateOnly(item.publishedOn)}
                  </p>
                  <a
                    href={item.url}
                    target="_blank"
                    rel="noopener noreferrer nofollow"
                    className={`${quietLinkClass} w-fit text-sm`}
                  >
                    {strings.news.readAt(item.outlet)}
                    <ExternalLink aria-hidden="true" size={14} />
                  </a>
                </li>
              ))}
            </ul>
          ) : null}
          {news.data ? (
            <Pager
              page={news.data.page}
              totalPages={news.data.totalPages}
              onPage={setPage}
            />
          ) : null}
        </>
      )}
    </AgoraPage>
  );
}
