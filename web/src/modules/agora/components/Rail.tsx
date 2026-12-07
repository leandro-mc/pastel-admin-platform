import { ArrowRight } from "lucide-react";
import { Link } from "react-router";
import { useHome } from "../api/queries";
import { formatDateOnly } from "../lib/format";
import { useCalmMode } from "../lib/preferences";
import { agoraPaths, exploreUrl } from "../paths";
import { strings } from "../strings";
import { CalmToggle } from "./Feedback";
import { cardClass, focusRing, quietLinkClass } from "./styles";

const t = strings.rail;
const title = "text-sm font-bold text-fg";

/** Columna lateral de lectura: modo calma, actualidad enlazada (se oculta en modo calma), temas y estándares. */
export function Rail() {
  const home = useHome();
  const [calm] = useCalmMode();
  const news = home.data?.news.slice(0, 4) ?? [];
  const categories = home.data?.categories ?? [];

  return (
    <aside aria-label={t.label} className="flex flex-col gap-3">
      <CalmToggle />
      {!calm && news.length > 0 ? (
        <section className={`${cardClass} flex flex-col gap-1`}>
          <h2 className={title}>{t.news}</h2>
          <ul className="flex flex-col divide-y divide-line">
            {news.map((item) => (
              <li key={item.id} className="flex flex-col gap-0.5 py-2.5">
                <a
                  href={item.url}
                  target="_blank"
                  rel="noopener noreferrer nofollow"
                  className={`rounded-md text-sm font-bold text-fg underline-offset-4 hover:underline ${focusRing}`}
                >
                  {item.headline}
                </a>
                <p className="text-sm leading-snug text-fg-secondary">
                  {item.contextNote}
                </p>
                <p className="text-xs text-muted">
                  {item.outlet} · {formatDateOnly(item.publishedOn)}
                </p>
              </li>
            ))}
          </ul>
          <Link to={agoraPaths.news} className={`${quietLinkClass} text-sm`}>
            {t.allNews}
            <ArrowRight aria-hidden="true" size={15} />
          </Link>
        </section>
      ) : null}
      {categories.length > 0 ? (
        <section className={`${cardClass} flex flex-col gap-2.5`}>
          <h2 className={title}>{t.topics}</h2>
          <ul className="flex flex-wrap gap-1.5">
            {categories.map((category) => (
              <li key={category.slug}>
                <Link
                  to={exploreUrl({ categoria: category.slug })}
                  className={`inline-flex min-h-8 items-center rounded-full border border-line bg-surface-sunken px-3 text-sm font-medium text-accent-strong hover:bg-accent-soft pointer-coarse:min-h-11 ${focusRing}`}
                >
                  {category.name}
                </Link>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
      <section className={`${cardClass} flex flex-col gap-1`}>
        <h2 className={title}>{t.standardsTitle}</h2>
        <p className="text-sm text-muted">{t.standardsText}</p>
        <Link to={agoraPaths.standards} className={`${quietLinkClass} text-sm`}>
          {t.standardsLink}
          <ArrowRight aria-hidden="true" size={15} />
        </Link>
      </section>
    </aside>
  );
}
