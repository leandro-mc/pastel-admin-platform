import { useAuth } from "@/core/auth";
import { identityPermissions } from "../paths";
import { OverviewPanel } from "./OverviewPanel";
import { Component as SettingsIndex } from "./SettingsIndex";

/**
 * Raíz de Workspace (`/configuracion`). Con `settings.overview.read` es el Panel de estado real; sin ese permiso
 * (cuentas que solo administran una parte) se conserva la bienvenida con sus accesos.
 */
export function Component() {
  const { hasPermission } = useAuth();
  return hasPermission(identityPermissions.overviewRead) ? (
    <OverviewPanel />
  ) : (
    <SettingsIndex />
  );
}
