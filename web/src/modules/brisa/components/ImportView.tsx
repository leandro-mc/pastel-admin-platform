import { CircleCheck, FileUp, Upload } from "lucide-react";
import { useId, useRef, useState, type ReactNode } from "react";
import { Alert, Badge, Button, ConfirmDialog, StateView } from "@/core/ui";
import { inputClass, labelClass } from "@/core/ui/styles";
import { log } from "@/core/log";
import { useImport, useRevertImport } from "../api/mutations";
import { useImportBatches } from "../api/queries";
import type { ImportReport } from "../api/schemas";
import { formatLong, formatShort } from "../domain/calendar";
import { dateFromInstant } from "../domain/dates";
import { useBrisa } from "../state/BrisaContext";
import { brisaMessage } from "../state/errors";
import { strings } from "../strings";
import { panelClass } from "./styles";

const MAX_BYTES = 10 * 1024 * 1024;

type Issue = ImportReport["errors"][number];

function IssueList({ title, issues }: { title: string; issues: Issue[] }) {
  if (issues.length === 0) return null;
  return (
    <div>
      <h3 className="text-sm font-semibold text-fg">{title}</h3>
      <ul className="mt-1 flex max-h-64 flex-col gap-1 overflow-y-auto text-sm text-fg-secondary">
        {issues.map((issue, index) => (
          <li key={`${issue.row ?? "x"}-${issue.field ?? "x"}-${index}`}>
            {issue.row !== null ? (
              <strong className="text-fg">
                {strings.import.row(issue.row)}
              </strong>
            ) : null}
            {issue.field ? <span> · {issue.field}</span> : null}
            {issue.row !== null || issue.field ? ": " : ""}
            {issue.message}
          </li>
        ))}
      </ul>
    </div>
  );
}

function Card({
  title,
  description,
  children,
}: {
  title: string;
  description?: string;
  children: ReactNode;
}) {
  return (
    <section className={`flex flex-col gap-3 p-4 ${panelClass}`}>
      <div>
        <h2 className="text-sm font-bold text-fg">{title}</h2>
        {description ? (
          <p className="mt-1 text-xs text-muted">{description}</p>
        ) : null}
      </div>
      {children}
    </section>
  );
}

/**
 * Importar tareas: elegir un archivo JSON, ver la vista previa con totales (no se guarda nada), confirmar y, si hace falta,
 * revertir. Todo o nada: con un solo error no se importa ningún registro (ficha §5).
 */
