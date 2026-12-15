import { zodResolver } from "@hookform/resolvers/zod";
import { useMemo, useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { isApiError } from "@/core/api";
import { useAuth } from "@/core/auth";
import { Alert, SelectField } from "@/core/ui";
import { useSaveProfile } from "../api/mutations";
import { useAccount } from "../api/queries";
import type { Account } from "../api/schemas";
import {
  availableZones,
  deviceZone,
  timeInZone,
  zoneLabel,
} from "../accountZones";
import { describeError, type ShownError } from "../errors";
import { identityStrings } from "../strings";
import { primaryButton, secondaryButton } from "../styles";
import { FormAlert } from "./FormAlert";
import { TextField } from "./TextField";

const t = identityStrings.account.profile;
const v = identityStrings.validation;

/** Mismas reglas que el servidor (`DisplayNames`): 2 a 100 caracteres y sin control, saltos de línea ni marcas de dirección. */
const FORBIDDEN = /[\p{Cc}\p{Zl}\p{Zp}‪-‮⁦-⁩]/u;

/** Recorta, junta los espacios repetidos y normaliza a NFC, igual que el servidor. */
export function normalizeName(raw: string): string {
  return raw.trim().normalize("NFC").replace(/\s+/gu, " ");
}

const schema = z.object({
  displayName: z.string().superRefine((raw, context) => {
    const message = nameProblem(raw);
    if (message) context.addIssue({ code: "custom", message });
  }),
  timeZoneId: z.string(),
});

function nameProblem(raw: string): string | null {
  if (FORBIDDEN.test(raw.trim())) return t.nameCharacters;
  const name = normalizeName(raw);
  if (name.length === 0) return v.nameRequired;
  return name.length < 2 || name.length > 100 ? v.nameLength : null;
}

type Values = z.infer<typeof schema>;

function valuesOf(account: Account): Values {
  return {
    displayName: account.displayName,
    timeZoneId: account.timeZoneId ?? "",
  };
}

/**
 * Datos personales y preferencias de la propia cuenta. Solo viajan el nombre y la zona horaria: el correo se cambia aparte
 * (`EmailChangeForm`) y los roles, permisos y estado son administrativos (el servidor rechaza cualquier otro campo).
 */
function ProfileFields({ account }: { account: Account }) {
  const auth = useAuth();
  const accountQuery = useAccount();
  const save = useSaveProfile();
  const [failure, setFailure] = useState<ShownError | null>(null);
  const [savedNotice, setSavedNotice] = useState(false);
  const device = useMemo(deviceZone, []);

  const {
    register,
    handleSubmit,
    reset,
    setError,
    setValue,
    watch,
    formState: { errors, isDirty, isSubmitting },
  } = useForm<Values>({
    resolver: zodResolver(schema),
    mode: "onChange",
    defaultValues: valuesOf(account),
  });

  const selected = watch("timeZoneId");
  const zones = useMemo(
    () => availableZones(account.timeZoneId, account.defaultTimeZoneId, device),
    [account.timeZoneId, account.defaultTimeZoneId, device],
  );
  const effectiveZone = selected || account.defaultTimeZoneId;
  const time = timeInZone(effectiveZone);

  const submit = handleSubmit(async (values) => {
    setFailure(null);
    setSavedNotice(false);
    try {
      const saved = await save.mutateAsync({
        displayName: normalizeName(values.displayName),
        timeZoneId: values.timeZoneId,
      });
      // El perfil de la sesión (`/api/auth/me`) también muestra el nombre: se recarga para que todo el shell lo vea.
      await auth.reload();
      reset(valuesOf(saved));
      setSavedNotice(true);
    } catch (error) {
      if (isApiError(error) && error.status === 409) {
        // Otra operación tocó la cuenta a la vez: se muestran los datos vigentes y la persona decide si vuelve a guardar.
        const fresh = await accountQuery.refetch();
        if (fresh.data) reset(valuesOf(fresh.data));
        setFailure({ message: t.conflict, traceId: undefined });
        return;
      }
      if (isApiError(error) && error.isValidation) {
        const name = error.errors.displayName?.[0];
        const zone = error.errors.timeZoneId?.[0];
        if (name) setError("displayName", { message: name });
        if (zone) setError("timeZoneId", { message: zone });
        if (name || zone) return;
      }
      setFailure(describeError(error, t.unexpected));
    }
  });

  const showDevice = device !== null && device !== selected;

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-6">
      <FormAlert error={failure} />

      <fieldset className="flex min-w-0 flex-col gap-4">
        <legend className="mb-3 text-base font-semibold text-fg">
          {t.personalTitle}
        </legend>
        <p className="text-sm leading-relaxed text-muted">{t.personalHint}</p>
        <TextField
          label={t.name}
          autoComplete="name"
          maxLength={200}
          error={errors.displayName?.message}
          {...register("displayName")}
        />
      </fieldset>

      <fieldset className="flex min-w-0 flex-col gap-4">
        <legend className="mb-3 text-base font-semibold text-fg">
          {t.preferencesTitle}
        </legend>
        <p className="text-sm leading-relaxed text-muted">
          {t.preferencesHint}
        </p>
        <SelectField
          label={t.timeZone}
          options={[
            {
              value: "",
              label: t.timeZoneDefault(zoneLabel(account.defaultTimeZoneId)),
            },
            ...zones.map((zone) => ({ value: zone, label: zoneLabel(zone) })),
          ]}
          hint={time ? t.timeZoneHint(time) : undefined}
          error={errors.timeZoneId?.message}
          {...register("timeZoneId")}
        />
        {showDevice ? (
          <div>
            <button
              type="button"
              className={secondaryButton}
              onClick={() =>
                setValue("timeZoneId", device, {
                  shouldDirty: true,
                  shouldValidate: true,
                })
              }
            >
              {t.useDevice(zoneLabel(device))}
            </button>
          </div>
        ) : null}
      </fieldset>

      <p className="text-sm leading-relaxed text-muted">
        {t.administrativeNote}
      </p>

      <div className="flex flex-wrap items-center justify-end gap-3">
        {savedNotice && !isDirty ? (
          <Alert
            variant="success"
            message={t.saved}
            className="mr-auto flex-1 sm:flex-none"
          />
        ) : null}
        <button
          type="button"
          className={secondaryButton}
          disabled={!isDirty || isSubmitting}
          onClick={() => {
            reset(valuesOf(account));
            setFailure(null);
          }}
        >
          {t.discard}
        </button>
        <button
          type="submit"
          className={primaryButton}
          disabled={!isDirty || isSubmitting}
        >
          {isSubmitting ? t.saving : t.save}
        </button>
      </div>
    </form>
  );
}

/** Carga la cuenta y muestra el formulario; mientras tanto y si falla, un estado con salida para reintentar. */
export function ProfileForm() {
  const account = useAccount();
  if (account.isPending) {
    return (
      <p role="status" className="text-sm text-muted">
        {t.loading}
      </p>
    );
  }
  if (account.isError) {
    return (
      <div className="flex flex-col items-start gap-3">
        <FormAlert error={describeError(account.error, t.loadError)} />
        <button
          type="button"
          className={secondaryButton}
          onClick={() => void account.refetch()}
        >
          {t.retry}
        </button>
      </div>
    );
  }
  return <ProfileFields account={account.data} />;
}
