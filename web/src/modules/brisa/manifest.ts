import {
  Calendar,
  CalendarClock,
  CalendarDays,
  Clock,
  Settings,
  Upload,
} from "lucide-react";
import type { ModuleManifest } from "@/core/modules/types";
import { BrisaIcon } from "./components/BrisaIcon";
import logoLight from "./assets/brisa-logo.svg";
import logoDark from "./assets/brisa-logo-dark.svg";
import { strings } from "./strings";

export default {
  code: "brisa",
  name: strings.name,
  tagline: strings.tagline,
  icon: BrisaIcon,
  logo: { light: logoLight, dark: logoDark },
  order: 10,
  basePath: "/brisa",
  access: "permission",
  requiredPermission: "brisa.access",
  nav: [
    { label: strings.nav.week, to: "", icon: CalendarDays },
    { label: strings.nav.month, to: "mes", icon: Calendar },
    { label: strings.nav.overdue, to: "vencidas", icon: Clock },
    { label: strings.nav.deadlines, to: "fechas-limite", icon: CalendarClock },
    { label: strings.nav.import, to: "importar", icon: Upload },
    { label: strings.nav.settings, to: "configuracion", icon: Settings },
  ],
  routes: [
    { index: true, lazy: () => import("./pages/WeekPage") },
    {
      path: "mes",
      crumb: strings.nav.month,
      lazy: () => import("./pages/MonthPage"),
    },
    {
      path: "vencidas",
      crumb: strings.nav.overdue,
      lazy: () => import("./pages/OverduePage"),
    },
    {
      path: "fechas-limite",
      crumb: strings.nav.deadlines,
      lazy: () => import("./pages/DeadlinesPage"),
    },
    {
      path: "importar",
      crumb: strings.nav.import,
      lazy: () => import("./pages/ImportPage"),
    },
    {
      path: "configuracion",
      crumb: strings.nav.settings,
      lazy: () => import("./pages/SettingsPage"),
    },
  ],
} satisfies ModuleManifest;
