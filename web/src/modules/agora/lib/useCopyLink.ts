import { useNotify } from "@/core/notifications";
import { shareUrl } from "../paths";
import { strings } from "../strings";

/** Copia al portapapeles el enlace para compartir una pieza (el que lleva su vista previa) y avisa del resultado. */
export function useCopyLink(slug: string) {
  const notify = useNotify();
  return async () => {
    try {
      await navigator.clipboard.writeText(
        shareUrl(slug, window.location.origin),
      );
      notify(strings.article.linkCopied);
    } catch {
      notify(strings.article.linkCopyFailed, "error");
    }
  };
}
