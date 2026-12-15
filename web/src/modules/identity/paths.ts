import { routes } from "@/core/routes";

/** Rutas de Configuración (módulo Identity). Las pestañas y los editores son rutas reales: se pueden enlazar y recargar. */
export const settingsPaths = {
  root: routes.settings,
  users: `${routes.settings}/usuarios`,
  roles: `${routes.settings}/roles`,
  modules: `${routes.settings}/modulos`,
  security: `${routes.settings}/seguridad`,
  securitySessions: `${routes.settings}/seguridad/sesiones`,
  securityAgents: `${routes.settings}/seguridad/agentes`,
  securityAccounts: `${routes.settings}/seguridad/cuentas`,
  audit: `${routes.settings}/auditoria`,
  backups: `${routes.settings}/respaldos`,
  storage: `${routes.settings}/almacenamiento`,
  userAccess: (userId: string) =>
    `${routes.settings}/accesos/usuario/${userId}`,
  roleAccess: (roleId: string) => `${routes.settings}/accesos/rol/${roleId}`,
} as const;

/** Términos y condiciones: página pública, sin sesión (`pages/TermsPage.tsx`). */
export const termsPath = "/terminos";

/** Recuperación de contraseña: piden el enlace (`/olvide-contrasena`) y lo usan (`/restablecer-contrasena#<enlace>`). Públicas, sin sesión. */
export const forgotPasswordPath = "/olvide-contrasena";
export const resetPasswordPath = "/restablecer-contrasena";

/** Códigos de permiso que usa la interfaz solo para mostrar u ocultar (la autorización real es del servidor). */
export const identityPermissions = {
  usersRead: "settings.users.read",
  usersCreate: "settings.users.create",
  usersUpdate: "settings.users.update",
  usersLock: "settings.users.lock",
  usersResetPassword: "settings.users.reset_password",
  rolesRead: "settings.roles.read",
  rolesCreate: "settings.roles.create",
  rolesUpdate: "settings.roles.update",
  permissionsRead: "settings.permissions.read",
  modulesRead: "settings.modules.read",
  modulesManage: "settings.modules.manage",
  overviewRead: "settings.overview.read",
  securityRead: "settings.security.read",
  securityManage: "settings.security.manage",
  auditRead: "settings.audit.read",
  workspaceAccess: "platform.workspace.access",
  ownerPrivilege: "platform.owner",
  backupsRead: "platform.backups.read",
  backupsManage: "platform.backups.manage",
  storageRead: "platform.storage.read",
} as const;
