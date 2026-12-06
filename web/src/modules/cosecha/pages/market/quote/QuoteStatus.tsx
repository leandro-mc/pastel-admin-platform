import type { BadgeVariant } from "@/core/ui";
import type { Quote } from "../../../api/market";
import { strings } from "../../../strings";
import { Tag } from "../shared";

const t = strings.market.quotes;
const variants: Record<string, BadgeVariant> = {
  Draft: "neutral",
  Sent: "accent",
  Accepted: "success",
  Rejected: "danger",
};

/** Estado de una cotización; una abierta cuya validez pasó se muestra como vencida. */
export function QuoteStatus({ quote }: { quote: Quote }) {
  const open = quote.status === "Draft" || quote.status === "Sent";
  return (
    <span className="inline-flex flex-wrap gap-1">
      <Tag variant={variants[quote.status] ?? "neutral"}>
        {t.statuses[quote.status] ?? quote.status}
      </Tag>
      {open && quote.expired ? <Tag variant="warning">{t.expired}</Tag> : null}
    </span>
  );
}
