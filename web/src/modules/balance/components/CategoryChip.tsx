import {
  BedDouble,
  Car,
  HeartPulse,
  Lightbulb,
  ShoppingBag,
  ShoppingBasket,
  Tag,
  Ticket,
  UtensilsCrossed,
  type LucideIcon,
} from "lucide-react";
import { useCategories } from "../api/queries";
import { chipClass } from "./styles";

/** Icono de cada categoría sembrada; una categoría nueva sin icono usa la etiqueta genérica. */
const ICONS: Record<string, LucideIcon> = {
  comida: UtensilsCrossed,
  transporte: Car,
  alojamiento: BedDouble,
  supermercado: ShoppingBasket,
  servicios: Lightbulb,
  ocio: Ticket,
  salud: HeartPulse,
  compras: ShoppingBag,
  otros: Tag,
};

/** Categoría de un gasto: icono y nombre (leído del catálogo de la base). */
export function CategoryChip({ code }: { code: string }) {
  const categories = useCategories();
  const Icon = ICONS[code] ?? Tag;
  const name = categories.data?.find((c) => c.code === code)?.name ?? code;
  return (
    <span className={`${chipClass} font-medium`}>
      <Icon aria-hidden="true" className="size-3.5 text-accent-strong" />
      {name}
    </span>
  );
}
