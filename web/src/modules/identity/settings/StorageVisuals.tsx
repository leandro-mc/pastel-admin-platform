import { operationsStrings } from "./operationsStrings";
import { formatBytes, formatDay, formatPercent } from "./operationsFormat";

const t = operationsStrings.storage;

const clamp = (value: number) => Math.min(100, Math.max(0, value));

const fillByLevel: Record<string, string> = {
  normal: "bg-accent-strong",
  warning: "bg-warning",
  critical: "bg-danger",
  unknown: "bg-line-strong",
};

/**
 * Medidor de uso frente a un límite: el relleno lleva la gravedad (acento → advertencia → peligro) y las marcas de aviso
 * y crítico se leen también como texto debajo. El valor siempre está escrito junto al medidor.
 */
export function UsageMeter({
  percent,
  level,
  warningPercent,
  criticalPercent,
  label,
  valueText,
}: {
  percent: number;
  level: string;
  warningPercent: number;
  criticalPercent: number;
  label: string;
  valueText: string;
}) {
  const shown = clamp(percent);
  return (
    <div className="flex flex-col gap-2">
      <div
        role="meter"
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={Math.round(shown * 10) / 10}
        aria-valuetext={valueText}
        className="relative h-4 w-full rounded-full bg-surface-sunken ring-1 ring-line"
      >
        <div
          className={`h-full rounded-full ${fillByLevel[level] ?? fillByLevel.unknown}`}
          style={{ width: `${shown}%`, minWidth: shown > 0 ? "0.5rem" : 0 }}
        />
        {[warningPercent, criticalPercent].map((mark) => (
          <span
            key={mark}
            aria-hidden="true"
            className="absolute inset-y-[-3px] w-0.5 bg-fg/60"
            style={{ left: `${clamp(mark)}%` }}
          />
        ))}
      </div>
      <p className="text-xs text-muted">
        {t.usage.markers(warningPercent, criticalPercent)}
      </p>
    </div>
  );
}

/** Barra fina de una parte de un todo (una fila de la lista por aplicación). La cifra va escrita en la fila. */
export function ShareBar({
  percent,
  label,
}: {
  percent: number;
  label: string;
}) {
  const shown = clamp(percent);
  return (
    <div
      role="meter"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(shown * 10) / 10}
      aria-valuetext={formatPercent(shown)}
      className="h-2.5 w-full rounded-full bg-surface-sunken ring-1 ring-line"
    >
      <div
        className="h-full rounded-full bg-accent-strong"
        style={{ width: `${shown}%`, minWidth: shown > 0 ? "0.375rem" : 0 }}
      />
    </div>
  );
}

const partStyles = [
  { key: "table", fill: "bg-accent-strong" },
  { key: "index", fill: "bg-info" },
  { key: "toast", fill: "bg-line-strong" },
] as const;

/** Composición del almacenamiento (tablas, índices, TOAST): segmentos separados por 2 px y leyenda con la cifra de cada uno. */
export function PartsBar({
  table,
  index,
  toast,
}: {
  table: number;
  index: number;
  toast: number;
}) {
  const values = { table, index, toast };
  const total = table + index + toast;
  const label = partStyles
    .map(({ key }) => `${t.parts[key]} ${formatBytes(values[key])}`)
    .join(", ");
  return (
    <div className="flex flex-col gap-3">
      <div
        role="img"
        aria-label={`${t.parts.listLabel}: ${label}`}
        className="flex h-3 w-full gap-0.5 overflow-hidden rounded-full"
      >
        {total > 0
          ? partStyles
              .filter(({ key }) => values[key] > 0)
              .map(({ key, fill }) => (
                <span
                  key={key}
                  className={`h-full ${fill}`}
                  style={{
                    width: `${(values[key] / total) * 100}%`,
                    minWidth: "0.25rem",
                  }}
                />
              ))
          : null}
      </div>
      <ul className="grid gap-2 sm:grid-cols-3">
        {partStyles.map(({ key, fill }) => (
          <li key={key} className="flex items-start gap-2 text-sm">
            <span
              aria-hidden="true"
              className={`mt-1 size-3 shrink-0 rounded-sm ${fill}`}
            />
            <span className="min-w-0">
              <span className="block text-muted">{t.parts[key]}</span>
              <span className="block font-medium text-fg">
                {formatBytes(values[key])}
                {total > 0
                  ? ` · ${formatPercent((values[key] / total) * 100)}`
                  : ""}
              </span>
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

type Point = { date: string; bytes: number };

/**
 * Evolución del tamaño de la base: línea de 2 px con el último punto marcado (8 px). El eje se ajusta al rango de los datos;
 * por eso los valores mínimo y máximo van escritos y todos los datos están en la tabla que sigue.
 */
export function GrowthChart({ points }: { points: Point[] }) {
  if (points.length < 2) return null;
  const width = 320;
  const height = 96;
  const pad = 8;
  const min = Math.min(...points.map((p) => p.bytes));
  const max = Math.max(...points.map((p) => p.bytes));
  const span = max - min || 1;
  const x = (i: number) => pad + (i / (points.length - 1)) * (width - pad * 2);
  const y = (bytes: number) =>
    max === min
      ? height / 2
      : height - pad - ((bytes - min) / span) * (height - pad * 2);
  const path = points
    .map(
      (p, i) =>
        `${i === 0 ? "M" : "L"}${x(i).toFixed(1)} ${y(p.bytes).toFixed(1)}`,
    )
    .join(" ");
  const first = points[0]!;
  const last = points[points.length - 1]!;

  return (
    <div className="flex flex-col gap-3">
      <svg
        role="img"
        aria-label={t.growth.chartLabel(
          formatDay(first.date),
          formatDay(last.date),
          formatBytes(first.bytes),
          formatBytes(last.bytes),
        )}
        viewBox={`0 0 ${width} ${height}`}
        className="h-24 w-full text-accent-strong"
        preserveAspectRatio="none"
      >
        <path
          d={path}
          fill="none"
          stroke="currentColor"
          strokeWidth={2}
          strokeLinejoin="round"
          strokeLinecap="round"
          vectorEffect="non-scaling-stroke"
        />
      </svg>
      <p className="flex flex-wrap justify-between gap-2 text-xs text-muted">
        <span>
          {formatDay(first.date)}: {formatBytes(first.bytes)}
        </span>
        <span>
          {t.growth.min} {formatBytes(min)} · {t.growth.max} {formatBytes(max)}
        </span>
        <span>
          {formatDay(last.date)}: {formatBytes(last.bytes)}
        </span>
      </p>
      <details className="text-sm">
        <summary className="inline-flex min-h-11 cursor-pointer items-center font-medium text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none">
          {t.growth.data}
        </summary>
        <table className="mt-2 w-full text-left">
          <thead>
            <tr>
              <th
                scope="col"
                className="py-1 pr-4 text-xs font-semibold text-muted"
              >
                {t.growth.dataDate}
              </th>
              <th scope="col" className="py-1 text-xs font-semibold text-muted">
                {t.growth.dataSize}
              </th>
            </tr>
          </thead>
          <tbody>
            {points.map((p) => (
              <tr key={p.date} className="border-t border-line">
                <td className="py-1 pr-4 text-fg">{formatDay(p.date)}</td>
                <td className="py-1 text-fg">{formatBytes(p.bytes)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </div>
  );
}
