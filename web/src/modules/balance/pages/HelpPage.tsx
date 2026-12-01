import { Card } from "../components/Card";
import { pageClass, titleClass } from "../components/styles";
import { usePageIdentity } from "../lib/usePageIdentity";
import { strings } from "../strings";

/** Cómo funciona Balance, en pocas palabras. */
export function Component() {
  usePageIdentity(strings.nav.help);
  return (
    <div className={pageClass}>
      <header>
        <h1 className={titleClass}>{strings.help.title}</h1>
        <p className="text-xs text-muted">{strings.help.description}</p>
      </header>
      <div className="grid items-start gap-2 sm:grid-cols-2">
        {strings.help.sections.map((section) => (
          <Card key={section.title} title={section.title}>
            <p className="leading-relaxed text-fg-secondary">{section.text}</p>
          </Card>
        ))}
      </div>
    </div>
  );
}
