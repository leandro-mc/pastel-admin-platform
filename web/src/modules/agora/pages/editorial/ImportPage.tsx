import { Copy, Download, ListChecks, Plus } from "lucide-react";
import { useMemo, useRef, useState } from "react";
import { Link } from "react-router";
import { useNotify } from "@/core/notifications";
import { useAuth } from "@/core/auth";
import { Alert, Button, CheckboxField } from "@/core/ui";
import { inputClass, labelClass } from "@/core/ui/styles";
import { useImportArticles } from "../../api/mutations";
import { useImportCatalog, useResearchBriefs } from "../../api/queries";
import type { ImportItem, ImportResult, ImportStatus } from "../../api/schemas";
import { Chip, type ChipTone } from "../../components/Chip";
import { EditorialShell } from "../../components/EditorialShell";
import { LeaveGuard } from "../../components/LeaveGuard";
import { Note } from "../../components/Note";
import {
  ResearchBriefForm,
  type BriefFormMode,
} from "../../components/ResearchBriefForm";
import { ResearchBriefPicker } from "../../components/ResearchBriefPicker";
import { Section } from "../../components/Section";
import { compactButton, linkClass } from "../../components/styles";
import { TextAreaField } from "../../components/TextAreaField";
import { describeError, formatDateTime } from "../../lib/format";
import { readImportText, type ImportParseFailure } from "../../lib/importInput";
import {
  buildResearchPrompt,
  downloadTextFile,
  researchPromptFiles,
} from "../../lib/researchPrompt";
import { useDocumentTitle } from "../../lib/useDocumentTitle";
import { useLeaveGuard } from "../../lib/useLeaveGuard";
import { agoraPaths } from "../../paths";
import { agoraPermissions } from "../../permissions";
import { strings } from "../../strings";

const t = strings.editorial.import;
const b = t.briefs;
const r = t.result;

/** Importar investigaciones completas (solo administración): el prompt para la IA y la carga de lo que ella entrega. */
export function Component() {
  useDocumentTitle(strings.editorial.nav.import);
  return (
    <EditorialShell
      permission={agoraPermissions.contentImport}
      title={t.title}
      description={t.description}
    >
      <PromptSection />
      <ImportSection />
    </EditorialShell>
  );
}

type PromptDialog =
  | { view: "picker" }
  | { view: "form"; mode: BriefFormMode; from: "picker" | "page" };

