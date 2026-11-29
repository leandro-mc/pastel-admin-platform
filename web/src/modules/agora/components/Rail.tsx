import { Link } from "react-router";
import { useHome } from "../api/queries";
import { formatDateOnly } from "../lib/format";
import { useCalmMode } from "../lib/preferences";
import { agoraPaths, exploreUrl } from "../paths";
import { strings } from "../strings";
import { CalmToggle } from "./Feedback";
import { cardClass, linkClass } from "./styles";

const t = strings.rail;
const title = "text-base font-bold text-fg";

/** Columna lateral de lectura: actualidad enlazada (se oculta en modo calma), temas y estándares. */
export function Rail() {
  const home = useHome();
  const [calm] = useCalmMode();
  const news = home.data?.news.slice(0, 4) ?? [];
  const categories = home.data?.categories ?? [];

  return (
    <aside aria-label={t.label} className="flex flex-col gap-3">
      <CalmToggle />
      {!calm && news.length > 0 ? (
        <section className={`${cardClass} flex flex-col gap-2.5`}>
          <h2 className={title}>{t.news}</h2>
          {news.map((item) => (
            <div key={item.id}>
              <a
                href={item.url}
                target="_blank"
                rel="noopener noreferrer nofollow"
                className="text-sm font-bold text-fg underline-offset-4 hover:underline"
              >
                {item.headline}
              </a>
              <p className="text-sm text-muted">{item.contextNote}</p>
              <p className="text-xs text-muted">
                {item.outlet} · {formatDateOnly(item.publishedOn)}
              </p>
            </div>
          ))}
          <Link to={agoraPaths.news} className={`${linkClass} text-sm`}>
            {t.allNews}
          </Link>
        </section>
      ) : null}
      {categories.length > 0 ? (
        <section className={`${cardClass} flex flex-col gap-2.5`}>
          <h2 className={title}>{t.topics}</h2>
          <ul className="flex flex-wrap gap-2">
            {categories.map((category) => (
              <li key={category.slug}>
                <Link
                  to={exploreUrl({ categoria: category.slug })}
                  className="inline-flex min-h-11 items-center rounded-full border border-line bg-surface px-3.5 text-sm font-semibold text-accent-strong hover:bg-accent-soft focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
                >
                  {category.name}
                </Link>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
      <section className={`${cardClass} flex flex-col gap-1.5`}>
        <h2 className={title}>{t.standardsTitle}</h2>
        <p className="text-sm text-muted">{t.standardsText}</p>
        <Link to={agoraPaths.standards} className={`${linkClass} text-sm`}>
          {t.standardsLink}
        </Link>
      </section>
    </aside>
  );
}
