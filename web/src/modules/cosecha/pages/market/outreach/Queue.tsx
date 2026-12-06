import {
  CircleX,
  Copy,
  Mail,
  MessageCircle,
  TriangleAlert,
} from "lucide-react";
import { Link } from "react-router";
import { useNotify } from "@/core/notifications";
import { Alert, Button, StateView } from "@/core/ui";
import {
  useQueue,
  useRecordStep,
  useResumeOutreach,
  type Queue,
  type QueueItem,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { formatDate, formatNumber } from "../../../format";
import { cosechaPaths } from "../../../paths";
import { strings } from "../../../strings";
import { primaryButton, secondaryButton } from "../../../styles";
import { link, Tag } from "../shared";
import { OutcomeReport } from "./OutcomeReport";

const t = strings.market.outreach;

const fullText = (item: QueueItem) =>
  item.channel === "Email" ? `${item.body}\n\n${item.footer}` : item.body;
const mailLink = (item: QueueItem) =>
  `mailto:${item.email ?? ""}?subject=${encodeURIComponent(item.subject)}&body=${encodeURIComponent(fullText(item))}`;

function Guards({
  items,
}: {
  items: { code: string; level: string; message: string }[];
}) {
  if (items.length === 0) return null;
  return (
    <ul className="flex flex-col gap-0.5 text-xs">
      {items.map((guard) => {
        const Icon = guard.level === "Block" ? CircleX : TriangleAlert;
        return (
          <li
            key={guard.code}
            className={`flex gap-1.5 ${guard.level === "Block" ? "text-danger" : "text-warning"}`}
          >
            <Icon aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
            {guard.message}
          </li>
        );
      })}
    </ul>
  );
}

function Message({ item, canManage }: { item: QueueItem; canManage: boolean }) {
  const notify = useNotify();
  const record = useRecordStep();
  const blocked = !item.canSend;
  const ready = !blocked && !item.overCap;
  const advance = (outcome: "Sent" | "Skipped") =>
    record.mutate({
      enrollmentId: item.enrollmentId,
      step: item.step,
      outcome,
    });
  const copy = () =>
    void navigator.clipboard
      .writeText(
        item.channel === "Email"
          ? `${item.subject}\n\n${fullText(item)}`
          : item.body,
      )
      .then(
        () => notify(t.copied),
        () => notify(t.copyFailed),
      );

  return (
    <li className="flex flex-col gap-2 rounded-xl border border-line p-3">
      <div className="flex flex-wrap items-center gap-2">
        <Link to={cosechaPaths.lead(item.leadId)} className={link}>
          {item.organization}
        </Link>
        <span className="text-sm text-fg-secondary">
          {[
            item.contactName,
            item.channel === "Email" ? item.email : item.phoneDial,
          ]
            .filter(Boolean)
            .join(" · ")}
        </span>
        <Tag variant={blocked ? "danger" : "accent"}>
          {blocked ? t.blocked : t.channels[item.channel]}
        </Tag>
        <span className="ml-auto text-xs text-muted">
          {t.step(item.step, item.steps)} · {item.sequenceName} ·{" "}
          {formatDate(item.dueOn)}
        </span>
      </div>
      <Guards
        items={[
          ...item.guards.filter((guard) => guard.level !== "Ok"),
          ...(item.overCap
            ? [{ code: "cap", level: "Warn", message: t.overCap }]
            : []),
        ]}
      />
      <details className="rounded-lg bg-accent-soft/40 px-3 py-1.5">
        <summary className="cursor-pointer text-sm font-medium text-fg">
          {item.subject || t.body}
        </summary>
        <p className="pt-1 text-sm break-words whitespace-pre-line text-fg-secondary">
          {fullText(item)}
        </p>
      </details>
      {canManage ? (
        <div className="flex flex-wrap items-end gap-2">
          {ready && item.channel === "Email" && item.email ? (
            <a href={mailLink(item)} className={primaryButton}>
              <Mail aria-hidden="true" className="size-4" />
              {t.openMail}
            </a>
          ) : null}
          {ready && item.channel === "WhatsApp" && item.phoneDial ? (
            <a
              href={`https://wa.me/${item.phoneDial.replace(/\D/g, "")}?text=${encodeURIComponent(item.body)}`}
              target="_blank"
              rel="noopener noreferrer"
              className={primaryButton}
            >
              <MessageCircle aria-hidden="true" className="size-4" />
              WhatsApp
            </a>
          ) : null}
          {blocked ? null : (
            <>
              <button type="button" onClick={copy} className={secondaryButton}>
                <Copy aria-hidden="true" className="size-4" />
                {t.copy}
              </button>
              <Button
                variant="secondary"
                disabled={record.isPending || item.overCap}
                onClick={() => advance("Sent")}
              >
                {t.markSent}
              </Button>
            </>
          )}
          <Button
            variant="ghost"
            disabled={record.isPending}
            onClick={() => advance("Skipped")}
          >
            {t.skip}
          </Button>
          {item.step > 0 ? (
            <div className="ml-auto">
              <OutcomeReport enrollmentId={item.enrollmentId} />
            </div>
          ) : null}
        </div>
      ) : null}
      <FormAlert error={record.error} />
    </li>
  );
}

function Content({
  queue,
  canManage,
  onSetup,
}: {
  queue: Queue;
  canManage: boolean;
  onSetup: () => void;
}) {
  const resume = useResumeOutreach();
  const m = queue.metrics;
  return (
    <>
      {queue.sender.ready ? null : (
        <div className="flex flex-wrap items-center gap-2">
          <Alert variant="warning" message={t.notReady} />
          <button type="button" onClick={onSetup} className={secondaryButton}>
            {t.sender}
          </button>
        </div>
      )}
      {m.paused ? (
        <div className="flex flex-wrap items-center gap-2">
          <Alert variant="error" message={t.paused} />
          {canManage ? (
            <Button
              variant="secondary"
              loading={resume.isPending}
              loadingLabel={strings.common.saving}
              onClick={() => resume.mutate(undefined)}
            >
              {t.resume}
            </Button>
          ) : null}
        </div>
      ) : null}
      <FormAlert error={resume.error} />
      <p className="text-xs text-muted">
        {t.sentToday(m.sentToday, m.dailyCap)} ·{" "}
        {t.metrics(
          m.sent,
          formatNumber(m.bouncePct),
          formatNumber(m.complaintPct),
          m.replies,
        )}
      </p>
      {queue.items.length === 0 ? (
        <StateView status="empty" title={t.empty} description={t.emptyHint} />
      ) : (
        <ul className="flex flex-col gap-2">
          {queue.items.map((item) => (
            <Message
              key={`${item.enrollmentId}-${item.step}`}
              item={item}
              canManage={canManage}
            />
          ))}
        </ul>
      )}
    </>
  );
}

/** Mensajes de hoy: la app los prepara y comprueba las guardas; la persona los envía desde su correo y anota el resultado. */
export function QueuePanel({
  canManage,
  onSetup,
}: {
  canManage: boolean;
  onSetup: () => void;
}) {
  const queue = useQueue();
  return (
    <Panel title={t.queue} description={t.queueHint}>
      <QueryState query={queue}>
        {(data) => (
          <Content queue={data} canManage={canManage} onSetup={onSetup} />
        )}
      </QueryState>
    </Panel>
  );
}
