/**
 * Sección que se está leyendo en el perfil público: la última cuyo borde superior ya pasó la línea de lectura. Al llegar
 * al final de la página queda activa la última, aunque sea tan corta que su borde nunca alcance la línea («Contacto»).
 * Devuelve -1 si no hay secciones.
 */
export function activeIndex(
  tops: readonly number[],
  line: number,
  atBottom: boolean,
): number {
  if (tops.length === 0) return -1;
  if (atBottom) return tops.length - 1;
  let current = 0;
  tops.forEach((top, index) => {
    if (top <= line) current = index;
  });
  return current;
}
