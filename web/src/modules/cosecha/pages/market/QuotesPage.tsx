import { Plus } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { SelectField, StateView } from "@/core/ui";
import { useQuotes, type Quote } from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { Pager } from "../../components/Pager";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { formatDate, formatNumber } from "../../format";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import { primaryButton, td, tdNumber, th, thNumber } from "../../styles";
import { link, MarketShell, toOptions, useCanManageMarket } from "./shared";
import { QuoteStatus } from "./quote/QuoteStatus";

const t = strings.market.quotes;

function Row({ quote }: { quote: Quote }) {
  return (
    <tr>
      <td className={td}>
        <Link to={cosechaPaths.quote(quote.id)} className={link}>
          {t.number(quote.number)}
        </Link>
      </td>
      <td className={td}>
        <Link to={cosechaPaths.lead(quote.leadId)} className={link}>
          {quote.organization}
        </Link>
      </td>
      <td className={td}>{quote.incoterm}</td>
      <td className={tdNumber}>
        {quote.currency} {formatNumber(quote.total)}
      </td>
      <td className={td}>{formatDate(quote.validUntil)}</td>
      <td className={td}>
        <QuoteStatus quote={quote} />
      </td>
    </tr>
  );
}

/** Cotizaciones enviadas y en borrador. */
export function Component() {
  const canManage = useCanManageMarket();
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const quotes = useQuotes(status, page);
  return (
    <MarketShell
      title={t.title}
      description={t.intro}
      actions={
        canManage ? (
          <Link to={cosechaPaths.newQuote} className={primaryButton}>
            <Plus aria-hidden="true" className="size-4" />
            {t.new}
          </Link>
        ) : undefined
      }
    >
      <Panel>
        <div className="max-w-xs">
          <SelectField
            label={t.columns.status}
            value={status}
            placeholder={strings.common.all}
            options={toOptions(t.statuses)}
            onChange={(event) => {
              setStatus(event.target.value);
              setPage(1);
            }}
          />
        </div>
        <QueryState query={quotes}>
          {(data) =>
            data.items.length === 0 ? (
              <StateView status="empty" title={t.empty} />
            ) : (
              <>
                <DataTable>
                  <thead>
                    <tr>
                      <th className={th}>{t.columns.number}</th>
                      <th className={th}>{t.columns.lead}</th>
                      <th className={th}>{t.columns.incoterm}</th>
                      <th className={thNumber}>{t.columns.total}</th>
                      <th className={th}>{t.columns.valid}</th>
                      <th className={th}>{t.columns.status}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((quote) => (
                      <Row key={quote.id} quote={quote} />
                    ))}
                  </tbody>
                </DataTable>
                <Pager
                  page={data.page}
                  totalPages={data.totalPages}
                  onPage={setPage}
                />
              </>
            )
          }
        </QueryState>
      </Panel>
    </MarketShell>
  );
}
