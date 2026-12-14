import { ChatWorkspace } from "../components/ChatWorkspace";
import { ALL_SCOPE } from "../paths";

/** `/asistente`: el panel global, que ve todas las apps a las que la persona tiene acceso. */
export function Component() {
  return <ChatWorkspace scope={ALL_SCOPE} />;
}
