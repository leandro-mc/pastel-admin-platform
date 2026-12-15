import { routes } from "@/core/routes";
import { identityPermissions, settingsPaths } from "../paths";
import { securityStrings } from "./securityStrings";

export type PostureLink = { to: string; label: string };

/**
 * Destino de la acción de una verificación. El servidor envía una clave simbólica (nunca una ruta); aquí se traduce a la
 * pantalla y se omite si la persona no tiene permiso para verla (el servidor igualmente autoriza cada pantalla).
 */
export function postureLink(
  key: string | null,
  hasPermission: (code: string) => boolean,
): PostureLink | null {
  if (!key) return null;
  const label = securityStrings.security.posture.links[key];
  if (!label) return null;
  const audit = hasPermission(identityPermissions.auditRead);
  const security = hasPermission(identityPermissions.securityRead);
  switch (key) {
    case "account.password":
      return { to: routes.password, label };
    case "users":
      return hasPermission(identityPermissions.usersRead)
        ? { to: settingsPaths.users, label }
        : null;
    case "security.accounts":
      return security ? { to: settingsPaths.securityAccounts, label } : null;
    case "security.agents":
      return security ? { to: settingsPaths.securityAgents, label } : null;
    case "audit.session":
      return audit
        ? { to: `${settingsPaths.audit}?category=session`, label }
        : null;
    case "audit.failed-logins":
      return audit
        ? { to: `${settingsPaths.audit}?action=auth.login.failed`, label }
        : null;
    case "audit.privilege":
      return audit
        ? { to: `${settingsPaths.audit}?category=privilege`, label }
        : null;
    default:
      return null;
  }
}
