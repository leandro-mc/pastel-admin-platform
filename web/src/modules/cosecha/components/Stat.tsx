import type { ReactNode } from "react";

/** Dato destacado (etiqueta y valor) para resúmenes. */
export function Stat({
  label,
  value,
  hint,
  tone = "default",
}: {
  label: string;
  value: ReactNode;
  hint?: ReactNode;
  tone?: "default" | "warning" | "danger";
}) {
  return (
    <div className="min-w-0 rounded-xl border border-line bg-surface px-2.5 py-1.5 sm:px-3 sm:py-2">
      <p className="text-[0.68rem] font-semibold tracking-wide text-muted uppercase">
        {label}
      </p>
      <p
        className={`text-base leading-tight font-bold break-words tabular-nums sm:text-lg ${tone === "danger" ? "text-danger" : "text-fg"}`}
      >
        {value}
      </p>
      {hint ? (
        <p className="text-[0.7rem] leading-snug text-muted max-sm:hidden">
          {hint}
        </p>
      ) : null}
    </div>
  );
}
