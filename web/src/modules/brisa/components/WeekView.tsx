import {
  Calendar,
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  CircleCheck,
  Info,
  Plus,
} from "lucide-react";
import { useLayoutEffect, useMemo, useRef } from "react";
import { Button } from "@/core/ui";
import type { Task } from "../api/schemas";
import {
  carouselDates,
  formatLongInline,
  formatRange,
  formatShort,
  formatWeekdayShort,
} from "../domain/calendar";
import { addDays, effectiveDate } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { useDragScroll } from "../state/useDragScroll";
import { strings } from "../strings";
import { SearchPanel } from "./SearchPanel";
import { focusRing, iconButtonClass, kickerClass, panelClass } from "./styles";
import { TaskCard } from "./TaskCard";

const RANK = { LOW: 0, MEDIUM: 1, HIGH: 2 } as const;
/** Orden de un día: prioridad y, en empate, las abiertas de la más antigua a la más nueva y las hechas al revés. */
const byPriority = (a: Task, b: Task) => RANK[b.priority] - RANK[a.priority];
const openOrder = (a: Task, b: Task) =>
  byPriority(a, b) || a.createdAt.localeCompare(b.createdAt);
const doneOrder = (a: Task, b: Task) =>
  byPriority(a, b) || b.createdAt.localeCompare(a.createdAt);

const chipClass =
  "inline-flex items-center gap-1.5 rounded-lg border border-line bg-surface px-2.5 py-1 text-xs text-fg-secondary";

/**
 * Semana: carrusel de siete días (dos antes del enfocado y cuatro después) con HOY marcado y el día enfocado resaltado y
 * centrado. Cada día muestra sus abiertas y, aparte, las HECHAS, según el **día efectivo**. Se recorre arrastrando, con
 * trackpad o Shift + rueda, con las flechas del teclado en la cabecera de un día o con los botones.
 */
export function WeekView() {
  const { tasks, today, zone, focusDate, setFocusDate, createFor } = useBrisa();
  const dates = useMemo(() => carouselDates(focusDate), [focusDate]);
  const track = useRef<HTMLDivElement>(null);
  const drag = useDragScroll();

  const byDay = useMemo(() => {
    const map = new Map<string, { open: Task[]; done: Task[] }>();
    for (const date of dates) map.set(date, { open: [], done: [] });
    for (const task of tasks) {
      const bucket = map.get(effectiveDate(task, today, zone));
      if (bucket) (task.completed ? bucket.done : bucket.open).push(task);
    }
    for (const bucket of map.values()) {
      bucket.open.sort(openOrder);
      bucket.done.sort(doneOrder);
    }
    return map;
  }, [tasks, today, zone, dates]);

  let open = 0;
  let done = 0;
  for (const bucket of byDay.values()) {
    open += bucket.open.length;
    done += bucket.done.length;
  }

  // Centra el día enfocado moviendo solo el carrusel: la página no se desplaza.
  useLayoutEffect(() => {
    const box = track.current;
    const column = box?.querySelector<HTMLElement>(`[data-day="${focusDate}"]`);
    if (!box || !column) return;
    const offset =
      column.getBoundingClientRect().left - box.getBoundingClientRect().left;
    box.scrollLeft += offset - (box.clientWidth - column.offsetWidth) / 2;
  }, [focusDate]);

  const move = (date: string, delta: number) => {
    const next = addDays(date, delta);
    setFocusDate(next);
    window.requestAnimationFrame(() =>
      document
        .querySelector<HTMLElement>(`[data-day-button="${next}"]`)
        ?.focus({ preventScroll: true }),
    );
  };

  return (
    <div className="flex flex-col gap-2.5">
      <PhoneHeader
        range={formatRange(dates[0]!, dates[6]!)}
        open={open}
        done={done}
      />

      {tasks.length === 0 ? (
        <section className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-dashed border-line-strong bg-accent-soft/50 px-4 py-3">
          <div>
            <h2 className="text-base font-bold text-fg">
              {strings.states.firstTitle}
            </h2>
            <p className="max-w-2xl text-fg-secondary">
              {strings.states.firstDescription}
            </p>
          </div>
          <Button onClick={() => createFor(today)}>
            <Plus aria-hidden="true" className="size-4" />
            {strings.states.firstAction}
          </Button>
        </section>
      ) : null}

      <section
        className={`flex flex-wrap items-center gap-x-4 gap-y-2 px-3 py-2 max-md:hidden ${panelClass}`}
      >
        <h2 className="flex items-center gap-2 text-sm font-bold text-fg">
          <CalendarDays
            aria-hidden="true"
            className="size-4 text-accent-strong"
          />
          {formatRange(dates[0]!, dates[6]!)}
        </h2>
        <ul className="flex flex-wrap items-center gap-1.5">
          <li className={chipClass}>
            <span
              aria-hidden="true"
              className="size-2 rounded-full bg-accent"
            />
            <strong className="text-fg">{open}</strong> {strings.week.toDo}
          </li>
          <li className={chipClass}>
            <CircleCheck aria-hidden="true" className="size-3.5" />
            <strong className="text-fg">{done}</strong>{" "}
            {strings.week.doneCount(done)}
          </li>
          <li className={chipClass}>
            <Calendar aria-hidden="true" className="size-3.5" />
            <strong className="text-fg">{tasks.length}</strong>{" "}
            {strings.week.total}
          </li>
        </ul>
        <div className="ml-auto flex items-center gap-1">
          <Button variant="secondary" onClick={() => setFocusDate(today)}>
            {strings.week.goToday}
          </Button>
          <button
            type="button"
            className={iconButtonClass}
            onClick={() => setFocusDate(addDays(focusDate, -1))}
            aria-label={strings.week.dayBack}
            title={strings.week.dayBack}
          >
            <ChevronLeft aria-hidden="true" className="size-4" />
          </button>
          <span
            aria-live="polite"
            className="min-w-14 text-center text-sm font-bold text-fg"
          >
            {formatShort(focusDate)}
          </span>
          <button
            type="button"
            className={iconButtonClass}
            onClick={() => setFocusDate(addDays(focusDate, 1))}
            aria-label={strings.week.dayForward}
            title={strings.week.dayForward}
          >
            <ChevronRight aria-hidden="true" className="size-4" />
          </button>
        </div>
      </section>

      <div
        ref={track}
        {...drag}
        role="region"
        aria-label={strings.week.carousel}
        className="relative -mx-3 flex cursor-grab snap-x snap-mandatory items-stretch gap-2.5 overflow-x-auto px-3 pt-1 pb-2.5 data-dragging:cursor-grabbing data-dragging:snap-none data-dragging:select-none md:mx-0 md:px-1"
      >
        {dates.map((date) => (
          <DayColumn
            key={date}
            date={date}
            bucket={byDay.get(date)!}
            onMove={move}
          />
        ))}
      </div>

      <p className="flex items-start gap-2 text-xs text-muted max-md:hidden">
        <Info
          aria-hidden="true"
          className="mt-px size-3.5 shrink-0 text-accent"
        />
        {strings.week.hint}
      </p>
    </div>
  );
}

