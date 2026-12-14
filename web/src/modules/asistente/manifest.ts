import { MessageSquareText, Settings } from "lucide-react";
import type { ModuleManifest } from "@/core/modules/types";
import { asistentePaths } from "./paths";
import { strings } from "./strings";

/**
 * Asistente: chat con el proveedor de IA de la persona. Además de su propio panel (`/asistente`), ofrece su entrada a las
 * demás apps (`appEntry`): la plataforma la monta en `/<app>/asistente` y la pone primera en el menú de cada app.
 */
export default {
  code: "asistente",
  name: strings.name,
  tagline: strings.tagline,
  icon: MessageSquareText,
  order: 60,
  basePath: asistentePaths.root,
  access: "permission",
  requiredPermission: "asistente.access",
  nav: [
    { label: strings.nav.chat, to: "", icon: MessageSquareText },
    { label: strings.nav.settings, to: "ajustes", icon: Settings },
  ],
  routes: [
    { index: true, lazy: () => import("./pages/AssistantPage") },
    {
      path: "ajustes",
      crumb: strings.nav.settings,
      lazy: () => import("./pages/SettingsPage"),
    },
  ],
  appEntry: {
    path: "asistente",
    label: strings.name,
    icon: MessageSquareText,
    lazy: () => import("./pages/AppAssistantPage"),
  },
} satisfies ModuleManifest;
