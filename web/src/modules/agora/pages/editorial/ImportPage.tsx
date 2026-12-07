import { useCallback, useState } from "react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { CheckboxField } from "@/core/ui";
import { useImportArticles } from "../../api/mutations";
import { useImportCatalog } from "../../api/queries";
import type {
  ImportItem,
  ImportResult,
  ImportStatus,
  ResearchBrief,
} from "../../api/schemas";
import { BriefPromptSection } from "../../components/BriefPromptSection";
import { Chip, type ChipTone } from "../../components/Chip";
import { EditorialShell } from "../../components/EditorialShell";
import { ImportForm } from "../../components/ImportForm";
import { Note } from "../../components/Note";
import { Section } from "../../components/Section";
import { linkClass } from "../../components/styles";
import { formatDateTime } from "../../lib/format";
import {
  buildResearchPrompt,
  researchPromptFiles,
} from "../../lib/researchPrompt";
import { useDocumentTitle } from "../../lib/useDocumentTitle";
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

function PromptSection() {
  const catalog = useImportCatalog();
  const build = useCallback(
    (brief: ResearchBrief | null) =>
      buildResearchPrompt(brief, catalog.data ?? null),
    [catalog.data],
  );
  return (
    <BriefPromptSection
      kind="research"
      texts={t}
      files={researchPromptFiles}
      build={build}
      catalog={{
        isPending: catalog.isPending,
        isError: catalog.isError,
        ready: catalog.data
          ? b.catalogReady(
              catalog.data.topics.length,
              catalog.data.series.length,
            )
          : null,
        refetch: () => void catalog.refetch(),
      }}
    />
  );
}

function ImportSection() {
  const importer = useImportArticles();
  const auth = useAuth();
  // Publicar al importar también exige gestionar contenido; el servidor lo comprueba y aquí solo se oculta la opción.
  const canPublish = auth.hasPermission(agoraPermissions.manage);
  const [publish, setPublish] = useState(false);

  return (
    <ImportForm
      id="agora-import"
      texts={t}
      importLabel={canPublish && publish ? t.importAndPublish : t.importAction}
      pending={importer.isPending}
      error={importer.isError ? importer.error : null}
      onInputChange={() => importer.reset()}
      options={
        canPublish ? (
          <CheckboxField
            label={t.publishLabel}
            description={t.publishHint}
            checked={publish}
            onChange={(event) => setPublish(event.target.checked)}
          />
        ) : null
      }
      onRun={(items, dryRun, clear) =>
        importer.mutate(
          { items, dryRun, publish: canPublish && publish },
          {
            // Si todo entró, se vacía el campo: volver a pulsar no repite nada (los titulares repetidos se omiten de todos modos).
            onSuccess: (result) => {
              if (
                !result.dryRun &&
                result.invalid === 0 &&
                result.duplicates === 0
              )
                clear();
            },
          },
        )
      }
    >
      {importer.data ? <ResultView result={importer.data} /> : null}
    </ImportForm>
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