/**
 * Cabecera de la Semana en teléfono, como en la app Android: título, rango y contadores a la izquierda; «Ir a hoy» y las
 * flechas a la derecha. Suma la búsqueda, que es propia de la web.
 */
function PhoneHeader({
  range,
  open,
  done,
}: {
  range: string;
  open: number;
  done: number;
}) {
  const { today, focusDate, setFocusDate } = useBrisa();
  const arrowClass = `inline-grid h-11 w-9 place-items-center text-accent-strong hover:bg-accent-soft ${focusRing}`;

  return (
    <header className="flex flex-col gap-1 md:hidden">
      <div className="flex items-center justify-between gap-2">
        <h1 className="text-2xl font-bold tracking-tight text-fg">
          {strings.week.title}
        </h1>
        <SearchPanel />
      </div>
      <div className="flex items-center justify-between gap-2">
        <div className="min-w-0">
          <p className="text-sm text-muted">{range}</p>
          <p className="text-xs font-bold text-accent-strong">
            {strings.week.summary(open, done)}
          </p>
        </div>
        <div className="-mr-2 flex shrink-0 items-center">
          <button
            type="button"
            onClick={() => setFocusDate(today)}
            className={`inline-flex items-center gap-1.5 border border-line bg-accent-soft px-2.5 text-sm font-semibold text-accent-strong ${focusRing}`}
          >
            <CalendarDays aria-hidden="true" className="size-4" />
            {strings.week.goToday}
          </button>
          <button
            type="button"
            className={arrowClass}
            onClick={() => setFocusDate(addDays(focusDate, -1))}
            aria-label={strings.week.dayBack}
          >
            <ChevronLeft aria-hidden="true" className="size-5" />
          </button>
          <button
            type="button"
            className={arrowClass}
            onClick={() => setFocusDate(addDays(focusDate, 1))}
            aria-label={strings.week.dayForward}
          >
            <ChevronRight aria-hidden="true" className="size-5" />
          </button>
        </div>
      </div>
      <p className="mt-1 text-xs text-muted">{strings.week.swipe}</p>
    </header>
  );
}

