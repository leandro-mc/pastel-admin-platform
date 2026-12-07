import type { Participant } from "../api/schemas";
import { strings } from "../strings";

/** Nombre para listas y selectores: marca a quien es uno mismo y a quien la administración creó sin cuenta. */
export function participantLabel(p: Participant): string {
  return [
    p.displayName,
    p.isMe ? strings.people.you : null,
    p.hasAccount ? null : strings.people.noAccountSuffix,
  ]
    .filter(Boolean)
    .join(" ");
}
