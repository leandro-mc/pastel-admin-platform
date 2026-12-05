import { Outlet } from "react-router";
import type { ModuleManifest } from "@/core/modules/types";
import { ModuleScopeContext } from "@/core/ui/ModuleScope";

/** Marco del módulo: la navegación compartida vive en RootLayout; el módulo conserva su ámbito visual. */
export default function ModuleLayout({
  manifest,
}: {
  manifest: ModuleManifest;
}) {
  return (
    <div data-module={manifest.code} className="module-route min-w-0">
      <ModuleScopeContext.Provider value={manifest.code}>
        <Outlet />
      </ModuleScopeContext.Provider>
    </div>
  );
}
