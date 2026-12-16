import { Download, FileUp } from "lucide-react";
import { useId, useState } from "react";
import { isApiError } from "@/core/api";
import { useNotify } from "@/core/notifications";
import { Alert, Button, ConfirmDialog, Panel } from "@/core/ui";
import { labelClass } from "@/core/ui/styles";
import {
  downloadStudioBackup,
  useEmails,
  useImportStudioBackup,
  useLetters,
  useOffers,
  useVersions,
} from "../api/hooks";
import type { StudioImportResult } from "../api/schemas";
import { formatDateTime } from "../lib/format";
import { nestedCard } from "../lib/marker";
import {
  describeStudioPath,
  hasAnything,
  LIST_SECTIONS,
  MAX_STUDIO_FILE_BYTES,
  readStudioBackup,
  type ListSection,
  type ReadStudioBackup,
  type StudioCounts,
} from "../lib/studioBackup";
import { strings } from "../strings";
import { ErrorNotice } from "./Form";

const t = strings.backup.studio;
type Picked = Extract<ReadStudioBackup, { ok: true }> & { name: string };

/** «3 ofertas, 2 CV…» a partir de los conteos, en el orden de la pantalla. */
const summarize = (counts: StudioCounts) =>
  [
    ...LIST_SECTIONS.map(
      (key) => `${counts[key]} ${t.sections[key].toLowerCase()}`,
    ),
    ...(counts.publicContent ? [t.publicContent.toLowerCase()] : []),
  ].join(", ");

/**
 * Respaldo de ofertas y documentos, aparte del del banco: descargar las ofertas con su estado, los CV, las cartas, los correos y
 * el perfil público, e importarlos fusionando (agrega lo nuevo, actualiza lo que está en ambos y conserva lo demás). Antes de
 * importar se puede simular y se ofrece una copia de lo actual; si algo no es válido el servidor no cambia nada.
 */
