import { useEffect } from "react";
import { Link } from "react-router";
import { routes } from "@/core/routes";
import {
  termsContact,
  termsContent,
  termsUpdated,
  type TermsSection,
} from "../terms";

const linkClass =
  "font-medium text-accent-strong underline underline-offset-2 focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

function Section({ section }: { section: TermsSection }) {
  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold text-fg">{section.title}</h2>
      {section.paragraphs?.map((text) => (
        <p key={text} className="leading-relaxed text-fg">
          {text}
        </p>
      ))}
      {section.items ? (
        <ul className="list-disc pl-5 leading-relaxed text-fg [&>li+li]:mt-2">
          {section.items.map((text) => (
            <li key={text}>{text}</li>
          ))}
        </ul>
      ) : null}
      {section.closing ? (
        <p className="leading-relaxed text-fg">{section.closing}</p>
      ) : null}
    </section>
  );
}

/**
 * `/terminos`: términos de uso y tratamiento de datos, pública y sin el marco del shell (`bare`). Se abre desde la
 * casilla del registro y desde el pie del ingreso.
 */
export function Component() {
  useEffect(() => {
    const previous = document.title;
    document.title = `${termsContent.title} · Pastel`;
    return () => {
      document.title = previous;
    };
  }, []);

  return (
    <main className="flex min-h-screen justify-center px-4 py-8 sm:px-6 sm:py-12">
      <article className="flex w-full max-w-3xl flex-col gap-8 rounded-2xl border border-line bg-surface p-6 shadow-sm sm:p-10">
        <header className="flex flex-col gap-3">
          <Link to={routes.login} className={`${linkClass} text-sm`}>
            Volver al ingreso
          </Link>
          <h1 className="text-3xl font-semibold tracking-tight text-fg">
            {termsContent.title}
          </h1>
          <p className="text-sm text-muted">
            Última actualización: {termsUpdated}
          </p>
          <p className="leading-relaxed text-fg">{termsContent.intro}</p>
        </header>
        {termsContent.sections.map((section) => (
          <Section key={section.title} section={section} />
        ))}
        <section className="flex flex-col gap-3">
          <h2 className="text-lg font-semibold text-fg">
            {termsContent.contact.title}
          </h2>
          <p className="leading-relaxed text-fg">
            {termsContent.contact.before}
            <a href={`mailto:${termsContact}`} className={linkClass}>
              {termsContact}
            </a>
            .
          </p>
        </section>
      </article>
    </main>
  );
}
