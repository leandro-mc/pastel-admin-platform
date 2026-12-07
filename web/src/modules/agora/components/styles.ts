/* Estilos compartidos de Ágora. Tipografía: Inter autoalojada (`assets/fonts.css`) bajo la familia «Agora Inter». */

/** Tipografía del módulo; si la fuente no carga, cae a la del sistema. */
export const fontClass =
  "font-['Agora_Inter',ui-sans-serif,system-ui,sans-serif]";

/** Tarjeta blanca del flujo y de la columna lateral. */
export const cardClass = "rounded-xl border border-line bg-surface p-4";

/*
 * Posición estable al colapsar la barra lateral del shell. El contenido va centrado en el espacio que deja la barra, así que
 * al colapsarla todo se corría a la izquierda y el panel derecho cambiaba de sitio. En escritorio, con la barra colapsada
 * (`.shell[data-collapsed]`), la página recibe un margen izquierdo igual al ancho que la barra libera (las variables
 * `--shell-sidebar-*` son las del shell), y el contenido queda donde estaba. Si la pantalla es justa, el margen se reduce
 * hasta que el contenido cabe (`--agora-fit`): ahí sí aprovecha el espacio liberado, sin mover el borde derecho.
 * La transición copia la del shell (160 ms, `ease`) para que la suma de ambos anchos no varíe mientras se mueve.
 */
const stayPut =
  "lg:[.shell[data-collapsed]_&]:pl-[min(calc(var(--shell-sidebar-width)_-_var(--shell-sidebar-rail-width)),max(0px,calc(100%_-_var(--agora-fit))))] lg:motion-safe:transition-[padding-left] lg:motion-safe:duration-[160ms] lg:motion-safe:ease-[ease]";

/** Página con columna lateral: ancho mínimo para no apretar el contenido (columnas 62 rem + márgenes; una columna: 45 rem). */
export const stayPutRail = `[--agora-fit:45rem] xl:[--agora-fit:65rem] ${stayPut}`;

/** Página de una sola columna ancha (panel editorial): tope de 72 rem (`max-w-6xl`). */
export const stayPutWide = `[--agora-fit:72rem] ${stayPut}`;

/** Publicaciones en el teléfono: de borde a borde (anula el margen `px-3` de la página) para no perder ancho. */
export const flushClass = "max-sm:-mx-3 max-sm:rounded-none max-sm:border-x-0";

/** Titulares: Inter en negrita, sin serifa. El tamaño lo pone cada uso (`cardTitleText`, `pageTitleText`). */
export const titleClass = "font-bold leading-snug tracking-tight text-fg";

/*
 * Escala de texto de Ágora (en rem: sigue la preferencia «Tamaño de texto»). Pensada para leerse como un flujo de
 * publicaciones, no como una página de lectura grande: texto 14 px con interlineado 1,45, titular de tarjeta 17 px y
 * título de pieza 20 px. Entre párrafos y bloques, 8 px: se busca un aspecto de texto formal y compacto.
 */
/** Texto de lectura de las publicaciones: «En 20 segundos», bloques de la pieza y cuerpo. */
export const bodyText = "text-sm leading-[1.45]";
/** Titular de una tarjeta del flujo. */
export const cardTitleText = "text-[1.0625rem]";
/** Título de la pieza abierta o de una pantalla. */
export const pageTitleText = "text-xl";

export const linkClass =
  "font-medium text-accent-strong underline underline-offset-4 hover:no-underline";

/** Enlace discreto (sin subrayado hasta pasar el cursor), para «Fuentes» y «ver cómo lo sabemos». */
export const quietLinkClass =
  "inline-flex items-center gap-1 rounded-md font-semibold text-accent-strong hover:underline hover:underline-offset-4 focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

/** Etiqueta de contorno: sin relleno, texto e icono del mismo color que el borde (el color lo pone `Chip`). */
export const chipClass =
  "inline-flex items-center gap-1 rounded-full border border-current px-2.5 py-0.5 text-xs font-bold";

/** Etiqueta mínima para la línea de datos de la tarjeta (junto a la fecha y el tema): casi no ocupa espacio. */
export const miniChipClass =
  "inline-flex items-center rounded-full border border-current px-1.5 text-[0.6875rem] leading-4 font-bold";

export const focusRing =
  "focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none";

/**
 * Campos del panel editorial más bajos que los del kit (40 px con puntero fino, 44 px al tocar). Se aplica al contenedor:
 * el selector de descendiente pesa más que la clase del campo, así no hace falta tocar `core/ui`.
 */
export const compactFields =
  "[&_input]:min-h-10 [&_select]:min-h-10 [&_input]:rounded-lg [&_select]:rounded-lg [&_textarea]:rounded-lg pointer-coarse:[&_input]:min-h-11 pointer-coarse:[&_select]:min-h-11";

/** Botón del kit más bajo (36 px con puntero fino, 44 px al tocar), para el panel editorial. */
export const compactButton = "min-h-9! px-3! pointer-coarse:min-h-11!";

/** Acción discreta de una tarjeta o pieza (guardar, compartir…): compacta con puntero fino y de 44 px al tocar. */
/** Acción de la franja inferior de la tarjeta: lo más baja posible con puntero fino; al tacto conserva 44 px. */
export const cardAction = `inline-flex min-h-8 items-center gap-1.5 rounded-md px-2 text-sm max-sm:px-1.5 font-semibold text-muted hover:bg-accent-soft hover:text-accent-strong pointer-coarse:min-h-11 disabled:opacity-60 ${focusRing}`;

export const subtleAction = `inline-flex min-h-9 items-center gap-1.5 rounded-lg px-2.5 text-sm font-semibold text-muted hover:bg-accent-soft hover:text-accent-strong pointer-coarse:min-h-11 disabled:opacity-60 ${focusRing}`;
