import type { Priority } from "../domain/dates";
import { priorityDot } from "../strings";

/** Punto de color de una prioridad. Siempre acompaña a su texto: la prioridad nunca depende solo del color. */
export function PriorityDot({ priority }: { priority: Priority }) {
  return (
    <span
      aria-hidden="true"
      style={{ backgroundColor: priorityDot[priority] }}
      className="inline-block size-[7px] shrink-0 rounded-full"
    />
  );
}
