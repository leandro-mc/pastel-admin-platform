import { useState, type FormEvent } from "react";
import { Button, SelectField, TextField } from "@/core/ui";
import {
  useLeadActivity,
  useScripts,
  type LeadDetail,
} from "../../../api/market";
import { useFormatDateTime } from "../../../api/zone";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { TextArea } from "../../../components/TextArea";
import { fieldMessage } from "../../../errors";
import { strings } from "../../../strings";
import { orUndefined, toOptions } from "../shared";

const t = strings.market.lead;

function Script({ lead }: { lead: LeadDetail }) {
  const scripts = useScripts();
  const mine = (scripts.data?.items ?? []).filter(
    (script) => script.language === lead.language,
  );
  if (mine.length === 0) return null;
  return (
    <div className="flex flex-col gap-1">
      {mine.map((script) => (
        <details
          key={script.id}
          className="rounded-lg border border-line px-3 py-1.5"
        >
          <summary className="cursor-pointer text-sm font-medium text-accent-strong">
            {t.script}: {script.title}
          </summary>
          <p className="pt-1 text-sm whitespace-pre-line text-fg-secondary">
            {script.body}
          </p>
        </details>
      ))}
    </div>
  );
}

function LogForm({ lead }: { lead: LeadDetail }) {
  const log = useLeadActivity();
  const empty = {
    kind: "Call",
    outcome: "",
    text: "",
    nextAction: lead.nextAction ?? "",
    nextActionOn: lead.nextActionOn ?? "",
  };
  const [data, setData] = useState(empty);
  const set =
    (key: keyof typeof empty) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const talked = data.kind !== "Note";

  const submit = (event: FormEvent) => {
    event.preventDefault();
    log.mutate(
      {
        leadId: lead.id,
        kind: data.kind,
        outcome: talked ? orUndefined(data.outcome) : undefined,
        text: orUndefined(data.text),
        nextAction: orUndefined(data.nextAction),
        nextActionOn: data.nextActionOn === "" ? null : data.nextActionOn,
      },
      {
        onSuccess: () =>
          setData((current) => ({ ...current, outcome: "", text: "" })),
      },
    );
  };

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-2">
      <div className="grid gap-2 sm:grid-cols-2">
        <SelectField
          label={t.kind}
          value={data.kind}
          options={toOptions(t.logKinds)}
          onChange={set("kind")}
        />
        {talked ? (
          <SelectField
            label={t.outcome}
            value={data.outcome}
            placeholder={strings.common.none}
            options={toOptions(t.outcomes)}
            onChange={set("outcome")}
          />
        ) : null}
      </div>
      {data.kind === "Call" ? <Script lead={lead} /> : null}
      <TextArea
        label={t.text}
        value={data.text}
        onChange={set("text")}
        error={fieldMessage(log.error, "text")}
        maxLength={2000}
        rows={2}
      />
      <div className="grid items-end gap-2 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_auto]">
        <TextField
          label={t.nextAction}
          value={data.nextAction}
          onChange={set("nextAction")}
          maxLength={200}
        />
        <TextField
          label={t.nextActionOn}
          type="date"
          value={data.nextActionOn}
          onChange={set("nextActionOn")}
        />
        <Button
          type="submit"
          loading={log.isPending}
          loadingLabel={strings.common.saving}
        >
          {t.record}
        </Button>
      </div>
      <FormAlert error={log.error} />
    </form>
  );
}

/** Registrar lo que pasó (y el siguiente paso) y consultar el historial del prospecto. */
export function FollowUp({
  lead,
  canManage,
}: {
  lead: LeadDetail;
  canManage: boolean;
}) {
  const formatDateTime = useFormatDateTime();
  return (
    <>
      {canManage ? (
        <Panel title={t.log}>
          <LogForm lead={lead} />
        </Panel>
      ) : null}
      <Panel title={t.history}>
        {lead.activities.length === 0 ? (
          <p className="text-sm text-muted">{t.noHistory}</p>
        ) : (
          <ol className="flex flex-col divide-y divide-line">
            {lead.activities.map((activity) => (
              <li key={activity.id} className="py-1.5">
                <p className="text-sm font-medium text-fg">
                  {t.activityKinds[activity.kind] ?? activity.kind}
                  {activity.outcome ? (
                    <span className="font-normal text-fg-secondary">
                      {" "}
                      · {t.outcomeText(activity.outcome)}
                    </span>
                  ) : null}
                </p>
                {activity.text ? (
                  <p className="text-sm whitespace-pre-line text-fg-secondary">
                    {activity.text}
                  </p>
                ) : null}
                <p className="text-xs text-muted">
                  {[formatDateTime(activity.occurredAt), activity.by]
                    .filter(Boolean)
                    .join(" · ")}
                </p>
              </li>
            ))}
          </ol>
        )}
      </Panel>
    </>
  );
}
