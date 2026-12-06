import { useRef, type MouseEvent, type PointerEvent } from "react";

/** Distancia a partir de la cual un clic mantenido pasa a ser un arrastre. */
const THRESHOLD_PX = 6;

/**
 * Arrastrar con el ratón para desplazar en horizontal. En pantallas táctiles y con trackpad vale el desplazamiento nativo.
 * Tras arrastrar se descarta el clic, para no abrir ni marcar la tarjeta donde se soltó.
 */
export function useDragScroll() {
  const drag = useRef<{ x: number; left: number; moved: boolean } | null>(null);
  const swallowClick = useRef(false);

  const end = (event: PointerEvent<HTMLElement>) => {
    if (drag.current?.moved) {
      swallowClick.current = true;
      delete event.currentTarget.dataset.dragging;
    }
    drag.current = null;
  };

  return {
    onPointerDown: (event: PointerEvent<HTMLElement>) => {
      swallowClick.current = false;
      if (event.pointerType !== "mouse" || event.button !== 0) return;
      drag.current = {
        x: event.clientX,
        left: event.currentTarget.scrollLeft,
        moved: false,
      };
    },
    onPointerMove: (event: PointerEvent<HTMLElement>) => {
      const state = drag.current;
      if (!state) return;
      const delta = event.clientX - state.x;
      if (!state.moved) {
        if (Math.abs(delta) < THRESHOLD_PX) return;
        state.moved = true;
        event.currentTarget.dataset.dragging = "true";
        event.currentTarget.setPointerCapture(event.pointerId);
      }
      event.currentTarget.scrollLeft = state.left - delta;
    },
    onPointerUp: end,
    onPointerCancel: end,
    onClickCapture: (event: MouseEvent<HTMLElement>) => {
      if (!swallowClick.current) return;
      swallowClick.current = false;
      event.preventDefault();
      event.stopPropagation();
    },
  };
}
