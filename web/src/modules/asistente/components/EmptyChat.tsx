import { MessageSquareText } from "lucide-react";
import { strings } from "../strings";

type Props = {
  scope: string;
  onPick: (text: string) => void;
};

/** Primer encuentro: qué se puede pedir y ejemplos pulsables según el alcance (no se envían solos: se pueden editar). */
export function EmptyChat({ scope, onPick }: Props) {
  const t = strings.empty;
  const examples = t.examples[scope] ?? t.examples.all!;
  return (
    <div className="mx-auto flex max-w-xl flex-1 flex-col items-center justify-center gap-4 py-6 text-center">
      <span
        aria-hidden="true"
        className="grid size-12 place-items-center rounded-2xl bg-accent-soft text-accent-strong"
      >
        <MessageSquareText className="size-6" />
      </span>
      <div>
        <h2 className="text-xl font-semibold text-fg">{t.title}</h2>
        <p className="mt-1 text-sm leading-relaxed text-muted">
          {t.description}
        </p>
      </div>
      <div className="w-full">
        <p className="mb-2 text-sm text-fg-secondary">{t.pick}</p>
        <ul className="grid gap-2 sm:grid-cols-2">
          {examples.map((example) => (
            <li key={example}>
              <button
                type="button"
                onClick={() => onPick(example)}
                className="min-h-11 w-full rounded-xl border border-line-strong bg-surface px-3 py-2 text-left text-sm text-fg hover:bg-accent-soft focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
              >
                {example}
              </button>
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}
