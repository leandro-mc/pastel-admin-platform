import { Share2 } from "lucide-react";
import { useCopyLink } from "../lib/useCopyLink";
import { strings } from "../strings";
import { subtleAction } from "./styles";

/** «Compartir»: copia el enlace de la pieza. Sirve para cualquier persona, con o sin sesión. */
export function ShareButton({
  slug,
  title,
  className = subtleAction,
}: {
  slug: string;
  title: string;
  className?: string;
}) {
  const copy = useCopyLink(slug);
  return (
    <button
      type="button"
      aria-label={strings.card.shareNamed(title)}
      onClick={() => void copy()}
      className={className}
    >
      <Share2 aria-hidden="true" size={17} />
      {strings.card.share}
    </button>
  );
}
