import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import {
  Button,
  SelectField,
  StateView,
  TextField,
  type BadgeVariant,
} from "@/core/ui";
import { useSamples, useUpdateSample, type Sample } from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import {
  formatCrc,
  formatDate,
  formatKg,
  parseDecimal,
  toFieldText,
} from "../../format";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import {
  ghostButton,
  secondaryButton,
  td,
  tdNumber,
  th,
  thNumber,
} from "../../styles";
import {
  FormDialog,
  link,
  MarketShell,
  orUndefined,
  Tag,
  toOptions,
  useCanManageMarket,
} from "./shared";

const t = strings.market.samples;
const variants: Record<string, BadgeVariant> = {
  Requested: "neutral",
  Sent: "accent",
  Received: "warning",
  Feedback: "success",
  Cancelled: "danger",
};
const nextStatus: Record<string, string> = {
  Requested: "Sent",
  Sent: "Received",
  Received: "Feedback",
};

type Change = { sample: Sample; status: string };

function SampleDialog({
  sample,
  status,
  onClose,
}: Change & { onClose: () => void }) {
  const update = useUpdateSample();
  const [courier, setCourier] = useState(sample.courier ?? "");
  const [tracking, setTracking] = useState(sample.tracking ?? "");
  const [cost, setCost] = useState(toFieldText(sample.costCrc));
  const [feedback, setFeedback] = useState(sample.feedback ?? "");
  const [invalid, setInvalid] = useState(false);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const value = cost.trim() === "" ? null : parseDecimal(cost);
    const bad = cost.trim() !== "" && value === null;
    setInvalid(bad);
    if (bad) return;
    update.mutate(
      {
        sampleId: sample.id,
        status,
        courier: orUndefined(courier),
        tracking: orUndefined(tracking),
        costCrc: value,
        feedback: orUndefined(feedback),
        version: sample.version,
      },
      { onSuccess: onClose },
    );
  };

  return (
    <FormDialog
      title={
        status === "Cancelled" ? t.cancel : (t.next[sample.status] ?? t.title)
      }
      description={`${sample.organization} · ${formatKg(sample.kg)}`}
      onClose={onClose}
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        {status === "Cancelled" ? (
          <p className="text-sm text-fg-secondary">{t.cancelBody}</p>
        ) : (
          <>
            <div className="grid gap-3 sm:grid-cols-3">
              <TextField
                label={t.courier}
                value={courier}
                onChange={(event) => setCourier(event.target.value)}
                maxLength={80}
              />
              <TextField
                label={t.tracking}
                value={tracking}
                onChange={(event) => setTracking(event.target.value)}
                maxLength={80}
              />
              <TextField
                label={t.cost}
                inputMode="decimal"
                value={cost}
                onChange={(event) => setCost(event.target.value)}
                error={
                  invalid
                    ? strings.common.invalidNumber
                    : fieldMessage(update.error, "costCrc")
                }
              />
            </div>
            {status === "Feedback" ? (
              <TextArea
                label={t.feedback}
                value={feedback}
                onChange={(event) => setFeedback(event.target.value)}
                error={fieldMessage(update.error, "feedback")}
                maxLength={1000}
              />
            ) : null}
          </>
        )}
        <FormAlert error={update.error} />
        <Button
          type="submit"
          className="self-end"
          loading={update.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.confirm}
        </Button>
      </form>
    </FormDialog>
  );
}

/** Muestras enviadas a prospectos: estado, costo de mercadeo y opinión. */
export function Component() {
  const canManage = useCanManageMarket();
  const [status, setStatus] = useState("");
  const samples = useSamples(status);
  const [change, setChange] = useState<Change>();
  return (
    <MarketShell title={t.title} description={t.hint}>
      <Panel>
        <div className="max-w-xs">
          <SelectField
            label={t.columns.status}
            value={status}
            placeholder={strings.common.all}
            options={toOptions(t.statuses)}
            onChange={(event) => setStatus(event.target.value)}
          />
        </div>
        <QueryState query={samples}>
          {(data) =>
            data.items.length === 0 ? (
              <StateView
                status="empty"
                title={t.empty}
                description={t.emptyHint}
              />
            ) : (
              <>
                <p className="text-xs text-muted">
                  {t.totals(
                    data.out,
                    data.awaitingFeedback,
                    formatCrc(data.totalCostCrc),
                  )}
                </p>
                <DataTable className="md:min-w-[52rem]">
                  <thead>
                    <tr>
                      <th className={th}>{t.columns.lead}</th>
                      <th className={thNumber}>{t.columns.kg}</th>
                      <th className={th}>{t.columns.status}</th>
                      <th className={th}>{t.columns.courier}</th>
                      <th className={th}>{t.columns.requested}</th>
                      <th className={th}>{t.columns.received}</th>
                      <th className={thNumber}>{t.columns.cost}</th>
                      {canManage ? (
                        <th className={th}>
                          {strings.market.outreach.actions}
                        </th>
                      ) : null}
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((sample) => (
                      <tr key={sample.id}>
                        <td className={td}>
                          <Link
                            to={cosechaPaths.lead(sample.leadId)}
                            className={link}
                          >
                            {sample.organization}
                          </Link>
                          {sample.feedback ? (
                            <span className="block text-xs font-normal text-muted">
                              {sample.feedback}
                            </span>
                          ) : null}
                        </td>
                        <td className={tdNumber}>{formatKg(sample.kg)}</td>
                        <td className={td}>
                          <span className="flex flex-wrap gap-1">
                            <Tag variant={variants[sample.status] ?? "neutral"}>
                              {t.statuses[sample.status] ?? sample.status}
                            </Tag>
                            {sample.needsFollowUp ? (
                              <Tag variant="warning">{t.followUp}</Tag>
                            ) : null}
                          </span>
                        </td>
                        <td className={td}>
                          {[sample.courier, sample.tracking]
                            .filter(Boolean)
                            .join(" · ") || strings.common.none}
                        </td>
                        <td className={td}>{formatDate(sample.requestedOn)}</td>
                        <td className={td}>{formatDate(sample.receivedOn)}</td>
                        <td className={tdNumber}>
                          {formatCrc(sample.costCrc)}
                        </td>
                        {canManage ? (
                          <td className={td}>
                            <span className="flex flex-wrap gap-1">
                              {nextStatus[sample.status] ? (
                                <button
                                  type="button"
                                  onClick={() =>
                                    setChange({
                                      sample,
                                      status: nextStatus[sample.status] ?? "",
                                    })
                                  }
                                  className={`${secondaryButton} px-2!`}
                                >
                                  {t.next[sample.status]}
                                </button>
                              ) : null}
                              {nextStatus[sample.status] ? (
                                <button
                                  type="button"
                                  onClick={() =>
                                    setChange({ sample, status: "Cancelled" })
                                  }
                                  className={`${ghostButton} px-2!`}
                                >
                                  {strings.common.cancel}
                                </button>
                              ) : null}
                            </span>
                          </td>
                        ) : null}
                      </tr>
                    ))}
                  </tbody>
                </DataTable>
              </>
            )
          }
        </QueryState>
      </Panel>
      {change ? (
        <SampleDialog {...change} onClose={() => setChange(undefined)} />
      ) : null}
    </MarketShell>
  );
}
