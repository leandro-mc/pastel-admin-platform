import { useState } from "react";
import { KeyRound } from "lucide-react";
import {
  Navigate,
  useLocation,
  useNavigate,
  useSearchParams,
} from "react-router";
import { useAuth, useAuthOptions } from "@/core/auth";
import { routes } from "@/core/routes";
import {
  getRememberedAppPath,
  useAccessibleModules,
} from "@/core/modules/catalog";
import { AuthFrame } from "../components/AuthFrame";
import { FormAlert } from "../components/FormAlert";
import { GoogleButton } from "../components/GoogleButton";
import { PasswordLoginForm } from "../components/PasswordLoginForm";
import { RegisterForm } from "../components/RegisterForm";
import { describeError } from "../errors";
import { isSafeReturnUrl, safeReturnUrl } from "../returnUrl";
import { googleErrorMessage, identityStrings } from "../strings";
import { errorAlert, linkButton, secondaryButton } from "../styles";

const t = identityStrings;

/** `/ingresar`: Google como método principal; contraseña y registro solo si el servidor los habilita. */
export function Component() {
  const [params] = useSearchParams();
  const navigate = useNavigate();
  // Fragmento que acompaña al retorno (p. ej. una invitación).
  const { hash } = useLocation();
  const auth = useAuth();
  const options = useAuthOptions();
  const accessibleModules = useAccessibleModules();
  const accessibleProductPaths = accessibleModules
    .filter((module) => module.code !== "identity")
    .map((module) => module.basePath);
  const requestedReturnUrl = params.get("returnUrl");
  const explicitReturnUrl = isSafeReturnUrl(requestedReturnUrl)
    ? safeReturnUrl(requestedReturnUrl)
    : null;
  const authenticatedUserId =
    auth.status === "authenticated" ? auth.user?.id : undefined;
  const returnUrl =
    explicitReturnUrl ??
    (authenticatedUserId
      ? (getRememberedAppPath(authenticatedUserId, accessibleProductPaths) ??
        routes.home)
      : routes.home);
  const googleError = googleErrorMessage(params.get("error"));
  const registering = params.get("modo") === "registro";
  const [showPassword, setShowPassword] = useState(false);

  if (auth.status === "authenticated") {
    return (
      <Navigate to={explicitReturnUrl ? returnUrl + hash : returnUrl} replace />
    );
  }

  const done = () => {
    // Con returnUrl explícito podemos navegar inmediatamente. Sin él, dejar que la
    // sesión autenticada resuelva la app recordada por usuario en el siguiente render.
    if (explicitReturnUrl)
      void navigate(explicitReturnUrl + hash, { replace: true });
  };
  const setMode = (mode: "ingreso" | "registro") => {
    const next = new URLSearchParams(params);
    next.delete("error");
    if (mode === "registro") next.set("modo", "registro");
    else next.delete("modo");
    void navigate({ search: next.toString(), hash }, { replace: true });
  };

  return (
    <AuthFrame label={registering ? "Registro de cuenta" : "Ingreso a Pastel"}>
      <header className="flex flex-col gap-1">
        <span className="auth-eyebrow auth-card-eyebrow inline-flex items-center gap-2">
          {registering ? "Crear su espacio" : "Qué bueno tenerle de vuelta"}
        </span>
        <div className="auth-card-titlebar flex items-center justify-between gap-3">
          <h1 className="auth-form-heading text-2xl font-semibold tracking-tight">
            {registering ? t.register.title : t.login.title}
          </h1>
          <span className="auth-card-kicker inline-flex items-center justify-center">
            <KeyRound aria-hidden="true" size={19} />
          </span>
        </div>
        <p className="auth-form-subtitle text-sm leading-relaxed">
          {registering ? t.register.subtitle : t.login.subtitle}
        </p>
      </header>

      {auth.sessionExpired ? (
        <p
          role="status"
          className="rounded-xl bg-accent-soft px-4 py-3 text-sm text-fg"
        >
          {t.login.expired}
        </p>
      ) : null}
      {googleError ? (
        <p role="alert" className={errorAlert}>
          {googleError}
        </p>
      ) : null}

      {options.isPending ? (
        <p role="status" className="text-sm text-muted">
          {t.login.loadingOptions}
        </p>
      ) : options.isError ? (
        <div className="flex flex-col gap-3">
          <FormAlert
            error={describeError(options.error, t.login.optionsError)}
          />
          <button
            type="button"
            onClick={() => void options.refetch()}
            className={secondaryButton}
          >
            {t.login.retry}
          </button>
        </div>
      ) : registering && options.data.localRegistration ? (
        <>
          <RegisterForm
            policy={options.data.passwordPolicy}
            apps={options.data.apps}
            // Quien llega desde un enlace de una app la ve ya marcada.
            suggested={explicitReturnUrl?.split(/[/?#]/)[1]}
            onSuccess={done}
          />
          <div className="auth-registration-line">
            <span>{t.register.toLoginPrompt}</span>
            <button
              type="button"
              onClick={() => setMode("ingreso")}
              className="auth-registration-link"
            >
              {t.register.toLogin}
            </button>
          </div>
        </>
      ) : (
        <>
          {options.data.google ? (
            <GoogleButton
              returnUrl={explicitReturnUrl ?? undefined}
              fragment={hash || undefined}
            />
          ) : null}
          {options.data.localLogin ? (
            options.data.google && !showPassword ? (
              <button
                type="button"
                onClick={() => setShowPassword(true)}
                className={linkButton}
              >
                {t.login.withPassword}
              </button>
            ) : (
              <PasswordLoginForm
                onSuccess={done}
                canRecover={options.data.passwordReset}
              />
            )
          ) : null}
          {!options.data.google &&
          !options.data.localLogin &&
          !options.data.localRegistration ? (
            <p role="alert" className={errorAlert}>
              {t.login.noMethods}
            </p>
          ) : null}
          {options.data.localRegistration ? (
            <div className="auth-registration-line">
              <span>{t.login.toRegisterPrompt}</span>
              <button
                type="button"
                onClick={() => setMode("registro")}
                className="auth-registration-link"
              >
                {t.login.toRegister}
              </button>
            </div>
          ) : null}
        </>
      )}
    </AuthFrame>
  );
}
