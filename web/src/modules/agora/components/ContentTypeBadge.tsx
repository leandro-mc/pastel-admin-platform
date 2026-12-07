import type { ContentType } from "../api/schemas";
import { strings } from "../strings";
import { Chip, type ChipTone } from "./Chip";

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

const tones: Record<ContentType, ChipTone> = {
  facts: "success",
  analysis: "info",
  opinion: "warning",
};

/** Tipo de contenido (hechos, análisis u opinión), siempre visible para no confundir hechos con opinión. */
export function ContentTypeBadge({
  type,
  size,
}: {
  type: ContentType;
  size?: "default" | "mini";
}) {
  return (
    <Chip tone={tones[type]} size={size} title={contentTypeHints[type]}>
      {contentTypeLabels[type]}
    </Chip>
  );
}

export function VideoChip() {
  return <Chip>{strings.card.videoChip}</Chip>;
}
