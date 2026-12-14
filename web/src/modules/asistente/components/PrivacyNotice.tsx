import { ShieldCheck } from "lucide-react";
import { strings } from "../strings";

/** Qué viaja al proveedor, quién paga y qué pasa con la clave: se dice antes de guardar (`docs/modules/ASISTENTE.md`). */
export function PrivacyNotice() {
  const t = strings.privacy;
  return (
    <aside className="flex gap-3 rounded-xl border border-line bg-surface-sunken p-4 text-sm">
      <ShieldCheck
        aria-hidden="true"
        className="mt-0.5 size-5 shrink-0 text-accent-strong"
      />
      <div className="space-y-1">
        <h2 className="font-semibold text-fg">{t.title}</h2>
        <p className="text-fg-secondary">{t.body}</p>
        <p className="text-fg-secondary">{t.key}</p>
      </div>
    </aside>
  );
}
