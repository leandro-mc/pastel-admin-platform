import { Circle, CircleCheck, Pencil } from "lucide-react";
import { useState } from "react";
import { CheckboxField } from "@/core/ui";
import {
  useRoadmap,
  useSaveRoadmap,
  type Roadmap,
  type RoadmapTask,
} from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { strings } from "../../../strings";
import { secondaryButton } from "../../../styles";
import { Tag, toOptions } from "../shared";
import { ListEditor } from "./ListEditor";

const t = strings.market.route;

function Content({
  roadmap,
  canManage,
}: {
  roadmap: Roadmap;
  canManage: boolean;
}) {
  const save = useSaveRoadmap();
  const [editing, setEditing] = useState(false);
  // Al crear una tarea nueva el identificador solo debe ser distinto de los demás.
  const blank = (): RoadmapTask => ({
    id: `t${Date.now().toString(36)}`,
    phase: "A",
    title: "",
    why: "",
    how: "",
    gives: null,
    done: false,
  });
  const toggle = (id: string, done: boolean) =>
    save.mutate({
      items: roadmap.tasks.map((task) =>
        task.id === id ? { ...task, done } : task,
      ),
      version: roadmap.version,
    });

  return (
    <>
      <Panel title={t.ladder}>
        <ol className="grid gap-2 sm:grid-cols-5">
          {strings.market.rungs.map((name, index) => (
            <li
              key={name}
              className={`rounded-lg border p-2 ${index === roadmap.targetRung ? "border-accent-strong bg-accent-soft" : "border-line"}`}
            >
              <p className="text-sm font-semibold text-fg">
                {index + 1}. {name}{" "}
                {index === roadmap.targetRung ? (
                  <Tag variant="accent">{t.here}</Tag>
                ) : null}
              </p>
              <p className="text-xs text-muted">
                {strings.market.rungHelp[index]}
              </p>
            </li>
          ))}
        </ol>
        <ul className="grid gap-x-4 gap-y-1 text-xs sm:grid-cols-2 lg:grid-cols-4">
          {roadmap.signals.map((signal) => {
            const Icon = signal.met ? CircleCheck : Circle;
            return (
              <li
                key={signal.taskId}
                className={`flex items-center gap-1.5 ${signal.met ? "text-success" : "text-muted"}`}
              >
                <Icon aria-hidden="true" className="size-3.5 shrink-0" />
                {signal.text}
              </li>
            );
          })}
        </ul>
      </Panel>
      <FormAlert error={save.error} />
      {canManage ? (
        <button
          type="button"
          onClick={() => setEditing(true)}
          className={`${secondaryButton} self-start`}
        >
          <Pencil aria-hidden="true" className="size-4" />
          {t.editTasks}
        </button>
      ) : null}
      {Object.entries(t.phases).map(([phase, label]) => {
        const tasks = roadmap.tasks.filter((task) => task.phase === phase);
        if (tasks.length === 0) return null;
        return (
          <Panel
            key={phase}
            title={label}
            actions={
              <span className="text-xs text-muted tabular-nums">{`${tasks.filter((task) => task.done).length}/${tasks.length}`}</span>
            }
          >
            <ul className="flex flex-col divide-y divide-line">
              {tasks.map((task) => (
                <li key={task.id} className="py-1">
                  <CheckboxField
                    label={task.title}
                    checked={task.done}
                    disabled={!canManage || save.isPending}
                    onChange={(event) => toggle(task.id, event.target.checked)}
                  />
                  <details className="pl-8">
                    <summary className="cursor-pointer text-xs font-medium text-accent-strong">
                      {t.how}
                    </summary>
                    <p className="text-sm text-fg-secondary">{task.how}</p>
                    <p className="text-xs text-muted">
                      {t.why}: {task.why}
                    </p>
                    {task.gives ? (
                      <p className="text-xs text-muted">
                        {t.gives(
                          roadmap.requirements[task.gives] ?? task.gives,
                        )}
                      </p>
                    ) : null}
                  </details>
                </li>
              ))}
            </ul>
          </Panel>
        );
      })}
      {editing ? (
        <ListEditor
          title={t.editTasks}
          items={roadmap.tasks}
          blank={blank}
          fields={[
            { key: "title", label: t.taskTitle },
            { key: "phase", label: t.phase, options: toOptions(t.phases) },
            { key: "how", label: t.how, area: true },
            { key: "why", label: t.why, area: true },
            {
              key: "gives",
              label: t.givesLabel,
              options: [
                { value: "", label: strings.common.none },
                ...toOptions(strings.market.requirements),
              ],
            },
          ]}
          pending={save.isPending}
          error={save.error}
          onSave={(items) =>
            save.mutate(
              { items, version: roadmap.version },
              { onSuccess: () => setEditing(false) },
            )
          }
          onClose={() => setEditing(false)}
        />
      ) : null}
    </>
  );
}

export function RoadmapPanel({ canManage }: { canManage: boolean }) {
  const roadmap = useRoadmap();
  return (
    <QueryState query={roadmap}>
      {(data) => (
        <div className="flex flex-col gap-3">
          {<Content roadmap={data} canManage={canManage} />}
        </div>
      )}
    </QueryState>
  );
}
