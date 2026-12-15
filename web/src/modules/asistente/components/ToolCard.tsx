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
import { Button } from "@/core/ui";
import { useToolResult } from "../api/queries";
import type { ToolPart, ToolStatus } from "../api/schemas";
import { looksLikeJson } from "../state/resultView";
import { argumentRows } from "../state/toolArguments";
import { useAppName } from "../state/useAppName";
import { strings } from "../strings";
import { DataView } from "./DataView";

const look: Record<
  ToolStatus,
  { Icon: LucideIcon; tone: string; spin?: true }
> = {
  running: {
    Icon: LoaderCircle,
    tone: "text-accent-strong",
    spin: true,
  },
  ok: { Icon: CircleCheck, tone: "text-success" },
  error: { Icon: CircleAlert, tone: "text-danger" },
  denied: { Icon: Ban, tone: "text-danger" },
  pending_confirmation: { Icon: Clock, tone: "text-warning" },
  rejected: { Icon: Ban, tone: "text-muted" },
  expired: { Icon: Clock, tone: "text-muted" },
  interrupted: { Icon: CircleAlert, tone: "text-warning" },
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
  /** Conversación a la que pertenece; con ella se piden los datos guardados de la llamada. */
  conversationId: string | null;
  onUndo: (toolCallId: string) => void;
  busy: boolean;
};

/** Lo que se muestra como resumen: nunca un volcado de JSON (los pasos guardados antes de que el servidor dejara de volcarlo lo traen). */
function readableSummary(summary: string | undefined): string | undefined {
  const text = summary?.trim();
  return text && !looksLikeJson(text) ? text : undefined;
}

function ResultSection({
  conversationId,
  toolCallId,
}: {
  conversationId: string | null;
  toolCallId: string;
}) {
  const query = useToolResult(conversationId, toolCallId, true);
  const t = strings.tool;
  return (
    <section className="flex flex-col gap-1.5">
      <p className="text-xs font-medium text-muted">{t.obtained}</p>
      {query.isPending ? (
        <p role="status" className="text-sm text-muted">
          {t.loadingData}
        </p>
      ) : query.isError ? (
        <p className="text-sm text-muted">{t.dataUnavailable}</p>
      ) : (
        <DataView result={query.data.result} truncated={query.data.truncated} />
      )}
    </section>
  );
}

/**
 * Un paso del asistente en una línea: qué hizo, en qué app y cómo terminó. Los datos van colapsados detrás de «Ver datos»: lo que
 * se pidió y lo que se obtuvo, ordenados (se piden al servidor solo al abrir). Si se puede, «Deshacer».
 */
export function ToolCard({ part, conversationId, onUndo, busy }: Props) {
  const [open, setOpen] = useState(false);
  const appName = useAppName();
  const { Icon, tone, spin } = look[part.status];
  const t = strings.tool;
  const detailsId = `tool-${part.toolCallId}`;
  const hasArguments = argumentRows(part.arguments).length > 0;
  const hasResult =
    (part.status === "ok" || part.status === "error") &&
    conversationId !== null;
  const canOpen = hasArguments || hasResult;
  const canUndo = part.undoAvailable && part.status === "ok";
  const resolved =
    part.status === "rejected"
      ? strings.confirm.rejected
      : part.status === "expired"
        ? strings.confirm.expired
        : undefined;
  const summary = resolved ?? readableSummary(part.summary);

  return (
    <div className="rounded-xl border border-line bg-surface">
      <div className="flex items-center gap-2 py-0.5 pr-1 pl-3">
        <Icon
          aria-hidden="true"
          className={`size-5 shrink-0 ${tone} ${spin ? "animate-spin motion-reduce:animate-none" : ""}`}
        />
        <div className="min-w-0 flex-1 py-1.5">
          <p className="text-sm font-medium break-words text-fg">
            {part.label}
          </p>
          <p className="text-xs text-muted">
            {appName(part.module)}
            {part.status === "ok" ? (
              <span className="sr-only">{t.status.ok}</span>
            ) : (
              <>
                <span aria-hidden="true"> · </span>
                <span>{t.status[part.status]}</span>
              </>
            )}
          </p>
        </div>
        {canOpen ? (
          <button
            type="button"
            aria-expanded={open}
            aria-controls={detailsId}
            onClick={() => setOpen((value) => !value)}
            className="inline-flex min-h-11 shrink-0 items-center gap-1 rounded-lg px-2 text-sm font-medium text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
          >
            {open ? t.hideDetails : t.showDetails}
            <ChevronDown
              aria-hidden="true"
              className={`size-4 transition-transform motion-reduce:transition-none ${open ? "rotate-180" : ""}`}
            />
          </button>
        ) : null}
      </div>
      {summary ? (
        <p className="line-clamp-2 pr-3 pb-2 pl-10 text-xs break-words text-fg-secondary">
          {summary}
        </p>
      ) : null}
      {part.undo ? (
        <p
          role="status"
          className={`pr-3 pb-2 pl-10 text-sm ${part.undo.state === "failed" ? "text-danger" : "text-fg-secondary"}`}
        >
          {part.undo.state === "working" ? t.undoing : part.undo.text}
        </p>
      ) : null}
      {canUndo ? (
        <div className="pr-3 pb-2 pl-10">
          <Button
            variant="tonal"
            disabled={busy}
            onClick={() => onUndo(part.toolCallId)}
          >
            <Undo2 aria-hidden="true" className="size-4" />
            {t.undo}
          </Button>
        </div>
      ) : null}
      {open && canOpen ? (
        <div
          id={detailsId}
          className="mx-2 mb-2 flex flex-col gap-3 rounded-lg bg-surface-sunken p-3"
        >
          {hasArguments ? (
            <section className="flex flex-col gap-1.5">
              <p className="text-xs font-medium text-muted">{t.requested}</p>
              <ArgumentList args={part.arguments} />
            </section>
          ) : null}
          {hasResult ? (
            <ResultSection
              conversationId={conversationId}
              toolCallId={part.toolCallId}
            />
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
