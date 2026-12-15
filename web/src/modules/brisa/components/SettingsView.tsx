import { Globe, Info, Type, type LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import { usePreferences, type TextSize, type Theme } from "@/core/preferences";
import { routes } from "@/core/routes";
import { labelClass, secondaryButton } from "@/core/ui/styles";
import { formatLong } from "../domain/calendar";
import { useBrisa } from "../state/BrisaContext";
import { strings } from "../strings";
import { choiceClass, panelClass } from "./styles";

const textSizes: TextSize[] = ["small", "normal", "large", "xlarge"];
const themes: { value: Theme; label: string }[] = [
  { value: "light", label: strings.settings.themeLight },
  { value: "dark", label: strings.settings.themeDark },
];

/** Opción de un grupo excluyente, con estado visible (texto y marca), no solo color. */
function Choice({
  selected,
  onSelect,
  children,
}: {
  selected: boolean;
  onSelect: () => void;
  children: string;
}) {
  return (
    <button
      type="button"
      aria-pressed={selected}
      onClick={onSelect}
      className={choiceClass(selected)}
    >
      {selected ? "✓ " : ""}
      {children}
    </button>
  );
}

function Card({
  icon: Icon,
  title,
  description,
  children,
}: {
  icon: LucideIcon;
  title: string;
  description: string;
  children?: ReactNode;
}) {
  return (
    <section className={`flex flex-col gap-3 p-4 ${panelClass}`}>
      <div>
        <h2 className="flex items-center gap-2 text-sm font-bold text-fg">
          <Icon aria-hidden="true" className="size-4 text-accent-strong" />
          {title}
        </h2>
        <p className="mt-1 text-xs text-muted">{description}</p>
      </div>
      {children}
    </section>
  );
}

/** Configuración: la zona horaria vigente (la de «Mi cuenta», solo lectura), tema y tamaño de texto de la plataforma. */
export function SettingsView() {
  const { zone, today } = useBrisa();
  const { theme, setTheme, textSize, setTextSize } = usePreferences();

  return (
    <div className="grid items-start gap-3 lg:grid-cols-2">
      <Card
        icon={Globe}
        title={strings.settings.timeZoneTitle}
        description={strings.settings.timeZoneDescription}
      >
        <div>
          <p className={labelClass}>{strings.settings.timeZoneLabel}</p>
          <p className="mt-0.5 text-sm text-fg">{zone.replaceAll("_", " ")}</p>
          <p className="mt-1 text-xs text-muted">
            {strings.settings.timeZoneNow(formatLong(today))}
          </p>
        </div>
        <div>
          <Link to={routes.account} className={secondaryButton}>
            {strings.settings.timeZoneChange}
          </Link>
        </div>
      </Card>

      <div className="flex flex-col gap-3">
        <Card
          icon={Type}
          title={strings.settings.appearanceTitle}
          description={strings.settings.appearanceDescription}
        >
          <fieldset>
            <legend className={`mb-1.5 ${labelClass}`}>
              {strings.settings.textSizeTitle}
            </legend>
            <div className="flex flex-wrap gap-2">
              {textSizes.map((size) => (
                <Choice
                  key={size}
                  selected={textSize === size}
                  onSelect={() => setTextSize(size)}
                >
                  {strings.settings.textSizes[size]}
                </Choice>
              ))}
            </div>
          </fieldset>
          <fieldset>
            <legend className={`mb-1.5 ${labelClass}`}>
              {strings.settings.themeTitle}
            </legend>
            <div className="flex flex-wrap gap-2">
              {themes.map((option) => (
                <Choice
                  key={option.value}
                  selected={theme === option.value}
                  onSelect={() => setTheme(option.value)}
                >
                  {option.label}
                </Choice>
              ))}
            </div>
          </fieldset>
        </Card>
        <Card
          icon={Info}
          title={strings.settings.aboutTitle}
          description={strings.settings.about}
        />
      </div>
    </div>
  );
}
