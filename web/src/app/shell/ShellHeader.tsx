import type { ModuleManifest } from "@/core/modules/types";
import SimulationBanner from "./SimulationBanner";
import TopBar from "./TopBar";
import type { BackNavigation } from "./useBackNavigation";

/** Cabecera fija del shell: barra superior y aviso de vista previa. Una sola pieza pegajosa. */
export default function ShellHeader({
  module,
  back,
}: {
  module: ModuleManifest | null;
  back: BackNavigation;
}) {
  return (
    <div className="shell-header">
      <TopBar module={module} back={back} />
      <SimulationBanner />
    </div>
  );
}
