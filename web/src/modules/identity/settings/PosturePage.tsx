import { CircleCheck, Info } from "lucide-react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { Alert, Button } from "@/core/ui";
import { usePosture } from "../api/securityApi";
import type { PostureCheck, Severity } from "../api/securitySchemas";
import { postureLink } from "./postureLinks";
import { PanelQuery, SecurityShell, SeverityBadge } from "./securityParts";
import { securityStrings } from "./securityStrings";
import { formatDateTime } from "./format";
import { panel } from "./styles";

const t = securityStrings.security;
const order: Record<Severity, number> = {
  critical: 0,
  high: 1,
  medium: 2,
  low: 3,
};

/** Críticas primero; entre iguales se conserva el orden del servidor. */
function bySeverity(checks: PostureCheck[]): PostureCheck[] {
  return checks
    .map((check, index) => ({ check, index }))
    .sort(
      (a, b) =>
        order[a.check.severity] - order[b.check.severity] || a.index - b.index,
    )
    .map((entry) => entry.check);
}

function Attention({ check }: { check: PostureCheck }) {
  const { hasPermission } = useAuth();
  const link = postureLink(check.link, hasPermission);
  return (
    <li className="flex flex-col gap-2 p-4 sm:p-5">
      <div className="flex flex-wrap items-center gap-2">
        <SeverityBadge severity={check.severity} />
        <span className="text-xs text-muted">{check.area}</span>
      </div>
      <h3 className="text-base font-semibold text-fg">{check.title}</h3>
      <p className="text-sm leading-relaxed text-fg-secondary">
        {check.detail}
      </p>
      {check.action ? (
        <p className="text-sm leading-relaxed text-fg">
          <span className="font-semibold">{t.posture.action}: </span>
          {check.action}
        </p>
      ) : null}
      {link ? (
        <Link
          to={link.to}
          className="inline-flex min-h-11 w-fit items-center text-sm font-medium text-accent-strong underline-offset-4 hover:underline focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
        >
          {link.label}
        </Link>
      ) : null}
    </li>
  );
}

function Compact({
  check,
  icon,
}: {
  check: PostureCheck;
  icon: "ok" | "info";
}) {
  const Icon = icon === "ok" ? CircleCheck : Info;
  return (
    <li className="flex gap-3 p-4">
      <Icon
        aria-hidden="true"
        className={`mt-0.5 size-5 shrink-0 ${icon === "ok" ? "text-success" : "text-info"}`}
      />
      <div className="min-w-0">
        <h3 className="text-sm font-semibold text-fg">{check.title}</h3>
        <p className="text-sm leading-relaxed text-muted">{check.detail}</p>
        {check.action ? (
          <p className="mt-1 text-sm leading-relaxed text-fg-secondary">
            {check.action}
          </p>
        ) : null}
      </div>
    </li>
  );
}

/** `/configuracion/seguridad`: verificaciones calculadas en el servidor con los datos reales; nunca muestra valores de configuración. */
export function Component() {
  const posture = usePosture();
  const checks = posture.data?.checks ?? [];
  const attention = bySeverity(checks.filter((c) => c.outcome === "attention"));
  const info = checks.filter((c) => c.outcome === "info");
  const passed = checks.filter((c) => c.outcome === "ok");

  return (
    <SecurityShell title={t.title} description={t.description}>
      <PanelQuery
        isPending={posture.isPending}
        error={posture.error}
        onRetry={() => void posture.refetch()}
      >
        {posture.data ? (
          <>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <p role="status" className="text-sm text-muted">
                {securityStrings.common.updatedAt(
                  formatDateTime(posture.data.generatedAt),
                )}
              </p>
              <Button
                variant="secondary"
                onClick={() => void posture.refetch()}
                loading={posture.isFetching}
                loadingLabel={securityStrings.common.refresh}
              >
                {securityStrings.common.refresh}
              </Button>
            </div>

            <section
              aria-labelledby="posture-attention"
              className={`${panel} overflow-hidden`}
            >
              <header className="border-b border-line px-4 py-4 sm:px-5">
                <h2
                  id="posture-attention"
                  className="text-lg font-semibold text-fg"
                >
                  {t.posture.attention}
                </h2>
                {attention.length > 0 ? (
                  <p className="mt-1 text-sm text-muted">
                    {t.posture.summary(
                      attention.filter((c) => c.severity === "critical").length,
                      attention.filter((c) => c.severity === "high").length,
                      attention.filter((c) => c.severity === "medium").length,
                      attention.filter((c) => c.severity === "low").length,
                    )}
                  </p>
                ) : null}
              </header>
              {attention.length === 0 ? (
                <div className="p-4 sm:p-5">
                  <Alert variant="success" message={t.posture.none} />
                </div>
              ) : (
                <ul className="divide-y divide-line">
                  {attention.map((check) => (
                    <Attention key={check.id} check={check} />
                  ))}
                </ul>
              )}
            </section>

            {info.length > 0 ? (
              <section
                aria-labelledby="posture-info"
                className={`${panel} overflow-hidden`}
              >
                <h2
                  id="posture-info"
                  className="border-b border-line px-4 py-4 text-lg font-semibold text-fg sm:px-5"
                >
                  {t.posture.info}
                </h2>
                <ul className="divide-y divide-line">
                  {info.map((check) => (
                    <Compact key={check.id} check={check} icon="info" />
                  ))}
                </ul>
              </section>
            ) : null}

            {passed.length > 0 ? (
              <details className={`${panel} overflow-hidden`}>
                <summary className="min-h-11 cursor-pointer px-4 py-3 text-base font-semibold text-fg focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none sm:px-5">
                  {t.posture.passedCount(passed.length)}
                </summary>
                <ul className="divide-y divide-line border-t border-line">
                  {passed.map((check) => (
                    <Compact key={check.id} check={check} icon="ok" />
                  ))}
                </ul>
              </details>
            ) : null}
          </>
        ) : null}
      </PanelQuery>
    </SecurityShell>
  );
}
