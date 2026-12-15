import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router";
import { api, isApiError } from "@/core/api";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { routes } from "@/core/routes";
import { FormAlert } from "../components/FormAlert";
import { describeError, type ShownError } from "../errors";
import { identityStrings } from "../strings";
import { card, errorAlert, primaryButton, secondaryButton } from "../styles";

const t = identityStrings.confirmEmail;

/** Código con que el servidor rechaza un enlace desconocido, vencido, usado o de otra cuenta (`IdentityErrors.EmailChangeInvalid`). */
const INVALID_LINK_CODE = "identity.email_change.invalid";

/** El enlace viaja en el fragmento de la URL (`#...`): el navegador no lo envía al servidor ni lo reenvía por `Referer`. */
function readTokenFromHash(): string {
  return window.location.hash.replace(/^#/, "").trim();
}

type Problem = "invalid" | "unavailable" | null;

/**
 * `/cuenta/correo#<enlace>`: confirma el correo nuevo que la persona pidió desde «Mi cuenta». Exige sesión de la misma cuenta
 * (el servidor lo verifica) y un botón explícito: abrir el enlace no cambia nada por sí solo. Al confirmar, el servidor cierra todas
 * las sesiones, así que la persona vuelve a ingresar con el correo nuevo. Un enlace malo, vencido, usado o ajeno muestra un único aviso.
 */
export function Component() {
  const auth = useAuth();
  const notify = useNotify();
  const navigate = useNavigate();
  // Se lee una sola vez y se guarda en el estado: sigue disponible aunque el fragmento se quite de la barra de direcciones.
  const [token] = useState(readTokenFromHash);
  const [problem, setProblem] = useState<Problem>(
    token === "" ? "invalid" : null,
  );
  const [failure, setFailure] = useState<ShownError | null>(null);
  const [confirming, setConfirming] = useState(false);

  // Una vez leído, el enlace sale de la barra de direcciones y del historial para que no quede a la vista.
  useEffect(() => {
    if (window.location.hash) {
      window.history.replaceState(
        window.history.state,
        "",
        window.location.pathname + window.location.search,
      );
    }
  }, []);

  const confirm = async () => {
    setFailure(null);
    setConfirming(true);
    try {
      await api.send("POST", "/api/auth/account/email/confirm", { token });
      await auth.logout();
      notify(t.done, "success");
      void navigate(routes.login, { replace: true });
    } catch (error) {
      setConfirming(false);
      if (isApiError(error)) {
        if (error.code === INVALID_LINK_CODE) {
          setProblem("invalid");
          return;
        }
        if (error.isForbidden) {
          setProblem("unavailable");
          return;
        }
      }
      setFailure(describeError(error, t.unexpected));
    }
  };

  return (
    <section className="flex justify-center p-4 sm:p-8">
      <div className={`${card} flex flex-col gap-5`}>
        {problem ? (
          <>
            <h1 className="text-2xl font-semibold text-fg">{t.invalidTitle}</h1>
            <p role="alert" className={errorAlert}>
              {problem === "invalid" ? t.invalid : t.unavailable}
            </p>
            <Link to={routes.account} className={primaryButton}>
              {t.back}
            </Link>
          </>
        ) : (
          <>
            <header className="flex flex-col gap-1">
              <h1 className="text-2xl font-semibold text-fg">{t.title}</h1>
              <p className="text-sm leading-relaxed text-muted">{t.subtitle}</p>
            </header>
            <FormAlert error={failure} />
            <div className="flex flex-wrap justify-end gap-3">
              <Link to={routes.account} className={secondaryButton}>
                {t.cancel}
              </Link>
              <button
                type="button"
                className={primaryButton}
                disabled={confirming}
                onClick={() => void confirm()}
              >
                {confirming ? t.confirming : t.confirm}
              </button>
            </div>
          </>
        )}
      </div>
    </section>
  );
}
