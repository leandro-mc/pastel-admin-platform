/**
 * Densidad compacta de Brisa: controles de 36 px con ratón y de 44 px en pantallas táctiles. Se aplica a la pantalla y,
 * como los diálogos se montan fuera de ella, también a su contenido.
 */
export const densityClass = [
  "text-sm",
  "[&_a]:min-h-9 [&_button]:min-h-9 [&_select]:min-h-9 [&_input:not([type=checkbox])]:min-h-9",
  "pointer-coarse:[&_a]:min-h-11 pointer-coarse:[&_button]:min-h-11 pointer-coarse:[&_select]:min-h-11 pointer-coarse:[&_input:not([type=checkbox])]:min-h-11",
  "[&_a]:rounded-lg [&_button]:rounded-lg [&_select]:rounded-lg [&_input]:rounded-lg",
  "pointer-fine:[&_input]:text-sm pointer-fine:[&_select]:text-sm pointer-fine:[&_textarea]:text-sm",
].join(" ");

export const focusRing =
  "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent";

export const panelClass = "rounded-2xl border border-line bg-surface";

export const eyebrowClass =
  "text-[0.68rem] font-bold tracking-widest text-accent-strong uppercase";

/** Rótulo pequeño en mayúsculas («PROGRAMADA PARA», «HECHAS»). */
export const kickerClass =
  "text-[0.66rem] font-bold tracking-widest text-muted uppercase";

export const iconButtonClass = `inline-grid size-9 shrink-0 place-items-center rounded-lg text-fg-secondary hover:bg-accent-soft hover:text-fg pointer-coarse:size-11 ${focusRing}`;

/** Opción de un grupo excluyente (prioridad, tema, tamaño): el estado se ve por borde, fondo y marca. */
export const choiceClass = (selected: boolean) =>
  `inline-flex items-center gap-1.5 border px-3 text-sm font-semibold ${focusRing} ${
    selected
      ? "border-accent-strong bg-accent-soft text-accent-strong"
      : "border-line-strong bg-surface text-fg-secondary hover:bg-accent-soft"
  }`;

/** Fondo de tarjeta: en claro, el color pastel; en oscuro, mezclado al 28 % con la superficie. */
export const taskSurfaceClass =
  "bg-(--task-color) dark:bg-[color-mix(in_srgb,var(--task-color)_28%,var(--surface))]";
