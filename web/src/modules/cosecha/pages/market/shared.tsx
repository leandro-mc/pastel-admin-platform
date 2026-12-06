import {
  AlertTriangle,
  CheckCircle2,
  Circle,
  Info,
  XCircle,
  type LucideIcon,
} from "lucide-react";
import { useEffect, useRef, type ReactNode } from "react";
import { NavLink, useLocation, useSearchParams } from "react-router";
import { useAuth } from "@/core/auth";
import { Badge, Dialog, type BadgeVariant } from "@/core/ui";
import { PageHeader } from "../../components/PageHeader";
import { cosechaPaths, cosechaPermissions } from "../../paths";
import { strings } from "../../strings";
import { densityClass, pageClass } from "../../styles";

const t = strings.market;

export const link =
  "font-medium text-accent-strong underline-offset-2 hover:underline";
export const card =
  "flex flex-col gap-2 rounded-xl border border-line bg-surface px-3 py-2";
/** Campo nativo para celdas y filas compactas (los del kit no admiten etiqueta oculta). */
export const cellInput =
  "w-full rounded-lg border border-line-strong bg-surface px-2 text-base text-fg pointer-fine:text-sm focus-visible:outline-2 focus-visible:outline-accent";

export function useCanManageMarket(): boolean {
  return useAuth().hasPermission(cosechaPermissions.marketManage);
}

export const toOptions = (labels: Record<string, string>) =>
  Object.entries(labels).map(([value, label]) => ({ value, label }));
/** Texto escrito → dato para el servidor: vacío significa «sin dato». */
export const orUndefined = (value: string) =>
  value.trim() === "" ? undefined : value.trim();

/** Pestaña o vista elegida, guardada en la dirección para poder enlazarla y recargar. */
export function useUrlChoice<T extends string>(
  name: string,
  values: readonly T[],
  fallback: T,
): [T, (next: T) => void] {
  const [params, setParams] = useSearchParams();
  const current =
    values.find((value) => value === params.get(name)) ?? fallback;
  const set = (next: T) =>
    setParams(
      (previous) => {
        const copy = new URLSearchParams(previous);
        if (next === fallback) copy.delete(name);
        else copy.set(name, next);
        return copy;
      },
      { replace: true },
    );
  return [current, set];
}

const sections = [
  { to: cosechaPaths.market, label: t.tabs.board },
  { to: cosechaPaths.leads, label: t.tabs.leads },
  { to: cosechaPaths.outreach, label: t.tabs.outreach },
  { to: cosechaPaths.samples, label: t.tabs.samples },
  { to: cosechaPaths.quotes, label: t.tabs.quotes },
  { to: cosechaPaths.fairs, label: t.tabs.fairs },
  { to: cosechaPaths.prices, label: t.tabs.prices },
  { to: cosechaPaths.kit, label: t.tabs.kit },
  { to: cosechaPaths.route, label: t.tabs.route },
] as const;

function Sections() {
  const ref = useRef<HTMLElement>(null);
  const { pathname } = useLocation();

  useEffect(() => {
    const nav = ref.current;
    const current = nav?.querySelector<HTMLElement>("[aria-current=page]");
    if (nav && current)
      nav.scrollLeft =
        current.offsetLeft -
        nav.offsetLeft -
        (nav.clientWidth - current.clientWidth) / 2;
  }, [pathname]);

  return (
    <nav
      ref={ref}
      aria-label={t.title}
      className="flex shrink-0 gap-1 overflow-x-auto border-b border-line pb-1.5 print:hidden"
    >
      {sections.map((section) => (
        <NavLink
          key={section.to}
          to={section.to}
          replace
          end={section.to === cosechaPaths.market}
          className={({ isActive }) =>
            `inline-flex shrink-0 items-center px-3 text-sm font-medium focus-visible:outline-2 focus-visible:outline-accent ${
              isActive
                ? "bg-accent-soft font-semibold text-accent-strong"
                : "text-fg-secondary hover:bg-accent-soft hover:text-fg"
            }`
          }
        >
          {section.label}
        </NavLink>
      ))}
    </nav>
  );
}

type ShellProps = {
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
};

/** Marco de las pantallas de Mercado: cabecera, secciones y contenido. */
export function MarketShell({
  title,
  description,
  actions,
  children,
}: ShellProps) {
  return (
    <section data-module="cosecha" className={pageClass}>
      <PageHeader title={title} description={description} actions={actions} />
      <Sections />
      {children}
    </section>
  );
}

/** Marco de una ficha (prospecto o cotización): enlace para volver en lugar de las secciones. */
export function RecordShell({
  title,
  description,
  actions,
  children,
}: ShellProps) {
  return (
    <section data-module="cosecha" className={pageClass}>
      <PageHeader title={title} description={description} actions={actions} />
      {children}
    </section>
  );
}

/** Diálogo del módulo, con la densidad compacta (se monta fuera de la pantalla). */
export function FormDialog({
  title,
  description,
  onClose,
  wide = false,
  children,
}: {
  title: string;
  description?: string;
  onClose: () => void;
  wide?: boolean;
  children: ReactNode;
}) {
  return (
    <Dialog
      title={title}
      description={description}
      onClose={onClose}
      maxWidthClassName={wide ? "max-w-2xl" : "max-w-lg"}
      className={`${densityClass} gap-3! p-4! sm:p-5!`}
    >
      <div data-module="cosecha" className="flex flex-col gap-3 bg-transparent">
        {children}
      </div>
    </Dialog>
  );
}

const stageVariants: Record<string, BadgeVariant> = {
  New: "neutral",
  Researched: "neutral",
  Contacted: "accent",
  Replied: "info",
  Sample: "info",
  Quoted: "accent",
  Negotiation: "warning",
  Client: "success",
  Lost: "danger",
  DoNotContact: "danger",
};
const variantIcons: Record<BadgeVariant, LucideIcon> = {
  neutral: Circle,
  accent: Info,
  info: Info,
  success: CheckCircle2,
  warning: AlertTriangle,
  danger: XCircle,
};

/** Estado con icono, texto y color. */
export function Tag({
  variant,
  children,
}: {
  variant: BadgeVariant;
  children: ReactNode;
}) {
  const Icon = variantIcons[variant];
  return (
    <Badge variant={variant}>
      <Icon aria-hidden="true" className="size-3.5 shrink-0" />
      {children}
    </Badge>
  );
}

export function StageBadge({ stage }: { stage: string }) {
  return (
    <Tag variant={stageVariants[stage] ?? "neutral"}>
      {t.stages[stage] ?? stage}
    </Tag>
  );
}

export function Score({ value }: { value: number }) {
  return (
    <span className="inline-flex items-center gap-2">
      <span
        aria-hidden="true"
        className="h-1.5 w-12 overflow-hidden rounded-full bg-line"
      >
        <span
          className="block h-full rounded-full bg-accent-strong"
          style={{ width: `${Math.max(0, Math.min(100, value))}%` }}
        />
      </span>
      <span className="tabular-nums">{value}</span>
    </span>
  );
}
