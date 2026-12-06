import { createLucideIcon } from "lucide-react";

/** Glifo de Cosecha para la navegación de Pastel (24 px, trazo 2, hereda el color). */
export const CosechaIcon = createLucideIcon("cosecha", [
  [
    "rect",
    { x: "3", y: "11", width: "18", height: "10", rx: "2", key: "cosecha-0" },
  ],
  ["path", { d: "M3 16h18", key: "cosecha-1" }],
  ["path", { d: "M5.5 11a2.75 2.75 0 0 1 5.5 0", key: "cosecha-2" }],
  ["path", { d: "M12.5 11a3.25 3.25 0 0 1 6.5 0", key: "cosecha-3" }],
  [
    "path",
    {
      d: "M15.75 7.75c0-2.2 1.4-3.75 3.75-3.75 0 2.2-1.5 3.75-3.75 3.75",
      key: "cosecha-4",
    },
  ],
]);
