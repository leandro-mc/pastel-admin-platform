import { useModuleScope } from "@/core/ui/ModuleScope";
import { ChatWorkspace } from "../components/ChatWorkspace";
import { ALL_SCOPE } from "../paths";

/**
 * `/<app>/asistente`: la misma conversación limitada a la app desde cuyo menú se abrió. La plataforma monta esta pantalla en
 * cada app (`appEntry` del manifiesto); la app se toma del marco del módulo.
 */
export function Component() {
  const app = useModuleScope();
  return <ChatWorkspace scope={app ?? ALL_SCOPE} />;
}
