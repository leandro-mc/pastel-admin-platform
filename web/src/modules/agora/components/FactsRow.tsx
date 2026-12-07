import type { Fact } from "../api/schemas";
import { strings } from "../strings";

/** Datos clave de una pieza (una fecha, una cifra): tarjetitas en una fila que se acomoda al ancho disponible. */
export function FactsRow({ facts }: { facts: Fact[] }) {
  if (facts.length === 0) return null;
  return (
    <ul
      aria-label={strings.card.keyFacts}
      className="grid grid-cols-[repeat(auto-fit,minmax(8.5rem,1fr))] gap-2 rounded-xl border border-line bg-surface-sunken p-2.5"
    >
      {facts.map((fact) => (
        <li
          key={`${fact.label}-${fact.text}`}
          className="flex flex-col gap-0.5 rounded-lg border border-line bg-surface p-2.5"
        >
          <p className="text-xs font-bold text-fg">{fact.label}</p>
          <p className="text-xs leading-snug text-fg-secondary">{fact.text}</p>
        </li>
      ))}
    </ul>
  );
}
