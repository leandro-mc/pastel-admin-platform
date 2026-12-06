import { CircleCheck, RotateCcw, Search } from "lucide-react";
import {
  useEffect,
  useMemo,
  useRef,
  useState,
  type CSSProperties,
} from "react";
import { Dialog } from "@/core/ui";
import { inputClass } from "@/core/ui/styles";
import { formatLong, formatShort } from "../domain/calendar";
import { effectiveDate, searchTasks } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { densityClass, focusRing, iconButtonClass } from "./styles";

/**
 * Búsqueda discreta (un icono en la cabecera): título y notas, sin distinguir mayúsculas ni tildes, entre las tareas
 * propias abiertas y hechas, sin las eliminadas. Cada resultado dice su día y estado, abre el editor o se marca.
 */
export function SearchPanel() {
  const [open, setOpen] = useState(false);

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={strings.search.open}
        title={strings.search.open}
        className={`${iconButtonClass} border border-line-strong bg-surface`}
      >
        <Search aria-hidden="true" className="size-4" />
      </button>
      {open ? <SearchDialog onClose={() => setOpen(false)} /> : null}
    </>
  );
}

function SearchDialog({ onClose }: { onClose: () => void }) {
  const { tasks, today, zone, edit, toggle, busyIds } = useBrisa();
  const [query, setQuery] = useState("");
  const input = useRef<HTMLInputElement>(null);
  const results = useMemo(() => searchTasks(tasks, query), [tasks, query]);
  const searching = query.trim() !== "";

  // Al abrir, el cursor queda en el campo (el diálogo enfoca primero su contenedor).
  useEffect(() => {
    const frame = window.requestAnimationFrame(() => input.current?.focus());
    return () => window.cancelAnimationFrame(frame);
  }, []);

  return (
    <Dialog
      title={strings.search.label}
      description={strings.search.description}
      onClose={onClose}
      maxWidthClassName="max-w-2xl"
      className={`${densityClass} gap-3! p-4!`}
    >
      <div className="flex flex-col gap-2">
        <input
          ref={input}
          type="search"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          placeholder={strings.search.placeholder}
          aria-label={strings.search.label}
          className={inputClass}
        />
        <p aria-live="polite" className="text-xs text-muted">
          {searching
            ? strings.search.results(results.length)
            : strings.search.hint}
        </p>
        {searching && results.length === 0 ? (
          <p className="py-3 text-center text-muted">{strings.search.none}</p>
        ) : null}
        {searching && results.length > 0 ? (
          <ul className="flex max-h-[50vh] flex-col gap-1.5 overflow-y-auto">
            {results.map((task) => (
              <li
                key={task.id}
                className="flex items-center gap-2 rounded-xl border border-line bg-surface px-2.5 py-1.5"
              >
                <span
                  aria-hidden="true"
                  style={{ "--task-color": task.colorHex } as CSSProperties}
                  className="w-1.5 shrink-0 self-stretch rounded-full bg-(--task-color)"
                />
                <button
                  type="button"
                  onClick={() => {
                    onClose();
                    edit(task);
                  }}
                  className={`min-w-0 flex-1 text-left ${focusRing}`}
                >
                  <span
                    className={`block text-sm font-bold wrap-anywhere text-fg ${task.completed ? "line-through" : ""}`}
                  >
                    {task.title}
                  </span>
                  <span className="block text-xs text-muted">
                    {formatLong(effectiveDate(task, today, zone))} ·{" "}
                    {task.completed ? strings.task.done : strings.task.open}
                    {task.dueDate
                      ? ` · ${strings.task.deadline(formatShort(task.dueDate))}`
                      : ""}
                  </span>
                </button>
                <button
                  type="button"
                  className={iconButtonClass}
                  onClick={() => toggle(task)}
                  disabled={busyIds.has(task.id)}
                  aria-label={
                    task.completed
                      ? strings.task.markOpen(task.title)
                      : strings.task.markDone(task.title)
                  }
                  title={
                    task.completed
                      ? strings.editor.markOpen
                      : strings.editor.markDone
                  }
                >
                  {task.completed ? (
                    <RotateCcw aria-hidden="true" className="size-4" />
                  ) : (
                    <CircleCheck aria-hidden="true" className="size-4" />
                  )}
                </button>
              </li>
            ))}
          </ul>
        ) : null}
      </div>
    </Dialog>
  );
}
