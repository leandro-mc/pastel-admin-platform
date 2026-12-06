import { useId, type ReactNode } from "react";

type PanelProps = {
  title?: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
};

/** Panel compacto del módulo: el mismo contrato que el del kit, con menos relleno y título más pequeño. */
export function Panel({
  title,
  description,
  actions,
  children,
  className = "",
}: PanelProps) {
  const titleId = useId();
  const hasHeader = title != null || description != null || actions != null;
  return (
    <section
      className={`flex flex-col gap-3 rounded-2xl border border-line bg-surface p-3 shadow-sm sm:px-4 ${className}`.trim()}
      aria-labelledby={title != null ? titleId : undefined}
    >
      {hasHeader ? (
        <header className="flex flex-wrap items-start justify-between gap-2">
          <div className="min-w-0">
            {title != null ? (
              <h2 id={titleId} className="text-base font-bold text-fg">
                {title}
              </h2>
            ) : null}
            {description != null ? (
              <p className="text-xs text-muted">{description}</p>
            ) : null}
          </div>
          {actions}
        </header>
      ) : null}
      {children}
    </section>
  );
}
