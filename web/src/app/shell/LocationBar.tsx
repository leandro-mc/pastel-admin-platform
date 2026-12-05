import { ArrowLeft } from "lucide-react";
import { useLocation, useNavigate } from "react-router";
import { routes } from "../routes";
import { shellStrings } from "../strings";
import Breadcrumbs from "./Breadcrumbs";
import type { Crumb } from "./navigation";

/**
 * Barra de ubicación, justo debajo de la barra superior y común a todas las apps: «volver» y, tras un divisor, las migas
 * clicables. Responde «¿dónde estoy y cómo regreso?» (visibilidad del estado del sistema y control del usuario). No se
 * dibuja en el inicio, que es la raíz.
 *
 * «Volver» retrocede en el historial; si la persona llegó directo a esta pantalla (enlace, recarga), sube un nivel por
 * las migas y, sin nivel superior, va al inicio.
 */
export default function LocationBar({ trail }: { trail: readonly Crumb[] }) {
  const navigate = useNavigate();
  const { pathname, key } = useLocation();
  if (pathname === routes.home) return null;

  const parent = trail.length > 1 ? trail[trail.length - 2].to : undefined;
  const goBack = () =>
    void (key !== "default" ? navigate(-1) : navigate(parent ?? routes.home));

  return (
    <div className="shell-locbar">
      <button
        type="button"
        className="shell-back"
        onClick={goBack}
        aria-label={shellStrings.back}
        title={shellStrings.back}
      >
        <ArrowLeft aria-hidden="true" className="size-5" />
      </button>
      {trail.length > 0 ? (
        <>
          <span aria-hidden="true" className="shell-locbar-divider" />
          <Breadcrumbs trail={trail} />
        </>
      ) : null}
    </div>
  );
}
