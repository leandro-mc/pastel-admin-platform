import { useEffect } from "react";
import { Link, useSearchParams } from "react-router";
import { StateView } from "@/core/ui";
import { primaryButton } from "@/core/ui/styles";
import { useAuth } from "@/core/auth";
import { loginPath } from "@/core/routes";
import { useSaved } from "../api/queries";
import { ArticleCard } from "../components/ArticleCard";
import {
  AgoraPage,
  LoadError,
  LoadingState,
  Pager,
} from "../components/Feedback";
import { Note } from "../components/Note";
import { Rail } from "../components/Rail";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { usePageScroll } from "../lib/usePageScroll";
import { agoraPaths } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";

/**
 * Guardados de la persona con sesión, en páginas de 10. La página vive en la dirección (`?pagina=`), así que al volver de una pieza
 * se regresa a la misma página y al mismo lugar. Una persona anónima ve cómo iniciar sesión.
 */
export function Component() {
  useDocumentTitle(strings.saved.title);
  const auth = useAuth();
  const [params, setParams] = useSearchParams();
  const page = Math.max(
    1,
    Number.parseInt(params.get("pagina") ?? "1", 10) || 1,
  );
  const setPage = (next: number, replace = false) =>
    setParams(next > 1 ? { pagina: String(next) } : {}, { replace });
  const allowed =
    auth.status === "authenticated" &&
    auth.hasPermission(agoraPermissions.saved);
  const saved = useSaved(page, { enabled: allowed });
  usePageScroll(
    saved.data !== undefined ||
      saved.isError ||
      (auth.status !== "loading" && !allowed),
  );
  // Quitar la última pieza de una página deja esa página vacía: se vuelve a la anterior (sin sumar otra entrada al historial).
  useEffect(() => {
    if (page > 1 && saved.data && saved.data.items.length === 0)
      setPage(page - 1, true);
  });

  return (
    <AgoraPage rail={<Rail />}>
      <h1 className="sr-only">{strings.saved.title}</h1>

      {auth.status === "loading" ? <LoadingState /> : null}

      {auth.status === "anonymous" ? (
        <StateView
          status="empty"
          title={strings.saved.loginTitle}
          description={strings.saved.loginDescription}
          action={
            <Link to={loginPath(agoraPaths.saved)} className={primaryButton}>
              {strings.common.signIn}
            </Link>
          }
        />
      ) : null}

      {auth.status === "authenticated" && !allowed ? (
        <Note>{strings.common.noPermission}</Note>
      ) : null}

      {allowed && saved.isPending ? <LoadingState /> : null}
      {allowed && saved.isError ? (
        <LoadError error={saved.error} onRetry={() => void saved.refetch()} />
      ) : null}
      {saved.data && saved.data.items.length === 0 ? (
        <StateView
          status="empty"
          title={strings.saved.emptyTitle}
          description={strings.saved.emptyDescription}
        />
      ) : null}
      {saved.data && saved.data.items.length > 0 ? (
        <ul className="flex flex-col gap-2">
          {saved.data.items.map((article) => (
            <li key={article.id}>
              <ArticleCard article={article} />
            </li>
          ))}
        </ul>
      ) : null}
      {saved.data ? (
        <Pager
          page={saved.data.page}
          totalPages={saved.data.totalPages}
          onPage={setPage}
        />
      ) : null}
    </AgoraPage>
  );
}
