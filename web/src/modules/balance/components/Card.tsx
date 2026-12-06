import { useId, type ReactNode } from "react";
import { cardClass, cardTitleClass } from "./styles";

/** Tarjeta compacta de Balance con su título y, si hace falta, una ayuda y acciones en la misma línea. */
export function Card({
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
  const id = useId();
  return (
    <section aria-labelledby={id} className={`${cardClass} ${className}`}>
      <header className="mb-2 flex flex-wrap items-start justify-between gap-x-3 gap-y-1">
        {/* El texto cede ancho antes de que las acciones bajen de línea. */}
        <div className="min-w-0 flex-1 basis-52">
          <h2 id={id} className={cardTitleClass}>
            {title}
          </h2>
          {description ? (
            <p className="text-xs text-muted">{description}</p>
          ) : null}
        </div>
        {actions}
      </header>
      {children}
    </section>
  );
}
