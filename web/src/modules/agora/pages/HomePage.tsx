import { useAuth } from "@/core/auth";
import type { FeedFilters } from "../api/keys";
import { HOME_SEED, useFeed, useHome } from "../api/queries";
import { AgoraPage, LoadError, LoadingState } from "../components/Feedback";
import { HomeView } from "../components/HomeView";
import { Rail } from "../components/Rail";
import { useLocalFollows } from "../lib/preferences";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { usePageScroll } from "../lib/usePageScroll";
import { strings } from "../strings";

const everything: FeedFilters = { category: "", series: "", tag: "", q: "" };

/**
 * Inicio público de Ágora: un flujo por tandas que mezcla lo nuevo (otro orden al recargar) y deja al final lo ya leído. Al volver de
 * una pieza sigue igual y donde se dejó.
 */
export function Component() {
  useDocumentTitle(strings.nav.home);
  const auth = useAuth();
  const [localFollows] = useLocalFollows();
  const home = useHome();
  // Mientras se sabe si hay sesión no se pide nada: evita pedir el flujo dos veces con órdenes distintos.
  const waiting = auth.status === "loading";
  const feed = useFeed(
    everything,
    {
      seed: HOME_SEED,
      viewer: auth.user?.id ?? "",
      topics: auth.user ? "" : localFollows.join(","),
    },
    { enabled: !waiting },
  );
  usePageScroll(
    (!waiting && Boolean(home.data && feed.data)) ||
      home.isError ||
      feed.isError,
  );
  const failed = home.error ?? (feed.isError ? feed.error : null);

  return (
    <AgoraPage rail={<Rail />}>
      {home.isPending || feed.isPending || waiting ? <LoadingState /> : null}
      {failed ? (
        <LoadError
          error={failed}
          onRetry={() => {
            void home.refetch();
            void feed.refetch();
          }}
        />
      ) : null}
      {home.data && feed.data && !waiting ? (
        <HomeView
          data={home.data}
          items={feed.data.pages.flatMap((page) => page.items)}
          more={feed}
        />
      ) : null}
    </AgoraPage>
  );
}
