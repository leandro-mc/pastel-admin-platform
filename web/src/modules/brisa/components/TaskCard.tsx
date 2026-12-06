import { Check, CheckCheck, CircleCheck, Flag, Pencil } from "lucide-react";
import type { CSSProperties } from "react";
import type { Task } from "../api/schemas";
import { formatShort } from "../domain/calendar";
import { isOverdue } from "../domain/dates";
import { priorityNames, strings } from "../strings";
import { PriorityDot } from "./PriorityDot";
import { focusRing, taskSurfaceClass } from "./styles";

type TaskCardProps = {
  task: Task;
  today: string;
  zone: string;
  busy: boolean;
  onToggle: (task: Task) => void;
  onOpen: (task: Task) => void;
};

/**
 * Tarjeta de un día en la Semana: título (abre el editor), prioridad, fecha límite y marcar con un toque. En teléfono se ve
 * como en la app Android (prioridad arriba, toda la tarjeta abre el editor) con un círculo para marcar.
 */
export function TaskCard({
  task,
  today,
  zone,
  busy,
  onToggle,
  onOpen,
}: TaskCardProps) {
  const overdue = isOverdue(task, today, zone);
  const toggleProps = {
    onClick: () => onToggle(task),
    disabled: busy,
    "aria-pressed": task.completed,
    "aria-label": task.completed
      ? strings.task.markOpen(task.title)
      : strings.task.markDone(task.title),
    title: task.completed ? strings.editor.markOpen : strings.editor.markDone,
  };

  return (
    <article
      style={{ "--task-color": task.colorHex } as CSSProperties}
      className={`relative flex flex-col gap-1 rounded-xl border border-line px-2.5 py-2 text-fg max-md:gap-1.5 max-md:rounded-2xl max-md:px-3 max-md:pt-0.5 max-md:pb-3 ${taskSurfaceClass} ${task.completed ? "opacity-80" : ""}`}
    >
      <button
        type="button"
        onClick={() => onOpen(task)}
        aria-label={strings.task.edit(task.title)}
        className={`min-h-0! w-full text-left text-[0.82rem] leading-snug font-bold wrap-anywhere max-md:text-[0.95rem] max-md:font-semibold max-md:after:absolute max-md:after:inset-0 md:pointer-coarse:min-h-11! ${focusRing} ${task.completed ? "line-through" : ""}`}
      >
        {task.title}
      </button>

      <div className="flex items-center justify-between gap-1 max-md:order-first max-md:min-h-11">
        <p className="flex flex-wrap items-center gap-x-1.5 text-[0.66rem] font-bold uppercase">
          <PriorityDot priority={task.priority} />
          <span>
            <span className="sr-only">{strings.task.priorityPrefix} </span>
            {priorityNames[task.priority]}
          </span>
          {/* En teléfono lo hecho ya se ve en el círculo, el tachado y el grupo HECHAS. */}
          {task.completed ? (
            <span className="max-md:sr-only">· {strings.task.done}</span>
          ) : null}
          {overdue ? (
            <span className="text-danger max-md:basis-full dark:text-fg">
              <span aria-hidden="true" className="max-md:hidden">
                ·{" "}
              </span>
              {strings.task.overdue}
            </span>
          ) : null}
        </p>
        <button
          type="button"
          {...toggleProps}
          className={`relative z-10 -mr-2.5 inline-grid size-11 shrink-0 place-items-center text-fg-secondary disabled:opacity-60 md:hidden dark:text-fg ${focusRing}`}
        >
          <DoneMark done={task.completed} />
        </button>
      </div>

      {task.dueDate ? (
        <p className="flex items-center gap-1 text-[0.68rem] text-fg-secondary dark:text-fg">
          <Flag aria-hidden="true" className="size-3 shrink-0 max-md:hidden" />
          {strings.task.deadline(formatShort(task.dueDate))}
        </p>
      ) : null}

      <div className="flex items-center justify-between gap-1 max-md:hidden">
        <button
          type="button"
          {...toggleProps}
          className={`inline-flex min-h-8! items-center gap-1 border border-fg/20 bg-surface/60 px-2 text-[0.7rem] font-bold hover:bg-surface disabled:opacity-60 pointer-coarse:min-h-11! ${focusRing}`}
        >
          {task.completed ? (
            <CheckCheck aria-hidden="true" className="size-3.5" />
          ) : (
            <CircleCheck aria-hidden="true" className="size-3.5" />
          )}
          {strings.task.done}
        </button>
        <button
          type="button"
          onClick={() => onOpen(task)}
          aria-label={strings.task.editNamed(task.title)}
          title={strings.task.editShort}
          className={`inline-grid size-8 min-h-8! place-items-center hover:bg-surface/60 pointer-coarse:size-11 ${focusRing}`}
        >
          <Pencil aria-hidden="true" className="size-3.5" />
        </button>
      </div>
    </article>
  );
}

/**
 * Marca para marcar en teléfono: si falta por hacer, un check tenue dentro del círculo (invita a tocarlo); si ya está
 * hecha, el círculo relleno.
 */
export function DoneMark({ done }: { done: boolean }) {
  if (!done)
    return (
      <CircleCheck aria-hidden="true" className="size-6 opacity-55 md:hidden" />
    );
  return (
    <span
      aria-hidden="true"
      className="grid size-5 place-items-center rounded-full bg-accent-strong text-on-accent md:hidden"
    >
      <Check className="size-3.5" strokeWidth={3} />
    </span>
  );
}

/** Marca de estado de una tarea en las listas: icono o texto, nunca solo color. */
export function StateBadge({
  done,
  overdue,
}: {
  done: boolean;
  overdue: boolean;
}) {
  if (done)
    return (
      <span className="inline-flex items-center gap-1 rounded-md bg-success-soft px-1.5 py-0.5 text-[0.7rem] font-bold text-success">
        <Check aria-hidden="true" className="size-3" />
        {strings.task.done}
      </span>
    );
  if (!overdue) return null;
  return (
    <span className="rounded-md bg-danger-soft px-1.5 py-0.5 text-[0.7rem] font-bold text-danger">
      {strings.task.overdue}
    </span>
  );
}
