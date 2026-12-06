import type { ContentType } from "../api/schemas";
import { strings } from "../strings";
import { chipClass } from "./styles";

export const contentTypeLabels: Record<ContentType, string> = {
  facts: strings.contentType.facts,
  analysis: strings.contentType.analysis,
  opinion: strings.contentType.opinion,
};

export const contentTypeHints: Record<ContentType, string> = {
  facts: strings.contentType.factsHint,
  analysis: strings.contentType.analysisHint,
  opinion: strings.contentType.opinionHint,
};

const tones: Record<ContentType, string> = {
  facts: "text-success",
  analysis: "text-info",
  opinion: "text-warning",
};

/** Tipo de contenido (hechos, análisis u opinión), siempre visible para no confundir hechos con opinión. */
export function ContentTypeBadge({ type }: { type: ContentType }) {
  return (
    <span
      title={contentTypeHints[type]}
      className={`${chipClass} ${tones[type]}`}
    >
      {contentTypeLabels[type]}
    </span>
  );
}

export function VideoChip() {
  return (
    <span className={`${chipClass} text-fg`}>{strings.card.videoChip}</span>
  );
}
