import { zodResolver } from "@hookform/resolvers/zod";
import { Link2Off, LockKeyhole } from "lucide-react";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate } from "react-router";
import { z } from "zod";
import { api, isApiError } from "@/core/api";
import { useAuthOptions } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { routes } from "@/core/routes";
import { AuthFrame } from "../components/AuthFrame";
import { FormAlert } from "../components/FormAlert";
import { TextField } from "../components/TextField";
import { describeError, type ShownError } from "../errors";
import { forgotPasswordPath } from "../paths";
import { identityStrings } from "../strings";
import { errorAlert, primaryButton } from "../styles";

const t = identityStrings.reset;
const v = identityStrings.validation;

/** Código con que el servidor rechaza un enlace desconocido, vencido o ya usado (`IdentityErrors.PasswordResetInvalid`). */
const INVALID_LINK_CODE = "identity.password_reset.invalid";

type Values = { newPassword: string; confirmation: string };

function buildSchema(min: number, max: number) {
  return z
    .object({
      newPassword: z
        .string()
        .min(min, v.passwordLength(min, max))
        .max(max, v.passwordLength(min, max)),
      confirmation: z.string(),
    })
    .refine((values) => values.newPassword === values.confirmation, {
      path: ["confirmation"],
      message: v.passwordMismatch,
    });
}

/** El enlace viaja en el fragmento de la URL (`#...`): el navegador no lo envía al servidor ni lo reenvía por `Referer`. */
function readTokenFromHash(): string {
  return window.location.hash.replace(/^#/, "").trim();
}

/**
 * `/restablecer-contrasena#<enlace>`: fija la contraseña nueva con el enlace del correo. No abre sesión: al terminar, la persona
 * ingresa con la contraseña nueva. Un enlace ausente, vencido o ya usado muestra el mismo aviso con la salida para pedir otro.
 */
export function Component() {
  const options = useAuthOptions();
  const notify = useNotify();
  const navigate = useNavigate();
  // Se lee una sola vez y se guarda en el estado: sigue disponible aunque el fragmento se quite de la barra de direcciones.
  const [token] = useState(readTokenFromHash);
  const [expired, setExpired] = useState(token === "");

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
  const [failure, setFailure] = useState<ShownError | null>(null);
  const policy = options.data?.passwordPolicy;

  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<Values>({
    resolver: zodResolver(
      buildSchema(policy?.minLength ?? 12, policy?.maxLength ?? 128),
    ),
  });

  const submit = handleSubmit(async (values) => {
    setFailure(null);
    try {
      await api.send("POST", "/api/auth/reset-password", {
        token,
        newPassword: values.newPassword,
      });
      notify(t.done, "success");
      void navigate(routes.login, { replace: true });
    } catch (error) {
      if (isApiError(error)) {
        // Enlace malo, vencido o usado (400 sin campos) o recuperación apagada (403): no hay nada que reintentar con este enlace.
        if (error.code === INVALID_LINK_CODE || error.isForbidden) {
          setExpired(true);
          return;
        }
        // Contraseña débil: el enlace sigue vivo y se corrige el campo.
        const message = error.isValidation
          ? error.errors.newPassword?.[0]
          : undefined;
        if (message) {
          setError("newPassword", { message });
          return;
        }
      }
      setFailure(describeError(error, t.unexpected));
    }
  });

  return (
    <AuthFrame label="Restablecer contraseña">
      <header className="flex flex-col gap-1">
        <span className="auth-eyebrow auth-card-eyebrow inline-flex items-center gap-2">
          {t.eyebrow}
        </span>
        <div className="auth-card-titlebar flex items-center justify-between gap-3">
          <h1 className="auth-form-heading text-2xl font-semibold tracking-tight">
            {expired ? t.invalidTitle : t.title}
          </h1>
          <span className="auth-card-kicker inline-flex items-center justify-center">
            {expired ? (
              <Link2Off aria-hidden="true" size={19} />
            ) : (
              <LockKeyhole aria-hidden="true" size={19} />
            )}
          </span>
        </div>
        {expired ? null : (
          <p className="auth-form-subtitle text-sm leading-relaxed">
            {t.subtitle}
          </p>
        )}
      </header>

      {expired ? (
        <div className="flex flex-col gap-3">
          <p role="alert" className={errorAlert}>
            {t.invalid}
          </p>
          <Link to={forgotPasswordPath} className={primaryButton}>
            {t.requestNew}
          </Link>
        </div>
      ) : (
        <form onSubmit={submit} noValidate className="flex flex-col gap-4">
          <FormAlert error={failure} />
          <TextField
            label={t.next}
            type="password"
            revealable
            autoComplete="new-password"
            hint={policy?.description}
            error={errors.newPassword?.message}
            {...register("newPassword")}
          />
          <TextField
            label={t.confirmation}
            type="password"
            revealable
            autoComplete="new-password"
            error={errors.confirmation?.message}
            {...register("confirmation")}
          />
          <button
            type="submit"
            disabled={isSubmitting}
            className={primaryButton}
          >
            {isSubmitting ? t.submitting : t.submit}
          </button>
        </form>
      )}

      <div className="auth-registration-line">
        <Link to={routes.login} className="auth-registration-link">
          {t.back}
        </Link>
      </div>
    </AuthFrame>
  );
}
