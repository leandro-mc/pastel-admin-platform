import { SlidersHorizontal } from "lucide-react";
import { useId, useState, type ReactNode } from "react";
import { strings } from "../strings";
import { secondaryButton } from "../styles";

/** En escritorio, los filtros a la vista; en teléfono se despliegan con un botón para no tapar la lista. */
export function Filters({ children }: { children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const id = useId();
  return (
    <div className="flex flex-col gap-2 print:hidden">
      <button
        type="button"
        aria-expanded={open}
        aria-controls={id}
        onClick={() => setOpen((value) => !value)}
        className={`${secondaryButton} self-start md:hidden`}
      >
        <SlidersHorizontal aria-hidden="true" className="size-4" />
        {strings.common.filters}
      </button>
      <div
        id={id}
        className={`flex flex-col gap-2 ${open ? "" : "max-md:hidden"}`}
      >
        {children}
      </div>
    </div>
  );
}
