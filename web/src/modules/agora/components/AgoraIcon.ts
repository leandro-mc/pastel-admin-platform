import { createLucideIcon } from "lucide-react";

/** La marca de Ágora (una «Á» en forma de arco) como ícono de línea, para la navegación de Pastel. */
export const AgoraIcon = createLucideIcon("agora", [
  ["path", { d: "M5 21v-6a7 7 0 0 1 14 0v6", key: "arco" }],
  ["path", { d: "M5 16h14", key: "travesaño" }],
  ["path", { d: "m10.5 4.5 4-2.5", key: "tilde" }],
]);
