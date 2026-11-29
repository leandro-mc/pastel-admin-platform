import { ArrowLeft } from "lucide-react";
import { useLocation, useNavigate } from "react-router";
import { strings } from "../strings";

/** Vuelve a la pantalla anterior; si se entró directo por un enlace, lleva a `fallback`. */
export function BackButton({ fallback }: { fallback: string }) {
  const navigate = useNavigate();
  const location = useLocation();
  return (
    <button
      type="button"
      onClick={() => void (location.key === "default" ? navigate(fallback) : navigate(-1))}
      className="inline-flex min-h-11 items-center gap-2 self-start rounded-full border border-line bg-surface px-4 text-sm font-semibold text-fg hover:bg-accent-soft focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
    >
      <ArrowLeft aria-hidden="true" size={18} />
      {strings.common.back}
    </button>
  );
}
