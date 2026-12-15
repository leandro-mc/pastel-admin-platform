import {
  DatabaseBackup,
  HardDrive,
  LayoutDashboard,
  LayoutGrid,
  LockKeyhole,
  ScrollText,
  Settings,
  ShieldCheck,
  Users,
} from "lucide-react";
import type { ModuleManifest } from "@/core/modules/types";
import { routes } from "@/core/routes";
import {
  forgotPasswordPath,
  identityPermissions,
  resetPasswordPath,
  settingsPaths,
  termsPath,
} from "./paths";
import { operationsStrings } from "./settings/operationsStrings";
import { securityStrings } from "./settings/securityStrings";
import { settingsStrings } from "./settings/strings";
import { identityStrings } from "./strings";

const tabs = settingsStrings.tabs;
const operationsTabs = operationsStrings.tabs;

/**
 * Módulo de plataforma Identity: Configuración (`/configuracion/*`) y las pantallas de acceso que usa todo el shell
 * (`/ingresar`, `/cuenta`, `/cuenta/contrasena`, `/cuenta/correo`). Siempre se incluye en el paquete.
 */
export default {
  code: "identity",
  name: identityStrings.module.name,
  tagline: identityStrings.module.tagline,
  icon: Settings,
  // La marca propia de Pastel: Workspace no es una app de producto y no tiene un logo de color propio.
  logo: { light: "/pastel-icono-128.png", dark: "/pastel-icono-128.png" },
  order: 900,
  basePath: settingsPaths.root,
  access: "permission",
  // Solo cuentas con el permiso explícito de Workspace entran al espacio global; cada pestaña exige el suyo.
  requiredAnyPermission: [identityPermissions.workspaceAccess],
  nav: [
    {
      label: securityStrings.nav.overview,
      to: "",
      icon: LayoutDashboard,
      requiredPermission: identityPermissions.overviewRead,
    },
    {
      label: tabs.users,
      to: "usuarios",
      icon: Users,
      requiredPermission: identityPermissions.usersRead,
      // La raíz de Configuración y el editor de accesos de una persona cuelgan de esta sección.
      alsoActiveOn: ["", "accesos/usuario"],
    },
    {
      label: tabs.roles,
      to: "roles",
      icon: ShieldCheck,
      requiredPermission: identityPermissions.rolesRead,
      alsoActiveOn: ["accesos/rol"],
    },
    {
      label: tabs.modules,
      to: "modulos",
      icon: LayoutGrid,
      requiredPermission: identityPermissions.modulesRead,
    },
    {
      label: securityStrings.nav.security,
      to: "seguridad",
      icon: LockKeyhole,
      requiredPermission: identityPermissions.securityRead,
    },
    {
      label: tabs.audit,
      to: "auditoria",
      icon: ScrollText,
      requiredPermission: identityPermissions.auditRead,
    },
    {
      label: operationsTabs.backups,
      to: "respaldos",
      icon: DatabaseBackup,
      requiredPermission: identityPermissions.backupsRead,
    },
    {
      label: operationsTabs.storage,
      to: "almacenamiento",
      icon: HardDrive,
      requiredPermission: identityPermissions.storageRead,
    },
  ],
  routes: [
    { index: true, lazy: () => import("./settings/OverviewPage") },
    {
      path: "usuarios",
      crumb: tabs.users,
      lazy: () => import("./settings/UsersPage"),
    },
    {
      path: "roles",
      crumb: tabs.roles,
      lazy: () => import("./settings/RolesPage"),
    },
    {
      path: "modulos",
      crumb: tabs.modules,
      lazy: () => import("./settings/ModulesPage"),
    },
    {
      path: "auditoria",
      crumb: tabs.audit,
      lazy: () => import("./settings/AuditPage"),
    },
    {
      path: "seguridad",
      crumb: securityStrings.nav.security,
      lazy: () => import("./settings/PosturePage"),
    },
    {
      path: "seguridad/sesiones",
      crumb: securityStrings.nav.sessions,
      lazy: () => import("./settings/SessionsPage"),
    },
    {
      path: "seguridad/cuentas",
      crumb: securityStrings.nav.accounts,
      lazy: () => import("./settings/AccountsPage"),
    },
    {
      path: "seguridad/agentes",
      crumb: securityStrings.nav.agents,
      lazy: () => import("./settings/AgentsSecurityPage"),
    },
    {
      path: "respaldos",
      crumb: operationsTabs.backups,
      lazy: () => import("./settings/BackupsPage"),
    },
    {
      path: "almacenamiento",
      crumb: operationsTabs.storage,
      lazy: () => import("./settings/StoragePage"),
    },
    {
      path: "accesos/usuario/:userId",
      crumb: settingsStrings.access.crumb,
      lazy: () => import("./settings/UserAccessPage"),
    },
    {
      path: "accesos/rol/:roleId",
      crumb: settingsStrings.access.crumb,
      lazy: () => import("./settings/RoleAccessPage"),
    },
  ],
  platformRoutes: [
    {
      path: routes.login,
      session: false,
      lazy: () => import("./pages/LoginPage"),
    },
    {
      path: forgotPasswordPath,
      session: false,
      lazy: () => import("./pages/ForgotPasswordPage"),
    },
    {
      path: resetPasswordPath,
      session: false,
      lazy: () => import("./pages/ResetPasswordPage"),
    },
    {
      path: termsPath,
      session: false,
      bare: true,
      lazy: () => import("./pages/TermsPage"),
    },
    {
      path: routes.account,
      session: true,
      lazy: () => import("./pages/AccountPage"),
    },
    {
      path: routes.password,
      session: true,
      lazy: () => import("./pages/ChangePasswordPage"),
    },
    {
      path: routes.accountEmail,
      session: true,
      lazy: () => import("./pages/ConfirmEmailPage"),
    },
    {
      path: routes.agents,
      session: true,
      lazy: () => import("./agents/AgentsPage"),
    },
    {
      path: routes.agentsAuthorize,
      session: true,
      lazy: () => import("./agents/AuthorizePage"),
    },
  ],
} satisfies ModuleManifest;
