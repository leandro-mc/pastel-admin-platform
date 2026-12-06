import { ArrowLeft } from "lucide-react";
import { shellStrings } from "../strings";
import type { BackNavigation } from "./useBackNavigation";

/** Flecha de «volver». Dos sitios la dibujan (barra superior en teléfono, barra de ubicación en el resto); la oculta el CSS. */
export default function BackButton({
  back,
  className,
}: {
  back: BackNavigation;
  className: string;
}) {
  if (!back.visible) return null;
  return (
    <button
      type="button"
      className={className}
      onClick={back.go}
      aria-label={shellStrings.back}
      title={shellStrings.back}
    >
      <ArrowLeft aria-hidden="true" className="size-5" />
    </button>
  );
}
