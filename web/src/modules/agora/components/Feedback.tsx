import { Leaf } from "lucide-react";
import type { ReactNode } from "react";
import { Button, CheckboxField, StateView } from "@/core/ui";
import { describeError } from "../lib/format";
import { useCalmMode } from "../lib/preferences";
import { useAgoraFavicon } from "../lib/useDocumentTitle";
import { strings } from "../strings";

export function LoadingState() {
  return <StateView status="loading" title={strings.common.loading} />;
}

export function LoadError({
  error,
  onRetry,
  title = strings.common.errorTitle,
}: {
  error: unknown;
  onRetry?: () => void;
  title?: string;
}) {
  return (
    <StateView
      status="error"
      title={title}
      description={describeError(error)}
      action={
        onRetry ? (
          <Button variant="secondary" onClick={onRetry}>
            {strings.common.retry}
          </Button>
        ) : undefined
      }
    />
  );
}

/** Interruptor del modo calma (AG-CAL-01). */
export function CalmToggle() {
  const [calm, setCalm] = useCalmMode();
  return (
    <div className="flex items-start gap-2 rounded-xl border border-line bg-surface px-3 py-2">
      <Leaf aria-hidden="true" size={18} className="mt-3 shrink-0 text-accent-strong" />
      <CheckboxField
        label={strings.calm.label}
        description={strings.calm.hint}
        checked={calm}
        onChange={(event) => setCalm(event.target.checked)}
      />
    </div>
  );
}

/** Paginación simple (anterior / siguiente) para listados. */
export function Pager({
  page,
  totalPages,
  onPage,
}: {
  page: number;
  totalPages: number;
  onPage: (page: number) => void;
}) {
  if (totalPages <= 1) return null;
  return (
    <nav
      aria-label="Paginación"
      className="flex flex-wrap items-center justify-between gap-3"
    >
      <Button
        variant="secondary"
        disabled={page <= 1}
        onClick={() => onPage(page - 1)}
      >
        {strings.common.previous}
      </Button>
      <span className="text-sm text-fg-secondary">
        {strings.common.pageOf(page, totalPages)}
      </span>
      <Button
        variant="secondary"
        disabled={page >= totalPages}
        onClick={() => onPage(page + 1)}
      >
        {strings.common.next}
      </Button>
    </nav>
  );
}

/**
 * Contenedor de página del módulo. Con `rail`, la forma del prototipo: columna de lectura y columna lateral (que pasa
 * debajo en pantallas angostas). Sin `rail` (panel editorial), una sola columna ancha.
 */
export function AgoraPage({ children, rail }: { children: ReactNode; rail?: ReactNode }) {
  useAgoraFavicon();
  if (!rail) {
    return (
      <div data-module="agora" className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-6 sm:px-6">
        {children}
      </div>
    );
  }
  return (
    <div
      data-module="agora"
      className="mx-auto grid w-full max-w-6xl items-start justify-center gap-5 px-3 py-4 sm:px-6 xl:grid-cols-[minmax(0,42rem)_19rem]"
    >
      <div className="mx-auto flex w-full max-w-2xl min-w-0 flex-col gap-4">{children}</div>
      {/* En escritorio la columna lateral se queda fija y se desplaza por su cuenta, sin esperar al final del flujo. */}
      <div className="mx-auto w-full max-w-2xl xl:sticky xl:top-[calc(var(--shell-topbar-height)+var(--shell-locbar-height)+1.5rem)] xl:max-h-[calc(100dvh-var(--shell-topbar-height)-var(--shell-locbar-height)-3rem)] xl:overflow-y-auto xl:overscroll-contain xl:[scrollbar-width:thin]">
        {rail}
      </div>
    </div>
  );
}
