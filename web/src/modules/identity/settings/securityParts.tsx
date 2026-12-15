import { useEffect, useState, type ReactNode } from "react";
import { NavLink } from "react-router";
import { Badge, type BadgeVariant } from "@/core/ui";
import { focusClass } from "@/core/ui/styles";
import type { Severity } from "../api/securitySchemas";
import { settingsPaths } from "../paths";
import { QueryState } from "./QueryState";
import { securityStrings } from "./securityStrings";
import { panel } from "./styles";

const t = securityStrings;

const severityVariant: Record<Severity, BadgeVariant> = {
  critical: "danger",
  high: "warning",
  medium: "info",
  low: "neutral",
};

/** Gravedad con texto (el significado no depende solo del color). */
export function SeverityBadge({ severity }: { severity: Severity }) {
  return (
    <Badge variant={severityVariant[severity]}>{t.severity[severity]}</Badge>
  );
}

const tabs = [
  { to: settingsPaths.security, label: t.nav.posture, end: true },
  { to: settingsPaths.securitySessions, label: t.nav.sessions, end: false },
  { to: settingsPaths.securityAccounts, label: t.nav.accounts, end: false },
  { to: settingsPaths.securityAgents, label: t.nav.agents, end: false },
];

/** Subnavegación de Seguridad: rutas reales (se pueden enlazar y recargar), con la actual marcada para lectores de pantalla. */
export function SecurityTabs() {
  return (
    <nav aria-label={t.security.tabsLabel}>
      <ul className="flex flex-wrap gap-2">
        {tabs.map((tab) => (
          <li key={tab.to}>
            <NavLink
              to={tab.to}
              end={tab.end}
              className={({ isActive }) =>
                `inline-flex min-h-11 items-center rounded-xl border px-4 text-sm ${focusClass} ${
                  isActive
                    ? "border-transparent bg-accent-soft font-semibold text-accent-strong"
                    : "border-line bg-surface font-medium text-fg-secondary hover:bg-accent-soft"
                }`
              }
            >
              {tab.label}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  );
}

/** Encabezado y tarjeta contenedora común de las pantallas de Seguridad. */
export function SecurityShell({
  title,
  description,
  children,
}: {
  title: string;
  description: string;
  children: ReactNode;
}) {
  return (
    <div
      data-module="identity"
      className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-4 py-6 sm:px-6 sm:py-8"
    >
      <header>
        <h1 className="text-2xl font-semibold tracking-tight text-fg sm:text-3xl">
          {title}
        </h1>
        <p className="mt-1 max-w-3xl text-sm leading-relaxed text-muted sm:text-base">
          {description}
        </p>
      </header>
      <SecurityTabs />
      {children}
    </div>
  );
}

/** Carga y error dentro de una tarjeta; con datos, muestra el contenido tal cual (cada pantalla arma su propio diseño). */
export function PanelQuery({
  isPending,
  error,
  onRetry,
  children,
}: {
  isPending: boolean;
  error: unknown;
  onRetry: () => void;
  children: ReactNode;
}) {
  if (isPending || error) {
    return (
      <div className={panel}>
        <QueryState isPending={isPending} error={error} onRetry={onRetry}>
          {null}
        </QueryState>
      </div>
    );
  }
  return <>{children}</>;
}

/** Campo de búsqueda que escribe en la URL tras una pausa; vuelve a sincronizarse si la URL cambia por otro medio. */
export function useDebouncedField(
  value: string,
  commit: (next: string) => void,
) {
  const [text, setText] = useState(value);
  useEffect(() => setText(value), [value]);
  useEffect(() => {
    if (text.trim() === value) return;
    const id = window.setTimeout(() => commit(text.trim()), 300);
    return () => window.clearTimeout(id);
  }, [text, value, commit]);
  return [text, setText] as const;
}
