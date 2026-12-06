import { Sprout } from "lucide-react";
import { useMemo } from "react";
import { formatLong } from "../domain/calendar";
import { effectiveDate, overdueTasks } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { TaskList } from "./TaskList";

/** Vencidas («Pendientes atrasados»): por (fecha límite o día efectivo) y prioridad. Cada fila dice «PROGRAMADA PARA». */
export function OverdueView() {
  const { tasks, today, zone } = useBrisa();
  const rows = useMemo(
    () =>
      overdueTasks(tasks, today, zone).map((task) => ({
        task,
        kicker: strings.overdue.scheduledFor,
        date: formatLong(effectiveDate(task, today, zone)),
      })),
    [tasks, today, zone],
  );

  return (
    <TaskList
      title={strings.overdue.count(rows.length)}
      description={strings.overdue.order}
      tag={strings.overdue.tag}
      rows={rows}
      empty={{
        icon: Sprout,
        title: strings.overdue.emptyTitle,
        description: strings.overdue.emptyDescription,
      }}
    />
  );
}
