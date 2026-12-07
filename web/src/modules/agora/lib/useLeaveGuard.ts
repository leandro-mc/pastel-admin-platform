import { useCallback, useEffect, useRef, useState } from "react";
import { useBlocker, type BlockerFunction } from "react-router";

/**
 * Protege lo que se está escribiendo en el panel editorial: con cambios sin guardar avisa antes de cerrar o recargar la
 * pestaña (`beforeunload`) y bloquea cambiar de pantalla (menú, pestañas del panel, «atrás»); `LeaveGuard` muestra la
 * pregunta con el `blocker`.
 *
 * `leaveFreely(go)` ejecuta una navegación propia sin preguntar: por ejemplo, la que sigue a guardar una pieza nueva, cuando
 * el formulario todavía figura como modificado.
 */
export function useLeaveGuard(dirty: boolean) {
  const bypass = useRef(false);

  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  const shouldBlock = useCallback<BlockerFunction>(
    ({ currentLocation, nextLocation }) =>
      dirty &&
      !bypass.current &&
      currentLocation.pathname !== nextLocation.pathname,
    [dirty],
  );
  const blocker = useBlocker(shouldBlock);

  const leaveFreely = useCallback((go: () => void) => {
    bypass.current = true;
    try {
      go();
    } finally {
      bypass.current = false;
    }
  }, []);

  return { blocker, leaveFreely };
}

/**
 * Cerrar un diálogo con datos escritos (botón, Escape o clic fuera) pregunta antes de descartarlos. `requestClose` es lo que
 * se pasa al diálogo; mientras `asking` sea verdadero se muestra `DiscardDialog`.
 */
export function useCloseGuard(dirty: boolean, onClose: () => void) {
  const [asking, setAsking] = useState(false);
  return {
    asking,
    requestClose: () => (dirty ? setAsking(true) : onClose()),
    keepEditing: () => setAsking(false),
    discard: onClose,
  };
}
