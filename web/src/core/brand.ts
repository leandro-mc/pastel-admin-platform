import { usePreferences } from "@/core/preferences";

/** El icono propio de Pastel (128 px, con su fondo y esquinas), en claro y en oscuro. Los archivos están en `public/`. */
export const pastelMark = {
  light: "/pastel-icono-128.png",
  dark: "/pastel-icono-128-dark.png",
} as const;

/** La dirección del icono de Pastel que corresponde al tema activo. */
export function usePastelMark(): string {
  return pastelMark[usePreferences().theme];
}
