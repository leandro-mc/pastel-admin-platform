import { useCallback } from "react";
import { useAuth } from "@/core/auth";
import { useImportNews } from "../../api/mutations";
import { useNewsImportCatalog } from "../../api/queries";
import type {
  ImportStatus,
  NewsImportItem,
  NewsImportResult,
  ResearchBrief,
} from "../../api/schemas";
import { BriefPromptSection } from "../../components/BriefPromptSection";
import { Chip, type ChipTone } from "../../components/Chip";
import { EditorialShell } from "../../components/EditorialShell";
import { ImportForm } from "../../components/ImportForm";
import { Note } from "../../components/Note";
import { Section } from "../../components/Section";
import { linkClass } from "../../components/styles";
import { formatDateOnly } from "../../lib/format";
import { buildNewsPrompt, newsPromptFiles } from "../../lib/newsPrompt";
import { useDocumentTitle } from "../../lib/useDocumentTitle";
import { agoraPermissions } from "../../permissions";
import { strings } from "../../strings";

const t = strings.editorial.importNews;
const b = t.briefs;
const r = t.result;

/**
 * Importar noticias de actualidad (solo administración): el prompt para la IA, con los temas que ya se siguen y las fuentes
 * oficiales que acepta el servidor, y la carga de lo que ella entrega. Las noticias no tienen borrador, así que importarlas exige
 * además gestionar contenido; el servidor lo comprueba y aquí solo se avisa y se apagan las acciones.
 */
export function Component() {
  useDocumentTitle(strings.editorial.nav.importNews);
  const canImport = useAuth().hasPermission(agoraPermissions.manage);
  return (
    <EditorialShell
      permission={agoraPermissions.contentImport}
      title={t.title}
      description={t.description}
    >
      <PromptSection />
      {canImport ? null : <Note>{t.needsManage}</Note>}
      <ImportSection canImport={canImport} />
    </EditorialShell>
  );
}

function PromptSection() {
  const catalog = useNewsImportCatalog();
  const build = useCallback(
    (brief: ResearchBrief | null) =>
      buildNewsPrompt(brief, catalog.data ?? null),
    [catalog.data],
  );
  return (
    <BriefPromptSection
      kind="news"
      texts={t}
      files={newsPromptFiles}
      build={build}
      catalog={{
        isPending: catalog.isPending,
        isError: catalog.isError,
        ready: catalog.data
          ? b.catalogReady(catalog.data.topics.length, catalog.data.total)
          : null,
        refetch: () => void catalog.refetch(),
      }}
    />
  );
}

function ImportSection({ canImport }: { canImport: boolean }) {
  const importer = useImportNews();
  return (
    <ImportForm
      id="agora-import-news"
      texts={t}
      importLabel={t.importAction}
      pending={importer.isPending}
      error={importer.isError ? importer.error : null}
      disabled={!canImport}
      onInputChange={() => importer.reset()}
      onRun={(items, dryRun, clear) =>
        importer.mutate(
          { items, dryRun },
          {
            // Si todo entró, se vacía el campo: volver a pulsar no repite nada (lo ya registrado se omite de todos modos).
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

function ResultView({ result }: { result: NewsImportResult }) {
  return (
    <Section
      title={result.dryRun ? r.reviewTitle : r.doneTitle}
      description={r.summary(
        result.imported,
        result.invalid,
        result.duplicates,
      )}
    >
      <div className="flex flex-col gap-3">
        {result.newTopics.length > 0 ? (
          <Note>
            {r.newTopics}: {result.newTopics.join(", ")}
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

function ResultItem({ item }: { item: NewsImportItem }) {
  const failed = item.status === "invalid" || item.status === "duplicate";
  return (
    <li className="flex flex-col gap-1.5 rounded-lg border border-line px-3 py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="min-w-0 font-semibold text-fg">
          {item.headline || r.item(item.index + 1)}
        </span>
        <Chip tone={statusTone[item.status]}>{r[item.status]}</Chip>
      </div>

      {failed ? null : (
        <>
          <p className="text-sm text-fg-secondary">
            {[
              item.outlet,
              item.publishedOn
                ? `${r.date} ${formatDateOnly(item.publishedOn)}`
                : "",
            ]
              .filter(Boolean)
              .join(" · ")}
          </p>
          <p className="text-sm text-fg-secondary">
            {r.topic}: {item.topic}
            {item.topicCreated ? ` (${r.newMark})` : ""}
          </p>
          <div className="flex flex-wrap items-center gap-2">
            {item.host ? (
              <Chip tone={item.sourceKind === "press" ? "neutral" : "accent"}>
                {`${item.sourceKind === "press" ? r.sourcePress : r.sourceOfficial}: ${item.host}`}
              </Chip>
            ) : null}
            {item.url ? (
              <a
                href={item.url}
                target="_blank"
                rel="noopener noreferrer"
                className={linkClass}
              >
                {r.openLink}
              </a>
            ) : null}
          </div>
        </>
      )}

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
    </li>
  );
}
