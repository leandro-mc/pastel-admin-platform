import { useId, type ReactNode } from "react";
import { cardClass, compactFields } from "./styles";

/**
 * Bloque del panel editorial: tarjeta compacta con título, descripción opcional y acciones. Sustituye a `Panel` del kit
 * (más holgado) para que el panel tenga la misma densidad que lo que ve el lector.
 */
export function Section({
  title,
  description,
  actions,
  children,
  className = "",
}: {
  title: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
}) {
  const titleId = useId();
  return (
    <section
      aria-labelledby={titleId}
      className={`${cardClass} ${compactFields} ${className}`.trim()}
    >
      <header className="mb-3 flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h2 id={titleId} className="text-base font-bold text-fg">
            {title}
          </h2>
          {description ? (
            <p className="mt-0.5 text-sm leading-snug text-muted">
              {description}
            </p>
          ) : null}
        </div>
        {actions}
      </header>
      {children}
    </section>
  );
}
