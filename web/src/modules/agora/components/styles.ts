/* Estilos compartidos de Ágora, tomados del prototipo aprobado. */

/** Tarjeta blanca del flujo y de la columna lateral. */
export const cardClass = "rounded-xl border border-line bg-surface p-4";

/** Publicaciones en el teléfono: de borde a borde (anula el margen `px-3` de la página) para no perder ancho. */
export const flushClass = "max-sm:-mx-3 max-sm:rounded-none max-sm:border-x-0";

/** Titulares en serifa (Source Serif 4 si está instalada; si no, Georgia). */
export const serifClass =
  "font-['Source_Serif_4',Georgia,serif] font-bold leading-tight";

export const linkClass =
  "font-medium text-accent-strong underline underline-offset-4 hover:no-underline";

export const chipClass =
  "inline-flex items-center gap-1 rounded-full border border-current px-2.5 py-0.5 text-xs font-bold";
