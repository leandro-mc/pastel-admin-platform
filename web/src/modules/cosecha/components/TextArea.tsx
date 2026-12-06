import { useId, type ComponentProps } from "react";
import { inputClass, labelClass } from "../styles";

type Props = Omit<ComponentProps<"textarea">, "className"> & {
  label: string;
  error?: string;
  hint?: string;
};

/** Área de texto etiquetada, con el mismo contrato de ayuda y error que `TextField`. */
export function TextArea({ label, error, hint, rows = 3, id, ...area }: Props) {
  const generated = useId();
  const areaId = id ?? generated;
  const describedBy =
    [hint ? `${areaId}-hint` : null, error ? `${areaId}-error` : null]
      .filter(Boolean)
      .join(" ") || undefined;
  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={areaId} className={labelClass}>
        {label}
      </label>
      <textarea
        {...area}
        id={areaId}
        rows={rows}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy}
        className={`${inputClass} rounded-lg py-2 leading-snug`}
      />
      {hint ? (
        <p id={`${areaId}-hint`} className="text-xs text-muted">
          {hint}
        </p>
      ) : null}
      {error ? (
        <p id={`${areaId}-error`} className="text-sm text-danger">
          {error}
        </p>
      ) : null}
    </div>
  );
}
