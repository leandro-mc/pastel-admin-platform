import { useState } from "react";
import {
  clipText,
  compactText,
  entriesOf,
  formatScalar,
  isRecord,
  isScalar,
  isScalarList,
  parseResult,
  titleKeyOf,
} from "../state/resultView";
import { strings } from "../strings";

const PAGE = 5;
const MAX_DEPTH = 3;

function Scalar({ value }: { value: unknown }) {
  const { text, muted } = formatScalar(value);
  return (
    <span
      className={`break-words whitespace-pre-wrap ${muted ? "text-muted" : "text-fg"}`}
    >
      {text}
    </span>
  );
}

function Fields({
  record,
  skip,
  depth,
}: {
  record: Record<string, unknown>;
  skip?: string;
  depth: number;
}) {
  const entries = entriesOf(record).filter((e) => e.key !== skip);
  if (entries.length === 0) return null;
  return (
    <dl className="grid grid-cols-[minmax(0,7.5rem)_minmax(0,1fr)] gap-x-3 gap-y-1.5 text-sm">
      {entries.map((entry) => {
        const { value } = entry;
        const inline =
          isScalar(value) || (Array.isArray(value) && isScalarList(value));
        return inline ? (
          <div key={entry.key} className="contents">
            <dt className="break-words text-muted">{entry.label}</dt>
            <dd>
              {Array.isArray(value) ? (
                <Scalar
                  value={value.map((v) => formatScalar(v).text).join(", ")}
                />
              ) : (
                <Scalar value={value} />
              )}
            </dd>
          </div>
        ) : (
          <div key={entry.key} className="col-span-2">
            <dt className="break-words text-muted">{entry.label}</dt>
            <dd className="mt-1 border-l-2 border-line pl-3">
              <Node value={value} depth={depth + 1} />
            </dd>
          </div>
        );
      })}
    </dl>
  );
}

function RecordCard({
  record,
  position,
  depth,
}: {
  record: Record<string, unknown>;
  position: number;
  depth: number;
}) {
  const titleKey = titleKeyOf(record);
  const title = titleKey ? String(record[titleKey]) : null;
  return (
    <li className="flex flex-col gap-1.5 rounded-lg border border-line bg-surface p-2.5">
      <p
        className={`text-sm break-words ${title ? "font-medium text-fg" : "text-muted"}`}
      >
        {title ?? strings.tool.item(position)}
      </p>
      <Fields record={record} skip={titleKey ?? undefined} depth={depth} />
    </li>
  );
}

function RecordList({ items, depth }: { items: unknown[]; depth: number }) {
  const [shown, setShown] = useState(PAGE);
  const rest = items.length - shown;
  return (
    <div className="flex flex-col gap-2">
      <ul className="flex flex-col gap-2">
        {items.slice(0, shown).map((item, index) =>
          isRecord(item) ? (
            <RecordCard
              key={index}
              record={item}
              position={index + 1}
              depth={depth}
            />
          ) : (
            <li key={index} className="text-sm">
              <Scalar value={item} />
            </li>
          ),
        )}
      </ul>
      {rest > 0 ? (
        <button
          type="button"
          onClick={() => setShown((count) => count + 2 * PAGE)}
          className="inline-flex min-h-11 items-center self-start rounded-lg px-2 text-sm font-medium text-accent-strong focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
        >
          {strings.tool.showMore(rest)}
        </button>
      ) : null}
    </div>
  );
}

function Node({ value, depth }: { value: unknown; depth: number }) {
  if (isScalar(value))
    return (
      <p className="text-sm">
        <Scalar value={value} />
      </p>
    );
  if (depth >= MAX_DEPTH)
    return <p className="text-sm break-words text-fg">{compactText(value)}</p>;
  if (Array.isArray(value)) {
    if (value.length === 0)
      return <p className="text-sm text-muted">{strings.tool.emptyList}</p>;
    if (isScalarList(value))
      return (
        <p className="text-sm">
          <Scalar value={value.map((v) => formatScalar(v).text).join(", ")} />
        </p>
      );
    return <RecordList items={value} depth={depth} />;
  }
  if (isRecord(value)) return <Fields record={value} depth={depth} />;
  return null;
}

/**
 * El resultado guardado de una llamada, ordenado para leerlo: campos «nombre → valor» con etiquetas en español, listas de objetos
 * como tarjetas que se piden de a pocas, fechas locales y Sí/No. Lo que no es JSON válido (texto libre o recortado) se muestra como texto.
 */
export function DataView({
  result,
  truncated,
}: {
  result: string;
  truncated: boolean;
}) {
  const parsed = parseResult(result, truncated);
  return (
    <div className="flex flex-col gap-2">
      {parsed.kind === "json" ? (
        <Node value={parsed.value} depth={0} />
      ) : parsed.text ? (
        <p className="text-sm break-words whitespace-pre-wrap text-fg">
          {clipText(parsed.text)}
        </p>
      ) : (
        <p className="text-sm text-muted">{strings.tool.noArguments}</p>
      )}
      {truncated ? (
        <p className="text-xs text-muted">{strings.tool.truncated}</p>
      ) : null}
    </div>
  );
}
