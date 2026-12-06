export {
  checkboxClass,
  dangerButton,
  errorAlert,
  ghostButton,
  inputClass,
  labelClass,
  linkButton,
  panelClass,
  primaryButton,
  secondaryButton,
  selectClass,
} from "@/core/ui/styles";

/**
 * Densidad compacta de Cosecha: controles de 36 px con ratón y de 44 px táctiles; en «Modo campo», 48 px y letra mayor.
 * Se aplica a la pantalla y, como los diálogos se montan fuera de ella, también a su contenido.
 */
export const densityClass = [
  "text-sm",
  "[&_a]:min-h-9 [&_button]:min-h-9 [&_select]:min-h-9 [&_input:not([type=checkbox])]:min-h-9",
  "pointer-coarse:[&_a]:min-h-11 pointer-coarse:[&_button]:min-h-11 pointer-coarse:[&_select]:min-h-11 pointer-coarse:[&_input:not([type=checkbox])]:min-h-11",
  "[&_a]:rounded-lg [&_button]:rounded-lg [&_select]:rounded-lg [&_input]:rounded-lg",
  "pointer-fine:[&_input]:text-sm pointer-fine:[&_select]:text-sm",
  "[:root[data-campo=on]_&]:text-base [:root[data-campo=on]_&_a]:min-h-12 [:root[data-campo=on]_&_button]:min-h-12",
  "[:root[data-campo=on]_&_select]:min-h-12 [:root[data-campo=on]_&_input:not([type=checkbox])]:min-h-12",
].join(" ");

/**
 * Tablas del módulo. En escritorio, la tabla de siempre; en teléfono (solo en pantalla, no al imprimir) cada fila es una
 * tarjeta y cada dato lleva delante el nombre de su columna (`DataTable` lo anota en `data-label`).
 */
export const tableClass = [
  "w-full border-collapse text-left text-sm md:min-w-[40rem]",
  "[@media_screen_and_(max-width:767.98px)]:block",
  "[@media_screen_and_(max-width:767.98px)]:[&_thead]:sr-only",
  "[@media_screen_and_(max-width:767.98px)]:[&_tbody]:flex [@media_screen_and_(max-width:767.98px)]:[&_tbody]:flex-col [@media_screen_and_(max-width:767.98px)]:[&_tbody]:gap-2",
  "[@media_screen_and_(max-width:767.98px)]:[&_tfoot]:block",
  "[@media_screen_and_(max-width:767.98px)]:[&_tr]:grid [@media_screen_and_(max-width:767.98px)]:[&_tr]:grid-cols-2 [@media_screen_and_(max-width:767.98px)]:[&_tr]:gap-x-4 [@media_screen_and_(max-width:767.98px)]:[&_tr]:gap-y-1 [@media_screen_and_(max-width:767.98px)]:[&_tr]:rounded-xl [@media_screen_and_(max-width:767.98px)]:[&_tr]:border [@media_screen_and_(max-width:767.98px)]:[&_tr]:border-line [@media_screen_and_(max-width:767.98px)]:[&_tr]:px-3 [@media_screen_and_(max-width:767.98px)]:[&_tr]:py-2",
  "[@media_screen_and_(max-width:767.98px)]:[&_td]:flex [@media_screen_and_(max-width:767.98px)]:[&_td]:min-w-0 [@media_screen_and_(max-width:767.98px)]:[&_td]:flex-col [@media_screen_and_(max-width:767.98px)]:[&_td]:items-start [@media_screen_and_(max-width:767.98px)]:[&_td]:border-0 [@media_screen_and_(max-width:767.98px)]:[&_td]:px-0 [@media_screen_and_(max-width:767.98px)]:[&_td]:py-0 [@media_screen_and_(max-width:767.98px)]:[&_td]:text-left",
  "[@media_screen_and_(max-width:767.98px)]:[&_td]:before:text-[0.68rem] [@media_screen_and_(max-width:767.98px)]:[&_td]:before:font-normal [@media_screen_and_(max-width:767.98px)]:[&_td]:before:text-muted [@media_screen_and_(max-width:767.98px)]:[&_td]:before:content-[attr(data-label)]",
  "[@media_screen_and_(max-width:767.98px)]:[&_td:first-child]:col-span-2 [@media_screen_and_(max-width:767.98px)]:[&_td:first-child]:font-bold [@media_screen_and_(max-width:767.98px)]:[&_td:first-child]:before:hidden",
  "[@media_screen_and_(max-width:767.98px)]:[&_td:has(>input[type=checkbox])]:flex-row [@media_screen_and_(max-width:767.98px)]:[&_td:has(>input[type=checkbox])]:items-center [@media_screen_and_(max-width:767.98px)]:[&_td:has(>input[type=checkbox])]:gap-2",
  "[@media_screen_and_(max-width:767.98px)]:[&_td:first-child:has(>input[type=checkbox])]:before:inline",
  "[@media_screen_and_(max-width:767.98px)]:[&_td_input:not([type=checkbox])]:w-full",
].join(" ");

export const th =
  "border-b border-line px-3 py-2 text-xs font-semibold uppercase tracking-wide text-muted";
export const td = "border-b border-line px-3 py-2 align-middle text-fg";
export const tdNumber = `${td} text-right tabular-nums`;
export const thNumber = `${th} text-right`;

export const pageClass = `mx-auto flex w-full max-w-7xl flex-col gap-3 p-3 sm:px-5 sm:py-4 ${densityClass}`;
export const statGrid = "grid grid-cols-3 gap-2 sm:grid-cols-4 xl:grid-cols-7";
