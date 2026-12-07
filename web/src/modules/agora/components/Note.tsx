import { Info } from "lucide-react";
import type { ReactNode } from "react";

/**
 * Aviso informativo discreto (sin relleno de color): fondo neutro, un icono y texto. Para lo que solo orienta; los errores
 * y las advertencias de verdad siguen usando `Alert`.
 */
export function Note({ children }: { children: ReactNode }) {
  return (
    <p className="flex items-start gap-2 rounded-lg border border-line bg-surface-sunken px-3 py-2 text-sm leading-snug text-fg-secondary">
      <Info
        aria-hidden="true"
        size={16}
        className="mt-0.5 shrink-0 text-muted"
      />
      <span>{children}</span>
    </p>
  );
}
