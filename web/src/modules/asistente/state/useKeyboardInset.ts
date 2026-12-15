import { useEffect, useRef, useState } from "react";

/** Lo que tapa el teclado (px) por encima del cual se considera abierto; las barras del navegador no llegan a esto. */
const COVER_MIN = 120;
/** Altura visible (px) por debajo de la cual el espacio es escaso: teclado abierto o celular horizontal. */
const SHORT_MAX = 480;

export type KeyboardInset = {
  /** Cuánto tapa el teclado de la parte baja de la pantalla (0 si no tapa). Solo cuando el teclado reduce el viewport visual. */
  gap: number;
  /** El teclado tapa lo de abajo (la barra inferior del shell queda detrás de él). */
  covered: boolean;
  /** Queda poca altura visible: conviene un compositor más compacto. */
  short: boolean;
};

const CLOSED: KeyboardInset = { gap: 0, covered: false, short: false };

/** Lee el viewport visual: lo que tapa el teclado es lo que falta entre el viewport de diseño y el visible. */
export function readKeyboardInset(
  viewport: Pick<VisualViewport, "height" | "offsetTop" | "scale"> | null,
  layoutHeight: number,
): KeyboardInset {
  if (!viewport) return CLOSED;
  // Con zoom de pellizco el viewport visual también se achica: no es un teclado.
  const zoomed = viewport.scale > 1.02;
  const missing = Math.round(
    layoutHeight - viewport.height - viewport.offsetTop,
  );
  const covered = !zoomed && missing > COVER_MIN;
  return {
    gap: covered ? missing : 0,
    covered,
    short: !zoomed && viewport.height < SHORT_MAX,
  };
}

const same = (a: KeyboardInset, b: KeyboardInset) =>
  a.gap === b.gap && a.covered === b.covered && a.short === b.short;

/**
 * En el celular el teclado solo achica el viewport *visual*: lo que está fijo o pegado al borde de diseño (la barra inferior, un
 * compositor pegado abajo) queda detrás del teclado. Este hook informa cuánto tapa para que el compositor suba justo sobre él.
 * Donde el navegador sí redimensiona el diseño (p. ej. Firefox en Android) no tapa nada y no cambia nada.
 * `onChange` se llama (sin renderizar) cada vez que cambia el estado, para mantener el final de la conversación a la vista.
 */
export function useKeyboardInset(onChange?: (inset: KeyboardInset) => void) {
  const [inset, setInset] = useState<KeyboardInset>(CLOSED);
  const notify = useRef(onChange);
  useEffect(() => {
    notify.current = onChange;
  }, [onChange]);

  useEffect(() => {
    const viewport = window.visualViewport;
    if (!viewport) return;
    let frame = 0;
    let pending = false;
    let current = CLOSED;
    const update = () => {
      pending = false;
      const next = readKeyboardInset(viewport, window.innerHeight);
      if (same(current, next)) return;
      current = next;
      setInset(next);
      notify.current?.(next);
    };
    const schedule = () => {
      if (pending) return;
      pending = true;
      frame = requestAnimationFrame(update);
    };
    update();
    viewport.addEventListener("resize", schedule);
    viewport.addEventListener("scroll", schedule);
    window.addEventListener("orientationchange", schedule);
    return () => {
      viewport.removeEventListener("resize", schedule);
      viewport.removeEventListener("scroll", schedule);
      window.removeEventListener("orientationchange", schedule);
      if (pending) cancelAnimationFrame(frame);
    };
  }, []);

  return inset;
}
