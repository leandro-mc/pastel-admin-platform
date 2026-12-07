import { useEffect, useRef } from "react";
import { Button } from "@/core/ui";
import { strings } from "../strings";
import { compactButton } from "./styles";

/** Lo que necesita el final del flujo de una consulta por tandas (`useFeed`). */
export type FeedControl = {
  hasNextPage: boolean;
  isFetchingNextPage: boolean;
  isFetchNextPageError: boolean;
  fetchNextPage: () => unknown;
};

/** Distancia al final a la que se pide la siguiente tanda: llega antes de que la persona se quede sin nada que leer. */
const AHEAD = "900px 0px";

/**
 * Final del flujo: pide la siguiente tanda cuando la persona se acerca (sin cargar todo de golpe) y deja el botón «Cargar más»
 * para el teclado, los lectores de pantalla o si el navegador no avisa. Nunca pide dos tandas a la vez.
 */
export function FeedMore({
  feed,
  loaded,
}: {
  feed: FeedControl;
  /** Piezas ya mostradas: al cambiar, se vuelve a mirar si el final sigue a la vista (tandas cortas). */
  loaded: number;
}) {
  const sentinel = useRef<HTMLDivElement>(null);
  const {
    hasNextPage,
    isFetchingNextPage,
    isFetchNextPageError,
    fetchNextPage,
  } = feed;

  useEffect(() => {
    const node = sentinel.current;
    if (
      !node ||
      !hasNextPage ||
      isFetchingNextPage ||
      isFetchNextPageError ||
      typeof IntersectionObserver === "undefined"
    )
      return;
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          observer.disconnect();
          void fetchNextPage();
        }
      },
      { rootMargin: AHEAD },
    );
    observer.observe(node);
    return () => observer.disconnect();
  }, [
    hasNextPage,
    isFetchingNextPage,
    isFetchNextPageError,
    fetchNextPage,
    loaded,
  ]);

  if (!hasNextPage) return null;

  return (
    <div
      ref={sentinel}
      className="flex flex-col items-center gap-2 py-4 text-center"
    >
      {isFetchNextPageError ? (
        <p className="text-sm text-fg-secondary">
          {strings.feed.loadMoreError}
        </p>
      ) : null}
      {isFetchingNextPage ? (
        <p role="status" className="text-sm text-muted">
          {strings.feed.loadingMore}
        </p>
      ) : (
        <Button
          variant="secondary"
          className={compactButton}
          onClick={() => void fetchNextPage()}
        >
          {isFetchNextPageError ? strings.common.retry : strings.feed.loadMore}
        </Button>
      )}
    </div>
  );
}
