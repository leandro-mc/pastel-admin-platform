import { Copy, Download, ListChecks, Plus } from "lucide-react";
import { useMemo, useState } from "react";
import { useNotify } from "@/core/notifications";
import { Alert, Button } from "@/core/ui";
import { useResearchBriefs } from "../api/queries";
import type { BriefKind, ResearchBrief } from "../api/schemas";
import type { PromptTexts } from "../lib/briefKinds";
import { downloadTextFile, type PromptFile } from "../lib/promptText";
import { strings } from "../strings";
import { Chip } from "./Chip";
import { Note } from "./Note";
import { ResearchBriefForm, type BriefFormMode } from "./ResearchBriefForm";
import { ResearchBriefPicker } from "./ResearchBriefPicker";
import { Section } from "./Section";
import { compactButton } from "./styles";

type PromptDialog =
  | { view: "picker" }
  | { view: "form"; mode: BriefFormMode; from: "picker" | "page" };

/** El estado de lo que acompaña al prompt (temas, series, fuentes…): copiar antes de tenerlo entregaría un prompt incompleto. */
export type PromptCatalogState = {
  isPending: boolean;
  isError: boolean;
  /** Frase que resume lo que se agregó al prompt, o `null` mientras no hay datos. */
  ready: string | null;
  refetch: () => void;
};

/**
 * El prompt para la IA con sus instrucciones: elegir, crear o editar las de la sesión, ver el prompt ya completo, copiarlo o
 * descargarlo. Lo comparten el importador de investigaciones y el de noticias; cada uno entrega su `build` y sus textos.
 * `build` debe ser estable (`useCallback`) mientras no cambien los datos que lo alimentan.
 */
export function BriefPromptSection({
  kind,
  texts,
  files,
  catalog,
  build,
}: {
  kind: BriefKind;
  texts: PromptTexts;
  files: { md: PromptFile; txt: PromptFile };
  catalog: PromptCatalogState;
  build: (brief: ResearchBrief | null) => string;
}) {
  const b = texts.briefs;
  const notify = useNotify();
  const briefs = useResearchBriefs(kind);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<PromptDialog | null>(null);

  // Las instrucciones elegidas salen de la lista guardada: si se editan o se eliminan, el prompt se actualiza solo.
  const brief = briefs.data?.find((item) => item.id === selectedId) ?? null;
  const prompt = useMemo(() => build(brief), [build, brief]);
  const incomplete = catalog.isPending;

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(prompt);
      notify(texts.copied);
    } catch {
      notify(texts.copyFailed, "error");
    }
  };

  const openForm = (mode: BriefFormMode, from: "picker" | "page") =>
    setDialog({ view: "form", mode, from });

  return (
    <Section
      title={texts.promptTitle}
      description={texts.promptDescription}
      actions={
        <div className="flex flex-wrap gap-1.5">
          <Button
            variant="secondary"
            className={compactButton}
            onClick={() => setDialog({ view: "picker" })}
          >
            <ListChecks aria-hidden="true" size={16} />
            {b.choose}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            onClick={() => openForm({ kind: "new" }, "page")}
          >
            <Plus aria-hidden="true" size={16} />
            {b.create}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            disabled={incomplete}
            onClick={() => void copy()}
          >
            <Copy aria-hidden="true" size={16} />
            {texts.copy}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            disabled={incomplete}
            onClick={() => downloadTextFile(prompt, files.md)}
          >
            <Download aria-hidden="true" size={16} />
            {texts.downloadMd}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            disabled={incomplete}
            onClick={() => downloadTextFile(prompt, files.txt)}
          >
            <Download aria-hidden="true" size={16} />
            {texts.downloadTxt}
          </Button>
        </div>
      }
    >
      <div className="flex flex-col gap-3">
        <div className="flex flex-wrap items-center gap-2 text-sm">
          <span className="font-semibold text-fg">{b.activeLabel}:</span>
          {brief ? (
            <>
              <Chip tone="accent">{brief.name}</Chip>
              <Button
                variant="ghost"
                className={compactButton}
                onClick={() => openForm({ kind: "edit", brief }, "page")}
              >
                {b.edit}
              </Button>
              <Button
                variant="ghost"
                className={compactButton}
                onClick={() => setSelectedId(null)}
              >
                {b.clear}
              </Button>
            </>
          ) : (
            <span className="text-fg-secondary">{b.noneActive}</span>
          )}
        </div>

        {catalog.isPending ? <Note>{b.catalogLoading}</Note> : null}
        {catalog.isError ? (
          <div className="flex flex-col items-start gap-2">
            <Alert variant="warning" message={b.catalogError} />
            <Button
              variant="secondary"
              className={compactButton}
              onClick={catalog.refetch}
            >
              {strings.common.retry}
            </Button>
          </div>
        ) : null}
        {catalog.ready ? <Note>{catalog.ready}</Note> : null}

        <details>
          <summary className="cursor-pointer text-sm font-semibold text-accent-strong">
            {texts.showPrompt}
          </summary>
          <pre
            // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- región desplazable: debe poder enfocarse con el teclado (WCAG 2.1.1)
            tabIndex={0}
            aria-label={texts.promptLabel}
            className="mt-2 max-h-96 overflow-auto rounded-lg border border-line bg-surface-sunken p-3 font-sans text-xs leading-snug whitespace-pre-wrap text-fg-secondary"
          >
            {prompt}
          </pre>
        </details>
      </div>

      {dialog?.view === "picker" ? (
        <ResearchBriefPicker
          kind={kind}
          selectedId={selectedId}
          onUse={(chosen) => {
            setSelectedId(chosen.id);
            setDialog(null);
          }}
          onEdit={(chosen) =>
            openForm({ kind: "edit", brief: chosen }, "picker")
          }
          onCopy={(chosen) =>
            openForm({ kind: "copy", brief: chosen }, "picker")
          }
          onClose={() => setDialog(null)}
        />
      ) : null}
      {dialog?.view === "form" ? (
        <ResearchBriefForm
          kind={kind}
          mode={dialog.mode}
          onSaved={(saved) => {
            setSelectedId(saved.id);
            setDialog(null);
          }}
          onClose={() =>
            setDialog(dialog.from === "picker" ? { view: "picker" } : null)
          }
        />
      ) : null}
    </Section>
  );
}
