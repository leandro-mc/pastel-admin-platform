import type { Blocker } from "react-router";
import { ConfirmDialog } from "@/core/ui";
import { strings } from "../strings";

const t = strings.editorial.leave;

/** Pregunta si se descartan los cambios sin guardar: «Volver» sigue editando; la otra opción los pierde. */
export function DiscardDialog({
  onKeep,
  onDiscard,
}: {
  onKeep: () => void;
  onDiscard: () => void;
}) {
  return (
    <ConfirmDialog
      title={t.title}
      message={t.message}
      confirmLabel={t.confirm}
      cancelLabel={t.stay}
      onConfirm={onDiscard}
      onClose={onKeep}
    />
  );
}

/** Se muestra cuando `useLeaveGuard` bloqueó un cambio de pantalla. */
export function LeaveGuard({ blocker }: { blocker: Blocker }) {
  if (blocker.state !== "blocked") return null;
  return (
    <DiscardDialog
      onKeep={() => blocker.reset()}
      onDiscard={() => blocker.proceed()}
    />
  );
}
