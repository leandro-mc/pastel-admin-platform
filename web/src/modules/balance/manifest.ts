import { CircleHelp, UserPlus, Users } from "lucide-react";
import type { ModuleManifest } from "@/core/modules/types";
import { BalanceIcon } from "./components/BalanceIcon";
import logoLight from "./assets/balance-logo.svg";
import logoDark from "./assets/balance-logo-dark.svg";
import { strings } from "./strings";

export default {
  code: "balance",
  name: strings.name,
  tagline: strings.tagline,
  icon: BalanceIcon,
  logo: { light: logoLight, dark: logoDark },
  order: 20,
  basePath: "/balance",
  access: "permission",
  requiredPermission: "balance.access",
  nav: [
    {
      label: strings.nav.groups,
      to: "",
      icon: Users,
      alsoActiveOn: ["grupos"],
    },
    { label: strings.nav.join, to: "unirse", icon: UserPlus },
    { label: strings.nav.help, to: "ayuda", icon: CircleHelp },
  ],
  routes: [
    { index: true, lazy: () => import("./pages/GroupsPage") },
    {
      path: "grupos/nuevo",
      crumb: strings.newGroup.title,
      lazy: () => import("./pages/NewGroupPage"),
    },
    {
      path: "unirse",
      crumb: strings.join.title,
      lazy: () => import("./pages/JoinPage"),
    },
    {
      path: "ayuda",
      crumb: strings.help.title,
      lazy: () => import("./pages/HelpPage"),
    },
    {
      path: "grupos/:groupId",
      crumb: strings.group.eyebrow,
      lazy: () => import("./pages/SummaryPage"),
    },
    {
      path: "grupos/:groupId/gastos",
      crumb: strings.tabs.expenses,
      lazy: () => import("./pages/ExpensesPage"),
    },
    {
      path: "grupos/:groupId/saldos",
      lazy: () => import("./pages/RedirectToSummary"),
    },
    {
      path: "grupos/:groupId/liquidar",
      lazy: () => import("./pages/RedirectToSummary"),
    },
    {
      path: "grupos/:groupId/personas",
      crumb: strings.tabs.people,
      lazy: () => import("./pages/PeoplePage"),
    },
    {
      path: "grupos/:groupId/gestion",
      crumb: strings.tabs.sheet,
      lazy: () => import("./pages/SheetPage"),
    },
    {
      path: "grupos/:groupId/ajustes",
      crumb: strings.tabs.settings,
      lazy: () => import("./pages/SettingsPage"),
    },
  ],
} satisfies ModuleManifest;
