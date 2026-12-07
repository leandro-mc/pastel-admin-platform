import type { FeedFilters } from "../api/keys";
import { useFeed, useHome } from "../api/queries";
import { AgoraPage, LoadError, LoadingState } from "../components/Feedback";
import { HomeView } from "../components/HomeView";
import { Rail } from "../components/Rail";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { usePageScroll } from "../lib/usePageScroll";
import { strings } from "../strings";

const everything: FeedFilters = { category: "", series: "", tag: "", q: "" };

/** Inicio público de Ágora: un flujo de publicaciones por tandas que, al volver de una pieza, sigue donde se dejó. */
export function Component() {
  useDocumentTitle(strings.nav.home);
  const home = useHome();
  const feed = useFeed(everything);
  usePageScroll(
    Boolean(home.data && feed.data) || home.isError || feed.isError,
  );
  const failed = home.error ?? (feed.isError ? feed.error : null);

  return (
    <AgoraPage rail={<Rail />}>
      {home.isPending || feed.isPending ? <LoadingState /> : null}
      {failed ? (
        <LoadError
          error={failed}
          onRetry={() => {
            void home.refetch();
            void feed.refetch();
          }}
        />
      ) : null}
      {home.data && feed.data ? (
        <HomeView
          data={home.data}
          items={feed.data.pages.flatMap((page) => page.items)}
          more={feed}
        />
      ) : null}
    </AgoraPage>
  );
}
