import { ChevronDown } from "lucide-react";
import { useNavigate } from "react-router";
import { strings } from "../strings";
import { bodyText, focusRing } from "./styles";

const box = "rounded-lg border-l-4 border-line-strong/55 bg-surface-sunken";

/**
 * «En 20 segundos». Con video va plegado (la persona decide si lo abre y la pieza ocupa menos); sin video se muestra
 * siempre. Con `href` (tarjetas del flujo), pulsar el recuadro abre la pieza: es comodidad para el ratón, porque con teclado
 * o lector de pantalla se entra por el titular.
 */
export function SummaryBlock({
  summary,
  collapsible = false,
  href,
}: {
  summary: string;
  collapsible?: boolean;
  href?: string;
}) {
  const navigate = useNavigate();

  if (collapsible) {
    return (
      <details className={`group ${box}`}>
        <summary
          className={`flex min-h-9 cursor-pointer list-none items-center justify-between gap-2 rounded-lg px-3 py-1.5 text-xs font-bold text-muted pointer-coarse:min-h-11 [&::-webkit-details-marker]:hidden ${focusRing}`}
        >
          {strings.card.inTwenty}
          <ChevronDown
            aria-hidden="true"
            size={16}
            className="shrink-0 transition-transform group-open:rotate-180"
          />
        </summary>
        <p className={`px-3 pb-2.5 ${bodyText} text-fg`}>{summary}</p>
      </details>
    );
  }

  return (
    // eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-static-element-interactions -- solo comodidad con el ratón; el titular es la entrada accesible
    <div
      className={`${box} px-3 py-2 ${href ? "hover:bg-accent-subtle cursor-pointer" : ""}`}
      onClick={
        href
          ? () => {
              // Seleccionar texto con el ratón no debe abrir la pieza.
              if (window.getSelection()?.toString()) return;
              void navigate(href);
            }
          : undefined
      }
    >
      <p className="text-xs font-bold text-muted">{strings.card.inTwenty}</p>
      <p className={`${bodyText} text-fg`}>{summary}</p>
    </div>
  );
}
