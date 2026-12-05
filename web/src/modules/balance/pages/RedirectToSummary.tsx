import { Navigate } from "react-router";
import { useGroupId } from "../components/GroupFrame";

/** «Saldos» y «Liquidar» ahora viven en el Resumen: las direcciones guardadas siguen funcionando. */
export function Component() {
  return <Navigate to={`/balance/grupos/${useGroupId()}`} replace />;
}
