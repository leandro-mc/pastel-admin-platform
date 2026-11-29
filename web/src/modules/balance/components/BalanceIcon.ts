import { createLucideIcon } from "lucide-react";

/** La marca de Balance (dos barras de distinta altura) como ícono de línea, para la navegación de Pastel. */
export const BalanceIcon = createLucideIcon("balance", [
  ["rect", { x: "4", y: "11", width: "6", height: "9", rx: "1.5", key: "menor" }],
  ["rect", { x: "14", y: "4", width: "6", height: "16", rx: "1.5", key: "mayor" }],
]);
