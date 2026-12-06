import { zodResolver } from "@hookform/resolvers/zod";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { isApiError } from "@/core/api";
import { useAuth, type AuthOptions } from "@/core/auth";
import { CheckboxField } from "@/core/ui";
import { labelClass } from "@/core/ui/styles";
import { describeError, type ShownError } from "../errors";
import { termsPath } from "../paths";
import { identityStrings } from "../strings";
import { primaryButton } from "../styles";
import { FormAlert } from "./FormAlert";
import { TextField } from "./TextField";

const v = identityStrings.validation;

type Values = {
  displayName: string;
  email: string;
  password: string;
  confirmation: string;
  accepted: boolean;
};

function buildSchema(policy: AuthOptions["passwordPolicy"]) {
  return z
    .object({
      displayName: z
        .string()
        .trim()
        .min(2, v.nameLength)
        .max(100, v.nameLength),
      email: z.string().trim().min(1, v.emailRequired).email(v.emailInvalid),
      password: z
        .string()
        .min(
          policy.minLength,
          v.passwordLength(policy.minLength, policy.maxLength),
        )
        .max(
          policy.maxLength,
          v.passwordLength(policy.minLength, policy.maxLength),
        ),
      confirmation: z.string(),
      accepted: z.boolean().refine((value) => value, v.termsRequired),
    })
    .refine((values) => values.password === values.confirmation, {
      path: ["confirmation"],
      message: v.passwordMismatch,
    });
}

/** Autorregistro con contraseña (solo si `localRegistration`). La política de contraseña viene del servidor. */
export function RegisterForm({
  policy,
  apps = [],
  suggested,
  onSuccess,
}: {
  policy: AuthOptions["passwordPolicy"];
  apps?: AuthOptions["apps"];
  suggested?: string;
  onSuccess: () => void;
}) {
  const auth = useAuth();
  const [chosen, setChosen] = useState<readonly string[]>(() =>
    apps
      .filter((app) => !app.included && app.code === suggested)
      .map((app) => app.code),
  );
  const [failure, setFailure] = useState<ShownError | null>(null);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<Values>({
    resolver: zodResolver(buildSchema(policy)),
    defaultValues: { accepted: false },
  });

  const submit = handleSubmit(async (values) => {
    setFailure(null);
    try {
      await auth.register(
        values.email,
        values.displayName,
        values.password,
        chosen,
      );
      onSuccess();
    } catch (error) {
      if (isApiError(error) && error.isValidation) {
        const fields = ["displayName", "email", "password"] as const;
        let placed = false;
        for (const field of fields) {
          const message = error.errors[field]?.[0];
          if (message) {
            setError(field, { message });
            placed = true;
          }
        }
        if (placed) return;
      }
      setFailure(describeError(error, identityStrings.register.unexpected));
    }
  });

  const t = identityStrings.register;
  const included = apps.filter((app) => app.included);
  const appsHint = [
    included.length > 0
      ? t.apps.includedHint(
          included.map((app) => app.name).join(", "),
          included.length,
        )
      : null,
    t.apps.hint,
  ]
    .filter(Boolean)
    .join(" ");
  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-3">
      <FormAlert error={failure} />
      <TextField
        label={t.name}
        autoComplete="name"
        placeholder={t.namePlaceholder}
        error={errors.displayName?.message}
        {...register("displayName")}
      />
      <TextField
        label={identityStrings.login.email}
        type="email"
        autoComplete="username"
        placeholder={identityStrings.login.emailPlaceholder}
        error={errors.email?.message}
        {...register("email")}
      />
      <TextField
        label={identityStrings.login.password}
        type="password"
        revealable
        autoComplete="new-password"
        hint={policy.description}
        error={errors.password?.message}
        {...register("password")}
      />
      <TextField
        label={t.confirm}
        type="password"
        revealable
        autoComplete="new-password"
        error={errors.confirmation?.message}
        {...register("confirmation")}
      />
      {apps.length > 0 ? (
        <fieldset className="flex flex-col">
          <legend className={labelClass}>{t.apps.title}</legend>
          <p className="text-sm text-muted">{appsHint}</p>
          {/* Una sola fila: las casillas se parten en líneas solo si no caben. */}
          <div className="flex flex-wrap gap-x-6">
            {apps.map((app) => (
              <CheckboxField
                key={app.code}
                label={app.name}
                disabled={app.included}
                checked={app.included || chosen.includes(app.code)}
                onChange={(event) =>
                  setChosen((current) =>
                    event.target.checked
                      ? [...current, app.code]
                      : current.filter((code) => code !== app.code),
                  )
                }
              />
            ))}
          </div>
        </fieldset>
      ) : null}
      <CheckboxField
        label={
          <>
            {t.terms.before}
            <a
              href={termsPath}
              target="_blank"
              rel="noopener noreferrer"
              className="text-accent-strong underline underline-offset-2"
            >
              {t.terms.link}
              <span className="sr-only">{t.terms.newTab}</span>
            </a>
          </>
        }
        error={errors.accepted?.message}
        {...register("accepted")}
      />
      <button type="submit" disabled={isSubmitting} className={primaryButton}>
        {isSubmitting ? t.submitting : t.submit}
      </button>
    </form>
  );
}
