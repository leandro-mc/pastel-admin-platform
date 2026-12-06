import { Check, CircleCheck, RotateCcw, Save, Trash2 } from "lucide-react";
import {
  useEffect,
  useId,
  useRef,
  useState,
  type FormEvent,
  type ReactNode,
} from "react";
import { isApiError } from "@/core/api";
import { Alert, Button, ConfirmDialog, Dialog, TextField } from "@/core/ui";
import { checkboxClass, inputClass, labelClass } from "@/core/ui/styles";
import { useCreateTask, useUpdateTask } from "../api/mutations";
import type { Task, TaskInput } from "../api/schemas";
import { formatLong } from "../domain/calendar";
import {
  effectiveDate,
  isIsoDate,
  NOTES_MAX,
  TITLE_MAX,
  validateTask,
  type Priority,
  type TaskField,
} from "../domain/dates";
import { brisaMessage } from "../state/errors";
import { priorityNames, strings, taskPalette } from "../strings";
import { PriorityDot } from "./PriorityDot";
import { choiceClass, densityClass, focusRing } from "./styles";

export type EditorTarget =
  { kind: "create"; date: string } | { kind: "edit"; task: Task };

type TaskEditorProps = {
  target: EditorTarget;
  today: string;
  zone: string;
  onClose: () => void;
  onToggle: (task: Task) => void;
  onDelete: (task: Task) => void;
};

/** Qué campo del formulario corresponde a cada código de error del servidor. */
const FIELD_BY_CODE: Record<string, TaskField> = {
  "brisa.task.title_required": "title",
  "brisa.task.title_too_long": "title",
  "brisa.task.notes_too_long": "notes",
  "brisa.task.date_invalid": "scheduledDate",
  "brisa.task.due_invalid": "dueDate",
  "brisa.task.day_after_deadline": "dueDate",
  "brisa.task.color_invalid": "colorHex",
};

const priorities: Priority[] = ["LOW", "MEDIUM", "HIGH"];

const randomColor = () =>
  taskPalette[Math.floor(Math.random() * taskPalette.length)]?.hex ?? "#DDE8D5";

/**
 * Editor de tarea (crear y modificar). Foco en el título; «Enter» guarda; pide confirmación al cerrar solo si hay texto
 * escrito (en una nueva: título o notas; en una existente: distintos de lo guardado). En «Día asignado» muestra el día
 * efectivo, pero `ScheduledDate` solo se envía si la persona lo cambia (ficha §3 y §4).
 */
