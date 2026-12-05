import { usePreferences, type TextSize } from "@/core/preferences";
import { identityStrings } from "../strings";

const t = identityStrings.textSize;

/** Una «A» por tamaño, de menor a mayor; el nombre sale del botón y la elegida se marca con fondo y contorno. */
const sizes: { id: TextSize; label: string; glyph: string }[] = [
  { id: "small", label: t.small, glyph: "text-xs" },
  { id: "normal", label: t.normal, glyph: "text-sm" },
  { id: "large", label: t.large, glyph: "text-base" },
  { id: "xlarge", label: t.xlarge, glyph: "text-lg" },
];

/** Tamaño del texto para las pantallas de ingreso y registro, que no tienen la barra con las preferencias. */
export function TextSizeControl({ selected }: { selected: TextSize }) {
  const { setTextSize } = usePreferences();
  return (
    <div role="group" aria-label={t.label} className="auth-size-group">
      {sizes.map((size) => (
        <button
          key={size.id}
          type="button"
          className="auth-size-button"
          aria-pressed={selected === size.id}
          aria-label={size.label}
          title={size.label}
          onClick={() => setTextSize(size.id)}
        >
          <span aria-hidden="true" className={size.glyph}>
            A
          </span>
        </button>
      ))}
    </div>
  );
}
