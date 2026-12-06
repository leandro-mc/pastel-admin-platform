import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import {
  Alert,
  Button,
  CheckboxField,
  SelectField,
  TextField,
} from "@/core/ui";
import {
  leadStages,
  useCreateSample,
  useEnroll,
  useLeadStage,
  useSequences,
  type LeadDetail,
  type LeadStage,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { fieldMessage } from "../../../errors";
import {
  formatDate,
  formatKg,
  formatNumber,
  parseDecimal,
  todayIso,
} from "../../../format";
import { cosechaPaths, cosechaPermissions } from "../../../paths";
import { strings } from "../../../strings";
import { secondaryButton } from "../../../styles";
import { OutcomeReport } from "../outreach/OutcomeReport";
import { FormDialog, link, Score } from "../shared";

const t = strings.market;
const f = t.lead;

export function StagePanel({
  lead,
  canManage,
}: {
  lead: LeadDetail;
  canManage: boolean;
}) {
  const move = useLeadStage();
  const [stage, setStage] = useState(lead.stage as LeadStage);
  const [reason, setReason] = useState(lead.lostReason ?? "");
  // «Cliente» solo se alcanza convirtiéndolo en comprador.
  const options = leadStages
    .filter((value) => value !== "Client" || lead.buyerId !== null)
    .map((value) => ({ value, label: t.stages[value] }));

  const submit = (event: FormEvent) => {
    event.preventDefault();
    move.mutate({
      leadId: lead.id,
      stage,
      lostReason: stage === "Lost" ? reason : undefined,
      version: lead.version,
    });
  };

  return (
    <Panel
      title={f.score}
      description={f.scoreHint}
      actions={<Score value={lead.score.total} />}
    >
      <ul className="flex flex-col gap-1">
        {lead.score.parts.map((part) => (
          <li key={part.code} className="flex justify-between gap-3 text-xs">
            <span className="min-w-0 text-fg-secondary">
              <span className="font-semibold text-fg">
                {t.scoreParts[part.code] ?? part.code}
              </span>{" "}
              · {part.detail}
            </span>
            <span className="shrink-0 tabular-nums">
              {formatNumber(part.points)}/{formatNumber(part.weight)}
            </span>
          </li>
        ))}
      </ul>
      {lead.score.missingRequirements.length > 0 ? (
        <Alert
          variant="warning"
          message={f.missing(
            lead.score.missingRequirements
              .map((code) => t.requirements[code] ?? code)
              .join(", "),
          )}
        />
      ) : null}
      {canManage ? (
        <form
          onSubmit={submit}
          noValidate
          className="flex flex-col gap-2 border-t border-line pt-2"
        >
          <SelectField
            label={f.stageTitle}
            value={stage}
            options={options}
            onChange={(event) => setStage(event.target.value as LeadStage)}
          />
          {stage === "Lost" ? (
            <TextField
              label={f.lostReason}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
              error={fieldMessage(move.error, "lostReason")}
              maxLength={300}
            />
          ) : null}
          <FormAlert error={move.error} />
          {stage !== lead.stage ? (
            <Button
              type="submit"
              variant="secondary"
              className="self-end"
              loading={move.isPending}
              loadingLabel={strings.common.saving}
            >
              {f.applyStage}
            </Button>
          ) : null}
        </form>
      ) : null}
    </Panel>
  );
}

export function SequencePanel({
  lead,
  canManage,
}: {
  lead: LeadDetail;
  canManage: boolean;
}) {
  const sequences = useSequences();
  const enroll = useEnroll();
  const available = (sequences.data ?? []).filter(
    (sequence) => sequence.isActive,
  );
  const reachable = lead.contacts.filter(
    (contact) => !contact.suppressed && (contact.email || contact.phone),
  );
  const [sequenceId, setSequenceId] = useState("");
  const [chosen, setChosen] = useState<string[]>(
    reachable
      .filter((contact) => contact.isPrimary)
      .map((contact) => contact.id),
  );
  const selected =
    sequenceId ||
    available.find((sequence) => sequence.language === lead.language)?.id ||
    available[0]?.id ||
    "";
  const closed =
    lead.stage === "Lost" ||
    lead.stage === "DoNotContact" ||
    lead.stage === "Client";

  const submit = (event: FormEvent) => {
    event.preventDefault();
    enroll.mutate({
      leadId: lead.id,
      sequenceId: selected,
      contactIds: chosen,
    });
  };

  return (
    <Panel
      title={f.sequence}
      actions={
        <Link to={cosechaPaths.outreach} className={link}>
          {t.tabs.outreach}
        </Link>
      }
    >
      {lead.enrollments.length > 0 ? (
        <ul className="flex flex-col divide-y divide-line">
          {lead.enrollments.map((item) => (
            <li key={item.id} className="py-1 text-sm">
              <span className="font-medium text-fg">{item.contactName}</span> ·{" "}
              {item.sequenceName}
              <span className="block text-xs text-muted">
                {f.enrollmentStatus[item.status] ?? item.status} ·{" "}
                {f.stepOf(item.nextStep, item.steps)}
                {item.status === "Active" && item.nextDueOn
                  ? ` · ${formatDate(item.nextDueOn)}`
                  : ""}
                {item.stopReason ? ` · ${item.stopReason}` : ""}
              </span>
              {canManage && item.nextStep > 0 && item.status !== "Stopped" ? (
                <OutcomeReport enrollmentId={item.id} />
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
      {canManage && !closed ? (
        available.length === 0 ? (
          <p className="text-sm text-muted">{f.noSequences}</p>
        ) : reachable.length === 0 ? (
          <p className="text-sm text-muted">{f.noReachable}</p>
        ) : (
          <form onSubmit={submit} noValidate className="flex flex-col gap-2">
            <SelectField
              label={f.sequence}
              value={selected}
              options={available.map((s) => ({ value: s.id, label: s.name }))}
              onChange={(event) => setSequenceId(event.target.value)}
            />
            <div className="flex flex-col">
              {reachable.map((contact) => (
                <CheckboxField
                  key={contact.id}
                  label={contact.name}
                  checked={chosen.includes(contact.id)}
                  onChange={(event) =>
                    setChosen((list) =>
                      event.target.checked
                        ? [...list, contact.id]
                        : list.filter((id) => id !== contact.id),
                    )
                  }
                />
              ))}
            </div>
            <FormAlert error={enroll.error} />
            <Button
              type="submit"
              variant="secondary"
              className="self-end"
              disabled={chosen.length === 0}
              loading={enroll.isPending}
              loadingLabel={strings.common.saving}
            >
              {f.enroll}
            </Button>
          </form>
        )
      ) : null}
    </Panel>
  );
}

function SampleDialog({
  lead,
  onClose,
}: {
  lead: LeadDetail;
  onClose: () => void;
}) {
  const create = useCreateSample();
  const [kg, setKg] = useState("2");
  const [invalid, setInvalid] = useState(false);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const value = parseDecimal(kg);
    setInvalid(value === null);
    if (value !== null)
      create.mutate(
        { leadId: lead.id, kg: value, requestedOn: todayIso() },
        { onSuccess: onClose },
      );
  };

  return (
    <FormDialog
      title={f.sample}
      description={lead.organization}
      onClose={onClose}
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <TextField
          label={f.sampleKg}
          inputMode="decimal"
          value={kg}
          onChange={(event) => setKg(event.target.value)}
          error={
            invalid
              ? strings.common.invalidNumber
              : fieldMessage(create.error, "kg")
          }
        />
        <FormAlert error={create.error} />
        <Button
          type="submit"
          className="self-end"
          loading={create.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.save}
        </Button>
      </form>
    </FormDialog>
  );
}

export function SalesPanel({
  lead,
  canManage,
}: {
  lead: LeadDetail;
  canManage: boolean;
}) {
  const { hasPermission } = useAuth();
  const [asking, setAsking] = useState(false);
  return (
    <Panel title={f.salesTitle}>
      {canManage ? (
        <div className="flex flex-wrap gap-2">
          <button
            type="button"
            onClick={() => setAsking(true)}
            className={secondaryButton}
          >
            {f.sample}
          </button>
          <Link
            to={`${cosechaPaths.newQuote}?prospecto=${lead.id}`}
            className={secondaryButton}
          >
            {f.quote}
          </Link>
        </div>
      ) : null}
      {lead.samples.map((sample) => (
        <p key={sample.id} className="text-sm">
          <Link to={cosechaPaths.samples} className={link}>
            {f.sampleLine(formatKg(sample.kg))}
          </Link>{" "}
          <span className="text-muted">
            {t.samples.statuses[sample.status]} ·{" "}
            {formatDate(sample.receivedOn ?? sample.requestedOn)}
            {sample.feedback ? ` · ${sample.feedback}` : ""}
          </span>
        </p>
      ))}
      {lead.quotes.map((quote) => (
        <p key={quote.id} className="text-sm">
          <Link to={cosechaPaths.quote(quote.id)} className={link}>
            {t.quotes.number(quote.number)}
          </Link>{" "}
          <span className="text-muted">
            {t.quotes.statuses[quote.status]} · {quote.currency}{" "}
            {formatNumber(quote.total)} · {formatDate(quote.validUntil)}
          </span>
        </p>
      ))}
      {lead.buyerId && hasPermission(cosechaPermissions.buyersRead) ? (
        <Link to={cosechaPaths.buyer(lead.buyerId)} className={link}>
          {f.openBuyer}
        </Link>
      ) : null}
      {asking ? (
        <SampleDialog lead={lead} onClose={() => setAsking(false)} />
      ) : null}
    </Panel>
  );
}