export function ImportView() {
  const { zone } = useBrisa();
  const pasteId = useId();
  const fileInput = useRef<HTMLInputElement>(null);
  const [pasted, setPasted] = useState("");
  const [fileName, setFileName] = useState<string | null>(null);
  const preview = useImport();
  const commit = useImport();
  const revert = useRevertImport();
  const batches = useImportBatches();
  const [content, setContent] = useState<string | null>(null);
  const [fileError, setFileError] = useState<string | null>(null);
  const [revertTarget, setRevertTarget] = useState<string | null>(null);
  const [revertNote, setRevertNote] = useState<string | null>(null);

  const review = (text: string) => {
    setContent(text);
    preview.mutate({ content: text, dryRun: true });
  };

  const clear = () => {
    setFileError(null);
    setRevertNote(null);
    commit.reset();
    preview.reset();
  };

  const pick = (file: File | undefined) => {
    if (!file) return;
    clear();
    setFileName(file.name);
    if (file.size > MAX_BYTES) {
      setContent(null);
      setFileError(strings.import.tooBig);
      return;
    }
    file
      .text()
      .then(review)
      .catch((error: unknown) => {
        log.warn("No se pudo leer el archivo de importación", error);
        setContent(null);
        setFileError(strings.import.readError);
      });
  };

  const report = commit.data ?? preview.data;
  const imported = commit.data?.accepted ? commit.data : null;

  return (
    <div className="grid items-start gap-3 lg:grid-cols-2">
      <div className="flex flex-col gap-3">
        <Card
          title={strings.import.sourceTitle}
          description={strings.import.sourceHint}
        >
          <div
            onDragOver={(event) => event.preventDefault()}
            onDrop={(event) => {
              event.preventDefault();
              pick(event.dataTransfer.files[0]);
            }}
            className="grid justify-items-center gap-2 rounded-xl border border-dashed border-line-strong bg-app px-4 py-4 text-center"
          >
            <Upload aria-hidden="true" className="size-6 text-accent" />
            <p className="font-bold text-fg">
              {fileName ?? strings.import.drop}
            </p>
            <Button
              variant="secondary"
              onClick={() => fileInput.current?.click()}
            >
              <FileUp aria-hidden="true" className="size-4" />
              {strings.import.choose}
            </Button>
            <input
              ref={fileInput}
              type="file"
              accept="application/json,.json"
              className="sr-only"
              tabIndex={-1}
              aria-hidden="true"
              onChange={(event) => {
                pick(event.target.files?.[0]);
                event.target.value = "";
              }}
            />
          </div>
          <div className="flex flex-col gap-1.5">
            <label htmlFor={pasteId} className={labelClass}>
              {strings.import.paste}
            </label>
            <textarea
              id={pasteId}
              value={pasted}
              onChange={(event) => setPasted(event.target.value)}
              rows={3}
              spellCheck={false}
              placeholder='[{"id":"…","title":"…","scheduledDate":"2026-10-18"}]'
              className={`${inputClass} min-h-20 py-2 font-mono`}
            />
          </div>
          <div>
            <Button
              disabled={pasted.trim() === ""}
              onClick={() => {
                clear();
                setFileName(null);
                review(pasted);
              }}
            >
              <CircleCheck aria-hidden="true" className="size-4" />
              {strings.import.check}
            </Button>
          </div>
          {fileError ? <Alert variant="error" message={fileError} /> : null}
          {preview.isError ? (
            <Alert variant="error" message={brisaMessage(preview.error)} />
          ) : null}
        </Card>
      </div>

      <div className="flex flex-col gap-3">
        {preview.isPending ? (
          <StateView status="loading" title={strings.import.reading} />
        ) : null}

        {report && !imported ? (
          report.accepted ? (
            <Card title={strings.import.previewTitle}>
              <dl className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                {[
                  [strings.import.statRecords, report.totals.records],
                  [strings.import.statOpen, report.totals.open],
                  [strings.import.statDone, report.totals.done],
                  [strings.import.statDeadline, report.totals.withDeadline],
                ].map(([label, value]) => (
                  <div
                    key={label}
                    className="rounded-xl border border-line px-3 py-2"
                  >
                    <dt className="text-xs text-muted">{label}</dt>
                    <dd className="text-lg font-bold text-fg">{value}</dd>
                  </div>
                ))}
              </dl>
              {report.totals.from && report.totals.to ? (
                <p className="text-fg-secondary">
                  {strings.import.range(
                    formatShort(report.totals.from),
                    formatShort(report.totals.to),
                  )}
                </p>
              ) : null}
              <p className="font-bold text-fg">
                {strings.import.toCreate(report.toCreate)}
              </p>
              {report.alreadyExisting > 0 ? (
                <p className="text-fg-secondary">
                  {strings.import.existing(report.alreadyExisting)}
                </p>
              ) : null}
              {report.withDifferences > 0 ? (
                <p className="text-fg-secondary">
                  {strings.import.differences(report.withDifferences)}
                </p>
              ) : null}
              <IssueList
                title={strings.import.warningsTitle}
                issues={report.warnings}
              />
              <IssueList
                title={strings.import.skippedTitle}
                issues={report.skipped}
              />
              {commit.isError ? (
                <Alert variant="error" message={brisaMessage(commit.error)} />
              ) : null}
              {report.toCreate === 0 ? (
                <p className="text-muted">{strings.import.nothingNew}</p>
              ) : (
                <div>
                  <Button
                    loading={commit.isPending}
                    loadingLabel={strings.import.importing}
                    onClick={() =>
                      content && commit.mutate({ content, dryRun: false })
                    }
                  >
                    {strings.import.confirm(report.toCreate)}
                  </Button>
                </div>
              )}
            </Card>
          ) : (
            <Card
              title={strings.import.rejectedTitle}
              description={strings.import.rejectedDescription}
            >
              <IssueList
                title={strings.import.errorsTitle}
                issues={report.errors}
              />
            </Card>
          )
        ) : null}

        {imported ? (
          <Card
            title={strings.import.doneTitle(imported.toCreate)}
            description={strings.import.doneDescription}
          >
            <IssueList
              title={strings.import.skippedTitle}
              issues={imported.skipped}
            />
            {imported.batchId ? (
              <div>
                <Button
                  variant="secondary"
                  onClick={() => setRevertTarget(imported.batchId)}
                >
                  {strings.import.revert}
                </Button>
              </div>
            ) : null}
          </Card>
        ) : null}

        {revertNote ? <Alert variant="success" message={revertNote} /> : null}
        {revert.isError ? (
          <Alert variant="error" message={brisaMessage(revert.error)} />
        ) : null}

        {!report && !preview.isPending ? (
          <Card title={strings.import.rulesTitle}>
            <ul className="flex flex-col gap-1.5">
              {strings.import.rules.map(([rule, text]) => (
                <li
                  key={rule}
                  className="rounded-lg bg-app px-3 py-1.5 text-xs text-fg-secondary"
                >
                  <strong className="text-fg">{rule}:</strong> {text}
                </li>
              ))}
            </ul>
          </Card>
        ) : null}

        <Card title={strings.import.recentTitle}>
          {batches.data && batches.data.length > 0 ? (
            <ul className="divide-y divide-line">
              {batches.data.map((batch) => {
                const day = dateFromInstant(batch.createdAt, zone);
                return (
                  <li
                    key={batch.id}
                    className="flex flex-wrap items-center justify-between gap-2 py-1.5"
                  >
                    <span className="text-fg">
                      {strings.import.recentItem(
                        day ? formatLong(day) : batch.createdAt,
                        batch.taskCount,
                      )}
                    </span>
                    {batch.revertedAt ? (
                      <Badge>{strings.import.recentReverted}</Badge>
                    ) : (
                      <Button
                        variant="ghost"
                        onClick={() => setRevertTarget(batch.id)}
                      >
                        {strings.import.revertShort}
                      </Button>
                    )}
                  </li>
                );
              })}
            </ul>
          ) : (
            <p className="text-muted">{strings.import.recentEmpty}</p>
          )}
        </Card>
      </div>

      {revertTarget ? (
        <ConfirmDialog
          title={strings.import.revertTitle}
          message={strings.import.revertDescription}
          confirmLabel={strings.import.revertConfirm}
          cancelLabel={strings.import.revertKeep}
          pendingLabel={strings.import.reverting}
          pending={revert.isPending}
          onClose={() => setRevertTarget(null)}
          onConfirm={() =>
            revert.mutate(
              { batchId: revertTarget },
              {
                onSuccess: (result) => {
                  setRevertTarget(null);
                  commit.reset();
                  preview.reset();
                  setContent(null);
                  setRevertNote(
                    strings.import.reverted(result.reverted, result.kept),
                  );
                },
                onError: () => setRevertTarget(null),
              },
            )
          }
        />
      ) : null}
    </div>
  );
}
