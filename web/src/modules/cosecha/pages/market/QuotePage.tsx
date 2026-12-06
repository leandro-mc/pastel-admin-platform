import { Download, Plus } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Button,
  ConfirmDialog,
  SelectField,
  TextField,
} from "@/core/ui";
import {
  downloadPdf,
  useLead,
  useLeads,
  useQuote,
  useQuoteStatus,
  useSaveQuote,
  type Quote,
} from "../../api/market";
import { useProducts } from "../../api/queries";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import { formatNumber, parseDecimal, toFieldText } from "../../format";
import { cosechaPaths, cosechaPermissions } from "../../paths";
import { strings } from "../../strings";
import { ghostButton, secondaryButton } from "../../styles";
import { QuoteStatus } from "./quote/QuoteStatus";
import {
  cellInput,
  link,
  orUndefined,
  RecordShell,
  toOptions,
  useCanManageMarket,
} from "./shared";

const t = strings.market.quotes;

type Line = {
  productId: string;
  description: string;
  kg: string;
  price: string;
};
const emptyLine: Line = { productId: "", description: "", kg: "", price: "" };

function QuoteForm({
  quote,
  presetLead,
}: {
  quote?: Quote;
  presetLead?: string;
}) {
  const navigate = useNavigate();
  const notify = useNotify();
  const canManage = useCanManageMarket();
  const { hasPermission } = useAuth();
  const save = useSaveQuote();
  const move = useQuoteStatus();
  const [leadId, setLeadId] = useState(quote?.leadId ?? presetLead ?? "");
  const leads = useLeads({ page: 1, pageSize: 100, sort: "name" });
  const chosen = useLead(leadId || undefined);
  const products = useProducts();
  const [data, setData] = useState({
    language: quote?.language ?? "",
    incoterm: quote?.incoterm ?? "EXW",
    currency: quote?.currency ?? "CRC",
    exchangeRate: toFieldText(quote?.exchangeRate),
    logistics: toFieldText(quote?.logisticsPerKgCrc || null),
    validUntil: quote?.validUntil ?? "",
    paymentTerms: quote?.paymentTerms ?? "",
    place: quote?.place ?? "",
    notes: quote?.notes ?? "",
  });
  const [lines, setLines] = useState<Line[]>(
    quote
      ? quote.lines.map((line) => ({
          productId: line.productId ?? "",
          description: line.description,
          kg: toFieldText(line.kg),
          price: toFieldText(line.pricePerKg),
        }))
      : [emptyLine],
  );
  const [accepting, setAccepting] = useState(false);
  const [pdfError, setPdfError] = useState<unknown>();

  const locked = quote?.status === "Accepted" || quote?.status === "Rejected";
  const editable = canManage && !locked;
  const set =
    (key: keyof typeof data) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const setLine = (index: number, patch: Partial<Line>) =>
    setLines((list) =>
      list.map((line, i) => (i === index ? { ...line, ...patch } : line)),
    );
  const error = (field: string) => fieldMessage(save.error, field);
  const amount = (line: Line) =>
    (parseDecimal(line.kg) ?? 0) * (parseDecimal(line.price) ?? 0);
  const total = lines.reduce((sum, line) => sum + amount(line), 0);
  const minimum = quote?.minPricePerKg ?? null;
  const language = data.language || chosen.data?.language || "es";
  const options = (leads.data?.items ?? []).map((lead) => ({
    value: lead.id,
    label: lead.organization,
  }));
  if (quote && !options.some((option) => option.value === quote.leadId))
    options.unshift({ value: quote.leadId, label: quote.organization });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const number = (text: string) =>
      text.trim() === "" ? null : parseDecimal(text);
    save.mutate(
      {
        quoteId: quote?.id,
        body: {
          leadId: leadId || "00000000-0000-0000-0000-000000000000",
          language,
          incoterm: data.incoterm,
          currency: data.currency,
          exchangeRate: number(data.exchangeRate),
          logisticsPerKgCrc: number(data.logistics),
          validUntil: data.validUntil || null,
          paymentTerms: orUndefined(data.paymentTerms),
          place: orUndefined(data.place),
          notes: orUndefined(data.notes),
          lines: lines.map((line) => ({
            productId: line.productId || null,
            description:
              line.description ||
              products.data?.find((product) => product.id === line.productId)
                ?.name,
            kg: number(line.kg),
            pricePerKg: number(line.price),
          })),
          version: quote?.version ?? 0,
        },
      },
      {
        onSuccess: (saved) => {
          notify(strings.market.lead.saved);
          if (!quote)
            void navigate(cosechaPaths.quote(saved.id), { replace: true });
        },
      },
    );
  };

  const download = () => {
    if (!quote) return;
    setPdfError(undefined);
    downloadPdf(
      `/quotes/${quote.id}/pdf`,
      `cotizacion-${quote.number}.pdf`,
    ).catch(setPdfError);
  };
  const changeStatus = (status: string) =>
    quote &&
    move.mutate(
      { quoteId: quote.id, status, version: quote.version },
      { onSuccess: () => setAccepting(false) },
    );

  return (
    <RecordShell
      title={quote ? t.number(quote.number) : t.new}
      description={
        quote ? (
          <span className="inline-flex flex-wrap items-center gap-2">
            <QuoteStatus quote={quote} />
            <Link to={cosechaPaths.lead(quote.leadId)} className={link}>
              {quote.organization}
            </Link>
          </span>
        ) : undefined
      }
      actions={
        quote ? (
          <>
            <button
              type="button"
              onClick={download}
              className={secondaryButton}
            >
              <Download aria-hidden="true" className="size-4" />
              {t.pdf}
            </button>
            {editable && quote.status === "Draft" ? (
              <Button
                variant="secondary"
                disabled={move.isPending}
                onClick={() => changeStatus("Sent")}
              >
                {t.markSent}
              </Button>
            ) : null}
            {editable && hasPermission(cosechaPermissions.ordersManage) ? (
              <>
                <Button onClick={() => setAccepting(true)}>{t.accept}</Button>
                <Button
                  variant="ghost"
                  disabled={move.isPending}
                  onClick={() => changeStatus("Rejected")}
                >
                  {t.reject}
                </Button>
              </>
            ) : null}
          </>
        ) : undefined
      }
    >
      <FormAlert error={pdfError} />
      {accepting ? null : <FormAlert error={move.error} />}
      {quote?.orderId ? (
        <Link
          to={cosechaPaths.order(quote.orderId)}
          className={`${link} self-start`}
        >
          {t.openOrder}
        </Link>
      ) : null}
      {locked ? <Alert variant="info" message={t.locked} /> : null}
      {quote?.lines.some((line) => line.belowMinimum) ? (
        <Alert variant="warning" message={t.belowMinimumNotice} />
      ) : null}
      <form onSubmit={submit} noValidate>
        <fieldset disabled={!editable} className="flex flex-col gap-3">
          <Panel>
            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <SelectField
                label={t.lead}
                value={leadId}
                placeholder={t.pickLead}
                options={options}
                disabled={Boolean(quote)}
                onChange={(event) => setLeadId(event.target.value)}
                error={error("leadId")}
              />
              <SelectField
                label={t.incoterm}
                value={data.incoterm}
                options={toOptions(t.incoterms)}
                onChange={set("incoterm")}
              />
              <TextField
                label={t.place}
                value={data.place}
                onChange={set("place")}
                maxLength={120}
              />
              <SelectField
                label={strings.market.outreach.language}
                value={language}
                options={toOptions(strings.market.lead.languages)}
                onChange={set("language")}
              />
              <SelectField
                label={t.currency}
                value={data.currency}
                options={[
                  { value: "CRC", label: "CRC (₡)" },
                  { value: "USD", label: "USD (US$)" },
                ]}
                onChange={set("currency")}
              />
              {data.currency === "USD" ? (
                <TextField
                  label={t.exchangeRate}
                  inputMode="decimal"
                  value={data.exchangeRate}
                  onChange={set("exchangeRate")}
                  error={error("exchangeRate")}
                />
              ) : null}
              <TextField
                label={t.logistics}
                hint={t.logisticsHint}
                inputMode="decimal"
                value={data.logistics}
                onChange={set("logistics")}
                error={error("logisticsPerKgCrc")}
              />
              <TextField
                label={t.validUntil}
                hint={t.validHint}
                type="date"
                value={data.validUntil}
                onChange={set("validUntil")}
                error={error("validUntil")}
              />
            </div>
          </Panel>
          <Panel
            title={t.lines}
            description={
              quote
                ? minimum === null
                  ? t.noMinimum
                  : t.minimum(`${quote.currency} ${formatNumber(minimum)}`)
                : t.minimumAfterSave
            }
          >
            {lines.map((line, index) => (
              <div
                key={index}
                className="grid items-end gap-2 border-b border-line pb-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)_7rem_8rem_8rem_auto]"
              >
                <SelectField
                  label={t.product}
                  value={line.productId}
                  placeholder={t.noProduct}
                  options={(products.data ?? []).map((product) => ({
                    value: product.id,
                    label: product.name,
                  }))}
                  onChange={(event) =>
                    setLine(index, { productId: event.target.value })
                  }
                  error={error(`lines[${index}].productId`)}
                />
                <TextField
                  label={t.description}
                  value={line.description}
                  onChange={(event) =>
                    setLine(index, { description: event.target.value })
                  }
                  error={error(`lines[${index}].description`)}
                  maxLength={200}
                />
                <TextField
                  label={t.kg}
                  inputMode="decimal"
                  value={line.kg}
                  onChange={(event) =>
                    setLine(index, { kg: event.target.value })
                  }
                  error={error(`lines[${index}].kg`)}
                />
                <TextField
                  label={t.price}
                  inputMode="decimal"
                  value={line.price}
                  onChange={(event) =>
                    setLine(index, { price: event.target.value })
                  }
                  error={error(`lines[${index}].pricePerKg`)}
                />
                <p className="flex flex-col text-sm">
                  <span className="text-xs text-muted">{t.subtotal}</span>
                  <span className="font-semibold tabular-nums">
                    {formatNumber(amount(line))}
                  </span>
                  {minimum !== null &&
                  (parseDecimal(line.price) ?? Infinity) < minimum ? (
                    <span className="text-xs text-danger">
                      {t.belowMinimum}
                    </span>
                  ) : null}
                </p>
                {editable && lines.length > 1 ? (
                  <button
                    type="button"
                    onClick={() =>
                      setLines((list) => list.filter((_, i) => i !== index))
                    }
                    className={`${ghostButton} px-2!`}
                  >
                    {strings.common.remove}
                  </button>
                ) : null}
              </div>
            ))}
            {error("lines") ? (
              <p role="alert" className="text-sm text-danger">
                {error("lines")}
              </p>
            ) : null}
            <div className="flex flex-wrap items-center justify-between gap-2">
              {editable && lines.length < 10 ? (
                <button
                  type="button"
                  onClick={() => setLines((list) => [...list, emptyLine])}
                  className={secondaryButton}
                >
                  <Plus aria-hidden="true" className="size-4" />
                  {t.addLine}
                </button>
              ) : (
                <span />
              )}
              <p className="text-base font-bold tabular-nums">
                {t.total}: {data.currency} {formatNumber(total)}
              </p>
            </div>
          </Panel>
          <Panel>
            <TextField
              label={t.paymentTerms}
              value={data.paymentTerms}
              onChange={set("paymentTerms")}
              maxLength={300}
            />
            {quote && editable && data.paymentTerms !== quote.suggestedTerms ? (
              <p className="flex flex-wrap items-center gap-2 text-xs text-muted">
                {t.suggested(quote.suggestedTerms)}
                <button
                  type="button"
                  className={cellInput.replace("w-full", "w-auto")}
                  onClick={() =>
                    setData((current) => ({
                      ...current,
                      paymentTerms: quote.suggestedTerms,
                    }))
                  }
                >
                  {t.useSuggested}
                </button>
              </p>
            ) : null}
            <TextArea
              label={t.notes}
              value={data.notes}
              onChange={set("notes")}
              maxLength={1000}
              rows={2}
            />
            <FormAlert error={save.error} />
            {editable ? (
              <Button
                type="submit"
                className="self-end"
                disabled={leadId === ""}
                loading={save.isPending}
                loadingLabel={strings.common.saving}
              >
                {strings.common.save}
              </Button>
            ) : null}
          </Panel>
        </fieldset>
      </form>
      {accepting && quote ? (
        <ConfirmDialog
          title={t.acceptTitle}
          message={t.acceptBody}
          confirmLabel={t.accept}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={move.isPending}
          onConfirm={() => changeStatus("Accepted")}
          onClose={() => setAccepting(false)}
        >
          <FormAlert error={move.error} />
        </ConfirmDialog>
      ) : null}
    </RecordShell>
  );
}

/** Cotización nueva (`/mercado/cotizaciones/nueva`, admite `?prospecto=`) o existente. */
export function Component() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const quote = useQuote(id);
  if (!id)
    return <QuoteForm presetLead={params.get("prospecto") ?? undefined} />;
  return (
    <QueryState query={quote}>
      {(data) => <QuoteForm key={`${data.id}-${data.version}`} quote={data} />}
    </QueryState>
  );
}
