import { CircleCheck, KeyRound } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Badge,
  Button,
  ConfirmDialog,
  SelectField,
  TextField,
} from "@/core/ui";
import { linkButton } from "@/core/ui/styles";
import { useDeleteKey, useLoadModels, useSaveSettings } from "../api/mutations";
import type { ModelOption, Settings } from "../api/schemas";
import { asistentePaths } from "../paths";
import { describeError, toChatError } from "../state/errors";
import { strings } from "../strings";

const t = strings.settings;
const MODELS_LIST = "asistente-modelos";

/**
 * Proveedor, modelo y clave. La clave es de SOLO escritura: el campo nunca se rellena con lo guardado (el servidor ni siquiera
 * la devuelve) y solo se muestra si hay una guardada. Probarla carga la lista de modelos del proveedor.
 */
export function SettingsForm({ settings }: { settings: Settings }) {
  const notify = useNotify();
  const save = useSaveSettings();
  const loadModels = useLoadModels();
  const deleteKey = useDeleteKey();
  const [provider, setProvider] = useState(settings.provider ?? "");
  const [model, setModel] = useState(
    settings.model ??
      settings.providers.find((p) => p.id === settings.provider)
        ?.defaultModel ??
      "",
  );
  const [apiKey, setApiKey] = useState("");
  const [models, setModels] = useState<ModelOption[]>([]);
  const [errors, setErrors] = useState<{
    provider?: string;
    model?: string;
    key?: string;
  }>({});
  const [asking, setAsking] = useState(false);

  const sameProvider = provider !== "" && provider === settings.provider;
  const savedKey = settings.hasKey && sameProvider;
  const keyHint = savedKey
    ? t.keyHintSaved
    : settings.hasKey && provider
      ? t.keyHintProviderChanged
      : t.keyHint;
  const failure = save.error ?? loadModels.error;

  const changeProvider = (next: string) => {
    setProvider(next);
    setModel(settings.providers.find((p) => p.id === next)?.defaultModel ?? "");
    setModels([]);
    setApiKey("");
    setErrors({});
    loadModels.reset();
  };

  const test = () => {
    if (!provider) return setErrors({ provider: t.needProvider });
    if (!apiKey && !savedKey) return setErrors({ key: t.needKeyToTest });
    setErrors({});
    loadModels.mutate(
      { provider, apiKey: apiKey || undefined },
      { onSuccess: (result) => setModels(result.models) },
    );
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const next = {
      provider: provider ? undefined : t.needProvider,
      model: model.trim() ? undefined : t.needModel,
      key: apiKey || savedKey ? undefined : t.needKey,
    };
    setErrors(next);
    if (next.provider || next.model || next.key) return;
    save.mutate(
      { provider, model: model.trim(), apiKey: apiKey || undefined },
      {
        onSuccess: () => {
          setApiKey("");
          notify(t.saved);
        },
      },
    );
  };

  return (
    <form onSubmit={submit} className="flex flex-col gap-5" noValidate>
      <SelectField
        label={t.provider}
        value={provider}
        placeholder={t.providerPlaceholder}
        error={errors.provider}
        options={settings.providers.map((p) => ({
          value: p.id,
          label: p.label,
        }))}
        onChange={(event) => changeProvider(event.target.value)}
      />
      <div className="flex flex-col gap-1.5">
        <TextField
          label={t.model}
          value={model}
          list={MODELS_LIST}
          hint={t.modelHint}
          error={errors.model}
          autoComplete="off"
          spellCheck={false}
          onChange={(event) => setModel(event.target.value)}
        />
        <datalist id={MODELS_LIST}>
          {models.map((option) => (
            <option key={option.id} value={option.id}>
              {option.label}
            </option>
          ))}
        </datalist>
        <p role="status" aria-live="polite" className="text-sm text-success">
          {loadModels.isSuccess ? t.modelsLoaded(models.length) : ""}
        </p>
      </div>
      <div className="flex flex-col gap-2">
        <TextField
          label={t.key}
          type="password"
          name="asistente-api-key"
          value={apiKey}
          hint={keyHint}
          error={errors.key}
          autoComplete="off"
          spellCheck={false}
          data-lpignore="true"
          data-1p-ignore="true"
          onChange={(event) => setApiKey(event.target.value)}
        />
        <div className="flex flex-wrap items-center gap-2">
          {settings.hasKey ? (
            <Badge variant="success">
              <CircleCheck aria-hidden="true" className="size-3.5" />
              {t.keySaved}
            </Badge>
          ) : (
            <Badge variant="neutral">
              <KeyRound aria-hidden="true" className="size-3.5" />
              {t.keyMissing}
            </Badge>
          )}
        </div>
      </div>
      {failure ? (
        <Alert
          variant="error"
          message={describeError(toChatError(failure)).message}
        />
      ) : null}
      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" loading={save.isPending} loadingLabel={t.saving}>
          {t.save}
        </Button>
        <Button
          variant="secondary"
          loading={loadModels.isPending}
          loadingLabel={t.testing}
          onClick={test}
        >
          {t.test}
        </Button>
        {settings.hasKey ? (
          <Button variant="quietDanger" onClick={() => setAsking(true)}>
            {t.keyDelete}
          </Button>
        ) : null}
        {settings.configured ? (
          <Link to={asistentePaths.root} className={linkButton}>
            {t.toChat}
          </Link>
        ) : null}
      </div>
      {asking ? (
        <ConfirmDialog
          title={t.keyDeleteTitle}
          message={t.keyDeleteMessage}
          confirmLabel={t.keyDeleteConfirm}
          cancelLabel={strings.conversation.cancel}
          pending={deleteKey.isPending}
          onClose={() => setAsking(false)}
          onConfirm={() =>
            deleteKey.mutate(undefined, {
              onSuccess: () => {
                setAsking(false);
                setApiKey("");
                notify(t.keyDeleted);
              },
              onError: (error) => {
                setAsking(false);
                notify(toChatError(error).message, "error");
              },
            })
          }
        />
      ) : null}
    </form>
  );
}
