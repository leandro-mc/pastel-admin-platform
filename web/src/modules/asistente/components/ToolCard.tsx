import {
  Ban,
  ChevronDown,
  CircleAlert,
  CircleCheck,
  Clock,
  LoaderCircle,
  Undo2,
  type LucideIcon,
} from "lucide-react";
import { useState } from "react";
import { Badge, Button, type BadgeVariant } from "@/core/ui";
import type { ToolPart, ToolStatus } from "../api/schemas";
import { argumentRows } from "../state/toolArguments";
import { useAppName } from "../state/useAppName";
import { strings } from "../strings";

const look: Record<
  ToolStatus,
  { Icon: LucideIcon; tone: string; badge: BadgeVariant; spin?: true }
> = {
  running: {
    Icon: LoaderCircle,
    tone: "text-accent-strong",
    badge: "info",
    spin: true,
  },
  ok: { Icon: CircleCheck, tone: "text-success", badge: "success" },
  error: { Icon: CircleAlert, tone: "text-danger", badge: "danger" },
  denied: { Icon: Ban, tone: "text-danger", badge: "danger" },
  pending_confirmation: { Icon: Clock, tone: "text-warning", badge: "warning" },
  rejected: { Icon: Ban, tone: "text-muted", badge: "neutral" },
  expired: { Icon: Clock, tone: "text-muted", badge: "neutral" },
  interrupted: { Icon: CircleAlert, tone: "text-warning", badge: "warning" },
};

/** Lista «dato → valor» con los argumentos de una herramienta, legible para quien no conoce los nombres técnicos. */
export function ArgumentList({ args }: { args: unknown }) {
  const rows = argumentRows(args);
  if (rows.length === 0)
    return <p className="text-sm text-muted">{strings.tool.noArguments}</p>;
  return (
    <dl className="grid grid-cols-[minmax(0,9rem)_minmax(0,1fr)] gap-x-3 gap-y-1.5 text-sm">
      {rows.map((row, index) => (
        <div key={index} className="contents">
          <dt className="break-words text-muted">{row.label}</dt>
          <dd className="break-words whitespace-pre-wrap text-fg">
            {row.value}
          </dd>
        </div>
      ))}
    </dl>
  );
}

type Props = {
  part: ToolPart;
  onUndo: (toolCallId: string) => void;
  busy: boolean;
};

/** Qué hizo el asistente: herramienta en español, app, estado, resumen y, si se puede, «Deshacer». */
export function ToolCard({ part, onUndo, busy }: Props) {
  const [open, setOpen] = useState(false);
  const appName = useAppName();
  const { Icon, tone, badge, spin } = look[part.status];
  const t = strings.tool;
  const detailsId = `tool-${part.toolCallId}`;
  const hasArguments = argumentRows(part.arguments).length > 0;
  const canUndo = part.undoAvailable && part.status === "ok";
  const resolved =
    part.status === "rejected"
      ? strings.confirm.rejected
      : part.status === "expired"
        ? strings.confirm.expired
        : undefined;

  return (
    <div className="rounded-xl border border-line bg-surface p-3">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <Icon
          aria-hidden="true"
          className={`size-5 ${tone} ${spin ? "animate-spin motion-reduce:animate-none" : ""}`}
        />
        <span className="min-w-0 flex-1 font-medium break-words text-fg">
          {part.label}
        </span>
        <Badge variant="neutral">{appName(part.module)}</Badge>
        <Badge variant={badge}>{t.status[part.status]}</Badge>
      </div>
      {part.summary || resolved ? (
        <p className="mt-2 text-sm break-words text-fg-secondary">
          {resolved ?? part.summary}
        </p>
      ) : null}
      {part.undo ? (
        <p
          role="status"
          className={`mt-2 text-sm ${part.undo.state === "failed" ? "text-danger" : "text-fg-secondary"}`}
        >
          {part.undo.state === "working" ? t.undoing : part.undo.text}
        </p>
      ) : null}
      {hasArguments || canUndo ? (
        <div className="mt-1 flex flex-wrap items-center gap-1">
          {hasArguments ? (
            <button
              type="button"
              aria-expanded={open}
              aria-controls={detailsId}
              onClick={() => setOpen((value) => !value)}
              className="inline-flex min-h-11 items-center gap-1 rounded-lg px-2 text-sm font-medium text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
            >
              <ChevronDown
                aria-hidden="true"
                className={`size-4 transition-transform motion-reduce:transition-none ${open ? "rotate-180" : ""}`}
              />
              {open ? t.hideDetails : t.showDetails}
            </button>
          ) : null}
          {canUndo ? (
            <Button
              variant="tonal"
              disabled={busy}
              onClick={() => onUndo(part.toolCallId)}
            >
              <Undo2 aria-hidden="true" className="size-4" />
              {t.undo}
            </Button>
          ) : null}
        </div>
      ) : null}
      {open && hasArguments ? (
        <div id={detailsId} className="mt-1 rounded-lg bg-surface-sunken p-3">
          <ArgumentList args={part.arguments} />
        </div>
      ) : null}
    </div>
  );
}
