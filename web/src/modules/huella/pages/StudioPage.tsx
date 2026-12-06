import { ArrowLeft, ExternalLink } from "lucide-react";
import { Button, PageHeader, Tab, TabList, TabPanel, Tabs } from "@/core/ui";
import { tonalButton } from "@/core/ui/styles";
import {
  useEmail,
  useEmails,
  useLetter,
  useLetters,
  useVersion,
  useVersions,
} from "../api/hooks";
import { CvEditor } from "../components/CvEditor";
import { DocumentsList } from "../components/DocumentsList";
import { EmailEditor } from "../components/EmailEditor";
import { Loaded } from "../components/Form";
import { GenerateWorkspace } from "../components/GenerateWorkspace";
import { LetterEditor } from "../components/LetterEditor";
import { OfferList } from "../components/OfferList";
import { StudioContextBar } from "../components/StudioContextBar";
import {
  useStudioState,
  type DocKind,
  type StudioTab,
} from "../lib/studioState";
import { strings } from "../strings";
import { usePageIdentity } from "../lib/usePageIdentity";

const tabs = strings.studio.tabs;

/**
 * Crear CV, carta y correo de postulación, en tres pestañas con una barra fija que dice con qué oferta se trabaja: Ofertas (elegir), Generar (pedir
 * el CV, la carta o el correo) y Documentos (lo generado, con su estado de envío). El lugar queda en la dirección: se puede recargar,
 * volver atrás y llegar desde el historial directo a los documentos de una oferta.
 */
export function Component() {
  usePageIdentity();
  const { offerId, docId, docKind, tab, go } = useStudioState();
  const versions = useVersions();
  const letters = useLetters();
  const emails = useEmails();
  const count =
    versions.data && letters.data && emails.data
      ? versions.data.length + letters.data.length + emails.data.length
      : null;
  return (
    <div
      data-module="huella"
      className="mx-auto flex w-full max-w-5xl flex-col gap-5 p-4 sm:p-6"
    >
      <PageHeader
        title={strings.studio.title}
        description={strings.studio.description}
      />
      <StudioContextBar
        offerId={offerId}
        onPick={() => go({ vista: "ofertas", doc: null })}
        onClear={() => go({ oferta: null, doc: null })}
      />
      <Tabs
        selectedKey={tab}
        onSelectionChange={(key) =>
          go({
            vista: key as StudioTab,
            doc: key === "documentos" ? docId : null,
          })
        }
      >
        <TabList aria-label={tabs.label}>
          <Tab id="ofertas">{tabs.offers}</Tab>
          <Tab id="generar">{tabs.generate}</Tab>
          <Tab id="documentos">
            {tabs.documents}
            {count !== null ? ` (${count})` : ""}
          </Tab>
        </TabList>
        <TabPanel id="ofertas">
          <OfferList
            selectedId={offerId}
            onUse={(id) => go({ oferta: id, vista: "generar", doc: null })}
            onDocuments={(id) =>
              go({ oferta: id, vista: "documentos", doc: null })
            }
            onClear={() => go({ oferta: null, doc: null })}
          />
        </TabPanel>
        <TabPanel id="generar">
          <GenerateWorkspace
            offerId={offerId}
            onPickOffer={() => go({ vista: "ofertas" })}
            onGenerated={(kind, id) =>
              go({ vista: "documentos", doc: id, tipo: kind })
            }
          />
        </TabPanel>
        <TabPanel id="documentos">
          {docId ? (
            <OpenDocument
              kind={docKind}
              id={docId}
              onBack={() => go({ doc: null, tipo: null })}
            />
          ) : (
            <DocumentsList
              offerId={offerId}
              onOpen={(kind, id) => go({ doc: id, tipo: kind })}
              onDeleted={(_kind, id) => {
                if (id === docId) go({ doc: null, tipo: null });
              }}
            />
          )}
        </TabPanel>
      </Tabs>
    </div>
  );
}

/**
 * Barra de un documento abierto: «Volver a los documentos» a la izquierda (contorno y flecha) y, a la derecha y con relleno,
 * «Abrir PDF en pestaña nueva» (el mismo visor que «Abrir PDF» de la lista). Está siempre a la vista, en todas las pestañas.
 */
function DocumentBar({
  onBack,
  pdf,
}: {
  onBack: () => void;
  pdf: { tipo: "cv" | "carta"; id: string } | null;
}) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <Button variant="secondary" type="button" onClick={onBack}>
        <ArrowLeft aria-hidden="true" className="size-4" />
        {strings.studio.docs.back}
      </Button>
      {pdf ? (
        <a
          className={`${tonalButton} no-underline`}
          href={`/huella/pdf/${pdf.tipo}/${pdf.id}`}
          target="_blank"
          rel="noopener noreferrer"
        >
          <ExternalLink aria-hidden="true" className="size-4" />
          {strings.studio.docs.openPdfTab}
        </a>
      ) : null}
    </div>
  );
}

/** Un documento abierto: reemplaza a la lista (no se apila debajo) y se vuelve con un botón. */
function OpenDocument({
  kind,
  id,
  onBack,
}: {
  kind: DocKind;
  id: string;
  onBack: () => void;
}) {
  return (
    <div className="flex flex-col gap-4">
      {kind === "carta" ? (
        <OpenLetter id={id} onBack={onBack} />
      ) : kind === "correo" ? (
        <OpenEmail id={id} onBack={onBack} />
      ) : (
        <OpenCv id={id} onBack={onBack} />
      )}
    </div>
  );
}

function OpenCv({ id, onBack }: { id: string; onBack: () => void }) {
  const version = useVersion(id);
  return (
    <>
      <DocumentBar
        onBack={onBack}
        pdf={version.data?.pdfAvailable ? { tipo: "cv", id } : null}
      />
      <Loaded query={version}>
        {(data) => <CvEditor key={data.summary.id} version={data} />}
      </Loaded>
    </>
  );
}

function OpenEmail({ id, onBack }: { id: string; onBack: () => void }) {
  const email = useEmail(id);
  return (
    <>
      <DocumentBar onBack={onBack} pdf={null} />
      <Loaded query={email}>{(data) => <EmailEditor email={data} />}</Loaded>
    </>
  );
}

function OpenLetter({ id, onBack }: { id: string; onBack: () => void }) {
  const letter = useLetter(id);
  return (
    <>
      <DocumentBar
        onBack={onBack}
        pdf={letter.data?.pdfAvailable ? { tipo: "carta", id } : null}
      />
      <Loaded query={letter}>{(data) => <LetterEditor letter={data} />}</Loaded>
    </>
  );
}
