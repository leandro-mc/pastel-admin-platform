import { useState, type FormEvent } from "react";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { Alert, Button, TextField } from "@/core/ui";
import {
  useCosts,
  useSaveCosts,
  useSaveWeights,
  useWeights,
  type CostModel,
  type Weights,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { Stat } from "../../../components/Stat";
import { fieldMessage } from "../../../errors";
import { formatCrc, parseDecimal, toFieldText } from "../../../format";
import { cosechaPermissions } from "../../../paths";
import { strings } from "../../../strings";

const t = strings.market.route;

type CostsData = NonNullable<ReturnType<typeof useCosts>["data"]>;

function CostsForm({ data }: { data: CostsData }) {
  const notify = useNotify();
  const canManage = useAuth().hasPermission(cosechaPermissions.catalogManage);
  const save = useSaveCosts();
  const keys = Object.keys(t.costFields) as (keyof CostModel)[];
  const [texts, setTexts] = useState<Record<string, string>>(
    Object.fromEntries(keys.map((key) => [key, toFieldText(data.model[key])])),
  );
  const [invalid, setInvalid] = useState<string[]>([]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const entries = keys.map((key) => {
      const text = (texts[key] ?? "").trim();
      return [key, text === "" ? null : parseDecimal(text), text] as const;
    });
    const bad = entries
      .filter(([, value, text]) => text !== "" && value === null)
      .map(([key]) => key);
    setInvalid(bad);
    if (bad.length > 0) return;
    const body = Object.fromEntries(
      entries.map(([key, value]) => [key, value]),
    ) as CostModel;
    save.mutate(
      { ...body, version: data.version },
      { onSuccess: () => notify(strings.market.lead.saved) },
    );
  };

  return (
    <>
      {data.result ? (
        <div className="grid grid-cols-3 gap-2">
          <Stat label={t.base} value={formatCrc(data.result.basePerKg)} />
          <Stat
            label={t.withShrink}
            value={formatCrc(data.result.withShrinkPerKg)}
          />
          <Stat
            label={t.minimum}
            value={formatCrc(data.result.minPricePerKg)}
          />
        </div>
      ) : (
        <Alert variant="info" message={t.incomplete} />
      )}
      {canManage ? null : (
        <p className="text-xs text-muted">{t.costsPermission}</p>
      )}
      <form onSubmit={submit} noValidate>
        <fieldset disabled={!canManage} className="flex flex-col gap-3">
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
            {keys.map((key) => (
              <TextField
                key={key}
                label={t.costFields[key] ?? key}
                inputMode="decimal"
                value={texts[key] ?? ""}
                onChange={(event) =>
                  setTexts((current) => ({
                    ...current,
                    [key]: event.target.value,
                  }))
                }
                error={
                  invalid.includes(key)
                    ? strings.common.invalidNumber
                    : fieldMessage(save.error, key)
                }
              />
            ))}
          </div>
          <FormAlert error={save.error} />
          {canManage ? (
            <Button
              type="submit"
              className="self-end"
              loading={save.isPending}
              loadingLabel={strings.common.saving}
            >
              {strings.common.save}
            </Button>
          ) : null}
        </fieldset>
      </form>
    </>
  );
}

export function CostsPanel() {
  const costs = useCosts();
  return (
    <Panel title={t.costs} description={t.costsHint}>
      <QueryState query={costs}>
        {(data) => <CostsForm key={data.version} data={data} />}
      </QueryState>
    </Panel>
  );
}

function WeightsForm({
  value,
  version,
  canManage,
}: {
  value: Weights;
  version: number;
  canManage: boolean;
}) {
  const notify = useNotify();
  const save = useSaveWeights();
  const [weights, setWeights] = useState(value);
  const keys = Object.keys(weights) as (keyof Weights)[];
  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate(
      { ...weights, version },
      { onSuccess: () => notify(strings.market.lead.saved) },
    );
  };
  return (
    <form onSubmit={submit} noValidate>
      <fieldset disabled={!canManage} className="flex flex-col gap-3">
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
          {keys.map((key) => (
            <TextField
              key={key}
              label={strings.market.scoreParts[key] ?? key}
              type="number"
              min={0}
              max={100}
              value={weights[key]}
              onChange={(event) =>
                setWeights((current) => ({
                  ...current,
                  [key]: Number(event.target.value),
                }))
              }
            />
          ))}
        </div>
        <FormAlert error={save.error} />
        {canManage ? (
          <Button
            type="submit"
            className="self-end"
            loading={save.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
        ) : null}
      </fieldset>
    </form>
  );
}

export function WeightsPanel({ canManage }: { canManage: boolean }) {
  const weights = useWeights();
  return (
    <Panel title={t.weights} description={t.weightsHint}>
      <QueryState query={weights}>
        {(data) => (
          <WeightsForm
            key={data.version}
            value={data.value}
            version={data.version}
            canManage={canManage}
          />
        )}
      </QueryState>
    </Panel>
  );
}
