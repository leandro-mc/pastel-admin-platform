import { useCallback, useState } from "react";
import { log } from "@/core/log";

const KEY = "cosecha.campo";

function read(): boolean {
  try {
    return window.localStorage.getItem(KEY) === "on";
  } catch {
    return false;
  }
}

/** «Modo campo»: alto contraste y controles grandes para usar al sol o en el acopio. La preferencia queda en este equipo. */
export function useFieldMode(): [boolean, () => void] {
  const [on, setOn] = useState(read);
  const toggle = useCallback(() => {
    setOn((current) => {
      try {
        window.localStorage.setItem(KEY, current ? "off" : "on");
      } catch (error) {
        log.warn("No se pudo guardar el modo campo", error);
      }
      return !current;
    });
  }, []);
  return [on, toggle];
}
