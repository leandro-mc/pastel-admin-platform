import { focusClass } from "@/core/ui/styles";

/**
 * Densidad de Balance (propietario, 2026-11-29): letra de 14 px y controles de 36 px con ratón, de 44 px en pantallas
 * táctiles (WCAG 2.5.5 y 2.5.8). Se aplica sobre los controles de `@/core/ui` sin modificarlos; los diálogos, que se
 * pintan fuera de la página, la reciben aparte.
 */
export const densityClass = [
  "text-sm",
  "[&_a]:min-h-9 [&_button]:min-h-9 [&_select]:min-h-9 [&_input:not([type=checkbox])]:min-h-9",
  "pointer-coarse:[&_a]:min-h-11 pointer-coarse:[&_button]:min-h-11 pointer-coarse:[&_select]:min-h-11 pointer-coarse:[&_input:not([type=checkbox])]:min-h-11",
  "[&_a]:rounded-lg [&_button]:rounded-lg [&_select]:rounded-lg [&_input]:rounded-lg",
  // Con el dedo se conserva la letra de 16 px en los campos: con menos, iOS acerca la pantalla al escribir.
  "pointer-fine:[&_input]:text-sm pointer-fine:[&_select]:text-sm",
].join(" ");

export const pageClass = `mx-auto flex w-full max-w-5xl flex-col gap-3 p-3 sm:px-5 sm:py-4 ${densityClass}`;
export const cardClass = "rounded-lg border border-line bg-surface p-3 sm:px-4";
export const chipClass =
  "inline-flex items-center gap-1 rounded-full border border-line bg-surface-sunken px-2 py-0.5 text-xs font-semibold text-fg";
export const openChipClass =
  "inline-flex items-center gap-1 rounded-full bg-accent-soft px-2 py-0.5 text-xs font-semibold text-accent-strong";
export const closedChipClass =
  "inline-flex items-center gap-1 rounded-full bg-warning-soft px-2 py-0.5 text-xs font-semibold text-warning";
export const titleClass = "text-xl font-bold tracking-tight text-fg";
export const cardTitleClass = "text-base font-bold text-fg";
export const textLinkClass =
  "inline-flex items-center text-sm font-semibold text-accent-strong underline-offset-4 hover:underline";
/** Botón de solo icono; siempre con `aria-label` y `title`. */
export const iconButtonClass = `inline-grid size-9 shrink-0 place-items-center rounded-lg text-fg-secondary hover:bg-accent-soft hover:text-fg pointer-coarse:size-11 ${focusClass}`;
export const thClass = "px-2 py-1.5 text-left text-xs font-semibold text-muted";
export const tdClass = "px-2 py-1.5 align-middle";
