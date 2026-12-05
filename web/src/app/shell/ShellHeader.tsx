import type { ModuleManifest } from "@/core/modules/types";
import LocationBar from "./LocationBar";
import type { Crumb } from "./navigation";
import SimulationBanner from "./SimulationBanner";
import TopBar from "./TopBar";

/** Cabecera fija del shell: barra superior, ubicación (volver y migas) y aviso de vista previa. Una sola pieza pegajosa. */
export default function ShellHeader({
  trail,
  module,
}: {
  trail: readonly Crumb[];
  module: ModuleManifest | null;
}) {
  return (
    <div className="shell-header">
      <TopBar module={module} />
      <LocationBar trail={trail} />
      <SimulationBanner />
    </div>
  );
}
