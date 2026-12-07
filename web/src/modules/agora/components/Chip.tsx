import type { ReactNode } from "react";
import { chipClass } from "./styles";

export type ChipTone = "neutral" | "success" | "warning" | "info" | "accent";

const tones: Record<ChipTone, string> = {
  neutral: "text-fg-secondary",
  success: "text-success",
  warning: "text-warning",
  info: "text-info",
  accent: "text-accent-strong",
};

/**
 * Etiqueta de contorno de Ágora (tipo de contenido, sello, estados): sin relleno, para que ningún color grite.
 * El significado siempre va en el texto y, si lo hay, en el icono; el color solo acompaña.
 */
export function Chip({
  tone = "neutral",
  icon,
  title,
  children,
}: {
  tone?: ChipTone;
  icon?: ReactNode;
  title?: string;
  children: ReactNode;
}) {
  return (
    <span title={title} className={`${chipClass} ${tones[tone]}`}>
      {icon}
      {children}
    </span>
  );
}