function PromptSection() {
  const notify = useNotify();
  const briefs = useResearchBriefs();
  const catalog = useImportCatalog();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<PromptDialog | null>(null);

  // Las instrucciones elegidas salen de la lista guardada: si se editan o se eliminan, el prompt se actualiza solo.
  const brief = briefs.data?.find((item) => item.id === selectedId) ?? null;
  const prompt = useMemo(
    () => buildResearchPrompt(brief, catalog.data ?? null),
    [brief, catalog.data],
  );
  // Copiar o descargar antes de tener la lista de temas y series entregaría un prompt incompleto.
  const incomplete = catalog.isPending;

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(prompt);
      notify(t.copied);
    } catch {
      notify(t.copyFailed, "error");
    }
  };

  const openForm = (mode: BriefFormMode, from: "picker" | "page") =>
    setDialog({ view: "form", mode, from });

  return (
    <Section
      title={t.promptTitle}
      description={t.promptDescription}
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
            {t.copy}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            disabled={incomplete}
            onClick={() => downloadTextFile(prompt, researchPromptFiles.md)}
          >
            <Download aria-hidden="true" size={16} />
            {t.downloadMd}
          </Button>
          <Button
            variant="secondary"
            className={compactButton}
            disabled={incomplete}
            onClick={() => downloadTextFile(prompt, researchPromptFiles.txt)}
          >
            <Download aria-hidden="true" size={16} />
            {t.downloadTxt}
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
              onClick={() => void catalog.refetch()}
            >
              {strings.common.retry}
            </Button>
          </div>
        ) : null}
        {catalog.data ? (
          <Note>
            {b.catalogReady(
              catalog.data.topics.length,
              catalog.data.series.length,
            )}
          </Note>
        ) : null}

        <details>
          <summary className="cursor-pointer text-sm font-semibold text-accent-strong">
            {t.showPrompt}
          </summary>
          <pre
            // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- región desplazable: debe poder enfocarse con el teclado (WCAG 2.1.1)
            tabIndex={0}
            aria-label={t.promptLabel}
            className="mt-2 max-h-96 overflow-auto rounded-lg border border-line bg-surface-sunken p-3 font-sans text-xs leading-snug whitespace-pre-wrap text-fg-secondary"
          >
            {prompt}
          </pre>
        </details>
      </div>

      {dialog?.view === "picker" ? (
        <ResearchBriefPicker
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

function ImportSection() {
  const importer = useImportArticles();
  const auth = useAuth();
  // Publicar al importar también exige gestionar contenido; el servidor lo comprueba y aquí solo se oculta la opción.
  const canPublish = auth.hasPermission(agoraPermissions.manage);
  const [publish, setPublish] = useState(false);
  const [text, setText] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const { blocker } = useLeaveGuard(text.trim() !== "");

  const parseMessage = (reason: ImportParseFailure) =>
    reason === "tooMany" ? t.parse.tooMany(30) : t.parse[reason];

  const onFile = async (file: File | undefined) => {
    if (!file) return;
    try {
      setText(await file.text());
      setProblem(null);
      importer.reset();
    } catch {
      setProblem(t.parse.fileFailed);
    }
    if (fileInput.current) fileInput.current.value = "";
  };

  const run = (dryRun: boolean) => {
    const parsed = readImportText(text);
    if (!parsed.ok) {
      setProblem(parseMessage(parsed.reason));
      return;
    }
    setProblem(null);
    importer.mutate(
      { items: parsed.items, dryRun, publish: canPublish && publish },
      {
        // Si todo entró, se vacía el campo: volver a pulsar no repite nada (los titulares repetidos se omiten de todos modos).
        onSuccess: (result) => {
          if (!result.dryRun && result.invalid === 0 && result.duplicates === 0)
            setText("");
        },
      },
    );
  };

  return (
    <>
      <Section title={t.importTitle} description={t.importDescription}>
        <div className="flex flex-col gap-3">
          <div className="flex flex-col gap-1.5">
            <label htmlFor="agora-import-file" className={labelClass}>
              {t.fileLabel}
            </label>
            <input
              ref={fileInput}
              id="agora-import-file"
              type="file"
              accept=".json,.txt,application/json,text/plain"
              onChange={(event) => void onFile(event.target.files?.[0])}
              className={`${inputClass} py-1.5 text-sm file:mr-3 file:rounded-md file:border-0 file:bg-accent-soft file:px-3 file:py-1.5 file:text-sm file:font-semibold file:text-accent-strong`}
            />
          </div>
          <TextAreaField
            label={t.textLabel}
            hint={t.textHint}
            rows={10}
            spellCheck={false}
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
          {canPublish ? (
            <CheckboxField
              label={t.publishLabel}
              description={t.publishHint}
              checked={publish}
              onChange={(event) => setPublish(event.target.checked)}
            />
          ) : null}
          {problem ? <Alert variant="error" message={problem} /> : null}
          {importer.isError ? (
            <Alert variant="error" message={describeError(importer.error)} />
          ) : null}
          <div className="flex flex-wrap gap-2">
            <Button
              variant="secondary"
              className={compactButton}
              disabled={importer.isPending}
              onClick={() => run(true)}
            >
              {importer.isPending ? t.working : t.review}
            </Button>
            <Button
              variant="primary"
              className={compactButton}
              disabled={importer.isPending}
              onClick={() => run(false)}
            >
              {canPublish && publish ? t.importAndPublish : t.importAction}
            </Button>
          </div>
        </div>
      </Section>
      {importer.data ? <ResultView result={importer.data} /> : null}
      <LeaveGuard blocker={blocker} />
    </>
  );
}

const statusTone: Record<ImportStatus, ChipTone> = {
  created: "success",
  ready: "info",
  duplicate: "warning",
  invalid: "warning",
};

function ResultView({ result }: { result: ImportResult }) {
  return (
    <Section
      title={result.dryRun ? r.reviewTitle : r.doneTitle}
      description={r.summary(
        result.imported,
        result.invalid,
        result.duplicates,
        result.published,
      )}
    >
      <div className="flex flex-col gap-3">
        {result.newTopics.length > 0 ? (
          <Note>
            {r.newTopics}: {result.newTopics.join(", ")}
          </Note>
        ) : null}
        {result.newSeries.length > 0 ? (
          <Note>
            {r.newSeries}: {result.newSeries.join(", ")}
          </Note>
        ) : null}
        <ul className="flex flex-col gap-2">
          {result.items.map((item) => (
            <ResultItem key={item.index} item={item} />
          ))}
        </ul>
      </div>
    </Section>
  );
}

function statusLabel(item: ImportItem): string {
  if (item.status === "created")
    return item.published ? r.createdPublished : r.created;
  if (item.status === "ready") return item.published ? r.readyPublish : r.ready;
  return r[item.status];
}

function ResultItem({ item }: { item: ImportItem }) {
  const failed = item.status === "invalid" || item.status === "duplicate";
  return (
    <li className="flex flex-col gap-1.5 rounded-lg border border-line px-3 py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="min-w-0 font-semibold text-fg">
          {item.title || r.item(item.index + 1)}
        </span>
        <Chip tone={statusTone[item.status]}>{statusLabel(item)}</Chip>
      </div>

      {failed ? null : (
        <p className="text-sm text-fg-secondary">
          {r.topic}: {item.topic}
          {item.topicCreated ? ` (${r.newMark})` : ""}
          {item.series
            ? ` · ${r.series}: ${item.series}${item.seriesCreated ? ` (${r.newMark})` : ""}${
                item.seriesOrder ? ` ${r.seriesPosition(item.seriesOrder)}` : ""
              }`
            : ""}
        </p>
      )}
      {failed ? null : (
        <p className="text-sm text-fg-secondary">
          {item.publishedAt
            ? `${r.date}: ${formatDateTime(item.publishedAt)}`
            : r.noDate}
        </p>
      )}
      {item.dateNote ? <Note>{item.dateNote}</Note> : null}

      {item.errors ? (
        <div className="text-sm">
          <p className="font-semibold text-fg">{r.errors}</p>
          <ul className="list-disc pl-5 text-fg-secondary">
            {Object.entries(item.errors).flatMap(([field, messages]) =>
              messages.map((message) => (
                <li key={`${field}:${message}`}>
                  <span className="font-mono text-xs">{field}</span>: {message}
                </li>
              )),
            )}
          </ul>
        </div>
      ) : null}
      {item.warnings.length > 0 ? (
        <div className="text-sm">
          <p className="font-semibold text-fg">{r.warnings}</p>
          <ul className="list-disc pl-5 text-fg-secondary">
            {item.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </div>
      ) : null}
      {item.articleId ? (
        <Link
          to={agoraPaths.editorialArticle(item.articleId)}
          className={linkClass}
        >
          {item.published ? r.openPiece : r.openDraft}
        </Link>
      ) : null}
    </li>
  );
}
