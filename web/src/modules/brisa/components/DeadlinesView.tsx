import { CalendarCheck } from "lucide-react";
import { useMemo } from "react";
import { formatLong } from "../domain/calendar";
import { deadlineTasks, isOverdue } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { TaskList } from "./TaskList";

/** Fechas límite: abiertas antes que hechas, por vencimiento; «VENCIDA» solo si lo está (ficha §4). */
export function DeadlinesView() {
  const { tasks, today, zone } = useBrisa();
  const rows = useMemo(
    () =>
      deadlineTasks(tasks, today).map((task) => ({
        task,
        kicker: isOverdue(task, today, zone)
          ? strings.deadlines.overdueLabel
          : strings.deadlines.label,
        date: task.dueDate ? formatLong(task.dueDate) : "",
      })),
    [tasks, today, zone],
  );

  return (
    <TaskList
      title={strings.deadlines.count(rows.length)}
      description={strings.deadlines.order}
      tag={strings.deadlines.tag}
      rows={rows}
      empty={{
        icon: CalendarCheck,
        title: strings.deadlines.emptyTitle,
        description: strings.deadlines.emptyDescription,
      }}
    />
  );
}
