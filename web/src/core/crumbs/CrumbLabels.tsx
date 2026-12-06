import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useLocation } from "react-router";
import { useAuth } from "@/core/auth";

/** Nombre real de una pantalla (p. ej. el de un grupo), por ruta absoluta. */
type Labels = Readonly<Record<string, string>>;

type CrumbLabelsValue = {
  labels: Labels;
  setLabel: (to: string, label: string) => void;
};

const NO_LABELS: Labels = {};

const CrumbLabelsContext = createContext<CrumbLabelsValue>({
  labels: NO_LABELS,
  setLabel: () => {},
});

/**
 * Guarda los nombres que las páginas aportan a las migas. Viven solo en memoria y pertenecen a la cuenta que los registró:
 * al cambiar de cuenta se descartan (aislamiento entre usuarios).
 */
export function CrumbLabelsProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth();
  const userId = user?.id ?? null;
  const [store, setStore] = useState<{ userId: string | null; labels: Labels }>(
    { userId, labels: NO_LABELS },
  );

  const setLabel = useCallback(
    (to: string, label: string) =>
      setStore((current) => {
        const own = current.userId === userId ? current.labels : NO_LABELS;
        if (own[to] === label && current.userId === userId) return current;
        return { userId, labels: { ...own, [to]: label } };
      }),
    [userId],
  );

  const labels = store.userId === userId ? store.labels : NO_LABELS;
  const value = useMemo(() => ({ labels, setLabel }), [labels, setLabel]);
  return (
    <CrumbLabelsContext.Provider value={value}>
      {children}
    </CrumbLabelsContext.Provider>
  );
}

/** Lo lee el shell para dibujar las migas. */
export function useCrumbLabels(): Labels {
  return useContext(CrumbLabelsContext).labels;
}

/**
 * Una página con un nombre real (un grupo, un comprador, una pieza) lo aporta a las migas; mientras no llega, el shell
 * usa el `crumb` estático de la ruta. Por defecto nombra la ruta actual; `to` nombra otra de la jerarquía (p. ej. el
 * marco de un grupo nombra `/balance/grupos/:id` aunque se muestre su pestaña de gastos). Un valor vacío no hace nada.
 */
export function useCrumbLabel(
  label: string | null | undefined,
  to?: string,
): void {
  const { pathname } = useLocation();
  const { setLabel } = useContext(CrumbLabelsContext);
  const target = to ?? pathname;
  useEffect(() => {
    if (label) setLabel(target, label);
  }, [label, target, setLabel]);
}
