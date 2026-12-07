import type { ReactNode } from "react";
import {
  ContentTypeBadge,
  contentTypeHints,
} from "../components/ContentTypeBadge";
import { AgoraPage } from "../components/Feedback";
import { Note } from "../components/Note";
import { Rail } from "../components/Rail";
import { SealBadge } from "../components/SealBadge";
import { cardClass, titleClass } from "../components/styles";
import { useDocumentTitle } from "../lib/useDocumentTitle";
import { strings } from "../strings";
import type { Seal } from "../api/schemas";

const example = (state: Seal["state"]): Seal => ({
  state,
  activeReviews: state === "verified" ? 1 : 0,
  requiredReviews: 1,
  verifiers: [],
});

const h2 = "text-base font-bold text-fg";

/** Una tarjeta de la página: título, y texto o lo que se le pase. */
function Block({
  id,
  title,
  className = "",
  children,
}: {
  id: string;
  title: string;
  className?: string;
  children: ReactNode;
}) {
  return (
    <section
      aria-labelledby={id}
      className={`${cardClass} flex flex-col gap-2 ${className}`}
    >
      <h2 id={id} className={h2}>
        {title}
      </h2>
      {children}
    </section>
  );
}

/** Fila «etiqueta — explicación»: la etiqueta a la izquierda y el texto a su lado (debajo en pantallas angostas). */
function Row({ label, text }: { label: ReactNode; text: string }) {
  return (
    <li className="flex flex-col items-start gap-1.5 py-2.5 first:pt-0 last:pb-0 sm:grid sm:grid-cols-[13rem_1fr] sm:items-center sm:gap-3">
      {label}
      <p className="text-sm leading-relaxed text-fg-secondary">{text}</p>
    </li>
  );
}

/**
 * Estándares editoriales (AG-COR-01). Describe cómo funciona la plataforma; la política completa de correcciones
 * la redacta y aprueba el propietario antes del lanzamiento (condición de lanzamiento, no de desarrollo).
 */
export function Component() {
  useDocumentTitle(strings.standards.title);
  const sealRows: { state: Seal["state"]; text: string }[] = [
    { state: "verified", text: strings.seal.explainVerified },
    { state: "pending", text: strings.seal.explainPending },
    { state: "modifiedAfterVerification", text: strings.seal.explainModified },
  ];
  const types = ["facts", "analysis", "opinion"] as const;

  return (
    <AgoraPage rail={<Rail />}>
      <header className="flex flex-col gap-1">
        <h1 className={`${titleClass} text-xl`}>{strings.standards.title}</h1>
        <p className="text-sm text-fg-secondary">
          {strings.standards.description}
        </p>
      </header>
      <Note>{strings.standards.provisional}</Note>

      <Block id="std-seal" title={strings.standards.sealTitle}>
        <p className="text-sm text-fg-secondary">
          {strings.standards.sealIntro}
        </p>
        <ul className="flex flex-col divide-y divide-line">
          {sealRows.map((row) => (
            <Row
              key={row.state}
              label={<SealBadge seal={example(row.state)} compact />}
              text={row.text}
            />
          ))}
        </ul>
      </Block>

      <Block id="std-types" title={strings.standards.typesTitle}>
        <p className="text-sm text-fg-secondary">
          {strings.standards.typesIntro}
        </p>
        <ul className="flex flex-col divide-y divide-line">
          {types.map((type) => (
            <Row
              key={type}
              label={<ContentTypeBadge type={type} />}
              text={contentTypeHints[type]}
            />
          ))}
        </ul>
      </Block>

      <div className="grid gap-3 sm:grid-cols-2">
        <Block id="std-separation" title={strings.standards.separationTitle}>
          <p className="text-sm leading-relaxed text-fg-secondary">
            {strings.standards.separationBody}
          </p>
        </Block>
        <Block id="std-report" title={strings.standards.reportTitle}>
          <p className="text-sm leading-relaxed text-fg-secondary">
            {strings.standards.reportBody}
          </p>
        </Block>
        <Block
          id="std-corrections"
          title={strings.standards.correctionsTitle}
          className="sm:col-span-2"
        >
          <p className="text-sm leading-relaxed text-fg-secondary">
            {strings.standards.correctionsBody}
          </p>
        </Block>
      </div>
    </AgoraPage>
  );
}