export function TaskEditor({
  target,
  today,
  zone,
  onClose,
  onToggle,
  onDelete,
}: TaskEditorProps) {
  const task = target.kind === "edit" ? target.task : null;
  const create = useCreateTask();
  const update = useUpdateTask();
  const pending = create.isPending || update.isPending;

  const [title, setTitle] = useState(task?.title ?? "");
  const [notes, setNotes] = useState(task?.notes ?? "");
  const [day, setDay] = useState(
    target.kind === "edit"
      ? effectiveDate(target.task, today, zone)
      : target.date,
  );
  const [dayTouched, setDayTouched] = useState(false);
  const [due, setDue] = useState<string | null>(task?.dueDate ?? null);
  const [priority, setPriority] = useState<Priority>(
    task?.priority ?? "MEDIUM",
  );
  const [color, setColor] = useState(task?.colorHex ?? randomColor());
  const [errors, setErrors] = useState<Partial<Record<TaskField, string>>>({});
  const [general, setGeneral] = useState<string | null>(null);
  const [confirm, setConfirm] = useState<"discard" | "delete" | null>(null);

  const titleId = useId();
  const notesId = useId();
  const dueId = useId();
  const titleRef = useRef<HTMLInputElement>(null);

  // Al abrir, el cursor queda en el título (el diálogo enfoca primero su contenedor).
  useEffect(() => {
    const frame = window.requestAnimationFrame(() => titleRef.current?.focus());
    return () => window.cancelAnimationFrame(frame);
  }, []);

  const hasText = task
    ? title !== task.title || notes !== task.notes
    : title.trim() !== "" || notes.trim() !== "";

  // Día que se compara con la fecha límite: el elegido o, si no se tocó, el guardado (no el efectivo).
  const comparedDay = task && !dayTouched ? task.scheduledDate : day;

  const requestClose = () => {
    if (pending) return;
    if (hasText) setConfirm("discard");
    else onClose();
  };

  const fail = (error: unknown) => {
    const message = brisaMessage(error);
    const field = isApiError(error) ? FIELD_BY_CODE[error.code] : undefined;
    if (field) {
      setErrors({ [field]: message });
      setGeneral(null);
    } else {
      setGeneral(message);
    }
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const check = validateTask({
      title,
      notes,
      scheduledDate: comparedDay,
      dueDate: due,
      colorHex: color,
    });
    if (!check.ok) {
      setErrors({ [check.field]: check.message });
      setGeneral(null);
      return;
    }
    setErrors({});
    setGeneral(null);

    const input: TaskInput = {
      title: title.trim(),
      notes: notes.trim(),
      scheduledDate: comparedDay,
      dueDate: due,
      priority,
      colorHex: color,
    };
    const handlers = { onSuccess: onClose, onError: fail };
    if (task)
      update.mutate({ id: task.id, version: task.version, input }, handlers);
    else create.mutate(input, handlers);
  };

  return (
    <>
      <Dialog
        title={task ? strings.editor.titleEdit : strings.editor.titleNew}
        description={
          task ? strings.editor.subtitleEdit : strings.editor.subtitleNew
        }
        onClose={requestClose}
        maxWidthClassName="max-w-2xl"
        className={`${densityClass} gap-2! p-4!`}
      >
        <form onSubmit={submit} noValidate className="flex flex-col gap-2.5">
          {general ? <Alert variant="error" message={general} /> : null}

          <Field
            id={titleId}
            label={strings.editor.titleLabel}
            count={title.trim().length}
            max={TITLE_MAX}
            help={strings.editor.titleHint}
            error={errors.title}
          >
            <input
              ref={titleRef}
              id={titleId}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder={strings.editor.titlePlaceholder}
              autoComplete="off"
              aria-invalid={errors.title ? true : undefined}
              aria-describedby={`${titleId}-help`}
              className={inputClass}
            />
          </Field>

          <Field
            id={notesId}
            label={strings.editor.notesLabel}
            count={notes.trim().length}
            max={NOTES_MAX}
            error={errors.notes}
          >
            <textarea
              id={notesId}
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder={strings.editor.notesPlaceholder}
              rows={2}
              aria-invalid={errors.notes ? true : undefined}
              aria-describedby={errors.notes ? `${notesId}-help` : undefined}
              className={`${inputClass} min-h-16 py-2`}
            />
          </Field>

          <div className="grid items-start gap-3 sm:grid-cols-2">
            <TextField
              type="date"
              label={strings.editor.dayLabel}
              hint={
                isIsoDate(day)
                  ? strings.editor.dayHint(formatLong(day))
                  : undefined
              }
              value={day}
              max={due ?? undefined}
              onChange={(e) => {
                setDay(e.target.value);
                setDayTouched(true);
              }}
              error={errors.scheduledDate}
            />

            <div className="flex flex-col gap-1.5">
              <label className="flex items-center gap-2">
                <input
                  type="checkbox"
                  className={checkboxClass}
                  checked={due !== null}
                  onChange={(e) =>
                    setDue(e.target.checked ? comparedDay : null)
                  }
                />
                <span className={labelClass}>{strings.editor.dueAdd}</span>
              </label>
              {due === null ? (
                <p className="text-xs text-muted">{strings.editor.dueHint}</p>
              ) : (
                <>
                  <label htmlFor={dueId} className="sr-only">
                    {strings.editor.dueLabel}
                  </label>
                  <input
                    id={dueId}
                    type="date"
                    value={due}
                    min={comparedDay}
                    onChange={(e) => setDue(e.target.value)}
                    aria-invalid={errors.dueDate ? true : undefined}
                    className={inputClass}
                  />
                  {isIsoDate(due) ? (
                    <p className="text-xs text-muted">{formatLong(due)}</p>
                  ) : null}
                </>
              )}
              {errors.dueDate ? (
                <p role="alert" className="text-xs text-danger">
                  {errors.dueDate}
                </p>
              ) : null}
            </div>
          </div>

          <fieldset className="flex flex-col gap-1.5">
            <legend className={`mb-1.5 ${labelClass}`}>
              {strings.editor.priorityLabel}
            </legend>
            <div className="flex flex-wrap gap-2">
              {priorities.map((p) => (
                <button
                  key={p}
                  type="button"
                  aria-pressed={priority === p}
                  onClick={() => setPriority(p)}
                  className={choiceClass(priority === p)}
                >
                  <PriorityDot priority={p} />
                  {priorityNames[p]}
                </button>
              ))}
            </div>
          </fieldset>

          <fieldset>
            <legend className={`mb-1.5 ${labelClass}`}>
              {strings.editor.colorLabel}{" "}
              <span className="font-normal text-muted">
                · {strings.editor.colorHint}
              </span>
            </legend>
            <div className="grid grid-cols-2 gap-1.5 sm:grid-cols-5">
              {taskPalette.map((swatch) => {
                const selected =
                  color.toLowerCase() === swatch.hex.toLowerCase();
                return (
                  <button
                    key={swatch.hex}
                    type="button"
                    aria-pressed={selected}
                    onClick={() => setColor(swatch.hex)}
                    className={`flex items-center gap-1.5 border bg-surface px-2 text-left text-xs text-fg hover:bg-accent-soft ${focusRing} ${
                      selected
                        ? "border-accent-strong ring-1 ring-accent-strong"
                        : "border-line-strong"
                    }`}
                  >
                    <span
                      aria-hidden="true"
                      style={{ backgroundColor: swatch.hex }}
                      className="size-4 shrink-0 rounded-md border border-fg/15"
                    />
                    <span className="min-w-0 flex-1 truncate">
                      {swatch.name}
                    </span>
                    {selected ? (
                      <Check
                        aria-hidden="true"
                        className="size-3.5 shrink-0 text-accent-strong"
                      />
                    ) : null}
                  </button>
                );
              })}
            </div>
          </fieldset>

          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-line pt-3">
            {task ? (
              <Button
                variant="danger"
                onClick={() => setConfirm("delete")}
                disabled={pending}
              >
                <Trash2 aria-hidden="true" className="size-4" />
                {strings.editor.delete}
              </Button>
            ) : (
              <span />
            )}
            <div className="flex flex-wrap justify-end gap-2">
              {task ? (
                <Button
                  variant="secondary"
                  disabled={pending}
                  onClick={() => {
                    onToggle(task);
                    onClose();
                  }}
                >
                  {task.completed ? (
                    <RotateCcw aria-hidden="true" className="size-4" />
                  ) : (
                    <CircleCheck aria-hidden="true" className="size-4" />
                  )}
                  {task.completed
                    ? strings.editor.markOpen
                    : strings.editor.markDone}
                </Button>
              ) : null}
              <Button
                variant="secondary"
                onClick={requestClose}
                disabled={pending}
              >
                {strings.editor.cancel}
              </Button>
              <Button
                type="submit"
                loading={pending}
                loadingLabel={strings.editor.saving}
              >
                <Save aria-hidden="true" className="size-4" />
                {strings.editor.save}
              </Button>
            </div>
          </div>
        </form>
      </Dialog>

      {confirm === "discard" ? (
        <ConfirmDialog
          title={strings.editor.discardTitle}
          message={strings.editor.discardDescription}
          confirmLabel={strings.editor.discardConfirm}
          cancelLabel={strings.editor.discardKeep}
          onConfirm={onClose}
          onClose={() => setConfirm(null)}
        />
      ) : null}
      {confirm === "delete" && task ? (
        <ConfirmDialog
          title={strings.editor.deleteTitle}
          message={strings.editor.deleteDescription}
          confirmLabel={strings.editor.deleteConfirm}
          cancelLabel={strings.editor.deleteKeep}
          onConfirm={() => {
            onDelete(task);
            onClose();
          }}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </>
  );
}

type FieldProps = {
  id: string;
  label: string;
  count: number;
  max: number;
  help?: string;
  error?: string | undefined;
  children: ReactNode;
};

/** Campo de texto con su contador «usados/máximo»; se resalta al acercarse al límite. */
function Field({ id, label, count, max, help, error, children }: FieldProps) {
  const message = error ?? help;
  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-baseline justify-between gap-2">
        <label htmlFor={id} className={labelClass}>
          {label}
        </label>
        <span
          className={`text-xs tabular-nums ${count > max ? "font-bold text-danger" : count > max * 0.9 ? "font-bold text-warning" : "text-muted"}`}
        >
          {strings.editor.counter(count, max)}
        </span>
      </div>
      {children}
      {message ? (
        <p
          id={`${id}-help`}
          role={error ? "alert" : undefined}
          className={`text-xs ${error ? "text-danger" : "text-muted"}`}
        >
          {message}
        </p>
      ) : null}
    </div>
  );
}
