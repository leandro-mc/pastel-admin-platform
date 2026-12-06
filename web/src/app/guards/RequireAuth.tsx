import { useEffect } from "react";
import { Navigate, Outlet, useLocation } from "react-router";
import { OctagonAlert } from "lucide-react";
import { useAuth } from "@/core/auth";
import { forgetFragment, pendingFragment } from "@/core/routes";
import LoadingScreen from "../pages/LoadingScreen";
import StatusPage from "../pages/StatusPage";
import { loginPath, routes } from "../routes";
import { strings } from "../strings";

/**
 * Exige sesión. Anónimo: va a `/ingresar` con retorno a la ruta pedida (y «Su sesión venció» si había una abierta).
 * Contraseña temporal: solo se puede estar en la ruta de cambio obligatorio. La autorización real siempre es del servidor.
 */
export default function RequireAuth() {
  const auth = useAuth();
  const location = useLocation();

  useEffect(() => {
    if (auth.status === "authenticated" && location.hash) forgetFragment();
  }, [auth.status, location.hash]);

  if (auth.status === "loading") return <LoadingScreen />;
  if (auth.status === "error") {
    return (
      <StatusPage
        icon={OctagonAlert}
        title={strings.sessionError.title}
        message={strings.sessionError.message}
        supportCode={auth.error?.traceId}
        onRetry={() => void auth.reload()}
        hideHome
      />
    );
  }
  if (auth.status === "anonymous") {
    // El fragmento (p. ej. una invitación) viaja como fragmento, nunca dentro de returnUrl.
    return (
      <Navigate
        to={loginPath(location.pathname + location.search) + location.hash}
        replace
      />
    );
  }
  if (auth.user?.mustChangePassword && location.pathname !== routes.password) {
    return <Navigate to={routes.password} replace />;
  }
  const pending = location.hash
    ? null
    : pendingFragment(location.pathname + location.search);
  if (pending) {
    return (
      <Navigate
        to={{
          pathname: location.pathname,
          search: location.search,
          hash: pending,
        }}
        replace
      />
    );
  }
  return <Outlet />;
}
