import { Leaf } from "lucide-react";
import { useId, type ReactNode } from "react";
import { Button, StateView } from "@/core/ui";
import "../assets/fonts.css";
import { describeError } from "../lib/format";
import { useCalmMode } from "../lib/preferences";
import { useAgoraFavicon } from "../lib/useDocumentTitle";
import { strings } from "../strings";
import {
  cardClass,
  focusRing,
  fontClass,
  stayPutRail,
  stayPutWide,
} from "./styles";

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

/**
 * Interruptor del modo calma (AG-CAL-01): icono, texto y un interruptor a la derecha. El estado lo da `aria-checked`
 * (y la posición del botón), no solo el color.
 */
export function CalmToggle() {
  const [calm, setCalm] = useCalmMode();
  const id = useId();
  return (
    <div className={`${cardClass} flex items-center gap-3 p-3!`}>
      <span
        aria-hidden="true"
        className="grid size-10 shrink-0 place-items-center rounded-lg bg-accent-soft text-accent-strong"
      >
        <Leaf size={20} />
      </span>
      <div className="min-w-0 flex-1">
        <p id={`${id}-label`} className="text-sm font-bold text-fg">
          {strings.calm.label}
        </p>
        <p id={`${id}-hint`} className="text-xs leading-snug text-muted">
          {strings.calm.hint}
        </p>
      </div>
      <button
        type="button"
        role="switch"
        aria-checked={calm}
        aria-labelledby={`${id}-label`}
        aria-describedby={`${id}-hint`}
        onClick={() => setCalm(!calm)}
        className={`group relative inline-flex h-6 w-11 shrink-0 items-center rounded-full bg-line-strong transition-colors aria-checked:bg-accent pointer-coarse:h-7 pointer-coarse:w-12 ${focusRing}`}
      >
        <span
          aria-hidden="true"
          className="ml-0.5 size-5 rounded-full bg-white shadow-sm transition-transform group-aria-checked:translate-x-5 pointer-coarse:size-6 pointer-coarse:group-aria-checked:translate-x-5"
        />
      </button>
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
export function AgoraPage({
  children,
  rail,
}: {
  children: ReactNode;
  rail?: ReactNode;
}) {
  useAgoraFavicon();
  if (!rail) {
    return (
      <div className={stayPutWide}>
        <div
          data-module="agora"
          className={`${fontClass} mx-auto flex w-full max-w-6xl flex-col gap-4 px-3 py-4 sm:px-6`}
        >
          {children}
        </div>
      </div>
    );
  }
  return (
    <div className={stayPutRail}>
      <div
        data-module="agora"
        className={`${fontClass} mx-auto grid w-full max-w-6xl items-start justify-center gap-4 px-3 py-4 sm:px-6 xl:grid-cols-[minmax(0,42rem)_19rem]`}
      >
        <div className="mx-auto flex w-full max-w-2xl min-w-0 flex-col gap-4">
          {children}
        </div>
        {/* En escritorio la columna lateral se queda fija y se desplaza por su cuenta, sin esperar al final del flujo. */}
        <div className="mx-auto w-full max-w-2xl xl:sticky xl:top-20 xl:max-h-[calc(100dvh-6rem)] xl:[scrollbar-width:thin] xl:overflow-y-auto xl:overscroll-contain">
          {rail}
        </div>
      </div>
    </div>
  );
}
