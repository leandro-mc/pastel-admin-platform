import { createLucideIcon } from "lucide-react";

/** Glifo de Balance para la navegación de Pastel (24 px, trazo 2, hereda el color). */
export const BalanceIcon = createLucideIcon("balance", [
  [
    "path",
    {
      d: "M5 3h14v18l-2.33-1.5L14.33 21 12 19.5 9.67 21l-2.34-1.5L5 21z",
      key: "balance-0",
    },
  ],
  ["path", { d: "M9 10h6", key: "balance-1" }],
  ["path", { d: "M9 14h6", key: "balance-2" }],
]);
