import { createLucideIcon } from "lucide-react";

/** Glifo de Huella para la navegación de Pastel (24 px, trazo 2, hereda el color). */
export const HuellaIcon = createLucideIcon("huella", [
  ["path", { d: "M10 16v-5a1.5 1.5 0 0 1 3 0v2", key: "huella-0" }],
  [
    "path",
    {
      d: "M7 19v-8a4.5 4.5 0 0 1 9 0v8c0 1 .7 1.8 1.8 1.8H19",
      key: "huella-1",
    },
  ],
  ["path", { d: "M4 16.5V11a7.5 7.5 0 0 1 15 0v3", key: "huella-2" }],
  [
    "circle",
    { cx: "21", cy: "20.8", r: "1", fill: "currentColor", key: "huella-3" },
  ],
]);
