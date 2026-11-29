import { AgoraPage, LoadError, LoadingState } from "../components/Feedback";
import { HomeView } from "../components/HomeView";
import { useHome } from "../api/queries";
import { Rail } from "../components/Rail";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { strings } from "../strings";

/** Inicio público de Ágora: un flujo de publicaciones con un final claro. */
export function Component() {
  useDocumentTitle(strings.nav.home);
  const home = useHome();

  return (
    <AgoraPage rail={<Rail />}>
      {home.isPending ? <LoadingState /> : null}
      {home.isError ? (
        <LoadError error={home.error} onRetry={() => void home.refetch()} />
      ) : null}
      {home.data ? (
        <HomeView data={home.data} />
      ) : null}
    </AgoraPage>
  );
}
