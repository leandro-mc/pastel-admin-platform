import { ShieldAlert } from "lucide-react";
import { useEffect, useId, useRef, useState } from "react";
import { Button } from "@/core/ui";
import type { ToolPart } from "../api/schemas";
import { isExpired, timeOf } from "../state/toolArguments";
import { useAppName } from "../state/useAppName";
import { strings } from "../strings";
import { ArgumentList } from "./ToolCard";

type Props = {
  part: ToolPart;
  /** Hay un flujo en curso: no se puede decidir hasta que termine. */
  locked: boolean;
  /** Apareció durante esta sesión (no al reabrir la conversación): mueve el foco a la tarjeta. */
  focusOnMount: boolean;
  onDecide: (actionId: string, decision: "approve" | "reject") => void;
};

/** Pasa a `true` en el instante en que vence la confirmación, sin que la persona tenga que recargar. */
function useExpiry(iso: string | undefined): boolean {
  const [expired, setExpired] = useState(() => isExpired(iso));
  useEffect(() => {
    if (!iso) return;
    const left = new Date(iso).getTime() - Date.now();
    if (left <= 0) {
      setExpired(true);
      return;
    }
    const timer = window.setTimeout(
      () => setExpired(true),
      Math.min(left, 2 ** 31 - 1),
    );
    return () => window.clearTimeout(timer);
  }, [iso]);
  return expired;
}

/**
 * Confirmación de una acción que el servidor no ejecuta sin un clic (eliminar y alto impacto). Muestra qué se va a hacer y con
 * qué datos; «Cancelar» es la salida segura (Escape también). Viene de `GET /conversations/{id}`, así que sobrevive a recargar.
 */
export function ConfirmCard({ part, locked, focusOnMount, onDecide }: Props) {
  const t = strings.confirm;
  const titleId = useId();
  const card = useRef<HTMLElement>(null);
  const appName = useAppName();
  const expired = useExpiry(part.expiresAt);
  const until = timeOf(part.expiresAt);
  const busy = locked || part.deciding !== undefined;
  const actionId = part.actionId;
  const destructive = part.scope === "delete";

  useEffect(() => {
    if (focusOnMount) card.current?.focus();
  }, [focusOnMount]);

  // Escape cancela (la salida segura) mientras la tarjeta tiene el foco y se puede decidir.
  const canCancel = Boolean(actionId) && !busy && !expired;
  useEffect(() => {
    const element = card.current;
    if (!element || !canCancel || !actionId) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.stopPropagation();
      onDecide(actionId, "reject");
    };
    element.addEventListener("keydown", onKeyDown);
    return () => element.removeEventListener("keydown", onKeyDown);
  }, [canCancel, actionId, onDecide]);

  if (!actionId) return null;

  return (
    <section
      ref={card}
      role="group"
      tabIndex={-1}
      aria-labelledby={titleId}
      className="rounded-xl border border-l-4 border-warning/50 border-l-warning bg-warning-soft p-4 outline-none focus-visible:ring-3 focus-visible:ring-accent-strong/45"
    >
      <div className="flex items-start gap-3">
        <ShieldAlert
          aria-hidden="true"
          className="mt-0.5 size-5 shrink-0 text-warning"
        />
        <div className="min-w-0 flex-1 space-y-3">
          <div>
            <h3 id={titleId} className="font-semibold text-fg">
              {t.title}
            </h3>
            <p className="text-sm break-words text-fg">
              {t.intro(part.label, appName(part.module))}
            </p>
          </div>
          <div className="rounded-lg bg-surface p-3">
            <p className="mb-2 text-xs font-medium text-muted">{t.affects}</p>
            <ArgumentList args={part.arguments} />
          </div>
          {destructive ? (
            <p className="text-sm font-medium text-fg">{t.deleteWarning}</p>
          ) : null}
          <p
            role="status"
            aria-live="polite"
            className="text-sm text-fg-secondary"
          >
            {expired
              ? t.expired
              : part.deciding
                ? t.working
                : until
                  ? t.expiresAt(until)
                  : ""}
          </p>
          {expired ? null : (
            <div className="flex flex-wrap justify-end gap-2">
              <Button
                variant="secondary"
                disabled={busy}
                loading={part.deciding === "reject"}
                loadingLabel={t.working}
                onClick={() => onDecide(actionId, "reject")}
              >
                {t.cancel}
              </Button>
              <Button
                variant={destructive ? "danger" : "primary"}
                disabled={busy}
                loading={part.deciding === "approve"}
                loadingLabel={t.working}
                onClick={() => onDecide(actionId, "approve")}
              >
                {t.confirm}
              </Button>
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