export function StudioBackupPanels() {
  const notify = useNotify();
  const offers = useOffers();
  const versions = useVersions();
  const letters = useLetters();
  const emails = useEmails();
  const importer = useImportStudioBackup();
  const fileId = useId();
  const [downloading, setDownloading] = useState(false);
  const [downloadError, setDownloadError] = useState<unknown>(null);
  const [picked, setPicked] = useState<Picked | null>(null);
  const [problem, setProblem] = useState<keyof typeof t.import.reasons | null>(
    null,
  );
  const [confirming, setConfirming] = useState(false);
  const [preview, setPreview] = useState<StudioImportResult | null>(null);
  const [result, setResult] = useState<StudioImportResult | null>(null);
  const [progress, setProgress] = useState("");

  const current: Record<ListSection, number | null> = {
    offers: offers.data?.length ?? null,
    cvVersions: versions.data?.length ?? null,
    letters: letters.data?.length ?? null,
    emails: emails.data?.length ?? null,
  };
  const today = LIST_SECTIONS.map(
    (key) => `${current[key] ?? "…"} ${t.sections[key].toLowerCase()}`,
  ).join(", ");

  const download = async () => {
    setDownloadError(null);
    setDownloading(true);
    try {
      await downloadStudioBackup(
        t.export.fileName(new Date().toLocaleDateString("sv-SE")),
      );
      notify(t.export.done, "success");
    } catch (error) {
      setDownloadError(error);
    } finally {
      setDownloading(false);
    }
  };

  const choose = async (file: File | undefined) => {
    setResult(null);
    setPreview(null);
    importer.reset();
    if (!file) return;
    const read = readStudioBackup(
      file.size > MAX_STUDIO_FILE_BYTES ? "" : await file.text(),
      file.size,
    );
    if (read.ok) {
      setPicked({ ...read, name: file.name });
      setProblem(null);
    } else {
      setPicked(null);
      setProblem(read.reason);
    }
  };

  const reset = () => {
    setPicked(null);
    setProblem(null);
    setPreview(null);
    setConfirming(false);
    importer.reset();
  };

  const run = (dryRun: boolean) => {
    if (!picked) return;
    setProgress("");
    importer.mutate(
      {
        raw: picked.raw,
        dryRun,
        onProgress: (done, total) =>
          setProgress(t.import.progress(done, total)),
      },
      {
        onSuccess: (done) => {
          setConfirming(false);
          if (dryRun) {
            setPreview(done);
            return;
          }
          setPicked(null);
          setPreview(null);
          setResult(done);
          notify(t.import.success, "success");
        },
        onError: () => setConfirming(false),
      },
    );
  };

  return (
    <>
      <Panel title={t.export.title} description={t.export.description}>
        <div className="flex flex-col gap-4">
          <p className="text-sm text-fg-secondary">
            <span className="font-medium text-fg">{t.export.today}</span>{" "}
            {today}.
          </p>
          <div className="grid gap-3 sm:grid-cols-2">
            <div className={`rounded-xl border p-3 ${nestedCard}`}>
              <p className="text-sm font-semibold text-fg">
                {t.export.includesTitle}
              </p>
              <p className="mt-1 text-sm text-fg-secondary">
                {t.export.includes}
              </p>
            </div>
            <div className={`rounded-xl border p-3 ${nestedCard}`}>
              <p className="text-sm font-semibold text-fg">
                {t.export.excludesTitle}
              </p>
              <p className="mt-1 text-sm text-fg-secondary">
                {t.export.excludes}
              </p>
            </div>
          </div>
          <Alert variant="warning" message={t.export.privacy} />
          <div className="flex flex-wrap items-center gap-3">
            <Button
              variant="primary"
              type="button"
              loading={downloading}
              loadingLabel={t.export.downloading}
              onClick={() => void download()}
            >
              <Download aria-hidden="true" className="size-4" />
              {t.export.download}
            </Button>
          </div>
          <ErrorNotice error={downloadError} />
        </div>
      </Panel>

      <Panel title={t.import.title} description={t.import.description}>
        <div className="flex flex-col gap-4">
          <Alert
            variant="info"
            message={
              <>
                <span className="font-semibold">{t.import.howTitle}.</span>{" "}
                {t.import.how}
              </>
            }
          />

          {result ? <Outcome title={t.import.success} data={result} /> : null}

          <div className="flex flex-col gap-1.5">
            <label htmlFor={fileId} className={labelClass}>
              {t.import.pick}
            </label>
            <input
              id={fileId}
              type="file"
              accept=".json,application/json"
              className="text-sm text-fg file:mr-3 file:min-h-9 file:rounded-lg file:border file:border-line-strong file:bg-surface file:px-3 file:py-1.5 file:text-sm file:font-medium file:text-fg"
              onChange={(e) => {
                const input = e.target;
                void choose(input.files?.[0]).finally(() => {
                  input.value = "";
                });
              }}
            />
          </div>

          {problem ? (
            <Alert variant="error" message={t.import.reasons[problem]} />
          ) : null}

          {picked ? (
            <div
              className={`flex flex-col gap-3 rounded-xl border p-4 ${nestedCard}`}
            >
              <p className="flex flex-wrap items-center gap-2 text-sm font-semibold text-fg">
                <FileUp
                  aria-hidden="true"
                  className="size-4 text-accent-strong"
                />
                <span className="break-all">{picked.name}</span>
                {picked.exportedAt ? (
                  <span className="text-xs font-normal text-muted">
                    {t.import.exportedOn} {formatDateTime(picked.exportedAt)}
                  </span>
                ) : null}
              </p>
              <table className="w-full text-sm">
                <caption className="mb-1 text-left text-xs font-semibold text-muted">
                  {t.import.compare}
                </caption>
                <thead>
                  <tr className="text-left text-xs text-muted">
                    <th scope="col" className="py-1 font-medium">
                      <span className="sr-only">Sección</span>
                    </th>
                    <th scope="col" className="py-1 text-right font-medium">
                      {t.import.fileColumn}
                    </th>
                    <th scope="col" className="py-1 text-right font-medium">
                      {t.import.todayColumn}
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-line">
                  {LIST_SECTIONS.map((key) => (
                    <tr key={key}>
                      <th
                        scope="row"
                        className="py-1.5 text-left font-normal text-fg-secondary"
                      >
                        {t.sections[key]}
                      </th>
                      <td className="py-1.5 text-right text-fg tabular-nums">
                        {picked.counts[key]}
                      </td>
                      <td className="py-1.5 text-right text-muted tabular-nums">
                        {current[key] ?? "…"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {picked.counts.publicContent ? (
                <p className="text-sm text-fg-secondary">
                  {t.import.publicContentFile}
                </p>
              ) : null}

              {hasAnything(picked.counts) ? (
                <>
                  {preview ? (
                    <Outcome
                      title={t.import.previewTitle}
                      hint={t.import.previewHint}
                      data={preview}
                    />
                  ) : null}
                  <div className="flex flex-col gap-2 border-t border-line pt-3">
                    <div className="flex flex-wrap items-center gap-3">
                      <Button
                        variant="secondary"
                        type="button"
                        loading={downloading}
                        loadingLabel={t.export.downloading}
                        onClick={() => void download()}
                      >
                        {t.import.saveFirst}
                      </Button>
                      <span className="text-sm text-muted">
                        {t.import.saveFirstHint}
                      </span>
                    </div>
                    <div className="flex flex-wrap items-center gap-3">
                      <Button
                        variant="secondary"
                        type="button"
                        loading={
                          importer.isPending && importer.variables?.dryRun
                        }
                        loadingLabel={progress || t.import.previewing}
                        disabled={importer.isPending}
                        onClick={() => run(true)}
                      >
                        {t.import.preview}
                      </Button>
                      <Button
                        variant="primary"
                        type="button"
                        disabled={importer.isPending}
                        onClick={() => setConfirming(true)}
                      >
                        {t.import.run}
                      </Button>
                      <Button
                        variant="ghost"
                        type="button"
                        disabled={importer.isPending}
                        onClick={reset}
                      >
                        {t.import.clear}
                      </Button>
                    </div>
                  </div>
                </>
              ) : (
                <Alert variant="warning" message={t.import.nothing} />
              )}
            </div>
          ) : null}

          <ImportProblems error={importer.error} />
        </div>
      </Panel>

      {confirming && picked ? (
        <ConfirmDialog
          title={t.import.confirmTitle}
          message={t.import.confirmMessage(summarize(picked.counts))}
          confirmLabel={t.import.confirm}
          cancelLabel={strings.common.cancel}
          pendingLabel={progress || t.import.working}
          pending={importer.isPending}
          onClose={() => setConfirming(false)}
          onConfirm={() => run(false)}
        />
      ) : null}
    </>
  );
}

/** Tabla de qué se agregó, actualizó, quedó igual o se conserva por sección (de una simulación o de una importación). */
function Outcome({
  title,
  hint,
  data,
}: {
  title: string;
  hint?: string;
  data: StudioImportResult;
}) {
  return (
    <Alert
      variant={data.dryRun ? "info" : "success"}
      message={
        <div className="flex flex-col gap-2">
          <p className="font-semibold">{title}</p>
          {hint ? <p>{hint}</p> : null}
          <table className="w-full text-sm">
            <thead>
              <tr className="text-left text-xs">
                <th scope="col" className="py-1 font-medium">
                  <span className="sr-only">Sección</span>
                </th>
                {(["created", "updated", "unchanged", "kept"] as const).map(
                  (column) => (
                    <th
                      key={column}
                      scope="col"
                      className="py-1 text-right font-medium"
                    >
                      {t.import.columns[column]}
                    </th>
                  ),
                )}
              </tr>
            </thead>
            <tbody>
              {LIST_SECTIONS.map((key) => (
                <tr key={key}>
                  <th scope="row" className="py-1 text-left font-normal">
                    {t.sections[key]}
                  </th>
                  <td className="py-1 text-right tabular-nums">
                    {data[key].created}
                  </td>
                  <td className="py-1 text-right tabular-nums">
                    {data[key].updated}
                  </td>
                  <td className="py-1 text-right tabular-nums">
                    {data[key].unchanged}
                  </td>
                  <td className="py-1 text-right tabular-nums">
                    {data[key].kept}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {data.publicContentSections > 0 ? (
            <p>{t.import.contentSections(data.publicContentSections)}.</p>
          ) : null}
          {data.skippedPublicContent.length > 0 ? (
            <p>
              {t.import.skippedContent(data.skippedPublicContent.join(", "))}
            </p>
          ) : null}
        </div>
      }
    />
  );
}

/** Los problemas del archivo, uno por línea y con su lugar (sección, posición y campo), o el aviso general si no hay detalle. */
function ImportProblems({ error }: { error: unknown }) {
  if (!error) return null;
  const details =
    isApiError(error) && !error.isNetwork ? Object.entries(error.errors) : [];
  if (details.length === 0) return <ErrorNotice error={error} />;
  return (
    <Alert
      variant="error"
      message={
        <div className="flex flex-col gap-1.5">
          <p className="font-medium">{t.import.problemsTitle}</p>
          <ul className="list-disc pl-5">
            {details.map(([path, messages]) => (
              <li key={path}>
                <span className="font-medium">{describeStudioPath(path)}</span>:{" "}
                {messages.join(" ")}
              </li>
            ))}
          </ul>
        </div>
      }
    />
  );
}
