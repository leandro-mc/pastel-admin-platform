import { Globe, Info, Type, type LucideIcon } from "lucide-react";
import { useMemo, useState, type ReactNode } from "react";
import { Alert, Button, SelectField } from "@/core/ui";
import { labelClass } from "@/core/ui/styles";
import { usePreferences, type TextSize, type Theme } from "@/core/preferences";
import { useUpdateSettings } from "../api/mutations";
import { formatLong } from "../domain/calendar";
import { useBrisa } from "../state/BrisaContext";
import { brisaMessage } from "../state/errors";
import { strings } from "../strings";
import { choiceClass, panelClass } from "./styles";

/** Zonas más usadas, por si el navegador no sabe listar todas (`Intl.supportedValuesOf`). */
const FALLBACK_ZONES = [
  "America/Costa_Rica",
  "America/Mexico_City",
  "America/Bogota",
  "America/Panama",
  "America/New_York",
  "America/Los_Angeles",
  "America/Argentina/Buenos_Aires",
  "Europe/Madrid",
  "UTC",
];

function listZones(current: string): string[] {
  let zones: string[];
  try {
    zones = Intl.supportedValuesOf("timeZone");
  } catch {
    zones = FALLBACK_ZONES;
  }
  const all = new Set([...zones, "UTC", current]);
  return [...all].sort((a, b) => a.localeCompare(b));
}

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

/** Configuración: zona horaria por persona (define «hoy»), tema y tamaño de texto de la plataforma. */
export function SettingsView() {
  const { zone, today } = useBrisa();
  const { theme, setTheme, textSize, setTextSize } = usePreferences();
  const update = useUpdateSettings();
  const [selected, setSelected] = useState(zone);
  const [saved, setSaved] = useState(false);
  const zones = useMemo(() => listZones(zone), [zone]);

  return (
    <div className="grid items-start gap-3 lg:grid-cols-2">
      <Card
        icon={Globe}
        title={strings.settings.timeZoneTitle}
        description={strings.settings.timeZoneDescription}
      >
        <form
          className="flex flex-col gap-3"
          onSubmit={(event) => {
            event.preventDefault();
            setSaved(false);
            update.mutate(selected, { onSuccess: () => setSaved(true) });
          }}
        >
          {update.isError ? (
            <Alert variant="error" message={brisaMessage(update.error)} />
          ) : null}
          {saved ? (
            <Alert variant="success" message={strings.settings.saved} />
          ) : null}
          <SelectField
            label={strings.settings.timeZoneLabel}
            hint={strings.settings.timeZoneNow(formatLong(today))}
            value={selected}
            onChange={(event) => {
              setSelected(event.target.value);
              setSaved(false);
            }}
            options={zones.map((id) => ({ value: id, label: id }))}
          />
          <div>
            <Button
              type="submit"
              loading={update.isPending}
              loadingLabel={strings.settings.saving}
              disabled={selected === zone}
            >
              {strings.settings.save}
            </Button>
          </div>
        </form>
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
