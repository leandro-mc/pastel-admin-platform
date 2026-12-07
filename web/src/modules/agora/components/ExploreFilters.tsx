import { Check } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import type { Taxonomy } from "../api/schemas";
import { exploreUrl, type ExploreFilters as Filters } from "../paths";
import { strings } from "../strings";
import { cardClass } from "./styles";

const focus =
  "focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section aria-label={title} className="flex flex-col gap-1">
      <h2 className="text-sm font-bold text-fg">{title}</h2>
      {children}
    </section>
  );
}

/** Fila de un tema o serie: pulsarla la aplica; pulsar la elegida la quita. */
function Row({
  to,
  active,
  name,
  count,
}: {
  to: string;
  active: boolean;
  name: string;
  count: number;
}) {
  return (
    <li>
      <Link
        to={to}
        aria-current={active ? "true" : undefined}
        className={`flex min-h-9 items-center gap-2 rounded-lg px-2 text-sm pointer-coarse:min-h-11 ${focus} ${
          active
            ? "bg-accent-soft font-bold text-accent-strong"
            : "text-fg-secondary hover:bg-accent-soft"
        }`}
      >
        {active ? (
          <Check aria-hidden="true" size={15} className="shrink-0" />
        ) : null}
        <span className="min-w-0 flex-1">{name}</span>
        <span className="text-xs text-muted">{count}</span>
      </Link>
    </li>
  );
}

/** Filtros discretos de Explorar: temas, series y etiquetas. Viven en la dirección. */
export function ExploreFilters({
  taxonomy,
  filters,
}: {
  taxonomy: Taxonomy;
  filters: Filters;
}) {
  const next = (patch: Filters) =>
    exploreUrl({ ...filters, ...patch, pagina: 1 });
  return (
    <div className={`${cardClass} flex flex-col gap-4`}>
      <Group title={strings.explore.topics}>
        <ul>
          {taxonomy.categories.map((c) => {
            const active = filters.categoria === c.slug;
            return (
              <Row
                key={c.slug}
                to={next({ categoria: active ? undefined : c.slug })}
                active={active}
                name={c.name}
                count={c.articleCount}
              />
            );
          })}
        </ul>
      </Group>
      {taxonomy.series.length > 0 ? (
        <Group title={strings.explore.series}>
          <ul>
            {taxonomy.series.map((s) => {
              const active = filters.serie === s.slug;
              return (
                <Row
                  key={s.slug}
                  to={next({ serie: active ? undefined : s.slug })}
                  active={active}
                  name={s.name}
                  count={s.articleCount}
                />
              );
            })}
          </ul>
        </Group>
      ) : null}
      {taxonomy.tags.length > 0 ? (
        <Group title={strings.explore.tags}>
          <ul className="flex flex-wrap gap-1.5">
            {taxonomy.tags.map((tag) => {
              const active = filters.etiqueta === tag.slug;
              return (
                <li key={tag.slug}>
                  <Link
                    to={next({ etiqueta: active ? undefined : tag.slug })}
                    aria-current={active ? "true" : undefined}
                    className={`inline-flex min-h-8 items-center rounded-full border px-2.5 text-xs font-semibold pointer-coarse:min-h-11 ${focus} ${
                      active
                        ? "border-accent-strong bg-accent-soft text-accent-strong"
                        : "border-line text-muted hover:bg-accent-soft"
                    }`}
                  >
                    {tag.name}
                  </Link>
                </li>
              );
            })}
          </ul>
        </Group>
      ) : null}
    </div>
  );
}
