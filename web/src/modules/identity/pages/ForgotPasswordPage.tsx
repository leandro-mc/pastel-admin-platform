import { zodResolver } from "@hookform/resolvers/zod";
import { KeyRound, MailCheck } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Link } from "react-router";
import { z } from "zod";
import { api, isApiError } from "@/core/api";
import { useAuthOptions } from "@/core/auth";
import { routes } from "@/core/routes";
import { AuthFrame } from "../components/AuthFrame";
import { FormAlert } from "../components/FormAlert";
import { TextField } from "../components/TextField";
import { describeError, type ShownError } from "../errors";
import { identityStrings } from "../strings";
import { errorAlert, primaryButton, secondaryButton } from "../styles";

const t = identityStrings.forgot;
const v = identityStrings.validation;

/** Vigencia del enlace que anuncia el texto; el servidor es quien la impone (`ForgotPasswordHandler.TokenLifetime`). */
const LINK_MINUTES = 30;

const schema = z.object({
  email: z.string().trim().min(1, v.emailRequired).email(v.emailInvalid),
});
type Values = z.infer<typeof schema>;

/**
 * `/olvide-contrasena`: pide el enlace de recuperación. La respuesta es la misma exista o no la cuenta (el servidor no revela
 * qué correos están registrados), así que esta pantalla tampoco lo hace: siempre dice «si existe una cuenta…».
 */
export function Component() {
  const options = useAuthOptions();
  const [sent, setSent] = useState(false);
  const [unavailable, setUnavailable] = useState(false);
  const [failure, setFailure] = useState<ShownError | null>(null);
  const {
    register,
    handleSubmit,
    reset,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<Values>({ resolver: zodResolver(schema) });

  const submit = handleSubmit(async (values) => {
    setFailure(null);
    try {
      await api.send("POST", "/api/auth/forgot-password", {
        email: values.email,
      });
      setSent(true);
    } catch (error) {
      if (isApiError(error) && error.isForbidden) {
        setUnavailable(true);
        return;
      }
      if (isApiError(error) && error.isValidation) {
        const message = error.errors.email?.[0];
        if (message) {
          setError("email", { message });
          return;
        }
      }
      setFailure(describeError(error, t.unexpected));
    }
  });

  const noService =
    unavailable || (options.isSuccess && !options.data.passwordReset);

  return (
    <AuthFrame label="Recuperar contraseña">
      <header className="flex flex-col gap-1">
        <span className="auth-eyebrow auth-card-eyebrow inline-flex items-center gap-2">
          {t.eyebrow}
        </span>
        <div className="auth-card-titlebar flex items-center justify-between gap-3">
          <h1 className="auth-form-heading text-2xl font-semibold tracking-tight">
            {sent ? t.sentTitle : t.title}
          </h1>
          <span className="auth-card-kicker inline-flex items-center justify-center">
            {sent ? (
              <MailCheck aria-hidden="true" size={19} />
            ) : (
              <KeyRound aria-hidden="true" size={19} />
            )}
          </span>
        </div>
        {sent ? null : (
          <p className="auth-form-subtitle text-sm leading-relaxed">
            {t.subtitle}
          </p>
        )}
      </header>

      {options.isPending ? (
        <p role="status" className="text-sm text-muted">
          {t.loading}
        </p>
      ) : options.isError ? (
        <div className="flex flex-col gap-3">
          <FormAlert
            error={describeError(
              options.error,
              identityStrings.login.optionsError,
            )}
          />
          <button
            type="button"
            onClick={() => void options.refetch()}
            className={secondaryButton}
          >
            {identityStrings.login.retry}
          </button>
        </div>
      ) : noService ? (
        <p role="alert" className={errorAlert}>
          {t.unavailable}
        </p>
      ) : sent ? (
        <div className="flex flex-col gap-3">
          <p role="status" className="text-sm leading-relaxed text-fg">
            {t.sent}
          </p>
          <p className="text-sm leading-relaxed text-muted">
            {t.sentHint(LINK_MINUTES)}
          </p>
          <button
            type="button"
            onClick={() => {
              reset();
              setSent(false);
            }}
            className={secondaryButton}
          >
            {t.sentAgain}
          </button>
        </div>
      ) : (
        <>
          <ol className="flex list-decimal flex-col gap-1 pl-5 text-sm leading-relaxed text-muted">
            {t.steps.map((step) => (
              <li key={step}>{step}</li>
            ))}
          </ol>
          <form onSubmit={submit} noValidate className="flex flex-col gap-4">
            <FormAlert error={failure} />
            <TextField
              label={identityStrings.login.email}
              type="email"
              autoComplete="username"
              placeholder={identityStrings.login.emailPlaceholder}
              error={errors.email?.message}
              {...register("email")}
            />
            <button
              type="submit"
              disabled={isSubmitting}
              className={primaryButton}
            >
              {isSubmitting ? t.submitting : t.submit}
            </button>
          </form>
        </>
      )}

      <div className="auth-registration-line">
        <Link to={routes.login} className="auth-registration-link">
          {t.back}
        </Link>
      </div>
    </AuthFrame>
  );
}
