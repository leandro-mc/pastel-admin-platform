import { useLayoutEffect, useRef, type ReactNode } from "react";
import { tableClass } from "../styles";

/** Anota en cada celda el nombre de su columna, que en teléfono se muestra delante del dato. */
function labelCells(table: HTMLTableElement) {
  const heads = [...table.querySelectorAll("thead tr:last-child th")].map(
    (cell) => cell.textContent?.trim() ?? "",
  );
  for (const row of table.querySelectorAll<HTMLTableRowElement>(
    "tbody tr, tfoot tr",
  )) {
    let column = 0;
    for (const cell of row.cells) {
      cell.dataset.label = cell.colSpan > 1 ? "" : (heads[column] ?? "");
      column += cell.colSpan;
    }
  }
}

/** Tabla en escritorio y lista de tarjetas en teléfono, sin repetir el contenido. */
export function DataTable({
  children,
  className = "",
}: {
  children: ReactNode;
  className?: string;
}) {
  const ref = useRef<HTMLTableElement>(null);

  useLayoutEffect(() => {
    const table = ref.current;
    if (!table) return;
    labelCells(table);
    const observer = new MutationObserver(() => labelCells(table));
    observer.observe(table, { childList: true, subtree: true });
    return () => observer.disconnect();
  }, []);

  return (
    <div className="md:overflow-x-auto">
      <table ref={ref} className={`${tableClass} ${className}`.trim()}>
        {children}
      </table>
    </div>
  );
}