type DayColumnProps = {
  date: string;
  bucket: { open: Task[]; done: Task[] };
  onMove: (date: string, delta: number) => void;
};

function DayColumn({ date, bucket, onMove }: DayColumnProps) {
  const {
    today,
    zone,
    focusDate,
    setFocusDate,
    createFor,
    edit,
    toggle,
    busyIds,
  } = useBrisa();
  const isToday = date === today;
  const isFocus = date === focusDate;
  const count = bucket.open.length + bucket.done.length;
  const card = (task: Task) => (
    <TaskCard
      key={task.id}
      task={task}
      today={today}
      zone={zone}
      busy={busyIds.has(task.id)}
      onToggle={toggle}
      onOpen={edit}
    />
  );

  return (
    <section
      data-day={date}
      aria-label={formatLongInline(date)}
      className={`flex min-h-72 shrink-0 basis-[clamp(9rem,37vw,13rem)] snap-center flex-col overflow-hidden rounded-3xl border bg-surface max-md:min-h-[max(18rem,calc(100dvh-19rem))] md:basis-[clamp(13rem,17vw,16.5rem)] md:rounded-2xl ${
        isFocus
          ? "border-accent-strong ring-2 ring-accent/20 max-md:border-2 max-md:ring-0"
          : isToday
            ? "border-accent/50"
            : "border-line"
      }`}
    >
      <header className="relative border-b border-line px-2 py-1.5 max-md:mx-2 max-md:px-0 max-md:pb-2.5 md:bg-accent-soft/40">
        <button
          type="button"
          data-day-button={date}
          onClick={() => setFocusDate(date)}
          onKeyDown={(event) => {
            if (event.key !== "ArrowRight" && event.key !== "ArrowLeft") return;
            event.preventDefault();
            onMove(date, event.key === "ArrowRight" ? 1 : -1);
          }}
          aria-current={isToday ? "date" : undefined}
          className={`flex w-full flex-col items-center leading-tight ${focusRing}`}
        >
          <span
            className={`text-[0.7rem] font-bold tracking-wider max-md:flex max-md:h-10 max-md:items-center max-md:self-start max-md:pl-1 ${
              isToday ? "text-muted max-md:text-accent-strong" : "text-muted"
            }`}
          >
            {formatWeekdayShort(date)}
          </span>
          <span
            className={`text-xl font-bold tracking-tight max-md:my-1 max-md:grid max-md:size-11 max-md:place-items-center ${
              isToday
                ? "text-fg max-md:rounded-full max-md:bg-accent-strong max-md:text-on-accent"
                : "text-fg"
            }`}
          >
            {Number(date.slice(8))}
          </span>
          <span className="flex items-center gap-1.5 text-[0.68rem] text-muted max-md:min-h-5">
            {isToday ? (
              <span className="rounded bg-accent-strong px-1.5 text-[0.62rem] font-extrabold tracking-wider text-on-accent max-md:bg-transparent max-md:text-[0.7rem] max-md:text-accent-strong">
                {strings.week.today}
              </span>
            ) : null}
            <span className={isToday ? "max-md:hidden" : undefined}>
              {strings.week.tasks(count)}
            </span>
          </span>
        </button>
        <button
          type="button"
          onClick={() => {
            setFocusDate(date);
            createFor(date);
          }}
          aria-label={strings.week.createFor(formatLongInline(date))}
          title={strings.week.createFor(formatLongInline(date))}
          className={`absolute top-1.5 right-1.5 inline-grid size-9 place-items-center border border-line bg-surface text-accent-strong hover:border-accent hover:bg-accent-soft max-md:right-[-0.375rem] max-md:border-0 max-md:bg-transparent max-md:text-muted pointer-coarse:size-11 ${focusRing}`}
        >
          <Plus aria-hidden="true" className="size-4 max-md:size-5" />
        </button>
      </header>

      <div
        className={`grid flex-1 grid-cols-1 content-start gap-2 p-2 ${count === 0 ? "max-md:content-center" : ""}`}
      >
        {bucket.open.map(card)}
        {bucket.open.length === 0 ? (
          <p className="flex flex-col items-center gap-2 py-2 text-center text-xs text-muted">
            {count === 0 ? (
              <CalendarDays
                aria-hidden="true"
                className="size-8 opacity-60 md:hidden"
              />
            ) : null}
            {strings.week.none}
          </p>
        ) : null}
        {bucket.done.length > 0 ? (
          <>
            <h3 className={`border-t border-line pt-2 ${kickerClass}`}>
              {strings.week.done}
            </h3>
            {bucket.done.map(card)}
          </>
        ) : null}
      </div>
    </section>
  );
}
