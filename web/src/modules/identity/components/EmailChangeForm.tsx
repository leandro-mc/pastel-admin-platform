import { zodResolver } from "@hookform/resolvers/zod";
import { useMemo, useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { isApiError } from "@/core/api";
import { Alert } from "@/core/ui";
import { useRequestEmailChange } from "../api/mutations";
import { useAccount } from "../api/queries";
import type { Account } from "../api/schemas";
import { describeError, type ShownError } from "../errors";
import { identityStrings } from "../strings";
import { primaryButton, secondaryButton } from "../styles";
import { FormAlert } from "./FormAlert";
import { TextField } from "./TextField";

const t = identityStrings.account.emailChange;
const v = identityStrings.validation;

type Values = { newEmail: string; currentPassword: string };

function buildSchema(currentEmail: string) {
  return z.object({
    newEmail: z
      .string()
      .trim()
      .min(1, v.emailRequired)
      .email(v.emailInvalid)
      .refine(
        (value) => value.toLowerCase() !== currentEmail.toLowerCase(),
        t.sameEmail,
      ),
    currentPassword: z.string().min(1, t.passwordRequired),
  });
}

/** Texto de por qué esta cuenta no puede cambiar el correo por sí misma (`emailChange.reason` del servidor). */
function unavailableText(reason: string | null): string {
  const texts: Record<string, string> = t.unavailable;
  return (reason && texts[reason]) || t.unavailable.other;
}

function EmailChangeFields({
  account,
  onClose,
}: {
  account: Account;
  onClose: () => void;
}) {
  const request = useRequestEmailChange();
  const accountQuery = useAccount();
  const [failure, setFailure] = useState<ShownError | null>(null);
  const [sent, setSent] = useState(false);
  const schema = useMemo(() => buildSchema(account.email), [account.email]);

  const {
    register,
    handleSubmit,
    reset,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<Values>({
    resolver: zodResolver(schema),
    mode: "onChange",
    defaultValues: { newEmail: "", currentPassword: "" },
  });

  const submit = handleSubmit(async (values) => {
    setFailure(null);
    try {
      await request.mutateAsync({
        newEmail: values.newEmail.trim(),
        currentPassword: values.currentPassword,
      });
      // La contraseña no se queda en el formulario; la respuesta es la misma exista o no la dirección.
      reset();
      setSent(true);
    } catch (error) {
      if (isApiError(error)) {
        if (error.isValidation) {
          const email = error.errors.newEmail?.[0];
          const password = error.errors.currentPassword?.[0];
          if (email) setError("newEmail", { message: email });
          if (password) setError("currentPassword", { message: password });
          if (email || password) return;
        }
        // Cambió la política desde que se abrió la pantalla (p. ej. se apagó el envío de correos): se muestra el nuevo estado.
        if (error.isForbidden) void accountQuery.refetch();
      }
      setFailure(describeError(error, t.unexpected));
    }
  });

  if (sent) {
    return (
      <div className="flex flex-col items-start gap-3">
        <Alert
          variant="success"
          message={
            <>
              <strong className="block font-semibold">{t.sentTitle}</strong>
              {t.sent}
            </>
          }
        />
        <div className="flex flex-wrap gap-3">
          <button
            type="button"
            className={secondaryButton}
            onClick={() => setSent(false)}
          >
            {t.another}
          </button>
          <button type="button" className={secondaryButton} onClick={onClose}>
            {t.close}
          </button>
        </div>
      </div>
    );
  }

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-4">
      <p className="text-sm leading-relaxed text-muted">{t.explain}</p>
      <FormAlert error={failure} />
      <TextField
        label={t.newEmail}
        type="email"
        autoComplete="off"
        placeholder={t.emailPlaceholder}
        error={errors.newEmail?.message}
        {...register("newEmail")}
      />
      <TextField
        label={t.password}
        type="password"
        revealable
        autoComplete="current-password"
        hint={t.passwordHint}
        error={errors.currentPassword?.message}
        {...register("currentPassword")}
      />
      <div className="flex flex-wrap justify-end gap-3">
        <button
          type="button"
          className={secondaryButton}
          disabled={isSubmitting}
          onClick={onClose}
        >
          {t.cancel}
        </button>
        <button type="submit" className={primaryButton} disabled={isSubmitting}>
          {isSubmitting ? t.submitting : t.submit}
        </button>
      </div>
    </form>
  );
}

/**
 * Cambio del propio correo: operación sensible, por eso va aparte de los datos personales. Pide la contraseña actual y no
 * cambia nada por sí sola: el servidor envía un enlace a la dirección nueva y el cambio se confirma al abrirlo.
 */
export function EmailChangeForm() {
  const account = useAccount();
  const [open, setOpen] = useState(false);

  if (account.isPending) {
    return (
      <p role="status" className="text-sm text-muted">
        {identityStrings.account.profile.loading}
      </p>
    );
  }
  if (account.isError) {
    return (
      <div className="flex flex-col items-start gap-3">
        <FormAlert
          error={describeError(
            account.error,
            identityStrings.account.profile.loadError,
          )}
        />
        <button
          type="button"
          className={secondaryButton}
          onClick={() => void account.refetch()}
        >
          {identityStrings.account.profile.retry}
        </button>
      </div>
    );
  }

  const data = account.data;
  const canChange = data.emailChange.available;
  return (
    <div className="flex flex-col gap-4">
      <dl className="flex flex-col gap-0.5">
        <dt className="text-sm text-muted">{t.current}</dt>
        <dd className="font-medium break-all text-fg">{data.email}</dd>
      </dl>
      {canChange ? null : (
        <p className="text-sm leading-relaxed text-muted">
          {unavailableText(data.emailChange.reason)}
        </p>
      )}
      {canChange && !open ? (
        <div>
          <button
            type="button"
            className={secondaryButton}
            onClick={() => setOpen(true)}
          >
            {t.change}
          </button>
        </div>
      ) : null}
      {canChange && open ? (
        <EmailChangeFields account={data} onClose={() => setOpen(false)} />
      ) : null}
    </div>
  );
}
