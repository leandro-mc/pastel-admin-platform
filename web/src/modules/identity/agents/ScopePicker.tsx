import { CheckboxField } from "@/core/ui";
import { agentStrings } from "./strings";
import type { AgentScope } from "./schemas";

const t = agentStrings;

export type ScopeOption = {
  scope: AgentScope;
  description: string;
  allowed: boolean;
  requested?: boolean;
};

/**
 * Casillas de permisos de un agente. «Leer» siempre va incluido; «Eliminar» se explica aparte y nunca viene marcado por
 * defecto (lo decide quien llama). Un nivel que la cuenta no posee no se puede marcar: el servidor lo rechazaría igual.
 */
export function ScopePicker({
  options,
  value,
  onChange,
  disabled = false,
}: {
  options: readonly ScopeOption[];
  value: readonly AgentScope[];
  onChange: (next: AgentScope[]) => void;
  disabled?: boolean;
}) {
  function toggle(scope: AgentScope, checked: boolean) {
    const next = new Set(value);
    if (checked) next.add(scope);
    else next.delete(scope);
    next.add("read");
    onChange((["read", "write", "delete"] as const).filter((s) => next.has(s)));
  }

  return (
    <fieldset className="flex flex-col gap-1" disabled={disabled}>
      <legend className="sr-only">{t.authorize.permissions}</legend>
      {options.map((option) => {
        const isRead = option.scope === "read";
        const hint = !option.allowed
          ? t.authorize.notAllowed
          : isRead
            ? t.authorize.always
            : option.scope === "delete"
              ? t.authorize.deleteWarning
              : option.requested === false
                ? t.authorize.notRequested
                : undefined;
        return (
          <div
            key={option.scope}
            className={
              option.scope === "delete"
                ? "rounded-xl border border-warning/40 bg-warning-soft/40 px-3 py-1"
                : "rounded-xl border border-line px-3 py-1"
            }
          >
            <CheckboxField
              label={t.scopeLabel[option.scope]}
              description={[option.description, hint]
                .filter(Boolean)
                .join(" · ")}
              checked={value.includes(option.scope)}
              disabled={!option.allowed || isRead}
              onChange={(event) =>
                toggle(option.scope, event.currentTarget.checked)
              }
            />
          </div>
        );
      })}
    </fieldset>
  );
}
