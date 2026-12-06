import { useState } from "react";
import {
  Flower2,
  KeyRound,
  LayoutGrid,
  Moon,
  ShieldCheck,
  Sun,
} from "lucide-react";
import {
  Link,
  Navigate,
  useLocation,
  useNavigate,
  useSearchParams,
} from "react-router";
import { useAuth, useAuthOptions } from "@/core/auth";
import { usePreferences, useTextScale } from "@/core/preferences";
import { routes } from "@/core/routes";
import {
  getRememberedAppPath,
  useAccessibleModules,
} from "@/core/modules/catalog";
import { FormAlert } from "../components/FormAlert";
import { GoogleButton } from "../components/GoogleButton";
import { PasswordLoginForm } from "../components/PasswordLoginForm";
import { RegisterForm } from "../components/RegisterForm";
import { TextSizeControl } from "../components/TextSizeControl";
import { AUTH_TEXT_SCALE } from "../textScale";
import { describeError } from "../errors";
import { termsPath } from "../paths";
import { isSafeReturnUrl, safeReturnUrl } from "../returnUrl";
import { googleErrorMessage, identityStrings } from "../strings";
import { card, errorAlert, linkButton, secondaryButton } from "../styles";

const t = identityStrings;

const benefits = [
  {
    icon: ShieldCheck,
    title: "Seguridad por diseño",
    text: "Accesos claros y controlados desde el inicio.",
  },
  {
    icon: Flower2,
    title: "Simple y ordenado",
    text: "Una experiencia tranquila que no se interpone.",
  },
  {
    icon: LayoutGrid,
    title: "Preparado para crecer",
    text: "Aplicaciones distintas, un acceso compartido.",
  },
];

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
  const { theme, toggleTheme, textSize } = usePreferences();
  useTextScale(AUTH_TEXT_SCALE);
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
    <div className="auth-page flex min-h-screen flex-col">
      <header className="auth-topbar flex items-center justify-between gap-4">
        <Link
          to={routes.home}
          className="auth-brand inline-flex items-center gap-3"
          aria-label="Pastel, ir al inicio"
        >
          <span className="auth-brand-mark grid place-items-center">
            <Flower2 aria-hidden="true" size={29} strokeWidth={1.7} />
          </span>
          <span className="auth-brand-copy flex flex-col">
            <strong>pastel</strong>
            <small>WORKSPACE</small>
          </span>
        </Link>
        <div className="flex items-center gap-2">
          <TextSizeControl selected={textSize} />
          <button
            type="button"
            className="auth-theme-button grid size-11 place-items-center"
            aria-label={
              theme === "light" ? "Activar modo oscuro" : "Activar modo claro"
            }
            title={
              theme === "light"
                ? "Cambiar a modo oscuro"
                : "Cambiar a modo claro"
            }
            onClick={toggleTheme}
          >
            {theme === "light" ? (
              <Moon aria-hidden="true" size={19} />
            ) : (
              <Sun aria-hidden="true" size={19} />
            )}
          </button>
        </div>
      </header>

      <main className="auth-main mx-auto grid w-full gap-8">
        <section
          className="auth-story relative overflow-hidden rounded-3xl border"
          aria-labelledby="auth-story-title"
        >
          <div className="auth-story-content relative z-10 max-w-2xl">
            <span className="auth-eyebrow inline-flex items-center gap-2">
              Un espacio para crecer
            </span>
            <h2
              id="auth-story-title"
              className="auth-hero-title leading-tight font-semibold tracking-tight"
            >
              Todo en su lugar.
              <br />
              <span>Todo fluye mejor.</span>
            </h2>
            <p className="auth-hero-copy leading-relaxed">
              Una forma más tranquila de gestionar su equipo, organizar accesos
              y construir algo grande.
            </p>
            <div className="auth-feature-list grid gap-3">
              {benefits.map(({ icon: Icon, title, text }) => (
                <div
                  className="auth-feature grid items-center gap-3"
                  key={title}
                >
                  <span className="auth-feature-icon grid size-11 place-items-center">
                    <Icon aria-hidden="true" size={20} strokeWidth={1.8} />
                  </span>
                  <span className="auth-feature-copy flex flex-col gap-1">
                    <strong>{title}</strong>
                    <small>{text}</small>
                  </span>
                </div>
              ))}
            </div>
          </div>
          <div
            className="auth-orbit-art absolute grid aspect-square place-items-center"
            aria-hidden="true"
          >
            <div className="auth-orbit-ring absolute aspect-square rounded-full" />
            <div className="auth-orbit-core relative grid size-24 place-items-center">
              <Flower2 size={54} strokeWidth={1.25} />
            </div>
            <span className="auth-orbit-dot auth-orbit-dot-a absolute block rounded-full" />
            <span className="auth-orbit-dot auth-orbit-dot-b absolute block rounded-full" />
            <span className="auth-orbit-dot auth-orbit-dot-c absolute block rounded-full" />
          </div>
        </section>

        <section
          className="auth-card-column flex w-full items-center justify-center"
          aria-label={registering ? "Registro de cuenta" : "Ingreso a Pastel"}
        >
          <div
            className={[card, "auth-form-card", "flex flex-col gap-5"].join(
              " ",
            )}
          >
            <header className="flex flex-col gap-1">
              <span className="auth-eyebrow auth-card-eyebrow inline-flex items-center gap-2">
                {registering
                  ? "Crear su espacio"
                  : "Qué bueno tenerle de vuelta"}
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
                    <PasswordLoginForm onSuccess={done} />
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
            <div className="auth-card-foot">
              Al continuar, acepta los{" "}
              <a
                href={termsPath}
                target="_blank"
                rel="noopener noreferrer"
                className="font-semibold text-accent-strong underline underline-offset-2"
              >
                términos y condiciones
              </a>{" "}
              y usar este espacio de forma responsable y segura.
            </div>
          </div>
          <div className="auth-privacy-note">
            <span>
              <ShieldCheck aria-hidden="true" size={17} /> Sesión protegida
            </span>
            <b aria-hidden="true">·</b>
            <span>Privacidad primero</span>
          </div>
        </section>
      </main>

      <footer className="auth-footer flex flex-wrap items-center justify-between gap-3 border-t py-4 text-sm">
        <span>
          © {new Date().getFullYear()} Pastel Workspace ·{" "}
          <a
            href={termsPath}
            className="text-accent-strong underline underline-offset-2"
          >
            Términos y condiciones
          </a>
        </span>
        <span className="auth-footer-note inline-flex items-center gap-2">
          Su seguridad es parte de todo
          <Flower2 aria-hidden="true" size={15} />
        </span>
      </footer>
    </div>
  );
}
