import { Outlet } from "react-router";
import { useAuth } from "@/core/auth";
import AppGatePage from "../pages/AppGatePage";
import ForbiddenPage from "../pages/ForbiddenPage";

type Props = {
  /** Basta con tener uno de estos permisos. */
  anyOf: readonly string[];
  /** Si se indica, quien no tiene permiso puede activar esa app (cuando se activa por cuenta propia). */
  appCode?: string;
};

/** Muestra la página 403 si la persona no tiene ningún permiso de la lista. Va dentro de `RequireAuth`. */
export default function RequirePermission({ anyOf, appCode }: Props) {
  const { hasPermission } = useAuth();
  if (anyOf.some(hasPermission)) return <Outlet />;
  return appCode ? <AppGatePage code={appCode} /> : <ForbiddenPage />;
}
