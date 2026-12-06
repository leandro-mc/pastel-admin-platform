import { SunMedium } from "lucide-react";
import type { ReactNode } from "react";
import { useFieldMode } from "../state/useFieldMode";
import { usePageIdentity } from "../state/usePageIdentity";
import { strings } from "../strings";

type PageHeaderProps = {
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
};

/** Cabecera compacta de cada pantalla, con las acciones y el interruptor de «Modo campo». */
export function PageHeader({ title, description, actions }: PageHeaderProps) {
  const [fieldMode, toggleFieldMode] = useFieldMode();
  usePageIdentity(fieldMode);

  return (
    <header className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2 md:items-end">
      <div className="min-w-0">
        <h1 className="text-xl font-bold tracking-tight text-fg">{title}</h1>
        {description ? (
          <div className="text-xs text-fg-secondary">{description}</div>
        ) : null}
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <button
          type="button"
          onClick={toggleFieldMode}
          aria-pressed={fieldMode}
          title={strings.common.fieldModeHint}
          className={`inline-flex items-center gap-1.5 border px-3 text-sm font-medium focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent print:hidden ${
            fieldMode
              ? "border-accent-strong bg-accent-soft text-accent-strong"
              : "border-line-strong bg-surface text-fg-secondary hover:bg-accent-soft"
          }`}
        >
          <SunMedium aria-hidden="true" className="size-4" />
          <span className="max-md:sr-only">{strings.common.fieldMode}</span>
        </button>
        {actions}
      </div>
    </header>
  );
}
