import { MessageSquareText, Settings } from "lucide-react";
import type { ModuleManifest, ModuleRoute } from "@/core/modules/types";
import {
  CONVERSATION_SEGMENT,
  NEW_CONVERSATION,
  asistentePaths,
} from "./paths";
import { strings } from "./strings";

const chatPage = () => import("./pages/AssistantPage");
const appChatPage = () => import("./pages/AppAssistantPage");

/**
 * Pantallas hijas del chat, relativas a su pantalla: la conversación por empezar y una abierta. Todas montan la misma
 * pantalla (así el chat no se desmonta al pasar de «nueva» a su id); lo que cambia es la miga que dibuja el shell.
 */
const conversationRoutes = (lazy: ModuleRoute["lazy"]): ModuleRoute[] => [
  {
    path: `${CONVERSATION_SEGMENT}/${NEW_CONVERSATION}`,
    crumb: strings.list.new,
    lazy,
  },
  {
    path: `${CONVERSATION_SEGMENT}/:conversationId`,
    crumb: strings.conversation.crumb,
    lazy,
  },
];

/**
 * Asistente: chat con el proveedor de IA de la persona. Además de su propio panel (`/asistente`), ofrece su entrada a las
 * demás apps (`appEntry`): la plataforma monta la pantalla en `/<app>/asistente` y la pone primera en el menú de cada app.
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
    {
      label: strings.nav.chat,
      to: "",
      icon: MessageSquareText,
      alsoActiveOn: [CONVERSATION_SEGMENT],
    },
    { label: strings.nav.settings, to: "ajustes", icon: Settings },
  ],
  routes: [
    { index: true, lazy: chatPage },
    ...conversationRoutes(chatPage),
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
    lazy: appChatPage,
    routes: conversationRoutes(appChatPage),
  },
} satisfies ModuleManifest;
