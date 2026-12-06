import BackButton from "./BackButton";
import Breadcrumbs from "./Breadcrumbs";
import type { Crumb } from "./navigation";
import type { BackNavigation } from "./useBackNavigation";

/**
 * Barra de ubicación, al inicio del contenido y común a todas las apps: «volver» y, tras un divisor, las migas
 * clicables. Responde «¿dónde estoy y cómo regreso?». No es fija (orienta al llegar, no mientras se lee) y se dibuja
 * solo donde hay algo a donde volver; en el teléfono la flecha pasa a la barra superior y la franja se oculta.
 */
export default function LocationBar({
  trail,
  back,
}: {
  trail: readonly Crumb[];
  back: BackNavigation;
}) {
  if (!back.visible) return null;
  return (
    <div className="shell-locbar">
      <BackButton back={back} className="shell-back" />
      {trail.length > 0 ? (
        <>
          <span aria-hidden="true" className="shell-locbar-divider" />
          <Breadcrumbs trail={trail} />
        </>
      ) : null}
    </div>
  );
}
