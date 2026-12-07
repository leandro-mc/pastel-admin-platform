import { BadgeCheck, Clock, FilePenLine } from "lucide-react";
import { formatDate } from "../lib/format";
import type { Seal } from "../api/schemas";
import { strings } from "../strings";
import { Chip, type ChipTone } from "./Chip";

/** Texto del sello: el estado nunca se comunica solo con color. */
export function sealLabel(seal: Seal, compact = false): string {
  switch (seal.state) {
    case "verified":
      return compact || seal.verifiers.length === 0
        ? strings.seal.verified
        : strings.seal.verifiedBy(
            seal.verifiers.map((v) => v.name).join(", "),
            formatDate(seal.verifiers[seal.verifiers.length - 1]?.verifiedAt),
          );
    case "modifiedAfterVerification":
      return strings.seal.modified;
    case "pending":
      return strings.seal.pending;
  }
}

const icons = {
  verified: BadgeCheck,
  pending: Clock,
  modifiedAfterVerification: FilePenLine,
} as const;

const tones: Record<Seal["state"], ChipTone> = {
  verified: "success",
  pending: "warning",
  modifiedAfterVerification: "info",
};

const shortLabels: Record<Seal["state"], string> = {
  verified: strings.seal.verified,
  pending: strings.seal.pendingShort,
  modifiedAfterVerification: strings.seal.modifiedShort,
};

/** Sello de verificación con su texto completo (estándares, «Cómo sabemos esto»): icono y texto, sin relleno. */
export function SealBadge({
  seal,
  compact = false,
}: {
  seal: Seal;
  compact?: boolean;
}) {
  const Icon = icons[seal.state];
  return (
    <Chip tone={tones[seal.state]} icon={<Icon aria-hidden="true" size={14} />}>
      {sealLabel(seal, compact)}
    </Chip>
  );
}

/**
 * Sello abreviado para el encabezado de una tarjeta o pieza («Verificado», «Pendiente»). Quien usa un lector de pantalla
 * oye el texto completo y, con el cursor encima, se ve quién verificó y cuándo.
 */
export function SealChip({ seal }: { seal: Seal }) {
  const Icon = icons[seal.state];
  const full = sealLabel(seal);
  return (
    <Chip
      tone={tones[seal.state]}
      icon={<Icon aria-hidden="true" size={14} />}
      title={full}
    >
      <span aria-hidden="true">{shortLabels[seal.state]}</span>
      <span className="sr-only">{full}</span>
    </Chip>
  );
}

/** Explicación del estado y quién verificó, para la página de la pieza («Cómo sabemos esto»). */
export function SealExplanation({ seal }: { seal: Seal }) {
  const explanation = {
    verified: strings.seal.explainVerified,
    pending: strings.seal.explainPending,
    modifiedAfterVerification: strings.seal.explainModified,
  }[seal.state];
  return (
    <div className="flex flex-col items-start gap-2">
      <SealBadge seal={seal} />
      <p className="text-sm leading-relaxed text-fg-secondary">{explanation}</p>
      {seal.requiredReviews > 1 && seal.state !== "verified" ? (
        <p className="text-sm text-muted">
          {strings.seal.progress(seal.activeReviews, seal.requiredReviews)}
        </p>
      ) : null}
    </div>
  );
}
