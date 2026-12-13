import { Check, Copy } from "lucide-react";
import { useState, type ReactNode } from "react";
import { useNotify } from "@/core/notifications";
import { Badge, Button } from "@/core/ui";
import { agentStrings } from "./strings";

const t = agentStrings;

/** Nivel de permiso como etiqueta de texto (el significado no depende del color). */
export function ScopeBadges({ scopes }: { scopes: readonly string[] }) {
  return (
    <ul className="flex flex-wrap gap-1.5" aria-label={t.manage.permissions}>
      {(["read", "write", "delete"] as const)
        .filter((s) => scopes.includes(s))
        .map((s) => (
          <li key={s}>
            <Badge variant={s === "delete" ? "warning" : "accent"}>
              {t.scopeLabel[s]}
            </Badge>
          </li>
        ))}
    </ul>
  );
}

/** Dirección de solo lectura con botón de copiar. */
export function CopyField({ label, value }: { label: string; value: string }) {
  const notify = useNotify();
  const [copied, setCopied] = useState(false);

  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      notify(t.manage.copiedNotice);
      window.setTimeout(() => setCopied(false), 2500);
    } catch {
      notify(t.manage.copyFailed, "error");
    }
  }

  return (
    <div className="flex flex-col gap-1.5">
      <label className="text-sm font-medium text-fg" htmlFor={`url-${value}`}>
        {label}
      </label>
      <div className="flex flex-col gap-2 sm:flex-row">
        <input
          id={`url-${value}`}
          readOnly
          value={value}
          onFocus={(event) => event.currentTarget.select()}
          className="min-h-11 min-w-0 flex-1 rounded-xl border border-line-strong bg-surface-sunken px-3 font-mono text-sm text-fg"
        />
        <Button variant="secondary" onClick={() => void copy()}>
          {copied ? (
            <Check aria-hidden="true" size={16} />
          ) : (
            <Copy aria-hidden="true" size={16} />
          )}
          {copied ? t.manage.copied : t.manage.copy}
        </Button>
      </div>
    </div>
  );
}

/** Una fila rotulada de una lista de datos. */
export function Fact({
  label,
  children,
}: {
  label: string;
  children: ReactNode;
}) {
  return (
    <div className="flex flex-col gap-0.5">
      <dt className="text-xs font-medium text-muted">{label}</dt>
      <dd className="text-sm text-fg">{children}</dd>
    </div>
  );
}

const dateTime = new Intl.DateTimeFormat("es-CR", {
  dateStyle: "medium",
  timeStyle: "short",
});
const dateOnly = new Intl.DateTimeFormat("es-CR", { dateStyle: "medium" });

export const formatDateTime = (value: string) =>
  dateTime.format(new Date(value));
export const formatDate = (value: string) => dateOnly.format(new Date(value));
