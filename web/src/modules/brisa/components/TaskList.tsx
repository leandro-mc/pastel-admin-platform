import { CircleCheck, Pencil, RotateCcw, type LucideIcon } from "lucide-react";
import type { CSSProperties } from "react";
import type { Task } from "../api/schemas";
import { formatShort } from "../domain/calendar";
import { isOverdue } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { PriorityDot } from "./PriorityDot";
import { focusRing, iconButtonClass, kickerClass, panelClass } from "./styles";
import { StateBadge } from "./TaskCard";

export type TaskRow = { task: Task; kicker: string; date: string };

type TaskListProps = {
  title: string;
  description: string;
  tag: string;
  rows: TaskRow[];
  empty: { icon: LucideIcon; title: string; description: string };
};

/** Lista de Vencidas y Fechas límite: barra del color de la tarea, fecha que la ordena, detalle y acciones. */
export function TaskList({ title, description, tag, rows, empty }: TaskListProps) {
  const { today, zone, edit, toggle, busyIds } = useBrisa();
  const EmptyIcon = empty.icon;

  return (
    <section className={`overflow-hidden ${panelClass}`}>
      <header className="flex items-center justify-between gap-3 border-b border-line px-4 py-2">
        <div>
          <h2 className="text-sm font-bold text-fg">{title}</h2>
          <p className="text-xs text-muted">{description}</p>
        </div>
        <span className="rounded-full border border-line px-2.5 py-0.5 text-[0.68rem] font-bold tracking-wider text-fg-secondary">
          {tag}
        </span>
      </header>

      {rows.length === 0 ? (
        <div className="grid justify-items-center gap-1.5 px-5 py-10 text-center">
          <span className="grid size-12 place-items-center rounded-2xl bg-accent-soft text-accent-strong">
            <EmptyIcon aria-hidden="true" className="size-6" />
          </span>
          <h3 className="mt-1 text-base font-bold text-fg">{empty.title}</h3>
          <p className="max-w-sm text-muted">{empty.description}</p>
        </div>
      ) : (
        <ul className="divide-y divide-line">
          {rows.map(({ task, kicker, date }) => (
            <li key={task.id} className="flex flex-wrap items-stretch gap-x-3 gap-y-2 px-4 py-2.5 sm:flex-nowrap">
              <span
                aria-hidden="true"
                style={{ "--task-color": task.colorHex } as CSSProperties}
                className="w-1.5 shrink-0 rounded-full bg-(--task-color) dark:bg-[color-mix(in_srgb,var(--task-color)_60%,var(--surface))]"
              />
              <div className="min-w-0 flex-1">
                <p className="flex flex-wrap items-baseline gap-x-2">
                  <span className={kickerClass}>{kicker}</span>
                  <span className="text-xs font-semibold text-fg-secondary">{date}</span>
                </p>
                <button
                  type="button"
                  onClick={() => edit(task)}
                  aria-label={strings.task.edit(task.title)}
                  className={`block min-h-0! w-full text-left text-sm font-bold wrap-anywhere hover:underline pointer-coarse:min-h-11! ${focusRing} ${task.completed ? "text-muted line-through" : "text-fg"}`}
                >
                  {task.title}
                </button>
                {task.notes ? (
                  <p className="line-clamp-2 text-xs wrap-anywhere whitespace-pre-wrap text-fg-secondary">{task.notes}</p>
                ) : null}
                <p className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-fg-secondary">
                  <span className="inline-flex items-center gap-1.5">
                    <PriorityDot priority={task.priority} />
                    {strings.task.priority(task.priority)}
                  </span>
                  {task.dueDate ? <span>· {strings.task.deadline(formatShort(task.dueDate))}</span> : null}
                  <StateBadge done={task.completed} overdue={isOverdue(task, today, zone)} />
                </p>
              </div>
              <div className="flex w-full items-center gap-1 pl-4.5 sm:w-auto sm:pl-0">
                <button
                  type="button"
                  onClick={() => toggle(task)}
                  disabled={busyIds.has(task.id)}
                  aria-label={task.completed ? strings.task.markOpen(task.title) : strings.task.markDone(task.title)}
                  className={`inline-flex items-center gap-1.5 border px-2.5 text-xs font-bold disabled:opacity-60 ${focusRing} ${
                    task.completed
                      ? "border-line-strong bg-surface text-fg hover:bg-accent-soft"
                      : "border-transparent bg-accent-soft text-accent-strong hover:border-accent"
                  }`}
                >
                  {task.completed ? (
                    <RotateCcw aria-hidden="true" className="size-3.5" />
                  ) : (
                    <CircleCheck aria-hidden="true" className="size-3.5" />
                  )}
                  {task.completed ? strings.task.reopen : strings.task.complete}
                </button>
                <button
                  type="button"
                  className={iconButtonClass}
                  onClick={() => edit(task)}
                  aria-label={strings.task.editNamed(task.title)}
                  title={strings.task.editShort}
                >
                  <Pencil aria-hidden="true" className="size-4" />
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
