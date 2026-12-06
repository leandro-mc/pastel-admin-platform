import { Pencil } from "lucide-react";
import { useState } from "react";
import {
  useSaveScripts,
  useSaveSources,
  useScripts,
  useSources,
  type CallScript,
  type SourceRecipe,
} from "../../../api/market";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { strings } from "../../../strings";
import { secondaryButton } from "../../../styles";
import { link, toOptions } from "../shared";
import { ListEditor } from "./ListEditor";

const t = strings.market.route;
const newId = (prefix: string) => `${prefix}${Date.now().toString(36)}`;

function EditButton({ onClick }: { onClick: () => void }) {
  return (
    <button type="button" onClick={onClick} className={secondaryButton}>
      <Pencil aria-hidden="true" className="size-4" />
      {strings.common.edit}
    </button>
  );
}

export function SourcesPanel({ canManage }: { canManage: boolean }) {
  const sources = useSources();
  const save = useSaveSources();
  const [editing, setEditing] = useState(false);
  return (
    <Panel
      title={t.sources}
      actions={
        canManage ? <EditButton onClick={() => setEditing(true)} /> : undefined
      }
    >
      <QueryState query={sources}>
        {(data) => (
          <>
            <div className="grid items-start gap-2 lg:grid-cols-2">
              {data.items.map((source) => (
                <article
                  key={source.id}
                  className="flex flex-col gap-1 rounded-lg border border-line p-3"
                >
                  <h3 className="text-sm font-bold text-fg">{source.title}</h3>
                  <p className="text-sm text-fg-secondary">{source.steps}</p>
                  {source.example ? (
                    <a
                      href={`https://www.google.com/search?q=${encodeURIComponent(source.example)}`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className={`${link} self-start text-sm`}
                    >
                      {t.example}: {source.example}
                    </a>
                  ) : null}
                  <p className="text-xs text-muted">
                    {t.keep}: {source.dataToKeep}
                  </p>
                  <p className="text-xs text-muted">
                    {t.legal}: {source.legalBasis}
                  </p>
                </article>
              ))}
            </div>
            {editing ? (
              <ListEditor<SourceRecipe>
                title={t.sources}
                items={data.items}
                blank={() => ({
                  id: newId("f"),
                  title: "",
                  steps: "",
                  example: null,
                  dataToKeep: "",
                  legalBasis: "",
                })}
                fields={[
                  { key: "title", label: t.taskTitle },
                  { key: "steps", label: t.steps, area: true },
                  { key: "example", label: t.example },
                  { key: "dataToKeep", label: t.keep },
                  { key: "legalBasis", label: t.legal },
                ]}
                pending={save.isPending}
                error={save.error}
                onSave={(items) =>
                  save.mutate(
                    { items, version: data.version },
                    { onSuccess: () => setEditing(false) },
                  )
                }
                onClose={() => setEditing(false)}
              />
            ) : null}
          </>
        )}
      </QueryState>
    </Panel>
  );
}

export function ScriptsPanel({ canManage }: { canManage: boolean }) {
  const scripts = useScripts();
  const save = useSaveScripts();
  const [editing, setEditing] = useState(false);
  return (
    <Panel
      title={t.scripts}
      actions={
        canManage ? <EditButton onClick={() => setEditing(true)} /> : undefined
      }
    >
      <QueryState query={scripts}>
        {(data) => (
          <>
            {data.items.map((script) => (
              <article
                key={script.id}
                className="rounded-lg border border-line p-3"
              >
                <h3 className="text-sm font-bold text-fg">
                  {script.title}{" "}
                  <span className="font-normal text-muted">
                    · {strings.market.lead.languages[script.language]}
                  </span>
                </h3>
                <p className="text-sm whitespace-pre-line text-fg-secondary">
                  {script.body}
                </p>
              </article>
            ))}
            {editing ? (
              <ListEditor<CallScript>
                title={t.scripts}
                items={data.items}
                blank={() => ({
                  id: newId("g"),
                  title: "",
                  language: "es",
                  body: "",
                })}
                fields={[
                  { key: "title", label: t.taskTitle },
                  {
                    key: "language",
                    label: strings.market.outreach.language,
                    options: toOptions(strings.market.lead.languages),
                  },
                  {
                    key: "body",
                    label: strings.market.outreach.body,
                    area: true,
                  },
                ]}
                pending={save.isPending}
                error={save.error}
                onSave={(items) =>
                  save.mutate(
                    { items, version: data.version },
                    { onSuccess: () => setEditing(false) },
                  )
                }
                onClose={() => setEditing(false)}
              />
            ) : null}
          </>
        )}
      </QueryState>
    </Panel>
  );
}
