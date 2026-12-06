import { ChevronLeft, ChevronRight } from "lucide-react";
import { useMemo, useState } from "react";
import { useNavigate } from "react-router";
import {
  MONTH_HEADERS,
  formatLongInline,
  formatMonthYear,
  monthGrid,
  shiftMonth,
} from "../domain/calendar";
import { effectiveDate } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { focusRing, iconButtonClass, panelClass } from "./styles";

/** Ruta de la Semana: el día elegido en el Mes se enfoca y se abre ahí (`basePath` del manifiesto). */
const WEEK_PATH = "/brisa";

/** Mes: cuadrícula L M X J V S D con el conteo de tareas por día (según su día efectivo). Elegir un día lo abre en Semana. */
export function MonthView() {
  const { tasks, today, zone, focusDate, setFocusDate } = useBrisa();
  const navigate = useNavigate();
  const [anchor, setAnchor] = useState(focusDate);

  const grid = useMemo(() => monthGrid(anchor), [anchor]);
  const counts = useMemo(() => {
    const map = new Map<string, number>();
    for (const task of tasks) {
      const date = effectiveDate(task, today, zone);
      map.set(date, (map.get(date) ?? 0) + 1);
    }
    return map;
  }, [tasks, today, zone]);
  const inMonth = grid
    .flat()
    .reduce(
      (sum, cell) => sum + (cell.inMonth ? (counts.get(cell.date) ?? 0) : 0),
      0,
    );

  const open = (date: string) => {
    setFocusDate(date);
    void navigate(WEEK_PATH);
  };

  return (
    <section className={`flex flex-col gap-2 p-3 ${panelClass}`}>
      <div className="flex items-center justify-between gap-3">
        <h2 aria-live="polite" className="text-base font-bold text-fg">
          {formatMonthYear(anchor)}
        </h2>
        <div className="flex items-center gap-1">
          <button
            type="button"
            className={iconButtonClass}
            onClick={() => setAnchor(shiftMonth(anchor, -1))}
            aria-label={strings.month.previous}
            title={strings.month.previous}
          >
            <ChevronLeft aria-hidden="true" className="size-4" />
          </button>
          <button
            type="button"
            className={iconButtonClass}
            onClick={() => setAnchor(shiftMonth(anchor, 1))}
            aria-label={strings.month.next}
            title={strings.month.next}
          >
            <ChevronRight aria-hidden="true" className="size-4" />
          </button>
        </div>
      </div>

      <div className="grid grid-cols-7 gap-1 sm:gap-1.5">
        {MONTH_HEADERS.map((header) => (
          <p
            key={header}
            aria-hidden="true"
            className="text-center text-xs font-bold text-muted"
          >
            {header}
          </p>
        ))}
        {grid.flat().map((cell) => {
          const count = counts.get(cell.date) ?? 0;
          const isToday = cell.date === today;
          const countText =
            count === 0 ? strings.week.none : strings.month.tasks(count);
          return (
            <button
              key={cell.date}
              type="button"
              onClick={() => open(cell.date)}
              aria-label={strings.month.openDay(
                formatLongInline(cell.date),
                countText,
              )}
              aria-current={isToday ? "date" : undefined}
              className={`flex h-14 min-w-0 flex-col items-start justify-between border p-1.5 text-left text-fg hover:border-accent hover:bg-accent-soft sm:h-[4.1rem] ${focusRing} ${
                isToday
                  ? "border-accent bg-accent-soft/60"
                  : "border-line bg-surface"
              } ${cell.inMonth ? "" : "opacity-40"}`}
            >
              <span className="text-[0.82rem] leading-none font-bold">
                {Number(cell.date.slice(8))}
              </span>
              <span className="flex w-full flex-wrap items-center justify-between gap-1">
                {count > 0 ? (
                  <span
                    className={`inline-flex h-5 min-w-5 items-center justify-center rounded-md px-1 text-[0.7rem] font-bold ${
                      count > 9
                        ? "bg-accent-strong text-on-accent"
                        : "bg-accent-soft text-accent-strong"
                    }`}
                  >
                    {count > 99 ? "99+" : count}
                  </span>
                ) : (
                  <span />
                )}
                {isToday ? (
                  <span className="text-[0.55rem] font-extrabold tracking-wider text-accent-strong sm:text-[0.62rem]">
                    {strings.month.today}
                  </span>
                ) : null}
              </span>
            </button>
          );
        })}
      </div>

      <p className="flex flex-wrap justify-between gap-2 border-t border-line pt-2 text-xs text-muted">
        <span>{strings.month.total(inMonth)}</span>
        <span>{strings.month.footer}</span>
      </p>
    </section>
  );
}
